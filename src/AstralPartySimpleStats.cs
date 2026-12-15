using System;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

[assembly: AssemblyVersion(AstralPartySimpleStats.Plugin.Version)]
[assembly: AssemblyFileVersion(AstralPartySimpleStats.Plugin.Version)]

namespace AstralPartySimpleStats;

[BepInPlugin(Id, Name, Version)]
public sealed class Plugin : BasePlugin
{
    public const string Id = "astral-party.simple-stats";
    public const string Name = "AstralPartySimpleStats";
    public const string Version = AstralBuildVersion.Value;
    private static Plugin? _instance;
    private Harmony? _harmony;
    private ConfigEntry<bool>? _enabled;
    private ConfigEntry<bool>? _verboseLogging;
    private ConfigEntry<bool>? _expandedBlacklistViews;
    private ConfigEntry<string>? _language;
    private string _appliedLanguage = string.Empty;
    private int _frame = -1;

    public override void Load()
    {
        try
        {
            _language = Config.Bind("General", "Language", "Auto", "UI language: Auto (follows the game's current text language), ko, en, zh-CN, zh-TW, ja. Windows language is used only until game settings load. Character names follow the game language.");
            L.Configure(_language.Value);
            _appliedLanguage = _language.Value;
            _enabled = Config.Bind("General", "Enabled", true, "Show player statistics and automatically query profiles in the lobby and character selection.");
            _expandedBlacklistViews = Config.Bind("Blacklist", "IntegrateGameViews", true, "Show the unified blacklist in the native friend tab and profile, and locally filter displayed friend requests, invites and chat. Disable if a game update changes its UI.");
            _verboseLogging = Config.Bind("Diagnostics", "VerboseLogging", false,
                "Enable detailed diagnostic logs for troubleshooting.");
            StatsRuntime.Initialize(Log);
            StatsRuntime.VerboseLogging = _verboseLogging.Value;
            _instance = this;
            _harmony = new Harmony(Id);
            var update = typeof(EventSystem).GetMethod("Update", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                ?? throw new MissingMethodException("EventSystem.Update");
            _harmony.Patch(update, postfix: new HarmonyMethod(typeof(Plugin).GetMethod(nameof(Update), BindingFlags.Static | BindingFlags.NonPublic)));
            Log.LogInfo(Name + " " + Version + " loaded (standalone).");
        }
        catch (Exception ex) { Unload(); Log.LogError("Initialization failed: " + ex); }
    }

    private static void Update()
    {
        var plugin = _instance;
        if (plugin == null || plugin._frame == Time.frameCount) return;
        plugin._frame = Time.frameCount;
        if (plugin._language != null && plugin._appliedLanguage != plugin._language.Value)
        {
            L.Configure(plugin._language.Value);
            plugin._appliedLanguage = plugin._language.Value;
        }
        StatsRuntime.ExpandedBlacklistViews = plugin._expandedBlacklistViews?.Value ?? true;
        StatsRuntime.ShowPlayerDetails = plugin._enabled?.Value ?? true;
        GameLanguage.Refresh(plugin._language?.Value ?? "Auto");
        StatsRuntime.VerboseLogging = plugin._verboseLogging?.Value ?? false;
        StatsRuntime.UpdateNativeBlacklistGuard();
        StatsRuntime.HandleRecentInput();
        NativeRoomLeaveFlow.Tick(plugin.Log);
        if (NativeHeroLogoutFlow.Tick(plugin.Log)) return;
        StatsRuntime.Tick();
    }

    public override bool Unload()
    {
        _instance = null;
        try { _harmony?.UnpatchSelf(); } catch (Exception ex) { Log.LogWarning(ex.Message); }
        _harmony = null;
        StatsRuntime.Shutdown();
        _frame = -1;
        return true;
    }
}
