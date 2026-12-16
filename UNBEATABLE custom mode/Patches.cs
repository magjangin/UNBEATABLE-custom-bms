using System;
using System.Collections.Generic;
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
/// Uses HarmonyPrepare + TargetMethod + cached FieldInfo reflection so game updates that rename
/// private members degrade gracefully with a diagnostic warning instead of crashing PatchAll().
/// </summary>
[HarmonyPatch]
public static class ForceLoadCustomSongsPatch
{
    private static readonly string[] LoadCustomSongsFieldCandidates =
        { "_loadCustomSongs", "loadCustomSongs", "m_loadCustomSongs" };

    private static readonly string[] CustomCategoryFieldCandidates =
        { "customCategory", "_customCategory", "m_customCategory" };

    private static readonly MethodInfo AwakeMethod =
        typeof(ArcadeSongDatabase).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

    private static readonly FieldInfo LoadCustomSongsField = ResolveBoolField(
        typeof(ArcadeSongDatabase),
        BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
        LoadCustomSongsFieldCandidates);

    private static readonly FieldInfo CustomCategoryField = ResolveField(
        typeof(ArcadeSongDatabase),
        BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public,
        CustomCategoryFieldCandidates);

    private static readonly PropertyInfo SelectableCategoriesProperty =
        typeof(ArcadeSongDatabase).GetProperty(
            nameof(ArcadeSongDatabase.SelectableCategories),
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

    [HarmonyPrepare]
    public static bool Prepare()
    {
        if (AwakeMethod == null)
        {
            UnbeatableModEntry.Log?.Warning(
                "ArcadeSongDatabase.Awake() was not found. A game update may have changed its signature; skipping custom-song auto-enable patch.");
            return false;
        }

        if (LoadCustomSongsField == null)
        {
            UnbeatableModEntry.Log?.Warning(
                "ArcadeSongDatabase._loadCustomSongs field was not found. A game update may have renamed it; skipping custom-song auto-enable patch.");
            return false;
        }

        UnbeatableModEntry.Log?.Msg(
            $"ForceLoadCustomSongsPatch bound (game={Application.version}, flag={LoadCustomSongsField.Name}, category={CustomCategoryField?.Name ?? "missing"}, prop={SelectableCategoriesProperty?.Name ?? "missing"}).");

        return true;
    }

    [HarmonyTargetMethod]
    public static MethodBase TargetMethod() => AwakeMethod;

    public static void Prefix(ArcadeSongDatabase __instance)
    {
        if (__instance == null || __instance.gameObject == null) return;
        if (ArcadeSongDatabase.Instance != null && ArcadeSongDatabase.Instance != __instance) return;

        try
        {
            string customSongsDir = Path.Combine(Application.persistentDataPath, "CustomSongs");
            Directory.CreateDirectory(customSongsDir);
            LoadCustomSongsField?.SetValue(__instance, true);
        }
        catch (Exception ex)
        {
            UnbeatableModEntry.Log?.Warning($"Failed to prepare CustomSongs directory or enable _loadCustomSongs: {ex.Message}");
        }
    }

    public static void Postfix(ArcadeSongDatabase __instance)
    {
        if (__instance == null || __instance.gameObject == null) return;
        if (ArcadeSongDatabase.Instance != __instance) return;

        try
        {
            if (LoadCustomSongsField == null || LoadCustomSongsField.GetValue(__instance) is not bool loadCustom || !loadCustom)
                return;

            if (CustomCategoryField == null || SelectableCategoriesProperty == null) return;
            if (CustomCategoryField.GetValue(null) is not BeatmapIndex.Category customCategory) return;

            var existing = __instance.SelectableCategories;
            if (existing == null || existing.Contains(customCategory)) return;

            if (SelectableCategoriesProperty.CanWrite)
            {
                var categories = existing.ToList();
                categories.Add(customCategory);
                SelectableCategoriesProperty.SetValue(__instance, categories);
            }
            else if (existing is IList<BeatmapIndex.Category> mutableList && !mutableList.IsReadOnly)
            {
                mutableList.Add(customCategory);
            }
        }
        catch (Exception ex)
        {
            UnbeatableModEntry.Log?.Warning($"Failed to verify customCategory in SelectableCategories: {ex.Message}");
        }
    }

    private static FieldInfo ResolveBoolField(Type type, BindingFlags flags, string[] candidates)
    {
        var field = ResolveField(type, flags, candidates);
        return field != null && field.FieldType == typeof(bool) ? field : null;
    }

    private static FieldInfo ResolveField(Type type, BindingFlags flags, string[] candidates)
    {
        foreach (var name in candidates)
        {
            var field = type.GetField(name, flags);
            if (field != null) return field;
        }
        return null;
    }
}
