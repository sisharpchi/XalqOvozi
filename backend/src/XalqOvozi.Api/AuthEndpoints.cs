using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using XalqOvozi.Application;
using XalqOvozi.Infrastructure;

namespace XalqOvozi.Api;

public static class AuthEndpoints
{
    /// <summary>Staff credentials for a same-origin session.</summary>
    public sealed record LoginRequest(string? UserName, string? Password);

    public static void MapAuth(this RouteGroupBuilder api)
    {
        var auth = api.MapGroup("/auth");
        auth.MapGet("/csrf", (HttpContext context, IAntiforgery antiforgery) =>
            TypedResults.Ok(new { token = antiforgery.GetAndStoreTokens(context).RequestToken }));
        auth.MapGet("/me", async (StaffSession session, CancellationToken ct) => TypedResults.Ok(await session.Require(ct)))
            .RequireAuthorization();
        auth.MapPost("/login", Login).RequireRateLimiting("login");
        auth.MapPost("/logout", async (StaffSession session, SignInManager<StaffUser> signin, AppealConnections connections,
            CancellationToken ct) =>
        {
            var staff = await session.Require(ct);
            await signin.SignOutAsync();
            await connections.Revoke(staff.Id);
            return TypedResults.NoContent();
        }).RequireAuthorization();
    }

    private static async Task<IResult> Login(LoginRequest request, UserManager<StaffUser> users,
        SignInManager<StaffUser> signin, Accounts accounts, AppDb db, CancellationToken ct)
    {
        if (request.UserName is not { Length: > 0 and <= 64 } || request.Password is not { Length: > 0 and <= 128 })
            throw new AppProblem(400, "Login va parolni kiriting.");
        var user = await users.FindByNameAsync(request.UserName.Trim());
        var result = user is { IsActive: true }
            ? await signin.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true)
            : SignInResult.Failed;

        var staff = result.Succeeded ? await accounts.GetStaff(user!.Id, ct) : null;
        accounts.Audit(user?.Id, null, staff is null ? "login.failed" : "login.succeeded");
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw new AppProblem(409, "Hisob o‘zgardi. Qayta urinib ko‘ring."); }
        if (staff is null)
            throw new AppProblem(401, "Login yoki parol xato yoki hisob vaqtincha bloklangan.");
        await signin.SignInAsync(user!, isPersistent: false);
        return TypedResults.Ok(staff);
    }
}
