using Microsoft.EntityFrameworkCore;
using Npgsql;
using XalqOvozi.Application;
using XalqOvozi.Domain;

namespace XalqOvozi.Infrastructure;

public sealed record Submission(string Name, string Phone, Guid? Recipient, MediaType MediaType,
    string ConsentVersion, string KeyHash, string TrackingHash);

public sealed class AppealIntake(AppDb db, Accounts accounts, PortalSettings settings, PrivateMedia media)
{
    public async Task<(Receipt Receipt, AppealChange? Change)> Submit(Submission draft, StagedMedia file, CancellationToken ct)
    {
        var existing = await Find(draft.KeyHash, ct);
        if (existing is not null)
            return (Retry(existing, draft, file), null);

        var contentType = await media.Validate(file, draft.MediaType, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var supervisor = settings.SupervisingOrganizationId;
        if (!await db.Organizations.AnyAsync(x => x.Id == supervisor && x.IsActive && x.Type == OrganizationType.Hokimlik, ct))
            throw new AppProblem(503, "Qabul xizmati sozlanmoqda. Keyinroq urinib ko‘ring.");
        Organization? recipient = null;
        if (draft.Recipient is Guid recipientId)
        {
            recipient = await accounts.PublicRecipients(supervisor)
                .SingleOrDefaultAsync(x => x.Id == recipientId && x.IsPublic, ct)
                ?? throw new AppProblem(400, "Qabul qiluvchi tashkilot faol emas. Boshqasini tanlang.", "organizationId");
        }

        var number = await db.Database.SqlQuery<long>($"SELECT nextval('appeal_reference') AS \"Value\"").SingleAsync(ct);
        var now = DateTimeOffset.UtcNow;
        now = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
        var appeal = new Appeal
        {
            ReferenceNumber = FormattableString.Invariant($"MR-{now.ToOffset(TimeSpan.FromHours(5)):yyyy}-{number:000000}"),
            TrackingCodeHash = draft.TrackingHash,
            SubmissionKeyHash = draft.KeyHash,
            FullName = draft.Name,
            PhoneNormalized = draft.Phone,
            SupervisingOrganizationId = supervisor,
            RequestedOrganizationId = recipient?.Id,
            RequestedOrganizationName = recipient?.Name,
            CurrentOrganizationId = recipient?.Id,
            MediaType = draft.MediaType,
            Status = recipient is null ? AppealStatus.PendingRouting : AppealStatus.New,
            CreatedAt = now,
            FirstRoutedAt = recipient is null ? null : now,
            LastRoutedAt = recipient is null ? null : now,
            DeadlineAt = now.AddDays(settings.DeadlineDays),
            ConsentVersion = draft.ConsentVersion,
            ConsentAt = now,
            File = new AppealFile
            {
                StorageKey = file.Key,
                OriginalFileName = file.Name,
                ContentType = contentType,
                SizeBytes = file.Size,
                Sha256 = file.Hash,
                CreatedAt = now
            }
        };
        appeal.History.Add(new AppealHistory { Action = AppealAction.Created, ToStatus = appeal.Status, CreatedAt = now });
        if (recipient is not null)
            appeal.History.Add(new AppealHistory
            {
                Action = AppealAction.Routed,
                FromStatus = AppealStatus.New,
                ToStatus = AppealStatus.New,
                ToOrganizationId = recipient.Id,
                CreatedAt = now
            });

        media.Finalize(file);
        try
        {
            db.Appeals.Add(appeal);
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_Appeals_SubmissionKeyHash" })
        {
            await transaction.RollbackAsync(CancellationToken.None);
            media.DiscardFinal(file);
            db.ChangeTracker.Clear();
            var winner = await Find(draft.KeyHash, ct);
            return (Retry(winner!, draft, file), null);
        }
        catch
        {
            media.DiscardFinal(file);
            throw;
        }

        // Commit can have an unknown outcome if the connection drops. The orphan sweep
        // verifies references before deleting any finalized file left by that failure.
        await transaction.CommitAsync(CancellationToken.None);
        return (OriginalReceipt(appeal), new AppealChange(appeal.Id, null, appeal.Version, supervisor,
            recipient?.Id, null, null, null));
    }

    public async Task<TrackingResult> Track(string? reference, string? trackingCode, CancellationToken ct)
    {
        var hash = Input.SecretHash(trackingCode);
        if (hash is null || reference is not { Length: >= 14 and <= 32 })
            throw new AppProblem(400, "Murojaat raqami va maxfiy kodni tekshiring.");
        reference = reference.Trim().ToUpperInvariant();
        var appeal = await db.Appeals.AsNoTracking().Where(x => x.ReferenceNumber == reference)
            .Select(x => new
            {
                x.Id,
                x.ReferenceNumber,
                x.TrackingCodeHash,
                x.Status,
                x.CreatedAt,
                x.LastRoutedAt,
                x.RespondedAt,
                x.ClosedAt,
                Recipient = db.Organizations.Where(o => o.Id == x.CurrentOrganizationId).Select(o => o.Name).FirstOrDefault()
            }).SingleOrDefaultAsync(ct);
        if (appeal is null || !Input.SameHash(appeal.TrackingCodeHash, hash))
            throw new AppProblem(404, "Murojaat raqami yoki maxfiy kod mos kelmadi.");

        var reply = await db.Replies.AsNoTracking().Where(x => x.AppealId == appeal.Id)
            .OrderByDescending(x => x.PublishedAt).ThenByDescending(x => x.Id)
            .Select(x => new PublishedReply(x.Body, x.PublishedAt)).FirstOrDefaultAsync(ct);
        return new TrackingResult(appeal.ReferenceNumber, appeal.Status, appeal.CreatedAt, appeal.LastRoutedAt,
            appeal.RespondedAt, appeal.ClosedAt, appeal.Recipient, reply, reply is not null && appeal.RespondedAt is null);
    }

    private Task<Appeal?> Find(string hash, CancellationToken ct) => db.Appeals.AsNoTracking()
        .Include(x => x.File).SingleOrDefaultAsync(x => x.SubmissionKeyHash == hash, ct);

    private static Receipt OriginalReceipt(Appeal appeal) => new(appeal.ReferenceNumber,
        appeal.RequestedOrganizationId is null ? AppealStatus.PendingRouting : AppealStatus.New,
        appeal.CreatedAt, appeal.RequestedOrganizationName);

    private static Receipt Retry(Appeal appeal, Submission draft, StagedMedia file)
    {
        if (!Input.SameHash(appeal.TrackingCodeHash, draft.TrackingHash) || appeal.FullName != draft.Name ||
            appeal.PhoneNormalized != draft.Phone || appeal.RequestedOrganizationId != draft.Recipient ||
            appeal.MediaType != draft.MediaType || appeal.ConsentVersion != draft.ConsentVersion || appeal.File.Sha256 != file.Hash)
            throw new AppProblem(409, "Bu yuborish kaliti boshqa ma’lumotlar bilan ishlatilgan.");
        return OriginalReceipt(appeal);
    }
}
