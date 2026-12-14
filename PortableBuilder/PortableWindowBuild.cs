using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

internal static class PortableWindowBuild
{
    internal static void Prepare(string stage, Action<string, string> writeResource)
    {
        string pm1 = Path.Combine(stage, "PM1");
        string pm2 = Path.Combine(stage, "PM2WIN");
        string pm3 = Path.Combine(stage, "PM3WIN");

        byte[] pm1Local = PmcPm1Launcher.PrepareLocalProgram(pm1);
        File.WriteAllBytes(Path.Combine(pm1, "PMWin-large.exe"), Adjust(pm1Local, 0x62776,
            "31DD82B125D33702A6B390AA6FE8D1CAFA30C95D8B6092FDCF9CC6A42A92CD25"));
        writeResource("PM1Map.dll", Path.Combine(pm1, "PM3MAP.dll"));

        string pm2Runtime = Path.Combine(pm2, ".winevdm");
        string pm2LargeRuntime = Path.Combine(pm2, ".winevdm-large");
        CopyDirectory(pm2Runtime, pm2LargeRuntime);
        string pm2User = Path.Combine(pm2LargeRuntime, "dll", "user.exe16");
        File.WriteAllBytes(pm2User, Adjust(File.ReadAllBytes(pm2User), 0x523fc,
            "03429F095ACF0093726BCE3E35CE4D8FD288C5F32C760044AEDF9291351151CE"));
        writeResource("PM2Map.dll", Path.Combine(pm2LargeRuntime, "PM3MAP.dll"));
        writeResource("PM2Map.dll", Path.Combine(pm2LargeRuntime, "dll", "PM3MAP.dll"));
        writeResource("Start-PM2-LargeSession.exe", Path.Combine(pm2, "Start-PM2-LargeSession.exe"));

        string pm3Compat = Path.Combine(pm3, ".pm3-compat");
        string pm3Large = Path.Combine(pm3, ".pm3-large-compat");
        Directory.CreateDirectory(pm3Large);
        foreach (string name in new[] { "ddraw.dll", "DDrawCompat.ini", "PMMIDI.DLL" })
            File.Copy(Path.Combine(pm3Compat, name), Path.Combine(pm3Large, name));
        WritePm3Image(pm3Compat, pm3Large, "PM3WIN-4K.exe",
            "731FE3D84E24DF6B6F34D30C3912EDAE73FD2AAF889797BF9618A5C06A124564");
        WritePm3Image(pm3Compat, pm3Large, "PM3WIN-Quick.exe",
            "765AB0A34615DEFF07E9F45698DEEF29051100892945E6E95B777DB75E8AC1A9");
        writeResource("PM3Map.dll", Path.Combine(pm3Large, "PM3MAP.dll"));

        string[] roots = { pm1, pm2, pm3 };
        for (int i = 0; i < roots.Length; i++)
        {
            string name = "Start-PM" + (i + 1) + "-LargeWindow.exe";
            writeResource(name, Path.Combine(roots[i], name));
        }
    }

    private static void WritePm3Image(string from, string to, string name, string hash)
    {
        File.WriteAllBytes(Path.Combine(to, name), Adjust(File.ReadAllBytes(Path.Combine(from, name)), 0x49150, hash));
    }

    private static byte[] Adjust(byte[] bytes, int offset, string expected)
    {
        using (SHA256 sha = SHA256.Create())
        {
            if (!String.Equals(BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", ""), expected,
                StringComparison.Ordinal))
                throw new InvalidDataException("大視窗相容版本驗證未通過，未輸出未辨識的版本。");
        }
        byte[] from = Encoding.ASCII.GetBytes("USER32.dll");
        byte[] to = Encoding.ASCII.GetBytes("PM3MAP.DLL");
        for (int i = 0; i < from.Length; i++)
            if (Char.ToUpperInvariant((char)bytes[offset + i]) != Char.ToUpperInvariant((char)from[i]))
                throw new InvalidDataException("無法驗證大視窗輸入介面。");
        if (bytes[offset + from.Length] != 0) throw new InvalidDataException("大視窗介面名稱不完整。");
        Buffer.BlockCopy(to, 0, bytes, offset, to.Length);
        return bytes;
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string file in Directory.GetFiles(source))
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        foreach (string subdirectory in Directory.GetDirectories(source))
            CopyDirectory(subdirectory, Path.Combine(destination, Path.GetFileName(subdirectory)));
    }
}
