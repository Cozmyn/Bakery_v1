using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Bakery.Api.Hubs;

/// <summary>
/// SignalR entry point for live operational clients. The market-ready frontend uses
/// this hub as the primary live transport; REST polling remains only a degraded
/// fallback when the hub is disconnected.
/// </summary>
[Authorize(Policy = "OperatorOrAdmin")]
public sealed class LiveHub : Hub
{
    public Task JoinLine(string? lineId)
    {
        var group = string.IsNullOrWhiteSpace(lineId) ? LiveHubGroups.DefaultLine : LiveHubGroups.ForLine(lineId);
        return Groups.AddToGroupAsync(Context.ConnectionId, group);
    }

    public Task LeaveLine(string? lineId)
    {
        var group = string.IsNullOrWhiteSpace(lineId) ? LiveHubGroups.DefaultLine : LiveHubGroups.ForLine(lineId);
        return Groups.RemoveFromGroupAsync(Context.ConnectionId, group);
    }
}

public static class LiveHubGroups
{
    public const string DefaultLine = "line:default";

    public static string ForLine(string? lineId)
    {
        var normalized = string.IsNullOrWhiteSpace(lineId) ? "default" : lineId.Trim();
        return $"line:{normalized}";
    }
}
