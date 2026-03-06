using System.Text;
using FluentAssertions;
using Newtonsoft.Json.Linq;
using Reqnroll;
using WireMock.Admin.Mappings;
using WireMock.Client;
using Asos.Customer.BackInStock.Sit.Testcontainers;
using Asos.Customer.BackInStock.Sit.Testcontainers.Infrastructure;

namespace Asos.Customer.BackInStock.Sit.StepDefinitions;

[Binding]
public class HttpSteps
{
    private readonly ScenarioContext _scenarioContext;
    private readonly TestContainersFixture _testContainersFixture;

    private static readonly string? CustomerBearerToken =
        Environment.GetEnvironmentVariable("BIS_CUSTOMER_BEARER_TOKEN")
        ?? Environment.GetEnvironmentVariable("BIS_API_BEARER_TOKEN");

    // API under test (host port is dynamically mapped; see TestContainersFixture.ApiBaseUrl)
    private readonly HttpClient _apiClient;

    private HttpResponseMessage? _lastResponse;

    public HttpSteps(ScenarioContext scenarioContext, TestContainersFixture testContainersFixture)
    {
        _scenarioContext = scenarioContext;
        _testContainersFixture = testContainersFixture;

        // Prefer an explicit override (external API) if provided; otherwise use the container base URL.
        var apiBaseUrl = TestConfiguration.ApiBaseUrlOverride ?? _testContainersFixture.ApiBaseUrl;

        if (string.IsNullOrWhiteSpace(apiBaseUrl))
        {
            throw new InvalidOperationException(
                "BackInStock API BaseUrl is not available. " +
                "Ensure BIS_API_BASE_URL is set for external runs, or start the API container successfully for container runs.");
        }

        _apiClient = new HttpClient
        {
            BaseAddress = new Uri(apiBaseUrl)
        };
    }

    // ---------------------------
    // WireMock stub steps
    // ---------------------------

    [Given(@"The Profile api responds with")]
    public async Task GivenTheProfileApiRespondsWith(string json)
    {
        var body = ReplaceTokens(json);
        await AddJsonGetStubAsync(priority: 1, path: "/profile", statusCode: 200, responseJsonBody: body);
    }

    [Given(@"The Preferences api responds with")]
    public async Task GivenThePreferencesApiRespondsWith(string json)
    {
        var body = ReplaceTokens(json);
        await AddJsonGetStubAsync(priority: 1, path: "/preferences", statusCode: 200, responseJsonBody: body);
    }

    // ---------------------------
    // HTTP call steps (API under test)
    // ---------------------------

    [When(@"I (GET|POST|PUT|PATCH|DELETE) ""(.*)""")]
    public async Task WhenICallApi(string method, string path)
    {
        // If we reached here, the HttpClient has a BaseAddress set (either external override or container URL).

        var request = new HttpRequestMessage(new HttpMethod(method), path);
        EnsureBearerTokenIfRequired(request);
        if (!request.Headers.Contains("x-asos-token-type") && !request.Headers.Contains("x-token-type"))
        {
            request.Headers.TryAddWithoutValidation("x-asos-token-type", "Customer");
        }
        _lastResponse = await _apiClient.SendAsync(request);
    }

    [When(@"I (GET|POST|PUT|PATCH|DELETE) ""(.*)"" with headers")]
    public async Task WhenICallApiWithHeaders(string method, string path, Table table)
    {
        // If we reached here, the HttpClient has a BaseAddress set (either external override or container URL).

        var request = new HttpRequestMessage(new HttpMethod(method), path);

        foreach (var row in table.Rows)
        {
            // Your feature files use: | Header | Value |
            var key = row.ContainsKey("Header") ? row["Header"] : row["Key"];
            var value = row.ContainsKey("Value") ? row["Value"] : string.Empty;

            request.Headers.TryAddWithoutValidation(key, ReplaceTokens(value));
        }

        EnsureBearerTokenIfRequired(request);

        if (!request.Headers.Contains("x-asos-token-type") && !request.Headers.Contains("x-token-type"))
        {
            request.Headers.TryAddWithoutValidation("x-asos-token-type", "Customer");
        }

        _lastResponse = await _apiClient.SendAsync(request);
    }

    [When(@"I (POST|PUT|PATCH) ""(.*)"" with body")]
    public async Task WhenICallApiWithBody(string method, string path, string body)
    {
        // If we reached here, the HttpClient has a BaseAddress set (either external override or container URL).

        var request = new HttpRequestMessage(new HttpMethod(method), path);
        EnsureBearerTokenIfRequired(request);
        if (!request.Headers.Contains("x-asos-token-type") && !request.Headers.Contains("x-token-type"))
        {
            request.Headers.TryAddWithoutValidation("x-asos-token-type", "Customer");
        }
        request.Content = new StringContent(ReplaceTokens(body), Encoding.UTF8, "application/json");

        _lastResponse = await _apiClient.SendAsync(request);
    }

    // ---------------------------
    // Assertions
    // ---------------------------

    [Then(@"the response status should be (.*)")]
    public void ThenResponseStatusShouldBe(int statusCode)
    {
        _lastResponse.Should().NotBeNull("no API call was made");
        ((int)_lastResponse!.StatusCode).Should().Be(statusCode);
    }

    [Then(@"the response body should equal json")]
    public async Task ThenResponseBodyShouldEqualJson(string expectedJson)
    {
        _lastResponse.Should().NotBeNull("no API call was made");

        var actual = await _lastResponse!.Content.ReadAsStringAsync();
        var expected = ReplaceTokens(expectedJson);

        JToken.Parse(actual).Should().BeEquivalentTo(JToken.Parse(expected));
    }

    // ---------------------------
    // Helpers
    // ---------------------------

    private IWireMockAdminApi WireMockAdmin =>
        _testContainersFixture.WireMockAdminClient
        ?? throw new InvalidOperationException("WireMock admin client not initialised. Ensure Testcontainers started successfully.");

    /// <summary>
    /// Adds a WireMock GET stub for a given path.
    /// Note: do NOT reset mappings here. Reset once per scenario in hooks.
    /// </summary>
    private async Task AddJsonGetStubAsync(int priority, string path, int statusCode, string responseJsonBody)
    {
        var mapping = new MappingModel
        {
            Priority = priority,
            Request = new RequestModel
            {
                Path = path,
                Methods = new[] { "GET" }
            },
            Response = new ResponseModel
            {
                StatusCode = statusCode,
                Body = responseJsonBody,
                Headers = new Dictionary<string, object>
                {
                    ["Content-Type"] = "application/json"
                }
            }
        };

        await WireMockAdmin.PostMappingAsync(mapping);
    }

    private string ReplaceTokens(string input)
    {
        if (!_scenarioContext.TryGetValue("Tokens", out Dictionary<string, string>? tokens) || tokens is null)
            return input;

        var output = input;
        foreach (var kv in tokens)
        {
            output = output.Replace($"${kv.Key}$", kv.Value);
        }
        return output;
    }

    
    private string GetToken(string key)
    {
        if (_scenarioContext.TryGetValue("Tokens", out Dictionary<string, string>? tokens) &&
            tokens is not null &&
            tokens.TryGetValue(key, out var value))
        {
            return value;
        }

        if (key == "CurrentCustomerId" &&
            _scenarioContext.TryGetValue("CurrentCustomerId", out string? cid) &&
            !string.IsNullOrWhiteSpace(cid))
        {
            return cid!;
        }

        throw new InvalidOperationException(
            $"Token '{key}' not found in ScenarioContext. Ensure it is set before using it.");
    }

    private static void EnsureBearerTokenIfRequired(HttpRequestMessage request)
    {
        if (request.Headers.Contains("Authorization"))
            return;

        var requiresCustomerAuth = request.RequestUri?.ToString().Contains("/customers/me/", StringComparison.OrdinalIgnoreCase) == true;
        if (!requiresCustomerAuth)
            return;

        if (string.IsNullOrWhiteSpace(CustomerBearerToken))
        {
            XunitSkipHelper.Skip(
                "BackInStock API requires a valid Bearer token for /customers/me endpoints. Set BIS_CUSTOMER_BEARER_TOKEN (or BIS_API_BEARER_TOKEN) to run these scenarios.");
        }

        var value = CustomerBearerToken!.Trim();
        if (!value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            value = $"Bearer {value}";

        request.Headers.TryAddWithoutValidation("Authorization", value);
    }
}
