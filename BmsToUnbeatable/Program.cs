using System.Text;
using BmsToUnbeatable;
using UnbeatableCustomMode;

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

if (args.Length < 3)
{
    Console.WriteLine("BmsToUnbeatable - converts a .bms/.bme/.bml chart into an UNBEATABLE custom-song folder.");
    Console.WriteLine();
    Console.WriteLine("Usage:");
    Console.WriteLine("  BmsToUnbeatable <chart.bms> <audioFile> <songFolderName> [--out <CustomSongsRoot>] [--difficulty Hard] [--creator name]");
    Console.WriteLine();
    Console.WriteLine("  <chart.bms>       Path to the source BMS/BME/BML file.");
    Console.WriteLine("  <audioFile>       Path to the full song audio (mp3/ogg/wav) - BMS keysounds are NOT mixed down automatically.");
    Console.WriteLine("  <songFolderName>  Folder name to create under the CustomSongs root.");
    Console.WriteLine();
    Console.WriteLine("  Default --out is %UserProfile%\\AppData\\LocalLow\\D-CELL GAMES\\UNBEATABLE\\CustomSongs");
    Console.WriteLine("  Valid --difficulty values (BeatmapIndex.selectableDifficulties): Beginner, Easy, Normal, Hard, UNBEATABLE, Star.");
    return 1;
}

string bmsPath = args[0];
string audioPath = args[1];
string songFolderName = args[2];

string outRoot = null;
string difficulty = "Hard";
string creator = "";

for (int i = 3; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--out" when i + 1 < args.Length:
            outRoot = args[++i];
            break;
        case "--difficulty" when i + 1 < args.Length:
            difficulty = args[++i];
            break;
        case "--creator" when i + 1 < args.Length:
            creator = args[++i];
            break;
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

outRoot ??= Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
    "AppData", "LocalLow", "D-CELL GAMES", "UNBEATABLE", "CustomSongs");

Console.WriteLine($"Parsing {bmsPath} ...");
var chart = BmsParser.Parse(bmsPath);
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

Console.WriteLine($"  Converted {notes.Count} notes across {chart.MaxMeasure + 1} measures.");

string songFolder = Path.Combine(outRoot, songFolderName);
Directory.CreateDirectory(songFolder);

string audioFileName = Path.GetFileName(audioPath);
string audioDest = Path.Combine(songFolder, audioFileName);
if (!string.Equals(Path.GetFullPath(audioPath), Path.GetFullPath(audioDest), StringComparison.OrdinalIgnoreCase))
{
    File.Copy(audioPath, audioDest, overwrite: true);
}

UnbeatableExporter.Export(chart, timing, notes, channel18Events, songFolder, audioFileName, difficulty, creator);

Console.WriteLine();
Console.WriteLine($"Done -> {songFolder}");
Console.WriteLine($"  {difficulty}.txt + {audioFileName}");
Console.WriteLine();
Console.WriteLine("To make the game load it: add the Steam launch option \"-customsongs\" to UNBEATABLE");
Console.WriteLine("(the CustomSongs folder already exists, so that's the only remaining gate).");
return 0;
