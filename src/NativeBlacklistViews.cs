using System;
using System.Collections.Generic;
using UnityEngine;

namespace AstralPartySimpleStats;

// Presentation-only adapter for the inspected HybridCLR build. No hooks into
// interpreted code, no edits to authoritative blacklist data, RPCs, messages, matchmaking,
// or room membership. Unknown screens / list shapes leave the native UI alone.
internal static class NativeBlacklistViews
{
    private static readonly List<RowChange> Changes = new();
    private sealed record RowChange(FguiNode Node, bool Marker, float Alpha, bool Touchable, bool Compact = false);
    private static readonly List<FguiNode> FoldedLists = new();
    internal static int Count(IntPtr list)
    {
        if (list == IntPtr.Zero) throw new InvalidOperationException("List unavailable.");
        var count = FairyGui.Get<int>(list,"get_Count");
        if (count < 0 || count > 1000000) throw new InvalidOperationException("Invalid list length.");
        return count;
    }
    internal static IntPtr Item(IntPtr list, int index) => FairyGui.Call(list,"get_Item",FairyGui.Int,index);
    internal static long Id(IntPtr boxed) => boxed != IntPtr.Zero && FairyGui.ClassName(boxed) == "Int64" ? FairyGui.Unbox<long>(boxed) : 0;
    private static long FieldId(IntPtr obj, string field) => obj == IntPtr.Zero ? 0 : Id(FairyGui.ReadObject(obj, field));
    private static bool Is(IntPtr obj,string name) => obj != IntPtr.Zero && FairyGui.ClassName(obj) == name;
    private static IntPtr Field(IntPtr obj,string name) => obj == IntPtr.Zero ? IntPtr.Zero : FairyGui.ReadObject(obj,name);
    private static IntPtr Window(IntPtr manager,string field,string type)
    {
        var window = Field(manager,field);
        return Is(window,type) && FairyGui.Get<bool>(window,"get_isShowing") ? window : IntPtr.Zero;
    }
    private static IntPtr Pane(IntPtr window,string type)
    {
        if (window == IntPtr.Zero) return IntPtr.Zero;
        var pane = FairyGui.Call(window,"get_contentPane");
        return Is(pane,type) ? pane : IntPtr.Zero;
    }
    private static void Rows(IntPtr list, IntPtr source, string rowType, Action<IntPtr,IntPtr> apply)
    {
        if (list == IntPtr.Zero || source == IntPtr.Zero || !FairyGui.Get<bool>(list,"get_onStage")) return;
        var count = Count(source);
        if (count != FairyGui.Get<int>(list,"get_numItems")) return;
        var children = FairyGui.Get<int>(list,"get_numChildren");
        if (children < 0 || children > 512) return;
        for (int i=0;i<children;i++)
        {
            var row = FairyGui.Call(list,"GetChildAt",FairyGui.Int,i);
            if (!Is(row,rowType)) continue;
            var index = FairyGui.Unbox<int>(FairyGui.Call(list,"ChildIndexToItemIndex",FairyGui.Int,i));
            if (index < 0 || index >= count) continue;
            var entry = Item(source,index);
            if (entry != IntPtr.Zero) apply(row,entry);
        }
    }
    // Only non-virtual GLists can safely fold invisible items without changing
    // renderer indices. Leave unknown/virtual lists on the original alpha path.
    private static bool TryFold(IntPtr list)
    {
        if (list == IntPtr.Zero) return false;
        try
        {
            if (FairyGui.Get<bool>(list,"get_isVirtual")) return false;
            if (FairyGui.Get<bool>(list,"get_foldInvisibleItems")) return true;
            var retained = FguiNode.Retain(list);
            try { FairyGui.Set(list,"set_foldInvisibleItems",FairyGui.Bool,true); FoldedLists.Add(retained); return true; }
            catch { retained.ReleaseHandle(); return false; }
        }
        catch { return false; }
    }
    private static void Hide(IntPtr row, IntPtr list = default)
    {
        // Keep native visibility/layout and cached data untouched. Alpha and
        // hit testing are restored before each scan and when leaving the view.
        var alpha = FairyGui.Get<float>(row,"get_alpha");
        var touchable = FairyGui.Get<bool>(row,"get_touchable");
        if (alpha == 0 && !touchable) return;
        var node = FguiNode.Retain(row);
        var compact = list != IntPtr.Zero && FairyGui.Get<bool>(row,"get_visible") && TryFold(list);
        Changes.Add(new(node,false,alpha,touchable,compact));
        if (compact) FairyGui.Set(row,"set_visible",FairyGui.Bool,false);
        FairyGui.Set(row,"set_alpha",FairyGui.Float,0f);
        FairyGui.Set(row,"set_touchable",FairyGui.Bool,false);
    }
    private static void Mark(IntPtr marker)
    {
        if (marker == IntPtr.Zero || FairyGui.Get<bool>(marker,"get_visible")) return;
        var node = FguiNode.Retain(marker);
        Changes.Add(new(node,true,0,false));
        FairyGui.Set(marker,"set_visible",FairyGui.Bool,true);
    }
    public static void Restore()
    {
        NativeBlacklistList.Restore();
        NativeRoomBlacklistStatus.Restore();
        RestoreFilters();
    }
    private static void RestoreFilters()
    {
        foreach (var c in Changes)
        {
            try
            {
                var p=c.Node.Pointer;
                if(c.Node.IsDisposed) continue;
                if(c.Marker) { if(FairyGui.Get<bool>(p,"get_visible")) FairyGui.Set(p,"set_visible",FairyGui.Bool,false); }
                else
                {
                    if(c.Compact && !FairyGui.Get<bool>(p,"get_visible")) FairyGui.Set(p,"set_visible",FairyGui.Bool,true);
                    if(FairyGui.Get<float>(p,"get_alpha")==0) FairyGui.Set(p,"set_alpha",FairyGui.Float,c.Alpha);
                    if(!FairyGui.Get<bool>(p,"get_touchable")) FairyGui.Set(p,"set_touchable",FairyGui.Bool,c.Touchable);
                }
            }
            catch { /* a native row can be destroyed between updates */ }
            finally { c.Node.ReleaseHandle(); }
        }
        Changes.Clear();
        foreach (var list in FoldedLists)
        {
            try { if (!list.IsDisposed) FairyGui.Set(list.Pointer,"set_foldInvisibleItems",FairyGui.Bool,false); }
            catch { }
            finally { list.ReleaseHandle(); }
        }
        FoldedLists.Clear();
    }
    public static void Refresh(IntPtr manager,IntPtr panel,IntPtr ui,Action<string,Exception> warning)
    {
        var hadChanges = Changes.Count > 0;
        RestoreFilters();
        if(LocalBlockRuntime.AccountId<=0) { NativeBlacklistList.Restore(); NativeRoomBlacklistStatus.Restore(); return; }
        void Try(string key,Action work) { try { work(); } catch(Exception ex) { warning(key,ex); } }
        Try("native-black-tab",()=>NativeBlacklistList.Refresh(panel,ui));
        // Independent of the details overlay and the room-list marker.
        Try("room-player-mark",()=>NativeRoomBlacklistStatus.Refresh(panel,ui));
        if(LocalBlockRuntime.Count==0 && !hadChanges)return;
        Try("room-mark",()=>RoomList(panel,ui));
        if(LocalBlockRuntime.Count==0)return;
        Try("apply-filter",()=>ApplyList(panel,ui));
        Try("invite-filter",()=>Invites(manager));
        Try("chat-filter",()=>Chat(manager));
        Try("chat-alert-filter",()=>ChatAlert(manager));
        Try("invite-alert-filter",()=>InviteAlert(manager));
    }
    private static IntPtr GameManager() => FairyGui.ReadStaticObject(FairyGui.Class("GameLogic","GameLogicManager"),"_inst");
    private static IntPtr TipsPane(IntPtr manager) => Pane(Window(manager,"_cachedSystemTipsWindow","SystemTipsWindow"),"UISystemTipsWindow");
    private static bool AllBlocked(IntPtr list, Func<IntPtr,long> getId, ref int found)
    {
        var count=Count(list); if(count>10000)return false;
        for(int i=0;i<count;i++)
        {
            var id=getId(Item(list,i));
            if(id<=0 || !LocalBlockRuntime.Contains(id)) return false;
            found++;
        }
        return true;
    }
    private static void InviteAlert(IntPtr manager)
    {
        var pane=TipsPane(manager); if(pane==IntPtr.Zero)return;
        var controller=Field(pane,"inviteSignal");
        if(controller==IntPtr.Zero || FairyGui.Get<int>(controller,"get_selectedIndex")!=1)return;
        var game=GameManager(); if(game==IntPtr.Zero)return;
        var friend=FairyGui.Call(game,"get_friend"); var match=FairyGui.Call(game,"get_match");
        if(friend==IntPtr.Zero || match==IntPtr.Zero)return;
        var found=0;
        // Signal is aggregated. Never hide when an unblocked or unknown sender exists.
        if(AllBlocked(Field(friend,"InviteFriends"),Id,ref found) &&
           AllBlocked(FairyGui.Call(match,"GetMatchTeamInvite"),x=>Is(x,"MatchTeamInviteInfo")?FieldId(x,"PlayerId"):0,ref found) && found>0)
        {
            var button=Field(pane,"btn_InviteSignal"); if(button!=IntPtr.Zero)Hide(button);
        }
    }
    private static void ChatAlert(IntPtr manager)
    {
        var pane=TipsPane(manager); if(pane==IntPtr.Zero)return;
        var controller=Field(pane,"chatSignal");
        if(controller==IntPtr.Zero || FairyGui.Get<int>(controller,"get_selectedIndex")!=1)return;
        // GetSessionList rebuilds the native display cache. Do not call while
        // the chat window is using that cache as its renderer data source.
        if(Window(manager,"_cachedChatWindow","ChatWindow")!=IntPtr.Zero)return;
        var game=GameManager(); if(game==IntPtr.Zero)return;
        var communicate=FairyGui.Call(game,"get_communicate"); if(communicate==IntPtr.Zero)return;
        var guild=FairyGui.Call(game,"get_guild");
        if(guild==IntPtr.Zero || FairyGui.Get<bool>(guild,"get_HasUnreadGuildChat"))return;
        var sessions=FairyGui.Call(communicate,"GetSessionList"); var count=Count(sessions); if(count>10000)return;
        var found=false;
        for(int i=0;i<count;i++)
        {
            var session=Item(sessions,i); if(!Is(session,"SessionData"))return;
            if(!FairyGui.Get<bool>(session,"get_isHaveUnReadMsg"))continue;
            var id=FieldId(session,"targetPlayerId");
            if(id<=0 || !LocalBlockRuntime.Contains(id))return;
            found=true;
        }
        if(found) { var button=Field(pane,"btn_ChatSignal"); if(button!=IntPtr.Zero)Hide(button); }
    }
    private static void RoomList(IntPtr panel,IntPtr ui)
    {
        if(!Is(panel,"RoomListPanel") || !Is(ui,"UIRoomListPanel")) return;
        var list=Field(ui,"list_Room"); var data=Field(panel,"curPageRoomInfos");
        var friend=LocalBlockRuntime.CurrentFriend();
        if(friend==IntPtr.Zero)return;
        Rows(list,data,"UIRoomList_Item_Button",(row,entry)=>
        {
            if(!Is(entry,"RoomShortInfo"))return;
            var room=FairyGui.Get<long>(entry,"get_Id");
            // Native renderer stores room ID in GObject.data. Reject stale rows.
            if(room<=0 || Id(Field(row,"data"))!=room)return;
            var id=FairyGui.Get<long>(entry,"get_MasterId");
            var marker=Field(row,"image_isBlack");
            if(marker==IntPtr.Zero)return;
            // Native server status always takes priority, including changes
            // received while a local-only marker was previously displayed.
            if(LocalBlockRuntime.IsServerBlocked(friend,id))
                FairyGui.Set(marker,"set_visible",FairyGui.Bool,true);
            else if(LocalBlockRuntime.Contains(id)) Mark(marker);
        });
    }
    private static void ApplyList(IntPtr panel,IntPtr ui)
    {
        if(!Is(panel,"FriendPanel") || !Is(ui,"UIFriendPanel"))return;
        var tab=Field(ui,"type"); if(tab==IntPtr.Zero || FairyGui.Get<int>(tab,"get_selectedIndex")!=2)return;
        var list=Field(Field(ui,"com_ApplyFriend"),"list_Friends");
        Rows(list,Field(panel,"applyFriendList"),"UIFriend_Com_ApplyItem",(row,entry)=>
        { if(LocalBlockRuntime.Contains(Id(entry)))Hide(row,list); });
    }
    private static void Invites(IntPtr manager)
    {
        var window=Window(manager,"_cachedInviteWindow","InviteWindow");
        var pane=Pane(window,"UIInviteWindow"); if(pane==IntPtr.Zero)return;
        var list=Field(pane,"list_InviteInfo"); if(list==IntPtr.Zero)return;
        // Each native renderer captures the exact collection it uses. Do not
        // infer invite type from tab position or read a different server list.
        var renderer=Field(list,"itemRenderer"); if(renderer==IntPtr.Zero)return;
        var target=FairyGui.Call(renderer,"get_Target");
        var room=Is(target,"<>c__DisplayClass40_0"); var team=Is(target,"<>c__DisplayClass37_0");
        if((!room && !team) || Field(target,"<>4__this")!=window)return;
        Rows(list,Field(target,"_inviteData"),"UIInviteFriend_Com_InviteInfo",(row,entry)=>
        {
            var id=room?Id(entry):Is(entry,"MatchTeamInviteInfo")?FieldId(entry,"PlayerId"):0;
            if(LocalBlockRuntime.Contains(id))Hide(row,list);
        });
    }
    private static void Chat(IntPtr manager)
    {
        var window=Window(manager,"_cachedChatWindow","ChatWindow");
        var pane=Pane(window,"UIChatWindow"); if(pane==IntPtr.Zero)return;
        var com=Field(pane,"com_chat"); var list=Field(com,"list_Chat");
        var sessions=Field(com,"list_Session");
        Rows(sessions,Field(window,"chatsData"),"UIChat_Button_Session",(row,entry)=>
        {
            if(Is(entry,"SessionData") && LocalBlockRuntime.Contains(FieldId(entry,"targetPlayerId"))) Hide(row,sessions);
        });
        if(FairyGui.Get<bool>(window,"get_IsGuildChannel"))
        {
            Rows(list,Field(window,"_guildChatItems"),"UIChat_Com_Left",(row,entry)=>
            {
                var sender=Field(entry,"Item1");
                if(Is(sender,"GuildChatMsg") && LocalBlockRuntime.Contains(FairyGui.Get<long>(sender,"get_SenderId")))Hide(row,list);
            });
        }
        else
        {
            var session=Field(window,"chattingSession");
            Rows(list,Field(session,"messages"),"UIChat_Com_Left",(row,entry)=>
            { if(Is(entry,"ChatMessage") && LocalBlockRuntime.Contains(FieldId(entry,"senderId")))Hide(row,list); });
        }
    }
}
