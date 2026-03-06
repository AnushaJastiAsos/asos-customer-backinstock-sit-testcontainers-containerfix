# Contributing to BackInStock SIT Tests

This document provides guidelines for contributing to the BackInStock System Integration Tests (SIT) project.

## Development Environment Setup

### Prerequisites

- Docker Desktop or Rancher Desktop with Docker engine running
- .NET SDK 8.x (version specified in `global.json`)
- Access to Azure DevOps NuGet feeds (for restore)
- Visual Studio 2022, VS Code, or Rider (recommended IDEs)

### Getting Started

1. **Clone the repository**
   ```bash
   git clone <repository-url>
   cd asos-customer-backinstock-sit-testcontainers
   ```

2. **Restore dependencies**
   ```bash
   dotnet restore --interactive
   ```

3. **Build the project**
   ```bash
   dotnet build
   ```

4. **Run tests locally**
   ```bash
   dotnet test
   ```

## Project Structure

```
├── src/
│   ├── Features/              # Reqnroll feature files (Gherkin scenarios)
│   ├── StepDefinitions/       # Step definition implementations
│   ├── Infrastructure/        # Testcontainers setup and configuration
│   │   └── Containers/        # Container builders (API, ServiceBus, WireMock)
│   ├── Fixtures/              # Test fixtures and helpers
│   └── Hooks/                 # Reqnroll hooks (before/after test run)
├── Pipelines/                 # Azure DevOps pipeline definitions
└── scripts/                   # Build and utility scripts
```

## Writing Tests

### Adding New Scenarios

1. **Create or update a feature file** in `src/Features/`
   - Use Gherkin syntax (Given/When/Then)
   - Tag scenarios appropriately (e.g., `@requires-api`, `@requires-customer-token`)

2. **Implement step definitions** in `src/StepDefinitions/`
   - Follow existing naming conventions
   - Reuse existing steps where possible
   - Use FluentAssertions for assertions

3. **Run tests to verify**
   ```bash
   dotnet test --filter "Name~YourScenarioName"
   ```

### Test Tags

- `@requires-api`: Scenario requires the BackInStock API container to be running
- `@requires-customer-token`: Scenario requires a valid customer JWT token
- `@readiness`: Basic infrastructure readiness checks

## Container Modes

### Local Development (Build Locally)

```bash
$env:USE_PREBUILT_IMAGE="false"
$env:PAT="<your-azure-devops-pat>"
dotnet test
```

### Using Pre-built Images (ACR)

```bash
$env:USE_PREBUILT_IMAGE="true"
$env:BIS_API_IMAGE="<registry>.azurecr.io/<image>:<tag>"
dotnet test
```

### External API Testing

```bash
$env:BIS_API_BASE_URL="https://api.asosservices.com"
dotnet test
```

## Environment Variables

| Variable | Description | Default |
|----------|-------------|---------|
| `USE_PREBUILT_IMAGE` | Use pre-built image vs build locally | `false` (local), `true` (CI) |
| `BIS_API_IMAGE` | Docker image for BackInStock API | `backinstock-api:latest` |
| `BIS_API_BASE_URL` | External API URL (skips container) | (none) |
| `BIS_CUSTOMER_BEARER_TOKEN` | Customer JWT for auth | (acquired at runtime) |
| `BIS_SIT_VERBOSE` | Enable verbose logging | `true` |
| `BIS_SIT_DEFAULT_TIMEOUT` | Default timeout in seconds | `60` |
| `KEEP_CONTAINERS` | Keep containers running after tests | `false` |
| `PAT` | Azure DevOps PAT for local builds | (required for local builds) |

## Code Standards

### C# Conventions

- Follow existing code style and formatting
- Use meaningful variable and method names
- Add XML comments for public APIs
- Keep methods focused and small

### Testing Conventions

- One scenario per user journey
- Use descriptive scenario names
- Keep step definitions reusable
- Clean up test data in appropriate hooks

## Debugging

### View Container Logs

Set `KEEP_CONTAINERS=true` to prevent cleanup:

```bash
$env:KEEP_CONTAINERS="true"
dotNet test
```

Then inspect logs:
```bash
docker logs <container-id>
docker exec -it <container-id> /bin/sh
```

### Enable Verbose Logging

```bash
$env:BIS_SIT_VERBOSE="true"
dotnet test
```

## Continuous Integration

The Azure DevOps pipeline (`Pipelines/sit-tests-pipeline.yml`) runs tests automatically:

- On pull requests to `main` and `develop`
- Uses pre-built API images from ACR
- Publishes test results and artifacts

## Common Issues

### Docker Connection Issues

**Problem:** `Docker endpoint not found`  
**Solution:** Ensure Docker Desktop is running

### ACR Authentication Issues

**Problem:** `no such host` when pulling ACR images  
**Solution:** Configure ACR service connection in pipeline or use local build mode

### PAT Issues in Local Builds

**Problem:** `unauthorized` when building locally  
**Solution:** Set valid Azure DevOps PAT with Package Read permissions

## Getting Help

- Review existing tests and step definitions for examples
- Check README.md for configuration guidance
- Consult team documentation or reach out to the development team
