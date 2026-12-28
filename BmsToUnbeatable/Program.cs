using System.Text;
using BmsToUnbeatable;
using UnbeatableCustomMode;

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

if (args.Length == 1 && (args[0] == "--version" || args[0] == "-v"))
{
    Console.WriteLine($"BmsToUnbeatable {ModMetadata.Version}");
    return 0;
}

if (args.Length == 0 || (args.Length == 1 && (args[0] == "--help" || args[0] == "-h")) || args.Length < 3)
{
    PrintUsage();
    return args.Length == 1 && (args[0] == "--help" || args[0] == "-h") ? 0 : 1;
}

string bmsPath = args[0];
string audioPath = args[1];
string songFolderName = args[2];

string outRoot = null;
string difficultyArg = "Hard";
string creator = "";

for (int i = 3; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--help":
        case "-h":
            PrintUsage();
            return 0;
        case "--version":
        case "-v":
            Console.WriteLine($"BmsToUnbeatable {ModMetadata.Version}");
            return 0;
        case "--out":
            if (i + 1 >= args.Length)
            {
                Console.Error.WriteLine("Missing value for --out.");
                return 1;
            }
            outRoot = args[++i];
            break;
        case "--difficulty":
            if (i + 1 >= args.Length)
            {
                Console.Error.WriteLine("Missing value for --difficulty.");
                return 1;
            }
            difficultyArg = args[++i];
            break;
        case "--creator":
            if (i + 1 >= args.Length)
            {
                Console.Error.WriteLine("Missing value for --creator.");
                return 1;
            }
            creator = args[++i];
            break;
        default:
            Console.Error.WriteLine($"Unknown option: {args[i]}");
            return 1;
    }
}

if (!File.Exists(bmsPath))
{
    Console.Error.WriteLine($"BMS file not found: {bmsPath}");
    return 1;
}
if (!File.Exists(audioPath))
{
    Console.Error.WriteLine($"Audio file not found: {audioPath}");
    return 1;
}
if (!ChartConversion.IsValidSongFolderName(songFolderName))
{
    Console.Error.WriteLine($"Invalid song folder name: '{songFolderName}' (must be a single folder name without path separators or invalid filename characters).");
    return 1;
}

string difficulty;
if (difficultyArg.Equals("auto", StringComparison.OrdinalIgnoreCase))
{
    difficulty = ChartConversion.ResolveDifficulty(bmsPath, songFolderName, msg => Console.Error.WriteLine($"  [warn] {msg}"));
}
else if (ChartConversion.TryNormalizeDifficulty(difficultyArg, out string normalizedDiff))
{
    difficulty = normalizedDiff;
}
else if (ChartConversion.IsValidSongFolderName(difficultyArg))
{
    // ArcadeSongDatabase.LoadCustoms -> Song.AddBeatmapToCustomSong files a chart under the first
    // BeatmapIndex.difficulties name its file name contains (case-insensitive) and swallows the throw
    // when it contains none, so an unlisted name is either re-labelled or silently dropped.
    Console.Error.WriteLine($"  [warn] '{difficultyArg}' is not one of {string.Join(", ", ChartConversion.SelectableDifficulties)}; exporting as-is. The game files a custom chart under the first difficulty name its file name contains (e.g. 'MyHard' loads as Hard) and silently skips it when it contains none.");
    difficulty = difficultyArg.Trim();
}
else
{
    // The difficulty becomes "<difficulty>.txt" inside the song folder, so it must be a plain file name.
    Console.Error.WriteLine($"Invalid --difficulty value: '{difficultyArg}' (must be a file name without path separators or invalid characters).");
    return 1;
}

if (string.IsNullOrWhiteSpace(outRoot))
{
    outRoot = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "AppData", "LocalLow", "D-CELL GAMES", "UNBEATABLE", "CustomSongs");
}

string songFolder = Path.Combine(outRoot, songFolderName);
string audioFileName = Path.GetFileName(audioPath);

try
{
    Console.WriteLine($"Parsing {bmsPath} ...");
    var chart = BmsParser.Parse(bmsPath);
    if (chart.BranchNote != null)
        Console.WriteLine($"  note: {chart.BranchNote}");
    Console.WriteLine($"  Title: {chart.Title}  Artist: {chart.Artist}  Initial BPM: {chart.InitialBpm}");

    if (string.IsNullOrWhiteSpace(creator))
        creator = string.IsNullOrWhiteSpace(chart.Artist) ? "BmsToUnbeatable" : chart.Artist;

    var timing = new BmsTiming(chart);

    var notes = ChartConversion.BuildNotes(chart, timing, songFolderName, msg => Console.Error.WriteLine($"  [warn] {msg}"));
    if (notes.Count == 0)
    {
        Console.Error.WriteLine($"No notes converted (cell width detected: {chart.CellWidth}) - check channels 11/12/16 (Right) or 13/14/15 (Left) with #WAVxxx note types.");
        return 1;
    }

    var channel18Events = ChartConversion.CollectChannel18Events(chart, timing, songFolderName, msg => Console.Error.WriteLine($"  [warn] {msg}"));

    Console.WriteLine($"  Converted {notes.Count} notes across {chart.MaxMeasure + 1} measures (difficulty: {difficulty}).");

    Directory.CreateDirectory(songFolder);

    string audioDest = Path.Combine(songFolder, audioFileName);
    ChartConversion.CopyIfChanged(audioPath, audioDest);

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
