using AuditService.Application.Events;
using AuditService.Infrastructure.Persistence;
using AuditService.Infrastructure.Repositories;
using MongoDB.Driver;
using Shouldly;

namespace AuditService.Tests.Infrastructure.Repositories;

public class MongoUserProfileHistoryRepositoryTests : IAsyncLifetime
{
    private static readonly DateTimeOffset T1 = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset T2 = new(2026, 11, 5, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset T3 = new(2026, 11, 10, 9, 0, 0, TimeSpan.Zero);

    private readonly IMongoClient _client;
    private readonly string _databaseName;
    private readonly IMongoDatabase _db;
    private readonly MongoUserProfileHistoryRepository _repository;

    public MongoUserProfileHistoryRepositoryTests()
    {
        _client  = new MongoClient("mongodb://localhost:27017");
        _databaseName = $"AuditServiceTests_{Guid.NewGuid():N}";
        _db   = _client.GetDatabase(_databaseName);
        _repository = new MongoUserProfileHistoryRepository(_db);
    }

    public async ValueTask InitializeAsync()
    {
        await new MongoIndexInitializer(_db).StartAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await _client.DropDatabaseAsync(_databaseName);
    }
    private static UserProfileUpdated Event(int userId, int version, DateTimeOffset at, string name) => new()
    {
        EventId = Guid.NewGuid(),
        SchemaVersion = 1,
        UserId = userId,
        Version = version,
        OccurredAt = at,
        Snapshot = new ProfileSnapshot { Name = name, Email = $"{name.ToLower()}@gmail.com" }
    };
    private async Task SeedAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        await _repository.TryAddUserProfileAsync(Event(2, 1, T1, "Danylo"), ct);
        await _repository.TryAddUserProfileAsync(Event(2, 2, T2, "Dima"), ct);
        await _repository.TryAddUserProfileAsync(Event(2, 3, T3, "Oleg"), ct);
    }
    
    [Fact]
    public async Task GetSnapshot_DateBeforeFirstRecord_ReturnsNull()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedAsync();

        var result = await _repository.GetUserProfileSnapshotAsync(2, T1.AddSeconds(-1), ct);

        result.ShouldBeNull();
    }
    [Theory]
    [InlineData("2026-11-01T12:00:00Z", 1)]   
    [InlineData("2026-11-03T00:00:00Z", 1)]   
    [InlineData("2026-11-07T00:00:00Z", 2)]   
    [InlineData("2026-12-01T00:00:00Z", 3)]   
    public async Task GetSnapshot_DateWithRecords_ReturnsLatestNotAfterDate(string at, int expectedVersion)
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedAsync();

        var result = await _repository.GetUserProfileSnapshotAsync(2, DateTimeOffset.Parse(at), ct);

        result.ShouldNotBeNull();
        result.Version.ShouldBe(expectedVersion);
    }
    [Fact]
    public async Task GetSnapshot_OtherUser_ReturnsNull()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedAsync();

        var result = await _repository.GetUserProfileSnapshotAsync(99, T3, ct);

        result.ShouldBeNull();
    }
    [Fact]
    public async Task TryAdd_SameEventTwice_SecondCallReturnsFalse()
    {
        var ct = TestContext.Current.CancellationToken;
        var evt = Event(2, 1, T1, "Danylo");

        var first = await _repository.TryAddUserProfileAsync(evt, ct);
        var second = await _repository.TryAddUserProfileAsync(evt, ct);

        first.ShouldBeTrue();
        second.ShouldBeFalse();
    }
    [Fact]
    public async Task GetUserProfileHistory_FirstPage_ReturnsNewestFirst()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedAsync();

        var page = await _repository.GetUserProfileHistoryAsync(2, page: 1, pageSize: 2, ct);

        page.Items.Select(i => i.Version).ShouldBe([3, 2]);
    }
    [Fact]
    public async Task GetUserProfileHistory_LastPartialPage_ReturnsRemainingItems()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedAsync();

        var page = await _repository.GetUserProfileHistoryAsync(2, page: 2, pageSize: 2, ct);

        page.Items.Select(i => i.Version).ShouldBe([1]);
    }
    [Fact]
    public async Task GetUserProfileHistory_PageBeyondRange_ReturnsEmptyItemsButFullTotalCount()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedAsync();

        var page = await _repository.GetUserProfileHistoryAsync(2, page: 10, pageSize: 2, ct);

        page.Items.ShouldBeEmpty();
        page.TotalCount.ShouldBe(3);
    }
    [Fact]
    public async Task GetUserProfileHistory_TotalCountDoesNotDependOnPageSize()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedAsync();

        var small = await _repository.GetUserProfileHistoryAsync(2, 1, 1, ct);
        var large = await _repository.GetUserProfileHistoryAsync(2, 1, 100, ct);

        small.TotalCount.ShouldBe(3);
        large.TotalCount.ShouldBe(3);
        small.Items.Count.ShouldBe(1);
        large.Items.Count.ShouldBe(3);
    }
    [Fact]
    public async Task GetUserProfileHistory_UserWithoutRecords_ReturnsEmptyAndZero()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedAsync();

        var page = await _repository.GetUserProfileHistoryAsync(999, 1, 20, ct);

        page.Items.ShouldBeEmpty();
        page.TotalCount.ShouldBe(0);
    }
    [Fact]
    public async Task GetUserProfileHistory_DoesNotReturnOtherUsersRecords()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedAsync();
        await AddForUserAsync(99, version: 1);

        var page = await _repository.GetUserProfileHistoryAsync(2, 1, 100, ct);

        page.TotalCount.ShouldBe(3);
        page.Items.ShouldAllBe(i => i.UserId == 2);
    }
    [Fact]
    public async Task GetUserProfileHistory_EqualOccurredAt_OrdersByVersionDescending()
    {
        var ct = TestContext.Current.CancellationToken;
        var at = new DateTime(2026, 11, 10, 9, 0, 0, DateTimeKind.Utc);
        await AddForUserAsync(7, version: 1, occurredAt: at);
        await AddForUserAsync(7, version: 2, occurredAt: at);

        var page = await _repository.GetUserProfileHistoryAsync(7, 1, 10, ct);

        page.Items.Select(i => i.Version).ShouldBe([2, 1]);
    }
    private async Task AddForUserAsync(int userId, int version, DateTime? occurredAt = null)
    {
        var ct = TestContext.Current.CancellationToken;
        var at = occurredAt ?? T1;

        await _repository.TryAddUserProfileAsync(Event(userId, version, at, $"User{userId}"), ct);
    }
}