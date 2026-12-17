# 아키텍처 · 설계 의도 · 핵심 훅

> 기준: 실제 게임 설치 폴더(`appmanifest_2240620.acf`, `Assembly-CSharp.dll` `ilspycmd` 디컴파일)와 단위 테스트(`UNBEATABLE.Tests`).
> 게임 실행 시 `<GameRoot>/hwa/<곡이름>/`의 BMS를 `CustomSongs` 포맷으로 변환하고 `ArcadeSongDatabase.Awake`에 주입한다.

## 1. 설계 의도와 우회 사유 (Rationale)

- **`ArcadeSongDatabase.Awake` Prefix 주입 (`Patches.cs`):**
  - `ilspycmd` 실측 결과 `ArcadeSongDatabase.Awake()`는 `-customsongs` 인수와 `CustomSongs` 폴더 존재 여부를 확인해 `_loadCustomSongs = true`를 설정한 뒤 `SelectableCategories`에 `customCategory`를 추가하고 `LoadDatabase()` + `RefreshSongList(silent: true)`를 호출한다.
  - `v0.1.0`에서는 `Postfix`로 `_loadCustomSongs = true`를 넣고 `LoadDatabase()`와 `RefreshSongList(true)`를 두 번째로 다시 호출했으나, `v0.2.0`부터는 `Prefix`에서 싱글턴/파괴 여부(`Instance != null && Instance != __instance`, `gameObject == null`)를 확인하고 `CustomSongs` 폴더를 보장한 뒤 `_loadCustomSongs = true`를 설정하여 **단 1회 로드**로 처리한다.
  - 풀코스 1회차(`2026-12-17`)부터 `Prefix`/`Postfix`는 `ArcadeSongDatabase.Instance`·`SelectableCategories`도 캐시된 `PropertyInfo` 리플렉션으로 읽고, 카테고리 목록은 비제네릭 `IList`로 다룬다. 패치 메서드 본문에 컴파일된 멤버 참조가 남아 있으면 게임 업데이트로 멤버 이름이 바뀌었을 때 JIT 단계 `MissingMethodException`이 `try` 밖, 즉 원본 `Awake()` 안으로 터지기 때문이다.
  - `v0.2.2`~`v0.2.16`에서는 `[HarmonyPrepare]`/`[HarmonyTargetMethod]`와 리플렉션 후보명 폴백(`_loadCustomSongs`, `loadCustomSongs`, `m_loadCustomSongs`), `IList` 폴백, 세션당 1회 시그니처 진단 로그를 추가해 향후 게임 업데이트 시에도 크래시 없이 안전하게 동작하도록 강화했다.
- **`MainProgressionContainer.unlockAll` + `MelonPreferences` (`Main.cs`):**
  - `MelonPreferences` 카테고리 `UNBEATABLE_Custom_Mode`의 `UnlockAll`(기본값 `true`)이 켜져 있을 때만 `Type.GetType` + 리플렉션 후보명(`unlockAll`/`UnlockAll`/`_unlockAll`)으로 설정해 게임 업데이트로 인한 JIT `TypeLoadException`/`MissingFieldException`을 원천 차단한다.
  - 풀코스 2회차부터 정규 이름(`Arcade.Progression.MainProgressionContainer, Assembly-CSharp`) 조회가 실패하면 `Assembly-CSharp`의 타입을 단순 이름 `MainProgressionContainer`로 훑는 폴백을 쓴다. 네임스페이스만 옮겨진 업데이트에서 `UnlockAll`이 조용히 꺼지지 않게 하기 위함이다. (`2026-12-17` `ilspycmd` 실측: `public static bool unlockAll` 필드 + 읽기 전용 `UnlockAll` 프로퍼티. 후보 순회는 필드를 먼저 본다.)
  - 디스크에 `.dlc`가 없는 외부 DLC까지 소환할 수는 없고, 로드된 기본/디럭스 곡·팔레트·리듬 씬만 해금된다.
- **변환 캐시 `.hwa-cache` (`HwaCache.cs`, `HwaSongLoader.cs`):**
  - `ArcadeSongDatabase.LoadCustoms()`는 폴더 내 모든 `*.txt`를 비트맵으로 파싱한다(`ilspycmd` 실측). 따라서 캐시 파일은 절대 `*.txt` 확장자를 쓰면 안 되며 `.hwa-cache`를 사용한다.
  - BMS 크기/수정 시각/선택 음원 파일명/캐시 버전(`ModMetadata.CacheFormatVersion`) 및 출력 `.txt` 존재가 일치하면 파싱·내보내기를 건너뛰며, 변경이 없는 폴더는 캐시 재쓰기도 생략한다. `.hwa-cache`와 출력 `.txt`는 모두 `.tmp` 원자적 쓰기를 사용한다.
  - 한 곡 폴더에서 일부 BMS가 예외로 실패하거나 0노트로 변환되면, 그 난이도의 이전 `.txt`는 "보존(preserved)" 목록에 넣어 오래된 차트 정리(`ChartConversion.SelectStaleChartFiles`)에서 제외한다. 깨진 편집 한 번으로 예전에 되던 차트가 사라지지 않게 하기 위함이며, 캐시 항목은 남기지 않으므로 다음 실행에서 다시 변환을 시도한다.
  - `cover.png`가 없을 때 BMS `#STAGEFILE`의 `.png`를 자동 폴백 복사하며, `outDir`은 곡당 1회만 스캔한다.
- **고속 파서·타이밍·익스포터 (`BmsChart.cs`, `BmsParser.cs`, `BmsTiming.cs`, `UnbeatableExporter.cs`):**
  - `BmsParser`는 제로-Regex 스캐너와 UTF-8/UTF-16 LE·BE BOM 감지를 사용하고, `BmsChart.MaxMeasure`는 O(1) 캐싱을 유지한다.
  - `#WAV` ID 길이에 따라 `CellWidth`(2 또는 3+)가 결정되더라도, 채널 `03`(16진 BPM)은 항상 2자리, `08`/`09`는 각각 `#BPM`/`#STOP` 키 길이(`BpmCellWidth`/`StopCellWidth`)를 사용한다.
  - `BmsTiming`은 평탄 배열 + O(log N) 이진 탐색 `GetTime` 및 `BpmTimeline` 중복 압축을 수행하며, 동일 `Frac`의 BPM-before-STOP 및 `ArrivalTime`/`DepartureTime` 분리를 보장한다.
  - `UnbeatableExporter`는 단일 `StringBuilder` 스트리밍, 무할당 정렬, 메타데이터 개행 새니타이징, `.tmp` 원자적 쓰기를 수행한다.
- **순수 로직 분리 (`ChartConversion.cs`, `HwaCache.cs`, `ModMetadata.cs`):**
  - 난이도 판별·음원 선택·노트/홀드 페어링·채널 18 수집·캐시 직렬화·버전 상수를 Unity/MelonLoader 의존 없는 순수 C# 파일로 분리해 `UNBEATABLE.Tests`에서 직접 링크해 검증한다.

## 2. 핵심 훅 시그니처와 주입 파이프라인

- **Melon 특성 (`Main.cs`):**
  - `[assembly: MelonGame("D-CELL GAMES", "UNBEATABLE")]`
  - `[assembly: MelonInfo(typeof(UnbeatableModEntry), ModMetadata.Name, ModMetadata.Version, ModMetadata.Author)]` (`0.3.0`)
- **Harmony 대상 (`Patches.cs`):**
  - `Arcade.UI.SongSelect.ArcadeSongDatabase.Awake()` (`[HarmonyPrepare]` + `[HarmonyTargetMethod]` + `Prefix` + 방어적 `Postfix`)
  - 내부 필드/프로퍼티: `_loadCustomSongs` (`bool`), `customCategory` (`private static`), `SelectableCategories` (`List<BeatmapIndex.Category>`)
- **주요 소스 파일:**
  - **모드 (`UNBEATABLE custom mode\`):** `ModMetadata.cs`, `Main.cs`, `Patches.cs`, `HwaSongLoader.cs`, `HwaCache.cs`, `ChartConversion.cs`, `UnbeatableExporter.cs`, `BmsChart.cs`, `BmsParser.cs`, `BmsTiming.cs`, `Polyfills.cs`
  - **CLI (`BmsToUnbeatable\`):** `Program.cs` (모드의 `ModMetadata`, `BmsChart`, `BmsParser`, `BmsTiming`, `ChartConversion`, `UnbeatableExporter` 링크)
  - **단위 테스트 (`UNBEATABLE.Tests\`):** `BmsConversionTests.cs`, `TestModuleInit.cs` (68개 테스트)
