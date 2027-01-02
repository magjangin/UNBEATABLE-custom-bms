[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> This is a translation of the Korean README.

# UNBEATABLE Custom BMS Loader & Converter

A MelonLoader mod and a standalone CLI conversion tool that let you convert and play custom charts in BMS format (`.bms`, `.bme`, `.bml`) in the rhythm game **UNBEATABLE** (by D-CELL GAMES).

---

## 📦 Requirements

- **MelonLoader mod:** **UNBEATABLE** (Steam / Unity Mono build) + **MelonLoader `0.7.x`** or later must be installed
- **CLI (`BmsToUnbeatable`) / tests:** .NET SDK (`net10.0` / `net8.0`)

---

## 🚀 Features

- **Automatic BMS conversion and injection (MelonLoader mod)**
  - When the game starts, the mod scans for BMS charts and audio (`music.*`, `bgm.*`, `song.*`, `audio.*` take priority) in the `<GameRoot>/hwa/<song name>/` folder.
  - Charts are automatically converted to the UNBEATABLE custom song format (`CustomSongs`), then saved to and loaded from `%UserProfile%\AppData\LocalLow\D-CELL GAMES\UNBEATABLE\CustomSongs`.
  - **Incremental conversion cache (`.hwa-cache`):** charts whose BMS file size, modification time and audio file name have not changed are not parsed or saved again on the next run.
  - **Automatic cleanup of orphaned songs:** if you delete a `hwa/<song>` folder, the converted copy in `CustomSongs/<song>` is also cleaned up on the next run and disappears from the song select screen. Only the files the mod manages (`.txt` charts, audio, `cover.png`/`video.*`) are deleted, and only in folders the mod created (folders that contain `.hwa-cache`); if the folder holds other files you added, the folder itself is kept. You can turn this off with `[UNBEATABLE_Custom_Mode]` → `PruneOrphanedSongs = false` in `UserData/MelonPreferences.cfg`.
- **Harmony patches (no `-customsongs` argument needed)**
  - `_loadCustomSongs` is enabled on entry to `ArcadeSongDatabase.Awake`, so the `Custom songs` category is enabled in a single DB load pass even without adding `-customsongs` to the Steam launch options.
- **Automatic unlocking of songs and content (`UnlockAll` setting supported)**
  - By default, the loaded base songs, Deluxe Edition songs, difficulties, menu palettes and rhythm scenes are unlocked automatically.
  - You can turn this on and off with `[UNBEATABLE_Custom_Mode]` → `UnlockAll = true / false` in `UserData/MelonPreferences.cfg`. (DLC you do not own, whose `.dlc` is not on disk, cannot be unlocked.)
- **Unattended check (`SmokeTest` setting, off by default)**
  - If you set `[UNBEATABLE_Custom_Mode]` → `SmokeTest = true` in `UserData/MelonPreferences.cfg` and start the game, the mod silently plays one converted song on its own, logs `[SmokeTest] PASS` or `FAIL` to `MelonLoader/Latest.log`, and returns to the menu (about 1 minute). Use this after a game update to check whether the mod still works. Set it back to `false` when done.
  - The entry is created after you install the mod and close the game once normally. If it is not there yet, you can add `[UNBEATABLE_Custom_Mode]` and `SmokeTest = true` manually.
  - Because the song is not played to the end, no score is saved. Launch count and play time are recorded just like starting the game normally.
- **BGA and cover image linking and cleanup**
  - If `cover.png` (falling back automatically to the `.png` in the BMS header's `#STAGEFILE` when missing), `video.mp4` or `video.webm` exists, it is copied along with the chart; if it is deleted from the source folder or replaced with different audio, the old files on the `CustomSongs` side are cleaned up automatically.
- **Standalone CLI converter (`BmsToUnbeatable`)**
  - Even without the MelonLoader mod, you can convert individual BMS charts into the `CustomSongs` folder from the Command Prompt (CMD).

---

## 🛠️ BMS chart authoring and mapping specification

When authoring a BMS chart, follow the channel mapping and `#WAV` naming rules below so that it converts correctly.

### 1. Channel mapping (Lanes)

| Channel | Side | Height | In-game position |
| :--- | :--- | :--- | :--- |
| **`16`** | Right | Top | Upper right line |
| **`11`** | Right | Mid | Middle right line |
| **`12`** | Right | Low | Lower right line |
| **`13`** | Left | Top | Upper left line |
| **`14`** | Left | Mid | Middle left line |
| **`15`** | Left | Low | Lower left line |
| **`18`** | - | - | Camera direction change and staging events (see below) |

> [!NOTE]
> **Channel 18 (direction change events)**
> - If the `#WAVxxx` file name is **`Flip`**: the character's actual direction is switched. (The player side really changes.)
> - If the `#WAVxxx` file name is **`Nothing`**: the camera is centered, but the character's play direction (side) is not switched.

---

### 2. Encoding note types through WAV file names

For BMS charts with `#RANDOM`/`#IF` or `#SWITCH` branches, only branch 1 is read (branch n for `#SETRANDOM n`/`#SETSWITCH n`), so the chart is the same every time.

When defining `#WAVxx` in a BMS file, set the audio file name (without extension) to one of the names defined below to indicate the note type. The end of a long note supports the suffix **`" end"`** or **`"_end"`** (case-insensitive, e.g. `Hold_end.wav`, `Hold end.wav`).

| File name keyword | Note type | Description |
| :--- | :--- | :--- |
| **`Default`** | Normal note | Basic single hit note |
| **`Dodge`** | Dodge note | Whistle/dodge gimmick note |
| **`Setpiece`** | Finish note | Setpiece (strong hit) note |
| **`Hold`** | Hold note | Long note start and end (paired on the same lane, `end > start`) |
| **`Double`** | Double hold note | Double long note |
| **`Spam`** | Mash note | Mash-type note (Mid line only) |
| **`Freestyle`** | Freestyle note | Freestyle note (Mid line only) |
| **`Nothing`** | Staging-only note | Whistle staging note for the Mid line only (centers the camera on channel 18) |
| **`Brawl`** | Brawl note | Brawl judgment note |

---

## 💻 Usage

### 1. Using the MelonLoader mod

1. Install MelonLoader `0.7.x` or later in the game, and put the `UNBEATABLE custom mode.dll` file in the `Mods` folder of the game root.
2. Create a **`hwa`** folder in the game root directory.
3. Under the `hwa` folder, create a subfolder for each song and place the resources as follows:
   ```text
   hwa/
     └── SongFolderName/
           ├── chart.bms (or .bme, .bml)
           ├── music.ogg (or bgm/song/audio + .ogg/.mp3/.wav)
           ├── cover.png (song cover image - optional)
           └── video.mp4 (or video.webm background video BGA - optional)
   ```
4. When you start the game, conversion and loading complete automatically, with log output.

---

### 2. Using the CLI converter (`BmsToUnbeatable`)

```bash
BmsToUnbeatable <chart.bms> <audioFile> <songFolderName> [--out <CustomSongsRoot>] [--difficulty Hard|auto] [--creator name]
BmsToUnbeatable --help | --version
```

- **Required arguments:**
  - `<chart.bms>`: path to the source BMS file.
  - `<audioFile>`: path to the full audio file used by the chart.
  - `<songFolderName>`: name of the in-game custom song folder to create (path separators/`..` not allowed).
- **Optional arguments:**
  - `--out`: overrides the custom song root directory. (Default: `%UserProfile%\AppData\LocalLow\D-CELL GAMES\UNBEATABLE\CustomSongs`)
  - `--difficulty`: sets the difficulty name used for conversion. (`Beginner`, `Easy`, `Normal`, `Hard`, `UNBEATABLE`/`Expert`, `Star`, or `auto` to infer it from the file name. A name outside this list is used as is after a warning, but it is rejected if it contains path separators or characters not allowed in file names. The game classifies a chart by the first difficulty name found in the `.txt` file name, so `MyHard` is read as `Hard`, and a chart with no difficulty name at all is silently left out.)
  - `--creator`: sets the customizer name. (If not specified, the BMS Artist is used.)

---

## 🎚️ Difficulty resolution rules (mod)

Every BMS file inside `hwa/<song>/` is converted, and the difficulty is determined by the file name.

1. **Difficulty names separated by word boundaries take priority:** `song Hard 2026.bms` → `Hard`, `song_Expert.bms` → `UNBEATABLE` (supports `Beginner`, `Easy`, `Normal`, `Hard`, `UNBEATABLE`/`Expert`, `Star`; parts of words such as `stargazer` are not mismatched)
2. **Trailing number in the file name:** `hwa2.bms` → 2nd difficulty (`1=Beginner, 2=Easy, 3=Normal, 4=Hard, 5=UNBEATABLE, 6=Star`)
3. **Fallback:** if neither applies, it falls back to `Normal` (a warning is logged).

If two files resolve to the same difficulty, only the one that sorts first is used and the other is skipped with a warning. Earlier conversion results (`.txt`) that no longer have a matching BMS are cleaned up automatically. However, for a difficulty whose BMS still exists but failed to convert in this run (exception, 0 notes), the previous `.txt` is kept rather than deleted.

---

## ⚡ Encoding · stability · performance

- **Automatic encoding detection:** UTF-8/UTF-16/UTF-32 BOMs and valid UTF-8 (Korean/Unicode titles and artists) are recognized first (exception-free byte check, with macOS NFD Hangul/accents normalized to NFC), and otherwise decoded via Windows `MultiByteToWideChar` choosing between Shift-JIS and CP949 based on content (.NET code-page fallback on non-Windows).
- **Robust parsing and exception isolation:** parsing is fast with a zero-Regex scanner, and invalid `#BPM`/`#STOP`/`02` time signature changes (`Infinity`, `NaN`, negative, 0), broken `03` hexadecimal BPM tokens, and `#WAV` paths containing quotes or special characters are handled safely without aborting the whole song. When a song folder contains several BMS files, the remaining charts keep converting even if one fails or a file is locked.
- **Precise handling of duplicate lines, BPM changes and STOP:** when several lines arrive for the same measure and channel, they are merged on an LCM grid instead of overwriting each other; notes placed at the start of a STOP keep their pre-stop time; and conversion is fast thanks to a flat array + O(log N) binary search.
- **Fast reruns and atomic writes:** audio, cover and BGA copies are skipped when size and modification time are the same; BMS files are likewise reconverted only when changed, via `.hwa-cache`, and the cache is not rewritten when nothing changed. The output `.txt` and `.hwa-cache` are first written to a temporary file (`.tmp`) and then swapped in, to prevent file corruption on abnormal termination.
- **Update resilience:** `Patches.cs` and `Main.cs` use `[HarmonyPrepare]`/`[HarmonyTargetMethod]` and reflection-based candidate name lookup, so even if signatures change in a game update, they leave a diagnostic warning and keep working safely instead of crashing. The mod DLL does not reference the game code (`Assembly-CSharp`) at compile time, and it finds game classes again by name even if they move to a different namespace.
- **Note:** the CLI (`BmsToUnbeatable`) shares the same conversion core as the mod (`ChartConversion`, `BmsParser`, `BmsTiming`, `UnbeatableExporter`), so it supports holds, channel 18 flips, variable `#WAV` cell width and Shift-JIS encoding in exactly the same way.
