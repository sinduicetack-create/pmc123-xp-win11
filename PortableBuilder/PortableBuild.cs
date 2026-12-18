using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

internal static partial class PortableBuild
{
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(true);
    private const string WineArchive = "otvdm-v0.9.0.zip";
    private const string DrawArchive = "DDrawCompat-v0.7.2.zip";

    internal static string Run(string firstIso, string thirdIso, string output, string repairFolder,
        Action<int, string> progress, Func<string, bool> confirmDiscSwap = null, bool midi = false)
    {
        output = Path.GetFullPath(output).TrimEnd(Path.DirectorySeparatorChar);
        string parent = Path.GetDirectoryName(output);
        if (String.IsNullOrEmpty(parent) || !Directory.Exists(parent))
            throw new IOException("請選擇已存在的輸出上層資料夾。");
        if (Directory.Exists(output) || File.Exists(output))
            throw new IOException("輸出位置已存在。請選擇新的資料夾名稱或其他位置。");

        string stage = Path.Combine(parent, ".PMC123-build-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try
        {
            string[] rows = ReadResourceText("files.tsv").Split(
                new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            var report = new StringBuilder();
            var missing = new List<string>();
            int shifted = 0;
            int supplied = 0;
            int count = 0;
            string drive = DiscSource.OpticalDrive(firstIso);
            bool swapDisc = drive != null && String.Equals(drive, DiscSource.OpticalDrive(thirdIso),
                StringComparison.OrdinalIgnoreCase);
            for (int disc = 1; disc <= 2; disc++)
            {
                bool disc12 = disc == 1;
                string expectedLabel = disc12 ? "PM1&2_v10" : "PM3xp_v.20";
                if (!disc12 && swapDisc)
                {
                    if (confirmDiscSwap == null)
                        throw new InvalidDataException("共用一台光碟機時，請從圖形介面建置以便換片。");
                    if (!confirmDiscSwap(drive))
                        throw new OperationCanceledException("已取消換片。");
                }

                progress(count * 82 / rows.Length, "開始驗證原版媒體 " + expectedLabel);
                using (var media = new DiscSource(disc12 ? firstIso : thirdIso))
                {
                    if (!media.Label.Equals(expectedLabel, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("請使用卷標為 " + expectedLabel +
                            " 的原版光碟或 ISO。目前讀到「" + media.Label + "」。");
                    report.AppendLine("媒體卷標 " + media.Label);
                    foreach (string row in rows)
                    {
                        if (row[0] != (disc12 ? '1' : '2'))
                            continue;
                        string[] columns = row.Split('\t');
                        string source = columns[1];
                        string dest = CombineRelative(stage, columns[2]);
                        long size = Int64.Parse(columns[3], CultureInfo.InvariantCulture);
                        string hash = columns[4];
                        string repairPath = (disc12 ? "Disc12/" : "Disc3/") + source;
                        try
                        {
                            if (media.Extract(source, dest, size, hash, disc12))
                            {
                                shifted++;
                                report.AppendLine("磁區偏移 +288 " + repairPath);
                            }
                        }
                        catch (InvalidDataException failure)
                        {
                            if (TryRepair(repairFolder, repairPath, dest, size, hash))
                            {
                                supplied++;
                                report.AppendLine("自備檔案補入 " + repairPath);
                            }
                            else
                            {
                                missing.Add(repairPath + "（" + failure.Message + "）");
                            }
                        }
                        count++;
                        if (count % 16 == 0 || count == rows.Length)
                            progress(count * 82 / rows.Length, "驗證並匯出 " + count + " / " + rows.Length);
                    }
                }
            }


            if (missing.Count != 0)
            {
                string details = String.Join(Environment.NewLine, missing.GetRange(0, Math.Min(8, missing.Count)));
                throw new InvalidDataException("有 " + missing.Count + " 個必要輸出未通過驗證。"
                    + Environment.NewLine + details + Environment.NewLine +
                    "另有 " + shifted + " 個輸出可從已知的磁區偏移讀回。" + Environment.NewLine +
                    "請改用能正常讀取的原片或 ISO，也可按上方路徑補入原版檔案。");
            }

            progress(84, "準備經 SHA-256 驗證的遊戲相容元件");
            PrepareRuntime(stage, progress);
            progress(96, "建立啟動器與三代開場相容版");
            WriteResource("Start-PM1.exe", Path.Combine(stage, "PM1", "Start-PM1.exe"));
            WriteResource("Start-PM2.exe", Path.Combine(stage, "PM2WIN", "Start-PM2.exe"));
            WriteResource("Start-PM3.exe", Path.Combine(stage, "PM3WIN", "Start-PM3.exe"));
            Directory.CreateDirectory(Path.Combine(stage, "PM1", "Save"));
            PrepareThirdGame(Path.Combine(stage, "PM3WIN"));
            PortableWindowBuild.Prepare(stage, WriteResource);
            string audio = Audio(stage,midi,progress);
            report.AppendLine(audio);
            WriteResource("guide.txt", Path.Combine(stage, "使用說明.txt"));

            report.Insert(0, "PMC123 隨身版建置結果" + Environment.NewLine +
                "通過驗證的輸出檔案 " + rows.Length + Environment.NewLine +
                "透過磁區偏移讀回 " + shifted + Environment.NewLine +
                "使用自備原版檔案補入 " + supplied + Environment.NewLine);
            File.WriteAllText(Path.Combine(stage, "build-report.txt"), report.ToString(), Utf8);
            Directory.Move(stage, output);
            progress(100, "完成。已驗證 " + rows.Length + " 個輸出檔案。");
            progress(100,audio);
            return output + Environment.NewLine + audio;
        }
        finally
        {
            // Only the unique directory created for this run is removed on failure.
            if (Directory.Exists(stage))
                Directory.Delete(stage, true);
        }
    }

    private static bool TryRepair(string root, string relative, string destination, long size, string hash)
    {
        if (String.IsNullOrWhiteSpace(root))
            return false;
        string file = CombineRelative(root, relative);
        if (!File.Exists(file))
            return false;
        Directory.CreateDirectory(Path.GetDirectoryName(destination));
        using (var original = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (original.Length != size)
                return false;
            using (var sha = SHA256.Create())
            {
                string actual = BitConverter.ToString(sha.ComputeHash(original)).Replace("-", "");
                if (!actual.Equals(hash, StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            original.Position = 0;
            using (var copy = new FileStream(destination, FileMode.Create, FileAccess.Write))
                original.CopyTo(copy);
        }
        return true;
    }

    private static void PrepareRuntime(string stage, Action<int, string> progress, Func<string, bool> confirmDiscSwap = null)
    {
        string directory = Path.Combine(stage, ".runtime-tmp");
        Directory.CreateDirectory(directory);
        string wine = Acquire(directory, WineArchive,
            "https://github.com/otya128/winevdm/releases/download/v0.9.0/",
            "842B11AED5FA81F3E1D4272E0EE7D37F1A5A8F936DE825309DDA672835E16FD4");
        ZipFile.ExtractToDirectory(wine, directory);
        Directory.Move(Path.Combine(directory, "otvdm-v0.9.0"), Path.Combine(stage, "PM2WIN", ".winevdm"));

        progress(91, "準備 DDrawCompat");
        string draw = Acquire(directory, DrawArchive,
            "https://github.com/narzoul/DDrawCompat/releases/download/v0.7.2/",
            "A932A4DCB2100552B6918FD4A3CC7DE138BB97448BBCA2A7051954993A397B39");
        string compat = Path.Combine(stage, "PM3WIN", ".pm3-compat");
        Directory.CreateDirectory(compat);
        using (var zip = ZipFile.OpenRead(draw))
        {
            ZipArchiveEntry dll = zip.GetEntry("ddraw.dll");
            if (dll == null)
                throw new InvalidDataException("DDrawCompat 壓縮檔缺少 ddraw.dll。");
            dll.ExtractToFile(Path.Combine(compat, "ddraw.dll"));
        }
        Directory.Delete(directory, true);
    }

    private static string Acquire(string temp, string name, string baseUrl, string expectedHash)
    {
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name);
        if (!File.Exists(path))
        {
            path = Path.Combine(temp, name);
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                using (var web = new WebClient())
                {
                    web.Headers[HttpRequestHeader.UserAgent] = "PMC123-PortableBuilder-Beta";
                    web.DownloadFile(new Uri(baseUrl + name), path);
                }
            }
            catch (WebException error)
            {
                throw new IOException("無法下載 " + name +
                    "。可將官方原始 ZIP 放在建置工具旁，再試一次。", error);
            }
        }
        using (var source = File.OpenRead(path))
        using (var sha = SHA256.Create())
        {
            if (BitConverter.ToString(sha.ComputeHash(source)).Replace("-", "") != expectedHash)
                throw new InvalidDataException(name + " 的 SHA-256 不符。請使用 Beta 說明中的官方版本。");
        }
        return path;
    }

    private static void PrepareThirdGame(string game)
    {
        string compat = Path.Combine(game, ".pm3-compat");
        byte[] bytes = File.ReadAllBytes(Path.Combine(game, "PM3WIN.EXE"));

        // Find data in the working directory and use the complete-install path.
        Set(bytes, 0x2A00F, 0xEB, 0x1A);
        Set(bytes, 0x2A030, 0xEB, 0x3C);
        bytes[0x2A0A5] = 1;
        Set(bytes, 0x23DD0, 0x8B, 0x45, 0xFC, 0x89, 0x45, 0xF4, 0xEB, 0x58);

        // Keep the desktop display mode and let Windows reclaim MIDI on exit.
        foreach (int offset in new[] { 0x7653, 0x772D, 0x782F, 0x78F9, 0x792C, 0x79B6 })
            Set(bytes, offset, 0x83, 0xC4, 0x08, 0x31, 0xC0, 0x90);
        Set(bytes, 0x1B6BE, 0x90, 0x90, 0x90, 0x90, 0x90, 0x90);

        foreach (int offset in new[] { 0x4BCF8, 0x4BDA8, 0x4C018 })
            Set(bytes, offset, BitConverter.GetBytes(BitConverter.ToUInt32(bytes, offset) & 0xEFFEFFFFU));
        Label(bytes, 0x4BCDE, "背景音樂：開 (&M)");
        Label(bytes, 0x4BD3E, "關閉 (&B)");
        Label(bytes, 0x4BD8E, "音效：開 (&P)");
        Label(bytes, 0x4BE06, "關閉 (&E)");
        bytes[0x4BD32] = 0x21;
        bytes[0x4BDFA] = 0x63;
        File.WriteAllBytes(Path.Combine(compat, "PM3WIN-4K.exe"), bytes);

        Set(bytes, 0x1C0B7, 0xEB, 0x06);
        Set(bytes, 0x26704, 0x83, 0xC4, 0x08, 0xEB, 0x1C);
        File.WriteAllBytes(Path.Combine(compat, "PM3WIN-Quick.exe"), bytes);

        byte[] midi = File.ReadAllBytes(Path.Combine(game, "PMMIDI.DLL"));
        midi[0x1BEC] = 0xEB;
        File.WriteAllBytes(Path.Combine(compat, "PMMIDI.DLL"), midi);
        WriteResource("DDrawCompat.ini", Path.Combine(compat, "DDrawCompat.ini"));
    }

    private static void Set(byte[] bytes, int offset, params byte[] replacement)
    {
        Buffer.BlockCopy(replacement, 0, bytes, offset, replacement.Length);
    }

    private static void Label(byte[] bytes, int offset, string value)
    {
        int end = offset;
        while (bytes[end] != 0 || bytes[end + 1] != 0)
            end += 2;
        int length = (end - offset) / 2;
        if (value.Length > length)
            throw new InvalidDataException("相容選項文字長度不符。");
        Set(bytes, offset, Encoding.Unicode.GetBytes(value.PadRight(length)));
    }

    private static string CombineRelative(string root, string relative)
    {
        return Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
    }

    private static Stream Resource(string name)
    {
        Stream source = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (source == null)
            throw new InvalidDataException("建置工具缺少內建檔案 " + name);
        return source;
    }

    private static string ReadResourceText(string name)
    {
        using (var reader = new StreamReader(Resource(name), Encoding.UTF8))
            return reader.ReadToEnd();
    }

    private static void WriteResource(string name, string output)
    {
        using (var input = Resource(name))
        using (var file = File.Create(output))
            input.CopyTo(file);
    }
}
