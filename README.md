[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

# UNBEATABLE Custom BMS Loader & Converter

리듬 게임 **UNBEATABLE** (by D-CELL GAMES)에서 BMS 포맷(`.bms`, `.bme`, `.bml`)의 커스텀 채보를 변환하고 플레이할 수 있도록 지원하는 MelonLoader 모드 및 독립형 CLI 변환 툴입니다.

---

## 📦 사전 요구 사항

- **MelonLoader 모드:** **UNBEATABLE** (Steam / Unity Mono 빌드) + **MelonLoader `0.7.x`** 이상 설치 필요
- **CLI (`BmsToUnbeatable`) / 테스트:** .NET SDK (`net10.0` / `net8.0`)

---

## 🚀 주요 기능

- **자동 BMS 변환 및 주입 (MelonLoader 모드)**
  - 게임 실행 시 `<GameRoot>/hwa/<곡이름>/` 폴더 내의 BMS 채보와 음원(`music.*`, `bgm.*`, `song.*`, `audio.*` 우선)을 탐색합니다.
  - UNBEATABLE 커스텀 곡 규격(`CustomSongs`)으로 자동 변환해 `%UserProfile%\AppData\LocalLow\D-CELL GAMES\UNBEATABLE\CustomSongs`에 저장·로드합니다.
  - **증분 변환 캐시(`.hwa-cache`):** BMS 파일 크기·수정 시각·음원 파일명이 바뀌지 않은 채보는 재실행 시 다시 파싱/저장하지 않습니다.
  - **고아 곡 자동 정리:** `hwa/<곡>` 폴더를 지우면 다음 실행 때 `CustomSongs/<곡>`의 변환 사본도 정리되어 곡 선택 화면에서 사라집니다. 모드가 만든 폴더(`.hwa-cache`가 있는 폴더)에서 모드가 관리하는 파일(`.txt` 차트, 음원, `cover.png`/`video.*`)만 지우며, 사용자가 넣은 다른 파일이 있으면 폴더는 남깁니다. `UserData/MelonPreferences.cfg`의 `[UNBEATABLE_Custom_Mode]` → `PruneOrphanedSongs = false`로 끌 수 있습니다.
- **Harmony 패치 적용 (`-customsongs` 인수 불필요)**
  - `ArcadeSongDatabase.Awake` 진입 시 `_loadCustomSongs`를 활성화해 스팀 실행 옵션에 `-customsongs`를 넣지 않아도 `Custom songs` 카테고리가 한 번의 DB 로드 패스로 활성화됩니다.
- **수록곡 및 컨텐츠 자동 해금 (`UnlockAll` 설정 지원)**
  - 기본값으로 로드된 기본 수록곡, 디럭스 에디션 곡, 난이도, 메뉴 팔레트, 리듬 씬을 자동 해금합니다.
  - `UserData/MelonPreferences.cfg`의 `[UNBEATABLE_Custom_Mode]` → `UnlockAll = true / false`로 켜고 끌 수 있습니다. (디스크에 `.dlc`가 없는 미보유 DLC는 해금할 수 없습니다.)
- **무인 점검 (`SmokeTest` 설정, 기본 꺼짐)**
  - `UserData/MelonPreferences.cfg`의 `[UNBEATABLE_Custom_Mode]` → `SmokeTest = true`로 바꾸고 게임을 켜면, 모드가 소리 없이 변환된 곡 하나를 스스로 플레이해 보고 `MelonLoader/Latest.log`에 `[SmokeTest] PASS` 또는 `FAIL`을 남긴 뒤 메뉴로 돌아갑니다(약 1분). 게임이 업데이트된 뒤 모드가 여전히 되는지 볼 때 씁니다. 다 보았으면 `false`로 되돌리세요.
  - 설정 항목은 모드를 넣고 게임을 한 번 정상 종료하면 생깁니다. 아직 없으면 절 이름(`[UNBEATABLE_Custom_Mode]`)과 `SmokeTest = true` 두 줄을 직접 적어도 됩니다.
  - 곡을 끝까지 치지 않아 점수는 남지 않습니다. 실행 횟수와 플레이 시간은 평소에 게임을 켤 때처럼 기록됩니다.
- **BGA 및 커버 이미지 연동·정리**
  - `cover.png`(없으면 BMS 헤더의 `#STAGEFILE` `.png` 자동 폴백), `video.mp4`, `video.webm`이 있으면 함께 복사되며, 원본 폴더에서 삭제되거나 다른 음원으로 교체되면 `CustomSongs` 쪽 구버전 파일도 자동 정리됩니다.
- **독립형 CLI 변환 프로그램 (`BmsToUnbeatable`)**
  - MelonLoader 모드 없이도 명령 프롬프트(CMD)에서 개별 BMS 채보를 `CustomSongs` 폴더로 변환할 수 있습니다.

---

## 🛠️ BMS 채보 작성 및 매핑 사양

BMS 채보 작성 시 아래의 채널 매핑 및 `#WAV` 명명 규칙을 준수해야 정상적으로 변환됩니다.

### 1. 채널 매핑 (Lanes)

| 채널 (Channel) | 방향 (Side) | 높이 (Height) | 게임 내 위치 |
| :--- | :--- | :--- | :--- |
| **`16`** | Right (우측) | Top (상단) | 우측 위쪽 라인 |
| **`11`** | Right (우측) | Mid (중단) | 우측 중간 라인 |
| **`12`** | Right (우측) | Low (하단) | 우측 아래쪽 라인 |
| **`13`** | Left (좌측) | Top (상단) | 좌측 위쪽 라인 |
| **`14`** | Left (좌측) | Mid (중단) | 좌측 중간 라인 |
| **`15`** | Left (좌측) | Low (하단) | 좌측 아래쪽 라인 |
| **`18`** | - | - | 카메라 방향 전환 및 연출 이벤트 (아래 참고) |

> [!NOTE]
> **채널 18 (방향 전환 이벤트)**
> - `#WAVxxx` 파일명이 **`Flip`** 인 경우: 캐릭터의 실제 방향이 전환됩니다. (플레이어 사이드가 실제로 변경됨)
> - `#WAVxxx` 파일명이 **`Nothing`** 인 경우: 카메라가 중앙으로 정렬되지만, 캐릭터의 플레이 방향(사이드)은 전환되지 않습니다.

---

### 2. WAV 파일명을 통한 노트 타입 인코딩

`#RANDOM`/`#IF`·`#SWITCH` 분기가 있는 BMS는 1번 분기(`#SETRANDOM n`·`#SETSWITCH n`이면 n번)만 읽습니다. 매번 같은 차트가 나옵니다.

BMS 내의 `#WAVxx` 정의 시 오디오 파일명(확장자 제외)을 아래 정의된 이름으로 지정하여 노트 종류를 나타냅니다. 롱노트 끝은 **`" end"`** 또는 **`"_end"`** 접미사(대소문자 무관, 예: `Hold_end.wav`, `Hold end.wav`)를 지원합니다.

| 파일명 키워드 | 노트 타입 | 설명 |
| :--- | :--- | :--- |
| **`Default`** | 일반 노트 | 기본 타격 단일 노트 |
| **`Dodge`** | 회피 노트 | 휘슬/회피 기믹 노트 |
| **`Setpiece`** | 피니시 노트 | 세트피스(강한 타격) 노트 |
| **`Hold`** | 홀드 노트 | 롱노트 시작 및 끝 (동일 레인에서 쌍으로 연결, `end > start`) |
| **`Double`** | 더블 홀드 노트 | 더블 롱노트 |
| **`Spam`** | 연타 노트 | 연타형 노트 (Mid 라인 전용) |
| **`Freestyle`** | 프리스타일 노트 | 프리스타일 노트 (Mid 라인 전용) |
| **`Nothing`** | 연출 전용 노트 | Mid 라인 전용 휘슬 연출 노트 (채널 18에서는 카메라 중앙 정렬) |
| **`Brawl`** | 브롤 노트 | 브롤 판정 노트 |

---

## 💻 사용 방법

### 1. MelonLoader 모드 사용법

1. 게임에 MelonLoader `0.7.x` 이상을 설치하고, `UNBEATABLE custom mode.dll` 파일을 게임 루트의 `Mods` 폴더에 넣습니다.
2. 게임 루트 디렉토리에 **`hwa`** 폴더를 생성합니다.
3. `hwa` 폴더 아래에 곡별로 하위 폴더를 만들고, 다음과 같이 리소스를 배치합니다:
   ```text
   hwa/
     └── 곡폴더이름/
           ├── chart.bms (또는 .bme, .bml)
           ├── music.ogg (또는 bgm/song/audio + .ogg/.mp3/.wav)
           ├── cover.png (곡 커버 이미지 - 선택사항)
           └── video.mp4 (또는 video.webm 배경 동영상 BGA - 선택사항)
   ```
4. 게임을 실행하면 로그와 함께 변환 및 로딩이 자동으로 완료됩니다.

---

### 2. CLI 변환기 (`BmsToUnbeatable`) 사용법

```bash
BmsToUnbeatable <chart.bms> <audioFile> <songFolderName> [--out <CustomSongsRoot>] [--difficulty Hard|auto] [--creator name]
BmsToUnbeatable --help | --version
```

- **필수 인수:**
  - `<chart.bms>`: 원본 BMS 파일의 경로.
  - `<audioFile>`: 채보에 사용할 전체 음원 파일의 경로.
  - `<songFolderName>`: 생성될 게임 내 커스텀 곡 폴더 이름 (경로 구분자/`..` 불가).
- **선택 인수:**
  - `--out`: 커스텀 곡 루트 디렉토리를 재지정합니다. (기본값: `%UserProfile%\AppData\LocalLow\D-CELL GAMES\UNBEATABLE\CustomSongs`)
  - `--difficulty`: 변환 시 난이도 이름을 설정합니다. (`Beginner`, `Easy`, `Normal`, `Hard`, `UNBEATABLE`/`Expert`, `Star`, 또는 파일명 자동 추론 `auto`. 목록 밖 이름은 경고 후 그대로 쓰되, 경로 구분자·파일명 금지 문자가 들어가면 거부합니다. 게임은 `.txt` 파일 이름에 들어 있는 첫 난이도 이름으로 차트를 분류하므로 `MyHard`는 `Hard`로 읽히고, 난이도 이름이 하나도 없으면 조용히 빠집니다.)
  - `--creator`: 커스터마이저 이름을 설정합니다. (지정하지 않을 경우 BMS의 Artist가 적용됨)

---

## 🎚️ 난이도 결정 규칙 (모드)

`hwa/<곡>/` 안의 BMS는 전부 변환되며, 파일명으로 난이도가 정해집니다.

1. **단어 경계로 구분된 난이도 이름 우선:** `song Hard 2026.bms` → `Hard`, `song_Expert.bms` → `UNBEATABLE` (`Beginner`, `Easy`, `Normal`, `Hard`, `UNBEATABLE`/`Expert`, `Star` 지원. `stargazer` 같은 단어 일부는 오매칭하지 않음)
2. **파일명 끝 숫자:** `hwa2.bms` → 2번째 난이도 (`1=Beginner, 2=Easy, 3=Normal, 4=Hard, 5=UNBEATABLE, 6=Star`)
3. **폴백:** 둘 다 해당 없으면 `Normal`로 폴백(경고 로그 출력).

같은 난이도로 해석되는 파일이 둘이면 먼저 정렬된 쪽만 사용되고 나머지는 경고와 함께 건너뜁니다. 더 이상 대응하는 BMS가 없는 이전 변환 결과(`.txt`)는 자동 정리됩니다. 단, BMS가 있는데 이번 실행에서 변환에 실패(예외·0노트)한 난이도는 이전 `.txt`를 지우지 않고 유지합니다.

---

## ⚡ 인코딩 · 안정성 · 성능

- **인코딩 자동 감지:** UTF-8/UTF-16/UTF-32 BOM 및 유효한 UTF-8(한국어/유니코드 제목·아티스트)을 먼저 인식하고(예외 없는 바이트 검사, macOS NFD 자모는 NFC로 결합), 해당하지 않을 때 Windows `MultiByteToWideChar`를 통해 Shift-JIS / CP949 중 내용에 맞는 인코딩으로 자동 디코드합니다(비-Windows 환경에서는 .NET 코드 페이지 인코딩 폴백).
- **견고한 파싱과 예외 격리:** 제로-Regex 스캐너로 고속 파싱하며, 잘못된 `#BPM`/`#STOP`/`02` 변박(`Infinity`, `NaN`, 음수, 0)이나 깨진 `03` 16진 BPM 토큰, 따옴표·특수문자가 포함된 `#WAV` 경로는 곡 전체를 중단시키지 않고 안전하게 처리합니다. 한 곡 폴더에 여러 BMS가 있을 때 하나가 실패하거나 잠긴 파일이 있어도 나머지 차트는 계속 변환됩니다.
- **중복 라인·변속·STOP 정밀 처리:** 같은 마디·채널에 여러 줄이 들어온 경우 덮어쓰지 않고 LCM 그리드로 병합하며, STOP 정지 구간의 시작 지점에 놓인 노트는 정지 전 시각을 유지하고 평탄 배열 + O(log N) 이진 탐색으로 고속 변환합니다.
- **빠른 재실행 및 원자적 쓰기:** 음원·커버·BGA는 크기와 수정 시각이 같으면 복사를 건너뛰며, BMS 역시 `.hwa-cache`를 통해 변경분만 다시 변환하고 변경이 없으면 캐시 재쓰기도 생략합니다. 출력 `.txt`와 `.hwa-cache`는 임시 파일(`.tmp`)에 먼저 기록한 뒤 교체해 비정상 종료 시 파일 손상을 방지합니다.
- **업데이트 내성:** `Patches.cs`와 `Main.cs`는 `[HarmonyPrepare]`/`[HarmonyTargetMethod]` 및 리플렉션 후보명 탐색으로 게임 업데이트 시 시그니처가 변경되더라도 크래시 대신 진단 경고를 남기고 안전하게 동작합니다. 모드 DLL은 게임 코드(`Assembly-CSharp`)를 컴파일 시점에 참조하지 않으며, 게임 클래스가 다른 네임스페이스로 옮겨져도 이름으로 다시 찾습니다.
- **참고:** CLI(`BmsToUnbeatable`)는 모드와 동일한 변환 코어(`ChartConversion`, `BmsParser`, `BmsTiming`, `UnbeatableExporter`)를 공유하므로 홀드·채널 18 플립·가변 `#WAV` 셀 폭·Shift-JIS 인코딩을 모두 동일하게 지원합니다.
