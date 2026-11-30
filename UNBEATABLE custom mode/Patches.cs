using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Arcade.UI.SongSelect;
using HarmonyLib;
using Rhythm;
using UnityEngine;

namespace UnbeatableCustomMode;

/// <summary>
/// ArcadeSongDatabase.Awake() only sets its private "_loadCustomSongs" flag to true when the
/// game was launched with "-customsongs" (or in the editor). Setting that flag in a Prefix
/// lets Awake() itself append customCategory and call LoadDatabase() + RefreshSongList(true)
/// in a single pass without a duplicate reload.
/// </summary>
[HarmonyPatch(typeof(ArcadeSongDatabase), "Awake")]
public static class ForceLoadCustomSongsPatch
{
    private static readonly FieldInfo CustomCategoryField =
        typeof(ArcadeSongDatabase).GetField("customCategory", BindingFlags.NonPublic | BindingFlags.Static);

    private static readonly PropertyInfo SelectableCategoriesProperty =
        typeof(ArcadeSongDatabase).GetProperty(nameof(ArcadeSongDatabase.SelectableCategories));

    public static void Prefix(ArcadeSongDatabase __instance, ref bool ____loadCustomSongs)
    {
        if (__instance == null || __instance.gameObject == null) return;
        if (ArcadeSongDatabase.Instance != null && ArcadeSongDatabase.Instance != __instance) return;

        try
        {
            string customSongsDir = Path.Combine(Application.persistentDataPath, "CustomSongs");
            Directory.CreateDirectory(customSongsDir);
            ____loadCustomSongs = true;
        }
        catch (Exception ex)
        {
            UnbeatableModEntry.Log?.Warning($"Failed to prepare CustomSongs directory: {ex.Message}");
        }
    }

    public static void Postfix(ArcadeSongDatabase __instance, bool ____loadCustomSongs)
    {
        if (__instance == null || __instance.gameObject == null || !____loadCustomSongs) return;
        if (ArcadeSongDatabase.Instance != __instance) return;

        try
        {
            if (CustomCategoryField == null || SelectableCategoriesProperty == null) return;
            if (CustomCategoryField.GetValue(null) is not BeatmapIndex.Category customCategory) return;

            var existing = __instance.SelectableCategories;
            if (existing == null || existing.Contains(customCategory)) return;

            var categories = existing.ToList();
            categories.Add(customCategory);
            SelectableCategoriesProperty.SetValue(__instance, categories);
        }
        catch (Exception ex)
        {
            UnbeatableModEntry.Log?.Warning($"Failed to verify customCategory in SelectableCategories: {ex.Message}");
        }
    }
}
