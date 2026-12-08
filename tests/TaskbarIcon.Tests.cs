using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

class TaskbarIconTests
{
    static readonly Guid Format = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");
    static int checks;

    [STAThread]
    static int Main(string[] args)
    {
        Trace.Listeners.Add(new TextWriterTraceListener(Console.Out));
        Trace.AutoFlush = true;
        string app = Path.GetFileNameWithoutExtension(Assembly.GetExecutingAssembly().Location);
        try
        {
            using (var window = new Form())
            {
                window.ShowInTaskbar = false;
                window.Opacity = 0;
                window.Show();
                byte[] simple = File.ReadAllBytes(args[0]), alternate = File.ReadAllBytes(args[1]);
                Set(window, app, simple);
                Wait(delegate { return Get(window.Handle, 5) == "Zhining." + app; }, "Window taskbar identity");
                string first = IconFile(window.Handle);
                Check(File.ReadAllBytes(first).Length == simple.Length &&
                    Convert.ToBase64String(File.ReadAllBytes(first)) == Convert.ToBase64String(simple),
                    "Taskbar uses the complete selected Windows ICO, without flattening its small frames.");
                Check(Get(window.Handle, 2) == "\"" + Assembly.GetExecutingAssembly().Location + "\"",
                    "Taskbar relaunch keeps the current installation.");
                Check(Get(window.Handle, 4) == app, "Taskbar relaunch name is the current application name.");
                Set(window, app, alternate);
                Wait(delegate { return IconFile(window.Handle) != first; }, "Style change");
                string second = IconFile(window.Handle);
                Check(Convert.ToBase64String(File.ReadAllBytes(second)) == Convert.ToBase64String(alternate),
                    "The selected alternate Windows icon reaches the taskbar.");
                for (int i = 0; i < 8; i++) Set(window, app, i % 2 == 0 ? alternate : simple);
                Wait(delegate { return IconFile(window.Handle) == first; }, "Latest style wins");
                Check(Directory.GetFiles(Path.GetDirectoryName(first), "*.ico").Length == 2,
                    "Repeated style changes reuse the two immutable icon files.");
                using (var invalid = new MemoryStream(new byte[] { 0x89, 0x50, 0x4e, 0x47 }))
                    NoShellIcons.SetWindowIcon(window.Handle, app, invalid);
                Check(IconFile(window.Handle) == first, "A non-ICO input leaves the Windows taskbar icon intact.");
                Set(window, app, alternate);
                window.Close();
                Application.DoEvents();
                var bindings = (IDictionary)typeof(NoShellIcons).GetField("windows", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
                Check(bindings.Count == 0, "Closing releases the window binding and rejects pending updates.");
            }
            string blockedApp = app + "-blocked";
            string blockedExe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, blockedApp + ".exe");
            File.Copy(Assembly.GetExecutingAssembly().Location, blockedExe, true);
            string cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                blockedApp, "shell-icons");
            Directory.CreateDirectory(cache);
            File.WriteAllText(Path.Combine(cache, "icons"), "A file blocks the icon-cache directory.");
            try
            {
                using (var window = new Form())
                {
                    window.ShowInTaskbar = false;
                    window.Opacity = 0;
                    window.Show();
                    Set(window, blockedApp, File.ReadAllBytes(args[0]));
                    Wait(delegate { return IconFile(window.Handle) == blockedExe; }, "Cache failure fallback");
                    Check(window.Visible, "An icon-cache failure must not prevent the window from running.");
                    window.Close();
                }
            }
            finally { Directory.Delete(Path.GetDirectoryName(cache), true); }
            Console.WriteLine("PASS " + checks + " taskbar icon checks");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }

    static void Set(Form window, string app, byte[] bytes)
    {
        using (var icon = new MemoryStream(bytes)) NoShellIcons.SetWindowIcon(window.Handle, app, icon);
    }

    static void Wait(Func<bool> condition, string message)
    {
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < 15000)
        {
            Application.DoEvents();
            if (condition()) { checks++; return; }
            Thread.Sleep(10);
        }
        throw new Exception(message + " did not finish.");
    }

    static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
        checks++;
    }

    static string IconFile(IntPtr window)
    {
        string text = Get(window, 3);
        return text.EndsWith(",0", StringComparison.Ordinal) ? text.Substring(0, text.Length - 2) : text;
    }

    static string Get(IntPtr window, uint id)
    {
        Guid iid = typeof(Store).GUID;
        Store store;
        Marshal.ThrowExceptionForHR(SHGetPropertyStoreForWindow(window, ref iid, out store));
        var key = new Key { Format = Format, Id = id };
        Value value;
        try
        {
            Marshal.ThrowExceptionForHR(store.GetValue(ref key, out value));
            try { return value.Type == 31 ? Marshal.PtrToStringUni(value.Text) : ""; }
            finally { PropVariantClear(ref value); }
        }
        finally { Marshal.ReleaseComObject(store); }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Key { public Guid Format; public uint Id; }
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    struct Value
    {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public IntPtr Text;
    }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Store
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out Key key);
        [PreserveSig] int GetValue(ref Key key, out Value value);
    }
    [DllImport("shell32.dll")]
    static extern int SHGetPropertyStoreForWindow(IntPtr window, ref Guid id, [MarshalAs(UnmanagedType.Interface)] out Store store);
    [DllImport("ole32.dll")]
    static extern int PropVariantClear(ref Value value);
}
