# 아키텍처 · 설계 의도 · 핵심 훅

> 기준: 실제 게임 설치 폴더(`appmanifest_2240620.acf`, `Assembly-CSharp.dll` `ilspycmd` 디컴파일)와 단위 테스트(`UNBEATABLE.Tests`).
> 게임 실행 시 `<GameRoot>/hwa/<곡이름>/`의 BMS를 `CustomSongs` 포맷으로 변환하고 `ArcadeSongDatabase.Awake`에 주입한다.

## 1. 설계 의도와 우회 사유 (Rationale)

- **`ArcadeSongDatabase.Awake` Prefix 주입 (`Patches.cs`):**
  - `ilspycmd` 실측 결과 `ArcadeSongDatabase.Awake()`는 `-customsongs` 인수와 `CustomSongs` 폴더 존재 여부를 확인해 `_loadCustomSongs = true`를 설정한 뒤 `SelectableCategories`에 `customCategory`를 추가하고 `LoadDatabase()` + `RefreshSongList(silent: true)`를 호출한다.
  - `v0.1.0`에서는 `Postfix`로 `_loadCustomSongs = true`를 넣고 `LoadDatabase()`와 `RefreshSongList(true)`를 두 번째로 다시 호출했으나, `v0.2.0`부터는 `Prefix`에서 싱글턴/파괴 여부(`Instance != null && Instance != __instance`, `gameObject == null`)를 확인하고 `CustomSongs` 폴더를 보장한 뒤 `_loadCustomSongs = true`를 설정하여 **단 1회 로드**로 처리한다.
  - `Postfix`는 리플렉션(`CustomCategoryField`, `SelectableCategoriesProperty`) null 체크 + `try/catch`로 `customCategory` 누락 여부만 방어 검증한다.
- **`MainProgressionContainer.unlockAll` + `MelonPreferences` (`Main.cs`):**
  - `MelonPreferences` 카테고리 `UNBEATABLE_Custom_Mode`의 `UnlockAll`(기본값 `true`)이 켜져 있을 때만 `try/catch` 안에서 `MainProgressionContainer.unlockAll = true`를 설정한다.
  - 디스크에 `.dlc`가 없는 외부 DLC까지 소환할 수는 없고, 로드된 기본/디럭스 곡·팔레트·리듬 씬만 해금된다.
- **변환 캐시 `.hwa-cache` (`HwaSongLoader.cs`):**
  - `ArcadeSongDatabase.LoadCustoms()`는 폴더 내 모든 `*.txt`를 비트맵으로 파싱한다(`ilspycmd` 실측). 따라서 캐시 파일은 절대 `*.txt` 확장자를 쓰면 안 되며 `.hwa-cache`를 사용한다.
  - BMS 크기/수정 시각/선택 음원 파일명/캐시 버전(`v0.2.0`) 및 출력 `.txt` 존재가 일치하면 파싱·내보내기를 건너뛴다.
- **채널 폭 분리 & STOP 처리 (`BmsChart.cs`, `BmsParser.cs`, `BmsTiming.cs`):**
  - `#WAV` ID 길이에 따라 `CellWidth`(2 또는 3+)가 결정되더라도, 채널 `03`(16진 BPM)은 항상 2자리, `08`/`09`는 각각 `#BPM`/`#STOP` 키 길이(`BpmCellWidth`/`StopCellWidth`)를 사용한다.
  - 동일 `Frac`에 BPM 변경과 STOP이 함께 오면 안정 정렬로 BPM 변경을 먼저 적용한 뒤 그 BPM으로 STOP 길이를 계산하고, `Breakpoint`의 `ArrivalTime`(STOP 진입 전)과 `DepartureTime`(STOP 종료 후)을 분리해 STOP 위치의 노트가 STOP 뒤로 밀리지 않게 한다.
- **순수 로직 분리 (`ChartConversion.cs`):**
  - 난이도 판별·음원 선택·노트/홀드 페어링·채널 18 수집을 Unity/MelonLoader 의존 없는 `ChartConversion.cs`로 분리해 `UNBEATABLE.Tests`에서 직접 링크해 검증한다.

## 2. 핵심 훅 시그니처와 주입 파이프라인

- **Melon 특성 (`Main.cs`):**
  - `[assembly: MelonGame("D-CELL GAMES", "UNBEATABLE")]`
  - `[assembly: MelonInfo(typeof(UnbeatableModEntry), "UNBEATABLE Custom Mode", "0.2.0", "hwa")]`
- **Harmony 대상 (`Patches.cs`):**
  - `Arcade.UI.SongSelect.ArcadeSongDatabase.Awake()` (`Prefix` + 방어적 `Postfix`)
  - 내부 필드/프로퍼티: `_loadCustomSongs` (`bool`), `customCategory` (`private static`), `SelectableCategories` (`List<BeatmapIndex.Category>`)
- **주요 소스 파일:**
  - **모드 (`UNBEATABLE custom mode\`):** `Main.cs`, `Patches.cs`, `HwaSongLoader.cs`, `ChartConversion.cs`, `UnbeatableExporter.cs`, `BmsChart.cs`, `BmsParser.cs`, `BmsTiming.cs`
  - **CLI (`BmsToUnbeatable\`):** `Program.cs` (모드의 `BmsChart`, `BmsParser`, `BmsTiming`, `ChartConversion`, `UnbeatableExporter` 링크)
  - **단위 테스트 (`UNBEATABLE.Tests\`):** `BmsConversionTests.cs`
