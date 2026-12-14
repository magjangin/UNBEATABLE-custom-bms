# UNBEATABLE custom mode — 인수인계 문서 (AGENTS.md)

> 최종 갱신 2026-11-30 (`v0.2.0` 감사·테스트·패치 정리). 실제 게임 설치 폴더(`appmanifest_2240620.acf`, `Assembly-CSharp.dll` `ilspycmd` 디컴파일)와 단위 테스트(`UNBEATABLE.Tests`)를 기준으로 정리했다.
> 이 문서 작성 시점에 게임 프로세스를 띄운 인게임 재검증은 하지 않았다. **"실측"** 표시는 디스크/`ilspycmd`/테스트에서 직접 확인한 값, **"미확인"**은 실기 실행에서 확인할 항목이다.

## 0. 프로젝트 개요

- **무엇인가:** UNBEATABLE 커스텀 BMS 로더 MelonLoader 모드(`UNBEATABLE custom mode/`) + 독립 CLI 변환기(`BmsToUnbeatable/`) + xUnit 단위 테스트(`UNBEATABLE.Tests/`). 게임 실행 시 `<GameRoot>/hwa/<곡이름>/`의 BMS를 `CustomSongs` 포맷으로 변환하고 `ArcadeSongDatabase.Awake`에 주입한다.
- **종류:** 게임 모드 (MelonLoader `net472`) + .NET CLI + xUnit 테스트
- **버전:** `0.2.0` (`Main.cs`, `AssemblyInfo.cs`, `BmsToUnbeatable.csproj`)
- **git 원격:**
  - `origin`: `https://github.com/magjangin/UNBEATABLE-custom-bms.git`
  - `local`: `H:\local-repos\UNBEATABLE custom mode.git`
- **최근 커밋 (`main`):**
  - `f4a7e6d Merge chore/audit-perf-docs`
  - `662e3ed perf: 시작 시 파일 복사 생략, 파서 견고화, 문서 보강`
  - `2f157c1 docs: 프로젝트 인수인계 문서(AGENTS.md, CLAUDE.md) 추가`
  - `30e54c3 Add GitHub Sponsors funding configuration`
  - `9b16d63 feat: Derive chart difficulty from BMS filename, convert every chart`
- **먼저 읽을 기존 문서:**
  - [README.md](README.md)
  - [CHANGELOG.md](CHANGELOG.md)

## 1. 게임 버전 및 고정 여부

| 게임 | 설치 경로 | AppID | Steam Build ID (실측) | AutoUpdateBehavior | .acf 읽기 전용 |
| --- | --- | --- | --- | --- | --- |
| UNBEATABLE | `H:\steam\steamapps\common\UNBEATABLE` | 2240620 | **27282936** (기존 `26986697`에서 시그니처 변경 없음 확인) | 0 | 아니오 |

- **고정 여부:** 고정 안 됨 — `AutoUpdateBehavior`가 `0`(항상 자동 업데이트)이고 `.acf`가 읽기 전용이 아니면 스팀이 게임을 업데이트할 수 있다. 업데이트되면 위 Build ID와 달라지므로 먼저 `appmanifest_2240620.acf`의 `buildid`를 비교할 것.
- **DepotDownloader 다운그레이드:** 이 폴더에서 다운그레이드 기록은 찾지 못했다(**미확인**). 버전을 고정하려면 DepotDownloader로 위 Build ID의 매니페스트를 받아 두고, `.acf`를 읽기 전용으로 바꿔 업데이트를 막는다.

## 2. 런타임 백엔드 및 디컴파일 경로

- **UNBEATABLE:** Unity / **Mono** / Unity `6000.3.6f1` / x64 (실측)
  - 설치된 MelonLoader: `0.7.3.0` (`MelonLoader\net472\MelonLoader.dll`, `0Harmony.dll`)
  - 참조 어셈블리: `H:\steam\steamapps\common\UNBEATABLE\UNBEATABLE_Data\Managed\Assembly-CSharp.dll`
- `UNBEATABLE custom mode\UNBEATABLE custom mode.csproj`: `net472` (구형 csproj, `LangVersion 10.0`, `<GameDir>` 조건부 기본값 지원)
- `BmsToUnbeatable\BmsToUnbeatable.csproj`: `net10.0` (SDK 스타일, `<Version>0.2.0</Version>`)
- `UNBEATABLE.Tests\UNBEATABLE.Tests.csproj`: `net8.0` xUnit (`UNBEATABLE custom mode/`의 순수 C# 파일 5개를 링크하여 직접 테스트)
- 디컴파일본은 이 저장소에 두지 않으며, `ilspycmd -t <TypeName> "<GameDir>\UNBEATABLE_Data\Managed\Assembly-CSharp.dll"`로 즉시 시그니처를 확인한다.

## 3. 설계 의도와 우회 사유 (Rationale)

- **`ArcadeSongDatabase.Awake` Prefix 주입 (`Patches.cs`):**
  - `ilspycmd` 실측 결과 `ArcadeSongDatabase.Awake()`는 `-customsongs` 인수와 `CustomSongs` 폴더 존재 여부를 확인해 `_loadCustomSongs = true`를 설정한 뒤 `SelectableCategories`에 `customCategory`를 추가하고 `LoadDatabase()` + `RefreshSongList(silent: true)`를 호출한다.
  - v0.1.0에서는 `Postfix`로 `_loadCustomSongs = true`를 넣고 `LoadDatabase()`와 `RefreshSongList(true)`를 두 번째로 다시 호출했으나, v0.2.0부터는 `Prefix`에서 싱글턴/파괴 여부(`Instance != null && Instance != __instance`, `gameObject == null`)를 확인하고 `CustomSongs` 폴더를 보장한 뒤 `_loadCustomSongs = true`를 설정하여 **단 1회 로드**로 처리한다. `Postfix`는 리플렉션(`CustomCategoryField`, `SelectableCategoriesProperty`) null 체크 + `try/catch`로 `customCategory` 누락 여부만 방어 검증한다.
- **`MainProgressionContainer.unlockAll` + `MelonPreferences` (`Main.cs`):**
  - `MelonPreferences` 카테고리 `UNBEATABLE_Custom_Mode`의 `UnlockAll`(기본값 `true`)이 켜져 있을 때만 `try/catch` 안에서 `MainProgressionContainer.unlockAll = true`를 설정한다. 디스크에 `.dlc`가 없는 외부 DLC까지 소환할 수는 없고, 로드된 기본/디럭스 곡·팔레트·리듬 씬만 해금된다.
- **변환 캐시 `.hwa-cache` (`HwaSongLoader.cs`):**
  - `ArcadeSongDatabase.LoadCustoms()`는 폴더 내 모든 `*.txt`를 비트맵으로 파싱한다(`ilspycmd` 실측). 따라서 캐시 파일은 절대 `*.txt` 확장자를 쓰면 안 되며 `.hwa-cache`를 사용한다. BMS 크기/수정 시각/선택 음원 파일명/캐시 버전(`v0.2.0`) 및 출력 `.txt` 존재가 일치하면 파싱·내보내기를 건너뛴다.
- **채널 폭 분리 & STOP 처리 (`BmsChart.cs`, `BmsParser.cs`, `BmsTiming.cs`):**
  - `#WAV` ID 길이에 따라 `CellWidth`(2 또는 3+)가 결정되더라도, 채널 `03`(16진 BPM)은 항상 2자리, `08`/`09`는 각각 `#BPM`/`#STOP` 키 길이(`BpmCellWidth`/`StopCellWidth`)를 사용한다.
  - 동일 `Frac`에 BPM 변경과 STOP이 함께 오면 안정 정렬로 BPM 변경을 먼저 적용한 뒤 그 BPM으로 STOP 길이를 계산하고, `Breakpoint`의 `ArrivalTime`(STOP 진입 전)과 `DepartureTime`(STOP 종료 후)을 분리해 STOP 위치의 노트가 STOP 뒤로 밀리지 않게 한다.
- **순수 로직 분리 (`ChartConversion.cs`):**
  - 난이도 판별·음원 선택·노트/홀드 페어링·채널 18 수집을 Unity/MelonLoader 의존 없는 `ChartConversion.cs`로 분리해 `UNBEATABLE.Tests`에서 직접 링크해 검증한다.

## 4. 핵심 훅 시그니처와 주입 파이프라인

- **Melon 특성 (`Main.cs`):**
  - `[assembly: MelonGame("D-CELL GAMES", "UNBEATABLE")]`
  - `[assembly: MelonInfo(typeof(UnbeatableModEntry), "UNBEATABLE Custom Mode", "0.2.0", "hwa")]`
- **Harmony 대상 (`Patches.cs`):**
  - `Arcade.UI.SongSelect.ArcadeSongDatabase.Awake()` (`Prefix` + 방어적 `Postfix`)
  - 내부 필드/프로퍼티: `_loadCustomSongs` (`bool`), `customCategory` (`private static`), `SelectableCategories` (`List<BeatmapIndex.Category>`)
- **주요 소스 파일:**
  - `UNBEATABLE custom mode\Main.cs`, `Patches.cs`, `HwaSongLoader.cs`, `ChartConversion.cs`, `UnbeatableExporter.cs`, `BmsChart.cs`, `BmsParser.cs`, `BmsTiming.cs`
  - `BmsToUnbeatable\Program.cs`, `UnbeatableExporter.cs`, `BmsChart.cs`, `BmsParser.cs`, `BmsTiming.cs`
  - `UNBEATABLE.Tests\BmsConversionTests.cs`

## 5. 시도했다가 실패한 것들 (Dead Ends)

- `BmsToUnbeatable/`(CLI, `net10.0`)과 `UNBEATABLE custom mode/`(모드, `net472`)은 파서·타이밍 코어 수정 시 양쪽에 함께 반영해야 한다(모드 쪽만 가변 `#WAV` 셀 폭·홀드·채널 18 플립 지원).
- `net472` 모드 프로젝트에서는 `double.IsFinite`와 `string.Create`를 사용할 수 없으므로 `!double.IsNaN && !double.IsInfinity` 및 `string.Format(CultureInfo.InvariantCulture, ...)`를 사용한다.
- `CustomSongs/<곡>/` 폴더 안에 `.txt` 확장자로 부가 파일을 두면 `ArcadeSongDatabase.LoadCustoms()`가 비트맵으로 읽으려다 실패하므로 메타데이터/캐시는 `.hwa-cache` 같은 비-`.txt` 이름을 써야 한다.
- **미확인:** v0.2.0의 `Awake` Prefix 단일 패스 로드, `.hwa-cache`, `MelonPreferences` `UnlockAll` 토글의 실제 게임 실행(인게임) 확인.

## 6. 빌드 명령, 테스트 및 배포 경로

- 솔루션: `UNBEATABLE custom mode.slnx`
- 단위 테스트 (`net8.0` xUnit):
  ```powershell
  dotnet test "UNBEATABLE.Tests\UNBEATABLE.Tests.csproj" -c Release
  ```
- CLI (`net10.0`):
  ```powershell
  dotnet build "BmsToUnbeatable\BmsToUnbeatable.csproj" -c Release
  ```
- MelonLoader 모드 (`net472`):
  ```powershell
  & "C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe" "UNBEATABLE custom mode\UNBEATABLE custom mode.csproj" /p:Configuration=Release /t:Build /v:minimal /nologo
  ```
  - 다른 게임 경로로 빌드할 때: `/p:GameDir="D:\Games\UNBEATABLE"`
- 배포 경로: 빌드된 `UNBEATABLE custom mode\bin\Release\UNBEATABLE custom mode.dll`을 `H:\steam\steamapps\common\UNBEATABLE\Mods\`에 복사 (게임 DLL·`.pdb`는 배포 zip에 포함하지 않음).

## 7. 다음 작업자에게

- 작업 전 1절의 Build ID(`27282936`)와 현재 설치본 `appmanifest_2240620.acf`의 `buildid`를 비교한다. 다르면 `ilspycmd`로 `ArcadeSongDatabase.Awake` / `LoadDatabase` / `MainProgressionContainer` 시그니처부터 다시 확인한다.
- 인게임 동작을 확인하면 5절의 **미확인** 항목을 실측 결과로 갱신한다.

## GitHub 릴리스 배포 규칙

- **GitHub 릴리스에 배포할 때는 빌드된 `.dll` 파일 자체를 릴리스 에셋으로 올린다.** zip으로 묶어 올리지 않는다.
- 여러 DLL이 필요하면 각 `.dll`을 개별 에셋으로 첨부한다. (2026-12-01 사용자 지시)
