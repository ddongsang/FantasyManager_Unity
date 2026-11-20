# 3계층 전투 AI (Combat AI) — 구현 명세 [Unity]

> 작성: 2026-09-18. **migration §7 6단계** ("3계층 AI").
> 재활용: `docs/design/02-systems/combat.md` §6(영웅 작전)·§7(팀 전술)·§8.1(v1 AI 패러다임). 알고리즘 이식 원천: `docs/specs/_archive/combat-§1-§9-implemented.md` §4(BehaviorEvaluator)·§5(Condition/Action)·§6(HeroRole 3축).
> 기반 결정: 순수 C# 결정성 전투 모델(ADR 2026-09-08) / `CombatRng`(ADR 2026-09-11) / 클라·서버 공유 sim 계약(ADR 2026-09-11) / combat-sim-core.md §6.3(교체 훅 `SelectTarget`) / match-flow.md(sim↔View `ISimObserver`).
> Release Stage: **MVP (v1)**.
> 진행 방식: **한 번에 전체 포팅**(사용자 결정 2026-09-18) — 이 spec 하나로 3계층 전체를 명세하고, 구현·리뷰·Play Mode 스모크를 각 1회. 팀 지침은 **전투 자세(Combat Stance)만** 구현하되 **정식 `TeamInstructionTable`로**(사용자 결정 A2, 2026-09-18). **→ 2026-11-13 팀 전술 2칸(기동·운영)으로 대체 — `docs/specs/team-tactics.md`. 이 문서의 자세 관련 내용은 이력.**
> **원칙: 단순 포팅 아님.** 아카이브를 기계적으로 옮기지 않고, Unity/POCO/결정성 맥락에서 더 나은 방식이 있으면 개선한다(사용자 지시 2026-09-18). 개선분은 §0.1에 모아둠.

---

## 0. 범위 (Scope)

4단계(전투 시뮬 코어)가 남긴 `CombatSimulation.SelectTarget`(임시 최근접) + 직선 이동을, 아카이브의 **3계층 utility 합산 + 가중 추첨** AI로 교체한다. sim은 여전히 순수 C#·헤드리스·결정성.

### ✅ 포함
- **AI enum**(Combat 도메인, string DTO에서 파싱): Condition/Action/역할 3축/전투 자세 (§2)
- **`HeroCombatant` 확장**: 작전 슬롯·역할·피격/사망 추적·현재 타겟·Reaction lock·행동 커밋 플래그 (§3)
- **조립 시 로드**: `CombatantFactory`가 `DefaultTacticTable`·`DefaultHeroRoleTable`를 클래스 기반으로 로드(+조건/행동 enum까지 캐시). 적은 `EnemyPreset` 슬롯별 역할 override (§4)
- **3계층 평가기**(전부 순수 C#): `ConditionEvaluator`·`ActionExecutor`·`HeroRoleEvaluator`·`TeamStanceEvaluator`·`BehaviorEvaluator`·`HeroAi`(파사드) (§5~§10)
- **가중 추첨** — 작전 슬롯(조건→행동) + 역할 기본행동 + 전투 자세 multiplier → `WeightedPick`(이미 존재) (§6)
- **전투 자세(팀 지침 v1)** — 정식 `TeamInstructionTable`(신규 CSV/DTO/게터). 플레이어=디버그 세팅, 적=프리셋 컬럼 (§6.3)
- **Reaction 우선 override** + Reaction target lock(진동 방지) (§8)
- **Position 5종 이동 패턴**: HoldLine / Advance / Flank / Retreat / Roam (§10)
- **결정성**: Reaction 최근성·이동 잠금 = 카운트다운 타이머, Reaction lock = 표적 사망까지(시간 없음, 2026-11-09 combat-baseline §5)(절대시각/월드시계 미참조), RNG는 `CombatRng`만, 분기 비교 sqrt 제거 (§11)
- 결정성 재현 + 각 계층 단위 테스트 (§14)

### ❌ 범위 밖 (v2+)
- **스킬/명시적 후퇴 액션** — 스킬 소스(유전 발현)·`Retreat` 액션 = v2. v1 액션 = **Attack 1종 + 타겟셀렉터 3종**(Nearest/LowestHP/HighestHP).
- **조건 `EnemyCount`/`EnemyClass`** — v1 조건 = **HP + Distance 2종**.
- **팀 지침 나머지 3축**(진형 밀도/교전 거리/타겟 집중) — v1은 **전투 자세만**. 테이블 스키마는 확장 가능하게 설계(§6.3).
- **작전 편집 UI / 매니저 역할 변경** — v1은 CSV + 적 프리셋 자동 매핑. 30초 전술편집 UI는 8단계 이후.
- **NavMesh 경로탐색** — v1 직선 이동(design §5.3). v2.
- **인자 강도 반영 UtilityScore** — v1은 CSV `UtilityScore` 값 그대로. 발현 인자 가중은 v2(design §8.2).
- **HighestThreat 위협도 점수화** — v1은 `Healer > Mage > 최근접` 하드코딩. 위협도 공식은 v2.

### 0.1 아카이브 대비 개선 (단순 포팅 아님)
| # | 개선 | 아카이브(UE) | 이 spec(Unity) | 이득 |
|---|---|---|---|---|
| I1 | **행동 타겟 커밋** | 추격 중 매 sim 틱 WeightedPick 재추첨 → 타겟 33ms 진동 | 행동 타겟을 **커밋**(대상 사망/공격 완료 전까지 유지), 공격 주기(~1s)마다만 재추첨. Reaction은 매 틱 체크(자체 lock — 2026-11-09부터 대상 사망까지, §8.3) | 이동 지터 제거, RNG draw 급감, design §7.3 "다양성"은 공격 주기로 보장 |
| I2 | **분기 sqrt 제거** | `FVector::Dist`(sqrt)로 사거리·거리조건·Retreat zone 비교 | 분기 비교는 **제곱거리**(`SqrDistance`, 경계값 제곱). sqrt는 이동 벡터 마무리에만 | 크로스플랫폼 결정성↑(v2 서버 재시뮬), 성능↑ |
| I3 | **파싱 조립 시 캐시** | 틱마다 `UGameDataSubsystem` 조회 + enum 변환 | 조립 시 슬롯/역할 enum까지 구움 → 틱 평가기는 리플렉션·데이터 조회 0 | hot path 할당/조회 제거 |
| I4 | **Reaction 최근성 = 카운트다운 타이머(절대시각 제거)** | `World->GetTimeSeconds()` 절대시각 저장 후 `now - stored` 뺄셈 | **남은 최근성**을 카운트다운(피격 시 =timeout, 매 틱 −dt, `>0`이면 최근). 절대 시각 저장·뺄셈 없음 | 라운드 경계 음수 델타 버그 **구조적 불가**, AI가 `Elapsed`에서 분리, 기존 `AttackCooldownRemaining`과 일관 |
| I5 | **자세 교전거리 조립 시 해석** | (해당 없음, 신규) | `CombatStance`→HoldMul을 조립 시 1회 테이블 조회 후 float 보관 | 틱마다 테이블 조회 0 |
| I6 | **타이머 감소 = 사망 개체 포함** | 산 개체만 tick(죽은 개체 skip) | `TickTimers`를 `IsAlive` 체크 **앞**에 → 죽은 동료의 `KilledRecency`도 감소 | Avenger가 죽은 동료 참조해도 timeout 후 자연 만료(영구 발동 버그 방지) |

> I2·I3·I4·I5·I6은 **동작 불변/순개선**(결과 동일, 방식만 개선) → 바로 적용. I1은 **의도된 동작 개선**(타겟 진동↓, 다양성 유지) → §11.2에 명시, 리뷰/Play Mode에서 확인.
> **I4 배경(사용자 지적 2026-09-18)**: 절대시각 저장은 라운드 경계에서 `Elapsed(0) − 44 = −44 ≤ timeout`이 되어 지난 라운드 피격이 "방금"으로 오판. 카운트다운으로 뒤집으면 뺄셈이 사라져 리셋 의존 없이 견고(라운드 리셋은 §11.4 '깔끔한 시작'용으로 강등).

---

## 1. 아키텍처 & 어셈블리

- 위치: **`Assets/_Project/Scripts/Combat/AI/`** (신규 하위 폴더). 기존 flat `Combat/` 옆.
- 어셈블리: **`FantasyManager.Combat`**(기존, 변경 없음). 이미 `Data`+`Core` 참조 → asmdef 수정 불필요.
- **UnityEngine-free 제약(핵심, 4단계와 동일)**: 이 단계 신규 코드는 `using UnityEngine;`를 넣지 않는다. sim은 클라/서버 공유 계약(ADR 2026-09-11)이라 v2 헤드리스 .NET 서버가 같은 코드로 재시뮬 검증. `System.Math`만, 벡터는 `SimVec2`, 난수는 `CombatRng`.
- 타입 선택: 전부 **plain C#**(static 평가기 + POCO 확장).
- **로깅**: `Log.Combat`(verbose, 조건부 컴파일)만. 매 틱 로그 금지 — 이벤트 기반(상태 전환 1회)만. 데이터 오류(csv miss)는 `Log.Warn`(항상 켜짐).

### 1.1 신규 파일
```
Combat/AI/
  AiEnums.cs            — enum + string→enum 파서 (§2)
  TacticSlot.cs         — 작전 슬롯(enum 캐시 포함) + HeroRoleAssignment (§3.2)
  ICombatContext.cs     — 평가기가 보는 sim 읽기 뷰 (§5.1)
  ConditionEvaluator.cs — 작전 슬롯 조건 평가 (§7)
  ActionExecutor.cs     — 작전 슬롯 행동 → 타겟 (§7.4)
  HeroRoleEvaluator.cs  — 역할 기본행동 + Reaction (§8·§9)
  TeamStanceEvaluator.cs— 전투 자세 배율 (§6.3)
  BehaviorEvaluator.cs  — 3계층 합산 + WeightedPick (§6)
  HeroAi.cs             — 파사드: DecideTarget + ApplyMovement (§5.2·§10)
```

### 1.2 수정 파일
- `Combat/HeroCombatant.cs` — 필드 확장 (§3.1)
- `Combat/CombatSimulation.cs` — `SelectTarget` 제거, 틱 결정/이동/추적 교체, `ICombatContext` 구현, 라운드 시작 AI 리셋 (§11.2)
- `Combat/CombatantFactory.cs` — 작전(enum 캐시)/역할 로드 (§4.1)
- `Combat/SimVec2.cs` — `MoveAwayFrom` + `RightPerp` 추가 (§10.1)
- `Match/MatchAssembler.cs` — 적 프리셋 역할 override (§4.2) + 팀 자세 해석 (§6.3)
- `Match/MatchSetup.cs` / `MatchConfig.cs` / `MatchController.cs` — 팀 자세 배율 필드 + 플레이어 자세 디버그 세팅 (§6.3)
- **Data 계층 변경(A2)**: `Data/CombatTableData.cs` — `TeamInstructionData` DTO 신규 + `EnemyPresetData`에 `EnemyStance` 필드 추가. `Data/IGameDataProvider.cs` + 구현(`BundledJsonProvider`/`StubGameDataProvider`) — `TeamInstructions` 게터 신규(8단계 S4-0에서 `GetRows<TeamInstructionData>()`로 대체). (§6.3·§4.2)
- `Assets/_Project/Data/` CSV — `TeamInstructionTable.csv` 신규 + `EnemyPresetTable.csv`에 `EnemyStance` 컬럼 + `ConstantTable.csv` 신규 키(§13). **CSV→JSON 재임포트(사용자 Editor)**. 미임포트 시 코드 fallback graceful.

---

## 2. AI enum + 파싱 (`AiEnums.cs`)

Data 계층 DTO는 enum 컬럼을 **string**으로 보관(계층 규칙: Data는 Combat enum 참조 불가). Combat이 파싱한다.

```
enum ConditionCategory { None, HP, Distance }                      // v2: EnemyCount, EnemyClass
enum Comparator        { None, LessThan, LessEqual, Equal, NotEqual, GreaterEqual, GreaterThan }
enum TacticTarget      { Self, Ally, Enemy, AllAlly, AllEnemy }     // v1: Self/Ally/Enemy만, All*는 false+warn
enum ActionCategory    { None, Attack }                            // v2: Skill, Retreat
enum TargetSelector    { None, Nearest, LowestHP, HighestHP }       // v2: PriorityTargetClass, InRange
enum PositionBehavior  { None, HoldLine, Advance, Flank, Retreat, Roam }
enum TargetPriority    { None, Nearest, LowestHP, HighestHP, HighestThreat }
enum ReactionPattern   { None, Independent, Protector, Assistant, Avenger, Opportunist }
enum CombatStance      { Balanced, Defensive, Aggressive }          // §6.3 팀 지침 v1
```

### 2.1 파싱 규칙
```
static T ParseEnum<T>(string s, T fallback) where T : struct, Enum:
    if string.IsNullOrEmpty(s): return fallback           // "None"/빈칸 = fallback (empty preset 슬롯)
    if Enum.TryParse<T>(s, ignoreCase:true, out var v): return v
    Log.Warn($"[Combat] unknown {typeof(T).Name} '{s}' -> {fallback}")   // csv 오타
    return fallback
```
- `Enum.TryParse`는 리플렉션이지만 **조립 시 1회**만(개선 I3) — sim 틱 안에서 파싱 금지, 조립 시 enum으로 변환해 저장(§4).

---

## 3. `HeroCombatant` 확장

### 3.1 신규 필드
```
class HeroCombatant:
    // (기존) HeroId, TeamId, ClassId, DisplayName, Stats, CurrentHp, Position, AttackCooldownRemaining, IsAlive, ApplyDamage, TickCooldown

    // AI 조립 데이터 (조립 시 세팅, 라운드 내 불변 — TacticEdit에서만 교체, §11.4)
    TacticSlot[] TacticSlots            // SlotIndex 오름차순. 빈 배열 가능
    HeroRoleAssignment Role             // 기본 HoldLine/Nearest/Independent

    // AI 런타임 상태 (sim이 틱마다 변이 — 카운트다운 타이머 방식, 개선 I4/I6)
    HeroCombatant CurrentTarget         // 마지막 결정 타겟(커밋, 쿨다운 중 이동에 재사용). 죽으면 무효
    bool RedecideBehavior               // true면 다음 canAct 틱에 행동 재추첨(개선 I1). 기본 true
    HeroCombatant ReactionLockedTarget  // Reaction lock 대상 — 죽을 때까지 유지 (§8.3, 2026-11-09: ReactionLockRemaining 삭제)
    HeroCombatant LastAttackedBy        // 마지막으로 나를 공격한 적(회피 포함, 결정 E2)
    float AttackedRecency               // 피격 후 남은 최근성(초). 피격 시 =ReactionTimeout, 매 틱 −dt. >0 = "최근 피격"
    HeroCombatant LastKilledBy          // 나를 죽인 적(사망 후에도 유지 — Avenger)
    float KilledRecency                 // 사망 후 남은 최근성(초). 사망 시 =ReactionTimeout, 매 틱 −dt(사망해도 감소, §11.2)
    int FlankSide                       // Flank 우회 방향(§10.3): 0=미결정, +1=우측(RightPerp), −1=좌측. 라운드 첫 우회 접근 때 위치로 결정·래치
    float MoveLockRemaining             // 공격·시전 후 이동 잠금(초), >0이면 이동 단계 생략 (2026-11-09, combat-baseline §2)
    bool IsBackpedaling                 // View 전용: 이번 틱 Retreat 후퇴 분기로 움직였나 (combat-baseline §3)
    float HitStunRemaining              // 피격 경직(초), >0이면 이동 단계 생략. HitStunSerial/HitStunDuration = View 전용 (2026-11-10, combat-baseline §12)

    // 기존 TickCooldown을 TickTimers로 확장 — 4개 타이머 일괄 −dt(floor 0).
    void TickTimers(float dt)           // AttackCooldownRemaining/AttackedRecency/KilledRecency/MoveLockRemaining (+스킬 쿨다운)
                                        //   ★ 살아있든 죽었든 매 틱 호출(§11.2 — Avenger 위해 사망 개체 KilledRecency도 감소, 개선 I6)
    void ResetRoundAiState()            // CurrentTarget=null, RedecideBehavior=true, 4개 타이머·lock 대상 0/null 정리, FlankSide=0(§11.4)
                                        //   ※ 카운트다운이라 리셋은 '정확성 필수' 아닌 '깔끔한 시작'용(개선 I4). HP/Position/Stats/TacticSlots/Role 불변
```
- 참조 필드 기본 `null`, 타이머 0. `LastAttackedBy`/`LastKilledBy`는 **직접 참조**(POCO). "살아있는지"는 사용처에서 `IsAlive` 확인. **AI는 `Elapsed`(절대 시각) 미참조** — 최근성/lock 전부 카운트다운(개선 I4).

### 3.2 값 타입 (`TacticSlot.cs`)
개선 I3: 조립 시 조건/행동 enum까지 해석해 슬롯에 굽는다 → 평가기는 `IGameDataProvider` 불필요.
```
struct TacticSlot:
    int SlotIndex
    // Condition (조립 시 해석)
    int ConditionId                 // 0 = 항상 충족
    ConditionCategory ConditionCategory
    Comparator ConditionComparator
    TacticTarget ConditionTarget
    int ConditionParam              // HP=%(0~100), Distance=미터(§7.3 ×100 변환, 결정 C1)
    // Action (조립 시 해석)
    int ActionId
    ActionCategory ActionCategory
    TargetSelector ActionSelector
    // 메타
    bool Enabled
    float UtilityScore              // v1 CSV 값

struct HeroRoleAssignment:
    PositionBehavior Position
    TargetPriority   Target
    ReactionPattern  Reaction
```

---

## 4. 조립 — 작전/역할 로드

### 4.1 `CombatantFactory` (공용)
```
static (TacticSlot[], HeroRoleAssignment) LoadAiData(IGameDataProvider data, string classId):
    // 작전 슬롯 — DefaultTacticTable (게터 이미 존재)
    DefaultTacticData[] rows = data.GetDefaultTactics(classId)
    slots = rows.OrderBy(SlotIndex).ThenBy(Id).Select(row => TacticSlot 조립):   // 정렬·해석 조립 시 1회 (Id 동률 처리 = 8단계 LineupDefaults와 동일 규칙, meta-ui §3.3)
        cond = data.GetById<TacticConditionData>(row.ConditionId)   // enum 해석용, 조립 시만
        act  = data.GetById<TacticActionData>(row.ActionId)
        → { SlotIndex, ConditionId=row.ConditionId,
            ConditionCategory = ParseEnum(cond?.Category, None),
            ConditionComparator = ParseEnum(cond?.Comparator, None),
            ConditionTarget = ParseEnum(row.ConditionTarget, Self),
            ConditionParam = row.ConditionParam,
            ActionId=row.ActionId,
            ActionCategory = ParseEnum(act?.Category, None),
            ActionSelector = ParseEnum(act?.TargetSelector, None),
            Enabled = row.bEnabled, UtilityScore = row.UtilityScore }
        (ConditionId==0 → Log.Combat 1회, 디자이너 의도 확인, verbose)
    // 역할 — DefaultHeroRoleTable (게터 이미 존재)
    r = data.GetByKey<DefaultHeroRoleData>(classId)
    role = r != null ? { Parse(r.Position,HoldLine), Parse(r.Target,Nearest), Parse(r.Reaction,Independent) }
                     : { HoldLine, Nearest, Independent }   // 클래스 미매칭 fallback
    return (slots, role)
```
- `Create`/`CreateFromCharacter` 둘 다 `HeroCombatant.TacticSlots`/`Role` 세팅. `classId` 빈 문자열/`ch==null`(데이터 오류) → 빈 슬롯 + fallback 역할 → sim 정지 방지(역할 Nearest로 최소 동작).

### 4.2 `MatchAssembler` (적팀 역할 override + 자세)
- **적 역할**: `EnemyPresetData` 슬롯별 `Position/Target/Reaction`으로 override. `AddEnemySlot`에서 `CreateFromCharacter` 후 `combatant.Role = { Parse(slotPosition,HoldLine), Parse(slotTarget,Nearest), Parse(slotReaction,Independent) }`. (작전 슬롯은 플레이어와 동일하게 클래스 기반.)
- **적 팀 전술 (2026-11-13 대체)**: `EnemyPresetData.EnemyMoveTactic`/`EnemyOpTactic`(마지막 두 열) → `MatchSetup.Team1Tactics`(team-tactics spec §2.4·§7.1). 빈칸·잘못된 값 → 기본 전술 + Warn. *(이력: `EnemyStance` → `Team1HoldMul`.)*
- **mirror fallback**(프리셋 없음): 역할은 클래스 기본, 팀 전술은 기본 전술(강행군·일점사).

### 4.3 조립 라이프사이클
```
MatchAssembler.Build
  ├ BuildPlayerTeam → CombatantFactory.Create        → 작전(enum 캐시)+역할(클래스)
  ├ BuildEnemyTeam  → CombatantFactory.CreateFromCharacter → 작전(클래스)
  │                    + Role = 프리셋 슬롯 override
  ├ Team0Tactics = ParseTactics(draft.MoveTactic, draft.OpTactic) + 리더   // team-tactics §7.1 (2026-11-13)
  └ Team1Tactics = ParseTactics(picked.EnemyMoveTactic, picked.EnemyOpTactic) + 리더
  → MatchSetup{ Team0, Team1, Team0Tactics, Team1Tactics, Tuning, TacticTuning }
MatchController → new CombatSimulation(combatants, rng, dt, roundLen, observer,
                     Tuning.EngageHoldMul, Tuning.EngageHoldMul, Tuning, team0Tactics, team1Tactics, tacticTuning)
```

---

## 5. 평가 컨텍스트 + 파사드 흐름

### 5.1 `ICombatContext` (평가기 읽기 뷰)
```
interface ICombatContext:
    IReadOnlyList<HeroCombatant> Combatants { get; }    // 처리순 정렬 전체(양 팀)
    float HoldMulOf(int teamId)                         // 조립 시 해석된 자세 교전거리 배율(§6.3, 개선 I5). 이동에서만 사용
    CombatTuning Tuning { get; }                        // 조립 시 ConstantTable에서 해석한 §13 상수 묶음(struct, 개선 I5) — 틱 data.Get* 금지 준수
    // ※ Elapsed(절대 시각) 미노출 — 최근성/lock은 combatant 카운트다운 타이머로(개선 I4). AI가 절대 시각에 미의존.
    // 적/아군 질의 — 매 틱 호출이라 List 미생성(순회 + 필터, 개선 I2/할당회피)
    HeroCombatant NearestEnemy(HeroCombatant self)
    HeroCombatant NearestAliveAlly(HeroCombatant self)  // Self 제외
    HeroCombatant SelectEnemy(HeroCombatant self, TargetSelector sel)   // Nearest/LowestHP/HighestHP
```
- **할당 회피(CLAUDE.md hot path)**: 질의는 `Combatants` 인덱스 순회 + `TeamId`/`IsAlive` 필터로 최소/최대 in-place 계산(리스트 미생성). 최근접 동률 tie-break = `TeamSlot` 오름차순, 팀이 다르면 `tieFirstTeam` 팀 먼저(combat-sim-core §6.8, 2026-11-20 — 이전 `HeroId`).

### 5.2 `HeroAi.DecideTarget` — §11.2가 호출
Reaction/행동 결정은 §11.2 틱 흐름에 인라인(커밋 로직과 얽힘). 파사드는 이동만 별도 노출:
```
static void ApplyMovement(HeroCombatant c, HeroCombatant engaged, ICombatContext ctx, float dt)   // §10
```

---

## 6. 3계층 합산 — `BehaviorEvaluator` (§4 아카이브 이식)

### 6.1 `EvaluateTarget`
```
static HeroCombatant EvaluateTarget(HeroCombatant c, ICombatContext ctx, ref CombatRng rng):
    // 재사용 버퍼(멤버 static [ThreadStatic] 아님 — sim 단일 스레드): float[9] weights, HeroCombatant[9] targets
    int n = 0
    // (1) 작전 슬롯
    foreach slot in c.TacticSlots (SlotIndex 순):
        if not slot.Enabled: continue
        if not ConditionEvaluator.Eval(in slot, c, ctx): continue
        HeroCombatant t = ActionExecutor.ResolveTarget(in slot, c, ctx)
        if t == null: continue
        targets[n] = t; weights[n] = SlotWeight(slot.SlotIndex) * slot.UtilityScore; n++
    // (2) 역할 기본행동
    HeroCombatant roleT = HeroRoleEvaluator.GetDefaultTarget(c, ctx)
    if roleT != null: targets[n] = roleT; weights[n] = RoleWeight; n++   // RoleWeight=1.0
    // (3) 가중 추첨
    if n == 0: return null
    int idx = rng.WeightedPick(weights[0..n])   // 기존 CombatRngRolls.WeightedPick
    return targets[idx]
```
- **후보 최대 9**(작전 8 + 역할 1) — 고정 버퍼로 매 틱 힙 할당 0.
- **cutoff 없음**(design §7.3): 슬롯 0 충족해도 합산·추첨 결과 다른 타겟 가능. 최고 단일선택 X.
- **전투 자세는 여기 없음**(설계 정정 2026-09-18): 자세를 후보 utility에 **균일 곱**하면 `WeightedPick`이 합으로 정규화하므로 **완전 무효**(같은 인덱스·같은 draw). 리뷰어가 규명(§6.3). v1 자세는 **타겟 선택이 아니라 이동/교전거리** 레버로 작동(§6.3·§10). → `EvaluateTarget`은 자세를 참조하지 않는다.

### 6.2 슬롯 가중치 `SlotWeight`
```
SlotWeight(i) = Max(base + i*step, min)   // base=1.5, step=-0.1, min=0.1 → 0:1.5, 7:0.8
// ConstantTable Tactic_Slot_Weight_{Base,Step,Min}(§13). RoleWeight=Combat_RoleWeight(1.0)
```

### 6.3 전투 자세 (팀 지침 v1, 결정 A2 + 사용자 결정 "실효화" 2026-09-18) — `TeamInstructionTable` + `TeamStanceEvaluator`
> **대체됨 (2026-11-13, team-tactics Q15)**: `CombatStance`·`TeamStanceEvaluator`·자세 CSV 행은 삭제됐다. 교전 거리는 양 팀 공통 상수 `holdDist = AttackRange × 0.85`(`ConstantTable` `Combat_EngageHoldMul` → `CombatTuning.EngageHoldMul`). sim의 팀별 배율 인자(`team0HoldMul`/`team1HoldMul`, `HoldMulOf`)는 테스트용 입구로만 남았다. 팀 레버는 `docs/specs/team-tactics.md`(팀 전술 2칸). 아래는 이력.

**자세는 교전 거리(engagement distance) 레버다.** 타겟 utility 곱은 무효(§6.1)이므로 폐기하고, 자세가 **팀 전체가 얼마나 가까이 붙어 싸우는지**를 결정한다. Football Manager의 팀 mentality(공격적=전진/방어적=후퇴)를 v1에 맞게 이식.

**메커니즘**: 각 영웅(Advance 제외)은 `holdDist = AttackRange × HoldMul(팀 자세)` 거리에서 교전한다(§10). 
- **Aggressive**(HoldMul 낮음, 0.5) → 사거리의 절반까지 **밀고 들어가** 근접전. 원거리 유닛도 전진.
- **Balanced**(0.85) → 사거리 안쪽 살짝.
- **Defensive**(1.0) → 사거리 **최대치 유지**(원거리는 max kiting, 과추격 억제).
- **관찰성**: 원거리 유닛(Archer 700·Mage 800·Healer 500)에서 특히 큰 차이(예: Aggressive Archer는 350, Defensive는 700에서 교전) → 한 팀 백라인이 눈에 띄게 전진/후퇴. 근접 유닛도 소폭. 모든 역할에 적용돼 **프리셋 구성 무관 관찰 가능**.

**`TeamInstructionTable.csv`** (신규, 스키마 v2 확장 가능):
```csv
---,Category,Value,HoldMul,DisplayName
1,CombatStance,Balanced,0.85,균형
2,CombatStance,Aggressive,0.5,공격적
3,CombatStance,Defensive,1.0,방어적
```
- v1은 `Category=CombatStance` 행만, `HoldMul`만 소비. v2 축(FormationDensity/EngagementRange/TargetFocus)은 새 Category 행 + effect 컬럼 추가로 확장.

**`TeamInstructionData` DTO** (Data 계층, string 유지):
```
class TeamInstructionData { int Id; string Category; string Value; float HoldMul; string DisplayName; }
IGameDataProvider: GetRows<TeamInstructionData>()   // 8단계 S4-0 이후 (원안: TeamInstructions 게터)
```

**해석 = 조립 시 1회(개선 I5)** — `TeamStanceEvaluator`:
```
static float ResolveHoldMul(IGameDataProvider data, CombatStance stance):
    // TeamInstructions에서 Category=="CombatStance" && Value==stance.ToString() 행의 HoldMul.
    // 미발견 → 1.0 (graceful, Balanced 취급). 결과를 MatchSetup.Team{0,1}HoldMul에 저장.
```
- **sim은 자세 enum이 아니라 해석된 float `HoldMul`만 보유**(`HoldMulOf(teamId)`) → 틱마다 테이블 조회 0. 이동 단계에서만 참조(타겟 선택엔 영향 0 → 결정성상 RNG 스트림 불변).
- **세팅 지점**:
  - 플레이어(B-1): `MatchController [SerializeField] CombatStance _playerStance = Balanced`(디버그). 8단계 30초 전술편집 UI 배선 지점. → `MatchAssembler.Build`에 전달.
  - 적(B-2=b): `EnemyPresetData.EnemyStance` 컬럼 → 프리셋별 자세(프리셋1=Aggressive, 프리셋2=Defensive 데모).

> **결정성**: `HoldMul`은 매치 내 불변, 이동(위치)만 좌우, RNG 미소비 → 재현 불변.
> **왜 utility 곱이 아니라 거리 레버인가(리뷰어 규명 2026-09-18)**: v1 액션이 전부 Attack이라 모든 후보에 균일 곱 → `WeightedPick` 정규화로 상쇄되어 **무효**. 이동은 후보가 균일하지 않은 유일한 관찰 차원 → 자세의 실효 레버.

---

## 7. 작전 슬롯 조건/행동 (§5 아카이브 이식, 개선 I3 반영)

평가기는 슬롯에 **캐시된 enum**만 읽는다(데이터 조회·리플렉션 없음).

### 7.1 `ConditionEvaluator.Eval`
```
static bool Eval(in TacticSlot slot, HeroCombatant self, ICombatContext ctx):
    if not self.IsAlive: return false
    if slot.ConditionId == 0: return true         // 항상 충족(기본 슬롯), 조용히
    switch slot.ConditionCategory:
        HP:       return EvalHp(in slot, self, ctx)
        Distance: return EvalDistance(in slot, self, ctx)
        default:  return false    // None/미지원 — 조립 시 이미 Warn, 틱엔 조용히
```

### 7.2 HP 조건
```
EvalHp: t = ResolveTarget(slot.ConditionTarget, self, ctx)
        if t == null || t.Stats.MaxHp <= 0: return false
        pct = t.CurrentHp / t.Stats.MaxHp * 100
        return Compare(pct, slot.ConditionParam, slot.ConditionComparator)
```

### 7.3 Distance 조건 (개선 I2 — 제곱거리, 결정 C1 — 미터)
```
EvalDistance: t = ResolveTarget(slot.ConditionTarget, self, ctx)
              if t == null: return false
              sqrDist  = SimVec2.SqrDistance(self.Position, t.Position)
              paramSim = slot.ConditionParam * 100          // 미터 → sim단위(=UE cm), CSV DisplayName "X미터"
              return Compare(sqrDist, paramSim * paramSim, slot.ConditionComparator)   // 양변 제곱 — sqrt 없이 동치
```
- **결정 C1**: `ConditionParam`은 CSV에서 **미터**(DisplayName "X미터", 디자이너 친화) → `×100` sim단위. sim단위 = UE cm 스케일.
- **개선 I2**: 거리 자체 대신 **제곱거리 비교**(비음수라 `< <= > >=` 순서 보존). sqrt 제거.
- **주의**: v1 `DefaultTacticTable`엔 Distance 조건 없음(전부 HP/조건0) → 이 경로 기본 데이터 미실행. 단위 규약만 박아둠.
- `Compare(a,b,comp)`: `<`,`<=`,`>=`,`>` 직접. `Equal`/`NotEqual`은 `Abs(a-b)<ε`(연속값이라 CSV 미사용, 방어). 제곱 비교 시 Equal은 의미 약화 — 어차피 미사용.

### 7.4 `ResolveTarget` + `ActionExecutor.ResolveTarget`
```
ResolveTarget(TacticTarget tgt, self, ctx):   // 조건 평가 대상
    Self → self / Ally → ctx.NearestAliveAlly(self) / Enemy → ctx.NearestEnemy(self)
    AllAlly/AllEnemy → null   // v1 미지원(조립 시 데이터에 없음)

ActionExecutor.ResolveTarget(in slot, self, ctx):   // 행동(Attack) 타겟
    if slot.ActionCategory != Attack: return null    // v1 Attack만
    return ctx.SelectEnemy(self, slot.ActionSelector)   // Nearest/LowestHP/HighestHP
```
- 사거리 필터 없음(아카이브): 사거리 밖 적도 타겟 → 이동 후 공격.

---

## 8. 역할 Reaction — 우선 override (`HeroRoleEvaluator.GetReactionTarget`, §6 아카이브)

### 8.1 본문
```
static HeroCombatant GetReactionTarget(HeroCombatant c, ICombatContext ctx):
    if c.Role.Reaction is None or Independent: return null
    if c.ReactionLockedTarget != null and c.ReactionLockedTarget.IsAlive:
        return c.ReactionLockedTarget                 // lock 유지 — 시간 제한 없음, 죽을 때까지(§8.3, 2026-11-09)
    HeroCombatant t = switch c.Role.Reaction:
        Protector   → FindProtector(c, ctx)
        Assistant   → FindAssistant(c, ctx)
        Avenger     → FindAvenger(c, ctx)
        Opportunist → FindOpportunist(c, ctx)
    if t == null: return null
    c.ReactionLockedTarget = t                       // 해제 = 대상 사망 또는 라운드 리셋뿐
    return t
```

### 8.2 트리거 함수 (동료 순회 = `ctx.Combatants` 필터, 최근성 카운트다운 기준)
```
FindProtector(c):   아군(Self 제외, 살아있음) 중 IsRecentlyAttacked && LastAttackedBy 살아있음
                    → HP비 최저 ally → ally.LastAttackedBy 반환
FindAssistant(c):   아군(살아있음) 중 CurrentTarget 유효(살아있음) → 최근접 ally → ally.CurrentTarget 반환
FindAvenger(c):     팀 동료(사망 포함) 중 IsRecentlyKilled && LastKilledBy 살아있음
                    → KilledRecency 최대(가장 최근 사망) ally → ally.LastKilledBy 반환
FindOpportunist(c): 적(살아있음) 중 HP비 < 0.3 → 가장 HP 낮은 적. 없으면 null

IsRecentlyAttacked(x) = x.LastAttackedBy != null && x.AttackedRecency > 0   // 카운트다운, 뺄셈 없음(개선 I4)
IsRecentlyKilled(x)   = x.LastKilledBy   != null && x.KilledRecency   > 0
```
- **Avenger는 사망 동료 포함** → `Combatants`에서 `TeamId==c.TeamId && HeroId!=c.HeroId`(살아있음 무관). 죽은 동료의 `KilledRecency`도 매 틱 감소하므로(개선 I6, §11.2 TickTimers를 IsAlive 앞에서 호출) timeout 후 자연 만료. 나머지 트리거는 살아있는 동료만.
- `ReactionTimeout`=`Combat_Reaction_Timeout_Seconds`(5.0) — 피격/사망 시 `AttackedRecency`/`KilledRecency`를 이 값으로 세팅. ~~`ReactionLockDuration`=`Reaction_Lock_Duration_Seconds`(1.0)~~ — 삭제(2026-11-09, §8.3).

### 8.3 Reaction target lock — 죽을 때까지 고정 (2026-11-09 정정, `combat-baseline.md` §5)
- lock 대상이 **살아 있는 동안 계속 유지**한다. 재평가는 대상 사망 또는 라운드 리셋(`ResetRoundAiState`) 때만. 시간 탈출구 없음.
- 이전 규칙(1초 lock, `ReactionLockRemaining` 카운트다운)은 근접이 1초마다 다른 공격자로 갈아타며 걷기만 하는 원인이라 폐기. `ReactionLockRemaining` 필드와 `Reaction_Lock_Duration_Seconds` 키 삭제.
- 도발은 기존대로 Reaction보다 먼저 — 도발 중에도 `ReactionLockedTarget`은 유지되고, 도발이 끝나면 그 표적으로 돌아간다. 절대 시각 미참조(결정성) 그대로.

---

## 9. 역할 기본행동 `HeroRoleEvaluator.GetDefaultTarget` (§6 아카이브)
```
GetDefaultTarget(c, ctx): switch c.Role.Target:
    Nearest/LowestHP/HighestHP → ctx.SelectEnemy(c, 해당)
    HighestThreat → 적 중 ClassId=="Healer" → (여럿이면 최근접) → 없으면 "Mage" → 없으면 ctx.NearestEnemy(c)
    None → null
```

---

## 10. Position 5종 이동 (`HeroAi.ApplyMovement`, §6.9 아카이브 + 개선 I2 + 교전 거리)

**매 틱 호출**(§11.2 — 사거리 안이어도 호출; hold band 안이면 no-op). 대상 = `engaged`. 교전 거리는 `holdDist = AttackRange × HoldMul`로 반영(§6.3 — 2026-11-13부터 양 팀 상수 0.85).

### 10.1 `SimVec2` 헬퍼 추가
```
static SimVec2 MoveAwayFrom(cur, from, maxDelta)   // from 반대 방향 maxDelta 전진
static SimVec2 RightPerp(dir)                        // (dir.Y, -dir.X) 90° 우측 수직
```
- 좌측 수직은 별도 헬퍼 없이 `RightPerp(dir) * -1`(§10.3 `FlankSide` 부호 곱).

### 10.2 공유 hold 로직 + 5 분기
```
ApplyMovement(c, engaged, ctx, dt):
    step = c.Stats.MoveSpeed * dt
    holdDist = c.Stats.AttackRange * ctx.HoldMulOf(c.TeamId)   // 교전 거리(§6.3, 상수 0.85)
    switch c.Role.Position:
        Advance:  c.Position = MoveTowards(c.Position, engaged.Position, step)   // charge, holdDist 무시(공격 정체성)
        Roam | None(default): HoldAtDistance(c, engaged.Position, holdDist, step, backoff:false)   // role-less도 여기(HoldMul 1.0→사거리서 교전)
        Flank:    FlankMove(c, engaged, holdDist, step)
        Retreat:  HoldAtDistance(c, engaged.Position, holdDist, step, backoff:true)   // 유일하게 후퇴(kiting) 허용
        HoldLine: HoldLineMove(c, engaged, ctx, holdDist, step)

// 공유: targetPos에서 holdDist 거리 유지. 제곱거리 비교(개선 I2). hysteresis = Combat_Hold_Hysteresis(0.9)
HoldAtDistance(c, targetPos, holdDist, step, backoff):
    sqrDist = SqrDistance(c.Position, targetPos)
    holdSqr = holdDist * holdDist
    if sqrDist > holdSqr:
        c.Position = MoveTowards(c.Position, targetPos, step)         // 너무 멀음 → 접근
    else if backoff and sqrDist < (holdDist*Hysteresis)^2:
        c.Position = MoveAwayFrom(c.Position, targetPos, step * BackpedalSpeedMul)   // 너무 가까움 → 뒷걸음질(Retreat만, ×0.6)
        c.IsBackpedaling = true                                        // View 전용(ApplyMovement 시작에서 false로 리셋)
    // else hold band → 이동 없음(사거리 안이라 sim이 공격)
```
- **뒷걸음질 (2026-11-09, `combat-baseline.md` §3)**: 후퇴 분기는 `step × Combat_Backpedal_SpeedMul`(0.6, 잠정)로 감속한다. 접근은 감속 없음. `IsBackpedaling`은 View가 표적을 바라보게 하는 읽기 전용 플래그 — sim 판단에 안 쓴다.
- **holdDist ≤ AttackRange 보장**(HoldMul ≤ 1.0) → hold band 전체가 사거리 안 → hold 시 항상 공격 → **deadlock 없음**(§10.4 안티-데드락 계승).
- **backoff=false**(Roam/Flank/HoldLine 접근형): 너무 가까워도 후퇴 안 함(근접 유닛 뒷걸음 방지). holdDist까지 접근 후 유지.
- **backoff=true**(Retreat): 원거리 kiting — 너무 가까우면 후퇴, 자세대로 거리 유지.
- **Advance**: 자세 무시, 항상 돌격(공격적 정체성). 사거리 안이면 계속 붙어(위치 겹침 허용, v1 물리 없음).

### 10.3 Flank (자기 쪽 측면으로 우회 — 위치 기반 방향, 2026-11-09 정정)
```
FlankMove(c, engaged, ctx, holdDist, step):
    sqrDist = SqrDistance(c.Position, engaged.Position)
    if sqrDist > holdDist*holdDist:                                  // 아직 멀음 → 측면점으로 우회 접근
        if c.FlankSide == 0: c.FlankSide = ResolveFlankSide(c, engaged, ctx)   // 라운드당 1회 래치
        dir = normalize(engaged.Position - c.Position)
        flankPos = engaged.Position + RightPerp(dir) * (FlankOffset * c.FlankSide)   // FlankOffset=300(§13)
        c.Position = MoveTowards(c.Position, flankPos, step)
    // else holdDist 안(측면에서 교전) → 유지, sim이 공격

// 아군 대열 중심→목표 축의 어느 쪽에 내가 서 있는지로 우회 방향 결정 = "내가 있는 쪽 측면으로 돈다".
ResolveFlankSide(c, engaged, ctx):
    centroid = 살아있는 같은 팀(자신 포함) Position 평균        // ctx.Combatants 제자리 순회, 할당 없음
    axis = engaged.Position - centroid
    rel  = c.Position - centroid
    cross = axis.X*rel.Y - axis.Y*rel.X                         // < 0 = 축의 우측(RightPerp 쪽)
    if cross < 0: return +1
    if cross > 0: return -1
    return c.TeamId == 0 ? +1 : -1                               // 정확히 축 위(단독 Flank 등): 0팀 +1, 1팀 −1 = 화면상 같은 쪽(2026-11-20)
```
- **왜 바꿨나(진영 편향, 2026-11-09)**: 구 규칙은 항상 진행 방향 우측(`RightPerp`) 우회 = **회전 대칭**인데, 실제 배치는 좌우 거울(**반사 대칭**)이라 두 팀의 같은 자리 Flank 유닛이 서로 다른 쪽(한쪽은 자기 바깥, 한쪽은 아군 앞을 가로질러)으로 돌았다. 거울 매치업에서 team1이 구조적으로 유리 — HP×3(시간종료 위주)에서 team0 승률 31~34%. `SideBiasExperiment`가 처리 순서는 무관, 점대칭 배치·Flank 제거 시 해소됨을 확인.
- **새 규칙의 대칭성**: 반사(x 또는 y 반전)하면 `cross` 부호와 우/좌 수직이 함께 뒤집혀 같은 상대 위치 → 같은 상대 우회. 거울 배치 공정.
- **래치 이유**: 우회 중 아군 이동·사망으로 중심이 흔들려도 방향이 매 틱 뒤집히지(지터) 않게. 목표가 바뀌어도 유지("내 측면 레인"). 라운드 시작 `ResetRoundAiState`가 0으로 리셋 → 다음 라운드 위치로 재결정.
- **결정성**: 위치 연산만(RNG 미소비). 입력(위치·처리 순서)이 같으면 결과 동일.
- **축 위 동률(`cross == 0`, 2026-11-20 정정)**: 위치로 방향을 정할 수 없는 경우. 대표 경우는 **팀에 Flank 영웅 혼자 살아 있을 때**(중심 = 자기 자신 → `rel = 0` → 항상 0). 구 규칙은 두 팀 모두 +1(진행 방향 우측)이었는데, 두 팀은 서로 반대를 보고 있어 0팀 우측 = 화면 한쪽, 1팀 우측 = 화면 반대쪽 → **진영 교환 거울 계약(`combat-sim-core.md` §6.8) 위반**. 새 규칙: 0팀 +1, 1팀 −1 → 두 팀이 화면상 같은 쪽으로 돈다(x 반전 거울에서 같은 상대 우회). 0팀 동작은 그대로, 1팀의 축 위 경우만 바뀐다.
  - 경계: 판정은 정확히 `cross == 0f`(허용오차 없음). 래치 시점(라운드 첫 우회 접근 틱)에 한 번만 판정하므로, 이후 아군이 죽어 혼자 남아도 이미 래치된 방향은 유지된다. `n == 0`(산 아군 없음)은 호출자가 살아 있어 도달 불가지만 같은 팀별 값을 돌려준다.
  - 직접 이동 경로 지정 같은 조작이 나중에 생겨도, 조작이 없는 영웅(적 AI·PvP 방어 덱·경로 종료 후)의 자동 판단은 이 규칙을 쓴다.
- **테스트 영향**: 0팀 단독 Flank는 구 동작 그대로라 기존 `Flank_ApproachesSideOffset` 유지.

### 10.4 Retreat = `HoldAtDistance(backoff:true)` (제곱거리, 자세 교전거리)
- §10.2 공유 로직에 흡수. hold band = `[holdDist×Hysteresis, holdDist]`(둘 다 사거리 안). Aggressive면 holdDist 작아 근접 kiting, Defensive면 holdDist=range라 max kiting.
- **후퇴는 뒷걸음질(2026-11-09)**: 이속 × 0.6 + 표적을 바라봄(`combat-baseline.md` §3). 공격 직후 0.6초(2026-11-10 §13, 이전 0.4)는 이동 자체가 잠김(§11.2) — "쏘고 → 물러나고 → 쏘고".
- **이전 하드코딩 `[0.95, 1.00]×range` 폐기** → 자세 `HoldMul`이 대체. mirror 대치도 band가 사거리 안이라 양쪽 공격 → 자연 결판(안티-데드락 유지).

### 10.5 HoldLine (팀 보호 + 서브 딜)
```
HoldLineMove(c, engaged, ctx, holdDist, step):
    protectAlly = FindFrontmostAttackedAllyAhead(c, engaged, ctx)   // 자기보다 적에 가까운 최근 피격 동료
    if protectAlly != null and protectAlly.LastAttackedBy != null and protectAlly.LastAttackedBy.IsAlive:
        enemyOfAlly = protectAlly.LastAttackedBy
        dir = normalize(enemyOfAlly.Position - protectAlly.Position)
        protectPos = protectAlly.Position + dir * HoldLineOffset    // 동료 앞 200(§13). 보호는 자세보다 우선
        c.Position = MoveTowards(c.Position, protectPos, step); return
    // 보호 대상 없음 → 자세 교전거리 유지(접근형)
    HoldAtDistance(c, engaged.Position, holdDist, step, backoff:false)

FindFrontmostAttackedAllyAhead(c, engaged, ctx):
    ownSqr = SqrDistance(c.Position, engaged.Position); best=null; minSqr=ownSqr
    foreach ally(Self 제외, 살아있음, IsRecentlyAttacked, LastAttackedBy 유효):
        d = SqrDistance(ally.Position, engaged.Position)
        if d < minSqr: minSqr=d; best=ally
    return best
```
> **알려진 v1 한계(아카이브 계승)**: HoldLine은 "자기보다 앞선(적에 가까운) 동료"만 보호 → 후방 원딜은 탱커보다 뒤라 몸으로 못 막음. v2 지형/차단으로 해소.

---

## 11. 결정성 계약 + sim 틱 교체

### 11.1 원칙 (4단계 §7 + 추가/개선)
1. **RNG는 `CombatRng`만** — `WeightedPick`이 유일 새 draw. Reaction/조건/이동은 미소비. **개선 I1**: 행동 커밋으로 draw는 "재추첨 필요(RedecideBehavior) & canAct & Reaction 미발동 & 후보 존재" 틱에만.
2. **Reaction 최근성·이동 잠금 = 카운트다운 타이머**(개선 I4). 절대 시각(`Elapsed`/월드시계) 미참조 — 피격/사망 시 `=timeout`, 공격·시전 시 이동 잠금 세팅(Reaction lock은 타이머 아님 — 표적 사망까지, 2026-11-09 combat-baseline §5), 매 틱 `−dt`. 라운드 경계 음수 델타 버그 구조적 불가. 죽은 개체도 타이머 감소(개선 I6).
3. **처리 순서 = Speed 내림차순, 같은 속도는 combat-sim-core §6.8**(팀 간 `tieFirstTeam`, 팀 안 `TeamSlot` — 2026-11-20, 라운드 안 불변). 결정·이동·피격추적 즉시 적용.
4. **파싱 조립 시 1회**(개선 I3). 틱에 리플렉션 0.
5. **타겟 tie-break = `TeamSlot` 오름차순, 팀 간이면 `tieFirstTeam`**(combat-sim-core §6.8 규칙 4).
6. **분기 비교는 제곱거리**(개선 I2) — 사거리·Distance 조건·Retreat zone 전부 sqrt 없이. sqrt는 `MoveTowards`/`MoveAwayFrom` 이동 벡터 마무리에만(분기 무관). → v2 크로스플랫폼 재시뮬 편차 위험 최소.
7. **후보 순서 고정** — 슬롯(SlotIndex 순)+역할. WeightedPick만 draw(자세는 이동 레버라 RNG 미소비, §6.3).

### 11.2 `CombatSimulation.Tick` 교체 (핵심, 개선 I1 반영)
```
Tick():
    Elapsed += dt; tickCount++
    foreach c in _processOrder:
        c.TickTimers(dt)                 // ★ IsAlive 체크 앞 — 죽은 개체 KilledRecency도 감소(개선 I6). 쿨다운+최근성+이동 잠금 일괄 −dt
        if not c.IsAlive: continue
        bool canAct = c.AttackCooldownRemaining <= 0

        // 1) 결정 (canAct 시): Reaction은 매 틱 체크(자체 lock), 행동은 커밋
        if canAct:
            HeroCombatant reaction = HeroRoleEvaluator.GetReactionTarget(c, this)
            if reaction != null:
                c.CurrentTarget = reaction                          // Reaction override (RNG 미소비)
            else if c.CurrentTarget == null or not c.CurrentTarget.IsAlive or c.RedecideBehavior:
                HeroCombatant behaviorT = BehaviorEvaluator.EvaluateTarget(c, this, ref _rng)   // WeightedPick
                if behaviorT != null: c.CurrentTarget = behaviorT
                c.RedecideBehavior = false                          // 커밋(개선 I1)
            // else: 커밋된 CurrentTarget 유지 (재추첨 안 함 → 진동/draw 제거)

        // 2) 교전 대상: CurrentTarget(살아있음) 우선, 없으면 최근접(이동용)
        HeroCombatant engaged = (c.CurrentTarget != null and c.CurrentTarget.IsAlive) ? c.CurrentTarget : NearestEnemy(c)
        if engaged == null: ClampToArena(c); continue   // 2026-11-09 combat-baseline §4
        c.CurrentTarget = engaged   // Assistant/HoldLine이 참조하도록 매 틱 최신화

        bool inRange = SqrDistance(c.Position, engaged.Position) <= c.Stats.AttackRange^2
        if inRange and canAct:
            Attack(c, engaged)                                      // §11.3
        // 이동은 매 틱 항상 호출 — ApplyMovement가 hold band 안이면 no-op, 밖이면 접근/후퇴(§10.2).
        // 자세 교전거리(holdDist)를 모든 역할에 적용하려면 사거리 안에서도 위치 조정 필요.
        if c.MoveLockRemaining <= 0 and c.HitStunRemaining <= 0:    // 이동 잠금(2026-11-09, combat-baseline §2) + 피격 경직(2026-11-10, §12)
            HeroAi.ApplyMovement(c, engaged, this, dt)              // (스킬 접근 §8.4 분기도 잠금 대상)
        ClampToArena(c)                                             // 맵 경계 ±1100/±700, 이동 유무와 무관(combat-baseline §4)
        c.TickHitStun(dt)                                           // 피격 경직은 이동 단계 뒤에 −dt(TickTimers 아님 — 맞은 틱도 항상 차단, combat-baseline §12.1)

    if IsTeamWiped(0) or IsTeamWiped(1): _endReason=TeamWiped; Result=BuildResult(); return true
    if Elapsed >= _roundLength: _endReason=TimeExpired; Result=BuildResult(); return true
    return false
```
- **개선 I1 상세**: 행동 타겟은 커밋 → `RedecideBehavior` 플래그(공격 완료 시 true, §11.3)로만 재추첨. 추격 중 타겟 안정 + WeightedPick draw는 공격 주기당 1회. **Reaction은 커밋 우회**(매 canAct 틱 평가, 긴급 개입 보장) — 단 자체 lock(대상이 죽을 때까지, §8.3 2026-11-09)으로 진동 방지.
- **이동 잠금 + 경계 (2026-11-09, `combat-baseline.md` §2·§4)**: `Attack`·스킬 시전이 `MoveLockRemaining = Combat_Action_MoveLock_Seconds`(0.6, 잠정 — 2026-11-10 `combat-baseline.md` §13에서 0.4 → 0.6)를 세팅하고, 0보다 큰 동안 이동 단계 전체(스킬 접근 포함)를 건너뛴다. 공격·시전이 이동보다 먼저라 그 틱부터 잠긴다. 표적 결정·공격 판정은 잠금과 무관. 이동 단계 직후 살아 있는 모든 개체의 위치를 대칭 경계(`Combat_Arena_HalfX/HalfY`)로 clamp(`engaged == null`로 빠지는 틱 포함). `IsBackpedaling`은 매 틱 개체 처리 시작에서 false로 리셋.
- **피격 경직 (2026-11-10, `combat-baseline.md` §12)**: 평타 명중(`ApplyHit`)·스킬 Damage 명중이 표적에 `HitStunRemaining`(공격자 `ProjectileSpeed > 0`이면 `Combat_HitStun_Ranged_Seconds` 0.1, 아니면 `Combat_HitStun_Melee_Seconds` 0.25)을 건다 — 남은 시간보다 길 때만 재시작. 이동 잠금과 같은 자리에서 OR로 이동 단계 전체를 건너뛴다(경계 clamp는 그대로). 회피·보호막 전부 흡수·DoT·사망 타격은 경직 없음. 표적 결정·공격 판정은 무관.
- **이동 항상 호출**: 자세 교전거리(§6.3)가 모든 역할의 hold 거리를 좌우하므로 사거리 안에서도 위치 조정이 필요. `ApplyMovement`는 hold band(사거리 안) 안이면 이동 없음(공격만), 밖이면 접근/후퇴. 위치만 바꿔 RNG/데미지 무관 → 결정성 유지. 공격과 이동 같은 틱 병행(이미 해결된 공격에 위치 변화 무영향).

### 11.3 `Attack` — 피격/사망 추적 (결정 E2: 회피도 피격 기록)
> **개정 (2026-10-27, `combat-projectile.md` §3.3·§3.4)**: 아래 의사코드는 투사체 도입 전 형태다. 지금은 `Attack` = 롤 → 쿨다운 → `RedecideBehavior` → `OnAttackStarted` → (근접) 곧바로 `ApplyHit` / (원거리) 투사체 큐에 넣고 도착 틱에 `ApplyHit`. `ApplyHit` = 아래의 피해·`LastAttackedBy`·`AttackedRecency`·`OnAttackResolved`·사망 블록(도착 시 타겟이 이미 죽었으면 헛방). 근접 결과는 이전과 비트 단위로 같다(공격 시점에 타겟은 항상 살아 있으므로 `wasAlive`는 늘 참이었다 — P1 Opus 리뷰 확인). 원거리는 타겟 쪽 AI 상태가 **도착 시점**에 갱신된다.
```
Attack(c, target):
    bool wasAlive = target.IsAlive
    AttackResult r = CombatMath.ComputeAttackResult(c.Stats, target.Stats, ref _rng)
    if not r.Evaded: target.ApplyDamage(r.Damage)
    target.LastAttackedBy = c; target.AttackedRecency = ReactionTimeout   // ★ 회피 여부 무관(E2). 카운트다운 세팅(개선 I4)
    c.AttackCooldownRemaining = c.Stats.AttackCooldown
    c.RedecideBehavior = true                                     // 다음 canAct에 행동 재추첨(개선 I1, 다양성)
    _observer?.OnAttackResolved(c, target, r)
    if wasAlive and not target.IsAlive:
        target.LastKilledBy = c; target.KilledRecency = ReactionTimeout   // Avenger 트리거(카운트다운, 사망해도 §11.2가 감소)
        _observer?.OnHeroDied(target)
```
- **결정 E2**: `LastAttackedBy`를 **회피 포함** 갱신 — 회피 중인 동료도 Protector/HoldLine이 즉시 보호. (아카이브는 비회피만 — Unity에서 반응성 개선.)
- `OnAttackResolved`/`OnHeroDied` 순서·조건 4단계와 동일(observer 결정성 무관).

### 11.4 라운드 시작 AI 리셋 (결정 D — 개선 I4로 '정확성 필수'→'깔끔한 시작'으로 강등)
`CombatSimulation` 생성자가 넘겨받은 각 개체의 **AI 런타임 상태만** 리셋(`HeroCombatant.ResetRoundAiState()`):
- **리셋함**: `CurrentTarget=null`, `RedecideBehavior=true`, `ReactionLockedTarget=null`, `LastAttackedBy=null`, `AttackedRecency=0`, `LastKilledBy=null`, `KilledRecency=0`, `FlankSide=0`, `AttackCooldownRemaining=0`(라운드 시작 전원 행동가능), `MoveLockRemaining=0`, `IsBackpedaling=false`, `HitStunRemaining=0`. (2026-11-09, `combat-baseline.md`: `ReactionLockRemaining` 삭제, 이동 잠금·뒷걸음질 플래그 추가. 2026-11-10 §12: 경직 남은 시간 추가 — `HitStunSerial`·`HitStunDuration`은 View 비교용이라 리셋 안 함.)
- **리셋 안 함(라운드 간 누적, match-flow 계약)**: `CurrentHp`, `Position`, `Stats`, `TacticSlots`, `Role`, 식별자.
  - `TacticSlots`/`Role`(+ 팀 HoldMul)은 **라운드 내 불변**이고, **라운드 사이 TacticEdit에서만** 교체될 수 있음(`MatchController.ApplyPlayerTactics` → `MatchAssembler.ApplyTactics`, meta-ui §8.8, 2026-10-08 정정 — 기존 "라운드 간 불변"). sim은 라운드마다 새로 생성되며 생성 시점 값을 읽으므로 sim 코드 변경 없음.
- **왜 리셋하나(결정 D)**: `CurrentTarget`은 새 라운드에 다시 결정해야 하고(신선한 타게팅), 전원 행동가능 상태로 시작하려 쿨다운도 0. 최근성 타이머는 지난 라운드 값이 남으면 라운드 시작 몇 초 stale → 깔끔히 0으로.
- **개선 I4의 핵심**: 최근성이 **카운트다운**이라, 설령 이 리셋을 누락해도 최악은 "라운드 시작 몇 초 stale"(양성) — 지난 spec의 `Elapsed(0)−44=−44` 같은 **파국적 오발동은 구조적으로 불가**. 리셋은 안전망이 아니라 위생. (사용자 지적 반영.)
- **5단계 match-flow 코드 무변경**(생성자가 처리). 첫 라운드(0)도 리셋(무해).

---

## 12. 5단계 View 영향 (`ISimObserver`) — 없음
- `ISimObserver` 시그니처 불변. AI는 sim 내부 결정 → View는 위치/HP 폴링 + 이벤트 그대로.
- 이동 패턴 변화로 `HeroView` Facing 보간이 더 자주 전환될 수 있으나 시각 전용.
- 타겟 라인 등 결정 시각화는 v2 디버그 오버레이 후보.

---

## 13. ConstantTable 키

| 키 | 상태 | 값 | 용도 |
|---|---|---|---|
| ~~`Reaction_Lock_Duration_Seconds`~~ | **삭제**(2026-11-09) | — | lock은 대상 사망까지(§8.3, `combat-baseline.md` §5) |
| `Combat_BasicAttack_Cooldown_Seconds` | 기존 | 1.0 | 공격 쿨다운(결정 게이트) |
| `Combat_Reaction_Timeout_Seconds` | **신규** | 5.0 | Protector/Avenger 최근성 창(§8.2) |
| `Tactic_Slot_Weight_Base` | **신규** | 1.5 | 슬롯 0 가중치(§6.2) |
| `Tactic_Slot_Weight_Step` | **신규** | -0.1 | 슬롯당 감소 |
| `Tactic_Slot_Weight_Min` | **신규** | 0.1 | 최소 clamp |
| `Combat_RoleWeight` | **신규** | 1.0 | 역할 기본행동 가중치(§6.1) |
| `Combat_HoldLine_Offset` | **신규** | 200 | 보호 위치 오프셋(§10.5) |
| `Combat_Flank_Offset` | **신규** | 300 | 측면 오프셋(§10.3) |
| `Combat_Hold_Hysteresis` | **신규** | 0.9 | hold band 하한 배율(holdDist×, §10.2) — Retreat 후퇴 히스테리시스 |
| `Combat_Action_MoveLock_Seconds` | 신규(2026-11-09) | 0.6 (TODO 잠정; 0.4 → 0.6, 2026-11-10 `combat-baseline.md` §13) | 공격·스킬 후 이동 잠금(§11.2, `combat-baseline.md` §2) |
| `Combat_Backpedal_SpeedMul` | 신규(2026-11-09) | 0.6 (TODO 잠정) | Retreat 후퇴 이속 배율(§10.2) |
| `Combat_Arena_HalfX` | 신규(2026-11-09) | 1100 | 맵 경계 X 반폭(§11.2) |
| `Combat_Arena_HalfY` | 신규(2026-11-09) | 700 | 맵 경계 Y 반폭(§11.2) |
| `Combat_HitStun_Melee_Seconds` | 신규(2026-11-10) | 0.25 (TODO 잠정) | 근접 공격자에게 맞은 경직(§11.2, `combat-baseline.md` §12) |
| `Combat_HitStun_Ranged_Seconds` | 신규(2026-11-10) | 0.1 (TODO 잠정) | 원거리 공격자에게 맞은 경직(§11.2, `combat-baseline.md` §12) |

> 자세 교전거리 `HoldMul`(0.5/0.85/1.0)은 **ConstantTable 아님 — `TeamInstructionTable.csv`**(결정 A2, §6.3). 신규 키 = `ConstantTable.csv` 추가 + **CSV→JSON 재임포트(사용자 Editor)**. 미임포트 시 코드 fallback(위 값).
> **폐기(설계 정정)**: `Combat_Retreat_StableMin`/`_StableMax`(초안의 0.95/1.00 하드코딩 zone) → 자세 `HoldMul` + `Combat_Hold_Hysteresis`로 대체(§10.4).

---

## 14. 단위 테스트 계획 (EditMode)

평가기는 `ICombatContext` fake(고정 combatant 리스트)로 격리. 최근성/lock은 combatant 타이머 필드 직접 세팅.

**A. enum 파싱** — 정상/대소문자/`"None"`/오타→fallback+warn.

**B. ConditionEvaluator**
1. `Hp_SelfLessThan`(50%,`HP<`,Self,60→true) / `Hp_EnemyLessThan_Nearest`
2. `Distance_MeterConv_SquaredCompare` — self(0,0)·적(300,0)=3m, `Distance<`,Enemy,5(m) → 300²<500² → true (개선 I2 검증: sqrt 없이 동치)
3. `ConditionId0_AlwaysTrue` / `DeadSelf`→false

**C. SelectEnemy / ActionExecutor**
1. `Attack_Nearest/LowestHP/HighestHP`
2. `NoAliveEnemies`→null / `TieBreak_HeroIdAscending`

**D. GetDefaultTarget**
1. `Role_Nearest/LowestHP/HighestHP`
2. `HighestThreat_HealerFirst` / `_MageWhenNoHealer` / `_NearestFallback`

**E. GetReactionTarget**
1. `Independent_NoReaction`→null
2. `Protector_WithinTimeout`→적 / `Protector_Expired`(>5s)→null
3. `Protector_TriggersOnEvadedAttack` — 회피 공격도 LastAttackedBy 세팅 → 발동(결정 E2 검증)
4. `Assistant_AllyCurrentTarget` / `Avenger_KilledWithinTimeout`(사망 동료 순회) / `Opportunist_LowHp(<30%)`
5. ~~`ReactionLock_HoldsUntilExpiry`~~ → `ReactionLock_HoldsUntilTargetDies`(2026-11-09) — 1초를 훨씬 넘겨도 동일, 대상 사망 후 재평가. 도발·라운드 리셋은 `CombatBaselineTests`(`combat-baseline.md` §8.1)

**F. BehaviorEvaluator + 커밋**
1. `Candidates_SlotPlusRole_WeightedPickDeterministic`(동일 시드→동일 인덱스)
2. `NoCandidates_ReturnsNull`
3. `Stance_HoldMul_ResolvedFromTable` — Aggressive→0.5 / Balanced→0.85 / Defensive→1.0 (TeamInstructionTable 해석, 미발견→1.0). **자세는 WeightedPick에 영향 0**(동일 후보→동일 인덱스·동일 draw) 검증.
4. `SlotWeight_LinearClamp`(0→1.5,7→0.8,100→0.1)
5. `Commit_NoRedrawUntilAttackOrDeath`(개선 I1) — RedecideBehavior=false면 CurrentTarget 유지·RNG 미소비 / target 사망 시 재추첨

**G. Position 이동**
1. `Advance_ClosesDistance` — 자세 무시, 항상 접근
2. `Retreat_HoldBand_NoMove` / `_TooClose_MovesAway`(backoff) / `_TooFar_MovesToward`(제곱거리)
3. `Flank_ApproachesSideOffset` / `HoldLine_ProtectsFrontAlly`
3a. **`Flank_GoesAroundOwnSide`**(2026-11-09) — 아군 중심 축의 좌측에 선 Flank 유닛은 좌측으로, 우측은 우측으로 우회. **`Flank_SideIsMirrorSymmetric`** — 같은 배치를 x 반전하면 우회 쪽도 거울로 뒤집힘(구 규칙이면 실패). **`Flank_SideLatchedUntilRoundReset`** — 결정 후 중심이 축을 넘어가도 유지, `ResetRoundAiState` 후 0.
3b. **`Flank_LoneFlanker_TeamSidesMirror`**(2026-11-20) — 단독 Flank(축 위): 0팀 → +1, 1팀 → −1. 같은 배치를 x 반전하고 팀을 바꾸면 한 걸음 뒤 위치의 y가 같음(화면상 같은 쪽). **`ProcessOrderFairnessTests`에 단독 Flank 진영 교환 거울 테스트 1개 추가** — 도적이 혼자 남는 배치로 `RunToEnd` 결과가 §6.8 계약대로 정확히 거울.
4. **`Stance_Aggressive_HoldsCloser`** — 같은 Retreat 유닛, HoldMul 0.5 vs 1.0 → hold 수렴 거리 0.5×range vs 1.0×range. Aggressive가 더 앞(작은 holdDist)에서 유지.
5. `ApproachRole_NoBackoff_WhenTooClose` — Roam/Flank/HoldLine(backoff:false)은 holdDist보다 가까워도 후퇴 안 함(근접 유닛 뒷걸음 방지).

**H. 시뮬 결정성(헤드라인)**
1. `Simulation_SameSeed_IdenticalOutcome_WithAI` — 5v5 역할/작전/자세 로드 후 `RunToEnd` 2회 → Reason/TickCount/HP 완전 일치.
2. `Simulation_ReactionTriggers_Deterministic` — Warrior 사망→Mage(Avenger) 추적, 2회 동일.
3. `Simulation_RoundBoundary_NoStaleReaction`(결정 D/개선 I4) — 라운드1 종료 직전 피격된 개체가 라운드2 시작 시 Reaction 오발동 안 함. **+ 리셋 생략 변형**: `ResetRoundAiState` 없이도 카운트다운이라 파국 없음(최악 몇 초 stale)임을 검증.
4. `TickTimers_DeadCombatant_KilledRecencyDecays`(개선 I6) — 사망 개체의 `KilledRecency`가 매 틱 감소해 timeout 후 Avenger 발동 종료(영구 발동 안 함).
5. `Simulation_TeamWipe_EndsImmediately`(기존 유지).

---

## 15. Spec Writing Checklist

### 15.1 라이프사이클
```
[조립] MatchAssembler.Build → CombatantFactory(작전 enum 캐시 + 역할) → 적 프리셋 역할/자세 override
       → MatchSetup{ Team0, Team1, Team0HoldMul, Team1HoldMul }
[라운드 시작] rng=ForRound(seed,round); sim=new CombatSimulation(...)  ← 생성자가 각 개체 ResetRoundAiState()(결정 D)
[진행] Tick 반복(§11.2): TickTimers(사망개체 포함) → (산 개체만: canAct? Reaction→행동커밋) → engaged → 사거리안&canAct 공격 / 사거리밖 이동 / Retreat 사거리안 후퇴
[라운드 종료] TeamWiped/TimeExpired → RoundResult. HP·위치 누적, AI 런타임은 다음 라운드 생성자가 리셋
[매치 종료] 남은 HP 합 → 승부/승점(10단계)
```
- 평가기 전부 static 순수함수. `IGameDataProvider`는 **조립 시만**(틱은 캐시 slot enum + 해석된 자세 배율). Scene 무관(헤드리스).

### 15.2 이벤트 인벤토리
- sim 이벤트 미발행. `ISimObserver.OnAttackResolved`/`OnHeroDied`만(기존, 불변).
- **모든 공격 경로에서 `LastAttackedBy` 일관 갱신**(명중·회피 둘 다, E2). 사망 시 `LastKilledBy`. AI 상태 전이는 verbose 로그만.

### 15.3 통신 패턴
- 조립: `IGameDataProvider` 인자 주입(locator-free). 평가: 평가기 ← `ICombatContext`(sim 구현, 읽기) + `HeroCombatant` 필드 + `ref CombatRng`.
- sim ↔ combatants: 리스트 직접 변이(공유 참조). Reaction 추적은 combatant 필드에 sim 기록→평가기 조회. 크로스 Scene 없음.

### 15.4 Mental Simulation
> 5v5, 시드 42. 플레이어: Warrior(HoldLine/Nearest/Protector)·Archer(Retreat/HighestThreat/Independent)·Mage(Retreat/HighestThreat/Avenger)·Rogue(Flank/LowestHP/Opportunist)·Healer(Retreat/LowestHP/Assistant). 적=프리셋1(자세=Aggressive → Team1HoldMul=0.5). 플레이어 자세=Balanced(HoldMul=0.85).
> - t=0: 전원 사거리 밖·canAct. Reaction 없음 → BehaviorEvaluator: Warrior 슬롯0(조건0)+역할(Nearest) 후보 2개, 자세 ×1.0 → WeightedPick → CurrentTarget 커밋(RedecideBehavior=false). 사거리 밖 → HoldLine 이동(보호 대상 없음→접근). ✓
> - **자세 관찰(§6.3)**: 적팀(Aggressive, HoldMul 0.5) 원거리 유닛 — Archer는 holdDist=700×0.5=350, Mage=800×0.5=400에서 교전 → 적 백라인이 **앞으로 밀고 들어옴**. 플레이어(Balanced 0.85) 원거리는 595/680에서 교전 → 상대적으로 뒤. 눈에 띄는 전선 차이. Play Mode에서 `_playerStance`를 Defensive(1.0)로 바꾸면 플레이어 원거리가 사거리 끝(700/800)까지 물러나 kiting. (WeightedPick·데미지엔 영향 0 — 위치만.)
> - Archer/Mage(Retreat): 접근하다 사거리(700/800) 진입 → stable zone 유지 원거리 딜. 커밋된 타겟 추격이라 지터 없음(개선 I1). ✓
> - 적이 Warrior 공격(회피해도) → Warrior.LastAttackedBy=적, AttackedRecency=5(E2). 아군 Mage(Avenger): 최근 사망 동료 없음 → 역할 HighestThreat(적 Healer) 커밋. ✓
> - Warrior 사망 → LastKilledBy=적X, KilledRecency=5. Mage 다음 canAct: Avenger 발동(KilledRecency>0) → 적X override + lock(적X가 죽을 때까지, 2026-11-09)(사거리 밖이면 Retreat로 접근). 이후 죽은 Warrior의 KilledRecency는 매 틱 감소해 5초 뒤 Avenger 자연 종료(개선 I6). ✓
> - Healer(Assistant): 최근접 동료 CurrentTarget 추종(focus fire). ✓
> - "wait 사거리 안 이동?" → Retreat만(§11.2). "wait WeightedPick 폭주?" → 커밋으로 공격 주기당 1회(개선 I1). "wait 라운드2 낡은 피격?" → 최근성이 카운트다운이라 음수델타 불가(개선 I4) + 생성자 위생 리셋(결정 D). ✓
> - 종료: 한쪽 전멸 → 그 틱 TeamWiped. ✓

### 15.5 Open Questions — **전부 확정(2026-09-18 사용자)**
- [x] **A**: 전투 자세 데이터 소스 = **정식 `TeamInstructionTable`**(CSV/DTO/게터 신규), 스키마 v2 확장 가능(§6.3). (A2) **+ 메커니즘 정정(2026-09-18, 리뷰어 규명 + 사용자 "실효화")**: 초안의 "Attack utility 균일 곱"은 `WeightedPick` 정규화로 **무효** → **교전거리 레버(`HoldMul`)** 로 전환(§6.3·§10). 자세가 팀 전체 교전 거리를 좌우해 실제로 관찰됨.
- [x] **B**: 세팅 지점 = 플레이어 `MatchController` 디버그 필드(기본 Balanced) + 적 `EnemyPresetTable.EnemyStance` 컬럼(신규)(§4.2·§6.3). (B-1 + B-2=b)
- [x] **C**: Distance 조건 단위 = **미터 ×100**(제곱거리 비교로 sqrt 제거)(§7.3). (C1)
- [x] **D**: 라운드 시작 시 AI 런타임 상태 리셋(HP/위치 제외), sim 생성자가 처리(§11.4). **+ 사용자 개선(2026-09-18)**: 최근성을 절대시각→**카운트다운 타이머**(개선 I4)로 바꿔 음수 델타 버그 구조적 제거 → 리셋은 정확성 필수 아닌 위생용으로 강등.
- [x] **E**: `LastAttackedBy`를 **회피 포함** 갱신(§11.3). (E2)
- [x] **F**: Reaction = 타겟 override만, 이동은 Position이 지배(§11.2). (F1)
- ✅ **G (2026-11-09 사용자)**: Flank 우회 방향 = 고정 우측 → **아군 중심 축 기준 자기 쪽 측면, 라운드당 래치**(§10.3). 진영 편향 수정.
- ✅ **H (2026-11-20 사용자)**: 축 위 동률(`cross == 0`, 단독 Flank) = 두 팀 모두 우측 → **0팀 +1, 1팀 −1**(화면상 같은 쪽, §10.3). 진영 교환 거울 계약(`combat-sim-core.md` §6.8) 보완.

**v2+ 백로그:** 스킬/후퇴 액션 · EnemyCount/EnemyClass 조건 · `PriorityTargetClass`/`InRange` 셀렉터 · 팀 지침 3축 + `TeamInstructionTable` 확장 · ~~30초 전술편집 UI~~(8단계 S6 구현, meta-ui §8.8) · 매니저 override + SaveGame · UtilityScore 인자 강도(design §8.2) · HighestThreat 위협도 점수화 · HoldLine 후방 보호(지형/차단) · Data-driven AI 그래프(Unity Behavior vs 커스텀) · NavMesh + 크로스플랫폼 bit-identical 하드닝.

---

## 구현 상태
- **구현 완료**(implementer Opus) + **리뷰 통과**(reviewer Opus, BLOCKER/HIGH 0). 리뷰어가 **전투 자세 무효** 규명 → 자세를 **교전거리 레버**로 재설계(§6.3·§10, 사용자 "실효화" 결정 2026-09-18). 자세 재구현 델타 진행 중.
- **명세 위치**: `docs/specs/combat-ai.md`
- **마지막 업데이트**: 2026-11-20 (Flank 축 위 동률 = 팀별 방향 — 진영 교환 거울 보완. §10.3/§14 G-3b/§15.5 H. 코드 반영 대상: `HeroAi.ResolveFlankSide`)
- 이전: 2026-11-09 (Flank 우회 방향 위치 기반 + 래치 — 진영 편향 수정. §3.1/§10.1/§10.3/§14 G/§15.5 G. 코드 반영: `HeroAi.FlankMove`/`ResolveFlankSide`, `HeroCombatant.FlankSide`)
- 이전: 2026-09-18 (자세 메커니즘: utility 곱 → 교전거리 `HoldMul`. §5.1/§6.1/§6.3/§10/§11.2/§13/§14/§15 갱신)
