using AuditService.Application.Events;
using AuditService.Application.Interfaces.Repositories;
using AuditService.Application.Models;
using AuditService.Infrastructure.Persistence;
using MongoDB.Bson;
using MongoDB.Driver;

namespace AuditService.Infrastructure.Repositories;

public class MongoUserProfileHistoryRepository : IUserProfileHistoryRepository
{
    private readonly IMongoCollection<UserProfileHistory> _collection;

    public MongoUserProfileHistoryRepository(IMongoDatabase database)
    {
        _collection = database.GetCollection<UserProfileHistory>(MongoCollections.UserProfileHistory);
    }

    public async Task<bool> TryAddUserProfileAsync(UserProfileUpdated updateEvent, CancellationToken ct)
    {
        var userHistory = new UserProfileHistory
        {
            Id = updateEvent.EventId,
            OccurredAt = updateEvent.OccurredAt.UtcDateTime,
            UserId = updateEvent.UserId,
            Version = updateEvent.Version,
            Snapshot = new ProfileSnapshotDocument
            {
                Email = updateEvent.Snapshot.Email,
                Name = updateEvent.Snapshot.Name
            }
        };
        try
        { 
            await _collection.InsertOneAsync(userHistory, cancellationToken: ct);
            return true;
        }
        catch(MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
        
    }

    public async Task<UserProfileSnapshotResult?> GetUserProfileSnapshotAsync(int userId,DateTimeOffset at, CancellationToken ct)
    {
        var doc = await _collection.Find(x => x.UserId == userId && x.OccurredAt <= at.UtcDateTime)
            .SortByDescending(x => x.OccurredAt)
            .ThenByDescending(x => x.Version)
            .FirstOrDefaultAsync(ct);

        if (doc is null)
            return null;
        return ToResult(doc);
    }

    public async Task<PagedResult<UserProfileSnapshotResult>> GetUserProfileHistoryAsync(int userId, int page,
        int pageSize, CancellationToken ct)
    {
        var history = await _collection.Find(x => x.UserId == userId)
            .SortByDescending(x => x.OccurredAt)
            .ThenByDescending(x => x.Version)
            .Skip((page - 1) * pageSize)
            .Limit(pageSize)
            .ToListAsync(ct);
        
        var profileList = history.Select(x => ToResult(x)).ToList();
        var totalCount = await _collection.CountDocumentsAsync(x => x.UserId == userId,cancellationToken:ct);

        return new PagedResult<UserProfileSnapshotResult>
        {
            Items = profileList,
            TotalCount = totalCount
        };
    }

    private UserProfileSnapshotResult ToResult(UserProfileHistory userProfile)
    {
        return new UserProfileSnapshotResult
        {
            UserId = userProfile.UserId,
            Version = userProfile.Version,
            OccurredAt = userProfile.OccurredAt,
            Name = userProfile.Snapshot.Name,
            Email = userProfile.Snapshot.Email
        };
    }
}