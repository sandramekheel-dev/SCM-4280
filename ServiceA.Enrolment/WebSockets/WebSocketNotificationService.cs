
using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace ServiceA.Enrolment.WebSockets;

public class WebSocketNotificationService
{
    private class ClientConnection
    {
        public WebSocket Socket { get; set; } = null!;

        public ConcurrentDictionary<string, byte> Subscriptions
            { get; } = new();

        public SemaphoreSlim SendLock { get; } = new(1, 1);
    }

    private readonly ConcurrentDictionary<Guid, ClientConnection> clients = new();

    public async Task HandleClientAsync(
        WebSocket socket,
        CancellationToken cancellationToken)
    {
        var clientId = Guid.NewGuid();

        var client = new ClientConnection
        {
            Socket = socket
        };

        clients.TryAdd(clientId, client);

        var buffer = new byte[4096];

        try
        {
            while (socket.State == WebSocketState.Open &&
                   !cancellationToken.IsCancellationRequested)
            {
                using var stream = new MemoryStream();

                WebSocketReceiveResult result;

                do
                {
                    result = await socket.ReceiveAsync(
                        new ArraySegment<byte>(buffer),
                        cancellationToken);

                    if (result.MessageType == WebSocketMessageType.Close)
                        return;

                    stream.Write(buffer, 0, result.Count);

                    if (stream.Length > 16384)
                    {
                        await SendAsync(client, new
                        {
                            type = "error",
                            message = "Message is too large."
                        }, cancellationToken);

                        return;
                    }

                } while (!result.EndOfMessage);

                if (result.MessageType != WebSocketMessageType.Text)
                    continue;

                try
                {
                    using var document = JsonDocument.Parse(stream.ToArray());

                    var root = document.RootElement;

                    if (!root.TryGetProperty("action", out var action) ||
                        action.GetString() != "subscribe")
                    {
                        await SendAsync(client, new
                        {
                            type = "error",
                            message = "Invalid action. Use subscribe."
                        }, cancellationToken);

                        continue;
                    }

                    if (!root.TryGetProperty("resourceId", out var resource) ||
                        resource.ValueKind != JsonValueKind.String ||
                        string.IsNullOrWhiteSpace(resource.GetString()))
                    {
                        await SendAsync(client, new
                        {
                            type = "error",
                            message = "Valid resourceId is required."
                        }, cancellationToken);

                        continue;
                    }

                    string resourceId = resource.GetString()!.Trim();

                    client.Subscriptions.TryAdd(resourceId, 0);

                    await SendAsync(client, new
                    {
                        type = "subscribed",
                        resourceId = resourceId,
                        message = "Subscription successful."
                    }, cancellationToken);
                }
                catch (JsonException)
                {
                    await SendAsync(client, new
                    {
                        type = "error",
                        message = "Invalid JSON."
                    }, cancellationToken);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (WebSocketException)
        {
        }
        finally
        {
            clients.TryRemove(clientId, out _);

            if (socket.State == WebSocketState.Open ||
                socket.State == WebSocketState.CloseReceived)
            {
                try
                {
                    await socket.CloseAsync(
                        WebSocketCloseStatus.NormalClosure,
                        "Connection closed",
                        CancellationToken.None);
                }
                catch
                {
                }
            }
        }
    }

    public async Task PublishAsync(
        string resourceId,
        string eventType,
        int remainingCapacity)
    {
        var notification = new
        {
            transactionId = Guid.NewGuid().ToString(),
            resourceId = resourceId,
            eventType = eventType,
            remainingCapacity = remainingCapacity
        };

        var subscribedClients = clients.Values
            .Where(c => c.Subscriptions.ContainsKey(resourceId))
            .ToList();

        foreach (var client in subscribedClients)
        {
            if (client.Socket.State != WebSocketState.Open)
                continue;

            try
            {
                await SendAsync(
                    client,
                    notification,
                    CancellationToken.None);
            }
            catch (WebSocketException)
            {
            }
        }
    }

    private static async Task SendAsync(
        ClientConnection client,
        object message,
        CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(message);
        var bytes = Encoding.UTF8.GetBytes(json);

        await client.SendLock.WaitAsync(cancellationToken);

        try
        {
            if (client.Socket.State == WebSocketState.Open)
            {
                await client.Socket.SendAsync(
                    new ArraySegment<byte>(bytes),
                    WebSocketMessageType.Text,
                    true,
                    cancellationToken);
            }
        }
        finally
        {
            client.SendLock.Release();
        }
    }
}
