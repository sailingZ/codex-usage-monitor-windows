using System.Text;
using System.Text.Json;

static class SessionData
{
    static Dictionary<string, string> Titles(string root)
    {
        var result = new Dictionary<string, string>();
        try
        {
            using var file = File.Open(Path.Combine(root, "..", "session_index.jsonl"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(file);
            while (sr.ReadLine() is string line)
            {
                try
                {
                    using var doc = JsonDocument.Parse(line); var row = doc.RootElement;
                    if (row.TryGetProperty("id", out var id) && row.TryGetProperty("thread_name", out var name) && !string.IsNullOrWhiteSpace(name.GetString())) result[id.GetString()] = name.GetString().ReplaceLineEndings(" ");
                }
                catch (JsonException) { }
            }
        }
        catch (IOException) { }
        return result;
    }
    static long ResetTime(JsonElement q, string key, int duration)
    {
        if (!q.TryGetProperty(key, out var w) || w.ValueKind != JsonValueKind.Object) return 0;
        if (w.TryGetProperty("window_minutes", out var length) && length.ValueKind == JsonValueKind.Number && length.GetInt32() != duration) return 0;
        return w.TryGetProperty("resets_at", out var r) && r.ValueKind == JsonValueKind.Number && r.TryGetInt64(out long t) ? t : 0;
    }
    static string Quota(JsonElement q, string k)
    {
        if (!q.TryGetProperty(k, out var x) || x.ValueKind != JsonValueKind.Object || !x.TryGetProperty("used_percent", out var u) || u.ValueKind != JsonValueKind.Number) return "--";
        if (x.TryGetProperty("resets_at", out var e) && e.ValueKind == JsonValueKind.Number && e.GetInt64() <= DateTimeOffset.UtcNow.ToUnixTimeSeconds()) return "--";
        return $"{Math.Clamp(100 - u.GetDouble(), 0, 100):0}%";
    }
    static bool IsUserLog(FileInfo file, string id)
    {
        // The title index also contains named guardian reviews and child agents.
        try
        {
            using var stream = file.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            using var doc = JsonDocument.Parse(reader.ReadLine() ?? "{}");
            var item = doc.RootElement;
            if (item.GetProperty("type").GetString() != "session_meta") return false;
            var meta = item.GetProperty("payload");
            if (meta.GetProperty("id").GetString() != id) return false;
            var source = meta.GetProperty("source");
            if (source.ValueKind != JsonValueKind.String || source.GetString() is not ("cli" or "vscode" or "appServer")) return false;
            if (meta.TryGetProperty("thread_source", out var type) && type.ValueKind != JsonValueKind.Null &&
                (type.ValueKind != JsonValueKind.String || type.GetString() != "user")) return false;
            return !new[] { "agent_role", "attached_thread_parent_id", "parent_thread_id" }
                .Any(k => meta.TryGetProperty(k, out var val) && val.ValueKind != JsonValueKind.Null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return false;
        }
    }

    // A Windows writer may keep LastWriteTime unchanged until it closes the log.
    static DateTime RecentActivity(FileInfo file)
    {
        DateTime? last = null;
        try
        {
            using var fs = file.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            foreach (var line in Tail(fs))
            {
                if (last.HasValue && fs.Length - fs.Position > 2 * 1024 * 1024) break;
                if (!line.Contains("\"task_started\"") && !line.Contains("\"user_message\"") &&
                    (last.HasValue || !line.Contains("\"token_count\""))) continue;
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    var item = doc.RootElement;
                    if (item.GetProperty("type").GetString() != "event_msg") continue;
                    var date = item.GetProperty("timestamp").GetDateTimeOffset().LocalDateTime;
                    if (item.GetProperty("payload").GetProperty("type").GetString() is "task_started" or "user_message") return date;
                    last ??= date;
                }
                catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or InvalidOperationException) {}
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {}
        return last ?? file.LastWriteTime;
    }

    static List<ChatRow> Fallback(string root, Dictionary<string, FileInfo> files)
    {
        var titles = Titles(root);
        return files.Where(pair => IsUserLog(pair.Value, pair.Key))
            .Select(pair => (Id: pair.Key, At: RecentActivity(pair.Value)))
            .OrderByDescending(item => item.At)
            .Select(item => new ChatRow(item.Id, titles.GetValueOrDefault(item.Id, "对话 " + item.Id[^6..]),
                item.At.ToString(item.At.Date == DateTime.Today ? "HH:mm" : "MM/dd"))).ToList();
    }

    // Scan in blocks so a large screenshot after the last usage event does not hide it.
    // Retain only the start of oversized records, enough to detect a compaction boundary.
    static IEnumerable<string> Tail(FileStream stream)
    {
        const int size = 65536;
        var bytes = new byte[size];
        long pos = stream.Length;
        string carry = "";
        while (pos > 0)
        {
            int length = (int)Math.Min(pos, size);
            pos -= length;
            stream.Position = pos;
            stream.ReadExactly(bytes, 0, length);
            string[] lines = Encoding.UTF8.GetString(bytes, 0, length).Split('\n');
            lines[^1] += carry;
            for (int i = lines.Length - 1; i > 0; i--) yield return lines[i];
            carry = lines[0].Length > size ? lines[0][..size] : lines[0];
        }
        yield return carry;
    }

    static bool IsCompaction(string line)
    {
        if (!line.Contains("\"compacted\"") && !line.Contains("\"context_compacted\"")) return false;
        // Read only the envelope. Retained history in a compacted record can be many MB.
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(line), isFinalBlock: false, state: default);
        while (reader.Read())
        {
            if (reader.CurrentDepth != 1 || reader.TokenType != JsonTokenType.PropertyName) continue;
            if (!reader.ValueTextEquals("type")) continue;
            if (!reader.Read() || reader.TokenType != JsonTokenType.String) return false;
            return reader.ValueTextEquals("compacted") ||
                (reader.ValueTextEquals("event_msg") && line.Contains("\"context_compacted\""));
        }
        return false;
    }

    internal static string Context(JsonElement info)
    {
        if (!info.TryGetProperty("model_context_window", out var window) || window.ValueKind != JsonValueKind.Number ||
            !window.TryGetInt64(out var capacity) || capacity <= 0 ||
            !info.TryGetProperty("last_token_usage", out var usage) || usage.ValueKind != JsonValueKind.Object) return "--";
        long Count(string key) => usage.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number &&
            v.TryGetInt64(out long n) && n > 0 ? n : 0;
        // The first post-compaction sample can have zero input but a valid total.
        var used = Count("total_tokens");
        if (used == 0 && Count("input_tokens") > 0) used = Count("input_tokens") + Count("output_tokens");
        return used > 0 ? $"{Math.Clamp((double)used / capacity, 0, 1):0%}" : "--";
    }

    internal static (string[] Values, string Id, List<ChatRow> Chats, long Reset, long WeekReset, DateTimeOffset Latest) Read(string root, string selected)
    {
        var files = new Dictionary<string, FileInfo>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(root))
        {
            foreach (var file in new DirectoryInfo(root).EnumerateFiles("rollout-*.jsonl", SearchOption.AllDirectories)
                         .OrderByDescending(f => f.LastWriteTimeUtc))
            {
                var stem = Path.GetFileNameWithoutExtension(file.Name);
                if (stem.Length >= 36 && Guid.TryParseExact(stem[^36..], "D", out var guid))
                    files.TryAdd(guid.ToString(), file);
            }
        }
        var choices = History.Load(Path.Combine(root, "..", "state_5.sqlite")) ?? Fallback(root, files);
        var allowed = choices.Select(c => c.Id).ToHashSet();
        var recent = choices.Take(3).Select(c => c.Id).ToHashSet();
        string id = selected != "" ? selected : History.ActiveThread(root, choices);
        if (id == "") id = choices.FirstOrDefault()?.Id ?? "";
        var v = new[] { "--", "--", "--" };
        long reset = 0, weekReset = 0;
        DateTimeOffset latest = DateTimeOffset.MinValue;
        foreach (var (key,f) in files)
        {
            if (!allowed.Contains(key)) continue;
            if (key != id && !recent.Contains(key) && new DateTimeOffset(f.LastWriteTimeUtc) < latest) continue;
            bool needContext = key == id;
            try
            {
                using var fs = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                foreach (var line in Tail(fs))
                {
                    try
                    {
                        if (IsCompaction(line)) break;
                        if (!line.Contains("\"token_count\"")) continue;
                        using var doc = JsonDocument.Parse(line);
                        var item = doc.RootElement;
                        if (item.GetProperty("type").GetString() != "event_msg") continue;
                        var p = item.GetProperty("payload");
                        if (p.GetProperty("type").GetString() != "token_count") continue;
                        var date = item.GetProperty("timestamp").GetDateTimeOffset();
                        if (needContext && p.TryGetProperty("info", out var i) && i.ValueKind == JsonValueKind.Object)
                        {
                            v[0] = Context(i);
                            needContext = false;
                        }
                        if (date > latest && p.TryGetProperty("rate_limits", out var q) && q.ValueKind == JsonValueKind.Object && (!q.TryGetProperty("limit_id", out var lid) || lid.GetString() == "codex"))
                        {
                            bool weekly = q.TryGetProperty("primary", out var main) && main.ValueKind == JsonValueKind.Object &&
                                main.TryGetProperty("window_minutes", out var minutes) && minutes.ValueKind == JsonValueKind.Number && minutes.GetInt32() == 10080;
                            var weekKey = weekly ? "primary" : "secondary";
                            reset = ResetTime(q, "primary", 300);
                            weekReset = ResetTime(q, weekKey, 10080);
                            v[1] = weekly ? "--" : Quota(q, "primary");
                            v[2] = Quota(q, weekKey);
                            latest = date;
                        }
                        if (!needContext && date <= latest) break;
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return (v, id, choices, reset, weekReset, latest);
    }
}
