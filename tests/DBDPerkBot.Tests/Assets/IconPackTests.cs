using System.IO.Compression;
using DBDPerkBot.Services;
using Xunit;

namespace DBDPerkBot.Tests;

public class IconPackTests
{
    [Fact]
    public async Task ZipImportIgnoresPathTraversal()
    {
        using var env = new TestEnv();
        var zipPath = Path.Combine(env.Dir, "pack.zip");
        using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            foreach (var name in new[] { "Perks/iconPerks_kindred.png", "../evil.png", "readme.txt" })
                using (var s = zip.CreateEntry(name).Open())
                    s.Write(new byte[] { 1, 2, 3 });
        }

        var store = env.Store();
        var result = await new IconPackService(store).ImportZipAsync(zipPath, "Test");

        Assert.Equal(1, result.Info.Files);
        Assert.False(File.Exists(Path.Combine(env.Dir, "evil.png")));
        Assert.True(store.HasPackIcon("iconPerks_kindred.png"));
    }
}
