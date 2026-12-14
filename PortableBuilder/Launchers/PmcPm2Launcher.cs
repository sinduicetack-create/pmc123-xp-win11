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

        // PM2 reads CDROM as a drive letter. Map the installed files for this session.
        string media = MapFolder(game);
        try
        {
            string mappedRoot = media + "\\";
            string profile = Path.Combine(runtime, @"WINDOWS\PM2.INI");
            UpdateProfile(profile, mappedRoot);
            string mappedTarget = Path.Combine(mappedRoot, executable);
            string mappedEmulator = Path.Combine(mappedRoot, RuntimeFolder, "otvdmw.exe");
            using (Process child = Process.Start(new ProcessStartInfo(mappedEmulator, "\"" + mappedTarget + "\"")
            {
                WorkingDirectory = mappedRoot,
                UseShellExecute = false
            }))
            {
                child.WaitForExit();
            }
        }
        finally
        {
            const uint removeExactLocalMapping = 0x2 | 0x4 | 0x8;
            DefineDosDevice(removeExactLocalMapping, media, game);
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool DefineDosDevice(uint flags, string device, string path);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint QueryDosDevice(string device, StringBuilder target, int capacity);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool MoveFileEx(string source, string destination, uint flags);

    private static string MapFolder(string game)
    {
        const uint noBroadcast = 0x8;
        const int fileNotFound = 2;
        var buffer = new StringBuilder(2048);
        for (char letter = 'Z'; letter >= 'D'; letter--)
        {
            string name = letter + ":";
            if (QueryDosDevice(name, buffer, buffer.Capacity) != 0 ||
                Marshal.GetLastWin32Error() != fileNotFound)
                continue;

            if (DefineDosDevice(noBroadcast, name, game))
                return name;
        }
        throw new IOException("無法為第二代的本機資料配置暫時磁碟代號。");
    }

    private static void UpdateProfile(string profile, string media)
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
        body = SetValue(body, "CDROM", media);
        body = SetValue(body, "PATH", media);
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
