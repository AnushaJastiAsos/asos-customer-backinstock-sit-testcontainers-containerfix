namespace Asos.Customer.BackInStock.Sit.Testcontainers;

public static class TestConfiguration
{
    // Service Bus Configuration
    public static string ServiceBusTopicName => 
        Environment.GetEnvironmentVariable("BIS_SIT_TOPIC_NAME") 
        ?? "asos.marketing.backinstock.events";

    public static string ServiceBusSubscriptionName => 
        Environment.GetEnvironmentVariable("BIS_SIT_SUBSCRIPTION_NAME") 
        ?? "CustComms.Cdp.Subscriber";

    // Timeout Configuration
    public static int DefaultTimeoutSeconds => 
        int.Parse(Environment.GetEnvironmentVariable("BIS_SIT_DEFAULT_TIMEOUT") ?? "60");

    public static int MessageConsumptionTimeoutSeconds => 
        int.Parse(Environment.GetEnvironmentVariable("BIS_SIT_MESSAGE_TIMEOUT") ?? "30");

    // Logging
    public static bool VerboseLogging => 
        bool.Parse(Environment.GetEnvironmentVariable("BIS_SIT_VERBOSE") ?? "true");

    // API base URL override
    // - Preferred: explicitly set BIS_API_BASE_URL
    // - Default: null (container mode)
    public static string? ApiBaseUrlOverride
    {
        get
        {
            var configured = Environment.GetEnvironmentVariable("BIS_API_BASE_URL");
            if (!string.IsNullOrWhiteSpace(configured))
            {
                return configured.TrimEnd('/');
            }

            // Default to container mode unless explicitly overridden.
            return null;
        }
    }

    public static void PrintConfiguration()
    {
        Console.WriteLine("=== BackInStock SIT Test Configuration ===");
        Console.WriteLine($"Service Bus Topic: {ServiceBusTopicName}");
        Console.WriteLine($"Service Bus Subscription: {ServiceBusSubscriptionName}");
        Console.WriteLine($"Default Timeout: {DefaultTimeoutSeconds}s");
        if (!string.IsNullOrWhiteSpace(ApiBaseUrlOverride))
        {
            Console.WriteLine($"API BaseUrl Override: {ApiBaseUrlOverride}");
        }
        else
        {
            Console.WriteLine("API BaseUrl Override: (none) - using API container");
        }
        Console.WriteLine($"Using Testcontainers for infrastructure");
        Console.WriteLine("================================");
    }
}
