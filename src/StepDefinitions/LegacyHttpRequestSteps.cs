using System.Text;
using Asos.Customer.BackInStock.Sit.Testcontainers;
using Asos.Customer.BackInStock.Sit.Testcontainers.Infrastructure;
using Asos.Customer.BackInStock.Sit.Testcontainers.Fixtures;
using System.Net.Http.Headers;
using Newtonsoft.Json.Linq;

namespace Asos.Customer.BackInStock.Sit.StepDefinitions;

[Binding]
public class LegacyHttpRequestSteps
{
    private readonly ScenarioContext _scenarioContext;
    private readonly TestContainersFixture _fixture;
    private readonly HttpClient _apiClient;

    private static readonly string? CustomerBearerToken =
        Environment.GetEnvironmentVariable("BIS_CUSTOMER_BEARER_TOKEN")
        ?? Environment.GetEnvironmentVariable("BIS_API_BEARER_TOKEN");

    private HttpRequestMessage? _request;
    private HttpResponseMessage? _response;

    public LegacyHttpRequestSteps(ScenarioContext scenarioContext, TestContainersFixture fixture)
    {
        _scenarioContext = scenarioContext;
        _fixture = fixture;

        var apiBaseUrl = TestConfiguration.ApiBaseUrlOverride ?? _fixture.ApiBaseUrl;
        if (string.IsNullOrWhiteSpace(apiBaseUrl))
        {
            throw new InvalidOperationException(
                "BackInStock API BaseUrl is not available. " +
                "Ensure BIS_API_BASE_URL is set for external runs, or start the API container successfully for container runs.");
        }
        _apiClient = new HttpClient { BaseAddress = new Uri(apiBaseUrl) };
    }

    [Given(@"I am making a http '([^']*)' request to '([^']*)' with headers")]
    public void GivenIAmMakingAHttpRequestToWithHeaders(string method, string path, Table table)
    {
        _request = new HttpRequestMessage(new HttpMethod(method), path);

        foreach (var row in table.Rows)
        {
            var header = row["Header"];
            var value = ReplaceTokens(row["Value"]);
            _request.Headers.TryAddWithoutValidation(header, value);
        }

        // Many ASOS APIs use token-type based authorization. When no token is present the token type can become "Unknown".
        // Provide a sensible default for SIT tests unless the feature file overrides it.
        if (!_request.Headers.Contains("x-asos-token-type") && !_request.Headers.Contains("x-token-type"))
        {
            _request.Headers.TryAddWithoutValidation("x-asos-token-type", "Customer");
        }
    }

    [Given(@"I am sending the following json request body")]
    public void GivenIAmSendingTheFollowingJsonRequestBody(string body)
    {
        _request.Should().NotBeNull("request must be created before setting body");
        var replaced = ReplaceTokens(body);
        _request!.Content = new StringContent(replaced, Encoding.UTF8, "application/json");
    }

    [When(@"The request is sent")]
public async Task WhenTheRequestIsSent()
{
    Console.WriteLine($"_fixture is null? {_fixture is null}");
    Console.WriteLine($"_apiClient is null? {_apiClient is null}");
    Console.WriteLine($"_request is null? {_request is null}");

    if (_fixture is null)
        throw new NullReferenceException("_fixture is null (fixture not constructed/injected).");

    // If we reached this step, the HttpClient has a BaseAddress set (either external override or container URL).

    _request.Should().NotBeNull("request must be created before sending");

    try
    {
        EnsureBearerTokenIfRequired(_request!);
    }
    catch (Exception ex)
    {
        Console.WriteLine($"EnsureBearerTokenIfRequired threw: {ex}");
        throw;
    }

    if (_apiClient is null)
        throw new NullReferenceException("_apiClient is null (client not constructed/injected).");

        if (_request!.RequestUri is not null && !_request.RequestUri.IsAbsoluteUri)
        {
            _apiClient.BaseAddress ??= new Uri(_fixture.ApiBaseUrl);
        }

        Console.WriteLine($"Request: {_request!.Method} {_request!.RequestUri}");
        var baseAddress = _apiClient.BaseAddress;
        Uri? resolvedUrl = null;
        if (baseAddress is not null && _request.RequestUri is not null)
        {
            resolvedUrl = _request.RequestUri.IsAbsoluteUri
                ? _request.RequestUri
                : new Uri(baseAddress, _request.RequestUri);
            Console.WriteLine($"ResolvedUrl: {resolvedUrl}");
        }

        if (resolvedUrl is not null)
        {
            Console.WriteLine($"Host: {resolvedUrl.Host}");
        }
        Console.WriteLine($"Headers: {string.Join(", ", _request!.Headers.Select(h => $"{h.Key}={string.Join("|", IsSensitiveHeader(h.Key) ? new[] { "<redacted>" } : h.Value)}"))}");

        if (_request.Content is not null)
        {
            Console.WriteLine($"ContentHeaders: {string.Join(", ", _request.Content.Headers.Select(h => $"{h.Key}={string.Join("|", h.Value)}"))}");
            try
            {
                var requestBody = _request.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                if (!string.IsNullOrWhiteSpace(requestBody))
                {
                    Console.WriteLine($"RequestBody: {requestBody}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to read request body: {ex.Message}");
            }
        }


    _response = await _apiClient.SendAsync(_request!);
}

    private static bool IsSensitiveHeader(string headerName)
    {
        return headerName.Equals("Authorization", StringComparison.OrdinalIgnoreCase)
            || headerName.Equals("Ocp-Apim-Subscription-Key", StringComparison.OrdinalIgnoreCase)
            || headerName.Equals("x-api-key", StringComparison.OrdinalIgnoreCase);
    }


    [Then(@"http response code (.*) is returned")]
    public void ThenHttpResponseCodeIsReturned(int expected)
    {
        _response.Should().NotBeNull("no response - did you send the request?");
        var actualStatus = (int)_response!.StatusCode;
        if (actualStatus != expected)
        {
            Console.WriteLine("HTTP status assertion failed.");
            Console.WriteLine($"ExpectedStatus: {expected}");
            Console.WriteLine($"ActualStatus: {actualStatus} ({_response.StatusCode})");

            if (_request?.RequestUri is not null)
            {
                Console.WriteLine($"RequestUri: {_request.Method} {_request.RequestUri}");
                if (_apiClient.BaseAddress is not null)
                {
                    var resolved = _request.RequestUri.IsAbsoluteUri
                        ? _request.RequestUri
                        : new Uri(_apiClient.BaseAddress, _request.RequestUri);
                    Console.WriteLine($"ResolvedUrl: {resolved}");
                }
            }

            try
            {
                var body = _response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                if (!string.IsNullOrWhiteSpace(body))
                {
                    Console.WriteLine($"ResponseBody: {body}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to read response body: {ex.Message}");
            }
        }

        actualStatus.Should().Be(expected);
    }

    [Then(@"the following response is returned in the response body")]
    public async Task ThenTheFollowingResponseIsReturnedInTheResponseBody(string expectedJson)
    {
        _response.Should().NotBeNull("no response - did you send the request?");
        var actualResponseBody = await _response!.Content.ReadAsStringAsync();
        Console.WriteLine($"ActualResponseBody: {actualResponseBody}");
        var expectedResponseBody = ReplaceTokens(expectedJson);
        Console.WriteLine($"ExpectedResponseBody: {expectedResponseBody}");
        try
        {
            JToken.Parse(actualResponseBody).Should().BeEquivalentTo(JToken.Parse(expectedResponseBody));
        }
        catch
        {
            Console.WriteLine("Response body assertion failed.");
            Console.WriteLine($"Status: {(int)_response.StatusCode} {_response.StatusCode}");
            Console.WriteLine($"ActualBody: {actualResponseBody}");
            Console.WriteLine($"ExpectedBody: {expectedResponseBody}");
            throw;
        }
    }

    [Then(@"eventually the following response is returned in the response body")]
    public async Task ThenEventuallyTheFollowingResponseIsReturnedInTheResponseBody(string expectedJson)
    {
        _request.Should().NotBeNull("request must be created before polling for the response body");
        _request!.Method.Should().Be(HttpMethod.Get, "polling is only supported for GET requests");

        var expectedResponseBody = ReplaceTokens(expectedJson);
        var expectedToken = JToken.Parse(expectedResponseBody);
        var timeoutSeconds = TestConfiguration.DefaultTimeoutSeconds;

        var matched = await PollingHelper.PollUntilAsync(async () =>
        {
            using var pollRequest = CloneGetRequest(_request!);
            _response = await _apiClient.SendAsync(pollRequest);

            if (!_response.IsSuccessStatusCode)
                return false;

            var actual = await _response.Content.ReadAsStringAsync();
            if (string.IsNullOrWhiteSpace(actual))
                return false;

            try
            {
                var actualToken = JToken.Parse(actual);
                return JToken.DeepEquals(actualToken, expectedToken);
            }
            catch
            {
                return false;
            }
        }, timeoutSeconds: timeoutSeconds, intervalMilliseconds: 500);

        if (!matched)
        {
            var finalBody = _response is null ? string.Empty : await _response.Content.ReadAsStringAsync();
            Console.WriteLine($"ActualResponseBody (final): {finalBody}");
            Console.WriteLine($"ExpectedResponseBody: {expectedResponseBody}");
        }

        matched.Should().BeTrue($"response body should match within {timeoutSeconds}s");
    }

    private static HttpRequestMessage CloneGetRequest(HttpRequestMessage source)
    {
        if (source.Method != HttpMethod.Get)
            throw new InvalidOperationException("Only GET requests can be cloned for polling.");

        var clone = new HttpRequestMessage(HttpMethod.Get, source.RequestUri);
        foreach (var header in source.Headers)
        {
            clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        return clone;
    }

    private string ReplaceTokens(string input)
    {
        if (_scenarioContext.TryGetValue("Tokens", out Dictionary<string, string>? tokens) && tokens != null)
        {
            foreach (var kv in tokens)
                input = input.Replace($"${kv.Key}$", kv.Value);
        }

        return input;
    }

    private void EnsureBearerTokenIfRequired(HttpRequestMessage request)
{
    // if already has auth, do nothing
    if (request.Headers.Authorization is not null)
        return;

    // 1) preferred: TokenSteps stores this
    if (_scenarioContext.TryGetValue("AccessToken", out string? accessToken) &&
        !string.IsNullOrWhiteSpace(accessToken))
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return;
    }

    // 2) fallback: tokens dictionary
    if (_scenarioContext.TryGetValue("Tokens", out Dictionary<string, string>? tokens) &&
        tokens is not null)
    {
        if (tokens.TryGetValue("AccessToken", out var tokenFromDict) &&
            !string.IsNullOrWhiteSpace(tokenFromDict))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenFromDict);
            return;
        }

        if (tokens.TryGetValue("BearerToken", out var bearerToken) &&
            !string.IsNullOrWhiteSpace(bearerToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
            return;
        }
    }

    // For containerized tests without authentication, allow requests without Bearer token
    Console.WriteLine("No access token found in ScenarioContext - proceeding without authentication (containerized test mode)");
}

}
