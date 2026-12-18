using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

internal sealed class LargeWindow : Form
{
    private readonly IntPtr game;
    private readonly int generation;
    private readonly Size sourceSize;
    private readonly Process process;
    private readonly Timer mousePress = new Timer { Interval = 65 };
    private readonly Timer mouseRelease = new Timer { Interval = 90 };
    private MouseButtons pressed;
    private bool sentMouseDown, releasedMouse;
    private IntPtr lastMousePoint;
    private readonly Timer refresh = new Timer { Interval = 32 };
    private readonly MenuStrip menu = new MenuStrip();
    private readonly ToolStripMenuItem display = new ToolStripMenuItem("大視窗");
    private readonly ToolStripMenuItem actualSize = new ToolStripMenuItem { Enabled = false };
    private int requestedHeight = 1080;
    private readonly Stopwatch profiling = Environment.GetEnvironmentVariable("PMC123_PROFILE") == "1" ? Stopwatch.StartNew() : null;
    private int capturedFrames, changedFrames;
    private bool dragging;
    private readonly Canvas canvas;
    private readonly Stopwatch startup = Stopwatch.StartNew();
    private readonly string logPath;
    private readonly Point originalLocation;
    private WindowCapture capture;
    private IntPtr presentation;
    private IntPtr sourceMenu;
    private DateTime frameTime;
    private bool shown, closing, nativeDialog;
    private bool movingSource, parked, hostMinimized;
    private int dialogMenuState = -1;
    private readonly Pm2CaptureRecovery pm2Recovery = new Pm2CaptureRecovery();
    private DateTime pm2RefreshDeadline;


    [STAThread]
    private static void Main(string[] args)
    {
        try
        {
            Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string entry = Path.GetFileNameWithoutExtension(Application.ExecutablePath);
            if (String.Equals(entry, "Start-PM1-LargeWindow", StringComparison.OrdinalIgnoreCase) || String.Equals(entry, "Start-PM1-GameplayLab", StringComparison.OrdinalIgnoreCase))
            {
                RunEarlierGame(1, args);
                return;
            }
            if (String.Equals(entry, "Start-PM2-LargeWindow", StringComparison.OrdinalIgnoreCase) || String.Equals(entry, "Start-PM2-GameplayLab", StringComparison.OrdinalIgnoreCase))
            {
                RunEarlierGame(2, args);
                return;
            }
            if (args.Length > 1 || (args.Length == 1 && args[0] != "--intro" && args[0] != "--skip-intro"))
                throw new ArgumentException("使用 --intro 播放原版開場，或用 --skip-intro 跳過。");
            string root = AppDomain.CurrentDomain.BaseDirectory;
            bool intro = args.Length == 0 || args[0] == "--intro";
            const string compatibilityFolder = ".pm3-large-compat";
            string gameBinary = intro ? "PM3WIN-4K.exe" : "PM3WIN-Quick.exe";
            if (!File.Exists(Path.Combine(root, compatibilityFolder, "PM3MAP.dll")) ||
                !File.Exists(Path.Combine(root, compatibilityFolder, gameBinary)))
            {
                using (PmcPm3Launcher.StartGame(intro, ".pm3-compat")) { }
                return;
            }
            using (Process game = PmcPm3Launcher.StartGame(intro, compatibilityFolder))
            {
                var deadline = Stopwatch.StartNew();
                while (!game.HasExited && deadline.Elapsed < TimeSpan.FromSeconds(20))
                {
                    IntPtr window = FindMain(game.Id);
                    if (window != IntPtr.Zero)
                    {
                        using (var view = new LargeWindow(game, window, root, 3))
                            Application.Run(view);
                        return;
                    }
                    Thread.Sleep(50);
                }
                if (game.HasExited)
                {
                    using (PmcPm3Launcher.StartGame(intro, ".pm3-compat")) { }
                    return;
                }
                throw new InvalidOperationException("未找到遊戲視窗。若遊戲已啟動，可繼續使用普通視窗。");
            }
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message, "美少女夢工場大視窗", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    private static void RunEarlierGame(int generation, string[] args)
    {
        if (args.Length != 0) throw new ArgumentException("此大視窗入口不需要啟動參數。");
        string root = AppDomain.CurrentDomain.BaseDirectory;
        string stock = Path.Combine(root, "Start-PM" + generation + ".exe");
        string executable = generation == 1 ? Path.Combine(root, "PMWin-large.exe") : Path.Combine(root, "Start-PM2-LargeSession.exe");
        if (!File.Exists(executable))
        {
            using (Process.Start(stock)) { }
            return;
        }
        string processName = generation == 1 ? "PMWin-large" : "otvdmw";
        if (Process.GetProcessesByName(processName).Length != 0)
            throw new InvalidOperationException("請先關閉執行中的遊戲視窗。");
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, WorkingDirectory = root };
        start.EnvironmentVariables["__COMPAT_LAYER"] = "HIGHDPIAWARE";
        using (Process launcher = Process.Start(start))
        {
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed.TotalSeconds < 60 && !launcher.HasExited)
            {
                foreach (Process game in Process.GetProcessesByName(processName))
                using (game)
                {
                    IntPtr window = FindMain(game.Id, generation);
                    if (window == IntPtr.Zero) continue;
                    using (var view = new LargeWindow(game, window, root, generation))
                        Application.Run(view);
                    return;
                }
                Thread.Sleep(60);
            }
        }
    }

    private LargeWindow(Process process, IntPtr game, string root, int generation)
    {
        this.process = process;
        this.game = game;
        this.generation = generation;
        logPath = Path.Combine(root, "PM" + generation + "-LargeWindow.log");
        Rectangle source = Native.Outer(game);
        sourceSize = Native.Client(game).Size;
        canvas = new Canvas(sourceSize) { ProfilePainting = profiling != null };
        originalLocation = source.Location;
        var monitor = Screen.FromHandle(game);
        uint dpi = Native.GetDpiForWindow(game);
        Text = (generation == 3 ? "美少女夢工場～夢幻妖精～" : "美少女夢工場 " + generation) + " · 大視窗";
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        KeyPreview = true;
        menu.ShowItemToolTips = false;
        menu.Font = new Font(SystemFonts.MenuFont.FontFamily, 9F);
        Controls.Add(canvas);
        Controls.Add(menu);
        var status = new StatusStrip { SizingGrip = true, GripStyle = ToolStripGripStyle.Hidden };
        Controls.Add(status);
        MainMenuStrip = menu;
        var sizes = new ToolStripMenuItem("畫面大小");
        sizes.DropDownItems.Add(String.Format("原生（{0}×{1}）", sourceSize.Width, sourceSize.Height),
            null, delegate { ApplySize(sourceSize.Height); });
        foreach (int height in new[] { 720, 1080, 1440 })
        {
            int target = height;
            sizes.DropDownItems.Add(height == 1080 ? "1080p（預設）" : target + "p",
                null, delegate { ApplySize(target); });
        }
        sizes.DropDownItems.Add(new ToolStripSeparator());
        sizes.DropDownItems.Add(actualSize);
        display.DropDownItems.Add(sizes);
        AddFilter(display, "雙三次（預設）", FrameFilter.Bicubic);
        AddFilter(display, "銳利雙線性", FrameFilter.SharpBilinear);
        AddFilter(display, "CRT（淡掃描線）", FrameFilter.Crt);
        string comparison = Environment.GetEnvironmentVariable("PMC123_COMPARE_OUTPUT");
        if (!String.IsNullOrWhiteSpace(comparison))
        {
            sizes.DropDownItems.Insert(4, new ToolStripMenuItem("工作區上限（測試）", null, delegate { ApplySize(4096); }));
            AddFilter(display, "雙線性（對照）", FrameFilter.Bilinear);
            AddFilter(display, "最近鄰（對照）", FrameFilter.Nearest);
            display.DropDownItems.Add("比較目前畫面", null, delegate
            {
                try { canvas.WriteComparison(comparison); }
                catch (Exception error) { Log("comparison: " + error.Message); }
            });
        }
        display.DropDownItems.Add(new ToolStripSeparator());
        display.DropDownItems.Add("普通視窗", null, delegate { ReturnToNormal(null); });
        menu.Items.Add(display);
        RebuildMenu();
#if GAMEPLAY_EXPERIMENT
        var result = new ToolStripStatusLabel();
        status.Items.Add(result);
        GameplayExperiment.AddMenus(menu, process, game, root, generation, this, Log, message => result.Text = message,
            delegate { return shown && !closing && !nativeDialog && !movingSource; });
#endif

        Rectangle work = monitor.WorkingArea;
        StartPosition = FormStartPosition.Manual;
        Location = new Point(work.Left + work.Width / 2, work.Top + work.Height / 2);
        canvas.Dock = DockStyle.Fill;
        PerformLayout();
        ApplySize(1080, work);
        Location = new Point(work.Left + (work.Width - Width) / 2, work.Top + (work.Height - Height) / 2);
        canvas.MouseDown += delegate(object s, MouseEventArgs e) { SendMouse(e, e.Button == MouseButtons.Right ? 0x0204u : 0x0201u); };
        canvas.MouseUp += delegate(object s, MouseEventArgs e) { SendMouse(e, e.Button == MouseButtons.Right ? 0x0205u : 0x0202u); };
        if (generation != 3)
            canvas.MouseMove += delegate(object sender, MouseEventArgs e)
            {
                Rectangle bounds = canvas.ImageBounds;
                if (!shown || nativeDialog || !bounds.Contains(e.Location)) return;
                int x = (e.X - bounds.Left) * sourceSize.Width / bounds.Width;
                int y = (e.Y - bounds.Top) * sourceSize.Height / bounds.Height;
                int buttons = sentMouseDown ? (pressed == MouseButtons.Left ? 1 : 2) : 0;
                Native.PostMessage(game, 0x0200, (IntPtr)buttons, (IntPtr)((y << 16) | x));
            };
        mousePress.Tick += delegate { PressMouse(); };
        mouseRelease.Tick += delegate { ReleaseMouse(); };
        canvas.Resize += delegate { DescribeSize(); canvas.Invalidate(); };
        ResizeBegin += delegate { Profile(false); dragging = true; };
        ResizeEnd += delegate { Profile(true); dragging = false; requestedHeight = 0; DescribeSize(); Log("resize; outer=" + Bounds + "; render=" + canvas.ImageBounds.Size); };
        menu.MenuActivate += delegate { RebuildMenu(); };
        Activated += delegate
        {
            if (shown && generation != 3 && !nativeDialog)
                Native.PostMessage(game, 0x001c, (IntPtr)1, IntPtr.Zero);
        };
        Deactivate += delegate { ReleaseMouse(); };
        KeyDown += delegate(object s, KeyEventArgs e) { SendKey(e, 0x0100); };
        KeyUp += delegate(object s, KeyEventArgs e) { SendKey(e, 0x0101); };
        KeyPress += delegate(object s, KeyPressEventArgs e)
        {
            if (!menu.ContainsFocus && !nativeDialog)
                Native.PostMessage(game, 0x0102, (IntPtr)e.KeyChar, (IntPtr)1);
        };
        Shown += delegate { ApplySize(requestedHeight, monitor.WorkingArea); refresh.Start(); };
        LocationChanged += delegate { PositionSource(); };
        Resize += delegate
        {
            if (!shown || closing)
                return;
            // Shell "minimize all" can deliver Resize inside a synchronous input callback.
            // Never create or close WinRT capture objects here; Tick handles that after return.
            if (WindowState == FormWindowState.Minimized)
            {
                hostMinimized = true;
                return;
            }
            if (!hostMinimized) PositionSource();
        };
        refresh.Tick += Tick;
        Log(String.Format("source outer={0}; client={1}; monitor={2}; work={3}; dpi={4}",
            source, Native.Client(game), monitor.Bounds, work, dpi));
    }

    private void AddFilter(ToolStripMenuItem display, string caption, FrameFilter filter)
    {
        var item = new ToolStripMenuItem(caption);
        item.Click += delegate { Profile(dragging); canvas.Filter = filter; canvas.Invalidate(); Log("filter=" + filter); };
        display.DropDownOpening += delegate { item.Checked = canvas.Filter == filter; };
        display.DropDownItems.Add(item);
    }

    private void ApplySize(int height)
    {
        WindowState = FormWindowState.Normal;
        ApplySize(height, Screen.FromHandle(Handle).WorkingArea);
    }

    private void ApplySize(int height, Rectangle work)
    {
        requestedHeight = height;
        int chromeX = Math.Max(0, Width - canvas.Width);
        int chromeY = Math.Max(0, Height - canvas.Height);
        int width = Canvas.WidthForHeight(sourceSize, height);
        Size available = new Size(Math.Min(width, work.Width - chromeX), Math.Min(height, work.Height - chromeY));
        Size size = Canvas.Fit(available, sourceSize);
        int outerWidth = size.Width + chromeX, outerHeight = size.Height + chromeY;
        int x = Math.Max(work.Left, Math.Min(Left, work.Right - outerWidth));
        int y = Math.Max(work.Top, Math.Min(Top, work.Bottom - outerHeight));
        SetBounds(x, y, outerWidth, outerHeight);
        DescribeSize();
        Log("requested height=" + height + "; outer=" + Bounds + "; render=" + canvas.ImageBounds.Size);
    }

    private void DescribeSize()
    {
        Size size = canvas.ImageBounds.Size;
        actualSize.Text = String.Format(requestedHeight > size.Height ? "依工作區縮至 {0}×{1}" : "實際 {0}×{1}",
            size.Width, size.Height);
    }

    protected override void WndProc(ref Message message)
    {
        const int WmSizing = 0x0214;
        if (message.Msg == WmSizing && message.LParam != IntPtr.Zero)
        {
            Rectangle work = Screen.FromHandle(Handle).WorkingArea;
            var rect = (Native.Rect)Marshal.PtrToStructure(message.LParam, typeof(Native.Rect));
            int edge = message.WParam.ToInt32();
            if (rect.Right - rect.Left > work.Width)
            {
                if (edge == 1 || edge == 4 || edge == 7) rect.Left = rect.Right - work.Width;
                else rect.Right = rect.Left + work.Width;
            }
            if (rect.Bottom - rect.Top > work.Height)
            {
                if (edge == 3 || edge == 4 || edge == 5) rect.Top = rect.Bottom - work.Height;
                else rect.Bottom = rect.Top + work.Height;
            }
            Marshal.StructureToPtr(rect, message.LParam, false);
        }
        base.WndProc(ref message);
    }

    private static IntPtr FindMain(int pid, int generation = 3)
    {
        IntPtr best = IntPtr.Zero;
        Native.EnumWindows(delegate(IntPtr hwnd, IntPtr unused)
        {
            string className = Native.ClassName(hwnd);
            var size = Native.Client(hwnd).Size;
            bool expected = generation == 3 ? className.StartsWith("PM3JP_", StringComparison.Ordinal) :
                (generation == 1 ? className.StartsWith("Afx:", StringComparison.Ordinal) : size.Width >= 600);
            if (expected && Native.BelongsTo(hwnd, pid) && Native.IsWindowVisible(hwnd) &&
                Native.GetWindow(hwnd, 4) == IntPtr.Zero && size.Width >= 480 && size.Height >= 360)
                best = hwnd;
            return best == IntPtr.Zero;
        }, IntPtr.Zero);
        return best;
    }

    private IntPtr FindPresentation()
    {
        if (generation != 3) return game;
        IntPtr best = IntPtr.Zero;
        Native.EnumWindows(delegate(IntPtr hwnd, IntPtr unused)
        {
            if (Native.BelongsTo(hwnd, process.Id) && Native.IsWindowVisible(hwnd) &&
                Native.GetWindow(hwnd, 4) == game && Native.ClassName(hwnd) == "DDrawCompatPresentationWindow")
            {
                Rectangle rect = Native.Outer(hwnd);
                if (rect.Width >= 640 && rect.Height >= 480)
                    best = hwnd;
            }
            return best == IntPtr.Zero;
        }, IntPtr.Zero);
        return best;
    }

    private void Tick(object sender, EventArgs args)
    {
        if (process.HasExited || !Native.IsWindow(game))
        {
            Log("native process exited");
            closing = true;
            Close();
            return;
        }
        // COM cannot make a synchronous outgoing call while the window is handling an
        // unreplied SendMessage from the shell. Run all capture lifecycle work from the timer.
        if ((Native.InSendMessageEx(IntPtr.Zero) & 9) == 1)
            return;
        try
        {
            if (WindowState == FormWindowState.Minimized)
            {
                if (shown && !parked)
                {
                    parked = true;
                    StopCapture();
                    if (!Native.IsIconic(game))
                    {
                        Rectangle desktop = SystemInformation.VirtualScreen;
                        Native.SetWindowPos(game, IntPtr.Zero, desktop.Right + 16, desktop.Bottom + 16, 0, 0, 0x4015);
                    }
                    Log("host minimized; capture paused");
                }
                return;
            }
            if (parked || hostMinimized)
            {
                parked = hostMinimized = false;
                StopCapture();
                frameTime = DateTime.UtcNow;
                if (shown && generation == 2) pm2RefreshDeadline = frameTime.AddSeconds(5);
                if (shown && !Native.IsIconic(game)) PositionSource(true);
                Log("host restored; restarting capture");
            }
            UpdateDialogState();
            if (nativeDialog || !Native.IsWindow(game))
                return;
            if (generation == 2)
            {
                var action = pm2Recovery.Update(DateTime.UtcNow,
                    Native.IsIconic(game), StopCapture, delegate { return Native.ShowWindowAsync(game, 4); }, Log);
                if (action == Pm2CaptureRecovery.Action.Waiting)
                    return;
                if (action == Pm2CaptureRecovery.Action.Restored)
                {
                    frameTime = DateTime.UtcNow;
                    pm2RefreshDeadline = frameTime.AddSeconds(5);
                    if (shown) PositionSource(true);
                }
            }
            Rectangle client = Native.Client(game);
            if (client.IsEmpty) return;
            if (client.Size != sourceSize)
                throw new InvalidOperationException("原遊戲視窗已變更尺寸。");
            if (capture == null || !Native.IsWindow(presentation) || !Native.IsWindowVisible(presentation))
            {
                StopCapture();
                presentation = FindPresentation();
                if (presentation == IntPtr.Zero)
                {
                    if ((!shown && startup.Elapsed.TotalSeconds > 10) ||
                        (shown && DateTime.UtcNow - frameTime > TimeSpan.FromSeconds(5)))
                        throw new InvalidOperationException("找不到遊戲繪製的畫面。");
                    return;
                }
                capture = new WindowCapture(presentation);
                Log(String.Format("capturing presentation {0} ({1}×{2})", presentation, capture.Width, capture.Height));
            }
            Rectangle crop = SourceCrop();
            if (crop.Size != sourceSize)
                throw new InvalidOperationException("畫面範圍不完整。");
            bool changed = false;
            if (capture.Read((data, pitch) => changed = canvas.UpdateFrame(data, pitch, crop)))
            {
                frameTime = DateTime.UtcNow;
                pm2RefreshDeadline = default(DateTime);
                if (!shown)
                {
                    if (!Native.SetProp(game, "PMC123.LargeWindow.Canvas", canvas.Handle))
                        throw new InvalidOperationException("無法在遊戲視窗註冊滑鼠座標。");
                    shown = true;
                    // Show only after the first valid frame has been delivered.
                    Opacity = 1;
                    Activate();
                    if (generation != 3 && Native.GetForegroundWindow() == Handle)
                        Native.PostMessage(game, 0x001c, (IntPtr)1, IntPtr.Zero);
                    PositionSource();
                    Log("first frame; host outer=" + Bounds + "; render=" + canvas.ImageBounds.Size);
                }
                if (profiling != null) { capturedFrames++; if (changed) changedFrames++; }
                if (changed) canvas.Invalidate();
            }
            else if (!shown && startup.Elapsed.TotalSeconds > 10)
                throw new InvalidOperationException("擷取未在時間內收到畫面。");
            if (generation == 2 && pm2RefreshDeadline != default(DateTime) &&
                DateTime.UtcNow >= pm2RefreshDeadline)
                throw new InvalidOperationException("二代大視窗未能重新擷取，改以普通視窗繼續。");
            if (profiling != null && profiling.Elapsed.TotalSeconds >= 5) Profile(dragging);
        }
        catch (Exception error)
        {
            if (process.HasExited || !Native.IsWindow(game)) return;
            ReturnToNormal(error.Message);
        }
    }

    private void Profile(bool duringDrag)
    {
        if (profiling == null) return;
        if (capturedFrames > 0 || canvas.PaintCount > 0)
            Log(String.Format("profile {0} {1} {2:0.0}s capture={3} changed={4} paints={5} avg={6:0.00}ms max={7:0.00}ms drag={8}",
                canvas.Filter, canvas.ImageBounds.Size, profiling.Elapsed.TotalSeconds, capturedFrames,
                changedFrames, canvas.PaintCount, canvas.PaintCount == 0 ? 0 : canvas.PaintMilliseconds / canvas.PaintCount,
                canvas.MaxPaintMilliseconds, duringDrag));
        capturedFrames = changedFrames = 0;
        canvas.PaintCount = 0;
        canvas.PaintMilliseconds = canvas.MaxPaintMilliseconds = 0;
        profiling.Restart();
    }

    private void StopCapture()
    {
        if (capture == null) return;
        capture.Dispose();
        capture = null;
    }

    private Rectangle SourceCrop()
    {
        Point top = new Point();
        Native.ClientToScreen(game, ref top);
        Rectangle origin = Native.Composed(presentation);
        return Rectangle.Intersect(new Rectangle(0, 0, capture.Width, capture.Height),
            new Rectangle(top - (Size)origin.Location, sourceSize));
    }

    private void PositionSource(bool restack = false)
    {
        if (!shown || closing || movingSource || nativeDialog || WindowState == FormWindowState.Minimized)
            return;
        movingSource = true;
        try
        {
            Rectangle source = Native.Outer(game);
            Rectangle position = Bounds;
            int x = position.Left + (position.Width - source.Width) / 2;
            int y = position.Top + (position.Height - source.Height) / 2;
            if (restack || source.X != x || source.Y != y)
                Native.SetWindowPos(game, Handle, x, y, 0, 0, 0x0011);
        }
        finally { movingSource = false; }
    }

    private void UpdateDialogState()
    {
        IntPtr dialog = IntPtr.Zero;
        bool hostSeen = false, sourceInFront = false;
        Native.EnumWindows(delegate(IntPtr hwnd, IntPtr unused)
        {
            if (hwnd == Handle) hostSeen = true;
            if (hwnd == game && !hostSeen) sourceInFront = true;
            if (dialog == IntPtr.Zero && hwnd != game && Native.BelongsTo(hwnd, process.Id) && Native.IsWindowVisible(hwnd) &&
                Native.GetAncestor(hwnd, 3) == game && Native.ClassName(hwnd) != "DDrawCompatPresentationWindow")
                dialog = hwnd;
            return true;
        }, IntPtr.Zero);
        if (dialog != IntPtr.Zero && shown)
        {
            // Preserve the popup's native focus while keeping its owner covered.
            IntPtr focus = Native.GetForegroundWindow();
            bool hostFocused = focus == Handle;
            if (sourceInFront)
                Native.SetWindowPos(game, Handle, 0, 0, 0, 0, 0x0213);
            if (hostFocused || (sourceInFront && Native.BelongsTo(focus, process.Id)))
                Native.SetWindowPos(dialog, IntPtr.Zero, 0, 0, 0, 0, 0x0213);
            if (hostFocused)
                Native.SetForegroundWindow(dialog);
        }
        if (dialog != IntPtr.Zero && !nativeDialog)
        {
            nativeDialog = true;
            Log("native owned window opened: " + Native.ClassName(dialog));
        }
        else if (dialog == IntPtr.Zero && nativeDialog)
        {
            nativeDialog = false;
            if (Native.BelongsTo(Native.GetForegroundWindow(), process.Id))
                Activate();
            PositionSource(true);
            Log("native owned window closed");
        }
        else if (dialog == IntPtr.Zero && sourceInFront && shown)
        {
            // The AVI backend can raise the source without opening a dialog.
            if (Native.BelongsTo(Native.GetForegroundWindow(), process.Id)) Activate();
            PositionSource(true);
        }
    }

    private void RebuildMenu()
    {
        IntPtr current = Native.GetMenu(game);
        if (current == IntPtr.Zero || current == sourceMenu)
            return;
        sourceMenu = current;
        while (menu.Items.IndexOf(display) > 0)
        {
            ToolStripItem item = menu.Items[0];
            menu.Items.RemoveAt(0);
            item.Dispose();
        }
        for (int i = 0; i < Native.GetMenuItemCount(current); ++i)
        {
            string text = Native.MenuText(current, i);
            // The original display-mode choices can enter a desktop-sized exclusive mode.
            if (generation == 3 && IsDisplayMenu(text)) continue;
            var item = BuildItem(current, i);
            if (item != null) menu.Items.Insert(menu.Items.IndexOf(display), item);
        }
        // Disable the source display-mode menu until returning to the ordinary window.
        for (int i = 0; i < Native.GetMenuItemCount(current); ++i)
        {
            string text = Native.MenuText(current, i);
            if (IsDisplayMenu(text))
            {
                dialogMenuState = Native.EnableMenuItem(current, (uint)i, 0x403);
                Native.DrawMenuBar(game);
                break;
            }
        }
    }

    private bool IsDisplayMenu(string title)
    {
        return generation == 3 && (title.Contains("畫面模式") || title.Contains("畫面方式"));
    }

    private ToolStripItem BuildItem(IntPtr parent, int position)
    {
        uint state = Native.GetMenuState(parent, (uint)position, 0x400);
        IntPtr submenu = Native.GetSubMenu(parent, position);
        if (submenu == IntPtr.Zero && (state & 0x800) != 0) return new ToolStripSeparator();
        string label = Native.MenuText(parent, position);
        if (label.Length == 0) return null;
        var item = new ToolStripMenuItem(label.Split('\t')[0]);
        item.Checked = (state & 8) != 0;
        if (submenu != IntPtr.Zero)
        {
            item.DropDownOpening += delegate
            {
                foreach (ToolStripItem current in item.DropDownItems)
                {
                    uint index = (uint)item.DropDownItems.IndexOf(current);
                    current.Enabled = (Native.GetMenuState(submenu, index, 0x400) & 3) == 0;
                    var commandItem = current as ToolStripMenuItem;
                    if (commandItem != null) commandItem.Checked = (Native.GetMenuState(submenu, index, 0x400) & 8) != 0;
                }
            };
            for (int i = 0; i < Native.GetMenuItemCount(submenu); ++i)
            {
                var child = BuildItem(submenu, i);
                if (child != null) item.DropDownItems.Add(child);
            }
        }
        else
        {
            uint command = Native.GetMenuItemID(parent, position);
            item.Click += delegate
            {
                if (!nativeDialog && command != UInt32.MaxValue)
                    Native.PostMessage(game, 0x0111, (IntPtr)command, IntPtr.Zero);
            };
        }
        return item;
    }

    private void SendMouse(MouseEventArgs e, uint message)
    {
        if (!shown || nativeDialog)
            return;
        if (message == 0x202 || message == 0x205)
        {
            if (pressed == e.Button)
            {
                releasedMouse = true;
                if (sentMouseDown) mouseRelease.Start();
            }
            return;
        }
        Rectangle bounds = canvas.ImageBounds;
        if (!bounds.Contains(e.Location) || (e.Button != MouseButtons.Left && e.Button != MouseButtons.Right))
            return;

        ReleaseMouse();
        int x = (e.X - bounds.Left) * sourceSize.Width / bounds.Width;
        int y = (e.Y - bounds.Top) * sourceSize.Height / bounds.Height;
        lastMousePoint = (IntPtr)((y << 16) | x);
        if (!Native.SetProp(game, "PMC123.LargeWindow.PressedPoint", IntPtr.Add(lastMousePoint, 1)))
            return;

        // PM3 updates the selected control during a cursor poll, then polls
        // its button flags independently. Feed the click point before the pulse.
        pressed = e.Button;
        mousePress.Start();
        Log(String.Format("mouse {0},{1} -> source {2},{3}", e.X, e.Y, x, y));
    }

    private void PressMouse()
    {
        mousePress.Stop();
        if (pressed == MouseButtons.None) return;
        bool left = pressed == MouseButtons.Left;
        if (generation != 3)
            Native.PostMessage(game, 0x0200, IntPtr.Zero, lastMousePoint);
        sentMouseDown = Native.PostMessage(game, left ? 0x201u : 0x204u, (IntPtr)(left ? 1 : 2), lastMousePoint);
        if (sentMouseDown)
            Native.SetProp(game, "PMC123.LargeWindow.MouseButton", (IntPtr)(left ? 1 : 2));
        if (releasedMouse || !sentMouseDown) mouseRelease.Start();
    }

    private void ReleaseMouse()
    {
        mousePress.Stop();
        mouseRelease.Stop();
        if (pressed == MouseButtons.None) return;
        if (sentMouseDown)
            Native.PostMessage(game, pressed == MouseButtons.Left ? 0x202u : 0x205u, IntPtr.Zero, lastMousePoint);
        Native.RemoveProp(game, "PMC123.LargeWindow.MouseButton");
        Native.RemoveProp(game, "PMC123.LargeWindow.PressedPoint");
        pressed = MouseButtons.None;
        sentMouseDown = releasedMouse = false;
    }

    private void SendKey(KeyEventArgs e, uint message)
    {
        if (!menu.ContainsFocus && !nativeDialog && !e.Alt && e.KeyCode != Keys.F11)
            Native.PostMessage(game, message, (IntPtr)e.KeyValue, (IntPtr)1);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!closing && Native.IsWindow(game))
        {
            e.Cancel = true;
            if (!nativeDialog)
                Native.PostMessage(game, 0x0112, (IntPtr)0xf060, IntPtr.Zero);
        }
        base.OnFormClosing(e);
    }

    private void ReturnToNormal(string reason)
    {
        Log(reason == null ? "manual return to ordinary window" : "fallback: " + reason);
        closing = true;
        if (Native.IsWindow(game))
        {
            RestoreMenu();
            Native.RemoveProp(game, "PMC123.LargeWindow.Canvas");
            Native.ShowWindow(game, 9);
            Native.SetWindowPos(game, IntPtr.Zero, originalLocation.X, originalLocation.Y, 0, 0, 1);
            Native.SetForegroundWindow(game);
        }
        Close();
    }

    private void RestoreMenu()
    {
        if (dialogMenuState < 0 || sourceMenu == IntPtr.Zero) return;
        for (int i = 0; i < Native.GetMenuItemCount(sourceMenu); ++i)
        {
            string text = Native.MenuText(sourceMenu, i);
            if (!IsDisplayMenu(text)) continue;
            Native.EnableMenuItem(sourceMenu, (uint)i, (uint)(0x400 | (dialogMenuState & 3)));
            Native.DrawMenuBar(game);
            break;
        }
        dialogMenuState = -1;
    }

    private void Log(string line)
    {
        try { File.AppendAllText(logPath, DateTime.Now.ToString("HH:mm:ss.fff ") + line + Environment.NewLine); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ReleaseMouse();
            mouseRelease.Dispose();
            mousePress.Dispose();
            refresh.Dispose();
            StopCapture();
            if (Native.IsWindow(game))
            {
                Native.RemoveProp(game, "PMC123.LargeWindow.Canvas");
                RestoreMenu();
            }
        }
        base.Dispose(disposing);
    }

    protected override void OnLoad(EventArgs e)
    {
        Opacity = 0;
        base.OnLoad(e);
    }

    private sealed class Canvas : Control
    {
        private readonly Bitmap image;
        private bool ready;
        private readonly FrameFilters filters = new FrameFilters();
        private bool filtered;
        private FrameFilter cachedFilter;
        private Size cachedSize;
        private Bitmap cachedImage;
        internal FrameFilter Filter = FrameFilter.Bicubic;
        internal bool ProfilePainting;
        internal int PaintCount;
        internal double PaintMilliseconds, MaxPaintMilliseconds;

        internal Canvas(Size size)
        {
            image = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppRgb);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        internal static int WidthForHeight(Size source, int height)
        {
            return (int)(((long)height * source.Width + source.Height / 2) / source.Height);
        }

        internal static Size Fit(Size available, Size source)
        {
            if (available.Width <= 0 || available.Height <= 0) return Size.Empty;
            int width = Math.Min(available.Width, WidthForHeight(source, available.Height));
            int height = Math.Min(available.Height, (int)(((long)width * source.Height + source.Width / 2) / source.Width));
            return new Size(width, height);
        }

        internal Rectangle ImageBounds
        {
            get
            {
                Size size = Fit(ClientSize, image.Size);
                return new Rectangle(new Point((Width - size.Width) / 2, (Height - size.Height) / 2), size);
            }
        }

        internal unsafe bool UpdateFrame(IntPtr data, int pitch, Rectangle crop)
        {
            BitmapData bits = image.LockBits(new Rectangle(Point.Empty, image.Size), ImageLockMode.ReadWrite, PixelFormat.Format32bppRgb);
            bool changed = !ready;
            try
            {
                int rowBytes = image.Width * sizeof(uint);
                for (int y = 0; y < image.Height; ++y)
                {
                    uint* source = (uint*)((byte*)data + (crop.Top + y) * pitch + crop.Left * sizeof(uint));
                    uint* target = (uint*)((byte*)bits.Scan0 + y * bits.Stride);
                    int x = 0;
                    if (ready)
                    {
                        while (x < image.Width && ((source[x] ^ target[x]) & 0xffffff) == 0)
                            ++x;
                    }
                    if (x == image.Width) continue;
                    Buffer.MemoryCopy(source, target, rowBytes, rowBytes);
                    changed = true;
                }
            }
            finally { image.UnlockBits(bits); }
            ready = true;
            if (changed) filtered = false;
            return changed;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            long start = ProfilePainting ? Stopwatch.GetTimestamp() : 0;
            DrawFrame(e);
            if (!ProfilePainting) return;
            double elapsed = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
            PaintCount++;
            PaintMilliseconds += elapsed;
            MaxPaintMilliseconds = Math.Max(MaxPaintMilliseconds, elapsed);
        }

        private void DrawFrame(PaintEventArgs e)
        {
            e.Graphics.Clear(Color.Black);
            Rectangle area = ImageBounds;
            if (!ready || area.IsEmpty) return;
            if (Filter == FrameFilter.SharpBilinear || Filter == FrameFilter.Crt)
            {
                if (!filtered || cachedSize != area.Size || cachedFilter != Filter)
                {
                    cachedImage = filters.Render(image, area.Size, Filter);
                    cachedFilter = Filter;
                    cachedSize = area.Size;
                    filtered = true;
                }
                e.Graphics.DrawImageUnscaled(cachedImage, area.Location);
                return;
            }
            DrawWithGdi(e.Graphics, area, Filter);
        }

        private void DrawWithGdi(Graphics graphics, Rectangle target, FrameFilter mode)
        {
            graphics.InterpolationMode = mode == FrameFilter.Bicubic ? InterpolationMode.HighQualityBicubic :
                mode == FrameFilter.Bilinear ? InterpolationMode.HighQualityBilinear : InterpolationMode.NearestNeighbor;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            graphics.CompositingMode = CompositingMode.SourceCopy;
            using (var attributes = new ImageAttributes())
            {
                attributes.SetWrapMode(WrapMode.TileFlipXY);
                graphics.DrawImage(image, target, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attributes);
            }
        }

        internal void WriteComparison(string root)
        {
            if (!ready) return;
            string directory = Path.Combine(root, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
            Directory.CreateDirectory(directory);
            var results = new StringBuilder();
            using (var comparisonFilters = new FrameFilters())
            foreach (int height in new[] { 720, 1080, 1440 })
            {
                Size size = new Size(WidthForHeight(image.Size, height), height);
                foreach (FrameFilter mode in Enum.GetValues(typeof(FrameFilter)))
                {
                    var render = Stopwatch.StartNew();
                    if (mode == FrameFilter.SharpBilinear || mode == FrameFilter.Crt)
                    {
                        Bitmap comparison = comparisonFilters.Render(image, size, mode);
                        render.Stop();
                        comparison.Save(Path.Combine(directory, height + "-" + mode + ".png"), ImageFormat.Png);
                    }
                    else
                    {
                        using (var comparison = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppRgb))
                        using (var graphics = Graphics.FromImage(comparison))
                        {
                            DrawWithGdi(graphics, new Rectangle(Point.Empty, size), mode);
                            render.Stop();
                            comparison.Save(Path.Combine(directory, height + "-" + mode + ".png"), ImageFormat.Png);
                        }
                    }
                    results.AppendLine(String.Format("{0}×{1} {2} {3:0.0} ms", size.Width, size.Height, mode, render.Elapsed.TotalMilliseconds));
                }
            }
            File.WriteAllText(Path.Combine(directory, "render-times.txt"), results.ToString());
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                filters.Dispose();
                image.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

internal static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        internal int Left, Top, Right, Bottom;
        internal Rectangle Value { get { return Rectangle.FromLTRB(Left, Top, Right, Bottom); } }
    }

    internal delegate bool WindowVisitor(IntPtr hwnd, IntPtr parameter);
    [DllImport("user32")] internal static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32")] internal static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32")] internal static extern bool EnumWindows(WindowVisitor visitor, IntPtr parameter);
    [DllImport("user32")] internal static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32")] internal static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32")] internal static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32")] internal static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32")] internal static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32")] internal static extern bool ShowWindowAsync(IntPtr hwnd, int command);
    [DllImport("user32")] internal static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32")] internal static extern uint InSendMessageEx(IntPtr reserved);
    [DllImport("user32")] internal static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] internal static extern bool SetWindowPos(IntPtr hwnd, IntPtr above, int x, int y, int width, int height, uint flags);
    [DllImport("user32")] internal static extern bool ClientToScreen(IntPtr hwnd, ref Point point);
    [DllImport("user32", CharSet = CharSet.Unicode)] internal static extern bool SetProp(IntPtr hwnd, string key, IntPtr data);
    [DllImport("user32", CharSet = CharSet.Unicode)] internal static extern IntPtr RemoveProp(IntPtr hwnd, string key);
    [DllImport("user32")] internal static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32")] internal static extern IntPtr GetMenu(IntPtr hwnd);
    [DllImport("user32")] internal static extern int GetMenuItemCount(IntPtr menu);
    [DllImport("user32")] internal static extern uint GetMenuItemID(IntPtr menu, int position);
    [DllImport("user32")] internal static extern uint GetMenuState(IntPtr menu, uint item, uint flags);
    [DllImport("user32")] internal static extern IntPtr GetSubMenu(IntPtr menu, int position);
    [DllImport("user32")] internal static extern int EnableMenuItem(IntPtr menu, uint item, uint flags);
    [DllImport("user32")] internal static extern bool DrawMenuBar(IntPtr hwnd);
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32")] private static extern bool GetClientRect(IntPtr hwnd, out Rect rect);
    [DllImport("dwmapi")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, uint attribute, out Rect rect, int size);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder text, int length);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetMenuString(IntPtr menu, uint item, StringBuilder text, int length, uint flags);

    internal static bool BelongsTo(IntPtr hwnd, int pid)
    {
        int windowPid;
        GetWindowThreadProcessId(hwnd, out windowPid);
        return pid == windowPid;
    }

    internal static Rectangle Outer(IntPtr hwnd) { Rect rect; GetWindowRect(hwnd, out rect); return rect.Value; }
    internal static Rectangle Client(IntPtr hwnd) { Rect rect; GetClientRect(hwnd, out rect); return rect.Value; }
    internal static Rectangle Composed(IntPtr hwnd)
    {
        Rect rect;
        return DwmGetWindowAttribute(hwnd, 9, out rect, Marshal.SizeOf(typeof(Rect))) == 0 ? rect.Value : Outer(hwnd);
    }
    internal static string ClassName(IntPtr hwnd)
    {
        var text = new StringBuilder(256);
        GetClassName(hwnd, text, text.Capacity);
        return text.ToString();
    }
    internal static string MenuText(IntPtr menu, int position)
    {
        var text = new StringBuilder(256);
        GetMenuString(menu, (uint)position, text, text.Capacity, 0x400);
        return text.ToString();
    }
}
