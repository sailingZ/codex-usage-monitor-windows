using System.Text.Json;

record DailyUsage(DateTime Day, long Reset, int Used, int Total, bool Partial)
{
    static readonly string FileName = Path.Combine(AppContext.BaseDirectory, "daily-usage.json");
    static DailyUsage current = Load();
    static DailyUsage Load()
    {
        try { return JsonSerializer.Deserialize<DailyUsage>(File.ReadAllText(FileName)); }
        catch { return null; }
    }

    internal static DailyUsage Advance(DailyUsage last, DateTime day, long reset, int used)
    {
        bool fresh = DateTimeOffset.FromUnixTimeSeconds(reset).LocalDateTime.AddDays(-7) >= day;
        if (last == null || last.Day < day.AddDays(-1))
            return new(day, reset, used, fresh ? used : 0, !fresh);
        if (last.Reset != reset)
        {
            bool rollover = last.Reset <= reset - 604800 + 60;
            int carry = rollover && last.Day == day ? last.Total : 0;
            return new(day, reset, used, carry + (fresh ? used : 0), !fresh || (carry > 0 && last.Partial));
        }
        int before = last.Day == day ? last.Total : 0;
        return new(day, reset, used, before + Math.Max(0, used - last.Used), last.Day == day && last.Partial);
    }

    internal static (int Percent,string Hint) Read(string remaining,long reset,DateTimeOffset at)
    {
        var day = DateTime.Today;
        if (reset <= DateTimeOffset.UtcNow.ToUnixTimeSeconds() || !int.TryParse(remaining.TrimEnd('%'), out int left))
            return (-1, "今日额度暂不可用");
        if (at.LocalDateTime.Date < day) return (0, "今日暂无新记录");
        var next = Advance(current, day, reset, 100-left);
        if (next != current)
        {
            try {
                File.WriteAllText(FileName+".tmp",JsonSerializer.Serialize(next));
                File.Move(FileName+".tmp",FileName,true);
            } catch (IOException) {} catch (UnauthorizedAccessException) {}
            current = next;
        }
        int pct = next.Total * 7;
        return (pct, $"今日预算已用约 {pct}%（每周额度的 1/7）" + (next.Partial ? " · 从首次记录起" : ""));
    }
}
