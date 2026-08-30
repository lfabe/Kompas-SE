using KompasStampEditor.Models;
using KompasStampEditor.Services;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class StampFieldValueCollectorTests
{
    [Fact]
    public void CaptureSelected_OmitsBlankOptionalDate()
    {
        var field = new StampFieldInput(StampFieldCatalog.Get("Разработал"))
        {
            Apply = true,
            Value = "Иванов",
            DateValue = string.Empty,
        };

        var values = StampFieldValueCollector.CaptureSelected([field]);

        Assert.Equal("Иванов", values["Разработал"]);
        Assert.False(values.ContainsKey(field.Definition.DateValueKey));
    }
}
