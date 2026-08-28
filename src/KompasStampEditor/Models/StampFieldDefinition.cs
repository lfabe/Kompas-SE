namespace KompasStampEditor.Models;

public sealed record StampFieldDefinition(
    string Name,
    int CellNumber,
    int MaxLength,
    bool LeftAlignInSpecifications = false);

public static class StampFieldCatalog
{
    public static IReadOnlyList<StampFieldDefinition> All { get; } =
    [
        new("Разработал", 110, 20, true),
        new("Проверил", 111, 20, true),
        new("Т.контр.", 112, 20, true),
        new("Н.контр.", 114, 20, true),
        new("Утвердил", 115, 20, true),
        new("Литера", 40, 2),
        new("Организация", 9, 20),
        new("Изм.", 140, 2),
        new("Номер ИИ", 160, 15, true),
    ];

    public static StampFieldDefinition Get(string name) =>
        All.First(field => string.Equals(field.Name, name, StringComparison.Ordinal));
}
