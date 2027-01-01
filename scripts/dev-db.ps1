<#
Runs a private PostgreSQL 17 for development in .local/ (git-ignored). No admin rights and no Windows service.
Usage: scripts/dev-db.ps1 start | stop | status
Passwords are generated on first start and stored only in .local/appsettings.json.
#>
param([ValidateSet('start', 'stop', 'status')][string]$Action = 'start')
$ErrorActionPreference = 'Stop'
$local = Join-Path (Split-Path $PSScriptRoot) '.local'
$pg = Join-Path $local 'pgsql'; $bin = Join-Path $pg 'bin'; $data = Join-Path $local 'pgdata'
$settings = Join-Path $local 'appsettings.json'
$port = 54329
$version = '17.12.0'
$sha256 = 'bebadbe868ed53adb1c12033a381e41005915205ea9fedaa2349f5467fa7016b'
$url = "https://repo1.maven.org/maven2/io/zonky/test/postgres/embedded-postgres-binaries-windows-amd64/$version/embedded-postgres-binaries-windows-amd64-$version.jar"

function New-Secret {
    $bytes = New-Object byte[] 24
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create(); $rng.GetBytes($bytes); $rng.Dispose()
    -join ($bytes | ForEach-Object { $_.ToString('x2') })
}
function Test-Ready {
    # pg_ctl checks the process is alive; line 8 of postmaster.pid says whether it accepts connections.
    if (-not (Test-Path "$data\postmaster.pid")) { return $false }
    & "$bin\pg_ctl.exe" status -D $data | Out-Null
    if ($LASTEXITCODE -ne 0) { return $false }
    $lines = @(Get-Content "$data\postmaster.pid" -ErrorAction SilentlyContinue)
    $lines.Count -ge 8 -and $lines[7].Trim() -eq 'ready'
}

if ($Action -eq 'stop') { & "$bin\pg_ctl.exe" stop -D $data -m fast; exit $LASTEXITCODE }
if ($Action -eq 'status') { if (Test-Ready) { "running on 127.0.0.1:$port" } else { 'stopped' }; exit 0 }

New-Item -ItemType Directory -Force $local | Out-Null
if (-not (Test-Path "$bin\postgres.exe")) {
    $jar = Join-Path $local 'postgres.zip'; $unpacked = Join-Path $local 'pg-download'
    $ProgressPreference = 'SilentlyContinue'
    Invoke-WebRequest -UseBasicParsing $url -OutFile $jar
    $actual = (Get-FileHash $jar -Algorithm SHA256).Hash.ToLower()
    if ($actual -ne $sha256) { Remove-Item $jar; throw "Checksum mismatch: $actual" }
    Expand-Archive $jar $unpacked -Force
    New-Item -ItemType Directory -Force $pg | Out-Null
    $archive = (Get-ChildItem $unpacked -Filter *.txz | Select-Object -First 1).FullName
    & "$env:SystemRoot\System32\tar.exe" -xf $archive -C $pg
    if ($LASTEXITCODE -ne 0) { throw 'Could not unpack PostgreSQL.' }
    Remove-Item $jar -Confirm:$false; Remove-Item $unpacked -Recurse -Confirm:$false
}
if (-not (Test-Path $settings)) {
    if (Test-Path $data) { throw "$data exists but $settings is missing. Restore the settings file, or delete the data folder to start again." }
    $admin = New-Secret; $owner = New-Secret; $app = New-Secret
    $pw = Join-Path $local 'pw.tmp'
    [IO.File]::WriteAllText($pw, $admin)
    & "$bin\initdb.exe" -D $data -U postgres -A scram-sha-256 "--pwfile=$pw" -E UTF8 --no-locale | Out-Null
    $code = $LASTEXITCODE; Remove-Item $pw -Confirm:$false
    if ($code -ne 0) { throw 'initdb failed.' }
    Add-Content "$data\postgresql.conf" "`nlisten_addresses = '127.0.0.1'`nport = $port`n" -Encoding ascii
    # Single-user mode: one statement per line, before the server ever listens.
    @("CREATE ROLE ynot_owner LOGIN PASSWORD '$owner'", "CREATE ROLE ynot_app LOGIN NOSUPERUSER NOBYPASSRLS PASSWORD '$app'", 'CREATE DATABASE ynot OWNER ynot_owner') |
        & "$bin\postgres.exe" --single -D $data postgres | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Could not create roles.' }
    $base = "Host=127.0.0.1;Port=$port"
    $json = @{ ConnectionStrings = [ordered]@{
            App       = "$base;Database=ynot;Username=ynot_app;Password=$app"
            Migrator  = "$base;Database=ynot;Username=ynot_owner;Password=$owner"
            TestAdmin = "$base;Database=postgres;Username=postgres;Password=$admin"
        } } | ConvertTo-Json
    [IO.File]::WriteAllText($settings, $json)
}
if (-not (Test-Ready)) {
    Start-Process "$bin\pg_ctl.exe" -ArgumentList "start -D `"$data`" -l `"$local\postgres.log`"" -WindowStyle Hidden
    $tries = 0
    while (-not (Test-Ready)) { if (++$tries -gt 60) { throw "PostgreSQL did not start. See $local\postgres.log" }; Start-Sleep -Milliseconds 500 }
}
"PostgreSQL is running on 127.0.0.1:$port"
