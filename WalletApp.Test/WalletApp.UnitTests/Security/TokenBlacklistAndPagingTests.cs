using Microsoft.Extensions.Caching.Memory;
using WalletApp.Application.DTOs;
using WalletApp.Infrastructure.Redis;

namespace WalletApp.UnitTests.Security;

public sealed class TokenBlacklistAndPagingTests
{
    [Fact]
    public async Task InMemoryBlacklist_RevokesJti()
    {
        var sut = new InMemoryTokenBlacklist(new MemoryCache(new MemoryCacheOptions()));

        (await sut.IsBlacklistedAsync("jti-1")).Should().BeFalse();

        await sut.BlacklistAsync("jti-1", TimeSpan.FromMinutes(5));

        (await sut.IsBlacklistedAsync("jti-1")).Should().BeTrue();
        (await sut.IsBlacklistedAsync("other")).Should().BeFalse();
    }

    [Fact]
    public async Task InMemoryBlacklist_IgnoresZeroTtl()
    {
        var sut = new InMemoryTokenBlacklist(new MemoryCache(new MemoryCacheOptions()));

        await sut.BlacklistAsync("jti-1", TimeSpan.Zero);

        (await sut.IsBlacklistedAsync("jti-1")).Should().BeFalse();
    }

    [Theory]
    [InlineData(0, 20, 1, 20)]    // page floored to 1
    [InlineData(-5, 20, 1, 20)]
    [InlineData(3, 0, 3, 20)]     // size out of range → default 20
    [InlineData(3, 500, 3, 20)]
    [InlineData(2, 50, 2, 50)]    // valid values pass through
    public void PagedResult_Normalize_Clamps(int page, int size, int expPage, int expSize)
    {
        var (p, s) = PagedResult<string>.Normalize(page, size);

        p.Should().Be(expPage);
        s.Should().Be(expSize);
    }

    [Fact]
    public void PagedResult_TotalPages_RoundsUp()
    {
        var result = new PagedResult<string>(new[] { "a", "b" }, Page: 1, PageSize: 20, TotalCount: 41);
        result.TotalPages.Should().Be(3);
    }
}
