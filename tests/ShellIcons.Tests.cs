using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;

class ShellIconTests
{
    static int Main(string[] args)
    {
        Trace.Listeners.Add(new TextWriterTraceListener(Console.Out));
        Trace.AutoFlush = true;
        try
        {
            if (args[0] == "startup")
            {
                string application = Path.GetFileNameWithoutExtension(args[1]);
                string marker = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    application, "shell-icons.txt");
                NoShellIcons.RefreshAfterUpdate(application);
                var timer = Stopwatch.StartNew();
                while (timer.ElapsedMilliseconds < 15000)
                {
                    try
                    {
                        if (File.ReadAllText(marker).StartsWith(args[1] + "\n", StringComparison.Ordinal))
                        {
                            Console.WriteLine("PASS asynchronous startup refresh");
                            return 0;
                        }
                    }
                    catch (IOException) { }
                    Thread.Sleep(20);
                }
                throw new Exception("Startup did not record the refreshed executable.");
            }

            string root = args[1];
            var owns = typeof(NoShellIcons).GetMethod("OwnedExecutable", BindingFlags.Static | BindingFlags.NonPublic);
            string desk = Path.Combine(root, "NoDesk.exe");
            foreach (string name in new[] { "LarryDesk.exe", "larrytools.EXE" })
                Check((bool)owns.Invoke(null, new object[] { Path.Combine(root, name), desk, "NoDesk" }),
                    "A known executable in the same installation was not recognized.");
            foreach (string path in new[] { "", Path.Combine(root, "Other.exe"), Path.Combine(root, "outside", "LarryDesk.exe") })
                Check(!(bool)owns.Invoke(null, new object[] { path, desk, "NoDesk" }),
                    "An unrelated shortcut was treated as this installation.");
            var scan = typeof(NoShellIcons).GetMethod("AddShortcuts", BindingFlags.Static | BindingFlags.NonPublic);
            foreach (string folder in new[] { "tree", "redirected" })
            {
                var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                scan.Invoke(null, new object[] { files, Path.Combine(root, folder), true });
                Check(files.Count == 2 &&
                    files.Contains(Path.Combine(root, folder, "here.lnk")) &&
                    files.Contains(Path.Combine(root, folder, "sub", "inside.lnk")),
                    "Known-folder traversal must include its own redirection and skip descendant junctions.");
            }
            var desktop = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            scan.Invoke(null, new object[] { desktop, Path.Combine(root, "tree"), false });
            Check(desktop.Count == 1, "A desktop scan must not enter subfolders.");
            string executable = Assembly.GetExecutingAssembly().Location;
            string[] links = { Path.Combine(root, "owned.lnk"), Path.Combine(root, "custom.lnk"),
                Path.Combine(root, "other.lnk"), Path.Combine(root, "broken.lnk"),
                Path.Combine(root, "old-managed.lnk"), Path.Combine(root, "missing-managed.lnk") };
            var before = new List<byte[]>();
            foreach (string link in links) before.Add(File.ReadAllBytes(link));
            Check(NoShellIcons.Refresh(executable, links), "A valid executable could not refresh its shell icons.");
            Check(Convert.ToBase64String(before[0]) != Convert.ToBase64String(File.ReadAllBytes(links[0])),
                "The owned shortcut did not receive the application's taskbar identity.");
            for (int i = 1; i < 4; i++)
            {
                byte[] after = File.ReadAllBytes(links[i]);
                Check(Convert.ToBase64String(before[i]) == Convert.ToBase64String(after),
                    "Refreshing an icon changed shortcut bytes: " + Path.GetFileName(links[i]));
            }
            string blocked = Path.Combine(root, "read-only-owned.lnk");
            File.WriteAllBytes(blocked, before[4]);
            File.SetAttributes(blocked, FileAttributes.ReadOnly);
            try
            {
                Check(!NoShellIcons.Refresh(executable, new[] { blocked }),
                    "A failed owned-shortcut repair was reported as complete.");
                Check(Convert.ToBase64String(before[4]) == Convert.ToBase64String(File.ReadAllBytes(blocked)),
                    "A read-only shortcut was modified.");
            }
            finally { File.SetAttributes(blocked, FileAttributes.Normal); }
            Check(!NoShellIcons.Refresh(Path.Combine(root, "missing.exe"), new string[0]),
                "A missing executable was marked as refreshed.");
            Console.WriteLine("PASS 16 shell icon checks: redirected folders, installation ownership, taskbar identity and custom icons");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }

    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
