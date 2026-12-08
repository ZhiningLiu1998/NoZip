using System.Text.Json;
using No.Appearance;
using Xunit;

namespace No.Appearance.Tests;

public sealed class GlassSettingsTests
{
    [Theory]
    [InlineData("{\"glassIntensity\":-1,\"glassStyle\":\"unknown\"}")]
    [InlineData("{\"glassIntensity\":101,\"glassStyle\":3}")]
    [InlineData("{\"glassIntensity\":50.5,\"glassStyle\":null}")]
    [InlineData("{\"glassIntensity\":\"60\",\"glassStyle\":\"Liquid\"}")]
    [InlineData("{\"glassIntensity\":null}")]
    [InlineData("{")]
    public void InvalidGlassValuesDoNotChangeTheSettingsDocument(string content)
    {
        using var files = new Files();
        File.WriteAllText(files.Current, content);
        var settings = new BackdropSettingsFile(files.Current);
        Assert.Null(settings.LoadIntensity());
        Assert.Equal(content, File.ReadAllText(files.Current));
    }

    [Fact]
    public void TheFirstModeSaveCarriesTheLegacyDocumentWithoutChangingOtherSettings()
    {
        using var files = new Files();
        const string original = "{\"frostedGlass\":false,\"glassStyle\":\"liquid\",\"iconStyle\":\"pixel\",\"other\":{\"value\":7}}";
        File.WriteAllText(files.Legacy, original);
        var settings = new BackdropSettingsFile(files.Current, files.Legacy);
        Assert.False(settings.Load());
        Assert.False(File.Exists(files.Current));
        Assert.True(settings.SaveIntensity(100));
        var reopened = new BackdropSettingsFile(files.Current, files.Legacy);
        Assert.Equal(100, reopened.LoadIntensity());
        Assert.True(reopened.Load());
        using var json = JsonDocument.Parse(File.ReadAllBytes(files.Current));
        Assert.Equal("liquid", json.RootElement.GetProperty("glassStyle").GetString());
        Assert.Equal("pixel", json.RootElement.GetProperty("iconStyle").GetString());
        Assert.Equal(7, json.RootElement.GetProperty("other").GetProperty("value").GetInt32());
        Assert.Equal(original, File.ReadAllText(files.Legacy));
    }

    private sealed class Files : IDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(), "no-glass-tests-" + Guid.NewGuid().ToString("N"));
        public string Current => Path.Combine(root, "settings.json");
        public string Legacy => Path.Combine(root, "legacy.json");
        public Files() => Directory.CreateDirectory(root);
        public void Dispose() => Directory.Delete(root, recursive: true);
    }
}
