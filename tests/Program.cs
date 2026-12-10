using System.Net;
using System.Text.Json;
using System.Threading.Channels;
using FlydigiKeyMapper;

// Use InputUI's real port and routes. The mock lives independently of the helper folder.
using var server = new HttpListener();
server.Prefixes.Add("http://127.0.0.1:39574/");
server.Start();
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
var requests = Channel.CreateUnbounded<string>();
int inputEnabled = 0;
int serverStopped = 0;
string configPath = Path.Combine(AppContext.BaseDirectory, "FlydigiOBSLink.config.json");
File.WriteAllText(configPath, """{"InputUI Integration":true}""");

var serve = ServeAsync();
var link = new OverlayIntegration();
link.Connect();
var run = link.RunAsync(timeout.Token);
try
{
    await Expect("/config");
    await Expect("/config");
    Volatile.Write(ref inputEnabled, 1);
    await Expect("/config");
    await Expect("/flydigi-sync");
    link.Activity();
    await Expect("/flydigi-sync/activity", skipHeartbeat: true);
    await Task.Delay(100, timeout.Token);
    using var frame = JsonDocument.Parse(link.Frame(""));
    if (!frame.RootElement.GetProperty("link").GetProperty("connected").GetBoolean())
        throw new Exception("Handshake did not reach the controller overlay.");
    Volatile.Write(ref serverStopped, 1);
    server.Stop();
    await Task.Delay(500, timeout.Token);
    if (run.IsFaulted) throw new Exception("The helper failed after the optional InputUI service went away.", run.Exception);
    Console.WriteLine("PASS: Both integration toggles gate sync; HTTP config enables heartbeat/activity; absent InputUI leaves the helper running.");
}
finally
{
    timeout.Cancel();
    server.Stop();
    await Task.WhenAll(run, serve);
    File.Delete(configPath);
}

async Task Expect(string expected, bool skipHeartbeat = false)
{
    string actual;
    do
    {
        actual = await requests.Reader.ReadAsync(timeout.Token);
    } while (skipHeartbeat && actual == "/flydigi-sync");
    if (actual != expected) throw new Exception($"Expected {expected}, got {actual}.");
}

async Task ServeAsync()
{
    try
    {
        while (!timeout.IsCancellationRequested)
        {
            var context = await server.GetContextAsync();
            var path = context.Request.Url!.AbsolutePath;
            string response = path == "/config"
                ? JsonSerializer.Serialize(new Dictionary<string, bool>
                    { ["FlydigiOBSlink Integration"] = Volatile.Read(ref inputEnabled) != 0 })
                : """{"connected":true,"active":"controller","activity":42}""";
            if (path != "/config" && context.Request.Headers["X-InputUI-Link"] != "FlydigiOBSLink")
                throw new Exception("Missing Flydigi link header.");
            await context.Response.OutputStream.WriteAsync(System.Text.Encoding.UTF8.GetBytes(response));
            context.Response.Close();
            requests.Writer.TryWrite(path);
        }
    }
    catch (Exception error) when ((error is HttpListenerException or ObjectDisposedException)
        && (timeout.IsCancellationRequested || Volatile.Read(ref serverStopped) != 0)) { }
}
