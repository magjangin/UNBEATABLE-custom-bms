using System.Globalization;
using System.Text;
using BmsToUnbeatable;
using UnbeatableCustomMode;

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

if (!TryParseArguments(args, out var options, out int earlyExitCode))
    return earlyExitCode;

if (!ValidateInputs(options, out string difficulty))
    return 1;

if (!TryResolveOutputRoot(options.OutRoot, out string outRoot))
    return 1;

return RunConversion(options, outRoot, difficulty);

static bool TryResolveOutputRoot(string requestedOutRoot, out string outRoot)
{
    if (requestedOutRoot != null)
    {
        if (string.IsNullOrWhiteSpace(requestedOutRoot))
        {
            Console.Error.WriteLine("Invalid --out value: path cannot be empty.");
            outRoot = null;
            return false;
        }
        outRoot = requestedOutRoot;
        return true;
    }

    string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    if (string.IsNullOrWhiteSpace(userProfile))
    {
        Console.Error.WriteLine("Cannot determine user profile directory; specify --out <CustomSongsRoot>.");
        outRoot = null;
        return false;
    }
    outRoot = Path.Combine(userProfile, "AppData", "LocalLow", "D-CELL GAMES", "UNBEATABLE", "CustomSongs");
    return true;
}

static int RunConversion(CliOptions options, string outRoot, string difficulty)
{
    string songFolder;
    string audioFileName;

    try
    {
        songFolder = Path.Combine(outRoot, options.SongFolderName);
        audioFileName = Path.GetFileName(options.AudioPath);

        Console.WriteLine($"Parsing {options.BmsPath} ...");
        var chart = BmsParser.Parse(options.BmsPath);
        if (chart.BranchNote != null)
            Console.WriteLine($"  note: {chart.BranchNote}");
        Console.WriteLine($"  Title: {chart.Title}  Artist: {chart.Artist}  Initial BPM: {chart.InitialBpm.ToString(CultureInfo.InvariantCulture)}");

        string creator = string.IsNullOrWhiteSpace(options.Creator)
            ? (string.IsNullOrWhiteSpace(chart.Artist) ? "BmsToUnbeatable" : chart.Artist)
            : options.Creator;

        var timing = new BmsTiming(chart);

        var notes = ChartConversion.BuildNotes(chart, timing, options.SongFolderName, LogWarn);
        if (notes.Count == 0)
        {
            Console.Error.WriteLine($"No notes converted (cell width detected: {chart.CellWidth}) - check channels 11/12/16 (Right) or 13/14/15 (Left) with #WAVxxx note types.");
            return 1;
        }

        var channel18Events = ChartConversion.CollectChannel18Events(chart, timing, options.SongFolderName, LogWarn);

        Console.WriteLine($"  Converted {notes.Count} notes across {chart.MaxMeasure + 1} measures (difficulty: {difficulty}).");

        Directory.CreateDirectory(songFolder);

        string audioDest = Path.Combine(songFolder, audioFileName);
        ChartConversion.CopyIfChanged(options.AudioPath, audioDest);

        UnbeatableExporter.Export(chart, timing, notes, channel18Events, songFolder, audioFileName, difficulty, creator);
    }
    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
    {
        // Locked/unreadable chart, unwritable --out, or a path the OS rejects: one clear line, not a stack trace.
        Console.Error.WriteLine($"Conversion failed: {ex.Message}");
        return 1;
    }

    Console.WriteLine();
    Console.WriteLine($"Done -> {songFolder}");
    Console.WriteLine($"  {difficulty}.txt + {audioFileName}");
    Console.WriteLine();
    Console.WriteLine("To make the game load it: add the Steam launch option \"-customsongs\" to UNBEATABLE");
    Console.WriteLine("(or install the MelonLoader mod, which enables CustomSongs automatically).");
    return 0;
}

static void LogWarn(string msg) => Console.Error.WriteLine($"  [warn] {msg}");

static bool TryHandleMetaFlag(string arg)
{
    if (arg == "--version" || arg == "-v")
    {
        Console.WriteLine($"BmsToUnbeatable {ModMetadata.Version}");
        return true;
    }
    if (arg == "--help" || arg == "-h")
    {
        PrintUsage();
        return true;
    }
    return false;
}

static bool TryParseArguments(string[] args, out CliOptions options, out int exitCode)
{
    options = default;
    exitCode = 0;

    if (args.Length == 1 && TryHandleMetaFlag(args[0]))
        return false;

    if (args.Length < 3)
    {
        PrintUsage();
        exitCode = 1;
        return false;
    }

    string outRoot = null;
    string difficultyArg = "Hard";
    string creator = "";

    for (int i = 3; i < args.Length; i++)
    {
        if (TryHandleMetaFlag(args[i]))
            return false;

        switch (args[i])
        {
            case "--out":
                if (!TryReadOptionValue(args, ref i, "--out", out outRoot))
                {
                    exitCode = 1;
                    return false;
                }
                break;
            case "--difficulty":
                if (!TryReadOptionValue(args, ref i, "--difficulty", out difficultyArg))
                {
                    exitCode = 1;
                    return false;
                }
                break;
            case "--creator":
                if (!TryReadOptionValue(args, ref i, "--creator", out creator))
                {
                    exitCode = 1;
                    return false;
                }
                break;
            default:
                Console.Error.WriteLine($"Unknown option: {args[i]}");
                exitCode = 1;
                return false;
        }
    }

    options = new CliOptions(args[0], args[1], args[2], outRoot, difficultyArg, creator);
    return true;
}

static bool TryReadOptionValue(string[] args, ref int index, string optionName, out string value)
{
    if (index + 1 >= args.Length)
    {
        Console.Error.WriteLine($"Missing value for {optionName}.");
        value = null;
        return false;
    }

    value = args[++index];
    return true;
}

static bool ValidateInputs(CliOptions options, out string difficulty)
{
    difficulty = null;

    if (!File.Exists(options.BmsPath))
    {
        Console.Error.WriteLine($"BMS file not found: {options.BmsPath}");
        return false;
    }
    if (!File.Exists(options.AudioPath))
    {
        Console.Error.WriteLine($"Audio file not found: {options.AudioPath}");
        return false;
    }
    if (!ChartConversion.IsValidSongFolderName(options.SongFolderName))
    {
        Console.Error.WriteLine($"Invalid song folder name: '{options.SongFolderName}' (must be a single folder name without path separators or invalid filename characters).");
        return false;
    }

    return TryResolveDifficulty(options, out difficulty);
}

static bool TryResolveDifficulty(CliOptions options, out string difficulty)
{
    if (string.IsNullOrWhiteSpace(options.DifficultyArg))
    {
        Console.Error.WriteLine("Invalid --difficulty value: name cannot be empty.");
        difficulty = null;
        return false;
    }
    if (options.DifficultyArg.Equals("auto", StringComparison.OrdinalIgnoreCase))
    {
        difficulty = ChartConversion.ResolveDifficulty(options.BmsPath, options.SongFolderName, LogWarn);
        return true;
    }
    if (ChartConversion.TryNormalizeDifficulty(options.DifficultyArg, out string normalizedDiff))
    {
        difficulty = normalizedDiff;
        return true;
    }
    if (ChartConversion.IsValidSongFolderName(options.DifficultyArg))
    {
        // ArcadeSongDatabase.LoadCustoms -> Song.AddBeatmapToCustomSong files a chart under the first
        // BeatmapIndex.difficulties name its file name contains (case-insensitive) and swallows the throw
        // when it contains none, so an unlisted name is either re-labelled or silently dropped.
        Console.Error.WriteLine($"  [warn] '{options.DifficultyArg}' is not one of {string.Join(", ", ChartConversion.SelectableDifficulties)}; exporting as-is. The game files a custom chart under the first difficulty name its file name contains (e.g. 'MyHard' loads as Hard) and silently skips it when it contains none.");
        difficulty = options.DifficultyArg.Trim();
        return true;
    }

    // The difficulty becomes "<difficulty>.txt" inside the song folder, so it must be a plain file name.
    Console.Error.WriteLine($"Invalid --difficulty value: '{options.DifficultyArg}' (must be a file name without path separators or invalid characters).");
    difficulty = null;
    return false;
}

static void PrintUsage()
{
    Console.WriteLine("BmsToUnbeatable - converts a .bms/.bme/.bml chart into an UNBEATABLE custom-song folder.");
    Console.WriteLine();
    Console.WriteLine("Usage:");
    Console.WriteLine("  BmsToUnbeatable <chart.bms> <audioFile> <songFolderName> [--out <CustomSongsRoot>] [--difficulty Hard|auto] [--creator name]");
    Console.WriteLine("  BmsToUnbeatable --help | --version");
    Console.WriteLine();
    Console.WriteLine("  <chart.bms>       Path to the source BMS/BME/BML file.");
    Console.WriteLine("  <audioFile>       Path to the full song audio (mp3/ogg/wav) - BMS keysounds are NOT mixed down automatically.");
    Console.WriteLine("  <songFolderName>  Folder name to create under the CustomSongs root.");
    Console.WriteLine();
    Console.WriteLine("  Default --out is %UserProfile%\\AppData\\LocalLow\\D-CELL GAMES\\UNBEATABLE\\CustomSongs");
    Console.WriteLine("  Valid --difficulty values (BeatmapIndex.selectableDifficulties): Beginner, Easy, Normal, Hard, UNBEATABLE (or Expert), Star, or auto.");
}

readonly record struct CliOptions(
    string BmsPath,
    string AudioPath,
    string SongFolderName,
    string OutRoot,
    string DifficultyArg,
    string Creator);
