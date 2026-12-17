using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KompasStampEditor.Services;

namespace KompasStampEditor;

public partial class EmployeePickerDialog : Window
{
    private readonly IReadOnlyList<EmployeeEntry> _entries;
    internal EmployeeEntry? SelectedEmployee { get; private set; }

    internal EmployeePickerDialog(IReadOnlyList<EmployeeEntry> entries)
    {
        _entries = entries;
        InitializeComponent();
        EmployeesList.ItemsSource = _entries;
        Loaded += (_, _) => SearchBox.Focus();
    }

    private void Search_Changed(object sender, TextChangedEventArgs e)
    {
        if (EmployeesList is null) return;
        var query = SearchBox.Text.Trim();
        EmployeesList.ItemsSource = _entries.Where(x => x.FullName.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
            x.StampName.Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToArray();
    }

    private void Selection_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (ChooseButton is not null) ChooseButton.IsEnabled = EmployeesList.SelectedItem is EmployeeEntry;
    }

    private void Employee_DoubleClick(object sender, MouseButtonEventArgs e) => Choose();
    private void Choose_Click(object sender, RoutedEventArgs e) => Choose();

    private void Choose()
    {
        if (EmployeesList.SelectedItem is not EmployeeEntry employee) return;
        SelectedEmployee = employee;
        DialogResult = true;
    }
}
