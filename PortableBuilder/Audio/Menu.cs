using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Security.Cryptography;
using System.Drawing;

internal static class AudioMenu
{
    [System.Runtime.InteropServices.DllImport("kernel32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,SetLastError=true)]
    static extern bool MoveFileEx(string a,string b,uint flags);
    static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
    static readonly string Config=Path.Combine(Root,"PM2-MidiAudio.ini");
    static void Verify()
    {
        string dir=Path.Combine(Root,"BgmProfiles","A");
        string[] lines=File.ReadAllLines(Path.Combine(dir,"sha256.txt"));
        if(lines.Length!=31) throw new InvalidDataException("需要完整的 31 首 MIDI A。");
        using(var sha=SHA256.Create())
        for(int i=1;i<=31;i++)
        {
            string name="G"+i.ToString("00")+".mp3";
            using(var f=File.OpenRead(Path.Combine(dir,name)))
            {
                string expected=name+" "+BitConverter.ToString(sha.ComputeHash(f)).Replace("-","");
                if(!expected.Equals(lines[i-1],StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(name+" 驗證失敗，請重新建置或使用 PCM。");
            }
        }
    }
    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        string ini="";
        try { if(File.Exists(Config)) ini=File.ReadAllText(Config); }
        catch(Exception e){MessageBox.Show(e.Message);}
        var form=new Form {Text="美少女夢工場２ · 音源",AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,
            StartPosition=FormStartPosition.CenterScreen,MaximizeBox=false,AutoScaleMode=AutoScaleMode.Dpi};
        var panel=new FlowLayoutPanel {AutoSize=true,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(20)};
        bool ready=File.Exists(Path.Combine(Root,"BgmProfiles","A","sha256.txt"));
        var pcm=new RadioButton {Text="原版 PCM",AutoSize=true,Checked=true};
        var midi=new RadioButton {Text="MIDI 重演 A · GeneralUser GS（MP3）",AutoSize=true,Enabled=ready};
        var large=new CheckBox {Text="大視窗",AutoSize=true,Checked=ini.Contains("Window=Large")};
        var start=new Button {Text="開始遊戲",AutoSize=true};
        panel.Controls.AddRange(new Control[]{pcm,midi,large,new Label{AutoSize=true,
            Text=ready?"切換音源前請先存檔並關閉遊戲。":"未生成 MIDI A，請使用原版 PCM 或重新建置。"},start});
        midi.Checked=ready&&ini.Contains("Mode=MIDI");
        form.Controls.Add(panel);
        form.AcceptButton=start;
        start.Click+=delegate
        {
            try
            {
                using(var mutex=new Mutex(false,@"Local\PMC123-PM2"))
                {
                    bool acquired;
                    try { acquired=mutex.WaitOne(0); } catch(AbandonedMutexException){acquired=true;}
                    if(!acquired)throw new InvalidOperationException("請先關閉二代。");
                    try
                    {
                        if(midi.Checked) Verify();
                        string tmp=Config+"."+Guid.NewGuid().ToString("N");
                        try
                        {
                            File.WriteAllText(tmp,"[Audio]\r\nMode="+(midi.Checked?"MIDI":"PCM")+
                                "\r\nSynth=A\r\nWindow="+(large.Checked?"Large":"Normal")+"\r\n",Encoding.ASCII);
                            if(!MoveFileEx(tmp,Config,1))throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error());
                        }
                        finally {File.Delete(tmp);}
                    }
                    finally {mutex.ReleaseMutex();}
                }
                Process.Start(new ProcessStartInfo(Path.Combine(Root,large.Checked?"Start-PM2-LargeWindow.exe":"Start-PM2.exe"))
                    {WorkingDirectory=Root,UseShellExecute=false});
                form.Close();
            }
            catch(Exception e){MessageBox.Show(e.Message+"\r\n可改選原版 PCM。",form.Text);}
        };
        Application.Run(form);
    }
}
