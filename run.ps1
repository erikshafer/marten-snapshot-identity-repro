<#
.SYNOPSIS
  Runs the JasperFx/marten#6275 repro: the minimal program, then the variant matrix, once per Marten version.

.DESCRIPTION
  Works in Windows PowerShell 5.1 and in PowerShell 7 on Windows, Linux and macOS.
  Starts PostgreSQL with docker compose unless -NoDocker is given or REPRO_PG is set.
  Exits 0 when every variant behaves as the issue reports (or, with -ExpectFixed, when every variant passes).

.EXAMPLE
  ./run.ps1
.EXAMPLE
  ./run.ps1 -MartenVersion 10.0.1,10.0.0,9.64.0
.EXAMPLE
  ./run.ps1 -Variant A,H,L -Trace
.EXAMPLE
  ./run.ps1 -MartenSource C:\src\marten -ExpectFixed
#>
param(
    # One or more Marten versions from nuget.org. Defaults to the one in Directory.Build.props.
    [string[]] $MartenVersion = @(),
    # A Marten checkout. It is packed into local-packages/ and the repro runs against that package.
    [string] $MartenSource,
    # Only these variants (letters A to L). Defaults to all of them.
    [string[]] $Variant = @(),
    # Print full stack traces.
    [switch] $Trace,
    # Exit 1 unless every variant round-trips its document.
    [switch] $ExpectFixed,
    # Don't start PostgreSQL. Use your own through REPRO_PG, or run without one.
    [switch] $NoDocker,
    # Also write each version's output to results/.
    [switch] $SaveResults
)

$ErrorActionPreference = 'Continue'
Set-Location $PSScriptRoot

function Write-Step([string] $text) { Write-Host ""; Write-Host "==> $text" -ForegroundColor Cyan }

if (-not $MartenVersion -or $MartenVersion.Count -eq 0) {
    $props = Get-Content -Raw (Join-Path $PSScriptRoot 'Directory.Build.props')
    $MartenVersion = @([regex]::Match($props, '<MartenVersion[^>]*>([^<]+)</MartenVersion>').Groups[1].Value.Trim())
}

# PostgreSQL
if ($NoDocker -or $env:REPRO_PG) {
    Write-Step "Using PostgreSQL from REPRO_PG, or none (-NoDocker)"
} elseif (Get-Command docker -ErrorAction SilentlyContinue) {
    Write-Step "Starting PostgreSQL 19 (docker compose)"
    docker compose up -d --wait
    if ($LASTEXITCODE -ne 0) { Write-Warning "docker compose failed. Failing variants still fail; passing variants need PostgreSQL." }
} else {
    Write-Warning "docker not found. Failing variants still fail; passing variants need PostgreSQL (set REPRO_PG)."
}

# Marten from source
if ($MartenSource) {
    $project = Join-Path $MartenSource 'src/Marten/Marten.csproj'
    if (-not (Test-Path $project)) { throw "No Marten project at $project" }
    $localVersion = "99.0.0-local.$(Get-Date -Format 'yyyyMMddHHmmss')"
    Write-Step "Packing $project as Marten $localVersion"
    dotnet pack $project -c Release -o (Join-Path $PSScriptRoot 'local-packages') "-p:Version=$localVersion" -nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "dotnet pack failed" }
    $MartenVersion = @($localVersion)
}

$os = if ($PSVersionTable.PSEdition -eq 'Desktop' -or $IsWindows) { 'windows' } elseif ($IsMacOS) { 'macos' } else { 'linux' }
$variantArgs = @($Variant | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
if ($Trace) { $variantArgs += '--trace' }
if ($ExpectFixed) { $variantArgs += '--expect-fixed' }

$exitCode = 0
foreach ($version in $MartenVersion) {
    $log = $null
    if ($SaveResults) {
        New-Item -ItemType Directory -Force (Join-Path $PSScriptRoot 'results') | Out-Null
        $log = Join-Path $PSScriptRoot "results/marten-$version-$os.txt"
        Set-Content -Path $log -Value "" -Encoding utf8
    }

    Write-Step "Building with Marten $version"
    foreach ($p in 'src/Minimal', 'src/Variants') {
        $buildOutput = dotnet build $p -c Release "-p:MartenVersion=$version" -nologo -v q 2>&1
        if ($LASTEXITCODE -ne 0) { $buildOutput | ForEach-Object { "$_" }; throw "Build of $p failed for Marten $version" }
    }

    Write-Step "Minimal (Marten $version): expected to throw ArgumentNullException at Snapshot<T>()"
    if ($log) {
        Add-Content -Path $log -Value "==> Minimal (Marten $version)" -Encoding utf8
        dotnet run --project src/Minimal -c Release --no-build "-p:MartenVersion=$version" 2>&1 | ForEach-Object { "$_" } | Tee-Object -FilePath $log -Append
    } else {
        dotnet run --project src/Minimal -c Release --no-build "-p:MartenVersion=$version" 2>&1 | ForEach-Object { "$_" }
    }
    if ($LASTEXITCODE -ne 0) { Write-Host "(minimal exited with code $LASTEXITCODE)" } else { Write-Host "(minimal completed: the bug did not reproduce)" }

    Write-Step "Variants (Marten $version)"
    if ($log) {
        Add-Content -Path $log -Value "`n==> Variants (Marten $version)" -Encoding utf8
        dotnet run --project src/Variants -c Release --no-build "-p:MartenVersion=$version" -- @variantArgs 2>&1 | ForEach-Object { "$_" } | Tee-Object -FilePath $log -Append
    } else {
        dotnet run --project src/Variants -c Release --no-build "-p:MartenVersion=$version" -- @variantArgs 2>&1 | ForEach-Object { "$_" }
    }
    if ($LASTEXITCODE -ne 0) { $exitCode = 1 }
}

exit $exitCode
