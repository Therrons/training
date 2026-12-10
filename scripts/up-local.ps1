<#
.SYNOPSIS
    Starts the local Docker stack and prepares External Secrets Operator on the Rancher Desktop cluster.

.DESCRIPTION
    Run this from PowerShell on your Windows machine, from the repository root:
        .\scripts\up-local.ps1

    1. Starts the Docker Compose stack (scripts\docker-compose.traefik.postgresql.yml). Skip with -SkipCompose.
    2. Checks that kubectl points at the rancher-desktop context, so nothing is applied to another cluster.
    3. Installs the External Secrets Operator if it is missing.
    4. Creates the aws-credentials secret if it is missing. The AWS key is taken from the
       AWS_ACCESS_KEY_ID / AWS_SECRET_ACCESS_KEY environment variables if set, otherwise you are prompted.
    5. Applies the ClusterSecretStore from deploy/local/aws-secretstore.yaml.

    Every step checks first, so the script is safe to run again.
#>

param(
    # Skip starting this repo's Compose stack, e.g. when another stack already uses the same containers and ports.
    [switch]$SkipCompose
)

$ErrorActionPreference = 'Continue'   # native tools write status to stderr; exit codes are checked explicitly below

$repoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $repoRoot

$composeFile      = Join-Path $PSScriptRoot 'docker-compose.traefik.postgresql.yml'
$composeEnvFile   = Join-Path $PSScriptRoot '.env'
$requiredContext  = 'rancher-desktop'
$esoNamespace     = 'external-secrets'
$esoChartVersion  = '2.15.0'
$awsSecretName    = 'aws-credentials'
$secretStoreFile  = 'deploy/local/aws-secretstore.yaml'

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
    # Postgres credentials: read from scripts\.env when it exists. Otherwise prompt for them and keep them
    # only in this process's environment (removed again below). They must match the DB_USERNAME and
    # DB_PASSWORD in the fraud_poc_secrets AWS secret, because the app logs in with those values.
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

# 3. External Secrets Operator (install only if missing)
helm status external-secrets -n $esoNamespace *> $null
if ($LASTEXITCODE -ne 0) {
    Write-Host "Installing External Secrets Operator $esoChartVersion..." -ForegroundColor Cyan
    helm repo add external-secrets https://charts.external-secrets.io --force-update
    Assert-Success 'helm repo add'
    helm repo update external-secrets
    Assert-Success 'helm repo update'
    helm install external-secrets external-secrets/external-secrets --version $esoChartVersion `
        -n $esoNamespace --create-namespace --set installCRDs=true --wait --timeout 5m
    Assert-Success 'helm install external-secrets'
}
else {
    Write-Host "External Secrets Operator already installed, skipping." -ForegroundColor Green
}

# 4. AWS credentials secret (create only if missing)
kubectl get secret $awsSecretName -n $esoNamespace *> $null
if ($LASTEXITCODE -ne 0) {
    Write-Host "Creating secret '$awsSecretName' in namespace '$esoNamespace'..." -ForegroundColor Cyan

    $accessKeyId = $env:AWS_ACCESS_KEY_ID
    if (-not $accessKeyId) {
        $accessKeyId = Read-Host 'AWS access key ID'
    }

    $secretAccessKey = $env:AWS_SECRET_ACCESS_KEY
    if (-not $secretAccessKey) {
        $secure = Read-Host 'AWS secret access key' -AsSecureString
        $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
        try { $secretAccessKey = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr) }
        finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
    }

    if ([string]::IsNullOrWhiteSpace($accessKeyId) -or [string]::IsNullOrWhiteSpace($secretAccessKey)) {
        throw 'AWS access key ID and secret access key are both required.'
    }

    kubectl get namespace $esoNamespace *> $null
    if ($LASTEXITCODE -ne 0) {
        kubectl create namespace $esoNamespace
        Assert-Success 'kubectl create namespace'
    }

    kubectl create secret generic $awsSecretName -n $esoNamespace `
        --from-literal=access-key-id=$accessKeyId `
        --from-literal=secret-access-key=$secretAccessKey
    Assert-Success 'kubectl create secret'

    $secretAccessKey = $null
}
else {
    Write-Host "Secret '$awsSecretName' already exists, skipping." -ForegroundColor Green
}

# 5. ClusterSecretStore (safe to re-run)
Write-Host "Applying ClusterSecretStore..." -ForegroundColor Cyan
kubectl apply -f $secretStoreFile
Assert-Success 'kubectl apply secretstore'

Write-Host "Local stack and External Secrets setup complete." -ForegroundColor Green
