namespace Asos.Customer.BackInStock.Sit.Testcontainers.Fixtures;

public static class PollingHelper
{
    public static async Task<bool> PollUntilAsync(
        Func<Task<bool>> condition,
        int timeoutSeconds = 60,
        int intervalMilliseconds = 1000)
    {
        var startTime = DateTime.UtcNow;
        var timeout = TimeSpan.FromSeconds(timeoutSeconds);

        while (DateTime.UtcNow - startTime < timeout)
        {
            if (await condition())
            {
                return true;
            }

            await Task.Delay(intervalMilliseconds);
        }

        return false;
    }

    public static async Task<T?> PollForValueAsync<T>(
        Func<Task<T?>> valueGetter,
        Func<T?, bool> condition,
        int timeoutSeconds = 60,
        int intervalMilliseconds = 1000)
    {
        var startTime = DateTime.UtcNow;
        var timeout = TimeSpan.FromSeconds(timeoutSeconds);

        while (DateTime.UtcNow - startTime < timeout)
        {
            var value = await valueGetter();
            if (condition(value))
            {
                return value;
            }

            await Task.Delay(intervalMilliseconds);
        }

        return default;
    }
}
