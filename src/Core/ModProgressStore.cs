using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace KingdomThreeIslands.Core;

public sealed class ModProgressStore
{
    private const int CurrentVersion = 1;
    private readonly string _path;
    private readonly object _gate = new();
    private Dictionary<string, int> _values = new(StringComparer.Ordinal);

    public ModProgressStore(string path)
    {
        _path = path;
        Load();
    }

    public int Get(string key, int defaultValue = 0)
    {
        lock (_gate) return _values.TryGetValue(key, out var value) ? value : defaultValue;
    }

    public bool Set(string key, int value)
    {
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Progress key must not be empty.", nameof(key));
        lock (_gate)
        {
            if (_values.TryGetValue(key, out var current) && current == value) return true;
            var hadPreviousValue = _values.TryGetValue(key, out var previousValue);
            _values[key] = value;
            if (Save()) return true;
            if (hadPreviousValue) _values[key] = previousValue;
            else _values.Remove(key);
            return false;
        }
    }

    public IReadOnlyDictionary<string, int> Snapshot()
    {
        lock (_gate) return new Dictionary<string, int>(_values, StringComparer.Ordinal);
    }

    private void Load()
    {
        var backupPath = _path + ".bak";
        if (!File.Exists(_path))
        {
            if (!File.Exists(backupPath)) return;
            try { _values = Read(backupPath); }
            catch (Exception exception)
            {
                RuntimeServices.Log?.LogError($"Progress backup is invalid ({exception.GetType().Name}); starting with empty progress.");
            }
            return;
        }
        try
        {
            _values = Read(_path);
        }
        catch (Exception exception)
        {
            RuntimeServices.Log?.LogWarning($"Progress file is invalid; trying backup ({exception.GetType().Name}).");
            if (!File.Exists(backupPath)) return;
            try
            {
                _values = Read(backupPath);
                RuntimeServices.Log?.LogWarning("Progress restored from the backup; writes are deferred until a change is made.");
            }
            catch (Exception backupException)
            {
                RuntimeServices.Log?.LogError($"Progress backup is invalid ({backupException.GetType().Name}); starting with empty progress.");
            }
        }
    }

    private bool Save()
    {
        var directory = Path.GetDirectoryName(_path);
        if (string.IsNullOrEmpty(directory)) return false;
        var temporaryPath = _path + ".tmp";
        try
        {
            Directory.CreateDirectory(directory);
            var entries = _values.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => new ProgressEntry(pair.Key, pair.Value)).ToArray();
            var record = new ProgressRecord(CurrentVersion, entries, ComputeChecksum(CurrentVersion, entries));
            File.WriteAllBytes(temporaryPath, JsonSerializer.SerializeToUtf8Bytes(record));
            if (File.Exists(_path)) File.Replace(temporaryPath, _path, _path + ".bak", true);
            else File.Move(temporaryPath, _path);
            return true;
        }
        catch (Exception exception)
        {
            RuntimeServices.Log?.LogError($"Could not save mod progress ({exception.GetType().Name}).");
            try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); }
            catch { }
            return false;
        }
    }

    private static Dictionary<string, int> Read(string path)
    {
        var record = JsonSerializer.Deserialize<ProgressRecord>(File.ReadAllBytes(path))
            ?? throw new InvalidDataException("Progress record is empty.");
        if (record.Version != CurrentVersion || record.Entries is null || string.IsNullOrEmpty(record.Checksum))
            throw new InvalidDataException("Progress record version or fields are invalid.");
        var entries = record.Entries.OrderBy(entry => entry.Key, StringComparer.Ordinal).ToArray();
        if (entries.Any(entry => string.IsNullOrWhiteSpace(entry.Key)) ||
            entries.Select(entry => entry.Key).Distinct(StringComparer.Ordinal).Count() != entries.Length ||
            !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(record.Checksum),
                Encoding.ASCII.GetBytes(ComputeChecksum(record.Version, entries))))
            throw new InvalidDataException("Progress checksum or entries are invalid.");
        return entries.ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal);
    }

    private static string ComputeChecksum(int version, ProgressEntry[] entries)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(new ChecksumPayload(version, entries));
        return Convert.ToHexString(SHA256.HashData(payload));
    }

    private sealed record ProgressEntry(string Key, int Value);
    private sealed record ProgressRecord(int Version, ProgressEntry[] Entries, string Checksum);
    private sealed record ChecksumPayload(int Version, ProgressEntry[] Entries);
}
