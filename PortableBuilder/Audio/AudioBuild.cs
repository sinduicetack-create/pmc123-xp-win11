using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Drawing;
using System.Drawing.Imaging;
using System.Security.Cryptography;
using System.Text;

internal static partial class PortableBuild
{
    private static void UseAudioLibrary(string path, string expected, int offset, string from, string to)
    {
        byte[] bytes = File.ReadAllBytes(path);
        using (var sha = SHA256.Create())
            if (BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "") != expected ||
                Encoding.ASCII.GetString(bytes, offset, from.Length) != from || from.Length != to.Length)
                throw new InvalidDataException("WineVDM 元件不符：" + Path.GetFileName(path));
        Encoding.ASCII.GetBytes(to).CopyTo(bytes, offset);
        File.WriteAllBytes(path, bytes);
    }

    private static string Audio(string stage, bool midi, Action<int,string> progress)
    {
        string root = Path.Combine(stage, "PM2WIN");
        foreach (string runtime in new[]{".winevdm", ".winevdm-large"})
        {
            string dir = Path.Combine(root, runtime);
            UseAudioLibrary(Path.Combine(dir,"dll","mmsystem.dll16"),
                "99363AD59624BECE8288E70DB8C87286050984EEA231192A97D965ED7051F8BE",65620,"WINMM.dll","PMCAU.dll");
            WriteResource("PMCAU.dll", Path.Combine(dir,"PMCAU.dll"));
            if (runtime == ".winevdm-large")
            {
                UseAudioLibrary(Path.Combine(dir,"dll","gdi.exe16"),
                    "89C9D8D9B5D410737F9144588D04247FED55FEFFA90A9CC3ED5575D1442018E2",85872,"GDI32.dll","PMCGF.dll");
                WriteResource("PMCGF.dll", Path.Combine(dir,"PMCGF.dll"));
            }
        }
        WriteResource("Start-PM2-Audio.exe",Path.Combine(root,"Start-PM2-Audio.exe"));
        if (!midi) return "二代使用原版 PCM。";
        string tmp = Path.Combine(Path.GetTempPath(), "pmc-audio-"+Guid.NewGuid().ToString("N"));
        string dest = Path.Combine(root,"BgmProfiles","A");
        try
        {
            if (!Environment.Is64BitOperatingSystem) throw new PlatformNotSupportedException("音源生成需 64 位元 Windows。");
            Directory.CreateDirectory(tmp);
            Directory.CreateDirectory(dest);
            foreach(string row in ReadResourceText("packages.tsv").Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries))
            {
                string[] p=row.Split('\t');
                progress(97,"核對 MIDI 工具 "+p[0]);
                if (!p[2].EndsWith("/"+p[0],StringComparison.Ordinal)) throw new InvalidDataException(p[0]);
                string package=Acquire(tmp,p[0],p[2].Substring(0,p[2].Length-p[0].Length),p[1]);
                string local=Path.Combine(tmp,p[0]);
                if (package != local)
                {
                    File.Copy(package,local);
                    using(var f=File.OpenRead(local))
                    using(var sha=SHA256.Create())
                        if(BitConverter.ToString(sha.ComputeHash(f)).Replace("-","")!=p[1]) throw new InvalidDataException(p[0]);
                }
                if(!p[0].EndsWith(".sf2"))
                    ZipFile.ExtractToDirectory(local,p[0].StartsWith("fluidsynth-") ? Path.Combine(tmp,"fluid") : tmp);
            }
            WriteResource("render.py",Path.Combine(tmp,"render.py"));
            using(var art=new Bitmap(640,640))
            using(var g=Graphics.FromImage(art))
            using(var big=new Font(FontFamily.GenericSansSerif,95,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var small=new Font(FontFamily.GenericSansSerif,28,GraphicsUnit.Pixel))
            {
                g.Clear(Color.FromArgb(21,31,54));
                g.DrawRectangle(Pens.Goldenrod,28,28,583,583);
                g.DrawString("PM  02",big,Brushes.Wheat,63,76);
                for(int i=0;i<31;i++) g.FillRectangle(Brushes.Goldenrod,76+i*16,365,8,3+Math.Abs((int)(95*Math.Cos(.55*i))));
                g.DrawString("MIDI   /   A      •      GENERALUSER GS",small,Brushes.White,69,495);
                g.DrawString("UNOFFICIAL  •  LOCAL RECORDING",small,Brushes.Wheat,69,539);
                art.Save(Path.Combine(tmp,"cover.jpg"),ImageFormat.Jpeg);
            }
            var info=new ProcessStartInfo(Path.Combine(tmp,"python.exe"),
                "-I -X utf8 -u render.py \""+Path.Combine(root,"Bgm")+"\" \""+dest+"\"")
                { WorkingDirectory=tmp,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,
                  RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8 };
            info.EnvironmentVariables["PATH"]=Path.Combine(tmp,"fluid","fluidsynth-v2.6.4-win10-x64-cpp11","bin")+";"+Environment.SystemDirectory;
            info.EnvironmentVariables["OPENBLAS_NUM_THREADS"]="1";
            var errors=new StringBuilder();
            var hashes=new StringBuilder();
            using(var proc=Process.Start(info))
            {
                proc.ErrorDataReceived+=delegate(object sender,DataReceivedEventArgs e){if(e.Data!=null)errors.AppendLine(e.Data);};
                proc.BeginErrorReadLine();
                string line;
                int count=0;
                while((line=proc.StandardOutput.ReadLine())!=null)
                {
                    hashes.AppendLine(line);
                    progress(98,"MIDI A 已編碼 "+(++count)+" / 31");
                }
                proc.WaitForExit();
                if(proc.ExitCode!=0 || count!=31 || Directory.GetFiles(dest,"*.mp3").Length!=31)
                    throw new InvalidDataException("編碼未完成。"+errors);
            }
            File.WriteAllText(Path.Combine(dest,"sha256.txt"),hashes.ToString(),Encoding.ASCII);
            File.WriteAllText(Path.Combine(root,"PM2-MidiAudio.ini"),"[Audio]\r\nMode=MIDI\r\nSynth=A\r\nWindow=Large\r\n",Encoding.ASCII);
            return "二代已生成 31 首 MIDI A MP3。";
        }
        catch(Exception ex)
        {
            if(Directory.Exists(dest)) Directory.Delete(dest,true);
            File.Delete(Path.Combine(root,"PM2-MidiAudio.ini"));
            return "二代 MIDI A 生成失敗，仍可使用原版 PCM。"+ex.Message;
        }
        finally { if(Directory.Exists(tmp)) Directory.Delete(tmp,true); }
    }
}
