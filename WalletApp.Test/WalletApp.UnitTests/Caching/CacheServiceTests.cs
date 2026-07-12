using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using FluentAssertions;
using StackExchange.Redis;
using WalletApp.Infrastructure.Caching;
using Xunit;

namespace WalletApp.UnitTests.Caching
{
    public sealed class CacheServiceTests
    {
        [Fact]
        public async Task InMemoryCacheService_SavesAndRetrievesValue()
        {
            // Arrange
            var memoryCache = new MemoryCache(new MemoryCacheOptions());
            var sut = new InMemoryCacheService(memoryCache);
            var key = "test_key";
            var expectedValue = "cached_value";

            // Act
            await sut.SetAsync(key, expectedValue, TimeSpan.FromMinutes(1));
            var result = await sut.GetAsync<string>(key);

            // Assert
            result.Should().Be(expectedValue);
        }

        [Fact]
        public async Task InMemoryCacheService_ReturnsDefault_WhenKeyDoesNotExist()
        {
            // Arrange
            var memoryCache = new MemoryCache(new MemoryCacheOptions());
            var sut = new InMemoryCacheService(memoryCache);

            // Act
            var result = await sut.GetAsync<string>("non_existing_key");

            // Assert
            result.Should().BeNull();
        }
    }
}
