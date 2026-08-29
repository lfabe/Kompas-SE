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
    private const string KompasConnectionMessage =
        "Подключение к КОМПАС-3D… Запуск или подключение может занять несколько секунд.";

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
                    if (field.Definition.HasDate && state.DateValue is not null)
                    {
                        field.DateValue = state.DateValue;
                    }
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
            if (field.Definition.HasDate)
            {
                field.DateValue = string.Empty;
            }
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

        Dictionary<string, string> values;
        try
        {
            values = CaptureSelectedValues();
        }
        catch (FormatException exception)
        {
            ShowWarning(exception.Message);
            return;
        }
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

        IReadOnlyList<DocumentProcessingItem> items;
        string? pdfFolder = null;
        if (ExportPdfCheckBox.IsChecked == true)
        {
            var pdfDialog = new OpenFolderDialog
            {
                Title = "Выбор папки для сохранения PDF",
            };

            if (pdfDialog.ShowDialog(this) != true)
            {
                return;
            }

            pdfFolder = pdfDialog.FolderName;
            try
            {
                items = PdfExportPathPlanner.Plan(folder, pdfFolder, files);
            }
            catch (Exception exception)
            {
                ShowError($"Не удалось подготовить пути PDF:\n{exception.Message}");
                return;
            }
        }
        else
        {
            items = files.Select(path => new DocumentProcessingItem(path, null)).ToArray();
        }

        await SaveSettingsAsync();
        BeginBatchLog(folder, files, values.Keys, pdfFolder);
        SetProcessingState(true);
        ShowKompasConnectionStatus();

        try
        {
            var progress = new Progress<ProcessingProgress>(UpdateProgress);
            var results = await _processingService.ProcessAsync(items, values, progress);
            var summary = ProcessingSummary.From(results);

            AppendResult("--------------------------------------------------");
            AppendResult($"Обработка завершена. Всего: {summary.Total}");
            AppendResult($"  - Штампы обновлены: {summary.StampsUpdated}/{summary.Total}");
            if (pdfFolder is not null)
            {
                AppendResult($"  - PDF созданы: {summary.PdfsCreated}/{summary.StampsUpdated}");
                AppendResult($"  - Ошибки PDF: {summary.PdfFailures}");
            }
            AppendResult($"  - Ошибки изменения штампа: {summary.StampFailures}");

            var summaryText = $"Обработка завершена.\n" +
                $"Штампы обновлены: {summary.StampsUpdated} из {summary.Total}.\n" +
                (pdfFolder is not null
                    ? $"PDF созданы: {summary.PdfsCreated} из {summary.StampsUpdated}.\nОшибки PDF: {summary.PdfFailures}.\n"
                    : string.Empty) +
                $"Ошибки изменения штампа: {summary.StampFailures}.";

            var icon = (summary.StampFailures == 0 && summary.PdfFailures == 0)
                ? MessageBoxImage.Information
                : MessageBoxImage.Warning;

            MessageBox.Show(this, summaryText, "Готово", MessageBoxButton.OK, icon);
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
                if (field.Definition.HasDate && state.DateValue is not null)
                {
                    field.DateValue = StampDateValue.TryNormalize(state.DateValue, out var normalizedDate)
                        ? normalizedDate
                        : state.DateValue;
                }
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
            return new TemplateFieldState
            {
                Value = field.Value,
                DateValue = field.Definition.HasDate ? field.DateValue : null,
                Apply = field.Apply,
            };
        },
        StringComparer.Ordinal);

    private Dictionary<string, string> CaptureSelectedValues()
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var field in Fields.Where(field => field.Apply))
        {
            field.Value = StampValueSanitizer.Sanitize(field.Definition.Name, field.Value);
            values[field.Definition.Name] = field.Value;

            if (field.Definition.HasDate)
            {
                if (!StampDateValue.TryNormalize(field.DateValue, out var normalizedDate))
                {
                    throw new FormatException(
                        $"Некорректная дата в строке «{field.Definition.Name}». Используйте формат ДД.ММ.ГГГГ.");
                }

                field.DateValue = normalizedDate;
                values[field.Definition.DateValueKey] = normalizedDate;
            }
        }

        return values;
    }

    private void FieldDatePicker_SelectedDateChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is DatePicker
            {
                DataContext: StampFieldInput field,
                SelectedDate: DateTime selectedDate,
            })
        {
            field.DateValue = StampDateValue.Format(DateOnly.FromDateTime(selectedDate));
        }
    }

    private void FieldDatePicker_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is DatePicker { DataContext: StampFieldInput field } &&
            StampDateValue.TryNormalize(field.DateValue, out var normalizedDate))
        {
            field.DateValue = normalizedDate;
        }
    }

    private void BeginBatchLog(string folder, IReadOnlyList<string> files, IEnumerable<string> fieldNames, string? pdfFolder)
    {
        ResultTextBox.Clear();
        AppendResult($"Начало обработки папки: {folder}");
        if (!string.IsNullOrWhiteSpace(pdfFolder))
        {
            AppendResult($"Папка для PDF: {pdfFolder}");
        }
        AppendResult($"Найдено файлов: {files.Count}");
        AppendResult($"  - Чертежей: {files.Count(path => Path.GetExtension(path).Equals(".cdw", StringComparison.OrdinalIgnoreCase))}");
        AppendResult($"  - Фрагментов: {files.Count(path => Path.GetExtension(path).Equals(".frw", StringComparison.OrdinalIgnoreCase))}");
        AppendResult($"  - Спецификаций: {files.Count(path => Path.GetExtension(path).Equals(".spw", StringComparison.OrdinalIgnoreCase))}");
        AppendResult($"Изменяемые поля: {string.Join(", ", fieldNames)}");
        AppendResult("--------------------------------------------------");
    }

    private void UpdateProgress(ProcessingProgress progress)
    {
        ProcessingProgressBar.IsIndeterminate = false;
        ProcessingProgressBar.Value = progress.Total == 0 ? 0 : progress.Current * 100d / progress.Total;
        StatusTextBlock.Text = $"Обработано: {progress.Current} из {progress.Total}";
        var result = progress.Result;
        var status = result.Outcome switch
        {
            ProcessingOutcome.Success => "✓",
            ProcessingOutcome.PartialSuccess => "⚠",
            _ => "✗",
        };

        var details = result.Outcome switch
        {
            ProcessingOutcome.Success when result.PdfCreated && result.PdfPath is not null =>
                $"{result.Message}: {Path.GetFileName(result.PdfPath)}",
            ProcessingOutcome.PartialSuccess when !string.IsNullOrWhiteSpace(result.PdfMessage) =>
                $"{result.Message}: {result.PdfMessage}",
            _ => result.Message,
        };

        AppendResult($"{status} [{result.DocumentKind.ToDisplayName()}] {Path.GetFileName(result.FilePath)}: {details}");
    }

    private void SetProcessingState(bool isProcessing)
    {
        _isProcessing = isProcessing;
        InputArea.IsEnabled = !isProcessing;
        StartButton.IsEnabled = !isProcessing;
        ExitButton.IsEnabled = !isProcessing;
        if (!isProcessing)
        {
            ProcessingProgressBar.IsIndeterminate = false;
            ProcessingProgressBar.Value = 0;
            StatusTextBlock.Text = "Готов к работе";
        }
    }

    private void ShowKompasConnectionStatus()
    {
        ProcessingProgressBar.Value = 0;
        ProcessingProgressBar.IsIndeterminate = true;
        StatusTextBlock.Text = KompasConnectionMessage;
        AppendResult(KompasConnectionMessage);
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
