using Asos.Customer.BackInStock.Sit.Testcontainers.Infrastructure;
using Asos.Customer.BackInStock.Sit.StepDefinitions;
using Reqnroll;
using Reqnroll.BoDi;
namespace Asos.Customer.BackInStock.Sit.Testcontainers.Hooks;

[Binding]
public class TestHooks
{
    private static TestContainersFixture? _testContainersFixture;
    private static readonly string? CustomerBearerToken =
        Environment.GetEnvironmentVariable("BIS_CUSTOMER_BEARER_TOKEN")
        ?? Environment.GetEnvironmentVariable("BIS_API_BEARER_TOKEN");

    private static void EnsureDefaultTokens(ScenarioContext scenarioContext)
    {
        if (!scenarioContext.TryGetValue("Tokens", out Dictionary<string, string>? tokens) || tokens is null)
        {
            tokens = new Dictionary<string, string>();
            scenarioContext["Tokens"] = tokens;
        }

        if (!tokens.ContainsKey("CurrentVariantId"))
        {
            var configuredVariantId =
                Environment.GetEnvironmentVariable("BIS_SIT_VARIANT_ID")
                ?? Environment.GetEnvironmentVariable("BIS_TEST_VARIANT_ID");

            var candidate = !string.IsNullOrWhiteSpace(configuredVariantId)
                ? configuredVariantId.Trim()
                : "67894";

            tokens["CurrentVariantId"] = int.TryParse(candidate, out _)
                ? candidate
                : "67894";
        }

        if (!tokens.TryGetValue("CurrentCustomerId", out var currentCustomerId) || string.IsNullOrWhiteSpace(currentCustomerId))
        {
            currentCustomerId = Random.Shared.Next(100000, 999999).ToString();
            tokens["CurrentCustomerId"] = currentCustomerId;
        }

        // Keep the commonly used top-level key in sync for steps that read it directly.
        scenarioContext["CurrentCustomerId"] = currentCustomerId;
    }

    [BeforeTestRun]
    public static async Task BeforeTestRun()
    {
        Console.WriteLine("=== Starting BackInStock SIT Test Run ===");
        Console.WriteLine($"Test run started at: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");
        Console.WriteLine();
        TestConfiguration.PrintConfiguration();
        Console.WriteLine();

        // Initialize Testcontainers
        _testContainersFixture = new TestContainersFixture();    
        await _testContainersFixture.InitializeAsync();
        Console.WriteLine($"WireMock StubBaseUrl = {_testContainersFixture!.StubBaseUrl}");
    }

    [AfterTestRun]
    public static async Task AfterTestRun()
    {
        Console.WriteLine("=== BackInStock SIT Test Run Completed ===");
        Console.WriteLine($"Test run completed at: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");

        // Cleanup Testcontainers
        if (_testContainersFixture != null)
        {
            await _testContainersFixture.DisposeAsync();
             Console.WriteLine("=== All Testcontainers stopped successfully ===");
        }
    }

    [BeforeScenario(Order = 0)]
    public void BeforeScenario(IObjectContainer objectContainer, ScenarioContext scenarioContext)
    {
        // Always set StartTime, even if we decide to skip early.
        scenarioContext["StartTime"] = DateTime.UtcNow;

        var combinedTags = scenarioContext.ScenarioInfo.CombinedTags;

        if (_testContainersFixture != null
            && string.IsNullOrWhiteSpace(_testContainersFixture.ApiBaseUrl)
            && combinedTags.Any(t => string.Equals(t, "requires-api", StringComparison.OrdinalIgnoreCase)))
        {
            var reason = string.IsNullOrWhiteSpace(_testContainersFixture.ApiStartFailureReason)
                ? "BackInStock API container is not running."
                : $"BackInStock API container is not running. Reason: {_testContainersFixture.ApiStartFailureReason}";

            Console.WriteLine($"Skipping scenario because {reason}");
            XunitSkipHelper.Skip(reason);
        }

        if (combinedTags.Any(t => string.Equals(t, "requires-customer-token", StringComparison.OrdinalIgnoreCase))
            && string.IsNullOrWhiteSpace(CustomerBearerToken))
        {
            // Do not skip: the scenario can acquire a token at runtime via the
            // 'Given I am a registered customer' step.
            Console.WriteLine(
                "Bearer token env var not set (BIS_CUSTOMER_BEARER_TOKEN/BIS_API_BEARER_TOKEN). " +
                "Scenario will attempt to acquire an access token during execution.");
        }

        EnsureDefaultTokens(scenarioContext);

        Console.WriteLine($"\n--- Starting Scenario: {scenarioContext.ScenarioInfo.Title} ---");

        // Register the fixture for this scenario
        if (_testContainersFixture != null)
        {
            objectContainer.RegisterInstanceAs(_testContainersFixture, typeof(TestContainersFixture));
        }

        if (_testContainersFixture != null)
        objectContainer.RegisterInstanceAs(_testContainersFixture);
    }

    [AfterScenario]
    public async Task AfterScenario(ScenarioContext scenarioContext)
    {
        if (!scenarioContext.TryGetValue("StartTime", out DateTime startTime))
        {
            startTime = DateTime.UtcNow;
        }

        var duration = DateTime.UtcNow - startTime;
        
        Console.WriteLine($"--- Scenario Completed: {scenarioContext.ScenarioInfo.Title} ---");
        Console.WriteLine($"Duration: {duration.TotalSeconds:F2} seconds");
        Console.WriteLine($"Status: {scenarioContext.ScenarioExecutionStatus}\n");
        
        // Print subscriber container logs when a scenario fails
        if (scenarioContext.TestError != null && _testContainersFixture != null)
        {
            Console.WriteLine("\n=== BackInStock Subscriber Container Logs (on scenario failure) ===");
            try
            {
                var logs = await _testContainersFixture.GetSubscriberLogsAsync();
                if (!string.IsNullOrWhiteSpace(logs))
                {
                    Console.WriteLine(logs);
                }
                else
                {
                    Console.WriteLine("(No logs available)");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to retrieve subscriber logs: {ex.Message}");
            }
            Console.WriteLine("=== End of Subscriber Logs ===\n");
        }
    }

    [BeforeStep]
    public void BeforeStep(ScenarioContext scenarioContext)
    {
        scenarioContext["StepStartTime"] = DateTime.UtcNow;
    }

    [AfterStep]
    public async Task AfterStep(ScenarioContext scenarioContext)
    {
        var stepStartTime = (DateTime)scenarioContext["StepStartTime"];
        var stepDuration = DateTime.UtcNow - stepStartTime;
        
        var status = scenarioContext.TestError == null ? "✓" : "✗";
        var stepInfo = scenarioContext.StepContext.StepInfo;
        Console.WriteLine($"{status} {stepInfo.StepDefinitionType} {stepInfo.Text} ({stepDuration.TotalSeconds:F2}s)");
        
        if (scenarioContext.TestError != null)
        {
            Console.WriteLine($"  Error: {scenarioContext.TestError.Message}");
            
            // Print subscriber container logs when a step fails
            if (_testContainersFixture != null)
            {
                Console.WriteLine("\n=== BackInStock Subscriber Container Logs (on failure) ===");
                try
                {
                    var logs = await _testContainersFixture.GetSubscriberLogsAsync();
                    if (!string.IsNullOrWhiteSpace(logs))
                    {
                        Console.WriteLine(logs);
                    }
                    else
                    {
                        Console.WriteLine("(No logs available)");
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Failed to retrieve subscriber logs: {ex.Message}");
                }
                Console.WriteLine("=== End of Subscriber Logs ===\n");
            }
        }
    }
}
