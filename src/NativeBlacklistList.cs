using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppInterop.Runtime;

namespace AstralPartySimpleStats;

// UI-only list: FriendPanel.blackList is the renderer's input; never append
// to FriendLogic._BlacksList or ShowBlacksList. Keep the game's virtual GList,
// original renderer, click callbacks, native scroll pane and styling intact.
internal static class NativeBlacklistList
{
    private static readonly NativeGameData Data = new();
    private static FguiNode? _panel, _list, _friend, _source, _display, _count, _cache;
    private static long _account;
    private static long[] _ids = Array.Empty<long>();
    private static string _countBefore = string.Empty, _countApplied = string.Empty;
    private static readonly Dictionary<long, Placeholder> Placeholders = new();
    private sealed record Placeholder(FguiNode Data, string Name, LocalBlockProfile? Profile);
    private static int _renderedProfileRevision = -1;

    private static long[] ReadIds(IntPtr list)
    {
        var result = new long[NativeBlacklistViews.Count(list)];
        for (var i=0;i<result.Length;i++) result[i]=NativeBlacklistViews.Id(NativeBlacklistViews.Item(list,i));
        return result;
    }
    private static bool Has(IntPtr cache,long id) => FairyGui.Unbox<bool>(Data.Invoke(cache,"ContainsKey",id));
    private static IntPtr Cached(IntPtr cache,long id) => Has(cache,id) ? Data.Invoke(cache,"get_Item",id) : IntPtr.Zero;
    private static bool StillPlaceholder(IntPtr data, string name, LocalBlockProfile? profile) =>
        Data.InvokeString(data,"get_Nick") == name && FairyGui.ReadField<int>(data,"Score")==0 &&
        FairyGui.ReadField<int>(data,"LV")== (profile?.Level ?? 0) && FairyGui.ReadField<int>(data,"headPropId")== (profile?.HeadPropId ?? 0) &&
        FairyGui.ReadField<int>(data,"labelPropId")== (profile?.LabelPropId ?? 0) && FairyGui.ReadField<long>(data,"guildId")== (profile?.GuildId ?? 0) &&
        FairyGui.ReadField<long>(data,"_Time")==0 && FairyGui.ReadField<long>(data,"loginTime")==0 &&
        FairyGui.ReadObject(data,"roomInfo")==IntPtr.Zero && FairyGui.ReadField<int>(data,"opType")==0 &&
        !FairyGui.ReadField<bool>(data,"IsOnline") && !FairyGui.ReadField<bool>(data,"IsBusy");

    // Reject synthetic cache entries as lookup results. They may contain a
    // previously saved profile, not fresh server data.
    internal static bool IsSyntheticProfile(long id, IntPtr data) =>
        Placeholders.TryGetValue(id, out var item) && item.Data.Pointer == data &&
        StillPlaceholder(data, item.Name, item.Profile);

    // Fill only a missing cache slot with saved display fields. Never replace
    // an existing native profile or invent an avatar/level.
    private static bool EnsureProfile(IntPtr cache, LocalBlockEntry entry)
    {
        var id=entry.PlayerId;
        var existing=Cached(cache,id);
        if(existing!=IntPtr.Zero) return false;
        if(Placeholders.TryGetValue(id,out var old)) { old.Data.ReleaseHandle(); Placeholders.Remove(id); }
        var data=FguiNode.Retain(FairyGui.New(FairyGui.Class("GameLogic","FriendData")));
        try
        {
            var name=string.IsNullOrWhiteSpace(entry.Name)?id.ToString(System.Globalization.CultureInfo.InvariantCulture):entry.Name;
            FairyGui.WriteField(data.Pointer,"playerId",id);
            FairyGui.WriteStringField(data.Pointer,"_nick",name);
            if(entry.Profile is { } profile)
            {
                FairyGui.WriteField(data.Pointer,"LV",profile.Level);
                FairyGui.WriteField(data.Pointer,"headPropId",profile.HeadPropId);
                FairyGui.WriteField(data.Pointer,"labelPropId",profile.LabelPropId);
                FairyGui.WriteField(data.Pointer,"guildId",profile.GuildId);
            }
            if(!StillPlaceholder(data.Pointer,name,entry.Profile)) throw new InvalidOperationException("FriendData default shape changed.");
            if(!FairyGui.Unbox<bool>(FairyGui.CallValueObject(cache,"TryAdd","System.Int64,GameLogic.FriendData",id,data.Pointer)))
                throw new InvalidOperationException("Temporary profile cache insert failed.");
            Placeholders.Add(id,new(data,name,entry.Profile));
            return true;
        }
        catch { data.ReleaseHandle(); throw; }
    }
    private static void RemovePlaceholder(long id)
    {
        if(!Placeholders.TryGetValue(id,out var item))return;
        try
        {
            if(_cache!=null && Cached(_cache.Pointer,id)==item.Data.Pointer && StillPlaceholder(item.Data.Pointer,item.Name,item.Profile))
                Data.Invoke(_cache.Pointer,"Remove",id);
        }
        catch { /* native cache may have been disposed; never delete an unknown object */ }
        finally { item.Data.ReleaseHandle(); Placeholders.Remove(id); }
    }
    private static void SetCount(string value)
    {
        if(_count==null || _count.IsDisposed)return;
        var current=_count.GetText();
        if(current!=_countApplied) _countBefore=current;
        if(current!=value) _count.SetText(value);
        _countApplied=value;
    }
    public static void Refresh(IntPtr panel,IntPtr ui)
    {
        try { RefreshCore(panel,ui); }
        catch { Restore(); throw; }
    }
    private static void RefreshCore(IntPtr panel,IntPtr ui)
    {
        if(FairyGui.ClassName(panel)!="FriendPanel" || FairyGui.ClassName(ui)!="UIFriendPanel" || LocalBlockRuntime.AccountId<=0)
        { Restore(); return; }
        var tab=FairyGui.ReadObject(ui,"type");
        if(tab==IntPtr.Zero || FairyGui.Get<int>(tab,"get_selectedIndex")!=3 || !FairyGui.Get<bool>(ui,"get_onStage"))
        { Restore(); return; }
        var com=FairyGui.ReadObject(ui,"com_BlackList");
        if(FairyGui.ClassName(com)!="UIFriend_Com_BlackList" || !FairyGui.Get<bool>(com,"get_onStage")) { Restore(); return; }
        var list=FairyGui.ReadObject(com,"list_Friends"); var count=FairyGui.ReadObject(com,"txt_blackNum");
        var friend=LocalBlockRuntime.CurrentFriend(); var account=LocalBlockRuntime.AccountId;
        if(friend==IntPtr.Zero || account<=0 || list==IntPtr.Zero || count==IntPtr.Zero || !FairyGui.Get<bool>(list,"get_isVirtual"))
        { Restore(); return; }
        var source=FairyGui.ReadObject(friend,"ShowBlacksList"); var cache=FairyGui.ReadObject(friend,"playersData");
        var real=FairyGui.ReadObject(friend,"_BlacksList");
        if(source==IntPtr.Zero || cache==IntPtr.Zero || real==IntPtr.Zero) { Restore(); return; }
        if(_panel?.Pointer!=panel || _list?.Pointer!=list || _friend?.Pointer!=friend || _source?.Pointer!=source || _cache?.Pointer!=cache || _count?.Pointer!=count || _account!=account)
        {
            Restore();
            _panel=FguiNode.Retain(panel); _list=FguiNode.Retain(list); _friend=FguiNode.Retain(friend);
            _source=FguiNode.Retain(source); _cache=FguiNode.Retain(cache); _count=FguiNode.Retain(count); _account=account;
        }
        var authoritative=ReadIds(real);
        if(authoritative.Length!=Data.InvokeInt32(friend,"GetBlackCount")) throw new InvalidOperationException("Server blacklist snapshot changed.");
        var serverOrder=ReadIds(source);
        var serverSet=new HashSet<long>(authoritative);
        var ids=BlacklistViewModel.NativeDisplayIds(serverOrder.Where(serverSet.Contains).Concat(authoritative),LocalBlockRuntime.Entries.Select(x=>x.PlayerId),account);
        var current=FairyGui.ReadObject(panel,"blackList");
        // A native refresh reassigns blackList to ShowBlacksList. Accept only
        // that exact source or our own independent display list, never a third list.
        if(current==IntPtr.Zero) { SetCount(BlacklistViewModel.CountLabel(ids.Length)); return; }
        if(current!=source && current!=_display?.Pointer) throw new InvalidOperationException("Native blacklist data source changed.");
        var needsRender=_renderedProfileRevision!=LocalBlockRuntime.ProfileRevision;
        foreach(var entry in LocalBlockRuntime.Entries)
            if(!serverSet.Contains(entry.PlayerId)) needsRender |= EnsureProfile(cache,entry);
        // When local entries are exhausted, use the actual native source again.
        var useCopy=!ids.SequenceEqual(serverOrder);
        if(useCopy && (_display==null || !_ids.SequenceEqual(ids)))
        {
            var next=FguiNode.Retain(FairyGui.New(IL2CPP.il2cpp_object_get_class(source)));
            try
            {
                foreach(var id in ids) Data.Invoke(next.Pointer,"Add",id);
                if(!ReadIds(next.Pointer).SequenceEqual(ids)) throw new InvalidOperationException("Native display list population failed.");
                FairyGui.WriteObjectField(panel,"blackList",next.Pointer);
            }
            catch { next.ReleaseHandle(); throw; }
            _display?.ReleaseHandle(); _display=next; needsRender=true;
        }
        var target=useCopy?_display!.Pointer:source;
        if(FairyGui.ReadObject(panel,"blackList")!=target)
        { FairyGui.WriteObjectField(panel,"blackList",target); needsRender=true; }
        if(needsRender || !_ids.SequenceEqual(ids) || FairyGui.Get<int>(list,"get_numItems")!=ids.Length)
        {
            FairyGui.Set(list,"set_numItems",FairyGui.Int,ids.Length);
            FairyGui.Call(list,"RefreshVirtualList");
        }
        _renderedProfileRevision=LocalBlockRuntime.ProfileRevision;
        _ids=ids;
        if(!useCopy) { _display?.ReleaseHandle(); _display=null; }
        var keep=new HashSet<long>(LocalBlockRuntime.Entries.Select(x=>x.PlayerId));
        foreach(var id in Placeholders.Keys.ToArray()) if(!keep.Contains(id) && !serverSet.Contains(id)) RemovePlaceholder(id);
        SetCount(BlacklistViewModel.CountLabel(ids.Length));
    }
    public static void Restore()
    {
        try
        {
            if(_panel!=null && _display!=null && _source!=null && _friend!=null &&
                FairyGui.ReadObject(_panel.Pointer,"blackList")==_display.Pointer)
            {
                var source=FairyGui.ReadObject(_friend.Pointer,"ShowBlacksList");
                if(source!=IntPtr.Zero)
                {
                    FairyGui.WriteObjectField(_panel.Pointer,"blackList",source);
                    if(_list!=null && !_list.IsDisposed) FairyGui.Set(_list.Pointer,"set_numItems",FairyGui.Int,NativeBlacklistViews.Count(source));
                }
            }
        }
        catch { /* original panel may already be destroyed */ }
        try { if(_count!=null && !_count.IsDisposed && _count.GetText()==_countApplied) _count.SetText(_countBefore); } catch { }
        // If a local ID was promoted, the normal server list may now rely on
        // its cache entry until its next normal refresh. Retain that entry.
        // Never remove an entry that has become authoritative or been updated.
        HashSet<long>? serverIds=null;
        try { if(_friend!=null) serverIds=new HashSet<long>(ReadIds(FairyGui.ReadObject(_friend.Pointer,"_BlacksList"))); } catch { }
        foreach(var id in Placeholders.Keys.ToArray())
        {
            if(serverIds!=null && !serverIds.Contains(id)) RemovePlaceholder(id);
            else { Placeholders[id].Data.ReleaseHandle(); Placeholders.Remove(id); }
        }
        foreach(var node in new[]{_panel,_list,_friend,_source,_display,_count,_cache}) node?.ReleaseHandle();
        _panel=_list=_friend=_source=_display=_count=_cache=null;
        _ids=Array.Empty<long>(); _renderedProfileRevision=-1; _account=0; _countBefore=_countApplied=string.Empty;
        Data.Clear();
    }
}
