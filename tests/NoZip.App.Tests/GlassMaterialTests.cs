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
                var layers = footer.Background is IGradientBrush gradient
                    ? gradient.GradientStops.Select(stop => stop.Color).ToArray()
                    : [Assert.IsAssignableFrom<ISolidColorBrush>(footer.Background).Color];
                foreach (var desktop in new[] { Colors.Black, Colors.White })
                    foreach (var layer in layers)
                    {
                        var background = Over(layer, desktop);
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
    public void StrongerGlassClearsTheLayersAndKeepsTextReadable(bool dark, bool liquid)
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
            var previousAlpha = new Dictionary<string, byte>();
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
                foreach (var key in new[] { "GlassBaseBrush", "GlassGroundBrush", "GlassContentBrush" })
                {
                    var color = Solid(window, key);
                    Assert.InRange(color.A, 1, 254);
                    if (previousAlpha.TryGetValue(key, out var before))
                        Assert.True(color.A < before, $"{key} did not become clearer at {strength}.");
                    previousAlpha[key] = color.A;
                }
                var pane = Assert.IsAssignableFrom<IGradientBrush>(window.Resources["GlassPaneBrush"]);
                var controlLayers = liquid
                    ? pane.GradientStops.Select(stop => stop.Color).ToArray()
                    : [Solid(window, "GlassBaseBrush")];
                var primary = Solid(window, "TextPrimaryBrush");
                foreach (var desktop in new[] { Colors.Black, Colors.White })
                {
                    foreach (var layer in controlLayers)
                    {
                        var ground = Over(layer, desktop);
                        Legible(primary, ground, 4.5, "primary controls");
                        Legible(Solid(window, "ChromeSecondaryBrush"), ground, 4.5, "secondary controls");
                        Legible(Solid(window, "GlassAccentBrush"),
                            Over(Solid(window, "GlassSelectedBrush"), ground), 3, "selected icon");
                    }
                    var content = Over(Solid(window, "GlassContentBrush"), desktop);
                    Legible(primary, content, 4.5, "primary content");
                    Legible(Solid(window, "TextSecondaryBrush"), content, 4.5, "secondary content");
                }
                if (strength == 100)
                {
                    Assert.True(Solid(window, "GlassBaseBrush").A < 192, "The chrome still hides most of the backdrop.");
                    Assert.True(Solid(window, "GlassGroundBrush").A < 102, "The open areas should be the clearest layer.");
                    Assert.True(Solid(window, "GlassContentBrush").A < 230, "Content should also reveal the backdrop.");
                    Assert.All(pane.GradientStops, stop => Assert.True(stop.Color.A < 255));
                }
            }
            policy.Availability = BackdropAvailability.TransparencyOff;
            backdrop.Refresh();
            Assert.False(backdrop.IsActive);
            Assert.Equal(255, Assert.IsAssignableFrom<ISolidColorBrush>(window.Background).Color.A);
            foreach (var key in new[] { "GlassBaseBrush", "GlassGroundBrush", "GlassContentBrush",
                         "GlassPaneBrush", "GlassTitleBrush", "ChromeSecondaryBrush", "TextSecondaryBrush" })
                Assert.False(window.Resources.ContainsKey(key), $"A glass override remained after fallback: {key}");
        }
        finally { window.Close(); }
    }

    private static Color Solid(Window window, string key)
    {
        if (window.Resources.TryGetResource(key, window.ActualThemeVariant, out var local))
            return Assert.IsAssignableFrom<ISolidColorBrush>(local).Color;
        Assert.True(Application.Current!.TryGetResource(key, window.ActualThemeVariant, out var shared), key);
        return Assert.IsAssignableFrom<ISolidColorBrush>(shared).Color;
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
