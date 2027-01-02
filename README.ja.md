[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> この文書は韓国語 README の翻訳です。

# UNBEATABLE Custom BMS Loader & Converter

リズムゲーム **UNBEATABLE**（by D-CELL GAMES）で、BMS 形式（`.bms`、`.bme`、`.bml`）のカスタム譜面を変換してプレイできるようにする MelonLoader MOD と、独立した CLI 変換ツールです。

---

## 📦 必要環境

- **MelonLoader MOD:** **UNBEATABLE**（Steam / Unity Mono ビルド）+ **MelonLoader `0.7.x`** 以降のインストールが必要です
- **CLI（`BmsToUnbeatable`）/ テスト:** .NET SDK（`net10.0` / `net8.0`）

---

## 🚀 主な機能

- **BMS の自動変換と注入（MelonLoader MOD）**
  - ゲーム起動時に `<GameRoot>/hwa/<曲名>/` フォルダ内の BMS 譜面と音源（`music.*`、`bgm.*`、`song.*`、`audio.*` を優先）を探します。
  - UNBEATABLE のカスタム楽曲形式（`CustomSongs`）に自動変換し、`%UserProfile%\AppData\LocalLow\D-CELL GAMES\UNBEATABLE\CustomSongs` に保存・読み込みします。
  - **差分変換キャッシュ（`.hwa-cache`）:** BMS ファイルのサイズ・更新日時・音源ファイル名が変わっていない譜面は、再実行時に再びパース・保存しません。
  - **孤立した楽曲の自動整理:** `hwa/<曲>` フォルダを削除すると、次回の実行時に `CustomSongs/<曲>` の変換済みコピーも整理され、選曲画面から消えます。MOD が作成したフォルダ（`.hwa-cache` があるフォルダ）の中で、MOD が管理するファイル（`.txt` 譜面、音源、`cover.png`/`video.*`）だけを削除し、ユーザーが入れた他のファイルがあればフォルダは残します。`UserData/MelonPreferences.cfg` の `[UNBEATABLE_Custom_Mode]` → `PruneOrphanedSongs = false` で無効にできます。
- **Harmony パッチの適用（`-customsongs` 引数は不要）**
  - `ArcadeSongDatabase.Awake` の開始時に `_loadCustomSongs` を有効にするため、Steam の起動オプションに `-customsongs` を入れなくても、`Custom songs` カテゴリが 1 回の DB 読み込みパスで有効になります。
- **収録曲とコンテンツの自動アンロック（`UnlockAll` 設定に対応）**
  - デフォルトで、読み込まれた基本収録曲、デラックスエディションの楽曲、難易度、メニューパレット、リズムシーンを自動でアンロックします。
  - `UserData/MelonPreferences.cfg` の `[UNBEATABLE_Custom_Mode]` → `UnlockAll = true / false` でオン・オフできます。（ディスクに `.dlc` がない未所持の DLC はアンロックできません。）
- **無人チェック（`SmokeTest` 設定、デフォルトはオフ）**
  - `UserData/MelonPreferences.cfg` の `[UNBEATABLE_Custom_Mode]` → `SmokeTest = true` に変更してゲームを起動すると、MOD が無音のまま変換済みの楽曲 1 曲を自動でプレイし、`MelonLoader/Latest.log` に `[SmokeTest] PASS` または `FAIL` を残してメニューに戻ります（約 1 分）。ゲームのアップデート後も MOD が動作するか確認するときに使います。確認が終わったら `false` に戻してください。
  - 設定項目は、MOD を入れてゲームを一度正常終了すると作成されます。まだない場合は、`[UNBEATABLE_Custom_Mode]` と `SmokeTest = true` の 2 行を直接追記しても構いません。
  - 曲を最後までプレイしないためスコアは残りません。起動回数とプレイ時間は通常起動時と同様に記録されます。
- **BGA とカバー画像の連携・整理**
  - `cover.png`（ない場合は BMS ヘッダーの `#STAGEFILE` の `.png` に自動フォールバック）、`video.mp4`、`video.webm` があれば一緒にコピーされ、元のフォルダから削除されたり別の音源に差し替えられたりすると、`CustomSongs` 側の古いファイルも自動で整理されます。
- **独立型 CLI 変換プログラム（`BmsToUnbeatable`）**
  - MelonLoader MOD がなくても、コマンドプロンプト（CMD）から個別の BMS 譜面を `CustomSongs` フォルダへ変換できます。

---

## 🛠️ BMS 譜面の作成とマッピング仕様

BMS 譜面を作成するときは、以下のチャンネルマッピングと `#WAV` の命名規則に従ってください。従っていないと正しく変換されません。

### 1. チャンネルマッピング（Lanes）

| チャンネル（Channel） | 方向（Side） | 高さ（Height） | ゲーム内の位置 |
| :--- | :--- | :--- | :--- |
| **`16`** | Right（右） | Top（上段） | 右上のライン |
| **`11`** | Right（右） | Mid（中段） | 右中央のライン |
| **`12`** | Right（右） | Low（下段） | 右下のライン |
| **`13`** | Left（左） | Top（上段） | 左上のライン |
| **`14`** | Left（左） | Mid（中段） | 左中央のライン |
| **`15`** | Left（左） | Low（下段） | 左下のライン |
| **`18`** | - | - | カメラの向きの切り替えと演出イベント（下記参照） |

> [!NOTE]
> **チャンネル 18（向き切り替えイベント）**
> - `#WAVxxx` のファイル名が **`Flip`** の場合: キャラクターの実際の向きが切り替わります。（プレイヤーサイドが実際に変わります）
> - `#WAVxxx` のファイル名が **`Nothing`** の場合: カメラは中央に揃いますが、キャラクターのプレイ方向（サイド）は切り替わりません。

---

### 2. WAV ファイル名によるノーツタイプのエンコード

`#RANDOM`/`#IF`・`#SWITCH` の分岐がある BMS は 1 番の分岐（`#SETRANDOM n`・`#SETSWITCH n` なら n 番）だけを読みます。毎回同じ譜面になります。

BMS 内で `#WAVxx` を定義するとき、オーディオファイル名（拡張子を除く）を以下で定義された名前にすることで、ノーツの種類を表します。ロングノーツの終点は **`" end"`** または **`"_end"`** の接尾辞（大文字・小文字を区別しない。例: `Hold_end.wav`、`Hold end.wav`）に対応しています。

| ファイル名キーワード | ノーツタイプ | 説明 |
| :--- | :--- | :--- |
| **`Default`** | 通常ノーツ | 基本の打撃用単ノーツ |
| **`Dodge`** | 回避ノーツ | ホイッスル／回避ギミックのノーツ |
| **`Setpiece`** | フィニッシュノーツ | セットピース（強打撃）ノーツ |
| **`Hold`** | ホールドノーツ | ロングノーツの始点と終点（同じレーンでペアとして接続、`end > start`） |
| **`Double`** | ダブルホールドノーツ | ダブルロングノーツ |
| **`Spam`** | 連打ノーツ | 連打型ノーツ（Mid ライン専用） |
| **`Freestyle`** | フリースタイルノーツ | フリースタイルノーツ（Mid ライン専用） |
| **`Nothing`** | 演出専用ノーツ | Mid ライン専用のホイッスル演出ノーツ（チャンネル 18 ではカメラの中央揃え） |
| **`Brawl`** | ブロウルノーツ | ブロウル判定ノーツ |

---

## 💻 使い方

### 1. MelonLoader MOD の使い方

1. ゲームに MelonLoader `0.7.x` 以降をインストールし、`UNBEATABLE custom mode.dll` ファイルをゲームルートの `Mods` フォルダに入れます。
2. ゲームのルートディレクトリに **`hwa`** フォルダを作成します。
3. `hwa` フォルダの下に楽曲ごとのサブフォルダを作り、次のようにリソースを配置します:
   ```text
   hwa/
     └── 曲フォルダ名/
           ├── chart.bms (または .bme, .bml)
           ├── music.ogg (または bgm/song/audio + .ogg/.mp3/.wav)
           ├── cover.png (楽曲のカバー画像 - 任意)
           └── video.mp4 (または video.webm 背景動画 BGA - 任意)
   ```
4. ゲームを起動すると、ログの出力とともに変換と読み込みが自動で完了します。

---

### 2. CLI 変換ツール（`BmsToUnbeatable`）の使い方

```bash
BmsToUnbeatable <chart.bms> <audioFile> <songFolderName> [--out <CustomSongsRoot>] [--difficulty Hard|auto] [--creator name]
BmsToUnbeatable --help | --version
```

- **必須引数:**
  - `<chart.bms>`: 元の BMS ファイルのパス。
  - `<audioFile>`: 譜面に使用する音源ファイル全体のパス。
  - `<songFolderName>`: 作成されるゲーム内カスタム楽曲フォルダの名前（パス区切り文字／`..` は使用不可）。
- **任意引数:**
  - `--out`: カスタム楽曲のルートディレクトリを変更します。（デフォルト: `%UserProfile%\AppData\LocalLow\D-CELL GAMES\UNBEATABLE\CustomSongs`）
  - `--difficulty`: 変換時の難易度名を設定します。（`Beginner`、`Easy`、`Normal`、`Hard`、`UNBEATABLE`/`Expert`、`Star`、またはファイル名から自動推定する `auto`。リストにない名前は警告のうえそのまま使いますが、パス区切り文字やファイル名に使えない文字が含まれていれば拒否します。ゲームは `.txt` ファイル名に含まれる最初の難易度名で譜面を分類するため、`MyHard` は `Hard` として読まれ、難易度名が 1 つもない場合は何も表示されずに除外されます。）
  - `--creator`: カスタマイザー名を設定します。（指定しない場合は BMS の Artist が適用されます）

---

## 🎚️ 難易度の決定ルール（MOD）

`hwa/<曲>/` 内の BMS はすべて変換され、ファイル名によって難易度が決まります。

1. **単語境界で区切られた難易度名を優先:** `song Hard 2026.bms` → `Hard`、`song_Expert.bms` → `UNBEATABLE`（`Beginner`、`Easy`、`Normal`、`Hard`、`UNBEATABLE`/`Expert`、`Star` に対応。`stargazer` のような単語の一部には誤マッチしません）
2. **ファイル名末尾の数字:** `hwa2.bms` → 2 番目の難易度（`1=Beginner, 2=Easy, 3=Normal, 4=Hard, 5=UNBEATABLE, 6=Star`）
3. **フォールバック:** どちらにも該当しない場合は `Normal` にフォールバックします（警告ログを出力）。

同じ難易度と解釈されるファイルが 2 つある場合は、先にソートされた方だけが使われ、残りは警告とともにスキップされます。対応する BMS がなくなった以前の変換結果（`.txt`）は自動で整理されます。ただし、BMS は存在するのに今回の実行で変換に失敗した（例外・0 ノーツ）難易度は、以前の `.txt` を削除せずに残します。

---

## ⚡ エンコーディング・安定性・パフォーマンス

- **エンコーディングの自動検出:** UTF-8/UTF-16/UTF-32 BOM および有効な UTF-8（韓国語／Unicode のタイトル・アーティスト）を先に認識し（例外を出さないバイト検査、macOS の NFD は NFC に正規化）、該当しない場合は Windows の `MultiByteToWideChar` で内容に応じて Shift-JIS / CP949 から自動選択してデコードします（非 Windows 環境では .NET コードページにフォールバック）。
- **堅牢なパースと例外の分離:** Regex を使わないスキャナーで高速にパースし、不正な `#BPM`/`#STOP`/`02` 拍子変化（`Infinity`、`NaN`、負数、0）や壊れた `03` の 16 進 BPM トークン、引用符や特殊文字を含む `#WAV` パスも、楽曲全体を止めることなく安全に処理します。1 つの楽曲フォルダに複数の BMS がある場合、1 つが失敗したりロックされたファイルがあったりしても、残りの譜面は変換を続けます。
- **重複ライン・BPM 変化・STOP の精密な処理:** 同じ小節・チャンネルに複数の行がある場合は上書きせず LCM グリッドでマージし、STOP の停止区間の開始点に置かれたノーツは停止前の時刻を保ちます。また、フラット配列 + O(log N) の二分探索で高速に変換します。
- **高速な再実行とアトミックな書き込み:** 音源・カバー・BGA はサイズと更新日時が同じであればコピーをスキップし、BMS も `.hwa-cache` によって変更分だけを再変換し、変更がなければキャッシュの再書き込みも省略します。出力の `.txt` と `.hwa-cache` は一時ファイル（`.tmp`）に先に書き込んでから置き換えるため、異常終了時のファイル破損を防ぎます。
- **アップデートへの耐性:** `Patches.cs` と `Main.cs` は `[HarmonyPrepare]`/`[HarmonyTargetMethod]` とリフレクションによる候補名の探索を使うため、ゲームのアップデートでシグネチャが変わってもクラッシュせず、診断用の警告を残して安全に動作します。MOD の DLL はゲームコード（`Assembly-CSharp`）をコンパイル時に参照せず、ゲームのクラスが別の名前空間に移っても名前で探し直します。
- **参考:** CLI（`BmsToUnbeatable`）は MOD と同じ変換コア（`ChartConversion`、`BmsParser`、`BmsTiming`、`UnbeatableExporter`）を共有しているため、ホールド・チャンネル 18 のフリップ・可変長の `#WAV` セル幅・Shift-JIS エンコーディングをすべて同じように扱えます。
