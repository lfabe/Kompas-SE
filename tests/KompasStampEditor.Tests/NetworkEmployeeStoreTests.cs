using System.Text;
using KompasStampEditor.Services;
using Xunit;

namespace KompasStampEditor.Tests;

public sealed class NetworkEmployeeStoreTests
{
    private static EmployeeEntry Entry(int scale = 137, double offset = 0) => new("Тестовый сотрудник", "Тестовый", scale,
        new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, offset);

    [Fact]
    public void RoundTripAndStaleWriteAreSafe()
    {
        var folder = Directory.CreateTempSubdirectory("StampEditorNetworkTest_");
        var path = Path.Combine(folder.FullName, "Employees.dat");
        try
        {
            var store = new NetworkEmployeeStore(path);
            var (initial, emptyRevision) = store.Read();
            using (initial) Assert.Empty(initial.Entries);
            Assert.Null(emptyRevision);
            Assert.True(store.CanWrite());
            Assert.Empty(folder.GetFiles());
            var revision = store.Save(new[] { Entry() }, emptyRevision);
            var before = File.ReadAllBytes(path);
            Assert.Equal(-1, before.AsSpan().IndexOf(Encoding.UTF8.GetBytes("Тестовый")));
            Assert.Equal(-1, before.AsSpan().IndexOf(Entry().Png));
            var (catalog, observed) = store.Read();
            using (catalog)
            {
                var actual = Assert.Single(catalog.Entries);
                Assert.Equal(Entry().FullName, actual.FullName);
                Assert.Equal(137, actual.Scale);
                Assert.Equal(Entry().Png, actual.Png);
            }
            Assert.Equal(revision, observed);
            Assert.Throws<InvalidOperationException>(() => store.Save(new[] { Entry(150) }, null));
            Assert.Equal(before, File.ReadAllBytes(path));
            Assert.Throws<InvalidDataException>(() => store.Save(new[] { Entry(), Entry() }, revision));
            Assert.Equal(before, File.ReadAllBytes(path));
            var newRevision = store.Save(new[] { Entry(300, -1.7) }, observed);
            Assert.NotEqual(revision, newRevision);
            var (changed, changedRevision) = store.Read();
            using (changed)
            {
                var actual = Assert.Single(changed.Entries);
                Assert.Equal(300, actual.Scale);
                Assert.Equal(-1.7, actual.VerticalOffsetMm);
            }
            Assert.Equal(newRevision, changedRevision);
            Assert.Empty(folder.GetFiles("*.tmp"));
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public void CiphertextUsesFreshNonceAndRejectsTampering()
    {
        var plain = EmployeeCatalog.Serialize(new[] { Entry() });
        var first = NetworkEmployeeStore.Encrypt(plain);
        var second = NetworkEmployeeStore.Encrypt(plain);
        Assert.False(first.SequenceEqual(second));
        Assert.Equal(plain, NetworkEmployeeStore.Decrypt(first));
        first[^1] ^= 1;
        Assert.Throws<InvalidDataException>(() => NetworkEmployeeStore.Decrypt(first));
        Assert.Throws<InvalidDataException>(() => NetworkEmployeeStore.Decrypt(new byte[5]));
    }

    [Fact]
    public void PublicCatalogHeaderCannotBeConfusedWithPrivateFormat()
    {
        var encoded = NetworkEmployeeStore.Encrypt(EmployeeCatalog.Serialize(new[] { Entry() }));
        Assert.Equal("SEDIRP01", Encoding.ASCII.GetString(encoded, 0, 8));
        Encoding.ASCII.GetBytes("SEDIR001").CopyTo(encoded, 0);
        Assert.Throws<InvalidDataException>(() => NetworkEmployeeStore.Decrypt(encoded));
    }

    [Fact]
    public void CorruptCatalogCannotBeSilentlyOverwritten()
    {
        var folder = Directory.CreateTempSubdirectory("StampEditorNetworkTest_");
        var path = Path.Combine(folder.FullName, "Employees.dat");
        try
        {
            var bad = new byte[] { 1, 2, 3 };
            File.WriteAllBytes(path, bad);
            var store = new NetworkEmployeeStore(path);
            Assert.Throws<InvalidDataException>(() => store.Read());
            Assert.Throws<InvalidDataException>(() => store.Save(new[] { Entry() }, null));
            Assert.Equal(bad, File.ReadAllBytes(path));
        }
        finally { folder.Delete(recursive: true); }
    }
}
