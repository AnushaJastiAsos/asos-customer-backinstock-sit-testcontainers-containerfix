# BackInStock API Test Image

## Overview

The containerized tests use a test-friendly version of the BackInStock API that bypasses authentication. This is required because the production API image expects real authentication infrastructure (token service, Azure AD) that doesn't exist in local Docker containers.

## Using the Test Image

Once you have the `backinstock-api:test` image, the test infrastructure will automatically detect and use it:

```powershell
cd src
dotnet test
```

## Getting the Test Image

### Option 1: Pre-Built from API Team (Recommended)

Contact the BackInStock API team and request the `backinstock-api:test` image.

**Required modifications:**
- Environment: `ASPNETCORE_ENVIRONMENT=Test`
- Authentication bypass in `Startup.cs`:
  ```csharp
  if (!env.IsEnvironment("Test")) 
  {
      app.UseAuthentication();
      app.UseAuthorization();
  }
  ```

**After receiving:**
```powershell
docker pull <registry>/backinstock-api:test
docker tag <registry>/backinstock-api:test backinstock-api:test
```

### Option 2: Build from Source

**Prerequisites:**
- API source cloned to `C:\Users\anusha.jasti\source\repos\asos-mkt-backinstock-api`
- Access to ASOS internal NuGet feeds

**Build:**
```powershell
cd docker
.\build-test-api.ps1
```

## Current Status

✅ **Infrastructure validated** - Healthcheck tests confirm Cosmos DB, WireMock, and API containers work correctly  
⏳ **Full endpoint tests** - Awaiting `backinstock-api:test` image

## What gets patched?

The Dockerfile patches `Startup.cs` to conditionally disable authentication:

```csharp
// Before (production):
app.UseAuthentication();
app.UseAuthorization();

// After (test mode):
if (!env.IsEnvironment("Test")) { app.UseAuthentication(); }
if (!env.IsEnvironment("Test")) { app.UseAuthorization(); }
```

## Troubleshooting

### Build fails with NuGet restore errors

The API may reference internal ASOS NuGet packages. The Dockerfile uses `--ignore-failed-sources` to continue despite missing private feeds. If critical packages are missing, the build will fail at compile time.

**Solution:** You may need to configure access to ASOS private NuGet feeds or contact the API team for a test-specific build.

### Test image not being used

Check the console output when tests start:

```
=== BackInStock API Container Setup ===
Image: backinstock-api:test
Use Pre-built: False
======================================
```

If you see `backinstock-api:latest` instead:
1. Ensure `USE_PREBUILT_IMAGE` is not set
2. Rebuild the test image: `.\build-test-api.ps1`
3. Verify the image exists: `docker images | Select-String backinstock-api`

### Tests still fail with 401/403 errors

If using `backinstock-api:latest` (pre-built), authentication is required. Build and use the test image instead.

## Alternative: Use pre-built image for healthcheck only

If you can't build from source, you can still validate container infrastructure:

```powershell
# Use pre-built image
$env:USE_PREBUILT_IMAGE='true'

# Run tests (only healthcheck scenario will pass)
dotnet test
```

This validates:
- Docker containers start correctly
- Shared network communication works  
- Cosmos DB emulator initializes
- WireMock runs successfully

## Files

- `Dockerfile.api-test` - Multi-stage Dockerfile that clones, patches, and builds the API
- `build-test-api.ps1` - PowerShell script to build the test image
- `README.md` - This file

## Related Documentation

- Main README: `../README.md`
- API source: https://github.com/asosteam/asos-mkt-backinstock-api
