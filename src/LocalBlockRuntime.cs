using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;

namespace AstralPartySimpleStats;

// Uses verified game-domain signatures, without patching HybridCLR interpreter
// methods or modifying either of the server-backed blacklist collections.
internal static class LocalBlockRuntime
{
    private static readonly NativeGameData Data = new();
    private static LocalBlacklistStore? _store;
    private static IntPtr _lastManager, _lastLockList;
    private static readonly HashSet<long> AddedLocks = new();
    private static LocalBlockEntry[] _entries = Array.Empty<LocalBlockEntry>();
    private static int _cursor;
    private static readonly HashSet<long> ProfileAttempted = new();
    private static long _profilePending;
    private static float _profileDeadline, _nextProfileLookup;
    private static IntPtr _profileFriend;
    private static bool _profileScanComplete;
    public static int ProfileRevision { get; private set; }
    private static void ResetProfileSync()
    {
        ProfileAttempted.Clear(); _profileScanComplete = false; _profilePending = 0; _profileFriend = IntPtr.Zero;
        _profileDeadline = _nextProfileLookup = 0; ProfileRevision++;
    }
    // Read the normal game cache, not the synthetic display-only data.
    private static bool SaveCachedProfile(IntPtr friend, long id)
    {
        if (_store == null || !_store.Contains(id)) return false;
        var cache = Data.ReadObject(friend,"playersData");
        if (cache == IntPtr.Zero || !FairyGui.Unbox<bool>(Data.Invoke(cache,"ContainsKey",id))) return false;
        var data = Data.Invoke(cache,"get_Item",id);
        if (FairyGui.ClassName(data) != "FriendData" || FairyGui.ReadField<long>(data,"playerId") != id ||
            NativeBlacklistList.IsSyntheticProfile(id,data)) return false;
        var profile = new LocalBlockProfile(FairyGui.ReadField<int>(data,"LV"), FairyGui.ReadField<int>(data,"headPropId"),
            FairyGui.ReadField<int>(data,"labelPropId"), FairyGui.ReadField<long>(data,"guildId"));
        if (profile.Level <= 0) return false;
        if (_store.UpdateProfile(id, Data.InvokeString(data,"get_Nick"), profile))
        { _entries = _store.Entries(); ProfileRevision++; }
        return true;
    }
    // One finite batch per login, plus newly added IDs. Requests are serialized,
    // never repeated on a timer. Existing fresh native cache data needs no RPC.
    // SearchPlayer's response changes the native search results, so dispatch
    // only on HomePanel and never while the friend menu is being used.
    public static void ProfileSyncTick(bool canDispatch)
    {
        if (Count == 0) return;
        var friend = CurrentFriend();
        if (friend == IntPtr.Zero || _store == null) return;
        var now = UnityEngine.Time.unscaledTime;
        if (_profileFriend != friend)
        {
            ResetProfileSync(); _profileFriend = friend; _nextProfileLookup = now + 1f;
        }
        if (_profilePending != 0)
        {
            if (!_store.Contains(_profilePending) || SaveCachedProfile(friend,_profilePending) || now >= _profileDeadline)
            {
                _profilePending = 0; _nextProfileLookup = now + 1f;
            }
            else return;
        }
        if (!canDispatch || _profileScanComplete || now < _nextProfileLookup) return;
        foreach (var entry in _entries)
        {
            if (!ProfileAttempted.Add(entry.PlayerId)) continue;
            if (IsServerBlocked(friend,entry.PlayerId) || SaveCachedProfile(friend,entry.PlayerId)) continue;
            _profilePending = entry.PlayerId; _profileDeadline = now + 15f;
            try { FairyGui.RequestLocalBlockProfile(friend,entry.PlayerId); }
            catch { _profilePending = 0; _nextProfileLookup = now + 2f; throw; }
            return;
        }
        _profileScanComplete = true;
    }
    private static float _nextServerAction;
    private static long _migrationAccount, _migrationId;
    private static float _migrationDeadline, _nextMigration;
    private static bool _migrationPaused;
    private static long _releaseId;
    private static float _releaseDeadline;
    private static int _lastServerCount=-1;
    public static bool MigrationPaused => _migrationPaused;
    public static string TransferPath => _store?.TransferPath ?? string.Empty;
    public static int Import(long expectedAccount)
    {
        if (RefreshAccount() == IntPtr.Zero || expectedAccount != AccountId || _store == null) throw new InvalidOperationException("Account changed.");
        var count = _store.Import(); _entries = _store.Entries(); _cursor = 0; _profileScanComplete = false; return count;
    }
    public static void Export(long expectedAccount)
    {
        if (RefreshAccount() == IntPtr.Zero || expectedAccount != AccountId || _store == null) throw new InvalidOperationException("Account changed.");
        var rows = CombinedEntries();
        if (AccountId != expectedAccount) throw new InvalidOperationException("Account changed.");
        _store.Export(System.Linq.Enumerable.Select(rows, x => new LocalBlockEntry(x.PlayerId, x.Name)));
    }
    private static void ResetMigration()
    { _migrationAccount = _migrationId = _releaseId = 0; _migrationDeadline = _nextMigration = _releaseDeadline = 0; _migrationPaused = false; _lastServerCount=-1; }
    // Run on the main thread only, from the home/friend screen. One normal
    // Promotion confirmation is serialized. A timeout pauses until a new slot opens.
    public static void PromoteTick()
    {
        var friend = CurrentFriend();
        if (friend == IntPtr.Zero || _store == null) return;
        var now = UnityEngine.Time.unscaledTime;
        if (_migrationAccount != AccountId) { ResetMigration(); _migrationAccount = AccountId; }
        var serverCount=Data.InvokeInt32(friend,"GetBlackCount");
        if (_lastServerCount>=0 && serverCount<_lastServerCount)
        { _nextMigration=0; _migrationPaused=false; }
        _lastServerCount=serverCount;
        // A server release may also have a redundant local copy. Wait for the
        // authoritative list to drop the ID before removing that copy.
        if (_releaseId > 0)
        {
            if (!IsServerBlocked(friend, _releaseId))
            {
                if (_store.Remove(_releaseId)) { _entries = _store.Entries(); _cursor = 0; }
                _releaseId = 0; _nextMigration = 0;
            }
            else if (now >= _releaseDeadline) _releaseId = 0;
            else return;
        }
        if (_migrationId > 0)
        {
            if (IsServerBlocked(friend, _migrationId))
            {
                // Do not toggle the battle mute when promoting a still-blocked ID.
                _store.Remove(_migrationId); AddedLocks.Remove(_migrationId); _entries = _store.Entries(); _cursor = 0;
                _migrationId = 0; _nextMigration = now + 2f;
            }
            else if (now >= _migrationDeadline) { _migrationId = 0; _migrationPaused = true; }
            return;
        }
        if (now < _nextMigration || _entries.Length == 0) return;
        _nextMigration = now + 2f;
        var rows = CombinedEntries();
        // Existing overlaps may come from imports or a late server response.
        // Only discard the redundant local copy after a confirmed snapshot.
        foreach (var row in rows)
            if (row.Local && row.Server)
            {
                _store.Remove(row.PlayerId); AddedLocks.Remove(row.PlayerId);
                _entries = _store.Entries(); _cursor = 0;
            }
        if (_migrationPaused || Data.InvokeInt32(friend, "GetBlackCount") >= BlacklistViewModel.ServerCapacity) return;
        foreach (var row in rows)
        {
            if (!row.Local || row.Server || string.IsNullOrWhiteSpace(row.Name)) continue;
            if (RequestServerBlock(row.PlayerId, row.Name, _migrationAccount, true))
            { _migrationId = row.PlayerId; _migrationDeadline = now + 20f; }
            break;
        }
    }
    public static long AccountId => _store?.AccountId ?? 0;
    public static int Count => _store?.Count ?? 0;
    public static bool Contains(long id) => _store?.Contains(id) == true;
    public static LocalBlockEntry[] Entries => _entries;

    public static void Initialize() => _store = new LocalBlacklistStore(Path.Combine(Paths.ConfigPath, "AstralPartySimpleStats", "blacklist"));

    private static IntPtr Manager() => Data.ReadStaticObject(Data.FindClass("AstralParty.Runtime", "GameLogic", "GameLogicManager"), "_inst");
    private static long CurrentAccount(IntPtr game)
    {
        if (game == IntPtr.Zero) return 0;
        var net = Data.ReadStaticObject(Data.FindClass("AstralParty.Runtime", "Core.Net", "NetManager"), "_inst");
        if (net == IntPtr.Zero || !Data.InvokeBoolean(net, "get_IsConnected")) return 0;
        var account = Data.Invoke(game, "get_account");
        return account == IntPtr.Zero ? 0 : Data.InvokeInt64(account, "GetPlayerID");
    }
    private static IntPtr RefreshAccount()
    {
        IntPtr game; long account;
        try { game = Manager(); account = CurrentAccount(game); }
        catch
        {
            _store?.Select(0); ResetMigration(); ResetProfileSync(); _entries = Array.Empty<LocalBlockEntry>(); _cursor = 0;
            AddedLocks.Clear(); _lastManager = _lastLockList = IntPtr.Zero;
            throw;
        }
        if (_store == null) return IntPtr.Zero;
        if (account != AccountId)
        {
            ResetMigration(); ResetProfileSync();
            _entries = Array.Empty<LocalBlockEntry>(); _cursor = 0;
            AddedLocks.Clear(); _lastManager = _lastLockList = IntPtr.Zero;
            _store.Select(account);
            _migrationAccount=account;
            _entries = _store.Entries();
        }
        return account > 0 ? game : IntPtr.Zero;
    }
    public static int ServerCount()
    {
        var game = RefreshAccount();
        if (game == IntPtr.Zero) return -1;
        var friend = Data.Invoke(game, "get_friend");
        return friend == IntPtr.Zero ? -1 : Data.InvokeInt32(friend, "GetBlackCount");
    }
    internal static IntPtr CurrentFriend()
    {
        var game = RefreshAccount();
        return game == IntPtr.Zero ? IntPtr.Zero : Data.Invoke(game, "get_friend");
    }
    internal static bool IsServerBlocked(IntPtr friend, long id) => friend != IntPtr.Zero && id > 0 && FairyGui.Unbox<bool>(Data.Invoke(friend, "IsBlack", id));
    internal static BlacklistViewEntry[] CombinedEntries()
    {
        var friend = CurrentFriend();
        if (friend == IntPtr.Zero) throw new InvalidOperationException("Server blacklist unavailable.");
        var list = Data.ReadObject(friend, "_BlacksList");
        var count = NativeBlacklistViews.Count(list);
        if (count != Data.InvokeInt32(friend, "GetBlackCount") || count > 10000)
            throw new InvalidOperationException("Server blacklist snapshot unavailable.");
        var server = new List<LocalBlockEntry>(count);
        for (int i = 0; i < count; i++)
        {
            var id = NativeBlacklistViews.Id(NativeBlacklistViews.Item(list, i));
            if (id <= 0 || id == AccountId) continue;
            var name = string.Empty;
            try
            {
                var data = Data.Invoke(friend, "GetFriendData", id);
                if (data != IntPtr.Zero) name = Data.InvokeString(data, "get_Nick");
            }
            catch (Exception) { /* missing name must not discard a valid ID */ }
            server.Add(new(id, name));
        }
        return BlacklistViewModel.Merge(server, _entries);
    }
    // Normal game request only. Never alter local copies of server lists or
    // retry a pending server operation automatically. Verify account and state.
    public static bool RequestServerBlock(long id, string name, long expectedAccount, bool block)
    {
        var friend = CurrentFriend();
        if (friend == IntPtr.Zero || expectedAccount <= 0 || expectedAccount != AccountId || id <= 0 || id == AccountId
            || UnityEngine.Time.unscaledTime < _nextServerAction || IsServerBlocked(friend, id) == block) return false;
        if (!block && (_releaseId != 0 || id == _migrationId)) return false;
        if (block && Data.InvokeInt32(friend, "GetBlackCount") >= BlacklistViewModel.ServerCapacity) return false;
        _nextServerAction = UnityEngine.Time.unscaledTime + 2f;
        FairyGui.RequestFriendOperation(friend, id, name, block ? 2 : 3);
        if (!block)
        { _releaseId = id; _releaseDeadline = UnityEngine.Time.unscaledTime + 20f; _nextMigration = 0; }
        return true;
    }
    public static void OpenProfile(long id, string name, long expectedAccount)
    {
        var game = RefreshAccount();
        if (game == IntPtr.Zero || expectedAccount != AccountId || id <= 0 || id == AccountId) return;
        var friend = Data.Invoke(game, "get_friend");
        if (friend == IntPtr.Zero || (!IsServerBlocked(friend,id) && !Contains(id))) return;
        var account = Data.Invoke(game, "get_account");
        var data = Data.Invoke(friend, "GetFriendData", id);
        // A local-only entry may not have a cached native profile after login.
        // Obtain default avatar/label from the game's own FriendData getters.
        var cached = data != IntPtr.Zero;
        if (!cached) data = FairyGui.New(FairyGui.Class("GameLogic", "FriendData"));
        var handle = Il2CppInterop.Runtime.IL2CPP.il2cpp_gchandle_new(data, false);
        try
        {
            var nick = cached ? Data.InvokeString(data,"get_Nick") : name;
            var head = Data.InvokeString(data,"get_HeadURL");
            var level = cached ? FairyGui.ReadField<int>(data,"LV") : 0;
            var label = Data.Invoke(data,"get_Label");
            FairyGui.RequestBlacklistProfile(account,id,string.IsNullOrWhiteSpace(nick)?id.ToString():nick,level,head,label);
        }
        finally { Il2CppInterop.Runtime.IL2CPP.il2cpp_gchandle_free(handle); }
    }
    public static bool Add(long id, string name, long expectedAccount)
    {
        if (RefreshAccount() == IntPtr.Zero || AccountId != expectedAccount || _store == null) return false;
        if (!_store.Add(id, name)) return false;
        _entries = _store.Entries(); _cursor = 0;
        ProfileAttempted.Remove(id); _profileScanComplete = false;
        try
        {
            var friend = CurrentFriend();
            if (friend != IntPtr.Zero && SaveCachedProfile(friend,id)) ProfileAttempted.Add(id);
        }
        catch (Exception ex) { StatsRuntime.LogDiagnostic("Blacklist profile cache: " + ex.Message); }
        return true;
    }
    private static bool HasLock(IntPtr list, long id) => FairyGui.Unbox<bool>(Data.Invoke(list, "Contains", id));
    private static IntPtr LockList(IntPtr game)
    {
        var list = Data.ReadObject(game, "lockExpressionPlayerID");
        if (game != _lastManager || list != _lastLockList)
        {
            AddedLocks.Clear(); _cursor = 0;
            _lastManager = game; _lastLockList = list;
        }
        return list;
    }
    public static bool Remove(long id, long expectedAccount)
    {
        var game = RefreshAccount();
        if (game == IntPtr.Zero || AccountId != expectedAccount || _store == null || id == _migrationId || !_store.Remove(id)) return false;
        _entries = _store.Entries(); _cursor = 0;
        ProfileAttempted.Remove(id);
        // Only undo locks added by this plugin in this live session, never a
        // pre-existing manual or native server-blacklist mute.
        var list = LockList(game);
        if (AddedLocks.Remove(id) && list != IntPtr.Zero && HasLock(list, id))
        {
            var friend = Data.Invoke(game, "get_friend");
            if (friend != IntPtr.Zero && !FairyGui.Unbox<bool>(Data.Invoke(friend, "IsBlack", id)))
                Data.Invoke(game, "SetLockChatPlayer", id);
        }
        return true;
    }
    public static void Tick()
    {
        var game = RefreshAccount();
        if (game == IntPtr.Zero || _entries.Length == 0) return;
        var list = LockList(game);
        if (list == IntPtr.Zero) return;
        // The game's SetLockChatPlayer is a toggle, not an idempotent setter.
        // Read membership before each invocation. Limit work per update.
        for (int i = 0, count = Math.Min(16, _entries.Length); i < count; i++)
        {
            if (_cursor >= _entries.Length) _cursor = 0;
            var id = _entries[_cursor++].PlayerId;
            if (HasLock(list, id)) continue;
            if (FairyGui.Unbox<bool>(Data.Invoke(game, "SetLockChatPlayer", id))) AddedLocks.Add(id);
        }
    }
    public static void Shutdown()
    {
        _store = null; _entries = Array.Empty<LocalBlockEntry>();
        AddedLocks.Clear(); _lastManager = _lastLockList = IntPtr.Zero; _cursor = 0; _nextServerAction = 0; ResetMigration(); ResetProfileSync(); Data.Clear();
    }
}
