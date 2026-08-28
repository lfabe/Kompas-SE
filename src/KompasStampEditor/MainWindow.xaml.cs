using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KompasStampEditor.Models;
using KompasStampEditor.Services;
using Microsoft.Win32;

namespace KompasStampEditor;

public partial class MainWindow : Window
{
    private readonly SettingsStore _settingsStore = new();
    private readonly DocumentProcessingService _processingService = new(new KompasComGatewayFactory());
    private AppSettings _settings = new();
    private bool _canSaveSettings = true;
    private bool _isProcessing;
    private bool _allowClose;

    public MainWindow()
    {
        Fields = new(StampFieldCatalog.All.Select(definition => new StampFieldInput(definition)));
        InitializeComponent();
        DataContext = this;
    }

    public ObservableCollection<StampFieldInput> Fields { get; }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        var result = await _settingsStore.LoadAsync();
        _settings = result.Settings;
        _canSaveSettings = result.CanSave;
        ApplySettingsToControls();
        StartButton.IsEnabled = true;
        StatusTextBlock.Text = result.Warning ?? "Готов к работе";

        if (result.Warning is not null)
        {
            MessageBox.Show(this, result.Warning, "Настройки", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Выбор папки с документами КОМПАС",
            FolderName = Directory.Exists(FolderTextBox.Text) ? FolderTextBox.Text : string.Empty,
        };

        if (dialog.ShowDialog(this) == true)
        {
            FolderTextBox.Text = dialog.FolderName;
        }
    }

    private void FieldTextBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is TextBox { DataContext: StampFieldInput field })
        {
            field.Value = StampValueSanitizer.Sanitize(field.Definition.Name, field.Value);
        }
    }

    private async void SaveTemplate_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Сохранить шаблон",
            Filter = "JSON файлы (*.json)|*.json|Все файлы (*.*)|*.*",
            DefaultExt = ".json",
            AddExtension = true,
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            await TemplateStore.SaveAsync(dialog.FileName, CaptureFieldStates());
            ShowInformation("Шаблон сохранён.");
        }
        catch (Exception exception)
        {
            ShowError($"Не удалось сохранить шаблон:\n{exception.Message}");
        }
    }

    private async void LoadTemplate_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Загрузить шаблон",
            Filter = "JSON файлы (*.json)|*.json|Все файлы (*.*)|*.*",
            CheckFileExists = true,
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            var template = await TemplateStore.LoadAsync(dialog.FileName);
            foreach (var field in Fields)
            {
                if (template.TryGetValue(field.Definition.Name, out var state))
                {
                    field.Value = state.Value;
                    field.Apply = state.Apply;
                }
            }

            ShowInformation("Шаблон загружен.");
        }
        catch (Exception exception)
        {
            ShowError($"Не удалось загрузить шаблон:\n{exception.Message}");
        }
    }

    private void ClearAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var field in Fields)
        {
            field.Value = string.Empty;
            field.Apply = false;
        }
    }

    private void ApplyAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var field in Fields.Where(field => field.Definition.Name is not ("Изм." or "Номер ИИ")))
        {
            field.Apply = true;
        }
    }

    private async void StartProcessing_Click(object sender, RoutedEventArgs e)
    {
        var folder = FolderTextBox.Text.Trim();
        if (!Directory.Exists(folder))
        {
            ShowError("Указанная папка не существует.");
            return;
        }

        var processDrawings = ProcessDrawingsCheckBox.IsChecked == true;
        var processSpecifications = ProcessSpecificationsCheckBox.IsChecked == true;
        if (!processDrawings && !processSpecifications)
        {
            ShowWarning("Не выбран ни один тип документов для обработки.");
            return;
        }

        var values = CaptureSelectedValues();
        if (values.Count == 0)
        {
            ShowWarning("Не выбрано ни одного поля для изменения.");
            return;
        }

        IReadOnlyList<string> files;
        try
        {
            files = DocumentFileFinder.Find(
                folder,
                SearchSubdirectoriesCheckBox.IsChecked == true,
                processDrawings,
                processSpecifications);
        }
        catch (Exception exception)
        {
            ShowError($"Не удалось просмотреть папку:\n{exception.Message}");
            return;
        }

        if (files.Count == 0)
        {
            ShowWarning("В выбранной папке не найдены документы указанных типов.");
            return;
        }

        if (files.Count > _settings.MaxFilesLimit &&
            MessageBox.Show(
                this,
                $"Будет обработано {files.Count} файлов, что превышает лимит {_settings.MaxFilesLimit}. Продолжить?",
                "Подтверждение",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        await SaveSettingsAsync();
        BeginBatchLog(folder, files, values.Keys);
        SetProcessingState(true);

        try
        {
            var progress = new Progress<ProcessingProgress>(UpdateProgress);
            var results = await _processingService.ProcessAsync(files, values, progress);
            var successCount = results.Count(result => result.Success);
            AppendResult("--------------------------------------------------");
            AppendResult($"Обработка завершена. Успешно: {successCount}/{results.Count}");
            MessageBox.Show(
                this,
                $"Обработка завершена. Успешно обработано: {successCount} из {results.Count}.",
                "Готово",
                MessageBoxButton.OK,
                successCount == results.Count ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        catch (Exception exception)
        {
            AppendResult($"Критическая ошибка: {exception.Message}");
            ShowError($"Произошла ошибка при обработке:\n{exception.Message}");
        }
        finally
        {
            SetProcessingState(false);
        }
    }

    private async void Exit_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await SaveSettingsAsync();
            _allowClose = true;
            Close();
        }
        catch (Exception exception)
        {
            ShowError($"Не удалось сохранить настройки:\n{exception.Message}");
        }
    }

    private async void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_allowClose)
        {
            return;
        }

        if (_isProcessing)
        {
            e.Cancel = true;
            ShowWarning("Дождитесь завершения текущей обработки.");
            return;
        }

        e.Cancel = true;
        try
        {
            await SaveSettingsAsync();
        }
        catch (Exception exception)
        {
            if (MessageBox.Show(
                    this,
                    $"Не удалось сохранить настройки:\n{exception.Message}\n\nВыйти без сохранения?",
                    "Ошибка",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Error) != MessageBoxResult.Yes)
            {
                return;
            }
        }

        _allowClose = true;
        Close();
    }

    private void ApplySettingsToControls()
    {
        FolderTextBox.Text = string.IsNullOrWhiteSpace(_settings.LastFolder)
            ? Environment.CurrentDirectory
            : _settings.LastFolder;
        SearchSubdirectoriesCheckBox.IsChecked = _settings.SearchSubdirs;
        ProcessDrawingsCheckBox.IsChecked = _settings.ProcessDrawings;
        ProcessSpecificationsCheckBox.IsChecked = _settings.ProcessSpecifications;

        foreach (var field in Fields)
        {
            if (_settings.LastValues.TryGetValue(field.Definition.Name, out var state))
            {
                field.Value = StampValueSanitizer.Sanitize(field.Definition.Name, state.Value);
                field.Apply = state.Apply;
            }
        }
    }

    private Task SaveSettingsAsync()
    {
        if (!_canSaveSettings)
        {
            return Task.CompletedTask;
        }

        _settings.LastValues = CaptureFieldStates();
        _settings.LastFolder = FolderTextBox.Text.Trim();
        _settings.SearchSubdirs = SearchSubdirectoriesCheckBox.IsChecked == true;
        _settings.ProcessDrawings = ProcessDrawingsCheckBox.IsChecked == true;
        _settings.ProcessSpecifications = ProcessSpecificationsCheckBox.IsChecked == true;
        return _settingsStore.SaveAsync(_settings);
    }

    private Dictionary<string, TemplateFieldState> CaptureFieldStates() => Fields.ToDictionary(
        field => field.Definition.Name,
        field =>
        {
            field.Value = StampValueSanitizer.Sanitize(field.Definition.Name, field.Value);
            return new TemplateFieldState { Value = field.Value, Apply = field.Apply };
        },
        StringComparer.Ordinal);

    private Dictionary<string, string> CaptureSelectedValues() => Fields
        .Where(field => field.Apply)
        .ToDictionary(
            field => field.Definition.Name,
            field =>
            {
                field.Value = StampValueSanitizer.Sanitize(field.Definition.Name, field.Value);
                return field.Value;
            },
            StringComparer.Ordinal);

    private void BeginBatchLog(string folder, IReadOnlyList<string> files, IEnumerable<string> fieldNames)
    {
        ResultTextBox.Clear();
        AppendResult($"Начало обработки папки: {folder}");
        AppendResult($"Найдено файлов: {files.Count}");
        AppendResult($"  - Чертежей: {files.Count(path => Path.GetExtension(path).Equals(".cdw", StringComparison.OrdinalIgnoreCase))}");
        AppendResult($"  - Фрагментов: {files.Count(path => Path.GetExtension(path).Equals(".frw", StringComparison.OrdinalIgnoreCase))}");
        AppendResult($"  - Спецификаций: {files.Count(path => Path.GetExtension(path).Equals(".spw", StringComparison.OrdinalIgnoreCase))}");
        AppendResult($"Изменяемые поля: {string.Join(", ", fieldNames)}");
        AppendResult("--------------------------------------------------");
    }

    private void UpdateProgress(ProcessingProgress progress)
    {
        ProcessingProgressBar.Value = progress.Total == 0 ? 0 : progress.Current * 100d / progress.Total;
        StatusTextBlock.Text = $"Обработано: {progress.Current} из {progress.Total}";
        var result = progress.Result;
        var status = result.Success ? "✓" : "✗";
        AppendResult($"{status} [{result.DocumentKind.ToDisplayName()}] {Path.GetFileName(result.FilePath)}: {result.Message}");
    }

    private void SetProcessingState(bool isProcessing)
    {
        _isProcessing = isProcessing;
        InputArea.IsEnabled = !isProcessing;
        StartButton.IsEnabled = !isProcessing;
        ExitButton.IsEnabled = !isProcessing;
        if (!isProcessing)
        {
            ProcessingProgressBar.Value = 0;
            StatusTextBlock.Text = "Готов к работе";
        }
    }

    private void AppendResult(string message)
    {
        ResultTextBox.AppendText(message + Environment.NewLine);
        ResultTextBox.ScrollToEnd();
    }

    private void ShowInformation(string message) =>
        MessageBox.Show(this, message, "KompasStampEditor", MessageBoxButton.OK, MessageBoxImage.Information);

    private void ShowWarning(string message) =>
        MessageBox.Show(this, message, "Предупреждение", MessageBoxButton.OK, MessageBoxImage.Warning);

    private void ShowError(string message) =>
        MessageBox.Show(this, message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
}
