using System.Text.Json;
using AuditService.Application.Models;
using AuditService.Infrastructure.Cache;
using AuditService.Infrastructure.Settings;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shouldly;

namespace AuditService.Tests.Infrastructure.Cache;

public class RedisUserProfileCacheTests
{
    private const int UserId = 2;

    private readonly IDistributedCache _inner =
        new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));

    private readonly RedisUserProfileCache _cache;

    public RedisUserProfileCacheTests()
    {
        var settings = Options.Create(new RedisSettings
        {
            ConnectionString = "unused",
            ProfileTtl = TimeSpan.FromMinutes(3),
            EmptyTtl = TimeSpan.FromMinutes(1)
        });

        _cache = new RedisUserProfileCache(settings, _inner, NullLogger<RedisUserProfileCache>.Instance);
    }

    private static UserProfileSnapshotResult Profile() => new()
    {
        UserId = UserId,
        Version = 3,
        OccurredAt = new DateTimeOffset(2026, 11, 10, 9, 0, 0, TimeSpan.Zero),
        Name = "Danylo",
        Email = "danylo@gmail.com"
    };

    [Fact]
    public async Task GetAsync_NothingStored_ReturnsNull()
    {
        var ct = TestContext.Current.CancellationToken;

        var result = await _cache.GetAsync(UserId, ct);

        result.ShouldBeNull();
    }

    [Fact]
    public async Task SetProfileThenGet_ReturnsSameProfile()
    {
        var ct = TestContext.Current.CancellationToken;
        await _cache.SetProfileAsync(UserId, Profile(), ct);

        var result = await _cache.GetAsync(UserId, ct);

        result.ShouldNotBeNull();
        result.Profile.ShouldNotBeNull();
        result.Profile.UserId.ShouldBe(UserId);
        result.Profile.Version.ShouldBe(3);
        result.Profile.Name.ShouldBe("Danylo");
        result.Profile.Email.ShouldBe("danylo@gmail.com");
    }

    [Fact]
    public async Task SetEmptyThenGet_ReturnsCachedProfileWithNullProfile()
    {
        var ct = TestContext.Current.CancellationToken;
        await _cache.SetEmptyAsync(UserId, ct);

        var result = await _cache.GetAsync(UserId, ct);

        result.ShouldNotBeNull();      // не промах
        result.Profile.ShouldBeNull(); // а метка "пусто"
    }

    [Fact]
    public async Task GetAsync_GarbageInCache_ReturnsNullInsteadOfThrowing()
    {
        var ct = TestContext.Current.CancellationToken;
        await _inner.SetStringAsync($"user:{UserId}", "{ this is not json", ct);

        var result = await _cache.GetAsync(UserId, ct);

        result.ShouldBeNull();
    }

    [Fact]
    public async Task RemoveAsync_AfterSetProfile_NextGetIsMiss()
    {
        var ct = TestContext.Current.CancellationToken;
        await _cache.SetProfileAsync(UserId, Profile(), ct);

        await _cache.RemoveAsync(UserId, ct);

        (await _cache.GetAsync(UserId, ct)).ShouldBeNull();
    }

    [Fact]
    public async Task RemoveAsync_KeyDoesNotExist_DoesNotThrow()
    {
        var ct = TestContext.Current.CancellationToken;

        await Should.NotThrowAsync(() => _cache.RemoveAsync(999, ct));
    }

    [Fact]
    public async Task SetProfile_UsesUserKeyFormat()
    {
        var ct = TestContext.Current.CancellationToken;
        await _cache.SetProfileAsync(UserId, Profile(), ct);

        var raw = await _inner.GetStringAsync("user:2", ct);

        raw.ShouldNotBeNull();
        JsonDocument.Parse(raw).RootElement.TryGetProperty("Profile", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task ProfileAndEmptyMarker_AreIndependentPerUser()
    {
        var ct = TestContext.Current.CancellationToken;
        await _cache.SetProfileAsync(1, Profile(), ct);
        await _cache.SetEmptyAsync(2, ct);

        (await _cache.GetAsync(1, ct))!.Profile.ShouldNotBeNull();
        (await _cache.GetAsync(2, ct))!.Profile.ShouldBeNull();
        (await _cache.GetAsync(3, ct)).ShouldBeNull();
    }
}