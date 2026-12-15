using System;
using System.Collections.Generic;

namespace AstralPartySimpleStats;

// Reuse the exact native waiting-room friend-status controller. The game's
// RefreshInfo IL sets page 2 for blacklisted, 1 for friend, 0 otherwise.
// No new UI, hooks, network calls or changes to server blacklist collections.
internal static class NativeRoomBlacklistStatus
{
    private sealed record Marker(FguiNode Row, long Account, long Player, int Before);
    private static readonly Dictionary<IntPtr, Marker> Markers = new();
    private static readonly NativeGameData Data = new();

    private static long PlayerId(IntPtr row)
    {
        if(FairyGui.ClassName(row)!="UIRoomPlayer_Com_PlayerLabel") return 0;
        var player=FairyGui.ReadObject(row,"playerInfo");
        if(FairyGui.ClassName(player)!="RoomPlayer" || FairyGui.Get<bool>(player,"get_IsBot")) return 0;
        return FairyGui.Get<long>(player,"get_Id");
    }
    private static IntPtr Controller(IntPtr row)
    {
        var status=FairyGui.ReadObject(row,"com_FriendStatus");
        if(FairyGui.ClassName(status)!="UIRoomPlayer_Com_FriendStatus")return IntPtr.Zero;
        var controller=FairyGui.ReadObject(status,"type");
        return FairyGui.ClassName(controller)=="Controller" && FairyGui.Get<int>(controller,"get_pageCount")>=3 ? controller : IntPtr.Zero;
    }
    private static int NativeStatus(IntPtr friend,long id) => BlacklistViewModel.RoomFriendStatus(
        LocalBlockRuntime.IsServerBlocked(friend,id), false, FairyGui.Unbox<bool>(Data.Invoke(friend,"IsFriend",id)));

    public static void Refresh(IntPtr panel,IntPtr ui)
    {
        if(FairyGui.ClassName(panel)!="RoomWaitPanel" || ui==IntPtr.Zero || !FairyGui.Get<bool>(ui,"get_onStage") )
        { Restore(); return; }
        var friend=LocalBlockRuntime.CurrentFriend();
        var account=LocalBlockRuntime.AccountId;
        if(friend==IntPtr.Zero || account<=0) { Restore(); return; }
        var seen=new HashSet<IntPtr>();
        var rows=PlayerDetailTargets.Find("방",ui,FairyGui.ReadObject,
            n=>FairyGui.Get<int>(n,"get_numChildren"),(n,i)=>FairyGui.Call(n,"GetChildAt",FairyGui.Int,i));
        foreach(var row in rows)
        {
            if(FairyGui.ClassName(row)!="UIRoomPlayer_Com_PlayerLabel" || !FairyGui.Get<bool>(row,"get_visible") || !FairyGui.Get<bool>(row,"get_onStage"))continue;
            var id=PlayerId(row);
            if(id<=0 || id==account)continue;
            var controller=Controller(row);
            if(controller==IntPtr.Zero)continue;
            var server=LocalBlockRuntime.IsServerBlocked(friend,id);
            var local=LocalBlockRuntime.Contains(id);
            if(server)
            {
                // Server blocks are native, but reassert the verified native
                // controller page if a stale row is displaying another state.
                if(FairyGui.Get<int>(controller,"get_selectedIndex")!=2)
                    FairyGui.Set(controller,"set_selectedIndex",FairyGui.Int,2);
                continue;
            }
            if(!local)continue;
            seen.Add(row);
            // A recycled native row must never inherit the previous player's marker.
            if(Markers.TryGetValue(row,out var old) && (old.Player!=id || old.Account!=account))
                Release(row);
            var page=FairyGui.Get<int>(controller,"get_selectedIndex");
            if(!Markers.ContainsKey(row)) Markers.Add(row,new Marker(FguiNode.Retain(row),account,id,NativeStatus(friend,id)));
            if(page!=2)FairyGui.Set(controller,"set_selectedIndex",FairyGui.Int,2);
        }
        foreach(var row in new List<IntPtr>(Markers.Keys))
            if(!seen.Contains(row)) Release(row);
    }
    private static void Release(IntPtr key)
    {
        if(!Markers.Remove(key,out var mark))return;
        try
        {
            if(mark.Row.IsDisposed)return;
            var row=mark.Row.Pointer;
            var id=PlayerId(row);
            var controller=Controller(row);
            if(controller==IntPtr.Zero || FairyGui.Get<int>(controller,"get_selectedIndex")!=2)return;
            var friend=LocalBlockRuntime.CurrentFriend();
            var account=LocalBlockRuntime.AccountId;
            if(id<=0 || id==account)return; // Native empty/self slot owns its appearance.
            if(friend!=IntPtr.Zero && account>0)
            {
                var page=NativeStatus(friend,id);
                if(page!=2)FairyGui.Set(controller,"set_selectedIndex",FairyGui.Int,page);
            }
            else if(id==mark.Player && account==mark.Account && mark.Before!=2)
                FairyGui.Set(controller,"set_selectedIndex",FairyGui.Int,mark.Before);
        }
        catch { /* the game may have disposed/rebuilt this row */ }
        finally { mark.Row.ReleaseHandle(); }
    }
    public static void Restore()
    {
        foreach(var row in new List<IntPtr>(Markers.Keys))Release(row);
    }
}
