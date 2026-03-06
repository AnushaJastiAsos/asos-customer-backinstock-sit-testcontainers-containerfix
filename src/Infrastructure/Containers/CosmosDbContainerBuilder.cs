
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Networks;
using Microsoft.Azure.Cosmos;

namespace Asos.Customer.BackInStock.Sit.Testcontainers.Infrastructure.Containers;

public static class CosmosDbContainerBuilder
{
    // Standard Cosmos DB Emulator key (same for all emulator instances)
    public const string EmulatorKey = "C2y6yDjf5/R+ob0N8A7Cgv30VRDJIWEHLM+4QDU5DE2nQ9nDuVTqobD4b8mGGyPMbIZnqyMsEcaGQy67XIw/Jw==";
    
    private const string DatabaseId = "BackinstockStore";
    private const string ContainerName = "CustomerVariants";
    private const string ContainerAlias = "cosmosdb-emulator";

    public static async Task<(IContainer Container, string Endpoint, string Key)> CreateAsync(INetwork network)
    {
        Console.WriteLine("Starting Cosmos DB Emulator...");

        var keepContainersValue = Environment.GetEnvironmentVariable("KEEP_CONTAINERS");
        var keepContainers = string.Equals(keepContainersValue, "true", StringComparison.OrdinalIgnoreCase);

        // The Linux Cosmos DB Emulator
        var container = new ContainerBuilder()
            .WithImage("mcr.microsoft.com/cosmosdb/linux/azure-cosmos-emulator:latest")
            .WithCleanUp(!keepContainers)
            // Join shared network for container-to-container communication
            .WithNetwork(network)
            .WithNetworkAliases(ContainerAlias)
            // Emulator exposes multiple ports:
            // - 8081: HTTPS endpoint for Cosmos DB API
            // - 10250-10255: Additional gateway ports
            .WithPortBinding(8081, true)
            .WithPortBinding(10251, true)
            .WithPortBinding(10252, true)
            .WithPortBinding(10253, true)
            .WithPortBinding(10254, true)
            // Emulator configuration
            .WithEnvironment("AZURE_COSMOS_EMULATOR_PARTITION_COUNT", "3")
            .WithEnvironment("AZURE_COSMOS_EMULATOR_ENABLE_DATA_PERSISTENCE", "false")
            .WithEnvironment("AZURE_COSMOS_EMULATOR_IP_ADDRESS_OVERRIDE", "127.0.0.1")
            // Disable rate limiting for faster tests
            .WithEnvironment("AZURE_COSMOS_EMULATOR_ENABLE_RATE_LIMITING", "false")
            .Build();

        await container.StartAsync();

        // Cosmos DB emulator can take 60-90 seconds to fully initialize on first start
        // Give it time to start before trying to connect
        Console.WriteLine("  Waiting for Cosmos DB Emulator to initialize (60s)...");
        await Task.Delay(TimeSpan.FromSeconds(60));

        var httpsPort = container.GetMappedPublicPort(8081);
        var endpoint = $"https://localhost:{httpsPort}";

        Console.WriteLine($"✓ Cosmos DB Emulator started at {endpoint}");
        Console.WriteLine("  Initializing database schema (this may take additional time)...");

        // Initialize the database and collections with retries
        await InitializeDatabaseAsync(endpoint, EmulatorKey);

        Console.WriteLine($"✓ Cosmos DB ready. Database: {DatabaseId}, Container: {ContainerName}");

        return (container, endpoint, EmulatorKey);
    }

    /// <summary>
    /// Creates the database and container required by the BackInStock API.
    /// Based on the API's Cosmos DB schema requirements.
    /// Includes retry logic as the emulator can be slow to fully initialize.
    /// </summary>
    private static async Task InitializeDatabaseAsync(string endpoint, string key)
    {
        // SSL certificate validation - the emulator uses self-signed certs
        // For test environments, we disable validation
        var cosmosClientOptions = new CosmosClientOptions
        {
            HttpClientFactory = () =>
            {
                var httpMessageHandler = new HttpClientHandler
                {
                    ServerCertificateCustomValidationCallback = (_, _, _, _) => true
                };
                return new HttpClient(httpMessageHandler);
            },
            ConnectionMode = ConnectionMode.Gateway,
            LimitToEndpoint = true,
            RequestTimeout = TimeSpan.FromSeconds(30) // Shorter timeout per request
        };

        const int maxRetries = 10; // Increased from 5 to handle slow emulator startup
        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            try
            {
                using var client = new CosmosClient(endpoint, key, cosmosClientOptions);

                // Create database
                Console.WriteLine($"    Attempt {attempt}/{maxRetries}: Creating database...");
                var databaseResponse = await client.CreateDatabaseIfNotExistsAsync(
                    id: DatabaseId,
                    throughput: 400 // Minimum throughput for testing
                );

                var database = databaseResponse.Database;

                // Create container with partition key
                // The BackInStock API uses customerId as the partition key
                var containerProperties = new ContainerProperties
                {
                    Id = ContainerName,
                    PartitionKeyPath = "/customerId"
                };

                Console.WriteLine($"    Creating container...");
                await database.CreateContainerIfNotExistsAsync(
                    containerProperties: containerProperties,
                    throughput: 400
                );

                Console.WriteLine("    ✓ Database schema initialized successfully");
                return; // Success!
            }
            catch (Exception ex) when (attempt < maxRetries)
            {
                Console.WriteLine($"    Attempt {attempt} failed: {ex.Message}");
                Console.WriteLine($"    Waiting 30 seconds before retry...");
                await Task.Delay(TimeSpan.FromSeconds(30)); // Increased from 15 to allow more emulator startup time
            }
        }

        // If we get here, all retries failed
        throw new InvalidOperationException(
            $"Failed to initialize Cosmos DB database after {maxRetries} attempts. " +
            "The emulator may need more time to start, or there may be a certificate issue.");
    }

    /// <summary>
    /// Gets the connection string format for containers to access Cosmos DB.
    /// Containers use host.docker.internal to reach the host's published ports.
    /// </summary>
    public static string GetDockerToHostEndpoint(int hostPort)
    {
        return $"https://host.docker.internal:{hostPort}";
    }

    /// <summary>
    /// Gets the endpoint for container-to-container communication within the shared Docker network.
    /// Uses the container's network alias for DNS resolution.
    /// </summary>
    public static string GetContainerToContainerEndpoint()
    {
        return $"https://{ContainerAlias}:8081";
    }
}
