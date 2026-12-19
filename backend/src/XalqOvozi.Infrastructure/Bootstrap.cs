using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using XalqOvozi.Application;
using XalqOvozi.Domain;

namespace XalqOvozi.Infrastructure;

public static class Bootstrap
{
    public static async Task Migrate(AppDb db, RoleManager<IdentityRole<Guid>> roles, CancellationToken ct)
    {
        await db.Database.MigrateAsync(ct);
        foreach (var role in Enum.GetNames<StaffRole>())
            if (!await roles.RoleExistsAsync(role))
                Accounts.Verify(await roles.CreateAsync(new IdentityRole<Guid>(role) { Id = Guid.CreateVersion7() }));
    }

    public static async Task SeedDemo(AppDb db, UserManager<StaffUser> users, PortalSettings settings,
        string? password, CancellationToken ct)
    {
        if (!settings.DemoEnabled)
            throw new InvalidOperationException("Enable Portal__DemoEnabled to seed fictional demo data.");
        Accounts.ValidatePassword(password);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var supervisor = settings.SupervisingOrganizationId;
        var water = new Guid("86bcad41-3c16-4bae-939d-190a02818c57");
        var electric = new Guid("86bcad41-3c16-4bae-939d-190a02818c58");
        (Guid Id, string Name)[] organizations =
        [
            (supervisor, "Demo Hokimlik"),
            (water, "Suv ta’minoti"),
            (electric, "Elektr ta’minoti"),
            (new("86bcad41-3c16-4bae-939d-190a02818c59"), "Gaz ta’minoti"),
            (new("86bcad41-3c16-4bae-939d-190a02818c60"), "Obodonlashtirish"),
            (new("86bcad41-3c16-4bae-939d-190a02818c61"), "Yo‘llar")
        ];
        foreach (var (id, name) in organizations)
            if (!await db.Organizations.AnyAsync(x => x.Id == id, ct))
                db.Organizations.Add(new Organization
                {
                    Id = id,
                    Name = name,
                    Type = id == supervisor ? OrganizationType.Hokimlik : OrganizationType.Organization,
                    ParentId = id == supervisor ? null : supervisor,
                    CreatedAt = DateTimeOffset.UtcNow,
                    IsPublic = true
                });
        await db.SaveChangesAsync(ct);
        (string Login, string Name, StaffRole Role, Guid? Organization)[] accounts =
        [
            ("superadmin.demo", "Demo administrator", StaffRole.SuperAdmin, null),
            ("hokim.admin", "Dilshod Karimov", StaffRole.HokimlikAdmin, supervisor),
            ("hokim.operator", "Nodira Anvarova", StaffRole.HokimlikOperator, supervisor),
            ("water.admin", "Aziz Ergashev", StaffRole.OrganizationAdmin, water),
            ("water.employee", "Aziza Ismoilova", StaffRole.OrganizationEmployee, water),
            ("water.employee2", "Otabek Umarov", StaffRole.OrganizationEmployee, water),
            ("electric.admin", "Malika Sobirova", StaffRole.OrganizationAdmin, electric)
        ];
        foreach (var (login, name, role, org) in accounts)
        {
            if (await users.FindByNameAsync(login) is not null)
                continue;
            var user = new StaffUser { Id = Guid.CreateVersion7(), UserName = login, FullName = name, OrganizationId = org };
            Accounts.Verify(await users.CreateAsync(user, password!));
            Accounts.Verify(await users.AddToRoleAsync(user, role.ToString()));
        }
        await transaction.CommitAsync(ct);
    }
}
