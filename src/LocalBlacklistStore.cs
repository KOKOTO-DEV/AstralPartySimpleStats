using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace AstralPartySimpleStats;

// Optional profile fields keep old ID/name-only JSON compatible.
internal sealed record LocalBlockProfile(int Level, int HeadPropId, int LabelPropId, long GuildId);
internal sealed record LocalBlockEntry(long PlayerId, string Name, LocalBlockProfile? Profile = null);

// Local-only data. Never serialize or modify the server's FriendLogic lists.
internal sealed class LocalBlacklistStore
{
    private readonly string _directory;
    private Dictionary<long, LocalBlockEntry> _entries = new();
    public long AccountId { get; private set; }
    public int Count => _entries.Count;
    public bool Contains(long id) => AccountId > 0 && _entries.ContainsKey(id);
    public LocalBlockEntry[] Entries() => _entries.Values.OrderBy(x => x.PlayerId).ToArray();
    public LocalBlacklistStore(string directory) => _directory = directory;
    private string PathFor(long account) => Path.Combine(_directory, account.ToString(CultureInfo.InvariantCulture) + ".json");

    public void Select(long account)
    {
        if (account == AccountId) return;
        AccountId = 0;
        _entries = new();
        if (account <= 0) return;
        var path = PathFor(account);
        var loaded = new Dictionary<long, LocalBlockEntry>();
        if (File.Exists(path))
        {
            var records = JsonSerializer.Deserialize<LocalBlockEntry[]>(File.ReadAllText(path))
                ?? throw new InvalidDataException("Empty local blacklist JSON.");
            foreach (var entry in records)
            {
                if (entry == null || entry.PlayerId <= 0 || entry.PlayerId == account || entry.Name == null)
                    throw new InvalidDataException("Invalid local blacklist entry.");
                loaded[entry.PlayerId] = entry;
            }
        }
        _entries = loaded;
        AccountId = account;
    }

    public bool Add(long id, string name)
    {
        if (AccountId <= 0 || id <= 0 || id == AccountId || Contains(id)) return false;
        var next = new Dictionary<long, LocalBlockEntry>(_entries) { [id] = new(id, name ?? string.Empty) };
        Save(next);
        return true;
    }

    public bool UpdateProfile(long id, string name, LocalBlockProfile profile)
    {
        if (AccountId <= 0 || !_entries.TryGetValue(id, out var old) || profile.Level <= 0) return false;
        var updated = old with { Name = string.IsNullOrWhiteSpace(name) ? old.Name : name, Profile = profile };
        if (updated == old) return false;
        var next = new Dictionary<long, LocalBlockEntry>(_entries) { [id] = updated };
        Save(next);
        return true;
    }

    public bool Remove(long id)
    {
        if (!Contains(id)) return false;
        var next = new Dictionary<long, LocalBlockEntry>(_entries);
        next.Remove(id);
        Save(next);
        return true;
    }

    // Transfer files are deliberately separate from the active account file.
    public string TransferPath => Path.Combine(_directory, "transfer", AccountId.ToString(CultureInfo.InvariantCulture) + ".json");

    public void Export(IEnumerable<LocalBlockEntry> entries)
    {
        if (AccountId <= 0) throw new InvalidOperationException("No active account.");
        var path = TransferPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // Never silently overwrite an existing import/export file.
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(stream, entries.OrderBy(x => x.PlayerId).ToArray(), new JsonSerializerOptions { WriteIndented = true });
            File.Move(temp, path, false);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public int Import()
    {
        if (AccountId <= 0) throw new InvalidOperationException("No active account.");
        var path = TransferPath;
        if (new FileInfo(path).Length > 32 * 1024 * 1024) throw new InvalidDataException("Transfer file too large.");
        var rows = JsonSerializer.Deserialize<LocalBlockEntry[]>(File.ReadAllText(path))
            ?? throw new InvalidDataException("Empty transfer file.");
        var next = new Dictionary<long, LocalBlockEntry>(_entries);
        foreach (var row in rows)
        {
            if (row == null || row.PlayerId <= 0 || row.Name == null || row.Name.Length > 1024)
                throw new InvalidDataException("Invalid transfer entry.");
            if (row.PlayerId != AccountId) next.TryAdd(row.PlayerId, row);
        }
        var added = next.Count - _entries.Count;
        if (added > 0) Save(next);
        return added;
    }

    private void Save(Dictionary<long, LocalBlockEntry> next)
    {
        Directory.CreateDirectory(_directory);
        var path = PathFor(AccountId);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(next.Values.OrderBy(x => x.PlayerId).ToArray(),
                new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, path, true);
            _entries = next; // change memory only after persistent write succeeds
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
