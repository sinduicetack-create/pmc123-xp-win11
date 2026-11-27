using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

internal sealed class JolietImage : IDisposable
{
    private const int SectorSize = 2048;
    private readonly FileStream image;
    private readonly Record root;
    private readonly Dictionary<long, Dictionary<string, Record>> directories =
        new Dictionary<long, Dictionary<string, Record>>();

    public string Label { get; private set; }

    public JolietImage(string path)
    {
        image = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            for (int sector = 16; sector < 128; sector++)
            {
                byte[] block = Read((long)sector * SectorSize, SectorSize);
                if (Encoding.ASCII.GetString(block, 1, 5) != "CD001" || block[6] != 1)
                    break;
                if (block[0] == 255)
                    break;
                if (block[0] == 2 && block[88] == 37 && block[89] == 47 &&
                    (block[90] == 64 || block[90] == 67 || block[90] == 69))
                {
                    if (ReadUInt16(block, 128) != SectorSize)
                        throw new InvalidDataException("ISO 的邏輯磁區大小不在支援範圍。");
                    Label = Encoding.BigEndianUnicode.GetString(block, 40, 32).Trim(' ', '\0');
                    root = Parse(block, 156);
                }
            }

            if (root == null || !root.IsDirectory)
                throw new InvalidDataException("找不到可讀取的 Joliet 資料目錄。");
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    public bool Extract(string source, string destination, long expectedSize, string expectedHash,
        bool tryShiftedExtent)
    {
        Record file = root;
        foreach (string name in source.Split('/'))
        {
            if (!file.IsDirectory || !Index(file).TryGetValue(name, out file))
                throw new InvalidDataException("ISO 缺少檔案 " + source);
        }
        if (file.IsDirectory || file.Size != expectedSize)
            throw new InvalidDataException("ISO 檔案大小不符 " + source);

        Directory.CreateDirectory(Path.GetDirectoryName(destination));
        if (TryExtractAt(file.Offset, file.Size, destination, expectedHash))
            return false;

        // This mastering error was observed in the original PM1&2_v10 image.
        long shifted = file.Offset + 288L * SectorSize;
        if (tryShiftedExtent && TryExtractAt(shifted, file.Size, destination, expectedHash))
            return true;

        throw new InvalidDataException("ISO 檔案的 SHA-256 不符或資料中斷 " + source);
    }

    private bool TryExtractAt(long offset, long size, string destination, string expectedHash)
    {
        if (offset < 0 || offset > image.Length || size > image.Length - offset)
            return false;

        image.Position = offset;
        using (var output = new FileStream(destination, FileMode.Create, FileAccess.Write))
        using (var sha = SHA256.Create())
        {
            byte[] buffer = new byte[131072];
            long remaining = size;
            while (remaining != 0)
            {
                int count = image.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
                if (count == 0)
                    return false;
                output.Write(buffer, 0, count);
                sha.TransformBlock(buffer, 0, count, buffer, 0);
                remaining -= count;
            }
            sha.TransformFinalBlock(new byte[0], 0, 0);
            string actual = BitConverter.ToString(sha.Hash).Replace("-", "");
            return actual.Equals(expectedHash, StringComparison.OrdinalIgnoreCase);
        }
    }



    private Dictionary<string, Record> Index(Record directory)
    {
        Dictionary<string, Record> files;
        if (directories.TryGetValue(directory.Offset, out files))
            return files;
        if (directory.Size > 8 * 1024 * 1024)
            throw new InvalidDataException("ISO 目錄大小異常。");

        byte[] bytes = Read(directory.Offset, (int)directory.Size);
        files = new Dictionary<string, Record>(StringComparer.OrdinalIgnoreCase);
        int position = 0;
        while (position < bytes.Length)
        {
            int length = bytes[position];
            if (length == 0)
            {
                position = (position / SectorSize + 1) * SectorSize;
                continue;
            }
            if (length > SectorSize - position % SectorSize)
                throw new InvalidDataException("ISO 目錄記錄跨越磁區。");

            Record file = Parse(bytes, position);
            int nameLength = bytes[position + 32];
            int nameOffset = position + 33;
            position += length;
            if (nameLength == 1 && bytes[nameOffset] <= 1)
                continue;
            if (nameLength % 2 != 0)
                throw new InvalidDataException("ISO 的 Joliet 檔名長度異常。");

            string name = Encoding.BigEndianUnicode.GetString(bytes, nameOffset, nameLength);
            int version = name.LastIndexOf(';');
            if (version >= 0)
                name = name.Substring(0, version);
            if (files.ContainsKey(name))
                throw new InvalidDataException("ISO 有重複的同名檔案 " + name);
            files.Add(name, file);
        }
        directories.Add(directory.Offset, files);
        return files;
    }

    private static Record Parse(byte[] bytes, int at)
    {
        int length = bytes[at];
        if (length < 34 || at + length > bytes.Length || bytes[at + 32] == 0 ||
            bytes[at + 32] + 33 > length)
            throw new InvalidDataException("ISO 目錄記錄不完整。");
        if ((bytes[at + 25] & 0x80) != 0 || bytes[at + 26] != 0 || bytes[at + 27] != 0)
            throw new InvalidDataException("ISO 使用 Beta 版尚未支援的多區段資料。");
        return new Record
        {
            Offset = ((long)ReadUInt32(bytes, at + 2) + bytes[at + 1]) * SectorSize,
            Size = ReadUInt32(bytes, at + 10),
            IsDirectory = (bytes[at + 25] & 2) != 0
        };
    }

    private byte[] Read(long offset, int length)
    {
        CheckRange(offset, length);
        byte[] data = new byte[length];
        image.Position = offset;
        int position = 0;
        while (position < length)
        {
            int count = image.Read(data, position, length - position);
            if (count == 0)
                throw new EndOfStreamException("ISO 資料讀取中斷。");
            position += count;
        }
        return data;
    }

    private void CheckRange(long offset, long length)
    {
        if (offset < 0 || length < 0 || offset > image.Length || length > image.Length - offset)
            throw new InvalidDataException("ISO 內的檔案或目錄超出映像大小。");
    }

    private static ushort ReadUInt16(byte[] bytes, int at)
    {
        return (ushort)(bytes[at] | (bytes[at + 1] << 8));
    }

    private static uint ReadUInt32(byte[] bytes, int at)
    {
        return (uint)(bytes[at] | (bytes[at + 1] << 8) | (bytes[at + 2] << 16) | (bytes[at + 3] << 24));
    }

    public void Dispose() { image.Dispose(); }

    private sealed class Record
    {
        public long Offset;
        public long Size;
        public bool IsDirectory;
    }
}
