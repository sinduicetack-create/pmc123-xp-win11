using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

internal static partial class GameplayExperiment
{
    private static readonly byte[] Pm2CheckpointHeader = Encoding.ASCII.GetBytes("PMC123-PM2XP-TW-CASTLE\x01");
    private const int Pm2FirstOffset = 0x7cd1;
    private const int Pm2FirstLength = 0xef2;
    private const int Pm2SecondOffset = 0x9399;
    private const int Pm2SecondLength = 0x222;
    private const int Pm2Date = 0x7ce9 - Pm2FirstOffset;
    private const int Pm2Gold = 0x7d59 - Pm2FirstOffset;

    // Menu rectangles produced by the castle controls, together with the original menu's
    // enabled state at 0x9393. Neither an activity nor the schedule editor uses this layout.
    private static readonly byte[] Pm2CastleControls = {
        0xe0, 1, 0xf0, 0, 0x80, 2, 0x0e, 1, 0xe0, 1, 0xaf, 0,
        8, 2, 0xcf, 0, 8, 2, 0xaf, 0, 0x30, 2, 0xcf, 0, 0x30, 2, 0xaf, 0,
        0x58, 2, 0xcf, 0, 0x58, 2, 0xaf, 0
    };

    private static void AddPm2CheckpointMenu(ToolStripMenuItem menu, Process process, IntPtr game, string root,
        Action<string> report, Action<string> log, Func<bool> ready)
    {
        string path = Path.Combine(root, "GameplayCheckpoints", "PM2-castle.pmc");
        menu.DropDownItems.Add("即時存檔（城堡主畫面試驗）", null, delegate
        {
            CheckpointAction(report, log, delegate
            {
                byte[] data = WithPm2Castle(process, game, ready, false,
                    (memory, segment) => ReadPm2Progress(memory, segment));
                WriteCheckpoint(path, data, Pm2CheckpointHeader);
                return "已儲存二代城堡的遊戲資料。";
            });
        });
        menu.DropDownItems.Add("即時讀檔（城堡主畫面試驗）", null, delegate
        {
            CheckpointAction(report, log, delegate
            {
                byte[] data = ReadCheckpointPayload(path, Pm2CheckpointHeader, Pm2FirstLength + Pm2SecondLength);
                ValidatePm2Progress(data);
                WithPm2Castle(process, game, ready, true, (memory, segment) =>
                {
                    byte[] current = ReadPm2Progress(memory, segment);
                    int names = 0x7d5d - Pm2FirstOffset;
                    if (!current.Skip(names).Take(48).SequenceEqual(data.Skip(names).Take(48)))
                        throw new InvalidOperationException("請先載入同一角色，再回到城堡主畫面。");
                    // The schedule dispatcher retains its calendar phase outside these fields.
                    if (!current.Skip(Pm2Date).Take(8).SequenceEqual(data.Skip(Pm2Date).Take(8)))
                        throw new InvalidOperationException("目前只支援同一遊戲日期的紀錄。");
                    try { WritePm2Progress(memory, segment, data); }
                    catch
                    {
                        WritePm2Progress(memory, segment, current);
                        throw;
                    }
                    return true;
                });
                InvalidateRect(game, IntPtr.Zero, false);
                return String.Format("已恢復 {0}/{1:D2}/{2:D2}，{3:N0}G。點右上方人物肖像可刷新遊戲金額。",
                    BitConverter.ToUInt16(data, Pm2Date), BitConverter.ToUInt16(data, Pm2Date + 2),
                    BitConverter.ToUInt16(data, Pm2Date + 6), BitConverter.ToInt32(data, Pm2Gold));
            });
        });
    }

    private static byte[] ReadPm2Progress(SafeObjectHandle memory, long segment)
    {
        byte[] data = Read(memory, segment + Pm2FirstOffset, Pm2FirstLength)
            .Concat(Read(memory, segment + Pm2SecondOffset, Pm2SecondLength)).ToArray();
        ValidatePm2Progress(data);
        return data;
    }

    private static void ValidatePm2Progress(byte[] data)
    {
        int gold = BitConverter.ToInt32(data, Pm2Gold);
        int year = BitConverter.ToUInt16(data, Pm2Date);
        int month = BitConverter.ToUInt16(data, Pm2Date + 2);
        int day = BitConverter.ToUInt16(data, Pm2Date + 6);
        if (year < 1200 || year > 1300 || month < 1 || month > 12 || day < 1 || day > 31 ||
            gold < 0 || gold > 99999)
            throw new InvalidDataException("二代紀錄的日期或金錢超出支援範圍。");
    }

    private static void WritePm2Progress(SafeObjectHandle memory, long segment, byte[] data)
    {
        Write(memory, segment + Pm2FirstOffset, data.Take(Pm2FirstLength).ToArray());
        Write(memory, segment + Pm2SecondOffset, data.Skip(Pm2FirstLength).ToArray());
    }

    private static T WithPm2Castle<T>(Process process, IntPtr game, Func<bool> ready, bool writable,
        Func<SafeObjectHandle, long, T> action)
    {
        if (!ready() || !Native.IsWindow(game) || !IsWindowEnabled(game))
            throw new InvalidOperationException("請先回到二代城堡主畫面。");
        uint pid;
        uint tid = GetWindowThreadProcessId(game, out pid);
        if (pid != process.Id) throw new InvalidOperationException("找不到二代遊戲視窗。");
        int access = VmRead | QueryInformation | (writable ? VmWrite | VmOperation : 0);
        using (var memory = OpenProcess(access, false, process.Id))
        using (var thread = OpenThread(SuspendResume, false, tid))
        {
            if (memory.IsInvalid || thread.IsInvalid) throw new Win32Exception();
            long segment = FindPm2Data(memory);
            if (SuspendThread(thread) == UInt32.MaxValue) throw new Win32Exception();
            try
            {
                byte[] controls = Read(memory, segment + 0x686a, 4);
                int buttonCount = BitConverter.ToUInt16(controls, 2);
                if (BitConverter.ToUInt16(Read(memory, segment + 0x9393, 2), 0) != 4 ||
                    BitConverter.ToUInt16(controls, 0) != 2 || (buttonCount != 8 && buttonCount != 9) ||
                    !Read(memory, segment + 0x686e, Pm2CastleControls.Length).SequenceEqual(Pm2CastleControls))
                    throw new InvalidOperationException("請先回到二代城堡主畫面。");
                return action(memory, segment);
            }
            finally { ResumeThread(thread); }
        }
    }

    private sealed class Pm2ActivityBranch
    {
        internal readonly string Label;
        internal readonly byte[] Signature, Replacement, Context;
        internal readonly int Branch, FarCall, ContextOffset;

        internal Pm2ActivityBranch(string label, string signature, int branch, string replacement,
            int farCall, int contextOffset, string context)
        {
            Label = label;
            Signature = Decode(signature);
            Replacement = Decode(replacement);
            Context = Decode(context);
            Branch = branch;
            FarCall = farCall;
            ContextOffset = contextOffset;
        }

        private static byte[] Decode(string hex)
        {
            var data = new byte[hex.Length / 2];
            for (int i = 0; i < data.Length; i++)
                data[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
            return data;
        }
    }

    private static readonly Pm2ActivityBranch[] Pm2ActivityBranches = {
        // Farm: fall through to the original successful-day counter and real wages.
        new Pm2ActivityBranch("農場打工成功（試驗）", "e8000b900ee81f0b833ed59a1e7c2a6a000e689402ff36f19a",
            13, "9090", 24, 0, ""),
        // Poetry: keep the original random draw, then take the original branch that sets the successful-day flag.
        new Pm2ActivityBranch("詩詞上課成功（試驗）", "59a1237d992bc2d1f80306937ca37778a177783b06d59a7c06c706d99a01001fcb",
            23, "9090", -5, 0x92, "00c706a59b0d00c706079b1800c7062f9b2200c706579b0000c706a79b0d")
    };

    private static void AddPm2ActivityOptions(ToolStripMenuItem menu, Process process, IntPtr game,
        Action<string> report, Action<string> log, Func<bool> ready)
    {
        foreach (Pm2ActivityBranch branch in Pm2ActivityBranches)
        {
            var item = new ToolStripMenuItem(branch.Label);
            item.Click += delegate
            {
                try
                {
                    bool enabled = !item.Checked;
                    WithPm2Castle(process, game, ready, true, (memory, segment) =>
                    {
                        SetPm2ActivityBranch(memory, branch, enabled);
                        return true;
                    });
                    item.Checked = enabled;
                    string message = branch.Label + (enabled ? "已開啟。" : "已關閉。");
                    log("gameplay: " + message);
                    report(message);
                }
                catch (Exception error)
                {
                    log("gameplay: " + error.Message);
                    report(error.Message);
                }
            };
            menu.DropDownItems.Add(item);
        }
    }

    private static void SetPm2ActivityBranch(SafeObjectHandle memory, Pm2ActivityBranch branch, bool enabled)
    {
        byte[] original = branch.Signature.Skip(branch.Branch).Take(branch.Replacement.Length).ToArray();
        byte[] expected = (byte[])branch.Signature.Clone();
        if (!enabled) Buffer.BlockCopy(branch.Replacement, 0, expected, branch.Branch, branch.Replacement.Length);
        long site = 0, next = 0;
        MemoryInfo info;
        while (next < 0x100000000L &&
            VirtualQueryEx(memory, new IntPtr(next), out info, (UIntPtr)Marshal.SizeOf(typeof(MemoryInfo))) != UIntPtr.Zero)
        {
            long address = info.Base.ToInt64();
            long length = (long)info.Size.ToUInt64();
            next = address + length;
            if (info.State != Committed || info.Type != PrivateMemory || (info.Protect != 4 && info.Protect != 0x40) ||
                length < expected.Length || length > 64 * 1024 * 1024)
                continue;
            byte[] bytes;
            try { bytes = Read(memory, address, (int)length); }
            catch (Win32Exception) { continue; }
            for (int i = Array.IndexOf(bytes, expected[0]); i >= 0 && i <= bytes.Length - expected.Length;
                i = Array.IndexOf(bytes, expected[0], i + 1))
            {
                int call = i + branch.FarCall;
                if (call < 0 || call > bytes.Length - 5 || bytes[call] != 0x9a ||
                    BitConverter.ToUInt16(bytes, call + 3) == 0 || !Matches(bytes, i, expected) ||
                    !Matches(bytes, i + branch.ContextOffset, branch.Context))
                    continue;
                if (site != 0) throw new InvalidOperationException("無法唯一辨識二代活動判定。");
                site = address + i + branch.Branch;
            }
        }
        if (site == 0) throw new InvalidOperationException("找不到已確認的二代活動判定。");
        Write(memory, site, enabled ? branch.Replacement : original);
    }

    [DllImport("user32")] private static extern bool InvalidateRect(IntPtr window, IntPtr rectangle, bool erase);
}
