using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

internal static class PmcPm1Launcher
{
    private const string OriginalHash =
        "54F85D9EA0A3F4A5B5BE28AE0095E895F085F68E4E4475B2D3C29E0C3CAE43E9";

    [STAThread]
    private static int Main()
    {
        try
        {
            string game = AppDomain.CurrentDomain.BaseDirectory;
            foreach (string file in new[] { @"Data\swf.fls", @"Snd\pm01.wav",
                @"Bgm\G63.wav", @"Bgm\G64.wav", @"Bgm\G65.wav", @"Bgm\G66.wav" })
            {
                if (!File.Exists(Path.Combine(game, file)))
                    throw new FileNotFoundException("缺少第一代的原版檔案：" + file);
            }
            Directory.CreateDirectory(Path.Combine(game, "Save"));

            byte[] program = PrepareLocalProgram(game);
            string localProgram = Path.Combine(game, "PMWin-local.exe");
            if (File.Exists(localProgram))
            {
                if (Hash(File.ReadAllBytes(localProgram)) != Hash(program))
                    throw new InvalidDataException("PMWin-local.exe 與此相容版不符。請先將該檔案移出 PM1 資料夾。");
            }
            else
            {
                string temporary = Path.Combine(game, Guid.NewGuid().ToString("N") + ".tmp");
                try
                {
                    File.WriteAllBytes(temporary, program);
                    File.Move(temporary, localProgram);
                }
                finally { File.Delete(temporary); }
            }

            using (Process.Start(new ProcessStartInfo(localProgram)
            {
                WorkingDirectory = game,
                UseShellExecute = false
            })) { }
            return 0;
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message, "美少女夢工場", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    internal static byte[] PrepareLocalProgram(string game)
    {
        byte[] program = File.ReadAllBytes(Path.Combine(game, "PMWin.exe"));
        if (Hash(program) != OriginalHash)
            throw new InvalidDataException("此啟動器適用於精訊 XP 合輯的第一代 PMWin.exe。原版檔案驗證未通過。");

        // The original lookup returns a drive letter. Use "." as the base
        // and keep the original file checks with paths under the working directory.
        Replace(program, 0x2DAE9, new byte[] { 0xE8, 0x12, 0x04, 0x00, 0x00 },
            new byte[] { 0xB8, 0x2E, 0x00, 0x00, 0x00 });
        ReplacePath(program, 0x85BD0,  @"%s:\PMWin\Data\swf.fls", @"%s\Data\swf.fls");
        ReplacePath(program, 0x85BEC,  @"%s:\bgm\g%d.wav", @"%s\Bgm\g%d.wav");

        return program;
    }

    private static string Hash(byte[] bytes)
    {
        using (SHA256 sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
    }

    private static void ReplacePath(byte[] program, int offset, string original, string replacement)
    {
        byte[] expected = Encoding.ASCII.GetBytes(original + "\0");
        byte[] padded = new byte[expected.Length];
        Encoding.ASCII.GetBytes(replacement).CopyTo(padded, 0);
        Replace(program, offset, expected, padded);
    }

    private static void Replace(byte[] program, int offset, byte[] expected, byte[] replacement)
    {
        for (int i = 0; i < expected.Length; i++)
        {
            if (program[offset + i] != expected[i])
                throw new InvalidDataException("第一代程式的光碟讀取位置驗證未通過。");
        }
        Buffer.BlockCopy(replacement, 0, program, offset, replacement.Length);
    }
}
