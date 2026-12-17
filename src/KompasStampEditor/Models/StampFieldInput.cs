using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media.Imaging;
using KompasStampEditor.Services;

namespace KompasStampEditor.Models;

public sealed class StampFieldInput : INotifyPropertyChanged
{
    private string _value = string.Empty;
    private string _dateValue;
    private bool _apply;
    private string? _signaturePath;
    private string? _directoryEmployeeName;
    private BitmapSource? _signaturePreviewImage;
    private int _signatureSizePercent = SignatureRaster.DefaultSizePercent;
    private const double PreviewUnitsPerMm = 9d;
    private double _signatureVerticalOffsetMm;

    public StampFieldInput(StampFieldDefinition definition)
    {
        Definition = definition;
        _dateValue = string.Empty;
    }

    public StampFieldDefinition Definition { get; }

    public string Value
    {
        get => _value;
        set
        {
            if (_value == value)
            {
                return;
            }

            if (_directoryEmployeeName is not null && Definition.Name != "Изм.") SignaturePath = null;
            _value = value;
            OnPropertyChanged();
        }
    }

    public string DateValue
    {
        get => _dateValue;
        set
        {
            if (_dateValue == value)
            {
                return;
            }

            _dateValue = value;
            OnPropertyChanged();
        }
    }

    public bool Apply
    {
        get => _apply;
        set
        {
            if (_apply == value)
            {
                return;
            }

            if (!value && _directoryEmployeeName is not null && Definition.Name != "Изм.") SignaturePath = null;
            _apply = value;
            OnPropertyChanged();
        }
    }

    public bool SupportsSignature => Services.SignatureRaster.SupportsRole(Definition.Name);
    public string? SignaturePath
    {
        get => _signaturePath;
        set
        {
            // Decode once, before changing the selection. A failed replacement retains the previous PNG.
            if (_signaturePath == value && value is null) return;
            var image = value is null ? null : SignatureRaster.LoadPng(value);
            _signaturePath = value;
            _directoryEmployeeName = null;
            _signaturePreviewImage = image;
            SignatureVerticalOffsetMm = 0;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SignatureLabel));
            OnPropertyChanged(nameof(SignaturePreviewImage));
            NotifyPreviewSizeChanged();
        }
    }
    public string SignatureLabel => SignaturePath is null ? "PNG…" : _directoryEmployeeName ?? System.IO.Path.GetFileName(SignaturePath);

    internal bool HasEmployeeSelection => _directoryEmployeeName is not null;

    internal void ClearEmployeeSelection()
    {
        if (_directoryEmployeeName is not null) SignaturePath = null;
    }

    internal void SelectEmployee(EmployeeEntry employee, string path)
    {
        if (!SupportsSignature) throw new InvalidOperationException("Эта графа не поддерживает подписи.");
        // Validate the new image before changing any existing field.
        _ = SignatureRaster.LoadPng(path);
        // The revision field is a numeric change number, not a person name.
        // Selecting its signer is independent of writing the number and date.
        if (Definition.Name != "Изм.")
        {
            Value = employee.StampName;
            Apply = true;
        }
        SignatureSizePercent = employee.Scale;
        SignaturePath = path;
        SignatureVerticalOffsetMm = employee.VerticalOffsetMm;
        _directoryEmployeeName = employee.FullName;
        OnPropertyChanged(nameof(SignatureLabel));
        NotifyPreviewSizeChanged();
    }

    public BitmapSource? SignaturePreviewImage => _signaturePreviewImage;

    public int SignatureSizePercent
    {
        get => _signatureSizePercent;
        set
        {
            if (value is < SignatureRaster.MinSizePercent or > SignatureRaster.MaxSizePercent) throw new ArgumentOutOfRangeException(nameof(value));
            if (_signatureSizePercent == value) return;
            _signatureSizePercent = value;
            OnPropertyChanged();
            NotifyPreviewSizeChanged();
        }
    }

    public double SignatureVerticalOffsetMm
    {
        get => _signatureVerticalOffsetMm;
        set
        {
            if (!SignatureRaster.IsValidOffset(value)) throw new ArgumentOutOfRangeException(nameof(value));
            if (_signatureVerticalOffsetMm == value) return;
            _signatureVerticalOffsetMm = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SignaturePreviewOffsetY));
            NotifyPreviewSizeChanged();
        }
    }

    public double SignaturePreviewOffsetY => -SignatureVerticalOffsetMm * PreviewUnitsPerMm;

    private (double Width, double Height) PreviewSize
    {
        get
        {
            if (_signaturePreviewImage is null) return (0, 0);
            // BitmapSource.Width/Height account for PNG DPI. Use the same fit as CDW insertion.
            var fit = SignatureRaster.Fit(0, 0, _signaturePreviewImage.Width, _signaturePreviewImage.Height, _signatureSizePercent);
            return (fit.Width, fit.Height);
        }
    }

    public double SignaturePreviewCellWidth => 15 * PreviewUnitsPerMm;
    public double SignaturePreviewCellHeight => 5 * PreviewUnitsPerMm;
    // The cell stays fixed; only the outer canvas grows to contain the shifted PNG.
    public double SignaturePreviewAreaWidth => Math.Max(SignaturePreviewCellWidth, SignaturePreviewWidth) + 8;
    public double SignaturePreviewAreaHeight => Math.Max(SignaturePreviewCellHeight,
        SignaturePreviewHeight + 2 * Math.Abs(SignaturePreviewOffsetY)) + 8;

    public double SignaturePreviewWidth => PreviewSize.Width * PreviewUnitsPerMm;
    public double SignaturePreviewHeight => PreviewSize.Height * PreviewUnitsPerMm;
    public string SignaturePreviewDescription => _signaturePreviewImage is null
        ? "Выберите PNG. Размер графы: 15 × 5 мм."
        : $"{SignatureLabel} · {PreviewSize.Width:0.##} × {PreviewSize.Height:0.##} мм\nГрафа: 15 × 5 мм · Размер: {_signatureSizePercent}% · Смещение: {SignatureVerticalOffsetMm:+0.0;-0.0;0.0} мм" +
          (PreviewSize.Width > 15 || PreviewSize.Height + 2 * Math.Abs(SignatureVerticalOffsetMm) > 5 ? "\nИзображение выходит за границы графы." : "");

    private void NotifyPreviewSizeChanged()
    {
        OnPropertyChanged(nameof(SignaturePreviewWidth));
        OnPropertyChanged(nameof(SignaturePreviewHeight));
        OnPropertyChanged(nameof(SignaturePreviewAreaWidth));
        OnPropertyChanged(nameof(SignaturePreviewAreaHeight));
        OnPropertyChanged(nameof(SignaturePreviewDescription));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new(propertyName));
}
