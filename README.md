# ASOS Customer BackInStock - System Integration Tests (SIT) - Testcontainers

This repository provides **fully containerized, environment-independent** system integration tests for the BackInStock API.

The tests run **short-lived** containers for all infrastructure dependencies:
- **Cosmos DB Emulator**: Document database for customer variant subscriptions
- **WireMock**: HTTP stubbing for all external API dependencies
- **BackInStock API**: The application under test (from pre-built Docker image)

## Key Features
✅ **Environment-Independent**: Tests run anywhere without external dependencies  
✅ **Fully Isolated**: All infrastructure containerized and ephemeral  
✅ **Fast Feedback**: No need to deploy to test environments  
✅ **CI/CD Ready**: Pipeline-friendly with Azure DevOps integration

## Prerequisites
- **Docker** engine running (Docker Desktop / Rancher Desktop)
- **.NET SDK 8.x** (pinned to 8.0.417 via `global.json`)
- **~6GB RAM available** for containers (Cosmos DB emulator is memory-intensive)
- Access to required NuGet feeds (Azure DevOps Artifacts)

## Running Tests Locally

### Quick Start
```powershell
cd src
dotnet test
```

### Container Startup Timeline
First test run will download container images (~5GB total):
- **Cosmos DB Emulator**: ~4GB, starts in 60-90 seconds ⚠️
- WireMock: ~200MB, starts in 1-2 seconds  
- BackInStock API: Varies by image size

Subsequent runs are faster (images cached).

### Expected Test Duration
- **First run**: ~2-3 minutes (image pull + Cosmos DB initialization)
- **Subsequent runs**: ~1.5-2 minutes (Cosmos DB startup is the bottleneck)

## Environment Variables

- **`USE_PREBUILT_IMAGE`**: `true` to use pre-built `backinstock-api:latest` image. Defaults to auto-detect (uses `backinstock-api:test` if available).
- **`BIS_API_BASE_URL`**: Optional. When set (e.g., `https://api.asosservices.com`), tests call this external URL instead of starting a local API container.
- **`KEEP_CONTAINERS`**: `true` to keep containers running after tests for debugging.

## Test Image for Full Endpoint Testing

The pre-built `backinstock-api:latest` image requires production authentication. For full endpoint testing without authentication:

1. **Option 1 (Recommended)**: Request `backinstock-api:test` image from the BackInStock API team (see [docker/README.md](docker/README.md))
2. **Option 2**: Build from source (requires ASOS internal NuGet access)

The test infrastructure automatically detects and uses `backinstock-api:test` when available.

## Current Test Coverage

✅ **API Container Healthcheck** - Validates infrastructure (Cosmos DB, WireMock, API container networking)  
⏳ **Full API Endpoints** - Requires `backinstock-api:test` image

## Troubleshooting

**Cosmos DB Emulator**:
- The Linux emulator can be slow to start (60-90s). This is expected.
- Tests include retry logic with increased timeouts (10 retries, 30s delay)
- SSL validation is disabled for the emulator endpoint (safe for test environments)
- Ensure Docker has at least 6GB RAM allocated

**Service Bus**: 
- Service Bus is **disabled** for containerized tests (emulator doesn't support container-to-container networking)
- All Service Bus Azure WebJobs functions are disabled via environment variables
- Circuit breaker prevents connection attempts

## Architecture

Tests use **Reqnroll** (BDD framework) with **xUnit** as the test runner. Container infrastructure is managed via **Testcontainers for .NET**.

**Key classes**:
- `TestContainersFixture`: Manages container lifecycle
- `ApiContainerBuilder`: Configures and starts BackInStock API container
- `CosmosDbContainerBuilder`: Configures Cosmos DB emulator with retry logic
- `WireMockContainerBuilder`: Sets up HTTP stubs for external dependencies
