using AuditService.Application.Models;

namespace AuditService.Application.Mapping;

public static class UserProfileHistoryMapper
{
    public static CurrentProfile ToCurrentProfile(UserProfileSnapshotResult snapshot) => new(snapshot.Name,snapshot.Email);
    
    public static UserProfileHistoryResponse ToResponse(
        int userId,
        UserProfileSnapshotResult current,
        PagedResult<UserProfileSnapshotResult> history,
        int page,
        int pageSize) => new()
    {
        UserId = userId,
        Current = ToCurrentProfile(current),
        Items = history.Items,
        Page = page,
        PageSize = pageSize,
        TotalCount = history.TotalCount
    };
}