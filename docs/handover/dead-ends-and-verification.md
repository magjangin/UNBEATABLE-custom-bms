# 실패 이력 · 미확인 검증 항목 · 다음 작업자 안내

> `2026-12-29`에 `v0.5.7`(리팩토링만, 동작 그대로)을 게시 전에 같은 방법으로 돌려 PASS. `2026-12-30`에 `v0.5.8`(리팩토링만)을 MelonLoader 0.7.5에서 PASS.
> `2026-12-28`에 `v0.5.6`을 게시 전에 같은 방법으로 돌려 PASS(곡 목록 592개 중 커스텀 1개, 12초 동안 노트 99개 중 18개, 음원 재생 중).
> `2026-12-26`에 `v0.5.2` 게시본을 게임(2.7.1)에서 돌려 **변환 곡 플레이까지 확인**했다(`python tools/smoke/run.py`): 곡 목록 671개 중 커스텀 1개, `TrainStationRhythm` 장면, 12초 동안 노트 99개 중 18개가 나오고 음원 재생 중, 예외 0건. 곡 선택 화면에서 사람이 고르는 경로와 직접 친 판정은 확인하지 않았다.
> **"실측"** 표시는 디스크/`ilspycmd`/단위 테스트에서 직접 확인한 값, **"미확인"**은 실기 실행에서 확인할 항목이다.

## 1. 시도했다가 실패한 것들 (Dead Ends)

- **CLI와 모드 코어 공유 구조 유지:** `BmsToUnbeatable/`(CLI, `net10.0`)은 `UNBEATABLE custom mode/`(모드, `net472`)의 순수 C# 코어(`BmsChart`, `BmsControlFlow`, `BmsParser`, `LegacyTextDecoder`, `BmsTiming`, `UnbeatableExporter`, `ChartConversion`, `ChartConversion.Files`, `ModMetadata`)를 링크하므로 코어 수정 시 양쪽에 자동 반영된다. 단, `net472` 미지원 API 사용 금지 규칙을 항상 지켜야 한다.
- **`net472` 미지원 API:** `net472` 모드 프로젝트에서는 `double.IsFinite`와 `string.Create`를 사용할 수 없으므로 `!double.IsNaN && !double.IsInfinity` 및 `string.Format(CultureInfo.InvariantCulture, ...)`를 사용한다.
- **`CustomSongs` 내 `.txt` 부가 파일 금지:** `CustomSongs/<곡>/` 폴더 안에 `.txt` 확장자로 부가 파일을 두면 `ArcadeSongDatabase.LoadCustoms()`가 비트맵으로 읽으려다 실패하므로 메타데이터/캐시는 `.hwa-cache` 같은 비-`.txt` 이름을 써야 한다.
- **`Log`를 `OnInitializeMelon`에서만 설정 (`v0.2.16`~`v0.3.0`, 풀코스 5회차에 수정):** Harmony `Prepare()`가 `OnInitializeMelon`보다 먼저 실행돼 `Log?.`가 전부 건너뛰어졌다. 그래서 `v0.2.16`부터 있던 "세션당 1회 시그니처 진단 로그"는 실제로 한 번도 찍히지 않았다. 패치 클래스에서 쓰는 로거는 `OnEarlyInitializeMelon`에서 넣어야 한다.
- **게임 타입을 `typeof(...)`·패치 매개변수 타입으로 직접 쓰기 (풀코스 5회차에 제거):** 네임스페이스만 옮겨져도 패치 클래스 정적 초기화가 `TypeLoadException`으로 죽어 패치가 통째로 빠진다(변환은 MelonLoader의 타입별 `try/catch` 덕에 계속 됨). 지금은 csproj에서 `Assembly-CSharp` 참조를 빼서 이런 코드가 아예 빌드되지 않는다.

## 2. 미확인 항목 (인게임 실기 확인 필요)

- `v0.2.20`의 `ArcadeSongDatabase.Awake` `[HarmonyPrepare]` + `Prefix` 단일 패스 로드 및 진단 로그 동작 — **일부 실측 (`2026-12-22`, 게임 2.7.1, `v0.4.3`):** `ForceLoadCustomSongsPatch bound (game=2.7.1, type=Arcade.UI.SongSelect.ArcadeSongDatabase, flag=_loadCustomSongs, category=customCategory, ...)` 로그가 찍혔고 오류가 없었다. `Prepare()`가 두 번 불려 같은 줄이 두 번 나왔으며, `v0.4.5`에서 `_boundLogged` 플래그로 세션당 1회만 출력하도록 정리했고, `v0.5.0`(2026-12-26)에서 한 번만 찍히는 것과 곡 1개 변환(99노트, 실패 0, 206ms)을 확인했다. 곡 선택 화면에 곡이 실제로 뜨는지는 남은 확인 항목이다
- `.hwa-cache` 무효화(적중은 `2026-12-26` 실측: `1 cached`) 및 `#STAGEFILE` `.png` 커버 폴백 동작
- `MelonPreferences` (`UNBEATABLE_Custom_Mode`) `UnlockAll` 리플렉션 토글의 실제 게임 실행(인게임) 확인
- 풀코스 3회차 고아 곡 정리(`PruneOrphanedSongs`): `hwa/<곡>` 삭제 후 재실행 시 곡 선택 화면에서 사라지는지, 로그 `orphaned song(s) removed` 수치
- 게임 Mono에서 `Encoding.GetEncoding("shift_jis")`가 실패하는지(`I18N.CJK.dll` 부재는 실측), Shift-JIS 제목이 대체 문자로 보이는지
- DepotDownloader 다운그레이드 기록 (현재 설치 폴더에서 미확인)

- **점검을 따로 넣는 도우미 모드로 두지 않는 이유 (`v0.7.0`에서 합침):** 예전 도우미(`zz_smoke_play.dll`)는 판정 뒤 스크립트가 게임을 강제로 끄는 것에 기댔고, 게임 타입을 직접 참조해 게임 업데이트 뒤에는 빌드부터 깨질 수 있었다.
- **점검(`SmokeTest.cs`)에서 `ArcadeSongDatabase.PlaySong`을 쓰지 않는 이유:** 부르는 즉시 플레이 횟수가 사용자의 기록 파일에 저장된다. `LevelManager.LoadCustomArcadeLevel`은 곡만 연다. 그래도 게임을 켜고 아케이드 메뉴를 여는 것만으로 실행 횟수·플레이 시간이 늘고, 밀린 도전과제가 정산된다(평소에 게임을 켤 때와 같다).

## 3. 다음 작업자에게

1. 작업 전 `appmanifest_2240620.acf`의 `buildid`를 기준 Build ID(**`27282936`**)와 비교한다. 다르면 `ilspycmd`로 `ArcadeSongDatabase.Awake` / `LoadDatabase` / `MainProgressionContainer` 시그니처부터 다시 확인한다.
2. 인게임 동작을 확인하면 위 **미확인** 항목을 실측 결과로 갱신한다.

## 커버 폴백은 모든 차트를 본다 (`v0.2.21` → `v0.2.22` → 풀코스 3회차)

- `#STAGEFILE` 커버를 이번에 다시 변환한 차트에서만 찾으면, 캐시로 건너뛴 다른 난이도만 `#STAGEFILE`을 가진 곡에서 `cover.png`가 "오래된 파일"로 지워진다(`v0.2.21`에서 발견).
- `v0.2.21`은 매 실행 모든 BMS를 다시 파싱해 찾았고, `v0.2.22`는 `.hwa-cache` 6번째 필드(`StageCoverFile`)를 읽도록 바꿨으나 캐시 값을 검증 없이 `Path.Combine`에 넣었다. 풀코스 3회차부터 캐시 이름을 `ChartConversion.FindStageCover`로 넘겨 다시 검증한다. 모든 차트를 보되 BMS 재파싱은 하지 않는다.

## 고아 곡 정리에서 피한 함정 (풀코스 3·4회차)

- **폴더 통째로 지우기 금지:** `Directory.Delete(outDir, recursive: true)`는 사용자가 넣은 파일까지 지운다. 일반 변환이 관리하는 패턴(`*.txt`, 음원, 미러 미디어, `.tmp`)만 지우고, 폴더는 비었을 때만 지운다.
- **캐시 목록만으로 소유 판정 (3회차 → 4회차에 폐기):** 실패해 보존된 난이도나 이전 캐시 버전의 `.txt`는 새 캐시에 없어 남았고, 남은 `.txt` 때문에 곡이 계속 보였다. 폴더의 실제 파일을 패턴으로 판정한다.
- **차트 변환 전 폴더·음원 먼저 쓰기 (4회차에 수정):** 표식 없는 폴더에 음원 사본만 남아 정리할 방법이 없었다.
- **`.hwa-cache` 먼저 지우기 금지:** 잠긴 파일 때문에 일부만 지워졌는데 캐시가 사라지면 그 폴더는 더 이상 "모드가 만든 폴더"로 인식되지 않아 영원히 남는다. 캐시는 마지막에, 나머지가 모두 지워졌을 때만 지운다.
- **`hwa/`가 없던 첫 실행 정리 금지:** `CustomSongs`는 설치본끼리 공유되므로, 새 설치본의 빈 `hwa/`를 기준으로 정리하면 다른 설치본에서 변환한 곡이 모두 지워진다.
