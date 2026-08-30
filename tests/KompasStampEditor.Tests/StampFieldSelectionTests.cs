using KompasStampEditor.Models;
using KompasStampEditor.Services;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class StampFieldSelectionTests
{
    [Fact]
    public void HeaderState_TracksNonePartialAndAllSelections()
    {
        var fields = new[]
        {
            new StampFieldInput(StampFieldCatalog.Get("Разработал")),
            new StampFieldInput(StampFieldCatalog.Get("Проверил")),
        };

        Assert.False(StampFieldSelection.GetHeaderState(fields));

        fields[0].Apply = true;

        Assert.Null(StampFieldSelection.GetHeaderState(fields));

        fields[1].Apply = true;

        Assert.True(StampFieldSelection.GetHeaderState(fields));
    }

    [Fact]
    public void ToggleAll_SelectsAllUnlessEveryFieldIsSelected()
    {
        var fields = new[]
        {
            new StampFieldInput(StampFieldCatalog.Get("Разработал")) { Apply = true },
            new StampFieldInput(StampFieldCatalog.Get("Проверил")),
        };

        StampFieldSelection.ToggleAll(fields);

        Assert.All(fields, field => Assert.True(field.Apply));

        StampFieldSelection.ToggleAll(fields);

        Assert.All(fields, field => Assert.False(field.Apply));
    }
}
