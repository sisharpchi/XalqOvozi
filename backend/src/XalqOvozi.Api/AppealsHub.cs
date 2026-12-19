using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using XalqOvozi.Application;
using XalqOvozi.Domain;

namespace XalqOvozi.Api;

[Authorize]
public sealed class AppealsHub(AppealConnections connections) : Hub
{
    public override Task OnConnectedAsync() => connections.Add(Context, Groups);
    public override Task OnDisconnectedAsync(Exception? exception) => connections.Remove(Context.ConnectionId);
}

public sealed class AppealConnections(IHubContext<AppealsHub> hub, IServiceScopeFactory scopes, ILogger<AppealConnections> log)
{
    private readonly SemaphoreSlim gate = new(1);
    private readonly Dictionary<string, (Guid UserId, string Group)> active = [];

    public async Task Add(HubCallerContext context, IGroupManager groups)
    {
        await gate.WaitAsync(context.ConnectionAborted);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var session = scope.ServiceProvider.GetRequiredService<StaffSession>();
            if (!await session.Validate(context.User, context.ConnectionAborted))
            {
                context.Abort();
                return;
            }
            var staff = await session.Require(context.ConnectionAborted);
            var group = staff.IsGlobal ? "global" : staff.IsSupervisor ? $"supervisor:{staff.OrganizationId}" :
                staff.Role == StaffRole.OrganizationEmployee ? $"employee:{staff.Id}" : $"recipient:{staff.OrganizationId}";
            await groups.AddToGroupAsync(context.ConnectionId, group, context.ConnectionAborted);
            active[context.ConnectionId] = (staff.Id, group);
        }
        finally { gate.Release(); }
    }

    public async Task Remove(string connection)
    {
        await gate.WaitAsync();
        try { active.Remove(connection); }
        finally { gate.Release(); }
    }

    public async Task Revoke(Guid userId)
    {
        await gate.WaitAsync();
        try
        {
            var matches = active.Where(x => x.Value.UserId == userId).ToArray();
            foreach (var match in matches)
            {
                await hub.Groups.RemoveFromGroupAsync(match.Key, match.Value.Group);
                active.Remove(match.Key);
            }
            await hub.Clients.Clients(matches.Select(x => x.Key).ToArray()).SendAsync("SessionChanged");
        }
        finally { gate.Release(); }
    }

    public async Task Publish(AppealChange change)
    {
        try
        {
            HashSet<string> groups = ["global", $"supervisor:{change.Supervisor}"];
            foreach (var recipient in new[] { change.Recipient, change.PriorRecipient }.OfType<Guid>())
                groups.Add($"recipient:{recipient}");
            foreach (var assignee in new[] { change.Assignee, change.PriorAssignee }.OfType<Guid>())
                groups.Add($"employee:{assignee}");
            await hub.Clients.Groups(groups.ToArray()).SendAsync("AppealChanged", new
            {
                change.AppealId,
                EventType = change.EventType?.ToString() ?? "Created",
                change.Version
            });
        }
        catch (Exception e)
        {
            log.LogWarning("Appeal invalidation delivery failed ({ErrorType}).", e.GetType().Name);
        }
    }
}
