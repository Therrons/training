<#
.SYNOPSIS
    Starts the local Docker stack and prepares Sealed Secrets on the Rancher Desktop cluster.

.DESCRIPTION
    Run this from PowerShell on your Windows machine, from the repository root:
        .\scripts\up-local.ps1

    1. Starts the Docker Compose stack (scripts\docker-compose.traefik.postgresql.yml). Skip with -SkipCompose.
    2. Checks that kubectl points at the rancher-desktop context, so nothing is applied to another cluster.
    3. Installs the Sealed Secrets controller in kube-system if it is missing.
    4. Creates the fraud-poc-api-secrets Secret (as a SealedSecret) if it is missing. See create-sealed-secrets.ps1.

    Every step checks first, so the script is safe to run again.
#>

param(
    # Skip starting this repo's Compose stack, e.g. when another stack already uses the same containers and ports.
    [switch]$SkipCompose
)

$ErrorActionPreference = 'Continue'   # native tools write status to stderr; exit codes are checked explicitly below

$repoRoot        = Split-Path -Parent $PSScriptRoot
Set-Location $repoRoot

$composeFile         = Join-Path $PSScriptRoot 'docker-compose.traefik.postgresql.yml'
$composeEnvFile      = Join-Path $PSScriptRoot '.env'
$requiredContext     = 'rancher-desktop'
$appNamespace        = 'fraud-poc-api'
$appSecretName       = 'fraud-poc-api-secrets'
$sealedNamespace     = 'kube-system'
$sealedReleaseName   = 'sealed-secrets'
$sealedControllerName = 'sealed-secrets-controller'

function Assert-Success {
    param([string]$Step)
    if ($LASTEXITCODE -ne 0) {
        throw "$Step failed with exit code $LASTEXITCODE."
    }
}

# 1. Docker Compose stack (skipped with -SkipCompose)
if ($SkipCompose) {
    Write-Host "Skipping Docker Compose stack (-SkipCompose)." -ForegroundColor Yellow
}
else {
    # Postgres and Kafka credentials: read from scripts\.env when it exists. Otherwise prompt for them and keep them
    # only in this process's environment (removed again below). They must match the DB and Kafka values you
    # later enter in create-sealed-secrets.ps1, because the app logs in with those values.
    $envFileArgs = @()
    $promptedNames = @()
    if (Test-Path $composeEnvFile) {
        $envFileArgs = @('--env-file', $composeEnvFile)
    }
    else {
        Write-Host "No $composeEnvFile found. Enter the local credentials for Postgres and Kafka." -ForegroundColor Yellow
        if (-not $env:POSTGRES_USER) {
            $env:POSTGRES_USER = Read-Host 'Postgres username'
            $promptedNames += 'POSTGRES_USER'
        }
        if (-not $env:POSTGRES_PASSWORD) {
            $securePg = Read-Host 'Postgres password' -AsSecureString
            $bstrPg = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($securePg)
            try { $env:POSTGRES_PASSWORD = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstrPg) }
            finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstrPg) }
            $promptedNames += 'POSTGRES_PASSWORD'
        }
        if (-not $env:KAFKA_USER) {
            $env:KAFKA_USER = Read-Host 'Kafka username'
            $promptedNames += 'KAFKA_USER'
        }
        if (-not $env:KAFKA_PASSWORD) {
            $secureKafka = Read-Host 'Kafka password' -AsSecureString
            $bstrKafka = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secureKafka)
            try { $env:KAFKA_PASSWORD = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstrKafka) }
            finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstrKafka) }
            $promptedNames += 'KAFKA_PASSWORD'
        }
    }

    # Prefer the 'docker compose' plugin; fall back to the standalone docker-compose binary when the plugin is missing.
    docker compose version *> $null
    $useComposePlugin = ($LASTEXITCODE -eq 0)
    $composeArgs = @('-f', $composeFile, '--project-directory', $repoRoot) + $envFileArgs + @('up', '-d')

    try {
        Write-Host "Starting Docker Compose stack..." -ForegroundColor Cyan
        if ($useComposePlugin) { docker compose @composeArgs }
        else { docker-compose @composeArgs }
        Assert-Success 'docker compose up'
    }
    finally {
        foreach ($name in $promptedNames) {
            Remove-Item "Env:$name" -ErrorAction SilentlyContinue
        }
    }
}

# 2. Safety check: only operate on the local Rancher Desktop cluster
$currentContext = kubectl config current-context
Assert-Success 'kubectl config current-context'
if ($currentContext -ne $requiredContext) {
    throw "kubectl is pointing at '$currentContext', not '$requiredContext'. Switch with: kubectl config use-context $requiredContext"
}
Write-Host "Using Kubernetes context '$currentContext'." -ForegroundColor Cyan

# 3. Sealed Secrets controller (install only if missing)
helm status $sealedReleaseName -n $sealedNamespace *> $null
if ($LASTEXITCODE -ne 0) {
    Write-Host "Installing Sealed Secrets controller..." -ForegroundColor Cyan
    helm repo add sealed-secrets https://bitnami-labs.github.io/sealed-secrets --force-update
    Assert-Success 'helm repo add'
    helm repo update sealed-secrets
    Assert-Success 'helm repo update'
    # fullnameOverride gives the controller a fixed name, which kubeseal needs (see create-sealed-secrets.ps1)
    helm install $sealedReleaseName sealed-secrets/sealed-secrets -n $sealedNamespace `
        --set fullnameOverride=$sealedControllerName --wait --timeout 5m
    Assert-Success 'helm install sealed-secrets'
}
else {
    Write-Host "Sealed Secrets controller already installed, skipping." -ForegroundColor Green
}

# 4. Application secret (create only if missing)
kubectl get secret $appSecretName -n $appNamespace *> $null
if ($LASTEXITCODE -ne 0) {
    & (Join-Path $PSScriptRoot 'create-sealed-secrets.ps1')
    Assert-Success 'create-sealed-secrets.ps1'
}
else {
    Write-Host "Secret '$appSecretName' already exists in '$appNamespace', skipping." -ForegroundColor Green
}

Write-Host "Local stack and Sealed Secrets setup complete." -ForegroundColor Green
