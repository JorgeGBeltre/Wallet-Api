using System.Net;
using Microsoft.Extensions.Configuration;
using WalletApp.Infrastructure.External.MonCash;

namespace WalletApp.UnitTests.External;

/// <summary>
/// MonCash previously fabricated a MOCK_ token / redirect URL and a hardcoded
/// ("SUCCESS", 1000, "MOCK_TRANSACTION_PAYMENT") capture whenever the sandbox API
/// returned an error. That is fake financial data. These tests pin that on any API
/// failure the client fails cleanly instead of lying.
/// </summary>
public sealed class MonCashClientTests
{
    /// <summary>Stub handler that returns HTTP 500 for every request.</summary>
    private sealed class AlwaysFailingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(HttpStatusCode.InternalServerError)
            {
                Content = new StringContent("upstream failure")
            };
            return Task.FromResult(response);
        }
    }

    private static MonCashClient BuildClient()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["MonCash:ClientId"] = "dummy-client-id",
                ["MonCash:ClientSecret"] = "dummy-client-secret",
                ["MonCash:Mode"] = "sandbox",
            })
            .Build();

        var httpClient = new HttpClient(new AlwaysFailingHandler());
        return new MonCashClient(httpClient, config);
    }

    [Fact]
    public async Task CreatePayment_OnApiFailure_FailsCleanly_NoMockToken()
    {
        var client = BuildClient();

        var result = await client.CreatePaymentAsync("order1", 100m);

        result.Success.Should().BeFalse();
        result.ErrorMessage.Should().NotBeNull();
        result.Token.Should().BeNull();
        result.RedirectUrl.Should().BeNull();
    }

    [Fact]
    public async Task RetrieveTransaction_OnApiFailure_ReportsFailed_NotFabricatedSuccess()
    {
        var client = BuildClient();

        var result = await client.RetrieveTransactionAsync("tx1");

        result.Status.Should().Be("FAILED");
        result.Amount.Should().Be(0m);
        result.Status.Should().NotBe("SUCCESS");
    }
}
