# 환경 · 버전 · 빌드 · 배포

> 최종 갱신: `2027-01-02` (`v0.7.1`, Build ID `27282936` 재대조).

## 1. 프로젝트 메타데이터 및 Git 저장소

- **프로젝트 구성:** UNBEATABLE 커스텀 BMS 로더 MelonLoader 모드(`UNBEATABLE custom mode/`) + 독립 CLI 변환기(`BmsToUnbeatable/`) + xUnit 단위 테스트(`UNBEATABLE.Tests/`, 217개 테스트) + Python 스모크 설정 테스트(`tools/smoke/test_run.py`, 8개 테스트)
- **버전:** `0.7.1` (`ModMetadata.cs` 단일 진실 공급원 + `BmsToUnbeatable.csproj`)
- **버전 정책:** 버그 수정·업데이트 내성·최적화는 패치, 새 기능은 마이너를 올린다. 패치 번호가 10을 넘어가도 마이너를 올린다(`v0.2.22` → `v0.3.0`). `v0.4.0`은 고아 곡 정리(`PruneOrphanedSongs`)라는 새 기능 때문에 마이너를 올렸다.
- **솔루션:** `UNBEATABLE custom mode.slnx`
- **git 원격:**
  - `origin`: `https://github.com/magjangin/UNBEATABLE-custom-bms.git`
  - `local`: `H:\local-repos\UNBEATABLE custom mode.git`
- **최근 커밋 (`main`):**
  - `ff663c3` fix(build): DLL에 빌드 폴더 경로를 남기지 않기
  - `11293ae` Merge branch 'chore/fullcourse-0102b' (v0.7.0)
  - `ee36fe9` Merge branch 'feature/builtin-smoke-test' (v0.7.0)
  - `c89a620` Merge branch 'refactor/full-course-0102b' (v0.6.3)
  - 최신 목록은 `git log --oneline -15`로 확인.
- **관련 문서:** [README.md](../../README.md), [CHANGELOG.md](../../CHANGELOG.md)

## 2. 게임 버전 및 고정 여부

| 게임 | 설치 경로 | AppID | Steam Build ID (실측) | AutoUpdateBehavior | .acf 읽기 전용 |
| --- | --- | --- | --- | --- | --- |
| UNBEATABLE | `H:\steam\steamapps\common\UNBEATABLE` | 2240620 | **27282936** (기존 `26986697`에서 시그니처 변경 없음 확인) | 1 (`2026-12-31` 실측) | 아니오 |

- **고정 여부:** `.acf`의 `AutoUpdateBehavior`가 `1`(실행 시에만 업데이트)이며 읽기 전용이 아니므로, 게임 업데이트 시 Build ID가 달라질 수 있다. 작업 전 `appmanifest_2240620.acf`의 `buildid`를 비교할 것.
- **DepotDownloader 다운그레이드:** 이 폴더에서 다운그레이드 기록은 찾지 못했다(**미확인**). 버전을 고정하려면 DepotDownloader로 위 Build ID의 매니페스트를 받아 두고, `.acf`를 읽기 전용으로 바꿔 업데이트를 막는다.

## 3. 런타임 백엔드 및 디컴파일 경로

- **UNBEATABLE:** Unity / **Mono** / Unity `6000.3.6f1` / x64 (**실측**)
  - 설치된 MelonLoader: `0.7.5`(2026-12-30 실측) (`MelonLoader\net472\MelonLoader.dll`, `0Harmony.dll`)
  - 컴파일 참조: `MelonLoader.dll`·`0Harmony.dll`(HarmonyX `2.10.2`)·`UnityEngine.dll`·`UnityEngine.CoreModule.dll`. **`Assembly-CSharp.dll`은 일부러 참조하지 않는다**(풀코스 5회차, 게임 타입은 런타임 리플렉션). 시그니처 확인용 디컴파일 대상은 여전히 `H:\steam\steamapps\common\UNBEATABLE\UNBEATABLE_Data\Managed\Assembly-CSharp.dll`.
- **프로젝트 타깃 및 구성:**
  - `UNBEATABLE custom mode\UNBEATABLE custom mode.csproj`: `net472` (구형 csproj, `LangVersion 10.0`, `<GameDir>` 조건부 기본값, `Deterministic`+`PathMap`, `MSB3270` 경고 해소)
  - `BmsToUnbeatable\BmsToUnbeatable.csproj`: `net10.0` (SDK 스타일, `<Version>0.7.1</Version>`, `Deterministic`+`PathMap`, `ModMetadata.cs` 포함 9개 공유 파일 링크)
  - `UNBEATABLE.Tests\UNBEATABLE.Tests.csproj`: `net8.0` xUnit (`UNBEATABLE custom mode/`의 순수 C# 파일 10개를 링크하여 217개 테스트 직접 검증)
- **디컴파일 원칙:** 디컴파일본은 이 저장소에 두지 않으며, 아래 명령으로 즉시 시그니처를 확인한다.
  ```powershell
  ilspycmd -t <TypeName> "<GameDir>\UNBEATABLE_Data\Managed\Assembly-CSharp.dll"
  ```

## 4. 빌드 명령, 테스트 및 배포 경로

- **단위 테스트 (`net8.0` xUnit):**
  ```powershell
  dotnet test "UNBEATABLE.Tests\UNBEATABLE.Tests.csproj" -c Release
  ```
- **CLI (`net10.0`):**
  ```powershell
  dotnet build "BmsToUnbeatable\BmsToUnbeatable.csproj" -c Release
  ```
- **MelonLoader 모드 (`net472`):**
  ```powershell
  & "C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe" "UNBEATABLE custom mode\UNBEATABLE custom mode.csproj" /p:Configuration=Release /t:Build /v:minimal /nologo
  ```
  - 다른 게임 경로로 빌드할 때: `/p:GameDir="D:\Games\UNBEATABLE"`
- **로컬 배포 경로:** 빌드된 `UNBEATABLE custom mode\bin\Release\UNBEATABLE custom mode.dll`을 `H:\steam\steamapps\common\UNBEATABLE\Mods\`에 복사한다 (게임 DLL·`.pdb`는 배포 zip에 포함하지 않음).

## 5. GitHub 릴리스 배포 규칙

- **GitHub 릴리스에 배포할 때는 빌드된 `.dll` 파일 자체를 릴리스 에셋으로 올린다.** zip으로 묶어 올리지 않는다.
- 여러 DLL이 필요하면 각 `.dll`을 개별 에셋으로 첨부한다. (`2026-12-01` 사용자 지시)
