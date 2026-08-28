using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace KompasStampEditor.Models;

public sealed class StampFieldInput(StampFieldDefinition definition) : INotifyPropertyChanged
{
    private string _value = string.Empty;
    private bool _apply;

    public StampFieldDefinition Definition { get; } = definition;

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

