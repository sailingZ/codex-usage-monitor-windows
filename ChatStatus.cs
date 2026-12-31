using System.Runtime.InteropServices;
using System.Text.Json;

static partial class History
{
    internal static string RouteId(string value)
    {
        using var doc = JsonDocument.Parse(value);
        var route = doc.RootElement;
        if (route.ValueKind == JsonValueKind.Object && !route.TryGetProperty("route", out route)) return "";
        if (route.ValueKind != JsonValueKind.String) return "";
        var parts = route.GetString().Split('?', '#')[0].Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 && parts[0] == "local" && Guid.TryParseExact(parts[1],"D",out var id)
            ? id.ToString("D") : "";
    }

    internal static string ActiveThread(string root, IEnumerable<ChatRow> rows)
    {
        var matches = new HashSet<string>();
        try {
            Query(Path.Combine(root,"..",".codex-global-state.sqlite"),
                "SELECT value FROM settings WHERE key='desktop-last-route-v1'", f => {
                    try {
                        var id = RouteId(f(0));
                        if (id != "" && rows.Any(row => row.Id == id)) matches.Add(id);
                    } catch (JsonException) {}
                });
        } catch (Exception) { return ""; }
        return matches.Count == 1 ? matches.First() : "";
    }

    static void Query(string path, string sql, Action<Func<int,string>> row)
    {
        IntPtr db = 0, st = 0;
        try {
            if (sqlite3_open_v2(Path.GetFullPath(path),out db,1,0)!=0 ||
                sqlite3_prepare_v2(db,sql,-1,out st,0)!=0) return;
            string Field(int n) => Marshal.PtrToStringUTF8(sqlite3_column_text(st,n)) ?? "";
            while (sqlite3_step(st)==100) row(Field);
        } finally {
            if (st!=0) sqlite3_finalize(st);
            if (db!=0) sqlite3_close(db);
        }
    }

    internal static List<ChatRow> Prioritize(string root,List<ChatRow> snapshot)
    {
        var home = Path.GetFullPath(Path.Combine(root,".."));
        var index = Path.Combine(home,"state_5.sqlite");
        var rows = Load(index) ?? snapshot;
        var eligible = rows.Select(r=>r.Id).ToHashSet();
        var paths = new Dictionary<string,string>();
        var unread = new HashSet<string>();
        Query(index,"SELECT id,rollout_path FROM threads WHERE archived=0 AND updated_at >= strftime('%s','now')-604800",
            f=> { if(eligible.Contains(f(0))) paths[f(0)] = f(1); });
        Query(index,"SELECT thread_id FROM thread_read_receipts WHERE first_unread_turn IS NOT NULL AND first_unread_turn<>''",
            f=>unread.Add(f(0)));
        Query(Path.Combine(home,".codex-global-state.sqlite"),"SELECT value FROM settings WHERE key='electron-thread-read-state-v1'",f=>{
            try {
                using var doc=JsonDocument.Parse(f(0));
                foreach(var account in doc.RootElement.GetProperty("unreadByIdentity").EnumerateObject())
                    foreach(var host in account.Value.EnumerateObject())
                        if(host.Name.StartsWith("local:"))
                            foreach(var id in host.Value.EnumerateArray()) unread.Add(id.GetString());
            } catch(JsonException) {} catch(InvalidOperationException) {} catch(KeyNotFoundException) {}
        });
        var states = new Dictionary<string,ChatState>();
        Query(Path.Combine(home,"thread_history_1.sqlite"),"""
            SELECT thread_id,status,started_at,completed_at FROM thread_turns t
            WHERE started_at >= strftime('%s','now')-604800
              AND NOT EXISTS (SELECT 1 FROM thread_turns newer WHERE newer.thread_id=t.thread_id
                              AND newer.rollout_ordinal>t.rollout_ordinal)
            """, f=>{
            string id=f(0), status=f(1);
            if (!eligible.Contains(id)) return;
            if (status=="completed" && unread.Contains(id)) states[id]=ChatState.Unread;
            if (status!="inProgress" || !paths.TryGetValue(id,out var path)) return;
            if (!Path.GetFullPath(path).Replace(@"\\?\","").StartsWith(Path.GetFullPath(root).TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase)) return;
            states[id]=Inspect(path);
        });
        return rows.Select(r=>r with {State=states.GetValueOrDefault(r.Id,ChatState.Normal)}).OrderBy(r=>r.State).ToList();
    }

    static ChatState Inspect(string path)
    {
        try {
            if(File.GetLastWriteTimeUtc(path)<DateTime.UtcNow.AddHours(-24)) return ChatState.Normal;
            using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            file.Position=Math.Max(0,file.Length-524288);
            using var reader=new StreamReader(file);
            if(file.Position>0) reader.ReadLine();
            return Pending(reader) ? ChatState.Attention : ChatState.Running;
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        return ChatState.Running;
    }

    internal static bool Pending(TextReader reader)
    {
        bool question=false;
        var pending=new HashSet<string>();
        while(reader.ReadLine() is string line)
        {
            if (!question && pending.Count==0 && !line.Contains("request_user_input") && !line.Contains("request_permissions") &&
                !line.Contains("approval_request") && !line.Contains("elicitation_request") && !line.Contains("requestApproval")) continue;
            try {
                using var doc=JsonDocument.Parse(line);
                var p=doc.RootElement.GetProperty("payload");
                string Field(string key)=>p.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString():"";
                var type=Field("type");
                var id=Field("call_id"); if(id=="") id=Field("id");
                if(type is "task_started" or "task_complete" or "turn_aborted") { pending.Clear(); question=false; }
                else if(type=="user_message" || type=="message" && Field("role")=="user") question=false;
                else if(type=="function_call" && Field("name")=="request_user_input_async") question=true;
                else if(type=="function_call" && Field("name") is "request_user_input" or "request_permissions"
                        || type is "exec_approval_request" or "apply_patch_approval_request" or "elicitation_request" or "request_user_input" or "request_permissions"
                        || Field("method").EndsWith("/requestApproval")) pending.Add(id);
                else if(type is "function_call_output" or "exec_command_begin" or "exec_command_end" or "patch_apply_begin" or "patch_apply_end"
                        or "approval_response" or "elicitation_response" or "user_input_response" or "request_permissions_response") pending.Remove(id);
            } catch(JsonException) {} catch(KeyNotFoundException) {} catch(InvalidOperationException) {}
        }
        return pending.Count>0 || question;
    }
}
