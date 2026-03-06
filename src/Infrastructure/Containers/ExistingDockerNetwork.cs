using DotNet.Testcontainers.Networks;

namespace Asos.Customer.BackInStock.Sit.Testcontainers.Infrastructure.Containers;

internal sealed class ExistingDockerNetwork : INetwork
{
    public ExistingDockerNetwork(string name)
    {
        Name = name;
    }

    public string Name { get; }

    public Task CreateAsync(CancellationToken ct = default) => Task.CompletedTask;

    public Task DeleteAsync(CancellationToken ct = default) => Task.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
