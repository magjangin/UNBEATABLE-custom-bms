using System;
using System.Reflection;
using MelonLoader;
using UnbeatableCustomMode;

[assembly: MelonInfo(typeof(UnbeatableModEntry), ModMetadata.Name, ModMetadata.Version, ModMetadata.Author)]
[assembly: MelonGame("D-CELL GAMES", "UNBEATABLE")]

namespace UnbeatableCustomMode;

public class UnbeatableModEntry : MelonMod
{
    private const string GameAssemblyName = "Assembly-CSharp";
    private static readonly string[] UnlockAllMemberCandidates = { "unlockAll", "UnlockAll", "_unlockAll", "m_unlockAll" };

    internal static MelonLogger.Instance Log { get; private set; }

    /// <summary>
    /// MelonLoader 0.7 runs HarmonyInit (and so ForceLoadCustomSongsPatch.Prepare) on MelonHarmonyInit,
    /// before OnApplicationStart calls OnInitializeMelon. Setting Log only in OnInitializeMelon left it
    /// null during Prepare, silently dropping the patch's bind line and every "not found" warning.
    /// MelonBase.Register creates LoggerInstance before calling this.
    /// </summary>
    public override void OnEarlyInitializeMelon()
    {
        Log = LoggerInstance;
    }

    public override void OnInitializeMelon()
    {
        Log ??= LoggerInstance;

        var prefs = MelonPreferences.CreateCategory("UNBEATABLE_Custom_Mode", "UNBEATABLE Custom Mode");
        var unlockAllEntry = prefs.CreateEntry(
            "UnlockAll",
            true,
            "Unlock All",
            "Automatically unlock all loaded base/deluxe songs, difficulties, palettes, and rhythm scenes.");

        var pruneOrphansEntry = prefs.CreateEntry(
            "PruneOrphanedSongs",
            true,
            "Prune Orphaned Songs",
            "Remove converted songs from CustomSongs when their hwa/<song> source folder has been deleted. Only folders this mod created (with a .hwa-cache file) are affected.");

        var smokeTestEntry = prefs.CreateEntry(
            "SmokeTest",
            false,
            "Smoke Test",
            "Unattended check: on the next start the muted game plays one converted song by itself and logs [SmokeTest] PASS or FAIL. Leave it off to play normally.");

        if (unlockAllEntry.Value)
        {
            TryEnableUnlockAll(LoggerInstance);
        }

        HwaSongLoader.ConvertAll(LoggerInstance, pruneOrphansEntry.Value);

        if (smokeTestEntry.Value)
        {
            SmokeTest.Begin(LoggerInstance);
        }
    }

    public override void OnLateUpdate() => SmokeTest.Tick();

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
            Type progressionType = ResolveGameType("Arcade.Progression.MainProgressionContainer", "MainProgressionContainer");
            if (progressionType == null)
            {
                logger.Warning("MainProgressionContainer type not found; skipping UnlockAll (game update may have moved it).");
                return;
            }

            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            foreach (string name in UnlockAllMemberCandidates)
            {
                FieldInfo field = ResolveField(progressionType, name, flags);
                if (IsWritableBoolField(field, requireStatic: true))
                {
                    field.SetValue(null, true);
                    return;
                }

                PropertyInfo prop = ResolveProperty(progressionType, name, flags);
                if (IsWritableStaticBoolProperty(prop))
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

    /// <summary>
    /// Finds a game type at runtime: by full name in Assembly-CSharp first, then - if a game update moved
    /// the class to another namespace - the first Assembly-CSharp type with the same simple name. The mod
    /// has no compile-time reference to Assembly-CSharp at all, so a renamed or moved type can only make
    /// this return null (and the caller log a warning), never throw TypeLoadException while JIT-compiling.
    /// </summary>
    internal static Type ResolveGameType(string fullName, string simpleName)
    {
        if (!string.IsNullOrWhiteSpace(fullName))
        {
            try
            {
                Type type = Type.GetType(fullName + ", " + GameAssemblyName, throwOnError: false);
                if (type != null) return type;
            }
            catch (Exception)
            {
                // Fall through to loaded-assembly scan if assembly binding fails.
            }
        }

        if (string.IsNullOrWhiteSpace(simpleName))
            return null;

        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (!IsGameAssembly(assembly)) continue;
            foreach (Type candidate in GetLoadableTypes(assembly))
            {
                if (candidate != null && string.Equals(candidate.Name, simpleName, StringComparison.Ordinal))
                    return candidate;
            }
        }

        return null;
    }

    private static bool IsGameAssembly(Assembly assembly)
    {
        if (assembly == null || assembly.IsDynamic) return false;
        try
        {
            return string.Equals(assembly.GetName().Name, GameAssemblyName, StringComparison.Ordinal);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Types that did load; entries can be null when some of the assembly failed to load.</summary>
    private static Type[] GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types ?? Type.EmptyTypes;
        }
        catch (Exception)
        {
            return Type.EmptyTypes;
        }
    }

    internal static bool IsWritableBoolField(FieldInfo field, bool? requireStatic = null) =>
        field != null &&
        field.FieldType == typeof(bool) &&
        !field.IsInitOnly &&
        !field.IsLiteral &&
        (!requireStatic.HasValue || field.IsStatic == requireStatic.Value);

    internal static bool IsWritableStaticBoolProperty(PropertyInfo prop) =>
        prop != null &&
        prop.CanWrite &&
        prop.PropertyType == typeof(bool) &&
        prop.GetIndexParameters().Length == 0 &&
        prop.GetSetMethod(nonPublic: true)?.IsStatic == true;

    internal static FieldInfo ResolveField(Type type, string name, BindingFlags flags)
    {
        if (type == null || string.IsNullOrEmpty(name)) return null;
        try
        {
            return type.GetField(name, flags);
        }
        catch (Exception ex) when (ex is AmbiguousMatchException || ex is ArgumentNullException)
        {
            return null;
        }
    }

    internal static PropertyInfo ResolveProperty(Type type, string name, BindingFlags flags)
    {
        if (type == null || string.IsNullOrEmpty(name)) return null;
        try
        {
            return type.GetProperty(name, flags);
        }
        catch (Exception ex) when (ex is AmbiguousMatchException || ex is ArgumentNullException)
        {
            return null;
        }
    }
}
