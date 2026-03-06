namespace Asos.Customer.BackInStock.Sit.Testcontainers.StepDefinitions;

[Binding]
public class WireMockVerificationSteps
{
    private readonly Infrastructure.TestContainersFixture _fixture;

    public WireMockVerificationSteps(Infrastructure.TestContainersFixture fixture)
    {
        _fixture = fixture;
    }

    [Then(@"Profile API was called once")]
    public async Task ThenProfileApiWasCalledOnce()
    {
        _fixture.WireMockAdminClient.Should().NotBeNull();

        var requests = await _fixture.WireMockAdminClient!.GetRequestsAsync();
        requests.Count(r => r.Request.Url.Contains("/profile")).Should().Be(1);
    }

    [Then(@"Preferences API was called once")]
    public async Task ThenPreferencesApiWasCalledOnce()
    {
        _fixture.WireMockAdminClient.Should().NotBeNull();

        var requests = await _fixture.WireMockAdminClient!.GetRequestsAsync();
        requests.Count(r => r.Request.Url.Contains("/preferences")).Should().Be(1);
    }
}
