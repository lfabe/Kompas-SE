using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using KompasStampEditor.Services;
using Microsoft.Win32;

namespace KompasStampEditor;

public partial class EmployeeDirectoryDialog : Window
{
    private readonly List<EmployeeEntry> _entries;
    private EmployeeEntry? _editing;
    private byte[]? _png;
    private BitmapSource? _bitmap;
    private bool _loading = true;
    private double _offsetMm;
    private const double PreviewUnitsPerMm = 15.75;
    private bool _dirty;
    private readonly bool _canEdit;
    private readonly Action<IReadOnlyList<EmployeeEntry>>? _save;
    internal IReadOnlyList<EmployeeEntry>? SavedEntries { get; private set; }

    internal EmployeeDirectoryDialog(IReadOnlyList<EmployeeEntry> entries, bool canEdit = true, Action<IReadOnlyList<EmployeeEntry>>? save = null)
    {
        _canEdit = canEdit;
        _save = save;
        _entries = entries.ToList();
        InitializeComponent();
        RefreshList();
        LoadEntry(null);
        AccessLabel.Text = canEdit ? "Общий сетевой справочник · редактирование" : "Общий сетевой справочник · только чтение";
        FullNameBox.IsReadOnly = StampNameBox.IsReadOnly = !canEdit;
        ResetOffsetButton.IsEnabled = AddButton.IsEnabled = PngButton.IsEnabled = ScaleSlider.IsEnabled = SaveCardButton.IsEnabled = SaveDirectoryButton.IsEnabled = canEdit;
        if (!canEdit && _entries.Count > 0) { LoadEntry(_entries[0]); RefreshList(_entries[0]); }
    }

    private void RefreshList(EmployeeEntry? selected = null)
    {
        var wasLoading = _loading;
        _loading = true;
        try
        {
            var query = SearchBox.Text.Trim();
            EmployeeList.ItemsSource = _entries.Where(x => x.FullName.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                x.StampName.Contains(query, StringComparison.CurrentCultureIgnoreCase)).OrderBy(x => x.FullName, StringComparer.CurrentCultureIgnoreCase).ToArray();
            EmployeeList.SelectedItem = selected;
        }
        finally { _loading = wasLoading; }
    }

    private void LoadEntry(EmployeeEntry? entry)
    {
        _loading = true;
        try
        {
            _editing = entry;
            _png = entry?.Png;
            _bitmap = null;
            if (_png is not null)
            {
                using var stream = new MemoryStream(_png);
                _bitmap = SignatureRaster.LoadPng(stream);
            }
            EditorTitle.Text = entry is null ? "Новый сотрудник" : (_canEdit ? "Редактирование карточки" : "Карточка сотрудника");
            FullNameBox.Text = entry?.FullName ?? "";
            StampNameBox.Text = entry?.StampName ?? "";
            ScaleSlider.Value = entry?.Scale ?? 100;
            _offsetMm = entry?.VerticalOffsetMm ?? 0;
            DeleteButton.IsEnabled = _canEdit && entry is not null;
            _dirty = false;
            UpdatePreview();
        }
        finally { _loading = false; }
    }

    private bool CanDiscardCard() => !_dirty || MessageBox.Show(this, "В карточке есть несохранённые изменения. Отбросить их?", "Справочник", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private void Search_Changed(object sender, TextChangedEventArgs e)
    {
        if (!_loading) RefreshList(_editing);
    }

    private void Selection_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || EmployeeList.SelectedItem is not EmployeeEntry entry || ReferenceEquals(entry, _editing)) return;
        if (!CanDiscardCard()) { RefreshList(_editing); return; }
        try { LoadEntry(entry); }
        catch (Exception ex) { Warn(ex.Message); LoadEntry(null); }
    }

    private void New_Click(object sender, RoutedEventArgs e)
    {
        if (!_canEdit || !CanDiscardCard()) return;
        RefreshList();
        LoadEntry(null);
        FullNameBox.Focus();
    }

    private void Editor_Changed(object sender, TextChangedEventArgs e) { if (!_loading) _dirty = true; }
    private void Scale_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _dirty = true;
        UpdatePreview();
    }

    private void Png_Click(object sender, RoutedEventArgs e)
    {
        if (!_canEdit) return;
        var dialog = new OpenFileDialog { Filter = "PNG (*.png)|*.png", CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var file = new FileInfo(dialog.FileName);
            if (file.Length > EmployeeCatalog.MaxImageBytes) throw new InvalidDataException("PNG должен быть не больше 2 МБ.");
            var bytes = File.ReadAllBytes(dialog.FileName);
            if (bytes.Length > EmployeeCatalog.MaxImageBytes) throw new InvalidDataException("PNG должен быть не больше 2 МБ.");
            using var stream = new MemoryStream(bytes);
            var image = SignatureRaster.LoadPng(stream);
            _png = bytes;
            _bitmap = image;
            _dirty = true;
            UpdatePreview();
            Keyboard.Focus(PreviewArea);
        }
        catch (Exception ex) { Warn(ex.Message); }
    }

    private void Preview_Click(object sender, MouseButtonEventArgs e)
    {
        Keyboard.Focus(PreviewArea);
        e.Handled = true;
    }

    private void Directory_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Catch the tunnelling event before Slider/ListBox/ScrollViewer consume the arrow.
        // Text editors keep their ordinary keyboard navigation.
        if (!_canEdit || _bitmap is null || e.Key is not (Key.Up or Key.Down) ||
            e.OriginalSource is TextBoxBase ||
            e.KeyboardDevice.Modifiers != ModifierKeys.None) return;
        MovePreview(e.Key == Key.Up ? 1 : -1);
        e.Handled = true;
    }

    internal void MovePreview(int direction)
    {
        if (!_canEdit || _bitmap is null || direction is not (1 or -1)) return;
        var next = Math.Clamp(Math.Round(_offsetMm + direction * SignatureRaster.VerticalOffsetStepMm, 1), -SignatureRaster.MaxVerticalOffsetMm, SignatureRaster.MaxVerticalOffsetMm);
        if (next == _offsetMm) return;
        _offsetMm = next;
        _dirty = true;
        UpdatePreview();
    }

    private void ResetOffset_Click(object sender, RoutedEventArgs e)
    {
        if (!_canEdit) return;
        if (_offsetMm != 0)
        {
            _offsetMm = 0;
            _dirty = true;
            UpdatePreview();
        }
        Keyboard.Focus(PreviewArea);
    }

    private void UpdatePreview()
    {
        SignatureImage.Source = _bitmap;
        PreviewShift.Y = -_offsetMm * PreviewUnitsPerMm;
        OffsetLabel.Text = $"Смещение: {_offsetMm:+0.0;-0.0;0.0} мм";
        var percent = (int)Math.Round(ScaleSlider.Value);
        if (_bitmap is null)
        {
            SignatureImage.Width = SignatureImage.Height = 0;
            ResizePreview();
            SizeLabel.Text = $"Графа 15 × 5 мм · {percent}%";
            return;
        }
        var fit = SignatureRaster.Fit(0, 0, _bitmap.Width, _bitmap.Height, percent);
        SignatureImage.Width = fit.Width * PreviewUnitsPerMm;
        SignatureImage.Height = fit.Height * PreviewUnitsPerMm;
        ResizePreview();
        SizeLabel.Text = $"{percent}% · {fit.Width:0.##} × {fit.Height:0.##} мм · графа 15 × 5 мм";
    }

    private void ResizePreview()
    {
        PreviewArea.Width = Math.Max(15 * PreviewUnitsPerMm, SignatureImage.Width) + 8;
        PreviewArea.Height = Math.Max(5 * PreviewUnitsPerMm,
            SignatureImage.Height + 2 * Math.Abs(PreviewShift.Y)) + 8;
    }

    private bool SaveEntry()
    {
        if (!_canEdit) return false;
        try
        {
            if (_png is null) throw new InvalidDataException("Выберите PNG-подпись.");
            var entry = new EmployeeEntry(FullNameBox.Text.Trim(), StampNameBox.Text.Trim(), (int)Math.Round(ScaleSlider.Value), _png, _offsetMm);
            var candidate = _entries.Where(x => !ReferenceEquals(x, _editing)).Append(entry).ToList();
            _ = EmployeeCatalog.Serialize(candidate); // validates names, scale, PNG header, duplicates and total size
            _entries.Clear();
            _entries.AddRange(candidate);
            LoadEntry(entry);
            RefreshList(entry);
            return true;
        }
        catch (Exception ex) { Warn(ex.Message); return false; }
    }

    private void SaveEntry_Click(object sender, RoutedEventArgs e) => SaveEntry();

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (!_canEdit || _editing is null || MessageBox.Show(this, "Удалить выбранного сотрудника из справочника?", "Справочник", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        _entries.Remove(_editing);
        RefreshList();
        LoadEntry(null);
    }

    private void SaveCatalog_Click(object sender, RoutedEventArgs e)
    {
        if (!_canEdit || _save is null) return;
        if (_dirty && !SaveEntry()) return;
        if (MessageBox.Show(this, "Обновить общий сетевой справочник для всех пользователей? Подтвердите, что имеете разрешение владельцев на хранение и использование добавленных PNG.", "Справочник", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            _save(_entries);
            SavedEntries = _entries.ToArray();
            DialogResult = true;
        }
        catch (Exception ex) { Warn(ex.Message); }
    }

    private void Warn(string message) => MessageBox.Show(this, message, "Справочник сотрудников", MessageBoxButton.OK, MessageBoxImage.Warning);
}
