using WireMock.Client;

namespace Asos.Customer.BackInStock.Sit.Testcontainers.Infrastructure;

public class BackInStockStubClient : IDisposable
{
    private readonly WireMock.Client.IWireMockAdminApi _adminClient;

    public BackInStockStubClient(string baseUrl, WireMock.Client.IWireMockAdminApi? adminClient = null)
    {
        if (adminClient != null)
        {
            _adminClient = adminClient;
        }
        else
        {
            _adminClient = RestEase.RestClient.For<WireMock.Client.IWireMockAdminApi>(baseUrl);
        }
    }

    public async Task<int> GetRequestCountAsync()
    {
        var requests = await _adminClient.GetRequestsAsync();
        return requests?.Count ?? 0;
    }

    public async Task<List<JObject>> GetAllRequestsAsync()
    {
        var requests = await _adminClient.GetRequestsAsync();
        if (requests == null)
            return new List<JObject>();

        return requests.Select(r => JObject.FromObject(r)).ToList();
    }

    public async Task<JObject?> GetLastRequestAsync()
    {
        var requests = await _adminClient.GetRequestsAsync();
        
        // Filter for POST requests to /batch to avoid getting browser requests or health checks
        var batchRequests = requests?
            .Where(r => r.Request.Method == "POST" && r.Request.Path.Contains("/batch"))
            .ToList();
            
        var lastRequest = batchRequests?.LastOrDefault();
        
        if (lastRequest == null)
        {
            var totalRequests = requests?.Count ?? 0;
            Console.WriteLine("BackInStockStubClient.GetLastRequestAsync: No matching POST /batch request found.");
            Console.WriteLine($"BackInStockStubClient.GetLastRequestAsync: Total requests received: {totalRequests}");
            if (totalRequests > 0 && requests != null)
            {
                Console.WriteLine("BackInStockStubClient.GetLastRequestAsync: Listing received requests (Method Path):");
                foreach (var req in requests)
                {
                    var method = req.Request?.Method ?? "<null>";
                    var path = req.Request?.Path ?? "<null>";
                    Console.WriteLine($"  {method} {path}");
                }
            }
            return null;
        }

        // The Body might be in different properties depending on the WireMock version
        var bodyContent = lastRequest.Request.Body ?? 
                         lastRequest.Request.BodyAsJson?.ToString() ?? 
                         string.Empty;

        // Convert the LogEntry to a JObject with proper Body handling
        var result = new JObject
        {
            ["Path"] = lastRequest.Request.Path,
            ["Method"] = lastRequest.Request.Method,
            ["Body"] = bodyContent,
            ["Headers"] = lastRequest.Request.Headers != null ? JObject.FromObject(lastRequest.Request.Headers) : new JObject(),
            ["DateTime"] = lastRequest.Request.DateTime
        };

        return result;
    }

    public async Task ClearRequestsAsync()
    {
        await _adminClient.DeleteRequestsAsync();
    }

    public async Task<bool> WaitForRequestAsync(int timeoutSeconds = 60)
    {
        var startTime = DateTime.UtcNow;
        var timeout = TimeSpan.FromSeconds(timeoutSeconds);

        while (DateTime.UtcNow - startTime < timeout)
        {
            var count = await GetRequestCountAsync();
            if (count > 0)
            {
                Console.WriteLine($"Received {count} request(s) to BackInStock Data stub");
                return true;
            }

            await Task.Delay(1000);
        }

        Console.WriteLine($"No requests received within {timeoutSeconds} seconds");
        return false;
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
    }
}
