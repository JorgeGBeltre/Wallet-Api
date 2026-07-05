using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using WalletApp.Infrastructure.External.Kyc;

namespace WalletApp.UnitTests.Kyc;

/// <summary>
/// Captures the last outgoing request so the test can assert URL/headers without hitting Sumsub.
/// </summary>
internal sealed class FakeHttpMessageHandler : HttpMessageHandler
{
    private readonly HttpStatusCode _statusCode;
    private readonly string _responseBody;

    public HttpRequestMessage? LastRequest { get; private set; }
    public string? LastRequestBody { get; private set; }

    public FakeHttpMessageHandler(HttpStatusCode statusCode, string responseBody)
    {
        _statusCode = statusCode;
        _responseBody = responseBody;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        LastRequest = request;
        LastRequestBody = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);

        return new HttpResponseMessage(_statusCode)
        {
            Content = new StringContent(_responseBody, Encoding.UTF8, "application/json")
        };
    }
}

public sealed class SumsubKycProviderClientTests
{
    private static SumsubKycProviderClient BuildClient(KycOptions options, FakeHttpMessageHandler handler)
    {
        var httpClient = new HttpClient(handler) { BaseAddress = null };
        return new SumsubKycProviderClient(httpClient, Options.Create(options), NullLogger<SumsubKycProviderClient>.Instance);
    }

    [Fact]
    public void IsConfigured_WhenProviderUnset_IsFalse()
    {
        var options = new KycOptions { Provider = "", ApiToken = "", SecretKey = "" };
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, "{}");
        var sut = BuildClient(options, handler);

        sut.IsConfigured.Should().BeFalse();
    }

    [Fact]
    public void IsConfigured_WhenApiTokenEmpty_IsFalse()
    {
        var options = new KycOptions { Provider = "sumsub", ApiToken = "", SecretKey = "secret" };
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, "{}");
        var sut = BuildClient(options, handler);

        sut.IsConfigured.Should().BeFalse();
    }

    [Fact]
    public async Task GetSdkToken_WhenNotConfigured_ReturnsNotConfigured_AndMakesNoHttpCall()
    {
        var options = new KycOptions { Provider = "", ApiToken = "", SecretKey = "" };
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, "{\"token\":\"should-not-be-used\"}");
        var sut = BuildClient(options, handler);

        var result = await sut.GetSdkTokenAsync(Guid.NewGuid());

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Kyc.NotConfigured");
        handler.LastRequest.Should().BeNull("no HTTP call should be made when the provider is unconfigured");
    }

    [Fact]
    public async Task GetSdkToken_WhenConfigured_SendsExpectedHeadersAndUrl_AndParsesToken()
    {
        var options = new KycOptions
        {
            Provider = "sumsub",
            ApiToken = "test-app-token",
            SecretKey = "test-secret-key",
            BaseUrl = "https://api.sumsub.com",
            LevelName = "basic-kyc-level"
        };
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, "{\"token\":\"fake-sdk-token-123\",\"userId\":\"abc\"}");
        var sut = BuildClient(options, handler);
        var userId = Guid.NewGuid();

        var result = await sut.GetSdkTokenAsync(userId);

        result.IsSuccess.Should().BeTrue();
        result.Value.SdkToken.Should().Be("fake-sdk-token-123");
        result.Value.Provider.Should().Be("sumsub");

        handler.LastRequest.Should().NotBeNull();
        var request = handler.LastRequest!;
        request.Method.Should().Be(HttpMethod.Post);
        request.RequestUri!.ToString().Should().Be(
            $"https://api.sumsub.com/resources/accessTokens?userId={userId}&levelName=basic-kyc-level");

        request.Headers.GetValues("X-App-Token").Should().ContainSingle().Which.Should().Be("test-app-token");
        request.Headers.Contains("X-App-Access-Ts").Should().BeTrue();
        var ts = long.Parse(request.Headers.GetValues("X-App-Access-Ts").Single());
        var sig = request.Headers.GetValues("X-App-Access-Sig").Single();

        var pathWithQuery = $"/resources/accessTokens?userId={userId}&levelName=basic-kyc-level";
        var expectedSig = SumsubKycProviderClient.BuildSignature(
            options.SecretKey, ts, "POST", pathWithQuery, handler.LastRequestBody ?? string.Empty);
        sig.Should().Be(expectedSig);
    }

    [Fact]
    public async Task GetSdkToken_WhenProviderReturnsNonSuccess_ReturnsProviderError_NotAFakeToken()
    {
        var options = new KycOptions { Provider = "sumsub", ApiToken = "tok", SecretKey = "sec" };
        var handler = new FakeHttpMessageHandler(HttpStatusCode.Unauthorized, "{\"description\":\"invalid signature\"}");
        var sut = BuildClient(options, handler);

        var result = await sut.GetSdkTokenAsync(Guid.NewGuid());

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Kyc.ProviderError");
    }

    [Fact]
    public async Task GetSdkToken_WhenResponseHasNoToken_ReturnsProviderError()
    {
        var options = new KycOptions { Provider = "sumsub", ApiToken = "tok", SecretKey = "sec" };
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, "{\"userId\":\"abc\"}");
        var sut = BuildClient(options, handler);

        var result = await sut.GetSdkTokenAsync(Guid.NewGuid());

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Kyc.ProviderError");
    }
}

public sealed class SumsubSignatureTests
{
    [Fact]
    public void BuildSignature_ProducesExpectedHmacSha256Hex_ForKnownVector()
    {
        const string secret = "my-secret-key";
        const long ts = 1_700_000_000L;
        const string method = "POST";
        const string path = "/resources/accessTokens?userId=u1&levelName=basic-kyc-level";
        const string body = "";

        var actual = SumsubKycProviderClient.BuildSignature(secret, ts, method, path, body);

        // Independently compute the expected digest using the same documented Sumsub scheme:
        // HMAC_SHA256(secret, ts + METHOD + path+query + body), to prove BuildSignature is a
        // faithful, deterministic implementation and not a tautological self-check.
        var payload = Encoding.UTF8.GetBytes(ts.ToString() + method + path + body);
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var expectedBytes = hmac.ComputeHash(payload);
        var expected = Convert.ToHexString(expectedBytes).ToLowerInvariant();

        actual.Should().Be(expected);
        actual.Should().HaveLength(64); // SHA-256 -> 32 bytes -> 64 hex chars
    }

    [Fact]
    public void BuildSignature_IsDeterministic_SameInputsSameOutput()
    {
        var sig1 = SumsubKycProviderClient.BuildSignature("secret", 123456, "post", "/path?x=1", "");
        var sig2 = SumsubKycProviderClient.BuildSignature("secret", 123456, "POST", "/path?x=1", "");

        sig1.Should().Be(sig2, "method casing must be normalized to uppercase before signing");
    }

    [Fact]
    public void BuildSignature_DifferentSecrets_ProduceDifferentSignatures()
    {
        var sig1 = SumsubKycProviderClient.BuildSignature("secret-a", 123456, "POST", "/path", "");
        var sig2 = SumsubKycProviderClient.BuildSignature("secret-b", 123456, "POST", "/path", "");

        sig1.Should().NotBe(sig2);
    }
}
