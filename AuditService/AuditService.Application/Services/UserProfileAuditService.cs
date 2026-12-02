using AuditService.Application.Interfaces.Cache;
using AuditService.Application.Interfaces.Repositories;
using AuditService.Application.Interfaces.Services;
using AuditService.Application.Mapping;
using AuditService.Application.Models;
using Microsoft.Extensions.Logging;

namespace AuditService.Application.Services;

public class UserProfileAuditService : IUserProfileAuditService
{
    private readonly IUserProfileHistoryRepository _repository;
    private IUserProfileCache _cache;
    private ILogger<UserProfileAuditService> _logger;
    
    public UserProfileAuditService(IUserProfileHistoryRepository repository, IUserProfileCache cache, ILogger<UserProfileAuditService> logger)
    {
        _repository = repository;
        _cache = cache;
        _logger = logger;
    }
    public async Task<UserProfileSnapshotResult?> GetUserProfileSnapshotAsync(int userId, DateTimeOffset date, CancellationToken ct)
    {
        var snapshot = await _repository.GetUserProfileSnapshotAsync(userId, date, ct);
        return snapshot;
    }

    public async Task<UserProfileHistoryResponse?> GetUserHistoryAsync(int userId, int page, int pageSize, CancellationToken ct)
    {
        var currentProfile = await GetCurrentProfileAsync(userId, ct);
        if (currentProfile is null)
            return null;
       var pagedResult = await _repository.GetUserProfileHistoryAsync(userId, page, pageSize, ct);
       var result = UserProfileHistoryMapper.ToResponse(userId, currentProfile,pagedResult, page,pageSize);
       return result;
    }

    private async Task<UserProfileSnapshotResult?> GetCurrentProfileAsync(int userId, CancellationToken ct)
    {
        try
        {
            var profile = await _cache.GetAsync(userId, ct);
            if (profile is not null)
                return profile.Profile; 
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Cache read failed for user {UserId}", userId);
        }

        var snapshot = await _repository.GetUserProfileSnapshotAsync(userId, DateTimeOffset.UtcNow, ct);
        try
        {

            if (snapshot is not null)
            {
                await _cache.SetProfileAsync(userId, snapshot, ct);
            }
            else
            {
                await _cache.SetEmptyAsync(userId, ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Cache write failed for user {UserId}", userId);
        }
        return snapshot;
    }
}