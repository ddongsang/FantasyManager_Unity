# 11단계 — 첫 플레이어블 프로토타입 통합 검증

> 상태: **완료 — v1 종료 (2026-11-26, ADR)**. 스모크(2026-10-19)·P-Visual(2026-10-20) 완료, 열린 이슈 0건. 캐릭터·배경 아트 확보는 `[v2]`로 이월.
> 범위: migration §7 1~10단계로 만든 개별 시스템을 **하나의 루프로 이어 붙여** 돌려 보고, 흐름 구멍(🔴)과 UX 폴리시(🟡)를 모아 슬라이스로 정리한다.
> 새 시스템 spec이 아니라 **검증 체크리스트 + 이슈 로그 + 폴리시 슬라이스 계획**이다.

## 0. 목표 / 완료 조건

- **North Star 루프가 닫힌다** (overview): 로비 → 덱 편성 → 매치(Setup → 라운드 → TacticEdit → 라운드 …) → 결과(정산) → 로비 → (패배 후) 브리딩/가챠/영입 → 덱 조정 → 다시 매치.
- **완료 조건**
  1. §2 시나리오 S1~S9 전부 통과 (흐름이 멈추거나 화면이 막히는 곳 없음).
  2. 🔴 이슈 0건. 🟡 이슈는 이번 단계에서 고칠 것 / ⏸ 미룰 것으로 전부 분류됨.
  3. EditMode CLI 통과 + Console 에러 0건(경고는 목록화).
- **이번 단계가 아닌 것**: 새 기능 추가, 밸런스 튜닝(수치는 관찰만 기록), 아트/폰트 교체, v2 항목.

## 1. 사전 준비

| # | 항목 | 담당 |
|---|---|---|
| 1 | **기준선 CLI**: EditMode 전체 실행(Editor 닫힌 상태). 통합 검증 전에 초록인지 확인 | Claude (승인 시) |
| 2 | **새 세이브 준비**: `%USERPROFILE%\AppData\LocalLow\DefaultCompany\FantasyManager_Unity\save_slot0.json`을 다른 이름으로 백업(삭제 대신 이름 변경) → S1 실행 | 사용자 |
| 3 | Play 시작 씬 = **Lobby** (S8만 Match 직접 Play) | 사용자 |
| 4 | Console 필터: `Log.Info` 마일스톤(GameBootstrap / SceneFlow / MatchLauncher / MatchController) 보이게 | 사용자 |

> 참고 (코드 확인 완료): Enter Play Mode Options = 도메인/씬 리로드 **끔**. 정적 상태는 `GameServices`뿐이고 `GameBootstrap`이 매 Play마다 `Reset()` → Play 반복 간 잔여 상태 위험 낮음. Build Settings에 Lobby·Match 둘 다 등록됨.

## 2. 시나리오

> 각 시나리오: 단계 → 기대 결과(Console 로그 포함). 실패/이상은 §4 이슈 로그에 ID로 기록.

**진행 현황**: S1 ✅(2026-10-16, 이슈 없음 — 시작 5명·초기 wallet·Save Tools 초기화 확인) · S2 ✅(2026-10-16 — I-1 DebugMatch 우회, I-2 수정, I-3 수정. 사망 영웅은 HeroView가 사라져 클릭 대상 자체가 없음 = 의도대로) · S3 ✅(2026-10-16 — Match→Match 재로드·새 시드·프리셋 유지·잔여 없음·정산 1회·누적 반영) · S4 ✅(2026-10-16 — 정산 없음·재화/RP 불변) · S8 ✅(2026-10-16 — 디버그 요청·정산 없음 문구·불변) · S5 ✅(2026-10-19 — 가챠·브리딩·영입 → 덱 편성 → 매치) · S7 ✅(2026-10-19 — Play 재시작 후 세이브 유지) · S6 ✅(2026-10-19 — 3판 반복·버튼·로그 중복·RP 칩 타이머 정상) · S9 ✅(2026-10-19 — Esc·연타·창 크기). **S1~S9 전부 통과**

### S1. 새 세이브 첫 실행 (신규 플레이어)
1. 세이브 없는 상태로 Lobby Play.
2. 기대: `GameBootstrap: services ready` · wallet = 초기값(Gold 1000000 / Ticket 1000 / Essence 1000 / Gem 100000 — 2026-12-06 상향) · `DebugStarterTeam` 5명 지급(Q1) · 로비 RP 칩 = 시작값.
3. 컬렉션 열기 → 5명, NEW 배지 없음(시작 지급은 NEW 대상 아님 — `DebugStarterTeam_DoesNotGrantNew`). NEW 확인은 S5 가챠 후에.
4. 기대: 시작 영웅 5명(클래스 1명씩) → 첫 매치부터 5인 편성 가능(Q1).

### S2. 핵심 루프 1회 (로비 → 덱 편집 → 매치 → 결과 → 로비)
1. 로비 → 덱 편집: 영웅 배치·역할·작전·자세 변경 → 저장 → 로비 복귀.
2. 매치 시작 → `SceneFlow: loading Match (preset=…, seed=…)`.
3. Setup: 방금 저장한 프리셋이 그대로 열리는지(배치·역할) · 적 미리보기 표시 · 전투 시작.
4. 라운드 1 관전 → TacticEdit(30초): 사망자 선택 불가 · 편집 즉시 반영 · 준비 완료로 조기 종료 / 시간 만료 둘 다 한 번씩.
5. 라운드 2~3 → MatchEnd → 결과 화면: 승패·점수 줄·통계·보상(Gold/Essence/RP) 표시.
6. [로비로] → 로비의 재화 바·RP 칩이 정산값으로 갱신됐는지.
7. 기대: 정산 로그 1회만, 세이브 1회.

### S3. [⚔ 한번 더] (Match → Match 재로드)
1. 결과 화면에서 한번 더 → Match 재로드 → Setup이 같은 프리셋으로 열림, 시드는 새 값.
2. 기대: 이전 매치의 HeroView/HP 바/카메라 타깃 잔여 없음 · 정산은 새 매치에서 다시 1회.
3. rewards-season spec §7.3 "Match → Match 재로드 동작 확인" 항목 **여기서 확정**.

### S4. Setup 취소 → 로비
1. 매치 진입 → Setup에서 뒤로/취소 → 확인 팝업 → 로비.
2. 기대: 정산 없음 · 재화/RP 변화 없음 · 로비 정상.

### S5. 매크로 루프 (North Star)
1. 매치 패배(또는 무승부) → 로비.
2. 가챠 10연(초기 Ticket 10) → 결과 → 컬렉션에 추가 확인.
3. 브리딩: 부모 2명 선택 → 시작 → `Advance Clock`으로 완료 → 수령 → 가계도 결과.
4. 영입: 태그 선택 → 시작 → 시간 진행 → 수령.
5. 덱 편집에서 새 영웅 투입 → 매치 → 결과.
6. 기대: 새로 얻은 영웅이 덱 편집 리스트·Setup·전투에 정상 등장. 재화 차감/지급이 재화 바에 즉시 반영.

### S6. 루프 3회 반복 (누수 점검)
1. S2를 3회 연속(한번 더 2회 + 로비 경유 1회 섞어서).
2. 기대: 버튼 반응 정상(재활용 화면 구독 누수 없음) · 로그 중복 증가 없음(같은 이벤트가 2배·3배로 찍히지 않음) · RP 칩 카운트다운 타이머 중복 없음.

### S7. 세이브 지속성 (Play 재시작)
1. S5 끝난 상태에서 Play 중지 → 다시 Play.
2. 기대: 영웅·덱 프리셋·재화·RP·가챠 천장·영입/브리딩 슬롯 진행 상태 전부 유지.

### S8. Match 씬 직접 Play (테스트 런)
1. Match 씬 열고 Play.
2. 기대: `no pending match request — debug request` · 결과 화면에 "정산 없음(테스트)" 문구 · 재화/RP 불변.

### S9. 입력 엣지
- 각 화면에서 Esc/뒤로: 결과 화면은 무시(버튼으로만 이탈), TacticEdit는 뒤로 불가, 팝업은 닫힘.
- 버튼 연타: 매치 시작·한번 더·로비로 — 씬이 두 번 로드되지 않음.
- 창 크기 변경(16:9 → 세로 비율 근사): 레이아웃 깨짐 기록만(모바일 대응은 별도).

## 3. 코드 리딩으로 미리 본 위험 (스모크 때 집중 관찰)

| ID | 위험 | 근거 | 제안 |
|---|---|---|---|
| R1 | **신규 플레이어 첫 매치 3v5** | `DebugStarterTeam` 3명 지급 · `EnemyPresetTable` 1번 = 5명, 시드로 랜덤 선택 | ✅ 시작 영웅 5명으로 해소(Q1) |
| R2 | 프리셋이 유효하지 않으면 Setup이 AutoFill(컬렉션 앞 5명)로 열림 → 덱 편집에서 만든 것과 다르게 보일 수 있음 | `MatchLauncher.DraftFor` | S2-3에서 확인 |
| R3 | Match → Match 재로드는 단위 테스트만 있고 스모크 미확정 | rewards-season §7.3 | ✅ S3 스모크로 확정(2026-10-16) |
| R4 | 로비 매치 버튼·한번 더 시드 = `Environment.TickCount` — 빠른 연속 시작 시 같은 시드 가능(무해, 기록만) | `LobbyScreen.OnMatchClicked` | ⏸ v2 서버 시드 |

## 4. 이슈 로그

> 스모크 중 발견 즉시 추가. 심각도: 🔴 흐름 막힘/데이터 손상 · 🟡 UX 폴리시 · ⚪ v2 이상으로 미룸.
> 결정: **이번 단계 수정** / ⏸ 보류(decide-by 필수).

| ID | 시나리오 | 증상 | 심각도 | 결정 |
|---|---|---|---|---|
| I-1 | S2 | 1라운드에서 적 전멸 → 매치 즉시 종료(전멸 = 매치 종료 규칙) → TacticEdit·2~3라운드 검증 불가. 5v5에서도 재현(사용자 확인) — 프리셋 인원 문제 아님. 원인(아군 우세 밸런스 vs 60초 라운드가 길어서) 미확정 — 밸런스 관찰 항목 | 🟡 (테스트 차단 + Pillar 2 "라운드 사이 적응" 약화 우려) | ✅ **결함 아님(2026-10-20)** — 적이 약하면 1라운드에 끝나는 건 정상 결과. 문제는 TacticEdit 테스트 차단뿐이었고 §8 `DebugMatch` "End Round Now"로 해소(2026-10-16). 밸런스 검토는 ⏸ — decide-by: 스킬·팀 전술 구현 후(변수가 다 들어온 뒤) |
| I-2 | S2 | TacticEdit(DebugMatch로 1라운드 강제 종료 후)에서 아군 캐릭터 클릭이 안 됨 → 전술 편집 불가. **원인**: Match 씬에서 `FormationField`가 빌드시트(meta-ui §15 — FormationStage 오브젝트에 부착)와 달리 `StageVisuals`에 붙어 있었음 → 전투 시작 시 `Deactivate`가 StageVisuals를 끄면서 필드 Update도 멈춤(`[DIAG]` 실측: `activeInHierarchy=False`). Lobby 씬은 정상. S6(2026-10-12) 때부터 같은 배선 — S6 스모크에서 클릭 선택이 실제로 검증되지 않았던 것으로 보임 | 🔴 (Pillar 2 핵심 기능) | ✅ **수정 완료(2026-10-16)**: 씬에서 컴포넌트를 FormationStage로 이동(사용자) + `FormationStage.Awake` 배선 가드(필드가 StageVisuals 아래면 Error). 스모크로 클릭 확인 |
| I-3 | S2 | TacticEdit 중 HUD 배속 버튼이 클릭됨(작전 시간은 실시간이라 효과 없음, 다음 라운드 배속만 바뀜) | 🟡 | ✅ **수정(2026-10-16)**: `MatchHud`가 TacticEdit 동안 버튼을 흐리게 + 클릭 차단(런타임 `CanvasGroup` — UI asmdef에 uGUI 참조 추가 없이) + `CycleSpeed` 상태 가드. 스모크 확인 |

## 5. 폴리시 슬라이스 (스모크 후 확정)

- 이슈 로그를 원인 영역별로 묶어 슬라이스 P1, P2 … 로 나눈다(예: 흐름 구멍 / 화면 전환 / 텍스트·표시 / 입력).
- 슬라이스마다: 수정 → (필요 시) 구현·리뷰 서브에이전트 → CLI → 해당 시나리오 재스모크.
- 🔴는 P1에 전부. 🟡는 사용자와 함께 이번/⏸ 분류.
- **P0 (스모크 전)**: Q1 시작 영웅 5명 + §7 세이브 도구 — S1을 반복하기 쉽게 먼저 넣는다.
- **P-Visual (별도 트랙, ⏸Q3)**: "웹 페이지 느낌" 탈피. 스모크 중 **어느 화면/요소가 웹 같은지 스크린샷 + 한 줄 메모**를 §4에 `[Visual]` 태그로 모은다. 그걸 근거로 비주얼 방향안(장식 프레임·9-slice 패널, 버튼 눌림/전환 연출, 텍스트 대신 아이콘, 게임 폰트 등 — 대부분 아트 에셋이 필요)을 트레이드오프와 함께 제안하고, `ui-style-guide.md` 개정 → 화면별 적용 순으로 진행.

## 6. Open Questions

**차단 항목: 없음** (스모크 진행에 필요한 결정 없음).

- ✅ **Q1 신규 플레이어 3v5** → **시작 영웅 5명**(사용자 2026-10-16). `DebugStarterTeam.DefaultGrantCount` 3 → 5 = `CharacterTable` 5행 전부(전사·궁수·마법사·단검·사제, 클래스 1명씩). 지급 경로·멱등성(컬렉션이 비었을 때만)은 그대로. 이름 `DebugStarterTeam`은 유지 — 튜토리얼 지급으로 대체할 때 정리(rewards-season ⏸Q5 decide-by 그대로).  **구현 완료(P0)**.
- ✅ **Q2 세이브 도구** → **백업/복원/초기화 Editor 창**(사용자 2026-10-16). 설계 = §7.  **구현 완료(P0, 2026-10-16)** — `SaveBackupStore` + `SaveToolsWindow` + `SaveBackupStoreTests`.
- ✅ **Q3 폴리시 범위 컷** → **종결(2026-10-20)**. 이슈 로그 열린 항목 0건(I-1 결함 아님, I-2·I-3 수정)이라 흐름 폴리시 슬라이스(P1~)는 만들지 않음. 비주얼 트랙(§5 P-Visual, "웹 페이지 느낌" 탈피)은 완료. 남은 건 아트 확보(별도 작업) → `[v2]` 이월(2026-11-26).

## 7. 세이브 백업 도구 (Q2)

### 7.1 범위
- **Editor 전용 창** `FantasyManager > Save Tools` (`FantasyManager.Editor` asmdef — asmdef 변경 없음, 이미 Core 참조).
- 기능: ① **백업**(현재 세이브 → 백업 파일) ② **복원**(선택한 백업 → 현재 세이브로 교체) ③ **초기화**(현재 세이브를 백업 폴더로 이동 → 다음 Play가 새 세이브) ④ 백업 폴더 열기.
- 런타임 코드·빌드에는 들어가지 않음.

### 7.2 파일 배치
- 현재 세이브: `{persistentDataPath}/save_slot0.json` (기존). 경로는 `SaveService`의 공개 정적 경로(`SaveService.DefaultPath`)로 노출 — Editor 창이 상수를 복사하지 않게.
- 백업: `{persistentDataPath}/SaveBackups/{yyyyMMdd-HHmmss}[_{라벨}].json`. 라벨 = 창의 입력칸(선택, 파일명에 못 쓰는 문자는 `_`로).
- 목록: 백업 폴더의 `*.json`을 최신순으로 표시(파일명 · 수정 시각 · 크기).

### 7.3 동작 규칙
- **복원·초기화 전 자동 백업**: 복원은 현재 세이브가 있으면 먼저 `{시각}_auto-before-restore`로 복사 백업 후 교체. 초기화는 현재 세이브를 `{시각}_auto-before-reset`으로 **백업 폴더에 이동**(복사+삭제 대신 이동 — 지우는 단계 없음). 같은 초·같은 라벨이면 `-2`, `-3` 접미사(덮어쓰기 없음). 복원/초기화는 확인 대화상자 후 실행.
- **Play 중에는 복원·초기화 비활성**(버튼 회색 + "Play 중지 후 사용" 안내). 이유: 실행 중 서비스가 세이브를 메모리에 들고 있어서 파일만 바꾸면 다음 저장 때 다시 덮어씀. Play 중 핫스왑(서비스 재초기화 + 로비 재로드)은 ⏸(필요해지면).
- **백업은 Play 중에도 허용** — 게임이 변경 즉시 저장하므로 디스크 파일 = 현재 상태.
- 백업 삭제 버튼은 없음(v1) — 폴더 열기로 사용자가 직접 정리.
- 현재 세이브가 없을 때: 백업 버튼 비활성, 복원은 가능(자동 백업 생략).

### 7.4 코드 구조
- `SaveBackupStore`(Editor, POCO) — 세이브 경로·백업 폴더를 생성자로 받음(테스트 시 임시 폴더). `Backup(label)` / `List()` / `Restore(file)` / `Reset()` / 파일명 정리. 파일 IO만, Unity API 없음.
- `SaveToolsWindow`(Editor, `EditorWindow`) — IMGUI, 버튼 → store 호출, Play 여부로 버튼 활성화.
- EditMode 테스트: 임시 폴더에서 백업 → 목록 최신순 · 복원 시 자동 백업 생성 + 내용 교체 · 초기화 시 자동 백업 + 세이브 제거 · 라벨 정리.

### 7.5 머릿속 시뮬레이션
1. 사용자: 메뉴 → Save Tools → 라벨 "s5-done" → 백업 → 목록 맨 위에 `20261016-1530_s5-done.json`.
2. Play → S1 새 세이브 시험을 하고 싶음 → Play 중지 → 초기화 → 확인 → `save_slot0.json`이 `_auto-before-reset`으로 백업 폴더에 이동 → Play → 부트 로그 wallet 초기값 · 영웅 5명.
3. 다시 S5 상태로 → Play 중지 → 목록에서 `s5-done` 선택 → 복원 → 확인 → 현재(새 세이브)는 `_auto-before-restore`로 백업 후 교체 → Play → S5 상태.

## 8. 매치 디버그 도구 — `DebugMatch` (I-1)

- **목적**: 1라운드 전멸로 TacticEdit·2~3라운드를 검증할 수 없는 문제(I-1) 우회. 단축키 대신 `DebugAcquisition` 패턴(사용자 2026-10-16).
- **`DebugMatch`**(`Scripts/Match/Debug/`, Match asmdef — App은 Match를 참조하지 않아 asmdef 변경 없이 여기 둠). 파일 전체 `#if UNITY_EDITOR`. Match 씬 GameObject에 부착(수동 배치), Inspector 우클릭 메뉴.
  - **End Round Now** — `RoundInProgress`일 때만: 현재 HP로 라운드 즉시 종료 → 정상 라운드 종료 경로(라운드 1·2 → TacticEdit, 마지막 라운드 → MatchEnd + 정산). 그 외 상태 = 경고 로그만. 전멸 전에 눌러야 함.
  - `MatchController` 참조는 선택 — 비우면 클릭 시 `FindAnyObjectByType`(매 프레임 아님).
- **하부**: `CombatSimulation.ForceEnd()`(틱 사이 호출, RNG 미사용 → 틱 결정성 불변. 이미 끝난 라운드면 false) + `RoundEndReason.Forced`(Tick은 생성 안 함) + `MatchController.DebugEndRound()`(internal, `#if UNITY_EDITOR`).
- **정산**: 로비 경유 매치면 강제 종료해도 정상 정산(테스트 편의). 강제 종료 라운드는 서버 재시뮬 재현 불가 — Editor 전용이라 무관.
- **테스트**: `Simulation_ForceEnd_EndsWithCurrentHp_Once` · `Simulation_ForceEnd_AfterNaturalEnd_Ignored`.
