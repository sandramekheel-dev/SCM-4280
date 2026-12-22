
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

using var client = new ClientWebSocket();

try
{
    Console.WriteLine("Connecting to ServiceA...");

    await client.ConnectAsync(
        new Uri("ws://localhost:5155/ws"),
        CancellationToken.None
    );

    Console.WriteLine("Connected successfully!");

    var subscription = new
    {
        action = "subscribe",
        resourceId = "Lab01"
    };

    string json = JsonSerializer.Serialize(subscription);

    byte[] data = Encoding.UTF8.GetBytes(json);

    await client.SendAsync(
        new ArraySegment<byte>(data),
        WebSocketMessageType.Text,
        true,
        CancellationToken.None
    );

    Console.WriteLine("Subscription request sent for Lab01.");
    Console.WriteLine("Waiting for notifications...\n");

    var buffer = new byte[4096];

    while (client.State == WebSocketState.Open)
    {
        using var message = new MemoryStream();

        WebSocketReceiveResult result;

        do
        {
            result = await client.ReceiveAsync(
                new ArraySegment<byte>(buffer),
                CancellationToken.None
            );

            if (result.MessageType == WebSocketMessageType.Close)
                break;

            message.Write(buffer, 0, result.Count);

        } while (!result.EndOfMessage);

        if (result.MessageType == WebSocketMessageType.Close)
            break;

        string response = Encoding.UTF8.GetString(
            message.ToArray()
        );

        Console.WriteLine("Received:");
        Console.WriteLine(response);
        Console.WriteLine("----------------------");
    }
}
catch (Exception ex)
{
    Console.WriteLine($"Error: {ex.Message}");
}
