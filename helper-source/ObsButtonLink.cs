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
    readonly Task integrationWorker;
    readonly OverlayIntegration integration = new();
    string current = "";

    public ObsButtonLink()
    {
        listener.Prefixes.Add("http://127.0.0.1:57321/");
        worker = RunAsync(stop.Token);
        integrationWorker = integration.RunAsync(stop.Token);
    }

    public void Update(string[] buttons)
    {
        string button = buttons.Length == 1 ? buttons[0] : "";
        string previous = Interlocked.Exchange(ref current, button);
        if (button.Length != 0 && button != previous) integration.Activity();
    }

    async Task RunAsync(CancellationToken cancel)
    {
        try
        {
            listener.Start();
            while (!cancel.IsCancellationRequested)
            {
                var request = await listener.GetContextAsync();
                var origin = request.Request.Headers["Origin"];
                var path = request.Request.Url?.AbsolutePath;
                if (path is not ("/flydigi-buttons" or "/flydigi-overlay")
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

                _ = HandleClientAsync(request, path == "/flydigi-overlay", cancel);
            }
        }
        catch (Exception error) when (error is HttpListenerException or ObjectDisposedException)
        {
            if (!cancel.IsCancellationRequested)
                Debug.WriteLine($"OBS button link: {error.Message}");
        }
    }

    async Task HandleClientAsync(HttpListenerContext request, bool overlay, CancellationToken cancel)
    {
        try
        {
            using var socket = (await request.AcceptWebSocketAsync(null)).WebSocket;
            if (!overlay)
            {
                await SendUpdatesAsync(socket, false, cancel);
                return;
            }
            integration.Connect();
            try
            {
                using var session = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                var send = SendUpdatesAsync(socket, true, session.Token);
                var receive = ReceiveActivityAsync(socket, session.Token);
                await Task.WhenAny(send, receive);
                session.Cancel();
                await Task.WhenAll(send, receive);
            }
            finally { integration.Disconnect(); }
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

    async Task SendUpdatesAsync(WebSocket socket, bool overlay, CancellationToken cancel)
    {
        string? previous = null;
        long nextHeartbeat = 0;
        while (!cancel.IsCancellationRequested && socket.State == WebSocketState.Open)
        {
            string button = Volatile.Read(ref current);
            string frame = overlay ? integration.Frame(button) : button;
            long now = Environment.TickCount64;
            if (frame != previous || now >= nextHeartbeat)
            {
                byte[] message = Encoding.UTF8.GetBytes(frame);
                await socket.SendAsync(message.AsMemory(), WebSocketMessageType.Text, true, cancel);
                previous = frame;
                nextHeartbeat = now + 250;
            }
            await Task.Delay(overlay ? 25 : 10, cancel);
        }
    }

    async Task ReceiveActivityAsync(WebSocket socket, CancellationToken cancel)
    {
        var buffer = new byte[32];
        while (!cancel.IsCancellationRequested && socket.State == WebSocketState.Open)
        {
            var result = await socket.ReceiveAsync(buffer.AsMemory(), cancel);
            if (result.MessageType != WebSocketMessageType.Text || !result.EndOfMessage) return;
            if (buffer.AsSpan(0, result.Count).SequenceEqual("activity"u8)) integration.Activity();
        }
    }

    public void Dispose()
    {
        stop.Cancel();
        listener.Close();
        worker.GetAwaiter().GetResult();
        integrationWorker.GetAwaiter().GetResult();
        stop.Dispose();
    }
}
