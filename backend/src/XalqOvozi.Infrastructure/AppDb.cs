using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using XalqOvozi.Domain;

namespace XalqOvozi.Infrastructure;

public sealed class StaffUser : IdentityUser<Guid>
{
    public string FullName { get; set; } = "";
    public Guid? OrganizationId { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class SecurityAudit
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid? ActorUserId { get; set; }
    public Guid? TargetId { get; set; }
    public string Action { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class AppDb(DbContextOptions<AppDb> options) : IdentityDbContext<StaffUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<Appeal> Appeals => Set<Appeal>();
    public DbSet<AppealFile> Files => Set<AppealFile>();
    public DbSet<AppealHistory> History => Set<AppealHistory>();
    public DbSet<AppealReply> Replies => Set<AppealReply>();
    public DbSet<SecurityAudit> SecurityAudits => Set<SecurityAudit>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);
        model.HasSequence<long>("appeal_reference");
        model.Entity<Organization>(b =>
        {
            b.Property(x => x.Name).HasMaxLength(160);
            b.HasOne<Organization>().WithMany().HasForeignKey(x => x.ParentId);
        });
        model.Entity<StaffUser>(b =>
        {
            b.Property(x => x.FullName).HasMaxLength(120);
            b.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
        });
        model.Entity<Appeal>(b =>
        {
            b.Property(x => x.ReferenceNumber).HasMaxLength(32);
            b.Property(x => x.TrackingCodeHash).HasMaxLength(64);
            b.Property(x => x.SubmissionKeyHash).HasMaxLength(64);
            b.Property(x => x.FullName).HasMaxLength(120);
            b.Property(x => x.PhoneNormalized).HasMaxLength(13);
            b.Property(x => x.ConsentVersion).HasMaxLength(24);
            b.Property(x => x.RequestedOrganizationName).HasMaxLength(160);
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => x.ReferenceNumber).IsUnique();
            b.HasIndex(x => x.SubmissionKeyHash).IsUnique();
            b.HasIndex(x => new { x.SupervisingOrganizationId, x.CreatedAt });
            b.HasIndex(x => new { x.CurrentOrganizationId, x.Status, x.CreatedAt });
            b.HasIndex(x => new { x.AssignedUserId, x.Status });
            b.HasIndex(x => x.DeadlineAt);
            b.HasOne<Organization>().WithMany().HasForeignKey(x => x.SupervisingOrganizationId);
            b.HasOne<Organization>().WithMany().HasForeignKey(x => x.RequestedOrganizationId);
            b.HasOne<Organization>().WithMany().HasForeignKey(x => x.CurrentOrganizationId);
            b.HasOne<StaffUser>().WithMany().HasForeignKey(x => x.AssignedUserId);
            b.HasOne(x => x.File).WithOne().HasForeignKey<AppealFile>(x => x.AppealId);
            b.HasMany(x => x.History).WithOne().HasForeignKey(x => x.AppealId);
        });
        model.Entity<AppealFile>(b =>
        {
            b.Property(x => x.StorageKey).HasMaxLength(48);
            b.Property(x => x.OriginalFileName).HasMaxLength(150);
            b.Property(x => x.ContentType).HasMaxLength(48);
            b.Property(x => x.Sha256).HasMaxLength(64);
            b.HasIndex(x => x.StorageKey).IsUnique();
        });
        model.Entity<AppealHistory>(b =>
        {
            b.Property(x => x.Details).HasMaxLength(1000);
            b.HasIndex(x => new { x.AppealId, x.CreatedAt });
            b.HasOne<StaffUser>().WithMany().HasForeignKey(x => x.ActorUserId);
            b.HasOne<StaffUser>().WithMany().HasForeignKey(x => x.AssignedUserId);
            b.HasOne<Organization>().WithMany().HasForeignKey(x => x.FromOrganizationId);
            b.HasOne<Organization>().WithMany().HasForeignKey(x => x.ToOrganizationId);
        });
        model.Entity<AppealReply>(b =>
        {
            b.Property(x => x.Body).HasMaxLength(4000);
            b.HasOne<Appeal>().WithMany().HasForeignKey(x => x.AppealId);
            b.HasOne<StaffUser>().WithMany().HasForeignKey(x => x.AuthorUserId);
            b.HasIndex(x => new { x.AppealId, x.PublishedAt });
        });
        model.Entity<SecurityAudit>(b =>
        {
            b.Property(x => x.Action).HasMaxLength(48);
            b.HasOne<StaffUser>().WithMany().HasForeignKey(x => x.ActorUserId);
            b.HasIndex(x => x.CreatedAt);
        });

        foreach (var key in model.Model.GetEntityTypes().Where(x => x.ClrType.Namespace == typeof(Appeal).Namespace ||
                     x.ClrType == typeof(StaffUser) || x.ClrType == typeof(SecurityAudit)).SelectMany(x => x.GetForeignKeys()))
            key.DeleteBehavior = DeleteBehavior.Restrict;
    }
}
