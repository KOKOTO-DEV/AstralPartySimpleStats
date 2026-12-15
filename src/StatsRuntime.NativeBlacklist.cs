using System;

namespace AstralPartySimpleStats;

internal static partial class StatsRuntime
{
    // The native AccountInfoWindow builds FriendOperator rows. The inspected
    // runtime uses msgId 4 for block and 6 for unblock. Keep normal server
    // operations native; adapt only the row requiring a local operation or
    // local-only removal. Never edit a server-backed collection.
    private static FguiNode? _nativeOperatorRow;
    private static string _nativeTitleBefore = string.Empty, _nativeTitleApplied = string.Empty;
    private static string _nativeTextBefore = string.Empty;
    private static bool _nativeCaptionApplied;
    private static bool _nativeOperatorTouchable;
    private static long _nativeBlacklistTarget, _nativeBlacklistAccount;
    private static int _nativeOperatorId;

    private static IntPtr NativeBlacklistTopWindow(FguiNode root) => FairyGui.Call(root.Pointer,"GetTopWindow");
    private static long NativeBlacklistProfile(FguiNode root, out string name)
    {
        name=string.Empty;
        var win=NativeBlacklistTopWindow(root);
        if (FairyGui.ClassName(win)!="AccountInfoWindow" || !FairyGui.Get<bool>(win,"get_isShowing")) return 0;
        var career=NativeData.ReadObject(win,"playerCareer");
        if (FairyGui.ClassName(career)!="PlayerCareer") return 0;
        var id=NativeBlacklistViews.Id(NativeData.ReadObject(career,"playerId"));
        if (id<=0 || id==LocalBlockRuntime.AccountId) return 0;
        name=NativeData.InvokeString(career,"GetNick",false);
        return id;
    }
    private static IntPtr FindNativeBlockOperator(FguiNode root,int msgId)
    {
        var win=NativeBlacklistTopWindow(root);
        var pane=FairyGui.Call(win,"get_contentPane");
        if(FairyGui.ClassName(pane)!="UIAccountInfoWindow")return IntPtr.Zero;
        var list=NativeData.ReadObject(pane,"list_Operate");
        var data=NativeData.ReadObject(win,"operatorData");
        if(list==IntPtr.Zero || data==IntPtr.Zero || !FairyGui.Get<bool>(list,"get_onStage"))return IntPtr.Zero;
        var count=NativeBlacklistViews.Count(data);
        if(count!=FairyGui.Get<int>(list,"get_numItems") || count>64)return IntPtr.Zero;
        var children=FairyGui.Get<int>(list,"get_numChildren");
        if(children<0 || children>64)return IntPtr.Zero;
        IntPtr match=IntPtr.Zero;
        for(int i=0;i<children;i++)
        {
            var row=FairyGui.Call(list,"GetChildAt",FairyGui.Int,i);
            if(FairyGui.ClassName(row)!="UIAccount_Button_Operator" || !FairyGui.Get<bool>(row,"get_visible"))continue;
            var index=FairyGui.Unbox<int>(FairyGui.Call(list,"ChildIndexToItemIndex",FairyGui.Int,i));
            if(index<0 || index>=count)continue;
            var entry=NativeBlacklistViews.Item(data,index);
            if(FairyGui.ClassName(entry)!="FriendOperator")continue;
            var boxed=NativeData.ReadObject(entry,"msgId");
            if(boxed==IntPtr.Zero || FairyGui.Unbox<int>(boxed)!=msgId)continue;
            if(match!=IntPtr.Zero)return IntPtr.Zero;
            match=row;
        }
        return match;
    }
    private static bool ProfileNeedsLocalAction(long id, out int msgId)
    {
        msgId=0;
        var friend=LocalBlockRuntime.CurrentFriend();
        if(friend==IntPtr.Zero || id<=0)return false;
        var server=LocalBlockRuntime.IsServerBlocked(friend,id);
        var local=LocalBlockRuntime.Contains(id);
        msgId=server?6:4;
        return (server && local) || (!server && (local || BlacklistViewModel.UseLocalForNewBlock(LocalBlockRuntime.ServerCount(),LocalBlockRuntime.Count)));
    }
    private static void RefreshNativeBlacklistShortcut(IntPtr panel,IntPtr ui)
    {
        var root=FguiNode.Root;
        if(root==null || LocalBlockRuntime.AccountId<=0 || !ExpandedBlacklistViews)
        { DisposeNativeBlacklistShortcut(); return; }
        RefreshNativeBlockOperator(root);
    }
    internal static void UpdateNativeBlacklistGuard()
    {
        try
        {
            if (!ExpandedBlacklistViews || LocalBlockRuntime.AccountId<=0)
            { DisposeNativeBlacklistShortcut(); return; }
            var root=FguiNode.Root;
            if(root!=null) RefreshNativeBlockOperator(root);
            else DisposeNativeBlacklistShortcut();
        }
        catch(Exception ex)
        {
            DisposeNativeBlacklistShortcut();
            LogRuntimeWarning("blacklist-native-operator", "Blacklist UI: "+ex.Message);
        }
    }
    // Called every frame as well as from the periodic view refresh to reduce
    // the time between opening a native profile and protecting its action.
    private static void RefreshNativeBlockOperator(FguiNode root)
    {
        if(!ExpandedBlacklistViews || LocalBlockRuntime.AccountId<=0)
        { DisposeNativeBlacklistShortcut(); return; }
        var id=NativeBlacklistProfile(root,out _);
        if(id<=0 || !ProfileNeedsLocalAction(id,out var msgId))
        { DisposeNativeBlacklistShortcut(); return; }
        var row=FindNativeBlockOperator(root,msgId);
        if(row==IntPtr.Zero)
        {
            DisposeNativeBlacklistShortcut();
            LogRuntimeWarning("blacklist-native-operator", "Blacklist UI: native profile block operator not found; use the friend blacklist tab to unblock.");
            return;
        }
        if(_nativeOperatorRow?.Pointer!=row || _nativeBlacklistTarget!=id || _nativeBlacklistAccount!=LocalBlockRuntime.AccountId || _nativeOperatorId!=msgId)
        {
            DisposeNativeBlacklistShortcut();
            _nativeOperatorRow=FguiNode.Retain(row);
            _nativeOperatorTouchable=FairyGui.Get<bool>(row,"get_touchable");
            _nativeTitleBefore=FairyGui.GetString(row,"get_title");
            _nativeTextBefore=ReadNativeOperatorText(row);
            _nativeBlacklistAccount=LocalBlockRuntime.AccountId; _nativeBlacklistTarget=id; _nativeOperatorId=msgId;
        }
        // Native GButton.title is a backing value. A selected title or a
        // controller/gear refresh may leave a different visible GTextField.
        // Disable native click first, then correct both title and actual label.
        FairyGui.Set(row,"set_touchable",FairyGui.Bool,false);
        if(LocalBlockRuntime.Contains(id)) ApplyNativeUnblockCaption(row);
        else RestoreNativeOperatorCaption(row);
    }
    private static string ReadNativeOperatorText(IntPtr row)
    {
        var text=FairyGui.Call(row,"GetTextField");
        return text==IntPtr.Zero ? FairyGui.GetString(row,"get_title") : FairyGui.GetString(text,"get_text");
    }
    private static void ApplyNativeUnblockCaption(IntPtr row)
    {
        var title=FairyGui.GetString(row,"get_title");
        var text=FairyGui.Call(row,"GetTextField");
        var visible=text==IntPtr.Zero?title:FairyGui.GetString(text,"get_text");
        if(!_nativeCaptionApplied || title!=_nativeTitleApplied) _nativeTitleBefore=title;
        if(!_nativeCaptionApplied || visible!=_nativeTitleApplied) _nativeTextBefore=visible;
        var wanted=L.T("block.native.remove");
        _nativeCaptionApplied=true; _nativeTitleApplied=wanted;
        if(title!=wanted) FairyGui.SetString(row,"set_title",wanted);
        // Read after the native setter, not its cached title. No overlay.
        if(text!=IntPtr.Zero && FairyGui.GetString(text,"get_text")!=wanted)
            FairyGui.SetString(text,"set_text",wanted);
    }
    private static void RestoreNativeOperatorCaption(IntPtr row)
    {
        if(!_nativeCaptionApplied)return;
        var text=FairyGui.Call(row,"GetTextField");
        var restoreVisible=text!=IntPtr.Zero && FairyGui.GetString(text,"get_text")==_nativeTitleApplied;
        if(FairyGui.GetString(row,"get_title")==_nativeTitleApplied)
            FairyGui.SetString(row,"set_title",_nativeTitleBefore);
        if(restoreVisible && FairyGui.GetString(text,"get_text")==_nativeTitleApplied)
            FairyGui.SetString(text,"set_text",_nativeTextBefore);
        _nativeCaptionApplied=false; _nativeTitleApplied=string.Empty;
    }

    private static bool HandleNativeBlacklistShortcut(FguiNode root)
    {
        var button=_nativeOperatorRow;
        if(button==null || button.IsDisposed || !FairyGui.Get<bool>(button.Pointer,"get_onStage") || !FairyGui.Get<bool>(button.Pointer,"get_visible") || !ContainsPointer(button,out _) || _nativeBlacklistAccount<=0)return false;
        var id=NativeBlacklistProfile(root,out var name);
        if(id<=0 || id!=_nativeBlacklistTarget || LocalBlockRuntime.AccountId!=_nativeBlacklistAccount || !ProfileNeedsLocalAction(id,out var msgId) || msgId!=_nativeOperatorId || (_nativeOperatorRow==null || FindNativeBlockOperator(root,msgId)!=_nativeOperatorRow.Pointer))return true;
        var friend=LocalBlockRuntime.CurrentFriend();
        if (friend==IntPtr.Zero) return true;
        if(LocalBlockRuntime.IsServerBlocked(friend,id)) LocalBlockRuntime.RequestServerBlock(id,name,_nativeBlacklistAccount,false);
        else if(LocalBlockRuntime.Contains(id))LocalBlockRuntime.Remove(id,_nativeBlacklistAccount);
        else LocalBlockRuntime.Add(id,name,_nativeBlacklistAccount);
        _nextRead=0; _nextDetailsAt=0;
        // Update the same open profile immediately after a local operation.
        RefreshNativeBlockOperator(root);
        return true;
    }
    private static void DisposeNativeBlacklistShortcut()
    {
        if(_nativeOperatorRow!=null)
        {
            try
            {
                if(!_nativeOperatorRow.IsDisposed)
                {
                    var row=_nativeOperatorRow.Pointer;
                    try { RestoreNativeOperatorCaption(row); }
                    finally { FairyGui.Set(row,"set_touchable",FairyGui.Bool,_nativeOperatorTouchable); }
                }
            }
            catch { }
            finally { _nativeOperatorRow.ReleaseHandle(); }
        }
        _nativeOperatorRow=null;
        _nativeTitleBefore=_nativeTitleApplied=_nativeTextBefore=string.Empty;
        _nativeCaptionApplied=false;
        _nativeBlacklistAccount=_nativeBlacklistTarget=0; _nativeOperatorId=0;
    }
}
