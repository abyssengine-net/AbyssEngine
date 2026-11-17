# OpenSSL and .NET's cryptography over it for a game built for Android, built on a computer that
# is not Linux: tools/android-openssl/build.sh in a Docker container (tools/android-openssl), its
# libraries left in dotnet/build/android/openssl/<runtime>, where the Android build links them and
# the engine's SDK carries them. The build server builds them the same way on Linux.
#
# -Dotnet is the .NET version the shim is built from: this computer's host's unless said, the
# runtime its SDK builds a game with. `docker image rm abyss-android-openssl` frees the space the
# image takes, its NDK most of it.
param(
    [string]$Dotnet = ''
)

$tools = Split-Path -Parent $MyInvocation.MyCommand.Path
$repo = Split-Path -Parent $tools
$out = Join-Path $repo 'dotnet\build\android\openssl'

# The host's version, the line after "Host:" in what dotnet says of itself.
if ($Dotnet -eq '') {
    $info = @(dotnet --info | ForEach-Object { $_.Trim() })
    $Dotnet = ($info[[array]::IndexOf($info, 'Host:') + 1] -split ':', 2)[1].Trim()
}

docker build -t abyss-android-openssl (Join-Path $tools 'android-openssl')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

New-Item -ItemType Directory -Force $out | Out-Null
docker run --rm -v "$(Join-Path $tools 'android-openssl'):/src:ro" -v "${out}:/out" abyss-android-openssl sh /src/build.sh $Dotnet /out
exit $LASTEXITCODE
