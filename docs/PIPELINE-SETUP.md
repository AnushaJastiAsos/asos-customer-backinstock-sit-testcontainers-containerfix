# Azure DevOps Pipeline Setup Guide

This guide explains how to set up and run the BackInStock SIT tests through Azure DevOps pipelines.

## Prerequisites

- Access to Azure DevOps organization
- Repository pushed to Azure Repos or GitHub
- BackInStock API image available in ACR: `asnpccoacr.azurecr.io/asos-cco-backinstock-api:latest`
- Permissions to create pipelines and service connections

## Step-by-Step Setup

### 1. Create Azure Container Registry Service Connection (if using private ACR)

1. **Navigate to Project Settings:**
   - Open your Azure DevOps project
   - Click on Project Settings (gear icon, bottom left)
   - Select "Service connections" under Pipelines

2. **Create New Service Connection:**
   - Click "New service connection"
   - Select "Docker Registry"
   - Choose "Azure Container Registry"

3. **Configure Connection:**
   - **Authentication type:** Service Principal or Managed Identity
   - **Azure subscription:** Select your subscription
   - **Azure container registry:** Select `asnpccoacr` (or your registry name)
   - **Service connection name:** `acr-backinstock` (or your preference)
   - Check "Grant access permission to all pipelines"
   - Click "Save"

### 2. Create the SIT Pipeline

1. **Navigate to Pipelines:**
   - Click on Pipelines in the left menu
   - Click "New Pipeline" (or "Create Pipeline")

2. **Connect to Your Repository:**
   - **Azure Repos Git:** Select your repository
   - **GitHub:** Authenticate and select repository
   - **Other Git:** Provide repository URL

3. **Configure Pipeline:**
   - Select "Existing Azure Pipelines YAML file"
   - **Branch:** Select your main/master branch
   - **Path:** `/Pipelines/sit-tests-pipeline.yml`
   - Click "Continue"

4. **Review Pipeline YAML:**
   The pipeline will display. You should see:
   ```yaml
   trigger: none
   
   pr:
     branches:
       include:
         - main
         - develop
   
   pool:
     vmImage: ubuntu-latest
   
   steps:
   # ... (test execution steps)
   ```

### 3. Configure Pipeline Variables

1. **Add Pipeline Variables:**
   - Click "Variables" (top right corner)
   - Click "New variable"

2. **Required Variable:**
   - **Name:** `BIS_API_IMAGE`
   - **Value:** `asnpccoacr.azurecr.io/asos-cco-backinstock-api:latest`
   - Leave "Keep this value secret" unchecked (unless it's sensitive)
   - Click "OK"

3. **Optional Variables** (for customization):
   
   | Variable | Value | Description |
   |----------|-------|-------------|
   | `BIS_SIT_VERBOSE` | `true` | Enable verbose logging |
   | `BIS_SIT_DEFAULT_TIMEOUT` | `60` | Test timeout in seconds |
   | `USE_PREBUILT_IMAGE` | `true` | Use pre-built image (default) |

### 4. Update Pipeline for ACR Authentication (if needed)

If your ACR is private, update the pipeline to include Docker login:

1. **Edit the pipeline file** (`Pipelines/sit-tests-pipeline.yml`)

2. **Uncomment and update the Docker login step:**
   ```yaml
   - task: Docker@2
     displayName: 'Login to ACR'
     inputs:
       command: login
       containerRegistry: 'acr-backinstock'  # Your service connection name
   ```

3. **Save the pipeline**

### 5. Run the Pipeline

#### Manual Run

1. **Click "Run"** (top right)
2. **Select branch** (e.g., main)
3. **Optional:** Override variables if needed
4. **Click "Run"**

#### Automatic Run (PR Trigger)

The pipeline is configured to run automatically on:
- Pull Requests to `main` branch
- Pull Requests to `develop` branch

**To trigger:**
1. Create a feature branch
2. Make changes
3. Create a Pull Request to `main` or `develop`
4. Pipeline will automatically run

### 6. Monitor Pipeline Execution

1. **View Running Pipeline:**
   - Click on the pipeline run
   - Expand each step to view logs

2. **Key Steps to Monitor:**
   - **Verify Docker Environment** - Ensures Docker is available
   - **Restore NuGet Packages** - Downloads dependencies
   - **Build Test Project** - Compiles the test project
   - **Run SIT Tests** - Executes the actual tests
   - **Publish Test Results** - Makes results available in Azure DevOps

3. **View Test Results:**
   - Click on the "Tests" tab in the pipeline run
   - View passed/failed tests
   - Click on individual tests for details

## Pipeline Configuration Reference

### Current Pipeline Structure

```yaml
# Pipelines/sit-tests-pipeline.yml

trigger: none  # Manual trigger only

pr:
  branches:
    include:
      - main
      - develop

pool:
  vmImage: ubuntu-latest  # Linux build agent with Docker

variables:
  - name: DOTNET_SKIP_FIRST_TIME_EXPERIENCE
    value: 'true'
  - name: DOTNET_CLI_TELEMETRY_OPTOUT
    value: 'true'

steps:
  1. Checkout repository
  2. Install .NET SDK (uses global.json)
  3. Verify Docker
  4. (Optional) Login to ACR
  5. Restore NuGet packages
  6. Build test project
  7. Run tests with environment variables
  8. Publish test results (TRX format)
  9. Cleanup Docker resources
```

### Environment Variables Set by Pipeline

| Variable | Value | Purpose |
|----------|-------|---------|
| `USE_PREBUILT_IMAGE` | `true` | Use pre-built image from ACR |
| `BIS_API_IMAGE` | `$(BIS_API_IMAGE)` | Image name from pipeline variable |
| `BIS_SIT_VERBOSE` | `true` | Enable detailed logging |
| `BIS_SIT_DEFAULT_TIMEOUT` | `60` | Test execution timeout |

## Advanced Configuration

### Run Tests Against Multiple Environments

Create separate pipeline variables for different environments:

```yaml
# Add to pipeline YAML
parameters:
  - name: environment
    displayName: 'Target Environment'
    type: string
    default: 'dev'
    values:
      - dev
      - staging
      - prod

variables:
  - ${{ if eq(parameters.environment, 'dev') }}:
    - name: BIS_API_IMAGE
      value: 'asnpccoacr.azurecr.io/asos-cco-backinstock-api:dev'
  - ${{ if eq(parameters.environment, 'staging') }}:
    - name: BIS_API_IMAGE
      value: 'asnpccoacr.azurecr.io/asos-cco-backinstock-api:staging'
  - ${{ if eq(parameters.environment, 'prod') }}:
    - name: BIS_API_IMAGE
      value: 'asnpccoacr.azurecr.io/asos-cco-backinstock-api:latest'
```

### Schedule Nightly Test Runs

Add a schedule trigger to run tests automatically:

```yaml
schedules:
  - cron: "0 2 * * *"  # Run at 2 AM UTC daily
    displayName: 'Nightly SIT Run'
    branches:
      include:
        - main
    always: true  # Run even if no changes
```

### Parallel Test Execution

If you have multiple test scenarios, enable parallel execution:

```yaml
strategy:
  matrix:
    ReadinessTests:
      testFilter: 'Category=Readiness'
    ApiTests:
      testFilter: 'Category=API'
  maxParallel: 2

steps:
  - script: |
      dotnet test --filter "$(testFilter)"
```

## Troubleshooting

### Issue: "Image not found" Error

**Problem:** Pipeline can't pull the API image
```
Error: manifest for asnpccoacr.azurecr.io/asos-cco-backinstock-api:latest not found
```

**Solutions:**
1. Verify image exists in ACR: `az acr repository show-tags --name asnpccoacr --repository asos-cco-backinstock-api`
2. Check service connection has pull permissions
3. Ensure variable `BIS_API_IMAGE` is set correctly

### Issue: Docker Daemon Not Available

**Problem:** Tests fail with Docker connection error

**Solutions:**
1. Ensure `vmImage: ubuntu-latest` is set (includes Docker)
2. Don't use Windows agents unless Docker is configured
3. Verify Docker service is running: Add `docker info` step

### Issue: Tests Timeout

**Problem:** Tests exceed default timeout

**Solutions:**
1. Increase `BIS_SIT_DEFAULT_TIMEOUT` variable
2. Add timeout to test step:
   ```yaml
   - script: dotnet test
     timeoutInMinutes: 10
   ```

### Issue: Authentication Failures

**Problem:** Tests can't acquire tokens

**Solution:** 
- SIT tests acquire tokens at runtime from `api.asosservices.com`
- Ensure build agent can reach external services
- Check firewall/proxy settings

## Best Practices

### 1. Use Branch Policies

Require pipeline to pass before PR merge:
- Go to Repos → Branches
- Click "..." on main branch → Branch policies
- Add "Build validation"
- Select your SIT pipeline
- Save

### 2. Tag Pipeline Runs

Add meaningful tags to identify runs:

```yaml
- script: |
    echo "##vso[build.addbuildtag]backinstock-sit"
    echo "##vso[build.addbuildtag]api-validation"
```

### 3. Retain Test Results

Configure retention policy:
- Pipeline → Edit → ... → Retention
- Keep test results for: 30 days (or longer)

### 4. Notifications

Set up notifications for failures:
- Project Settings → Notifications
- New subscription → "Build completes"
- Filter by pipeline name
- Add team/individuals

## Quick Reference Commands

### Manually Trigger Pipeline via Azure CLI

```bash
# List pipelines
az pipelines list --organization https://dev.azure.com/yourorg --project YourProject

# Run pipeline
az pipelines run \
  --organization https://dev.azure.com/yourorg \
  --project YourProject \
  --name "BackInStock SIT Tests" \
  --branch main
```

### Check Latest Pipeline Run Status

```bash
az pipelines runs list \
  --organization https://dev.azure.com/yourorg \
  --project YourProject \
  --pipeline-ids <pipeline-id> \
  --top 1
```

## Next Steps

1. ✅ Create the pipeline in Azure DevOps
2. ✅ Configure `BIS_API_IMAGE` variable
3. ✅ (Optional) Set up ACR service connection
4. ✅ Run the pipeline manually to verify
5. ✅ Create a PR to test automatic trigger
6. ✅ Set up branch policies to enforce testing
7. ✅ Configure notifications for team

## Support

For issues or questions:
- Check test output logs in pipeline run
- Review [README.md](../README.md) for local testing
- Review [CONTRIBUTING.md](CONTRIBUTING.md) for development guidance
- Contact the development team
