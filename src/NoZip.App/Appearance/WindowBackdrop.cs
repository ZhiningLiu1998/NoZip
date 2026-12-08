using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Microsoft.Win32;

// Shared by NoPlayer and NoZip; both repositories keep an identical copy (see docs/DESIGN.md).
namespace No.Appearance;

/// <summary>Whether Glass mode can show, or what turns it off.</summary>
public enum BackdropAvailability
{
    Available,
    Unsupported,
    HighContrast,
    TransparencyOff,
    EnergySaver,
    RemoteSession
}

/// <summary>Stores whether the user chose Glass mode, as earlier versions kept it.</summary>
public interface IBackdropSettings
{
    /// <summary>The saved choice, or null when nothing usable is saved.</summary>
    bool? Load();

    void Save(bool frostedGlass);
}

/// <summary>
/// Stores the choice as a strength beside the on or off choice of <see cref="IBackdropSettings"/>: 0 for Normal and 100
/// for Glass mode, which earlier versions read as their strengths. A saved strength from 1 to 100 means Glass mode. A
/// store that has only the on or off choice still works.
/// </summary>
public interface IGlassSettings : IBackdropSettings
{
    /// <summary>The saved strength, 0 to 100, or null when nothing usable is saved.</summary>
    int? LoadIntensity();

    /// <summary>Saves the strength; false when it could not be saved.</summary>
    bool SaveIntensity(int intensity);
}

/// <summary>Reads the system settings that allow or block Glass mode.</summary>
public interface IBackdropPolicy
{
    BackdropAvailability Read(TopLevel topLevel);
}

/// <summary>
/// Keeps the choice in the app's settings file (<see cref="AppSettingsFile"/>), beside its other settings: on or off as
/// "frostedGlass" and the strength as "glassIntensity". The style earlier versions kept as "glassStyle" is neither read
/// nor changed. Files of the app's earlier names are read only while the file does not exist and are never changed. A
/// value that is missing or unusable is not rewritten.
/// </summary>
public sealed class BackdropSettingsFile : IGlassSettings
{
    private const string Key = "frostedGlass";
    private const string IntensityKey = "glassIntensity";
    private readonly AppSettingsFile _file;

    public BackdropSettingsFile(AppSettingsFile file) => _file = file ?? throw new ArgumentNullException(nameof(file));

    /// <param name="legacyPaths">The files of the app's earlier names, newest first.</param>
    public BackdropSettingsFile(string path, params string[] legacyPaths) : this(new AppSettingsFile(path, legacyPaths))
    {
    }

    /// <summary>
    /// %LOCALAPPDATA%\<paramref name="appName"/>\settings.json, for example NoPlayer's, with the same file of each
    /// earlier name, newest first.
    /// </summary>
    public static BackdropSettingsFile ForApp(string appName, params string[] legacyAppNames) =>
        new(AppSettingsFile.ForApp(appName, legacyAppNames));

    /// <summary>The saved choice, from the first of the file and the earlier files that exists, even if unreadable.</summary>
    public bool? Load() => _file.ReadBoolean(Key);

    // When the file cannot be written, the choice still applies for this session.
    public void Save(bool frostedGlass) => _file.Write(Key, frostedGlass);

    /// <summary>The saved whole number from 0 to 100; null for anything else, such as 101, 50.5 or "60".</summary>
    public int? LoadIntensity() => _file.ReadInteger(IntensityKey) is int value and >= 0 and <= 100 ? value : null;

    /// <summary>Saves the strength and, in the same write, whether the glass is on, which earlier versions read.</summary>
    public bool SaveIntensity(int intensity)
    {
        intensity = Math.Clamp(intensity, 0, 100);
        return _file.Write([
            KeyValuePair.Create<string, JsonNode?>(IntensityKey, JsonValue.Create(intensity)),
            KeyValuePair.Create<string, JsonNode?>(Key, JsonValue.Create(intensity > 0))
        ]);
    }
}

/// <summary>
/// A graphics adapter as DXGI describes it; <paramref name="DrivesWindowMonitor"/> is true when one of its outputs is the
/// monitor that shows the window.
/// </summary>
public readonly record struct GraphicsAdapter(uint VendorId, uint DeviceId, uint Flags, bool DrivesWindowMonitor);

/// <summary>Whether the graphics adapters can render the system backdrop.</summary>
public enum GraphicsCapability
{
    Hardware,
    SoftwareOnly,
    Unknown
}

/// <summary>Classifies the adapters DXGI lists; pure, so it can be tested with any list.</summary>
public static class GraphicsAdapters
{
    private const uint SoftwareFlag = 2;         // DXGI_ADAPTER_FLAG_SOFTWARE
    private const uint MicrosoftVendor = 0x1414;
    private const uint BasicRenderDevice = 0x8C; // Microsoft Basic Render Driver, which may lack the software flag

    public static bool IsSoftware(GraphicsAdapter adapter) =>
        (adapter.Flags & SoftwareFlag) != 0
        || (adapter.VendorId == MicrosoftVendor && adapter.DeviceId == BasicRenderDevice);

    /// <summary>
    /// Decides on the adapter that drives the window's monitor, so a hardware GPU without outputs does not count:
    /// Hardware when that adapter is not a software adapter, SoftwareOnly when it is, Unknown when the list could
    /// not be read or no adapter drives the monitor.
    /// </summary>
    public static GraphicsCapability Classify(IReadOnlyCollection<GraphicsAdapter>? adapters)
    {
        var display = adapters?.Where(adapter => adapter.DrivesWindowMonitor).ToList();
        return display is null || display.Count == 0 ? GraphicsCapability.Unknown
            : display.Any(adapter => !IsSoftware(adapter)) ? GraphicsCapability.Hardware
            : GraphicsCapability.SoftwareOnly;
    }
}

/// <summary>The operating system's graphics, accessibility, power and session settings.</summary>
public static class SystemBackdropPolicy
{
    public static IBackdropPolicy Default { get; } = new SystemPolicy();

    private sealed class SystemPolicy : IBackdropPolicy
    {
        public BackdropAvailability Read(TopLevel topLevel)
        {
            if (OperatingSystem.IsWindows() && !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
                return BackdropAvailability.Unsupported;
            // Software rendering reports acrylic but draws black behind it; an unreadable list stays opaque too.
            if (OperatingSystem.IsWindows() && ReadWindowsGraphics(topLevel) != GraphicsCapability.Hardware)
                return BackdropAvailability.Unsupported;
            if (topLevel.PlatformSettings?.GetColorValues().ContrastPreference == ColorContrastPreference.High)
                return BackdropAvailability.HighContrast;
            if (OperatingSystem.IsWindows())
                return ReadWindows();
            if (OperatingSystem.IsMacOS())
                return ReadMacOS();
            return BackdropAvailability.Available;
        }
    }

    private sealed record DxgiAdapter(uint VendorId, uint DeviceId, uint Flags, IReadOnlyList<IntPtr> Monitors);

    private static IReadOnlyList<DxgiAdapter>? s_adapters;
    private static bool s_adaptersRead;

    /// <summary>
    /// The adapters and their output monitors are read once per process; the window's monitor is looked up on every
    /// read, so a move to a monitor of another adapter applies at the next refresh.
    /// </summary>
    /// <summary>Also used by <see cref="WindowCorners"/>.</summary>
    [SupportedOSPlatform("windows")]
    internal static GraphicsCapability ReadWindowsGraphics(TopLevel topLevel)
    {
        if (!s_adaptersRead)
        {
            s_adapters = ReadDxgiAdapters();
            s_adaptersRead = true;
        }
        if (s_adapters is null || topLevel.TryGetPlatformHandle() is not { HandleDescriptor: "HWND", Handle: var hwnd })
            return GraphicsCapability.Unknown;
        var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        return GraphicsAdapters.Classify(s_adapters
            .Select(adapter => new GraphicsAdapter(adapter.VendorId, adapter.DeviceId, adapter.Flags,
                monitor != IntPtr.Zero && adapter.Monitors.Contains(monitor)))
            .ToList());
    }

    /// <summary>Null when DXGI cannot list the adapters.</summary>
    [SupportedOSPlatform("windows")]
    private static IReadOnlyList<DxgiAdapter>? ReadDxgiAdapters()
    {
        try
        {
            var factoryInterface = new Guid("770aae78-f26f-4dba-a829-253c83d1b387"); // IDXGIFactory1
            if (CreateDXGIFactory1(ref factoryInterface, out var factory) < 0 || factory == IntPtr.Zero)
                return null;
            try
            {
                var enumerateAdapters = Marshal.GetDelegateForFunctionPointer<EnumAdapters1>(Method(factory, 12));
                var adapters = new List<DxgiAdapter>();
                for (uint index = 0; ; index++)
                {
                    var result = enumerateAdapters(factory, index, out var adapter);
                    if (result == NotFound)
                        return adapters;
                    if (result < 0 || adapter == IntPtr.Zero)
                        return null;
                    try
                    {
                        var describe = Marshal.GetDelegateForFunctionPointer<GetDesc1>(Method(adapter, 10));
                        if (describe(adapter, out var description) < 0 || ReadMonitors(adapter) is not { } monitors)
                            return null;
                        adapters.Add(new DxgiAdapter(description.VendorId, description.DeviceId, description.Flags, monitors));
                    }
                    finally
                    {
                        Marshal.Release(adapter);
                    }
                }
            }
            finally
            {
                Marshal.Release(factory);
            }
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or MarshalDirectiveException)
        {
            return null;
        }
    }

    private static List<IntPtr>? ReadMonitors(IntPtr adapter)
    {
        var enumerateOutputs = Marshal.GetDelegateForFunctionPointer<EnumOutputs>(Method(adapter, 7));
        var monitors = new List<IntPtr>();
        for (uint index = 0; ; index++)
        {
            var result = enumerateOutputs(adapter, index, out var output);
            if (result == NotFound)
                return monitors;
            if (result < 0 || output == IntPtr.Zero)
                return null;
            try
            {
                var describe = Marshal.GetDelegateForFunctionPointer<GetOutputDesc>(Method(output, 7));
                if (describe(output, out var description) < 0)
                    return null;
                if (description.Monitor != IntPtr.Zero)
                    monitors.Add(description.Monitor);
            }
            finally
            {
                Marshal.Release(output);
            }
        }
    }

    private static IntPtr Method(IntPtr instance, int slot) => Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), slot * IntPtr.Size);

    private const int NotFound = unchecked((int)0x887A0002); // DXGI_ERROR_NOT_FOUND
    private const int MonitorDefaultToNearest = 2;            // MONITOR_DEFAULTTONEAREST

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);

    [DllImport("dxgi.dll")]
    private static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr factory);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EnumAdapters1(IntPtr factory, uint index, out IntPtr adapter); // IDXGIFactory1 slot 12

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetDesc1(IntPtr adapter, out AdapterDescription description); // IDXGIAdapter1 slot 10

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EnumOutputs(IntPtr adapter, uint index, out IntPtr output); // IDXGIAdapter slot 7

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetOutputDesc(IntPtr output, out OutputDescription description); // IDXGIOutput slot 7

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OutputDescription // DXGI_OUTPUT_DESC
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
        public int AttachedToDesktop;
        public int Rotation;
        public IntPtr Monitor;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct AdapterDescription // DXGI_ADAPTER_DESC1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;
        public uint VendorId;
        public uint DeviceId;
        public uint SubSysId;
        public uint Revision;
        public nuint DedicatedVideoMemory;
        public nuint DedicatedSystemMemory;
        public nuint SharedSystemMemory;
        public uint AdapterLuidLowPart;
        public int AdapterLuidHighPart;
        public uint Flags;
    }

    [SupportedOSPlatform("windows")]
    private static BackdropAvailability ReadWindows()
    {
        if (GetSystemMetrics(RemoteSessionMetric) != 0)
            return BackdropAvailability.RemoteSession;
        if (TransparencyEffectsOff())
            return BackdropAvailability.TransparencyOff;
        if (GetSystemPowerStatus(out var power) && power.SystemStatusFlag == 1)
            return BackdropAvailability.EnergySaver;
        return BackdropAvailability.Available;
    }

    [SupportedOSPlatform("windows")]
    private static bool TransparencyEffectsOff()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("EnableTransparency") is 0;
        }
        catch (Exception error) when (error is SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    private static BackdropAvailability ReadMacOS()
    {
        try
        {
            var workspace = SendPointer(objc_getClass("NSWorkspace"), sel_registerName("sharedWorkspace"));
            if (workspace != IntPtr.Zero
                && SendBool(workspace, sel_registerName("accessibilityDisplayShouldReduceTransparency")) != 0)
                return BackdropAvailability.TransparencyOff;

            // Low Power Mode exists on macOS 12 and later.
            var process = SendPointer(objc_getClass("NSProcessInfo"), sel_registerName("processInfo"));
            var lowPower = sel_registerName("isLowPowerModeEnabled");
            if (process != IntPtr.Zero
                && SendBool(process, sel_registerName("respondsToSelector:"), lowPower) != 0
                && SendBool(process, lowPower) != 0)
                return BackdropAvailability.EnergySaver;
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
        }
        return BackdropAvailability.Available;
    }

    private const int RemoteSessionMetric = 0x1000; // SM_REMOTESESSION

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag; // 1 while battery or energy saver is on
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);

    private const string ObjectiveC = "/usr/lib/libobjc.A.dylib";

    [DllImport(ObjectiveC)]
    private static extern IntPtr objc_getClass(string name);

    [DllImport(ObjectiveC)]
    private static extern IntPtr sel_registerName(string name);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendPointer(IntPtr receiver, IntPtr selector);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern byte SendBool(IntPtr receiver, IntPtr selector);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern byte SendBool(IntPtr receiver, IntPtr selector, IntPtr argument);
}

/// <summary>
/// One native backdrop per window, through Avalonia's window transparency: Windows 11 acrylic of the windows behind,
/// or the macOS behind-window effect view. The user chooses Normal, the opaque surface, or Glass mode. The window
/// carries the "glass" class only while Glass mode is chosen and allowed and the platform reports a blur level. That
/// report does not prove the blur is visible: a reported acrylic level can still draw black, which is why software
/// graphics adapters are gated beforehand. The effect is requested only while the window is shown and not full screen;
/// a closed window reads no more settings. <see cref="Changed"/> is raised only when what it reports changes.
/// On Windows the acrylic is a blur of what lies behind, with no tint of its own, so the one layer the app lays over it,
/// the window's background (the theme's GlassBaseBrush), is what keeps text readable over any desktop. The layer is
/// fixed: nothing about the desktop is read or sampled.
/// </summary>
public sealed class WindowBackdrop
{
    public const string GlassClass = "glass";

    // The glass: one even layer, the window's background while it shows, and the tones drawn on it. While the glass
    // shows, the window holds its own copies.
    private const string SurfaceKey = "GlassBaseBrush";
    private const string ChromeSecondaryKey = "ChromeSecondaryBrush";
    private const string TextSecondaryKey = "TextSecondaryBrush";
    private const string TextTertiaryKey = "TextTertiaryBrush";
    private const string AccentKey = "GlassAccentBrush";
    private const string DangerKey = "DangerBrush";
    private const string SuccessKey = "SuccessBrush";
    // How far a secondary tone may move toward the primary one, so captions and placeholders still read as secondary.
    private const double SecondaryReach = 0.6;
    private const string Name = "Glass mode";

    private static readonly IReadOnlyList<WindowTransparencyLevel> FrostLevels =
        [WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Blur];

    // On Windows composition None is unsupported and only Transparent removes the blur visual;
    // macOS and redirected Windows windows take None.
    private static readonly IReadOnlyList<WindowTransparencyLevel> OpaqueLevels =
        [WindowTransparencyLevel.None, WindowTransparencyLevel.Transparent];

    private readonly Window _window;
    private readonly string _opaqueBackgroundKey;
    private readonly IBackdropSettings? _settings;
    private readonly IGlassSettings? _glass;
    private readonly IBackdropPolicy _policy;
    private readonly SolidColorBrush _surface = new(), _chromeSecondary = new(), _textSecondary = new(),
        _textTertiary = new(), _accent = new(), _danger = new(), _success = new();
    private BackdropAvailability _system;
    private bool _refused;
    private bool _preferred;
    private bool _saveFailed;
    private bool _active;
    private bool _tinted;
    private IDisposable? _opaqueBackground;
    private bool _refreshQueued;
    private bool _closed;
    private (BackdropAvailability Availability, bool Preferred, bool Active, bool SaveFailed) _notified;

    private WindowBackdrop(Window window, string opaqueBackgroundKey, IBackdropSettings? settings, IBackdropPolicy policy)
    {
        _window = window;
        _opaqueBackgroundKey = opaqueBackgroundKey;
        _settings = settings;
        _glass = settings as IGlassSettings;
        _policy = policy;
    }

    /// <summary>
    /// Call from the window constructor, before it is shown. <paramref name="opaqueBackgroundKey"/> names the
    /// theme brush the window uses without the glass. Without <paramref name="settings"/> the choice is kept in
    /// memory only.
    /// </summary>
    public static WindowBackdrop Attach(Window window, string opaqueBackgroundKey,
        IBackdropSettings? settings = null, IBackdropPolicy? policy = null)
    {
        ArgumentNullException.ThrowIfNull(window);
        var backdrop = new WindowBackdrop(window, opaqueBackgroundKey, settings, policy ?? SystemBackdropPolicy.Default);
        backdrop.Start();
        return backdrop;
    }

    /// <summary>
    /// Glass mode, as the user chose it; it shows while the system allows it. A saved strength decides it when there
    /// is one, 0 for Normal and 1 to 100 for Glass mode; otherwise the earlier on or off choice; otherwise Glass mode.
    /// Reading writes nothing. Setting it saves 100 for Glass mode or 0 for Normal; when that fails, the choice stays as
    /// it was and <see cref="SaveFailed"/> is set.
    /// </summary>
    public bool Preferred
    {
        get => _preferred;
        set
        {
            if (_closed || value == _preferred)
                return;
            if (Store(value))
            {
                _preferred = value;
                _saveFailed = false;
            }
            else
                _saveFailed = true;
            Apply();
        }
    }

    /// <summary>The last choice could not be saved; cleared by the next save that succeeds.</summary>
    public bool SaveFailed => _saveFailed;

    public BackdropAvailability Availability =>
        _system != BackdropAvailability.Available ? _system
        : _refused ? BackdropAvailability.Unsupported
        : BackdropAvailability.Available;

    /// <summary>
    /// True while the platform reports a blur level and the window has the "glass" class; not a check that the
    /// blur is visible on screen.
    /// </summary>
    public bool IsActive => _active;

    /// <summary>
    /// Raised when <see cref="Availability"/>, <see cref="Preferred"/>, <see cref="IsActive"/> or
    /// <see cref="SaveFailed"/> changes.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>Reads the system settings again and applies them; nothing once the window is closed.</summary>
    public void Refresh()
    {
        if (_closed)
            return;
        _system = _policy.Read(_window);
        Apply();
    }

    /// <summary>
    /// Makes the material choice: <paramref name="normal"/> and <paramref name="glass"/>, Glass mode, show the saved
    /// choice. A click or Space chooses, the arrow keys move to the other one and choose it, and Tab enters at the
    /// chosen one. While the system or the platform rules the glass out, where it can never work too, Glass mode is
    /// disabled and Normal can still be chosen; <paramref name="reason"/> says why, in place and for assistive
    /// technology. A saved Glass mode stays chosen meanwhile and shows when the system allows it again.
    /// <paramref name="saveError"/> shows while <see cref="SaveFailed"/>. Visibility is left to the app.
    /// </summary>
    public void BindChoices(RadioButton normal, RadioButton glass, TextBlock reason, TextBlock saveError)
    {
        ArgumentNullException.ThrowIfNull(normal);
        ArgumentNullException.ThrowIfNull(glass);
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(saveError);
        var syncing = false;

        foreach (var (choice, on, other) in new[] { (normal, false, glass), (glass, true, normal) })
        {
            choice.IsCheckedChanged += (_, _) =>
            {
                if (syncing || choice.IsChecked != true)
                    return;
                Preferred = on;
                // A choice that could not be saved is undone once the radio group has settled on this one.
                if (_preferred != on)
                    Dispatcher.UIThread.Post(Sync);
            };
            choice.KeyDown += (_, e) =>
            {
                if (e.KeyModifiers != KeyModifiers.None || e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down)
                    || !other.IsEffectivelyEnabled)
                    return;
                other.IsChecked = true;
                other.Focus(NavigationMethod.Directional);
                e.Handled = true;
            };
        }

        void Sync()
        {
            syncing = true;
            try
            {
                var available = Availability == BackdropAvailability.Available;
                var text = Describe();
                glass.IsEnabled = available;
                normal.IsChecked = !_preferred;
                glass.IsChecked = _preferred;
                AutomationProperties.SetHelpText(glass, available ? null : text);
                reason.Text = available ? "" : text;
                reason.IsVisible = !available;
                KeyboardNavigation.SetIsTabStop(normal, !_preferred || !available);
                KeyboardNavigation.SetIsTabStop(glass, _preferred && available);
                saveError.IsVisible = _saveFailed;
            }
            finally
            {
                syncing = false;
            }
        }

        Changed += (_, _) => Sync();
        Sync();
    }

    private void Start()
    {
        _preferred = _glass?.LoadIntensity() is int intensity ? intensity > 0 : (_settings?.Load() ?? true);
        _opaqueBackground = _window.Bind(TemplatedControl.BackgroundProperty, _window.GetResourceObservable(_opaqueBackgroundKey));
        _window.Bind(TopLevel.TransparencyBackgroundFallbackProperty, _window.GetResourceObservable(_opaqueBackgroundKey));

        _window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WindowStateProperty || e.Property == Visual.IsVisibleProperty)
                Apply();
            else if (e.Property == TopLevel.ActualTransparencyLevelProperty)
                OnActualLevelChanged();
        };
        _window.Activated += (_, _) => Refresh();
        _window.ActualThemeVariantChanged += (_, _) => Tint();
        _window.Closed += (_, _) => Stop();
        if (_window.PlatformSettings is { } platform)
        {
            EventHandler<PlatformColorValues> colorsChanged = (_, _) => QueueRefresh();
            platform.ColorValuesChanged += colorsChanged;
            _window.Closed += (_, _) => platform.ColorValuesChanged -= colorsChanged;
        }
        if (OperatingSystem.IsWindows())
            WatchWindowsSettings();
        Refresh();
    }

    // Windows reports transparency, contrast, power and session changes to the window, so a change made
    // while the window stays active, such as energy saver turning on during playback, applies at once.
    [SupportedOSPlatform("windows")]
    private void WatchWindowsSettings()
    {
        Win32Properties.CustomWndProcHookCallback hook = (IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam, ref bool handled) =>
        {
            if (message is SettingChangeMessage or PowerBroadcastMessage or SessionChangeMessage)
                QueueRefresh();
            return IntPtr.Zero;
        };
        Win32Properties.AddWndProcHookCallback(_window, hook);
        var hwnd = _window.TryGetPlatformHandle() is { HandleDescriptor: "HWND" } handle ? handle.Handle : IntPtr.Zero;
        var powerNotification = hwnd != IntPtr.Zero ? RegisterPowerSettingNotification(hwnd, ref s_powerSavingStatus, 0) : IntPtr.Zero;
        var sessionNotification = hwnd != IntPtr.Zero && WTSRegisterSessionNotification(hwnd, 0);
        _window.Closed += (_, _) =>
        {
            Win32Properties.RemoveWndProcHookCallback(_window, hook);
            if (powerNotification != IntPtr.Zero)
                UnregisterPowerSettingNotification(powerNotification);
            if (sessionNotification)
                WTSUnRegisterSessionNotification(hwnd);
        };
    }

    private void QueueRefresh()
    {
        if (_refreshQueued)
            return;
        _refreshQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _refreshQueued = false;
            Refresh();
        });
    }

    // Hidden and closed windows keep no native effect; showing requests it again. A minimized window keeps its
    // request: nothing measured shows that dropping it saves anything, and it avoids an unverified switch of the
    // chrome while the window is restored.
    private bool Wanted => !_closed && _preferred && _system == BackdropAvailability.Available && _window.IsVisible
                           && _window.WindowState != WindowState.FullScreen;

    // Keeps the choice: as a strength in the glass store when there is one, otherwise as the on or off choice.
    private bool Store(bool glass)
    {
        if (_glass is not null)
            return _glass.SaveIntensity(glass ? 100 : 0);
        _settings?.Save(glass);
        return true;
    }

    private void Apply()
    {
        if (_closed)
            return;
        if (Wanted)
        {
            _window.TransparencyLevelHint = FrostLevels;
            _refused = !IsFrost(_window.ActualTransparencyLevel);
            SetGlass(!_refused);
        }
        else
        {
            // Opaque surfaces first, then remove the native effect underneath them.
            SetGlass(false);
            _window.TransparencyLevelHint = OpaqueLevels;
        }
        Tint();
        NotifyIfChanged();
    }

    private void OnActualLevelChanged()
    {
        if (!Wanted)
            return;
        _refused = !IsFrost(_window.ActualTransparencyLevel);
        SetGlass(!_refused);
        Tint();
        NotifyIfChanged();
    }

    // While the glass shows, the window's background is the theme's glass layer, and the window holds the tones drawn
    // on it. The acrylic has no tint of its own, so nothing about the desktop is assumed: a tone is deepened just enough
    // to keep its contrast over a black or a white desktop right under the layer, 4.5:1 for text and 3:1 for the glyphs
    // of a state; a secondary tone moves at most SecondaryReach of the way to the primary one, and the one placeholders
    // use also keeps it on a field's fill. The tertiary tone, an inactive window's title and window buttons, reads as
    // text on the glass. The accent for text and glyphs keeps 4.5:1 on the layer and 3:1 on the selection, where only
    // glyphs sit. Without the glass the window's copies are removed and the theme's brushes apply.
    private void Tint()
    {
        if (!_active || ReadPalette(_window.ActualThemeVariant) is not { } p)
        {
            if (_tinted)
            {
                foreach (var (key, _) in Tints)
                    _window.Resources.Remove(key);
                _tinted = false;
            }
            return;
        }
        var surface = p.Glass;
        _surface.Color = surface;
        var grounds = Grounds(surface);
        _chromeSecondary.Color = Legible(p.ChromeSecondary, p.Text, [.. grounds, .. Grounds(Stack(p.Control, surface))],
            4.5, SecondaryReach);
        _textSecondary.Color = Legible(p.TextSecondary, p.Text, grounds, 4.5, SecondaryReach);
        _textTertiary.Color = Legible(p.TextTertiary, p.Text, grounds, 4.5, SecondaryReach);
        _accent.Color = Legible(Legible(p.Accent, p.Text, grounds, 4.5, 1), p.Text, Grounds(Stack(p.Selection, surface)),
            3, 1);
        _danger.Color = Legible(p.Danger, p.Text, grounds, 3, 1);
        _success.Color = Legible(p.Success, p.Text, grounds, 3, 1);
        if (_tinted)
            return;
        foreach (var (key, brush) in Tints)
            _window.Resources[key] = brush;
        _tinted = true;
    }

    private (string Key, IBrush Brush)[] Tints =>
    [
        (SurfaceKey, _surface), (ChromeSecondaryKey, _chromeSecondary), (TextSecondaryKey, _textSecondary),
        (TextTertiaryKey, _textTertiary), (AccentKey, _accent), (DangerKey, _danger), (SuccessKey, _success)
    ];

    // The theme's own colours, not this window's copies; null when one is missing.
    private sealed record Palette(Color Text, Color ChromeSecondary, Color TextSecondary, Color TextTertiary, Color Accent,
        Color Danger, Color Success, Color Selection, Color Control, Color Glass);

    private static Palette? ReadPalette(ThemeVariant theme)
    {
        string[] keys =
        [
            "TextPrimaryBrush", ChromeSecondaryKey, TextSecondaryKey, TextTertiaryKey, "AccentBrush", DangerKey,
            SuccessKey, "SelectionBrush", "ControlFillBrush", SurfaceKey
        ];
        var c = new Color[keys.Length];
        for (var i = 0; i < keys.Length; i++)
        {
            if (ThemeColor(keys[i], theme) is not { } color)
                return null;
            c[i] = color;
        }
        return new(c[0], c[1], c[2], c[3], c[4], c[5], c[6], c[7], c[8], c[9]);
    }

    // A brush's colour with its opacity in the alpha, as it is drawn.
    private static Color? ThemeColor(string key, ThemeVariant theme) =>
        Application.Current is { } app && app.TryGetResource(key, theme, out var value) && value is ISolidColorBrush brush
            ? Color.FromArgb((byte)Math.Round(brush.Color.A * brush.Opacity), brush.Color.R, brush.Color.G, brush.Color.B)
            : null;

    // One colour over another, both with alpha, as one colour.
    private static Color Stack(Color top, Color under)
    {
        double over = top.A / 255.0, below = under.A / 255.0, alpha = over + below * (1 - over);
        if (alpha <= 0)
            return Colors.Transparent;
        byte Mix(byte t, byte u) => (byte)Math.Round((t * over + u * below * (1 - over)) / alpha);
        return Color.FromArgb((byte)Math.Round(alpha * 255), Mix(top.R, under.R), Mix(top.G, under.G), Mix(top.B, under.B));
    }

    // A layer over a black and over a white desktop.
    private static Color[] Grounds(params Color[] layers) =>
        layers.SelectMany(layer => new[] { Over(layer, Colors.Black), Over(layer, Colors.White) }).ToArray();

    private static Color Over(Color top, Color under)
    {
        var alpha = top.A / 255.0;
        byte Mix(byte over, byte below) => (byte)Math.Round(below + (over - below) * alpha);
        return Color.FromRgb(Mix(top.R, under.R), Mix(top.G, under.G), Mix(top.B, under.B));
    }

    // The tone, or the least step toward `toward`, at most `reach` of the way, that reaches the ratio on every ground.
    private static Color Legible(Color tone, Color toward, Color[] grounds, double ratio, double reach)
    {
        Color At(double amount)
        {
            byte Mix(byte from, byte to) => (byte)Math.Round(from + (to - from) * amount);
            return Color.FromRgb(Mix(tone.R, toward.R), Mix(tone.G, toward.G), Mix(tone.B, toward.B));
        }
        for (var step = 0; step <= 20 && step / 20.0 <= reach + 1e-9; step++)
        {
            var candidate = At(step / 20.0);
            if (grounds.All(ground => Contrast(candidate, ground) >= ratio))
                return candidate;
        }
        return At(reach);
    }

    // WCAG 2 contrast and relative luminance.
    private static double Contrast(Color first, Color second)
    {
        double a = Luminance(first), b = Luminance(second);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static double Luminance(Color color) =>
        0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);

    private static double Channel(byte value)
    {
        var part = value / 255.0;
        return part <= 0.03928 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4);
    }

    // Compares with the state last reported, not with the state on entry: a platform that reports the new level
    // synchronously, inside Apply, has already notified once.
    private void NotifyIfChanged()
    {
        var state = (Availability, _preferred, _active, _saveFailed);
        if (state == _notified)
            return;
        _notified = state;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Stop()
    {
        _closed = true;
        SetGlass(false);
        _window.TransparencyLevelHint = OpaqueLevels;
    }

    private void SetGlass(bool on)
    {
        if (on == _active)
            return;
        _active = on;
        if (on)
        {
            _opaqueBackground?.Dispose();
            _opaqueBackground = null;
            // The one glass layer, which Tint sets before the window renders again.
            _window.Background = _surface;
        }
        else
        {
            _opaqueBackground = _window.Bind(TemplatedControl.BackgroundProperty, _window.GetResourceObservable(_opaqueBackgroundKey));
        }
        _window.Classes.Set(GlassClass, on);
    }

    private const uint SettingChangeMessage = 0x001A;  // WM_SETTINGCHANGE
    private const uint PowerBroadcastMessage = 0x0218; // WM_POWERBROADCAST
    private const uint SessionChangeMessage = 0x02B1;  // WM_WTSSESSION_CHANGE, e.g. a remote connection

    // GUID_POWER_SAVING_STATUS: battery or energy saver turned on or off.
    private static Guid s_powerSavingStatus = new("E00958C0-C213-4ACE-AC77-FECCED2EEEA5");

    [DllImport("user32.dll")]
    private static extern IntPtr RegisterPowerSettingNotification(IntPtr recipient, ref Guid setting, int flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterPowerSettingNotification(IntPtr handle);

    [DllImport("wtsapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WTSRegisterSessionNotification(IntPtr hwnd, int flags); // NOTIFY_FOR_THIS_SESSION

    [DllImport("wtsapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WTSUnRegisterSessionNotification(IntPtr hwnd);

    private static bool IsFrost(WindowTransparencyLevel level) =>
        level == WindowTransparencyLevel.AcrylicBlur || level == WindowTransparencyLevel.Blur;

    private string Describe() => Availability switch
    {
        BackdropAvailability.Available => Name,
        BackdropAvailability.Unsupported when OperatingSystem.IsWindows() && !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)
            => Name + " needs Windows 11",
        BackdropAvailability.Unsupported => Name + " isn't available on this system",
        BackdropAvailability.HighContrast => Name + " is off in high contrast",
        BackdropAvailability.TransparencyOff when OperatingSystem.IsMacOS() => Name + " is off because Reduce transparency is on",
        BackdropAvailability.TransparencyOff => Name + " is off because transparency effects are off",
        BackdropAvailability.EnergySaver when OperatingSystem.IsMacOS() => Name + " is off while Low Power Mode is on",
        BackdropAvailability.EnergySaver => Name + " is off while energy saver is on",
        _ => Name + " is off in a remote session"
    };
}
