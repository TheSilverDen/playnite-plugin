param(
    [Parameter(Mandatory = $true)]
    [string]$OutputDirectory
)

$version = "v2.3.0"
$assetName = "sigil-v2.3.0-windows-x86_64.zip"
$assetUrl = "https://github.com/rommapp/argosy-sigil/releases/download/$version/$assetName"
$expectedSha256 = "08b6766ab1185c5a73664b882952118a880439460b28d231878dfd1ab1af0b08"
$download = Join-Path $env:RUNNER_TEMP $assetName
$extract = Join-Path $env:RUNNER_TEMP "argosy-sigil-$version"

Invoke-WebRequest -Uri $assetUrl -OutFile $download
$actualSha256 = (Get-FileHash -LiteralPath $download -Algorithm SHA256).Hash.ToLowerInvariant()
if ($actualSha256 -ne $expectedSha256) {
    throw "argosy-sigil archive hash mismatch: expected $expectedSha256, got $actualSha256"
}

if (Test-Path -LiteralPath $extract) {
    Remove-Item -LiteralPath $extract -Recurse -Force
}
Expand-Archive -LiteralPath $download -DestinationPath $extract
$sigilExe = Get-ChildItem -LiteralPath $extract -Filter "sigil.exe" -File -Recurse | Select-Object -First 1
if ($null -eq $sigilExe) {
    throw "sigil.exe was not found in the pinned argosy-sigil release archive."
}

$destination = Join-Path $OutputDirectory "sigil"
New-Item -ItemType Directory -Force -Path $destination | Out-Null
Copy-Item -Path (Join-Path $sigilExe.DirectoryName "*") -Destination $destination -Recurse -Force
Copy-Item -LiteralPath ".\ThirdParty\Sigil\LICENSE-MPL-2.0.txt" -Destination $destination -Force
Copy-Item -LiteralPath ".\ThirdParty\Sigil\NOTICE.md" -Destination $destination -Force

if (-not (Test-Path -LiteralPath (Join-Path $destination "sigil.exe"))) {
    throw "sigil.exe was not staged next to the Playnite plugin."
}
