using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace ProyectoInteligente.Infrastructure.Hubs;

[Authorize]
public class ClinicHub : Hub
{
    // one group per role and one per user, so events can be targeted
    public override async Task OnConnectedAsync()
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, Context.User!.FindFirst("role")!.Value);
        await Groups.AddToGroupAsync(Context.ConnectionId, $"user-{Context.User.FindFirst("sub")!.Value}");
        await base.OnConnectedAsync();
    }
}

public static class ClinicHubEvents
{
    // anyone watching the queue refetches it
    public static Task ColaActualizada(this IHubContext<ClinicHub> hub) =>
        hub.Clients.Groups("doctor", "admin", "paciente").SendAsync("colaActualizada");

    public static Task Ocupacion(this IHubContext<ClinicHub> hub, int personas, int capacidad) =>
        hub.Clients.Group("admin").SendAsync("ocupacion", new { personas, capacidad, llena = capacidad > 0 && personas >= capacidad });
}
