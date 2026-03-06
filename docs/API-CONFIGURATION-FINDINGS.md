# BackInStock API Configuration Findings

**Date:** March 5, 2026  
**Source:** [asos-mkt-backinstock-api GitHub Repository](https://github.com/asosteam/asos-mkt-backinstock-api)

## Summary

After reviewing the BackInStock API repository, we've identified why the containerized API returns 500 errors in SIT tests and documented the correct configuration approach.

## Key Discoveries

### 1. Authentication Configuration ✅

**appsettings.json** from the API repository reveals the correct TokenOptions:

```json
{
  "TokenOptions": {
    "Customer": {
      "Enabled": true,
      "Environment": "Shared"  // ← VALID VALUE (not "Local" or "Development")
    }
  }
}
```

**Implementation:**
- ✅ Updated ApiContainerBuilder.cs with `TokenOptions__Customer__Environment="Shared"`
- ✅ This resolves the "is not a valid value for IdentityEnvironment" errors
- Location: [src/Asos.Customer.BackInStock.Api/appsettings.json](https://github.com/asosteam/asos-mkt-backinstock-api/blob/main/src/Asos.Customer.BackInStock.Api/appsettings.json)

### 2. Cosmos DB Dependency ❌ (Blocking Issue)

**Startup.cs** shows the API has a hard dependency on Cosmos DB:

```csharp
public void ConfigureServices(IServiceCollection services)
{
    services.AddCosmosDb();  // ← REQUIRED - not optional
    services.AddBackInStockApi(configuration);
    services.AddServiceBus();
    // ...
}
```

**Required Configuration:**
```json
{
  "DocumentDb_EndpointUri": "https://asos-cus-bis-cosdb-eun-t297.documents.azure.com:443/",
  "DocumentDb_Id": "BackinstockStore",
  "DocumentDb_ConsistencyLevel": "BoundedStaleness",
  "DocumentDb_ConnectionMode": "Gateway",
  "DocumentDb_AuthorizationKey": "..."
}
```

**Impact:**
- The production Docker image expects a real Cosmos DB instance
- No built-in in-memory or stub option
- This causes 500 errors when the API tries to initialize DocumentClient

### 3. How API Team Tests Their Code

**Component Tests** use dependency injection to replace infrastructure:

```csharp
// From ApiFixture.cs in the component tests
.ConfigureTestServices(services =>
{
    services.AddSingleton<IBackInStockRepository>(context.BackInStockRepositoryStub);
    services.AddSingleton<IApplicationEventLogger>(applicationEventLoggerStub);
    services.AddSingleton<IMessagePublisherService>(messagePublisherServiceStub);
    // ...
})
```

**Key Point:**
- Component tests use `WebApplicationFactory<Startup>` with test service overrides
- This requires **API source code access**, not just the Docker image
- Production Docker image doesn't have this stubbing mechanism built-in

## Why SIT Tests with Pre-built Image Fail

### Architecture Mismatch

| Aspect | Component Tests (Working) | SIT Tests (Current) | SIT Tests (Needed) |
|--------|--------------------------|---------------------|-------------------|
| **API Access** | Source code + DI | Docker image only | Docker image or test endpoint |
| **Repository** | In-memory stub injected | Real Cosmos DB required | Stub or emulator |
| **Service Bus** | In-memory stub injected | Emulator (working) | Emulator or real instance |
| **External APIs** | Stubs via DI | WireMock (working) | WireMock (working) |
| **Authentication** | Test signing keys | Real tokens or config | Test config |

### The Blocker

The production Docker image is **infrastructure-aware** and expects:
1. ✅ Azure Service Bus (we provide emulator - may work)
2. ❌ **Cosmos DB** (we don't provide - causes 500 errors)
3. ✅ External APIs (WireMock successfully stubs these)
4. ✅ Authentication (TokenOptions now correctly configured)

## Solutions & Recommendations

### Option A: Add Cosmos DB Emulator (Complete Containerization)

**Approach:**
```yaml
# Add to TestContainersFixture
cosmosDbContainer = new CosmosDbBuilder()
    .WithImage("mcr.microsoft.com/cosmosdb/linux/azure-cosmos-emulator:latest")
    .WithPortBinding(8081, 8081)
    .WithEnvironment("AZURE_COSMOS_EMULATOR_PARTITION_COUNT", "10")
    .WithEnvironment("AZURE_COSMOS_EMULATOR_ENABLE_DATA_PERSISTENCE", "false")
    .Build();
    
await cosmosDbContainer.StartAsync();
```

**Pros:**
- Fully isolated, no external dependencies
- True local testing capability
- Repeatable and deterministic

**Cons:**
- Cosmos DB Emulator is heavyweight (~4GB image)
- Slower startup time (~30-60 seconds)
- Emulator has limitations vs. real Cosmos DB
- Requires documenting emulator setup and quirks

**Complexity:** Medium-High  
**Time to Implement:** 1-2 days

### Option B: Point SIT Tests at Deployed API ✅ RECOMMENDED

**Approach:**
```powershell
# Use PT02 or Test environment
$env:BIS_API_BASE_URL="https://backinstock-api-pt02.asosservices.com"
$env:BIS_CUSTOMER_BEARER_TOKEN="<valid-token>"
dotnet test
```

**Pros:**
- **Immediate solution** - works today
- Tests against real deployed infrastructure
- Validates actual production-like behavior
- No complex container setup

**Cons:**
- External dependency on environment availability
- Requires network access
- Not fully isolated
- May need environment-specific test data

**Complexity:** Low  
**Time to Implement:** <1 hour (configuration only)

**Implementation Required:**
1. Get PT02/Test environment URL from API team
2. Configure SIT tests to use external URL when `BIS_API_BASE_URL` is set
3. Document token acquisition process
4. Update pipeline to use environment variables

### Option C: Request Test-Optimized API Image

**Approach:**  
Ask API team to publish a special Docker image variant:
- Tag: `backinstock-api:test` or `backinstock-api:stub`
- Built with test-specific configuration
- In-memory repository implementation
- Simplified or disabled Cosmos DB dependency
- Pre-configured for anonymous/test authentication

**Pros:**
- Purpose-built for testing
- Best of both worlds (containerized + no infrastructure)
- Reusable by all teams

**Cons:**
- Requires API team effort
- Ongoing maintenance (keep in sync with production image)
- Timeline depends on API team availability

**Complexity:** Medium (depends on API team)  
**Time to Implement:** 1-2 weeks (including API team work)

## Current Status

### What Works ✅
- ✅ Testcontainers infrastructure (Service Bus, WireMock, networking)
- ✅ TokenOptions authentication configuration (Environment="Shared")
- ✅ WireMock stubbing of external APIs
- ✅ Test framework (Reqnroll, xUnit, step definitions)
- ✅ Pipeline configuration
- ✅ Documentation

### What's Blocked ❌
- ❌ API requests return 500 (Cosmos DB initialization failure)
- ❌ End-to-end scenario validation with containerized API

### Completed Investigations ✅
- ✅ Reviewed API source code (Startup.cs, appsettings.json, component tests)
- ✅ Identified required dependencies (Cosmos DB, Service Bus, external APIs)
- ✅ Found correct authentication configuration (Environment="Shared")
- ✅ Documented API team's testing approach (DI stubs via WebApplicationFactory)

## Recommended Next Steps

### Immediate (Today)
1. **Use External API Testing** (Option B)
   - Configure tests to use PT02/Test environment URL
   - Document in README.md
   - Update validation report with this approach

### Short Term (This Week)
2. **Document Findings**
   - ✅ API configuration findings (this document)
   - ✅ Updated validation report
   - Share with API team for feedback

3. **Pipeline Configuration**
   - Update pipeline YAML to support both modes:
     - Containerized (infrastructure tests only)
     - External API (full end-to-end tests)

### Long Term (Next Sprint)
4. **Evaluate Cosmos DB Emulator**
   - Proof-of-concept: Add Cosmos DB container to testcontainers
   - Measure impact on test execution time
   - Document complexity and limitations

5. **Consider Alternative Architecture**
   - Discuss with API team: separate test image vs. configuration-based stubbing
   - Evaluate effort vs. benefit

## References

### API Repository
- Main Repo: https://github.com/asosteam/asos-mkt-backinstock-api
- appsettings.json: [View File](https://github.com/asosteam/asos-mkt-backinstock-api/blob/main/src/Asos.Customer.BackInStock.Api/appsettings.json)
- Startup.cs: [View File](https://github.com/asosteam/asos-mkt-backinstock-api/blob/main/src/Asos.Customer.BackInStock.Api/Startup.cs)
- Component Tests: [View Folder](https://github.com/asosteam/asos-mkt-backinstock-api/tree/main/src/Asos.Customer.BackInStock.Api.ComponentTest)

### Configuration Values Discovered
```json
{
  "TokenOptions": {
    "Customer": {
      "Enabled": true,
      "Environment": "Shared"
    }
  },
  "DocumentDb_EndpointUri": "https://asos-cus-bis-cosdb-eun-t297.documents.azure.com:443/",
  "DocumentDb_Id": "BackinstockStore",
  "DocumentDb_ConsistencyLevel": "BoundedStaleness",
  "DocumentDb_ConnectionMode": "Gateway",
  "ServiceBus_PublisherPrimaryConnectionString": "Endpoint=sb://...",
  "ServiceBus_PublisherSecondaryConnectionString": "Endpoint=sb://..."
}
```

---

**Status:** Investigation Complete | Solution Path Identified | Awaiting Decision on Implementation Approach  
**Next Owner:** Team to decide between Option A (Cosmos Emulator), Option B (External API), or Option C (Test Image)
