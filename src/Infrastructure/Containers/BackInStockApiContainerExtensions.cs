 using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace Asos.Customer.BackInStock.Sit.Testcontainers.Infrastructure.Containers;

public static class BackInStockApiContainerExtensions
{
    public static ContainerBuilder ConfigureBackInStockApiEnvironmentLocalDev(
        this ContainerBuilder builder,
        string serviceBusConnectionString)
    {
        return builder
            .WithEnvironment("ASPNETCORE_URLS", "http://+:8080")
            .WithEnvironment("ServiceBus__ConnectionString", serviceBusConnectionString)
            .WithEnvironment("BIS_SIT_RUNNING_IN_CONTAINERS", "true");
    }
}
 