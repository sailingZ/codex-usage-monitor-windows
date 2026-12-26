using System.Diagnostics;
using System.Text.Json;
record QuotaSnapshot(DateTimeOffset At, string Five, string Week, long Reset, long WeekReset)
{
    public static async Task<QuotaSnapshot> Fetch()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenAI", "Codex", "bin");
        string exe = Directory.Exists(root) ? Directory.EnumerateFiles(root, "codex.exe", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault() : null;
        if (exe == null) throw new FileNotFoundException();
        using var proc = new Process
        {
            StartInfo = new ProcessStartInfo(exe, "app-server")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            }
        };
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        proc.Start(); proc.BeginErrorReadLine();
        try
        {
            var writer = proc.StandardInput; writer.AutoFlush = true;
            await writer.WriteLineAsync("""{"id":1,"method":"initialize","params":{"clientInfo":{"name":"codexstrip","title":"CodexStrip","version":"1.3.1"}}}""");
            while (await proc.StandardOutput.ReadLineAsync(timeout.Token) is string line)
            {
                using var doc = JsonDocument.Parse(line); var msg = doc.RootElement;
                if (!msg.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.Number) continue;
                var result = msg.GetProperty("result");
                if (id.GetInt32() == 1)
                {
                    await writer.WriteLineAsync("""{"method":"initialized","params":{}}""");
                    await writer.WriteLineAsync("""{"id":2,"method":"account/rateLimits/read","params":{}}""");
                }
                else if (id.GetInt32() == 2)
                {
                    var q = result.TryGetProperty("rateLimitsByLimitId", out var map) && map.ValueKind == JsonValueKind.Object && map.TryGetProperty("codex", out var codex) ? codex : result.GetProperty("rateLimits");
                    return Parse(q, DateTimeOffset.UtcNow);
                }
            }
            throw new IOException();
        }
        finally
        {
            try { proc.StandardInput.Close(); } catch { }
            if (!proc.WaitForExit(1000)) proc.Kill(true);
        }
    }
    internal static QuotaSnapshot Parse(JsonElement q, DateTimeOffset at)
    {
        (string, long) ReadWindow(string key, int length)
        {
            if (!q.TryGetProperty(key, out var w) || w.ValueKind != JsonValueKind.Object) return ("--", 0);
            if (w.TryGetProperty("windowDurationMins", out var span) && span.ValueKind == JsonValueKind.Number && span.GetInt32() != length) return ("--", 0);
            long reset = w.TryGetProperty("resetsAt", out var t) && t.ValueKind == JsonValueKind.Number ? t.GetInt64() : 0;
            if (reset > 0 && reset <= at.ToUnixTimeSeconds()) return ("--", 0);
            return ($"{Math.Clamp(100 - w.GetProperty("usedPercent").GetDouble(), 0, 100):0}%", reset);
        }
        var f = ReadWindow("primary", 300); var w = ReadWindow("secondary", 10080);
        if (f.Item1 == "--" && w.Item1 == "--") w = ReadWindow("primary", 10080);
        if (f.Item1 == "--" && w.Item1 == "--") throw new InvalidDataException();
        return new(at, f.Item1, w.Item1, f.Item2, w.Item2);
    }
}
