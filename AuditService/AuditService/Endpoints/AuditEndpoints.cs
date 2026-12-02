using AuditService.Application.Interfaces.Services;
using Microsoft.AspNetCore.SignalR;

namespace AuditService.Endpoints;

public static class AuditEndpoints
{
    public static void MapAuditEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("audit").RequireAuthorization(policy => policy.RequireRole("Admin"));

        group.MapGet("/users/{userId}", async (int userId, DateTimeOffset at, IUserProfileAuditService service, CancellationToken ct) =>
        {
            if(userId <= 0)
                return Results.BadRequest("userId must be greater than zero");
            
            var result = await service.GetUserProfileSnapshotAsync(userId, at,ct);

            return result is null ? Results.NotFound() : Results.Ok(result);
        });
        group.MapGet("/users/{userId}/history", async (int userId,
            IUserProfileAuditService service, CancellationToken ct,int page = 1, int pageSize = 20) =>
        {
            if (userId <= 0)
                return Results.BadRequest("userId must be greater than zero");
            if (pageSize < 1 || pageSize > 100)
                return Results.BadRequest("Page size must be between 1 and 100");
            if (page > 1000 || page < 1)
                return Results.BadRequest("Page must be between 1 and 1000");

            var response = await service.GetUserHistoryAsync(userId, page, pageSize, ct);
            if(response is null)
                return Results.NotFound();
            return Results.Ok(response);
        });
    }
}