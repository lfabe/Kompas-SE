using KompasStampEditor.Models;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class StampFieldCatalogTests
{
    [Fact]
    public void All_ContainsLegacyFieldNamesAndCellNumbers()
    {
        var actual = StampFieldCatalog.All.ToDictionary(field => field.Name, field => field.CellNumber);

        Assert.Equal(9, actual.Count);
        Assert.Equal(110, actual["Разработал"]);
        Assert.Equal(111, actual["Проверил"]);
        Assert.Equal(112, actual["Т.контр."]);
        Assert.Equal(114, actual["Н.контр."]);
        Assert.Equal(115, actual["Утвердил"]);
        Assert.Equal(40, actual["Литера"]);
        Assert.Equal(9, actual["Организация"]);
        Assert.Equal(140, actual["Изм."]);
        Assert.Equal(160, actual["Номер ИИ"]);
    }
}
