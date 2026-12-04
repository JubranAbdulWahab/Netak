using System.IO;
using Microsoft.Data.Sqlite;
using Netak.Core.Services;

namespace Netak.Desktop.Services;

public class AlertSettings
{
    public double LowRemainingThresholdGb { get; set; } = 1.0;
    public double DailyLimitGb { get; set; } = 1.0;
    public double WeeklyLimitGb { get; set; } = 5.0;
    public double MonthlyLimitGb { get; set; } = 15.0;

    public string LastLowAlertKey { get; set; } = string.Empty;
    public string LastDailyAlertKey { get; set; } = string.Empty;
    public string LastWeeklyAlertKey { get; set; } = string.Empty;
    public string LastMonthlyAlertKey { get; set; } = string.Empty;
}

public record PeriodUsageSummary(long DailyBytes, long WeeklyBytes, long MonthlyBytes)
{
    public double DailyGb => QuotaSnapshot.BytesToGb(DailyBytes);
    public double WeeklyGb => QuotaSnapshot.BytesToGb(WeeklyBytes);
    public double MonthlyGb => QuotaSnapshot.BytesToGb(MonthlyBytes);
}

public class QuotaStorageService
{
    private readonly string _connectionString;

    public QuotaStorageService()
    {
        string appData = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Netak");
        Directory.CreateDirectory(appData);
        string dbPath = Path.Combine(appData, "netak_quota.db");
        _connectionString = $"Data Source={dbPath}";
        InitializeDatabase();
    }

    private void InitializeDatabase()
    {
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS QuotaState (
                Id INTEGER PRIMARY KEY CHECK (Id = 1),
                TotalQuotaBytes INTEGER NOT NULL,
                DeviceConsumedBytes INTEGER NOT NULL,
                ExternalConsumedBytes INTEGER NOT NULL,
                UpdatedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS DailyUsage (
                UsageDate TEXT PRIMARY KEY,
                ConsumedBytes INTEGER NOT NULL
            );

            CREATE TABLE IF NOT EXISTS AlertSettings (
                Id INTEGER PRIMARY KEY CHECK (Id = 1),
                LowRemainingThresholdGb REAL NOT NULL,
                DailyLimitGb REAL NOT NULL,
                WeeklyLimitGb REAL NOT NULL,
                MonthlyLimitGb REAL NOT NULL,
                LastLowAlertKey TEXT NOT NULL DEFAULT '',
                LastDailyAlertKey TEXT NOT NULL DEFAULT '',
                LastWeeklyAlertKey TEXT NOT NULL DEFAULT '',
                LastMonthlyAlertKey TEXT NOT NULL DEFAULT ''
            );
            """;
        cmd.ExecuteNonQuery();
    }

    public QuotaTrackerEngine LoadEngine(double defaultQuotaGb = 15.0)
    {
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT TotalQuotaBytes, DeviceConsumedBytes, ExternalConsumedBytes FROM QuotaState WHERE Id = 1;";

        using var reader = cmd.ExecuteReader();
        if (reader.Read())
        {
            return new QuotaTrackerEngine(reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2));
        }

        return new QuotaTrackerEngine(QuotaSnapshot.GbToBytes(defaultQuotaGb));
    }

    public void SaveSnapshot(QuotaSnapshot snapshot)
    {
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO QuotaState (Id, TotalQuotaBytes, DeviceConsumedBytes, ExternalConsumedBytes, UpdatedAt)
            VALUES (1, $total, $device, $external, $updatedAt)
            ON CONFLICT(Id) DO UPDATE SET
                TotalQuotaBytes = excluded.TotalQuotaBytes,
                DeviceConsumedBytes = excluded.DeviceConsumedBytes,
                ExternalConsumedBytes = excluded.ExternalConsumedBytes,
                UpdatedAt = excluded.UpdatedAt;
            """;

        cmd.Parameters.AddWithValue("$total", snapshot.TotalQuotaBytes);
        cmd.Parameters.AddWithValue("$device", snapshot.DeviceConsumedBytes);
        cmd.Parameters.AddWithValue("$external", snapshot.ExternalConsumedBytes);
        cmd.Parameters.AddWithValue("$updatedAt", DateTime.UtcNow.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public void AddPeriodDeltaBytes(long deltaBytes)
    {
        if (deltaBytes <= 0) return;

        string todayKey = DateTime.Now.ToString("yyyy-MM-dd");
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO DailyUsage (UsageDate, ConsumedBytes)
            VALUES ($date, $delta)
            ON CONFLICT(UsageDate) DO UPDATE SET
                ConsumedBytes = ConsumedBytes + excluded.ConsumedBytes;
            """;
        cmd.Parameters.AddWithValue("$date", todayKey);
        cmd.Parameters.AddWithValue("$delta", deltaBytes);
        cmd.ExecuteNonQuery();
    }

    public PeriodUsageSummary GetPeriodUsageSummary()
    {
        DateTime today = DateTime.Today;
        string todayStr = today.ToString("yyyy-MM-dd");

        int diffFromSaturday = ((int)today.DayOfWeek - (int)DayOfWeek.Saturday + 7) % 7;
        string weekStartStr = today.AddDays(-diffFromSaturday).ToString("yyyy-MM-dd");
        string monthPrefix = today.ToString("yyyy-MM") + "%";

        using var conn = new SqliteConnection(_connectionString);
        conn.Open();

        long daily = ExecuteScalarLong(conn,
            "SELECT COALESCE(SUM(ConsumedBytes), 0) FROM DailyUsage WHERE UsageDate = $d;",
            ("$d", todayStr));

        long weekly = ExecuteScalarLong(conn,
            "SELECT COALESCE(SUM(ConsumedBytes), 0) FROM DailyUsage WHERE UsageDate >= $w;",
            ("$w", weekStartStr));

        long monthly = ExecuteScalarLong(conn,
            "SELECT COALESCE(SUM(ConsumedBytes), 0) FROM DailyUsage WHERE UsageDate LIKE $m;",
            ("$m", monthPrefix));

        return new PeriodUsageSummary(daily, weekly, monthly);
    }

    public AlertSettings LoadAlertSettings()
    {
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT LowRemainingThresholdGb, DailyLimitGb, WeeklyLimitGb, MonthlyLimitGb,
                   LastLowAlertKey, LastDailyAlertKey, LastWeeklyAlertKey, LastMonthlyAlertKey
            FROM AlertSettings WHERE Id = 1;
            """;

        using var reader = cmd.ExecuteReader();
        if (reader.Read())
        {
            return new AlertSettings
            {
                LowRemainingThresholdGb = reader.GetDouble(0),
                DailyLimitGb = reader.GetDouble(1),
                WeeklyLimitGb = reader.GetDouble(2),
                MonthlyLimitGb = reader.GetDouble(3),
                LastLowAlertKey = reader.GetString(4),
                LastDailyAlertKey = reader.GetString(5),
                LastWeeklyAlertKey = reader.GetString(6),
                LastMonthlyAlertKey = reader.GetString(7)
            };
        }

        var defaults = new AlertSettings();
        SaveAlertSettings(defaults);
        return defaults;
    }

    public void SaveAlertSettings(AlertSettings settings)
    {
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO AlertSettings (
                Id, LowRemainingThresholdGb, DailyLimitGb, WeeklyLimitGb, MonthlyLimitGb,
                LastLowAlertKey, LastDailyAlertKey, LastWeeklyAlertKey, LastMonthlyAlertKey
            )
            VALUES (1, $low, $daily, $weekly, $monthly, $lLow, $lDaily, $lWeekly, $lMonthly)
            ON CONFLICT(Id) DO UPDATE SET
                LowRemainingThresholdGb = excluded.LowRemainingThresholdGb,
                DailyLimitGb = excluded.DailyLimitGb,
                WeeklyLimitGb = excluded.WeeklyLimitGb,
                MonthlyLimitGb = excluded.MonthlyLimitGb,
                LastLowAlertKey = excluded.LastLowAlertKey,
                LastDailyAlertKey = excluded.LastDailyAlertKey,
                LastWeeklyAlertKey = excluded.LastWeeklyAlertKey,
                LastMonthlyAlertKey = excluded.LastMonthlyAlertKey;
            """;

        cmd.Parameters.AddWithValue("$low", settings.LowRemainingThresholdGb);
        cmd.Parameters.AddWithValue("$daily", settings.DailyLimitGb);
        cmd.Parameters.AddWithValue("$weekly", settings.WeeklyLimitGb);
        cmd.Parameters.AddWithValue("$monthly", settings.MonthlyLimitGb);
        cmd.Parameters.AddWithValue("$lLow", settings.LastLowAlertKey);
        cmd.Parameters.AddWithValue("$lDaily", settings.LastDailyAlertKey);
        cmd.Parameters.AddWithValue("$lWeekly", settings.LastWeeklyAlertKey);
        cmd.Parameters.AddWithValue("$lMonthly", settings.LastMonthlyAlertKey);
        cmd.ExecuteNonQuery();
    }

    private static long ExecuteScalarLong(SqliteConnection conn, string sql, (string Name, object Value) param)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue(param.Name, param.Value);
        object? result = cmd.ExecuteScalar();
        return result == null || result == DBNull.Value ? 0 : Convert.ToInt64(result);
    }
}