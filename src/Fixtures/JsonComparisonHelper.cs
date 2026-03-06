using FluentAssertions.Json;
using Newtonsoft.Json.Linq;

namespace Asos.Customer.BackInStock.Sit.Testcontainers.Fixtures;

public static class JsonComparisonHelper
{
    public static bool AreEquivalent(string expected, string actual, bool ignoreArrayOrder = true)
    {
        var expectedJson = JToken.Parse(expected);
        var actualJson = JToken.Parse(actual);

        return JToken.DeepEquals(expectedJson, actualJson);
    }

    public static void AssertJsonContains(JToken json, string path, object expectedValue)
    {
        var token = json.SelectToken(path);
        token.Should().NotBeNull($"Path '{path}' should exist in JSON");

        var actualValue = token!.ToObject<object>();
        actualValue.Should().Be(expectedValue, $"Value at path '{path}' should match");
    }

    public static T? GetJsonValue<T>(JToken json, string path)
    {
        var token = json.SelectToken(path);
        return token != null ? token.ToObject<T>() : default;
    }

    public static bool JsonContainsPath(JToken json, string path)
    {
        return json.SelectToken(path) != null;
    }

    public static string PrettyPrint(string json)
    {
        var parsed = JToken.Parse(json);
        return parsed.ToString(Formatting.Indented);
    }
}
