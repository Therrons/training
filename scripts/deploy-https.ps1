# Production-Ready HTTPS Deployment Script (PowerShell)
# Deploys fraud-poc-api to the Rancher Desktop K8s cluster with a self-signed certificate.
# Credentials come from the SealedSecret created by create-sealed-secrets.ps1 (no cloud access needed).

param(
    [string]$Namespace = "fraud-poc-api",
    [string]$AppName = "fraud-poc-api",
    [string]$SealedSecretFile = "deploy\local\sealed-secret.yaml",
    # Image name without tag. Must match the repository in the chart values.
    [string]$ImageRepository = "therrons982/fraud-poc-api",
    # Optional. If empty, a version is generated: <yyyyMMdd-HHmmss>-<git short SHA>
    [string]$ImageTag = "",
    # Push the built image to the registry (Docker Hub). Needs `docker login` first. Off by default.
    [switch]$Push
)

# The script lives in scripts\, but the certs, charts and values paths below are relative to the repo root
$repoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $repoRoot

Write-Host ""
Write-Host "==========================================" -ForegroundColor Cyan
Write-Host "HTTPS Deployment - Production Ready" -ForegroundColor Cyan
Write-Host "Credentials from Sealed Secrets" -ForegroundColor Cyan
Write-Host "==========================================" -ForegroundColor Cyan
Write-Host ""

# Check prerequisites
Write-Host "Step 1: Checking prerequisites..." -ForegroundColor Blue

if (-not (Test-Path "certs\localhost.crt") -or -not (Test-Path "certs\localhost.key")) {
    Write-Host "ERROR: Certificate files not found!" -ForegroundColor Red
    exit 1
}
Write-Host "  OK: Certificate files found" -ForegroundColor Green

if (-not (Get-Command kubectl -ErrorAction SilentlyContinue)) {
    Write-Host "ERROR: kubectl not found" -ForegroundColor Red
    exit 1
}
Write-Host "  OK: kubectl found" -ForegroundColor Green

if (-not (Get-Command helm -ErrorAction SilentlyContinue)) {
    Write-Host "ERROR: helm not found" -ForegroundColor Red
    exit 1
}
Write-Host "  OK: helm found" -ForegroundColor Green

if (-not (Test-Path $SealedSecretFile)) {
    Write-Host "ERROR: $SealedSecretFile not found." -ForegroundColor Red
    Write-Host "Run .\scripts\create-sealed-secrets.ps1 first to create the application secret." -ForegroundColor Yellow
    exit 1
}
Write-Host "  OK: Sealed secret file found" -ForegroundColor Green

if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
    Write-Host "ERROR: docker not found" -ForegroundColor Red
    exit 1
}
Write-Host "  OK: docker found" -ForegroundColor Green

Write-Host ""

# Build the API image with a unique, pinned version tag (no 'latest')
Write-Host "Step 1b: Building API image..." -ForegroundColor Blue

if ([string]::IsNullOrWhiteSpace($ImageTag)) {
    $sha = (git rev-parse --short HEAD 2>$null)
    if (-not $sha) { $sha = "nogit" }
    $ImageTag = "$(Get-Date -Format 'yyyyMMdd-HHmmss')-$sha"
}
$imageRef = "${ImageRepository}:${ImageTag}"

docker build -t $imageRef . | Out-Null
if ($LASTEXITCODE -ne 0) {
    Write-Host "ERROR: docker build failed for $imageRef" -ForegroundColor Red
    exit 1
}
Write-Host "  OK: Built $imageRef" -ForegroundColor Green

if ($Push) {
    docker push $imageRef
    if ($LASTEXITCODE -ne 0) {
        Write-Host "ERROR: docker push failed for $imageRef (run 'docker login' first)" -ForegroundColor Red
        exit 1
    }
    Write-Host "  OK: Pushed $imageRef" -ForegroundColor Green
}

Write-Host ""

# Clean up existing deployment
Write-Host "Step 2: Cleaning up existing deployment..." -ForegroundColor Blue

kubectl delete namespace $Namespace 2>$null | Out-Null
Start-Sleep -Seconds 3

Write-Host "  OK: Namespace cleaned" -ForegroundColor Green
Write-Host ""

# Deploy with Helm (the namespace is created by the chart; the secret is applied after it)
Write-Host "Step 3: Deploying with Helm..." -ForegroundColor Blue

try {
    # Pinned tag from Step 1b. IfNotPresent: use the image built on this PC unless it is missing locally.
    helm upgrade --install $AppName ./charts -f charts/values-localhost-https.yaml `
        --set image.repository=$ImageRepository `
        --set image.tag=$ImageTag `
        --set image.pullPolicy=IfNotPresent `
        --create-namespace -n $Namespace | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "helm exited with code $LASTEXITCODE" }
    Write-Host "  OK: Helm deployment completed" -ForegroundColor Green
}
catch {
    Write-Host "ERROR: Helm deployment failed" -ForegroundColor Red
    Write-Host $_.Exception.Message
    exit 1
}

Write-Host ""

# Re-apply the sealed secret. Deleting the namespace removed the previous copy.
Write-Host "Step 4: Applying sealed secret..." -ForegroundColor Blue

kubectl apply -n $Namespace -f $SealedSecretFile | Out-Null
if ($LASTEXITCODE -ne 0) {
    Write-Host "ERROR: Could not apply $SealedSecretFile" -ForegroundColor Red
    Write-Host "If the cluster was rebuilt, the sealed file belongs to the old cluster. Run .\scripts\create-sealed-secrets.ps1 again." -ForegroundColor Yellow
    exit 1
}
Write-Host "  OK: Sealed secret applied" -ForegroundColor Green

Write-Host ""

# Create TLS secret
Write-Host "Step 5: Creating TLS secret..." -ForegroundColor Blue

kubectl create secret tls "${AppName}-tls" --cert="certs\localhost.crt" --key="certs\localhost.key" -n $Namespace | Out-Null
if ($LASTEXITCODE -ne 0) {
    Write-Host "ERROR: Failed to create TLS secret" -ForegroundColor Red
    exit 1
}
Write-Host "  OK: TLS secret created" -ForegroundColor Green

Write-Host ""

# Restart deployment so the pods read the secret
Write-Host "Step 6: Restarting deployment..." -ForegroundColor Blue

kubectl rollout restart deployment/$AppName -n $Namespace | Out-Null
if ($LASTEXITCODE -ne 0) {
    Write-Host "ERROR: Failed to restart deployment" -ForegroundColor Red
    exit 1
}
Write-Host "  OK: Deployment restarted" -ForegroundColor Green

Write-Host ""

# Wait for deployment
Write-Host "Step 7: Waiting for deployment (max 5 minutes)..." -ForegroundColor Blue

kubectl rollout status deployment/$AppName -n $Namespace --timeout=5m | Out-Null
if ($LASTEXITCODE -eq 0) {
    Write-Host "  OK: Deployment ready" -ForegroundColor Green
}
else {
    Write-Host "  WARNING: Deployment check timed out" -ForegroundColor Yellow
}

Write-Host ""

# Verify deployment
Write-Host "Step 8: Verifying deployment..." -ForegroundColor Blue
Write-Host ""
Write-Host "Resources in namespace:" -ForegroundColor Cyan
kubectl get all -n $Namespace

Write-Host ""
Write-Host "==========================================" -ForegroundColor Green
Write-Host "DEPLOYMENT SUCCESSFUL!" -ForegroundColor Green
Write-Host "==========================================" -ForegroundColor Green
Write-Host ""

Write-Host "Next steps:" -ForegroundColor Cyan
Write-Host "1. Port-forward: kubectl port-forward -n $Namespace svc/$AppName 8443:443"
Write-Host "2. Test API: curl -k https://localhost:8443/health/readiness"
Write-Host "3. View logs: kubectl logs -f deployment/$AppName -n $Namespace"
Write-Host ""
