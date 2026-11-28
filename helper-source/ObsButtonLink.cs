using System.Diagnostics;
using System.Net;
using System.Net.WebSockets;
using System.Text;

namespace FlydigiKeyMapper;

// Shares only the current extra-button code with local overlay pages.
sealed class ObsButtonLink : IDisposable
{
    readonly HttpListener listener = new();
    readonly CancellationTokenSource stop = new();
    readonly SemaphoreSlim clients = new(4);
    readonly Task worker;
    string current = "";

    public ObsButtonLink()
    {
        listener.Prefixes.Add("http://127.0.0.1:57321/");
        worker = RunAsync(stop.Token);
    }

    public void Update(string[] buttons) =>
        Volatile.Write(ref current, buttons.Length == 1 ? buttons[0] : "");

    async Task RunAsync(CancellationToken cancel)
    {
        try
        {
            listener.Start();
            while (!cancel.IsCancellationRequested)
            {
                var request = await listener.GetContextAsync();
                var origin = request.Request.Headers["Origin"];
                if (request.Request.Url?.AbsolutePath != "/flydigi-buttons"
                    || !request.Request.IsWebSocketRequest
                    || origin is not ("null" or "file://" or "http://absolute"))
                {
                    request.Response.StatusCode = 403;
                    request.Response.Close();
                    continue;
                }

                if (!clients.Wait(0))
                {
                    request.Response.StatusCode = 503;
                    request.Response.Close();
                    continue;
                }

                _ = SendUpdatesAsync(request, cancel);
            }
        }
        catch (Exception error) when (error is HttpListenerException or ObjectDisposedException)
        {
            if (!cancel.IsCancellationRequested)
                Debug.WriteLine($"OBS button link: {error.Message}");
        }
    }

    async Task SendUpdatesAsync(HttpListenerContext request, CancellationToken cancel)
    {
        try
        {
            using var socket = (await request.AcceptWebSocketAsync(null)).WebSocket;
            string? previous = null;
            long nextHeartbeat = 0;
            while (!cancel.IsCancellationRequested && socket.State == WebSocketState.Open)
            {
                string state = Volatile.Read(ref current);
                long now = Environment.TickCount64;
                if (state != previous || now >= nextHeartbeat)
                {
                    byte[] message = Encoding.ASCII.GetBytes(state);
                    await socket.SendAsync(message.AsMemory(), WebSocketMessageType.Text, true, cancel);
                    previous = state;
                    nextHeartbeat = now + 250;
                }
                await Task.Delay(10, cancel);
            }
        }
        catch (Exception error) when (error is WebSocketException or HttpListenerException
            or ObjectDisposedException or OperationCanceledException)
        {
        }
        finally
        {
            clients.Release();
        }
    }

    public void Dispose()
    {
        stop.Cancel();
        listener.Close();
        worker.GetAwaiter().GetResult();
        stop.Dispose();
    }
}
