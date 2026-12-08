using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using No.Appearance;
using Xunit;

namespace NoZip.App.Tests;

public sealed class GlassMaterialTests
{
    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ProgressTrackRemainsVisibleOverBrightAndDarkDesktops(bool dark, bool liquid)
    {
        using var fixture = new ArchiveFixture();
        var policy = new Policy();
        var window = new MainWindow(new TestArchiveService(), backdropPolicy: policy);
        try
        {
            window.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
            window.Show();
            await window.OpenArchiveAsync(fixture.ArchivePath);
            var bar = window.FindControl<ProgressBar>("OperationProgress")!;
            bar.IsVisible = true;
            bar.IsIndeterminate = false;
            bar.Maximum = 100;
            bar.Value = 40;
            window.Backdrop.Style = liquid ? GlassStyle.Liquid : GlassStyle.Frosted;
            window.Backdrop.SetIntensity(0, save: false);
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Color TrackColor() => Assert.IsAssignableFrom<ISolidColorBrush>(
                Assert.Single(bar.GetVisualChildren().OfType<Border>()).Background).Color;
            var original = TrackColor();
            var indicator = Assert.Single(bar.GetVisualDescendants().OfType<Border>(),
                control => control.Name == "PART_Indicator");
            var originalMarker = indicator.BorderThickness;
            foreach (var strength in new[] { 50, 100 })
            {
                window.Backdrop.SetIntensity(strength, save: false);
                var callback = typeof(TopLevel).GetMethod("HandleTransparencyLevelChanged",
                    BindingFlags.Instance | BindingFlags.NonPublic)!;
                callback.Invoke(window, [WindowTransparencyLevel.AcrylicBlur]);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                Assert.True(window.Backdrop.IsActive);
                Assert.True(bar.IsEffectivelyVisible);
                Assert.True(bar.Bounds.Width > 0);
                Assert.InRange(indicator.Bounds.Width, 1, bar.Bounds.Width - 1);
                Assert.True(indicator.BorderThickness.Right >= 1,
                    "A position boundary should separate the similar fill and track tones.");
                var marker = Assert.IsAssignableFrom<ISolidColorBrush>(indicator.BorderBrush).Color;
                var fill = Assert.IsAssignableFrom<ISolidColorBrush>(indicator.Background).Color;
                var footer = window.FindControl<Border>("Footer")!;
                Assert.True(footer.Background is null or ISolidColorBrush { Color.A: 0 },
                    "The progress footer should share the window material.");
                foreach (var desktop in new[] { Colors.Black, Colors.White })
                {
                    var background = Over(Solid(window, "GlassBaseBrush"), desktop);
                    var track = Over(TrackColor(), background);
                    Legible(track, background, 3, "progress track");
                    Legible(Over(marker, track), track, 3, "position boundary against track");
                    var completed = Over(fill, track);
                    Legible(Over(marker, completed), completed, 3, "position boundary against fill");
                }
            }
            policy.Availability = BackdropAvailability.TransparencyOff;
            window.Backdrop.Refresh();
            Dispatcher.UIThread.RunJobs();
            Assert.False(window.Backdrop.IsActive);
            Assert.Equal(original, TrackColor());
            Assert.Equal(originalMarker, indicator.BorderThickness);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void StrongerGlassClearsTheSharedSurfaceAndKeepsTextReadable(bool dark, bool liquid)
    {
        var policy = new Policy();
        var window = new Window
        {
            Width = 400, Height = 300, RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        var backdrop = WindowBackdrop.Attach(window, "SurfaceBaseBrush", null, policy);
        try
        {
            window.Show();
            backdrop.Style = liquid ? GlassStyle.Liquid : GlassStyle.Frosted;
            byte previousAlpha = 255;
            foreach (var strength in new[] { 0, 50, 100 })
            {
                backdrop.SetIntensity(strength, save: false);
                if (strength != 0)
                {
                    // Exercise the real resource path, without claiming that headless can render native blur.
                    var callback = typeof(TopLevel).GetMethod("HandleTransparencyLevelChanged",
                        BindingFlags.Instance | BindingFlags.NonPublic);
                    Assert.NotNull(callback);
                    callback.Invoke(window, [WindowTransparencyLevel.AcrylicBlur]);
                }
                Dispatcher.UIThread.RunJobs();
                if (strength == 0)
                {
                    Assert.False(backdrop.IsActive);
                    Assert.Equal(255, Assert.IsAssignableFrom<ISolidColorBrush>(window.Background).Color.A);
                    Assert.False(window.Resources.ContainsKey("GlassBaseBrush"));
                    continue;
                }
                Assert.True(backdrop.IsActive);
                var surface = Solid(window, "GlassBaseBrush");
                Assert.InRange(surface.A, 1, 254);
                Assert.True(surface.A < previousAlpha, $"The surface did not become clearer at {strength}.");
                previousAlpha = surface.A;
                Assert.Equal(surface, Assert.IsAssignableFrom<ISolidColorBrush>(window.Background).Color);
                var primary = Solid(window, "TextPrimaryBrush");
                foreach (var desktop in new[] { Colors.Black, Colors.White })
                {
                    var ground = Over(surface, desktop);
                    Legible(primary, ground, 4.5, "primary text");
                    Legible(Solid(window, "ChromeSecondaryBrush"), ground, 4.5, "secondary controls");
                    Legible(Solid(window, "TextSecondaryBrush"), ground, 4.5, "secondary content");
                    Legible(Solid(window, "GlassAccentBrush"), ground, 4.5, "accent text");
                    Legible(Solid(window, "DangerBrush"), ground, 3, "error icon");
                    Legible(Solid(window, "SuccessBrush"), ground, 3, "success icon");
                    Legible(Solid(window, "DangerBrush"), Solid(window, "SurfaceBaseBrush"), 4.5, "overlay error text");
                    Legible(Solid(window, "GlassAccentBrush"),
                        Over(Solid(window, "FillSelectedBrush"), ground), 3, "selected icon");
                    var selection = Over(Solid(window, "SelectionBrush"), ground);
                    Legible(primary, selection, 4.5, "selected row text");
                    Legible(Solid(window, "GlassAccentBrush"), selection, 3, "selected row icon");
                    foreach (var key in new[] { "ControlFillBrush", "ControlFillHoverBrush", "ControlFillPressedBrush" })
                    {
                        var control = Over(Solid(window, key), ground);
                        Legible(primary, control, 4.5, key + " text");
                    }
                    Legible(Solid(window, "ChromeSecondaryBrush"),
                        Over(Solid(window, "ControlFillBrush"), ground), 4.5, "input placeholder");
                }
                if (strength == 100)
                    Assert.True(surface.A < 192, "The shared surface still hides most of the backdrop.");
            }
            policy.Availability = BackdropAvailability.TransparencyOff;
            backdrop.Refresh();
            Assert.False(backdrop.IsActive);
            Assert.Equal(255, Assert.IsAssignableFrom<ISolidColorBrush>(window.Background).Color.A);
            foreach (var key in new[] { "GlassBaseBrush", "ChromeSecondaryBrush", "TextSecondaryBrush",
                         "GlassAccentBrush", "DangerBrush", "SuccessBrush" })
                Assert.False(window.Resources.ContainsKey(key), $"A glass override remained after fallback: {key}");
        }
        finally { window.Close(); }
    }

    private static Color Solid(Window window, string key)
    {
        if (!window.Resources.TryGetResource(key, window.ActualThemeVariant, out var value))
            Assert.True(Application.Current!.TryGetResource(key, window.ActualThemeVariant, out value), key);
        var brush = Assert.IsAssignableFrom<ISolidColorBrush>(value);
        var color = brush.Color;
        return Color.FromArgb((byte)Math.Round(color.A * brush.Opacity), color.R, color.G, color.B);
    }

    private static Color Over(Color color, Color background)
    {
        var alpha = color.A / 255.0;
        byte Mix(byte first, byte second) => (byte)Math.Round(first * alpha + second * (1 - alpha));
        return Color.FromRgb(Mix(color.R, background.R), Mix(color.G, background.G), Mix(color.B, background.B));
    }

    private static void Legible(Color foreground, Color background, double minimum, string area)
    {
        static double Linear(byte channel)
        {
            var value = channel / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }
        static double Luminance(Color color) =>
            0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
        var first = Luminance(foreground);
        var second = Luminance(background);
        var ratio = (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
        Assert.True(ratio >= minimum, $"{area}: {foreground} over {background} is {ratio:F3}:1.");
    }

    private sealed class Policy : IBackdropPolicy
    {
        public BackdropAvailability Availability { get; set; } = BackdropAvailability.Available;
        public BackdropAvailability Read(TopLevel topLevel) => Availability;
    }
}
