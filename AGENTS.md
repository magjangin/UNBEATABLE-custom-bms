# UNBEATABLE custom mode (AGENTS.md)

UNBEATABLE 커스텀 BMS 로더 MelonLoader 모드(`v0.5.1`, `net472`), 독립 CLI 변환기(`BmsToUnbeatable/`, `net10.0`), xUnit 단위 테스트(`UNBEATABLE.Tests/`, `net8.0`, 108개 통과)로 구성된 저장소다.
게임 실행 시 `<GameRoot>/hwa/<곡이름>/`의 BMS를 `CustomSongs` 포맷으로 변환해 `ArcadeSongDatabase.Awake`에 주입한다.
- **대상 게임:** UNBEATABLE (AppID `2240620` / Steam Build ID `27282936` 실측 · 미고정 / Unity `6000.3.6f1` Mono x64 · MelonLoader `0.7.3.0`)
- **검증 상태 (`2026-12-26`, 10회차 심층 풀코스 감사 · `v0.5.1`):** Build ID `27282936` 재대조(`StateFlags=4`, `AutoUpdateBehavior=0`), `ChartConversion.IsValidSongFolderName`의 Windows 예약 장치명(`CON`/`PRN`/`AUX`/`NUL`/`COM1`–`COM9`/`LPT1`–`LPT9`, 확장자 포함)·끝 점/공백 거부 및 `BuildNotes`/`CollectChannel18Events` 중복 딕셔너리 조회 축소, `Patches.cs` `Prefix`의 파괴된 Unity 싱글턴(`IsAlive(current)`) 오차단 방어 및 `ResolveProperty` `AmbiguousMatchException` 격리, `UnbeatableExporter.Export`의 `SideIndex` 범위 가드 및 `File.Replace` 원자적 교체, `HwaCache.cs`의 `File.Replace` 원자적 교체·음수 `BmsLastWriteUtcTicks` 거부·구분자/개행(`|`, `\r`, `\n`) 주입 방어·`Load` 경고 콜백 추가, `HwaSongLoader.cs`의 캐시 읽기 경고 전달 및 차트당 경고 스로틀링(20건). xUnit 108개 통과 및 3개 프로젝트 Release 빌드 확인. 게임을 켜서 `ForceLoadCustomSongsPatch bound` 1회·곡 1개 변환(99노트) 확인(곡 플레이는 미확인). 해석기 대조: 무작위 채보 7,700개를 따로 만든 기준 계산과 비교해 차이 0.00ms, 공식 채보 836개(노트 338,191개) 왕복에서 다른 노트 204개(같은 칸에 겹친 노트를 뷰어가 한 칸 3.4ms 옮긴 것과 알려진 `Double` 겹침 38개). 직전 `v0.5.0`(`2026-12-26`): 게임 실행에서 `ForceLoadCustomSongsPatch bound` 1회 출력·곡 1개 변환(99노트, 실패 0, 206ms) 확인. 직전 `v0.4.5`(`2026-12-24`): `IsObjectId` 정적 배열·`InvariantCulture`·`IsAlive` 격리·`_boundLogged` 1회 가드·인덱서 방어.

## 핵심 불변 규칙 (Always-On Invariants)

1. **Build ID 우선 대조:** 작업 전 `appmanifest_2240620.acf`의 `buildid`가 `27282936`과 일치하는지 확인하고, 다르면 `ilspycmd`로 `ArcadeSongDatabase.Awake` / `LoadDatabase` / `MainProgressionContainer` 시그니처를 재확인한다.
2. **단일 패스 `Awake` Prefix 유지:** `Patches.cs`는 `ArcadeSongDatabase.Awake` `Prefix`에서 `_loadCustomSongs = true`를 설정해 단 1회만 로드하며 `Postfix`는 누락 방어만 수행한다.
3. **`CustomSongs` 내 `.txt` 부가 파일 금지:** `LoadCustoms()`가 모든 `*.txt`를 비트맵으로 파싱하므로 캐시·메타데이터는 `.hwa-cache` 같은 비-`.txt` 확장자만 사용한다. `.hwa-cache`는 "이 모드가 만든 폴더" 표식이기도 하다: 고아 곡 정리(`PruneOrphanedSongs`)는 이 파일이 있는 폴더에서 일반 변환이 이미 덮어쓰거나 정리하는 파일(`*.txt`, 음원, 미러 미디어, `.tmp`)만 지우고 `.hwa-cache`는 맨 마지막에 지운다. 그래서 변환은 차트가 하나라도 나오기 전에는 `CustomSongs/<곡>`에 아무것도 쓰지 않고, `.hwa-cache`를 음원 복사보다 먼저 쓴다.
4. **CLI/모드 파서 동기화 및 `net472` 제약 준수:** 파서·타이밍 수정 시 `BmsToUnbeatable/`와 `UNBEATABLE custom mode/` 양쪽에 반영하며, 모드(`net472`)에서는 `double.IsFinite`·`string.Create` 사용을 금지한다.
5. **순수 로직 분리:** 난이도 판별·음원 선택·노트/홀드 페어링·채널 18 수집·오래된 차트 선별·보존 차트 판정(`KeepsPreviousChart`)·`CopyIfChanged`는 `ChartConversion.cs`에, `.hwa-cache` 직렬화·고아 곡 선별/삭제는 `HwaCache.cs`에, 버전 상수는 `ModMetadata.cs`에 유지해 `UNBEATABLE.Tests`가 직접 링크할 수 있게 둔다.
6. **디컴파일본 비보관:** 게임 디컴파일 소스는 저장소에 두지 않고 필요 시 `ilspycmd -t <TypeName>`으로 즉시 확인한다.
7. **버전 및 GitHub 릴리스 규칙:** 버그·내성·최적화는 패치, 새 기능은 마이너를 올리고(`v0.3.0` → `v0.4.0`: 고아 곡 정리), 패치 번호가 10을 넘어가도 마이너를 올리며(`v0.2.22` → `v0.3.0`), 배포 시 zip으로 묶지 말고 빌드된 `.dll` 파일 자체를 개별 릴리스 에셋으로 첨부한다(`2026-12-01`·`2026-12-17` 지시).
8. **`Assembly-CSharp` 컴파일 참조 금지 (풀코스 5회차):** 모드 csproj에는 `Assembly-CSharp` 참조가 없다. 게임 타입은 `UnbeatableModEntry.ResolveGameType`(정규 이름 → 단순 이름 폴백), 멤버는 리플렉션 후보명으로 찾고, Harmony 패치의 `__instance`는 `object`로 받는다. 게임 타입을 코드에 직접 쓰면 빌드가 실패하는 것이 의도다(업데이트로 이름이 바뀌어도 JIT `TypeLoadException`이 날 자리가 없게 하기 위함).

## 빌드 · 테스트 · 실행

- **솔루션:** `UNBEATABLE custom mode.slnx`
- **단위 테스트 (`net8.0` xUnit):**
  `dotnet test "UNBEATABLE.Tests\UNBEATABLE.Tests.csproj" -c Release`
- **CLI 빌드 (`net10.0`):**
  `dotnet build "BmsToUnbeatable\BmsToUnbeatable.csproj" -c Release`
- **MelonLoader 모드 빌드 (`net472`):**
  `& "C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe" "UNBEATABLE custom mode\UNBEATABLE custom mode.csproj" /p:Configuration=Release /t:Build /v:minimal /nologo`
  (다른 경로 지정: `/p:GameDir="D:\Games\UNBEATABLE"`)
- **로컬 배포 경로:** `UNBEATABLE custom mode\bin\Release\UNBEATABLE custom mode.dll` → `H:\steam\steamapps\common\UNBEATABLE\Mods\` (게임 DLL·`.pdb` 제외)

## 상세 문서 라우팅 (docs/handover/)

| 문서 | 다루는 내용 |
| --- | --- |
| [environment-and-build.md](docs/handover/environment-and-build.md) | 메타데이터, git 원격/커밋, Steam Build ID·고정 여부, 런타임/프로젝트 구성, 빌드·배포·릴리스 규칙 |
| [architecture-and-hooks.md](docs/handover/architecture-and-hooks.md) | `Awake` Prefix 주입·`UnlockAll`·`.hwa-cache`·STOP/채널 폭 설계 의도, Melon/Harmony 훅, 소스 목록 |
| [dead-ends-and-verification.md](docs/handover/dead-ends-and-verification.md) | 실패 이력(Dead Ends), `net472` 제약, 미확인 인게임 항목, 다음 작업자 체크리스트 |
| [README.md](README.md) | 프로젝트 사용자·개발자 개요 문서 |
| [CHANGELOG.md](CHANGELOG.md) | 버전별 변경 이력 |
