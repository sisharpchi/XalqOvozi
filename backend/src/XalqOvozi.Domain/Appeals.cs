namespace XalqOvozi.Domain;

public enum OrganizationType { Hokimlik, Organization }
public enum StaffRole { SuperAdmin, HokimlikAdmin, HokimlikOperator, OrganizationAdmin, OrganizationEmployee }
public enum MediaType { Audio, Video }
public enum AppealStatus { PendingRouting, New, Accepted, InProgress, Responded, Closed }
public enum AppealAction { Created, Routed, Accepted, Assigned, Started, Responded, Closed, Reopened }
public enum WorkflowAction { Route, Accept, Assign, Start, Reply, Close, Reopen }

public sealed class Organization
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string Name { get; set; } = "";
    public OrganizationType Type { get; set; }
    public Guid? ParentId { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsPublic { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class Appeal
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string ReferenceNumber { get; set; } = "";
    public string TrackingCodeHash { get; set; } = "";
    public string SubmissionKeyHash { get; set; } = "";
    public string FullName { get; set; } = "";
    public string PhoneNormalized { get; set; } = "";
    public Guid SupervisingOrganizationId { get; set; }
    public Guid? RequestedOrganizationId { get; set; }
    public string? RequestedOrganizationName { get; set; }
    public Guid? CurrentOrganizationId { get; set; }
    public Guid? AssignedUserId { get; set; }
    public MediaType MediaType { get; set; }
    public AppealStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? FirstRoutedAt { get; set; }
    public DateTimeOffset? LastRoutedAt { get; set; }
    public DateTimeOffset? AcceptedAt { get; set; }
    public DateTimeOffset DeadlineAt { get; set; }
    public DateTimeOffset? RespondedAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public string ConsentVersion { get; set; } = "";
    public DateTimeOffset ConsentAt { get; set; }
    public int Version { get; set; } = 1;
    public AppealFile File { get; set; } = null!;
    public List<AppealHistory> History { get; } = [];
}

public sealed class AppealFile
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid AppealId { get; set; }
    public string StorageKey { get; set; } = "";
    public string OriginalFileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long SizeBytes { get; set; }
    public string Sha256 { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class AppealHistory
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid AppealId { get; set; }
    public Guid? ActorUserId { get; set; }
    public AppealAction Action { get; set; }
    public AppealStatus? FromStatus { get; set; }
    public AppealStatus ToStatus { get; set; }
    public Guid? FromOrganizationId { get; set; }
    public Guid? ToOrganizationId { get; set; }
    public Guid? AssignedUserId { get; set; }
    public string? Details { get; set; }
    public DateTimeOffset? PreviousDeadlineAt { get; set; }
    public DateTimeOffset? DeadlineAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class AppealReply
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid AppealId { get; set; }
    public Guid AuthorUserId { get; set; }
    public string Body { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset PublishedAt { get; set; }
}

public static class Workflow
{
    public static bool Allows(AppealStatus status, WorkflowAction action) => action switch
    {
        WorkflowAction.Route => status is AppealStatus.PendingRouting or AppealStatus.New or AppealStatus.Accepted or AppealStatus.InProgress,
        WorkflowAction.Accept => status == AppealStatus.New,
        WorkflowAction.Assign or WorkflowAction.Start => status == AppealStatus.Accepted ||
            action == WorkflowAction.Assign && status == AppealStatus.InProgress,
        WorkflowAction.Reply => status == AppealStatus.InProgress,
        WorkflowAction.Close => status == AppealStatus.Responded,
        WorkflowAction.Reopen => status is AppealStatus.Responded or AppealStatus.Closed,
        _ => false
    };

    public static AppealHistory Apply(Appeal appeal, WorkflowAction action, Guid actorId, DateTimeOffset now,
        Guid? target = null, string? reason = null, DateTimeOffset? deadline = null)
    {
        if (!Allows(appeal.Status, action))
            throw new InvalidOperationException("Invalid appeal transition.");
        if (action is WorkflowAction.Route or WorkflowAction.Assign && target is null)
            throw new ArgumentException("A target is required.", nameof(target));
        if (action is WorkflowAction.Route or WorkflowAction.Reopen && string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("A reason is required.", nameof(reason));

        var entry = new AppealHistory
        {
            AppealId = appeal.Id,
            ActorUserId = actorId,
            FromStatus = appeal.Status,
            FromOrganizationId = appeal.CurrentOrganizationId,
            Details = reason,
            CreatedAt = now,
            PreviousDeadlineAt = deadline.HasValue ? appeal.DeadlineAt : null,
            DeadlineAt = deadline
        };

        switch (action)
        {
            case WorkflowAction.Route:
                appeal.CurrentOrganizationId = target;
                appeal.AssignedUserId = null;
                appeal.AcceptedAt = null;
                appeal.FirstRoutedAt ??= now;
                appeal.LastRoutedAt = now;
                appeal.Status = AppealStatus.New;
                entry.Action = AppealAction.Routed;
                break;
            case WorkflowAction.Accept:
                appeal.AcceptedAt = now;
                appeal.Status = AppealStatus.Accepted;
                entry.Action = AppealAction.Accepted;
                break;
            case WorkflowAction.Assign:
                appeal.AssignedUserId = target;
                entry.AssignedUserId = target;
                entry.Action = AppealAction.Assigned;
                break;
            case WorkflowAction.Start:
                appeal.Status = AppealStatus.InProgress;
                entry.Action = AppealAction.Started;
                break;
            case WorkflowAction.Reply:
                appeal.RespondedAt = now;
                appeal.Status = AppealStatus.Responded;
                entry.Action = AppealAction.Responded;
                break;
            case WorkflowAction.Close:
                appeal.ClosedAt = now;
                appeal.Status = AppealStatus.Closed;
                entry.Action = AppealAction.Closed;
                break;
            case WorkflowAction.Reopen:
                appeal.ClosedAt = null;
                appeal.RespondedAt = null;
                appeal.DeadlineAt = deadline ?? appeal.DeadlineAt;
                appeal.Status = AppealStatus.InProgress;
                entry.Action = AppealAction.Reopened;
                break;
        }

        appeal.Version++;
        entry.ToStatus = appeal.Status;
        entry.ToOrganizationId = appeal.CurrentOrganizationId;
        return entry;
    }
}
