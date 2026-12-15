using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;

namespace AstralPartySimpleStats;

internal sealed record BlacklistViewEntry(long PlayerId, string Name, bool Server, bool Local);

internal static class BlacklistViewModel
{
    public const int ServerCapacity = 30;
    // UIRoomPlayer_Com_PlayerLabel.RefreshInfo: 2 = blocked, 1 = friend, 0 = neither.
    public static int RoomFriendStatus(bool serverBlocked, bool localBlocked, bool isFriend) =>
        serverBlocked || localBlocked ? 2 : isFriend ? 1 : 0;
    // Preserve the game's server display order, then append local-only IDs.
    public static long[] NativeDisplayIds(IEnumerable<long> server, IEnumerable<long> local, long account) =>
        server.Concat(local).Where(id => id > 0 && id != account).Distinct().ToArray();
    public static string CountLabel(int total) => total.ToString(CultureInfo.InvariantCulture) + "/∞";
    public static int ScrollStart(int start, int total, int visible, int delta) =>
        (int)Math.Clamp((long)start + delta, 0, Math.Max(0, (long)total - visible));
    public static bool UseLocalForNewBlock(int serverCount, int localCount) => serverCount >= 0 && (serverCount >= ServerCapacity || localCount > 0);
    public static BlacklistViewEntry[] Filter(IEnumerable<BlacklistViewEntry> entries, string query, int sort)
    {
        query = query.Trim();
        var rows = entries.Where(x => query.Length == 0 || x.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
            || x.PlayerId.ToString(CultureInfo.InvariantCulture).Contains(query, StringComparison.Ordinal));
        return (sort switch { 1 => rows.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.PlayerId),
            2 => rows.OrderBy(x => x.PlayerId), _ => rows.OrderByDescending(x => x.Server).ThenBy(x => x.PlayerId) }).ToArray();
    }
    // Keep origins distinct. A duplicate is one displayed row, but removal of
    // a local entry must never silently remove a server entry (or vice versa).
    public static BlacklistViewEntry[] Merge(IEnumerable<LocalBlockEntry> server, IEnumerable<LocalBlockEntry> local)
    {
        var rows = new Dictionary<long, BlacklistViewEntry>();
        foreach (var x in server)
            if (x.PlayerId > 0) rows[x.PlayerId] = new(x.PlayerId, x.Name, true, false);
        foreach (var x in local)
            if (x.PlayerId > 0)
            {
                if (rows.TryGetValue(x.PlayerId, out var old)) rows[x.PlayerId] = old with { Local = true, Name = string.IsNullOrEmpty(old.Name) ? x.Name : old.Name };
                else rows[x.PlayerId] = new(x.PlayerId, x.Name, false, true);
            }
        return rows.Values.OrderByDescending(x => x.Server).ThenBy(x => x.PlayerId).ToArray();
    }
}
