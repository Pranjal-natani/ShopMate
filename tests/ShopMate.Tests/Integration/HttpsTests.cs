using Microsoft.AspNetCore.Mvc.Testing;

namespace ShopMate.Tests.Integration;

public class HttpsTests(ShopMateApiFactory factory) : IClassFixture<ShopMateApiFactory>
{
    [Fact]
    public async Task Hsts_header_is_sent_on_https_outside_development()
    {
        // The test host runs in the "Testing" environment, i.e. not Development, like production.
        using HttpClient client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://shopmate.example")
        });

        HttpResponseMessage response = await client.GetAsync("/health");

        Assert.True(response.Headers.TryGetValues("Strict-Transport-Security", out IEnumerable<string>? values));
        Assert.Equal("max-age=31536000", Assert.Single(values));
    }

    [Fact]
    public async Task Hsts_header_is_not_sent_over_plain_http()
    {
        using HttpClient client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("http://shopmate.example"),
            AllowAutoRedirect = false
        });

        HttpResponseMessage response = await client.GetAsync("/health");

        Assert.False(response.Headers.Contains("Strict-Transport-Security"));
    }
}
