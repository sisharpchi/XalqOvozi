using XalqOvozi.Domain;

namespace XalqOvozi.Application;

public sealed record StaffIdentity(Guid Id, string UserName, string FullName, StaffRole Role, Guid? OrganizationId, string? OrganizationName)
{
    public bool IsGlobal => Role == StaffRole.SuperAdmin;
    public bool IsSupervisor => Role is StaffRole.HokimlikAdmin or StaffRole.HokimlikOperator;
    public bool CanManageOrganizations => IsGlobal;
    public bool CanManageUsers => Role is StaffRole.SuperAdmin or StaffRole.HokimlikAdmin or StaffRole.OrganizationAdmin;

    public static readonly StaffRole[] HokimlikRoles = [StaffRole.HokimlikAdmin, StaffRole.HokimlikOperator];
    public static readonly StaffRole[] OrganizationRoles = [StaffRole.OrganizationAdmin, StaffRole.OrganizationEmployee];

    public bool CanManageAccount(Guid? organization, Guid? parent, StaffRole role) => Role switch
    {
        StaffRole.SuperAdmin => true,
        StaffRole.HokimlikAdmin => organization == OrganizationId && role == StaffRole.HokimlikOperator ||
            parent == OrganizationId && OrganizationRoles.Contains(role),
        StaffRole.OrganizationAdmin => organization == OrganizationId && role == StaffRole.OrganizationEmployee,
        _ => false
    };

    public bool MatchesScope(Appeal appeal) => IsGlobal ||
        (IsSupervisor ? appeal.SupervisingOrganizationId == OrganizationId :
            appeal.CurrentOrganizationId == OrganizationId &&
            (Role != StaffRole.OrganizationEmployee || appeal.AssignedUserId == Id));

    public bool MayAct(Appeal appeal, WorkflowAction action)
    {
        if (!MatchesScope(appeal))
            return false;

        return action switch
        {
            WorkflowAction.Route => IsGlobal || IsSupervisor,
            WorkflowAction.Close or WorkflowAction.Reopen => IsGlobal || Role == StaffRole.HokimlikAdmin,
            WorkflowAction.Accept or WorkflowAction.Assign => IsGlobal ||
                appeal.CurrentOrganizationId == OrganizationId && (IsSupervisor || Role == StaffRole.OrganizationAdmin),
            WorkflowAction.Start or WorkflowAction.Reply => IsGlobal || appeal.CurrentOrganizationId == OrganizationId,
            _ => false
        };
    }
}
