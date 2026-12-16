using System;
using System.Reflection;
using MelonLoader;
using UnbeatableCustomMode;

[assembly: MelonInfo(typeof(UnbeatableModEntry), ModMetadata.Name, ModMetadata.Version, ModMetadata.Author)]
[assembly: MelonGame("D-CELL GAMES", "UNBEATABLE")]

namespace UnbeatableCustomMode;

public class UnbeatableModEntry : MelonMod
{
    private const string ProgressionTypeName = "Arcade.Progression.MainProgressionContainer, Assembly-CSharp";
    private static readonly string[] UnlockAllMemberCandidates = { "unlockAll", "UnlockAll", "_unlockAll" };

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
            TryEnableUnlockAll(LoggerInstance);
        }

        HwaSongLoader.ConvertAll(LoggerInstance);
    }

    /// <summary>
    /// Unlocks whatever content is actually loaded (base roster + Deluxe Edition, menu palettes,
    /// rhythm scenes). Uses reflection so a game update that renames or removes
    /// MainProgressionContainer.unlockAll cannot trigger a JIT MissingFieldException/TypeLoadException
    /// and block custom song conversion.
    /// </summary>
    private static void TryEnableUnlockAll(MelonLogger.Instance logger)
    {
        try
        {
            Type progressionType = Type.GetType(ProgressionTypeName, throwOnError: false);
            if (progressionType == null)
            {
                logger.Warning("MainProgressionContainer type not found; skipping UnlockAll (game update may have moved it).");
                return;
            }

            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            foreach (string name in UnlockAllMemberCandidates)
            {
                FieldInfo field = progressionType.GetField(name, flags);
                if (field != null && field.FieldType == typeof(bool))
                {
                    field.SetValue(null, true);
                    return;
                }

                PropertyInfo prop = progressionType.GetProperty(name, flags);
                if (prop != null && prop.CanWrite && prop.PropertyType == typeof(bool))
                {
                    prop.SetValue(null, true);
                    return;
                }
            }

            logger.Warning("MainProgressionContainer.unlockAll member not found; skipping UnlockAll.");
        }
        catch (Exception ex)
        {
            logger.Warning($"Failed to set MainProgressionContainer.unlockAll: {ex.Message}");
        }
    }
}
