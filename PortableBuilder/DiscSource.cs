using System;
using System.IO;
using System.Security.Cryptography;

internal sealed class DiscSource : IDisposable
{
    private readonly JolietImage iso;
    private readonly string opticalRoot;

    public string Label { get; private set; }

    public DiscSource(string path)
    {
        string drive = OpticalDrive(path);
        if (drive != null)
        {
            var info = new DriveInfo(drive);
            if (!info.IsReady)
                throw new InvalidDataException("請在 " + drive + " 插入正確的原版光碟。");
            opticalRoot = info.RootDirectory.FullName;
            Label = info.VolumeLabel;
        }
        else
        {
            iso = new JolietImage(path);
            Label = iso.Label;
        }
    }

    public static bool IsAvailable(string path)
    {
        return File.Exists(path) || OpticalDrive(path) != null;
    }

    public static string OpticalDrive(string path)
    {
        if (String.IsNullOrWhiteSpace(path))
            return null;
        string value = path.Trim().TrimEnd('\\', '/');
        if (value.Length != 2 || value[1] != ':' || !Char.IsLetter(value[0]))
            return null;
        var drive = new DriveInfo(value);
        return drive.DriveType == DriveType.CDRom ? drive.RootDirectory.FullName : null;
    }

    public bool Extract(string source, string destination, long expectedSize, string expectedHash,
        bool tryShiftedExtent)
    {
        if (iso != null)
            return iso.Extract(source, destination, expectedSize, expectedHash, tryShiftedExtent);

        string path = Path.Combine(opticalRoot, source.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(destination));
        FileStream input;
        try { input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read); }
        catch (IOException error) { throw new InvalidDataException("原片無法開啟 " + source, error); }

        using (input)
        using (var hash = SHA256.Create())
        {
            if (input.Length != expectedSize)
                throw new InvalidDataException("原片檔案大小不符 " + source);

            using (var output = new FileStream(destination, FileMode.Create, FileAccess.Write))
            {
                byte[] buffer = new byte[131072];
                while (true)
                {
                    int count;
                    try { count = input.Read(buffer, 0, buffer.Length); }
                    catch (IOException error) { throw new InvalidDataException("原片讀取失敗 " + source, error); }
                    if (count == 0)
                        break;
                    output.Write(buffer, 0, count);
                    hash.TransformBlock(buffer, 0, count, buffer, 0);
                }
                hash.TransformFinalBlock(new byte[0], 0, 0);
                string actual = BitConverter.ToString(hash.Hash).Replace("-", "");
                if (!actual.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("原片檔案的 SHA-256 不符 " + source);
            }
        }
        return false;
    }

    public void Dispose()
    {
        if (iso != null)
            iso.Dispose();
    }
}
