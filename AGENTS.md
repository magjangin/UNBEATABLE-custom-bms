# UNBEATABLE custom mode — 인수인계 문서 (AGENTS.md)

> 작성일 2026-11-15. 폴더의 코드·프로젝트 파일·기존 문서와 실제 게임 설치 폴더(Steam `.acf`, `UnityPlayer.dll`, `MelonLoader.dll`)를 읽어 정리했다.
> 이 문서 작성 시점에 인게임 재검증은 하지 않았다. **"실측"** 표시는 디스크에서 직접 읽은 값, **"미확인"**은 다음 세션에서 확인할 항목이다.

## 0. 프로젝트 개요

- **무엇인가:** UNBEATABLE 커스텀 BMS 로더 모드 + 독립 CLI 변환기(`BmsToUnbeatable/`). 게임 실행 시 `hwa` 폴더의 BMS를 변환해 `ArcadeSongDatabase.Awake`에 주입.
- **종류:** 게임 모드
- **최근 수정일(파일 기준):** 2026-11-05
- **git 원격:** `H:\local-repos\UNBEATABLE`
- **최근 커밋:**
  - `30e54c3 Add GitHub Sponsors funding configuration`
  - `9b16d63 feat: Derive chart difficulty from BMS filename, convert every chart`
  - `46d1630 docs: Add Korean README.md`
  - `57f77c8 Initial commit`
- **먼저 읽을 기존 문서:**
  - [README.md](README.md)

## 1. 게임 버전 및 고정 여부

| 게임 | 설치 경로 | AppID | Steam Build ID (실측) | AutoUpdateBehavior | .acf 읽기 전용 |
| --- | --- | --- | --- | --- | --- |
| UNBEATABLE | `H:\steam\steamapps\common\UNBEATABLE` | 2240620 | **26332557** | 0 | 아니오 |

- **고정 여부:** 고정 안 됨 — `AutoUpdateBehavior`가 `0`(항상 자동 업데이트)이고 `.acf`가 읽기 전용이 아니면 스팀이 게임을 업데이트할 수 있다. 업데이트되면 위 Build ID와 달라지므로 먼저 Build ID를 비교할 것.
- **DepotDownloader 다운그레이드:** 이 폴더에서 다운그레이드 기록은 찾지 못했다(**미확인**). 버전을 고정하려면 DepotDownloader로 위 Build ID의 매니페스트를 받아 두고, `.acf`를 읽기 전용으로 바꿔 업데이트를 막는다.

## 2. 런타임 백엔드 및 디컴파일 경로

- **UNBEATABLE:** Unity / **Mono** / Unity `6000.3.6f1` / x64 (실측)
  - 설치된 MelonLoader: `0.7.3.0 (net6)` (실측)
  - 참조 어셈블리: `H:\steam\steamapps\common\UNBEATABLE\UNBEATABLE_Data\Managed\`
  - 현재 `Mods/` 내용: `UNBEATABLE custom mode.dll`, `UNBEATABLE custom mode.dll.bak-20261001`
- 모드/앱 프로젝트 `BmsToUnbeatable\BmsToUnbeatable.csproj` 타깃 프레임워크: `net10.0` (SDK 스타일)
- 모드/앱 프로젝트 `UNBEATABLE custom mode\UNBEATABLE custom mode.csproj` 타깃 프레임워크: `v4.7.2` (구형 csproj)
- 디컴파일본은 이 폴더에 없다. Mono는 `ilspycmd`로 `<Game>_Data/Managed/Assembly-CSharp.dll`을, Il2Cpp는 `MelonLoader/Il2CppAssemblies/`를 SignatureDumper로 덤프해서 본다.

## 3. 설계 의도와 우회 사유 (Rationale)

코드 주석과 기존 문서에서 작성자가 남긴 의도·주의 문장을 그대로 옮겼다(파일:줄).

- `BmsToUnbeatable\Program.cs:68` — actually contain notes, then bucket them cyclically into Top/Low/Mid per "simple height split".
- `BmsToUnbeatable\UnbeatableExporter.cs:57` — type=1 -> instant/tap note. hitSound=0 (Normal) -> NoteType.Default.
- `UNBEATABLE custom mode\HwaSongLoader.cs:48` — paired start->end by alternation (matches muse-dash-test's BmsNoteMatcher convention).
- `UNBEATABLE custom mode\HwaSongLoader.cs:130` — can be reported instead of silently losing to AddBeatmapToCustomSong's swallowed
- `UNBEATABLE custom mode\HwaSongLoader.cs:195` — 3. <see cref="FallbackDifficulty"/>.
- `UNBEATABLE custom mode\UnbeatableExporter.cs:73` — Merge real notes with the channel-18 flip events into one time-ordered stream.
- `UNBEATABLE custom mode\UnbeatableExporter.cs:78` — The automatic side-bookkeeping below (triggered by note.SideIndex mismatches) still runs
- `UNBEATABLE custom mode\UnbeatableExporter.cs:85` — every non-toggleCenter lane-5 hit), not as per-note data - so a note only lands on the

## 4. 핵심 훅 시그니처와 주입 파이프라인

- **Melon 특성:**
  - `"D-CELL GAMES", "UNBEATABLE"`
  - `typeof(UnbeatableModEntry), "UNBEATABLE Custom Mode", "0.1.0", "hwa"`
- **Harmony 대상(소스에서 수집):**
  - `typeof(ArcadeSongDatabase), "Awake"`
- **주요 소스 파일(큰 순):**
  - `UNBEATABLE custom mode\HwaSongLoader.cs`
  - `BmsToUnbeatable\Program.cs`
  - `UNBEATABLE custom mode\UnbeatableExporter.cs`
  - `UNBEATABLE custom mode\BmsTiming.cs`
  - `BmsToUnbeatable\BmsTiming.cs`
  - `UNBEATABLE custom mode\BmsParser.cs`
  - `BmsToUnbeatable\BmsParser.cs`
  - `BmsToUnbeatable\UnbeatableExporter.cs`
  - `UNBEATABLE custom mode\BmsChart.cs`
  - `UNBEATABLE custom mode\Patches.cs`
  - `UNBEATABLE custom mode\Properties\AssemblyInfo.cs`
  - `BmsToUnbeatable\BmsChart.cs`

## 5. 시도했다가 실패한 것들 (Dead Ends)

- 기록된 실패 사례 없음.
- 2026-11-23 감사 결과(코드로 드러나지 않는 사실):
  - `BmsToUnbeatable/`(CLI)과 `UNBEATABLE custom mode/`(모드)는 `BmsChart/BmsParser/BmsTiming/UnbeatableExporter`를 **복사본으로 따로 보유**하며 이미 갈라져 있다. 모드 쪽만 가변 셀 폭·홀드·채널 18 플립을 지원하고, CLI는 v1(탭 노트만)이다. 하나로 합치는 리팩토링은 모드가 net472(구형 csproj)·CLI가 net10이라 공유 프로젝트/링크 구성이 필요하고, 인게임 검증 없이는 위험해서 **보류**했다. 파서 변경 시 양쪽에 같은 수정을 반영할 것.
  - 모드 csproj는 `dotnet msbuild`로도 빌드된다(Visual Studio MSBuild 없이 확인함). MSB3270 아키텍처 경고는 무해.
  - 옛 주석이 가리키던 `docs/BMS_PARSING.md`는 저장소에 없다.
- 이전 감사에서 남은 **미확인**: 막힌 방법이 생기면 원인(크래시, 스트리핑된 BCL, 타입 불일치 등)과 함께 여기에 적을 것.

## 6. 빌드 명령 및 배포 경로

- 솔루션: `UNBEATABLE custom mode.slnx`
- `BmsToUnbeatable\BmsToUnbeatable.csproj`:
  ```powershell
  dotnet build "BmsToUnbeatable\BmsToUnbeatable.csproj" -c Release
  ```
- `UNBEATABLE custom mode\UNBEATABLE custom mode.csproj` (구형 csproj → Visual Studio MSBuild 필요):
  ```powershell
  msbuild "UNBEATABLE custom mode\UNBEATABLE custom mode.csproj" /p:Configuration=Release
  ```
  - 게임 경로 속성: `H:\steam\steamapps\common\UNBEATABLE` (`-p:` 로 덮어쓸 수 있으면 다른 설치 경로로 빌드 가능)
- 성능 메모(2026-11-23): `ConvertAll`은 게임 실행마다 돈다. 음원/커버/BGA 복사는 크기+수정시각이 같으면 건너뛴다(`CopyIfChanged`). `BmsChart.GetChannel`은 배열을 반환하고 `MaxMeasure`는 매 호출 O(n)이라 루프 밖에서 한 번만 읽는다. 이 최적화들은 빌드만 검증했고 **인게임 재검증은 하지 않았다**.
- 자동 배포 설정이 없다. 빌드된 DLL을 `H:\steam\steamapps\common\UNBEATABLE\Mods\`에 직접 복사한다.

## 7. 다음 작업자에게

- 작업 전 1절의 Build ID와 현재 설치본 `.acf`의 `buildid`를 비교한다. 다르면 훅 대상 시그니처부터 다시 확인한다.
- 인게임 동작을 확인하면 3·5절의 **미확인** 항목을 실제 내용으로 바꾼다.
