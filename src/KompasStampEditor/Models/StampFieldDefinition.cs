namespace KompasStampEditor.Models;

public sealed record StampFieldDefinition(
    string Name,
    int CellNumber,
    int MaxLength,
    bool LeftAlignInSpecifications = false,
    int? DateCellNumber = null)
{
    public bool HasDate => DateCellNumber.HasValue;

    public string DateValueKey => $"{Name} (дата)";

    public string DisplayName => Name switch
    {
        "Т.контр." => "Технический контроль",
        "Н.контр." => "Нормоконтроль",
        "Изм." => "Изменение",
        "Номер ИИ" => "Номер извещения",
        _ => Name,
    };
}

public static class StampFieldCatalog
{
    public static IReadOnlyList<StampFieldDefinition> All { get; } =
    [
        new("Разработал", 110, 20, true, 130),
        new("Проверил", 111, 20, true, 131),
        new("Т.контр.", 112, 20, true, 132),
        new("Н.контр.", 114, 20, true, 134),
        new("Утвердил", 115, 20, true, 135),
        new("Литера", 40, 2),
        new("Организация", 9, 20),
        new("Изм.", 140, 2, false, 180),
        new("Номер ИИ", 160, 15, true),
    ];

    public static StampFieldDefinition Get(string name) =>
        All.First(field => string.Equals(field.Name, name, StringComparison.Ordinal));
}
