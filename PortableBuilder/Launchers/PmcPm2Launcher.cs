using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

internal static class PmcPm2Launcher
{
    private const string Section = "美少女夢工場２";

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (args.Length > 1 || (args.Length == 1 && args[0] != "--settings"))
                throw new ArgumentException("不支援的啟動參數。");

            using (var mutex = new Mutex(false, @"Local\PMC123-PM2"))
            {
                bool acquired;
                try { acquired = mutex.WaitOne(0); }
                catch (AbandonedMutexException) { acquired = true; }

                if (!acquired)
                    throw new InvalidOperationException("第二代或環境設定已經開啟。");

                try { Launch(args.Length == 1); }
                finally { mutex.ReleaseMutex(); }
            }
            return 0;
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message, "美少女夢工場２", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    private static void Launch(bool settings)
    {
        string game = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        string executable = settings ? "cfgpm2.exe" : "pm2win.exe";
        string target = Path.Combine(game, executable);
#if PM2_LARGE_WINDOW
        const string RuntimeFolder = ".winevdm-large";
#else
        const string RuntimeFolder = ".winevdm";
#endif
        string runtime = Path.Combine(game, RuntimeFolder);
        string emulator = Path.Combine(runtime, "otvdmw.exe");
        if (!File.Exists(target))
            throw new FileNotFoundException("請將啟動器放在第二代的完整安裝資料夾。", target);
        if (!File.Exists(emulator))
            throw new FileNotFoundException("找不到安裝資料夾內的 winevdm 0.9.0。", emulator);

        foreach (string folder in new[] { "Data", "Mdata", "Bgm", "Voice" })
        {
            if (!Directory.Exists(Path.Combine(game, folder)))
                throw new DirectoryNotFoundException("缺少第二代資料夾：" + folder);
        }

        // Keep the original Win16 executable. CDROM is a short prefix, not a full path field.
        // An empty prefix produces BGM\... and VOICE\...; the child resolves them under this copy.
        string gameForWin16 = GetCompatibleGamePath(game);
        string profile = Path.Combine(runtime, @"WINDOWS\PM2.INI");
        UpdateProfile(profile, gameForWin16 + @"\");
        var start = new ProcessStartInfo(emulator, "\"" + Path.Combine(gameForWin16, executable) + "\"")
        {
            WorkingDirectory = gameForWin16,
            UseShellExecute = false
        };
        start.EnvironmentVariables["PATH"] = gameForWin16 + ";" + start.EnvironmentVariables["PATH"];
        using (Process child = Process.Start(start)) { child.WaitForExit(); }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetShortPathName(string path, StringBuilder shortPath, int capacity);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool MoveFileEx(string source, string destination, uint flags);

    private static string GetCompatibleGamePath(string game)
    {
        var buffer = new StringBuilder(1024);
        uint length = GetShortPathName(game, buffer, buffer.Capacity);
        string selected = length > 0 && length < buffer.Capacity ? buffer.ToString() : game;
        // Prefer a short, ASCII-only Win16 alias; don't silently corrupt a legacy filename.
        // Leave room for resource subpaths in the legacy Win16 buffers.
        if (selected.Length > 85 || selected.IndexOf(';') >= 0 ||
            !Array.TrueForAll(selected.ToCharArray(), delegate(char c) { return c >= 32 && c <= 126; }))
            throw new InvalidOperationException("第二代需要較短的英數資料夾路徑，或 Windows 可用的短檔名。請把整個隨身版移到較短的英數路徑再試。");
        return selected;
    }


    private static void UpdateProfile(string profile, string gameDirectory)
    {
        Encoding big5 = Encoding.GetEncoding(950, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        string directory = Path.GetDirectoryName(profile);
        Directory.CreateDirectory(directory);
        string contents = File.Exists(profile)
            ? File.ReadAllText(profile, big5)
            : "[" + Section + "]\r\nsound=1\r\nvoice=1\r\nspeed=2\r\n";

        string pattern = @"(?im)^\[" + Regex.Escape(Section) + @"\][ \t]*\r?$";
        Match section = Regex.Match(contents, pattern);
        if (!section.Success)
            throw new InvalidDataException("winevdm 的 PM2.INI 缺少第二代設定區段。");

        int start = contents.IndexOf('\n', section.Index + section.Length);
        if (start < 0) { contents += "\r\n"; start = contents.Length - 1; }
        start++;
        Match next = new Regex(@"(?m)^\[").Match(contents, start);
        int end = next.Success ? next.Index : contents.Length;
        string body = contents.Substring(start, end - start);
        body = SetValue(body, "CDROM", "");
        body = SetValue(body, "PATH", gameDirectory);
        string updated = contents.Substring(0, start) + body + contents.Substring(end);
        if (updated == contents) return;

        string temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllText(temporary, updated, big5);
            const uint replaceExisting = 0x1;
            if (!MoveFileEx(temporary, profile, replaceExisting))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        finally { File.Delete(temporary); }
    }

    private static string SetValue(string body, string name, string value)
    {
        string entry = name + "=" + value;
        string pattern = @"(?im)^[ \t]*" + name + @"[ \t]*=[^\r\n]*";
        if (Regex.IsMatch(body, pattern))
            return Regex.Replace(body, pattern, delegate { return entry; });
        return body.TrimEnd('\r', '\n') + "\r\n" + entry + "\r\n";
    }
}
