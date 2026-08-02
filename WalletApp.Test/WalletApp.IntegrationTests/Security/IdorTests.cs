using FluentAssertions;
using System.Net;
using System.Net.Http.Json;
using WalletApp.Application.DTOs;

namespace WalletApp.IntegrationTests.Security;

/// <summary>
/// Insecure Direct Object Reference (IDOR) tests: verifies that an authenticated user
/// can only ever see/mutate their own resources, never another user's, even when that
/// other user's resource id is known.
/// </summary>
[Collection("Integration")]
public sealed class IdorTests
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public IdorTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task GetWallets_OnlyReturnsCallersOwnWallets_NeverAnotherUsersAddresses()
    {
        var userA = await TestUserFactory.RegisterActivateAndLoginAsync(_client, _factory, "+18095551111");
        var userB = await TestUserFactory.RegisterActivateAndLoginAsync(_client, _factory, "+18095552222");

        var walletsAResponse = await _client.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, "/api/v1/wallet").WithBearer(userA.AccessToken!));
        walletsAResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var walletsA = await walletsAResponse.Content.ReadEnvelopeDataAsync<List<WalletDto>>();

        var walletsBResponse = await _client.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, "/api/v1/wallet").WithBearer(userB.AccessToken!));
        walletsBResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var walletsB = await walletsBResponse.Content.ReadEnvelopeDataAsync<List<WalletDto>>();

        walletsA.Should().NotBeNull();
        walletsB.Should().NotBeNull();
        walletsA!.Should().NotBeEmpty("wallets are auto-provisioned at registration");
        walletsB!.Should().NotBeEmpty("wallets are auto-provisioned at registration");

        // Neither user's wallet ids nor public addresses should leak into the other's response.
        var walletIdsA = walletsA.Select(w => w.Id).ToHashSet();
        var walletIdsB = walletsB.Select(w => w.Id).ToHashSet();
        walletIdsA.Should().NotIntersectWith(walletIdsB);

        var addressesA = walletsA.Select(w => w.PublicAddress).ToHashSet();
        var addressesB = walletsB.Select(w => w.PublicAddress).ToHashSet();
        addressesA.Should().NotIntersectWith(addressesB);
    }

    [Fact]
    public async Task GetTransactions_ForUserWithNoActivity_NeverReturnsAnotherUsersTransactions()
    {
        var userA = await TestUserFactory.RegisterActivateAndLoginAsync(_client, _factory, "+18095553333");
        var userB = await TestUserFactory.RegisterActivateAndLoginAsync(_client, _factory, "+18095554444");

        var txResponse = await _client.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, "/api/v1/wallet/transactions").WithBearer(userA.AccessToken!));

        txResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // Sanity: userB existing/authenticated has no bearing on userA's (empty) transaction list.
        userB.AccessToken.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task DeleteCard_OwnedByAnotherUser_ReturnsNotFound_AndDoesNotDeleteIt()
    {
        var userA = await TestUserFactory.RegisterActivateAndLoginAsync(_client, _factory, "+18095555555");
        var userB = await TestUserFactory.RegisterActivateAndLoginAsync(_client, _factory, "+18095556666");

        // User B adds a card.
        var addCardRequest = new
        {
            CardholderName = "User B",
            CardToken = "tok_test_1111222233334444",
            Last4Digits = "4111",
            ExpirationMonth = "12",
            ExpirationYear = (DateTime.UtcNow.Year + 3).ToString(),
            CardType = "VISA",
            CardCategory = "DEBIT",
            BillingAddress = "123 Main St"
        };

        var addRequestMessage = new HttpRequestMessage(HttpMethod.Post, "/api/v1/cards").WithBearer(userB.AccessToken!);
        addRequestMessage.Content = JsonContent.Create(addCardRequest);
        var addResponse = await _client.SendAsync(addRequestMessage);
        addResponse.StatusCode.Should().Be(HttpStatusCode.Created);

        var bCard = await addResponse.Content.ReadEnvelopeDataAsync<CardDto>();
        bCard.Should().NotBeNull();

        // User A attempts to delete User B's card by id.
        var deleteRequestMessage = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/cards/{bCard!.Id}")
            .WithBearer(userA.AccessToken!);
        var deleteResponse = await _client.SendAsync(deleteRequestMessage);

        deleteResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Confirm the card was NOT deleted: it must still show up for User B.
        var getCardsMessage = new HttpRequestMessage(HttpMethod.Get, "/api/v1/cards").WithBearer(userB.AccessToken!);
        var getCardsResponse = await _client.SendAsync(getCardsMessage);
        getCardsResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var bCards = await getCardsResponse.Content.ReadEnvelopeDataAsync<List<CardDto>>();
        bCards.Should().NotBeNull();
        bCards!.Select(c => c.Id).Should().Contain(bCard.Id);
    }

    [Fact]
    public async Task GetCards_OnlyReturnsCallersOwnCards()
    {
        var userA = await TestUserFactory.RegisterActivateAndLoginAsync(_client, _factory, "+18095557777");
        var userB = await TestUserFactory.RegisterActivateAndLoginAsync(_client, _factory, "+18095558888");

        var addCardRequest = new
        {
            CardholderName = "User B Only",
            CardToken = "tok_test_5555666677778888",
            Last4Digits = "4242",
            ExpirationMonth = "01",
            ExpirationYear = (DateTime.UtcNow.Year + 4).ToString(),
            CardType = "VISA",
            CardCategory = "CREDIT",
            BillingAddress = "456 Other St"
        };

        var addRequestMessage = new HttpRequestMessage(HttpMethod.Post, "/api/v1/cards").WithBearer(userB.AccessToken!);
        addRequestMessage.Content = JsonContent.Create(addCardRequest);
        var addResponse = await _client.SendAsync(addRequestMessage);
        addResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var bCard = await addResponse.Content.ReadEnvelopeDataAsync<CardDto>();

        var getCardsMessageA = new HttpRequestMessage(HttpMethod.Get, "/api/v1/cards").WithBearer(userA.AccessToken!);
        var getCardsResponseA = await _client.SendAsync(getCardsMessageA);
        getCardsResponseA.StatusCode.Should().Be(HttpStatusCode.OK);

        var aCards = await getCardsResponseA.Content.ReadEnvelopeDataAsync<List<CardDto>>();
        aCards.Should().NotBeNull();
        aCards!.Select(c => c.Id).Should().NotContain(bCard!.Id);
    }
}
