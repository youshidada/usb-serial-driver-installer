param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'dist'))
$ErrorActionPreference = 'Stop'
$OutputDirectory = (Resolve-Path -LiteralPath $OutputDirectory).Path
$version = (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'version.json') -Encoding UTF8 -Raw | ConvertFrom-Json).version
$exe = Join-Path $OutputDirectory ('USBSerialDriverSetup-v' + $version + '.exe')
$report = Join-Path $OutputDirectory 'verification-report.txt'
$process = Start-Process -FilePath $exe -ArgumentList @('--self-test', ('"' + $report + '"')) -WindowStyle Hidden -PassThru
if (!$process.WaitForExit(60000)) { throw 'Self-test timed out; no release should be published.' }
if ($process.ExitCode -ne 0) {
    if (Test-Path -LiteralPath $report) { Get-Content -LiteralPath $report -Encoding UTF8 | Write-Output }
    throw "Self-test failed with exit code $($process.ExitCode)."
}
$reportContent = [IO.File]::ReadAllText($report)
if (!$reportContent.StartsWith('PASS') -or !$reportContent.Contains('Version: ' + $version)) { throw 'Verification report does not match the current version.' }
$actualHash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
$expectedHash = ([IO.File]::ReadAllText((Join-Path $OutputDirectory 'SHA256SUMS.txt'))).Substring(0,64)
if ($actualHash -ne $expectedHash) { throw 'Release checksum mismatch.' }
Get-Content -LiteralPath $report -Encoding UTF8
