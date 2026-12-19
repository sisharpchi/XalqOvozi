using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using XalqOvozi.Application;
using XalqOvozi.Infrastructure;

namespace XalqOvozi.Api;

public sealed class StaffSession(Accounts accounts, UserManager<StaffUser> users, IHttpContextAccessor accessor)
{
    private StaffIdentity? staff;

    public async Task<bool> Validate(ClaimsPrincipal? principal, CancellationToken ct)
    {
        if (principal is null || !Guid.TryParse(users.GetUserId(principal), out var id))
            return false;
        var user = await users.FindByIdAsync(id.ToString());
        if (user is null || !user.IsActive || principal.FindFirstValue("AspNet.Identity.SecurityStamp") != user.SecurityStamp)
            return false;
        staff = await accounts.GetStaff(id, ct);
        return staff is not null;
    }

    public async Task<StaffIdentity> Require(CancellationToken ct)
    {
        if (staff is null && !await Validate(accessor.HttpContext?.User, ct))
            throw new AppProblem(401, "Tizimga qayta kiring.");
        return staff!;
    }
}
