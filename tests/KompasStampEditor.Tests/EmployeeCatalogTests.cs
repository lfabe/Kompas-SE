using System.Text;
using System.Text.Json;
using KompasStampEditor.Services;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class EmployeeCatalogTests
{
    [Fact]
    public void EmbeddedResourceCanBeRead()
    {
        using var catalog = EmployeeCatalog.LoadEmbedded();
        Assert.All(catalog.Entries, x => Assert.InRange(x.Scale, 10, 300));
    }

    [Fact]
    public void DraftRoundTripPreservesEntryAndRejectedSavePreservesPreviousFile()
    {
        var entry = new EmployeeEntry("Тестовый сотрудник", "Тестовый", 300, new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 1.7);
        var directory = Directory.CreateTempSubdirectory("StampEditorCatalogTest_");
        var path = Path.Combine(directory.FullName, "Employees.json");
        try
        {
            EmployeeCatalog.SaveDraft(path, new[] { entry });
            var before = File.ReadAllBytes(path);
            using (var stream = File.OpenRead(path))
            using (var catalog = EmployeeCatalog.Read(stream))
            {
                var actual = Assert.Single(catalog.Entries);
                Assert.Equal(entry.FullName, actual.FullName);
                Assert.Equal(entry.StampName, actual.StampName);
                Assert.Equal(entry.Scale, actual.Scale);
                Assert.Equal(entry.VerticalOffsetMm, actual.VerticalOffsetMm);
                Assert.Equal(entry.Png, actual.Png);
            }
            Assert.Throws<InvalidDataException>(() => EmployeeCatalog.SaveDraft(path, new[] { entry, entry }));
            Assert.Equal(before, File.ReadAllBytes(path));
            Assert.Single(directory.GetFiles());
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public void LegacyCatalogWithoutOffsetDefaultsToZero()
    {
        var entry = new { fullName = "Тестовый сотрудник", stampName = "Тестовый", scale = 100, png = Convert.ToBase64String(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) };
        using var stream = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(new[] { entry }));
        using var catalog = EmployeeCatalog.Read(stream);
        Assert.Equal(0d, Assert.Single(catalog.Entries).VerticalOffsetMm);
    }

    [Theory]
    [InlineData(9, false)]
    [InlineData(301, false)]
    [InlineData(100, true)]
    public void RejectsInvalidScaleOrDuplicateEmployee(int scale, bool duplicate)
    {
        // Header only: decoder validation is exercised in the WPF selection test.
        var entry = new { fullName = "Тестовый сотрудник", stampName = "Тестовый", scale, png = Convert.ToBase64String(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) };
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(duplicate ? new[] { entry, entry } : new[] { entry })));
        Assert.Throws<InvalidDataException>(() => EmployeeCatalog.Read(stream));
    }
}
