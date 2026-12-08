#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

// Shared by all four Windows apps. Raw COM pointers also work in NoZip, whose
// runtime deliberately omits built-in COM interop.
internal static class NoShellIcons
{
    static int started;
    static readonly object workerGate = new object();
    static readonly Dictionary<IntPtr, WindowIcon> windows = new Dictionary<IntPtr, WindowIcon>();
    static readonly SubclassProcedure windowProcedure = WindowMessage;
    static uint iconReady;
    static bool windowRequested;
    static readonly Guid propertyStoreId = new Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");
    static readonly Guid applicationPropertyId = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");

    internal static void RefreshAfterUpdate(string application)
    {
        if (Environment.OSVersion.Platform != PlatformID.Win32NT ||
            Interlocked.Exchange(ref started, 1) != 0) return;
        SetCurrentProcessExplicitAppUserModelID(ApplicationId(application));
        var worker = new Thread(delegate()
        {
            try
            {
                string executable = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, application + ".exe");
                if (!File.Exists(executable)) return;
                string identity = executable + "\nwindows-shell-2\n" + Assembly.GetEntryAssembly().GetName().Version + "\n" +
                    File.GetLastWriteTimeUtc(executable).Ticks;
                string marker = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    application, "shell-icons.txt");
                try { if (File.ReadAllText(marker) == identity) return; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                lock (workerGate)
                {
                    lock (windows) { if (windowRequested) return; }
                    if (!Refresh(executable, Shortcuts())) return;
                }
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
        return RefreshLinks(executable, executable, Path.GetFileNameWithoutExtension(executable), shortcuts);
    }

    // The stream is the same Windows ICO used by the window and tray, including
    // its small-size frames. macOS's plated artwork never enters this path.
    internal static void SetWindowIcon(IntPtr window, string application, Stream icon)
    {
        if (Environment.OSVersion.Platform != PlatformID.Win32NT || window == IntPtr.Zero) return;
        try
        {
            byte[] bytes;
            using (var memory = new MemoryStream()) { icon.CopyTo(memory); bytes = memory.ToArray(); }
            if (bytes.Length < 22 || bytes[0] != 0 || bytes[1] != 0 || bytes[2] != 1 || bytes[3] != 0)
                throw new InvalidDataException("The taskbar icon must be a Windows ICO.");
            WindowIcon binding;
            int revision;
            lock (windows)
            {
                windowRequested = true;
                if (!windows.TryGetValue(window, out binding))
                {
                    if (iconReady == 0) iconReady = RegisterWindowMessage("No.WindowsIconReady");
                    if (iconReady == 0 || !SetWindowSubclass(window, windowProcedure, new UIntPtr(1), UIntPtr.Zero))
                        throw new IOException("The taskbar icon could not attach to the window.");
                    binding = new WindowIcon { Handle = window, Application = application,
                        Executable = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, application + ".exe") };
                    windows.Add(window, binding);
                }
                revision = ++binding.Revision;
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    lock (workerGate)
                    {
                        lock (windows) { if (!Current(binding, revision)) return; }
                        string file = binding.Executable;
                        try { file = SaveIcon(application, bytes); }
                        catch (Exception error) { Trace.WriteLine("Save taskbar icon: " + error.Message); }
                        lock (windows)
                        {
                            if (!Current(binding, revision)) return;
                            binding.File = file;
                            PostMessage(window, iconReady, new UIntPtr((uint)revision), IntPtr.Zero);
                        }
                        RefreshLinks(binding.Executable, file, application, Shortcuts());
                    }
                }
                catch (Exception error) { Trace.WriteLine("Update taskbar icon: " + error.Message); }
            });
        }
        catch (Exception error) { Trace.WriteLine("Set taskbar icon: " + error.Message); }
    }

    static bool Current(WindowIcon binding, int revision)
    {
        WindowIcon current;
        return windows.TryGetValue(binding.Handle, out current) && current == binding && binding.Revision == revision;
    }

    static string SaveIcon(string application, byte[] bytes)
    {
        string folder = Path.Combine(CacheDirectory(application), "icons");
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, "windows-" + Digest(bytes) + ".ico");
        if (File.Exists(file)) return file;
        string temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, bytes);
            try { File.Move(temporary, file); }
            catch (IOException) { if (!File.Exists(file)) throw; }
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
        return file;
    }

    static string CacheDirectory(string application)
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            application, "shell-icons");
    }

    static string Digest(byte[] bytes)
    {
        using (var hash = SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }

    static string ApplicationId(string application) { return "Zhining." + application; }

    sealed class WindowIcon
    {
        internal IntPtr Handle;
        internal string Application, Executable, File;
        internal int Revision;
    }

    static IntPtr WindowMessage(IntPtr window, uint message, UIntPtr first, IntPtr second, UIntPtr id, UIntPtr data)
    {
        try
        {
            WindowIcon binding;
            lock (windows) windows.TryGetValue(window, out binding);
            if (binding != null && message == iconReady)
            {
                lock (windows)
                {
                    if (Current(binding, unchecked((int)first.ToUInt32())))
                        SetWindowProperties(binding, false);
                }
                return IntPtr.Zero;
            }
            if (binding != null && message == 2) // Release property-store strings before WM_DESTROY completes.
            {
                try { SetWindowProperties(binding, true); }
                finally
                {
                    lock (windows) windows.Remove(window);
                    RemoveWindowSubclass(window, windowProcedure, id);
                }
            }
        }
        catch (Exception error) { Trace.WriteLine("Taskbar window properties: " + error.Message); }
        return DefSubclassProc(window, message, first, second);
    }

    static void SetWindowProperties(WindowIcon binding, bool clear)
    {
        IntPtr store = IntPtr.Zero;
        Guid iid = propertyStoreId;
        try
        {
            Marshal.ThrowExceptionForHR(SHGetPropertyStoreForWindow(binding.Handle, ref iid, out store));
            SetProperty(store, 2, clear ? null : "\"" + binding.Executable + "\"");
            SetProperty(store, 3, clear ? null : binding.File + ",0");
            SetProperty(store, 4, clear ? null : binding.Application);
            SetProperty(store, 5, clear ? null : ApplicationId(binding.Application));
        }
        finally { Release(store); }
    }

    static bool RefreshLinks(string executable, string icon, string application, IEnumerable<string> shortcuts)
    {
        int initialized = CoInitializeEx(IntPtr.Zero, 0);
        if (initialized < 0) return false;
        try
        {
            var locations = new List<Location>();
            bool complete = Capture(executable, executable, locations);
            foreach (string shortcut in shortcuts)
            {
                try { complete = RepairShortcut(shortcut, executable, icon, application, locations) && complete; }
                catch (Exception error) { complete = false; Trace.WriteLine("Refresh shortcut icon: " + error.Message); }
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

    static bool RepairShortcut(string path, string executable, string icon, string application, List<Location> locations)
    {
        Guid classId = new Guid("00021401-0000-0000-C000-000000000046");
        Guid persistId = new Guid("0000010B-0000-0000-C000-000000000046");
        Guid linkId = new Guid("000214F9-0000-0000-C000-000000000046");
        IntPtr persist = IntPtr.Zero, link = IntPtr.Zero, store = IntPtr.Zero;
        string temporary = null;
        bool owned = false;
        try
        {
            Marshal.ThrowExceptionForHR(CoCreateInstance(ref classId, IntPtr.Zero, 1, ref persistId, out persist));
            Marshal.ThrowExceptionForHR(Method<LoadFile>(persist, 5)(persist, path, 0));
            Marshal.ThrowExceptionForHR(Method<QueryInterface>(persist, 0)(persist, ref linkId, out link));
            var target = new StringBuilder(32768);
            Marshal.ThrowExceptionForHR(Method<GetLinkPath>(link, 3)(link, target, target.Capacity, IntPtr.Zero, 4));
            string value = FullPath(target.ToString());
            if (!OwnedExecutable(value, executable, application)) return true;
            var oldIcon = new StringBuilder(32768);
            int index;
            Marshal.ThrowExceptionForHR(Method<GetLinkIcon>(link, 16)(link, oldIcon, oldIcon.Capacity, out index));
            string oldFile = FullPath(oldIcon.ToString());
            bool ownedIcon = index == 0 && OwnedIcon(oldFile, executable, application);
            if (!ownedIcon) return true;
            owned = true;
            Guid iid = propertyStoreId;
            Marshal.ThrowExceptionForHR(Method<QueryInterface>(link, 0)(link, ref iid, out store));
            bool changed = !String.Equals(value, executable, StringComparison.OrdinalIgnoreCase) ||
                (ownedIcon && !String.Equals(oldFile, icon, StringComparison.OrdinalIgnoreCase)) ||
                GetProperty(store, 5) != ApplicationId(application);
            if (ownedIcon)
            {
                try { locations.Add(Read(path)); }
                catch (Exception error) { Trace.WriteLine("Read previous shortcut icon: " + error.Message); }
            }
            if (!changed) return true;
            if ((File.GetAttributes(path) & FileAttributes.ReadOnly) != 0)
                throw new UnauthorizedAccessException("The application shortcut is read-only.");
            string backups = Path.Combine(CacheDirectory(application), "shortcut-backups");
            Directory.CreateDirectory(backups);
            string backup = Path.Combine(backups, Digest(Encoding.UTF8.GetBytes(Path.GetFullPath(path))) + ".lnk");
            if (!File.Exists(backup)) File.Copy(path, backup, false);
            temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.Copy(path, temporary, false);
            // Edit a writable copy. IPropertyStore cannot write a link loaded
            // read-only, and committing it must never alter the original early.
            Release(store); store = IntPtr.Zero;
            Release(link); link = IntPtr.Zero;
            Release(persist); persist = IntPtr.Zero;
            Marshal.ThrowExceptionForHR(CoCreateInstance(ref classId, IntPtr.Zero, 1, ref persistId, out persist));
            Marshal.ThrowExceptionForHR(Method<LoadFile>(persist, 5)(persist, temporary, 2));
            Marshal.ThrowExceptionForHR(Method<QueryInterface>(persist, 0)(persist, ref linkId, out link));
            Marshal.ThrowExceptionForHR(Method<QueryInterface>(link, 0)(link, ref iid, out store));
            if (!String.Equals(value, executable, StringComparison.OrdinalIgnoreCase))
                Marshal.ThrowExceptionForHR(Method<SetLinkString>(link, 20)(link, executable));
            if (ownedIcon) Marshal.ThrowExceptionForHR(Method<SetLinkIcon>(link, 17)(link, icon, 0));
            SetProperty(store, 5, ApplicationId(application));
            Marshal.ThrowExceptionForHR(Method<CommitStore>(store, 7)(store));
            Marshal.ThrowExceptionForHR(Method<SaveFile>(persist, 6)(persist, temporary, false));
            Release(store); store = IntPtr.Zero;
            Release(link); link = IntPtr.Zero;
            Release(persist); persist = IntPtr.Zero;
            File.Replace(temporary, path, null);
            SHChangeNotify(0x2000, 0x3005, path, IntPtr.Zero);
            return true;
        }
        catch (Exception error)
        {
            Trace.WriteLine("Refresh shortcut icon: " + error.Message);
            return !owned;
        }
        finally
        {
            Release(store); Release(link); Release(persist);
            if (temporary != null && File.Exists(temporary)) File.Delete(temporary);
        }
    }

    static string FullPath(string path)
    {
        return String.IsNullOrEmpty(path) ? "" : Path.GetFullPath(Environment.ExpandEnvironmentVariables(path));
    }

    static bool OwnedExecutable(string path, string executable, string application)
    {
        if (String.IsNullOrEmpty(path)) return false;
        if (String.Equals(path, executable, StringComparison.OrdinalIgnoreCase)) return true;
        if (!String.Equals(Path.GetDirectoryName(path), Path.GetDirectoryName(executable), StringComparison.OrdinalIgnoreCase))
            return false;
        if (!String.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase)) return false;
        foreach (string name in ApplicationNames(application))
            if (String.Equals(Path.GetFileNameWithoutExtension(path), name, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    static IEnumerable<string> ApplicationNames(string application)
    {
        yield return application;
        if (application == "NoDesk") { yield return "LarryDesk"; yield return "LarryTools"; }
        if (application == "NoGames") yield return "LarryGames";
        if (application == "NoPlayer") { yield return "LarryPlayer"; yield return "ClearPlayer"; }
        if (application == "NoZip") { yield return "LarryZip"; yield return "ClearArchive"; }
    }

    static bool OwnedIcon(string path, string executable, string application)
    {
        if (path.Length == 0 || OwnedExecutable(path, executable, application)) return true;
        string root = Path.GetDirectoryName(executable);
        string directory = Path.GetDirectoryName(path);
        if (String.Equals(directory, Path.Combine(CacheDirectory(application), "icons"), StringComparison.OrdinalIgnoreCase))
            return Path.GetFileName(path).StartsWith("windows-", StringComparison.Ordinal) &&
                String.Equals(Path.GetExtension(path), ".ico", StringComparison.OrdinalIgnoreCase);
        if (!String.Equals(directory, Path.Combine(root, "assets", "icons"), StringComparison.OrdinalIgnoreCase) &&
            !String.Equals(directory, Path.Combine(root, "Assets", "AppIcons"), StringComparison.OrdinalIgnoreCase)) return false;
        foreach (string style in new[] { "simple", "dot", "pixel" })
            foreach (string name in ApplicationNames(application))
                if (String.Equals(Path.GetFileName(path), name + "-" + style + ".ico", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    static void SetProperty(IntPtr store, uint id, string value)
    {
        var key = new PropertyKey { Format = applicationPropertyId, Id = id };
        var data = new PropertyValue { Type = value == null ? (ushort)0 : (ushort)31,
            Text = value == null ? IntPtr.Zero : Marshal.StringToCoTaskMemUni(value) };
        try { Marshal.ThrowExceptionForHR(Method<WriteProperty>(store, 6)(store, ref key, ref data)); }
        finally { if (data.Text != IntPtr.Zero) Marshal.FreeCoTaskMem(data.Text); }
    }

    static string GetProperty(IntPtr store, uint id)
    {
        var key = new PropertyKey { Format = applicationPropertyId, Id = id };
        PropertyValue value;
        Marshal.ThrowExceptionForHR(Method<ReadProperty>(store, 5)(store, ref key, out value));
        try { return value.Type == 31 ? Marshal.PtrToStringUni(value.Text) : ""; }
        finally { PropVariantClear(ref value); }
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
    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    delegate int GetLinkIcon(IntPtr self, [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int length, out int index);
    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    delegate int SetLinkIcon(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string path, int index);
    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    delegate int SetLinkString(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    delegate int SaveFile(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string path, [MarshalAs(UnmanagedType.Bool)] bool remember);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int ReadProperty(IntPtr self, ref PropertyKey key, out PropertyValue value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int WriteProperty(IntPtr self, ref PropertyKey key, ref PropertyValue value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int CommitStore(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate IntPtr SubclassProcedure(IntPtr window, uint message, UIntPtr first, IntPtr second, UIntPtr id, UIntPtr data);

    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey { internal Guid Format; internal uint Id; }
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    struct PropertyValue
    {
        [FieldOffset(0)] internal ushort Type;
        [FieldOffset(8)] internal IntPtr Text;
    }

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
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SetCurrentProcessExplicitAppUserModelID(string id);
    [DllImport("shell32.dll")]
    static extern int SHGetPropertyStoreForWindow(IntPtr window, ref Guid iid, out IntPtr store);
    [DllImport("ole32.dll")]
    static extern int PropVariantClear(ref PropertyValue value);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern uint RegisterWindowMessage(string message);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool PostMessage(IntPtr window, uint message, UIntPtr first, IntPtr second);
    [DllImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool SetWindowSubclass(IntPtr window, SubclassProcedure procedure, UIntPtr id, UIntPtr data);
    [DllImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool RemoveWindowSubclass(IntPtr window, SubclassProcedure procedure, UIntPtr id);
    [DllImport("comctl32.dll")]
    static extern IntPtr DefSubclassProc(IntPtr window, uint message, UIntPtr first, IntPtr second);
}
