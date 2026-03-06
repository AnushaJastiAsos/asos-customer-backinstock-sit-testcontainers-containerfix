
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Networks;
using WireMock.Net.Testcontainers;
using Asos.Customer.BackInStock.Sit.Testcontainers.Infrastructure.Containers;

namespace Asos.Customer.BackInStock.Sit.Testcontainers.Infrastructure.Containers;

public static class ApiContainerBuilder
{
    public static async Task<IContainer> CreateAsync(
        INetwork network,
        string serviceBusConnectionString, 
        string cosmosDbEndpoint,
        string cosmosDbKey,
        string wireMockBaseUrl)
    {
        var keepContainersValue = Environment.GetEnvironmentVariable("KEEP_CONTAINERS");
        var keepContainers = string.Equals(keepContainersValue, "true", StringComparison.OrdinalIgnoreCase);

        var usePrebuiltImageValue = Environment.GetEnvironmentVariable("USE_PREBUILT_IMAGE");
        var isCi = string.Equals(Environment.GetEnvironmentVariable("TF_BUILD"), "True", StringComparison.OrdinalIgnoreCase)
                   || string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase);

        // Explicit image override (commonly used for pre-built images)
        var explicitImageName = Environment.GetEnvironmentVariable("BIS_API_IMAGE");

        // Default behaviour:
        // - Local dev: build/run locally unless explicitly told to use a pre-built image.
        // - CI: use pre-built image unless explicitly disabled.
        // Values:
        // - "true"  => pre-built
        // - "false" => local build
        // - unset    => isCi
        bool? usePrebuiltImageExplicit = null;
        if (string.Equals(usePrebuiltImageValue, "true", StringComparison.OrdinalIgnoreCase))
        {
            usePrebuiltImageExplicit = true;
        }
        else if (string.Equals(usePrebuiltImageValue, "false", StringComparison.OrdinalIgnoreCase))
        {
            usePrebuiltImageExplicit = false;
        }

        // If an explicit image was provided and the user didn't explicitly force a local build,
        // assume they intend to use a pre-built image (avoid requiring PAT for local builds).
        var usePrebuiltImage = usePrebuiltImageExplicit ?? (!string.IsNullOrWhiteSpace(explicitImageName) || isCi);

        const string localDefaultImage = "backinstock-api:latest";
        const string localTestImage = "backinstock-api:test";  // Custom built from source with test auth bypass

        string apiImageName;
        if (!string.IsNullOrWhiteSpace(explicitImageName))
        {
            apiImageName = explicitImageName;
        }
        else if (usePrebuiltImage)
        {
            // Prefer a local prebuilt tag if present to avoid ACR/DNS dependencies.
            if (await ImageExists(localDefaultImage))
            {
                apiImageName = localDefaultImage;
            }
            else
            {
                throw new InvalidOperationException(
                    "Pre-built image mode is enabled but no image was configured. " +
                    "Set BIS_API_IMAGE to a pullable image (e.g. '<registry>.azurecr.io/<image>:<tag>'), " +
                    "or tag a local image as 'backinstock-api:latest', or set USE_PREBUILT_IMAGE=false to build locally.");
            }
        }
        else
        {
            // Local development: use custom test image build from source
            // This image has authentication bypassed when ASPNETCORE_ENVIRONMENT=Test
            if (await ImageExists(localTestImage))
            {
                apiImageName = localTestImage;
            }
            else if (await ImageExists(localDefaultImage))
            {
                // Fallback to pre-built image if test image not built yet
                Console.WriteLine($"WARNING: Test image '{localTestImage}' not found. Using pre-built image '{localDefaultImage}'");
                Console.WriteLine($"         For full API endpoint testing, build the test image by running:");
                Console.WriteLine($"         .\\docker\\build-test-api.ps1");
                apiImageName = localDefaultImage;
            }
            else
            {
                throw new InvalidOperationException(
                    $"Local development mode requires either '{localTestImage}' or '{localDefaultImage}' image. " +
                    $"Build the test image by running: .\\docker\\build-test-api.ps1");
            }
        }

        Console.WriteLine($"=== BackInStock API Container Setup ===");
        Console.WriteLine($"Image: {apiImageName}");
    Console.WriteLine($"Use Pre-built: {usePrebuiltImage}");
    Console.WriteLine($"USE_PREBUILT_IMAGE: {(string.IsNullOrWhiteSpace(usePrebuiltImageValue) ? "(unset)" : usePrebuiltImageValue)}");
    Console.WriteLine($"BIS_API_IMAGE: {(string.IsNullOrWhiteSpace(explicitImageName) ? "(unset)" : "SET")}");
        Console.WriteLine($"======================================");

        // Only build image if explicitly opted out of pre-built mode (local development).
        if (!usePrebuiltImage)
        {
            Console.WriteLine("Building image locally (development mode)...");
            await BuildImageLocally(apiImageName);
        }
        else
        {
            Console.WriteLine("Using pre-built image from pipeline");
        }

        var container = new ContainerBuilder()
            .WithImage(apiImageName)
            .WithCleanUp(!keepContainers)
            // Join shared network for container-to-container communication
            .WithNetwork(network)
            .WithNetworkAliases("backinstock-api")
            // Enable access to host.docker.internal for Service Bus emulator connectivity
            // (Required on Rancher Desktop/WSL2 - emulator only listens on localhost)
            .WithExtraHost("host.docker.internal", "host-gateway")
            // Bind container port 8080 to a random free host port to avoid collisions on developer machines.
            .WithPortBinding(8080, true)
            .ConfigureBackInStockApiEnvironment(apiImageName, serviceBusConnectionString, cosmosDbEndpoint, cosmosDbKey, wireMockBaseUrl)
            .Build();

        await container.StartAsync();
        Console.WriteLine("=== API container started ===");
        Console.WriteLine($"Container Id: {container.Id}");
        Console.WriteLine($"Host port for container 8080: {container.GetMappedPublicPort(8080)}");
        await Task.Delay(5000);
        
        Console.WriteLine($"✓ BackInStock API started (container port 8080)");
        return container;
    }

    private static async Task<bool> ImageExists(string imageName)
    {
        try
        {
            var processInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "docker",
                Arguments = $"image inspect {imageName}",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            
            var process = System.Diagnostics.Process.Start(processInfo);
            if (process == null)
                return false;
                
            await process.WaitForExitAsync();
            return process.ExitCode == 0;
        }
         catch (Exception ex)
        {
            Console.Error.WriteLine($"Failed to check if Docker image '{imageName}' exists: {ex}");
            throw;
        }
    }

    private static async Task BuildImageLocally(string imageName)
    {
        // Keep existing build logic for local development
        var asosFeed = Environment.GetEnvironmentVariable("ASOS_FEED") ?? "https://pkgs.dev.azure.com/asos/_packaging/PE-ASOS/nuget/v3/index.json";
        var pat = Environment.GetEnvironmentVariable("PAT") ?? string.Empty;
        var version = Environment.GetEnvironmentVariable("VERSION") ?? "1.0.0-local";

        Console.WriteLine($"=== Docker Build Arguments ===");
        Console.WriteLine($"ASOS_FEED: {(string.IsNullOrEmpty(asosFeed) ? "EMPTY" : "SET")}");
        Console.WriteLine($"PAT: {(string.IsNullOrEmpty(pat) ? "EMPTY" : "SET")}");
        Console.WriteLine($"VERSION: {version}");
        Console.WriteLine($"==============================");

        if (string.IsNullOrEmpty(pat))
        {
            throw new InvalidOperationException(
                "PAT environment variable is required for local image build. " +
                "Either set PAT (Azure DevOps Artifacts feed access) or run with USE_PREBUILT_IMAGE=true and BIS_API_IMAGE set.");
        }

        var dockerfileDir = FindSubscriberSourceDirectory();
        var dockerfilePath = Path.Combine(dockerfileDir, "FunctionApp", "Dockerfile");
        
        if (!Directory.Exists(dockerfileDir))
        {
            throw new DirectoryNotFoundException($"Directory '{dockerfileDir}' does not exist. Ensure asos-mkt-inthub-backinstock-api is checked out in the same root directory.");
        }
        
        if (!File.Exists(dockerfilePath))
        {
            Console.WriteLine($"ERROR: Dockerfile not found at: {dockerfilePath}");
            Console.WriteLine($"Contents of {dockerfileDir}:");
            if (Directory.Exists(dockerfileDir))
            {
                foreach (var item in Directory.GetFileSystemEntries(dockerfileDir))
                {
                    Console.WriteLine($"  - {Path.GetFileName(item)}");
                }
            }
            throw new FileNotFoundException($"Dockerfile not found at: {dockerfilePath}");
        }

        Console.WriteLine($"Building from: {dockerfilePath}");
        Console.WriteLine($"Build context: {dockerfileDir}");

        await new ImageFromDockerfileBuilder()
            .WithName(imageName)
            .WithDockerfileDirectory(dockerfileDir)
            .WithDockerfile("FunctionApp/Dockerfile")
            .WithBuildArgument("FEED_URL", asosFeed)
            .WithBuildArgument("VERSION", version)
            .WithBuildArgument("PAT", pat)
            .Build()
            .CreateAsync();
            
        Console.WriteLine($"✓ Image built locally: {imageName}");
    }

    private static string FindSubscriberSourceDirectory()
    {
        // Check if we're in Azure Pipelines (BUILD_SOURCESDIRECTORY is set)
        var buildSourcesDirectory = Environment.GetEnvironmentVariable("BUILD_SOURCESDIRECTORY");
        if (!string.IsNullOrEmpty(buildSourcesDirectory))
        {
            Console.WriteLine($"BUILD_SOURCESDIRECTORY = {buildSourcesDirectory}");
            Console.WriteLine($"Current Directory = {Directory.GetCurrentDirectory()}");
            
            // List contents of BUILD_SOURCESDIRECTORY for debugging
            if (Directory.Exists(buildSourcesDirectory))
            {
                Console.WriteLine($"Contents of {buildSourcesDirectory}:");
                foreach (var dir in Directory.GetDirectories(buildSourcesDirectory))
                {
                    Console.WriteLine($"  - {Path.GetFileName(dir)}");
                }
            }
            
            // In Azure Pipelines, repos are checked out side-by-side under BUILD_SOURCESDIRECTORY
            var pipelineSourceDir = Path.Combine(buildSourcesDirectory, "asos-mkt-inthub-backinstock-api", "src");
            Console.WriteLine($"Looking for subscriber at: {pipelineSourceDir}");
            Console.WriteLine($"Directory exists: {Directory.Exists(pipelineSourceDir)}");
            
            return pipelineSourceDir;
        }
        
        // Local development - navigate up to find solution directory
        var currentDir = Directory.GetCurrentDirectory();
        var solutionDir = currentDir;
        while (!File.Exists(Path.Combine(solutionDir, "Asos.Customer.BackInStock.Sit.Testcontainers.sln")) && Directory.GetParent(solutionDir) != null)
        {
            solutionDir = Directory.GetParent(solutionDir)!.FullName;
        }
        
        // Navigate to the parent directory that contains both cdp-sit and backinstock-api repositories
        var parentDir = Directory.GetParent(solutionDir);
        var localSourceDir = Path.Combine(parentDir?.FullName ?? solutionDir, "asos-mkt-inthub-backinstock-api", "src");
        
        Console.WriteLine($"Local development detected. Looking for subscriber at: {localSourceDir}");
        return localSourceDir;
    }

    private static ContainerBuilder ConfigureBackInStockApiEnvironment(
        this ContainerBuilder builder,
        string apiImageName,
        string serviceBusConnectionString,
        string cosmosDbEndpoint,
        string cosmosDbKey,
        string wireMockBaseUrl)
    {
        // Use Test environment for custom test image (bypasses authentication)
        var environment = apiImageName.Contains(":test") ? "Test" : "Development";
        
        return builder
        .WithAzureFunctionsSettings()
        .WithFunctionDisableFlags()
        .WithServiceBusTriggerConfiguration(serviceBusConnectionString)
        .WithBlobStorageConfiguration()
        .WithServiceBusPublisherConfiguration(serviceBusConnectionString)
        .WithCosmosDbConfiguration(cosmosDbEndpoint, cosmosDbKey)
        .WithFeatureFlags()
        .WithApplicationSettings()
        .WithSimonDataRequestBuilderConfiguration()
        .WithFallbackDataConfiguration()
        .WithAbandonSearchConfiguration()
        .WithSamplingConfiguration()
        .WithMessageDelaysConfiguration()
        .WithShopConfiguration()
        .WithApiClientConfiguration()

        .WithEnvironment("ASPNETCORE_URLS", "http://+:8080")
        .WithEnvironment("ASPNETCORE_ENVIRONMENT", environment)
        .WithEnvironment("ServiceBus__ConnectionString", serviceBusConnectionString)

        // Note: backinstock-api:test image has authentication bypassed in Test environment
        // Pre-built backinstock-api:latest requires real authentication tokens
        .WithEnvironment("TokenTypeAuthorization_AllowedTokenTypes", "Unknown")
        .WithEnvironment("AsosAuthentication_AuthorizationOptions_AllowedTokenTypes", "Unknown")
        .WithEnvironment("AsosAuthentication_AuthorizationOptions_TokenTypeAuthorization_AllowedTokenTypes", "Unknown")

        .WithApiEndpointConfigurations(wireMockBaseUrl);
    }


    private static ContainerBuilder WithAzureFunctionsSettings(this ContainerBuilder builder)
    {
        return builder
            .WithEnvironment("AzureWebJobsScriptRoot", "/home/site/wwwroot")
            .WithEnvironment("AzureFunctionsJobHost__Logging__Console__IsEnabled", "true")
            .WithEnvironment("AzureFunctionsJobHost__Logging__LogLevel__Default", "Information")
            .WithEnvironment("AzureFunctionsJobHost__Logging__LogLevel__Function.ReturnsSubscriberFunction.User", "Information")
            .WithEnvironment("FUNCTIONS_WORKER_RUNTIME", "dotnet-isolated")
            .WithEnvironment("FUNCTIONS_EXTENSION_VERSION", "~4")
            .WithEnvironment("AzureWebJobsStorage", "UseDevelopmentStorage=true")
            .WithEnvironment("AzureFunctionsJobHost__Logging__ApplicationInsights__SamplingSettings__IsEnabled", "false")
            .WithEnvironment("ApplicationInsights__EnableAdaptiveSampling", "false")
            .WithEnvironment("ApplicationInsights__EnableDependencyTrackingTelemetryModule", "false")
            .WithEnvironment("APPLICATIONINSIGHTS_CONNECTION_STRING", "InstrumentationKey=00000000-0000-0000-0000-000000000000");
    }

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

    private static ContainerBuilder WithServiceBusTriggerConfiguration(this ContainerBuilder builder, string containerServiceBusConnection)
    {
        return builder
            .WithEnvironment("ServiceBusTrigger_Integrator_Topic", "asos.marketing.cdp.events")
            .WithEnvironment("ServiceBusTrigger_Integrator_Subscription", "CustComms.Cdp.Subscriber")
            .WithEnvironment("ServiceBusTrigger_Integrator_PrimaryConnectionString", containerServiceBusConnection)
            .WithEnvironment("ServiceBusTrigger_Integrator_SecondaryConnectionString", containerServiceBusConnection)
            .WithEnvironment("ServiceBusTrigger_PremierSubscriber_Topic", "asos.marketing.cdp.premier.subscriptions")
            .WithEnvironment("ServiceBusTrigger_PremierSubscriber_Subscription", "CustComms.Cdp.Subscriber")
            .WithEnvironment("ServiceBusTrigger_PremierSubscriber_ConnectionString", containerServiceBusConnection)
            .WithEnvironment("ServiceBusTrigger_CustomerSubscriber_Topic", "asos.marketing.cdp.customer")
            .WithEnvironment("ServiceBusTrigger_CustomerSubscriber_Subscription", "CustComms.Cdp.Subscriber")
            .WithEnvironment("ServiceBusTrigger_CustomerSubscriber_Primary_ConnectionString", containerServiceBusConnection)
            .WithEnvironment("ServiceBusTrigger_CustomerSubscriber_Secondary_ConnectionString", containerServiceBusConnection)
            .WithEnvironment("ServiceBusTrigger_OrdersSubscriber_Topic", "asos.marketing.cdp.orders")
            .WithEnvironment("ServiceBusTrigger_OrdersSubscriber_Subscription", "CustComms.Cdp.Subscriber")
            .WithEnvironment("ServiceBusTrigger_OrdersSubscriber_Primary_ConnectionString", containerServiceBusConnection)
            .WithEnvironment("ServiceBusTrigger_OrdersSubscriber_Secondary_ConnectionString", containerServiceBusConnection)
            .WithEnvironment("ServiceBusTrigger_StudentSubscriber_Topic", "asos.marketing.cdp.student.subscriptions")
            .WithEnvironment("ServiceBusTrigger_StudentSubscriber_Subscription", "CustComms.Cdp.Subscriber")
            .WithEnvironment("ServiceBusTrigger_StudentSubscriber_Primary_ConnectionString", containerServiceBusConnection)
            .WithEnvironment("ServiceBusTrigger_StudentSubscriber_Secondary_ConnectionString", containerServiceBusConnection)
            .WithEnvironment("ServiceBusTrigger_BagSubscriber_Topic", "asos.marketing.cdp.bag")
            .WithEnvironment("ServiceBusTrigger_BagSubscriber_Subscription", "CustComms.Cdp.Subscriber")
            .WithEnvironment("ServiceBusTrigger_BagSubscriber_Primary_ConnectionString", containerServiceBusConnection)
            .WithEnvironment("ServiceBusTrigger_BagSubscriber_Secondary_ConnectionString", containerServiceBusConnection)
            .WithEnvironment("ServiceBusTrigger_LoyaltySubscriber_Topic", "asos.marketing.cdp.loyalty")
            .WithEnvironment("ServiceBusTrigger_LoyaltySubscriber_Subscription", "CustComms.Cdp.Subscriber")
            .WithEnvironment("ServiceBusTrigger_LoyaltySubscriber_ConnectionString", containerServiceBusConnection)
            .WithEnvironment("ServiceBusTrigger_ReturnsSubscriber_Topic", "asos.marketing.cdp.returns")
            .WithEnvironment("ServiceBusTrigger_ReturnsSubscriber_Subscription", "CustComms.Cdp.Subscriber")
            .WithEnvironment("ServiceBusTrigger_ReturnsSubscriber_ConnectionString", containerServiceBusConnection)
            .WithEnvironment("ServiceBusTrigger_AbandonSearchSubscriber_Topic", "asos.marketing.cdp.abandon.search")
            .WithEnvironment("ServiceBusTrigger_AbandonSearchSubscriber_Subscription", "CustComms.Cdp.Subscriber")
            .WithEnvironment("ServiceBusTrigger_AbandonSearchSubscriber_ConnectionString", containerServiceBusConnection)
            .WithEnvironment("ServiceBusTrigger_CepEventsSubscriber_Topic", "asos.marketing.cdp.cep.events")
            .WithEnvironment("ServiceBusTrigger_CepEventsSubscriber_Subscription", "CustComms.Cdp.Subscriber")
            .WithEnvironment("ServiceBusTrigger_CepEventsSubscriber_ConnectionString", containerServiceBusConnection);
    }

    private static ContainerBuilder WithBlobStorageConfiguration(this ContainerBuilder builder)
    {
        return builder
            .WithEnvironment("BlobStorage_ConnectionString", "UseDevelopmentStorage=true")
            .WithEnvironment("BlobStorage_StubsContainerName", "backinstock-api-stubs")
            .WithEnvironment("BlobStorage_ReferenceDataContainerName", "backinstock-api-reference-data");
    }

    private static ContainerBuilder WithServiceBusPublisherConfiguration(this ContainerBuilder builder, string containerServiceBusConnection)
    {
        return builder
            // Disable Service Bus publishing for containerized tests by setting exceptions threshold to 0
            // This makes the circuit breaker open immediately without attempting connections
            .WithEnvironment("ServiceBus_Publisher_ExceptionsAllowedBeforeBreaking", "0")
            .WithEnvironment("ServiceBus_Publisher_DurationOfBreak", "365.00:00:00") // Keep circuit open indefinitely
            .WithEnvironment("ServiceBus_Publisher_PrimaryConnectionString", containerServiceBusConnection)
            .WithEnvironment("ServiceBus_Publisher_SecondaryConnectionString", containerServiceBusConnection)
            .WithEnvironment("ServiceBus_Publisher_Topic", "asos.marketing.cdp.events")
            // Match the key names found in the BIS docker image appsettings.json (no extra underscores).
            .WithEnvironment("ServiceBus_PublisherPrimaryConnectionString", containerServiceBusConnection)
            .WithEnvironment("ServiceBus_PublisherSecondaryConnectionString", containerServiceBusConnection)
            .WithEnvironment("ServiceBus_PublisherTopicName", "asos.marketing.cdp.events")
            .WithEnvironment("ServiceBus_Publisher_UseManagedIdentity", "false")
            // Removed duplicate DurationOfBreak - already set to 365 days above to keep circuit open
            .WithEnvironment("SecondLevelRetryDeferralTimes", "00:00:10;00:00:30;00:01:00")
            .WithEnvironment("SecondLevelRetryExceptionDelay", "00:00:05")
            .WithEnvironment("ServiceBus__ConnectionString", containerServiceBusConnection)
            .WithEnvironment("IntegratorServiceBusTopicName", "asos.marketing.cdp.events")
            .WithEnvironment("IntegratorServiceBusSubscriptionName", "CustComms.Cdp.Subscriber")
            .WithEnvironment("CepEventsServiceBusTopicName", "asos.marketing.cdp.cep.events")
            .WithEnvironment("CepEventsServiceBusSubscriptionName", "CustComms.Cdp.Subscriber");
    }

    private static ContainerBuilder WithCosmosDbConfiguration(this ContainerBuilder builder, string cosmosDbEndpoint, string cosmosDbKey)
    {
        return builder
            // Match the key names from the API's appsettings.json
            .WithEnvironment("DocumentDb_EndpointUri", cosmosDbEndpoint)
            .WithEnvironment("DocumentDb_AuthorizationKey", cosmosDbKey)
            .WithEnvironment("DocumentDb_Id", "BackinstockStore")
            .WithEnvironment("DocumentDb_ConsistencyLevel", "BoundedStaleness")
            .WithEnvironment("DocumentDb_ConnectionMode", "Gateway")
            .WithEnvironment("DocumentDb_EnableRequestMetricsLogging", "true")
            // Disable SSL validation for the Cosmos emulator's self-signed certificate
            // This is safe for test environments but should NEVER be used in production
            .WithEnvironment("CosmosDb_DisableSSLValidation", "true");
    }

    private static ContainerBuilder WithFeatureFlags(this ContainerBuilder builder)
    {
        return builder
            .WithEnvironment("MessageDelaysInSeconds", "CustomerReturnRateCalculatedV1=0");
    }

    private static ContainerBuilder WithApplicationSettings(this ContainerBuilder builder)
    {
        return builder
            .WithEnvironment("ApiClientApplication", "Asos.Customer.BackInStock.Processor")
            .WithEnvironment("ApiClientPlatform", "Customer Communications")
            .WithEnvironment("ApiHttpClientTimeout", "00:00:30")
            .WithEnvironment("ApiRetryCount", "2")
            .WithEnvironment("ApiRetryIntervalSeconds", "1");
    }

    private static ContainerBuilder WithSimonDataRequestBuilderConfiguration(this ContainerBuilder builder)
    {
        return builder
            .WithEnvironment("SimonDataRequestBuilder_MicroserviceName", "ComponentTests")
            .WithEnvironment("SimonDataRequestBuilder_SimonDataPartnerId", "ComponentTestsPartnerId")
            .WithEnvironment("SimonDataRequestBuilder_SimonDataPartnerSecret", "ComponentTestsPartnerSecret")
            .WithEnvironment("SimonDataRequestBuilder_SimonDataDebug", "true");
    }

    private static ContainerBuilder WithFallbackDataConfiguration(this ContainerBuilder builder)
    {
        return builder
            .WithEnvironment("SubscriptionOptionsFallbackData", "1;GB;GBP;20.00;£20|2;DK;DKK;15.89;DKK15.89|3;GB;GBP;11.49;£11.49")
            .WithEnvironment("DeliveryCountryOptionsFallbackData", "GB;GBP;;55.99;£55.99|GB;GBP;PROP-GB;66.99;£66.99");
    }

    private static ContainerBuilder WithAbandonSearchConfiguration(this ContainerBuilder builder)
    {
        return builder
            .WithEnvironment("AbandonedSearch_ChannelLookupDictionary", "1=Web;2=App");
    }

    private static ContainerBuilder WithSamplingConfiguration(this ContainerBuilder builder)
    {
        return builder
            .WithEnvironment("Sampling_Enabled", "false")
            .WithEnvironment("Sampling_AllowedCustomerIdDigits", "1,2,3");
    }

    private static ContainerBuilder WithMessageDelaysConfiguration(this ContainerBuilder builder)
    {
        return builder
            .WithEnvironment("MessageDelaysInSeconds", "OrderConfirmedV2=30;ItemsCancelled=60");
    }

    private static ContainerBuilder WithShopConfiguration(this ContainerBuilder builder)
    {
        return builder
            .WithEnvironment("ShopAllowedShops", "asos,topshop")
            .WithEnvironment("ShopShopsToFilter", "topshop")
            .WithEnvironment("Shop_AllowedShops", "asos,topshop")
            .WithEnvironment("Shop_ShopsToFilter", "topshop");
    }

    private static ContainerBuilder WithApiClientConfiguration(this ContainerBuilder builder)
    {
        return builder
            .WithEnvironment("Api_ClientApplication", "Asos.Customer.BackInStock.Processor")
            .WithEnvironment("Api_ClientId", "component-test-client-id")
            .WithEnvironment("Api_ClientPlatform", "Customer Communications");
    }

        private static ContainerBuilder WithApiEndpointConfigurations(this ContainerBuilder builder, string wireMockBaseUrl)
    {
        return builder
            .WithSimonDataApiConfiguration(wireMockBaseUrl)
            .WithStoreCountriesApiConfiguration(wireMockBaseUrl)
            .WithPremierSubscriptionsApiConfiguration(wireMockBaseUrl)
            .WithSubscriptionOptionsApiConfiguration(wireMockBaseUrl)
            .WithDeliveryCountryOptionsApiConfiguration(wireMockBaseUrl)
            .WithStudentApiConfiguration(wireMockBaseUrl)
            .WithPreferencesApiConfiguration(wireMockBaseUrl)
            .WithProfileApiConfiguration(wireMockBaseUrl)
            .WithSimonDataPrivacyApiConfiguration(wireMockBaseUrl)
            .WithBagApiConfiguration(wireMockBaseUrl)
            .WithOrderDetailsApiConfiguration(wireMockBaseUrl);
    }

        private static ContainerBuilder WithSimonDataApiConfiguration(this ContainerBuilder builder, string wireMockBaseUrl)
    {
        return builder
            .WithEnvironment("Api_SimonData_BaseUri", wireMockBaseUrl)
            .WithEnvironment("Api_SimonData_Endpoint", "/batch")
            .WithEnvironment("Api_SimonData_HttpClientTimeout", "00:01:00")
            .WithEnvironment("Api_SimonData_RetryCount", "1")
            .WithEnvironment("Api_SimonData_RetryIntervalSeconds", "1")
            .WithEnvironment("Api_SimonData_UseStub", "false");
    }

        private static ContainerBuilder WithStoreCountriesApiConfiguration(this ContainerBuilder builder, string wireMockBaseUrl)
    {
        return builder
            .WithEnvironment("Api_StoreCountries_BaseUri", wireMockBaseUrl)
            .WithEnvironment("Api_StoreCountries_Endpoint", "/store-countries")
            .WithEnvironment("Api_StoreCountries_HttpClientTimeout", "00:01:00")
            .WithEnvironment("Api_StoreCountries_RetryCount", "1")
            .WithEnvironment("Api_StoreCountries_RetryIntervalSeconds", "1")
            .WithEnvironment("Api_StoreCountries_UseStub", "true");
    }

        private static ContainerBuilder WithPremierSubscriptionsApiConfiguration(this ContainerBuilder builder, string wireMockBaseUrl)
    {
        return builder
            .WithEnvironment("Api_PremierSubscriptions_BaseUri", wireMockBaseUrl)
            .WithEnvironment("Api_PremierSubscriptions_Endpoint", "/premier-subscriptions")
            .WithEnvironment("Api_PremierSubscriptions_ExpiredTermUsageEndpoint", "/premier-subscriptions/expired-term-usage")
            .WithEnvironment("Api_PremierSubscriptions_HttpClientTimeout", "00:01:00")
            .WithEnvironment("Api_PremierSubscriptions_RetryCount", "1")
            .WithEnvironment("Api_PremierSubscriptions_RetryIntervalSeconds", "1")
            .WithEnvironment("Api_PremierSubscriptions_UseStub", "true");
    }

        private static ContainerBuilder WithSubscriptionOptionsApiConfiguration(this ContainerBuilder builder, string wireMockBaseUrl)
    {
        return builder
            .WithEnvironment("Api_SubscriptionOptions_BaseUri", wireMockBaseUrl)
            .WithEnvironment("Api_SubscriptionOptions_Endpoint", "/subscription-options")
            .WithEnvironment("Api_SubscriptionOptions_HttpClientTimeout", "00:01:00")
            .WithEnvironment("Api_SubscriptionOptions_RetryCount", "1")
            .WithEnvironment("Api_SubscriptionOptions_RetryIntervalSeconds", "1")
            .WithEnvironment("Api_SubscriptionOptions_UseStub", "true");
    }

        private static ContainerBuilder WithDeliveryCountryOptionsApiConfiguration(this ContainerBuilder builder, string wireMockBaseUrl)
    {
        return builder
            .WithEnvironment("Api_DeliveryCountryOptions_BaseUri", wireMockBaseUrl)
            .WithEnvironment("Api_DeliveryCountryOptions_Endpoint", "/delivery-country-options")
            .WithEnvironment("Api_DeliveryCountryOptions_HttpClientTimeout", "00:01:00")
            .WithEnvironment("Api_DeliveryCountryOptions_RetryCount", "1")
            .WithEnvironment("Api_DeliveryCountryOptions_RetryIntervalSeconds", "1")
            .WithEnvironment("Api_DeliveryCountryOptions_UseStub", "true");
    }

        private static ContainerBuilder WithStudentApiConfiguration(this ContainerBuilder builder, string wireMockBaseUrl)
    {
        return builder
            .WithEnvironment("Api_Student_BaseUri", wireMockBaseUrl)
            .WithEnvironment("Api_Student_Endpoint", "/student")
            .WithEnvironment("Api_Student_HttpClientTimeout", "00:01:00")
            .WithEnvironment("Api_Student_RetryCount", "1")
            .WithEnvironment("Api_Student_RetryIntervalSeconds", "1")
            .WithEnvironment("Api_Student_UseStub", "true");
    }

        private static ContainerBuilder WithPreferencesApiConfiguration(this ContainerBuilder builder, string wireMockBaseUrl)
    {
        return builder
            .WithEnvironment("Api_Preferences_BaseUri", wireMockBaseUrl)
            .WithEnvironment("Api_Preferences_Endpoint", "/preferences")
            .WithEnvironment("Api_Preferences_HttpClientTimeout", "00:01:00")
            .WithEnvironment("Api_Preferences_RetryCount", "1")
            .WithEnvironment("Api_Preferences_RetryIntervalSeconds", "1")
            .WithEnvironment("Api_Preferences_UseStub", "true");
    }

        private static ContainerBuilder WithProfileApiConfiguration(this ContainerBuilder builder, string wireMockBaseUrl)
    {
        return builder
            .WithEnvironment("Api_Profile_BaseUri", wireMockBaseUrl)
            .WithEnvironment("Api_Profile_Endpoint", "/profile")
            .WithEnvironment("Api_Profile_HttpClientTimeout", "00:01:00")
            .WithEnvironment("Api_Profile_RetryCount", "1")
            .WithEnvironment("Api_Profile_RetryIntervalSeconds", "1")
            .WithEnvironment("Api_Profile_UseStub", "true");
    }

        private static ContainerBuilder WithSimonDataPrivacyApiConfiguration(this ContainerBuilder builder, string wireMockBaseUrl)
    {
        return builder
            .WithEnvironment("Api_SimonDataPrivacy_BaseUri", wireMockBaseUrl)
            .WithEnvironment("Api_SimonDataPrivacy_Endpoint", "/privacy")
            .WithEnvironment("Api_SimonDataPrivacy_HttpClientTimeout", "00:01:00")
            .WithEnvironment("Api_SimonDataPrivacy_RetryCount", "1")
            .WithEnvironment("Api_SimonDataPrivacy_RetryIntervalSeconds", "1")
            .WithEnvironment("Api_SimonDataPrivacy_UseStub", "true")
            .WithEnvironment("Api_SimonDataPrivacy_AuthToken", "test-auth-token");
    }

        private static ContainerBuilder WithBagApiConfiguration(this ContainerBuilder builder, string wireMockBaseUrl)
    {
        return builder
            .WithEnvironment("Api_Bag_BaseUri", wireMockBaseUrl)
            .WithEnvironment("Api_Bag_Endpoint", "/bag")
            .WithEnvironment("Api_Bag_HttpClientTimeout", "00:01:00")
            .WithEnvironment("Api_Bag_RetryCount", "1")
            .WithEnvironment("Api_Bag_RetryIntervalSeconds", "1")
            .WithEnvironment("Api_Bag_UseStub", "true");
    }

        private static ContainerBuilder WithOrderDetailsApiConfiguration(this ContainerBuilder builder, string wireMockBaseUrl)
    {
        return builder
            .WithEnvironment("Api_OrderDetails_BaseUri", wireMockBaseUrl)
            .WithEnvironment("Api_OrderDetails_Endpoint", "/order-details")
            .WithEnvironment("Api_OrderDetails_HttpClientTimeout", "00:01:00")
            .WithEnvironment("Api_OrderDetails_RetryCount", "1")
            .WithEnvironment("Api_OrderDetails_RetryIntervalSeconds", "1")
            .WithEnvironment("Api_OrderDetails_UseStub", "true");
    }
}
