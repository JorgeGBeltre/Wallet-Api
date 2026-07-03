using FluentAssertions;
using System.Net;
using System.Net.Http.Json;

namespace WalletApp.IntegrationTests.Security;

/// <summary>
/// Smoke tests asserting that endpoints requiring authentication reject anonymous
/// requests. These guard against accidentally removing an [Authorize] attribute or
/// misconfiguring the auth pipeline.
/// </summary>
public sealed class AuthSmokeTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;

    public AuthSmokeTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Theory]
    [InlineData("/api/v1/wallet")]
    [InlineData("/api/v1/wallet/transactions")]
    [InlineData("/api/v1/wallet/balance")]
    [InlineData("/api/v1/cards")]
    public async Task AuthorizedEndpoint_WithoutToken_Returns401(string route)
    {
        var response = await _client.GetAsync(route);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_WithoutToken_Returns401()
    {
        var request = new { RefreshToken = "irrelevant" };

        var response = await _client.PostAsJsonAsync("/api/v1/auth/logout", request);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task DeleteCard_WithoutToken_Returns401()
    {
        var response = await _client.DeleteAsync($"/api/v1/cards/{Guid.NewGuid()}");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AuthorizedEndpoint_WithGarbageBearerToken_Returns401()
    {
        var requestMessage = new HttpRequestMessage(HttpMethod.Get, "/api/v1/wallet");
        requestMessage.Headers.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "not-a-real-jwt");

        var response = await _client.SendAsync(requestMessage);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
