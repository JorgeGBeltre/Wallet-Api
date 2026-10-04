using WalletApp.Application.Services;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;

namespace WalletApp.UnitTests.Payments;

public sealed class LedgerServiceTests
{
    private readonly Mock<ILedgerRepository> _repo = new();
    private readonly LedgerService _sut;
    private readonly Guid _userId = Guid.NewGuid();

    public LedgerServiceTests()
    {
        _repo.Setup(r => r.AddAsync(It.IsAny<LedgerEntry>())).Returns(Task.CompletedTask);
        _repo.Setup(r => r.SaveChangesAsync()).Returns(Task.CompletedTask);
        _sut = new LedgerService(_repo.Object);
    }

    [Fact]
    public async Task DebitAsync_WritesNegativeEntry()
    {
        _repo.Setup(r => r.ExistsByReferenceAsync("REF-1")).ReturnsAsync(false);
        _repo.Setup(r => r.GetBalanceAsync(_userId, "USD")).ReturnsAsync(100m);
        LedgerEntry? captured = null;
        _repo.Setup(r => r.AddAsync(It.IsAny<LedgerEntry>()))
             .Callback<LedgerEntry>(e => captured = e)
             .Returns(Task.CompletedTask);

        var ok = await _sut.DebitAsync(_userId, "USD", 10m, "PAYPAL_REFUND", "REF-1", "refund");

        ok.Should().BeTrue();
        captured.Should().NotBeNull();
        captured!.Amount.Should().Be(-10m);
        captured.UserId.Should().Be(_userId);
        captured.Reference.Should().Be("REF-1");
    }

    [Fact]
    public async Task DebitAsync_WhenInsufficientBalance_ReturnsFalse()
    {
        _repo.Setup(r => r.ExistsByReferenceAsync("REF-1")).ReturnsAsync(false);
        _repo.Setup(r => r.GetBalanceAsync(_userId, "USD")).ReturnsAsync(5m);

        var ok = await _sut.DebitAsync(_userId, "USD", 10m, "PAYPAL_REFUND", "REF-1", "refund");

        ok.Should().BeFalse();
        _repo.Verify(r => r.AddAsync(It.IsAny<LedgerEntry>()), Times.Never);
    }

    [Fact]
    public async Task DebitAsync_IsIdempotent_OnDuplicateReference()
    {
        _repo.Setup(r => r.ExistsByReferenceAsync("REF-1")).ReturnsAsync(true);

        var ok = await _sut.DebitAsync(_userId, "USD", 10m, "PAYPAL_REFUND", "REF-1");

        ok.Should().BeFalse();
        _repo.Verify(r => r.AddAsync(It.IsAny<LedgerEntry>()), Times.Never);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task DebitAsync_RejectsNonPositiveAmount(decimal amount)
    {
        var ok = await _sut.DebitAsync(_userId, "USD", amount, "PAYPAL_REFUND", "REF-1");

        ok.Should().BeFalse();
        _repo.Verify(r => r.AddAsync(It.IsAny<LedgerEntry>()), Times.Never);
    }
}
