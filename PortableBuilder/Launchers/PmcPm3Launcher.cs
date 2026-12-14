using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

internal static class PmcPm3Launcher
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (args.Length > 1 || (args.Length == 1 && args[0] != "--intro" && args[0] != "--skip-intro"))
                throw new ArgumentException("不支援的啟動參數。預設播放完整開場；如需跳過，請使用 --skip-intro。");

            bool intro = args.Length == 0 || args[0] == "--intro";
            using (StartGame(intro, ".pm3-compat")) { }
            return 0;
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message, "美少女夢工場～夢幻妖精～",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    internal static Process StartGame(bool intro, string compatibilityFolder)
    {
        if (Process.GetProcessesByName("PM3WIN").Length != 0 ||
            Process.GetProcessesByName("PM3WIN-4K").Length != 0 ||
            Process.GetProcessesByName("PM3WIN-Quick").Length != 0)
        {
            throw new InvalidOperationException("請先關閉執行中的第三代，再啟動遊戲。");
        }

        string game = AppDomain.CurrentDomain.BaseDirectory;
        string executable = intro ? "PM3WIN-4K.exe" : "PM3WIN-Quick.exe";
        string compatibleGame = Path.Combine(game, compatibilityFolder, executable);
        if (intro && !File.Exists(Path.Combine(game, @"MOVIE\PM3OP.AVI")))
            throw new FileNotFoundException(@"找不到原版開場影片 MOVIE\PM3OP.AVI。請用原版光碟或映像重新建立，或加 --skip-intro 直接進入標題。");
        if (!File.Exists(compatibleGame))
            throw new FileNotFoundException("請先執行 Start-PM3-4K.ps1 建立相容版。");

        using (var options = Registry.CurrentUser.CreateSubKey(@"Software\NINELIVES\Princess Maker3JP\1.0"))
        {
            foreach (string name in new[] { "BGM", "Sound", "Talk" })
            {
                object value = options.GetValue(name);
                if (!Equals(value, 0) && !Equals(value, 1))
                    options.SetValue(name, 1, RegistryValueKind.DWord);
            }
        }

        var launch = new ProcessStartInfo(compatibleGame)
        {
            WorkingDirectory = game,
            UseShellExecute = false
        };
        launch.EnvironmentVariables["__COMPAT_LAYER"] = "16BITCOLOR";
        return Process.Start(launch);
    }
}
