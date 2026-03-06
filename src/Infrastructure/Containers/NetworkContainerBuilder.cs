using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Networks;
using Docker.DotNet;
using Docker.DotNet.Models;
using System.Net;
using System.Net.Sockets;

namespace Asos.Customer.BackInStock.Sit.Testcontainers.Infrastructure.Containers;

public static class NetworkContainerBuilder
{
    private const string NetworkName = "bis-sit-network";

    public static async Task<INetwork> CreateAsync()
    {
        // Always use a single, named user-defined bridge network for all containers.
        // If Docker's default address pools are exhausted, we create the network with an explicit subnet.

        if (await DockerNetworkExists(NetworkName))
        {
            Console.WriteLine($"✓ Reusing existing network: {NetworkName}");
            return new ExistingDockerNetwork(NetworkName);
        }

        Console.WriteLine($"Creating Docker network '{NetworkName}'...");
        await EnsureDockerNetworkExistsAsync(NetworkName);
        Console.WriteLine($"✓ Network ensured: {NetworkName}");

        // Return a network wrapper that does not attempt to (re)create/delete the network.
        // This prevents Testcontainers from triggering Docker network creation again.
        return new ExistingDockerNetwork(NetworkName);
    }

    private static async Task EnsureDockerNetworkExistsAsync(string name)
    {
        using var client = new DockerClientConfiguration().CreateClient();

        // Allow overriding subnet if you want to force a specific value.
        // Example: $env:BIS_DOCKER_NETWORK_SUBNET = "10.250.0.0/24"
        var forcedSubnet = Environment.GetEnvironmentVariable("BIS_DOCKER_NETWORK_SUBNET");

        var existingSubnets = await GetExistingSubnetsAsync(client);

        var candidateSubnets = new List<string>();
        if (!string.IsNullOrWhiteSpace(forcedSubnet))
        {
            candidateSubnets.Add(forcedSubnet);
        }

        // Prefer a high 10.x range to reduce overlap with common corporate/VPN ranges.
        // Try multiple /24s.
        for (var i = 0; i < 50; i++)
        {
            candidateSubnets.Add($"10.250.{i}.0/24");
        }

        Exception? lastError = null;
        foreach (var subnet in candidateSubnets.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (OverlapsAny(subnet, existingSubnets))
            {
                continue;
            }

            var gateway = GetGatewayForSubnet(subnet);
            try
            {
                await client.Networks.CreateNetworkAsync(new NetworksCreateParameters
                {
                    Name = name,
                    Driver = "bridge",
                    CheckDuplicate = true,
                    IPAM = new IPAM
                    {
                        Config = new List<IPAMConfig>
                        {
                            new()
                            {
                                Subnet = subnet,
                                Gateway = gateway
                            }
                        }
                    }
                });

                return;
            }
            catch (Docker.DotNet.DockerApiException ex) when (ex.StatusCode == HttpStatusCode.Conflict)
            {
                // Someone else created it concurrently.
                return;
            }
            catch (Docker.DotNet.DockerApiException ex)
            {
                lastError = ex;

                // If the chosen subnet overlaps, try the next one.
                if (ex.ResponseBody != null && ex.ResponseBody.Contains("overlap", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // If Docker says pools are exhausted, explicit subnet should normally avoid it.
                // Still, try the next candidate before giving up.
                if (ex.ResponseBody != null && ex.ResponseBody.Contains("address pools have been fully subnetted", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                throw;
            }
        }

        throw new InvalidOperationException(
            "Unable to create the Docker network because Docker cannot allocate a non-overlapping subnet. " +
            "Try `docker network prune -f` or set BIS_DOCKER_NETWORK_SUBNET to an unused CIDR (e.g. 10.250.200.0/24).",
            lastError);
    }

    private static async Task<List<string>> GetExistingSubnetsAsync(DockerClient client)
    {
        var networks = await client.Networks.ListNetworksAsync(new NetworksListParameters());
        return networks
            .SelectMany(n => n.IPAM?.Config ?? Array.Empty<IPAMConfig>())
            .Select(c => c.Subnet)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Cast<string>()
            .ToList();
    }

    private static bool OverlapsAny(string candidateCidr, List<string> existingCidrs)
    {
        if (!TryParseCidr(candidateCidr, out var candidateNetwork, out var candidateMaskBits))
        {
            return true;
        }

        foreach (var existing in existingCidrs)
        {
            if (!TryParseCidr(existing, out var existingNetwork, out var existingMaskBits))
            {
                continue;
            }

            if (CidrsOverlap(candidateNetwork, candidateMaskBits, existingNetwork, existingMaskBits))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryParseCidr(string cidr, out uint network, out int maskBits)
    {
        network = 0;
        maskBits = 0;

        var parts = cidr.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length != 2)
        {
            return false;
        }

        if (!IPAddress.TryParse(parts[0], out var ip) || ip.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        if (!int.TryParse(parts[1], out maskBits) || maskBits < 0 || maskBits > 32)
        {
            return false;
        }

        network = ToUInt32(ip) & Mask(maskBits);
        return true;
    }

    private static bool CidrsOverlap(uint netA, int bitsA, uint netB, int bitsB)
    {
        var startA = netA;
        var endA = netA | ~Mask(bitsA);
        var startB = netB;
        var endB = netB | ~Mask(bitsB);
        return startA <= endB && startB <= endA;
    }

    private static string GetGatewayForSubnet(string cidr)
    {
        // Gateway = network + 1
        if (!TryParseCidr(cidr, out var net, out _))
        {
            return string.Empty;
        }

        var gateway = net + 1;
        return FromUInt32(gateway).ToString();
    }

    private static uint ToUInt32(IPAddress ip)
    {
        var bytes = ip.GetAddressBytes();
        return ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
    }

    private static IPAddress FromUInt32(uint value)
    {
        var bytes = new byte[]
        {
            (byte)(value >> 24),
            (byte)(value >> 16),
            (byte)(value >> 8),
            (byte)value
        };
        return new IPAddress(bytes);
    }

    private static uint Mask(int bits)
    {
        return bits == 0 ? 0u : uint.MaxValue << (32 - bits);
    }

    private static async Task<bool> DockerNetworkExists(string name)
    {
        using var client = new DockerClientConfiguration().CreateClient();
        // Do NOT rely on Docker filter semantics here; list all and compare exact names.
        var networks = await client.Networks.ListNetworksAsync(new NetworksListParameters());
        return networks.Any(n => string.Equals(n.Name, name, StringComparison.OrdinalIgnoreCase));
    }
}
