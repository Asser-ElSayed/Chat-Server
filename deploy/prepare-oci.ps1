# Run as your normal Windows user from this repository.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$work = Join-Path $root '.work'
$keys = Join-Path $HOME '.ssh'
New-Item -ItemType Directory -Force -Path $work,$keys | Out-Null

function Get-RelayPublicKey([string]$Name) {
    $file = Join-Path $keys $Name
    if (!(Test-Path -LiteralPath $file)) {
        if (Test-Path -LiteralPath "$file.pub") { throw "Orphaned public key at $file.pub" }
        # Windows PowerShell 5 requires a literal quoted empty argument.
        if ($PSVersionTable.PSVersion.Major -lt 7) {
            ssh-keygen -q -t ed25519 -N '""' -f $file
        } else {
            ssh-keygen -q -t ed25519 -N '' -f $file
        }
        if ($LASTEXITCODE) { throw "Failed to generate $Name" }
    }
    $fields = (Get-Content -Raw -LiteralPath "$file.pub").Trim() -split '\s+'
    if ($fields[0] -ne 'ssh-ed25519') { throw "Unexpected key type for $Name" }
    return "$($fields[0]) $($fields[1])"
}

$admin = Get-RelayPublicKey 'relay-oci-admin'
$deployment = Get-RelayPublicKey 'relay-oci-deploy'
if ($admin -eq $deployment) { throw 'Use distinct administrator and deployment keys.' }
$source = Join-Path $PSScriptRoot 'oci'
$staging = Join-Path $work 'relay-stack'
New-Item -ItemType Directory -Force -Path $staging | Out-Null
$main = [IO.File]::ReadAllText((Join-Path $source 'main.tf'))
$main = $main.Replace('variable "ssh_public_key" {', "variable `"ssh_public_key`" {`n  default = `"$admin`"")
$main = $main.Replace('variable "deploy_public_key" {', "variable `"deploy_public_key`" {`n  default = `"$deployment`"")
[IO.File]::WriteAllText((Join-Path $staging 'main.tf'), $main)
Copy-Item -LiteralPath (Join-Path $source 'bootstrap.yaml') -Destination $staging
Copy-Item -LiteralPath (Join-Path $source '.terraform.lock.hcl') -Destination $staging
$archive = Join-Path $work 'relay-oci.zip'
Compress-Archive -LiteralPath "$staging/main.tf","$staging/bootstrap.yaml","$staging/.terraform.lock.hcl" -DestinationPath $archive -Force
Write-Output "OCI Resource Manager stack with public keys only: $archive"
Write-Output "Keep the two private keys in $keys private."
