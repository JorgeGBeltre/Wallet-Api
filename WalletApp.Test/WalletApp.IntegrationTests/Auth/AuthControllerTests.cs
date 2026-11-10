using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;
using WalletApp.Application.DTOs;
using WalletApp.Infrastructure.Data;

namespace WalletApp.IntegrationTests.Auth;

/// <summary>
/// Integration tests for AuthController endpoints using WebApplicationFactory.
/// These tests spin up the full pipeline but require a running PostgreSQL instance.
/// Use Testcontainers or a test database for CI/CD.
/// </summary>
[Collection("Integration")]
public sealed class AuthControllerTests
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public AuthControllerTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Register_WithValidData_Returns200()
    {
        var request = new
        {
            Email = $"test_{Guid.NewGuid():N}@example.com",
            Password = "Test@Password1!",
            FullName = "Integration Test User",
            Phone = "+18095551234"
        };

        var response = await _client.PostAsJsonAsync("/api/v1/auth/register", request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Register_WithInvalidEmail_Returns400()
    {
        var request = new
        {
            Email = "not-an-email",
            Password = "Test@Password1!",
            FullName = "Test User",
            Phone = "+18095551234"
        };

        var response = await _client.PostAsJsonAsync("/api/v1/auth/register", request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Login_WithNonExistentUser_Returns401()
    {
        var request = new
        {
            Email = "nonexistent@example.com",
            Password = "WrongPassword1!"
        };

        var response = await _client.PostAsJsonAsync("/api/v1/auth/login", request);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetWallets_WithoutToken_Returns401()
    {
        var response = await _client.GetAsync("/api/v1/wallet");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Login_WithValidCredentials_Returns200AndCanAccessAuthorizedEndpoint()
    {
        // 1. Register a new user
        var email = $"test_{Guid.NewGuid():N}@example.com";
        var password = "Test@Password1!";
        var registerRequest = new
        {
            Email = email,
            Password = password,
            FullName = "Authorized Test User",
            Phone = "+18095551234"
        };

        var regResponse = await _client.PostAsJsonAsync("/api/v1/auth/register", registerRequest);
        regResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // 2. Manually activate the user in the database
        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var user = await dbContext.Users.SingleAsync(u => u.Email == email);
            user.IsActive = true;
            user.AccountStatus = "ACTIVE";
            user.WalletActivated = true;
            user.EmailVerified = true;
            user.PhoneVerified = true;
            user.TermsAccepted = true;
            dbContext.Users.Update(user);
            await dbContext.SaveChangesAsync();
        }

        // 3. Login to get the JWT access token
        var loginRequest = new
        {
            Email = email,
            Password = password
        };
        var loginResponse = await _client.PostAsJsonAsync("/api/v1/auth/login", loginRequest);
        loginResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var authResponse = await loginResponse.Content.ReadEnvelopeDataAsync<AuthResponse>();
        authResponse.Should().NotBeNull();
        authResponse!.Success.Should().BeTrue();
        authResponse.AccessToken.Should().NotBeNullOrEmpty();

        // 4. Access protected endpoint (GetWallets) using the Bearer token
        var requestMessage = new HttpRequestMessage(HttpMethod.Get, "/api/v1/wallet");
        requestMessage.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", authResponse.AccessToken);

        var walletResponse = await _client.SendAsync(requestMessage);

        // 5. Assert access was successful
        walletResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task RegisterWithoutPhone_Check2faStatus_AndDeleteAccount_SucceedsEndToEnd()
    {
        var email = $"android_{Guid.NewGuid():N}@example.com";
        var password = "Test@Password1!";

        // 1. Register without Phone (exact payload sent by Android RegisterActivity)
        var regResponse = await _client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email,
            password,
            fullName = "Android Email User"
        });
        regResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var authData = await regResponse.Content.ReadEnvelopeDataAsync<AuthResponse>();
        authData.Should().NotBeNull();
        authData!.AccessToken.Should().NotBeNullOrEmpty();

        // 2. Query 2FA status -> false
        using var statusReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/2fa/status");
        statusReq.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", authData.AccessToken);
        var statusRes = await _client.SendAsync(statusReq);
        statusRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var statusData = await statusRes.Content.ReadEnvelopeDataAsync<TwoFactorStatusResponse>();
        statusData.Should().NotBeNull();
        statusData!.TotpEnabled.Should().BeFalse();

        // 3. Delete account permanently -> 200 OK
        using var deleteReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/account/delete")
        {
            Content = JsonContent.Create(new { password })
        };
        deleteReq.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", authData.AccessToken);
        var deleteRes = await _client.SendAsync(deleteReq);
        deleteRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // 4. Subsequent request with blacklisted JWT must be rejected (401)
        using var afterDeleteReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/wallet");
        afterDeleteReq.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", authData.AccessToken);
        var afterDeleteRes = await _client.SendAsync(afterDeleteReq);
        afterDeleteRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 5. Re-registering with the same email succeeds because PII was anonymized
        var reregResponse = await _client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email,
            password,
            fullName = "Re-registered User"
        });
        reregResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
