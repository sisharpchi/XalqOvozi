using XalqOvozi.Domain;

namespace XalqOvozi.Application;

public sealed record PortalSettings
{
    public Guid SupervisingOrganizationId { get; init; } = new("86bcad41-3c16-4bae-939d-190a02818c56");
    public int DeadlineDays { get; init; } = 15;
    public bool DemoEnabled { get; init; }
}

public sealed record OrganizationItem(Guid Id, string Name, OrganizationType Type, Guid? ParentId, bool IsActive, bool IsPublic);
public sealed record AccountItem(Guid Id, string UserName, string FullName, StaffRole Role, Guid? OrganizationId, string? OrganizationName, bool IsActive);
public sealed record Receipt(string ReferenceNumber, AppealStatus Status, DateTimeOffset SubmittedAt, string? RecipientName);
public sealed record PublishedReply(string Body, DateTimeOffset PublishedAt);
public sealed record TrackingResult(string ReferenceNumber, AppealStatus Status, DateTimeOffset SubmittedAt,
    DateTimeOffset? RoutedAt, DateTimeOffset? RespondedAt, DateTimeOffset? ClosedAt, string? RecipientName,
    PublishedReply? Reply, bool ReplyIsHistorical);
public sealed record AppealSummary(Guid Id, string ReferenceNumber, string FullName, string Phone, string? RecipientName,
    Guid? CurrentOrganizationId, string? AssigneeName, MediaType MediaType, AppealStatus Status, DateTimeOffset CreatedAt,
    DateTimeOffset? FirstRoutedAt, DateTimeOffset? LastRoutedAt, DateTimeOffset DeadlineAt, DateTimeOffset? AcceptedAt,
    DateTimeOffset? RespondedAt, DateTimeOffset? ClosedAt, bool IsOverdue, int Version);
public sealed record HistoryItem(Guid Id, AppealAction Action, AppealStatus? FromStatus, AppealStatus ToStatus, string? ActorName,
    string? FromOrganizationName, string? ToOrganizationName, string? AssigneeName, string? Details,
    DateTimeOffset? PreviousDeadlineAt, DateTimeOffset? DeadlineAt, DateTimeOffset CreatedAt);
public sealed record AppealDetail(AppealSummary Appeal, string? RequestedOrganizationName, IReadOnlyList<WorkflowAction> Actions,
    IReadOnlyList<PublishedReply> Replies, IReadOnlyList<OrganizationItem> Recipients, IReadOnlyList<AccountItem> Assignees);
public sealed record Page<T>(IReadOnlyList<T> Items, int Total, int PageNumber, int PageSize);
public sealed record OrganizationCount(string? Name, int Count);
public sealed record DashboardStats(int Total, int New, int InProgress, int Closed, int Overdue, int Responded,
    IReadOnlyList<OrganizationCount> Organizations);
public sealed record AppealFilters(int? Page, int? PageSize, string? Search, AppealStatus? Status, Guid? OrganizationId,
    MediaType? MediaType, bool? Overdue, DateOnly? From, DateOnly? To);
public sealed record WorkflowRequest(int Version, Guid? OrganizationId, Guid? UserId, string? Reason, string? Body,
    DateTimeOffset? DeadlineAt);
public sealed record AppealChange(Guid AppealId, WorkflowAction? EventType, int Version, Guid Supervisor,
    Guid? Recipient, Guid? PriorRecipient, Guid? Assignee, Guid? PriorAssignee);

public sealed class AppProblem(int status, string message, string? field = null) : Exception(message)
{
    public int Status { get; } = status;
    public string? Field { get; } = field;
}
