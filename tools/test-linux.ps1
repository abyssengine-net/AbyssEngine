# The engine's tests on Linux x64, in a Docker container (tools/linux), for a computer with no
# Linux: Rust's workspace and the C# test projects but Physics', whose Box2D and Jolt libraries
# the natives workflow builds. Run for a change that matters on every platform, not for each one:
# a first run compiles all of Bevy for Linux.
#
# What is tested is the commit this repository is on, with what is changed and not committed yet;
# a file not yet added to Git is left out. Kept between
# runs in Docker's volumes: the checkout and what cargo built (abyss-linux-work), crates
# (abyss-linux-cargo, first filled from this computer's own) and NuGet's packages
# (abyss-linux-nuget). `docker volume rm` them, and `docker image rm abyss-linux-tests`, to free
# the space.
#
# -Project runs that C# test project alone, without Rust's, and -Filter its tests that match, as
# dotnet test's --filter takes them: for a failure being looked into.
param(
    [string]$Log = (Join-Path $env:TEMP 'abyss-linux-tests.log'),
    [string]$Project = '',
    [string]$Filter = ''
)

$tools = Split-Path -Parent $MyInvocation.MyCommand.Path
$repo = Split-Path -Parent $tools

# The image carries the Rust release the engine pins, so a run does not fetch it.
$rust = [regex]::Match((Get-Content -Raw (Join-Path $repo 'rust\rust-toolchain.toml')), 'channel\s*=\s*"([^"]+)"').Groups[1].Value
docker build -t abyss-linux-tests --build-arg "RUST=$rust" (Join-Path $tools 'linux')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

# Crates are the same on every platform: the volume starts with this computer's.
$crates = Join-Path $env:USERPROFILE '.cargo\registry\cache'
if (Test-Path $crates) {
    docker run --rm -v "${crates}:/seed:ro" -v abyss-linux-cargo:/home/abyss/.cargo/registry abyss-linux-tests `
        bash -c '[ -d ~/.cargo/registry/cache ] || cp -r /seed ~/.cargo/registry/cache'
}

# Read without carriage returns: a Windows checkout may end its lines with them.
docker run --rm --init `
    -v "${repo}:/repo:ro" `
    -v abyss-linux-work:/work `
    -v abyss-linux-cargo:/home/abyss/.cargo/registry `
    -v abyss-linux-nuget:/home/abyss/.nuget `
    -e "ABYSS_PROJECT=$Project" `
    -e "ABYSS_FILTER=$Filter" `
    abyss-linux-tests `
    bash -c "tr -d '\r' < /repo/tools/linux/run-tests.sh > /tmp/run-tests.sh && xvfb-run -a bash /tmp/run-tests.sh" 2>&1 |
    Tee-Object -FilePath $Log
exit $LASTEXITCODE
