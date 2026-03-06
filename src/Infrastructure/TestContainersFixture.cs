
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Networks;
using WireMock.Net.Testcontainers;
using WireMock.Client;
using Asos.Customer.BackInStock.Sit.Testcontainers.Infrastructure.Containers;

namespace Asos.Customer.BackInStock.Sit.Testcontainers.Infrastructure;

public class TestContainersFixture : IAsyncLifetime, IAsyncDisposable
{
    private INetwork? _network;
    private IContainer? _cosmosDbContainer;
    private WireMockContainer? _wireMockContainer;
    private IContainer? _apiContainer;
    private bool _useExternalApi;

    public string CosmosDbEndpoint { get; private set; } = string.Empty;
    public string CosmosDbKey { get; private set; } = string.Empty;
    public string StubBaseUrl { get; private set; } = string.Empty;
    public string ApiBaseUrl { get; private set; } = string.Empty;
    public WireMock.Client.IWireMockAdminApi? WireMockAdminClient { get; private set; }
    public IContainer? SubscriberContainer => _apiContainer;

    /// <summary>
    /// True only when the API container has been started by Testcontainers.
    /// (External API usage does not count as "started".)
    /// </summary>
    public bool IsApiStarted => _apiContainer != null;

    /// <summary>
    /// True when BIS_API_BASE_URL is set and tests are targeting an externally deployed API.
    /// </summary>
    public bool IsUsingExternalApi => _useExternalApi;
    public string? ApiStartFailureReason { get; private set; }

    public async Task InitializeAsync()
    {
        Console.WriteLine("=== Starting Testcontainers Infrastructure ===");

        // Create shared Docker network for container-to-container communication
        _network = await NetworkContainerBuilder.CreateAsync();
        
        await StartCosmosDbEmulatorAsync();
        await StartWireMockAsync();
        await StartBackInStockApiAsync();

        Console.WriteLine("=== All containers started successfully ===");
    }

    private async Task StartCosmosDbEmulatorAsync()
    {
        Console.WriteLine("Starting Cosmos DB Emulator container...");
        (_cosmosDbContainer, CosmosDbEndpoint, CosmosDbKey) = await CosmosDbContainerBuilder.CreateAsync(_network!);
        Console.WriteLine($"✓ Cosmos DB Emulator ready. Endpoint: {CosmosDbEndpoint}");
    }

    private async Task StartWireMockAsync()
    {
        Console.WriteLine("Starting WireMock container...");
        _wireMockContainer = await Containers.WireMockContainerBuilder.CreateAsync(_network!);
        StubBaseUrl = _wireMockContainer.GetPublicUrl();
        WireMockAdminClient = _wireMockContainer.CreateWireMockAdminClient();

        Console.WriteLine($"✓ WireMock started at {StubBaseUrl}");
        await Containers.WireMockContainerBuilder.ConfigureWireMockMappingsAsync(WireMockAdminClient);
        Console.WriteLine($"✓ WireMock ready. StubBaseUrl: {StubBaseUrl}");
    }

    private async Task StartBackInStockApiAsync()
    {
        var externalApiBaseUrl = TestConfiguration.ApiBaseUrlOverride;
        if (!string.IsNullOrWhiteSpace(externalApiBaseUrl))
        {
            if (!Uri.TryCreate(externalApiBaseUrl, UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                throw new InvalidOperationException(
                    "BIS_API_BASE_URL must be an absolute http/https URL (e.g. 'https://api.asosservices.com').");
            }

            _useExternalApi = true;
            ApiBaseUrl = uri.ToString().TrimEnd('/');
            Console.WriteLine($"BackInStock API BaseUrl (external) = {ApiBaseUrl}");
            return;
        }

        _useExternalApi = false;

        if (_cosmosDbContainer == null)
        {
            throw new InvalidOperationException("CosmosDB container not started.");
        }

        // Use container-to-container communication via shared network
        // Service Bus is disabled - API uses circuit breaker to prevent connection attempts
        var apiServiceBusConnectionString = "Endpoint=sb://dummy-servicebus.servicebus.windows.net/;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=dummykey";
        var apiCosmosDbEndpoint = CosmosDbContainerBuilder.GetContainerToContainerEndpoint();
        var apiWireMockBaseUrl = Containers.WireMockContainerBuilder.GetContainerToContainerUrl();

        try
        {
            _apiContainer = await ApiContainerBuilder.CreateAsync(
                _network!,
                apiServiceBusConnectionString, 
                apiCosmosDbEndpoint,
                CosmosDbKey,
                apiWireMockBaseUrl);
        }
        catch (Exception ex)
        {
            ApiStartFailureReason = ex.Message;
            Console.WriteLine("!! BackInStock API container failed to start.");
            Console.WriteLine($"!! Reason: {ex.Message}");
            throw;
        }

        var apiPort = _apiContainer.GetMappedPublicPort(8080);
        ApiBaseUrl = $"http://localhost:{apiPort}";
        Console.WriteLine($"BackInStock API BaseUrl (container) = {ApiBaseUrl}");
    }

    private static string ToDockerToHostUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return url;
        }

        // Swap loopback hosts so containers can call it via the Docker host.
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return url;
        }

        if (!uri.IsLoopback)
        {
            return url;
        }

        var builder = new UriBuilder(uri)
        {
            Host = "host.docker.internal"
        };

        return builder.Uri.ToString().TrimEnd('/');
    }

    public async Task DisposeAsync() // For IAsyncLifetime
    {
        Console.WriteLine("=== Stopping Testcontainers Infrastructure ===");

        var keepContainersValue = Environment.GetEnvironmentVariable("KEEP_CONTAINERS");
        var keepContainers = string.Equals(keepContainersValue, "true", StringComparison.OrdinalIgnoreCase);
        if (keepContainers)
        {
            Console.WriteLine("KEEP_CONTAINERS=true: leaving containers running for debugging.");
            if (_apiContainer != null)
            {
                Console.WriteLine($"BackInStock API container id: {_apiContainer.Id}");
                Console.WriteLine($"BackInStock API BaseUrl: {ApiBaseUrl}");
            }
            if (_wireMockContainer != null)
            {
                Console.WriteLine($"WireMock container id: {_wireMockContainer.Id}");
                Console.WriteLine($"WireMock BaseUrl: {StubBaseUrl}");
            }
            if (_cosmosDbContainer != null)
            {
                Console.WriteLine($"CosmosDB container id: {_cosmosDbContainer.Id}");
                Console.WriteLine($"CosmosDB Endpoint: {CosmosDbEndpoint}");
            }
            return;
        }

    try
    {
        if (_apiContainer != null)
        {
            Console.WriteLine("Stopping BackInStock API...");
            await _apiContainer.DisposeAsync(); 
            _apiContainer = null;
        }

        if (_wireMockContainer != null)
        {
            Console.WriteLine("Stopping WireMock...");
            await _wireMockContainer.DisposeAsync();
            _wireMockContainer = null;
        }

        if (_cosmosDbContainer != null)
        {
            Console.WriteLine("Stopping Cosmos DB Emulator...");
            await _cosmosDbContainer.DisposeAsync();
            _cosmosDbContainer = null;
        }
    }
    finally
    {
        Console.WriteLine("=== All containers stopped ===");
    }
    }

    async ValueTask IAsyncDisposable.DisposeAsync() // For IAsyncDisposable
    {
        await DisposeAsync();
    }
    public async Task<string> GetSubscriberLogsAsync()
    {
        if (_useExternalApi || _apiContainer == null)
            return string.Empty;

        var (stdout, stderr) = await _apiContainer.GetLogsAsync();
        return stdout + stderr;
    }

    public async Task<List<string>> GetSubscriberLogsByPatternAsync(string pattern)
    {
        var logs = await GetSubscriberLogsAsync();
        return logs.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
            .Where(line => line.Contains(pattern, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    public async Task<List<string>> GetSubscriberExceptionLogsAsync()
    {
        return await GetSubscriberLogsByPatternAsync("Exception");
    }

    public async Task<List<string>> GetSubscriberMessageLogsAsync()
    {
        var logs = new List<string>();
        logs.AddRange(await GetSubscriberLogsByPatternAsync("message"));
        logs.AddRange(await GetSubscriberLogsByPatternAsync("received"));
        logs.AddRange(await GetSubscriberLogsByPatternAsync("processed"));
        return logs.Distinct().ToList();
    }

    public async Task<string> GetSimonStubLogsAsync()
    {
        if (_wireMockContainer == null)
            return string.Empty;

        var (stdout, stderr) = await _wireMockContainer.GetLogsAsync();
        return stdout + stderr;
    }
}
