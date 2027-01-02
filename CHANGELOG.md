# Changelog

All notable changes to this project will be documented in this file.

## [0.7.2] - 2027-01-02

플레이 동작은 그대로이며, 10회차 풀코스 리팩토링·감사 재실행(중복 제거·성능·경계 방어·빌드 경로 비노출·테스트 보강·문서 동기화) 변경입니다. (오프라인 빌드·단위 테스트 검증, 이번 회차 실기 게임 실행 점검은 미실시)

### 리팩토링 · 최적화
- `SmokeTest.cs`: `StartSong()`의 3회 LINQ `.ToList()` 체인을 단일 루프로 통합하고, `FindDatabase()` null 방어·`HasModCache` 경로 예외 격리·`Begin(null)` 가드·`Judge()` `_controller` 생존 확인·`Get()` null owner 가드·`Mute()` `setVolume` 미존재 시 재탐색 방지(`_setVolumeLookupDone`)·`Call()` 메서드 이름 선검사로 불필요한 `GetParameters()` 할당 제거를 적용했습니다.
- `BmsParser.cs`: `ParseDirectiveLine`을 ASCII 첫 글자 기반 `switch`로 리팩토링해 비대상 헤더 줄에서 최대 7회의 `StartsWith(..., OrdinalIgnoreCase)` 비교를 제거했습니다.
- `HwaSongLoader.cs` / `BmsToUnbeatable/Program.cs`: `ExportChart`의 하드코딩 `"hwa"`를 `ModMetadata.Author` 상수로 통합하고, CLI `TryResolveDifficulty`에서 `--difficulty` 트리밍을 검증·경고·반환 전 단계에 일관되게 적용했습니다.
- `HwaCache.cs`: 미디어 파일명 상수 및 `CacheDelimiterChars`를 클래스 상단으로 정리했습니다.
- `ChartConversion.cs`: `PairAndResolveNotes`에서 단조 비감소 `TimeMs`를 추적해 이미 정렬된 채보의 불필요한 `O(N log N)` 정렬을 생략했습니다.
- `ChartConversion.Files.cs`: `FindStageCover`의 경로 예외 필터를 `IsInvalidPathException` 헬퍼로 통합하고, 플랫폼 경로 비교(`PathComparison`) 기준으로 중복 `#STAGEFILE` 후보 재조회를 건너뛰도록 최적화했습니다.
- `BmsToUnbeatable/BmsToUnbeatable.csproj`: `Deterministic` 및 `PathMap`을 추가해 CLI DLL(PDB 경로)에도 로컬 빌드 폴더 경로가 남지 않도록 정리했습니다.

### 수정
- `HwaCache.cs`: 수동 편집된 `.hwa-cache`를 읽는 `TryParseEntry`에서도 `\0` 포함 줄을 거부하도록 `Save`와 대칭화했습니다.
- `ChartConversion.cs`: `ResolveDifficulty`에서 `int` 범위를 넘는 끝 숫자(예: `hwa999999999999999999999.bms`)가 "숫자가 없다"가 아니라 "1-6 난이도 범위 밖" 경고로 안내되도록 보강했습니다.
- `tools/smoke/run.py`: `time.monotonic()` 단조 시계 적용, `pid()`/`taskkill` 타임아웃 및 `OSError`/`SubprocessError` 격리, 이전 `Latest.log` 삭제 실패 시 오판(거짓 PASS) 방지 중단, `--timeout <= 0` 검증, `filter_summary_lines` 순수 헬퍼 분리를 적용했습니다.

### 테스트 · 문서
- `UNBEATABLE.Tests`: 파서 대소문자/비대상 분기·빈 헤더, 캐시 `\0` 로드 거부·사용자 파일 폴더 보존, 끝 숫자 `int` 오버플로 경고, 중복 커버 후보, 정렬 생략/홀드 정렬, `ReplaceFileAtomically` 신규 이동, `LegacyTextDecoder` 경계, `BmsTiming` 외삽 테스트 10건을 추가했습니다(총 217개 통과).
- `tools/smoke/test_run.py`: `filter_summary_lines`, `VERDICT_RE`, `pid()` 파싱·예외 처리 테스트 3건을 추가했습니다(총 8개 통과, 게임 미실행).
- `AGENTS.md`, `docs/handover/*`: 테스트 수(217개 + Python 8개) 및 최신 검증 상태를 동기화했습니다.

## [0.7.1] - 2027-01-02

플레이 동작은 그대로이며, 10회차 풀코스 리팩토링·예외 격리·최적화·테스트 보강·문서 동기화 버전입니다. (오프라인 빌드·단위 테스트 검증, 이번 회차 실기 게임 실행 점검은 미실시)

### 리팩토링 · 최적화
- `SmokeTest.cs`: 매 프레임 실행되는 `Mute()`의 `setVolume` 리플렉션 탐색 및 인자 배열 할당을 캐싱하고, `JeffBezosController` 타입 캐싱·`GetBus` 탐색 예외 격리·`CustomPath` null/공백 가드·`HwaCacheStore.CacheFileName` 상수 공유·`Step.Stage` Unity 객체 생존 확인을 추가했습니다.
- `ChartConversion.Files.cs` / `HwaCache.cs` / `HwaSongLoader.cs`: `.txt` 확장자 판별(AppleDouble `._*.txt` 포함)을 `ChartConversion.HasTxtExtension`으로 통합하고, `HwaCacheStore.TryDeleteIfExists`로 중복 `File.Exists` 조회 없이 실제 삭제 시에만 로그를 남기도록 정리했습니다.
- `UnbeatableExporter.cs`: `TryDeleteTempFile`·`ReplaceFileAtomically`를 단일 `FileInfo` 조회 패턴으로 단순화하고, `WriteHeader`의 도달 불가능한 `songFolder` 공백 분기를 제거했습니다.
- `BmsToUnbeatable/Program.cs`: `DefaultDifficulty`/`DefaultCreator` 상수를 추출하고 명시적 `--creator` 값을 트리밍하도록 정리했습니다.
- `HwaSongLoader.cs`: `SongCharts.Claim`에서 빈 `StageCoverFile`을 목록에 추가하지 않도록 정리했습니다.
- `BmsParser.cs`: 빈 줄·공백 줄·`#`로 시작하지 않는 주석 줄에 대한 `rawLine.Trim()` 할당을 건너뛰고, `#BPM` 지시어의 중복 접두사 비교를 제거했습니다.

### 수정
- `HwaSongLoader.cs` / `ChartConversion.cs` / `ChartConversion.Files.cs`: 선택 미디어 복사(`ArgumentException`/`NotSupportedException`), 난이도 정규식 타임아웃(`RegexMatchTimeoutException`), `FindStageCover` 잘못된 `songDir` 경로 예외를 격리했습니다.
- `HwaCache.cs`: 캐시 엔트리 구분자 검사에 `\0` 거부 및 `IndexOfAny`를 적용했습니다.
- `tools/smoke/run.py`: `UserData/`·`Mods/` 디렉터리 미존재 시 자동 생성, `Latest.log` 읽기 `OSError` 격리, TOML 섹션 추가 시 빈 줄 구분 처리를 보강했습니다.

### 테스트 · 문서
- `UNBEATABLE.Tests`: `HasTxtExtension`, `TryDeleteIfExists`, 캐시 `\0` 거부, `FindStageCover` 잘못된 경로, `SelectAudioFile` 타이브레이크, 범위 밖 끝 숫자, `BmsParser` 주석/공백 스킵 및 `#STOP` 전각 공백, `BmsChart` 중복 레이어/셀 폭, `UnbeatableExporter` 높이/홀드 경계 테스트 17건을 추가했습니다(총 207개 통과).
- `tools/smoke/test_run.py`: `switch_on` 설정 편집 로직 단위 테스트 5건을 추가했습니다(게임 미실행).
- `README.en.md`, `README.ja.md`, `README.zh-CN.md`: `SmokeTest` 기능 섹션을 `README.md`와 동기화했습니다.
- `AGENTS.md`, `docs/handover/*`: 테스트 수(207개 + Python 5개)와 최신 검증 상태·커밋 안내를 동기화했습니다.

## [0.7.0] - 2027-01-02

### 추가
- 무인 점검(스모크 테스트)을 모드 안에 합쳤습니다. 설정 `SmokeTest`를 `true`로 바꾸고 게임을 켜면 모드가 소리 없이 아케이드 메뉴를 열고 변환된 곡 하나를 12초 동안 플레이한 뒤, 로그에 `[SmokeTest] PASS` 또는 `FAIL`을 남기고 메뉴로 돌아갑니다. 기본은 꺼짐이고, 꺼져 있으면 아무 일도 하지 않습니다.
- 점검할 때 `Mods`에 잠깐 넣던 도우미 모드(`zz_smoke_play.dll`)는 없앴습니다. `tools/smoke/run.py`는 이제 설정만 켜고 끕니다.

### 확인
- 이 버전으로 게임을 켜서 점검이 `PASS`까지 가는 것을 확인했습니다(변환곡 99노트, 12초 재생). 시험 188개 통과.
- 같은 날 나온 0.6.3의 변경을 모두 담고 있습니다.

## [0.6.3] - 2027-01-02

플레이 동작은 그대로입니다.

### 리팩토링 · 최적화
- 664줄이던 `ChartConversion.cs`를 차트 변환 로직(`ChartConversion.cs`, 406줄)과 파일·폴더·에셋 도우미(`ChartConversion.Files.cs`, 265줄)로 나눴습니다(공개 API 동일).
- `HwaSongLoader.ConvertOne`의 캐시 적중 확인에서 기존 `.txt` 파일명 집합을 재사용하고, `SyncCover`·`SyncOptionalMedia`의 오래된 미디어 삭제 로직을 `RemoveStaleMediaIfExists`로 통합했습니다.
- `ChartConversion.CopyIfChanged`와 `HwaCacheStore.TryDelete`에서 중복 `File.Exists` 호출을 단일 `FileInfo` 조회로 줄였습니다.
- `BmsParser.cs`의 `MaxInitialReadBufferBytes` 위에 잘못 놓여 있던 XML 주석(`info.txt` 언급 포함)을 `ReadAllBytesShared`로 옮기고 현재 용도에 맞게 정리했습니다.

### 수정
- `BmsToUnbeatable` CLI의 `--difficulty " auto "`처럼 앞뒤 공백이 붙은 `auto` 값도 `TryNormalizeDifficulty`와 동일하게 트리밍하여 인식하도록 수정했습니다.

### 확인
- xUnit 단위 시험 188개 통과, CLI Release 빌드(`-warnaserror`) 경고·오류 0개, MelonLoader 모드(`net472`) Release 빌드 성공. Build ID `27282936` 일치 확인.

## [0.6.2] - 2027-01-02

플레이 동작은 그대로입니다.

### 리팩토링
- 2천 줄이 넘던 시험 파일을 주제별 여섯 개로 나누고, 명령줄 변환기의 인자 해석과 쓰지 않는 변수를 정리했습니다.

### 확인
- 시험 188개 통과.

## [0.6.1] - 2027-01-01

플레이 동작은 그대로입니다.

### 리팩토링
- `BmsParser.DecodeRaw`의 BOM 판별을 `ByteOrderMarks` 표로, `IsValidUtf8`의 글자 길이 계산을 `Utf8TrailLength`로, `Main.ResolveGameType`을 `IsGameAssembly`·`GetLoadableTypes`로 나눴습니다.

### 확인
- 무작위 바이트·채보 64,000건을 이전 버전과 견줘 결과가 같습니다. 시험 188개 통과.

## [0.6.0] - 2026-12-31

### 리팩토링
- `BmsControlFlow.cs`의 100줄 넘는 분기 처리 함수를 `BranchState` 클래스로 나눴습니다. `#RANDOM`·`#IF`·`#SWITCH`를 읽는 결과는 그대로입니다(이전 버전과 제어 구문 6,000개, 실제·무작위 채보 1,500여 개를 견줘 차이 0). 여덟 모드가 namespace만 다른 같은 파일을 씁니다.

## [0.5.11] - 2026-12-31

### Changed
- **리팩토링 및 중복 제거 (1~3회차):**
  - `BmsParser.cs`(`ParseBpmDirective`), `HwaSongLoader.cs`(`CollectSortedBmsFiles`), `BmsToUnbeatable/Program.cs`(`TryResolveOutputRoot`·`RunConversion`), `Patches.cs`(`LogBindingSummary`)의 긴 메서드를 분리했습니다.
  - `BmsParser.IsAsciiAlphanumeric`에서 `IsAsciiDigit`을, `BmsChart.IsEmptyToken`에서 `IsAllZeros`를, `ChartConversion.cs`에서 `LogOutOfRangeTime` 공통 경고 헬퍼를 재사용했습니다.
- **성능·할당 최적화 (6회차):**
  - `BmsTiming.CollectEvents`에서 이벤트가 2개 이상일 때만 정렬하도록 변경하고, `HwaCache.IsManagedBaseFileName`에서 `Path.GetExtension` 문자열 할당 없이 `EndsWith`로 직접 비교했습니다(AppleDouble `._music.ogg` 정리 보존).

### Fixed
- **정리 경로·업데이트 내성·파일 I/O 경계 보강 (4~5, 7회차):**
  - `HwaCache.DeleteOwnedFiles`에 `Directory.Exists(outDir)` 가드를, `UnbeatableExporter.TryDeleteTempFile`의 `File.Exists`를 `try` 블록 안으로 이동했습니다.
  - `Main.cs`/`Patches.cs`: `IsWritableBoolField`에 `requireStatic` 계약을 추가해 `UnlockAll`(static)과 `_loadCustomSongs`(instance) 오바인딩을 방지하고, `ResolveField`/`ResolveProperty`의 빈 이름·`ArgumentNullException` 방어를 추가했습니다.
  - `BmsParser.ReadAllBytesShared`에 2GB 초과(`stream.Length > int.MaxValue`) 가드를, `UnbeatableExporter.GetFolderName`에 null/빈 문자열 안전 반환을, `HwaCache.Load`/`TryParseEntry`에 null 줄 방어를 추가했습니다.

### Tests
- `UNBEATABLE.Tests`: `GetFolderName` null/빈 문자열/끝 구분자, `DeleteOwnedFiles` 미존재 폴더·AppleDouble 오디오 정리, `BmsParser.ReadAllBytesShared` 빈 파일·공유 잠금 읽기, `BmsTiming` 단일 이벤트/빈 토큰, `BmsChart.IsEmptyToken` 테스트 5건 추가(총 188개 통과).

## [0.5.10] - 2026-12-31

### Changed
- **리팩토링 및 중복 제거 (1~3회차):**
  - `UnbeatableExporter.TryDeleteTempFile` 공통 헬퍼를 추출해 `UnbeatableExporter.cs`·`HwaCache.cs`·`ChartConversion.cs`의 임시 파일 정리 중복 블록 4곳을 통합하고, `UnbeatableExporter.cs`·`BmsTiming.cs`의 매직 상수(`OsuYCenter`, `HitObjectCircle`, `HitObjectHold`, `Channel18RealTurnHitSound`, `Channel18NothingHitSound`, `MsPerMinute`, `MsPerMeasureAtOneBpm`, `StopUnitsPerMeasure`, `DefaultBpm`, `BpmDedupEpsilon`)에 이름을 부여했습니다.
  - `ChartConversion.cs`의 확장자 검색을 `FindExtensionIndex`로 통합하고 끝 숫자 난이도 파싱을 `TryParseTrailingDifficultyIndex`로 분리했으며, `BmsParser.cs`에 `using System.Collections.Generic;` 및 `#BPM` `TrimSlice(line, 5)`를 적용했습니다.
  - `HwaCacheStore`의 미디어 파일명 상수(`CoverFileName`, `VideoMp4FileName`, `VideoWebmFileName`)를 `HwaSongLoader.cs`와 공유하고, `BmsToUnbeatable/Program.cs`의 `LogWarn`·`TryHandleMetaFlag` 헬퍼로 중복을 제거했습니다.
- **성능·할당 최적화 (6회차):**
  - `BmsParser.TryParsePositive`의 중복 `Trim()`, `ChartConversion.ResolveDifficulty`의 `MatchCollection` 할당(`Match`/`NextMatch` 루프로 전환), `ChartConversion.cs`의 미사용 `System.Linq` import를 제거했습니다.
  - `HwaSongLoader.cs`(`ConvertOne`·`PruneOrphanedSongs`·`SyncSongOutputs`)와 `HwaCache.cs`(`Save`)의 LINQ 호출을 직접 루프·배열·`Sort`로 교체하고, `UnbeatableExporter.BuildTimeline`의 정렬 람다를 `static`으로 지정했습니다.

### Fixed
- **예외 격리·경계 가드·업데이트 내성 보강 (4~5회차):**
  - `HwaSongLoader.cs`: `GameRootDirectory`/`Application.persistentDataPath` 조회를 `try/catch`로 격리하고, `PruneOrphanedSongs`에서 끝 경로 구분자 안전을 위해 `UnbeatableExporter.GetFolderName`을 사용하도록 통일했습니다.
  - `HwaCache.cs`: `IsManagedFileName`의 재귀 `.tmp` 제거를 1회(`IsManagedBaseFileName`)로 제한해 `music.ogg.tmp.tmp` 같은 중첩 임시 파일을 모드가 생성한 파일로 오판하지 않도록 수정했습니다.
  - `BmsChart.cs`: `LcmCapped`를 나눗셈 기반 오버플로 방지 비교(`reduced > cap / b`)로 보강했습니다.
  - `UnbeatableExporter.cs`: `ClearReadOnly`에 null/공백 가드를 추가하고, `SanitizeHeaderValue`에서 `\r`/`\n`뿐 아니라 `\0`도 제거했습니다.
  - `BmsToUnbeatable/Program.cs`: 명시적으로 공백만 지정한 `--out`/`--difficulty`와 `--out` 미지정 시 빈 `UserProfile`을 명확한 오류 메시지로 거부하도록 보강했습니다.
  - `Main.cs` / `Patches.cs`: `ResolveGameType`에서 null/동적 어셈블리(`IsDynamic`) 스킵·빈 이름 가드·`GetTypes()` 예외 격리를 추가하고, `IsWritableStaticBoolProperty`로 정적 setter 검증을 강화했습니다. `SelectableCategories`/`Instance` 프로퍼티에도 후보명 폴백을 추가하고, `AppendCustomCategory`의 `Activator.CreateInstance` 복제 실패 시 제자리 추가 폴백 및 폴백/누락 멤버 경고를 추가했습니다.
- **플랫폼·인코딩·경계 감사 (7회차):**
  - `ChartConversion.cs`: `CopyIfChanged`의 동일 경로 비교를 플랫폼에 맞게(`Windows: OrdinalIgnoreCase`, `POSIX: Ordinal`) 조정하고, `ResolveStageCoverFileName`에서 AppleDouble(`._*.png`)을 거부하며, `FindStageCover`에 `Path.GetFullPath` 기반 폴더 경계 재검증을 추가했습니다.
  - `HwaCache.cs`: `.hwa-cache` 저장 시 `UnbeatableExporter.Utf8NoBom`을 명시해 런타임 간 인코딩·BOM 동작을 통일했습니다.
  - `LegacyTextDecoder.cs`: `LooksLikeDamagedUtf8`의 비율 비교를 `long` 캐스트로 전환해 이론상 `int` 오버플로를 방지했습니다.

### Tests
- `UNBEATABLE.Tests`: 중첩 `.tmp` 비관리 판정, `.hwa-cache` UTF-8 무BOM 및 난이도순 정렬, AppleDouble `#STAGEFILE` 거부/`FindStageCover` 스킵, 헤더 `\0` 제거, `ClearReadOnly`/`TryDeleteTempFile` 경계, 복수 난이도 단어 마지막 매치, `#BPM` 탭·공백 파싱, 미디어 파일명 상수 정합성, 끝 구분자 고아 폴더 선별 테스트 15건 추가(총 183개 통과).

## [0.5.9] - 2026-12-31

### Changed
- **리팩토링 및 중복 제거 (1~3회차):**
  - `BmsParser.cs`, `ChartConversion.cs`, `BmsToUnbeatable/Program.cs`의 긴 메서드(`ParseContent`, `BuildNotes`, CLI 인자·난이도 처리)를 역할별 헬퍼로 분리했습니다.
  - `HwaSongLoader.cs`, `HwaCache.cs`, `Patches.cs`의 긴 메서드(`ConvertAll`, `ConvertOne`, `ConvertChart` 캐시 판정, `Load` 라인 파싱, `Postfix` 카테고리 추가)를 분리했습니다.
  - `IsFinite`/`IsFinitePositive`/`IsExportableTime`(`BmsTiming.cs`), `GetFolderName`/`ReplaceFileAtomically`/`ClearReadOnly`(`UnbeatableExporter.cs`), `TryDelete`(`HwaCache.cs`), `IsWritableBoolField`/`ResolveField`/`ResolveProperty`(`Main.cs`) 공통 헬퍼를 재사용하도록 중복을 제거했습니다.
- **성능·할당·문화권 불변성 점검 (6회차):**
  - `ChartConversion.cs`: `Path.GetInvalidFileNameChars()` 캐싱, `ChannelMap`의 `StringComparer.Ordinal` 명시, `SelectAudioFile` 단일 패스 무할당 스캔, `IsMacAppleDouble` 무할당 검사, `ResolveDifficulty` 경고 분기 내부로 파일명 추출 이동, 경고 메시지 `CultureInfo.InvariantCulture` 명시. (`DifficultyWordRegex`는 Mono 기동 비용 방지를 위해 의도적으로 `RegexOptions.Compiled` 미사용 유지, `IgnoreCase | CultureInvariant` + `250ms` 타임아웃 유지.)
  - `BmsParser.cs`: `TrimSlice` 헬퍼로 `Substring(...).Trim()` 이중 할당 제거.
  - `HwaSongLoader.cs`: `channel18Events.Count(...)` LINQ 호출을 단순 루프로 교체.
  - `BmsToUnbeatable/Program.cs`: 콘솔 BPM 출력에 `CultureInfo.InvariantCulture` 적용.

### Fixed
- **예외 격리·업데이트 내성·null 가드 점검 (4~5회차):**
  - `HwaSongLoader.cs`: `ConvertAll` null 로거 방어, 선택 미디어(`cover.png`/`video.mp4`/`video.webm`) 복사 실패를 경고로 격리해 오래된 차트 정리가 중단되지 않도록 수정.
  - `BmsParser.cs`: `ReadAllBytesShared` 초기 `MemoryStream` 용량을 1MB로 상한해 비정상 대용량 파일 사전 과다 할당 방지.
  - `UnbeatableExporter.cs` / `BmsTiming.cs` / `ChartConversion.cs`: `null`/공백 인자 방어 추가(`Export`, `BmsTiming`, `BuildNotes`, `CollectChannel18Events`, `ResolveDifficulty`).
  - `BmsToUnbeatable/Program.cs`: `Path.Combine(outRoot, ...)`을 `try/catch` 내부로 이동해 잘못된 `--out` 경로에서 스택 트레이스 대신 오류 메시지를 출력하도록 수정.
  - `Main.cs` / `Patches.cs`: `ResolveGameType`의 `Type.GetType`·`assembly.GetName()` 예외 격리, `m_unlockAll` 후보 추가, `AwakeMethod` 탐색(`ResolveParameterlessMethod`)·`GetField`(`AmbiguousMatchException`)·`Application.version` 조회 예외 격리.
- **파일 I/O 공유 잠금·원자적 쓰기·크로스플랫폼 이름 방어 (7회차):**
  - `BmsParser.cs` / `HwaCache.cs`: `ReadAllLinesShared` 도입으로 `.hwa-cache` 읽기 시 쓰기 공유 잠금을 허용하고, `HwaCacheStore.IsManagedFileName`이 모든 관리 대상 파일의 `.tmp` 잔여물도 정리하도록 확장.
  - `UnbeatableExporter.cs` / `HwaCache.cs`: 원자적 교체 전 대상 및 `.tmp` 파일의 읽기 전용 속성을 해제해 교체 실패를 방지.
  - `ChartConversion.cs`: `CopyIfChanged`를 공유 읽기 + `.tmp` 원자적 교체(수정 시각 보존) 방식으로 전환하고, `IsValidSongFolderName`에 `CLOCK$` 및 크로스플랫폼 금지 문자(`< > : " / \ | ? *`, ASCII 제어 문자 `< 0x20`) 거부 추가.

### Tests
- `UNBEATABLE.Tests`: 공유 잠금 캐시 읽기, 읽기 전용 `.hwa-cache`/`.txt`/`.tmp` 덮어쓰기, 공유 읽기 원자적 복사, 잔여 미디어 `.tmp` 정리, `CLOCK$`/제어문자/금지 문자 거부, 단일 패스 오디오 우선순위, `null`/공백 가드, `de-DE` 문화권 불변성, 혼합 경로 구분자 AppleDouble 무시, 1MB 초과 `ReadAllBytesShared` 등 테스트 27건 추가(총 168개 통과).

## [0.5.8] - 2026-12-30

플레이 동작은 그대로이고, 코드 구조만 정리한 버전입니다.

### Changed
- 변속·정지 시간표를 만드는 133줄짜리 코드를 이벤트 모으기와 시간 누적으로 나눴습니다(`BmsTiming.cs`). 무작위로 만들거나 일부러 망가뜨린 채보 3,000개에서 고치기 전과 결과가 모두 같습니다.

### 검증
- **게임에서 확인(2026-12-30, MelonLoader 0.7.5):** 커스텀 곡 플레이 시작과 노트 표시가 정상이었습니다(`tools/smoke/run.py` PASS, 곡 끝까지는 치지 않음).

## [0.5.7] - 2026-12-29

플레이 동작은 그대로이고, 코드 구조만 정리한 버전입니다.

### Changed
- `HwaSongLoader.ConvertOne`과 `UnbeatableExporter.Export`를 단계별 함수로 나눴습니다. 무작위 채보 3,000개, 일부러 망가뜨린 채보 1,500개, 설치된 실제 채보 29개에서 고치기 전과 결과가 모두 같습니다.

### 검증
- **게임에서 확인(2026-12-29):** 커스텀 곡 플레이 시작과 노트 표시가 정상이었습니다(`tools/smoke/run.py` PASS, 곡 끝까지는 치지 않음).

## [0.5.6] - 2026-12-28

### Fixed
- **`#RANDOM`/`#IF`·`#SWITCH` 분기가 있는 채보에서 모든 분기의 노트가 한꺼번에 들어가 겹치던 문제 (`BmsParser.cs`):** 분기를 몰라 모든 마디 줄을 읽었습니다(게임·CLI 공통). 이제 1번 분기(`#SETRANDOM n`·`#SETSWITCH n`이면 n번)만 읽어 매번 같은 차트가 나옵니다. 분기를 푸는 `BmsControlFlow.cs`는 리듬게임 모드 여덟 곳이 같은 파일을 씁니다.
- **읽기 전용 곡 파일을 고치거나 지워도 게임에 남던 문제 (`ChartConversion.cs`):** 읽기 전용 음원·그림을 `CustomSongs`로 복사하면 복사본도 읽기 전용이 되어, 다음에 바꾼 파일로 덮어쓰지도 못 쓰는 파일을 지우지도 못했습니다. 전에 만들어진 읽기 전용 복사본도 정리됩니다.
- `UNBEATABLE.Tests`: 회귀 테스트 2건 추가(총 141개). 무작위로 만든 분기 구조 20만 개를 따로 계산한 답과 맞춰 모두 같았고, 짝이 깨진 입력 30만 개에서 예외가 없었습니다. 설치된 곡에는 분기가 있는 채보가 없어 지금 곡은 달라지지 않습니다.

## [0.5.5] - 2026-12-27

### Fixed
- **맥에서 옮긴 곡 폴더에서 엉뚱한 파일을 고르던 문제 (`ChartConversion.cs`):** macOS가 USB·네트워크 폴더에 남기는 부속 파일(`._chart.bms`)은 확장자가 진짜와 같고 이름순 맨 앞이라, 진짜 대신 골라져 변환이 실패했습니다. 이제 `._`로 시작하는 파일은 무시합니다.
- **맥에서 압축한 곡의 한글이 깨지던 문제 (`BmsParser.cs`):** 맥은 한글을 자모로 풀어(`ㅂㅗㅁ`) 저장해, 폴더 이름으로 만든 제목이 깨져 보이고 `제목` 같은 낱말을 알아보지 못했습니다. 읽을 때 한 글자로 합칩니다.
- `UNBEATABLE.Tests`: 회귀 테스트 3건 추가(총 139개).

## [0.5.4] - 2026-12-27

### Fixed
- `BmsParser.cs`: 다른 프로그램이 쓰기로 열어 둔 BMS를 못 읽던 문제. 편집기를 켜 둔 채 곡을 고르면 "다른 프로세스에서 사용 중"으로 변환이 실패했습니다(게임·CLI 공통).
- `UNBEATABLE.Tests`: 회귀 테스트 1건 추가(총 136개).

## [0.5.3] - 2026-12-27

### Fixed
- `LegacyTextDecoder.cs`(신규)·`BmsParser.cs`: UTF-8이 아닌 BMS를 게임 안에서 읽지 못하던 문제. 게임의 Mono에는 `I18N.CJK.dll`이 없어 `Encoding.GetEncoding("shift_jis")`가 `NotSupportedException`이고(게임 폴더의 Mono 엔진만 띄워 확인), 그래서 UTF-8로 깨진 채 읽었습니다. 이제 Windows의 `MultiByteToWideChar`로 읽습니다.
- 한국어(CP949) BMS를 반각 가타카나로 읽던 문제(게임·CLI 공통). 두 인코딩 중 그 언어에 자연스러운 쪽을 고릅니다. 몇 바이트만 깨진 UTF-8 파일은 UTF-8로 읽습니다.

### Changed
- `ModMetadata.cs` / `BmsToUnbeatable.csproj`: `0.5.3`.
- `UNBEATABLE.Tests`: 회귀 테스트 7건 추가(총 135개).

### Verification
- 곡 제목 52개를 여섯 인코딩으로 저장해 원문과 대조(모두 일치), 깨뜨린 채보 416,000회에서 예외 0. Release 빌드 경고 0 / 오류 0.

## [0.5.2] - 2026-12-26

패치 버전 업: 10회차 심층 풀코스 감사 — UTF-32 BOM 선감지, 정규식 타임아웃, `CONIN$`/`CONOUT$` 예약명·null 안전성, 무할당 확장자 판별, 홀드/리플렉션 경계값 방어.

### Fixed
- `BmsParser.cs`: `DecodeBmsBytes`에서 4바이트 UTF-32 LE(`FF FE 00 00`)·BE(`00 00 FE FF`) BOM을 2바이트 UTF-16 BOM보다 먼저 판별하도록 수정해 UTF-32 LE BMS 파일이 UTF-16 LE로 오디코딩되던 문제 해결.
- `ChartConversion.cs`: `DifficultyWordRegex`에 `250ms` 타임아웃을 명시하고, `WindowsReservedNames`에 `CONIN$`/`CONOUT$`를 추가하며, `SelectAudioFile`/`FindStageCover`/`SelectStaleChartFiles`/`KeepsPreviousChart`/`StripHoldEndSuffix`에 null·공백 안전 가드 추가.
- `HwaSongLoader.cs`: `ConvertOne`에서 경로 끝 구분자를 정리한 뒤 `ChartConversion.IsValidSongFolderName`으로 폴더명을 검증하고 비정상/예약 폴더는 경고 후 건너뛰도록 방어.
- `UnbeatableExporter.cs`: `Export` 직접 호출 시 `IsHoldType == true`이면서 `EndTimeMs == null`인 불완전 홀드 노트를 건너뛰도록 방어.
- `HwaCache.cs`: `SelectOrphanedSongFolders`와 `Save`에 null 인자 안전 가드 추가(기존 캐시 파일 보존).
- `Main.cs`: `TryEnableUnlockAll`의 `GetProperty` 호출을 후보별 `try/catch (AmbiguousMatchException)`으로 격리해 첫 후보가 모호해도 후속 후보 탐색을 계속하도록 수정.

### Changed
- `ChartConversion.cs` / `HwaSongLoader.cs`: `IsAudioFile`/`IsBmsFile` 무할당(`EndsWith`, `StringComparison.OrdinalIgnoreCase`) 헬퍼를 도입하고 `SelectAudioFile`·`ConvertOne`·`PruneStaleAudio`의 파일별 `Path.GetExtension().ToLowerInvariant()` 문자열 할당 및 LINQ 오버헤드 제거.
- `ModMetadata.cs` / `BmsToUnbeatable.csproj`: `0.5.2`.
- `UNBEATABLE.Tests`: UTF-32 LE/BE BOM 디코딩, `CONIN$`/`CONOUT$` 예약명·커버 거부, 확장자 헬퍼 대소문자/null·빈값, `ChartConversion`/`HwaCache` null 안전성, `EndTimeMs` 없는 홀드 노트 스킵 회귀 테스트 20건 추가(총 128개).

### Verification
- Steam Build ID `27282936` 재대조(`StateFlags=4`, `AutoUpdateBehavior=0`). xUnit 128개 통과 및 모드(`net472`), CLI(`net10.0`), 테스트(`net8.0`) Release 빌드 경고/오류 0개 확인(게임 미실행).

## [0.5.1] - 2026-12-26

패치 버전 업: 10회차 심층 풀코스 감사 — Windows 예약명/끝 점·공백 방어, `File.Replace` 원자적 교체, 파괴 싱글턴 오차단 방어, 캐시 무결성·경고 스로틀링 강화.

### Fixed
- `ChartConversion.cs`: `IsValidSongFolderName`이 Windows 예약 장치명(`CON`, `PRN`, `AUX`, `NUL`, `COM1`–`COM9`, `LPT1`–`LPT9`, 확장자 포함)과 끝 점(`.`)·끝 공백을 거부하도록 보강(결과적으로 `ResolveStageCoverFileName` 및 CLI `--difficulty`도 동일 보호).
- `Patches.cs`: `Prefix`에서 파괴된 Unity 싱글턴(`!IsAlive(current)`)이 남아 있을 때 새 생존 `ArcadeSongDatabase` 활성화를 오차단하지 않도록 `IsAlive(current)` 검사로 변경하고, `SelectableCategories`/`Instance` 프로퍼티 조회에 `AmbiguousMatchException` 격리 헬퍼(`ResolveProperty`) 추가.
- `UnbeatableExporter.cs`: `Export` 직접 호출 시 잘못된 `SideIndex`(0/1 외)를 건너뛰어 `currentSide` 상태 오염을 차단하고, 기존 `.txt` 교체 시 `File.Delete`+`File.Move` 대신 `File.Replace(..., ignoreMetadataErrors: true)` 원자적 교체 사용.
- `HwaCache.cs`: 기존 `.hwa-cache` 교체 시 `File.Replace(..., ignoreMetadataErrors: true)` 원자적 교체 사용, `Load`에서 음수 `BmsLastWriteUtcTicks` 거부 및 선택적 `onWarning` 콜백으로 예외 메시지 전달, `Save`에서 `|`·`\r`·`\n` 구분자/개행이 포함된 엔트리 건너뛰기.
- `HwaSongLoader.cs`: `HwaCacheStore.Load`의 읽기 오류를 경고 로그로 전달하고, 비정상 BMS에서 대량 경고가 발생해도 시작이 지연되지 않도록 차트당 경고 20건 스로틀링 및 억제 건수 요약 출력 추가.

### Changed
- `ChartConversion.cs`: `BuildNotes` 및 `CollectChannel18Events`에서 마디별 `ContainsKey`를 `TryGetValue`로 교체하고 `chans.ContainsKey(channel)` 선검사로 불필요한 중복 딕셔너리 조회 축소.
- `ModMetadata.cs` / `BmsToUnbeatable.csproj`: `0.5.1`.
- `UNBEATABLE.Tests`: Windows 예약명/끝 점·공백 거부 및 허용 접두명, 예약명 `.png` `#STAGEFILE` 거부, 음수 `BmsLastWriteUtcTicks`/잠긴 캐시 경고 콜백, 캐시 구분자·개행 주입 방어/원자적 교체, `SideIndex` 가드/`Export` 원자적 교체 단위 테스트 추가(총 108개).

### Verification
- Steam Build ID `27282936` 재대조(`StateFlags=4`, `AutoUpdateBehavior=0`). xUnit 108개 통과 및 모드(`net472`), CLI(`net10.0`), 테스트(`net8.0`) Release 빌드 확인(게임 미실행).

## [0.5.0] - 2026-12-26

마이너 버전 업: 10회차 풀코스 감사 — 진단 피드백 명확화·비유한 타이밍/캐시 경계값 보강.

### Changed
- `HwaSongLoader.cs`: 0노트 변환 실패 경고에 `wavDefs`, `measures`, `cellWidth` 진단 정보를 함께 출력하도록 개선해 사용자가 잘못된 형식의 BMS를 바로 진단할 수 있게 보강.
- `ModMetadata.cs` / `BmsToUnbeatable.csproj`: `0.5.0`.
- `UNBEATABLE.Tests`: 비유한 `fraction`·`BpmTimeline` 넘침·음수 `BmsLength` 캐시 거부·`null`/공백 난이도 캐시 저장 방어 단위 테스트 4건 추가(총 91개).

### Fixed
- `BmsTiming.cs`: `GetTime`에 비유한 `fraction`(`NaN`/`Infinity`) 가드를 추가하고, `RecordBpmPoint`가 비유한 `timeMs` 또는 비정상 `bpm` 포인트를 `BpmTimeline`에 기록하지 않도록 방어.
- `HwaCache.cs`: `Load`에서 음수 `BmsLength` 엔트리를 거부하고, `Save`에서 `null` 또는 공백 난이도 엔트리를 건너뛰도록 방어.

### Verification
- xUnit 91개 통과 및 모드(`net472`), CLI(`net10.0`), 테스트(`net8.0`) Release 빌드 경고 0개 확인(게임 미실행).

## [0.4.5] - 2026-12-24

> **게임에서 확인 (2026-12-25):** 부팅, `ForceLoadCustomSongsPatch` 연결, BMS 곡 변환까지 오류 없음. 곡 플레이는 확인하지 않음.

패치 버전 업: 10회차 풀코스 전수 감사·최적화·내성 보강·문서화.

### Fixed
- `UnbeatableExporter.cs`: `Export` 직접 호출 경로에서도 `[HitObjects]` 출력 시 비유한(`NaN`/`Infinity`), 음수, `int.MaxValue` 초과 `TimeMs`와 무효한 홀드 `EndTimeMs`(`<= TimeMs` 또는 범위 밖)를 건너뛰도록 방어 추가.
- `ChartConversion.cs`: `ResolveDifficulty`의 꼬리 숫자 `int.TryParse`에 `NumberStyles.Integer, CultureInfo.InvariantCulture`를 명시해 문화권 독립 파싱 보장.
- `Patches.cs`: `IsAlive` 내부를 `try/catch`로 감싸 `Prefix`/`Postfix`가 파괴·비정상 Unity 객체 접근 시에도 원본 `ArcadeSongDatabase.Awake()`로 예외가 새지 않도록 격리 강화. `Prepare()`가 두 번 호출돼도 `bound` 진단 로그를 세션당 1회만 출력(`_boundLogged`)하도록 정리.
- `Main.cs` / `Patches.cs`: 리플렉션 프로퍼티(`unlockAll`, `SelectableCategories`, `Instance`) 접근 전 인덱서 여부(`GetIndexParameters().Length == 0`) 확인 추가.

### Changed
- `BmsParser.cs`: `IsObjectId`의 `params string[]` 매개변수를 사전 할당 정적 배열(`WavCommandNames`, `BpmCommandNames`, `#STOP`은 `null`)로 교체해 `#WAV`/`#BPM`/`#STOP` 지시어 줄마다 발생하던 불필요한 힙 배열 할당 제거.
- `.gitignore`: 원자적 쓰기 임시 파일(`*.tmp`) 무시 규칙 추가.
- `UNBEATABLE.Tests`: `Export_DirectCall_SkipsOutOfRangeNoteAndFlipAndInvalidHoldEnd` 단위 테스트 추가(총 87개).
- `ModMetadata.cs` / `BmsToUnbeatable.csproj`: `0.4.5`.

### Verification
- Steam Build ID `27282936` 재대조(`StateFlags=4`, `AutoUpdateBehavior=0`). xUnit 87개 통과 및 모드(`net472`), CLI(`net10.0`), 테스트(`net8.0`) Release 빌드 경고 0개 확인(게임 미실행).

## [0.4.4] - 2026-12-23

Patch bump: cross-mod differential parser test (full-course round 5).

### Fixed
- `BmsParser.cs`: `#WAVCMD`, `#WAVVOL`, `#WAVPAN`, `#BPMMAX`, `#BPMMIN` and any key longer than 3 characters are no longer counted as object ids. One such line switched a normal 2-char chart to 3-char cells, which lost most of its notes.

### Changed
- `UNBEATABLE.Tests`: added `Parser_CommandsThatLookLikeIds_DoNotWidenCellWidth` (86 tests total).
- `ModMetadata.cs` / `BmsToUnbeatable.csproj`: `0.4.4`.

### Verification
- 86 unit tests pass; mod, CLI, and test projects build with 0 warnings. Random charts (tempo, stop, measure length, 3-char ids, duplicate lines) match an independent timing reference; real BMS charts give the same result as `0.4.3`. The game was not launched.

## [0.4.3] - 2026-12-22

Patch bump: parser fuzzing (about 70k random charts) in full-course round 3.

### Fixed
- `ChartConversion.cs`: `BuildNotes` and `CollectChannel18Events` now skip hits whose time is non-finite, negative, or beyond the `int` millisecond range the `.txt` format can hold (e.g. `#00102:1e300` or an extreme `#BPM`/`#STOP`), with a warning naming the header values to check. Previously such hits were written as garbage times into the exported chart. Hits before the overflow are kept, and normal charts are unchanged.

### Changed
- `UNBEATABLE.Tests`: Added 3 overflow-timing cases (85 tests total).
- `ModMetadata.cs` / `BmsToUnbeatable.csproj`: `0.4.3`.

### Verification
- 85 unit tests pass; mod, CLI, and test projects build with 0 warnings. All 39 real BMS charts tried give the same result as `0.4.2`.
- Launched the game (2.7.1, Build ID `27282936`) on 2026-12-22: `ForceLoadCustomSongsPatch bound` was logged, the sample song converted, and no errors appeared. Song select and play were not checked.

## [0.4.2] - 2026-12-21

Patch bump: full-course rounds 1-5 (error isolation, parser/exporter/validation edge cases, `Patches.cs` field-fallback parity, measure-loop lookup reduction).

### Fixed
- `HwaCache.cs`: `DeleteOwnedFiles` now isolates `GetOwnedFileNames` (`Directory.GetFiles`) errors via `onDeleteFailed` and returns `false`, preventing one unreadable orphan folder from aborting cleanup of remaining orphaned songs.
- `HwaSongLoader.cs`: Removes a difficulty from `preserved` once another BMS in the same folder claims it (cache hit or converted), so `KeepsPreviousChart` does not falsely skip `PruneStaleAudio` after that `.txt` was overwritten.
- `BmsParser.cs`: Updates `maxBpmIdLength`/`maxStopIdLength` only when `TryParsePositive` succeeds, so malformed `#BPM`/`#STOP` lines (e.g. `#BPM001 NaN`, `#STOP001 0`, `#STOPSEQ ...`) cannot widen `BpmCellWidth`/`StopCellWidth` and corrupt channel `08`/`09` parsing.
- `UnbeatableExporter.cs`: Skips `[TimingPoints]` entries whose `timeMs` or computed `beatLength` (`60000.0 / bpm`) is non-finite or non-positive (e.g. extreme `#BPM 1e-308` overflow).
- `ChartConversion.cs`: `IsValidSongFolderName` trims before checking `"."` / `".."`, rejecting whitespace-padded dot names such as `" .. "`.
- `Patches.cs`: `ResolveBoolField` now checks `FieldType == typeof(bool) && !IsInitOnly && !IsLiteral` inside the candidate loop (matching `Main.cs` `TryEnableUnlockAll` from `v0.4.1`), so a non-bool or read-only/const first candidate falls through to later candidates instead of failing silently or throwing `FieldAccessException`.

### Changed
- `BmsTiming.cs` / `ChartConversion.cs`: Short-circuits missing measures with a single `chart.Measures.TryGetValue` lookup in `BmsTiming` (and `ContainsKey` in `CollectChannel18Events`) instead of repeating `Measures`/`_channelLayers` lookups per empty measure.
- `ModMetadata.cs` / `BmsToUnbeatable.csproj`: `0.4.2`.
- `UNBEATABLE.Tests`: Added 7 test cases covering invalid `#BPM`/`#STOP` widths, non-finite timing-point overflow, whitespace-padded dot names, and empty leading measures (82 tests total).

### Verification
- Steam Build ID `27282936` re-verified (`appmanifest_2240620.acf`). 82 unit tests pass; mod (`MSBuild` Release), CLI, and test projects rebuild with 0 warnings; `Assembly-CSharp` remains unreferenced in the mod DLL. Not run in game.

## [0.4.1] - 2026-12-18

Patch bump: reflection-fallback hardening after re-auditing `Assembly-CSharp.dll` (Steam Build ID `27282936`).

### Fixed
- `Main.cs`: `TryEnableUnlockAll` now skips `readonly`/`const` (`IsInitOnly`/`IsLiteral`) fields before calling `SetValue`, so a future update turning `unlockAll` read-only falls through to other candidates/properties cleanly instead of throwing `FieldAccessException`.
- `Main.cs`: `ResolveGameType` guards against a null `ReflectionTypeLoadException.Types` array.
- `Patches.cs`: `ForceLoadCustomSongsPatch.Postfix` checks for a parameterless constructor before calling `Activator.CreateInstance(existing.GetType())`, so a mutable `IList` without one falls back to `existing.Add(customCategory)` instead of throwing `MissingMethodException`.

### Changed
- `ModMetadata.cs` / `BmsToUnbeatable.csproj`: `0.4.1`.

### Verification
- `ilspycmd` re-verified `Arcade.UI.SongSelect.ArcadeSongDatabase`, `Arcade.Progression.MainProgressionContainer`, and `Rhythm.BeatmapIndex` against Build ID `27282936`. 75 unit tests pass; mod (`MSBuild` Release), CLI, and test projects rebuild with 0 warnings. Not run in game.

## [0.4.0] - 2026-12-17

Minor bump: round 3 added a feature (orphaned-song cleanup with the new `PruneOrphanedSongs` preference). Covers full-course rounds 1-5.

### Verification
- 75 unit tests pass; mod (`MSBuild` Release), CLI and test projects rebuild with 0 warnings. The built mod DLL references only `mscorlib`, `System`, `System.Core`, `MelonLoader`, `0Harmony` and `UnityEngine.CoreModule`. Steam Build ID `27282936` unchanged. Not run in game.

### Fixed (풀코스 5회차)
- `Main.cs`: The mod logger is set in `OnEarlyInitializeMelon`. MelonLoader 0.7.3 runs Harmony patching (`MelonHarmonyInit`, hence `ForceLoadCustomSongsPatch.Prepare`) before `OnApplicationStart` calls `OnInitializeMelon`, so the logger was still null there: the patch's `bound (...)` diagnostic line and its "member not found" warnings, added in `v0.2.16`, were never printed.

### Changed (풀코스 5회차)
- `Patches.cs` / `Main.cs`: `ArcadeSongDatabase` is resolved at runtime through `UnbeatableModEntry.ResolveGameType` (full name, then simple-name fallback in `Assembly-CSharp`), and `Prefix`/`Postfix` take `object __instance`. The custom-song patch therefore survives a namespace move in a game update. The same resolver replaces the `MainProgressionContainer`-only lookup.
- `UNBEATABLE custom mode.csproj`: Dropped the `Assembly-CSharp` reference. The mod has no compile-time reference into game code, so a renamed or moved game type can no longer surface as a JIT `TypeLoadException`, and the build fails if one is added by accident.
- `Patches.cs`: `Awake` is looked up as the parameterless overload, so an added `Awake` overload cannot throw `AmbiguousMatchException` from the patch's static initializer.
- `ModMetadata.cs` / `BmsToUnbeatable.csproj`: `0.4.0`. The cache format version follows the mod version, so every song re-converts once after updating.

### Fixed (풀코스 1회차)
- `HwaSongLoader.cs` / `ChartConversion.cs`: A BMS that throws or converts to 0 notes no longer deletes the `<difficulty>.txt` it exported on an earlier run when another chart in the same folder still converts. Stale-chart selection moved to the pure, tested `ChartConversion.SelectStaleChartFiles`.
- `HwaSongLoader.cs`: Failure to create `hwa/` or `CustomSongs/` (or to list `hwa/`) is now logged once and skips conversion instead of throwing out of `OnInitializeMelon`.
- `ChartConversion.ResolveDifficulty`: The trailing-number scan only accepts ASCII digits, so full-width/other Unicode digits fall through to the correct "no trailing number" warning.

### Changed (풀코스 1회차)
- `Patches.cs`: `ArcadeSongDatabase.Instance` and `SelectableCategories` are read through cached reflection, and the category list is handled as a non-generic `IList`, so a renamed member or category type cannot throw a JIT `MissingMethodException`/`TypeLoadException` out of the patched `Awake()`.
- `BmsParser.cs`: Measure-line channel keys `00`-`99` are interned in a static table instead of allocating a 2-char substring per line.
- `UNBEATABLE.Tests`: 4 new cases (stale-chart selection, non-ASCII trailing digits, interned channel keys) - 67 tests at that point.

### Fixed (풀코스 2회차)
- `BmsToUnbeatable/Program.cs`: A non-standard `--difficulty` value is only exported as-is when it is a plain file name; values such as `..\evil` (which would have written `<difficulty>.txt` outside the song folder) are rejected with exit code 1.
- `BmsToUnbeatable/Program.cs`: I/O, access and invalid-path errors during parse/copy/export print one `Conversion failed:` line and exit 1 instead of an unhandled-exception stack trace.

### Changed (풀코스 2회차)
- `Main.cs`: If `Arcade.Progression.MainProgressionContainer` cannot be resolved by its qualified name, `UnlockAll` scans `Assembly-CSharp` for the simple type name, so a namespace move in a game update does not silently disable it.
- `ChartConversion.CopyIfChanged`: Shared by the mod and the CLI (was two copies) and covered by a unit test.
- `ChartConversion.DifficultyWordRegex`: Dropped `RegexOptions.Compiled` (only a few dozen file names per launch; compiling the matcher on Mono costs more startup time than it saves) and added `CultureInvariant`.
- `UNBEATABLE.Tests`: 68 tests.

### Added (풀코스 3회차)
- `HwaSongLoader.cs` / `HwaCache.cs` / `Main.cs`: Converted songs whose `hwa/<song>` source folder was deleted are removed from `CustomSongs` at startup instead of staying in song select forever. Only folders holding `.hwa-cache` are touched, and only the files the mod itself writes there (cached `<difficulty>.txt`, the cached audio name if it has an audio extension, `cover.png`/`video.mp4`/`video.webm`, leftover `.tmp` files, `.hwa-cache`); the folder is removed only when nothing else is left. `.hwa-cache` is deleted last and only after every other owned file is gone, so a locked file is retried next launch. Skipped when `hwa/` did not exist before this launch (fresh or second install sharing the same `CustomSongs`). Toggle: `MelonPreferences` `[UNBEATABLE_Custom_Mode]` `PruneOrphanedSongs` (default `true`).

### Fixed (풀코스 3회차)
- `HwaSongLoader.cs` / `ChartConversion.FindStageCover`: The `#STAGEFILE` cover fallback re-validates the cover names read from `.hwa-cache` (a hand-editable file), so `..\x.png` can no longer copy a file from outside the song folder. `FindStageCover` now takes the cached names (it was unused since `v0.2.22` and re-parsed every BMS).

### Changed (풀코스 3회차)
- `BmsParser.DecodeBmsBytes`: UTF-8 is validated with a non-throwing byte scan (`BmsParser.IsValidUtf8`) instead of catching `DecoderFallbackException` for every Shift-JIS chart, and the Shift-JIS lookup is resolved once and cached (the game's `Managed` folder ships no `I18N.CJK.dll`, so the lookup most likely throws on every call there).
- `ChartConversion.cs` / `Polyfills.cs`: Working-copy line endings normalized to CRLF like the rest of the repo.
- `UNBEATABLE.Tests`: 6 new cases (cache-name traversal, UTF-8 validator vs. strict decoder incl. 5,000 random inputs, orphan selection, owned-file listing, owned-file deletion and locked-file retry) - 74 tests.

### Fixed (풀코스 4회차)
- `HwaSongLoader.ConvertOne`: Nothing is written to `CustomSongs/<song>` until at least one chart converts or is cached, and `.hwa-cache` is saved before the audio/cover/BGA copies. A song whose charts never converted used to leave a folder with a copied audio file (often tens of MB) and no `.hwa-cache`, which orphan cleanup could never remove.
- `HwaCache.GetOwnedFileNames`: Orphan cleanup now decides ownership from the folder's files with the same patterns a normal run already manages there (`*.txt`, `.ogg/.mp3/.wav`, `cover.png`/`video.mp4`/`video.webm`, `*.txt.tmp`, `.hwa-cache.tmp`) instead of the names listed in the cache. A chart kept after a failed re-conversion, or written under an older cache version, is not in the cache and used to survive the cleanup, so the song stayed in song select.
- `HwaSongLoader.ConvertOne` / `ChartConversion.KeepsPreviousChart`: Stale audio is not pruned while a preserved chart (its BMS failed this run) still exists, because that `.txt` names the older audio and the game takes a custom song's audio from the first `.txt` it reads.
- `BmsToUnbeatable/Program.cs`: The warning for a `--difficulty` outside the list now says what the game actually does (decompiled `Song.AddBeatmapToCustomSong`): the chart is filed under the first difficulty name its file name contains, or silently skipped when it contains none.

### Changed (풀코스 4회차)
- `HwaSongLoader.cs`: Folder-level failures (e.g. locked audio) are counted as `folder(s) failed` in the summary line instead of inflating the chart failure count.
- `UNBEATABLE.Tests`: Owned-file test rewritten for folder-based ownership, 1 new case (`KeepsPreviousChart`) - 75 tests.

## [0.3.0] - 2026-12-17

### Changed
- Bumped minor version from `0.2.22` to `0.3.0` per updated versioning policy (roll minor version once patch exceeds 10).

### Verification
- 63 unit tests pass; mod, CLI and test projects rebuild in Release/Debug with 0 warnings. Not run in game.

## [0.2.22] - 2026-12-17

### Fixed
- `HwaSongLoader.cs` / `HwaCache.cs`: Stored validated `#STAGEFILE` cover filename (`StageCoverFile`, backward-compatible 6th field in `.hwa-cache`) so deleting `cover.png` or a `#STAGEFILE` `.png` without editing BMS files prunes stale `cover.png` in `CustomSongs` on cache-hit runs without re-parsing BMS files.
- `BmsToUnbeatable/Program.cs`: Treated whitespace `--out` values as unset so they fall back to the default `CustomSongs` directory instead of writing to the current working directory.

### Changed
- `BmsParser.cs` / `BmsTiming.cs` / `ChartConversion.cs`: Removed redundant `.ToUpperInvariant()` string allocations on `OrdinalIgnoreCase` dictionaries (`WavDefs`, `BpmDefs`, `StopDefs`), hoisted `PathSeparators` array in `SafeGetFileNameWithoutExtension`, and extracted `ChartConversion.ResolveStageCoverFileName`.
- `UNBEATABLE.Tests`: Added 7 test cases covering `StageCoverFile` cache round-trip, legacy 5-field cache compatibility, and `ResolveStageCoverFileName` path-traversal rejection (63 tests total).

### Verification
- 63 unit tests pass; mod, CLI and test projects rebuild in Release with 0 warnings. Not run in game.

## [0.2.21] - 2026-12-17

### Fixed
- Multi-difficulty songs could lose `cover.png`: when only charts without `#STAGEFILE` were re-converted, the cover named by a cached chart was deleted as stale. All BMS files in the song folder are now consulted (`ChartConversion.FindStageCover`).

### Verification
- 56 unit tests pass; mod, CLI and test projects rebuild with no warnings. Not run in game.

## [0.2.20] - 2026-12-16

### Changed
- Updated `README.md`, `AGENTS.md`, and `docs/handover/*` (`environment-and-build.md`, `architecture-and-hooks.md`, `dead-ends-and-verification.md`) to reflect all `v0.2.1`–`v0.2.20` improvements, versioning policy, 55 passing unit tests, and local `Mods/` deployment.

## [0.2.19] - 2026-12-16

### Changed
- Added `.gitattributes` for consistent line-ending handling across Windows/Linux/CI.
- Cleaned up unused `System.Runtime.CompilerServices` import in `Properties/AssemblyInfo.cs` and simplified `IList<BeatmapIndex.Category>` import in `Patches.cs`; verified zero-warning clean rebuilds across all 3 projects.

## [0.2.18] - 2026-12-16

### Added
- `UNBEATABLE.Tests`: Added full-pipeline end-to-end tests covering all 9 note types (`Default`, `Dodge`, `Setpiece`, `Hold`, `Double`, `Spam`, `Freestyle`, `Nothing`, `Brawl`) + channel 18 `Flip`/`Nothing`, plus a 500-measure / 4,000-note / 200-BPM-change / 50-STOP performance stress test.

## [0.2.17] - 2026-12-16

### Changed
- `ModMetadata.cs`: Introduced a single source of truth for version strings (`Version`, `AssemblyVersion`, `CacheFormatVersion`) shared across `Main.cs`, `Properties/AssemblyInfo.cs`, `HwaSongLoader.cs`, `BmsToUnbeatable/Program.cs`, and `UNBEATABLE.Tests`.

## [0.2.16] - 2026-12-16

### Changed
- `Patches.cs`: Added one-time startup signature diagnostic logging (`Application.version` and bound `ArcadeSongDatabase` members) and an in-place `IList` fallback when `SelectableCategories` has no writable setter in future game builds.

## [0.2.15] - 2026-12-16

### Added
- `BmsChart.cs` / `BmsParser.cs` / `HwaSongLoader.cs`: Added `#STAGEFILE` parsing and safe `.png` fallback to `cover.png` when an explicit `cover.png` is absent from the song folder; removed unused `System.Globalization` import in `HwaSongLoader.cs`.
- `UNBEATABLE.Tests`: Added `#STAGEFILE` parsing and non-multiple token length safety test.

## [0.2.14] - 2026-12-16

### Added
- `HwaCache.cs`: Extracted `.hwa-cache` serialization/deserialization (`HwaCacheStore`) into a pure-C# unit-testable module decoupled from Unity/MelonLoader.
- `ChartConversion.cs` / `BmsToUnbeatable/Program.cs`: Added `IsValidSongFolderName` to reject path traversal and invalid filename characters.
- `UNBEATABLE.Tests`: Added `HwaCacheStore` round-trip/version-invalidation/corruption-recovery tests and `IsValidSongFolderName` tests.

## [0.2.13] - 2026-12-16

### Changed
- `BmsTiming.cs`: Deduplicated `BpmTimeline` entries so same-timestamp BPM overrides (e.g., measure 0 frac 0) replace the existing point and consecutive identical BPM values do not bloat `[TimingPoints]`.
- `UNBEATABLE.Tests`: Added `BpmTimeline` deduplication unit test.

## [0.2.12] - 2026-12-16

### Added
- `BmsParser.cs`: Added UTF-16 LE (`FF FE`) and UTF-16 BE (`FE FF`) BOM detection in `DecodeBmsBytes` so Notepad/editor-saved UTF-16 BMS files decode cleanly instead of falling back to Shift-JIS.
- `UNBEATABLE.Tests`: Added UTF-16 LE/BE BOM and null/empty input tests.

## [0.2.11] - 2026-12-16

### Added
- `BmsToUnbeatable/Program.cs`: Added `--help`/`-h`, `--version`/`-v`, `--difficulty auto` (filename-based inference via `ChartConversion.ResolveDifficulty`), strict unknown-option/missing-value error reporting, difficulty normalization/warning, and unchanged-audio copy skipping.
- `ChartConversion.cs`: Exposed `TryNormalizeDifficulty` for shared difficulty validation and added unit tests.

## [0.2.10] - 2026-12-16

### Changed
- `HwaSongLoader.cs`: Eliminated redundant `.hwa-cache` disk rewrites when all charts in a folder are cache hits, consolidated `outDir` scanning into a single `Directory.GetFiles` call per song, guarded null/empty environment paths, and added a startup summary log with elapsed milliseconds.

## [0.2.9] - 2026-12-16

### Changed
- `HwaSongLoader.cs`: Switched `.hwa-cache` writes to atomic `.tmp` + move, guarded `CopyIfChanged` against self-copy paths, and wrapped stale media/audio/chart deletions in `TryDeleteFile` so locked files log a warning instead of aborting song conversion.

## [0.2.8] - 2026-12-16

### Changed
- `ChartConversion.cs`: Added `SafeGetFileNameWithoutExtension` so quoted or illegal-character `#WAV` filenames never throw `ArgumentException` on `net472`; replaced LINQ `OrderBy` sort allocations in `BuildNotes` with deterministic in-place `List.Sort`.
- `UNBEATABLE.Tests`: Added quoted/subdirectory/illegal-char `#WAV` path resilience tests.

## [0.2.7] - 2026-12-16

### Changed
- `UnbeatableExporter.cs`: Replaced intermediate `List<string>` + LINQ `OrderBy` allocations with a pre-sized `StringBuilder` and in-place deterministic `List.Sort`, sanitized `\r`/`\n` in metadata headers, guarded `HeightIndex` bounds, and switched to atomic `.tmp` + move file writes so crashes never leave partial `.txt` charts.
- `UNBEATABLE.Tests`: Added metadata newline sanitization and atomic export cleanup tests.

## [0.2.6] - 2026-12-16

### Changed
- `BmsChart.cs`: Cached `MaxMeasure` incrementally in `AddChannelData` for O(1) lookups (eliminating repeated LINQ `.Max()` scans), guarded negative measures/empty layer strings, and removed unused `System.Linq` dependency.
- `UNBEATABLE.Tests`: Added sparse/out-of-order `MaxMeasure` and capped-LCM duplicate-layer merge tests.

## [0.2.5] - 2026-12-16

### Changed
- `BmsParser.cs`: Eliminated per-line `Regex.Match` overhead by switching to a zero-regex scanner prioritizing measure data lines (`#dddcc:`), cached the strict `UTF8Encoding` instance, and enforced whitespace boundaries on `#TITLE`/`#ARTIST`/`#GENRE` so prefixed extensions like `#ARTIST_URL` or `#TITLE2` do not overwrite metadata.
- `UNBEATABLE.Tests`: Added header directive boundary and tab-separator parser tests.

## [0.2.4] - 2026-12-16

### Changed
- `BmsTiming.cs`: Replaced per-measure dictionaries with flat arrays, reused scratch lists during construction, added a fast path for eventless measures, switched `GetTime` lookup from linear scan to O(log N) binary search, and safely guarded out-of-range measure indices.
- `UNBEATABLE.Tests`: Added multi-breakpoint binary search and out-of-range measure tests.

## [0.2.3] - 2026-12-16

### Changed
- `Main.cs`: Resolved `MainProgressionContainer.unlockAll` via reflection with candidate member fallbacks so future game updates cannot trigger a JIT `TypeLoadException`/`MissingFieldException` before custom songs convert.
- `UNBEATABLE custom mode.csproj`: Resolved `MSB3270` architecture mismatch warning against x64 MelonLoader assemblies for clean zero-warning Release builds.

## [0.2.2] - 2026-12-16

### Changed
- `Patches.cs`: Hardened `ArcadeSongDatabase.Awake` Harmony patch against future game updates by switching to `[HarmonyPrepare]` + `[HarmonyTargetMethod]` and cached reflection (`FieldInfo`) with candidate name fallbacks instead of fragile `____loadCustomSongs` parameter injection.

## [0.2.1] - 2026-12-16

### Fixed
- `BmsToUnbeatable/Program.cs`: Registered `CodePagesEncodingProvider` so Shift-JIS BMS files decode properly in the standalone `.NET 10` CLI; removed `CS8632` nullable annotation warning.
- `README.md` / `docs/handover/`: Corrected stale documentation claiming the CLI did not share hold/flip conversion logic with the MelonLoader mod.

## [0.2.0] - 2026-11-30 (Pre-release)

### Added
- `MelonPreferences` toggle `[UNBEATABLE_Custom_Mode] UnlockAll` (default `true`) wrapping `MainProgressionContainer.unlockAll`.
- BMS conversion cache (`.hwa-cache` per song folder, tracking BMS size/mtime, audio filename, and exporter version) so unchanged charts are skipped on startup.
- Stale media cleanup in `CustomSongs/<song>/` when `cover.png`, `video.mp4`, `video.webm`, or older audio files are removed or replaced.
- `_end` hold-end WAV filename suffix support alongside `" end"`.
- Duplicate `(measure, channel)` line merging via LCM grid alignment instead of overwriting earlier lines.
- `UNBEATABLE.Tests` (`net8.0` xUnit) test suite covering BMS parsing, timing, STOPs, hold pairing, difficulty resolution, encoding detection, and exporter ordering.
- `LICENSE` (MIT) and `CHANGELOG.md`.

### Changed
- `Patches.cs`: Switched `ArcadeSongDatabase.Awake` injection from a post-`Awake` reload (`LoadDatabase()` + `RefreshSongList(true)` called twice) to a `Prefix` setting `_loadCustomSongs = true` before `Awake()` runs, with singleton/null guards and a defensive `try/catch` reflection `Postfix`.
- `UnbeatableExporter.cs`: Ordered real channel-18 `Flip` events before notes at identical timestamps to prevent double-flip / inverted sides; added fallback title when `#TITLE` is empty/whitespace.
- `BmsParser.cs`: Added UTF-8 BOM / strict UTF-8 detection before Shift-JIS fallback; separated `#WAV` `CellWidth` from channel `03` (2-char hex) and `#BPM`/`#STOP` (`BpmCellWidth`/`StopCellWidth`); added `RegexOptions.IgnoreCase` on `#BPM`/`#STOP`/`#WAV`; ported `TryParsePositive` (rejecting `Infinity`/`NaN`/non-positive values) to `BmsToUnbeatable`.
- `BmsTiming.cs`: Guarded channel `03` hex parsing against malformed tokens; fixed STOP timing with stable BPM-before-STOP sorting at identical fractions and pre-STOP arrival breakpoints for notes placed at STOP fractions; rejected non-finite/non-positive channel `02` ratios; eliminated `.ToList()` allocations on `GetChannel(...)`.
- `HwaSongLoader.cs` / `ChartConversion.cs`: Checked word-bounded difficulty names (`Beginner`/`Easy`/`Normal`/`Hard`/`UNBEATABLE`/`Expert`/`Star`) before trailing numbers; used case-insensitive hold pairing requiring `hit.TimeMs > start.TimeMs` with stable sorting; preferred `music.*`/`bgm.*`/`song.*`/`audio.*` instead of grabbing random keysound `.wav` files; added per-BMS `try/catch` isolation.
- `BmsToUnbeatable/Program.cs`: Standardized default output folder casing to `CustomSongs`; guarded self-copy (`audioPath == audioDest`); deduplicated simultaneous notes folded from P1+P2.
- `UNBEATABLE custom mode.csproj`: Conditionalized `GameDir` and removed unused BCL references while preserving `<Private>false</Private>` on game/MelonLoader references.

## [0.1.0] - 2026-11-05

### Added
- Initial MelonLoader mod (`UNBEATABLE custom mode`) for automatic `<GameRoot>/hwa/` BMS conversion and `ArcadeSongDatabase` custom song injection.
- Standalone `BmsToUnbeatable` CLI converter.
