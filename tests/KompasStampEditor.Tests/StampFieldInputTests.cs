using System.Globalization;
using KompasStampEditor.Models;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class StampFieldInputTests
{
    [Fact]
    public void Constructor_PrefillsCurrentDateOnlyForDateCapableRows()
    {
        var developer = new StampFieldInput(StampFieldCatalog.Get("Разработал"));
        var organization = new StampFieldInput(StampFieldCatalog.Get("Организация"));

        Assert.Equal(DateTime.Today.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture), developer.DateValue);
        Assert.Equal(string.Empty, organization.DateValue);
    }
}
