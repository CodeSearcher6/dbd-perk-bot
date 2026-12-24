using DBDPerkBot.Services;
using Microsoft.Extensions.Configuration;

namespace DBDPerkBot.Tests;

/// <summary>Окрема тимчасова папка з базою й іконками для кожного тесту.</summary>
public sealed class TestEnv : IDisposable
{
    public string Dir { get; } = Path.Combine(Path.GetTempPath(), "dbdtests_" + Guid.NewGuid().ToString("N"));
    public IConfiguration Config { get; }
    public BotDatabase Db { get; }

    public TestEnv(Dictionary<string, string?>? extra = null)
    {
        Directory.CreateDirectory(Dir);
        var values = new Dictionary<string, string?>
        {
            ["Paths:Database"] = Path.Combine(Dir, "bot.db"),
            ["Paths:Icons"] = Path.Combine(Dir, "icons"),
            ["Paths:IconPack"] = Path.Combine(Dir, "iconpack"),
            ["Discord:Token"] = "test",
        };
        foreach (var (k, v) in extra ?? new()) values[k] = v;
        Config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        Db = new BotDatabase(Config);
    }

    public PerkStore Store() => new(Db, Config);

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(Dir, true); } catch { }
    }
}
