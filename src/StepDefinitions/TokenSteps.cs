using System.Net.Http.Headers;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Reqnroll;
using Asos.Customer.BackInStock.Sit.Testcontainers.Fixtures;


namespace Asos.Customer.BackInStock.Sit.StepDefinitions;

[Binding]
public class TokenSteps
{
    private readonly ScenarioContext _scenarioContext;

    public TokenSteps(ScenarioContext scenarioContext) => _scenarioContext = scenarioContext;

    [Given("I am a registered customer")]
    public async Task GivenIAmARegisteredCustomer()
    {
         if (!_scenarioContext.TryGetValue("CurrentCustomerId", out string? currentCustomerId)
        || string.IsNullOrWhiteSpace(currentCustomerId))
    {
        currentCustomerId = new Random().Next(100000, 999999).ToString();

        _scenarioContext["CurrentCustomerId"] = currentCustomerId;

        SetToken("CurrentCustomerId", currentCustomerId);
    }

    var registeredCustomer = new RegisteredCustomer
    {
        customerId = int.Parse(currentCustomerId),
        clientId = "local_machine",
        scopes = new List<string> { "sensitive" }
    };

            var json = JsonConvert.SerializeObject(registeredCustomer);

            var url = "https://api.asosservices.com/identity/token/v1/tokens/customer";

            var configuredOrigins = Environment.GetEnvironmentVariable("BIS_SITE_ORIGIN")
                ?? Environment.GetEnvironmentVariable("BIS_X_SITE_ORIGIN");

            var siteOrigins = !string.IsNullOrWhiteSpace(configuredOrigins)
                ? configuredOrigins.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                : new[] { "env02pt.asosdevelopment.com", "pt02.asosdevelopment.com" };

            string? result = null;
            HttpResponseMessage? lastResponse = null;

            foreach (var origin in siteOrigins)
            {
                using var client = new HttpClient();
                client.DefaultRequestHeaders.Add("x-site-origin", origin);
                client.DefaultRequestHeaders.Add("asos-c-name", "notifications-testing");

                // Retry transient failures (503 etc)
                var succeeded = await PollingHelper.PollUntilAsync(async () =>
                {
                    lastResponse?.Dispose();
                    var data = new StringContent(json, Encoding.UTF8, "application/json");
                    lastResponse = await client.PostAsync(url, data);

                    if ((int)lastResponse.StatusCode >= 500)
                    {
                        Console.WriteLine($"Token endpoint returned {(int)lastResponse.StatusCode} {lastResponse.StatusCode} for x-site-origin='{origin}'. Retrying...");
                        return false;
                    }

                    if (!lastResponse.IsSuccessStatusCode)
                    {
                        Console.WriteLine($"Token endpoint returned {(int)lastResponse.StatusCode} {lastResponse.StatusCode} for x-site-origin='{origin}'.");
                        return true; // stop polling, not retrying non-5xx
                    }

                    result = await lastResponse.Content.ReadAsStringAsync();
                    return true;
                }, timeoutSeconds: 10, intervalMilliseconds: 750);

                if (!succeeded)
                {
                    continue;
                }

                if (lastResponse is not null && lastResponse.IsSuccessStatusCode && !string.IsNullOrWhiteSpace(result))
                {
                    break;
                }
            }

            if (lastResponse is null)
            {
                throw new HttpRequestException("Failed to call token endpoint (no response).");
            }

            if (!lastResponse.IsSuccessStatusCode)
            {
                var errorBody = await lastResponse.Content.ReadAsStringAsync();
                throw new HttpRequestException(
                    $"Token endpoint returned {(int)lastResponse.StatusCode} {lastResponse.StatusCode}. Body: {errorBody}");
            }

            if (string.IsNullOrWhiteSpace(result))
            {
                throw new InvalidOperationException("Token response body was empty.");
            }

        var jObject = JsonConvert.DeserializeObject<JObject>(result);

        var token = jObject?["AccessToken"]?.Value<string>();
        if (string.IsNullOrWhiteSpace(token))
            throw new InvalidOperationException("Token response did not contain AccessToken.");

        // If your test container stores HttpRequestMessage in scenario context, set it like SIT
        if (_scenarioContext.TryGetValue("HttpRequestMessage", out HttpRequestMessage? request)
            && request != null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        // Optional: store token for later steps/debugging
        _scenarioContext["AccessToken"] = token;
    }

    [Given("CurrentVariantId is (.*)")]
    public void GivenCurrentVariantIdIs(string variantId)
        => SetToken("CurrentVariantId", variantId);

    [Given("CurrentCustomerId is (.*)")]
    public void GivenCurrentCustomerIdIs(string customerId)
        => SetToken("CurrentCustomerId", customerId);

    private void SetToken(string key, string value)
    {
        if (!_scenarioContext.TryGetValue("Tokens", out Dictionary<string, string>? tokens) || tokens == null)
        {
            tokens = new Dictionary<string, string>();
            _scenarioContext["Tokens"] = tokens;
        }

        tokens[key] = value;

        if (key == "CurrentCustomerId")
            _scenarioContext["CurrentCustomerId"] = value;
    }

    private T GetRequired<T>(string key)
    {
        if (!_scenarioContext.TryGetValue(key, out T? value) || value == null)
            throw new KeyNotFoundException($"ScenarioContext is missing required key '{key}'.");
        return value;
    }

    private class RegisteredCustomer
    {
        public int customerId { get; set; }
        public string clientId { get; set; } = default!;
        public List<string> scopes { get; set; } = new();
    }
}
