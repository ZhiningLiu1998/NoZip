using System.Reflection;
using Avalonia.Platform;

namespace NoZip.App;

public partial class MainWindow
{
    partial void InitializeTaskbarIcons()
    {
        if (!OperatingSystem.IsWindows() || Assembly.GetEntryAssembly()?.GetName().Name != "NoZip")
            return;
        Opened += (_, _) => UpdateTaskbarIcon();
        PropertyChanged += (_, change) =>
        {
            if (change.Property == IconProperty)
                UpdateTaskbarIcon();
        };
    }

    private void UpdateTaskbarIcon()
    {
        if (this.TryGetPlatformHandle() is not { HandleDescriptor: "HWND", Handle: var handle } || handle == IntPtr.Zero)
            return;
        using var icon = AssetLoader.Open(IconAssets.GetUri(IconStyle));
        NoShellIcons.SetWindowIcon(handle, "NoZip", icon);
    }
}
