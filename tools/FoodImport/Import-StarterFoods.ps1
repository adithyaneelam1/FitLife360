<#
.SYNOPSIS
    Previews or imports the reviewed starter foods into a LOCAL FitLife360 database through
    FoodImportService (FoodService / NutritionProfileService rules, audit and one transaction).

.DESCRIPTION
    Without -Execute it only reads and prints the preflight report. With -Execute it stops if any food
    is blocked for a reason other than already existing. Foods arrive as Draft; nutrition and health
    notes as Unverified. No account is used or created: the audit log shows "Starter food import".
    Needs the food data file, which is not in the repository: see docs\food-data.md.
    Build the solution first (Debug), and run each time in a new PowerShell process.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\FoodImport\Import-StarterFoods.ps1 -Database FitLife360
#>
param(
    [Parameter(Mandatory = $true)][ValidateSet("FitLife360", "FitLife360_Test")][string]$Database,
    [switch]$Execute
)

$ErrorActionPreference = "Stop"
$root = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$bin = Join-Path $root "FitLife360.Tests\bin\Debug"

# The DbContext reads its connection by name, so give this process a config for the chosen database.
[xml]$config = Get-Content (Join-Path $bin "FitLife360.Tests.dll.config") -Raw
$entry = $config.configuration.connectionStrings.add | Where-Object { $_.name -eq "FitLife360Connection" }
$entry.connectionString = "Data Source=.\SQLEXPRESS;Initial Catalog=$Database;Integrated Security=True;MultipleActiveResultSets=True;TrustServerCertificate=True;Application Name=FitLife360.StarterImport"
$configPath = Join-Path ([IO.Path]::GetTempPath()) ("fitlife360-import-" + $PID + ".config")
$config.Save($configPath)

try {
    [AppDomain]::CurrentDomain.SetData("APP_CONFIG_FILE", $configPath)
    Add-Type -AssemblyName System.Configuration
    $flags = [Reflection.BindingFlags]"NonPublic,Static"
    [Configuration.ConfigurationManager].GetField("s_initState", $flags).SetValue($null, 0)
    [Configuration.ConfigurationManager].GetField("s_configSystem", $flags).SetValue($null, $null)

    foreach ($name in "EntityFramework", "EntityFramework.SqlServer", "Newtonsoft.Json", "Microsoft.AspNet.Identity.Core", "Microsoft.AspNet.Identity.EntityFramework", "FitLife360.Common", "FitLife360.Core", "FitLife360.Data", "FitLife360.Services") {
        [void][Reflection.Assembly]::LoadFrom((Join-Path $bin "$name.dll"))
    }

    $db = New-Object FitLife360.Data.FitLife360DbContext
    try {
        if ($db.Database.Connection.Database -ne $Database) { throw "Connected to the wrong database: $($db.Database.Connection.Database)" }
        $dataset = [FitLife360.Services.Imports.FoodImportDataset]::LoadEmbedded()
        if ($null -eq $dataset) { throw "This build has no food data. See docs\food-data.md." }
        $service = New-Object FitLife360.Services.Imports.FoodImportService $db
        $report = $service.PreviewAsync($dataset).GetAwaiter().GetResult()

        "Database: $Database; dataset version $($dataset.Version); new sources: $($report.NewSources -join ', ')"
        "Ready $($report.ReadyCount), with review warnings $($report.WarningCount), blocked $($report.BlockedCount)"
        $errors = 0
        foreach ($food in $report.Foods) {
            $blocking = @($food.Issues | Where-Object { "$($_.Level)" -eq "Blocked" })
            "  $($food.Name) [$($food.Readiness)] $(($blocking | ForEach-Object { $_.Code + ': ' + $_.Message }) -join '; ')"
            $errors += @($blocking | Where-Object { $_.Code -ne "DUPLICATE_DATABASE" }).Count
        }

        if ($errors -gt 0) { throw "$errors validation error(s). Nothing was imported." }
        if (-not $Execute) { "Preview only; nothing was saved."; return }

        $actor = New-Object FitLife360.Core.Security.Actor "system-starter-import", "Starter food import", ([string[]]@("Admin"))
        $result = $service.ImportAsync($dataset, $actor).GetAwaiter().GetResult()
        if (-not $result.Succeeded) { throw ($result.Errors -join " ") }
        "Imported $($result.Value.Imported.Count): $($result.Value.Imported -join ', ')"
        "Skipped $($result.Value.Skipped.Count): $($result.Value.Skipped -join ', ')"
        "Sources added: $($result.Value.CreatedSources -join ', ')"
    }
    finally { $db.Dispose() }
}
finally { Remove-Item $configPath -ErrorAction SilentlyContinue }
