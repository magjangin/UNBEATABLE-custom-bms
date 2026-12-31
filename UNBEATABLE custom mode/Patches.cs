using System;
using System.Collections;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace UnbeatableCustomMode;

/// <summary>
/// ArcadeSongDatabase.Awake() only sets its private "_loadCustomSongs" flag to true when the
/// game was launched with "-customsongs" (or in the editor). Setting that flag in a Prefix
/// lets Awake() itself append customCategory and call LoadDatabase() + RefreshSongList(true)
/// in a single pass without a duplicate reload.
/// Uses HarmonyPrepare + TargetMethod + cached FieldInfo/PropertyInfo reflection so game updates that
/// rename members degrade gracefully with a diagnostic warning instead of crashing PatchAll(). Instance
/// and SelectableCategories are also read by reflection (not compiled member references), because a
/// MissingMethodException thrown while JIT-compiling a Prefix/Postfix would escape into Awake() itself.
/// ArcadeSongDatabase itself is resolved at runtime too (simple-name fallback if its namespace moves);
/// __instance is typed object, so the mod has no compile-time reference to Assembly-CSharp.
/// </summary>
[HarmonyPatch]
public static class ForceLoadCustomSongsPatch
{
    private static readonly string[] LoadCustomSongsFieldCandidates =
        { "_loadCustomSongs", "loadCustomSongs", "m_loadCustomSongs" };

    private static readonly string[] CustomCategoryFieldCandidates =
        { "customCategory", "_customCategory", "m_customCategory" };

    private static readonly string[] SelectableCategoriesPropertyCandidates =
        { "SelectableCategories", "selectableCategories", "_selectableCategories" };

    private static readonly string[] InstancePropertyCandidates =
        { "Instance", "instance", "_instance" };

    private static readonly Type DatabaseType =
        UnbeatableModEntry.ResolveGameType("Arcade.UI.SongSelect.ArcadeSongDatabase", "ArcadeSongDatabase");

    // Parameterless overload only: a plain GetMethod("Awake") would throw AmbiguousMatchException from this
    // static initializer if an update ever added an Awake overload.
    private static readonly MethodInfo AwakeMethod = ResolveParameterlessMethod(
        DatabaseType,
        "Awake",
        BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

    private static readonly FieldInfo LoadCustomSongsField = ResolveBoolField(
        DatabaseType,
        BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
        LoadCustomSongsFieldCandidates);

    private static readonly FieldInfo CustomCategoryField = ResolveField(
        DatabaseType,
        BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public,
        CustomCategoryFieldCandidates);

    private static readonly PropertyInfo SelectableCategoriesProperty = ResolveProperty(
        DatabaseType,
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
        SelectableCategoriesPropertyCandidates);

    private static readonly PropertyInfo InstanceProperty = ResolveProperty(
        DatabaseType,
        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
        InstancePropertyCandidates);

    private static bool _boundLogged;

    [HarmonyPrepare]
    public static bool Prepare()
    {
        if (DatabaseType == null)
        {
            UnbeatableModEntry.Log?.Warning(
                "ArcadeSongDatabase type was not found in Assembly-CSharp. A game update may have renamed it; skipping custom-song auto-enable patch.");
            return false;
        }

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

        LogBindingSummary();
        return true;
    }

    private static void LogBindingSummary()
    {
        if (_boundLogged || UnbeatableModEntry.Log == null)
            return;

        _boundLogged = true;
        UnbeatableModEntry.Log.Msg(
            $"ForceLoadCustomSongsPatch bound (game={SafeGetGameVersion()}, type={DatabaseType.FullName}, flag={LoadCustomSongsField.Name}, category={CustomCategoryField?.Name ?? "missing"}, prop={SelectableCategoriesProperty?.Name ?? "missing"}, instance={InstanceProperty?.Name ?? "missing"}).");

        if (CustomCategoryField == null || SelectableCategoriesProperty == null || InstanceProperty == null ||
            !string.Equals(LoadCustomSongsField.Name, LoadCustomSongsFieldCandidates[0], StringComparison.Ordinal))
        {
            UnbeatableModEntry.Log.Warning(
                "ForceLoadCustomSongsPatch bound with fallback/missing optional members; check ArcadeSongDatabase signature after a game update.");
        }
    }

    [HarmonyTargetMethod]
    public static MethodBase TargetMethod() => AwakeMethod;

    public static void Prefix(object __instance)
    {
        if (!IsAlive(__instance)) return;
        object current = GetSingleton();
        if (IsAlive(current) && !ReferenceEquals(current, __instance)) return;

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

    public static void Postfix(object __instance)
    {
        if (!IsAlive(__instance)) return;

        try
        {
            // Only the surviving singleton is checked; a duplicate Awake() destroys itself.
            if (InstanceProperty != null && !ReferenceEquals(GetSingleton(), __instance)) return;

            if (LoadCustomSongsField == null || LoadCustomSongsField.GetValue(__instance) is not bool loadCustom || !loadCustom)
                return;

            if (CustomCategoryField == null || SelectableCategoriesProperty == null ||
                SelectableCategoriesProperty.GetIndexParameters().Length != 0)
                return;
            object customCategory = CustomCategoryField.GetValue(null);
            if (customCategory == null) return;

            if (SelectableCategoriesProperty.GetValue(__instance) is not IList existing || existing.Contains(customCategory))
                return;

            AppendCustomCategory(__instance, existing, customCategory);
        }
        catch (Exception ex)
        {
            UnbeatableModEntry.Log?.Warning($"Failed to verify customCategory in SelectableCategories: {ex.Message}");
        }
    }

    private static void AppendCustomCategory(object instance, IList existing, object customCategory)
    {
        if (SelectableCategoriesProperty.CanWrite && existing.GetType().GetConstructor(Type.EmptyTypes) != null)
        {
            try
            {
                // Same concrete list type (List<BeatmapIndex.Category> today) without naming it at compile time.
                var categories = (IList)Activator.CreateInstance(existing.GetType());
                foreach (var category in existing)
                    categories.Add(category);
                categories.Add(customCategory);
                SelectableCategoriesProperty.SetValue(instance, categories);
                return;
            }
            catch (Exception ex)
            {
                UnbeatableModEntry.Log?.Warning($"Failed to clone SelectableCategories list ({ex.Message}); trying in-place add.");
            }
        }

        if (!existing.IsReadOnly && !existing.IsFixedSize)
        {
            existing.Add(customCategory);
        }
    }

    // Unity's overloaded == (via the static type Component) also treats a destroyed object as null.
    private static bool IsAlive(object instance)
    {
        try
        {
            return instance is Component component && component != null && component.gameObject != null;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static object GetSingleton()
    {
        try
        {
            if (InstanceProperty == null || InstanceProperty.GetIndexParameters().Length != 0)
                return null;
            return InstanceProperty.GetValue(null);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string SafeGetGameVersion()
    {
        try
        {
            return Application.version;
        }
        catch (Exception)
        {
            return "unknown";
        }
    }

    private static MethodInfo ResolveParameterlessMethod(Type type, string name, BindingFlags flags)
    {
        if (type == null) return null;
        try
        {
            return type.GetMethod(name, flags, null, Type.EmptyTypes, null);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static FieldInfo ResolveBoolField(Type type, BindingFlags flags, string[] candidates)
    {
        if (type == null) return null;
        foreach (var name in candidates)
        {
            var field = UnbeatableModEntry.ResolveField(type, name, flags);
            if (UnbeatableModEntry.IsWritableBoolField(field, requireStatic: false))
                return field;
        }
        return null;
    }

    private static FieldInfo ResolveField(Type type, BindingFlags flags, string[] candidates)
    {
        if (type == null) return null;
        foreach (var name in candidates)
        {
            var field = UnbeatableModEntry.ResolveField(type, name, flags);
            if (field != null) return field;
        }
        return null;
    }

    private static PropertyInfo ResolveProperty(Type type, BindingFlags flags, string[] candidates)
    {
        if (type == null) return null;
        foreach (var name in candidates)
        {
            var prop = UnbeatableModEntry.ResolveProperty(type, name, flags);
            if (prop != null) return prop;
        }
        return null;
    }
}
