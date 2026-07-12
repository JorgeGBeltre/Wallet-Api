using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using WalletApp.Infrastructure.Security;

namespace WalletApp.UnitTests.Security;

public sealed class WebhookSignatureValidatorTests
{
    private const string Provider = "MonCash";
    private const string Secret = "super_secret_value";

    private static WebhookSignatureValidator CreateValidator(string? secret = Secret)
    {
        var settings = new Dictionary<string, string?>();
        if (secret is not null)
            settings[$"Webhooks:{Provider}:Secret"] = secret;

        var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new WebhookSignatureValidator(config, NullLogger<WebhookSignatureValidator>.Instance);
    }

    private static string ComputeSignature(string body, string secret)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(body));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    [Fact]
    public void IsValid_WithCorrectSignature_ReturnsTrue()
    {
        var validator = CreateValidator();
        var body = "{\"orderId\":\"123\"}";
        var signature = ComputeSignature(body, Secret);

        validator.IsValid(Provider, body, signature).Should().BeTrue();
    }

    [Fact]
    public void IsValid_WithSha256Prefix_ReturnsTrue()
    {
        var validator = CreateValidator();
        var body = "{\"orderId\":\"123\"}";
        var signature = "sha256=" + ComputeSignature(body, Secret);

        validator.IsValid(Provider, body, signature).Should().BeTrue();
    }

    [Fact]
    public void IsValid_WithTamperedBody_ReturnsFalse()
    {
        var validator = CreateValidator();
        var signature = ComputeSignature("{\"orderId\":\"123\"}", Secret);

        validator.IsValid(Provider, "{\"orderId\":\"999\"}", signature).Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-real-signature")]
    public void IsValid_WithMissingOrWrongSignature_ReturnsFalse(string? signature)
    {
        var validator = CreateValidator();
        validator.IsValid(Provider, "{\"orderId\":\"123\"}", signature).Should().BeFalse();
    }

    [Fact]
    public void IsValid_WhenSecretNotConfigured_FailsClosed()
    {
        var validator = CreateValidator(secret: null);
        var body = "{\"orderId\":\"123\"}";
        // Even a "correctly" computed signature must be rejected when no secret is set.
        var signature = ComputeSignature(body, Secret);

        validator.IsValid(Provider, body, signature).Should().BeFalse();
    }
}
