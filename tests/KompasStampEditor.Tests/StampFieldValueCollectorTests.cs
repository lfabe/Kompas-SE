using KompasStampEditor.Models;
using KompasStampEditor.Services;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class StampFieldValueCollectorTests
{
    [Fact]
    public void CaptureSelected_IncludesBlankDateToClearExistingValue()
    {
        var field = new StampFieldInput(StampFieldCatalog.Get("Разработал"))
        {
            Apply = true,
            Value = "Иванов",
            DateValue = string.Empty,
        };

        var values = StampFieldValueCollector.CaptureSelected([field]);

        Assert.Equal("Иванов", values["Разработал"]);
        Assert.Equal(string.Empty, values[field.Definition.DateValueKey]);
    }
}
