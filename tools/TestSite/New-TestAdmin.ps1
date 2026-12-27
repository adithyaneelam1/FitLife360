<#
.SYNOPSIS
    Creates (or re-creates) a TEMPORARY Admin account on the TEST site only
    (http://localhost:8361, database FitLife360_Test). Never touches the development
    database "FitLife360", its Member accounts, or its one-time /setup.

.DESCRIPTION
    1. Verifies the test site's Web.config points at FitLife360_Test.
    2. Removes a previous account with the same email from FitLife360_Test (password rotation).
    3. Registers the account through the test site's own /account/register page, so the
       application's ASP.NET Identity ApplicationUserManager applies its password policy,
       password hashing and unique-email rule.
    4. Assigns the existing "Admin" role (only) to the account in FitLife360_Test.
    5. Writes the login to TestSite\FitLife360.Web\App_Data\test-admin-login.txt
       (App_Data is never served by IIS and TestSite\ is git-ignored). The password is not
       printed to the console.
    6. Signs in and checks /admin/sources and /admin/categories return 200.

.PARAMETER SetPassword
    Prompt for your own password (hidden input) instead of generating a random one.
    Rules: at least 8 characters with upper & lower case letters, a digit and a symbol.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\TestSite\New-TestAdmin.ps1
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\TestSite\New-TestAdmin.ps1 -SetPassword
#>
param(
    [string]$BaseUrl = "http://localhost:8361",
    [string]$Email = "test.admin@fitlife360-test.example",
    [string]$Server = ".\SQLEXPRESS",
    [switch]$SetPassword
)

$ErrorActionPreference = "Stop"
$TestDatabase = "FitLife360_Test"
$root = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$site = Join-Path $root "TestSite\FitLife360.Web"
$credentialFile = Join-Path $site "App_Data\test-admin-login.txt"

# ---------------------------------------------------------------- safety checks
if ($BaseUrl -match ':8360') { throw "Refusing to run against the development site (port 8360)." }
if ($Email -notmatch '@[A-Za-z0-9.-]*example$|@example\.test$') { throw "Use a reserved test domain (...example or example.test) for the test admin email." }
[xml]$config = Get-Content (Join-Path $site "Web.config") -Raw
$connection = ($config.configuration.connectionStrings.add | Where-Object { $_.name -eq "FitLife360Connection" }).connectionString
if ($connection -notmatch "Initial Catalog=$TestDatabase;") { throw "The test site is not configured for $TestDatabase. Run Start-TestSite.ps1 first." }

function Sql([string]$query) {
    $output = sqlcmd -S $Server -E -d $TestDatabase -h -1 -W -b -Q "SET NOCOUNT ON; $query"
    if ($LASTEXITCODE -ne 0) { throw "SQL failed: $output" }
    $output | Where-Object { $_ -ne "" }
}
function Q([string]$value) { $value.Replace("'", "''") }

function Send($jar, [string]$method, [string]$path, $form) {
    $request = [System.Net.HttpWebRequest]::Create("$BaseUrl$path")
    $request.Method = $method; $request.AllowAutoRedirect = $false; $request.CookieContainer = $jar; $request.Timeout = 120000
    if ($form) {
        $body = ($form.GetEnumerator() | ForEach-Object { [uri]::EscapeDataString($_.Key) + "=" + [uri]::EscapeDataString([string]$_.Value) }) -join "&"
        $bytes = [Text.Encoding]::UTF8.GetBytes($body)
        $request.ContentType = "application/x-www-form-urlencoded"; $request.ContentLength = $bytes.Length
        $stream = $request.GetRequestStream(); $stream.Write($bytes, 0, $bytes.Length); $stream.Close()
    }
    try { $response = $request.GetResponse() } catch [System.Net.WebException] { $response = $_.Exception.Response }
    if ($null -eq $response) { throw "No response from $BaseUrl$path - is the test site running?" }
    $text = (New-Object IO.StreamReader($response.GetResponseStream(), [Text.Encoding]::UTF8)).ReadToEnd()
    $result = [pscustomobject]@{ Status = [int]$response.StatusCode; Body = $text }
    $response.Close(); $result
}
function Token([string]$html) {
    [System.Net.WebUtility]::HtmlDecode([regex]::Match($html, 'name="__RequestVerificationToken" type="hidden" value="([^"]+)"').Groups[1].Value)
}

# ---------------------------------------------------------------- password
if ($SetPassword) {
    $secure = Read-Host "New password for $Email (hidden)" -AsSecureString
    $password = [Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))
}
else {
    $bytes = New-Object byte[] 18
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $password = "Fl3!" + ([Convert]::ToBase64String($bytes) -replace '[+/=]', 'x')   # 28 chars, meets every rule
}

# ---------------------------------------------------------------- create through the test site's Identity process
Write-Host "1/4 Removing any previous '$Email' from $TestDatabase"
Sql "DELETE FROM AspNetUsers WHERE Email = '$(Q $Email)';" | Out-Null

Write-Host "2/4 Registering through $BaseUrl/account/register (ASP.NET Identity ApplicationUserManager)"
$jar = New-Object System.Net.CookieContainer
$form = Send $jar GET "/account/register" $null
$register = Send $jar POST "/account/register" @{
    __RequestVerificationToken = (Token $form.Body); FirstName = "Test"; LastName = "Administrator"
    Email = $Email; Password = $password; ConfirmPassword = $password
}
if ($register.Status -ne 302) {
    $errors = [regex]::Matches($register.Body, '<li>([^<]+)</li>') | ForEach-Object { [System.Net.WebUtility]::HtmlDecode($_.Groups[1].Value) }
    throw "Registration was refused: $($errors -join ' ')"
}
if ((Sql "SELECT COUNT(*) FROM AspNetUsers WHERE Email = '$(Q $Email)'") -ne "1") { throw "Account not found in $TestDatabase after registration." }

Write-Host "3/4 Assigning the existing Admin role (only) in $TestDatabase"
Sql @"
DECLARE @user nvarchar(128) = (SELECT Id FROM AspNetUsers WHERE Email = '$(Q $Email)');
DELETE FROM AspNetUserRoles WHERE UserId = @user;
INSERT INTO AspNetUserRoles (UserId, RoleId) SELECT @user, Id FROM AspNetRoles WHERE Name = 'Admin';
"@ | Out-Null

New-Item -ItemType Directory -Force -Path (Split-Path $credentialFile) | Out-Null
@(
    "FitLife360 TEST site only - $BaseUrl (database $TestDatabase)"
    "Created (UTC): $([DateTime]::UtcNow.ToString('u'))"
    "Email:    $Email"
    "Password: $password"
    "Rotate: powershell -ExecutionPolicy Bypass -File tools\TestSite\New-TestAdmin.ps1 [-SetPassword]"
) | Set-Content -Path $credentialFile -Encoding UTF8

# ---------------------------------------------------------------- verify (a fresh sign-in picks up the Admin role claim)
Write-Host "4/4 Verifying sign-in and access"
$browser = New-Object System.Net.CookieContainer
$login = Send $browser GET "/account/login" $null
$signIn = Send $browser POST "/account/login" @{ __RequestVerificationToken = (Token $login.Body); Email = $Email; Password = $password }
$results = [ordered]@{ "POST /account/login" = $signIn.Status }
foreach ($path in "/admin/sources", "/admin/categories", "/admin") { $results["GET $path"] = (Send $browser GET $path $null).Status }
$results.GetEnumerator() | ForEach-Object { "    {0,-22} -> {1}" -f $_.Key, $_.Value }
if ($signIn.Status -ne 302 -or $results["GET /admin/sources"] -ne 200 -or $results["GET /admin/categories"] -ne 200) { throw "Verification failed." }

Write-Host ""
Write-Host "Test Admin ready on $BaseUrl"
Write-Host "  Email:    $Email"
Write-Host "  Password: saved to $credentialFile (not shown here)"
