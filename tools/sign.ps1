<#
.SYNOPSIS
    Signs Windows programs with the company's code signing certificate.

.DESCRIPTION
    Each file is signed in place and timestamped by SSL.com's eSigner, which keeps the certificate,
    through SSL.com's CodeSignTool, then checked: Windows has to find it signed by Null Software LLC,
    trusted and timestamped, or the script fails. CodeSignTool exits with 0 whether or not it signed,
    writing "Error: ..." instead, so the signature itself is what says it worked.

    The eSigner account comes from the environment, which a workflow fills from the repository's
    secrets: ES_USERNAME and ES_PASSWORD, the SSL.com account's; ES_CREDENTIAL_ID, the certificate's
    eSigner credential; ES_TOTP_SECRET, the secret its one-time codes are made from. CodeSignTool
    runs on Java, which has to be on the PATH.

    Each file signed is one of the certificate's yearly signings: sign the company's own programs
    only, never libraries others made.

.PARAMETER Files
    The programs to sign.

.EXAMPLE
    ./tools/sign.ps1 editor/AbyssEditor.exe
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory, ValueFromRemainingArguments)]
    [string[]]$Files
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Set-StrictMode -Version Latest

$publisher = 'Null Software LLC'

# CodeSignTool as SSL.com released it on GitHub, checked by its SHA-256: the build that runs on Java,
# whose conf/code_sign_tool.properties names eSigner's production service.
$toolVersion = '1.3.2'
$toolHash = 'F14B1E1EF14BFA1FD00279C363AAB0DEBBF5DCFBA0E4BCDCE5D22BB771DE0E3A'

foreach ($name in 'ES_USERNAME', 'ES_PASSWORD', 'ES_CREDENTIAL_ID', 'ES_TOTP_SECRET') {
    if (-not [Environment]::GetEnvironmentVariable($name)) {
        throw "$name is not set: the eSigner account signs with ES_USERNAME, ES_PASSWORD, ES_CREDENTIAL_ID and ES_TOTP_SECRET."
    }
}

$paths = foreach ($file in $Files) { (Resolve-Path -LiteralPath $file).Path }

# The zip is kept in the temporary folder for the next call, but checked every time, and unpacked
# afresh: what signs is always the file SSL.com released.
$zip = Join-Path ([IO.Path]::GetTempPath()) "CodeSignTool-v$toolVersion.zip"
if (-not (Test-Path -LiteralPath $zip) -or (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne $toolHash) {
    Invoke-WebRequest "https://github.com/SSLcom/CodeSignTool/releases/download/v$toolVersion/CodeSignTool-v$toolVersion.zip" -OutFile $zip
    $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
    if ($hash -ne $toolHash) {
        Remove-Item -LiteralPath $zip
        throw "The CodeSignTool $toolVersion downloaded is not the one SSL.com released: its SHA-256 is $hash."
    }
}

$tool = Join-Path ([IO.Path]::GetTempPath()) "CodeSignTool-$([Guid]::NewGuid().ToString('N'))"
Expand-Archive -LiteralPath $zip -DestinationPath $tool
try {
    foreach ($path in $paths) {
        # From the tool's folder: it reads conf/code_sign_tool.properties from the working folder, and
        # writes its log there. What Java writes to stderr is notes, such as the options it picked up,
        # which Windows PowerShell would stop at: it goes into the message below with the rest.
        Push-Location -LiteralPath $tool
        $ErrorActionPreference = 'Continue'
        try {
            $said = (& java -jar "jar/code_sign_tool-$toolVersion.jar" sign `
                    "-username=$env:ES_USERNAME" `
                    "-password=$env:ES_PASSWORD" `
                    "-credential_id=$env:ES_CREDENTIAL_ID" `
                    "-totp_secret=$env:ES_TOTP_SECRET" `
                    "-input_file_path=$path" `
                    '-override=true' 2>&1 | ForEach-Object { "$_" }) -join ' '
        }
        finally {
            $ErrorActionPreference = 'Stop'
            Pop-Location
        }

        $signature = Get-AuthenticodeSignature -LiteralPath $path
        $signer = if ($signature.SignerCertificate) { $signature.SignerCertificate.GetNameInfo('SimpleName', $false) } else { $null }
        if ($signature.Status -ne 'Valid' -or $signer -ne $publisher -or -not $signature.TimeStamperCertificate) {
            throw "$path is not signed by $publisher ($($signature.Status): $($signature.StatusMessage)). CodeSignTool said: $said"
        }

        Write-Output "Signed $path as $publisher."
    }
}
finally {
    Remove-Item -LiteralPath $tool -Recurse -Force
}
