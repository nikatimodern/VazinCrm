using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.Authorization;
using System.Collections.Concurrent;
using System;
using System.Threading.Tasks;

namespace CRM.EndPoint.FrontEnd.Services.SignalR
{
    [Authorize]
    public class TaskHub : Hub
    {
        // ذخیره‌ی ConnectionIdها بر اساس UserId
        private static readonly ConcurrentDictionary<string, string> _connections = new();

        public override async Task OnConnectedAsync()
        {
            var userId = Context.UserIdentifier;
            if (string.IsNullOrEmpty(userId)) { Context.Abort(); return; }
            _connections[userId] = Context.ConnectionId; // ذخیره

            await base.OnConnectedAsync();
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            var userId = Context.UserIdentifier;
            if (!string.IsNullOrEmpty(userId))
                ((System.Collections.Generic.ICollection<System.Collections.Generic.KeyValuePair<string, string>>)_connections)
                    .Remove(new(userId, Context.ConnectionId));

            await base.OnDisconnectedAsync(exception);
        }

        public static string? GetConnectionId(string userId)
        {
            _connections.TryGetValue(userId, out var connectionId);
            return connectionId;
        }
    }
}
