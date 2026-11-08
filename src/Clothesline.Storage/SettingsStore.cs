using Microsoft.Data.Sqlite;

namespace Clothesline.Storage;

/// <summary>Lightweight key/value JSON settings persisted in the settings table.</summary>
public sealed class SettingsStore
{
    private const string SettingsKey = "app";
    private readonly SqliteDatabase _database;

    public SettingsStore(SqliteDatabase database)
    {
        _database = database;
    }

    public string? Load(string key)
    {
        using var connection = _database.OpenConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT value FROM settings WHERE key = $key;";
        cmd.Parameters.AddWithValue("$key", key);
        return cmd.ExecuteScalar() as string;
    }

    public void Save(string key, string json)
    {
        using var connection = _database.OpenConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO settings (key, value) VALUES ($key, $value)
            ON CONFLICT(key) DO UPDATE SET value = $value;
            """;
        cmd.Parameters.AddWithValue("$key", key);
        cmd.Parameters.AddWithValue("$value", json);
        cmd.ExecuteNonQuery();
    }

    public void SaveApp(Clothesline.Core.AppSettings settings) => Save(SettingsKey, settings.ToJson());

    public Clothesline.Core.AppSettings LoadApp() => Clothesline.Core.AppSettings.FromJson(Load(SettingsKey));
}
