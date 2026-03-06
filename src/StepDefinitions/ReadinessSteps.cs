namespace Asos.Customer.BackInStock.Sit.Testcontainers.StepDefinitions;

[Binding]
public class ReadinessSteps
{
    private readonly Infrastructure.TestContainersFixture _fixture;

    public ReadinessSteps(Infrastructure.TestContainersFixture fixture)
    {
        _fixture = fixture;
    }

    [Given("WireMock is running")]
    public void GivenWireMockIsRunning()
    {
        _fixture.WireMockAdminClient.Should().NotBeNull();
    }

    [Then("WireMock should respond to a health check")]
    public async Task ThenWireMockShouldRespondToAHealthCheck()
    {
        // WireMock testcontainer exposes an admin API client; ping it by listing mappings.
        var mappings = await _fixture.WireMockAdminClient!.GetMappingsAsync();
        mappings.Should().NotBeNull();
    }
}
