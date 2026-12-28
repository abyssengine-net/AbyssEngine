<#
.SYNOPSIS
    Builds and verifies AbyssEngine end to end.

.DESCRIPTION
    Runs the Rust test suite, the .NET test suite, and optionally the benchmarks. The .NET build
    invokes cargo itself, so the Rust library is always in step with the managed assemblies; this
    script exists to run everything in one command and to fail loudly on the first problem.

.PARAMETER Configuration
    Debug or Release. Release is required for meaningful benchmark numbers.

.PARAMETER Bench
    Also run the Rust and C# benchmarks. Implies -Configuration Release.

.PARAMETER SkipTests
    Build only.

.EXAMPLE
    ./tools/build.ps1
    Builds and tests everything in Debug.

.EXAMPLE
    ./tools/build.ps1 -Bench
    Builds in Release and runs the Rust and C# benchmarks.
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',

    [switch]$Bench,

    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repoRoot = Split-Path -Parent $PSScriptRoot
$rustRoot = Join-Path $repoRoot 'rust'
$dotnetRoot = Join-Path $repoRoot 'dotnet'

if ($Bench) { $Configuration = 'Release' }

# rustup puts cargo in a well-known place, but a shell opened before rustup was installed will
# not have it on PATH. Resolve it explicitly rather than failing with "command not found".
$cargoBin = if ($env:CARGO_HOME) { Join-Path $env:CARGO_HOME 'bin' } else { Join-Path $HOME '.cargo/bin' }
if ((Test-Path $cargoBin) -and ($env:PATH -notlike "*$cargoBin*")) {
    $env:PATH = "$cargoBin$([System.IO.Path]::PathSeparator)$env:PATH"
}

if (-not (Get-Command cargo -ErrorAction SilentlyContinue)) {
    throw "cargo not found. Install Rust from https://rustup.rs and re-run."
}

function Invoke-Step {
    param([string]$Name, [scriptblock]$Action)

    Write-Host ''
    Write-Host "==> $Name" -ForegroundColor Cyan

    # cargo and dotnet write progress to stderr even on success. Under Windows PowerShell 5.1
    # with ErrorActionPreference = Stop, that alone aborts the script, so success has to be
    # judged by the exit code instead. The preference is restored immediately afterwards.
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & $Action
    }
    finally {
        $ErrorActionPreference = $previous
    }

    if ($LASTEXITCODE -ne 0) {
        throw "$Name failed with exit code $LASTEXITCODE."
    }
}

$cargoFlags = if ($Configuration -eq 'Release') { @('--release') } else { @() }

# Cargo never removes an earlier build: every change to a crate's features, flags or dependencies
# leaves another copy of the engine's crates under rust/target, several GB each, and nothing else
# bounds it. Past $debugLimitGB the debug build's incremental state goes, then the debug build
# itself; both are caches the next build makes again. The whole folder past $targetLimitGB is said,
# folder by folder, for a person to clear.
$debugLimitGB = 250
$targetLimitGB = 500

function Get-SizeGB([string]$Path) {
    if (-not (Test-Path $Path)) { return 0 }
    $bytes = 0L
    try {
        foreach ($file in ([System.IO.DirectoryInfo]::new($Path)).EnumerateFiles('*', [System.IO.SearchOption]::AllDirectories)) {
            $bytes += $file.Length
        }
    }
    catch {
        # A file a build removed as it was counted: what was counted stands.
    }
    return [math]::Round($bytes / 1GB, 1)
}

function Remove-Folder([string]$Path) {
    # cmd's rmdir takes a tree of millions of files in minutes, where Remove-Item takes hours.
    if ($env:OS -eq 'Windows_NT') { cmd /c rmdir /s /q "$Path" } else { Remove-Item -Recurse -Force $Path }
}

Invoke-Step 'rust/target size' {
    $target = Join-Path $rustRoot 'target'
    $debug = Join-Path $target 'debug'
    foreach ($cache in @((Join-Path $debug 'incremental'), $debug)) {
        $size = Get-SizeGB $debug
        if ($size -le $debugLimitGB) { break }
        Write-Host "rust/target/debug is $size GB, past $debugLimitGB GB: removing $cache"
        Remove-Folder $cache
    }
    $total = Get-SizeGB $target
    Write-Host "rust/target is $total GB"
    if ($total -gt $targetLimitGB) {
        Write-Warning "rust/target is past $targetLimitGB GB; each folder in it is a cache cargo makes again:"
        Get-ChildItem $target -Directory | ForEach-Object { Write-Host ('{0,8:N1} GB  {1}' -f (Get-SizeGB $_.FullName), $_.Name) }
    }
    $global:LASTEXITCODE = 0
}

Invoke-Step 'cargo fmt --check' {
    Push-Location $rustRoot
    try { cargo fmt --all --check } finally { Pop-Location }
}

Invoke-Step 'cargo clippy' {
    Push-Location $rustRoot
    try { cargo clippy --all-targets -- -D warnings } finally { Pop-Location }
}

# The workspace's check builds abyss-ffi with its default `editor` feature, as the editor loads it;
# a game's player is the only build without it, so code only the editor calls is checked here too.
Invoke-Step 'cargo clippy (player)' {
    Push-Location $rustRoot
    try { cargo clippy -p abyss-player -- -D warnings } finally { Pop-Location }
}

# A game built with none of the engine's modules (see abyss-core's features): what a module alone
# needs is behind its feature, or a game that leaves it out fails to build. In a target folder of
# its own, the one build of that set, rather than another copy of every crate beside the rest.
Invoke-Step 'cargo clippy (player, no modules)' {
    Push-Location $rustRoot
    try { cargo clippy -p abyss-player --no-default-features --target-dir (Join-Path $rustRoot 'target/modules') -- -D warnings } finally { Pop-Location }
}

# A doc link to something renamed or gone stops the build. A public item's docs linking a private
# one is how the engine's docs are read, in its source, so that alone is allowed.
Invoke-Step 'cargo doc' {
    Push-Location $rustRoot
    $flags = $env:RUSTDOCFLAGS
    $env:RUSTDOCFLAGS = '-D warnings -A rustdoc::private_intra_doc_links'
    try { cargo doc --no-deps --workspace --document-private-items } finally { $env:RUSTDOCFLAGS = $flags; Pop-Location }
}

if (-not $SkipTests) {
    # A game built with none of the engine's modules plays: a world with a renderer made and run
    # (abyss-ffi's `built_game_tests`), so a system that asks for what only a module left out makes
    # fails here rather than in a game.
    Invoke-Step 'cargo test (built game, no modules)' {
        Push-Location $rustRoot
        try { cargo test -p abyss-ffi --no-default-features --target-dir (Join-Path $rustRoot 'target/modules') } finally { Pop-Location }
    }

    Invoke-Step 'cargo test' {
        Push-Location $rustRoot
        try { cargo test --all @cargoFlags } finally { Pop-Location }
    }

    # Pictures drawn on this machine's GPU: the sky's, read back (abyss-core's `sky::pictures`),
    # and the GPU's time over one (`profile::gpu::tests::pictures`). Left out of a plain test run,
    # as a machine or container with no GPU has nothing to draw them on.
    Invoke-Step 'cargo test (GPU pictures)' {
        Push-Location $rustRoot
        try { cargo test -p abyss-core --lib @cargoFlags pictures -- --ignored } finally { Pop-Location }
    }
}

Invoke-Step "dotnet build ($Configuration)" {
    dotnet build (Join-Path $dotnetRoot 'Abyss.slnx') -c $Configuration --nologo
}

if (-not $SkipTests) {
    Invoke-Step 'dotnet test' {
        dotnet test (Join-Path $dotnetRoot 'Abyss.slnx') -c $Configuration --no-build --nologo
    }
}

if ($Bench) {
    Invoke-Step 'Rust baselines' {
        Push-Location $rustRoot
        try { cargo run --release -p abyss-bench } finally { Pop-Location }
    }

    Invoke-Step 'C# shared-memory benchmark' {
        dotnet run --project (Join-Path $dotnetRoot 'bench/Abyss.Bench/Abyss.Bench.csproj') `
            -c Release --no-build
    }
}

Write-Host ''
Write-Host 'All steps passed.' -ForegroundColor Green
