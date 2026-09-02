using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Xunit;

namespace KompasStampEditor.Tests;

internal static class MainWindowDocumentRefreshChecks
{
    // Run on the existing STA thread without showing a window or starting the application.
    public static void Run(MainWindow window)
    {
        var previousContext = SynchronizationContext.Current;
        using var context = new TestSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            var task = VerifyRefreshAsync(window);
            while (!task.IsCompleted)
            {
                context.RunNext();
            }
            task.GetAwaiter().GetResult();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previousContext);
        }
    }

    private static async Task VerifyRefreshAsync(MainWindow window)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"KompasRefreshTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var refreshButton = Assert.IsType<Button>(window.FindName("RefreshDocumentsButton"));
            Assert.Same(NavigationCommands.Refresh, refreshButton.Command);
            var refreshKey = Assert.Single(window.InputBindings.OfType<KeyBinding>(),
                binding => binding.Key == Key.F5);
            Assert.Same(refreshButton.Command, refreshKey.Command);
            Assert.False(NavigationCommands.Refresh.CanExecute(null, window));

            var documentGroup = Assert.IsType<GroupBox>(window.InputArea.Children[0]);
            var contentWidth = window.MinWidth - 48;
            documentGroup.Measure(new Size(contentWidth, double.PositiveInfinity));
            documentGroup.Arrange(new Rect(0, 0, contentWidth, documentGroup.DesiredSize.Height));
            var refreshLeft = refreshButton.TranslatePoint(new Point(), documentGroup).X;
            var countLeft = window.DocumentCountTextBlock.TranslatePoint(new Point(), documentGroup).X;
            var subdirectoriesLeft = window.SearchSubdirectoriesCheckBox.TranslatePoint(new Point(), documentGroup).X;
            Assert.True(subdirectoriesLeft + window.SearchSubdirectoriesCheckBox.ActualWidth <= countLeft);
            Assert.True(countLeft + window.DocumentCountTextBlock.ActualWidth <= refreshLeft);
            Assert.True(refreshLeft + refreshButton.ActualWidth <= contentWidth);

            window.ProcessDrawingsCheckBox.IsChecked = true;
            window.ProcessSpecificationsCheckBox.IsChecked = false;
            window.SearchSubdirectoriesCheckBox.IsChecked = true;
            WriteFile(directory, "original.cdw");
            SetField(window, "_settingsLoaded", true);
            window.FolderTextBox.Text = directory;

            // The debounce interval is also part of the scan: no stale batch can be started.
            Assert.True(GetField<bool>(window, "_isScanning"));
            Assert.False(window.StartButton.IsEnabled);
            Assert.False(NavigationCommands.Refresh.CanExecute(null, window));
            Assert.Equal("Обновление списка…", window.DocumentCountTextBlock.Text);
            await WaitForScanAsync(window);
            AssertFiles(window, "original.cdw");
            Assert.True(window.StartButton.IsEnabled);

            var fields = window.Fields.Select(field => (field.Value, field.DateValue, field.Apply)).ToArray();
            var templateName = window.TemplateComboBox.SelectedItem;
            File.Delete(Path.Combine(directory, "original.cdw"));
            WriteFile(directory, "added.cdw");
            var nested = Directory.CreateDirectory(Path.Combine(directory, "nested")).FullName;
            WriteFile(nested, "nested.frw");
            WriteFile(directory, "ignored.spw");
            WriteFile(directory, "ignored.txt");
            NavigationCommands.Refresh.Execute(null, window);
            await WaitForScanAsync(window);

            AssertFiles(window, "added.cdw", "nested.frw");
            Assert.Equal("Найдено документов: 2", window.DocumentCountTextBlock.Text);
            Assert.Equal(fields, window.Fields.Select(field => (field.Value, field.DateValue, field.Apply)));
            Assert.Equal(templateName, window.TemplateComboBox.SelectedItem);
            Assert.Equal(directory, window.FolderTextBox.Text);
            Assert.True(window.SearchSubdirectoriesCheckBox.IsChecked);
            Assert.False(window.ProcessSpecificationsCheckBox.IsChecked);

            WriteFile(directory, "shortcut.cdw");
            Assert.IsType<RoutedUICommand>(refreshKey.Command).Execute(null, window);
            await WaitForScanAsync(window);
            AssertFiles(window, "added.cdw", "nested.frw", "shortcut.cdw");

            WriteFile(directory, "returned.cdw");
            Activate(window);
            await WaitForScanAsync(window);
            AssertFiles(window, "added.cdw", "nested.frw", "returned.cdw", "shortcut.cdw");

            File.Delete(Path.Combine(directory, "shortcut.cdw"));
            await Assert.IsAssignableFrom<Task>(Invoke(window, "SelectDocumentFolderAsync", directory));
            await WaitForScanAsync(window);
            AssertFiles(window, "added.cdw", "nested.frw", "returned.cdw");

            var batchFiles = GetField<IReadOnlyList<string>>(window, "_scannedFiles");
            var batchCountText = window.DocumentCountTextBlock.Text;
            Invoke(window, "SetProcessingState", true);
            WriteFile(directory, "next-batch.cdw");
            Assert.False(NavigationCommands.Refresh.CanExecute(null, window));
            Activate(window);
            NavigationCommands.Refresh.Execute(null, window);
            Assert.False(GetField<bool>(window, "_isScanning"));
            Assert.Same(batchFiles, GetField<IReadOnlyList<string>>(window, "_scannedFiles"));
            Assert.Equal(batchCountText, window.DocumentCountTextBlock.Text);
            Invoke(window, "SetProcessingState", false);
            NavigationCommands.Refresh.Execute(null, window);
            await WaitForScanAsync(window);
            AssertFiles(window, "added.cdw", "nested.frw", "next-batch.cdw", "returned.cdw");

            // A temporarily missing folder can be recovered without changing the selected path.
            var recovered = Path.Combine(directory, "recovered");
            window.FolderTextBox.Text = recovered;
            await WaitForScanAsync(window);
            AssertFiles(window);
            Assert.False(window.StartButton.IsEnabled);
            Directory.CreateDirectory(recovered);
            WriteFile(recovered, "recovered.cdw");
            Activate(window);
            await WaitForScanAsync(window);
            AssertFiles(window, "recovered.cdw");
            Assert.True(window.StartButton.IsEnabled);
            Assert.Equal(fields, window.Fields.Select(field => (field.Value, field.DateValue, field.Apply)));

            // A newer folder selection must win over an older pending, debounced scan.
            window.FolderTextBox.Text = directory;
            window.FolderTextBox.Text = recovered;
            Assert.False(window.StartButton.IsEnabled);
            await WaitForScanAsync(window);
            AssertFiles(window, "recovered.cdw");
        }
        finally
        {
            SetField(window, "_settingsLoaded", false);
            Directory.Delete(directory, recursive: true);
        }
    }

    private static async Task WaitForScanAsync(MainWindow window)
    {
        var timeout = Stopwatch.StartNew();
        while (GetField<bool>(window, "_isScanning"))
        {
            Assert.True(timeout.Elapsed < TimeSpan.FromSeconds(10), "Document scan did not complete.");
            await Task.Delay(10);
        }
    }

    private static void AssertFiles(MainWindow window, params string[] names) =>
        Assert.Equal(names.OrderBy(name => name, StringComparer.Ordinal),
            GetField<IReadOnlyList<string>>(window, "_scannedFiles")
                .Select(Path.GetFileName).OrderBy(name => name, StringComparer.Ordinal));

    private static void WriteFile(string directory, string name) =>
        File.WriteAllText(Path.Combine(directory, name), string.Empty);

    private static void Activate(MainWindow window) => typeof(Window)
        .GetMethod("OnActivated", BindingFlags.Instance | BindingFlags.NonPublic)!
        .Invoke(window, [EventArgs.Empty]);

    private static object? Invoke(MainWindow window, string name, params object[] arguments) => typeof(MainWindow)
        .GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, arguments);

    private static T GetField<T>(MainWindow window, string name) => (T)typeof(MainWindow)
        .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;

    private static void SetField(MainWindow window, string name, object value) => typeof(MainWindow)
        .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, value);

    // Pump only async continuations, so WPF's queued application startup never opens a GUI.
    private sealed class TestSynchronizationContext : SynchronizationContext, IDisposable
    {
        private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _callbacks = new();

        public override void Post(SendOrPostCallback callback, object? state) => _callbacks.Add((callback, state));

        public void RunNext()
        {
            Assert.True(_callbacks.TryTake(out var work, TimeSpan.FromSeconds(10)), "Async operation did not complete.");
            work.Callback(work.State);
        }

        public void Dispose() => _callbacks.Dispose();
    }
}
