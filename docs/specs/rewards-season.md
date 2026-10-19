# 10단계 보상 / 시즌 / 랭크포인트 — Unity 구현 명세

> **단계**: migration §7 10단계 "보상/시즌/랭크포인트". **릴리스**: MVP(v1).
> **design 원천**: `docs/design/02-systems/combat.md` §10(매치 종료 + 보상) · `docs/design/02-systems/match-ui.md` §5(Screen 4 MatchEnd) · 목업 `docs/design/mockups/ui-mockup-v1.html` **09**(매치 결과).
> **UE 원천(대조 §1)**: `docs/specs/combat.md` §8(점수·승점·매치 보상·`USeasonSubsystem`·`HandleMatchEnded`).
> **선행 Unity 자산(재사용)**: `MatchVerdict`/`MatchOutcome`(8단계 S6) · `IPlayerWallet`/`IClock`/세이브 섹션 패턴(9단계 A1) · `MatchRewardTable`/`SeasonRewardTable` CSV+DTO + ConstantTable `Match_RankPoint_*`/`Season_Length_Weeks`(2단계) · `ISimObserver`(5단계) · UITK `ScreenStack`/`UiRoot`(8단계) · `SceneFlow.LoadMatch/LoadLobby`.
> 작성: 2026-10-13. 상태: **검토 완료(2026-10-14, Q1~Q7 결정) — design 개정 → R1 대기**.

---

## 0. 범위 (Scope)

### ✅ 포함
1. **매치 정산** — MatchEnd 진입 시 **딱 1회**: 판정 → 승점(정규화 비율 + 전멸 보너스) → 매치 보상(Gold + Essence) → RP 반영 → 저장 1회.
2. **시즌 서비스** — 시즌 ID(v1 = 1 고정) · 시즌 시작 시각(첫 실행 시 세이브에 고정) · 길이(`Season_Length_Weeks`) · RP 누적(시작값 1000, 하한 0) · 세이브 섹션.
3. **매치 통계 집계** — 관찰자(`ISimObserver`)로 전투 시간 · 진행 라운드 · 총 피해량 · 받은 피해 · MVP. 표시 전용, 시뮬 무영향.
4. **결과 화면(UITK)** — 목업 09: 판정 + 점수 줄 + 전투 통계 패널 + 획득 보상 패널 + [로비로] [⚔ 한번 더]. 기존 uGUI MatchEnd 패널 **대체(제거)**.
5. **로비 표시** — 상단에 RP · 시즌 남은 일수.
6. **데이터** — `MatchRewardTable`에 `EssenceKey` 열 추가.
7. **디버그** — RP 설정/리셋(Editor 전용, 기존 `DebugAcquisition` 확장).

### ❌ 범위 밖 (→ §18 백로그)
- **HeroExp 지급**(사용자 결정 2026-10-13: 보류 ⏸ — 레벨업 곡선·성장 적용이 없음. CSV 열은 유지)
- **시즌 티어**(사용자 결정 2026-10-13: RP 숫자만 — 티어는 design 정의 후)
- 시즌 롤오버(종료 시 리셋·ID 증가) · 시즌 종료 보상 지급(`SeasonRewardTable`, v2 서버 권한)
- 중도 이탈 패널티 · 서버 RP 검증 · 동기 PvP 보상(`SyncPvP` 행)
- 결과 연출(카운트 애니메이션) · 별점 ★(스테이지 전용 — 스테이지 도입 시)

---

## 1. UE 확정 결정 대조표 (CLAUDE.md "Design cross-check before UI specs")

> 사용자 확인 2026-10-13. ✅ = 유지 / 🔄 = 변경(사용자 OK) / ⏸ = 보류.

| # | UE 확정 결정 | 판정 | 이 spec |
|---|---|---|---|
| 1 | 점수 정산 = 매치 종료 시 1회 | ✅ | §5.3 |
| 2 | 승점 base = `sign × clamp(\|ΔHP\| / 아군 MaxHP × MaxRP, MinRP, MaxRP)` | 🔄 **정규화 비율 차 `\|r0 − r1\| × MaxRP`** — 판정(`MatchVerdict`, design match-ui §5.3 2026-06-30)과 같은 척도. UE 공식은 "판정 승 + ΔHP 음수"가 가능(작은 팀이 비율로 이김) → 승리인데 base가 음수/최소가 되는 모순 | §5.2 |
| 3 | 전멸 보너스 ±2(`Match_RankPoint_FullWipeBonus`), 최종 clamp 없음(최대 ±12) | ✅ | §5.2 |
| 4 | 반올림 `RoundToInt` | ✅ `MidpointRounding.AwayFromZero`(양수 기준 UE와 동일) | §5.2 |
| 5 | `MatchRewardTable` = PvPMode × Outcome | ✅ v1은 **`AsyncPvP` 행만** 사용(적 = 데이터 프리셋 = 비동기 성격). `SyncPvP` 행은 v2 | §3.1 |
| 6 | Essence 보상 = 단일 값 | 🔄 **`EssenceKey` 열 추가**(v1 `General`) — 9단계 에센스 다종(ADR 2026-10-12)과 정합 | §3.1 |
| 7 | HeroExp = 전 영웅 지급(`AddHeroExpForAll`) | ⏸ **지급 보류**(사용자 2026-10-13) | §18 |
| 8 | `USeasonSubsystem`(GameInstance) | 🔄 Meta 순수 .NET `SeasonService` + `ISeason`(Data) + `IClock` 주입 + 세이브 섹션 | §4 |
| 9 | RP 시작값 1000(`Match_RankPoint_StartingValue`) · 하한 0 · 저장된 SeasonId ≠ 현재 → 시작값 리셋 | ✅ | §4.2 |
| 10 | 시즌 시작 = 매 부팅 `Now`, 종료 = +4주, ID 1 고정 | 🔄 시작 시각을 **첫 실행 시 세이브에 고정**(UE는 매 부팅 리셋 → 남은 기간 표시 무의미). ID 1 고정 유지 | §4.2 |
| 11 | 시즌 종료 보상 = v2 서버, v1 stub | ✅ 만료 시 v1은 표시만("시즌 종료 · 정산 대기"), RP 계속 누적 | §4.3 |
| 12 | `OnRankPointChanged` 델리게이트 | ✅ `ISeason.RankPointChanged` | §4.1 |
| 13 | 정산 hook = `UMatchSubsystem::HandleMatchEnded` | 🔄 `MatchController`가 MatchEnd 진입 시 주입받은 `IMatchSettlement.Settle` 1회 호출 | §5.3 |
| 14 | 보상 행 lookup 실패 → 보상 미지급 + **RP도 미반영**(UE는 return) | 🔄 lookup 실패 → 재화 미지급 + Error, **RP는 반영**(RP는 테이블과 무관한 공식) | §5.4 |
| 15 | MyTeam = TeamA 하드코딩 | ✅ Team0 = 플레이어(기존 `MatchVerdict` 규약) | §5.1 |
| 16 | 로비 복귀 = 클릭 필수, 자동 이동 없음 | ✅ | §7.3 |
| 17 | 결과 표시 = 텍스트 + 색, 애니메이션 v2 | ✅ | §7 |
| 18 | 영웅별 통계 = v1 없음 | 🔄 **목업 09 통계 패널 채택**(사용자 2026-10-13): 팀 합계 + MVP. 영웅별 표는 여전히 v2 | §6·§7 |
| 19 | 결과 화면 = uGUI(UMG `WBP_MatchEnd`) | 🔄 **UITK `MatchResultScreen`**(사용자 2026-10-13) — 기존 uGUI MatchEnd 패널 제거 | §7 |
| 20 | (목업 09) [⚔ 한번 더] | ✅ 채택(사용자 2026-10-13) — 같은 프리셋 · 새 시드로 Match 재로드 | §7.3 |
| 21 | (목업 09) 별점 ★★★ | ⏸ **스테이지(PvE) 전용 개념**(사용자 2026-10-14) — PvP 매치 결과엔 불필요. v1은 그 자리에 **점수 줄**(아군/적 HP %) | §7.1·§18 |

---

## 2. 아키텍처 / 어셈블리

### 2.1 배치
| 타입 | asmdef | 근거 |
|---|---|---|
| `ISeason`, `IMatchSettlement`, `SeasonSaveData`, `MatchSettlementInput`, `MatchSettlementResult` | **Data** | 인터페이스·POCO는 최하위(기존 `IPlayerWallet` 선례). `GameServices`(Core)가 인터페이스를 보유 |
| `SeasonService`, `MatchSettlementService`, `RankPointFormula`, **`MatchVerdict`(이동)** — `MatchOutcome` enum은 **Data**(Q1 = A) | **Meta** | 서버 권한 계층(ADR 2026-09-11): 판정·승점·보상은 v2에서 서버가 재계산. 순수 .NET, 의존 전부 ctor 주입 |
| `MatchStatsCollector`, `CompositeSimObserver` | **Match** | 관전 측 관찰자(기존 `MatchViewObserver` 옆) |
| `MatchResultScreen` + `MatchResult.uxml/.uss` | **UI** | UITK 데이터 화면 |

### 2.2 `MatchVerdict` / `MatchOutcome` 이동 (Match → Meta)
- 현재 `MatchOutcome`(enum, `Match/MatchState.cs` 동거)·`MatchVerdict`(`Match/MatchVerdict.cs`)는 **Match asmdef**. Meta는 Match를 참조할 수 없음(Match → Meta 방향) → 정산 서비스가 판정을 못 씀.
- **이동**: `MatchVerdict.cs` → `Scripts/Meta/MatchVerdict.cs`(`git mv`, `.meta` 동반 — MonoBehaviour 아님, 참조 영향 없음), 네임스페이스 `FantasyManager.Match` → `FantasyManager.Meta`. `MatchOutcome` enum은 `Match/MatchState.cs`에서 꺼내 **`Data/MatchEnums.cs`**(네임스페이스 `FantasyManager.Data`)로(Q1 = A, 사용자 2026-10-14). 결과 POCO·`IMatchSettlement`가 Data에 있으므로 enum도 Data에 있어야 함.
- 영향: `MatchController`(Match, 이미 Meta 참조) · `MatchHud`(UI, 이미 Meta 참조) · 기존 테스트 → `using FantasyManager.Meta;` 추가. **asmdef 변경 없음**.
- 판정 의미는 불변(정규화 HP, `DrawEpsilon` 0.001).

### 2.3 `GameServices` 추가
`ISeason Season`, `IMatchSettlement Settlement` 2개 — `Register` 시그니처 확장(App `GameBootstrap`만 호출, `InternalsVisibleTo`). 부트스트랩 순서: `wallet` → `RewardTuning` → `season(data, save, clock, tuning)` → `settlement(data, wallet, season, save, tuning)`(튜닝 인스턴스 1개 공유).

---

## 3. 데이터

### 3.1 `MatchRewardTable.csv` — `EssenceKey` 열 추가
```csv
---,PvPMode,MatchOutcome,GoldReward,EssenceKey,EssenceReward,HeroExpReward,Notes
1,SyncPvP,Win,200,General,20,100,동기 PvP 승리 (보상 우위)
2,SyncPvP,Lose,50,General,5,30,동기 PvP 패배
3,SyncPvP,Draw,100,General,10,50,동기 PvP 무승부
4,AsyncPvP,Win,100,General,10,50,비동기 PvP 승리
5,AsyncPvP,Lose,25,General,3,15,비동기 PvP 패배
6,AsyncPvP,Draw,50,General,5,25,비동기 PvP 무승부
```
- DTO `MatchRewardData`에 `public string EssenceKey;` 추가(JsonUtility — 기존 JSON에 없으면 null → §5.4 처리). 임포터는 테이블별 **기대 헤더 목록이 하드코딩**이라 `CsvToJsonImporter`에 `EssenceKey` 추가 + Phase 2에 보상 검증 단계 추가(R1 구현). StreamingAssets JSON은 커밋 대상이라 함께 갱신.
- `MatchOutcome` 열 값 = enum 이름(`Win`/`Lose`/`Draw`) 그대로 → `GetMatchReward("AsyncPvP", outcome.ToString())`.
- PvPMode 상수: `MatchSettlementService.V1PvPMode = "AsyncPvP"`(v2에서 `MatchRequest`에 모드 추가 시 교체).
- `HeroExpReward` 열은 유지하되 **읽지 않음**(⏸ §18).
- design `combat.md` §10.3 개정 필요(에센스 종류 열) — §17 참조.

### 3.2 ConstantTable — 기존 키 사용(신규 없음)
| 키 | 값 | 사용처 | 누락 시 |
|---|---|---|---|
| `Match_RankPoint_Max` | 10 | base 상한 | 10 + Warn 1회 |
| `Match_RankPoint_Min` | 1 | base 하한(Draw 제외) | 1 + Warn 1회 |
| `Match_RankPoint_FullWipeBonus` | 2 | 전멸 보너스 | 2 + Warn 1회 |
| `Match_RankPoint_StartingValue` | 1000 | 시즌 시작 RP | 1000 + Warn 1회 |
| `Season_Length_Weeks` | 4 | 시즌 길이 | 4 + Warn 1회 |
- 튜닝 값 묶음 = `RewardTuning`(Meta, POCO) — 부트스트랩에서 1회 읽음(`AcquisitionTuning` 선례). `Min > Max` 데이터 → Error + Min = Max로 보정.

---

## 4. 시즌 서비스

### 4.1 `ISeason` (Data)
```csharp
public interface ISeason
{
    int SeasonId { get; }                 // v1 = 1
    int RankPoint { get; }
    DateTime SeasonStartUtc { get; }
    DateTime SeasonEndUtc { get; }        // start + weeks*7d
    TimeSpan Remaining { get; }           // max(0, end - clock.UtcNow)
    bool IsExpired { get; }               // Remaining == 0
    /// floor 0. 실제 값이 바뀔 때만 RankPointChanged 발행. 저장하지 않음(오케스트레이션이 저장).
    RankPointChange ApplyDelta(int delta);
    event Action<int> RankPointChanged;   // 새 RP
}
public readonly struct RankPointChange { public readonly int Before, After, RequestedDelta; public int AppliedDelta => After - Before; }
```

### 4.2 `SeasonService` (Meta) — 초기화 / 저장
- ctor `(IGameDataProvider data, SaveService save, IClock clock, RewardTuning tuning)`. 섹션 = `save.Data.Season ??= new SeasonSaveData()`.
- `SeasonSaveData`(Data, `[Serializable]`): `bool Initialized; int SeasonId; int RankPoint; long SeasonStartUnixSeconds;`
- 초기화 규칙(ctor 안):
  | 상황 | 동작 |
  |---|---|
  | `!Initialized`(신규·9단계 이전 세이브) | `SeasonId = 1`, `RankPoint = StartingValue`, `Start = clock.UtcNow`, `Initialized = true` |
  | `SeasonId != CurrentSeasonId(1)` | 위와 같음(리셋) + Info 로그 |
  | 정상 | 복원. `RankPoint < 0`(손상) → 0 + Warn · 시작 시각이 범위 밖(손상) → 지금 + Warn |
- **ctor는 저장하지 않음** — 섹션만 변경하고 `ModifiedOnLoad = true` 표시. **부트스트랩이 1회 저장**: `if (walletGranted || season.ModifiedOnLoad) save.Save()`(Wallet 초기 지급과 같은 방식). 이렇게 해야 정산 없이 끝나는 세션에서도 고정한 시즌 시작 시각이 유실되지 않음.
- `CurrentSeasonId` = `const int V1SeasonId = 1`(TODO v2: 서버 응답).

### 4.3 만료(v1)
- `IsExpired == true`여도 **RP는 계속 누적**, 리셋·보상 없음. 로비 표시 "시즌 종료 · 정산 대기". Info 로그는 부팅 시 1회.
- 디버그 시계 +24h 반복으로 만료 상태 확인 가능.

---

## 5. 매치 정산

### 5.1 입력 / 결과 (Data)
```csharp
public readonly struct MatchSettlementInput
{
    public readonly float Team0Hp, Team0MaxHp, Team1Hp, Team1MaxHp;  // Team0 = 플레이어
    public readonly bool Team0Wiped, Team1Wiped;                      // 해당 팀 전원 !IsAlive
}
public sealed class MatchSettlementResult
{
    public MatchOutcome Outcome;           // FantasyManager.Data (Q1 = A)
    public int BaseDelta, WipeBonus;       // RequestedDelta = Base + Wipe
    public RankPointChange Rank;
    public long Gold;                      // 실제 지급액(미지급 = 0)
    public string EssenceKey; public long Essence;
    public bool RewardMissing;             // 테이블 행 없음 → 재화 미지급
}
```
> Q1 = A(사용자 2026-10-14): `MatchOutcome` → Data, `MatchVerdict` → Meta(§2.2).

### 5.2 승점 공식 — `RankPointFormula` (Meta, 순수 static)
```
r0 = MatchVerdict.Ratio(Team0Hp, Team0MaxHp);  r1 = Ratio(Team1Hp, Team1MaxHp)   // [0,1]
outcome = MatchVerdict.Judge(...)
Base = outcome == Draw ? 0
     : sign(outcome) × (int)Math.Round(Clamp(|r0 − r1| × Max, Min, Max), AwayFromZero)
Wipe = (Team1Wiped ? +Bonus : 0) + (Team0Wiped ? −Bonus : 0)
RequestedDelta = Base + Wipe            // 최종 clamp 없음
```
| 시나리오 | r0 / r1 | Base | Wipe | 합 |
|---|---|---|---|---|
| 완승(적 전멸, 아군 100%) | 1.0 / 0 | +10 | +2 | **+12** |
| 완패(아군 전멸, 적 100%) | 0 / 1.0 | −10 | −2 | **−12** |
| 박빙승(적 생존) | 0.40 / 0.35 | +1(0.5→1, Min) | 0 | **+1** |
| 중간승 + 적 전멸 | 0.45 / 0 | +5(4.5→5) | +2 | **+7** |
| 동귀어진 | 0 / 0 (Draw) | 0 | +2−2 | **0** |
| 무승부(생존) | 0.5 / 0.5 | 0 | 0 | **0** |
- 판정·승점이 **같은 r0/r1**을 써서 "승리인데 감점" 불가능(테스트로 고정: Win ⇒ Base ≥ +Min).
- **정밀도**: 부호는 float `MatchVerdict.Judge`, 크기는 **double 비율**(`MatchVerdict.Ratio(double, double)`)로 계산 — float `0.45f`를 double로 넓히면 4.4999…가 되어 표의 5가 아닌 4로 반올림되는 문제 방지.
- **빈 팀**(전투원 0명)은 전멸로 치지 않음(보너스/페널티 없음).

### 5.3 실행 지점 / 1회 보장
- `MatchController.Begin(..., IMatchSettlement settlement = null)` — `MatchLauncher`가 **로비 경유 요청(`SceneFlow.ConsumePendingMatch()`가 non-null)일 때만** `GameServices.Settlement` 전달. Match 씬 직접 Play(요청 합성 경로) · 서비스 없음 → null = **정산 안 함**(Q4 = A, 사용자 2026-10-14 — 테스트 실행이 세이브의 재화·RP를 오염시키지 않게). `MatchController.IsTestRun`(bool)으로 화면에 사유 전달 — settlement null만으로는 "테스트 실행"과 "서비스 누락"을 구분할 수 없으므로 `Begin(..., IMatchSettlement settlement = null, bool isTestRun = false)`로 별도 전달.
- **1회 보장은 컨트롤러 안에서 완결**: `Begin`은 `Booting`/`Formation`에서만 허용(그 외 Warn + `false` 반환, `Begin`은 `bool` 반환), `_settled`는 한 번 true가 되면 다시 false로 돌아가지 않음.
- `Settle`이 예외를 던지면 Error 로그 후 `Settlement = null`로 **MatchEnd는 정상 진입**(매치가 멈추지 않음).
- `OnRoundEndSettled`에서 **MatchEnd로 전이하는 바로 그 분기**에서: wipe 플래그 계산 → `Settle(input)` 1회 → `public MatchSettlementResult Settlement { get; private set; }`에 보관. `_settled` 가드(재진입 방지). settlement null → `Settlement = null` + Info 로그("정산 없음").
- 정산은 **State를 MatchEnd로 바꾸기 전**에 완료 → UI가 MatchEnd를 보는 시점엔 결과가 항상 준비됨.
- **중도 이탈**(앱 종료 · Play 중지)= MatchEnd 미도달 → 정산 없음(v1 패널티 없음 ⏸).

### 5.4 `MatchSettlementService.Settle` 순서 (Meta)
1. `outcome`, `Base`, `Wipe` 계산(§5.2).
2. `row = data.GetMatchReward(V1PvPMode, outcome.ToString())`.
   - null → `RewardMissing = true`, Error 로그, 재화 단계 건너뜀.
   - `GoldReward > 0` → `wallet.Add(CurrencyId.Gold, GoldReward)`.
   - `EssenceReward > 0`: `EssenceKey` 비어 있음 → Error + 에센스 건너뜀 / 지갑 `EssenceKeys`에 없음 → Error + 건너뜀(지갑 `Add`도 Error를 내므로 **사전 검사로 중복 로그 방지**) / 정상 → `wallet.Add(CurrencyId.Essence(key), amount)`.
3. `Rank = season.ApplyDelta(Base + Wipe)`(RP는 테이블 실패와 무관하게 반영 — 대조표 #14).
4. `save.Save()` **1회**.
5. Log.Match 한 줄: outcome · r0/r1 · Base/Wipe · RP before→after · Gold · Essence.
- 예외 안전: 2~3 단계는 메모리 변경만, 저장은 4에서 1회(9단계 "커밋 예외 안전" 패턴). `Save()` 예외는 SaveService 기존 처리에 맡김.

### 5.5 데이터 검증기 — 기존 패턴 확장 여부
- `RewardDataValidator`(Data, 순수): `AsyncPvP` × {Win, Lose, Draw} 3행 존재 · 금액 ≥ 0 · `EssenceKey`가 `EssenceTypeTable`에 존재 · `Min ≤ Max`. 임포트·부팅·배포 게이트 테스트에 연결(9단계 `GachaDataValidator` 선례).
  - R1 구현 세부: **Error** = 필수 행 누락 · 음수 Gold/Essence · 미지 EssenceKey(보상 > 0) · `Season_Length_Weeks ≤ 0` · Min > Max. **Warn** = 미지 outcome 이름 · mode×outcome 중복 · 보상 0 행의 미지 키 · 음수 Min/Bonus/Start. `SyncPvP` 행은 금액·키만 검사(필수 아님).
  - 부팅 검증 = `MatchSettlementService` public ctor에서 1회. 테스트는 `validateData:false` internal ctor(`BreedingSlotService` 선례).
  - `RewardTuning` 보정: `Season_Length_Weeks ≤ 0` → Error + 4, 음수 시작값 → 0, `Max < 1` → Error + 10, `Min < 1` → Warn + 1(그 뒤 Min > Max 보정) — 잘못된 데이터에서도 "Win ⇒ Base ≥ +1" 유지. 검증기도 `Max < 1` Error / `Min < 1` Warn.
  - 알려진 한계: `wallet.Add`와 `Save` 사이에서 예외가 나면 메모리 변경만 남고 저장은 안 됨(`SaveService.Save`가 내부에서 예외를 잡으므로 현실적 경로 없음 — 수용).

---

## 6. 매치 통계 — `MatchStatsCollector` (Match)

### 6.1 수집
- `ISimObserver` 구현. `MatchLauncher`가 매치당 1개 생성 → `CompositeSimObserver(viewObserver, stats)`로 묶어 `Begin`에 전달(observer는 매 라운드 sim에 그대로 전달되므로 **라운드를 넘어 누적**).
- `OnAttackResolved(attacker, target, result)`: `!result.Evaded`일 때 `dealt[attacker] += result.Damage`, `taken[target] += result.Damage`. **원시 피해**(오버킬 포함 — 사용자 결정 2026-10-14: 오버킬 구분 불필요 ✅).
- `OnHeroDied`: 사용 안 함(v1).
- 규약 준수: 읽기만, 시뮬 상태 변경 없음(§6.1 sim-core). 서버 재시뮬은 observer null → 통계 없음(표시 전용).
- 할당: 팀 합계는 스칼라 2개 + **Team0 영웅별 가한 피해** 사전 1개(생성자에서 미리 채움, MVP용) — 받은 피해는 팀 합만 표시하므로 영웅별 사전 없음. 공격마다 할당 없음.

### 6.2 라운드 기록 — `MatchController`
- **라운드별 승패 없음**(사용자 결정 2026-10-14 Q2): 승패는 매치 단위 하나뿐 — 최종 라운드 종료 또는 한쪽 전멸 시점의 **남은 전체 HP 비율**이 높은 쪽이 승리(= 기존 `MatchVerdict` 규칙 그대로).
- 기록하는 것: 라운드별 `Elapsed`(시뮬 초) 누적과 **진행 라운드 수**(전멸로 일찍 끝나면 `2 / 3`).
- 전투 시간 = Σ `Elapsed`(시뮬 초 — 배속 무관).

### 6.3 공개 스냅샷 — `MatchStatsSnapshot` (Match, POCO)
`float BattleSeconds; int RoundsPlayed, MaxRounds; float Team0DamageDealt, Team0DamageTaken; string MvpHeroId; float MvpDamage;`
- **MVP** = Team0 중 `dealt` 최대 영웅. 동률 → Team0 조립 순서상 앞. 전원 0 → `MvpHeroId = null`("—").
- `MatchController.Stats`(MatchEnd 시 1회 `collector.Snapshot(battleSeconds, roundsPlayed, maxRounds)`로 생성·캐시 — 순서: 정산 → Stats → `SetState(MatchEnd)`). 수집기는 `Begin(..., MatchStatsCollector statsCollector = null)`로 전달. 수집기 없음 → null(화면은 "—").

---

## 7. 결과 화면 — `MatchResultScreen` (UITK)

### 7.1 레이아웃 (목업 09 — 단일 세로 열, 화면 중앙)
```
┌──────────────────────────────────────────────────────────────┐
│ (전체 화면 반투명 배경 — 3D 전장이 비쳐 보임, 판정색 상단 은은한 틴트)│
│                                                              │
│                         승 리                                │ ← 판정 텍스트(대형, 판정색)
│              아군 HP 1,234 (62%) · 적 HP 567 (28%)           │ ← 점수 줄(★ 자리, muted)
│                                                              │
│   ┌──── 전투 통계 ───────────┐  ┌──── 획득 보상 ────────────┐  │ ← 2패널 가로, 각 flex 1,
│   │ 전투 시간          01:45 │  │ ● 골드            +100    │  │    합계 폭 min(620px, 94%)
│   │ 진행 라운드        3 / 3 │  │ ● 혈통 에센스      +10    │  │
│   │ 총 피해량        12,568  │  │ ★ 랭크 포인트      +7     │  │
│   │ 받은 피해         3,425  │  │        1,000 → 1,007      │  │ ← RP 이전→이후(작게)
│   │ MVP              그라르  │  │   전멸 보너스 +2 포함     │  │ ← Wipe ≠ 0일 때만
│   └──────────────────────────┘  └───────────────────────────┘  │
│                                                              │
│                  [ 로비로 ]   [ ⚔ 한번 더 ]                   │ ← 보조 / 주 버튼
└──────────────────────────────────────────────────────────────┘
```
- **값 형식**: 정수 천 단위 구분(`N0`, InvariantCulture) · 시간 `mm:ss` · 진행 라운드 "N / M".
- **색**: 판정 = `--color-win`/`--color-lose`/Draw 앰버(기존 HUD와 동일 근거) · 보상 + 값 = win 색 · RP 음수 = lose 색("−5") · 0 = 기본 ink.
- **보상 줄 아이콘 점**: 골드·에센스 = 기존 `.currency-dot--gold`/`--essence`(`--color-currency-*` 토큰) · RP = `--color-gold`.
- **RP 값** = `Rank.AppliedDelta`(하한 0에 막혀도 "이전 → 이후" 줄과 항상 일치). 전멸 줄은 Wipe > 0 "전멸 보너스 +2 포함" / < 0 "전멸 페널티 −2 포함".
- 금액 0인 골드/에센스 줄은 숨김. 전투 시간은 초 단위 내림.
- 에센스 이름 = `EssenceTypeTable.DisplayName`(키 조회 실패 → 키 그대로).
- **예외 표시**: `Settlement == null` → 보상 패널 본문 "정산 없음 (테스트 실행)"(Match 씬 직접 Play) / 서비스 누락이면 "정산 없음" / `RewardMissing` → 재화 줄 대신 "보상 데이터 없음", RP 줄은 표시.
- MVP 이름 = `HeroId → IHeroCollection → CharacterTable` 표시 이름(실패 → "—").
- 파일: `UI/Screens/MatchResult.uxml` + **전용 `UI/Screens/MatchResult.uss`**(UXML의 `<ui:Style src>`로 연결, `.mr-*` 클래스). 다른 화면은 규칙을 `Components.uss`에 두지만 이 화면은 자기 시트를 가짐 — 테마 변수는 루트 시트에서 상속되고 공용 클래스(`.panel`/`.btn`/`.chip`/`.currency-dot*`)도 그대로 해석됨. 화면 전용 규칙이 많아 분리 유지(R2 리뷰 수용). **UXML 주석에 `--` 금지**(CLAUDE.md).
- "⚔" 글리프(U+2694)는 폰트에 없으면 빈 칸으로 보일 수 있음 → Play Mode에서 확인, 없으면 텍스트에서 제거.

### 7.2 수명
- `MatchEntry`가 `State`를 폴링 → **MatchEnd 진입 1회** `MatchResultScreen` push(입력: `Outcome`, HP 4값, `Settlement`, `Stats`, `IsTestRun`). 이미 push됐으면 무시.
- 카탈로그에 `MatchResult` UXML이 없으면 Error 로그 후 **로비로 자동 복귀**(결과 화면 없이 MatchEnd에 갇히지 않게 — 정산은 이미 저장됨).
- 뒤로/ESC 없음(버튼으로만 이탈). 화면 Dispose = Scene 언로드 시 `UiRoot.OnDestroy`(기존 경로).
- 버튼 이벤트 = 화면 bind/unbind 쌍(기존 `ScreenController` 패턴, `-=` 후 `+=`).

### 7.3 버튼
- **[로비로]** → 두 버튼 즉시 비활성 → `GameServices.SceneFlow.LoadLobby()`. SceneFlow null → Error + 다시 활성(기존 `MatchHud.ReturnToLobby` 로직 이관).
- **[⚔ 한번 더]** → 두 버튼 비활성 → `SceneFlow.LoadMatch(new MatchRequest { PresetIndex = DeckPresets.LastUsedIndex, MatchSeed = Environment.TickCount })`(로비 `OnMatchClicked`와 같은 규칙). 프리셋은 매치 중 변경 불가라 시작 시점 유효성 그대로. 서비스 null → Error + 다시 활성.
  - Match → Match 재로드: `SceneFlow.LoadMatch`가 현재 Scene과 무관하게 동작하는지 구현 단계에서 확인(동작 안 하면 ❗ 보고).  ✅ **확인(2026-10-16, first-playable S3)** — 동작함.

### 7.4 uGUI MatchEnd 패널 제거
- `MatchHud`에서 MatchEnd 관련 필드·코드 삭제: `_matchEndPanel`, `_matchEndText`, `_verdictText`, `_lobbyButton`, 색 3개, `ShowMatchEnd`, `ReturnToLobby`, `_matchEndShown`. HUD는 라운드/시간/상태/배속만.
- MatchEnd 상태에서 HUD 라운드·시간·상태·배속 위젯은 **숨김**(결과 화면과 겹침 방지 — Formation 숨김과 같은 경로).
- **Editor 수동 작업(사용자)**: Match 씬의 MatchEnd 패널 GameObject 삭제(직렬화 필드가 사라져 참조가 끊길 뿐 에러는 없음 — 남겨두면 기본 활성 상태에 따라 화면에 보일 수 있음). + `UiScreenCatalog`에 `MatchResult.uxml` 연결.

---

## 8. 로비 표시
- `Lobby.uxml` 상단 `lobby-top`에 `rank-label`(chip) 추가: **"RP 1,007 · 시즌 1 · 27일 남음"** / 만료 시 "RP 1,007 · 시즌 1 종료 · 정산 대기".
  - 남은 일수 = `ceil(Remaining.TotalDays)`(1일 미만 → 시:분:초 카운트다운, 아래). 순수 포맷터 `RankLabelText`(테스트 대상). 칩은 `lobby-top-left` 묶음(플레이어 칩 옆, 스타일 = `Components.uss` `.lobby-top-left`).
- **1일 미만은 카운트다운** "RP 1,007 · 시즌 1 · 05:12:09 남음"(초 올림 — 남은 시간이 있으면 00:00:00 표시 안 함, 사용자 2026-10-15).
- 갱신 시점(사용자 2026-10-15 — 매초 계산은 불필요): bind·`OnShow` 시 1회 + **텍스트가 다음에 바뀌는 순간에만** 깨어나는 1회성 예약(`RankLabelText.NextChangeIn`, 두 모드 — **1일 이상**: 1회성 항목 `schedule.Execute(...).StartingIn(ms)`(하루 1회 새로 만들고 이전 것은 Pause) / **1일 미만**: `Every(1000)` 반복 항목 **1개**를 한 번 만들어 재사용(초당 할당 없음, 사용자 2026-10-15), 종료 시 Pause. Dispose에서 둘 다 Pause. 1회성 항목을 자기 콜백 안에서 `ExecuteLater`로 재예약하면 UITK가 콜백 직후 그 항목을 해제해 재예약이 취소됨(스모크 버그 2026-10-15: 카운트다운이 1초 후 멈춤) → 1회성은 항상 교체). 1일 이상 = 하루 1회(남은 일수 ceil이 내려가는 시각 — 시즌 시작 시각 기준이라 0시가 아니어도 정확), 1일 미만 = 매초, 종료 = 예약 없음. 디버그 시계 점프는 `OffsetClock.OffsetChanged` 구독으로 즉시 재계산(`LobbyScreen`에 `IClock` 전달, `OffsetClock`일 때만). + `ISeason.RankPointChanged` 구독(bind/unbind 쌍) — 로비에서 RP가 바뀌는 경로는 v1엔 디버그뿐이지만 일관성 유지.

---

## 9. 세이브
- `SaveData.Season = new SeasonSaveData()` 섹션 추가. `SchemaVersion` 1 유지(JsonUtility 기본값 → `Initialized=false` → §4.2 초기화).
- 정산 저장 = §5.4 4단계 1회. 시즌 ctor 초기화 = ctor는 저장 안 함, 부트스트랩이 지갑 초기 지급과 묶어 1회 저장(§4.2).

---

## 10. 디버그 — `DebugAcquisition` 확장 (Editor 전용 ContextMenu)
- "RP +10" / "RP −10" / "RP Zero"(하한 확인용) / "RP 리셋(시작값)" → `ISeason.ApplyDelta` 또는 디버그 전용 리셋(`internal`, App `InternalsVisibleTo` 범위) + 저장.
- 시즌 만료 확인 = 기존 시계 +24h 반복.

---

## 11. 라이프사이클 (Checklist §1)
```
[앱 부팅] GameBootstrap
   data → save.Load → heroes → deckPresets → wallet → RewardTuning → season(초기화) → settlement(데이터 검증) → (지갑 지급 또는 시즌 초기화 시 Save 1회) → … → GameServices.Register

[Lobby] LobbyScreen bind → rank-label 갱신 + RankPointChanged 구독 ── unbind 시 해제
   매치 시작 → SceneFlow.LoadMatch({preset, seed})

[Match Scene]
   MatchLauncher.Start → stats = new MatchStatsCollector() → observer = Composite(view, stats)
   … StartBattle → controller.Begin(setup, observer, data, draft, GameServices.Settlement)
   라운드 N: StartRound → RoundEnd(Elapsed 누적, 진행 라운드 +1) → TacticEdit …
   마지막 라운드/전멸 → OnRoundEndSettled
        → wipe 계산 → Settlement = settlement.Settle(input)   // 지갑·RP 변경 + Save 1회
        → Stats = stats.Snapshot(rounds)
        → State = MatchEnd
   MatchEntry(폴링) MatchEnd 감지 → MatchResultScreen push (HUD 전투 위젯 숨김)
        ├─ [로비로]  → SceneFlow.LoadLobby
        └─ [한번 더] → SceneFlow.LoadMatch(같은 프리셋, 새 시드) → Match 재로드
[Match 언로드] 수집기·컨트롤러·화면 파괴. 정산 결과는 이미 세이브/서비스에 반영됨.
```
- Scene을 넘는 것: `GameServices`(Wallet·Season 상태 포함)와 `PendingMatch`뿐. 정산 결과 객체 자체는 Match 씬 수명(로비로 가져가지 않음).

## 12. 이벤트 인벤토리 (Checklist §2)
| 이벤트 | 발행 지점 | 모든 경로 일관? | 구독자 (쌍) |
|---|---|---|---|
| `IPlayerWallet.Changed` | 정산 `wallet.Add`(Gold/Essence) | 정산 경로 1개. 0 이하·행 없음 → 발행 없음(값 불변) | 로비 `CurrencyBar`(bind/unbind) — 매치 씬엔 구독자 없음, 로비 재진입 시 bind에서 최신값 읽음 |
| `ISeason.RankPointChanged` | `ApplyDelta`(정산·디버그) | 값이 실제로 바뀔 때만(하한 0에 막히면 미발행) — 두 경로 동일 | `LobbyScreen`(bind/unbind) |
| (없음) 정산 완료 | — | C# 이벤트 아님: `MatchController.Settlement` 속성 + MatchEnd 상태 폴링 | `MatchEntry` 폴링 |
| `ISimObserver` 호출 | `CombatSimulation`(공격·사망) | ctor 주입(구독 수명 없음) | `CompositeSimObserver` → view + stats |

## 13. 시스템 간 통신 (Checklist §3)
| 보내는 쪽 → 받는 쪽 | 데이터 | 수단 |
|---|---|---|
| `MatchLauncher` → `MatchController` | settlement 서비스, 합성 observer | `Begin` 인자 |
| `MatchController` → `MatchSettlementService` | `MatchSettlementInput` | 직접 호출(주입된 인터페이스) |
| `MatchSettlementService` → Wallet / Season / Save | 재화·RP·저장 | ctor 주입 인터페이스 |
| `MatchController` → `MatchEntry` → `MatchResultScreen` | Outcome·HP·Settlement·Stats | 폴링 + 화면 생성자 인자 |
| Match 씬 → Lobby 씬 | 갱신된 지갑·RP | 영속 서비스(`GameServices`) |

## 14. 머릿속 시뮬레이션 (Checklist §4)
1. 신규 유저 부팅 → 시즌 섹션 없음 → RP 1000, 시작 = 지금. 로비 "RP 1,000 · 시즌 1 · 28일 남음".
2. 매치 시작 → 3라운드 진행, 라운드3 도중 적 전멸.
3. 마지막 라운드 끝 → `OnRoundEndSettled` → r0 = 0.45, r1 = 0 → Win, Base = round(4.5) = 5, Wipe +2 → +7.
4. `GetMatchReward("AsyncPvP","Win")` → Gold +100, General +10 → `ApplyDelta(7)` → 1000→1007 → Save 1회.
5. State = MatchEnd → MatchEntry가 결과 화면 push: "승리 / 아군 HP … (45%) · 적 HP 0 (0%) / 전투 시간 02:47 · 진행 라운드 3 / 3 · … · MVP 그라르 / 골드 +100 · 혈통 에센스 +10 · 랭크 포인트 +7 (1,000 → 1,007) 전멸 보너스 +2 포함".
6. [한번 더] → 새 시드로 Match 재로드 → 다시 Formation. (Play 중지로 이탈 → 그 매치는 정산 없음.)
7. [로비로] → 로비 bind에서 `CurrencyBar`가 지갑 최신값, rank-label이 1,007 표시.
- **빈칸 점검**: (a) 정산이 UI보다 먼저 끝나는가 → §5.3 State 전이 전 정산 ✅. (b) 한번 더 재로드 시 이전 결과 화면 잔존? → Scene 언로드로 파괴 ✅. (c) MatchHud가 MatchEnd에 위젯을 계속 그리나 → §7.4 숨김 ✅. (d) Match 씬 직접 Play(`PendingMatch` 없음) → settlement null 전달 → 정산·저장 없음, 결과 화면 "정산 없음 (테스트 실행)" ✅(Q4 = A). (e) [한번 더]는 `LoadMatch`로 `PendingMatch`를 다시 세우므로 정산 대상 ✅.

## 15. 테스트 (EditMode)
- **`RankPointFormulaTests`**: §5.2 표 6행 · Win ⇒ Base ≥ Min · Lose ⇒ Base ≤ −Min · Draw ⇒ Base 0 · 반올림 0.5 → 1 · `Min > Max` 보정 · max ≤ 0 팀.
- **`SeasonServiceTests`**(가짜 시계·임시 세이브 경로): 신규 초기화 · SeasonId 불일치 리셋 · 손상 음수 → 0 · 하한 0(1000 → −2000 → 0, 0에서 −5 → 미발행) · 이벤트 1회 · `Remaining`/`IsExpired`(시계 +29일) · ctor 저장 안 함.
- **`MatchSettlementServiceTests`**: Win/Lose/Draw 지급액 · 행 없음 → 재화 0 + RP 반영 · EssenceKey 빈 값/미지 키 → 에센스만 생략 · Save 정확히 1회(카운팅 SaveService 서브클래스 — `Save()` virtual) · 세이브 왕복.
- **`MatchStatsCollectorTests`**: 회피 미집계 · 팀별 합 · MVP 동률 순서 · 전원 0 → null · 진행 라운드 수(전멸 조기 종료 포함).
- **`RewardDataValidatorTests`** + 배포 게이트(실데이터 통과).
- **결정성 회귀**: observer(Composite+stats) 있을 때와 null일 때 같은 seed → 같은 RoundResult(관찰자 무영향 증명).
- 기존 `MatchVerdict` 테스트는 네임스페이스만 변경 후 그대로 통과.
- UXML 파싱 가드: `UxmlTemplateTests`가 UI 폴더 전체를 스캔하므로 `MatchResult.uxml` 자동 포함 + `MatchResultTests`에 요소 이름 가드.

## 16. 슬라이스
| 슬라이스 | 내용 | 완료 기준 | 모델 제안 |
|---|---|---|---|
| **R1 정산 코어** | §2(이동 포함)·§3·§4·§5·§9·§10 + 테스트. 화면 없음 — 기존 uGUI 패널 유지, 정산 결과는 로그로 확인 | CLI EditMode 전건 통과 · Play Mode: 매치 1회 후 로그의 RP/재화 변화 + 로비 재화 바 반영 | **Opus** — 정산 1회 보장·세이브 정합(save/정산 정확성 계열) |
| **R2 결과 화면 + 통계 + 로비** | §6·§7·§8 + uGUI 패널 제거 + 테스트 | CLI 통과 · Play Mode: 결과 화면 전 항목 · 로비로/한번 더 · 로비 RP 표시 | **Sonnet** — 기존 화면 패턴 복사, 명세 촘촘 |

## 17. Open Questions (Checklist §5)
> **이번 단계 차단: 없음**(2026-10-14 검토 완료). 나머지는 확정 또는 보류.

- ✅ **Q1 `MatchOutcome` 위치** — A(사용자 2026-10-14): `MatchOutcome` → **Data**(`Data/MatchEnums.cs`), `MatchVerdict` → **Meta**.
- ✅ **Q2 라운드 승패** — 없음(사용자 2026-10-14). 승패 = 최종 라운드 종료/한쪽 전멸 시점 남은 전체 HP 비율 비교(기존 판정). 통계 패널은 "진행 라운드 N / M".
- ✅ **Q3 오버킬** — 구분 불필요, 원시 피해 합(사용자 2026-10-14).
- ✅ **Q4 Match 씬 직접 Play** — A(사용자 2026-10-14): 로비 경유(`PendingMatch` 있음)만 정산. 직접 Play는 정산 없음 + 결과 화면 "정산 없음 (테스트 실행)"(§5.3).
- ⏸ **Q5 `DebugStarterTeam`(빈 세이브에 *내 팀* 지급)** — 유지(사용자 2026-10-14). 적 팀(`EnemyPresetTable`)과는 별개 — 적 프리셋은 로컬 테스트용으로 계속 유지. **decide-by**: 튜토리얼에서 시작 영웅 5명을 지급하게 되면 그때 대체·제거. **2026-10-16**: 지급 수 3 → 5(`CharacterTable` 전부, first-playable Q1) — 대체·제거 decide-by는 그대로.
- ⏸ **Q6 별점 ★** — 스테이지(PvE) 클리어 평가 개념이라 PvP 결과엔 불필요(사용자 2026-10-14). **decide-by**: 스테이지 콘텐츠 도입 시.
- ✅ **Q7 시즌 만료 동작** — v1 표시만(사용자 2026-10-14). 롤오버·종료 보상은 v2 백엔드(§18).
- ✅ HeroExp 보류 · 티어 보류 · UITK 결과 화면 · 통계 패널 포함 · 한번 더 포함(사용자 2026-10-13).

**design 개정 필요(spec 승인 후, 구현 전)**: `combat.md` §10.2 공식을 정규화 비율로 · §10.3에 에센스 종류 열 · `match-ui.md` §5.2 와이어프레임을 목업 09 + 통계 패널로.
**ADR 후보**: (1) 승점 base = 정규화 비율 차(UE 절대 HP 공식 폐기) · (2) 결과 화면 uGUI → UITK 이관 · (3) `MatchOutcome`/`MatchVerdict` 계층 이동(Q1 결과).

## 18. v2 백로그
| 항목 | 단계 | 메모 |
|---|---|---|
| HeroExp 지급 + 레벨업 곡선 | v1 후반/v2 | `HeroExpReward` 열 이미 있음. 출전 영웅 대상 vs 전원 결정 |
| 시즌 티어(RP 구간 → 이름) | v1 후반/v2 | design 정의 먼저. 로비 "가문 랭크"(목업 01) 자리 |
| 시즌 롤오버 + 종료 보상(`SeasonRewardTable`) | v2 | 서버 권한. 순위 계산 필요(백엔드) |
| 서버 RP 검증(재시뮬 후 정산) | v2 | 정산 입력 = 재시뮬 결과. `MatchSettlementService`는 서버로 이전 가능한 형태 유지 |
| 동기 PvP 보상(`SyncPvP`) | v2 | `MatchRequest`에 모드 추가 |
| 중도 이탈 패널티 | v2 | 매치 시작 시 "패배 선기록" 후 완료 시 정정 방식 검토 |
| 영웅별 통계 표 | v2 | 영웅별 피해·받은 피해·사망 |
| 결과 연출(카운트업) | v2 | — |
| 별점 ★ | 스테이지 도입 시 | Q6 — 스테이지(PvE) 클리어 평가. PvP 결과엔 없음 |
| 승점 곡선 sigmoid / 보너스·페널티 비대칭 | v2 | UE §8.14 이관 |
