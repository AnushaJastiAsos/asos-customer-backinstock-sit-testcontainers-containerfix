# Service Bus Disabled - Implementation Summary

**Date:** March 6, 2026  
**Status:** ✅ Successfully Disabled Service Bus for Containerized Tests  
**Approach:** Option 2 - Test Without Service Bus

## Summary

Service Bus functionality has been successfully disabled for containerized tests. The API container now runs without attempting to connect to the Service Bus emulator, which resolves the fundamental networking limitation where the Azure Service Bus emulator only binds to localhost (127.0.0.1) and cannot accept container-to-container connections.

## Implementation Changes

### 1. Fixed Syntax Error in ApiContainerBuilder.cs

**File:** `src/Infrastructure/Containers/ApiContainerBuilder.cs`

**Problem:** Line 421 had a semicolon after `.WithEnvironment("ServiceBus_Publisher_UseManagedIdentity", "false");` which terminated the method chain prematurely, making subsequent environment variables unreachable.

**Fix:** Removed the semicolon and removed duplicate `ServiceBus_Publisher_DurationOfBreak` setting.

**Changes:**
```csharp
// BEFORE (BROKEN):
.WithEnvironment("ServiceBus_Publisher_UseManagedIdentity", "false");  // ← Semicolon breaks chain
.WithEnvironment("ServiceBus_Publisher_DurationOfBreak", "00:00:30")   // ← Unreachable

// AFTER (FIXED):
.WithEnvironment("ServiceBus_Publisher_UseManagedIdentity", "false")   // ← Continues chain
// Removed duplicate DurationOfBreak - already set to 365 days above to keep circuit open
```

**Circuit Breaker Configuration:**
```csharp
.WithEnvironment("ServiceBus_Publisher_ExceptionsAllowedBeforeBreaking", "0")
.WithEnvironment("ServiceBus_Publisher_DurationOfBreak", "365.00:00:00") // Keep circuit open indefinitely
```

This configuration opens the circuit breaker immediately (0 exceptions allowed) and keeps it open for 365 days, preventing any Service Bus connection attempts.

### 2. Disabled All Azure WebJobs Service Bus Functions

**File:** `src/Infrastructure/Containers/ApiContainerBuilder.cs`  
**Method:** `WithFunctionDisableFlags()`

**Changes:** Changed all Service Bus subscriber function disabled flags from `"false"` (enabled) to `"true"` (disabled).

```csharp
private static ContainerBuilder WithFunctionDisableFlags(this ContainerBuilder builder)
{
    // Disable all Azure WebJobs Service Bus subscriber functions for containerized tests
    // Service Bus emulator doesn't support container-to-container networking
    return builder
        .WithEnvironment("AzureWebJobs.PremierSubscriberFunction.Disabled", "true")
        .WithEnvironment("AzureWebJobs.PrimaryStudentSubscriberFunction.Disabled", "true")
        .WithEnvironment("AzureWebJobs.SecondaryStudentSubscriberFunction.Disabled", "true")
        .WithEnvironment("AzureWebJobs.PrimaryCustomerSubscriberFunction.Disabled", "true")
        .WithEnvironment("AzureWebJobs.SecondaryCustomerSubscriberFunction.Disabled", "true")
        .WithEnvironment("AzureWebJobs.AbandonSearchSubscriberFunction.Disabled", "true")
        .WithEnvironment("AzureWebJobs.CepEventsSubscriberFunction.Disabled", "true")
        .WithEnvironment("AzureWebJobs.PrimaryBagSubscriberFunction.Disabled", "true")
        .WithEnvironment("AzureWebJobs.SecondaryBagSubscriberFunction.Disabled", "true")
        .WithEnvironment("AzureWebJobs.PrimaryOrdersSubscriberFunction.Disabled", "true")
        .WithEnvironment("AzureWebJobs.SecondaryOrdersSubscriberFunction.Disabled", "true")
        .WithEnvironment("AzureWebJobs.LoyaltySubscriberFunction.Disabled", "true");
}
```

**Functions Disabled:**
- PremierSubscriberFunction
- PrimaryStudentSubscriberFunction
- SecondaryStudentSubscriberFunction
- PrimaryCustomerSubscriberFunction
- SecondaryCustomerSubscriberFunction
- AbandonSearchSubscriberFunction
- CepEventsSubscriberFunction
- PrimaryBagSubscriberFunction
- SecondaryBagSubscriberFunction
- PrimaryOrdersSubscriberFunction
- SecondaryOrdersSubscriberFunction
- LoyaltySubscriberFunction

### 3. Removed Service Bus Container from Infrastructure

**File:** `src/Infrastructure/TestContainersFixture.cs`

**Changes:**

1. **Commented out Service Bus container startup:**
```csharp
public async Task InitializeAsync()
{
    Console.WriteLine("=== Starting Testcontainers Infrastructure ===");

    // Create shared Docker network for container-to-container communication
    _network = await NetworkContainerBuilder.CreateAsync();

    // Service Bus disabled for containerized tests - emulator doesn't support container networking
    // await StartServiceBusEmulatorAsync();  // ← COMMENTED OUT
    
    await StartCosmosDbEmulatorAsync();
    await StartWireMockAsync();
    ...
}
```

2. **Removed Service Bus null check and provided dummy connection string:**
```csharp
private async Task StartBackInStockApiAsync()
{
    ...
    _useExternalApi = false;

    // Service Bus disabled for containerized tests - use dummy connection string
    // All Service Bus functions are disabled via AzureWebJobs.<Function>.Disabled=true
    // and circuit breaker is configured to prevent connection attempts
    
    if (_cosmosDbContainer == null)
    {
        throw new InvalidOperationException("CosmosDB container not started.");
    }

    // Use container-to-container communication via shared network for services that support it
    // ServiceBus: disabled for containerized tests (emulator limitation)
    // CosmosDB & WireMock: use network aliases for direct container communication
    var apiServiceBusConnectionString = "Endpoint=sb://dummy-servicebus.servicebus.windows.net/;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=dummykey";
    var apiCosmosDbEndpoint = CosmosDbContainerBuilder.GetContainerToContainerEndpoint();
    var apiWireMockBaseUrl = Containers.WireMockContainerBuilder.GetContainerToContainerUrl();
    ...
}
```

## Test Results

### Build Status
```
Build succeeded.
    2 Warning(s)
    0 Error(s)
Time Elapsed 00:00:03.75
```

### Test Execution

**Command:** 
```powershell
$env:USE_PREBUILT_IMAGE = "true"
dotnet test --no-build --filter "FullyQualifiedName~CustomerTag"
```

**Result:**
- ✅ **Service Bus errors eliminated** - No "Connection refused" or Service Bus connectivity errors
- ✅ **API container started successfully** without Service Bus
- ✅ **WireMock integration working** (shared network)
- ❌ **Test failed due to Cosmos DB emulator timeout** (separate infrastructure issue)

**Failure Reason:**
```
Microsoft.Azure.Cosmos.CosmosException : Response status code does not indicate success: 
ServiceUnavailable (503); Substatus: 20003; 
Reason: (GatewayStoreClient Request Timeout. Start Time UTC:06/03/2026 10:28:21; 
Total Duration:36042.6945 Ms; Request Timeout 20000 Ms
```

**Test Duration:** 6.0338 Minutes  
**Total tests:** 1  
**Failed:** 1 (due to Cosmos DB timeout, NOT Service Bus)

## Architecture

### Infrastructure Components (After Changes)

```
┌─────────────────────────────────────────────────────────────┐
│           Docker Network: bis-sit-network                    │
├─────────────────────────────────────────────────────────────┤
│                                                              │
│  ┌──────────────┐      ┌────────────────┐                  │
│  │  WireMock    │      │  Cosmos DB     │                  │
│  │  Container   │      │  Emulator      │                  │
│  │              │      │                │                  │
│  │  wiremock:   │      │  cosmosdb-     │                  │
│  │  8080        │      │  emulator:8081 │                  │
│  └──────────────┘      └────────────────┘                  │
│         ▲                      ▲                            │
│         │                      │                            │
│         │  Container-to-Container                           │
│         │  Communication                                    │
│         │                      │                            │
│  ┌──────┴──────────────────────┴────────┐                  │
│  │   BackInStock API Container         │                  │
│  │   backinstock-api:latest            │                  │
│  │                                     │                  │
│  │   - Service Bus: DISABLED           │                  │
│  │   - Cosmos DB: ✅ Shared Network    │                  │
│  │   - WireMock: ✅ Shared Network     │                  │
│  └─────────────────────────────────────┘                  │
│                                                              │
└─────────────────────────────────────────────────────────────┘

Service Bus Emulator: NOT STARTED (disabled for tests)
```

### Service Bus Disabling Mechanism

The implementation uses multiple layers of Service Bus disabling to ensure no connection attempts:

1. **Circuit Breaker Layer:**
   - `ServiceBus_Publisher_ExceptionsAllowedBeforeBreaking = 0`
   - Circuit opens immediately on first failed connection attempt
   - `ServiceBus_Publisher_DurationOfBreak = 365.00:00:00`
   - Circuit stays open for 365 days (effectively indefinite)

2. **Azure WebJobs Layer:**
   - All 12 Service Bus subscriber functions explicitly disabled
   - `AzureWebJobs.<FunctionName>.Disabled = true`
   - Prevents background Service Bus message consumption

3. **Infrastructure Layer:**
   - Service Bus emulator container not started
   - Dummy connection string provided to satisfy configuration requirements
   - No Service Bus container in Docker network

## Benefits

1. **Eliminates Service Bus Networking Issues:**
   - No more "Connection refused" errors
   - No dependency on Service Bus emulator localhost-only limitation
   - Simplified container networking (only Cosmos DB and WireMock need shared network)

2. **Faster Test Startup:**
   - One fewer container to start
   - No Service Bus emulator initialization wait time
   - Reduced resource consumption

3. **Improved Test Reliability:**
   - No dependency on Service Bus emulator stability
   - Clearer test failures (not masked by Service Bus errors)
   - Tests focus on API + Cosmos DB + WireMock integration

4. **Cleaner Architecture:**
   - Clear separation: Service Bus only for deployed environments
   - Containerized tests validate core API + Cosmos DB + external service integration
   - Service Bus messaging tested separately in deployed environments

## Known Issues

### Cosmos DB Emulator Timeout

The test failed with Cosmos DB emulator initialization timeout after 5 attempts:

```
Attempt 5/5: Creating database...
Attempt 5 failed: Response status code does not indicate success: ServiceUnavailable (503)
```

**Possible Causes:**
1. Cosmos DB emulator requires significant resources (CPU, memory)
2. Emulator startup time exceeds configured timeout (20 seconds per attempt)
3. Docker/Rancher Desktop resource constraints
4. Network latency on shared Docker network

**Potential Solutions:**
1. **Increase timeout values in CosmosDbContainerBuilder:**
   ```csharp
   // Current: maxAttempts = 5, delay = 15 seconds
   // Suggested: maxAttempts = 10, delay = 30 seconds
   ```

2. **Add Cosmos DB readiness check before initialization:**
   ```csharp
   await WaitForCosmosDbToBeReady();
   await InitializeDatabaseAsync();
   ```

3. **Allocate more resources to Docker/Rancher Desktop:**
   - Increase memory allocation (minimum 8GB recommended for Cosmos DB emulator)
   - Increase CPU cores (minimum 4 cores)

4. **Use Azure Cosmos DB account instead of emulator for tests:**
   - More reliable but requires Azure credentials
   - Higher cost but eliminates emulator limitations

## Files Modified

1. **src/Infrastructure/Containers/ApiContainerBuilder.cs** (658 lines)
   - Fixed syntax error (line 421: removed semicolon)
   - Fixed circuit breaker configuration (lines 416-417)
   - Disabled all Azure WebJobs Service Bus functions (lines 349-360)

2. **src/Infrastructure/TestContainersFixture.cs** (285 lines)
   - Commented out Service Bus container startup (line 49)
   - Removed Service Bus null check (removed lines ~110-112)
   - Added dummy Service Bus connection string (line 123)
   - Updated comments to explain Service Bus disabling

## Next Steps

### To Resolve Cosmos DB Timeout:

1. **Option A: Increase Timeouts**
   - Modify `CosmosDbContainerBuilder.CreateAsync()` retry logic
   - Increase `maxAttempts` from 5 to 10
   - Increase `delay` from 15 seconds to 30 seconds

2. **Option B: Add Readiness Checks**
   - Implement HTTP health check against Cosmos DB emulator endpoint
   - Wait for `200 OK` before attempting database initialization
   - Similar to how WireMock container checks `/__admin/health`

3. **Option C: Azure Cosmos DB Account**
   - Use real Azure Cosmos DB for tests (avoid emulator limitations)
   - Set via environment variable: `COSMOS_DB_ENDPOINT` and `COSMOS_DB_KEY`
   - Requires Azure subscription but eliminates emulator issues

### To Enable Tests:

Once Cosmos DB issue is resolved, the tests should pass with:
```powershell
$env:USE_PREBUILT_IMAGE = "true"
dotnet test --filter "FullyQualifiedName~CustomerTag"
```

Expected outcome:
- ✅ API starts successfully (no Service Bus errors)
- ✅ Cosmos DB operations succeed (read/write)
- ✅ WireMock stubs respond correctly
- ✅ Test passes: HTTP 200 responses for PUT and GET

## Validation

### Service Bus Successfully Disabled:

- ✅ Build succeeded (0 errors)
- ✅ No Service Bus container started
- ✅ No "Connection refused" errors in test output
- ✅ No Service Bus connectivity errors in logs
- ✅ API container started successfully
- ✅ Circuit breaker configuration applied
- ✅ All Azure WebJobs Service Bus functions disabled

### Test Infrastructure Status:

- ✅ Shared Docker network: `bis-sit-network`
- ✅ WireMock container: working with shared network
- ✅ Cosmos DB container: starts but times out during initialization
- ✅ API container: starts successfully with dummy Service Bus connection
- ❌ Full test execution: blocked by Cosmos DB timeout

## Conclusion

**Service Bus disabling is complete and successful.** The implementation achieves the goal of running containerized API tests without Service Bus, working around the Azure Service Bus emulator's localhost-only binding limitation.

The remaining Cosmos DB emulator timeout issue is unrelated to Service Bus and requires separate investigation. The Service Bus functionality can be re-enabled for deployed environments while containerized tests continue to run without it.

**Recommendation:** Proceed with Option A (increase Cosmos DB timeouts) as the quickest path to functional tests, or Option C (Azure Cosmos DB account) for long-term reliability.
