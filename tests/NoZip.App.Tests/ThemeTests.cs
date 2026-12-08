using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;

namespace NoZip.App.Tests;

public sealed class ThemeTests
{
    // NoZip's accent, from its logo (Styles/NoBrand.axaml), reaches the shared brushes and Fluent's controls.
    [AvaloniaTheory]
    [InlineData(false, "#845002", "#CFBEA5")]
    [InlineData(true, "#D2A473", "#5B4C3B")]
    public void TheAccentIsTheLogosInEachTheme(bool dark, string accent, string selection)
    {
        var theme = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        Assert.Equal(Color.Parse(accent), Resource<ISolidColorBrush>("AccentBrush", theme).Color);
        Assert.Equal(Color.Parse(accent), Resource<ISolidColorBrush>("GlassAccentBrush", theme).Color);
        var selected = Resource<ISolidColorBrush>("SelectionBrush", theme);
        var opacity = dark ? .34 : .32;
        Assert.Equal(Color.Parse(accent), selected.Color);
        Assert.Equal(opacity, selected.Opacity);
        var surface = Resource<ISolidColorBrush>("SurfaceBaseBrush", theme).Color;
        var expected = Color.Parse(selection);
        Assert.InRange(Math.Abs(selected.Color.R * opacity + surface.R * (1 - opacity) - expected.R), 0, 1);
        Assert.InRange(Math.Abs(selected.Color.G * opacity + surface.G * (1 - opacity) - expected.G), 0, 1);
        Assert.InRange(Math.Abs(selected.Color.B * opacity + surface.B * (1 - opacity) - expected.B), 0, 1);
        Assert.Equal(Color.Parse(accent), Resource<Color>("SystemAccentColor", theme));
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void SelectedInputTextRemainsReadable(bool dark)
    {
        var text = new TextBox { Text = "C:\\Example\\Selected path" };
        var window = new Window
        {
            Width = 400, Height = 160, Content = text,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        try
        {
            window.Show();
            text.Focus();
            text.SelectAll();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var presenter = Assert.Single(text.GetVisualDescendants().OfType<TextPresenter>());
            var foreground = Assert.IsAssignableFrom<ISolidColorBrush>(
                presenter.SelectionForegroundBrush ?? presenter.Foreground).Color;
            var background = Assert.IsAssignableFrom<ISolidColorBrush>(presenter.SelectionBrush).Color;
            static double Linear(byte channel)
            {
                var value = channel / 255.0;
                return value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
            }
            static double Luminance(Color color) =>
                .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
            var first = Luminance(foreground);
            var second = Luminance(background);
            var ratio = (Math.Max(first, second) + .05) / (Math.Min(first, second) + .05);
            Assert.True(ratio >= 4.5,
                $"Selected input text {foreground} over {background} has only {ratio:F2}:1 contrast.");
        }
        finally { window.Close(); }
    }

    private static T Resource<T>(string key, ThemeVariant theme)
    {
        Assert.True(Application.Current!.TryGetResource(key, theme, out var value), $"{key} is missing.");
        return Assert.IsAssignableFrom<T>(value);
    }
}
