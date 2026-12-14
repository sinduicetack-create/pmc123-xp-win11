using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

internal static partial class GameplayExperiment
{
    // Same seven fields the verified engine's persistent-data table enumerates.
    // This excludes native windows, script stack/PC, allocated surfaces and audio handles.
    private static readonly int[] HomeOffsets = { 0xb0ab8, 0xb03c0, 0xb0478, 0xac92c, 0xacf38, 0x76858, 0xb0434 };
    private static readonly int[] HomeLengths = { 0x178, 0x34, 0x600, 0x500, 0x20, 0x20, 0x40 };
    private const int HomePayloadSize = 0xd2c;
    private static readonly byte[] HomeHeader = Encoding.ASCII.GetBytes("PMC123-PM3XP-TW-HOME\x01");
    private static readonly byte[] HomeWaitScript =
        { 0x01, 0x03, 0x01, 0x56, 0x0a, 0x02, 0x18, 0x04, 0x09, 0, 1, 0x63, 0, 3, 0, 0x2c, 0x12, 0x14, 0 };

    private static void AddCheckpointMenu(ToolStripMenuItem menu, Process process, IntPtr game, string root,
        Action<string> report, Action<string> log, Func<bool> ready)
    {
        string path = Path.Combine(root, "GameplayCheckpoints", "PM3-home.pmc");
        menu.DropDownItems.Add("即時存檔（育成主畫面試驗）", null, delegate
        {
            CheckpointAction(report, log, delegate
            {
                CheckCheckpointWindow(game, ready);
                byte[] data = AccessHome(process, game, null);
                WriteCheckpoint(path, data);
                return "已儲存育成主畫面的遊戲資料。";
            });
        });
        menu.DropDownItems.Add("即時讀檔（育成主畫面試驗）", null, delegate
        {
            CheckpointAction(report, log, delegate
            {
                CheckCheckpointWindow(game, ready);
                AccessHome(process, game, ReadCheckpoint(path));
                Native.SetProp(game, "PMC123.GameplayLab.RefreshHome", new IntPtr(1));
                return "已回復育成主畫面的遊戲資料。";
            });
        });
    }

    private static void CheckpointAction(Action<string> report, Action<string> log, Func<string> action)
    {
        string message;
        try { message = action(); }
        catch (Exception error) { message = error.Message; }
        log("checkpoint: " + message);
        report(message);
    }

    private static void CheckCheckpointWindow(IntPtr game, Func<bool> ready)
    {
        if (!ready() || !Native.IsWindow(game) || !IsWindowEnabled(game))
            throw new InvalidOperationException("請先關閉對話框，回到育成主畫面的六個按鈕。");
    }

    private static byte[] AccessHome(Process process, IntPtr game, byte[] incoming)
    {
        long image = process.MainModule.BaseAddress.ToInt64();
        uint pid;
        uint tid = GetWindowThreadProcessId(game, out pid);
        if (pid != process.Id) throw new InvalidOperationException("找不到原遊戲視窗。");
        int rights = VmRead | QueryInformation;
        if (incoming != null) rights |= VmWrite | VmOperation;
        using (var memory = OpenProcess(rights, false, process.Id))
        using (var thread = OpenThread(SuspendResume, false, tid))
        {
            if (memory.IsInvalid || thread.IsInvalid || SuspendThread(thread) == UInt32.MaxValue)
                throw new Win32Exception();
            try
            {
                if (BitConverter.ToUInt32(Read(memory, image + 0x7687c, 4), 0) != image + 0x8fc29 ||
                    !Read(memory, image + 0x8fc23, HomeWaitScript.Length).SequenceEqual(HomeWaitScript))
                    throw new InvalidOperationException("目前只支援育成主畫面的六個按鈕。");
                byte[] current = new byte[HomePayloadSize];
                int offset = 0;
                for (int i = 0; i < HomeOffsets.Length; i++)
                {
                    byte[] field = Read(memory, image + HomeOffsets[i], HomeLengths[i]);
                    Buffer.BlockCopy(field, 0, current, offset, field.Length);
                    offset += field.Length;
                }
                if (incoming == null) return current;

                // A game session must already have built the same character's scene and assets.
                if (!current.Take(0x124).SequenceEqual(incoming.Take(0x124)) ||
                    current[0x126] != incoming[0x126])
                    throw new InvalidOperationException("這份紀錄需要同一角色的育成主畫面。");
                int iWrite = 0;
                try
                {
                    for (offset = 0; iWrite < HomeOffsets.Length; iWrite++)
                    {
                        int length = HomeLengths[iWrite];
                        WriteHomeField(memory, image, incoming, iWrite, offset);
                        offset += length;
                    }
                }
                catch
                {
                    for (int i = 0, rollbackOffset = 0; i <= iWrite; i++)
                    {
                        WriteHomeField(memory, image, current, i, rollbackOffset);
                        rollbackOffset += HomeLengths[i];
                    }
                    throw;
                }
                return current;
            }
            finally { ResumeThread(thread); }
        }
    }

    private static void WriteHomeField(SafeObjectHandle memory, long image, byte[] data, int field, int offset)
    {
        byte[] bytes = new byte[HomeLengths[field]];
        Buffer.BlockCopy(data, offset, bytes, 0, bytes.Length);
        Write(memory, image + HomeOffsets[field], bytes);
    }

    private static void WriteCheckpoint(string path, byte[] payload, byte[] header = null)
    {
        header = header ?? HomeHeader;
        byte[] digest;
        using (var sha = SHA256.Create()) digest = sha.ComputeHash(payload);
        string directory = Path.GetDirectoryName(path);
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                4096, FileOptions.WriteThrough))
            {
                file.Write(header, 0, header.Length);
                file.Write(digest, 0, digest.Length);
                file.Write(payload, 0, payload.Length);
                file.Flush(true);
            }
            if (File.Exists(path))
                File.Replace(temporary, path, null);
            else
                File.Move(temporary, path);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private static byte[] ReadCheckpoint(string path)
    {
        byte[] data = ReadCheckpointPayload(path, HomeHeader, HomePayloadSize);
        int money = BitConverter.ToInt32(data, 0x184);
        if (money < -99999 || money > 999999 || BitConverter.ToUInt16(data, 0x17a) > 11 ||
            BitConverter.ToUInt16(data, 0x17c) > 30)
            throw new InvalidDataException("紀錄的日期或金錢超出支援範圍。");
        return data;
    }

    private static byte[] ReadCheckpointPayload(string path, byte[] header, int size)
    {
        if (!File.Exists(path)) throw new InvalidOperationException("還沒有育成主畫面的即時紀錄。");
        using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (var reader = new BinaryReader(file))
        {
            if (file.Length != header.Length + 32 + size ||
                !reader.ReadBytes(header.Length).SequenceEqual(header))
                throw new InvalidDataException("紀錄的版本或格式不符。");
            byte[] digest = reader.ReadBytes(32);
            byte[] data = reader.ReadBytes(size);
            using (var sha = SHA256.Create())
                if (!sha.ComputeHash(data).SequenceEqual(digest))
                    throw new InvalidDataException("紀錄內容已損壞。");
            return data;
        }
    }
}
