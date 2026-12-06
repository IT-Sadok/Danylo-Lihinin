using AuditService.Application.Interfaces.Cache;
using AuditService.Application.Interfaces.Repositories;
using AuditService.Application.Models;
using AuditService.Application.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;

namespace AuditService.Tests.Application.Services;

public class UserProfileAuditServiceTests
{
    private const int UserId = 2;

    private readonly Mock<IUserProfileCache> _cache = new();
    private readonly Mock<IUserProfileHistoryRepository> _repository = new();
    private readonly UserProfileAuditService _service;

    public UserProfileAuditServiceTests()
    {
        _service = new UserProfileAuditService(
            _repository.Object,
            _cache.Object,
            NullLogger<UserProfileAuditService>.Instance);
    }

    private static UserProfileSnapshotResult Snapshot(int version = 3, string name = "Danylo") => new()
    {
        UserId = UserId,
        Version = version,
        OccurredAt = new DateTimeOffset(2026, 11, 10, 9, 0, 0, TimeSpan.Zero),
        Name = name,
        Email = $"{name.ToLower()}@gmail.com"
    };

    private static PagedResult<UserProfileSnapshotResult> History(long total, params UserProfileSnapshotResult[] items) =>
        new() { Items = items.ToList(), TotalCount = total };

    private void CacheReturns(CachedProfile? value) =>
        _cache.Setup(c => c.GetAsync(UserId, It.IsAny<CancellationToken>())).ReturnsAsync(value);

    private void MongoCurrentReturns(UserProfileSnapshotResult? value) =>
        _repository
            .Setup(r => r.GetUserProfileSnapshotAsync(UserId, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(value);

    private void MongoHistoryReturns(PagedResult<UserProfileSnapshotResult> page) =>
        _repository
            .Setup(r => r.GetUserProfileHistoryAsync(UserId, It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(page);

    private void VerifyCacheWrites(Times profile, Times empty)
    {
        _cache.Verify(c => c.SetProfileAsync(UserId, It.IsAny<UserProfileSnapshotResult>(), It.IsAny<CancellationToken>()), profile);
        _cache.Verify(c => c.SetEmptyAsync(UserId, It.IsAny<CancellationToken>()), empty);
    }

    [Fact]
    public async Task GetUserHistory_CacheHit_ReturnsProfileAndSkipsMongoForCurrentProfile()
    {
        var ct = TestContext.Current.CancellationToken;
        CacheReturns(new CachedProfile(Snapshot()));
        MongoHistoryReturns(History(1, Snapshot()));

        var result = await _service.GetUserHistoryAsync(UserId, 1, 20, ct);

        result.ShouldNotBeNull();
        result.Current.UserName.ShouldBe("Danylo");
        _repository.Verify(r => r.GetUserProfileSnapshotAsync(
            It.IsAny<int>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Never);
        VerifyCacheWrites(Times.Never(), Times.Never());
    }

    [Fact]
    public async Task GetUserHistory_CacheHoldsEmptyMarker_ReturnsNullAndSkipsMongo()
    {
        var ct = TestContext.Current.CancellationToken;
        CacheReturns(new CachedProfile(null));

        var result = await _service.GetUserHistoryAsync(UserId, 1, 20, ct);

        result.ShouldBeNull();
        _repository.Verify(r => r.GetUserProfileSnapshotAsync(
            It.IsAny<int>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Never);
        _repository.Verify(r => r.GetUserProfileHistoryAsync(
            It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        VerifyCacheWrites(Times.Never(), Times.Never());
    }

    [Fact]
    public async Task GetUserHistory_CacheMissAndProfileInMongo_CachesProfileAndDoesNotCacheEmpty()
    {
        var ct = TestContext.Current.CancellationToken;
        CacheReturns(null);
        MongoCurrentReturns(Snapshot());
        MongoHistoryReturns(History(1, Snapshot()));

        var result = await _service.GetUserHistoryAsync(UserId, 1, 20, ct);

        result.ShouldNotBeNull();
        result.Current.Email.ShouldBe("danylo@gmail.com");
        VerifyCacheWrites(Times.Once(), Times.Never());
    }

    [Fact]
    public async Task GetUserHistory_CacheMissAndNothingInMongo_CachesEmptyMarkerAndReturnsNull()
    {
        var ct = TestContext.Current.CancellationToken;
        CacheReturns(null);
        MongoCurrentReturns(null);

        var result = await _service.GetUserHistoryAsync(UserId, 1, 20, ct);

        result.ShouldBeNull();
        VerifyCacheWrites(Times.Never(), Times.Once());
        _repository.Verify(r => r.GetUserProfileHistoryAsync(
            It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetUserHistory_CacheReadThrows_FallsBackToMongo()
    {
        var ct = TestContext.Current.CancellationToken;
        _cache.Setup(c => c.GetAsync(UserId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("redis down"));
        MongoCurrentReturns(Snapshot());
        MongoHistoryReturns(History(1, Snapshot()));

        var result = await _service.GetUserHistoryAsync(UserId, 1, 20, ct);

        result.ShouldNotBeNull();
        result.Current.UserName.ShouldBe("Danylo");
    }

    [Fact]
    public async Task GetUserHistory_CacheWriteThrows_StillReturnsProfile()
    {
        var ct = TestContext.Current.CancellationToken;
        CacheReturns(null);
        MongoCurrentReturns(Snapshot());
        MongoHistoryReturns(History(1, Snapshot()));
        _cache.Setup(c => c.SetProfileAsync(UserId, It.IsAny<UserProfileSnapshotResult>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("redis down"));

        var result = await _service.GetUserHistoryAsync(UserId, 1, 20, ct);

        result.ShouldNotBeNull();
        result.Current.UserName.ShouldBe("Danylo");
    }

    [Fact]
    public async Task GetUserHistory_ProfileExists_ReturnsPagingDataAndItems()
    {
        var ct = TestContext.Current.CancellationToken;
        CacheReturns(new CachedProfile(Snapshot()));
        MongoHistoryReturns(History(25, Snapshot(3), Snapshot(2)));

        var result = await _service.GetUserHistoryAsync(UserId, 2, 10, ct);

        result.ShouldNotBeNull();
        result.UserId.ShouldBe(UserId);
        result.Page.ShouldBe(2);
        result.PageSize.ShouldBe(10);
        result.TotalCount.ShouldBe(25);
        result.Items.Count.ShouldBe(2);
        _repository.Verify(r => r.GetUserProfileHistoryAsync(UserId, 2, 10, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetUserHistory_PageBeyondRange_ReturnsEmptyItemsButNotNull()
    {
        var ct = TestContext.Current.CancellationToken;
        CacheReturns(new CachedProfile(Snapshot()));
        MongoHistoryReturns(History(25));

        var result = await _service.GetUserHistoryAsync(UserId, 10, 10, ct);

        result.ShouldNotBeNull();
        result.Items.ShouldBeEmpty();
        result.TotalCount.ShouldBe(25);
    }
}