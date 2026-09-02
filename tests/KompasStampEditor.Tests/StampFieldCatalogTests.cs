using KompasStampEditor.Models;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class StampFieldCatalogTests
{
    [Fact]
    public void All_ContainsFieldNamesAndCellNumbers()
    {
        var actual = StampFieldCatalog.All.ToDictionary(field => field.Name, field => field.CellNumber);

        Assert.Equal(10, actual.Count);
        Assert.Equal(110, actual["Разработал"]);
        Assert.Equal(111, actual["Проверил"]);
        Assert.Equal(112, actual["Т.контр."]);
        Assert.Equal(114, actual["Н.контр."]);
        Assert.Equal(115, actual["Утвердил"]);
        Assert.Equal(40, actual["Литера"]);
        Assert.Equal(9, actual["Организация"]);
        Assert.Equal(140, actual["Изм."]);
        Assert.Equal(150, actual["Лист"]);
        Assert.Equal(160, actual["Номер ИИ"]);
    }

    [Fact]
    public void All_ContainsStandardDateCellsForSignaturesAndChangeRow()
    {
        var actual = StampFieldCatalog.All.ToDictionary(field => field.Name, field => field.DateCellNumber);

        Assert.Equal(130, actual["Разработал"]);
        Assert.Equal(131, actual["Проверил"]);
        Assert.Equal(132, actual["Т.контр."]);
        Assert.Equal(134, actual["Н.контр."]);
        Assert.Equal(135, actual["Утвердил"]);
        Assert.Equal(180, actual["Изм."]);
        Assert.Null(actual["Литера"]);
        Assert.Null(actual["Организация"]);
        Assert.Null(actual["Лист"]);
        Assert.Null(actual["Номер ИИ"]);
    }

    [Fact]
    public void All_ProvidesReadableDisplayNamesWithoutChangingLegacyNames()
    {
        Assert.Equal("Т.контр.", StampFieldCatalog.Get("Т.контр.").DisplayName);
        Assert.Equal("Н.контр.", StampFieldCatalog.Get("Н.контр.").DisplayName);
        Assert.Equal("Изменение", StampFieldCatalog.Get("Изм.").DisplayName);
        Assert.Equal("Лист", StampFieldCatalog.Get("Лист").DisplayName);
        Assert.Equal("Номер документа", StampFieldCatalog.Get("Номер ИИ").DisplayName);
        Assert.Equal("Разработал", StampFieldCatalog.Get("Разработал").DisplayName);
    }
}
