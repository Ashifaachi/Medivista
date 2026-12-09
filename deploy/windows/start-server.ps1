# MediVista Hospital ERP - local server launcher (trial / LAN use)
# Starts MediVista.Api.exe. If the PostgreSQL password is wrong it asks for it
# (and remembers it, encrypted for this Windows user), or resets it to 'postgres'.
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $here
$pwFile  = Join-Path $here 'db-password.dat'
$keyFile = Join-Path $here 'jwt.key'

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

# A random security key, created once for this install.
if (-not (Test-Path $keyFile)) {
    $bytes = New-Object byte[] 48
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    [Convert]::ToBase64String($bytes) | Set-Content -Path $keyFile -Encoding ASCII
}

$env:ASPNETCORE_ENVIRONMENT     = 'Production'
$env:ASPNETCORE_URLS            = 'http://0.0.0.0:5080'
$env:ConnectionStrings__Default = 'Host=localhost;Port=5432;Database=medivista;Username=postgres'
$env:Jwt__Key                   = (Get-Content $keyFile -Raw).Trim()
$env:Seed__DemoData             = 'true'
$env:Swagger__Enabled           = 'true'

while ($true) {
    $env:Database__Password = Get-SavedPassword
    Write-Host ''
    Write-Host '  Starting MediVista server on http://localhost:5080' -ForegroundColor Cyan
    Write-Host '  Keep this window open while using MediVista.exe. Close it to stop the server.'
    Write-Host ''
    & (Join-Path $here 'MediVista.Api.exe')
    $code = $LASTEXITCODE

    if ($code -eq 2) {
        Write-Host ''
        Write-Host '  The PostgreSQL password is not correct.' -ForegroundColor Yellow
        Write-Host '  - Type the password you chose when installing PostgreSQL, then press Enter'
        Write-Host '  - OR just press Enter to RESET the password automatically'
        Write-Host '    (Windows will ask for administrator permission - click Yes)'
        $plain = [Net.NetworkCredential]::new('', (Read-Host '  PostgreSQL password' -AsSecureString)).Password
        if ($plain) { Save-Password $plain; continue }

        try {
            $p = Start-Process powershell -Verb RunAs -Wait -PassThru -ArgumentList @(
                '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', ('"' + (Join-Path $here 'reset-db-password.ps1') + '"'))
            if ($p.ExitCode -eq 0) { Save-Password 'postgres'; continue }
            Write-Host '  The password reset did not complete.' -ForegroundColor Red
        } catch {
            Write-Host '  Administrator permission was not given, so the password was not reset.' -ForegroundColor Red
        }
        continue
    }
    elseif ($code -eq 3) {
        Write-Host ''
        Write-Host '  PostgreSQL is not running.' -ForegroundColor Yellow
        Write-Host '  Install PostgreSQL 16 (see READ-ME-FIRST.txt), or start the service:'
        Write-Host '  press Windows+R, type services.msc, find "postgresql-x64-16", right-click > Start.'
        Write-Host '  Then run start-server.bat again.'
    }
    break
}
