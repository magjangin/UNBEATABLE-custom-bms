namespace UnbeatableCustomMode;

/// <summary>
/// Single source of truth for mod/CLI version and cache-format version strings.
/// </summary>
public static class ModMetadata
{
    public const string Name = "UNBEATABLE Custom Mode";
    public const string Author = "hwa";
    public const string Version = "0.2.20";
    public const string AssemblyVersion = Version + ".0";
    public const string CacheFormatVersion = "v" + Version;
}
