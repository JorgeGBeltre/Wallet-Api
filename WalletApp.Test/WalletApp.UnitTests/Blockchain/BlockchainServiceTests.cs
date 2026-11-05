using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Interfaces;
using WalletApp.Infrastructure.Blockchain;
using Xunit;

namespace WalletApp.UnitTests.Blockchain
{
    public sealed class BlockchainServiceTests
    {
        [Fact]
        public void BlockchainOptions_DefaultValues_AreCorrect()
        {
            // Arrange & Act
            var options = new BlockchainOptions();

            // Assert
            options.Solana.Network.Should().Be("Devnet");
            options.Ethereum.Network.Should().Be("Sepolia");
            options.Bitcoin.Network.Should().Be("TestNet");
        }

        [Fact]
        public void BlockchainOptions_All_ReturnsThreeChains()
        {
            // Arrange
            var options = new BlockchainOptions();

            // Act
            var list = new List<(string Chain, ChainOptions Options)>(options.All());

            // Assert
            list.Should().HaveCount(3);
            list.Exists(c => c.Chain == "Solana").Should().BeTrue();
            list.Exists(c => c.Chain == "Ethereum").Should().BeTrue();
            list.Exists(c => c.Chain == "Bitcoin").Should().BeTrue();
        }

        [Fact]
        public void SolanaBlockchainService_WithValidConfig_ConstructsSuccessfully()
        {
            // Arrange
            var options = new BlockchainOptions
            {
                Solana = new ChainOptions
                {
                    Network = "Devnet",
                    RpcUrl = "https://api.devnet.solana.com"
                }
            };
            var optionsMock = new Mock<IOptions<BlockchainOptions>>();
            optionsMock.Setup(o => o.Value).Returns(options);

            // Act
            var service = new SolanaBlockchainService(optionsMock.Object);

            // Assert
            service.Should().NotBeNull();
        }

        [Fact]
        public async Task EthereumBlockchainService_GetBalanceAsync_ThrowsWhenRpcUrlIsEmpty()
        {
            // Arrange
            var options = new BlockchainOptions
            {
                Ethereum = new ChainOptions
                {
                    Network = "Sepolia",
                    RpcUrl = ""
                }
            };
            var optionsMock = new Mock<IOptions<BlockchainOptions>>();
            optionsMock.Setup(o => o.Value).Returns(options);
            var service = new EthereumBlockchainService(optionsMock.Object);

            // Act
            Func<Task> act = async () => await service.GetBalanceAsync("0x742d35Cc6634C0532925a3b8D4C9B3bCe4d8B7e");

            // Assert
            await act.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*RPC URL is not configured*");
        }

        [Fact]
        public async Task EthereumBlockchainService_SendTransactionAsync_ThrowsWhenRpcUrlIsEmpty()
        {
            // Arrange
            var options = new BlockchainOptions
            {
                Ethereum = new ChainOptions
                {
                    Network = "Sepolia",
                    RpcUrl = ""
                }
            };
            var optionsMock = new Mock<IOptions<BlockchainOptions>>();
            optionsMock.Setup(o => o.Value).Returns(options);
            var service = new EthereumBlockchainService(optionsMock.Object);

            // Act
            Func<Task> act = async () => await service.SendTransactionAsync(new byte[32], "0x742d35Cc6634C0532925a3b8D4C9B3bCe4d8B7e", 0.1m);

            // Assert
            await act.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*RPC URL is not configured*");
        }

        [Fact]
        public async Task BitcoinBlockchainService_GetBalanceAsync_ThrowsWhenAddressIsInvalidForNetwork()
        {
            // Arrange
            var options = new BlockchainOptions
            {
                Bitcoin = new ChainOptions
                {
                    Network = "Testnet",
                    RpcUrl = "https://blockstream.info/testnet/api/"
                }
            };
            var optionsMock = new Mock<IOptions<BlockchainOptions>>();
            optionsMock.Setup(o => o.Value).Returns(options);
            var httpClient = new System.Net.Http.HttpClient();
            var service = new BitcoinBlockchainService(httpClient, optionsMock.Object);

            // Act
            Func<Task> act = async () => await service.GetBalanceAsync("invalid-bitcoin-address");

            // Assert
            await act.Should().ThrowAsync<ArgumentException>()
                .WithMessage("*Invalid Bitcoin public address*");
        }

        [Fact]
        public async Task TransactionConfirmationProcessor_ProcessesAndConfirmsTransactions()
        {
            // Arrange
            var solanaMock = new Mock<ISolanaBlockchainService>();
            var ethMock = new Mock<IEthereumBlockchainService>();
            var btcMock = new Mock<IBitcoinBlockchainService>();
            var txRepoMock = new Mock<ITransactionRepository>();
            var uowMock = new Mock<IUnitOfWork>();

            var tx = new WalletApp.Domain.Entities.Transaction
            {
                BlockchainNetwork = "ETH_SEPOLIA",
                BlockchainTxHash = "0xhash",
                Status = WalletApp.Domain.Enums.TransactionStatus.Pending,
                Confirmations = 0,
                RequiredConfirmations = 3
            };

            txRepoMock.Setup(r => r.GetPendingTransactionsAsync())
                .ReturnsAsync(new List<WalletApp.Domain.Entities.Transaction> { tx });

            ethMock.Setup(s => s.GetTransactionConfirmationsAsync(tx.BlockchainTxHash))
                .ReturnsAsync((3, true, false));

            var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
            services.AddSingleton(solanaMock.Object);
            services.AddSingleton(ethMock.Object);
            services.AddSingleton(btcMock.Object);
            services.AddSingleton(txRepoMock.Object);
            services.AddSingleton(uowMock.Object);
            var provider = services.BuildServiceProvider();

            var scopeMock = new Mock<Microsoft.Extensions.DependencyInjection.IServiceScope>();
            scopeMock.Setup(s => s.ServiceProvider).Returns(provider);

            var scopeFactoryMock = new Mock<Microsoft.Extensions.DependencyInjection.IServiceScopeFactory>();
            scopeFactoryMock.Setup(f => f.CreateScope()).Returns(scopeMock.Object);

            var loggerMock = new Mock<Microsoft.Extensions.Logging.ILogger<TransactionConfirmationProcessor>>();

            var processor = new TransactionConfirmationProcessor(scopeFactoryMock.Object, loggerMock.Object);

            // Act
            var method = typeof(TransactionConfirmationProcessor)
                .GetMethod("ProcessPendingTransactionsAsync", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            
            await (Task)method.Invoke(processor, new object[] { CancellationToken.None });

            // Assert
            tx.Status.Should().Be(WalletApp.Domain.Enums.TransactionStatus.Confirmed);
            tx.Confirmations.Should().Be(3);
            tx.ConfirmedAt.Should().NotBeNull();
            uowMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task TransactionConfirmationProcessor_MarksAsFailed_WhenOnChainFailed()
        {
            // Arrange
            var solanaMock = new Mock<ISolanaBlockchainService>();
            var ethMock = new Mock<IEthereumBlockchainService>();
            var btcMock = new Mock<IBitcoinBlockchainService>();
            var txRepoMock = new Mock<ITransactionRepository>();
            var uowMock = new Mock<IUnitOfWork>();

            var tx = new WalletApp.Domain.Entities.Transaction
            {
                BlockchainNetwork = "SOL_DEVNET",
                BlockchainTxHash = "solhash",
                Status = WalletApp.Domain.Enums.TransactionStatus.Pending,
                Confirmations = 0,
                RequiredConfirmations = 3
            };

            txRepoMock.Setup(r => r.GetPendingTransactionsAsync())
                .ReturnsAsync(new List<WalletApp.Domain.Entities.Transaction> { tx });

            solanaMock.Setup(s => s.GetTransactionConfirmationsAsync(tx.BlockchainTxHash))
                .ReturnsAsync((0, false, true));

            var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
            services.AddSingleton(solanaMock.Object);
            services.AddSingleton(ethMock.Object);
            services.AddSingleton(btcMock.Object);
            services.AddSingleton(txRepoMock.Object);
            services.AddSingleton(uowMock.Object);
            var provider = services.BuildServiceProvider();

            var scopeMock = new Mock<Microsoft.Extensions.DependencyInjection.IServiceScope>();
            scopeMock.Setup(s => s.ServiceProvider).Returns(provider);

            var scopeFactoryMock = new Mock<Microsoft.Extensions.DependencyInjection.IServiceScopeFactory>();
            scopeFactoryMock.Setup(f => f.CreateScope()).Returns(scopeMock.Object);

            var loggerMock = new Mock<Microsoft.Extensions.Logging.ILogger<TransactionConfirmationProcessor>>();

            var processor = new TransactionConfirmationProcessor(scopeFactoryMock.Object, loggerMock.Object);

            // Act
            var method = typeof(TransactionConfirmationProcessor)
                .GetMethod("ProcessPendingTransactionsAsync", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            
            await (Task)method.Invoke(processor, new object[] { CancellationToken.None });

            // Assert
            tx.Status.Should().Be(WalletApp.Domain.Enums.TransactionStatus.Failed);
            uowMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task TransactionConfirmationProcessor_MarksAsFailed_WhenTimedOut()
        {
            // Arrange
            var solanaMock = new Mock<ISolanaBlockchainService>();
            var ethMock = new Mock<IEthereumBlockchainService>();
            var btcMock = new Mock<IBitcoinBlockchainService>();
            var txRepoMock = new Mock<ITransactionRepository>();
            var uowMock = new Mock<IUnitOfWork>();

            var tx = new WalletApp.Domain.Entities.Transaction
            {
                BlockchainNetwork = "BTC_TESTNET",
                BlockchainTxHash = "btchash",
                Status = WalletApp.Domain.Enums.TransactionStatus.Pending,
                Confirmations = 0,
                RequiredConfirmations = 3
            };

            // Manually modify the CreatedAt backing field to exceed Bitcoin's 3-hour confirmation window
            var field = typeof(WalletApp.Domain.Primitives.AuditableEntity).GetField("<CreatedAt>k__BackingField", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            field?.SetValue(tx, DateTime.UtcNow.AddHours(-4));

            txRepoMock.Setup(r => r.GetPendingTransactionsAsync())
                .ReturnsAsync(new List<WalletApp.Domain.Entities.Transaction> { tx });

            var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
            services.AddSingleton(solanaMock.Object);
            services.AddSingleton(ethMock.Object);
            services.AddSingleton(btcMock.Object);
            services.AddSingleton(txRepoMock.Object);
            services.AddSingleton(uowMock.Object);
            var provider = services.BuildServiceProvider();

            var scopeMock = new Mock<Microsoft.Extensions.DependencyInjection.IServiceScope>();
            scopeMock.Setup(s => s.ServiceProvider).Returns(provider);

            var scopeFactoryMock = new Mock<Microsoft.Extensions.DependencyInjection.IServiceScopeFactory>();
            scopeFactoryMock.Setup(f => f.CreateScope()).Returns(scopeMock.Object);

            var loggerMock = new Mock<Microsoft.Extensions.Logging.ILogger<TransactionConfirmationProcessor>>();

            var processor = new TransactionConfirmationProcessor(scopeFactoryMock.Object, loggerMock.Object);

            // Act
            var method = typeof(TransactionConfirmationProcessor)
                .GetMethod("ProcessPendingTransactionsAsync", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            
            await (Task)method.Invoke(processor, new object[] { CancellationToken.None });

            // Assert
            tx.Status.Should().Be(WalletApp.Domain.Enums.TransactionStatus.Failed);
            uowMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
