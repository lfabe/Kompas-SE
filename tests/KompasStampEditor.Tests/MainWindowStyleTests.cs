using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class MainWindowStyleTests
{
    [Fact]
    public void DatePicker_UsesSameBackgroundAsTextBox()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var app = new App();
                app.InitializeComponent();
                var window = new MainWindow();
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
