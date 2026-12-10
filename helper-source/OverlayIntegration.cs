using System.Text.Json;
using System.Text.Json.Serialization;

namespace FlydigiKeyMapper;

sealed record AutoHideSettings(bool Enabled = false, int IdleMs = 3000, string Direction = "right", int SlideMs = 280);
sealed record LinkSettings(
    [property: JsonPropertyName("InputUI Integration")] bool Enabled = false,
    AutoHideSettings? AutoHide = null);
sealed record InputUIState(bool Connected = false, string Active = "none", ulong Activity = 0);

sealed class OverlayIntegration
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    static readonly string SettingsPath = Path.Combine(AppContext.BaseDirectory, "FlydigiOBSLink.config.json");
    readonly HttpClient http = new() { BaseAddress = new Uri("http://127.0.0.1:39574"), Timeout = TimeSpan.FromMilliseconds(350) };
    LinkSettings settings = new();
    InputUIState state = new();
    int pendingActivity, overlayClients;

    public void Connect() => Interlocked.Increment(ref overlayClients);
    public void Disconnect() => Interlocked.Decrement(ref overlayClients);
    public void Activity() => Interlocked.Exchange(ref pendingActivity, 1);

    public string Frame(string button) => JsonSerializer.Serialize(new
    {
        button,
        autoHide = Volatile.Read(ref settings).AutoHide ?? new(),
        link = Volatile.Read(ref state)
    }, Json);

    public async Task RunAsync(CancellationToken cancel)
    {
        http.DefaultRequestHeaders.Add("X-InputUI-Link", "FlydigiOBSLink");
        long readAfter = 0;
        bool inputUIEnabled = false;
        try
        {
            while (!cancel.IsCancellationRequested)
            {
                if (Environment.TickCount64 >= readAfter)
                {
                    var current = ReadSettings();
                    Volatile.Write(ref settings, current);
                    inputUIEnabled = current.Enabled && await ReadInputUIEnabledAsync(cancel);
                    readAfter = Environment.TickCount64 + 1000;
                }

                bool activity = Interlocked.Exchange(ref pendingActivity, 0) != 0;
                bool linked = Volatile.Read(ref overlayClients) > 0 && settings.Enabled && inputUIEnabled;
                Volatile.Write(ref state, linked ? await SyncAsync(activity, cancel) : new());
                await Task.Delay(linked ? 75 : 150, cancel);
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        finally { http.Dispose(); }
    }

    async Task<InputUIState> SyncAsync(bool activity, CancellationToken cancel)
    {
        try
        {
            using var response = await http.PostAsync(activity ? "/flydigi-sync/activity" : "/flydigi-sync", null, cancel);
            if (response.IsSuccessStatusCode)
                return JsonSerializer.Deserialize<InputUIState>(await response.Content.ReadAsStringAsync(cancel), Json) ?? new();
        }
        catch (Exception error) when (error is IOException or HttpRequestException or JsonException ||
            (error is OperationCanceledException && !cancel.IsCancellationRequested)) { }
        return new();
    }

    static LinkSettings ReadSettings()
    {
        try { return JsonSerializer.Deserialize<LinkSettings>(File.ReadAllText(SettingsPath), Json) ?? new(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    async Task<bool> ReadInputUIEnabledAsync(CancellationToken cancel)
    {
        try
        {
            using var response = await http.GetAsync("/config", cancel);
            if (!response.IsSuccessStatusCode) return false;
            using var config = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancel));
            return config.RootElement.ValueKind == JsonValueKind.Object &&
                config.RootElement.TryGetProperty("FlydigiOBSlink Integration", out var enabled) &&
                enabled.ValueKind == JsonValueKind.True;
        }
        catch (Exception error) when (error is IOException or HttpRequestException or JsonException ||
            (error is OperationCanceledException && !cancel.IsCancellationRequested)) { return false; }
    }
}
