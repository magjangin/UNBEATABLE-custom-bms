# 실패 이력 · 미확인 검증 항목 · 다음 작업자 안내

> 이 문서의 기준 시점(`2026-12-17`, `v0.2.22`)에 게임 프로세스를 띄운 인게임 재검증은 하지 않았다.
> **"실측"** 표시는 디스크/`ilspycmd`/단위 테스트에서 직접 확인한 값, **"미확인"**은 실기 실행에서 확인할 항목이다.

## 1. 시도했다가 실패한 것들 (Dead Ends)

- **CLI와 모드 코어 공유 구조 유지:** `BmsToUnbeatable/`(CLI, `net10.0`)은 `UNBEATABLE custom mode/`(모드, `net472`)의 순수 C# 코어 5개(`BmsChart`, `BmsParser`, `BmsTiming`, `ChartConversion`, `UnbeatableExporter`)를 링크하므로 코어 수정 시 양쪽에 자동 반영된다. 단, `net472` 미지원 API 사용 금지 규칙을 항상 지켜야 한다.
- **`net472` 미지원 API:** `net472` 모드 프로젝트에서는 `double.IsFinite`와 `string.Create`를 사용할 수 없으므로 `!double.IsNaN && !double.IsInfinity` 및 `string.Format(CultureInfo.InvariantCulture, ...)`를 사용한다.
- **`CustomSongs` 내 `.txt` 부가 파일 금지:** `CustomSongs/<곡>/` 폴더 안에 `.txt` 확장자로 부가 파일을 두면 `ArcadeSongDatabase.LoadCustoms()`가 비트맵으로 읽으려다 실패하므로 메타데이터/캐시는 `.hwa-cache` 같은 비-`.txt` 이름을 써야 한다.

## 2. 미확인 항목 (인게임 실기 확인 필요)

- `v0.2.20`의 `ArcadeSongDatabase.Awake` `[HarmonyPrepare]` + `Prefix` 단일 패스 로드 및 진단 로그 동작
- `.hwa-cache` 캐시 적중/무효화 및 `#STAGEFILE` `.png` 커버 폴백 동작
- `MelonPreferences` (`UNBEATABLE_Custom_Mode`) `UnlockAll` 리플렉션 토글의 실제 게임 실행(인게임) 확인
- DepotDownloader 다운그레이드 기록 (현재 설치 폴더에서 미확인)

## 3. 다음 작업자에게

1. 작업 전 `appmanifest_2240620.acf`의 `buildid`를 기준 Build ID(**`27282936`**)와 비교한다. 다르면 `ilspycmd`로 `ArcadeSongDatabase.Awake` / `LoadDatabase` / `MainProgressionContainer` 시그니처부터 다시 확인한다.
2. 인게임 동작을 확인하면 위 **미확인** 항목을 실측 결과로 갱신한다.

## 커버 폴백은 모든 차트를 본다 (`v0.2.21`)

- `#STAGEFILE` 커버를 이번에 다시 변환한 차트에서만 찾으면, 캐시로 건너뛴 다른 난이도만 `#STAGEFILE`을 가진 곡에서 `cover.png`가 "오래된 파일"로 지워진다. `ChartConversion.FindStageCover`가 폴더의 모든 BMS를 확인한다.
