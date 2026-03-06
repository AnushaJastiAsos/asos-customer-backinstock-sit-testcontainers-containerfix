# Build test-friendly BackInStock API Docker image from source
# This creates a local image: backinstock-api:test
#
# Prerequisites: Clone the API repository first
# git clone https://github.com/asosteam/asos-mkt-backinstock-api.git
#
# Usage:
#   .\build-test-api.ps1
#   .\build-test-api.ps1 -ApiSourcePath "C:\path\to\asos-mkt-backinstock-api"

param(
    [string]$ApiSourcePath = "C:\Users\anusha.jasti\source\repos\asos-mkt-backinstock-api"
)

$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$dockerfilePath = Join-Path $scriptDir "Dockerfile.api-test"

# Use the provided API path, or check in parent directory as fallback
if (-not (Test-Path $ApiSourcePath)) {
    $parentDir = Split-Path -Parent $scriptDir
    $fallbackPath = Join-Path $parentDir "asos-mkt-backinstock-api"
    if (Test-Path $fallbackPath) {
        $ApiSourcePath = $fallbackPath
        Write-Host "Using API source from parent directory: $ApiSourcePath" -ForegroundColor Yellow
    }
}

$apiSourcePath = $ApiSourcePath

Write-Host "Building test-friendly BackInStock API image from source..." -ForegroundColor Cyan
Write-Host ""

# Check if API source exists
if (-not (Test-Path $apiSourcePath)) {
    Write-Host "✗ API source not found at: $apiSourcePath" -ForegroundColor Red
    Write-Host ""
    Write-Host "You need to clone the API repository first:" -ForegroundColor Yellow
    Write-Host ""
    Write-Host "  cd $(Split-Path -Parent $scriptDir)" -ForegroundColor White
    Write-Host "  git clone https://github.com/asosteam/asos-mkt-backinstock-api.git" -ForegroundColor White
    Write-Host ""
    Write-Host "Note: This is a private ASOS repository. You'll need:" -ForegroundColor Yellow
    Write-Host "  - GitHub access to the asosteam organization" -ForegroundColor Yellow
    Write-Host "  - Authenticatedgit credentials (GitHub Personal Access Token)" -ForegroundColor Yellow
    Write-Host ""
    exit 1
}

Write-Host "✓ Found API source at: $apiSourcePath" -ForegroundColor Green
Write-Host ""
Write-Host "Building Docker image with authentication bypass for Test environment..." -ForegroundColor Cyan
Write-Host "This will patch Startup.cs and build the API" -ForegroundColor Yellow
Write-Host ""

# Build the image - use API directory as context so COPY ./src works
docker build -f $dockerfilePath -t backinstock-api:test $apiSourcePath

if ($LASTEXITCODE -eq 0) {
    Write-Host ""
    Write-Host "✓ Successfully built backinstock-api:test" -ForegroundColor Green
    Write-Host ""
    Write-Host "To use this image in tests:" -ForegroundColor Cyan
    Write-Host '  1. Remove USE_PREBUILT_IMAGE environment variable (if set)' -ForegroundColor White
    Write-Host '  2. Run tests: dotnet test' -ForegroundColor White
    Write-Host ""
    Write-Host "The test infrastructure will automatically detect and use backinstock-api:test" -ForegroundColor Cyan
} else {
    Write-Host ""
    Write-Host "✗ Build failed" -ForegroundColor Red
    Write-Host ""
    Write-Host "Common issues:" -ForegroundColor Yellow
    Write-Host "  - Missing private NuGet package access" -ForegroundColor Yellow
    Write-Host "  - API source code incompatibility" -ForegroundColor Yellow
    Write-Host "  - Docker build environment issues" -ForegroundColor Yellow
    exit 1
}
