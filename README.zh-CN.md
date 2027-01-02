[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> 本文是韩文 README 的翻译。

# UNBEATABLE Custom BMS Loader & Converter

这是一个 MelonLoader 模组及独立的 CLI 转换工具，用于在节奏游戏 **UNBEATABLE**（by D-CELL GAMES）中转换并游玩 BMS 格式（`.bms`、`.bme`、`.bml`）的自制谱面。

---

## 📦 环境要求

- **MelonLoader 模组：** 需要安装 **UNBEATABLE**（Steam / Unity Mono 构建）+ **MelonLoader `0.7.x`** 或更高版本
- **CLI（`BmsToUnbeatable`）/ 测试：** .NET SDK（`net10.0` / `net8.0`）

---

## 🚀 主要功能

- **自动转换并注入 BMS（MelonLoader 模组）**
  - 游戏启动时，扫描 `<GameRoot>/hwa/<曲名>/` 文件夹中的 BMS 谱面和音频（优先 `music.*`、`bgm.*`、`song.*`、`audio.*`）。
  - 自动转换为 UNBEATABLE 自定义歌曲格式（`CustomSongs`），并保存到 `%UserProfile%\AppData\LocalLow\D-CELL GAMES\UNBEATABLE\CustomSongs` 后加载。
  - **增量转换缓存（`.hwa-cache`）：** BMS 文件大小、修改时间和音频文件名都没有变化的谱面，在再次运行时不会重新解析和保存。
  - **自动清理孤立曲目：** 删除 `hwa/<曲目>` 文件夹后，下次运行时 `CustomSongs/<曲目>` 中的转换副本也会被清理，并从选曲界面中消失。只会在模组创建的文件夹（含有 `.hwa-cache` 的文件夹）中删除模组管理的文件（`.txt` 谱面、音频、`cover.png`/`video.*`）；如果文件夹中有用户放入的其他文件，则保留该文件夹。可以通过 `UserData/MelonPreferences.cfg` 中的 `[UNBEATABLE_Custom_Mode]` → `PruneOrphanedSongs = false` 关闭此功能。
- **应用 Harmony 补丁（无需 `-customsongs` 参数）**
  - 在进入 `ArcadeSongDatabase.Awake` 时启用 `_loadCustomSongs`，因此即使不在 Steam 启动选项中加入 `-customsongs`，`Custom songs` 分类也会在一次数据库加载过程中启用。
- **自动解锁收录曲目及内容（支持 `UnlockAll` 设置）**
  - 默认会自动解锁已加载的基础收录曲目、豪华版曲目、难度、菜单配色和节奏场景。
  - 可以通过 `UserData/MelonPreferences.cfg` 中的 `[UNBEATABLE_Custom_Mode]` → `UnlockAll = true / false` 开启或关闭。（磁盘上没有 `.dlc` 的未拥有 DLC 无法解锁。）
- **无人值守自检（`SmokeTest` 设置，默认关闭）**
  - 将 `UserData/MelonPreferences.cfg` 中的 `[UNBEATABLE_Custom_Mode]` → `SmokeTest = true` 后启动游戏，模组会静音自动游玩一首已转换的曲目，在 `MelonLoader/Latest.log` 中记录 `[SmokeTest] PASS` 或 `FAIL` 后返回菜单（约 1 分钟）。用于在游戏更新后检查模组是否仍然正常。检查结束后请改回 `false`。
  - 安装模组并正常退出一次游戏后会自动生成该配置项；若尚未生成，也可以手动添加 `[UNBEATABLE_Custom_Mode]` 与 `SmokeTest = true` 两行。
  - 不会打完整首曲目，因此不会保存分数；启动次数和游玩时间会像平时启动游戏一样正常记录。
- **BGA 与封面图的关联和清理**
  - 如果存在 `cover.png`（缺失时自动回退到 BMS 头部 `#STAGEFILE` 指定的 `.png`）、`video.mp4`、`video.webm`，会一并复制；当它们从源文件夹中删除或被替换为其他音频时，`CustomSongs` 一侧的旧版本文件也会被自动清理。
- **独立 CLI 转换程序（`BmsToUnbeatable`）**
  - 即使没有 MelonLoader 模组，也可以在命令提示符（CMD）中将单个 BMS 谱面转换到 `CustomSongs` 文件夹。

---

## 🛠️ BMS 谱面编写与映射规范

编写 BMS 谱面时，必须遵守下面的通道映射和 `#WAV` 命名规则，才能正常转换。

### 1. 通道映射（Lanes）

| 通道（Channel） | 方向（Side） | 高度（Height） | 游戏内位置 |
| :--- | :--- | :--- | :--- |
| **`16`** | Right（右侧） | Top（上层） | 右侧上方线路 |
| **`11`** | Right（右侧） | Mid（中层） | 右侧中间线路 |
| **`12`** | Right（右侧） | Low（下层） | 右侧下方线路 |
| **`13`** | Left（左侧） | Top（上层） | 左侧上方线路 |
| **`14`** | Left（左侧） | Mid（中层） | 左侧中间线路 |
| **`15`** | Left（左侧） | Low（下层） | 左侧下方线路 |
| **`18`** | - | - | 镜头方向切换及演出事件（见下文） |

> [!NOTE]
> **通道 18（方向切换事件）**
> - `#WAVxxx` 文件名为 **`Flip`** 时：角色的实际方向会切换。（玩家所在侧实际发生改变）
> - `#WAVxxx` 文件名为 **`Nothing`** 时：镜头会居中对齐，但角色的游玩方向（所在侧）不会切换。

---

### 2. 通过 WAV 文件名编码音符类型

对于含有 `#RANDOM`/`#IF`、`#SWITCH` 分支的 BMS，只读取第 1 个分支（`#SETRANDOM n`、`#SETSWITCH n` 时为第 n 个），因此每次都是同一份谱面。

在 BMS 中定义 `#WAVxx` 时，将音频文件名（不含扩展名）指定为下表中定义的名称，以表示音符类型。长条的结尾支持 **`" end"`** 或 **`"_end"`** 后缀（不区分大小写，例如 `Hold_end.wav`、`Hold end.wav`）。

| 文件名关键字 | 音符类型 | 说明 |
| :--- | :--- | :--- |
| **`Default`** | 普通音符 | 基础打击单键 |
| **`Dodge`** | 闪避音符 | 哨声/闪避机制音符 |
| **`Setpiece`** | 终结音符 | Setpiece（强力打击）音符 |
| **`Hold`** | 长按音符 | 长条的开始和结束（在同一轨道上成对连接，`end > start`） |
| **`Double`** | 双长按音符 | 双长条 |
| **`Spam`** | 连打音符 | 连打型音符（仅限 Mid 线路） |
| **`Freestyle`** | 自由发挥音符 | Freestyle 音符（仅限 Mid 线路） |
| **`Nothing`** | 纯演出音符 | 仅限 Mid 线路的哨声演出音符（在通道 18 中为镜头居中对齐） |
| **`Brawl`** | 格斗音符 | Brawl 判定音符 |

---

## 💻 使用方法

### 1. MelonLoader 模组的使用方法

1. 在游戏中安装 MelonLoader `0.7.x` 或更高版本，然后将 `UNBEATABLE custom mode.dll` 文件放入游戏根目录的 `Mods` 文件夹。
2. 在游戏根目录中创建 **`hwa`** 文件夹。
3. 在 `hwa` 文件夹下为每首曲目创建子文件夹，并按如下方式放置资源：
   ```text
   hwa/
     └── 曲目文件夹名/
           ├── chart.bms (或 .bme, .bml)
           ├── music.ogg (或 bgm/song/audio + .ogg/.mp3/.wav)
           ├── cover.png (曲目封面图 - 可选)
           └── video.mp4 (或 video.webm 背景视频 BGA - 可选)
   ```
4. 启动游戏后，转换和加载会自动完成，并输出日志。

---

### 2. CLI 转换器（`BmsToUnbeatable`）的使用方法

```bash
BmsToUnbeatable <chart.bms> <audioFile> <songFolderName> [--out <CustomSongsRoot>] [--difficulty Hard|auto] [--creator name]
BmsToUnbeatable --help | --version
```

- **必需参数：**
  - `<chart.bms>`：源 BMS 文件的路径。
  - `<audioFile>`：谱面所用完整音频文件的路径。
  - `<songFolderName>`：要生成的游戏内自定义歌曲文件夹名称（不可包含路径分隔符/`..`）。
- **可选参数：**
  - `--out`：重新指定自定义歌曲根目录。（默认值：`%UserProfile%\AppData\LocalLow\D-CELL GAMES\UNBEATABLE\CustomSongs`）
  - `--difficulty`：设置转换时使用的难度名称。（`Beginner`、`Easy`、`Normal`、`Hard`、`UNBEATABLE`/`Expert`、`Star`，或根据文件名自动推断的 `auto`。列表以外的名称会在警告后照原样使用，但如果包含路径分隔符或文件名禁用字符则会被拒绝。游戏按 `.txt` 文件名中出现的第一个难度名称对谱面分类，因此 `MyHard` 会被识别为 `Hard`；如果一个难度名称都没有，该谱面会被静默忽略。）
  - `--creator`：设置谱面作者名称。（未指定时使用 BMS 中的 Artist）

---

## 🎚️ 难度判定规则（模组）

`hwa/<曲目>/` 中的 BMS 会全部被转换，并根据文件名确定难度。

1. **优先使用以单词边界分隔的难度名称：** `song Hard 2026.bms` → `Hard`，`song_Expert.bms` → `UNBEATABLE`（支持 `Beginner`、`Easy`、`Normal`、`Hard`、`UNBEATABLE`/`Expert`、`Star`；不会误匹配 `stargazer` 这类单词的一部分）
2. **文件名末尾的数字：** `hwa2.bms` → 第 2 个难度（`1=Beginner, 2=Easy, 3=Normal, 4=Hard, 5=UNBEATABLE, 6=Star`）
3. **回退：** 两者都不适用时回退为 `Normal`（输出警告日志）。

如果有两个文件被解析为同一难度，只使用排序靠前的那个，其余的会在警告后跳过。已经没有对应 BMS 的旧转换结果（`.txt`）会被自动清理。但是，对于 BMS 仍然存在、而本次运行中转换失败（异常、0 个音符）的难度，会保留之前的 `.txt` 而不删除。

---

## ⚡ 编码 · 稳定性 · 性能

- **自动检测编码：** 优先识别 UTF-8/UTF-16/UTF-32 BOM 以及有效的 UTF-8（韩文/Unicode 标题和艺术家，无异常字节检查，并将 macOS NFD 归一化为 NFC）；否则通过 Windows `MultiByteToWideChar` 根据内容在 Shift-JIS / CP949 之间自动选择解码（非 Windows 环境回退到 .NET 代码页）。
- **健壮的解析与异常隔离：** 使用零正则（zero-Regex）扫描器高速解析；无效的 `#BPM`/`#STOP`/`02` 变拍（`Infinity`、`NaN`、负数、0）、损坏的 `03` 十六进制 BPM 标记，以及包含引号或特殊字符的 `#WAV` 路径，都会被安全处理，而不会中断整首曲目。当一个曲目文件夹中有多个 BMS 时，即使其中一个失败或有文件被锁定，其余谱面也会继续转换。
- **精确处理重复行、变速和 STOP：** 同一小节、同一通道中出现多行时，不会互相覆盖，而是按 LCM 网格合并；位于 STOP 停顿区间起点的音符会保持停顿前的时刻；并通过平面数组 + O(log N) 二分查找实现高速转换。
- **快速重新运行与原子写入：** 音频、封面和 BGA 在大小和修改时间相同时会跳过复制；BMS 同样通过 `.hwa-cache` 只重新转换有变化的部分，没有变化时也不会重写缓存。输出的 `.txt` 和 `.hwa-cache` 会先写入临时文件（`.tmp`）再替换，以防止异常退出时文件损坏。
- **更新耐受性：** `Patches.cs` 和 `Main.cs` 通过 `[HarmonyPrepare]`/`[HarmonyTargetMethod]` 以及基于反射的候选名称查找，即使游戏更新导致签名变化，也不会崩溃，而是留下诊断警告并安全运行。模组 DLL 在编译时不引用游戏代码（`Assembly-CSharp`），即使游戏类被移到其他命名空间，也会按名称重新查找。
- **参考：** CLI（`BmsToUnbeatable`）与模组共享同一套转换核心（`ChartConversion`、`BmsParser`、`BmsTiming`、`UnbeatableExporter`），因此对长按、通道 18 翻转、可变 `#WAV` 单元宽度和 Shift-JIS 编码的支持完全相同。
