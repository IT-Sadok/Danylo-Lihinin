using System.Text.Json;
using AuditService.Application.Interfaces.Cache;
using AuditService.Application.Models;
using AuditService.Infrastructure.Settings;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AuditService.Infrastructure.Cache;

public class RedisUserProfileCache : IUserProfileCache
{
    private const string EmptyMarker = "__empty__";
    
    private readonly RedisSettings _settings;
    private readonly IDistributedCache _cache;
    private readonly ILogger<RedisUserProfileCache> _logger;
    private static string Key(int userId) => $"user:{userId}";


    public RedisUserProfileCache(IOptions<RedisSettings> settings, IDistributedCache cache, ILogger<RedisUserProfileCache> logger)
    {
        _settings = settings.Value;
        _cache = cache;
        _logger = logger;
    }

    public async Task<CachedProfile?> GetAsync(int userId, CancellationToken ct)
    {
        var cachedProfileData = await _cache.GetStringAsync(Key(userId), ct);
        if (cachedProfileData == null)
            return null;
        if (cachedProfileData == EmptyMarker)
            return new CachedProfile(null);
        try
        {
            return JsonSerializer.Deserialize<CachedProfile>(cachedProfileData);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Cannot parse cached profile for user {UserId}", userId);
            return null;
        }
    }

    public async Task SetProfileAsync(int userId, UserProfileSnapshotResult profile, CancellationToken ct)
    {
        var cachedProfile = new CachedProfile(profile);
        var profileData = JsonSerializer.Serialize(cachedProfile);
        await _cache.SetStringAsync(Key(userId), profileData, new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = _settings.ProfileTtl
        }, ct);
    }

    public async Task SetEmptyAsync(int userId, CancellationToken ct)
    {
        await _cache.SetStringAsync(Key(userId), EmptyMarker, new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = _settings.EmptyTtl
        }, ct);
    }

    public async Task RemoveAsync(int userId, CancellationToken ct)
    { 
        await _cache.RemoveAsync(Key(userId), ct);
    }
}