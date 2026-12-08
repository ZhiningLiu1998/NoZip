using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using No.Appearance;
using NoZip.Core;
using Xunit;
using static NoZip.App.Tests.UiDriver;

namespace NoZip.App.Tests;

public sealed class ArchiveCreationWindowTests
{
    [AvaloniaFact]
    public async Task NewArchiveKeepsTheOpenArchiveAndDeduplicatesDroppedChildren()
    {
        using var fixture = new ArchiveFixture();
        var folder = Directory.CreateDirectory(Path.Combine(fixture.Root, "Documents"));
        var file = Path.Combine(folder.FullName, "note.txt");
        File.WriteAllText(file, "Original");
        await InWindow(new TestArchiveService(), async window =>
        {
            await window.OpenArchiveAsync(fixture.ArchivePath);
            var entries = Control<ListBox>(window, "EntryList");
            Click(window, Row(window, "readme.txt"));
            var selected = entries.SelectedItem;
            Press(window, PhysicalKey.N, RawInputModifiers.Control);
            Assert.True(Control<ListBox>(window, "SourceList").IsEffectivelyVisible);
            Assert.False(Control<Button>(window, "CreateButton").IsEffectivelyEnabled);

            await Drop(window, file);
            await Drop(window, folder.FullName, file);
            var source = Assert.IsType<SourceRow>(Assert.Single(Control<ListBox>(window, "SourceList").Items));
            Assert.Equal(folder.FullName, source.Path);
            Assert.EndsWith("Documents.zip", Control<TextBox>(window, "SaveAsBox").Text);
            Assert.True(Control<Button>(window, "CreateButton").IsEffectivelyEnabled);
            Capture(window, "create-folder");
            Click(window, "CloseDraftButton");
            Assert.True(entries.IsEffectivelyVisible);
            Assert.Same(selected, entries.SelectedItem);
            Assert.Equal("Original", File.ReadAllText(file));
        });
    }

    [AvaloniaTheory]
    [InlineData(".zip")]
    [InlineData(".tar.gz")]
    public async Task CreateWritesTheSelectedFilesThenOpensTheNewArchive(string extension)
    {
        using var fixture = new ArchiveFixture();
        var folder = Directory.CreateDirectory(Path.Combine(fixture.Root, "資料"));
        File.WriteAllText(Path.Combine(folder.FullName, "note.txt"), "A real round trip");
        var output = Path.Combine(fixture.Root, "created" + extension);
        await InWindow(new ArchiveService(), async window =>
        {
            await Drop(window, folder.FullName);
            Type(window, "SaveAsBox", "relative-name");
            Click(window, "CreateButton");
            Assert.Contains("full path", Control<TextBlock>(window, "StatusText").Text);
            Assert.False(File.Exists(output));
            Type(window, "SaveAsBox", output);
            Click(window, "CreateButton");
            await Until(() => File.Exists(output) && !Control<ListBox>(window, "SourceList").IsVisible &&
                              Control<Button>(window, "ExtractAllButton").IsEnabled,
                "Creation did not write and open the new archive.");
            Assert.Contains("Created", Control<TextBlock>(window, "StatusText").Text);
            Assert.NotNull(Row(window, "資料"));
            Assert.Equal("A real round trip", File.ReadAllText(Path.Combine(folder.FullName, "note.txt")));
            Capture(window, extension == ".zip" ? "created-zip" : "created-tar-gzip");
        });
    }

    [AvaloniaFact]
    public async Task ReplacingAnExistingFileRequiresItsOwnConfirmation()
    {
        using var fixture = new ArchiveFixture();
        var input = Path.Combine(fixture.Root, "input.txt");
        File.WriteAllText(input, "new content");
        var existing = Path.Combine(fixture.Root, "old.zip");
        File.WriteAllText(existing, "Keep this until confirmed");
        var service = new TestArchiveService();
        await InWindow(service, async window =>
        {
            Click(window, "NewArchiveButton");
            await Drop(window, input);
            Type(window, "SaveAsBox", existing);
            Click(window, "CreateButton");
            Assert.True(Control<Control>(window, "ReplacePanel").IsEffectivelyVisible);
            Assert.Empty(service.CreationCalls);
            Assert.Equal("Keep this until confirmed", File.ReadAllText(existing));
            Capture(window, "create-replace");
            Click(window, "ReplaceCancelButton");
            Assert.False(Control<Control>(window, "ReplacePanel").IsVisible);
            Assert.Empty(service.CreationCalls);
            Assert.Single(Control<ListBox>(window, "SourceList").Items);
            Click(window, "CreateButton");
            Click(window, "ReplaceButton");
            await Until(() => service.CreationCalls.Count == 1, "Replace did not start creation.");
            var request = Assert.Single(service.CreationCalls);
            Assert.True(request.Overwrite);
            Assert.Equal(existing, request.Destination);
        });
    }

    [AvaloniaFact]
    public async Task CancelKeepsTheDraftReadyForAnotherAttempt()
    {
        using var fixture = new ArchiveFixture();
        var input = Path.Combine(fixture.Root, "input.txt");
        File.WriteAllText(input, "source");
        var service = new TestArchiveService
        {
            Create = async (_, _, token) =>
            {
                await Task.Delay(Timeout.Infinite, token);
                throw new InvalidOperationException("Cancellation was not observed.");
            }
        };
        await InWindow(service, async window =>
        {
            Click(window, "NewArchiveButton");
            await Drop(window, input);
            var destination = Control<TextBox>(window, "SaveAsBox").Text;
            Click(window, "CreateButton");
            await Until(() => Control<Button>(window, "CancelButton").IsVisible, "Cancel was not shown.");
            Assert.False(Control<Button>(window, "CreateButton").IsEnabled);
            Assert.False(Control<Button>(window, "OpenButton").IsEnabled);
            Assert.False(Control<Button>(window, "AddFilesButton").IsEnabled);
            Click(window, "CancelButton");
            await Until(() => Control<Button>(window, "CreateButton").IsEnabled, "The canceled draft was not restored.");
            Assert.Single(Control<ListBox>(window, "SourceList").Items);
            Assert.Equal(destination, Control<TextBox>(window, "SaveAsBox").Text);
            Assert.Contains("canceled", Control<TextBlock>(window, "StatusText").Text);
            Assert.False(File.Exists(destination));
        });
    }

    [AvaloniaTheory]
    [InlineData("ExtractAllButton", 480, 380)]
    [InlineData("ExtractAllButton", 940, 600)]
    [InlineData("ExtractSelectedButton", 480, 380)]
    [InlineData("ExtractSelectedButton", 940, 600)]
    [InlineData("TestButton", 940, 600)]
    [InlineData("CreateButton", 480, 380)]
    [InlineData("CreateButton", 940, 600)]
    public async Task RepeatedStartClickDoesNotCancelTheOperation(string startName, int width, int height)
    {
        using var fixture = new ArchiveFixture();
        var input = Path.Combine(fixture.Root, "input.txt");
        File.WriteAllText(input, "source");
        var operationToken = CancellationToken.None;
        var service = new TestArchiveService
        {
            Extract = async (request, _, token) =>
            {
                operationToken = token;
                await Task.Delay(Timeout.Infinite, token);
                return new ExtractionResult(0, 0, request.Destination);
            },
            Create = async (request, _, token) =>
            {
                operationToken = token;
                await Task.Delay(Timeout.Infinite, token);
                return new CreationResult(request.Destination, 0, 0);
            },
            Verify = async (path, _, _, token) =>
            {
                operationToken = token;
                await Task.Delay(Timeout.Infinite, token);
                return new VerificationResult(path, 0, 0);
            }
        };
        await InWindow(service, async window =>
        {
            window.Width = width;
            window.Height = height;
            if (startName == "CreateButton")
            {
                Click(window, "NewArchiveButton");
                await Drop(window, input);
            }
            else
            {
                await window.OpenArchiveAsync(fixture.ArchivePath);
                Type(window, "DestinationBox", fixture.Destination);
                if (startName == "ExtractSelectedButton")
                    Click(window, Row(window, "readme.txt"));
            }
            Dispatcher.UIThread.RunJobs();
            var start = Control<Button>(window, startName);
            var original = start.TranslatePoint(new Point(start.Bounds.Width / 2, start.Bounds.Height / 2), window);
            Assert.NotNull(original);
            Click(window, start);
            var cancel = Control<Button>(window, "CancelButton");
            await Until(() => cancel.IsEffectivelyVisible && operationToken.CanBeCanceled,
                "The operation did not expose its cancel action.");
            Dispatcher.UIThread.RunJobs();
            var location = cancel.TranslatePoint(default, window);
            Assert.NotNull(location);
            var cancelBounds = new Rect(location.Value, cancel.Bounds.Size);
            Assert.True(new Rect(window.ClientSize).Contains(cancelBounds),
                $"Cancel leaves the {width}×{height} window: {cancelBounds}.");
            Assert.False(cancelBounds.Contains(original.Value),
                $"Cancel replaced the previous start target at {original.Value}: {cancelBounds}.");
            window.MouseMove(original.Value);
            window.MouseDown(original.Value, MouseButton.Left);
            window.MouseUp(original.Value, MouseButton.Left);
            Assert.False(operationToken.IsCancellationRequested, "The second start click canceled the operation.");
            Click(window, cancel);
            await Until(() => operationToken.IsCancellationRequested && !cancel.IsVisible,
                "The visible Cancel action did not finish the operation.");
            Assert.True(start.IsEffectivelyVisible && start.IsEffectivelyEnabled);
        });
    }

    [AvaloniaFact]
    public async Task TestingDoesNotExtractAndAReadFailureIsVisible()
    {
        using var fixture = new ArchiveFixture();
        var service = new TestArchiveService
        {
            Verify = (_, _, _, _) => Task.FromException<VerificationResult>(
                new InvalidDataException("The CRC did not match."))
        };
        await InWindow(service, async window =>
        {
            await window.OpenArchiveAsync(fixture.ArchivePath);
            Press(window, PhysicalKey.T, RawInputModifiers.Control);
            await Until(() => Control<TextBlock>(window, "StatusText").Text?.Contains("CRC") == true,
                "Verification failure was not shown.");
            Assert.Single(service.VerificationCalls);
            Assert.Empty(service.ExtractionCalls);
            Assert.Empty(service.CreationCalls);
            Assert.False(Directory.Exists(fixture.Destination));
            service.Verify = (path, _, _, _) => Task.FromResult(new VerificationResult(path, 4, 1));
            Click(window, "TestButton");
            await Until(() => Control<TextBlock>(window, "StatusText").Text?.Contains("No errors") == true,
                "Verification did not recover.");
            Assert.Contains("1 link", Control<TextBlock>(window, "StatusText").Text);
            Assert.True(Control<Button>(window, "ExtractAllButton").IsEnabled);
        });
    }

    [AvaloniaFact]
    public async Task VerificationCanRequestAPasswordAndThenBeCanceled()
    {
        using var fixture = new ArchiveFixture();
        var service = new TestArchiveService
        {
            Verify = async (_, password, _, token) =>
            {
                if (password != "correct")
                    throw new ArchivePasswordException("A password is required.");
                await Task.Delay(Timeout.Infinite, token);
                throw new InvalidOperationException("Cancellation was not observed.");
            }
        };
        await InWindow(service, async window =>
        {
            await window.OpenArchiveAsync(fixture.ArchivePath);
            Click(window, "TestButton");
            await Until(() => Control<Control>(window, "PasswordPanel").IsVisible, "A password was not requested.");
            Type(window, "PasswordBox", "correct");
            Click(window, "PasswordSubmitButton");
            await Until(() => service.VerificationCalls.Count == 2, "The test did not retry with the password.");
            Assert.Equal("correct", service.VerificationCalls[1].Password);
            Click(window, "CancelButton");
            await Until(() => Control<TextBlock>(window, "StatusText").Text?.Contains("canceled") == true,
                "Cancellation did not finish verification.");
            Capture(window, "test-canceled-after-password");
            Assert.False(Control<Control>(window, "PasswordPanel").IsVisible);
            Assert.True(Control<Control>(window, "StatusBanner").IsEffectivelyVisible);
            Assert.True(Control<Button>(window, "ExtractAllButton").IsEnabled);
            Assert.Empty(service.ExtractionCalls);
        });
    }

    [AvaloniaTheory]
    [InlineData(480, 380)]
    [InlineData(600, 440)]
    public async Task PasswordRetryKeepsItsFieldErrorAndActionsInsideThePrompt(int width, int height)
    {
        using var fixture = new ArchiveFixture();
        var service = new TestArchiveService
        {
            Extract = (request, _, _) => request.Password == "correct"
                ? Task.FromResult(new ExtractionResult(1, 0, request.Destination))
                : Task.FromException<ExtractionResult>(new ArchivePasswordException("The password is incorrect."))
        };
        await InWindow(service, async window =>
        {
            window.Width = width;
            window.Height = height;
            Dispatcher.UIThread.RunJobs();
            await window.OpenArchiveAsync(fixture.ArchivePath);
            Type(window, "DestinationBox", fixture.Destination);
            Click(window, "ExtractAllButton");
            await Until(() => Control<Control>(window, "PasswordPanel").IsVisible,
                "Extraction did not request a password.");
            Type(window, "PasswordBox", "wrong");
            Click(window, "PasswordSubmitButton");
            await Until(() => service.ExtractionCalls.Count == 2 &&
                              Control<TextBlock>(window, "PasswordError").IsVisible,
                "The incorrect password did not leave a retry prompt.");
            Capture(window, $"password-retry-{width}x{height}");

            var panel = Control<Border>(window, "PasswordPanel");
            var panelPosition = panel.TranslatePoint(default, window);
            Assert.NotNull(panelPosition);
            Assert.InRange(panelPosition.Value.Y, 0, window.ClientSize.Height - panel.Bounds.Height);
            foreach (var name in new[] { "PasswordTitle", "PasswordHint", "PasswordBox", "PasswordError",
                         "PasswordCancelButton", "PasswordSubmitButton" })
            {
                var control = Control<Control>(window, name);
                Assert.True(control.IsEffectivelyVisible, name);
                var position = control.TranslatePoint(default, panel);
                Assert.NotNull(position);
                Assert.True(position.Value.X >= panel.Padding.Left - 1 &&
                            position.Value.Y >= panel.Padding.Top - 1 &&
                            position.Value.X + control.Bounds.Width <= panel.Bounds.Width - panel.Padding.Right + 1 &&
                            position.Value.Y + control.Bounds.Height <= panel.Bounds.Height - panel.Padding.Bottom + 1,
                    $"{name} extends beyond the password prompt's content area: " +
                    $"{position.Value}, {control.Bounds.Size}; panel {panel.Bounds.Size}, padding {panel.Padding}.");
            }

            Type(window, "PasswordBox", "correct");
            Click(window, "PasswordSubmitButton");
            await Until(() => !panel.IsVisible, "The visible retry action did not complete extraction.");
            Assert.Equal(3, service.ExtractionCalls.Count);
            Assert.Equal("correct", service.ExtractionCalls[^1].Password);
        });
    }

    [AvaloniaTheory]
    [InlineData(480, 380)]
    [InlineData(980, 680)]
    public async Task CompactDraftKeepsCreateAndTheOutputPathVisible(int width, int height)
    {
        using var fixture = new ArchiveFixture();
        var input = Path.Combine(fixture.Root, "A long document name 日本語.txt");
        File.WriteAllText(input, "source");
        await InWindow(new TestArchiveService(), async window =>
        {
            window.Width = width;
            window.Height = height;
            Dispatcher.UIThread.RunJobs();
            Click(window, "NewArchiveButton");
            await Drop(window, input);
            Click(window, "AdvancedToggle");
            Dispatcher.UIThread.RunJobs();
            foreach (var name in new[] { "SaveAsBox", "CreateButton", "FormatButton", "CompressionButton" })
            {
                var control = Control<Control>(window, name);
                Assert.True(control.IsEffectivelyVisible);
                var position = control.TranslatePoint(new Point(), window);
                Assert.NotNull(position);
                Assert.InRange(position.Value.Y, 0, window.ClientSize.Height - 1);
                Assert.True(position.Value.Y + control.Bounds.Height <= window.ClientSize.Height + 1, name);
            }
            Capture(window, $"create-advanced-{width}");
        });
    }

    [AvaloniaTheory]
    [InlineData(900)]
    [InlineData(480)]
    public async Task FormatAndCompressionAccessKeysWorkAtBothWindowWidths(int width)
    {
        await InWindow(new TestArchiveService(), window =>
        {
            window.Width = width;
            window.Height = 600;
            Click(window, "NewArchiveButton");
            Click(window, "AdvancedToggle");
            foreach (var (name, key) in new[]
                     { ("FormatButton", PhysicalKey.R), ("CompressionButton", PhysicalKey.M) })
            {
                Control<TextBox>(window, "SaveAsBox").Focus();
                Press(window, key, RawInputModifiers.Alt);
                Dispatcher.UIThread.RunJobs();
                var button = Control<Button>(window, name);
                Assert.True(button.IsFocused || button.Flyout?.IsOpen == true,
                    $"{name} cannot be reached with its access key at width {width}.");
                button.Flyout?.Hide();
            }
            Click(window, "AdvancedToggle");
            Control<TextBox>(window, "SaveAsBox").Focus();
            foreach (var (name, key) in new[]
                     { ("FormatButton", PhysicalKey.R), ("CompressionButton", PhysicalKey.M) })
            {
                Press(window, key, RawInputModifiers.Alt);
                Dispatcher.UIThread.RunJobs();
                var button = Control<Button>(window, name);
                Assert.False(button.IsFocused);
                Assert.False(button.Flyout?.IsOpen ?? false);
            }
            return Task.CompletedTask;
        });
    }

    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task CompactDraftKeepsAWholeSourceRowUsableWithAdvancedAndAnError(bool liquid, bool appFrame)
    {
        using var fixture = new ArchiveFixture();
        var paths = Enumerable.Range(1, 3).Select(index => Path.Combine(fixture.Root, $"input-{index}.txt")).ToArray();
        foreach (var path in paths)
            File.WriteAllText(path, "source");
        var previousFrame = WindowCorners.ForceAppFrame;
        WindowCorners.ForceAppFrame = appFrame;
        try
        {
            await InWindow(new TestArchiveService(), async window =>
            {
                window.Width = 480;
                window.Height = 380;
                window.Backdrop.Style = liquid ? GlassStyle.Liquid : GlassStyle.Frosted;
                Click(window, "NewArchiveButton");
                await Drop(window, paths);
                Click(window, "AdvancedToggle");
                Type(window, "SaveAsBox", "relative-path");
                Click(window, "CreateButton");
                Assert.Contains("full path", Control<TextBlock>(window, "StatusText").Text);
                var sources = Control<ListBox>(window, "SourceList");
                Capture(window, $"create-error-{(liquid ? "liquid" : "frosted")}-{(appFrame ? "caption" : "native")}");
                // One complete 32 px item and the list's vertical padding must remain usable.
                Assert.True(sources.Bounds.Height >= 40, $"Only {sources.Bounds.Height} px remain for source files.");
                var first = Assert.IsType<ListBoxItem>(sources.ContainerFromIndex(0));
                var position = first.TranslatePoint(default, sources);
                Assert.NotNull(position);
                Assert.True(new Rect(sources.Bounds.Size).Contains(new Rect(position.Value, first.Bounds.Size)));
                Click(window, first);
                Press(window, PhysicalKey.Delete);
                Assert.Equal(2, sources.ItemCount);
                Assert.All(paths, path => Assert.True(File.Exists(path)));
            });
        }
        finally
        {
            WindowCorners.ForceAppFrame = previousFrame;
        }
    }

    private static async Task Drop(MainWindow window, params string[] paths)
    {
        var data = new DataTransfer();
        foreach (var path in paths)
        {
            IStorageItem? file = Directory.Exists(path)
                ? await window.StorageProvider.TryGetFolderFromPathAsync(path)
                : await window.StorageProvider.TryGetFileFromPathAsync(path);
            Assert.NotNull(file);
            data.Add(DataTransferItem.CreateFile(file));
        }
        window.RaiseEvent(new DragEventArgs(DragDrop.DropEvent, data, window, new Point(200, 150), KeyModifiers.None));
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task InWindow(IArchiveService service, Func<MainWindow, Task> run)
    {
        var window = new MainWindow(service);
        try { window.Show(); Dispatcher.UIThread.RunJobs(); await run(window); }
        finally { window.Close(); Dispatcher.UIThread.RunJobs(); }
    }
}
