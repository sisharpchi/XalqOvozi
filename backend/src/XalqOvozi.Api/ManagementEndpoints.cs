using XalqOvozi.Application;
using XalqOvozi.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace XalqOvozi.Api;

public static class ManagementEndpoints
{
    /// <summary>A replacement password supplied by an authorized administrator.</summary>
    public sealed record PasswordRequest(string? Password);

    public static void MapManagement(this RouteGroupBuilder api)
    {
        var orgs = api.MapGroup("/organizations").RequireAuthorization();
        orgs.MapGet("", async (StaffSession session, Accounts accounts, CancellationToken ct) =>
            TypedResults.Ok(await accounts.ListOrganizations(await session.Require(ct), ct)));
        orgs.MapGet("/{id:guid}", async (Guid id, StaffSession session, Accounts accounts, CancellationToken ct) =>
            (await accounts.ListOrganizations(await session.Require(ct), ct)).FirstOrDefault(x => x.Id == id) is { } item
                ? Results.Ok(item) : Results.NotFound());
        orgs.MapPost("", async (OrganizationRequest request, StaffSession session, Accounts accounts, CancellationToken ct) =>
        {
            var created = await accounts.SaveOrganization(await session.Require(ct), null, request, ct);
            return TypedResults.Created($"/api/v1/organizations/{created.Id}", created);
        });
        orgs.MapPatch("/{id:guid}", async (Guid id, OrganizationRequest request, StaffSession session, Accounts accounts,
            AppDb db, AppealConnections connections, CancellationToken ct) =>
        {
            var saved = await accounts.SaveOrganization(await session.Require(ct), id, request, ct);
            if (!saved.IsActive)
            {
                var users = await db.Users.Where(u => u.OrganizationId == id ||
                    db.Organizations.Any(x => x.Id == u.OrganizationId && x.ParentId == id))
                    .Select(x => x.Id).ToListAsync(CancellationToken.None);
                foreach (var user in users)
                    await connections.Revoke(user);
            }
            return TypedResults.Ok(saved);
        });

        var usersGroup = api.MapGroup("/users").RequireAuthorization();
        usersGroup.MapGet("", async (StaffSession session, Accounts accounts, CancellationToken ct) =>
            TypedResults.Ok(await accounts.ListAccounts(await session.Require(ct), ct)));
        usersGroup.MapGet("/{id:guid}", async (Guid id, StaffSession session, Accounts accounts, CancellationToken ct) =>
            (await accounts.ListAccounts(await session.Require(ct), ct)).FirstOrDefault(x => x.Id == id) is { } item
                ? Results.Ok(item) : Results.NotFound());
        usersGroup.MapPost("", async (AccountRequest request, StaffSession session, Accounts accounts, CancellationToken ct) =>
        {
            var created = await accounts.SaveAccount(await session.Require(ct), null, request, ct);
            return TypedResults.Created($"/api/v1/users/{created.Id}", created);
        });
        usersGroup.MapPatch("/{id:guid}", async (Guid id, AccountRequest request, StaffSession session, Accounts accounts,
            AppealConnections connections, CancellationToken ct) =>
        {
            var saved = await accounts.SaveAccount(await session.Require(ct), id, request, ct);
            await connections.Revoke(id);
            return TypedResults.Ok(saved);
        });
        usersGroup.MapPost("/{id:guid}/reset-password", async (Guid id, PasswordRequest request, StaffSession session,
            Accounts accounts, AppealConnections connections, CancellationToken ct) =>
        {
            await accounts.ResetPassword(await session.Require(ct), id, request.Password, ct);
            await connections.Revoke(id);
            return TypedResults.NoContent();
        });
    }
}
