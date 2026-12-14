using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

internal static partial class GameplayExperiment
{
    private static readonly byte[] Pm1CheckpointHeader = Encoding.ASCII.GetBytes("PMC123-PM1XP-TW-HOME\x01");
    private static readonly byte[] Pm1SaveMarker = Encoding.ASCII.GetBytes("KOSODATE_HEADER");
    private const int Pm1IdentityLength = 48; // Native date plus both character-name records.
    private const int Pm1BagLength = 84;     // Capacity, count, and twenty item type/index pairs.
    private const int Pm1CheckpointLength = Pm1IdentityLength + 2 + Pm1BagLength;

    private static void AddPm1CheckpointMenu(ToolStripMenuItem menu, Process process, IntPtr game, string root,
        Action<string> report, Action<string> log, Func<bool> ready)
    {
        string path = Path.Combine(root, "GameplayCheckpoints", "PM1-home.pmc");
        menu.DropDownItems.Add("即時存檔（育成主畫面，金錢與物品）", null, delegate
        {
            CheckpointAction(report, log, delegate
            {
                WriteCheckpoint(path, AccessPm1Home(process, game, ready, null), Pm1CheckpointHeader);
                return "已儲存一代的金錢和物品。";
            });
        });
        menu.DropDownItems.Add("即時讀檔（育成主畫面，金錢與物品）", null, delegate
        {
            CheckpointAction(report, log, delegate
            {
                byte[] data = ReadCheckpointPayload(path, Pm1CheckpointHeader, Pm1CheckpointLength);
                AccessPm1Home(process, game, ready, data);
                int gold = BitConverter.ToUInt16(data, Pm1IdentityLength);
                return String.Format("已恢復一代的金錢與物品（{0:N0}G）。可開啟原生狀態頁確認。", gold);
            });
        });
    }

    private static byte[] AccessPm1Home(Process process, IntPtr game, Func<bool> ready, byte[] incoming)
    {
        if (!ready() || !Native.IsWindow(game) || !IsWindowEnabled(game))
            throw new InvalidOperationException("請先回到一代育成主畫面。");
        uint pid;
        uint threadId = GetWindowThreadProcessId(game, out pid);
        if (pid != process.Id) throw new InvalidOperationException("找不到一代遊戲視窗。");
        long image = process.MainModule.BaseAddress.ToInt64();
        int rights = VmRead | QueryInformation | (incoming == null ? 0 : VmWrite | VmOperation);
        using (var memory = OpenProcess(rights, false, process.Id))
        using (var thread = OpenThread(SuspendResume, false, threadId))
        {
            if (memory.IsInvalid || thread.IsInvalid || SuspendThread(thread) == UInt32.MaxValue)
                throw new Win32Exception();
            try
            {
                if (BitConverter.ToUInt16(Read(memory, image + 0x91318, 2), 0) != 0 ||
                    BitConverter.ToUInt16(Read(memory, image + 0x91320, 2), 0) != 0 ||
                    !Read(memory, image + 0x9192c, 12).SequenceEqual(
                        new byte[] { 6, 0, 0, 0, 2, 0, 0, 0, 6, 0, 0, 0 }))
                    throw new InvalidOperationException("請先回到一代育成主畫面。");

                long arena = BitConverter.ToUInt32(Read(memory, image + 0x6c44c, 4), 0);
                if (arena == 0 || !Read(memory, arena + 0x146, Pm1SaveMarker.Length).SequenceEqual(Pm1SaveMarker))
                    throw new InvalidOperationException("請先載入已辨識的一代育成進度。");
                long gold = GoldAddress(memory, image, 1);
                if (gold != arena + 0x1e3)
                    throw new InvalidOperationException("此角色的資料配置未驗證。");
                long items = arena + 0x67ff;
                byte[] date = Read(memory, arena + 0x1e59, 10);
                if (date[4] != 47 || date[7] != 47)
                    throw new InvalidOperationException("找不到一代的育成日期。");
                byte[] identity = date.Concat(Read(memory, arena + 0x602e, 38)).ToArray();
                byte[] goldBefore = Read(memory, gold, 2);
                byte[] bagBefore = Read(memory, items, Pm1BagLength);
                ValidatePm1Bag(bagBefore);
                if (incoming == null) return identity.Concat(goldBefore).Concat(bagBefore).ToArray();

                if (!identity.SequenceEqual(incoming.Take(Pm1IdentityLength)))
                    throw new InvalidOperationException("一代紀錄需要同一角色、同一遊戲日期。");
                byte[] newBag = incoming.Skip(Pm1IdentityLength + 2).ToArray();
                ValidatePm1Bag(newBag);
                try
                {
                    Write(memory, items, newBag);
                    Write(memory, gold, incoming.Skip(Pm1IdentityLength).Take(2).ToArray());
                }
                catch
                {
                    Write(memory, items, bagBefore);
                    Write(memory, gold, goldBefore);
                    throw;
                }
                return incoming;
            }
            finally { ResumeThread(thread); }
        }
    }

    private static void ValidatePm1Bag(byte[] bag)
    {
        if (BitConverter.ToUInt16(bag, 0) != 20 || BitConverter.ToUInt16(bag, 2) > 20)
            throw new InvalidDataException("一代紀錄的物品欄格式不符。");
    }
}
