using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

internal static class PmcIsoExport
{
    [STAThread]
    private static int Main()
    {
        try
        {
            Console.WriteLine("PMC123 Data ISO Export 1.0");
            Console.WriteLine("Copies readable files into a new ISO. Audio CD tracks are excluded.");
            var drives = new List<DriveInfo>();
            foreach (DriveInfo drive in DriveInfo.GetDrives())
            {
                if (drive.DriveType != DriveType.CDRom || !drive.IsReady) continue;
                drives.Add(drive);
                Console.WriteLine("{0}. {1}  {2}", drives.Count, drive.Name, drive.VolumeLabel);
            }

            if (drives.Count == 0)
            {
                Console.WriteLine("Insert a readable disc and run this tool again.");
                return 1;
            }

            DriveInfo source = SelectDrive(drives);
            if (source == null) return 1;

            Console.WriteLine("Leave the disc in the drive until export finishes.");
            Export(source);
            return 0;
        }
        catch (Exception error)
        {
            while (error is TargetInvocationException && error.InnerException != null)
                error = error.InnerException;

            Console.WriteLine("Export failed: {0}", error.Message);
            return 2;
        }
        finally
        {
            Console.WriteLine("Press Enter to close.");
            Console.ReadLine();
        }
    }

    private static DriveInfo SelectDrive(List<DriveInfo> drives)
    {
        while (true)
        {
            Console.Write("Enter the number or drive letter, or press Enter to quit: ");
            string selection = (Console.ReadLine() ?? "").Trim().TrimEnd(':');
            if (selection.Length == 0) return null;

            int number;
            if (Int32.TryParse(selection, out number) && number >= 1 && number <= drives.Count)
                return drives[number - 1];

            foreach (DriveInfo drive in drives)
                if (selection.Equals(drive.Name.Substring(0, 1), StringComparison.OrdinalIgnoreCase))
                    return drive;

            Console.WriteLine("Choose an optical drive from the list.");
        }
    }

    private static void Export(DriveInfo source)
    {
        string label = source.VolumeLabel;
        if (label.Length == 0) label = "GAME_DISC";
        string safeLabel = label;
        foreach (char invalid in Path.GetInvalidFileNameChars())
            safeLabel = safeLabel.Replace(invalid, '_');

        string filename = String.Format(CultureInfo.InvariantCulture, "{0}_rebuilt_{1:yyyyMMdd_HHmmss_fff}.iso",
            safeLabel.TrimEnd(' ', '.'), DateTime.Now);
        string output = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, filename);
        string partial = output + ".partial";

        Type imageType = Type.GetTypeFromProgID("IMAPI2FS.MsftFileSystemImage", true);
        object image = Activator.CreateInstance(imageType);
        const int iso9660AndJoliet = 3;
        Call(image, "FileSystemsToCreate", BindingFlags.SetProperty, iso9660AndJoliet);
        Call(image, "FreeMediaBlocks", BindingFlags.SetProperty, 4194304);
        Call(image, "StageFiles", BindingFlags.SetProperty, false);
        Call(image, "VolumeName", BindingFlags.SetProperty, label);

        Console.WriteLine("Indexing files on {0}", source.Name);
        object root = Call(image, "Root", BindingFlags.GetProperty);
        Call(root, "AddTree", BindingFlags.InvokeMethod, source.RootDirectory.FullName, false);
        Console.WriteLine("Files indexed: {0}", Call(image, "FileCount", BindingFlags.GetProperty));

        object result = Call(image, "CreateResultImage", BindingFlags.InvokeMethod);
        int blocks = (int)Call(result, "TotalBlocks", BindingFlags.GetProperty);
        int blockSize = (int)Call(result, "BlockSize", BindingFlags.GetProperty);
        long expected = (long)blocks * blockSize;
        if (expected <= 0) throw new IOException("The image is empty.");

        Console.WriteLine("Output: {0}", output);
        Console.WriteLine("Writing ISO ({0:N0} bytes)...", expected);
        IStream stream = (IStream)Call(result, "ImageStream", BindingFlags.GetProperty);
        using (var destination = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            CopyImage(stream, destination, expected);
        }
        File.Move(partial, output);
        Console.WriteLine("Finished: {0}", output);
    }

    private static void CopyImage(IStream stream, FileStream destination, long expected)
    {
        byte[] buffer = new byte[1024 * 1024];
        IntPtr readCount = Marshal.AllocCoTaskMem(sizeof(int));
        try
        {
            long total = 0;
            int lastProgress = -10;
            while (total < expected)
            {
                int requested = (int)Math.Min(buffer.Length, expected - total);
                Marshal.WriteInt32(readCount, 0);
                stream.Read(buffer, requested, readCount);
                int read = Marshal.ReadInt32(readCount);
                if (read <= 0 || read > requested)
                    throw new IOException("The image stream ended unexpectedly.");
                destination.Write(buffer, 0, read);
                total += read;

                int percent = (int)(total * 100 / expected);
                if (percent >= lastProgress + 10 || total == expected)
                {
                    Console.WriteLine("{0}%", percent);
                    lastProgress = percent;
                }
            }
        }
        finally
        {
            Marshal.FreeCoTaskMem(readCount);
        }
    }

    private static object Call(object target, string name, BindingFlags action, params object[] args)
    {
        return target.GetType().InvokeMember(name, action, null, target, args, CultureInfo.InvariantCulture);
    }
}
