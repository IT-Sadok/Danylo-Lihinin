using AuditService.Application.Mapping;
using AuditService.Application.Models;
using Shouldly;

namespace AuditService.Tests.Application.Mapping;

public class UserProfileHistoryMapperTests
{
    private static UserProfileSnapshotResult Snapshot(int version, string name, string email) => new()
    {
        UserId = 2,
        Version = version,
        OccurredAt = new DateTimeOffset(2026, 11, 10, 9, 0, 0, TimeSpan.Zero),
        Name = name,
        Email = email
    };

    [Fact]
    public void ToCurrentProfile_MapsNameToUserNameAndEmailToEmail()
    {
        var result = UserProfileHistoryMapper.ToCurrentProfile(Snapshot(1, "Danylo", "danylo@gmail.com"));

        result.UserName.ShouldBe("Danylo");
        result.Email.ShouldBe("danylo@gmail.com");
    }

    [Fact]
    public void ToResponse_CopiesUserIdPagingAndTotalCount()
    {
        var history = new PagedResult<UserProfileSnapshotResult>
        {
            Items = [Snapshot(3, "C", "c@x.com"), Snapshot(2, "B", "b@x.com")],
            TotalCount = 25
        };

        var result = UserProfileHistoryMapper.ToResponse(2, Snapshot(3, "C", "c@x.com"), history, page: 2, pageSize: 10);

        result.UserId.ShouldBe(2);
        result.Page.ShouldBe(2);
        result.PageSize.ShouldBe(10);
        result.TotalCount.ShouldBe(25);
        result.Items.Count.ShouldBe(2);
        result.Items.Select(i => i.Version).ShouldBe([3, 2]); // порядок сохранён
    }

    [Fact]
    public void ToResponse_CurrentComesFromCurrentSnapshotNotFromHistory()
    {
        var history = new PagedResult<UserProfileSnapshotResult>
        {
            Items = [Snapshot(1, "Old", "old@x.com")],
            TotalCount = 1
        };

        var result = UserProfileHistoryMapper.ToResponse(2, Snapshot(5, "New", "new@x.com"), history, 1, 20);

        result.Current.UserName.ShouldBe("New");
        result.Current.Email.ShouldBe("new@x.com");
    }

    [Fact]
    public void ToResponse_EmptyHistoryPage_ReturnsEmptyItemsAndKeepsTotalCount()
    {
        var history = new PagedResult<UserProfileSnapshotResult> { Items = [], TotalCount = 25 };

        var result = UserProfileHistoryMapper.ToResponse(2, Snapshot(3, "C", "c@x.com"), history, 10, 10);

        result.Items.ShouldBeEmpty();
        result.TotalCount.ShouldBe(25);
    }
}