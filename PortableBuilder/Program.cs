using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyVersion("0.1.4.0")]
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 0)
        {
            var utf8 = new System.Text.UTF8Encoding(false);
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true });
            Console.SetError(new StreamWriter(Console.OpenStandardError(), utf8) { AutoFlush = true });
            if ((args.Length != 4 && args.Length != 5) || (args[0] != "--build" && args[0] != "--build-midi"))
            {
                Console.Error.WriteLine("Usage: --build | --build-midi <disc12-iso-or-drive> <disc3-iso-or-drive> <new-output-folder> [repair-folder]");
                return 2;
            }
            try
            {
                PortableBuild.Run(args[1], args[2], args[3], args.Length == 5 ? args[4] : null,
                    delegate(int percent, string message) { if (percent >= 84) Console.WriteLine(message); }, null, args[0]=="--build-midi");
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error.Message); return 1; }
        }

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new BuilderWindow());
        return 0;
    }
}

internal sealed class BuilderWindow : Form
{
    private readonly TextBox first = new TextBox();
    private readonly TextBox third = new TextBox();
    private readonly TextBox output = new TextBox();
    private readonly TextBox repair = new TextBox();
    private readonly ProgressBar progress = new ProgressBar();
    private readonly TextBox status = new TextBox();
    private bool includeMidi;
    private readonly Button build = new Button();
    private readonly BackgroundWorker worker = new BackgroundWorker();

    public BuilderWindow()
    {
        Text = "PMC123 隨身版建置工具 v0.1.4 Beta";
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = SystemFonts.MessageBoxFont;
        ClientSize = new Size(710, 357);
        MinimumSize = new Size(620, 385);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14), ColumnCount = 3 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 132));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        Controls.Add(layout);

        var note = new Label { AutoSize = true, Text = "選原版 ISO 或光碟機。只有一台光碟機時，兩欄選同一代號。" };
        AddWide(layout, note, 0, 32);
        AddPath(layout, "一、二代合輯來源", first, false, 1);
        AddPath(layout, "三代來源", third, false, 2);
        AddPath(layout, "輸出上層資料夾", output, true, 3);
        AddPath(layout, "補檔資料夾（選用）", repair, true, 4);
        output.Text = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var opticalDrives = Array.FindAll(DriveInfo.GetDrives(),
            delegate(DriveInfo drive) { return drive.DriveType == DriveType.CDRom; });
        if (opticalDrives.Length == 1)
            first.Text = third.Text = opticalDrives[0].RootDirectory.FullName;

        var midi = new CheckBox { Text="二代加製 MIDI A · 31 首 MP3（首次需下載工具）", AutoSize=true, Dock=DockStyle.Left };
        layout.Controls.Add(midi,0,5);
        layout.SetColumnSpan(midi,2);
        build.Text = "驗證並建置";
        build.AutoSize = true;
        build.Anchor = AnchorStyles.Right;
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 37));
        layout.Controls.Add(build, 2, 5);
        build.Margin = Padding.Empty;
        AcceptButton = build;
        build.Click += delegate(object sender, EventArgs e) { includeMidi=midi.Checked; StartBuild(sender,e); };

        progress.Dock = DockStyle.Fill;
        AddWide(layout, progress, 6, 25);
        status.Dock = DockStyle.Fill;
        status.ReadOnly = true;
        status.Multiline = true;
        status.ScrollBars = ScrollBars.Vertical;
        status.Text = "輸出會放在所選位置的 PMC123-Portable 資料夾。";
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(status, 0, 7);
        layout.SetColumnSpan(status, 3);

        worker.WorkerReportsProgress = true;
        worker.DoWork += delegate(object sender, DoWorkEventArgs e)
        {
            var paths = (string[])e.Argument;
            e.Result = PortableBuild.Run(paths[0], paths[1], paths[2], paths[3],
                delegate(int value, string message) { worker.ReportProgress(value, message); }, ConfirmDiscSwap, includeMidi);
        };
        worker.ProgressChanged += delegate(object sender, ProgressChangedEventArgs e)
        {
            progress.Value = e.ProgressPercentage;
            status.Text = (string)e.UserState;
        };
        worker.RunWorkerCompleted += delegate(object sender, RunWorkerCompletedEventArgs e)
        {
            build.Enabled = true;
            status.Text = e.Error == null ? "建置完成" + Environment.NewLine + e.Result : e.Error.Message;
        };
        FormClosing += delegate(object sender, FormClosingEventArgs e)
        {
            if (worker.IsBusy) { e.Cancel = true; status.Text = "正在建置，請等待完成。"; }
        };
    }

    private static void AddWide(TableLayoutPanel layout, Control control, int row, int height)
    {
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        layout.Controls.Add(control, 0, row);
        layout.SetColumnSpan(control, 3);
    }

    private void AddPath(TableLayoutPanel layout, string label, TextBox field, bool folder, int row)
    {
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        layout.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
        field.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        field.AccessibleName = label;
        layout.Controls.Add(field, 1, row);

        var browse = new Button { Text = "瀏覽…", Anchor = AnchorStyles.Left | AnchorStyles.Right,
            AccessibleName = "瀏覽 " + label };
        layout.Controls.Add(browse, 2, row);
        browse.Click += delegate
        {
            if (folder)
            {
                using (var picker = new FolderBrowserDialog { Description = label })
                    if (picker.ShowDialog(this) == DialogResult.OK) field.Text = picker.SelectedPath;
            }
            else
            {
                ShowMediaPicker(browse, field);
            }
        };
    }

    private void ShowMediaPicker(Button owner, TextBox field)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("選擇 ISO 檔…", null, delegate
        {
            using (var picker = new OpenFileDialog { Filter = "ISO 光碟映像 (*.iso)|*.iso", CheckFileExists = true })
                if (picker.ShowDialog(this) == DialogResult.OK) field.Text = picker.FileName;
        });
        foreach (DriveInfo drive in DriveInfo.GetDrives())
        {
            if (drive.DriveType != DriveType.CDRom)
                continue;
            string root = drive.RootDirectory.FullName;
            menu.Items.Add("使用光碟機 " + root, null, delegate { field.Text = root; });
        }
        menu.Closed += delegate { BeginInvoke((Action)delegate { menu.Dispose(); }); };
        menu.Show(owner, new Point(0, owner.Height));
    }

    private bool ConfirmDiscSwap(string drive)
    {
        return (bool)Invoke((Func<bool>)delegate
        {
            return MessageBox.Show(this,
                "第一片已讀取完畢。請在 " + drive + " 換上三代原版光碟。" + Environment.NewLine +
                "等檔案總管顯示 PM3xp_v.20 後，再按確定。",
                "請換到三代光碟", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) == DialogResult.OK;
        });
    }

    private void StartBuild(object sender, EventArgs e)
    {
        if (!DiscSource.IsAvailable(first.Text.Trim()) || !DiscSource.IsAvailable(third.Text.Trim()) || !Directory.Exists(output.Text) ||
            (repair.Text.Length != 0 && !Directory.Exists(repair.Text)))
        {
            status.Text = "請確認兩個來源是 ISO 檔或光碟機，且所選資料夾可讀取。";
            return;
        }
        build.Enabled = false;
        progress.Value = 0;
        status.Text = "開始讀取原版媒體…";
        worker.RunWorkerAsync(new[] { first.Text.Trim(), third.Text.Trim(), Path.Combine(output.Text, "PMC123-Portable"), repair.Text });
    }
}
