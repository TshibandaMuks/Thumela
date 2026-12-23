using System.Net;
using System.Net.Http.Json;
using Thumela.Api.Endpoints;

namespace Thumela.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class EndpointRoutesTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Registers_an_endpoint_and_returns_it_in_the_list()
    {
        using var factory = new ThumelaApiFactory(postgres.ConnectionString);
        using var client = factory.CreateClient();

        var url = $"https://receiver.test/{Guid.CreateVersion7()}";
        var response = await client.PostAsJsonAsync(
            "/v1/endpoints",
            new RegisterEndpointRequest(url, ["order.paid", "order.refunded"], "Billing"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = await response.Content.ReadFromJsonAsync<EndpointResponse>();
        Assert.NotNull(created);
        Assert.Equal(url, created.Url);
        Assert.Equal(["order.paid", "order.refunded"], created.EventTypes);
        Assert.True(created.Enabled);

        var listed = await client.GetFromJsonAsync<List<EndpointResponse>>("/v1/endpoints");
        Assert.Contains(listed!, endpoint => endpoint.Id == created.Id);
    }

    [Theory]
    [InlineData("not-a-url")]
    [InlineData("ftp://receiver.test/hook")]
    [InlineData("/relative/only")]
    public async Task Rejects_a_url_that_is_not_absolute_http(string url)
    {
        using var factory = new ThumelaApiFactory(postgres.ConnectionString);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/v1/endpoints",
            new RegisterEndpointRequest(url, ["order.paid"], null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var problem = await response.Content.ReadAsStringAsync();
        Assert.Contains("absolute http or https", problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rejects_an_endpoint_with_no_event_types()
    {
        using var factory = new ThumelaApiFactory(postgres.ConnectionString);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/v1/endpoints",
            new RegisterEndpointRequest("https://receiver.test/hook", [], null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(
            "at least one event type",
            await response.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
    }
}
