using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using System.Net;
using System.Net.Http.Json;

namespace WalletApp.IntegrationTests.Auth;

/// <summary>
/// Integration tests for AuthController endpoints using WebApplicationFactory.
/// These tests spin up the full pipeline but require a running PostgreSQL instance.
/// Use Testcontainers or a test database for CI/CD.
/// </summary>
public sealed class AuthControllerTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public AuthControllerTests(WebApplicationFactory<Program> factory)
    {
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

        var response = await _client.PostAsJsonAsync("/api/auth/register", request);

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

        var response = await _client.PostAsJsonAsync("/api/auth/register", request);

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

        var response = await _client.PostAsJsonAsync("/api/auth/login", request);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetWallets_WithoutToken_Returns401()
    {
        var response = await _client.GetAsync("/api/wallet");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
