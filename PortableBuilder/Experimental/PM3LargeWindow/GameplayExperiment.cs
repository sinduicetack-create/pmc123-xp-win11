using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

internal static partial class GameplayExperiment
{
    private const int Increment = 20000;
    private const int VmOperation = 0x0008;
    private const int VmRead = 0x0010;
    private const int VmWrite = 0x0020;
    private const int QueryInformation = 0x0400;
    private const int SuspendResume = 0x0002;
    private const uint Committed = 0x1000;
    private const uint PrivateMemory = 0x20000;

    private const string Pm1Hash = "50284149A3CF00308BE2A2AC099792799801931C3722516BBDB49B9659D26306";
    private const string Pm2Hash = "5D62F2E6B100BBEFB06D1DFD3126254BB23A8F5862A8800F79BB816422530589";
    private const string WineVdmHash = "B9AD98A37406FA146A32C75DFA0310625BFD521EDC2EA3D26C44488683D924B4";
    private const string Pm3QuickHash = "77262D0C25E1272377D31DA0934699A8E762B3C0CFF860F10BB83C5D09A76A0C";
    private const string Pm3IntroHash = "1D07DA77252B8CDE13586CBB2AF88144CD4558FADB7FC29D531BE76721A0F880";
    private static readonly byte[] Pm2DataSignature =
        Encoding.ASCII.GetBytes(" C++ - Copyright 1993 Borland Intl.\0");
    private static readonly byte[] Pm2DataCheck =
        { 0x12, 0x00, 0x08, 0x00, 0x08, 0x00, 0x14, 0x00, 0x0c, 0x00, 0x2d, 0x00, 0x23, 0x00, 0xae, 0x61 };

    internal static void AddMenus(MenuStrip menuBar, Process process, IntPtr game, string root,
        int generation, IWin32Window owner, Action<string> log, Action<string> report, Func<bool> ready)
    {
        var menu = new ToolStripMenuItem("作弊");
        var add = new ToolStripMenuItem("金錢 +20,000");
        bool verified;
        string hash;
        try
        {
            hash = Hash(process.MainModule.FileName);
            verified = generation == 1 ? hash == Pm1Hash : generation == 2
                ? hash == WineVdmHash && Hash(Path.Combine(root, "pm2win.exe")) == Pm2Hash
                : hash == Pm3QuickHash || hash == Pm3IntroHash;
        }
        catch (Exception error)
        {
            log("gameplay: version check: " + error.Message);
            verified = false;
        }
        menu.DropDownItems.Add(add);
        if (generation == 3 && verified)
            AddMarketOption(menu, game, owner, log, ready);
        if (generation == 2 && verified)
            AddPm2ActivityOptions(menu, process, game, report, log, ready);
        menuBar.Items.Add(menu);
        var records = new ToolStripMenuItem("紀錄");
        if (generation == 3 && verified)
            AddCheckpointMenu(records, process, game, root, report, log, ready);
        else if (generation == 2 && verified)
            AddPm2CheckpointMenu(records, process, game, root, report, log, ready);
        else if (generation == 1 && verified)
            AddPm1CheckpointMenu(records, process, game, root, report, log, ready);
        else
        {
            records.DropDownItems.Add(new ToolStripMenuItem("即時存檔（尚未支援）") { Enabled = false });
            records.DropDownItems.Add(new ToolStripMenuItem("即時讀檔（尚未支援）") { Enabled = false });
        }
        menuBar.Items.Add(records);
        add.Enabled = verified;
        menu.DropDownItems.Add(new ToolStripMenuItem(verified ? "請在育成主畫面使用" : "尚未辨識此遊戲版本") { Enabled = false });
        add.Click += delegate
        {
            try
            {
                if (!ready() || !Native.IsWindow(game) || !IsWindowEnabled(game))
                    throw new InvalidOperationException("請先關閉對話框，回到育成主畫面。");
                string result = AddGold(process, game, generation);
                log("gameplay: " + result);
                MessageBox.Show(owner, result, "金錢", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception error)
            {
                log("gameplay: " + error.Message);
                MessageBox.Show(owner, error.Message, "金錢", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        };
    }

    private static void AddMarketOption(ToolStripMenuItem menu, IntPtr game, IWin32Window owner,
        Action<string> log, Func<bool> ready)
    {
        const string enabledKey = "PMC123.GameplayLab.MarketSuccess";
        var market = new ToolStripMenuItem("市場打工成功（試驗）");
        market.Click += delegate
        {
            if (!ready() || GetProp(game, "PMC123.GameplayLab.MarketReady") == IntPtr.Zero)
            {
                MessageBox.Show(owner, "請等遊戲畫面載入，再回育成主畫面切換。", "市場打工",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (market.Checked)
                Native.RemoveProp(game, enabledKey);
            else if (!Native.SetProp(game, enabledKey, new IntPtr(1)))
                return;
            market.Checked = GetProp(game, enabledKey) != IntPtr.Zero;
            log("gameplay: 市場打工成功 " + (market.Checked ? "開" : "關"));
        };
        menu.DropDownItems.Add(market);
    }

    private static string Hash(string file)
    {
        using (var algorithm = SHA256.Create())
        using (var stream = File.OpenRead(file))
            return BitConverter.ToString(algorithm.ComputeHash(stream)).Replace("-", "");
    }

    private static string AddGold(Process process, IntPtr game, int generation)
    {
        using (var memory = OpenProcess(VmOperation | VmRead | VmWrite | QueryInformation, false, process.Id))
        {
            if (memory.IsInvalid) throw new Win32Exception();
            long image = process.MainModule.BaseAddress.ToInt64();
            long data = generation == 2 ? FindPm2Data(memory) : image;
            uint pid;
            uint tid = GetWindowThreadProcessId(game, out pid);
            if (pid != process.Id) throw new InvalidOperationException("找不到原遊戲視窗。");
            int maximum = generation == 1 ? UInt16.MaxValue : generation == 2 ? 99999 : 999999;
            int before;
            int after;
            using (var thread = OpenThread(SuspendResume, false, tid))
            {
                if (thread.IsInvalid || SuspendThread(thread) == UInt32.MaxValue) throw new Win32Exception();
                try
                {
                    long address = GoldAddress(memory, data, generation);
                    int size = generation == 1 ? 2 : 4;
                    byte[] beforeBytes = Read(memory, address, size);
                    before = generation == 1 ? BitConverter.ToUInt16(beforeBytes, 0) : BitConverter.ToInt32(beforeBytes, 0);
                    if (before > maximum || before < (generation == 3 ? -99999 : 0))
                        throw new InvalidOperationException("目前的金額不在已確認的範圍。");
                    after = (int)Math.Min((long)before + Increment, maximum);
                    if (after != before)
                    {
                        byte[] bytes = generation == 1 ? BitConverter.GetBytes((ushort)after) : BitConverter.GetBytes(after);
                        Write(memory, address, bytes);
                    }
                }
                finally { ResumeThread(thread); }
            }
            if (generation == 3 && after != before)
                Native.SetProp(game, "PMC123.GameplayLab.RefreshGold", new IntPtr(1));
            return String.Format("原有 {0:N0}G，現在 {1:N0}G，實際增加 {2:N0}G。\n遊戲的金額欄可能需等畫面重繪。",
                before, after, after - before);
        }
    }

    private static long GoldAddress(SafeObjectHandle memory, long data, int generation)
    {
        if (generation == 1)
        {
            long arena = BitConverter.ToUInt32(Read(memory, data + 0x6c44c, 4), 0);
            long actor = BitConverter.ToUInt32(Read(memory, data + 0x91630, 4), 0);
            if (arena == 0 || actor < arena || actor - arena > UInt16.MaxValue)
                throw new InvalidOperationException("先開始遊戲或讀入進度。");
            return actor + 0x76;
        }
        if (generation == 2)
        {
            byte[] flags = Read(memory, data + 0x7ce9, 8);
            int year = BitConverter.ToUInt16(flags, 0), month = BitConverter.ToUInt16(flags, 2);
            if (!Matches(Read(memory, data + 0x50, Pm2DataSignature.Length), 0, Pm2DataSignature) ||
                year < 1200 || year > 1300 || month < 1 || month > 12)
                throw new InvalidOperationException("先開始遊戲或讀入進度。");
            return data + 0x7d59;
        }
        int sessionMarker = BitConverter.ToInt16(Read(memory, data + 0xb03c4, 2), 0);
        if (sessionMarker <= 0)
            throw new InvalidOperationException("先開始遊戲或讀入進度。");
        return data + 0xb03cc;
    }

    private static long FindPm2Data(SafeObjectHandle memory)
    {
        long found = 0;
        long next = 0;
        MemoryInfo info;
        while (next < 0x100000000L &&
            VirtualQueryEx(memory, new IntPtr(next), out info, (UIntPtr)Marshal.SizeOf(typeof(MemoryInfo))) != UIntPtr.Zero)
        {
            long address = info.Base.ToInt64();
            long length = (long)info.Size.ToUInt64();
            next = address + length;
            if (info.State != Committed || info.Type != PrivateMemory || (info.Protect != 4 && info.Protect != 0x40) ||
                length < 0xa14c || length > 64 * 1024 * 1024) continue;
            byte[] bytes = new byte[(int)length];
            UIntPtr copied;
            if (!ReadProcessMemory(memory, info.Base, bytes, (UIntPtr)bytes.Length, out copied) ||
                copied.ToUInt64() != (ulong)length) continue;
            for (int i = Array.IndexOf(bytes, Pm2DataSignature[0], 0); i >= 0 && i < bytes.Length - 0x7d59;
                i = Array.IndexOf(bytes, Pm2DataSignature[0], i + 1))
            {
                if (i < 0x50 || !Matches(bytes, i, Pm2DataSignature) || !Matches(bytes, i + 0xf0, Pm2DataCheck)) continue;
                if (found != 0) throw new InvalidOperationException("無法唯一辨識二代遊戲資料。");
                found = address + i - 0x50;
            }
        }
        if (found == 0) throw new InvalidOperationException("尚未找到二代遊戲資料。");
        return found;
    }

    private static bool Matches(byte[] bytes, int start, byte[] pattern)
    {
        if (start + pattern.Length > bytes.Length) return false;
        for (int i = 0; i < pattern.Length; i++)
            if (bytes[start + i] != pattern[i]) return false;
        return true;
    }

    private static byte[] Read(SafeObjectHandle memory, long address, int size)
    {
        var data = new byte[size];
        UIntPtr copied;
        if (!ReadProcessMemory(memory, new IntPtr(address), data, (UIntPtr)size, out copied) ||
            copied.ToUInt64() != (ulong)size) throw new Win32Exception();
        return data;
    }

    private static void Write(SafeObjectHandle memory, long address, byte[] data)
    {
        UIntPtr copied;
        if (!WriteProcessMemory(memory, new IntPtr(address), data, (UIntPtr)data.Length, out copied) ||
            copied.ToUInt64() != (ulong)data.Length) throw new Win32Exception();
    }

    private sealed class SafeObjectHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public SafeObjectHandle() : base(true) {}
        protected override bool ReleaseHandle() { return CloseHandle(handle); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryInfo
    {
        internal IntPtr Base, AllocationBase;
        internal uint AllocationProtect;
        internal UIntPtr Size;
        internal uint State, Protect, Type;
    }

    [DllImport("kernel32", SetLastError = true)] private static extern SafeObjectHandle OpenProcess(int access, bool inherit, int pid);
    [DllImport("kernel32", SetLastError = true)] private static extern SafeObjectHandle OpenThread(int access, bool inherit, uint tid);
    [DllImport("kernel32", SetLastError = true)] private static extern uint SuspendThread(SafeObjectHandle thread);
    [DllImport("kernel32", SetLastError = true)] private static extern uint ResumeThread(SafeObjectHandle thread);
    [DllImport("kernel32", SetLastError = true)] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32", SetLastError = true)] private static extern bool ReadProcessMemory(SafeObjectHandle memory, IntPtr address, [Out] byte[] bytes, UIntPtr size, out UIntPtr read);
    [DllImport("kernel32", SetLastError = true)] private static extern bool WriteProcessMemory(SafeObjectHandle memory, IntPtr address, byte[] bytes, UIntPtr size, out UIntPtr written);
    [DllImport("kernel32", SetLastError = true)] private static extern UIntPtr VirtualQueryEx(SafeObjectHandle memory, IntPtr address, out MemoryInfo info, UIntPtr size);
    [DllImport("user32")] private static extern bool IsWindowEnabled(IntPtr window);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern IntPtr GetProp(IntPtr window, string name);
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
}
