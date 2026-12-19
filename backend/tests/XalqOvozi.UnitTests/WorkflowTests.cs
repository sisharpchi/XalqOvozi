using XalqOvozi.Application;
using XalqOvozi.Domain;

namespace XalqOvozi.UnitTests;

public sealed class WorkflowTests
{
    private readonly DateTimeOffset now = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid actor = Guid.NewGuid();

    [Fact]
    public void LifecyclePreservesDeadlineHistoryAndClearsClosedState()
    {
        var appeal = new Appeal { Status = AppealStatus.New, DeadlineAt = now.AddDays(15) };
        Workflow.Apply(appeal, WorkflowAction.Accept, actor, now);
        var employee = Guid.NewGuid();
        Assert.Equal(employee, Workflow.Apply(appeal, WorkflowAction.Assign, actor, now, employee).AssignedUserId);
        Workflow.Apply(appeal, WorkflowAction.Start, actor, now);
        Workflow.Apply(appeal, WorkflowAction.Reply, actor, now);
        Workflow.Apply(appeal, WorkflowAction.Close, actor, now);
        var deadline = now.AddDays(20);
        var entry = Workflow.Apply(appeal, WorkflowAction.Reopen, actor, now, reason: "Correction", deadline: deadline);
        Assert.Equal(AppealStatus.InProgress, appeal.Status);
        Assert.Null(appeal.ClosedAt);
        Assert.Null(appeal.RespondedAt);
        Assert.Equal(now.AddDays(15), entry.PreviousDeadlineAt);
        Assert.Equal(deadline, appeal.DeadlineAt);
        Assert.Equal(7, appeal.Version);
    }

    [Fact]
    public void ReroutingClearsAssigneeAndKeepsInitialRoutingTimeAndDeadline()
    {
        var appeal = new Appeal
        {
            Status = AppealStatus.InProgress,
            CurrentOrganizationId = Guid.NewGuid(),
            FirstRoutedAt = now.AddDays(-2),
            AssignedUserId = Guid.NewGuid(),
            AcceptedAt = now.AddDays(-1),
            DeadlineAt = now.AddDays(2)
        };
        var oldOrg = appeal.CurrentOrganizationId;
        var target = Guid.NewGuid();
        var entry = Workflow.Apply(appeal, WorkflowAction.Route, actor, now, target, "Different jurisdiction");
        Assert.Equal(oldOrg, entry.FromOrganizationId);
        Assert.Equal(target, appeal.CurrentOrganizationId);
        Assert.Equal(now, appeal.LastRoutedAt);
        Assert.Equal(now.AddDays(-2), appeal.FirstRoutedAt);
        Assert.Equal(now.AddDays(2), appeal.DeadlineAt);
        Assert.Null(appeal.AssignedUserId);
        Assert.Null(appeal.AcceptedAt);
        Assert.Equal(AppealStatus.New, appeal.Status);
    }

    [Theory]
    [InlineData(AppealStatus.PendingRouting, WorkflowAction.Accept)]
    [InlineData(AppealStatus.New, WorkflowAction.Start)]
    [InlineData(AppealStatus.Closed, WorkflowAction.Route)]
    [InlineData(AppealStatus.Accepted, WorkflowAction.Reply)]
    public void InvalidTransitionsAreRejected(AppealStatus status, WorkflowAction action)
    {
        var appeal = new Appeal { Status = status };
        Assert.Throws<InvalidOperationException>(() => Workflow.Apply(appeal, action, actor, now));
        Assert.Equal(status, appeal.Status);
    }

    [Fact]
    public void AssignedEmployeeCanProcessButCannotAssignOrReadAfterTransfer()
    {
        var person = new StaffIdentity(actor, "employee", "Employee", StaffRole.OrganizationEmployee, Guid.NewGuid(), "A");
        var appeal = new Appeal { AssignedUserId = actor, CurrentOrganizationId = person.OrganizationId };
        Assert.True(person.MayAct(appeal, WorkflowAction.Start));
        Assert.False(person.MayAct(appeal, WorkflowAction.Assign));
        appeal.CurrentOrganizationId = Guid.NewGuid();
        Assert.False(person.MatchesScope(appeal));
    }

    [Theory]
    [InlineData("Ikrom O‘ktamov", true)]
    [InlineData("Ғулом Ҳамидов", true)]
    [InlineData("Anna-Mariya O'Neil", true)]
    [InlineData("<b>person</b>", false)]
    public void ValidatesNames(string name, bool accepted) => Assert.Equal(accepted, Input.Name(name) is not null);

    [Fact]
    public void RejectsShortTrackingSecretsAndAcceptsHexCase()
    {
        Assert.Null(Input.SecretHash("abcd"));
        Assert.Equal(Input.SecretHash(new string('a', 32)), Input.SecretHash(new string('A', 32)));
    }
}
