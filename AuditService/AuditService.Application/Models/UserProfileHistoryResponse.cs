namespace AuditService.Application.Models;

public record UserProfileHistoryResponse
{
    public int UserId { get; init; }
    public required CurrentProfile Current { get; init; }
    public required List<UserProfileSnapshotResult> Items  { get; init; }
    public int Page { get; init; }
    public int PageSize { get; init; }
    public long TotalCount { get; init; }
}