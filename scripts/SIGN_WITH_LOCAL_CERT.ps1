# Optional: sign an already built EXE with an existing Code Signing certificate in CurrentUser\My.
# A self-signed signature DOES NOT guarantee Smart App Control will allow this EXE.
$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot '..\publish\NetworkManagerDesktop.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw "Build the EXE first: $exe" }
$certs = @(Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert | Where-Object { $_.HasPrivateKey -and $_.NotAfter -gt (Get-Date) })
if ($certs.Count -eq 0) { throw 'No usable CodeSigningCert with private key in CurrentUser\My.' }
$certs | ForEach-Object { Write-Host ($_.Thumbprint + '  ' + $_.Subject + '  expires ' + $_.NotAfter) }
$thumb = Read-Host 'Enter the FULL thumbprint of YOUR signing certificate (nothing is uploaded)'
$selected = @($certs | Where-Object { $_.Thumbprint -eq ($thumb -replace '\s','') })
if ($selected.Count -ne 1) { throw 'Choose one exact existing thumbprint.' }
$result = Set-AuthenticodeSignature -LiteralPath $exe -Certificate $selected[0] -HashAlgorithm SHA256
$result | Format-List Status,StatusMessage,SignerCertificate
Write-Host 'Note: a self-signed cert is not necessarily trusted by Windows or Smart App Control.'
