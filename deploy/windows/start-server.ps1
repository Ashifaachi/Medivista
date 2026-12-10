# MediVista Hospital ERP - local server launcher (trial / LAN use)   [launcher v3]
# Starts MediVista.Api.exe. If the PostgreSQL password is wrong it asks for it
# (and remembers it, encrypted for this Windows user), or resets it to 'postgres'.
# Everything shown in this window is also written to start-server.log.
# -ResetAdmin (used by reset-admin-password.bat) sets the 'admin' login back to Admin@123.
param([switch]$ResetAdmin)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $here
$pwFile  = Join-Path $here 'db-password.dat'
$keyFile = Join-Path $here 'jwt.key'
$log     = Join-Path $here 'start-server.log'
$port    = 5080

function Say([string]$text, [string]$color = 'Gray') {
    Write-Host $text -ForegroundColor $color
    Add-Content -Path $log -Value $text -Encoding UTF8
}
function Save-Password([string]$plain) {
    ConvertTo-SecureString $plain -AsPlainText -Force | ConvertFrom-SecureString |
        Set-Content -Path $pwFile -Encoding ASCII
}
function Get-SavedPassword {
    if (Test-Path $pwFile) {
        try {
            $sec = (Get-Content $pwFile -Raw).Trim() | ConvertTo-SecureString
            return [Net.NetworkCredential]::new('', $sec).Password
        } catch { }
    }
    return 'postgres'
}
function Test-PortFree([int]$p) {
    try { $l = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Any, $p); $l.Start(); $l.Stop(); return $true }
    catch { return $false }
}
function Get-PortOwner([int]$p) {
    try {
        $c = Get-NetTCPConnection -LocalPort $p -State Listen -ErrorAction Stop | Select-Object -First 1
        return (Get-Process -Id $c.OwningProcess -ErrorAction Stop).ProcessName
    } catch { return $null }
}

Set-Content -Path $log -Value ("MediVista launcher v3 - " + (Get-Date)) -Encoding UTF8
Say ''
Say '  MediVista server launcher (v3)' 'Cyan'

# Files downloaded from the internet are marked "blocked" by Windows; unblock ours.
try { Get-ChildItem -Path $here -Recurse -File | Unblock-File -ErrorAction SilentlyContinue } catch { }

# A random security key, created once for this install.
if (-not (Test-Path $keyFile)) {
    $bytes = New-Object byte[] 48
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    [Convert]::ToBase64String($bytes) | Set-Content -Path $keyFile -Encoding ASCII
}

$env:ASPNETCORE_ENVIRONMENT     = 'Production'
$env:ASPNETCORE_URLS            = "http://0.0.0.0:$port"
$env:ConnectionStrings__Default = 'Host=localhost;Port=5432;Database=medivista;Username=postgres'
$env:Jwt__Key                   = (Get-Content $keyFile -Raw).Trim()
$env:Seed__DemoData             = 'true'
$env:Seed__ResetAdminPassword   = $(if ($ResetAdmin) { 'true' } else { 'false' })
if ($ResetAdmin) { Say "  Admin password reset requested: 'admin' will be set back to Admin@123." 'Yellow' }
$env:Swagger__Enabled           = 'true'
# Keep the window readable: only warnings, plus the 'Now listening / Application started' lines.
$env:Logging__LogLevel__Default = 'Warning'
${env:Logging__LogLevel__Microsoft.Hosting.Lifetime} = 'Information'

while ($true) {
    if (-not (Test-PortFree $port)) {
        $owner = Get-PortOwner $port
        Say ''
        if ($owner -like 'MediVista*') {
            Say "  The MediVista server is ALREADY RUNNING (in another window)." 'Green'
            Say '  You can open MediVista.exe now. Only one server window is needed.'
        } else {
            Say "  Port $port is already used by another program$(if ($owner) { " ($owner)" })." 'Yellow'
            Say '  Close that program (or restart the PC) and run start-server.bat again.'
        }
        break
    }

    $env:Database__Password = Get-SavedPassword
    Say ''
    Say "  Starting MediVista server on http://localhost:$port ..." 'Cyan'
    Say '  When you see "Application started", the server is READY.' 'Cyan'
    Say '  Keep this window open while using MediVista.exe. Close it to stop the server.'
    Say ''

    $ErrorActionPreference = 'Continue'
    & (Join-Path $here 'MediVista.Api.exe') 2>&1 | ForEach-Object { "$_" } | Tee-Object -FilePath $log -Append
    $code = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'

    if ($code -eq 2) {
        Say ''
        Say '  The PostgreSQL password is not correct.' 'Yellow'
        Say '  - Type your PostgreSQL password and press Enter (it is remembered), OR'
        Say '  - just press Enter to RESET it to "postgres" automatically'
        Say '    (WARNING: if Odoo or another program uses this PostgreSQL, do NOT reset -'
        Say '     type the password instead, otherwise that program will lose its connection)'
        $plain = [Net.NetworkCredential]::new('', (Read-Host '  PostgreSQL password' -AsSecureString)).Password
        if ($plain) { Save-Password $plain; continue }

        try {
            $p = Start-Process powershell -Verb RunAs -Wait -PassThru -ArgumentList @(
                '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', ('"' + (Join-Path $here 'reset-db-password.ps1') + '"'))
            if ($p.ExitCode -eq 0) { Save-Password 'postgres'; continue }
            Say '  The password reset did not complete.' 'Red'
        } catch {
            Say '  Administrator permission was not given, so the password was not reset.' 'Red'
        }
        continue
    }
    elseif ($code -eq 3) {
        Say ''
        Say '  PostgreSQL is not running.' 'Yellow'
        Say '  Press Windows+R, type services.msc, find the "postgresql" service, right-click > Start.'
        Say '  Then run start-server.bat again.'
    }
    elseif ($code -ne 0) {
        Say ''
        Say "  The server stopped because of an error (code $code)." 'Red'
        Say "  Please send the file start-server.log (in this folder) or a photo of this window."
    }
    break
}
