param(
    [Parameter(Mandatory = $true)]
    [string] $FilePath
)

$ErrorActionPreference = 'Stop'
$resolvedPath = (Resolve-Path -LiteralPath $FilePath).Path
$signature = Get-AuthenticodeSignature -FilePath $resolvedPath

if ($signature.Status -ne [System.Management.Automation.SignatureStatus]::Valid) {
    throw "Release verification failed: Authenticode status is $($signature.Status)."
}

$hash = Get-FileHash -LiteralPath $resolvedPath -Algorithm SHA256
[pscustomobject]@{
    Path = $resolvedPath
    Signer = $signature.SignerCertificate.Subject
    Thumbprint = $signature.SignerCertificate.Thumbprint
    Sha256 = $hash.Hash
}
