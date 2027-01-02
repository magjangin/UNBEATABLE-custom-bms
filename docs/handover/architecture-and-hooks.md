# 아키텍처 · 설계 의도 · 핵심 훅

> 기준: 실제 게임 설치 폴더(`appmanifest_2240620.acf`, `Assembly-CSharp.dll` `ilspycmd` 디컴파일)와 단위 테스트(`UNBEATABLE.Tests`).
> 게임 실행 시 `<GameRoot>/hwa/<곡이름>/`의 BMS를 `CustomSongs` 포맷으로 변환하고 `ArcadeSongDatabase.Awake`에 주입한다.

## 1. 설계 의도와 우회 사유 (Rationale)

- **`ArcadeSongDatabase.Awake` Prefix 주입 (`Patches.cs`):**
  - `ilspycmd` 실측 결과 `ArcadeSongDatabase.Awake()`는 `-customsongs` 인수와 `CustomSongs` 폴더 존재 여부를 확인해 `_loadCustomSongs = true`를 설정한 뒤 `SelectableCategories`에 `customCategory`를 추가하고 `LoadDatabase()` + `RefreshSongList(silent: true)`를 호출한다.
  - `v0.1.0`에서는 `Postfix`로 `_loadCustomSongs = true`를 넣고 `LoadDatabase()`와 `RefreshSongList(true)`를 두 번째로 다시 호출했으나, `v0.2.0`부터는 `Prefix`에서 싱글턴/파괴 여부(`Instance != null && Instance != __instance`, `gameObject == null`)를 확인하고 `CustomSongs` 폴더를 보장한 뒤 `_loadCustomSongs = true`를 설정하여 **단 1회 로드**로 처리한다.
  - 풀코스 1회차(`2026-12-17`)부터 `Prefix`/`Postfix`는 `ArcadeSongDatabase.Instance`·`SelectableCategories`도 캐시된 `PropertyInfo` 리플렉션으로 읽고, 카테고리 목록은 비제네릭 `IList`로 다룬다. 패치 메서드 본문에 컴파일된 멤버 참조가 남아 있으면 게임 업데이트로 멤버 이름이 바뀌었을 때 JIT 단계 `MissingMethodException`이 `try` 밖, 즉 원본 `Awake()` 안으로 터지기 때문이다.
  - `v0.2.2`~`v0.2.16`에서는 `[HarmonyPrepare]`/`[HarmonyTargetMethod]`와 리플렉션 후보명 폴백(`_loadCustomSongs`, `loadCustomSongs`, `m_loadCustomSongs`), `IList` 폴백, 세션당 1회 시그니처 진단 로그를 추가해 향후 게임 업데이트 시에도 크래시 없이 안전하게 동작하도록 강화했다.
- **변환은 `OnInitializeMelon`에서 동기로 수행 (`Main.cs` → `HwaSongLoader.ConvertAll`):** `ArcadeSongDatabase.Awake()`의 `LoadDatabase()`가 `CustomSongs`를 읽기 전에 끝나야 하므로 백그라운드 스레드로 옮기지 않는다. 캐시 적중 시에는 곡당 파일 상태 확인 몇 번이라 시작 지연이 거의 없고, 첫 실행·버전 업 직후(캐시 버전이 `v<모드 버전>`이라 전부 재변환)에만 변환 시간이 든다.
- **로거는 `OnEarlyInitializeMelon`에서 설정 (풀코스 5회차):** MelonLoader `0.7.3` `Core.Start`는 `MelonHarmonyInit`(→ `HarmonyInit` → `Prepare()`)을 `OnApplicationStart`(→ `OnInitializeMelon`)보다 먼저 부른다(디컴파일 실측). `UnbeatableModEntry.Log`를 `OnInitializeMelon`에서만 넣으면 `Prepare()` 시점에 null이라 패치 진단 로그가 전부 사라진다. `MelonBase.Register`가 `LoggerInstance`를 만든 직후 `OnEarlyInitializeMelon`을 부르므로 거기서 넣는다.
- **MelonLoader 패치 실패 격리 (`MelonLoader 0.7.3` `MelonBase.HarmonyInit` 디컴파일 실측):** 모드 어셈블리의 타입마다 `try/catch`로 패치하므로, 패치 클래스가 실패해도 오류 로그만 남고 `OnInitializeMelon`(BMS 변환)은 그대로 실행된다.
- **`MainProgressionContainer.unlockAll` + `MelonPreferences` (`Main.cs`):**
  - `MelonPreferences` 카테고리 `UNBEATABLE_Custom_Mode`의 `UnlockAll`(기본값 `true`)이 켜져 있을 때만 `Type.GetType` + 리플렉션 후보명(`unlockAll`/`UnlockAll`/`_unlockAll`)으로 설정해 게임 업데이트로 인한 JIT `TypeLoadException`/`MissingFieldException`을 원천 차단한다.
  - 풀코스 2회차부터 정규 이름(`Arcade.Progression.MainProgressionContainer, Assembly-CSharp`) 조회가 실패하면 `Assembly-CSharp`의 타입을 단순 이름 `MainProgressionContainer`로 훑는 폴백을 쓴다. 네임스페이스만 옮겨진 업데이트에서 `UnlockAll`이 조용히 꺼지지 않게 하기 위함이다. (`2026-12-17` `ilspycmd` 실측: `public static bool unlockAll` 필드 + 읽기 전용 `UnlockAll` 프로퍼티. 후보 순회는 필드를 먼저 본다.)
  - 디스크에 `.dlc`가 없는 외부 DLC까지 소환할 수는 없고, 로드된 기본/디럭스 곡·팔레트·리듬 씬만 해금된다.
- **변환 캐시 `.hwa-cache` (`HwaCache.cs`, `HwaSongLoader.cs`):**
  - `ArcadeSongDatabase.LoadCustoms()`는 폴더 내 모든 `*.txt`를 비트맵으로 파싱한다(`ilspycmd` 실측). 따라서 캐시 파일은 절대 `*.txt` 확장자를 쓰면 안 되며 `.hwa-cache`를 사용한다.
  - BMS 크기/수정 시각/선택 음원 파일명/캐시 버전(`ModMetadata.CacheFormatVersion`) 및 출력 `.txt` 존재가 일치하면 파싱·내보내기를 건너뛰며, 변경이 없는 폴더는 캐시 재쓰기도 생략한다. `.hwa-cache`와 출력 `.txt`는 모두 `.tmp` 원자적 쓰기를 사용한다.
  - **쓰기 순서 (풀코스 4회차):** `ConvertOne`은 차트가 하나라도 변환(또는 캐시 적중)되기 전에는 `CustomSongs/<곡>`을 만들지도, 음원·미디어를 복사하지도 않는다. 차트가 나오면 폴더 생성 → `.hwa-cache` 저장 → 음원·커버·BGA 복사 순서다. 예전에는 폴더를 먼저 만들고 음원(수십 MB)을 복사했기 때문에, 차트가 한 번도 변환되지 않은 곡은 표식(`.hwa-cache`) 없는 폴더와 음원 사본이 남아 고아 곡 정리로도 지울 수 없었다.
  - 보존된 난이도의 `.txt`가 남아 있는 실행에서는 `PruneStaleAudio`를 건너뛴다(`ChartConversion.KeepsPreviousChart`). 보존된 `.txt`는 예전 음원 이름을 가리키고, 게임은 곡 음원을 처음 읽은 `.txt`에서 가져오기 때문이다(`CreateCustomSong`, `ilspycmd` 실측). 모든 차트가 새 음원으로 변환되면 다음 실행에서 예전 음원을 정리한다.
  - 한 곡 폴더에서 일부 BMS가 예외로 실패하거나 0노트로 변환되면, 그 난이도의 이전 `.txt`는 "보존(preserved)" 목록에 넣어 오래된 차트 정리(`ChartConversion.SelectStaleChartFiles`)에서 제외한다. 깨진 편집 한 번으로 예전에 되던 차트가 사라지지 않게 하기 위함이며, 캐시 항목은 남기지 않으므로 다음 실행에서 다시 변환을 시도한다.
  - `cover.png`가 없을 때 BMS `#STAGEFILE`의 `.png`를 자동 폴백 복사하며, `outDir`은 곡당 1회만 스캔한다. 풀코스 3회차부터 폴백 후보는 `.hwa-cache`에 저장된 `StageCoverFile` 이름을 `ChartConversion.FindStageCover`로 넘겨 `ResolveStageCoverFileName`으로 **다시 검증**한다. 캐시는 사람이 고칠 수 있는 텍스트 파일이라 `..\x.png` 같은 값이 들어와도 곡 폴더 밖 파일을 복사하지 않게 하기 위함이다.
- **고아 곡 정리 (`HwaSongLoader.PruneOrphanedSongs`, `HwaCacheStore.SelectOrphanedSongFolders`/`DeleteOwnedFiles`, 풀코스 3·4회차):**
  - `hwa/<곡>`을 지우면 예전에는 `CustomSongs/<곡>`이 곡 선택 화면에 영원히 남았다. 이제 변환이 끝난 뒤 `.hwa-cache`가 있는(= 이 모드가 만든) 폴더 중 살아 있는 `hwa/<곡>` 이름과 맞지 않는 폴더를 정리한다(이름 비교는 대소문자 무시).
  - 지우는 범위(`HwaCacheStore.GetOwnedFileNames`)는 **일반 변환 실행이 그 폴더에서 이미 덮어쓰거나 정리하는 파일과 같다**: 모든 `*.txt`(`PruneStaleCharts`가 살아 있는 난이도 외 `.txt`를 지움), 모든 `.ogg/.mp3/.wav`(`PruneStaleAudio`가 현재 음원 외를 지움), `cover.png`·`video.mp4`·`video.webm`(게임 `LoadCustoms()`가 읽는 이름, `ilspycmd` 실측), 원자적 쓰기의 잔여 `*.txt.tmp`·`.hwa-cache.tmp`, `.hwa-cache`. 사용자가 넣은 다른 파일(`.md`, `.jpg` 등)은 남기고, 폴더는 비었을 때만 지운다.
  - 3회차에는 캐시에 적힌 이름만 지웠으나 4회차에 폴더 목록 기준으로 바꿨다. 이번 실행에 BMS가 실패해 "보존"된 난이도의 `.txt`나 이전 캐시 버전에서 쓴 `.txt`는 새 캐시에 없어서, 원본을 지워도 `.txt`가 남아 곡 선택 화면에 계속 보였기 때문이다.
  - `.hwa-cache`는 맨 마지막에, 다른 소유 파일이 모두 지워졌을 때만 지운다. 잠긴 파일 때문에 일부만 지워진 폴더도 다음 실행에서 다시 "모드가 만든 폴더"로 인식해 재시도하게 하기 위함이다.
  - 실행 전에 `hwa/` 폴더 자체가 없었으면 정리를 건너뛴다. `persistentDataPath`(`LocalLow\D-CELL GAMES\UNBEATABLE`)는 설치 위치와 무관하게 공유되므로, 새로 깐 두 번째 설치본(예: 다운그레이드 사본)이 첫 실행에서 모든 변환 곡을 지우는 일을 막는다. `hwa/`가 서로 다른 곡 목록을 가진 설치본 두 개를 번갈아 쓰면 서로의 곡을 정리하지만, 지워지는 것은 전부 `hwa/<곡>`에서 다시 만들 수 있는 사본이라 다음 실행에서 재변환된다. 끄려면 `MelonPreferences` `PruneOrphanedSongs = false`.
- **고속 파서·타이밍·익스포터 (`BmsChart.cs`, `BmsParser.cs`, `BmsTiming.cs`, `UnbeatableExporter.cs`):**
  - `BmsParser`는 제로-Regex 스캐너와 UTF-8/UTF-16 LE·BE BOM 감지를 사용하고, `BmsChart.MaxMeasure`는 O(1) 캐싱을 유지한다.
  - `BmsControlFlow.cs`(분기 `#RANDOM`/`#IF`·`#SWITCH` 풀기)는 리듬게임 모드 여덟 곳이 namespace만 다른 같은 파일이다. 한 곳만 고치지 말고, 고치면 GRC2의 `AuditRound26Tests`·`AuditRound35Tests`로 먼저 확인할 것. 버전이 오르면 `.hwa-cache`가 무효가 되어 기존 곡도 다시 변환된다.
  - BOM 없는 파일은 `BmsParser.IsValidUtf8`(Unicode Table 3-7 바이트 검사, 예외 없음)로 UTF-8 여부를 먼저 판별하고 아니면 Shift-JIS로 디코드한다(풀코스 3회차). 예전처럼 엄격한 `UTF8Encoding`의 `DecoderFallbackException`을 잡는 방식은 Shift-JIS 차트마다 예외 비용을 냈다. Shift-JIS 인코딩 조회는 `Lazy`로 한 번만 하고 실패(null)도 캐시한다. 게임 `UNBEATABLE_Data\Managed`에는 `I18N.CJK.dll`이 없어(실측) Mono에서는 조회가 실패해 UTF-8 대체 문자로 디코드될 가능성이 높다(**미확인**). 노트 종류를 정하는 `#WAV` 이름은 ASCII라 변환에는 영향이 없고 제목·아티스트 표시만 깨질 수 있다.
  - `#WAV` ID 길이에 따라 `CellWidth`(2 또는 3+)가 결정되더라도, 채널 `03`(16진 BPM)은 항상 2자리, `08`/`09`는 각각 `#BPM`/`#STOP` 키 길이(`BpmCellWidth`/`StopCellWidth`)를 사용한다.
  - `BmsTiming`은 평탄 배열 + O(log N) 이진 탐색 `GetTime` 및 `BpmTimeline` 중복 압축을 수행하며, 동일 `Frac`의 BPM-before-STOP 및 `ArrivalTime`/`DepartureTime` 분리를 보장한다.
  - `UnbeatableExporter`는 단일 `StringBuilder` 스트리밍, 무할당 정렬, 메타데이터 개행 새니타이징, `.tmp` 원자적 쓰기를 수행한다.
- **순수 로직 분리 (`ChartConversion.cs`, `ChartConversion.Files.cs`, `HwaCache.cs`, `ModMetadata.cs`):**
  - 난이도 판별·음원 선택·노트/홀드 페어링·채널 18 수집·캐시 직렬화·버전 상수를 Unity/MelonLoader 의존 없는 순수 C# 파일로 분리해 `UNBEATABLE.Tests`에서 직접 링크해 검증한다.

## 2. 핵심 훅 시그니처와 주입 파이프라인

- **Melon 특성 (`Main.cs`):**
  - `[assembly: MelonGame("D-CELL GAMES", "UNBEATABLE")]`
  - `[assembly: MelonInfo(typeof(UnbeatableModEntry), ModMetadata.Name, ModMetadata.Version, ModMetadata.Author)]` (`ModMetadata.Version`)
- **Harmony 대상 (`Patches.cs`):**
  - `Arcade.UI.SongSelect.ArcadeSongDatabase.Awake()` (`[HarmonyPrepare]` + `[HarmonyTargetMethod]` + `Prefix` + 방어적 `Postfix`). 풀코스 5회차부터 타입은 `UnbeatableModEntry.ResolveGameType`으로 런타임에 찾고(네임스페이스 이동 시 단순 이름 폴백), `Awake`는 매개변수 없는 오버로드만 찾으며(`Type.EmptyTypes`, 오버로드가 생겨도 정적 초기화에서 `AmbiguousMatchException`이 나지 않게), `Prefix(object __instance)`/`Postfix(object __instance)`는 `UnityEngine.Component`로 생존 여부를 확인한다. HarmonyX `2.10.2`는 클래스 인스턴스의 `__instance`를 타입 검사 없이 `ldarg.0`으로 넘긴다(`HarmonyManipulator` 디컴파일 실측).
  - 내부 필드/프로퍼티: `_loadCustomSongs` (`bool`), `customCategory` (`private static`), `SelectableCategories` (`List<BeatmapIndex.Category>`)
- **주요 소스 파일:**
  - **모드 (`UNBEATABLE custom mode\`):** `ModMetadata.cs`, `Main.cs`, `Patches.cs`, `SmokeTest.cs`, `HwaSongLoader.cs`, `HwaCache.cs`, `ChartConversion.cs`, `ChartConversion.Files.cs`, `UnbeatableExporter.cs`, `BmsChart.cs`, `BmsControlFlow.cs`, `BmsParser.cs`, `LegacyTextDecoder.cs`, `BmsTiming.cs`, `Polyfills.cs`
  - **CLI (`BmsToUnbeatable\`):** `Program.cs` (모드의 `ModMetadata`, `BmsChart`, `BmsControlFlow`, `BmsParser`, `LegacyTextDecoder`, `BmsTiming`, `UnbeatableExporter`, `ChartConversion`, `ChartConversion.Files` 링크)
  - **단위 테스트 (`UNBEATABLE.Tests\`):** `BmsConversionTests.*.cs`(파서·박자·내보내기·곡 폴더·캐시·전체 흐름), `TestModuleInit.cs` (217개 테스트)
  - **스모크 도구 (`tools\smoke\`):** `run.py`(설정 토글·로그 대기·단조 시계·요약 필터), `test_run.py`(Python `unittest` 8개 테스트, 게임 미실행)
- **게임이 커스텀 차트를 읽는 규칙 (`ilspycmd` 실측, 풀코스 4회차):** `ArcadeSongDatabase.LoadCustoms()`는 `CustomSongs`의 하위 폴더마다 `cover.png`·`video.mp4`·`video.webm`(둘 다 있으면 `webm`)과 `*.txt`를 읽고, 첫 `.txt`로 `BeatmapIndex.Song.CreateCustomSong`(곡 이름 `CUSTOM_<폴더명>`, 음원은 첫 `.txt`의 `AudioFilename`)을 만든 뒤 `.txt`마다 `AddBeatmapToCustomSong(beatmap, filePath, fileName)`을 부른다. 이 메서드는 **파일 이름**(소문자)에 들어 있는 `BeatmapIndex.difficulties` 첫 항목을 난이도로 쓰며, 없으면 `"Invalid difficulty"`, 같은 난이도가 이미 있으면 `"Duplicate difficulty"`를 던지고 `LoadCustoms()`가 삼킨다. `.txt` 안의 `Version:`은 난이도에 쓰이지 않는다. 그래서 모드는 항상 `<SelectableDifficulties 중 하나>.txt`로 내보내고, CLI는 목록 밖 `--difficulty`에 "다른 난이도로 붙거나 조용히 빠진다"고 경고한다.
- **MelonPreferences (`Main.cs`, 카테고리 `UNBEATABLE_Custom_Mode`):** `UnlockAll`(기본 `true`), `PruneOrphanedSongs`(기본 `true`, 풀코스 3회차), `SmokeTest`(기본 `false`, `v0.7.0`)
- **무인 점검 (`SmokeTest.cs`, `v0.7.0`):** `OnInitializeMelon`이 설정을 보고 `SmokeTest.Begin`을 부르고, `OnLateUpdate`가 매 프레임 `Tick`을 부른다(꺼져 있으면 bool 하나만 읽는다). 단계는 20초 대기 → 아케이드 메뉴 → 곡 목록 → `LoadCustomArcadeLevel` → 12초 관찰 → 판정 → 메뉴로 복귀다. 게임 타입은 불변 규칙 8대로 리플렉션으로만 부르며, 이름이 바뀌면 그 이름을 적은 `FAIL`이 남는다.
  - 소리는 `OnLateUpdate`에서 매 프레임 0으로 둔다. 게임이 매 프레임 음량을 되돌리기 때문이다. (`setVolume` `MethodInfo`와 인자 배열·`JeffBezosController` 타입은 캐싱해 프레임당 할당·리플렉션 탐색을 피한다.)
  - 판정 뒤에는 결과 화면의 "뒤로"와 같은 `LoadLevel(arcadeMenuScene)`으로 나간다. 그대로 두면 곡이 끝나 점수가 저장된다. 곡을 연 다음에 실패해도 같은 길로 나간다.
