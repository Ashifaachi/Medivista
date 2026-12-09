# Resets the PostgreSQL 'postgres' user password to 'postgres'. Needs administrator rights.
# Temporarily allows local logins without a password, sets the new password, then puts
# the original pg_hba.conf back (always, even if something fails).
$ErrorActionPreference = 'Stop'
try {
    $inst = Get-ChildItem 'HKLM:\SOFTWARE\PostgreSQL\Installations' -ErrorAction SilentlyContinue |
            ForEach-Object { Get-ItemProperty $_.PSPath } |
            Sort-Object { [version](($_.Version -replace '[^0-9.]', '') + '.0') } -Descending |
            Select-Object -First 1
    if ($inst) {
        $base = $inst.'Base Directory'; $data = $inst.'Data Directory'; $svc = $inst.'Service ID'
    } else {
        $dir = Get-ChildItem 'C:\Program Files\PostgreSQL' -Directory |
               Sort-Object { [int]($_.Name -replace '\D', '') } -Descending | Select-Object -First 1
        $base = $dir.FullName; $data = Join-Path $base 'data'
        $svc = (Get-Service 'postgresql*' | Where-Object { $_.Name -notlike '*odoo*' } | Select-Object -First 1).Name
    }
    $hba  = Join-Path $data 'pg_hba.conf'
    $psql = Join-Path $base 'bin\psql.exe'
    if (-not (Test-Path $hba))  { throw "pg_hba.conf not found in $data" }
    if (-not (Test-Path $psql)) { throw "psql.exe not found in $base\bin" }
    if (-not $svc)              { throw 'PostgreSQL Windows service not found' }

    if ($svc -like '*odoo*' -or $base -like '*odoo*') { throw 'This PostgreSQL belongs to Odoo - not resetting it (Odoo would lose its connection). Type the password instead.' }
    Write-Host "PostgreSQL found: $base (service $svc)"
    $backup = "$hba.medivista-backup"
    Copy-Item $hba $backup -Force
    try {
        $lines = [IO.File]::ReadAllText($hba) -split "`r?`n" | ForEach-Object {
            if ($_ -match '^\s*(local|host)\s') { $_ -replace '\b(scram-sha-256|md5|password)\b', 'trust' } else { $_ }
        }
        [IO.File]::WriteAllText($hba, ($lines -join "`r`n"), (New-Object Text.UTF8Encoding $false))
        Restart-Service $svc -Force
        Start-Sleep -Seconds 3
        & $psql -U postgres -h localhost -d postgres -w -c "ALTER USER postgres PASSWORD 'postgres';"
        if ($LASTEXITCODE -ne 0) { throw 'psql could not change the password' }
    } finally {
        Copy-Item $backup $hba -Force
        Remove-Item $backup -Force
        Restart-Service $svc -Force
    }
    Write-Host ''
    Write-Host "Done. The PostgreSQL password is now:  postgres" -ForegroundColor Green
    Start-Sleep -Seconds 3
    exit 0
} catch {
    Write-Host ''
    Write-Host "Could not reset the password: $_" -ForegroundColor Red
    Read-Host 'Press Enter to close'
    exit 1
}
