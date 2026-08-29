using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace KompasStampEditor.Models;

public sealed class StampFieldInput : INotifyPropertyChanged
{
    private string _value = string.Empty;
    private string _dateValue;
    private bool _apply;

    public StampFieldInput(StampFieldDefinition definition)
    {
        Definition = definition;
        _dateValue = definition.HasDate
            ? DateTime.Today.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)
            : string.Empty;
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

            _apply = value;
            OnPropertyChanged();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new(propertyName));
}
