using System.Windows;
using System.Windows.Controls;

namespace KompasStampEditor;

public partial class TemplateNameDialog : Window
{
    public TemplateNameDialog(string title, string initialName)
    {
        InitializeComponent();
        Title = title;
        NameTextBox.Text = initialName;
        NameTextBox.SelectAll();
        NameTextBox.Focus();
    }

    public string TemplateName => NameTextBox.Text.Trim();

    private void NameTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (SaveButton is not null)
        {
            SaveButton.IsEnabled = TemplateName.Length is > 0 and <= 80;
        }
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }
}
