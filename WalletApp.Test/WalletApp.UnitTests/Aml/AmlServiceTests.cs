using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using WalletApp.Application.Interfaces;
using WalletApp.Application.Services;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;
using Xunit;

namespace WalletApp.UnitTests.Aml;

public class AmlServiceTests
{
    private readonly Mock<IUserRepository> _userRepo = new();
    private readonly Mock<IWalletRepository> _walletRepo = new();
    private readonly Mock<ITransactionRepository> _txRepo = new();
    private readonly Mock<IPriceOracle> _priceOracle = new();
    private readonly AmlService _sut;

    public AmlServiceTests()
    {
        _priceOracle.Setup(p => p.GetUsdPricesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, decimal>
            {
                ["BTC"] = 90000.00m,
                ["ETH"] = 3000.00m,
                ["SOL"] = 150.00m,
                ["USDC"] = 1.00m
            });

        _sut = new AmlService(
            _userRepo.Object,
            _walletRepo.Object,
            _txRepo.Object,
            _priceOracle.Object);
    }

    [Fact]
    public async Task ValidateTransactionAsync_NonKycUser_SingleTxOver200UsdInBtc_ReturnsFailure()
    {
        var user = new User { KycStatus = "NONE" };
        _userRepo.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);

        // 0.5 BTC @ $90,000 = $45,000 USD (exceeds $200 non-KYC limit)
        var result = await _sut.ValidateTransactionAsync(user.Id, 0.5m, "BTC_MAINNET");

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Aml.TransactionLimitExceeded");
    }

    [Fact]
    public async Task ValidateTransactionAsync_NonKycUser_SingleTxUnder200UsdInUsdc_ReturnsSuccess()
    {
        var user = new User { KycStatus = "NONE" };
        _userRepo.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        _walletRepo.Setup(r => r.GetByUserIdAsync(user.Id)).ReturnsAsync(new List<Wallet>());
        _txRepo.Setup(r => r.FindAsync(It.IsAny<Expression<Func<Transaction, bool>>>()))
            .ReturnsAsync(new List<Transaction>());

        // 150 USDC @ $1.00 = $150 USD (under $200 non-KYC limit)
        var result = await _sut.ValidateTransactionAsync(user.Id, 150m, "USDC");

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task ValidateTransactionAsync_KycUser_SingleTxUnder2500UsdInEth_ReturnsSuccess()
    {
        var user = new User { KycStatus = "APPROVED" };
        _userRepo.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        _walletRepo.Setup(r => r.GetByUserIdAsync(user.Id)).ReturnsAsync(new List<Wallet>());
        _txRepo.Setup(r => r.FindAsync(It.IsAny<Expression<Func<Transaction, bool>>>()))
            .ReturnsAsync(new List<Transaction>());

        // 0.5 ETH @ $3,000 = $1,500 USD (under $2,500 KYC limit)
        var result = await _sut.ValidateTransactionAsync(user.Id, 0.5m, "ETH_MAINNET");

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task ValidateTransactionAsync_MultiAssetDailySpent_ExceedsDailyLimit_ReturnsFailure()
    {
        var user = new User { KycStatus = "APPROVED" };
        _userRepo.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);

        var wallet = new Wallet { UserId = user.Id };
        _walletRepo.Setup(r => r.GetByUserIdAsync(user.Id))
            .ReturnsAsync(new List<Wallet> { wallet });

        // Past 24h txs: 3 BTC ($270,000) which already exceeds daily limit $10,000 USD
        var pastTx = new Transaction
        {
            FromWalletId = wallet.Id,
            Amount = 3.0m,
            BlockchainNetwork = "BTC_MAINNET",
            CreatedAt = DateTime.UtcNow.AddHours(-2)
        };
        _txRepo.Setup(r => r.FindAsync(It.IsAny<Expression<Func<Transaction, bool>>>()))
            .ReturnsAsync(new List<Transaction> { pastTx });

        var result = await _sut.ValidateTransactionAsync(user.Id, 0.5m, "ETH_MAINNET");

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Aml.DailyLimitExceeded");
    }
}
