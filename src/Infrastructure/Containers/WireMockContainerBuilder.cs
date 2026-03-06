using DotNet.Testcontainers.Networks;
using DotNet.Testcontainers.Configurations;
using WireMock.Client;
using WireMock.Net.Testcontainers;
using Asos.Customer.BackInStock.Sit.Testcontainers.Infrastructure.Containers;

namespace Asos.Customer.BackInStock.Sit.Testcontainers.Infrastructure.Containers;

public static class WireMockContainerBuilder
{
    private const string ContainerAlias = "wiremock";

    public static async Task<WireMockContainer> CreateAsync(INetwork network)
    {
        Console.WriteLine("Starting WireMock...");

        var container = new WireMock.Net.Testcontainers.WireMockContainerBuilder()
            .WithNetwork(network)
            .WithNetworkAliases(ContainerAlias)
            .Build();

        await container.StartAsync();

        Console.WriteLine($"\u2713 WireMock started at {container.GetPublicUrl()}");

        return container;
    }

    /// <summary>
    /// Gets the URL for container-to-container communication within the shared Docker network.
    /// Uses the container's network alias for DNS resolution.
    /// </summary>
    public static string GetContainerToContainerUrl()
    {
        return $"http://{ContainerAlias}:8080";
    }

    public static async Task ConfigureWireMockMappingsAsync(IWireMockAdminApi adminClient)
    {
        // Simon Data Batch API
        await adminClient.PostMappingAsync(new WireMock.Admin.Mappings.MappingModel
        {
            Request = new WireMock.Admin.Mappings.RequestModel
            {
                Path = "/batch",
                Methods = new[] { "POST" }
            },
            Response = new WireMock.Admin.Mappings.ResponseModel
            {
                StatusCode = 200,
                BodyAsJson = new { success = true, message = "Data received" }
            }
        });

        // Simon Data Privacy API
        await adminClient.PostMappingAsync(new WireMock.Admin.Mappings.MappingModel
        {
            Request = new WireMock.Admin.Mappings.RequestModel
            {
                Path = "/privacy",
                Methods = new[] { "POST", "GET", "DELETE" }
            },
            Response = new WireMock.Admin.Mappings.ResponseModel
            {
                StatusCode = 200,
                BodyAsJson = new { success = true }
            }
        });

        // Store Countries API
        await adminClient.PostMappingAsync(new WireMock.Admin.Mappings.MappingModel
        {
            Request = new WireMock.Admin.Mappings.RequestModel
            {
                Path = "/store-countries",
                Methods = new[] { "GET" }
            },
            Response = new WireMock.Admin.Mappings.ResponseModel
            {
                StatusCode = 200,
                BodyAsJson = new { countries = new[] { "GB", "US", "FR" } }
            }
        });

        // Premier Subscriptions API
        await adminClient.PostMappingAsync(new WireMock.Admin.Mappings.MappingModel
        {
            Request = new WireMock.Admin.Mappings.RequestModel
            {
                Path = "/premier-subscriptions",
                Methods = new[] { "GET" }
            },
            Response = new WireMock.Admin.Mappings.ResponseModel
            {
                StatusCode = 200,
                BodyAsJson = new { subscriptions = new object[] { } }
            }
        });

        // Premier Subscriptions Expired Term Usage API
        await adminClient.PostMappingAsync(new WireMock.Admin.Mappings.MappingModel
        {
            Request = new WireMock.Admin.Mappings.RequestModel
            {
                Path = "/premier-subscriptions/expired-term-usage",
                Methods = new[] { "GET" }
            },
            Response = new WireMock.Admin.Mappings.ResponseModel
            {
                StatusCode = 200,
                BodyAsJson = new { usage = new object[] { } }
            }
        });

        // Subscription Options API
        await adminClient.PostMappingAsync(new WireMock.Admin.Mappings.MappingModel
        {
            Request = new WireMock.Admin.Mappings.RequestModel
            {
                Path = "/subscription-options",
                Methods = new[] { "GET" }
            },
            Response = new WireMock.Admin.Mappings.ResponseModel
            {
                StatusCode = 200,
                BodyAsJson = new { options = new object[] { } }
            }
        });

        // Delivery Country Options API
        await adminClient.PostMappingAsync(new WireMock.Admin.Mappings.MappingModel
        {
            Request = new WireMock.Admin.Mappings.RequestModel
            {
                Path = "/delivery-country-options",
                Methods = new[] { "GET" }
            },
            Response = new WireMock.Admin.Mappings.ResponseModel
            {
                StatusCode = 200,
                BodyAsJson = new { options = new object[] { } }
            }
        });

        // Student API
        await adminClient.PostMappingAsync(new WireMock.Admin.Mappings.MappingModel
        {
            Request = new WireMock.Admin.Mappings.RequestModel
            {
                Path = "/student",
                Methods = new[] { "GET", "POST" }
            },
            Response = new WireMock.Admin.Mappings.ResponseModel
            {
                StatusCode = 200,
                BodyAsJson = new { isStudent = false }
            }
        });

        // Preferences API
        await adminClient.PostMappingAsync(new WireMock.Admin.Mappings.MappingModel
        {
            Priority = 10,
            Request = new WireMock.Admin.Mappings.RequestModel
            {
                Path = "/preferences",
                Methods = new[] { "GET", "POST" }
            },
            Response = new WireMock.Admin.Mappings.ResponseModel
            {
                StatusCode = 200,
                BodyAsJson = new { preferences = new object[] { } }
            }
        });

        // Profile API
        await adminClient.PostMappingAsync(new WireMock.Admin.Mappings.MappingModel
        {
            Priority = 10,
            Request = new WireMock.Admin.Mappings.RequestModel
            {
                Path = "/profile",
                Methods = new[] { "GET" }
            },
            Response = new WireMock.Admin.Mappings.ResponseModel
            {
                StatusCode = 200,
                BodyAsJson = new 
                { 
                    customerId = "12345",
                    email = "test@example.com",
                    firstName = "Test",
                    lastName = "User"
                }
            }
        });

        // Bag API
        await adminClient.PostMappingAsync(new WireMock.Admin.Mappings.MappingModel
        {
            Request = new WireMock.Admin.Mappings.RequestModel
            {
                Path = "/bag",
                Methods = new[] { "GET" }
            },
            Response = new WireMock.Admin.Mappings.ResponseModel
            {
                StatusCode = 200,
                BodyAsJson = new { items = new object[] { } }
            }
        });

        // Order Details API
        await adminClient.PostMappingAsync(new WireMock.Admin.Mappings.MappingModel
        {
            Request = new WireMock.Admin.Mappings.RequestModel
            {
                Path = "/order-details",
                Methods = new[] { "GET" }
            },
            Response = new WireMock.Admin.Mappings.ResponseModel
            {
                StatusCode = 200,
                BodyAsJson = new 
                { 
                    orderId = "ORD-12345",
                    status = "Confirmed",
                    items = new object[] { }
                }
            }
        });

        Console.WriteLine("✓ WireMock mappings configured for all APIs");
    }
}
