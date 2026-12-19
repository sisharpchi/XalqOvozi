using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using XalqOvozi.Application;
using XalqOvozi.Domain;

namespace XalqOvozi.Infrastructure;

public sealed record OrganizationRequest(string? Name, OrganizationType? Type, Guid? ParentId, bool? IsActive, bool? IsPublic);
public sealed record AccountRequest(string? UserName, string? FullName, StaffRole? Role, Guid? OrganizationId, string? Password, bool? IsActive);

public sealed class Accounts(AppDb db, UserManager<StaffUser> users, PortalSettings settings)
{
    internal sealed record DirectoryRow
    {
        public Guid Id { get; init; }
        public required string UserName { get; init; }
        public required string FullName { get; init; }
        public required string RoleName { get; init; }
        public Guid? OrganizationId { get; init; }
        public string? OrganizationName { get; init; }
        public bool IsActive { get; init; }
        public AccountItem ToItem() => new(Id, UserName, FullName, Enum.Parse<StaffRole>(RoleName), OrganizationId, OrganizationName, IsActive);
    }

    internal IQueryable<DirectoryRow> Directory() =>
        from user in db.Users.AsNoTracking()
        join link in db.UserRoles on user.Id equals link.UserId
        join role in db.Roles on link.RoleId equals role.Id
        join org in db.Organizations on user.OrganizationId equals org.Id into organizations
        from org in organizations.DefaultIfEmpty()
        select new DirectoryRow
        {
            Id = user.Id,
            UserName = user.UserName!,
            FullName = user.FullName,
            RoleName = role.Name!,
            OrganizationId = user.OrganizationId,
            OrganizationName = org == null ? null : org.Name,
            IsActive = user.IsActive
        };

    public async Task<StaffIdentity?> GetStaff(Guid userId, CancellationToken ct)
    {
        var account = await Directory().Where(x => x.Id == userId && x.IsActive).SingleOrDefaultAsync(ct);
        if (account is null || account.OrganizationId is Guid orgId &&
            !await db.Organizations.AnyAsync(x => x.Id == orgId && x.IsActive &&
                (x.ParentId == null || db.Organizations.Any(parent => parent.Id == x.ParentId && parent.IsActive)), ct))
            return null;
        return new StaffIdentity(account.Id, account.UserName, account.FullName, Enum.Parse<StaffRole>(account.RoleName),
            account.OrganizationId, account.OrganizationName);
    }

    public IQueryable<Organization> PublicRecipients(Guid supervisor) =>
        db.Organizations.AsNoTracking().Where(o => o.IsActive && (o.Id == supervisor || o.ParentId == supervisor) &&
            db.Organizations.Any(h => h.Id == supervisor && h.IsActive && h.Type == OrganizationType.Hokimlik));

    public async Task<OrganizationItem[]> ListOrganizations(StaffIdentity actor, CancellationToken ct)
    {
        var query = db.Organizations.AsNoTracking();
        if (actor.IsSupervisor)
            query = query.Where(x => x.Id == actor.OrganizationId || x.ParentId == actor.OrganizationId);
        else if (!actor.IsGlobal)
            query = query.Where(x => x.Id == actor.OrganizationId);
        return await ProjectOrganizations(query).ToArrayAsync(ct);
    }

    public static IQueryable<OrganizationItem> ProjectOrganizations(IQueryable<Organization> query) =>
        query.OrderBy(x => x.Type).ThenBy(x => x.Name)
            .Select(x => new OrganizationItem(x.Id, x.Name, x.Type, x.ParentId, x.IsActive, x.IsPublic));

    public async Task<OrganizationItem> SaveOrganization(StaffIdentity actor, Guid? id, OrganizationRequest request, CancellationToken ct)
    {
        if (!actor.CanManageOrganizations)
            throw Denied();
        var org = id.HasValue
            ? await db.Organizations.FindAsync([id.Value], ct) ?? throw Missing()
            : new Organization { CreatedAt = DateTimeOffset.UtcNow };
        var name = request.Name?.Trim() ?? org.Name;
        var type = request.Type ?? org.Type;
        var parent = id.HasValue ? org.ParentId : request.ParentId;
        if (name.Length is < 2 or > 160 || !Enum.IsDefined(type))
            throw new AppProblem(400, "Tashkilot nomi yoki turi yaroqsiz.");
        if (id.HasValue && (request.Type.HasValue && request.Type != org.Type ||
            request.ParentId.HasValue && request.ParentId != org.ParentId))
            throw new AppProblem(400, "Tashkilot turi yoki bo‘ysunuvi yaratilgandan keyin o‘zgarmaydi.");
        if (type == OrganizationType.Hokimlik && parent.HasValue ||
            !id.HasValue && type == OrganizationType.Organization && !await db.Organizations.AnyAsync(
                x => x.Id == parent && x.Type == OrganizationType.Hokimlik && x.IsActive, ct))
            throw new AppProblem(400, "Faol nazorat qiluvchi hokimlikni tanlang.");
        if (org.Id == settings.SupervisingOrganizationId && request.IsActive == false)
            throw new AppProblem(400, "Qabul portali ishlashi uchun asosiy hokimlik faol bo‘lishi kerak.");

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (id.HasValue && org.IsActive && request.IsActive == false)
        {
            var stamp = Guid.NewGuid().ToString("N");
            await db.Users.Where(u => u.OrganizationId == id ||
                db.Organizations.Any(x => x.Id == u.OrganizationId && x.ParentId == id))
                .ExecuteUpdateAsync(rows => rows.SetProperty(x => x.SecurityStamp, stamp)
                    .SetProperty(x => x.ConcurrencyStamp, stamp), ct);
        }
        org.Name = name;
        org.Type = type;
        org.ParentId = parent;
        org.IsActive = request.IsActive ?? org.IsActive;
        org.IsPublic = request.IsPublic ?? org.IsPublic;
        if (!id.HasValue)
            db.Organizations.Add(org);
        Audit(actor.Id, org.Id, id.HasValue ? "organization.updated" : "organization.created");
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(CancellationToken.None);
        return new OrganizationItem(org.Id, org.Name, org.Type, org.ParentId, org.IsActive, org.IsPublic);
    }

    public async Task<AccountItem[]> ListAccounts(StaffIdentity actor, CancellationToken ct)
    {
        if (!actor.CanManageUsers)
            throw Denied();
        var query = Directory();
        if (!actor.IsGlobal)
        {
            var orgs = db.Organizations.Where(x => x.ParentId == actor.OrganizationId).Select(x => x.Id);
            query = actor.IsSupervisor
                ? query.Where(x => x.OrganizationId == actor.OrganizationId ||
                    x.OrganizationId.HasValue && orgs.Contains(x.OrganizationId.Value))
                : query.Where(x => x.OrganizationId == actor.OrganizationId);
        }
        var rows = await query.OrderBy(x => x.FullName).ToArrayAsync(ct);
        return rows.Select(x => x.ToItem()).ToArray();
    }

    public async Task<AccountItem> SaveAccount(StaffIdentity actor, Guid? id, AccountRequest request, CancellationToken ct)
    {
        if (!actor.CanManageUsers || id == actor.Id)
            throw Denied();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var user = id.HasValue ? await Find(id.Value) : new StaffUser { Id = Guid.CreateVersion7() };
        var currentRole = id.HasValue ? await CheckTarget(actor, user, ct) : (StaffRole?)null;
        var role = request.Role ?? currentRole ?? throw new AppProblem(400, "Xodim rolini tanlang.");
        var orgId = role == StaffRole.SuperAdmin ? request.OrganizationId : request.OrganizationId ?? user.OrganizationId;
        var org = orgId is Guid key ? await db.Organizations.FindAsync([key], ct) : null;
        if (!Enum.IsDefined(role) || !actor.CanManageAccount(orgId, org?.ParentId, role))
            throw Denied();
        if (role == StaffRole.SuperAdmin ? orgId.HasValue : org is null || !org.IsActive && request.IsActive != false ||
            (org.Type == OrganizationType.Hokimlik ? !StaffIdentity.HokimlikRoles.Contains(role) :
                !StaffIdentity.OrganizationRoles.Contains(role)))
            throw new AppProblem(400, "Rol uchun mos faol tashkilotni tanlang.");
        if (id.HasValue && orgId != user.OrganizationId &&
            await db.Appeals.AnyAsync(x => x.AssignedUserId == user.Id && x.Status != AppealStatus.Closed, ct))
            throw new AppProblem(409, "Tashkilotni almashtirishdan oldin ochiq murojaatlar uchun boshqa mas’ulni belgilang.");

        user.FullName = Input.Name(request.FullName ?? user.FullName) ??
            throw new AppProblem(400, "Ism va familiya yaroqsiz.", "fullName");
        var userName = request.UserName?.Trim() ?? user.UserName;
        if (userName is not { Length: >= 3 and <= 48 } ||
            !userName.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-'))
            throw new AppProblem(400, "Login 3–48 ta lotin harfi, raqam, nuqta, chiziq yoki pastki chiziqdan iborat bo‘lsin.", "userName");
        user.UserName = userName;
        user.OrganizationId = orgId;
        user.IsActive = request.IsActive ?? user.IsActive;
        if (id.HasValue)
        {
            Verify(await users.UpdateSecurityStampAsync(user));
            if (currentRole != role)
            {
                Verify(await users.RemoveFromRoleAsync(user, currentRole!.Value.ToString()));
                Verify(await users.AddToRoleAsync(user, role.ToString()));
            }
        }
        else
        {
            ValidatePassword(request.Password);
            Verify(await users.CreateAsync(user, request.Password!));
            Verify(await users.AddToRoleAsync(user, role.ToString()));
        }
        Audit(actor.Id, user.Id, id.HasValue ? "account.updated" : "account.created");
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(CancellationToken.None);
        return new AccountItem(user.Id, user.UserName, user.FullName, role, orgId, org?.Name, user.IsActive);
    }

    public async Task ResetPassword(StaffIdentity actor, Guid id, string? password, CancellationToken ct)
    {
        if (!actor.CanManageUsers || actor.Id == id)
            throw Denied();
        ValidatePassword(password);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var user = await Find(id);
        await CheckTarget(actor, user, ct);
        Verify(await users.ResetPasswordAsync(user, await users.GeneratePasswordResetTokenAsync(user), password!));
        Verify(await users.SetLockoutEndDateAsync(user, null));
        Verify(await users.ResetAccessFailedCountAsync(user));
        Audit(actor.Id, id, "account.password-reset");
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(CancellationToken.None);
    }

    public void Audit(Guid? actor, Guid? target, string action) =>
        db.SecurityAudits.Add(new SecurityAudit { ActorUserId = actor, TargetId = target, Action = action });

    private async Task<StaffUser> Find(Guid id) => await users.FindByIdAsync(id.ToString()) ?? throw Missing();

    private async Task<StaffRole> CheckTarget(StaffIdentity actor, StaffUser target, CancellationToken ct)
    {
        var role = Enum.Parse<StaffRole>((await users.GetRolesAsync(target)).Single());
        var org = target.OrganizationId is Guid id ? await db.Organizations.FindAsync([id], ct) : null;
        if (!actor.CanManageAccount(target.OrganizationId, org?.ParentId, role))
            throw Denied();
        return role;
    }

    public static void ValidatePassword(string? password)
    {
        if (password is not { Length: >= 12 and <= 128 } ||
            !password.Any(char.IsLower) || !password.Any(char.IsUpper) || !password.Any(char.IsDigit) ||
            !password.Any(c => !char.IsLetterOrDigit(c) && !char.IsWhiteSpace(c)))
            throw new AppProblem(400, "Parol 12–128 ta belgi, katta va kichik harf, raqam va maxsus belgi bilan bo‘lsin.", "password");
    }

    public static void Verify(IdentityResult result)
    {
        if (result.Succeeded)
            return;
        if (result.Errors.Any(x => x.Code is "DuplicateUserName" or "ConcurrencyFailure"))
            throw new AppProblem(409, "Login band yoki yozuv o‘zgargan. Qayta urinib ko‘ring.");
        throw new AppProblem(400, "Hisobni saqlab bo‘lmadi. Kiritilgan ma’lumotlarni tekshiring.");
    }
    private static AppProblem Denied() => new(403, "Bu amal uchun ruxsat yo‘q.");
    private static AppProblem Missing() => new(404, "Yozuv topilmadi.");
}
