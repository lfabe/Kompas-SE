using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KompasStampEditor.Models;
using KompasStampEditor.Services;
using Microsoft.Win32;

namespace KompasStampEditor;

public partial class MainWindow : Window
{
    private const string KompasConnectionMessage =
        "Подключение к КОМПАС-3D… Запуск или подключение может занять несколько секунд.";

    private readonly SettingsStore _settingsStore = new();
    private readonly NamedTemplateStore _namedTemplateStore = new();
    private EmployeeCatalog? _employeeCatalog;
    private readonly NetworkEmployeeStore _employeeStore = new();
    private string? _employeeRevision;
    private AppSettings _settings = new();
    private NamedTemplateCatalog _templateCatalog = new();
    private CancellationTokenSource? _scanCancellation;
    private IReadOnlyList<string> _scannedFiles = [];
    private SearchSnapshot? _scannedSnapshot;
    private bool _canSaveSettings = true;
    private bool _settingsLoaded;
    private bool _isScanning;
    private bool _suppressTemplateSelection;
    private bool _isProcessing;
    private bool _isChoosingFolder;
    private bool _allowClose;
    private string? _scanError;

    public MainWindow()
    {
        Fields = new(StampFieldCatalog.All.Select(definition => new StampFieldInput(definition)));
        InitializeComponent();
        DataContext = this;
    }

    public ObservableCollection<StampFieldInput> Fields { get; }

    public ObservableCollection<string> TemplateNames { get; } = [];

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        var result = await _settingsStore.LoadAsync();
        _settings = StartupSettingsPolicy.CreateSessionSettings(result.Settings);
        _canSaveSettings = result.CanSave;
        ApplySettingsToControls();

        string? templateWarning = null;
        try
        {
            _templateCatalog = await _namedTemplateStore.LoadAsync();
        }
        catch (Exception exception)
        {
            _templateCatalog = new();
            templateWarning = $"Не удалось загрузить именованные шаблоны: {exception.Message}";
        }

        PopulateTemplateNames(_settings.SelectedTemplateName);
        _settingsLoaded = true;
        await RefreshDocumentScanAsync(immediate: true);

        if (result.Warning is not null)
        {
            MessageBox.Show(this, result.Warning, "Настройки", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        if (templateWarning is not null)
        {
            MessageBox.Show(this, templateWarning, "Шаблоны", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private bool CanRefreshDocuments => _settingsLoaded && !_isProcessing && !_isScanning &&
        !_isChoosingFolder && !_allowClose && !string.IsNullOrWhiteSpace(FolderTextBox.Text);

    private async void Window_Activated(object? sender, EventArgs e)
    {
        if (CanRefreshDocuments)
        {
            await RefreshDocumentScanAsync(immediate: true);
        }
    }

    private void RefreshDocuments_CanExecute(object sender, CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = CanRefreshDocuments;
        e.Handled = true;
    }

    private async void RefreshDocuments_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        e.Handled = true;
        if (CanRefreshDocuments)
        {
            await RefreshDocumentScanAsync(immediate: true);
        }
    }

    private async void BrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Выбор папки с документами КОМПАС",
            FolderName = Directory.Exists(FolderTextBox.Text) ? FolderTextBox.Text : string.Empty,
        };

        _isChoosingFolder = true;
        try
        {
            if (dialog.ShowDialog(this) == true)
            {
                await SelectDocumentFolderAsync(dialog.FolderName);
            }
        }
        finally
        {
            _isChoosingFolder = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private Task SelectDocumentFolderAsync(string folder)
    {
        if (string.Equals(FolderTextBox.Text, folder, StringComparison.Ordinal))
        {
            return RefreshDocumentScanAsync(immediate: true);
        }

        FolderTextBox.Text = folder;
        return Task.CompletedTask;
    }

    private void FieldTextBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is TextBox { DataContext: StampFieldInput field })
        {
            field.Value = StampValueSanitizer.Sanitize(field.Definition.Name, field.Value);
        }
    }

    private void FieldSelectionHeader_Click(object sender, RoutedEventArgs e)
    {
        StampFieldSelection.ToggleAll(Fields);
        UpdateReadyState();
    }

    private void ClearForm_Click(object sender, RoutedEventArgs e)
    {
        foreach (var field in Fields)
        {
            field.Apply = false;
            field.Value = string.Empty;
            field.DateValue = string.Empty;
            field.SignaturePath = null;
            field.SignatureSizePercent = SignatureRaster.DefaultSizePercent;
        }

        TemplateComboBox.SelectedItem = null;
        _settings.SelectedTemplateName = string.Empty;
        UpdateReadyState();
    }

    private async void SaveNamedTemplate_Click(object sender, RoutedEventArgs e)
    {
        var currentName = TemplateComboBox.SelectedItem as string ?? "Новый шаблон";
        await SaveNamedTemplateAsAsync(currentName);
    }

    private async Task SaveNamedTemplateAsAsync(string suggestedName)
    {
        var dialog = new TemplateNameDialog("Сохранить шаблон", suggestedName) { Owner = this };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var name = dialog.TemplateName;
        if (_templateCatalog.Templates.ContainsKey(name) &&
            !string.Equals(name, TemplateComboBox.SelectedItem as string, StringComparison.OrdinalIgnoreCase) &&
            MessageBox.Show(
                this,
                $"Шаблон «{name}» уже существует. Перезаписать его?",
                "Шаблоны",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        _templateCatalog.Templates[name] = CaptureFieldStates();
        await SaveTemplateCatalogAsync(name);
        ShowInformation($"Шаблон «{name}» сохранён.");
    }

    private void TemplateMenuButton_Click(object sender, RoutedEventArgs e)
    {
        if (TemplateMenuButton.ContextMenu is null)
        {
            return;
        }

        TemplateMenuButton.ContextMenu.PlacementTarget = TemplateMenuButton;
        TemplateMenuButton.ContextMenu.IsOpen = true;
    }

    private async void ImportTemplate_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Импортировать шаблон",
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
            ApplyTemplateFields(template, clearMissing: false);
            await SaveNamedTemplateAsAsync(Path.GetFileNameWithoutExtension(dialog.FileName));
        }
        catch (Exception exception)
        {
            ShowError($"Не удалось импортировать шаблон:\n{exception.Message}");
        }
    }

    private async void ExportTemplate_Click(object sender, RoutedEventArgs e)
    {
        if (TemplateComboBox.SelectedItem is not string name ||
            !_templateCatalog.Templates.TryGetValue(name, out var template))
        {
            ShowWarning("Сначала выберите шаблон.");
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Экспортировать шаблон",
            FileName = name,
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
            await TemplateStore.SaveAsync(dialog.FileName, template);
            ShowInformation("Шаблон экспортирован.");
        }
        catch (Exception exception)
        {
            ShowError($"Не удалось экспортировать шаблон:\n{exception.Message}");
        }
    }

    private async void RenameTemplate_Click(object sender, RoutedEventArgs e)
    {
        if (TemplateComboBox.SelectedItem is not string currentName ||
            !_templateCatalog.Templates.TryGetValue(currentName, out var template))
        {
            return;
        }

        var dialog = new TemplateNameDialog("Переименовать шаблон", currentName) { Owner = this };
        if (dialog.ShowDialog() != true || string.Equals(dialog.TemplateName, currentName, StringComparison.Ordinal))
        {
            return;
        }

        var newName = dialog.TemplateName;
        if (_templateCatalog.Templates.ContainsKey(newName))
        {
            ShowWarning($"Шаблон «{newName}» уже существует.");
            return;
        }

        _templateCatalog.Templates.Remove(currentName);
        _templateCatalog.Templates[newName] = template;
        await SaveTemplateCatalogAsync(newName);
    }

    private async void DeleteTemplate_Click(object sender, RoutedEventArgs e)
    {
        if (TemplateComboBox.SelectedItem is not string name ||
            MessageBox.Show(
                this,
                $"Удалить шаблон «{name}»?",
                "Шаблоны",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        _templateCatalog.Templates.Remove(name);
        var nextName = GetOrderedTemplateNames().FirstOrDefault();
        await SaveTemplateCatalogAsync(nextName);
        if (nextName is not null)
        {
            ApplyTemplateFields(_templateCatalog.Templates[nextName], clearMissing: true);
        }
    }

    private void TemplateComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressTemplateSelection || TemplateComboBox.SelectedItem is not string name ||
            !_templateCatalog.Templates.TryGetValue(name, out var template))
        {
            return;
        }

        _settings.SelectedTemplateName = name;
        foreach (var field in Fields) field.SignaturePath = null;
        ApplyTemplateFields(template, clearMissing: true);
        UpdateReadyState();
    }

    private void FieldApplyChanged(object sender, RoutedEventArgs e) => UpdateReadyState();

    private EmployeeCatalog RefreshEmployeeCatalog()
    {
        var (catalog, revision) = _employeeStore.Read();
        if (_employeeCatalog is not null && string.Equals(_employeeRevision, revision, StringComparison.Ordinal))
        {
            catalog.Dispose();
            return _employeeCatalog;
        }
        var hadSelections = Fields.Any(field => field.HasEmployeeSelection);
        foreach (var field in Fields) field.ClearEmployeeSelection();
        _employeeCatalog?.Dispose();
        _employeeCatalog = catalog;
        _employeeRevision = revision;
        if (hadSelections) ShowWarning("Общий справочник обновился. Выберите сотрудников заново; ранее выбранные из справочника подписи сброшены.");
        return catalog;
    }

    private void EmployeePicker_Click(object sender, RoutedEventArgs e)
    {
        if (_isProcessing || sender is not Button { DataContext: StampFieldInput field } || !field.SupportsSignature) return;
        try
        {
            var catalog = RefreshEmployeeCatalog();
            if (catalog.Entries.Count == 0)
            {
                ShowWarning("Общий справочник пока пуст. Обратитесь к ответственному за справочник. Ручной выбор PNG доступен.");
                return;
            }
            var dialog = new EmployeePickerDialog(catalog.Entries) { Owner = this };
            if (dialog.ShowDialog() != true || dialog.SelectedEmployee is not { } employee) return;
            field.SelectEmployee(employee, catalog.GetSignaturePath(employee));
            UpdateReadyState();
        }
        catch (Exception ex) { ShowWarning($"Не удалось загрузить сетевой справочник. Ручной выбор PNG доступен.\n{ex.Message}"); }
    }

    private void EmployeeDirectory_Click(object sender, RoutedEventArgs e)
    {
        if (_isProcessing) return;
        try
        {
            _employeeStore.EnsureFolder();
            var (initial, revision) = _employeeStore.Read();
            using (initial)
            {
                var canEdit = _employeeStore.CanWrite();
                var entries = initial.Entries;
                if (canEdit && revision is null && File.Exists(EmployeeCatalog.DraftPath) &&
                    MessageBox.Show(this, "Перенести ранее заполненный локальный справочник в общий? Данные будут опубликованы только после сохранения.", "Справочник", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
                {
                    using var draft = EmployeeCatalog.LoadDraftOrEmbedded();
                    entries = draft.Entries.ToArray();
                }
                var dialog = new EmployeeDirectoryDialog(entries, canEdit, updated => _employeeStore.Save(updated, revision)) { Owner = this };
                if (dialog.ShowDialog() != true) return;
                RefreshEmployeeCatalog();
                UpdateReadyState();
            }
        }
        catch (Exception ex) { ShowWarning($"Не удалось открыть или обновить общий справочник: {ex.Message}"); }
    }

    protected override void OnClosed(EventArgs e)
    {
        _employeeCatalog?.Dispose();
        base.OnClosed(e);
    }

    private void Signature_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: StampFieldInput field } || !field.SupportsSignature) return;
        var dialog = new OpenFileDialog { Filter = "PNG (*.png)|*.png", CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        try { field.SignaturePath = dialog.FileName; UpdateReadyState(); }
        catch (Exception ex) { ShowWarning(ex.Message); }
    }

    private void Signature_Clear(object sender, MouseButtonEventArgs e)
    {
        if (sender is Button { DataContext: StampFieldInput field }) { field.SignaturePath = null; UpdateReadyState(); e.Handled = true; }
    }

    private async void StartProcessing_Click(object sender, RoutedEventArgs e)
    {
        if (!_settingsLoaded || _isScanning || _isProcessing)
        {
            return;
        }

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

        // Do not process a cached catalog signature after the shared catalog changed or became inaccessible.
        if (Fields.Any(field => field.HasEmployeeSelection))
        {
            try
            {
                var previous = _employeeRevision;
                RefreshEmployeeCatalog();
                if (!string.Equals(previous, _employeeRevision, StringComparison.Ordinal)) { UpdateReadyState(); return; }
            }
            catch (Exception ex) { ShowWarning($"Не удалось подтвердить актуальность общего справочника. Обработка не начата.\n{ex.Message}"); return; }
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

        var snapshot = CaptureSearchSnapshot();
        if (_scannedSnapshot != snapshot)
        {
            await RefreshDocumentScanAsync(immediate: true);
        }

        if (_isScanning || snapshot != CaptureSearchSnapshot())
        {
            return;
        }

        if (_scanError is not null)
        {
            ShowError($"Не удалось просмотреть папку:\n{_scanError}");
            return;
        }

        var files = _scannedFiles;

        if (files.Count == 0)
        {
            ShowWarning("В выбранной папке не найдены документы указанных типов.");
            return;
        }

        // Freeze the batch before opening dialogs, which can reactivate this window.
        SetProcessingState(true);
        try
        {
            if (values.Keys.Any(key => key.StartsWith(SignatureRaster.Prefix, StringComparison.Ordinal)))
            {
                var kinds = files.Select(DocumentKindExtensions.FromPath).ToHashSet();
                if (kinds.Any(kind => kind is not (DocumentKind.Drawing or DocumentKind.Specification)))
                { ShowWarning("PNG-подписи недоступны для FRW. Исключите фрагменты из пакета."); return; }
                var hasSpecs = kinds.Contains(DocumentKind.Specification);
                if (hasSpecs && ExportPdfCheckBox.IsChecked != true)
                { ShowWarning("Подписи для SPW добавляются только в PDF. Включите экспорт PDF или снимите выбор PNG."); return; }
                var hasDrawings = kinds.Contains(DocumentKind.Drawing);
                var target = (hasDrawings ? "Чертежи CDW — PNG в самом документе, первый лист №1, последующие №2.\n" : "") +
                    (hasSpecs ? "Спецификации SPW — PNG только в PDF, первый лист А4 с оформлением №17. Выбранные текстовые поля сохранятся в SPW. Занятые графы подписи не заменяются.\n" : "");
                var replaceExisting = hasDrawings && ReplaceSignaturesCheckBox.IsChecked == true;
                if (replaceExisting) values[SignatureRaster.ReplaceKey] = "true";
                var replacementWarning = !hasDrawings ? "" : replaceExisting
                    ? "\nВ выбранных графах CDW будут заменены однозначно распознанные встроенные растры. Старые PNG не содержат надёжной метки подписанта. Убедитесь, что это подписи, а не другие изображения, и что замена разрешена.\n"
                    : "\nЗанятые графы будут пропущены.\n";
                var signatureEntries = values.Where(pair => pair.Key.StartsWith(SignatureRaster.Prefix, StringComparison.Ordinal)).ToArray();
                var roles = string.Join("\n", signatureEntries.Select(pair => $"{pair.Key}: {Fields.First(field => field.Definition.Name == pair.Key[SignatureRaster.Prefix.Length..]).SignatureLabel} ({SignatureRaster.GetSizePercent(values, pair.Key[SignatureRaster.Prefix.Length..])}%; Y={SignatureRaster.GetVerticalOffset(values, pair.Key[SignatureRaster.Prefix.Length..]):+0.0;-0.0;0.0} мм)"));
                var revisionWarning = signatureEntries.Any(pair => pair.Key == SignatureRaster.Prefix + "Изм.")
                    ? "\nПодпись изменения размещается в первой строке таблицы изменений первого листа. На последующих листах PNG не проставляется.\n" : string.Empty;
                var sizeWarning = signatureEntries.Any(pair => SignatureRaster.GetSizePercent(values, pair.Key[SignatureRaster.Prefix.Length..]) > 100)
                    ? "\nРазмер свыше 100% может перекрывать соседние графы и подписи. Проверьте предпросмотр.\n" : string.Empty;
                if (MessageBox.Show(this, $"{target}Перед обработкой рабочих документов рекомендуется создать резервные копии.\nФайлов: {files.Count}\n{roles}\n{sizeWarning}{revisionWarning}{replacementWarning}\nПодтверждаете право использовать эти изображения в каждом выбранном документе?", "Вставка PNG", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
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

            var hideOuterFrame = ExportPdfCheckBox.IsChecked == true && HideOuterFrameCheckBox.IsChecked == true;
            if (hideOuterFrame && files.Any(path => DocumentKindExtensions.FromPath(path) != DocumentKind.Drawing))
            {
                ShowWarning("Скрытие внешней рамки поддерживается только в CDW. Исключите SPW и FRW из пакета.");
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
            if (hideOuterFrame) AppendResult("PDF: скрытие внешней рамки включено.");
            ShowKompasConnectionStatus();

            var progress = new Progress<ProcessingProgress>(UpdateProgress);
            var processingService = new DocumentProcessingService(new KompasComGatewayFactory(hideOuterFrame));
            var results = await processingService.ProcessAsync(items, values, progress);
            var summary = ProcessingSummary.From(results);
            var stampTotal = results.Count(result => !result.PdfOnly);

            AppendResult("--------------------------------------------------");
            AppendResult($"Обработка завершена. Всего: {summary.Total}");
            AppendResult($"  - Штампы обновлены: {summary.StampsUpdated}/{stampTotal}");
            if (pdfFolder is not null)
            {
                AppendResult($"  - PDF созданы: {summary.PdfsCreated}/{summary.Total}");
                AppendResult($"  - Ошибки PDF: {summary.PdfFailures}");
            }
            AppendResult($"  - Ошибки изменения штампа: {summary.StampFailures}");

            var summaryText = $"Обработка завершена.\n" +
                $"Штампы обновлены: {summary.StampsUpdated} из {stampTotal}.\n" +
                (pdfFolder is not null
                    ? $"PDF созданы: {summary.PdfsCreated} из {summary.Total}.\nОшибки PDF: {summary.PdfFailures}.\n"
                    : string.Empty) +
                $"Ошибки изменения штампа: {summary.StampFailures}.";

            var icon = (summary.StampFailures == 0 && summary.PdfFailures == 0)
                ? MessageBoxImage.Information
                : MessageBoxImage.Warning;

            SetStatus(
                summary.StampFailures == 0 && summary.PdfFailures == 0 ? "✓" : "!",
                $"Обработка завершена · успешно {results.Count(r => r.Success)} из {summary.Total}",
                summary.StampFailures == 0 && summary.PdfFailures == 0
                    ? (Brush)FindResource("ReadyBrush")
                    : (Brush)FindResource("WarningBrush"));

            MessageBox.Show(this, summaryText, "Готово", MessageBoxButton.OK, icon);
        }
        catch (Exception exception)
        {
            AppendResult($"Критическая ошибка: {exception.Message}");
            SetStatus("!", "Обработка завершилась с ошибкой", (Brush)FindResource("WarningBrush"));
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
        _scanCancellation?.Cancel();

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
        FolderTextBox.Text = _settings.LastFolder;
        SearchSubdirectoriesCheckBox.IsChecked = _settings.SearchSubdirs;
        ProcessDrawingsCheckBox.IsChecked = _settings.ProcessDrawings;
        ProcessSpecificationsCheckBox.IsChecked = _settings.ProcessSpecifications;
        ExportPdfCheckBox.IsChecked = false;
        HideOuterFrameCheckBox.IsChecked = false;

        foreach (var field in Fields)
        {
            field.Apply = false;
            field.Value = string.Empty;
            field.DateValue = string.Empty;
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
        _settings.SelectedTemplateName = TemplateComboBox.SelectedItem as string ?? string.Empty;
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

    private Dictionary<string, string> CaptureSelectedValues() =>
        StampFieldValueCollector.CaptureSelected(Fields);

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

    private async void SearchCriteriaChanged(object sender, RoutedEventArgs e)
    {
        if (_settingsLoaded)
        {
            await RefreshDocumentScanAsync();
        }
    }

    private async Task RefreshDocumentScanAsync(bool immediate = false)
    {
        if (_isProcessing || _allowClose)
        {
            return;
        }

        _scanCancellation?.Cancel();
        _scanCancellation?.Dispose();
        _scanCancellation = new();
        var cancellationToken = _scanCancellation.Token;
        var snapshot = CaptureSearchSnapshot();

        _scanError = null;
        _scannedSnapshot = null;

        if (!Directory.Exists(snapshot.Folder) || (!snapshot.ProcessDrawings && !snapshot.ProcessSpecifications))
        {
            _isScanning = false;
            _scannedFiles = [];
            DocumentCountTextBlock.Text = "Найдено документов: 0";
            UpdateReadyState();
            return;
        }

        _isScanning = true;
        DocumentCountTextBlock.Text = "Обновление списка…";
        SetStatus("…", "Обновление списка…", (Brush)FindResource("MutedBrush"));
        UpdateReadyState();

        try
        {
            if (!immediate)
            {
                await Task.Delay(300, cancellationToken);
            }

            var files = await Task.Run(
                () => DocumentFileFinder.Find(
                    snapshot.Folder,
                    snapshot.IncludeSubdirectories,
                    snapshot.ProcessDrawings,
                    snapshot.ProcessSpecifications),
                cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();
            _scannedFiles = files;
            _scannedSnapshot = snapshot;
            DocumentCountTextBlock.Text = $"Найдено документов: {files.Count}";
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            _scannedFiles = [];
            _scanError = exception.Message;
            DocumentCountTextBlock.Text = "Документы недоступны";
        }
        finally
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                _isScanning = false;
                UpdateReadyState();
            }
        }
    }

    private SearchSnapshot CaptureSearchSnapshot() => new(
        FolderTextBox.Text.Trim(),
        SearchSubdirectoriesCheckBox.IsChecked == true,
        ProcessDrawingsCheckBox.IsChecked == true,
        ProcessSpecificationsCheckBox.IsChecked == true);

    private void UpdateReadyState()
    {
        FieldSelectionHeaderCheckBox.IsChecked = StampFieldSelection.GetHeaderState(Fields);
        CommandManager.InvalidateRequerySuggested();

        if (!_settingsLoaded || _isProcessing || _isScanning)
        {
            StartButton.IsEnabled = false;
            return;
        }

        var snapshot = CaptureSearchSnapshot();
        var hasSelectedFields = Fields.Any(field => field.Apply || field.SignaturePath is not null);
        StartButton.IsEnabled = Directory.Exists(snapshot.Folder) &&
            (snapshot.ProcessDrawings || snapshot.ProcessSpecifications) &&
            _scanError is null &&
            _scannedSnapshot == snapshot &&
            _scannedFiles.Count > 0 &&
            hasSelectedFields;

        if (!Directory.Exists(snapshot.Folder))
        {
            SetStatus("!", "Укажите существующую папку", (Brush)FindResource("WarningBrush"));
        }
        else if (!snapshot.ProcessDrawings && !snapshot.ProcessSpecifications)
        {
            SetStatus("!", "Выберите типы документов", (Brush)FindResource("WarningBrush"));
        }
        else if (_scanError is not null)
        {
            SetStatus("!", "Не удалось просмотреть выбранную папку", (Brush)FindResource("WarningBrush"));
        }
        else if (_scannedFiles.Count == 0)
        {
            SetStatus("", "Документы выбранных типов не найдены", (Brush)FindResource("MutedBrush"));
        }
        else if (!hasSelectedFields)
        {
            SetStatus("", $"Выберите поля · {RussianText.Documents(_scannedFiles.Count)}", (Brush)FindResource("MutedBrush"));
        }
        else
        {
            SetStatus("✓", $"Готово к обработке · {RussianText.Documents(_scannedFiles.Count)}", (Brush)FindResource("ReadyBrush"));
        }
    }

    private void SetStatus(string icon, string text, Brush brush)
    {
        StatusIconTextBlock.Text = icon;
        StatusIconTextBlock.Foreground = brush;
        StatusIconBorder.BorderBrush = brush;
        StatusTextBlock.Text = text;
    }

    private void PopulateTemplateNames(string? selectedName)
    {
        var orderedNames = GetOrderedTemplateNames().ToList();
        var resolvedName = !string.IsNullOrEmpty(selectedName) && _templateCatalog.Templates.ContainsKey(selectedName)
            ? selectedName
            : null;

        _suppressTemplateSelection = true;
        TemplateNames.Clear();
        foreach (var name in orderedNames)
        {
            TemplateNames.Add(name);
        }
        TemplateComboBox.SelectedItem = resolvedName;
        TemplateEmptyTextBlock.Visibility = orderedNames.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
        _settings.SelectedTemplateName = resolvedName ?? string.Empty;
        _suppressTemplateSelection = false;
    }

    private IEnumerable<string> GetOrderedTemplateNames() => _templateCatalog.Templates.Keys
        .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase);

    private async Task SaveTemplateCatalogAsync(string? selectedName)
    {
        try
        {
            await _namedTemplateStore.SaveAsync(_templateCatalog);
            PopulateTemplateNames(selectedName);
            _settings.SelectedTemplateName = selectedName ?? string.Empty;
        }
        catch (Exception exception)
        {
            ShowError($"Не удалось сохранить именованные шаблоны:\n{exception.Message}");
        }
    }

    private void ApplyTemplateFields(
        IReadOnlyDictionary<string, TemplateFieldState> template,
        bool clearMissing)
    {
        foreach (var field in Fields)
        {
            if (!template.TryGetValue(field.Definition.Name, out var state))
            {
                if (clearMissing)
                {
                    field.Apply = false;
                    field.Value = string.Empty;
                    field.DateValue = string.Empty;
                }
                continue;
            }

            field.Apply = false;
            field.Value = state.Value;
            field.DateValue = field.Definition.HasDate ? state.DateValue ?? string.Empty : string.Empty;
            field.Apply = state.Apply;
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
        SetStatus("•", $"Обработано: {progress.Current} из {progress.Total}", (Brush)FindResource("PrimaryBrush"));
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
                $"{result.Message}: {Path.GetFileName(result.PdfPath)}; {result.PdfMessage}",
            ProcessingOutcome.PartialSuccess when !string.IsNullOrWhiteSpace(result.PdfMessage) =>
                $"{result.Message}: {result.PdfMessage}",
            _ => result.Message,
        };

        AppendResult($"{status} [{result.DocumentKind.ToDisplayName()}] {Path.GetFileName(result.FilePath)}: {details}");
    }

    private void SetProcessingState(bool isProcessing)
    {
        _isProcessing = isProcessing;
        CommandManager.InvalidateRequerySuggested();
        InputArea.IsEnabled = !isProcessing;
        StartButton.IsEnabled = false;
        if (!isProcessing)
        {
            ProcessingProgressBar.IsIndeterminate = false;
            ProcessingProgressBar.Value = 0;
            ProcessingProgressBar.Visibility = Visibility.Collapsed;
            var snapshot = CaptureSearchSnapshot();
            StartButton.IsEnabled = !_isScanning && Directory.Exists(snapshot.Folder) &&
                (snapshot.ProcessDrawings || snapshot.ProcessSpecifications) &&
                _scanError is null &&
                _scannedSnapshot == snapshot &&
                _scannedFiles.Count > 0 &&
                Fields.Any(field => field.Apply || field.SignaturePath is not null);
        }
    }

    private void ShowKompasConnectionStatus()
    {
        ProcessingProgressBar.Visibility = Visibility.Visible;
        ProcessingProgressBar.Value = 0;
        ProcessingProgressBar.IsIndeterminate = true;
        SetStatus("•", KompasConnectionMessage, (Brush)FindResource("PrimaryBrush"));
        AppendResult(KompasConnectionMessage);
    }

    private void ResultTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ResultPlaceholderTextBlock.Visibility = string.IsNullOrEmpty(ResultTextBox.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void AppendResult(string message)
    {
        ResultTextBox.Text = ProcessingLogText.Append(ResultTextBox.Text, message);
        var diagnosticLog = Environment.GetEnvironmentVariable("STAMPEDITOR_DIAGNOSTIC_LOG");
        if (!string.IsNullOrWhiteSpace(diagnosticLog))
        {
            try { File.AppendAllText(diagnosticLog, $"{DateTime.Now:O} {message}{Environment.NewLine}"); }
            catch (IOException) { /* UI retains the result even when the diagnostic drive is unavailable. */ }
            catch (UnauthorizedAccessException) { }
        }
        ResultTextBox.CaretIndex = ResultTextBox.Text.Length;
        ResultTextBox.ScrollToEnd();
    }

    private void ShowInformation(string message) =>
        MessageBox.Show(this, message, "KompasStampEditor", MessageBoxButton.OK, MessageBoxImage.Information);

    private void ShowWarning(string message) =>
        MessageBox.Show(this, message, "Предупреждение", MessageBoxButton.OK, MessageBoxImage.Warning);

    private void ShowError(string message) =>
        MessageBox.Show(this, message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);

    private sealed record SearchSnapshot(
        string Folder,
        bool IncludeSubdirectories,
        bool ProcessDrawings,
        bool ProcessSpecifications);
}
