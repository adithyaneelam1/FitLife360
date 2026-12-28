<#
.SYNOPSIS
    Builds/refreshes the separate FitLife360 TEST site (http://localhost:8361) and its own database
    (FitLife360_Test). The development site (port 8360) and database (FitLife360) are never touched.

.DESCRIPTION
    1. Mirrors the current FitLife360.Web build output into TestSite\FitLife360.Web
       (the test site's App_Data is preserved, so it keeps its own independent one-time setup).
    2. Points the copy's connection string at FitLife360_Test.
    3. Creates/migrates FitLife360_Test with the EF6 migrations (and lookup-data seed).
    4. Optionally starts IIS Express on port 8361 (-Start).

    Build the solution first (Visual Studio or MSBuild).

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\TestSite\Start-TestSite.ps1 -Start
#>
param(
    [string]$Server = ".\SQLEXPRESS",
    [string]$Database = "FitLife360_Test",
    [int]$Port = 8361,
    [switch]$Start
)

$ErrorActionPreference = "Stop"
$root = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$source = Join-Path $root "FitLife360.Web"
$site = Join-Path $root "TestSite\FitLife360.Web"

if ($Database -eq "FitLife360") { throw "Refusing to use the development database for the test site." }
if (-not (Test-Path (Join-Path $source "bin\FitLife360.Web.dll"))) { throw "Build the solution first (FitLife360.Web\bin is missing)." }

Write-Host "1/4 Copying site to $site"
New-Item -ItemType Directory -Force -Path $site | Out-Null
# Uploaded test images are kept: the image store is excluded (by full path) from the mirror/purge.
$sourceImages = Join-Path $source "Uploads\foods"
$siteImages = Join-Path $site "Uploads\foods"
robocopy $source $site /MIR /XD obj App_Data $sourceImages $siteImages /XF *.csproj *.user /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "robocopy failed with exit code $LASTEXITCODE" }
New-Item -ItemType Directory -Force -Path (Join-Path $site "App_Data") | Out-Null
foreach ($folder in "fruits", "vegetables", "nuts", "grains", "dairy", "meat-seafood", "protein-foods", "beverages") {
    New-Item -ItemType Directory -Force -Path (Join-Path $siteImages $folder) | Out-Null
}

Write-Host "2/4 Pointing the test site at $Database"
$connection = "Data Source=$Server;Initial Catalog=$Database;Integrated Security=True;MultipleActiveResultSets=True;TrustServerCertificate=True;Application Name=FitLife360.TestSite"
$configPath = Join-Path $site "Web.config"
[xml]$config = Get-Content $configPath -Raw
$entry = $config.configuration.connectionStrings.add | Where-Object { $_.name -eq "FitLife360Connection" }
$entry.connectionString = $connection
# All tests come from one address; the limits for one account stay as they are.
foreach ($key in "RateLimit.SignInsPerAddress", "RateLimit.SignUpsPerAddress") {
    ($config.configuration.appSettings.add | Where-Object { $_.key -eq $key }).value = "100000"
}
$config.Save($configPath)

Write-Host "3/4 Creating/migrating database $Database"
$ef = Join-Path $root "packages\EntityFramework.6.5.1\tools\net45\any\ef6.exe"
# The DbContext resolves "name=FitLife360Connection", so migrate through the TEST site's patched Web.config.
& $ef database update `
    --assembly (Join-Path $site "bin\FitLife360.Data.dll") `
    --migrations-config FitLife360.Data.Migrations.Configuration `
    --config $configPath `
    --connection-string-name FitLife360Connection
if ($LASTEXITCODE -ne 0) { throw "Database migration failed." }

if ($Start) {
    Write-Host "4/4 Starting IIS Express on http://localhost:$Port/"
    & "C:\Program Files\IIS Express\iisexpress.exe" /path:$site /port:$Port /systray:false
}
else {
    Write-Host "4/4 Done. Start with: & 'C:\Program Files\IIS Express\iisexpress.exe' /path:`"$site`" /port:$Port"
}
