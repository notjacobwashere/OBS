using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using FlydigiKeyMapper;

using var singleton = new Mutex(true, @"Local\FlydigiObsLink", out bool first);
if (!first) return;

using var link = new ObsButtonLink();
var mapper = new MapperIndicators();
while (true)
{
    link.Update(mapper.Read());
    await Task.Delay(12);
}

sealed class MapperIndicators
{
    static readonly Dictionary<string, string> Codes = new(StringComparer.Ordinal)
    {
        ["C"] = "V:10", ["Z"] = "V:11",
        ["LM"] = "V:16", ["RM"] = "V:17",
        ["M1"] = "V:12", ["M2"] = "V:13"
    };

    readonly StringBuilder text = new(80);
    Dictionary<nint, string> indicators = new();
    uint processId;
    long nextSearch;

    public string[] Read()
    {
        long now = Environment.TickCount64;
        if (now >= nextSearch)
        {
            Discover();
            nextSearch = now + (indicators.Count == Codes.Count ? 3000 : 750);
        }
        foreach (var (window, code) in indicators)
        {
            GetWindowThreadProcessId(window, out uint owner);
            if (owner != processId) continue;
            if (GetText(window) == "●  Pressed") return [code];
        }
        return [];
    }

    void Discover()
    {
        var next = new Dictionary<nint, string>();
        uint found = 0;
        var processes = Process.GetProcessesByName("FlydigiKeyMapper");
        try
        {
            var candidates = processes.Select(process => (uint)process.Id).ToHashSet();
            if (candidates.Count != 0)
            {
                EnumWindows((window, _) =>
                {
                    GetWindowThreadProcessId(window, out uint owner);
                    if (!candidates.Contains(owner) || GetText(window) != "Flydigi Key Mapper") return true;
                    var rows = new Dictionary<nint, string>();
                    var statuses = new Dictionary<nint, nint>();
                    EnumChildWindows(window, (child, _) =>
                    {
                        string label = GetText(child);
                        if (Codes.TryGetValue(label, out string? code)) rows[GetParent(child)] = code;
                        else if (label is "○  Ready" or "●  Pressed") statuses[GetParent(child)] = child;
                        return true;
                    }, 0);
                    foreach (var (row, code) in rows)
                        if (statuses.TryGetValue(row, out nint status)) next[status] = code;
                    found = owner;
                    return false;
                }, 0);
            }
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
        indicators = next;
        processId = found;
    }

    string GetText(nint window)
    {
        text.Clear();
        return SendMessageTimeout(window, 0x000D, (nuint)text.Capacity, text, 0x0002, 15, out _) != 0
            ? text.ToString()
            : "";
    }

    delegate bool WindowCallback(nint window, nint context);
    [DllImport("user32.dll")] static extern bool EnumWindows(WindowCallback callback, nint context);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(nint window, WindowCallback callback, nint context);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll")] static extern nint GetParent(nint window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern nint SendMessageTimeout(nint window, uint message, nuint bufferSize,
        StringBuilder buffer, uint flags, uint timeout, out nuint result);
}
