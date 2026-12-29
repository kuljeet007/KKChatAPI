using System.Threading.Tasks;
using Microsoft.AspNetCore.SignalR;

namespace KKChat_API.Hubs
{
    /// <summary>
    /// Starter SignalR hub for KKChat real-time messaging.
    /// Feature methods (messages, typing, presence, receipts, calls) will be added after planning.
    /// </summary>
    public class ChatHub : Hub
    {
        public override async Task OnConnectedAsync()
        {
            await base.OnConnectedAsync();
        }

        public override async Task OnDisconnectedAsync(System.Exception exception)
        {
            await base.OnDisconnectedAsync(exception);
        }
    }
}
