using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Moq;
using WalletApp.Domain.Interfaces;
using WalletApp.Infrastructure.Security;
using Xunit;

namespace WalletApp.UnitTests.Security;

public class KeyVaultServiceTests
{
    private readonly Mock<IEncryptionService> _encryptionService = new();

    [Fact]
    public async Task EncryptPrivateKeyAsync_WhenVaultUriNull_UsesLocalDevKeyEncryption()
    {
        var inMemorySettings = new Dictionary<string, string?>
        {
            ["AZURE_KEY_VAULT_URI"] = null
        };
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(inMemorySettings)
            .Build();

        _encryptionService
            .Setup(e => e.Encrypt(It.IsAny<byte[]>(), It.IsAny<byte[]>()))
            .Returns("local_encrypted_payload");

        var sut = new KeyVaultService(config, _encryptionService.Object);

        var keyBytes = Encoding.UTF8.GetBytes("test_private_key");
        var result = await sut.EncryptPrivateKeyAsync(keyBytes);

        result.Should().Be("local_encrypted_payload");
        _encryptionService.Verify(e => e.Encrypt(keyBytes, It.IsAny<byte[]>()), Times.Once);
    }

    [Fact]
    public void Constructor_InProductionWithoutVaultOrCustomKek_ThrowsInvalidOperationException()
    {
        var inMemorySettings = new Dictionary<string, string?>
        {
            ["AZURE_KEY_VAULT_URI"] = null
        };
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(inMemorySettings)
            .Build();

        var prodEnv = new Mock<IHostEnvironment>();
        prodEnv.SetupGet(e => e.EnvironmentName).Returns(Environments.Production);

        var act = () => new KeyVaultService(config, _encryptionService.Object, environment: prodEnv.Object);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*AZURE_KEY_VAULT_URI*Security:LocalDevKek*");
    }

    [Fact]
    public async Task DecryptPrivateKeyAsync_WhenVaultUriNull_UsesLocalDevKeyDecryption()
    {
        var inMemorySettings = new Dictionary<string, string?>
        {
            ["AZURE_KEY_VAULT_URI"] = null
        };
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(inMemorySettings)
            .Build();

        var originalBytes = Encoding.UTF8.GetBytes("raw_private_key");
        _encryptionService
            .Setup(e => e.Decrypt("local_encrypted_payload", It.IsAny<byte[]>()))
            .Returns(originalBytes);

        var sut = new KeyVaultService(config, _encryptionService.Object);

        var result = await sut.DecryptPrivateKeyAsync("local_encrypted_payload");

        result.Should().Equal(originalBytes);
    }

    [Fact]
    public async Task EncryptPrivateKeyAsync_WhenVaultUriConfiguredAndFails_ThrowsException()
    {
        var inMemorySettings = new Dictionary<string, string?>
        {
            ["AZURE_KEY_VAULT_URI"] = "https://invalid-vault-name.vault.azure.net/"
        };
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(inMemorySettings)
            .Build();

        var sut = new KeyVaultService(config, _encryptionService.Object);

        var keyBytes = Encoding.UTF8.GetBytes("test_private_key");
        
        // AKV network call to invalid endpoint will throw an exception.
        // Verifying it fails closed (throws exception) rather than returning local encryption.
        var act = async () => await sut.EncryptPrivateKeyAsync(keyBytes);

        await act.Should().ThrowAsync<Exception>();
        _encryptionService.Verify(e => e.Encrypt(It.IsAny<byte[]>(), It.IsAny<byte[]>()), Times.Never);
    }
}
