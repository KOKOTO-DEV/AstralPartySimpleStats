using System;
using System.Runtime.InteropServices;
using BepInEx.Logging;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace AstralPartySimpleStats;

// Native recovery: NetManager.ReLogin was inspected in the original managed runtime.
// It delegates to GameManager.ReLogin without the SDK logout in BackToLogin.
// Do not chain socket closes, logout, scene operations or process restarts.
internal static class NativeHeroLogoutFlow
{
    private static readonly NativeGameData Data = new();
    private static long _playerId, _roomId;
    private static int _queuedFrame;
    private static float _queuedAt, _deadline, _nextRequest;
    private static bool _queued, _observing;
    private static string _lastPanel = "";
    public static bool IsRunning => _queued || _observing;

    [DllImport("GameAssembly.dll", EntryPoint = "il2cpp_method_get_flags", CallingConvention = CallingConvention.Cdecl)]
    private static extern uint MethodFlags(IntPtr method, out uint implementationFlags);
    [DllImport("GameAssembly.dll", EntryPoint = "il2cpp_method_get_return_type", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr ReturnType(IntPtr method);

    public static void Queue(long playerId, string expectedRoom, ManualLogSource? log)
    {
        if (IsRunning || NativeRoomLeaveFlow.IsRunning || Time.unscaledTime < _nextRequest) return;
        if (!long.TryParse(expectedRoom, out var roomId) || roomId <= 0 || playerId <= 0)
            throw new InvalidOperationException("Current room/player ID unavailable.");
        ValidateRoom(playerId, roomId);
        _playerId = playerId;
        _roomId = roomId;
        _queuedFrame = Time.frameCount;
        _queuedAt = Time.unscaledTime;
        _queued = true;
        log?.LogInfo("HeroRecovery: queued native ReLogin on a later Unity frame.");
    }

    // Called on the Unity thread after input handling. Return true only for
    // the dispatch frame so the stats UI is not updated in that same frame.
    public static unsafe bool Tick(ManualLogSource log)
    {
        if (_queued && Time.frameCount != _queuedFrame)
        {
            _queued = false;
            _nextRequest = Time.unscaledTime + 5f;
            try
            {
                if (Time.unscaledTime - _queuedAt > 3f)
                    throw new InvalidOperationException("Queued recovery expired.");
                ValidateRoom(_playerId, _roomId);
                var klass = Data.FindClass("AstralParty.Runtime", "Core.Net", "NetManager");
                if (klass == IntPtr.Zero) klass = Data.FindClass("Assembly-CSharp", "Core.Net", "NetManager");
                if (klass == IntPtr.Zero) throw new TypeLoadException("Core.Net.NetManager");
                var net = Data.ReadStaticObject(klass, "_inst");
                if (net == IntPtr.Zero || IL2CPP.il2cpp_object_get_class(net) != klass)
                    throw new InvalidOperationException("NetManager singleton unavailable or type mismatch.");
                var method = FairyGui.Method(klass, "ReLogin", "");
                var flags = MethodFlags(method, out _);
                var ret = ReturnType(method);
                if ((flags & 7) != 6 || (flags & 0x10) != 0 || ret == IntPtr.Zero ||
                    IL2CPP.il2cpp_type_get_type(ret) != 1)
                    throw new InvalidOperationException("Expected public instance void ReLogin().");
                _lastPanel = "RoomHeroPanel";
                _deadline = Time.unscaledTime + 30f;
                _observing = true;
                log.LogInfo("HeroRecovery: CALL Core.Net.NetManager.ReLogin() (no additional calls).");
                IntPtr exception = IntPtr.Zero;
                IL2CPP.il2cpp_runtime_invoke(method, net, null, ref exception);
                if (exception != IntPtr.Zero) throw new InvalidOperationException("Native ReLogin raised an exception.");
                log.LogInfo("HeroRecovery: RETURN Core.Net.NetManager.ReLogin().");
            }
            catch (Exception ex)
            {
                _observing = false;
                log.LogWarning("HeroRecovery: failed: " + ex.GetType().Name + ": " + ex.Message + " (no fallback).");
            }
            return true;
        }
        if (!_observing) return false;
        try
        {
            var panel = NativeRoomNavigation.CurrentPanel();
            if (panel != _lastPanel)
            {
                log.LogInfo("HeroRecovery: PANEL " + _lastPanel + " -> " + panel);
                _lastPanel = panel;
            }
        }
        catch (Exception ex)
        {
            // UI manager may be temporarily absent during native recovery.
            if (_lastPanel != "<unavailable>")
                log.LogInfo("HeroRecovery: panel temporarily unavailable: " + ex.GetType().Name);
            _lastPanel = "<unavailable>";
        }
        if (Time.unscaledTime >= _deadline)
        {
            _observing = false;
            log.LogInfo("HeroRecovery: observation ended; last panel=" + _lastPanel + ". Verify server state and automatic login in game.");
        }
        return false;
    }

    private static void ValidateRoom(long playerId, long roomId)
    {
        if (RoomLeavePolicy.Route(NativeRoomNavigation.CurrentPanel()) != RoomLeaveRoute.Logout)
            throw new InvalidOperationException("Character selection panel changed.");
        var game = Data.ReadStaticObject(Data.FindClass("AstralParty.Runtime", "GameLogic", "GameLogicManager"), "_inst");
        if (game == IntPtr.Zero) throw new InvalidOperationException("GameLogicManager unavailable.");
        IntPtr account;
        try { account = Data.Invoke(game, "get_account"); }
        catch (MissingMethodException) { account = Data.ReadObject(game, "<account>k__BackingField"); }
        if (account == IntPtr.Zero || Data.InvokeInt64(account, "GetPlayerID") != playerId)
            throw new UnauthorizedAccessException("Recovery requires the local account.");
        var roomLogic = Data.ReadObject(game, "<room>k__BackingField");
        var controller = Data.ReadObject(roomLogic, "roomController");
        var room = Data.ReadObject(controller, "_LocalRoom");
        if (controller == IntPtr.Zero || room == IntPtr.Zero || Data.ReadInt32(controller, "roomStateType") == 0
            || Data.InvokeInt64(room, "get_Id") != roomId)
            throw new InvalidOperationException("Current room changed before recovery.");
    }

    public static void Reset()
    {
        _queued = _observing = false;
        _playerId = _roomId = 0;
        _nextRequest = 0;
        Data.Clear();
    }
}
