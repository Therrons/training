<#
.SYNOPSIS
    Creates the fraud-poc-api-secrets Kubernetes Secret on the Rancher Desktop cluster, sealed with Sealed Secrets.

.DESCRIPTION
    Run this from PowerShell on your Windows machine, from the repository root:
        .\scripts\create-sealed-secrets.ps1

    1. Checks that kubectl points at the rancher-desktop context, so nothing is applied to another cluster.
    2. Checks that kubeseal is installed and that the Sealed Secrets controller is running.
    3. Prompts for the database, Kafka and API credentials. Passwords are typed as secure input.
    4. Generates JWT_SECRET with a cryptographic random generator (unless you pass -JwtSecret).
    5. Encrypts the Secret with kubeseal. Only the cluster's controller can decrypt it.
    6. Writes deploy\local\sealed-secret.yaml (git-ignored) and applies it to the cluster.

    The sealed file only works on the cluster it was sealed for. Every machine runs this script once.
#>

param(
    [string]$Namespace           = 'fraud-poc-api',
    [string]$SecretName          = 'fraud-poc-api-secrets',
    [string]$ControllerName      = 'sealed-secrets-controller',
    [string]$ControllerNamespace = 'kube-system',
    # Optional. Leave empty to generate a random JWT key.
    [string]$JwtSecret           = ''
)

$ErrorActionPreference = 'Continue'   # native tools write status to stderr; exit codes are checked explicitly below

$repoRoot        = Split-Path -Parent $PSScriptRoot
Set-Location $repoRoot
$requiredContext = 'rancher-desktop'
$outputDir       = Join-Path $repoRoot 'deploy\local'
$outputFile      = Join-Path $outputDir 'sealed-secret.yaml'

function Assert-Success {
    param([string]$Step)
    if ($LASTEXITCODE -ne 0) {
        throw "$Step failed with exit code $LASTEXITCODE."
    }
}

function Read-SecretText {
    param([string]$Prompt)
    $secure = Read-Host $Prompt -AsSecureString
    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try { $plain = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
    if ([string]::IsNullOrWhiteSpace($plain)) { throw "$Prompt is required." }
    return $plain
}

# 1. Safety check: only operate on the local Rancher Desktop cluster
$currentContext = kubectl config current-context
Assert-Success 'kubectl config current-context'
if ($currentContext -ne $requiredContext) {
    throw "kubectl is pointing at '$currentContext', not '$requiredContext'. Switch with: kubectl config use-context $requiredContext"
}
Write-Host "Using Kubernetes context '$currentContext'." -ForegroundColor Cyan

# 2. Tools and controller
# kubeseal is looked for in tools\ first (kept with the repo), then on the PATH.
$kubesealExe = Join-Path $repoRoot 'tools\kubeseal.exe'
if (-not (Test-Path $kubesealExe)) {
    $kubesealCommand = Get-Command kubeseal -ErrorAction SilentlyContinue
    if (-not $kubesealCommand) {
        throw "kubeseal was not found. Place kubeseal.exe in the tools folder (download from https://github.com/bitnami-labs/sealed-secrets/releases) or add it to your PATH."
    }
    $kubesealExe = $kubesealCommand.Source
}
Write-Host "Using kubeseal at $kubesealExe" -ForegroundColor Gray

kubectl get deployment $ControllerName -n $ControllerNamespace *> $null
if ($LASTEXITCODE -ne 0) {
    throw "The Sealed Secrets controller '$ControllerName' was not found in namespace '$ControllerNamespace'. Run .\scripts\up-local.ps1 first."
}

kubectl get namespace $Namespace *> $null
if ($LASTEXITCODE -ne 0) {
    kubectl create namespace $Namespace
    Assert-Success 'kubectl create namespace'
}

# 3. Credentials (typed by you, never stored in the repo)
Write-Host ""
Write-Host "Enter the credentials the API uses. The database and Kafka values must match the users created by the Docker stack (scripts\.env)." -ForegroundColor Yellow
$dbUsername     = Read-Host 'DB username'
$dbPassword     = Read-SecretText 'DB password'
$kafkaUsername  = Read-Host 'Kafka username'
$kafkaPassword  = Read-SecretText 'Kafka password'
$apiUsername    = Read-Host 'API username (policy:username form)'
$apiPassword    = Read-SecretText 'API password'

# 4. JWT key
if ([string]::IsNullOrWhiteSpace($JwtSecret)) {
    $bytes = New-Object byte[] 48
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    $JwtSecret = [Convert]::ToBase64String($bytes)
    Write-Host "Generated a random JWT_SECRET." -ForegroundColor Green
}

# 5. Build the Secret and seal it. JSON is passed on stdin, so no secret value appears on a command line.
$manifest = [ordered]@{
    apiVersion = 'v1'
    kind       = 'Secret'
    metadata   = [ordered]@{ name = $SecretName; namespace = $Namespace }
    type       = 'Opaque'
    stringData = [ordered]@{
        DB_USERNAME    = $dbUsername
        DB_PASSWORD    = $dbPassword
        KAFKA_USER     = $kafkaUsername
        KAFKA_PASSWORD = $kafkaPassword
        API_USERNAME   = $apiUsername
        API_PASSWORD   = $apiPassword
        JWT_SECRET     = $JwtSecret
    }
}

Write-Host "Sealing secret '$SecretName' for namespace '$Namespace'..." -ForegroundColor Cyan
$sealed = ($manifest | ConvertTo-Json -Depth 5) | & $kubesealExe --controller-name $ControllerName --controller-namespace $ControllerNamespace --format yaml
Assert-Success 'kubeseal'

# Drop the plain values from memory as soon as they are sealed
$dbPassword = $null; $kafkaPassword = $null; $apiPassword = $null; $JwtSecret = $null; $manifest = $null

New-Item -ItemType Directory -Path $outputDir -Force | Out-Null
Set-Content -Path $outputFile -Value ($sealed | Out-String) -Encoding utf8

# 6. Apply to the cluster (safe to re-run; it replaces the previous SealedSecret)
kubectl apply -f $outputFile
Assert-Success 'kubectl apply sealed secret'

Write-Host "Sealed secret '$SecretName' applied to namespace '$Namespace'." -ForegroundColor Green
Write-Host "Saved to $outputFile (git-ignored). deploy-https.ps1 re-applies it after a namespace reset." -ForegroundColor Gray
