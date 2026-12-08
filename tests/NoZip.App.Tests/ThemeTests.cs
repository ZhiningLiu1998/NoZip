using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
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

    private static T Resource<T>(string key, ThemeVariant theme)
    {
        Assert.True(Application.Current!.TryGetResource(key, theme, out var value), $"{key} is missing.");
        return Assert.IsAssignableFrom<T>(value);
    }
}
