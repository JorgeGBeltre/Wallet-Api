using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;
using WalletApp.Application.DTOs;
using WalletApp.Infrastructure.Data;

namespace WalletApp.IntegrationTests.Security;

/// <summary>
/// Shared helper for security tests that need a fully authenticated user. Mirrors the
/// register -> DB-activate -> login sequence established in AuthControllerTests
/// (activation OTP is not readable from the test, so the user is flipped active
/// directly via the DbContext, same as the existing pattern).
/// </summary>
internal static class TestUserFactory
{
    private static int s_phoneSequence = 1000000;

    public static string GenerateUniquePhone()
        => $"+1829{System.Threading.Interlocked.Increment(ref s_phoneSequence):D7}";

    public static async Task<AuthResponse> RegisterActivateAndLoginAsync(
        HttpClient client, CustomWebApplicationFactory factory, string? phone = null)
    {
        var email = $"sec_{Guid.NewGuid():N}@example.com";
        var password = "Test@Password1!";

        var registerRequest = new
        {
            Email = email,
            Password = password,
            FullName = "Security Test User",
            Phone = phone ?? GenerateUniquePhone()
        };

        var regResponse = await client.PostAsJsonAsync("/api/v1/auth/register", registerRequest);
        regResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        using (var scope = factory.Services.CreateScope())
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

        var loginRequest = new { Email = email, Password = password };
        var loginResponse = await client.PostAsJsonAsync("/api/v1/auth/login", loginRequest);
        loginResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var authResponse = await loginResponse.Content.ReadEnvelopeDataAsync<AuthResponse>();
        authResponse.Should().NotBeNull();
        authResponse!.Success.Should().BeTrue();
        authResponse.AccessToken.Should().NotBeNullOrEmpty();
        authResponse.RefreshToken.Should().NotBeNullOrEmpty();

        return authResponse;
    }

    public static HttpRequestMessage WithBearer(this HttpRequestMessage message, string accessToken)
    {
        message.Headers.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        return message;
    }
}
