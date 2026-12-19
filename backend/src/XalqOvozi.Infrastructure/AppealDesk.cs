using Microsoft.EntityFrameworkCore;
using XalqOvozi.Application;
using XalqOvozi.Domain;

namespace XalqOvozi.Infrastructure;

public sealed class AppealDesk(AppDb db, Accounts accounts)
{
    private IQueryable<Appeal> Scope(StaffIdentity staff, bool tracked = false)
    {
        var query = tracked ? db.Appeals : db.Appeals.AsNoTracking();
        if (staff.IsGlobal)
            return query;
        if (staff.IsSupervisor)
            return query.Where(x => x.SupervisingOrganizationId == staff.OrganizationId);
        query = query.Where(x => x.CurrentOrganizationId == staff.OrganizationId);
        return staff.Role == StaffRole.OrganizationEmployee ? query.Where(x => x.AssignedUserId == staff.Id) : query;
    }

    public async Task<Page<AppealSummary>> List(StaffIdentity staff, AppealFilters filters, CancellationToken ct)
    {
        var query = Scope(staff);
        var now = DateTimeOffset.UtcNow;
        var search = filters.Search?.Trim();
        if (search is { Length: > 120 } || filters.From > filters.To ||
            filters.From is { Year: < 1900 or > 9998 } || filters.To is { Year: < 1900 or > 9998 } ||
            filters.Status.HasValue && !Enum.IsDefined(filters.Status.Value) ||
            filters.MediaType.HasValue && !Enum.IsDefined(filters.MediaType.Value))
            throw new AppProblem(400, "Qidiruv yoki sana filtri yaroqsiz.");
        if (!string.IsNullOrEmpty(search))
        {
            var text = Pattern(search);
            var phone = Pattern(Input.Phone(search) ?? search);
            query = query.Where(x => EF.Functions.ILike(x.ReferenceNumber, text) || EF.Functions.ILike(x.FullName, text) ||
                EF.Functions.ILike(x.PhoneNormalized, phone));
        }
        if (filters.Status is AppealStatus status) query = query.Where(x => x.Status == status);
        if (filters.OrganizationId is Guid org) query = query.Where(x => x.CurrentOrganizationId == org);
        if (filters.MediaType is MediaType type) query = query.Where(x => x.MediaType == type);
        if (filters.Overdue is bool overdue)
            query = query.Where(x => (x.Status != AppealStatus.Closed && x.RespondedAt == null && x.DeadlineAt < now) == overdue);
        if (filters.From is DateOnly from)
        {
            var start = TashkentMidnight(from);
            query = query.Where(x => x.CreatedAt >= start);
        }
        if (filters.To is DateOnly to)
        {
            var end = TashkentMidnight(to.AddDays(1));
            query = query.Where(x => x.CreatedAt < end);
        }

        var size = Math.Clamp(filters.PageSize ?? 20, 1, 100);
        var total = await query.CountAsync(ct);
        var page = Math.Clamp(filters.Page ?? 1, 1, Math.Max(1, (total + size - 1) / size));
        var rows = await Summaries(query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip((page - 1) * size).Take(size), now).ToArrayAsync(ct);
        return new Page<AppealSummary>(rows, total, page, size);
    }

    public async Task<DashboardStats> Stats(StaffIdentity staff, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var scope = Scope(staff);
        var metrics = await scope.GroupBy(_ => 1).Select(g => new
        {
            Total = g.Count(),
            New = g.Count(x => x.Status == AppealStatus.PendingRouting || x.Status == AppealStatus.New),
            InProgress = g.Count(x => x.Status == AppealStatus.Accepted || x.Status == AppealStatus.InProgress),
            Closed = g.Count(x => x.Status == AppealStatus.Closed),
            Overdue = g.Count(x => x.Status != AppealStatus.Closed && x.RespondedAt == null && x.DeadlineAt < now),
            Responded = g.Count(x => x.Status == AppealStatus.Responded)
        }).SingleOrDefaultAsync(ct);
        OrganizationCount[] breakdown = [];
        if (staff.IsSupervisor || staff.IsGlobal)
            breakdown = await (from counts in scope.GroupBy(x => x.CurrentOrganizationId)
                    .Select(g => new { Id = g.Key, Count = g.Count() })
                               join org in db.Organizations on counts.Id equals org.Id into organizations
                               from org in organizations.DefaultIfEmpty()
                               orderby counts.Count descending, org.Name
                               select new OrganizationCount(org == null ? null : org.Name, counts.Count))
                .Take(20).ToArrayAsync(ct);
        return metrics is null ? new(0, 0, 0, 0, 0, 0, breakdown) :
            new(metrics.Total, metrics.New, metrics.InProgress, metrics.Closed, metrics.Overdue, metrics.Responded, breakdown);
    }

    public async Task<AppealDetail> Detail(StaffIdentity staff, Guid id, CancellationToken ct)
    {
        var query = Scope(staff).Where(x => x.Id == id);
        var appeal = await query.SingleOrDefaultAsync(ct) ?? throw Missing();
        var summary = await Summaries(query, DateTimeOffset.UtcNow).SingleOrDefaultAsync(ct) ?? throw Missing();
        var permitted = Enum.GetValues<WorkflowAction>().Where(action => staff.MayAct(appeal, action)
            && Workflow.Allows(appeal.Status, action) && (action != WorkflowAction.Reopen ||
                appeal.Status != AppealStatus.Closed || staff.Role is StaffRole.HokimlikAdmin or StaffRole.SuperAdmin)).ToArray();
        var replies = await db.Replies.AsNoTracking().Where(x => x.AppealId == id)
            .OrderByDescending(x => x.PublishedAt).ThenByDescending(x => x.Id)
            .Select(x => new PublishedReply(x.Body, x.PublishedAt)).ToArrayAsync(ct);
        var targets = permitted.Contains(WorkflowAction.Route)
            ? await Accounts.ProjectOrganizations(accounts.PublicRecipients(appeal.SupervisingOrganizationId)
                .Where(x => x.Id != appeal.CurrentOrganizationId)).ToArrayAsync(ct)
            : [];
        var people = permitted.Contains(WorkflowAction.Assign)
            ? (await EligibleAssignees(appeal.CurrentOrganizationId).ToArrayAsync(ct)).Select(x => x.ToItem()).ToArray() : [];
        return new AppealDetail(summary, appeal.RequestedOrganizationName, permitted, replies, targets, people);
    }

    public async Task<HistoryItem[]> History(StaffIdentity staff, Guid id, CancellationToken ct)
    {
        var authorized = Scope(staff).Where(x => x.Id == id);
        if (!await authorized.AnyAsync(ct)) throw Missing();
        return await db.History.AsNoTracking().Where(x => authorized.Any(a => a.Id == x.AppealId))
            .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).Select(x => new HistoryItem(
                x.Id, x.Action, x.FromStatus, x.ToStatus,
                db.Users.Where(u => u.Id == x.ActorUserId).Select(u => u.FullName).FirstOrDefault(),
                db.Organizations.Where(o => o.Id == x.FromOrganizationId).Select(o => o.Name).FirstOrDefault(),
                db.Organizations.Where(o => o.Id == x.ToOrganizationId).Select(o => o.Name).FirstOrDefault(),
                db.Users.Where(u => u.Id == x.AssignedUserId).Select(u => u.FullName).FirstOrDefault(),
                x.Details, x.PreviousDeadlineAt, x.DeadlineAt, x.CreatedAt)).ToArrayAsync(ct);
    }

    public async Task<AppealFile> AuthorizeMedia(StaffIdentity staff, Guid id, CancellationToken ct)
    {
        var file = await Scope(staff).Where(x => x.Id == id).Select(x => x.File).SingleOrDefaultAsync(ct) ?? throw Missing();
        accounts.Audit(staff.Id, id, "appeal.media");
        await db.SaveChangesAsync(ct);
        return file;
    }

    public async Task<AppealChange> Change(StaffIdentity staff, Guid id, WorkflowAction action, WorkflowRequest request, CancellationToken ct)
    {
        var appeal = await Scope(staff, tracked: true).SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw Missing();
        if (!staff.MayAct(appeal, action)) throw new AppProblem(403, "Bu amal uchun ruxsat yo‘q.");
        if (request.Version != appeal.Version) throw Conflict();
        if (!Workflow.Allows(appeal.Status, action)) throw new AppProblem(409, "Amal joriy holatda bajarilmaydi.");
        var now = DateTimeOffset.UtcNow;
        var oldOrganization = appeal.CurrentOrganizationId;
        var oldAssignee = appeal.AssignedUserId;
        DateTimeOffset? deadline = null;
        Guid? target = null;
        string? reason = null;

        switch (action)
        {
            case WorkflowAction.Route:
                reason = Reason(request.Reason);
                if (request.OrganizationId == oldOrganization || request.OrganizationId is not Guid org ||
                    !await accounts.PublicRecipients(appeal.SupervisingOrganizationId).AnyAsync(x => x.Id == org, ct))
                    throw new AppProblem(400, "Nazorat doirasidagi boshqa faol tashkilotni tanlang.", "organizationId");
                target = org;
                break;
            case WorkflowAction.Assign:
                if (request.UserId is not Guid assignee ||
                    !await EligibleAssignees(appeal.CurrentOrganizationId).AnyAsync(x => x.Id == assignee, ct))
                    throw new AppProblem(400, "Qabul qiluvchi tashkilotdagi faol mas’ulni tanlang.", "userId");
                target = assignee;
                break;
            case WorkflowAction.Reply:
                var body = request.Body?.Trim();
                if (body is not { Length: >= 1 and <= 4000 })
                    throw new AppProblem(400, "Javob 1–4000 ta belgidan iborat bo‘lishi kerak.", "body");
                db.Replies.Add(new AppealReply
                {
                    AppealId = id,
                    AuthorUserId = staff.Id,
                    Body = body,
                    CreatedAt = now,
                    PublishedAt = now
                });
                break;
            case WorkflowAction.Reopen:
                reason = Reason(request.Reason);
                deadline = request.DeadlineAt?.ToUniversalTime();
                if (deadline.HasValue && (deadline <= now || deadline > now.AddDays(365)) ||
                    appeal.Status == AppealStatus.Closed && appeal.DeadlineAt <= now && deadline is null)
                    throw new AppProblem(400, "Kelgusi 365 kun ichida yangi muddat belgilang.", "deadlineAt");
                break;
        }

        db.History.Add(Workflow.Apply(appeal, action, staff.Id, now, target, reason, deadline));
        try { await db.SaveChangesAsync(CancellationToken.None); }
        catch (DbUpdateConcurrencyException) { throw Conflict(); }
        return new AppealChange(id, action, appeal.Version, appeal.SupervisingOrganizationId,
            appeal.CurrentOrganizationId, oldOrganization, appeal.AssignedUserId, oldAssignee);
    }

    private IQueryable<Accounts.DirectoryRow> EligibleAssignees(Guid? organization)
    {
        var role = organization.HasValue
            ? db.Organizations.Where(x => x.Id == organization && x.IsActive).Select(x => x.Type)
            : db.Organizations.Where(_ => false).Select(x => x.Type);
        var roles = db.Roles.Where(x => x.Name == nameof(StaffRole.OrganizationEmployee) && role.Contains(OrganizationType.Organization) ||
            (x.Name == nameof(StaffRole.HokimlikOperator) || x.Name == nameof(StaffRole.HokimlikAdmin)) &&
                role.Contains(OrganizationType.Hokimlik)).Select(x => x.Id);
        return accounts.Directory().Where(x => x.OrganizationId == organization && x.IsActive &&
            db.UserRoles.Any(link => link.UserId == x.Id && roles.Contains(link.RoleId))).OrderBy(x => x.FullName);
    }

    private IQueryable<AppealSummary> Summaries(IQueryable<Appeal> query, DateTimeOffset now) => query.Select(x => new AppealSummary(
        x.Id, x.ReferenceNumber, x.FullName, x.PhoneNormalized,
        db.Organizations.Where(o => o.Id == x.CurrentOrganizationId).Select(o => o.Name).FirstOrDefault(),
        x.CurrentOrganizationId, db.Users.Where(u => u.Id == x.AssignedUserId).Select(u => u.FullName).FirstOrDefault(),
        x.MediaType, x.Status, x.CreatedAt, x.FirstRoutedAt, x.LastRoutedAt, x.DeadlineAt, x.AcceptedAt,
        x.RespondedAt, x.ClosedAt, x.Status != AppealStatus.Closed && x.RespondedAt == null && x.DeadlineAt < now, x.Version));
    private static string Reason(string? value) => value?.Trim() is { Length: >= 3 and <= 1000 } reason ? reason :
        throw new AppProblem(400, "Sababni kiriting (3–1000 belgi).", "reason");
    private static string Pattern(string text) => "%" + text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
    private static DateTimeOffset TashkentMidnight(DateOnly date) =>
        new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(5)).ToUniversalTime();
    private static AppProblem Missing() => new(404, "Murojaat topilmadi.");
    private static AppProblem Conflict() => new(409, "Murojaat yangilangan. Eng so‘nggi holatni ko‘rib, qayta urinib ko‘ring.");
}
