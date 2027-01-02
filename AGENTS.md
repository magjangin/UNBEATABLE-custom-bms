# UNBEATABLE custom mode (AGENTS.md)

UNBEATABLE 커스텀 BMS 로더 MelonLoader 모드(`v0.7.1`, `net472`), 독립 CLI 변환기(`BmsToUnbeatable/`, `net10.0`), xUnit 단위 테스트(`UNBEATABLE.Tests/`, `net8.0`, 217개 통과), Python 스모크 설정 테스트(`tools/smoke/test_run.py`, 8개 통과)로 구성된 저장소다.
게임 실행 시 `<GameRoot>/hwa/<곡이름>/`의 BMS를 `CustomSongs` 포맷으로 변환해 `ArcadeSongDatabase.Awake`에 주입한다.
- **대상 게임:** UNBEATABLE (AppID `2240620` / Steam Build ID `27282936` 실측 · 미고정 / Unity `6000.3.6f1` Mono x64 · MelonLoader `0.7.5`, 0.7.3도 확인됨)
- **검증 상태 (`2027-01-02`, 10회차 풀코스 리팩토링·감사 재실행 · `refactor/full-course-0102d-10r`):** Build ID `27282936` 재대조(`StateFlags=4`, `AutoUpdateBehavior=1`), `SmokeTest.cs` 단일 루프·null/생존/경로 가드·리플렉션 탐색 축소, `BmsParser.ParseDirectiveLine` ASCII 첫 글자 `switch`, `HwaSongLoader` `ModMetadata.Author` 상수 공유·CLI `--difficulty` 트리밍 일관화, `HwaCache.TryParseEntry` `\0` 거부 대칭화·상수 상단 정리, `ChartConversion.PairAndResolveNotes` 정렬 생략·끝 숫자 오버플로 경고, `ChartConversion.Files.FindStageCover` 예외 헬퍼·중복 후보 스킵, `tools/smoke/run.py` 단조 시계·타임아웃/예외 격리·로그 삭제 실패 중단·`filter_summary_lines` 분리 및 `test_run.py` 보강(8개), `BmsToUnbeatable.csproj` `PathMap` 적용. xUnit 217개·Python 8개 통과, 3개 프로젝트 Release 빌드(`-warnaserror`/`TreatWarningsAsErrors`) 경고/오류 0개, CLI 실동작 점검(`%TEMP%`) 및 모드 DLL `Assembly-CSharp` 미참조·빌드 경로 비노출 확인(이번 회차 실기 게임 실행 점검 미실시). 직전 `v0.7.0`(`2027-01-02`): 내장 무인 점검(`SmokeTest.cs`) 게임 PASS(변환곡 99노트, 12초 재생).

## 핵심 불변 규칙 (Always-On Invariants)

1. **Build ID 우선 대조:** 작업 전 `appmanifest_2240620.acf`의 `buildid`가 `27282936`과 일치하는지 확인하고, 다르면 `ilspycmd`로 `ArcadeSongDatabase.Awake` / `LoadDatabase` / `MainProgressionContainer` 시그니처를 재확인한다.
2. **단일 패스 `Awake` Prefix 유지:** `Patches.cs`는 `ArcadeSongDatabase.Awake` `Prefix`에서 `_loadCustomSongs = true`를 설정해 단 1회만 로드하며 `Postfix`는 누락 방어만 수행한다.
3. **`CustomSongs` 내 `.txt` 부가 파일 금지:** `LoadCustoms()`가 모든 `*.txt`를 비트맵으로 파싱하므로 캐시·메타데이터는 `.hwa-cache` 같은 비-`.txt` 확장자만 사용한다. `.hwa-cache`는 "이 모드가 만든 폴더" 표식이기도 하다: 고아 곡 정리(`PruneOrphanedSongs`)는 이 파일이 있는 폴더에서 일반 변환이 이미 덮어쓰거나 정리하는 파일(`*.txt`, 음원, 미러 미디어, `.tmp`)만 지우고 `.hwa-cache`는 맨 마지막에 지운다. 그래서 변환은 차트가 하나라도 나오기 전에는 `CustomSongs/<곡>`에 아무것도 쓰지 않고, `.hwa-cache`를 음원 복사보다 먼저 쓴다.
4. **CLI/모드 파서 동기화 및 `net472` 제약 준수:** 파서·타이밍 수정 시 `BmsToUnbeatable/`와 `UNBEATABLE custom mode/` 양쪽에 반영하며, 모드(`net472`)에서는 `double.IsFinite`·`string.Create` 사용을 금지한다.
5. **순수 로직 분리:** 난이도 판별·음원 선택·노트/홀드 페어링·채널 18 수집·오래된 차트 선별·보존 차트 판정(`KeepsPreviousChart`)·`CopyIfChanged`는 `ChartConversion.cs` / `ChartConversion.Files.cs`(`partial`)에, `.hwa-cache` 직렬화·고아 곡 선별/삭제는 `HwaCache.cs`에, 버전 상수는 `ModMetadata.cs`에 유지해 `UNBEATABLE.Tests`가 직접 링크할 수 있게 둔다.
6. **디컴파일본 비보관:** 게임 디컴파일 소스는 저장소에 두지 않고 필요 시 `ilspycmd -t <TypeName>`으로 즉시 확인한다.
7. **버전 및 GitHub 릴리스 규칙:** 버그·내성·최적화는 패치, 새 기능은 마이너를 올리고(`v0.3.0` → `v0.4.0`: 고아 곡 정리), 패치 번호가 10을 넘어가도 마이너를 올리며(`v0.2.22` → `v0.3.0`), 배포 시 zip으로 묶지 말고 빌드된 `.dll` 파일 자체를 개별 릴리스 에셋으로 첨부한다(`2026-12-01`·`2026-12-17` 지시).
8. **`Assembly-CSharp` 컴파일 참조 금지 (풀코스 5회차):** 모드 csproj에는 `Assembly-CSharp` 참조가 없다. 게임 타입은 `UnbeatableModEntry.ResolveGameType`(정규 이름 → 단순 이름 폴백), 멤버는 리플렉션 후보명으로 찾고, Harmony 패치의 `__instance`는 `object`로 받는다. 게임 타입을 코드에 직접 쓰면 빌드가 실패하는 것이 의도다(업데이트로 이름이 바뀌어도 JIT `TypeLoadException`이 날 자리가 없게 하기 위함).

## Do-Not-Touch 보호 구역 (검증 완료 로직)

- `BmsControlFlow.cs`: 리듬게임 모드 여러 곳이 namespace만 다른 같은 파일을 공유하므로 이 저장소에서만 단독 수정하지 않는다.
- `Patches.cs`: 단일 패스 `ArcadeSongDatabase.Awake` `Prefix`/`Postfix`, `[HarmonyPrepare]`/`[HarmonyTargetMethod]`(매개변수 없는 `Awake`), `__instance`의 `object` 타입, `Assembly-CSharp` 미참조 리플렉션 바인딩 순서.
- `Main.cs`: `OnEarlyInitializeMelon` 로거 초기화(`Prepare()`보다 먼저 실행), `UnlockAll` 리플렉션 후보명·`ResolveGameType` 단순 이름 폴백.
- `BmsTiming.cs` / `UnbeatableExporter.cs`: 동일 `Frac` BPM-before-STOP, `ArrivalTime`/`DepartureTime` 분리, 채널 `03`/`08`/`09` 셀 폭, 출력 `.txt` 포맷·메타데이터 새니타이징·원자적 `.tmp` 교체.
- `HwaSongLoader.cs` / `HwaCache.cs`: 차트 성공 전 미기록·`.hwa-cache` 우선 기록·보존 난이도 존재 시 `PruneStaleAudio` 생략·고아 곡 폴더 패턴 판정·`.hwa-cache` 최후 삭제·`hwa/` 미존재 시 정리 생략.
- `ChartConversion.cs`: `DifficultyWordRegex`의 `RegexOptions.Compiled` 미사용(Mono 기동 비용 방지) 및 250ms 타임아웃, `net472` 미지원 API(`double.IsFinite`, `string.Create`) 금지.

## 빌드 · 테스트 · 실행

- **솔루션:** `UNBEATABLE custom mode.slnx`
- **단위 테스트 (`net8.0` xUnit):**
  `dotnet test "UNBEATABLE.Tests\UNBEATABLE.Tests.csproj" -c Release`
- **GitHub Actions:** `.github/workflows/unit-tests.yml`이 올릴 때마다 단위 테스트와 CLI 빌드(`-warnaserror`)를 돌린다. 모드 DLL은 게임 DLL이 필요해 CI에서 빌드하지 않는다.
- **CLI 빌드 (`net10.0`):**
  `dotnet build "BmsToUnbeatable\BmsToUnbeatable.csproj" -c Release`
- **MelonLoader 모드 빌드 (`net472`):**
  `& "C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe" "UNBEATABLE custom mode\UNBEATABLE custom mode.csproj" /p:Configuration=Release /t:Build /v:minimal /nologo`
  (다른 경로 지정: `/p:GameDir="D:\Games\UNBEATABLE"`)
- **Python 스모크 설정 테스트 (게임 미실행):**
  `python -m unittest discover -s tools/smoke -p "test_*.py" -v`
- **무인 실기 점검 (약 1분 30초, 무음, 종료 코드 `0` = 통과):** `python tools/smoke/run.py --dll "UNBEATABLE custom mode\bin\Release\UNBEATABLE custom mode.dll"` — 모드 설정 `SmokeTest`를 켜고 게임을 띄워 모드 안의 `SmokeTest.cs`가 변환 곡을 플레이하고 노트가 나오는지 보게 한 뒤, 게임을 끄고 설정을 되돌린다. `v0.7.0`부터 모드에 들어 있으며 그 전 DLL에는 없다. `v0.7.0`은 2027-01-02 PASS(변환곡 99노트, 12초 재생).
- **로컬 배포 경로:** `UNBEATABLE custom mode\bin\Release\UNBEATABLE custom mode.dll` → `H:\steam\steamapps\common\UNBEATABLE\Mods\` (게임 DLL·`.pdb` 제외)

## 상세 문서 라우팅 (docs/handover/)

| 문서 | 다루는 내용 |
| --- | --- |
| [environment-and-build.md](docs/handover/environment-and-build.md) | 메타데이터, git 원격/커밋, Steam Build ID·고정 여부, 런타임/프로젝트 구성, 빌드·배포·릴리스 규칙 |
| [architecture-and-hooks.md](docs/handover/architecture-and-hooks.md) | `Awake` Prefix 주입·`UnlockAll`·`.hwa-cache`·STOP/채널 폭 설계 의도, Melon/Harmony 훅, 소스 목록 |
| [dead-ends-and-verification.md](docs/handover/dead-ends-and-verification.md) | 실패 이력(Dead Ends), `net472` 제약, 미확인 인게임 항목, 다음 작업자 체크리스트 |
| [README.md](README.md) | 프로젝트 사용자·개발자 개요 문서 |
| [CHANGELOG.md](CHANGELOG.md) | 버전별 변경 이력 |
