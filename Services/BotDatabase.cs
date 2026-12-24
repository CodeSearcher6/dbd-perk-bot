using Microsoft.Data.Sqlite;

namespace DBDPerkBot.Services;

/// <summary>
/// Єдина SQLite база бота. Шлях береться з "Paths:Database" (за замовчуванням data/bot.db
/// поруч із виконуваним файлом) і працює однаково на Windows і Linux.
/// </summary>
public class BotDatabase
{
    public string DbPath { get; }
    private readonly string _connectionString;

    public BotDatabase(IConfiguration config)
    {
        var configured = config["Paths:Database"];
        if (string.IsNullOrWhiteSpace(configured))
            configured = Path.Combine("data", "bot.db");

        DbPath = Path.IsPathRooted(configured)
            ? configured
            : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, configured));

        Directory.CreateDirectory(Path.GetDirectoryName(DbPath)!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = DbPath }.ToString();

        Migrate();
        Console.WriteLine($"[DB] Using {DbPath}");
    }

    public SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }

    private void Migrate()
    {
        using var conn = Open();

        using (var wal = conn.CreateCommand())
        {
            wal.CommandText = "PRAGMA journal_mode = WAL;";
            wal.ExecuteNonQuery();
        }

        long version;
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "PRAGMA user_version;";
            version = (long)(cmd.ExecuteScalar() ?? 0L);
        }

        if (version < 1)
        {
            using var tx = conn.BeginTransaction();
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS users (
                    user_id      INTEGER PRIMARY KEY,
                    lang         TEXT NOT NULL DEFAULT 'en',
                    mode         TEXT NOT NULL DEFAULT 'random',
                    last_rolled  TEXT NOT NULL DEFAULT '[]'
                );

                -- owned = 1: перк є у гравця, owned = 0: перка немає
                CREATE TABLE IF NOT EXISTS user_perks (
                    user_id  INTEGER NOT NULL,
                    perk     TEXT NOT NULL,
                    owned    INTEGER NOT NULL,
                    PRIMARY KEY (user_id, perk)
                );

                CREATE TABLE IF NOT EXISTS user_survivors (
                    user_id  INTEGER NOT NULL,
                    name     TEXT NOT NULL,
                    owned    INTEGER NOT NULL,
                    PRIMARY KEY (user_id, name)
                );

                PRAGMA user_version = 1;";
            cmd.ExecuteNonQuery();
            tx.Commit();
        }

        if (version < 2)
        {
            using var tx = conn.BeginTransaction();
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = @"
                -- Каталог персонажів і перків (оновлюється командою sync)
                CREATE TABLE IF NOT EXISTS catalog_characters (
                    name     TEXT PRIMARY KEY,
                    role     TEXT NOT NULL,          -- survivor | killer
                    api_id   TEXT,
                    added_at TEXT NOT NULL DEFAULT (datetime('now'))
                );

                CREATE TABLE IF NOT EXISTS catalog_perks (
                    perk      TEXT PRIMARY KEY,
                    role      TEXT NOT NULL,         -- survivor | killer
                    character TEXT NOT NULL,         -- ім'я персонажа або 'General'
                    image     TEXT NOT NULL,         -- ім'я файлу іконки, напр. iconPerks_bond.png
                    added_at  TEXT NOT NULL DEFAULT (datetime('now'))
                );

                PRAGMA user_version = 2;";
            cmd.ExecuteNonQuery();
            tx.Commit();
        }

        if (version < 3)
        {
            using var tx = conn.BeginTransaction();
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = @"
                -- Метрики: хто, яку команду і коли. Без тексту повідомлень.
                CREATE TABLE IF NOT EXISTS command_usage (
                    id        INTEGER PRIMARY KEY AUTOINCREMENT,
                    ts        TEXT NOT NULL,          -- UTC, ISO 8601
                    user_id   INTEGER NOT NULL,
                    guild_id  INTEGER,
                    command   TEXT NOT NULL,          -- напр. build, admin sync
                    detail    TEXT,                   -- вибрані опції, напр. mode=meta
                    source    TEXT NOT NULL,          -- slash | text
                    success   INTEGER NOT NULL
                );
                CREATE INDEX IF NOT EXISTS ix_usage_ts ON command_usage(ts);

                PRAGMA user_version = 3;";
            cmd.ExecuteNonQuery();
            tx.Commit();
        }

        if (version < 4)
        {
            using var tx = conn.BeginTransaction();
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = @"
                -- Дрібний стан бота (напр. остання опублікована новина)
                CREATE TABLE IF NOT EXISTS bot_state (
                    key   TEXT PRIMARY KEY,
                    value TEXT NOT NULL
                );

                PRAGMA user_version = 4;";
            cmd.ExecuteNonQuery();
            tx.Commit();
        }

        if (version < 5)
        {
            using var tx = conn.BeginTransaction();
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = @"
                -- Хто виконав білд тижня (на чесне слово, через /challenge done)
                CREATE TABLE IF NOT EXISTS challenge_done (
                    user_id INTEGER NOT NULL,
                    week    TEXT NOT NULL,           -- напр. 2026-W52
                    role    TEXT NOT NULL,           -- survivor | killer
                    done_at TEXT NOT NULL,
                    PRIMARY KEY (user_id, week, role)
                );

                PRAGMA user_version = 5;";
            cmd.ExecuteNonQuery();
            tx.Commit();
        }

        if (version < 6)
        {
            using var tx = conn.BeginTransaction();
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = @"
                -- Ролі перка в білді (chase,heal,info...), заповнює /admin sync
                ALTER TABLE catalog_perks ADD COLUMN tags TEXT NOT NULL DEFAULT '';

                PRAGMA user_version = 6;";
            cmd.ExecuteNonQuery();
            tx.Commit();
        }

        if (version < 7)
        {
            using var tx = conn.BeginTransaction();
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = @"
                -- Кеш AI-гайдів /guide, щоб не платити за кожен виклик
                CREATE TABLE IF NOT EXISTS guide_cache (
                    character  TEXT NOT NULL,
                    lang       TEXT NOT NULL,
                    role       TEXT NOT NULL,
                    text       TEXT NOT NULL,
                    created_at TEXT NOT NULL,
                    PRIMARY KEY (character, lang)
                );

                PRAGMA user_version = 7;";
            cmd.ExecuteNonQuery();
            tx.Commit();
        }

        if (version < 8)
        {
            using var tx = conn.BeginTransaction();
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = @"
                -- Збережені білди (кнопка 💾 і /mybuilds)
                CREATE TABLE IF NOT EXISTS saved_builds (
                    id       INTEGER PRIMARY KEY AUTOINCREMENT,
                    user_id  INTEGER NOT NULL,
                    role     TEXT NOT NULL,
                    perks    TEXT NOT NULL,        -- JSON-масив назв перків
                    saved_at TEXT NOT NULL
                );
                CREATE INDEX IF NOT EXISTS ix_saved_user ON saved_builds(user_id);

                PRAGMA user_version = 8;";
            cmd.ExecuteNonQuery();
            tx.Commit();
        }

        // Наступні міграції додавати тут: if (version < 9) { ... PRAGMA user_version = 9; }
    }

    public string? GetState(string key)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT value FROM bot_state WHERE key = $k;";
        cmd.Parameters.AddWithValue("$k", key);
        return cmd.ExecuteScalar() as string;
    }

    public void SetState(string key, string value)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"INSERT INTO bot_state (key, value) VALUES ($k, $v)
                            ON CONFLICT(key) DO UPDATE SET value = $v;";
        cmd.Parameters.AddWithValue("$k", key);
        cmd.Parameters.AddWithValue("$v", value);
        cmd.ExecuteNonQuery();
    }
}
