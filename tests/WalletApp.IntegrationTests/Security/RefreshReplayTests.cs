using FluentAssertions;
using System.Net;
using System.Net.Http.Json;
using WalletApp.Application.DTOs;

namespace WalletApp.IntegrationTests.Security;

/// <summary>
/// Verifies refresh-token rotation (a used refresh token cannot be replayed) and
/// access-token revocation on logout (a blacklisted jti is rejected on subsequent calls).
/// </summary>
public sealed class RefreshReplayTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public RefreshReplayTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Refresh_WithSameRefreshTokenTwice_SecondCallIsRejected()
    {
        var auth = await TestUserFactory.RegisterActivateAndLoginAsync(_client, _factory, "+18095559999");

        var refreshRequest = new
        {
            AccessToken = auth.AccessToken,
            RefreshToken = auth.RefreshToken
        };

        // First refresh: succeeds and rotates the refresh token.
        var firstResponse = await _client.PostAsJsonAsync("/api/v1/auth/refresh", refreshRequest);
        firstResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var firstAuth = await firstResponse.Content.ReadEnvelopeDataAsync<AuthResponse>();
        firstAuth.Should().NotBeNull();
        firstAuth!.Success.Should().BeTrue();
        firstAuth.RefreshToken.Should().NotBeNullOrEmpty();
        firstAuth.RefreshToken.Should().NotBe(auth.RefreshToken, "rotation must issue a new refresh token");

        // Replay: same original refresh token must now be rejected (session was deactivated).
        var replayResponse = await _client.PostAsJsonAsync("/api/v1/auth/refresh", refreshRequest);

        replayResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var replayBody = await replayResponse.Content.ReadAsStringAsync();
        replayBody.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Refresh_RotatedToken_CanStillBeUsedOnce()
    {
        var auth = await TestUserFactory.RegisterActivateAndLoginAsync(_client, _factory, "+18095550001");

        var firstRefreshRequest = new { AccessToken = auth.AccessToken, RefreshToken = auth.RefreshToken };
        var firstResponse = await _client.PostAsJsonAsync("/api/v1/auth/refresh", firstRefreshRequest);
        firstResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var firstAuth = await firstResponse.Content.ReadEnvelopeDataAsync<AuthResponse>();

        // The newly rotated refresh token should work exactly once.
        var secondRefreshRequest = new { AccessToken = firstAuth!.AccessToken, RefreshToken = firstAuth.RefreshToken };
        var secondResponse = await _client.PostAsJsonAsync("/api/v1/auth/refresh", secondRefreshRequest);
        secondResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // And replaying THAT one should fail too.
        var replayResponse = await _client.PostAsJsonAsync("/api/v1/auth/refresh", secondRefreshRequest);
        replayResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Logout_ThenReuseAccessToken_Returns401()
    {
        var auth = await TestUserFactory.RegisterActivateAndLoginAsync(_client, _factory, "+18095550002");

        // Confirm the token works before logout.
        var preLogoutResponse = await _client.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, "/api/v1/wallet").WithBearer(auth.AccessToken!));
        preLogoutResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // Logout blacklists the jti of the presented access token.
        var logoutRequestMessage = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout")
            .WithBearer(auth.AccessToken!);
        logoutRequestMessage.Content = JsonContent.Create(new { RefreshToken = auth.RefreshToken });
        var logoutResponse = await _client.SendAsync(logoutRequestMessage);
        logoutResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // Reusing the same (now-blacklisted) access token must be rejected.
        var postLogoutResponse = await _client.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, "/api/v1/wallet").WithBearer(auth.AccessToken!));

        postLogoutResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_ThenRefreshWithOldRefreshToken_IsRejected()
    {
        var auth = await TestUserFactory.RegisterActivateAndLoginAsync(_client, _factory, "+18095550003");

        var logoutRequestMessage = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout")
            .WithBearer(auth.AccessToken!);
        logoutRequestMessage.Content = JsonContent.Create(new { RefreshToken = auth.RefreshToken });
        var logoutResponse = await _client.SendAsync(logoutRequestMessage);
        logoutResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var refreshRequest = new { AccessToken = auth.AccessToken, RefreshToken = auth.RefreshToken };
        var refreshResponse = await _client.PostAsJsonAsync("/api/v1/auth/refresh", refreshRequest);

        // Logout only deactivates the session server-side via LogoutCommand; refresh must not
        // succeed against a session that logout has torn down.
        refreshResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
