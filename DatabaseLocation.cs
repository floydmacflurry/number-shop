using Microsoft.Data.Sqlite;

namespace CarShop;

/// <summary>Единое расположение базы приложения с безопасным переносом старого файла.</summary>
public static class DatabaseLocation
{
    private static readonly object Sync = new();
    private static string? cachedPath;

    public static string GetPath()
    {
        lock (Sync)
        {
            if (cachedPath != null) return cachedPath;

            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NumberShop");
            Directory.CreateDirectory(directory);
            var destination = Path.Combine(directory, "carshop.db");

            // Сохраняем существующую базу из старых каталогов запуска при первом переходе на единый путь.
            var legacy = new[]
                {
                    Path.Combine(Environment.CurrentDirectory, "carshop.db"),
                    Path.Combine(AppContext.BaseDirectory, "carshop.db")
                }
                .Distinct(StringComparer.Ordinal)
                .FirstOrDefault(path => File.Exists(path)
                    && !string.Equals(Path.GetFullPath(path), Path.GetFullPath(destination), StringComparison.Ordinal));
            if (!File.Exists(destination) && legacy != null)
            {
                var backup = $"{legacy}.backup-{DateTime.Now:yyyyMMdd-HHmmss}";
                var temporary = $"{destination}.migrating";
                try
                {
                    BackupDatabase(legacy, backup);
                    BackupDatabase(legacy, temporary);
                    VerifyDatabase(temporary);
                    File.Move(temporary, destination);
                }
                catch
                {
                    if (File.Exists(temporary)) File.Delete(temporary);
                    throw;
                }
            }

            cachedPath = destination;
            return cachedPath;
        }
    }

    private static void BackupDatabase(string sourcePath, string destinationPath)
    {
        var sourceConnectionString = new SqliteConnectionStringBuilder
        {
            DataSource = sourcePath,
            Mode = SqliteOpenMode.ReadOnly,
            ForeignKeys = true
        }.ToString();
        var destinationConnectionString = new SqliteConnectionStringBuilder
        {
            DataSource = destinationPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            ForeignKeys = true
        }.ToString();

        using var source = new SqliteConnection(sourceConnectionString);
        using var destination = new SqliteConnection(destinationConnectionString);
        source.Open();
        destination.Open();
        source.BackupDatabase(destination);
    }

    private static void VerifyDatabase(string path)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadOnly,
            ForeignKeys = true
        }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA integrity_check;";
        if (!string.Equals(command.ExecuteScalar()?.ToString(), "ok", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Проверка резервной копии SQLite не пройдена.");
        command.CommandText = "PRAGMA foreign_key_check;";
        using var foreignKeyCheck = command.ExecuteReader();
        if (foreignKeyCheck.Read())
            throw new InvalidDataException("В резервной копии найдены нарушения внешних ключей.");
    }
}
