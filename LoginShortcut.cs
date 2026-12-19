using System.Runtime.InteropServices;
using Microsoft.Win32;
sealed class LoginShortcut
{
    readonly string path, exe;
    public LoginShortcut(string directory = null, string target = null)
    {
        path = Path.Combine(directory ?? Environment.GetFolderPath(Environment.SpecialFolder.Startup), "CodexStrip.lnk");
        exe = target ?? Environment.ProcessPath;
    }
    public bool Blocked()
    {
        var bytes = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder", "CodexStrip.lnk", null) as byte[];
        return bytes is { Length: > 0 } && bytes[0] is 3 or 7;
    }
    public bool Enabled() => File.Exists(path) && Access(false);
    bool Access(bool create)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
        try
        {
            dynamic link = shell.CreateShortcut(path);
            try
            {
                if (create)
                {
                    link.TargetPath = exe; link.WorkingDirectory = Path.GetDirectoryName(exe); link.Save();
                }
                return string.Equals((string)link.TargetPath, exe, StringComparison.OrdinalIgnoreCase);
            }
            finally { Marshal.ReleaseComObject(link); }
        }
        finally { Marshal.ReleaseComObject(shell); }
    }
    public void Toggle()
    {
        if (File.Exists(path))
        {
            if (!Enabled()) throw new IOException("启动目录中已有同名快捷方式，指向其他程序。");
            File.Delete(path);
        }
        else
        {
            Access(true);
            if (!Enabled()) throw new IOException("启动快捷方式创建失败。");
        }
    }
}
