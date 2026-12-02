using Microsoft.Data.Sqlite;
using Netak.Core.Models;

namespace Netak.Core.Data;

public class NetakDatabase
{
    private readonly string _connectionString;
    private readonly object _lock = new();

    public NetakDatabase(string dbPath)
    {
        var dir = Path.GetDirectoryName(dbPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        }.ToString();

        InitializeSchema();
        SeedDefaultNetworks();
    }

    private SqliteConnection OpenConnection()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using var pragma = conn.CreateCommand();
        pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL;";
        pragma.ExecuteNonQuery();
        return conn;
    }

    private void InitializeSchema()
    {
        lock (_lock)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS Networks (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Ssid TEXT NOT NULL UNIQUE,
                    DisplayName TEXT NOT NULL,
                    IsYemen4G INTEGER NOT NULL DEFAULT 0,
                    Yemen4GNumber TEXT,
                    MeteredEnabled INTEGER NOT NULL DEFAULT 0,
                    CreatedAt TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS HourlyUsage (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    NetworkSsid TEXT NOT NULL,
                    DateKey TEXT NOT NULL,
                    HourBucket TEXT NOT NULL,
                    BytesReceived INTEGER NOT NULL DEFAULT 0,
                    BytesSent INTEGER NOT NULL DEFAULT 0,
                    UNIQUE(NetworkSsid, HourBucket)
                );

                CREATE INDEX IF NOT EXISTS IX_HourlyUsage_Ssid_Date
                ON HourlyUsage (NetworkSsid, DateKey);

                CREATE TABLE IF NOT EXISTS DataPackages (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    NetworkSsid TEXT NOT NULL,
                    Name TEXT NOT NULL,
                    TotalBytes INTEGER NOT NULL,
                    ConsumedBytes INTEGER NOT NULL DEFAULT 0,
                    StartDate TEXT NOT NULL,
                    EndDate TEXT,
                    IsActive INTEGER NOT NULL DEFAULT 1,
                    Notes TEXT
                );

                CREATE TABLE IF NOT EXISTS BlockedApps (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    AppName TEXT NOT NULL,
                    ExecutablePath TEXT NOT NULL UNIQUE,
                    FirewallRuleName TEXT NOT NULL,
                    IsBlocked INTEGER NOT NULL DEFAULT 1,
                    CreatedAt TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS AppSettings (
                    Key TEXT PRIMARY KEY,
                    Value TEXT NOT NULL
                );
            ";
            cmd.ExecuteNonQuery();
        }
    }

    private void SeedDefaultNetworks()
    {
        EnsureNetworkExists("Jub", "Jub (مودم يمن فورجي)", isYemen4G: true);
        EnsureNetworkExists("الاسطوره", "الاسطوره (شبكة الحارة)", isYemen4G: false);
    }

    public void EnsureNetworkExists(string ssid, string? displayName = null, bool isYemen4G = false)
    {
        if (string.IsNullOrWhiteSpace(ssid)) return;
        lock (_lock)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT OR IGNORE INTO Networks (Ssid, DisplayName, IsYemen4G, CreatedAt)
                VALUES ($ssid, $name, $is4g, $createdAt);
            ";
            cmd.Parameters.AddWithValue("$ssid", ssid.Trim());
            cmd.Parameters.AddWithValue("$name", string.IsNullOrWhiteSpace(displayName) ? ssid.Trim() : displayName.Trim());
            cmd.Parameters.AddWithValue("$is4g", isYemen4G ? 1 : 0);
            cmd.Parameters.AddWithValue("$createdAt", DateTime.Now.ToString("O"));
            cmd.ExecuteNonQuery();
        }
    }

    public List<NetworkProfile> GetAllNetworks()
    {
        lock (_lock)
        {
            var list = new List<NetworkProfile>();
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT Id, Ssid, DisplayName, IsYemen4G, Yemen4GNumber, MeteredEnabled, CreatedAt FROM Networks ORDER BY IsYemen4G DESC, Id ASC;";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                list.Add(new NetworkProfile
                {
                    Id = reader.GetInt64(0),
                    Ssid = reader.GetString(1),
                    DisplayName = reader.GetString(2),
                    IsYemen4G = reader.GetInt32(3) == 1,
                    Yemen4GNumber = reader.IsDBNull(4) ? null : reader.GetString(4),
                    MeteredEnabled = reader.GetInt32(5) == 1,
                    CreatedAt = DateTime.Parse(reader.GetString(6))
                });
            }
            return list;
        }
    }

    public void SaveYemen4GNumber(string ssid, string number)
    {
        lock (_lock)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE Networks SET Yemen4GNumber = $num WHERE Ssid = $ssid;";
            cmd.Parameters.AddWithValue("$num", number);
            cmd.Parameters.AddWithValue("$ssid", ssid);
            cmd.ExecuteNonQuery();
        }
    }

    public string? GetYemen4GNumber(string ssid = "Jub")
    {
        lock (_lock)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT Yemen4GNumber FROM Networks WHERE Ssid = $ssid LIMIT 1;";
            cmd.Parameters.AddWithValue("$ssid", ssid);
            var result = cmd.ExecuteScalar();
            return result == null || result == DBNull.Value ? null : result.ToString();
        }
    }

    public void RecordUsage(string ssid, long rxBytes, long txBytes, DateTime timestamp)
    {
        if (string.IsNullOrWhiteSpace(ssid)) return;
        if (rxBytes <= 0 && txBytes <= 0) return;

        EnsureNetworkExists(ssid);

        string dateKey = timestamp.ToString("yyyy-MM-dd");
        string hourBucket = timestamp.ToString("yyyy-MM-dd HH:00");
        long totalDelta = rxBytes + txBytes;

        lock (_lock)
        {
            using var conn = OpenConnection();
            using var tx = conn.BeginTransaction();

            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = @"
                    INSERT INTO HourlyUsage (NetworkSsid, DateKey, HourBucket, BytesReceived, BytesSent)
                    VALUES ($ssid, $dateKey, $hourBucket, $rx, $tx)
                    ON CONFLICT(NetworkSsid, HourBucket) DO UPDATE SET
                        BytesReceived = BytesReceived + excluded.BytesReceived,
                        BytesSent = BytesSent + excluded.BytesSent;
                ";
                cmd.Parameters.AddWithValue("$ssid", ssid);
                cmd.Parameters.AddWithValue("$dateKey", dateKey);
                cmd.Parameters.AddWithValue("$hourBucket", hourBucket);
                cmd.Parameters.AddWithValue("$rx", rxBytes);
                cmd.Parameters.AddWithValue("$tx", txBytes);
                cmd.ExecuteNonQuery();
            }

            using (var pkgCmd = conn.CreateCommand())
            {
                pkgCmd.Transaction = tx;
                pkgCmd.CommandText = @"
                    UPDATE DataPackages
                    SET ConsumedBytes = ConsumedBytes + $delta
                    WHERE NetworkSsid = $ssid AND IsActive = 1;
                ";
                pkgCmd.Parameters.AddWithValue("$delta", totalDelta);
                pkgCmd.Parameters.AddWithValue("$ssid", ssid);
                pkgCmd.ExecuteNonQuery();
            }

            tx.Commit();
        }
    }

    public DataPackage AddNewPackage(string ssid, string name, long totalBytes, long initialConsumedBytes = 0, string? notes = null)
    {
        EnsureNetworkExists(ssid);
        var now = DateTime.Now;

        lock (_lock)
        {
            using var conn = OpenConnection();
            using var tx = conn.BeginTransaction();

            // Archive any existing active package for this network
            using (var archiveCmd = conn.CreateCommand())
            {
                archiveCmd.Transaction = tx;
                archiveCmd.CommandText = @"
                    UPDATE DataPackages
                    SET IsActive = 0, EndDate = $endDate
                    WHERE NetworkSsid = $ssid AND IsActive = 1;
                ";
                archiveCmd.Parameters.AddWithValue("$endDate", now.ToString("O"));
                archiveCmd.Parameters.AddWithValue("$ssid", ssid);
                archiveCmd.ExecuteNonQuery();
            }

            long insertedId;
            using (var insertCmd = conn.CreateCommand())
            {
                insertCmd.Transaction = tx;
                insertCmd.CommandText = @"
                    INSERT INTO DataPackages (NetworkSsid, Name, TotalBytes, ConsumedBytes, StartDate, IsActive, Notes)
                    VALUES ($ssid, $name, $total, $consumed, $start, 1, $notes);
                    SELECT last_insert_rowid();
                ";
                insertCmd.Parameters.AddWithValue("$ssid", ssid);
                insertCmd.Parameters.AddWithValue("$name", name);
                insertCmd.Parameters.AddWithValue("$total", totalBytes);
                insertCmd.Parameters.AddWithValue("$consumed", Math.Max(0, initialConsumedBytes));
                insertCmd.Parameters.AddWithValue("$start", now.ToString("O"));
                insertCmd.Parameters.AddWithValue("$notes", (object?)notes ?? DBNull.Value);
                insertedId = (long)(insertCmd.ExecuteScalar() ?? 0L);
            }

            tx.Commit();

            return new DataPackage
            {
                Id = insertedId,
                NetworkSsid = ssid,
                Name = name,
                TotalBytes = totalBytes,
                ConsumedBytes = Math.Max(0, initialConsumedBytes),
                StartDate = now,
                IsActive = true,
                Notes = notes
            };
        }
    }

    public void SyncActivePackageRemaining(string ssid, long officialRemainingBytes)
    {
        lock (_lock)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                UPDATE DataPackages
                SET ConsumedBytes = MAX(0, TotalBytes - $rem)
                WHERE NetworkSsid = $ssid AND IsActive = 1;
            ";
            cmd.Parameters.AddWithValue("$rem", Math.Max(0, officialRemainingBytes));
            cmd.Parameters.AddWithValue("$ssid", ssid);
            cmd.ExecuteNonQuery();
        }
    }

    public DataPackage? GetActivePackage(string ssid)
    {
        lock (_lock)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT Id, NetworkSsid, Name, TotalBytes, ConsumedBytes, StartDate, EndDate, IsActive, Notes
                FROM DataPackages
                WHERE NetworkSsid = $ssid AND IsActive = 1
                ORDER BY Id DESC LIMIT 1;
            ";
            cmd.Parameters.AddWithValue("$ssid", ssid);
            using var r = cmd.ExecuteReader();
            if (!r.Read()) return null;
            return MapPackage(r);
        }
    }

    public List<DataPackage> GetPackageHistory(string? ssid = null)
    {
        lock (_lock)
        {
            var list = new List<DataPackage>();
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            if (string.IsNullOrWhiteSpace(ssid))
            {
                cmd.CommandText = "SELECT Id, NetworkSsid, Name, TotalBytes, ConsumedBytes, StartDate, EndDate, IsActive, Notes FROM DataPackages ORDER BY Id DESC;";
            }
            else
            {
                cmd.CommandText = "SELECT Id, NetworkSsid, Name, TotalBytes, ConsumedBytes, StartDate, EndDate, IsActive, Notes FROM DataPackages WHERE NetworkSsid = $ssid ORDER BY Id DESC;";
                cmd.Parameters.AddWithValue("$ssid", ssid);
            }
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add(MapPackage(r));
            return list;
        }
    }

    private static DataPackage MapPackage(SqliteDataReader r) => new()
    {
        Id = r.GetInt64(0),
        NetworkSsid = r.GetString(1),
        Name = r.GetString(2),
        TotalBytes = r.GetInt64(3),
        ConsumedBytes = r.GetInt64(4),
        StartDate = DateTime.Parse(r.GetString(5)),
        EndDate = r.IsDBNull(6) ? null : DateTime.Parse(r.GetString(6)),
        IsActive = r.GetInt32(7) == 1,
        Notes = r.IsDBNull(8) ? null : r.GetString(8)
    };

    public UsageSummary GetUsageSummary(string ssid, DateTime? referenceDate = null)
    {
        var today = (referenceDate ?? DateTime.Now).Date;
        string todayKey = today.ToString("yyyy-MM-dd");
        string weekStartKey = today.AddDays(-6).ToString("yyyy-MM-dd");
        string monthStartKey = new DateTime(today.Year, today.Month, 1).ToString("yyyy-MM-dd");

        var summary = new UsageSummary { NetworkSsid = ssid };

        lock (_lock)
        {
            using var conn = OpenConnection();

            summary.TodayBytes = QuerySum(conn, ssid, todayKey, todayKey);
            summary.WeekBytes = QuerySum(conn, ssid, weekStartKey, todayKey);
            summary.MonthBytes = QuerySum(conn, ssid, monthStartKey, todayKey);
            summary.AllTimeBytes = QuerySum(conn, ssid, null, null);

            // Build 7-day chart points
            var dailyMap = new Dictionary<string, DailyUsagePoint>();
            for (int i = 6; i >= 0; i--)
            {
                var d = today.AddDays(-i);
                dailyMap[d.ToString("yyyy-MM-dd")] = new DailyUsagePoint { Date = d };
            }

            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT DateKey, SUM(BytesReceived), SUM(BytesSent)
                FROM HourlyUsage
                WHERE NetworkSsid = $ssid AND DateKey >= $start AND DateKey <= $end
                GROUP BY DateKey;
            ";
            cmd.Parameters.AddWithValue("$ssid", ssid);
            cmd.Parameters.AddWithValue("$start", weekStartKey);
            cmd.Parameters.AddWithValue("$end", todayKey);

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                string key = reader.GetString(0);
                if (dailyMap.TryGetValue(key, out var point))
                {
                    point.BytesReceived = reader.IsDBNull(1) ? 0 : reader.GetInt64(1);
                    point.BytesSent = reader.IsDBNull(2) ? 0 : reader.GetInt64(2);
                }
            }

            summary.Last7Days = dailyMap.Values.OrderBy(p => p.Date).ToList();
        }

        return summary;
    }

    private static long QuerySum(SqliteConnection conn, string ssid, string? startKey, string? endKey)
    {
        using var cmd = conn.CreateCommand();
        if (startKey != null && endKey != null)
        {
            cmd.CommandText = @"
                SELECT COALESCE(SUM(BytesReceived + BytesSent), 0)
                FROM HourlyUsage
                WHERE NetworkSsid = $ssid AND DateKey >= $start AND DateKey <= $end;
            ";
            cmd.Parameters.AddWithValue("$start", startKey);
            cmd.Parameters.AddWithValue("$end", endKey);
        }
        else
        {
            cmd.CommandText = @"
                SELECT COALESCE(SUM(BytesReceived + BytesSent), 0)
                FROM HourlyUsage
                WHERE NetworkSsid = $ssid;
            ";
        }
        cmd.Parameters.AddWithValue("$ssid", ssid);
        var val = cmd.ExecuteScalar();
        return val == null || val == DBNull.Value ? 0L : Convert.ToInt64(val);
    }

    public void SaveBlockedApp(string appName, string exePath, string ruleName)
    {
        lock (_lock)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO BlockedApps (AppName, ExecutablePath, FirewallRuleName, IsBlocked, CreatedAt)
                VALUES ($name, $path, $rule, 1, $created)
                ON CONFLICT(ExecutablePath) DO UPDATE SET
                    IsBlocked = 1,
                    FirewallRuleName = excluded.FirewallRuleName;
            ";
            cmd.Parameters.AddWithValue("$name", appName);
            cmd.Parameters.AddWithValue("$path", exePath);
            cmd.Parameters.AddWithValue("$rule", ruleName);
            cmd.Parameters.AddWithValue("$created", DateTime.Now.ToString("O"));
            cmd.ExecuteNonQuery();
        }
    }

    public void RemoveBlockedApp(string exePath)
    {
        lock (_lock)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM BlockedApps WHERE ExecutablePath = $path;";
            cmd.Parameters.AddWithValue("$path", exePath);
            cmd.ExecuteNonQuery();
        }
    }

    public List<BlockedAppItem> GetBlockedApps()
    {
        lock (_lock)
        {
            var list = new List<BlockedAppItem>();
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT Id, AppName, ExecutablePath, FirewallRuleName, IsBlocked, CreatedAt FROM BlockedApps ORDER BY Id DESC;";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new BlockedAppItem
                {
                    Id = r.GetInt64(0),
                    AppName = r.GetString(1),
                    ExecutablePath = r.GetString(2),
                    FirewallRuleName = r.GetString(3),
                    IsBlocked = r.GetInt32(4) == 1,
                    CreatedAt = DateTime.Parse(r.GetString(5))
                });
            }
            return list;
        }
    }

    public void SetSetting(string key, string value)
    {
        lock (_lock)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO AppSettings (Key, Value) VALUES ($k, $v)
                ON CONFLICT(Key) DO UPDATE SET Value = excluded.Value;
            ";
            cmd.Parameters.AddWithValue("$k", key);
            cmd.Parameters.AddWithValue("$v", value);
            cmd.ExecuteNonQuery();
        }
    }

    public string? GetSetting(string key)
    {
        lock (_lock)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT Value FROM AppSettings WHERE Key = $k LIMIT 1;";
            cmd.Parameters.AddWithValue("$k", key);
            var res = cmd.ExecuteScalar();
            return res == null || res == DBNull.Value ? null : res.ToString();
        }
    }
}
