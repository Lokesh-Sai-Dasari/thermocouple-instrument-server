using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Instrument;

/// <summary>Serves the scanner over TCP, one text command per line. Several programs can be connected at once.</summary>
public class Server(Scanner scanner, int port = 5025) : IAsyncDisposable
{
    const int LongestLine = 1024;
    readonly TcpListener listener = new(IPAddress.Loopback, port);
    readonly CancellationTokenSource stop = new();
    Task? accepting;

    public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

    public void Start() { listener.Start(); accepting = AcceptAsync(); }

    async Task AcceptAsync()
    {
        try { while (true) _ = ServeAsync(await listener.AcceptTcpClientAsync(stop.Token)); }
        catch (OperationCanceledException) { }
    }

    async Task ServeAsync(TcpClient client)
    {
        using var _ = client;
        client.NoDelay = true;
        var session = new ScpiSession(scanner);
        var stream = client.GetStream();
        var buffer = new byte[4096];
        var line = new StringBuilder();
        try
        {
            int n;
            while ((n = await stream.ReadAsync(buffer, stop.Token)) > 0)
                for (var i = 0; i < n; i++)
                {
                    if (buffer[i] != '\n') { line.Append((char)buffer[i]); if (line.Length > LongestLine) return; continue; }
                    var reply = session.Handle(line.ToString());
                    line.Clear();
                    if (reply != null) await stream.WriteAsync(Encoding.ASCII.GetBytes(reply + "\n"), stop.Token);
                }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or SocketException) { }
    }

    public async ValueTask DisposeAsync() { stop.Cancel(); listener.Stop(); if (accepting != null) await accepting; }
}
