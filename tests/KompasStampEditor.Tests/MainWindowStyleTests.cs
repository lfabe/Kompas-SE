using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KompasStampEditor.Models;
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

                var fieldsControl = FindLogicalChild<ItemsControl>(window);
                Assert.NotNull(fieldsControl);

                var fieldRow = Assert.IsAssignableFrom<FrameworkElement>(
                    fieldsControl.ItemTemplate.LoadContent());
                fieldRow.DataContext = window.Fields[0];
                fieldRow.Measure(new Size(900, 33));
                fieldRow.Arrange(new Rect(0, 0, 900, 33));
                fieldRow.UpdateLayout();

                var datePicker = FindVisualChild<DatePicker>(fieldRow);
                Assert.NotNull(datePicker);

                var textBoxBackground = Assert.IsType<SolidColorBrush>(window.FolderTextBox.Background);
                var datePickerBackground = Assert.IsType<SolidColorBrush>(datePicker.Background);
                Assert.Equal(textBoxBackground.Color, datePickerBackground.Color);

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
