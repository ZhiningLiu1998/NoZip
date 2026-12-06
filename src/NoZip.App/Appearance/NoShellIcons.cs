#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// Shared by all four Windows apps. Raw COM pointers also work in NoZip, whose
// runtime deliberately omits built-in COM interop.
internal static class NoShellIcons
{
    static int started;

    internal static void RefreshAfterUpdate(string application)
    {
        if (Environment.OSVersion.Platform != PlatformID.Win32NT ||
            Interlocked.Exchange(ref started, 1) != 0) return;
        var worker = new Thread(delegate()
        {
            try
            {
                string executable = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, application + ".exe");
                if (!File.Exists(executable)) return;
                string identity = executable + "\n" + Assembly.GetEntryAssembly().GetName().Version + "\n" +
                    File.GetLastWriteTimeUtc(executable).Ticks;
                string marker = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    application, "shell-icons.txt");
                try { if (File.ReadAllText(marker) == identity) return; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                if (!Refresh(executable, Shortcuts())) return;
                Directory.CreateDirectory(Path.GetDirectoryName(marker));
                File.WriteAllText(marker, identity);
            }
            catch (Exception error) { Trace.WriteLine("Shell icon refresh: " + error.Message); }
        });
        worker.IsBackground = true;
        worker.Name = "Shell icon refresh";
        try { worker.Start(); }
        catch (Exception error) { Trace.WriteLine("Start shell icon refresh: " + error.Message); }
    }

    internal static bool Refresh(string executable, IEnumerable<string> shortcuts)
    {
        int initialized = CoInitializeEx(IntPtr.Zero, 0);
        if (initialized < 0) return false;
        try
        {
            var locations = new List<Location>();
            bool complete = Capture(executable, executable, locations);
            foreach (string shortcut in shortcuts)
            {
                string target;
                try { target = ShortcutTarget(shortcut); }
                catch (Exception error) { Trace.WriteLine("Read shortcut icon: " + error.Message); continue; }
                if (String.Equals(target, executable, StringComparison.OrdinalIgnoreCase))
                    complete = Capture(shortcut, executable, locations) && complete;
            }
            // Read every old identity first. A shortcut can retain the prior exe's
            // icon identity even after an earlier updater has already replaced it.
            foreach (Location location in locations)
            {
                SHUpdateImage(location.Key, location.Resource, location.Flags & 9, location.ImageIndex);
                SHChangeNotify(0x2000, 0x3005, location.Item, IntPtr.Zero);
            }
            return complete;
        }
        finally { CoUninitialize(); }
    }

    static bool Capture(string item, string executable, List<Location> locations)
    {
        try
        {
            Location location = Read(item);
            // A user-selected shortcut icon belongs to the user, not this update.
            if (String.Equals(location.Key, executable, StringComparison.OrdinalIgnoreCase))
                locations.Add(location);
            return true;
        }
        catch (Exception error) { Trace.WriteLine("Read shell icon: " + error.Message); return false; }
    }

    static IEnumerable<string> Shortcuts()
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AddShortcuts(files, Environment.GetFolderPath(Environment.SpecialFolder.Programs), true);
        AddShortcuts(files, Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), true);
        AddShortcuts(files, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), false);
        AddShortcuts(files, Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), false);
        AddShortcuts(files, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar"), false);
        return files;
    }

    static void AddShortcuts(HashSet<string> files, string root, bool recursive)
    {
        if (String.IsNullOrEmpty(root) || !Directory.Exists(root)) return;
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count != 0)
        {
            string folder = pending.Pop();
            try
            {
                // Known folders may themselves be redirected; only skip descendant links.
                if (!String.Equals(folder, root, StringComparison.OrdinalIgnoreCase) &&
                    (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) continue;
                foreach (string file in Directory.GetFiles(folder, "*.lnk")) files.Add(file);
                if (recursive)
                    foreach (string child in Directory.GetDirectories(folder)) pending.Push(child);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    sealed class Location
    {
        internal string Item, Key;
        internal int Resource, ImageIndex;
        internal uint Flags;
    }

    static Location Read(string path)
    {
        Guid itemId = new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
        Guid iconId = new Guid("000214FA-0000-0000-C000-000000000046");
        Guid handler = new Guid("3981E225-F559-11D3-8E3A-00C04F6837D5");
        IntPtr item = IntPtr.Zero, icon = IntPtr.Zero;
        try
        {
            Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(path, IntPtr.Zero, ref itemId, out item));
            Marshal.ThrowExceptionForHR(Method<BindHandler>(item, 3)(item, IntPtr.Zero, ref handler, ref iconId, out icon));
            var key = new StringBuilder(32768);
            int resource; uint flags;
            Marshal.ThrowExceptionForHR(Method<GetIconLocation>(icon, 3)(icon, 2, key, (uint)key.Capacity, out resource, out flags));
            FileInfo info;
            if (SHGetFileInfo(path, 0, out info, (uint)Marshal.SizeOf(typeof(FileInfo)), 0x4000) == IntPtr.Zero)
                throw new IOException("The system icon is unavailable.");
            return new Location { Item = path, Key = key.ToString(), Resource = resource, Flags = flags, ImageIndex = info.Index };
        }
        finally { Release(icon); Release(item); }
    }

    static string ShortcutTarget(string path)
    {
        Guid classId = new Guid("00021401-0000-0000-C000-000000000046");
        Guid persistId = new Guid("0000010B-0000-0000-C000-000000000046");
        Guid linkId = new Guid("000214F9-0000-0000-C000-000000000046");
        IntPtr persist = IntPtr.Zero, link = IntPtr.Zero;
        try
        {
            Marshal.ThrowExceptionForHR(CoCreateInstance(ref classId, IntPtr.Zero, 1, ref persistId, out persist));
            Marshal.ThrowExceptionForHR(Method<LoadFile>(persist, 5)(persist, path, 0));
            Marshal.ThrowExceptionForHR(Method<QueryInterface>(persist, 0)(persist, ref linkId, out link));
            var target = new StringBuilder(32768);
            Marshal.ThrowExceptionForHR(Method<GetLinkPath>(link, 3)(link, target, target.Capacity, IntPtr.Zero, 4));
            string value = Environment.ExpandEnvironmentVariables(target.ToString());
            return String.IsNullOrEmpty(value) ? "" : Path.GetFullPath(value);
        }
        finally { Release(link); Release(persist); }
    }

    static T Method<T>(IntPtr instance, int slot) where T : class
    {
        IntPtr address = Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), slot * IntPtr.Size);
        return (T)(object)Marshal.GetDelegateForFunctionPointer(address, typeof(T));
    }

    static void Release(IntPtr instance)
    {
        if (instance != IntPtr.Zero) Method<ReleaseReference>(instance, 2)(instance);
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int QueryInterface(IntPtr self, ref Guid id, out IntPtr result);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate uint ReleaseReference(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int BindHandler(IntPtr self, IntPtr context, ref Guid handler, ref Guid id, out IntPtr result);
    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    delegate int GetIconLocation(IntPtr self, uint flags, [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,
        uint length, out int index, out uint resultFlags);
    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    delegate int LoadFile(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string path, uint mode);
    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    delegate int GetLinkPath(IntPtr self, [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,
        int length, IntPtr findData, uint flags);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct FileInfo
    {
        internal IntPtr Icon;
        internal int Index;
        internal uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] internal string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] internal string Type;
    }

    [DllImport("ole32.dll")]
    static extern int CoInitializeEx(IntPtr reserved, uint mode);
    [DllImport("ole32.dll")]
    static extern void CoUninitialize();
    [DllImport("ole32.dll")]
    static extern int CoCreateInstance(ref Guid id, IntPtr outer, uint context, ref Guid iid, out IntPtr value);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHCreateItemFromParsingName(string path, IntPtr context, ref Guid iid, out IntPtr item);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SHGetFileInfo(string path, uint attributes, out FileInfo info, uint size, uint flags);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern void SHUpdateImage(string path, int resource, uint flags, int imageIndex);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern void SHChangeNotify(uint change, uint flags, string item, IntPtr second);
}
