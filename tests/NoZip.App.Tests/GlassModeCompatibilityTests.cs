using System.Reflection;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using No.Appearance;
using Xunit;

namespace No.Appearance.Tests;

public sealed class GlassModeCompatibilityTests
{
    [AvaloniaTheory]
    [InlineData(null, 100)]
    [InlineData("{}", 100)]
    [InlineData("{\"frostedGlass\":false}", 0)]
    [InlineData("{\"frostedGlass\":true}", 100)]
    [InlineData("{\"glassIntensity\":0,\"glassStyle\":\"liquid\"}", 0)]
    [InlineData("{\"glassIntensity\":1,\"glassStyle\":\"frosted\"}", 100)]
    [InlineData("{\"glassIntensity\":60,\"glassStyle\":\"liquid\"}", 100)]
    [InlineData("{\"glassIntensity\":100,\"glassStyle\":\"future-style\"}", 100)]
    [InlineData("{\"glassIntensity\":60,\"frostedGlass\":false}", 100)]
    [InlineData("{\"glassIntensity\":101,\"frostedGlass\":false}", 0)]
    [InlineData("{\"glassIntensity\":50.5,\"frostedGlass\":true}", 100)]
    [InlineData("{\"glassIntensity\":\"60\",\"frostedGlass\":false}", 0)]
    public void EarlierGlassChoicesBecomeTwoModesWithoutRewritingTheFile(string? original, int expected)
    {
        using var files = new Files();
        if (original is not null)
            File.WriteAllText(files.Settings, original);
        using var session = new Session(new BackdropSettingsFile(files.Settings));
        using var reference = new Session();
        reference.Backdrop.Preferred = expected != 0;
        reference.ReportBlur();
        session.Backdrop.Refresh();
        session.ReportBlur();

        Assert.Equal(expected != 0, session.Backdrop.Preferred);
        Assert.Equal(expected != 0, session.Backdrop.IsActive);
        Assert.Equal(Assert.IsAssignableFrom<ISolidColorBrush>(reference.Window.Background).Color,
            Assert.IsAssignableFrom<ISolidColorBrush>(session.Window.Background).Color);
        if (original is null)
            Assert.False(File.Exists(files.Settings));
        else
            Assert.Equal(original, File.ReadAllText(files.Settings));
    }

    [AvaloniaFact]
    public void SelectingModesWritesOnlyZeroOrOneHundredAndKeepsOtherSettings()
    {
        using var files = new Files();
        File.WriteAllText(files.Settings,
            "{\"glassIntensity\":35,\"glassStyle\":\"liquid\",\"iconStyle\":\"pixel\",\"future\":{\"keep\":[3,null]}}");
        using (var session = new Session(new BackdropSettingsFile(files.Settings)))
        {
            foreach (var enabled in new[] { false, true })
            {
                session.Backdrop.Preferred = enabled;
                Assert.Equal(enabled, session.Backdrop.Preferred);
                using var saved = JsonDocument.Parse(File.ReadAllText(files.Settings));
                Assert.Equal(enabled ? 100 : 0, saved.RootElement.GetProperty("glassIntensity").GetInt32());
                Assert.Equal(enabled, saved.RootElement.GetProperty("frostedGlass").GetBoolean());
                Assert.Equal("liquid", saved.RootElement.GetProperty("glassStyle").GetString());
                Assert.Equal("pixel", saved.RootElement.GetProperty("iconStyle").GetString());
                var retained = saved.RootElement.GetProperty("future").GetProperty("keep");
                Assert.Equal(2, retained.GetArrayLength());
                Assert.Equal(3, retained[0].GetInt32());
                Assert.Equal(JsonValueKind.Null, retained[1].ValueKind);
            }
        }
        using var reopened = new Session(new BackdropSettingsFile(files.Settings));
        Assert.True(reopened.Backdrop.Preferred);
    }

    [AvaloniaFact]
    public void ARefusedModeSaveRevertsTheChoiceAndCanBeRetried()
    {
        using var files = new Files();
        Directory.CreateDirectory(files.Settings);
        using var session = new Session(new BackdropSettingsFile(files.Settings));
        session.Backdrop.Preferred = false;
        Assert.True(session.Backdrop.SaveFailed);
        Assert.True(session.Backdrop.Preferred);
        Assert.True(Directory.Exists(files.Settings));

        Directory.Delete(files.Settings);
        session.Backdrop.Preferred = false;
        Assert.False(session.Backdrop.SaveFailed);
        Assert.False(session.Backdrop.Preferred);
        using var saved = JsonDocument.Parse(File.ReadAllText(files.Settings));
        Assert.Equal(0, saved.RootElement.GetProperty("glassIntensity").GetInt32());
    }

    private sealed class Session : IDisposable
    {
        public Window Window { get; } = new()
        {
            Width = 400, Height = 300, RequestedThemeVariant = ThemeVariant.Dark
        };
        public WindowBackdrop Backdrop { get; }

        public Session(IBackdropSettings? settings = null)
        {
            Window.Resources["Surface"] = new SolidColorBrush(Color.Parse("#202020"));
            Backdrop = WindowBackdrop.Attach(Window, "Surface", settings, new Policy());
            Window.Show();
            ReportBlur();
        }

        public void ReportBlur()
        {
            // Exercise the actual resource selection; headless does not render the native blur.
            typeof(TopLevel).GetMethod("HandleTransparencyLevelChanged",
                BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(Window, [WindowTransparencyLevel.AcrylicBlur]);
            Dispatcher.UIThread.RunJobs();
        }

        public void Dispose()
        {
            Window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private sealed class Policy : IBackdropPolicy
    {
        public BackdropAvailability Read(TopLevel topLevel) => BackdropAvailability.Available;
    }

    private sealed class Files : IDisposable
    {
        private readonly string directory = Path.Combine(Path.GetTempPath(), "No-glass-mode-" + Guid.NewGuid().ToString("N"));
        public string Settings => Path.Combine(directory, "settings.json");
        public Files() => Directory.CreateDirectory(directory);
        public void Dispose() => Directory.Delete(directory, recursive: true);
    }
}
