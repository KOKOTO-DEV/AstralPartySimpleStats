using System;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace AstralPartySimpleStats;

internal static class GameLanguage
{
    private static float _nextCheck;
    private static readonly NativeGameData Metadata = new();

    // No requests or cached player profiles: read the live local setting on the Unity thread.
    internal static unsafe void Refresh(string requested)
    {
        if (!GameLanguagePolicy.IsAutomatic(requested) || Time.unscaledTime < _nextCheck) return;
        _nextCheck = Time.unscaledTime + 0.5f;
        try
        {
            var type = Metadata.FindClass("AstralParty.Runtime", "Core", "GameSettings");
            var field = Metadata.Field(type, "languageType");
            if (field == IntPtr.Zero || (IL2CPP.il2cpp_field_get_flags(field) & 0x10) == 0) return;
            // The game's language update writes this field. Avoid its ES3-backed getter:
            // polling a live enum does not repeatedly read the settings file.
            var value = 0;
            IL2CPP.il2cpp_field_static_get_value(field, &value);
            L.Language = GameLanguagePolicy.Select(requested, value, L.Language);
        }
        catch (Exception)
        {
            // HybridCLR/settings may not be loaded yet during startup/relogin.
            // Keep the current language and retry; never let this stop the overlay.
        }
    }
}
