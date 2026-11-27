using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

internal static class PmcDiscCheck
{
    private static int Main()
    {
        Console.WriteLine("PMC123 Disc Check 1.1 (read-only)");
        try
        {
            var drives = new List<DriveInfo>();
            foreach (DriveInfo drive in DriveInfo.GetDrives())
            {
                if (drive.DriveType != DriveType.CDRom) continue;
                drives.Add(drive);
                Console.WriteLine("{0}. {1}  {2}", drives.Count, drive.Name,
                    drive.IsReady ? ReadVolumeLabel(drive) : "(no readable media)");
            }

            if (drives.Count == 0)
            {
                Console.WriteLine("No optical drive found.");
                return 1;
            }

            DriveInfo selected = SelectDrive(drives);
            if (selected == null) return 1;
            string filename = String.Format(CultureInfo.InvariantCulture, "PMC123_{0:yyyyMMdd_HHmmss_fff}_{1}.txt",
                DateTime.Now, selected.Name[0]);
            string reportPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, filename);
            StreamWriter report;
            try
            {
                report = OpenReport(reportPath);
            }
            catch (IOException)
            {
                reportPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), filename);
                report = OpenReport(reportPath);
            }
            catch (UnauthorizedAccessException)
            {
                reportPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), filename);
                report = OpenReport(reportPath);
            }

            Console.WriteLine("Report: {0}", reportPath);
            Console.WriteLine("Reading files. Leave the disc in the drive until the scan finishes.");
            using (report)
            {
                report.AutoFlush = true;
                return Scan(selected, report);
            }
        }
        catch (Exception error)
        {
            Console.WriteLine("Could not finish: {0}", error.Message);
            return 2;
        }
        finally
        {
            Console.WriteLine("Press Enter to close.");
            Console.ReadLine();
        }
    }

    private static StreamWriter OpenReport(string path)
    {
        return new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read),
            new UTF8Encoding(true));
    }

    private static string ReadVolumeLabel(DriveInfo drive)
    {
        try { return drive.VolumeLabel; }
        catch (IOException error) { return "(volume label unavailable: " + error.Message + ")"; }
        catch (UnauthorizedAccessException error) { return "(volume label unavailable: " + error.Message + ")"; }
    }

    private static DriveInfo SelectDrive(List<DriveInfo> drives)
    {
        while (true)
        {
            Console.Write("Enter the number or drive letter (e.g. 1 or E:), or press Enter to quit: ");
            string selection = (Console.ReadLine() ?? "").Trim();
            if (selection.Length == 0) return null;

            int number;
            if (Int32.TryParse(selection, out number) && number >= 1 && number <= drives.Count)
                return drives[number - 1];

            foreach (DriveInfo drive in drives)
            {
                if (selection.Equals(drive.Name.Substring(0, 1), StringComparison.OrdinalIgnoreCase) ||
                    selection.Equals(drive.Name.Substring(0, 2), StringComparison.OrdinalIgnoreCase))
                    return drive;
            }
            Console.WriteLine("Choose an optical drive from the list.");
        }
    }

    private static int Scan(DriveInfo drive, StreamWriter report)
    {
        report.WriteLine("PMC123 Disc Check 1.1");
        report.WriteLine("Time: {0}", DateTimeOffset.Now.ToString("o", CultureInfo.InvariantCulture));
        report.WriteLine("Windows: {0}", Environment.OSVersion.VersionString);
        report.WriteLine("Drive: {0}", drive.Name);
        string label = ReadVolumeLabel(drive);
        report.WriteLine("Volume label: {0}", label);
        report.WriteLine("Scan: key files only (no media folders)");
        report.WriteLine("OK columns: relative path | bytes | SHA256 | first two bytes (EXE only)");

        string root = drive.RootDirectory.FullName;
        string[] targets;
        if (label.StartsWith("PM3", StringComparison.OrdinalIgnoreCase) ||
            File.Exists(Path.Combine(root, "Pm3win.exe")))
            targets = new[] { "Install.exe", "Cdmenu.exe", "Pm3win.exe" };
        else
            targets = new[] { "setup.exe", @"PMWin\PMWin.exe", "Pm2win.exe" };

        int ok = 0;
        using (var sha256 = new SHA256Managed())
        {
            foreach (string relative in targets)
            {
                Console.WriteLine("Reading: {0}", relative);
                report.WriteLine("READING | {0}", relative);

                long size;
                string hash;
                string header;
                try
                {
                    using (var stream = new FileStream(Path.Combine(root, relative), FileMode.Open,
                        FileAccess.Read, FileShare.Read))
                    {
                        size = stream.Length;
                        int first = stream.ReadByte();
                        int second = stream.ReadByte();
                        header = second < 0 ? "short file" : String.Format("{0:X2}-{1:X2}", first, second);
                        stream.Position = 0;
                        hash = BitConverter.ToString(sha256.ComputeHash(stream)).Replace("-", "");
                    }
                }
                catch (IOException error)
                {
                    RecordError(report, relative, error);
                    continue;
                }
                catch (UnauthorizedAccessException error)
                {
                    RecordError(report, relative, error);
                    continue;
                }

                report.WriteLine("OK | {0} | {1} | {2} | {3}", relative, size, hash, header);
                ok++;
            }
        }
        int errors = targets.Length - ok;
        string summary = String.Format("Finished. Files read: {0}. Errors: {1}.", ok, errors);
        report.WriteLine(summary);
        Console.WriteLine(summary);
        return errors == 0 ? 0 : 2;
    }
    private static void RecordError(StreamWriter report, string path, Exception error)
    {
        report.WriteLine("ERROR | {0} | {1} | {2}", path, error.GetType().Name, error.Message);
        report.Flush();
        Console.WriteLine("Read error: {0}", path);
    }
}
