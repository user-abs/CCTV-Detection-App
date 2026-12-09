using System.Drawing.Imaging;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace CctvMonitor.App;

internal sealed class MotionEventStore
{
    private readonly string _rootDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CctvMonitor");
    private readonly string _databasePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CctvMonitor",
        "motion-events.db");

    public string EvidenceDirectory => Path.Combine(_rootDirectory, "motion-captures");

    public void Initialize()
    {
        Directory.CreateDirectory(_rootDirectory);
        Directory.CreateDirectory(EvidenceDirectory);
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS motion_events (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                captured_at_utc TEXT NOT NULL,
                region_name TEXT NOT NULL,
                changed_percent REAL NOT NULL,
                bounds_json TEXT NOT NULL,
                snapshot_path TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_motion_events_captured_at_utc
                ON motion_events(captured_at_utc);
            """;
        command.ExecuteNonQuery();
    }

    public string SaveEvent(
        DateTimeOffset capturedAt,
        string regionName,
        Bitmap annotatedImage,
        float changedPercent,
        Rectangle bounds)
    {
        var localCaptureTime = capturedAt.ToLocalTime();
        var captureDirectory = Path.Combine(
            EvidenceDirectory,
            localCaptureTime.ToString("yyyy-MM-dd"),
            localCaptureTime.ToString("HH"));
        Directory.CreateDirectory(captureDirectory);
        var timestamp = localCaptureTime.ToString("yyyyMMdd-HHmmss-fffffff");
        var snapshotPath = Path.Combine(
            captureDirectory,
            $"{MakeSafeFileName(regionName)}-motion-{timestamp}.png");

        using (var file = new FileStream(snapshotPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            annotatedImage.Save(file, ImageFormat.Png);
        }

        try
        {
            using var connection = OpenConnection();
            using var command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO motion_events (
                    captured_at_utc,
                    region_name,
                    changed_percent,
                    bounds_json,
                    snapshot_path)
                VALUES (
                    $captured_at_utc,
                    $region_name,
                    $changed_percent,
                    $bounds_json,
                    $snapshot_path);
                """;
            command.Parameters.AddWithValue("$captured_at_utc", capturedAt.ToUniversalTime().ToString("O"));
            command.Parameters.AddWithValue("$region_name", regionName);
            command.Parameters.AddWithValue("$changed_percent", changedPercent);
            command.Parameters.AddWithValue("$bounds_json", JsonSerializer.Serialize(bounds));
            command.Parameters.AddWithValue("$snapshot_path", snapshotPath);
            command.ExecuteNonQuery();
            return snapshotPath;
        }
        catch
        {
            File.Delete(snapshotPath);
            throw;
        }
    }

    private SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate
        }.ToString());
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static string MakeSafeFileName(string name)
    {
        var invalidCharacters = Path.GetInvalidFileNameChars();
        var safeName = new string(name.Select(character => invalidCharacters.Contains(character) ? '_' : character).ToArray());
        return string.IsNullOrWhiteSpace(safeName) ? "Camera" : safeName;
    }
}
