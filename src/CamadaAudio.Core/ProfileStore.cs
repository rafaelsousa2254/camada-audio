using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace CamadaAudio.Core;

/// <summary>Snapshot of mixer, devices and effects used by a named profile.</summary>
public sealed class ProfileSettings
{
    public string? InputDeviceId { get; set; }
    public string? MonitorOutputId { get; set; }
    public string? TransmissionOutputId { get; set; }
    public string? SystemOutputId { get; set; }
    public string? A2OutputId { get; set; }
    public string? A3OutputId { get; set; }
    public string? B2OutputId { get; set; }
    public bool SystemCaptureEnabled { get; set; }
    public bool SpotifyCaptureEnabled { get; set; }
    public float SystemVolume { get; set; } = 1f;
    public float SpotifyVolume { get; set; } = 1f;
    public float InputGainDb { get; set; }
    public float MonitorVolume { get; set; } = 1f;
    public float TransmissionVolume { get; set; } = 1f;
    public float A2Volume { get; set; } = 1f;
    public float A3Volume { get; set; } = 1f;
    public float B2Volume { get; set; } = 1f;
    public bool MonitorRouted { get; set; } = true;
    public bool TransmissionRouted { get; set; }
    public bool A2Routed { get; set; }
    public bool A3Routed { get; set; }
    public bool B2Routed { get; set; }
    public bool MonitorMuted { get; set; }
    public bool TransmissionMuted { get; set; }
    public bool A2Muted { get; set; }
    public bool A3Muted { get; set; }
    public bool B2Muted { get; set; }
    public bool GateEnabled { get; set; }
    public float GateThresholdDb { get; set; } = -45f;
    public bool CompressorEnabled { get; set; }
    public float CompressorThresholdDb { get; set; } = -18f;
    public float CompressorRatio { get; set; } = 4f;
    public bool EqEnabled { get; set; }
    public float EqLowGainDb { get; set; }
    public float EqMidGainDb { get; set; }
    public float EqHighGainDb { get; set; }
    public bool PanEnabled { get; set; }
    public float Pan { get; set; }
}

/// <summary>SQLite-backed named profile store (single connection, UI-thread usage).</summary>
public sealed class ProfileStore : IDisposable
{
    private readonly SqliteConnection _connection;

    public ProfileStore(string databasePath)
    {
        var directory = Path.GetDirectoryName(databasePath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        _connection = new SqliteConnection($"Data Source={databasePath}");
        _connection.Open();
        using var command = _connection.CreateCommand();
        command.CommandText =
            "CREATE TABLE IF NOT EXISTS profiles (" +
            "name TEXT PRIMARY KEY COLLATE NOCASE, " +
            "settings TEXT NOT NULL, " +
            "updated_at TEXT NOT NULL)";
        command.ExecuteNonQuery();
    }

    public static string? NormalizeName(string? name)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed)) return null;
        return trimmed.Length > 64 ? trimmed[..64] : trimmed;
    }

    public IReadOnlyList<string> List()
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "SELECT name FROM profiles ORDER BY name COLLATE NOCASE";
        var names = new List<string>();
        using var reader = command.ExecuteReader();
        while (reader.Read()) names.Add(reader.GetString(0));
        return names;
    }

    public void Save(string name, ProfileSettings settings)
    {
        var safe = NormalizeName(name) ?? throw new ArgumentException("Informe um nome para o perfil.", nameof(name));
        using var command = _connection.CreateCommand();
        command.CommandText =
            "INSERT INTO profiles (name, settings, updated_at) VALUES ($name, $settings, $now) " +
            "ON CONFLICT(name) DO UPDATE SET settings = excluded.settings, updated_at = excluded.updated_at";
        command.Parameters.AddWithValue("$name", safe);
        command.Parameters.AddWithValue("$settings", JsonSerializer.Serialize(settings));
        command.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        command.ExecuteNonQuery();
    }

    public ProfileSettings? Load(string? name)
    {
        var safe = NormalizeName(name);
        if (safe is null) return null;
        using var command = _connection.CreateCommand();
        command.CommandText = "SELECT settings FROM profiles WHERE name = $name";
        command.Parameters.AddWithValue("$name", safe);
        var result = command.ExecuteScalar();
        return result is string json ? JsonSerializer.Deserialize<ProfileSettings>(json) : null;
    }

    public bool Delete(string? name)
    {
        var safe = NormalizeName(name);
        if (safe is null) return false;
        using var command = _connection.CreateCommand();
        command.CommandText = "DELETE FROM profiles WHERE name = $name";
        command.Parameters.AddWithValue("$name", safe);
        return command.ExecuteNonQuery() > 0;
    }

    public void Dispose() => _connection.Dispose();
}
