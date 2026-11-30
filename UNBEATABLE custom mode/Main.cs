using System;
using Arcade.Progression;
using MelonLoader;
using UnbeatableCustomMode;

[assembly: MelonInfo(typeof(UnbeatableModEntry), "UNBEATABLE Custom Mode", "0.2.0", "hwa")]
[assembly: MelonGame("D-CELL GAMES", "UNBEATABLE")]

namespace UnbeatableCustomMode;

public class UnbeatableModEntry : MelonMod
{
    internal static MelonLogger.Instance Log { get; private set; }

    public override void OnInitializeMelon()
    {
        Log = LoggerInstance;

        var prefs = MelonPreferences.CreateCategory("UNBEATABLE_Custom_Mode", "UNBEATABLE Custom Mode");
        var unlockAllEntry = prefs.CreateEntry(
            "UnlockAll",
            true,
            "Unlock All",
            "Automatically unlock all loaded base/deluxe songs, difficulties, palettes, and rhythm scenes.");

        if (unlockAllEntry.Value)
        {
            try
            {
                // Unlocks whatever content is actually loaded (base roster + Deluxe Edition, menu
                // palettes, rhythm scenes). It cannot summon characters from DLC packs whose .dlc file
                // isn't present in StreamingAssets/DLC - that data simply isn't on disk to unlock.
                MainProgressionContainer.unlockAll = true;
            }
            catch (Exception ex)
            {
                LoggerInstance.Warning($"Failed to set MainProgressionContainer.unlockAll: {ex.Message}");
            }
        }

        HwaSongLoader.ConvertAll(LoggerInstance);
    }
}
