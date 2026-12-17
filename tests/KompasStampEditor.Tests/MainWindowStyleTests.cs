using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using KompasStampEditor.Models;
using KompasStampEditor.Services;
using System.Text.Json;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class MainWindowStyleTests
{
    [Fact]
    public void Window_SupportsLayoutTemplatesAndDocumentRefresh()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var app = new App();
                app.InitializeComponent();
                var window = new MainWindow();
                typeof(MainWindow).GetField("_canSaveSettings", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(window, false);
                Assert.Equal(770, window.Height);
                Assert.Equal(770, window.MinHeight);
                Assert.Equal("Заменять подписи", window.ReplaceSignaturesCheckBox.Content);
                Assert.Equal("Экспортировать в PDF", window.ExportPdfCheckBox.Content);
                var options = Assert.IsType<StackPanel>(window.ExportPdfCheckBox.Parent);
                Assert.Equal(Orientation.Horizontal, options.Orientation);
                Assert.Equal(5, options.Children.Count);
                Assert.True(options.Children.IndexOf(window.ReplaceSignaturesCheckBox) < options.Children.IndexOf(window.ExportPdfCheckBox));

                var fieldsControl = FindLogicalChild<ItemsControl>(window);
                Assert.NotNull(fieldsControl);

                var fieldRow = Assert.IsAssignableFrom<FrameworkElement>(
                    fieldsControl.ItemTemplate.LoadContent());
                fieldRow.DataContext = window.Fields[0];
                LayoutRow(fieldRow);

                var datePicker = FindVisualChild<DatePicker>(fieldRow);
                Assert.NotNull(datePicker);

                var textBoxBackground = Assert.IsType<SolidColorBrush>(window.FolderTextBox.Background);
                var datePickerBackground = Assert.IsType<SolidColorBrush>(datePicker.Background);
                Assert.Equal(textBoxBackground.Color, datePickerBackground.Color);

                VerifySignaturePreview(window, fieldRow);
                VerifyTemplateCanBeReselectedAfterClear(window);
                MainWindowDocumentRefreshChecks.Run(window);

                app.Shutdown();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    private static void VerifySignaturePreview(MainWindow window, FrameworkElement fieldRow)
    {
        var previewBox = Assert.IsType<ContentPresenter>(fieldRow.FindName("SignatureRowPreview"));
        var field = window.Fields[0];
        var path = Path.Combine(Path.GetTempPath(), $"StampEditorPreview_{Guid.NewGuid():N}.png");
        var pixels = Enumerable.Repeat((byte)255, 40 * 10 * 4).ToArray();
        var bitmap = BitmapSource.Create(40, 10, 300, 300, PixelFormats.Bgra32, null, pixels, 40 * 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        try
        {
            using (var stream = File.Create(path)) encoder.Save(stream);
            field.SignaturePath = path;
            Assert.NotNull(field.SignaturePreviewImage);
            Assert.True(field.SignaturePreviewImage!.IsFrozen);
            LayoutRow(fieldRow);
            // Inspect the actual realized visual, not an isolated DataTemplate. A parent
            // Viewbox could otherwise shrink the cell even when its declared size is correct.
            var cell = Assert.IsType<Grid>(VisualTreeHelper.GetChild(previewBox, 0));
            var rowHeight100 = fieldRow.ActualHeight;
            var image = Assert.IsType<Image>(cell.Children[1]);
            Assert.Same(field.SignaturePreviewImage, image.Source);
            Assert.Equal(143, cell.ActualWidth, 6);
            Assert.Equal(53, cell.ActualHeight, 6);
            var cellOutline = Assert.IsType<Border>(cell.Children[2]);
            AssertCellSize(cellOutline, fieldRow, 135, 45);
            Assert.Equal(129.6, image.ActualWidth, 6);
            Assert.Equal(32.4, image.ActualHeight, 6);
            Assert.Equal(HorizontalAlignment.Center, image.HorizontalAlignment);
            Assert.Equal(VerticalAlignment.Center, image.VerticalAlignment);

            var slider = Assert.IsType<Slider>(FindVisualChild<Slider>(fieldRow));
            Assert.Equal(10, slider.Minimum);
            Assert.Equal(300, slider.Maximum);
            slider.SetCurrentValue(Slider.ValueProperty, 70d);
            slider.GetBindingExpression(Slider.ValueProperty)!.UpdateSource();
            LayoutRow(fieldRow);
            Assert.Equal(70, field.SignatureSizePercent);
            Assert.All(window.Fields.Skip(1), f => Assert.Equal(100, f.SignatureSizePercent));
            Assert.Equal(90.72, image.Width, 6);
            Assert.Equal(22.68, image.Height, 6);
            Assert.Contains("70%", field.SignaturePreviewDescription);
            slider.SetCurrentValue(Slider.ValueProperty, 137d);
            slider.GetBindingExpression(Slider.ValueProperty)!.UpdateSource();
            Assert.Equal(137, field.SignatureSizePercent);
            Assert.Equal(177.552, image.Width, 6);
            slider.SetCurrentValue(Slider.ValueProperty, 300d);
            slider.GetBindingExpression(Slider.ValueProperty)!.UpdateSource();
            LayoutRow(fieldRow);
            Assert.Equal(300, field.SignatureSizePercent);
            Assert.Equal(388.8, image.ActualWidth, 6);
            Assert.Equal(97.2, image.ActualHeight, 6);
            Assert.True(fieldRow.ActualHeight > rowHeight100);
            AssertCellSize(cellOutline, fieldRow, 135, 45);
            AssertContained(image, cell);
            var height300 = fieldRow.ActualHeight;
            field.SignatureVerticalOffsetMm = 2;
            LayoutRow(fieldRow);
            Assert.True(fieldRow.ActualHeight > height300);
            AssertCellSize(cellOutline, fieldRow, 135, 45);
            AssertContained(image, cell);
            field.SignatureVerticalOffsetMm = 0;
            slider.SetCurrentValue(Slider.ValueProperty, 100d);
            slider.GetBindingExpression(Slider.ValueProperty)!.UpdateSource();
            LayoutRow(fieldRow);
            Assert.Equal(rowHeight100, fieldRow.ActualHeight, 6);
            slider.SetCurrentValue(Slider.ValueProperty, 300d);
            slider.GetBindingExpression(Slider.ValueProperty)!.UpdateSource();
            LayoutRow(fieldRow);
            Assert.Contains("300%", field.SignaturePreviewDescription);
            Assert.Contains("выходит за границы", field.SignaturePreviewDescription);
            var second = window.Fields[1];
            second.SignaturePath = path;
            second.SignatureSizePercent = 43;
            var captured = KompasStampEditor.Services.StampFieldValueCollector.CaptureSelected(window.Fields);
            Assert.Equal("300", captured[KompasStampEditor.Services.SignatureRaster.SizeKeyFor(field.Definition.Name)]);
            Assert.Equal("43", captured[KompasStampEditor.Services.SignatureRaster.SizeKeyFor(second.Definition.Name)]);
            Assert.Equal(path, captured[KompasStampEditor.Services.SignatureRaster.Prefix + second.Definition.Name]);
            second.SignaturePath = null;
            second.SignatureSizePercent = 100;
            VerifyEmployeeSelection(field, path);
            // Preview keeps a frozen, fully loaded bitmap, not an open file handle.
            File.Delete(path);
            Assert.False(File.Exists(path));
            Assert.Throws<FileNotFoundException>(() => { field.SignaturePath = path; });
            Assert.NotNull(field.SignaturePreviewImage);
            field.SignaturePath = null;
            Assert.Null(field.SignaturePreviewImage);
            Assert.Null(image.Source);
            Assert.Equal(0, image.Width);
            Assert.Equal(0, image.Height);
        }
        finally
        {
            field.SignaturePath = null;
            field.SignatureSizePercent = 100;
            window.Fields[1].SignaturePath = null;
            window.Fields[1].SignatureSizePercent = 100;
            File.Delete(path);
        }
    }

    private static void LayoutRow(FrameworkElement row)
    {
        row.Measure(new Size(1150, double.PositiveInfinity));
        row.Arrange(new Rect(0, 0, 1150, row.DesiredSize.Height));
        row.UpdateLayout();
    }

    private static void AssertCellSize(FrameworkElement outline, FrameworkElement ancestor, double width, double height)
    {
        var bounds = outline.TransformToAncestor(ancestor).TransformBounds(new Rect(outline.RenderSize));
        Assert.Equal(width, bounds.Width, 6);
        Assert.Equal(height, bounds.Height, 6);
    }

    private static void AssertContained(FrameworkElement image, FrameworkElement canvas)
    {
        var bounds = image.TransformToAncestor(canvas).TransformBounds(new Rect(image.RenderSize));
        Assert.True(bounds.Left >= 0 && bounds.Top >= 0 &&
                    bounds.Right <= canvas.ActualWidth + 0.000001 && bounds.Bottom <= canvas.ActualHeight + 0.000001);
    }

    private static void VerifyEmployeeSelection(StampFieldInput field, string path)
    {
        var previousPercent = field.SignatureSizePercent;
        var json = JsonSerializer.SerializeToUtf8Bytes(new[]
        {
            new { fullName = "Тестовый сотрудник", stampName = "Тестовый", scale = 137, verticalOffsetMm = 1.2, png = Convert.ToBase64String(File.ReadAllBytes(path)) },
        });
        using var stream = new MemoryStream(json);
        string? extracted = null;
        using (var catalog = EmployeeCatalog.Read(stream))
        {
            var employee = Assert.Single(catalog.Entries);
            var dialog = new EmployeePickerDialog(catalog.Entries);
            Assert.Single(dialog.EmployeesList.Items.Cast<object>());
            dialog.SearchBox.Text = "Нет совпадения";
            Assert.Empty(dialog.EmployeesList.Items.Cast<object>());
            dialog.SearchBox.Text = "тестовый";
            Assert.Single(dialog.EmployeesList.Items.Cast<object>());
            dialog.Close();
            var editor = new EmployeeDirectoryDialog(catalog.Entries);
            editor.EmployeeList.SelectedItem = employee;
            Assert.Equal(employee.FullName, editor.FullNameBox.Text);
            Assert.Equal(137d, editor.ScaleSlider.Value);
            Assert.NotNull(editor.SignatureImage.Source);
            editor.ScaleSlider.Value = 300;
            Assert.Equal(680.4d, editor.SignatureImage.Width, 6);
            Assert.Equal(688.4d, editor.PreviewArea.Width, 6);
            Assert.Equal(215.9d, editor.PreviewArea.Height, 6);
            var outline = Assert.IsType<Border>(editor.PreviewArea.Children[2]);
            Assert.Equal(236.25d, outline.Width);
            Assert.Equal(78.75d, outline.Height);
            editor.PreviewArea.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            editor.PreviewArea.Arrange(new Rect(new Point(), editor.PreviewArea.DesiredSize));
            AssertContained(editor.SignatureImage, editor.PreviewArea);
            var actions = Assert.IsType<StackPanel>(editor.ResetOffsetButton.Parent);
            Assert.Same(actions, editor.SaveCardButton.Parent);
            Assert.Equal(Orientation.Horizontal, actions.Orientation);
            // Exercise the real routed keyboard event, including when a Slider has focus.
            var source = HwndSource.FromHwnd(new WindowInteropHelper(editor).EnsureHandle());
            Assert.NotNull(source);
            Assert.True(RaiseArrow(editor.ScaleSlider, source!, Key.Up));
            Assert.Equal(-20.475d, editor.PreviewShift.Y, 6);
            Assert.Equal(219.05d, editor.PreviewArea.Height, 6);
            Assert.True(RaiseArrow(editor.PreviewArea, source!, Key.Down));
            Assert.Equal(-18.9d, editor.PreviewShift.Y, 6);
            RaiseArrow(editor.FullNameBox, source!, Key.Up);
            Assert.Equal(-18.9d, editor.PreviewShift.Y, 6);
            Assert.Equal(300d, editor.ScaleSlider.Value);
            Assert.Contains("300%", editor.SizeLabel.Text);
            editor.ResetOffsetButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(0d, editor.PreviewShift.Y);
            Assert.True(RaiseArrow(editor.EmployeeList, source!, Key.Down));
            Assert.Equal(1.575d, editor.PreviewShift.Y, 6);
            editor.SaveCardButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(-0.1d, Assert.IsType<EmployeeEntry>(editor.EmployeeList.SelectedItem).VerticalOffsetMm, 6);
            editor.Close();
            var reader = new EmployeeDirectoryDialog(catalog.Entries, canEdit: false);
            Assert.True(reader.FullNameBox.IsReadOnly);
            Assert.True(reader.StampNameBox.IsReadOnly);
            Assert.False(reader.ScaleSlider.IsEnabled);
            reader.MovePreview(1);
            Assert.Equal(-18.9d, reader.PreviewShift.Y, 6);
            var readerSource = HwndSource.FromHwnd(new WindowInteropHelper(reader).EnsureHandle());
            Assert.NotNull(readerSource);
            RaiseArrow(reader.PreviewArea, readerSource!, Key.Up);
            Assert.Equal(-18.9d, reader.PreviewShift.Y, 6);
            Assert.False(reader.AddButton.IsEnabled);
            Assert.False(reader.DeleteButton.IsEnabled);
            Assert.False(reader.PngButton.IsEnabled);
            Assert.False(reader.SaveCardButton.IsEnabled);
            Assert.False(reader.SaveDirectoryButton.IsEnabled);
            Assert.NotNull(reader.SignatureImage.Source);
            reader.Close();
            extracted = catalog.GetSignaturePath(employee);
            field.SelectEmployee(employee, extracted);
            Assert.Equal("Тестовый", field.Value);
            Assert.True(field.Apply);
            Assert.Equal(137, field.SignatureSizePercent);
            Assert.Equal(1.2, field.SignatureVerticalOffsetMm);
            Assert.Equal(-10.8, field.SignaturePreviewOffsetY, 6);
            Assert.Equal(employee.FullName, field.SignatureLabel);
            Assert.NotNull(field.SignaturePreviewImage);
            Assert.Equal(extracted, StampFieldValueCollector.CaptureSelected(new[] { field })[SignatureRaster.Prefix + field.Definition.Name]);
            field.Value = "Другой";
            Assert.Null(field.SignaturePath);
            field.SelectEmployee(employee, extracted);
            field.Apply = false;
            Assert.Null(field.SignaturePath);
            field.Value = string.Empty;
            field.SignaturePath = path;
            field.SignatureSizePercent = previousPercent;
            // Revision signer must not overwrite, enable or clear the numeric revision field.
            var revision = new StampFieldInput(StampFieldCatalog.Get("Изм.")) { Value = "2", DateValue = "17.12.26" };
            Assert.True(revision.SupportsSignature);
            revision.SelectEmployee(employee, extracted);
            Assert.Equal("2", revision.Value);
            Assert.False(revision.Apply);
            Assert.Equal(137, revision.SignatureSizePercent);
            Assert.Equal(1.2, revision.SignatureVerticalOffsetMm);
            Assert.Equal(employee.FullName, revision.SignatureLabel);
            revision.Value = "3";
            revision.Apply = true;
            var revisionValues = StampFieldValueCollector.CaptureSelected(new[] { revision });
            Assert.Equal("3", revisionValues["Изм."]);
            Assert.Equal("17.12.26", revisionValues["Изм. (дата)"]);
            Assert.Equal(extracted, revisionValues[SignatureRaster.Prefix + "Изм."]);
            Assert.Equal("1.2", revisionValues[SignatureRaster.OffsetKeyFor("Изм.")]);
            revision.Apply = false;
            Assert.Equal(extracted, revision.SignaturePath);
            revision.ClearEmployeeSelection();
            Assert.Null(revision.SignaturePath);
        }
        Assert.False(File.Exists(extracted));
    }

    private static bool RaiseArrow(UIElement target, PresentationSource source, Key key)
    {
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent
        };
        target.RaiseEvent(args);
        return args.Handled;
    }

    private static void VerifyTemplateCanBeReselectedAfterClear(MainWindow window)
    {
        // Reuse the unshown window: WPF allows only one Application per test process.
        var catalog = Assert.IsType<NamedTemplateCatalog>(typeof(MainWindow)
            .GetField("_templateCatalog", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(window));
        const string templateName = "Проект А";
        catalog.Templates[templateName] = new()
        {
            ["Разработал"] = new() { Value = "Иванов", DateValue = "02.09.26", Apply = true },
            ["Литера"] = new() { Value = "А", Apply = false },
        };
        window.TemplateNames.Add(templateName);

        var clearItem = window.TemplateMenuButton.ContextMenu.Items.OfType<MenuItem>()
            .Single(item => Equals(item.Header, "Очистить форму"));
        var developer = window.Fields.Single(field => field.Definition.Name == "Разработал");
        var letter = window.Fields.Single(field => field.Definition.Name == "Литера");

        window.TemplateComboBox.SelectedItem = templateName;
        Assert.Equal("Иванов", developer.Value);
        Assert.Equal("02.09.26", developer.DateValue);
        Assert.True(developer.Apply);

        for (var cycle = 0; cycle < 2; cycle++)
        {
            clearItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.All(window.Fields, field =>
            {
                Assert.Empty(field.Value);
                Assert.Empty(field.DateValue);
                Assert.False(field.Apply);
            });

            window.TemplateComboBox.SelectedItem = templateName;

            Assert.Equal("Иванов", developer.Value);
            Assert.Equal("02.09.26", developer.DateValue);
            Assert.True(developer.Apply);
            Assert.Equal("А", letter.Value);
            Assert.False(letter.Apply);
        }
    }

    private static T? FindVisualChild<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match)
            {
                return match;
            }

            var descendant = FindVisualChild<T>(child);
            if (descendant is not null)
            {
                return descendant;
            }
        }

        return null;
    }

    private static T? FindLogicalChild<T>(DependencyObject root)
        where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is T match)
            {
                return match;
            }

            var descendant = FindLogicalChild<T>(child);
            if (descendant is not null)
            {
                return descendant;
            }
        }

        return null;
    }
}
