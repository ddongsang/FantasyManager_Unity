# 전투 기준선 재조정 (Combat Baseline) — 구현 명세 [Unity]

> **상태**: §2~§7 구현·검증됨 (2026-11-09). §12 피격 경직 구현·검증됨 (2026-11-10). 남은 일: Ground 스케일(사용자 Editor) + Play Mode 확인. 맨 아래 "구현 상태" 참고.
> **근거**: `docs/design/02-systems/team-tactics.md` Q2 "원인 측정" 1~7차 + 경기 길이·스킬 계수 측정. 실험 코드 = `Assets/_Project/Tests/EditMode/{BaselineCauseExperiment, KitingFixExperiment, MeleeMovementExperiment}.cs` (Explicit), 보고서 = `Logs/cli/*.md`.
> **단계**: MVP (v1). 팀 전술 레버(T1/T2/T5) 프로토타입의 **전제 조건** — 기준선이 기울어 있으면 전술 효과를 잴 수 없다(team-tactics A3·A5).

---

## 0. 범위

### 0.1 왜 하나
현재 기준선에서는 근접 중심 편성이 원거리 중심 편성에 **승률 0%**이고, 모든 경기가 **1라운드 약 20초 만에 전멸**로 끝난다. 그래서 3라운드 구조와 라운드 사이 전술 편집이 실제로는 열리지 않는다. 측정으로 확인한 원인은 다섯 겹이다.

| # | 원인 | 고치는 곳 |
|---|---|---|
| 1 | 공격·스킬 동작 중에도 이동한다(미끄러짐, 원거리 kiting 무비용) | §2 동작 중 정지 |
| 2 | Retreat 후퇴가 전속력이다 | §3 뒷걸음질 |
| 3 | 맵 경계가 sim에 없다 | §4 맵 경계 |
| 4 | Reaction이 1초마다 표적을 갈아타서 근접이 걷기만 한다 | §5 Reaction 고정 |
| 5 | 이속 순서가 테마와 반대이고, 교전 시간(TTK)이 근접 접근 시간에 비해 너무 짧고, 근접의 순수 화력이 사거리 이점을 보상하지 못한다 | §6 데이터 |

### 0.2 ✅ 포함
- sim 규칙 3개(§2~§4), Reaction lock 규칙 변경(§5), 데이터 값 변경(§6), View 1개(§3.3 뒷걸음질 시선).
- 관련 기존 spec 정정 목록(§9).

### 0.3 ❌ 범위 밖
- 팀 전술 레버(T1 강행군, T2 유격, T5 방진 등) — 이 기준선 위에서 별도 spec.
- 스킬 개별 재설계(쿨·위력 동시 상향으로 "한 방" 살리기) — 별도 작업(§10 backlog).
- 뒷걸음질 전용 애니메이션 클립 — §10 backlog.

### 0.4 측정된 기대 효과 (잠정 규칙 전부 + 이 spec의 값, 3라운드, 300판/칸)

| 대전 | 지금 | 이 spec 적용 후 |
|---|---|---|
| 근접 중심 vs 원거리 혼성 — 근접 승률 | 0% | **70%** |
| 근접 중심 vs 궁수만 5 — 근접 승률 | 0% | **31%** |
| 대등 미러 — 1라운드 전멸 비율 | 100% | **0%** (2라운드 약 90%, 3라운드 약 10%) |
| 압도(한 팀 HP·공격 ×1.5) — 1라운드 전멸 비율 | 100% | **97~100%** |
| 대등 미러 — 평균 경기 길이 | 약 25초 | 약 90~105초 |

> 이 숫자는 실험 코드가 **틱 사이에 위치·lock을 덮어써서 흉내 낸** 결과다. 실제 구현 후 같은 실험을 다시 돌려 ±5%p 안인지 확인한다(§8.3).

---

## 1. 아키텍처 & 파일

| 파일 | 변경 |
|---|---|
| `Combat/HeroCombatant.cs` | 필드 `MoveLockRemaining`, `IsBackpedaling` 추가. `TickTimers`·`ResetRoundAiState` 갱신 |
| `Combat/CombatSimulation.cs` | `Attack`에서 이동 잠금 세팅, 이동 단계에서 잠금 확인 + 경계 clamp |
| `Combat/Skills/SkillExecutor.cs` | 스킬 시전 시 이동 잠금 세팅 |
| `Combat/AI/HeroAi.cs` | `HoldAtDistance` 후퇴 분기 감속 + `IsBackpedaling` 세팅 |
| `Combat/AI/HeroRoleEvaluator.cs` | Reaction lock 조건 변경(§5) |
| `Combat/AI/CombatTuning.cs` | 신규 키 4개 해석, `ReactionLockDurationSeconds` 제거 |
| `Match/HeroView.cs` | 뒷걸음질 중 표적을 바라봄(§3.3) |
| `Data/ConstantTable.csv` | 키 추가·삭제(§7) |
| `Data/CharacterTable.csv` | `BaseHP`·`BaseAttack`·`BaseSpeed` 값 변경(§6) |

- 새 asmdef·새 어셈블리 참조 없음. 모두 기존 `Combat` / `Match` / `Data` 안.
- RNG 소비 변화 없음(§2~§5 전부 위치·타이머·표적 고정만). 결정성 유지.

---

## 2. 동작 중 정지 (Move Lock)

**사용자 결정(2026-11-09)**: 공격·스킬 동작 중에는 근접·원거리 모두 이동하지 않는다. 미끄러져 보이는 문제도 함께 고친다.

### 2.1 규칙
```
HeroCombatant:
    public float MoveLockRemaining;   // 초. > 0이면 이번 틱 이동 단계 전체를 건너뜀

Attack(c, target):            // §11.3 기존 흐름의 OnAttackStarted 직전
    ...
    c.MoveLockRemaining = Tuning.ActionMoveLockSeconds      // 0.6 (TODO 잠정; 0.4 → 0.6, 2026-11-10 §13)

SkillExecutor 시전(OnSkillCast 직전, Instant·Projectile 공통):
    c.MoveLockRemaining = Tuning.ActionMoveLockSeconds

Tick 이동 단계(현행 6번):
    if c.MoveLockRemaining > 0: (이동 없음)
    else if c.SkillApproachTarget != null: MoveTowards(...)
    else: HeroAi.ApplyMovement(...)
    ClampToArena(c)                                         // §4, 이동 유무와 무관하게 매 틱
```
- 공격·시전은 이동보다 **먼저** 일어나므로(현행 Tick 순서), 공격한 그 틱의 이동부터 잠긴다.
- `TickTimers`가 다른 카운트다운과 같이 `−dt`. 사망 여부와 무관(기존 패턴).
- `ResetRoundAiState`에서 0으로 리셋.
- 쿨다운 1.0초 중 0.6초만 잠기므로(0.4 → 0.6, 2026-11-10 §13) 공격 사이에는 여전히 움직인다. 원거리는 "쏘고 → 물러나고 → 쏘고"가 되고, 근접은 "치고 → 따라가고"가 된다.
- 잠금 중에도 표적 결정·공격 가능 판정은 그대로 한다(잠금은 이동만 막는다).

### 2.2 측정 근거
- KitingFixExperiment B3(동작 중 정지 단독): 근접 HP 차 +6%p. 뒷걸음질과 함께 +10%p, 근접 접촉 16 → 21%.

---

## 3. 뒷걸음질 (Retreat 후퇴 감속)

**사용자 결정(2026-11-09)**: 물러날 때 공격 속도가 아니라 **이동 속도**가 줄어든다. 뒤돌아 뛰는 게 아니라 적을 보며 뒷걸음질 치는 느낌.

### 3.1 규칙 (`HeroAi.HoldAtDistance`, combat-ai §10.2)
```
HoldAtDistance(c, targetPos, holdDist, step, backoff):
    c.IsBackpedaling = false
    sqrDist = SqrDistance(c.Position, targetPos)
    if sqrDist > holdDist^2:
        c.Position = MoveTowards(c.Position, targetPos, step)
    else if backoff and sqrDist < (holdDist*Hysteresis)^2:
        c.Position = MoveAwayFrom(c.Position, targetPos, step * Tuning.BackpedalSpeedMul)   // 0.6 (TODO 잠정)
        c.IsBackpedaling = true
```
- 후퇴 분기를 쓰는 건 Retreat 역할(`backoff:true`)뿐이라 대상은 궁수·마법사·힐러 기본 역할이다.
- `IsBackpedaling`은 **View 전용 읽기 값**이다. sim 판단에 쓰지 않는다. `ApplyMovement`가 다른 분기로 가거나 이동이 잠긴 틱에는 false로 리셋한다(이동 단계 시작에서 일괄 false → 후퇴 분기에서만 true).

### 3.2 측정 근거
- KitingFixExperiment B4(뒷걸음질 ×0.6 단독): +4%p. 이속 표(§6.3)와 합치면 궁수 실효 후퇴 속도 110 × 0.6 = 66으로, 모든 근접(100 이상)이 따라잡는다.

### 3.3 View — 뒷걸음질 중 시선 (`HeroView`)
```
Update 중 이동 방향 회전 처리:
    if _combatant.IsBackpedaling and CurrentTarget 살아 있음:
        표적을 향해 회전(기존 "정지 시 표적 바라보기"와 같은 RotateTowards)
    else:
        기존대로 이동 방향으로 회전
```
- 애니메이션은 v1에서 기존 Move 클립을 그대로 쓴다. 뒷걸음 전용 클립은 §10 backlog.
- sim 상태를 읽기만 한다(hero-visuals §2 P2 계승).

---

## 4. 맵 경계 (Arena Bounds)

**사용자 결정(2026-11-09)**: 맵 경계는 반드시 있어야 하고, 테스트에서도 항상 켜져 있어야 한다.

### 4.1 규칙
```
ClampToArena(c):
    c.Position = (Clamp(c.Position.X, -Tuning.ArenaHalfX, +Tuning.ArenaHalfX),
                  Clamp(c.Position.Y, -Tuning.ArenaHalfY, +Tuning.ArenaHalfY))
```
- 이동 단계 직후 매 틱, 살아 있는 모든 개체에 적용(§2.1).
- 투사체는 clamp하지 않는다. 표적을 향해 날아가므로 표적이 경계 안이면 투사체도 경계 안이다.
- **좌우 대칭**(±HalfX)이어야 한다. 비대칭 경계는 진영 편향을 만든다(Flank 진영 편향 교훈, combat-ai §10.3).
- 배치 단계(Formation)는 이미 경계 안에 놓는다. 경계 밖 배치는 첫 틱에 clamp된다.

### 4.2 값 — ✅ Q1 대칭 (사용자 결정 2026-11-09)
- sim 경계 X ±1100, Y ±700(측정값 그대로). 월드로는 X[−11, +11], Z[−7, +7](`SimToWorldScale` 0.01).
- match-flow §15.0의 "아레나 월드 범위 X[−10, +11]"은 영웅이 **배치되는 범위**였고, Ground 자체는 이미 대칭이다(`Match.unity` Ground = Plane, 위치 (0,0,0), 스케일 (3,1,2) → 30×20 유닛, X[−15, +15]·Z[−10, +10]).
- 그래서 Ground가 경계보다 넓다. 바닥 한가운데서 보이지 않는 벽에 막혀 보이지 않게, Ground를 경계 + 여유 1유닛으로 줄인다: 스케일 **(2.4, 1, 1.6)** → X[−12, +12]·Z[−8, +8] (사용자 Editor 작업).
- 카메라는 바꾸지 않는다. 관전 카메라(`SpectatorVCam`)는 영웅 무리를 따라 자동으로 잡고, 배치 카메라(`CM_FormationView`)가 보는 플레이어 구역(`Match_PlayerZone_*`, X[−1000, −200])도 그대로다.

---

## 5. Reaction 표적 고정 — 죽을 때까지 (L2)

**사용자 제안·결정(2026-11-09)**: 반응(복수 등)으로 표적을 바꾸면, 그 표적이 죽기 전까지 다른 공격자로 갈아타지 않는다.

### 5.1 규칙 (`HeroRoleEvaluator.GetReactionTarget`, combat-ai §8.3 대체)
```
GetReactionTarget(c, ctx):
    if Reaction ∈ {None, Independent}: return null
    if c.ReactionLockedTarget != null and c.ReactionLockedTarget.IsAlive:
        return c.ReactionLockedTarget                 // ★ 시간 제한 없음 — 죽을 때까지 유지
    t = Find<Reaction>(c, ctx)
    if t == null: return null
    c.ReactionLockedTarget = t
    return t
```
- `ReactionLockRemaining` 필드와 `Reaction_Lock_Duration_Seconds` 키는 **삭제**한다.
- 해제 조건: 고정 표적 사망, 라운드 리셋(`ResetRoundAiState`). 시간 탈출구는 두지 않는다(사용자 결정: "N초 동안 못 닿으면 포기"는 임시방편). 끝내 못 닿는 상황은 §3 뒷걸음질 + §4 경계가 구조적으로 막는다.
- 도발(Taunt)은 기존대로 Reaction보다 먼저다. 도발 중에도 `ReactionLockedTarget`은 유지되고, 도발이 끝나면 다시 그 표적으로 돌아간다.
- 고정이 걸린 동안 `RedecideBehavior`에 따른 행동 재추첨은 일어나지 않는다(Reaction이 먼저 반환되므로). 기존 흐름과 같다.

### 5.2 측정 근거와 대가
- 전사 표적 변경 8.1 → 1.0회/판, 사거리 안 시간 15 → 22%(HP×3 33 → 46%).
- "한 대 때리면 해제"(L1)는 오히려 나빴다(13%) — 한 대 치고 다른 먼 공격자로 다시 걸어간다.
- 반응을 끈 경우(31%)와의 차이는 남는다. 이건 보호자가 "다친 아군을 때린 적" = 대개 먼 후열을 고르는 **역할 선택의 대가**로 본다(버그 아님).

---

## 6. 데이터 값 (`CharacterTable.csv`)

### 6.1 HP 배율 ×6 — 사용자 결정(2026-11-09)
- 목표: 대등한 경기는 2~3라운드에 걸쳐 끝나고, 압도적인 쪽은 1라운드에도 끝낼 수 있다. ×6이 대등 미러 1라운드 전멸 0%, 3라운드 도달 약 10%, 압도 1라운드 종료 97~100%를 만족한다.
- 스킬 계수는 **×1 유지**(사용자 결정 2026-11-09). 스킬 피해 비중 29~38%로 유지되고, 계수를 올리면 교전이 짧아지고 근접이 약해진다.

### 6.2 근접 공격력 ×1.5 — "사거리 세금"
- 근접 클래스(전사·도적) 캐릭터의 `BaseAttack` ×1.5. 근접은 늦게 붙는 대신 붙으면 세다.
- 대안 측정: 원거리 공격력 하향은 힐량도 같이 줄고(힐이 공격력 비례) 라운드가 시간 종료로 늘어났다. 쿨 단축·HP/방어 상향은 효율이 낮았다.

### 6.3 이속 순서 — 사용자 결정(2026-11-09)
"도적 > 전사 = 궁수 > 탱커 > 마법사·힐러".

### 6.4 값 표

| Id | 캐릭터 | 클래스 | BaseHP | BaseAttack | BaseSpeed |
|---|---|---|---|---|---|
| 1 | 오크 전사 그라르 | Warrior | 1000 → **6000** | 80 → **120** | 100 → **110** |
| 2 | 엘프 궁수 리나 | Archer | 800 → **4800** | 90 | 120 → **110** |
| 3 | 인간 마법사 칼 | Mage | 700 → **4200** | 100 | 90 → **85** |
| 4 | 그림자 단검 시인 | Rogue | 600 → **3600** | 95 → **143** | 140 |
| 5 | 빛의 사제 엘렌 | Healer | 750 → **4500** | 60 | 100 → **85** |
| 6 | 강철 수호자 브론 | Warrior | 1100 → **6600** | 70 → **105** | 90 → **100** |
| 7 | 바람 추적자 세라 | Rogue | 650 → **3900** | 85 → **128** | 160 |
| 8 | 서약의 수호사제 이네스 | Healer | 800 → **4800** | 55 | 95 → **85** |

- `BaseAttack`의 .5는 반올림(142.5 → 143, 127.5 → 128). 측정은 실수 ×1.5였다 — 차이는 1% 미만.
- 모든 값은 **TODO 잠정**. 팀 전술 레버 프로토타입 후 다시 볼 수 있다.

### 6.5 적용 방식 — ✅ Q2 안 A (사용자 결정 2026-11-09)
- **안 A (채택)**: CSV 값을 직접 바꾼다(위 표). 카드에 보이는 숫자 = 싸우는 숫자. 숨은 배율이 없다. 지금 스탯은 `CombatantFactory.BuildStats`가 `CharacterData`를 그대로 쓰고 유전 보정이 없어 다른 경로가 없다.
- 안 B: CSV는 두고 `ConstantTable`에 `Combat_Hp_Multiplier`(6), 클래스별 공격 배율을 둔다. 튜닝 손잡이는 하나지만, 표시값과 전투값이 달라지고 UI마다 배율을 곱해야 한다.

---

## 7. ConstantTable 키

| 키 | 상태 | 값 | 용도 |
|---|---|---|---|
| `Combat_Action_MoveLock_Seconds` | **신규** | 0.6 (TODO; 0.4 → 0.6, 2026-11-10 §13) | 공격·스킬 후 이동 잠금(§2) |
| `Combat_Backpedal_SpeedMul` | **신규** | 0.6 (TODO) | Retreat 후퇴 이속 배율(§3) |
| `Combat_Arena_HalfX` | **신규** | 1100 | 경계 X 반폭(§4, ❗Q1) |
| `Combat_Arena_HalfY` | **신규** | 700 | 경계 Y 반폭(§4) |
| `Reaction_Lock_Duration_Seconds` | **삭제** | — | §5로 대체 |

- 신규 키 = CSV 추가 + **CSV→JSON 재임포트**(batchmode `CsvToJsonImporter.ConvertAll`). 미임포트 시 코드 fallback(위 값).

---

## 8. 테스트 계획 (EditMode)

### 8.1 신규 단위 테스트
| 테스트 | 확인 |
|---|---|
| `MoveLock_AfterAttack_NoMovementForLockDuration` | 공격 틱부터 잠금 시간(0.6초, 18틱; 2026-11-10 §13 이전 0.4초/12틱) 위치 불변, 이후 이동 재개 |
| `MoveLock_AfterSkillCast_NoMovement` | 스킬 시전도 같은 잠금 |
| `MoveLock_DoesNotBlockAttackOrTargeting` | 잠금 중에도 표적 결정·다음 공격 판정 정상 |
| `MoveLock_ResetAtRoundStart` | `ResetRoundAiState` 후 0 |
| `Backpedal_RetreatBackoff_UsesReducedSpeed` | 후퇴 거리 = step × 0.6, `IsBackpedaling` true |
| `Backpedal_Approach_FullSpeedAndFlagFalse` | 접근은 감속 없음, 플래그 false |
| `ArenaBounds_ClampsEveryTick` | 경계 밖으로 밀리는 이동이 경계에서 멈춤(X·Y 양쪽 끝) |
| `ArenaBounds_Symmetric` | 거울 배치에서 양 팀 clamp 결과가 대칭 |
| `ReactionLock_HoldsUntilTargetDies` | 1초를 훨씬 넘겨도 다른 공격자로 안 바뀜, 표적 사망 후 재평가 |
| `ReactionLock_ClearedAtRoundStart` | 라운드 리셋 후 null |
| `ReactionLock_TauntOverridesThenReturns` | 도발 중 도발자, 끝나면 고정 표적 복귀 |

### 8.2 기존 테스트 영향 (구현 시 갱신)
- Reaction 1초 lock을 전제한 테스트 → §5 규칙으로 갱신.
- `CharacterTable` 실제 값(HP 1000 등)을 단정하는 테스트 → 새 값으로 갱신.
- 실제 데이터로 끝까지 돌려 결과(승패·HP·틱 수)를 고정해 둔 결정성 골든 테스트가 있으면 → 값 재생성. **결정성 자체**(같은 시드 = 같은 결과)를 확인하는 테스트는 그대로 통과해야 한다.

### 8.3 기준선 확인 (Explicit, CI 아님)
- 구현 후 실험 코드의 흉내(틱 사이 덮어쓰기)를 끄고 같은 대전을 다시 돌린다. §0.4 표와 ±5%p 안이면 통과. 벗어나면 흉내와 실제 구현의 차이를 찾는다.

---

## 9. 기존 spec 정정 목록 (구현과 같은 턴에 반영)

| spec | 위치 | 정정 |
|---|---|---|
| `combat-ai.md` | §8.3 | 1초 lock → "죽을 때까지 고정"(§5) |
| `combat-ai.md` | §10.2 / §10.4 | 후퇴 분기 감속 + `IsBackpedaling`(§3) |
| `combat-ai.md` | §11.2 | 이동 단계: 잠금 확인 + 경계 clamp(§2, §4) |
| `combat-ai.md` | §11.4 | 리셋 목록: `MoveLockRemaining` 추가, `ReactionLockRemaining` 삭제 |
| `combat-ai.md` | §13 | 키 표(§7) |
| `combat-sim-core.md` | 이동·위치 관련 문단 | 경계 clamp 언급 |
| `match-flow.md` | §15.0 아레나 범위, §15.1 Ground 스케일 | 경계 X[−11, +11]·Z[−7, +7], Ground 스케일 (2.4, 1, 1.6) |
| `hero-visuals.md` | §6.5 (이동 회전) | 뒷걸음질 중 표적 바라보기(§3.3) |

---

## 10. v2 backlog
- ⏸ **뒷걸음질 전용 애니메이션 클립** — v1은 Move 클립 + 표적 바라보기. 결정 시점: 캐릭터 애니메이션 세트 정비 때.
- ⏸ **스킬 "한 방" 재설계** — HP ×6에서 스킬 1타가 최대 HP의 2~3%로 작아졌다. 개별 스킬을 쿨·위력 동시 상향(시간당 피해 유지)으로 다듬는 안. 결정 시점: 팀 전술 레버 프로토타입 이후.
- ⏸ **비 Retreat 역할의 후퇴** — 지금 후퇴는 Retreat만. 팀 전술(T2 유격 등)이 후퇴를 쓰면 같은 감속 규칙을 적용.
- ⏸ **v2 NavMesh** — 경계 clamp는 NavMesh 영역 경계로 대체. 결정성 계약 유지 필요.

---

## 11. Spec Writing Checklist

### 11.1 라이프사이클
- 새 상태 2개(`MoveLockRemaining`, `IsBackpedaling`)는 `HeroCombatant` 필드. 라운드마다 생성되는 `CombatSimulation`이 `ResetRoundAiState`로 리셋한다. 씬 경계를 넘지 않는다.
- `ReactionLockedTarget`은 기존 그대로 라운드 리셋에서 null.
- 경계 값은 `CombatTuning`(매치 조립 시 1회 해석, 기존 경로)으로 들어온다.

### 11.2 이벤트 인벤토리
- 새 이벤트 없음. `ISimObserver`·`ISkillObserver` 시그니처 불변.
- 이동 잠금은 `Attack`(기본 공격)과 `SkillExecutor` 시전의 **모든 경로**에서 세팅된다. 기본 공격 경로는 하나(`Attack`), 스킬은 Instant·Projectile 두 분기 — 둘 다 `OnSkillCast` 직전에서 세팅.
- 디버그 "라운드 즉시 종료"(`DebugEndRound`)는 이동과 무관 — 영향 없음.

### 11.3 통신 패턴
- sim → View: `IsBackpedaling`을 `HeroView`가 매 프레임 폴링(기존 위치·HP 폴링과 같은 방식). 쓰기는 sim만.
- 데이터 → sim: CSV → JSON → `CombatTuning` / `CharacterData` (기존 경로).

### 11.4 Mental Simulation
> 근접 중심(그라르·브론·시인·세라·이네스) vs 원거리 혼성(브론·리나·칼·리나·엘렌), 1라운드.
1. 시작. 시인·세라(140/160)가 먼저 달려 나간다. 그라르(110)·브론(100)이 뒤따른다.
2. 리나(110)는 사거리 700 안에 적이 들어오자 쏜다 → 0.6초 정지(2026-11-10 §13, 이전 0.4초) → 다시 거리 조절. 시인이 다가오자 뒷걸음질(66)로 물러나며 시인을 바라본다(§3.3).
3. 시인이 리나를 따라잡아(140 > 66) 붙는다. 리나는 경계(X +1100)에 몰려 더 못 물러난다(§4).
4. 칼이 이네스를 때린다. 그라르(Protector)가 반응해 칼로 표적을 고정하고, 칼이 죽을 때까지 칼만 쫓는다(§5). 그 사이 리나가 시인을 때려도 그라르는 갈아타지 않는다.
5. HP ×6이라 1라운드 60초가 시간 종료로 끝난다. HP가 이월된 채 라운드 사이 전술 편집이 열린다.
6. 2라운드에 앞선 쪽이 마무리한다.
- 막힌 곳 없음. 단, 4번에서 "그라르가 칼을 쫓는 동안 맞는 피해"는 보호자를 고른 대가로 남는다(§5.2).

### 11.5 Open Questions
**이번 단계 막힘: 없음**

- ✅ **Q1 경계** — 대칭 ±1100 / ±700, Ground 스케일 (2.4, 1, 1.6)으로 축소(사용자 결정 2026-11-09, Editor 작업은 사용자). §4.2.
- ✅ **Q2 데이터 적용 방식** — CSV 직접 수정(사용자 결정 2026-11-09). §6.5.
- ⏸ **Q3 잠정 수치 재조정** — 이동 잠금(0.6초, §13에서 0.4 → 0.6), 뒷걸음질 ×0.6, 근접 공격력 ×1.5, 이속 표. Play Mode 확인(2026-11-24): 어색함 없음 → 현재 값 유지. 다만 전투가 느려 박진감이 약하다는 피드백이 있어, 다시 볼 시점 = 전투 박진감 과제(속도·타격감)에서 전체 속도를 손볼 때.
- ✅ HP 배율 ×6, 스킬 계수 ×1, 복수 고정 L2, 이속 순서, 동작 중 정지, 뒷걸음질(이속 감소), 맵 경계 필수 — 사용자 결정 2026-11-09.

---

## 12. 피격 경직 (Hit Stun) — 추가 (2026-11-10)

> **상태**: 구현·검증됨 (2026-11-10) — EditMode 전체 통과(골든 재캡처 포함), §12.6 재측정 통과. Play Mode 확인 완료(2026-11-24, Q6 ✅). 맨 아래 "구현 상태" 참고.
> **계기**: Play Mode 확인(2026-11-10)에서 "맞을 때 피격 모션이 나오면서 이동해서 미끄러져 보인다"(사용자). 잠깐 멈추는 경직이 가장 자연스럽다는 사용자 판단으로 측정 후 결정.

### 12.1 규칙 (sim)
```
HeroCombatant:
    public float HitStunRemaining;   // 초. > 0이면 이동 단계 전체를 건너뜀(§2 이동 잠금과 같은 자리에서 OR)
    public int   HitStunSerial;      // 경직이 새로 걸리거나 다시 시작될 때마다 +1 (View 전용 읽기 값)
    public float HitStunDuration;    // 마지막으로 (재)시작된 경직의 길이 (View 전용 읽기 값)

ApplyHitStun(target, attacker):      // 피해가 실제로 들어간 피격에서만 호출
    dur = attacker.Stats.ProjectileSpeed > 0 ? Tuning.HitStunRangedSeconds   // 0.1 (TODO 잠정)
                                             : Tuning.HitStunMeleeSeconds    // 0.25 (TODO 잠정)
    if dur > target.HitStunRemaining:          // 다시 시작(갱신). 남은 시간보다 짧은 경직은 무시 — 줄어들지도, 쌓이지도 않음
        target.HitStunRemaining = dur
        target.HitStunDuration  = dur
        target.HitStunSerial++
```
- **근접/원거리 구분 = 공격자**: 공격자의 `ProjectileSpeed`가 0이면 근접(지금은 전사·도적), 아니면 원거리. 평타·스킬 공통 — 스킬 피격도 그 스킬을 쓴 영웅 기준.
- **경직이 걸리는 피격**: 평타 명중(`ApplyHit`), 스킬 Damage 효과 명중. 
- **경직이 안 걸리는 경우**: 회피, 보호막이 피해를 전부 흡수한 피격(View도 이때 피격 모션을 안 낸다 — hero-visuals §6.7 "흡수"와 일치), DoT 틱, 헛방(투사체 도착 전 표적 사망), 이미 죽은 표적, 그 피격으로 죽은 표적(죽으면 이동하지 않으므로 sim 결과 동일 — 시체에 피격 모션 요청을 안 보내려는 것).
- **틱 수**: 경직은 그 영웅의 이동 단계 **뒤에** 줄어든다(`TickHitStun`, `TickTimers` 아님). 그래서 처리 순서와 관계없이 d초 경직 = 이동 단계 올림(d ÷ dt)회 차단(30Hz에서 0.25 → 8틱, 0.1 → 3틱). 처음 구현은 `TickTimers`에서 줄여 한 틱 짧았다(0.1초가 2틱) — 리뷰 2026-11-10 정정.
- **같은 틱 두 번 피격**: 표적이 처리 순서상 두 공격자 사이에 있으면 두 번째 피격 시점에 남은 시간이 이미 한 틱 줄어 있어 재시작될 수 있다(결정적, 처리 순서 = 이속 내림차순 → 같은 속도는 combat-sim-core §6.8). 허용.
- **경직은 이동만 막는다.** 표적 결정·평타·스킬 시전은 그대로 한다(§2 이동 잠금과 같은 성격).
- `TickTimers`에서 `−dt`(사망 무관, 기존 패턴). `ResetRoundAiState`에서 `HitStunRemaining = 0`(Serial·Duration은 View 비교용이라 리셋하지 않는다).
- RNG 소비 없음. 결정성 유지.

### 12.2 표시 규칙 (View)
- **피격 모션은 경직이 (재)시작될 때마다 처음부터 다시 재생한다**(사용자 결정 2026-11-10). `HeroView`가 매 프레임 `HitStunSerial`을 폴링하고, 값이 바뀌면 `HeroModel`에 피격 모션을 요청한다.
  - 지금의 `OnAttackResolved` → `PlayHit` 경로는 **틴트 플래시만** 남긴다(모션 트리거 제거). 모션의 단일 출처 = 경직 Serial.
  - hero-visuals §6.7의 `HitReactMinInterval`(0.3초 떨림 방지)은 **경직 모션에는 적용하지 않는다** — 경직이 다시 걸렸는데 모션이 안 나오면 "멈췄는데 피격 모션 없음"이 된다. 공격 중 skip 규칙과 사망 skip은 유지(공격 모션을 끊지 않는다. 그 동안은 §2 이동 잠금으로 어차피 서 있다).
- **피격 모션 길이 = 경직 길이**: 모션이 경직보다 길면 경직이 끝나고 이동이 다시 시작될 때 미끄러져 보인다. `HeroModel`은 `HitStunDuration`에 맞춰 Hit 상태 재생 속도를 올리거나(클립 길이 ÷ 경직 길이), 경직이 끝나는 순간 이동 중이면 이동 모션으로 즉시 넘긴다. 어느 쪽이든 "경직이 끝났는데 피격 모션이 남아 있는 프레임"이 없어야 한다. 구체 방식은 구현 시 Animator 구조를 보고 정한다(⏸ Q5).
- 회피 모션(Dodge)은 지금 규칙 그대로(경직 없음, 연출만).

### 12.3 측정 근거 (`MeleeMovementExperiment.RunHitStun` → `Logs/cli/hit-stun.md`, 실제 구현 위에 경직만 흉내, 300판/칸)

| 경직 규칙 | 근접 vs 원거리 혼성 | 근접 vs 궁수만 5 |
|---|---|---|
| 없음 (현재) | 67% | 32% |
| 모든 피격 0.15초 | 59% | 20% |
| 모든 피격 0.3초 | 37% | 7% |
| 근접 공격만 0.3초 | 69% | 38% |
| 원거리 0.15초 / 근접 0.25초 | 53% | 21% |
| **원거리 0.1초 / 근접 0.25초, 갱신 (채택)** | **58%** | **31%** |
| 원거리 0.1초 / 근접 0.25초, 갱신 없음 | 63% | 27% |

- 원거리 피격 경직은 다가가는 근접을 계속 세워서 근접에게 불리하다. 0.1초로 줄이면 두 대전 모두 목표 20~80% 안에 든다.
- 갱신 / 갱신 없음 차이는 300판 오차(±6%p) 안이고 방향도 엇갈린다 — 균형상 같다. 갱신 + 모션 재재생이 보기에 더 자연스럽다는 사용자 판단으로 갱신 채택.
- 대등 미러 50%, 끝나는 라운드(2라운드 89~95%), 압도 1라운드 종료(93~95%) 모두 거의 그대로.
- 흉내는 "회피 아닌 피격 = 경직"이었다(보호막 전부 흡수도 포함). §12.1의 흡수 제외는 보호막 비중이 작아(흡수 = 전체 피해의 0~8%) 영향이 작을 것으로 본다 — 구현 후 재측정으로 확인(§12.6).

### 12.4 ConstantTable 키 (추가)

| 키 | 상태 | 값 | 용도 |
|---|---|---|---|
| `Combat_HitStun_Melee_Seconds` | **신규** | 0.25 (TODO) | 근접 공격에 맞은 경직 |
| `Combat_HitStun_Ranged_Seconds` | **신규** | 0.1 (TODO) | 원거리 공격에 맞은 경직 |

### 12.5 테스트 (EditMode)
| 테스트 | 확인 |
|---|---|
| `HitStun_MeleeHit_StopsMovementFor025` | 근접 평타 명중 후 0.25초 위치 불변, 이후 이동 재개 |
| `HitStun_RangedHit_StopsMovementFor01` | 원거리 투사체 도착 틱부터 0.1초 |
| `HitStun_SkillDamage_UsesCasterKind` | 스킬 Damage 명중도 시전자 기준 길이 |
| `HitStun_Evade_NoStun` / `HitStun_FullyAbsorbed_NoStun` / `HitStun_Dot_NoStun` | 경직 없음, Serial 불변 |
| `HitStun_LongerRestarts_ShorterIgnored` | 남은 시간보다 긴 경직은 재시작(Serial +1), 짧은 경직은 무시(Serial 불변) |
| `HitStun_DoesNotBlockAttackOrTargeting` | 경직 중에도 평타·표적 결정 정상 |
| `HitStun_ResetAtRoundStart` | 리셋 후 `HitStunRemaining` 0 |
| `HeroView`(PlayMode 아님, 로직만 분리 가능하면) | Serial 변화 시 모션 요청 1회, 변화 없으면 요청 없음 |
- 골든(`MeleeGoldenTests`·`SkillGoldenTests`)은 이동이 바뀌므로 다시 캡처한다(§8.2와 같은 절차).

### 12.6 재측정
- 구현 후 `RunBaselineCheck`에 같은 대전을 다시 돌려 위 채택 행(58% / 31%)과 ±6%p 안인지 확인. 미러·압도 행도 §0.4와 비교.

### 12.7 기존 spec 정정 (구현과 같은 턴)
| spec | 위치 | 정정 |
|---|---|---|
| `combat-ai.md` | §11.2 이동 단계 / §11.4 리셋 / §13 키 | 경직 확인, `HitStunRemaining` 리셋, 키 2개 |
| `combat-projectile.md` | `ApplyHit` 문단 | 명중 시 경직 |
| `skills.md` | Damage 효과 적용 문단 | 명중 시 경직(시전자 기준) |
| `hero-visuals.md` | §6.7 피격 | 모션 출처 = 경직 Serial, 경직 모션엔 MinInterval 미적용, 모션 길이 = 경직 길이 |

### 12.8 Mental Simulation
> 세라(도적, 160)가 리나(궁수)에게 달려간다. 리나 둘이 세라를 쏜다.
1. 화살 도착 → 세라 경직 0.1초(Serial +1) → 세라가 짧게 움찔하며 멈춘다(모션 0.1초에 맞춤).
2. 0.1초 뒤 다시 달린다. 다음 화살이 0.3초 뒤 도착 → 다시 움찔. 화살이 동시에 두 발이면 같은 틱에 두 번 호출되지만 두 번째는 남은 시간(0.1)보다 길지 않아 무시 → 모션 한 번.
3. 세라가 붙어 리나를 친다 → 리나 경직 0.25초 → 리나는 피격 모션을 끝까지 보이고 그 동안 뒷걸음질 못 한다. 세라는 공격 후 0.6초 이동 잠금이라 둘 다 서서 주고받는다.
4. 리나가 세라를 다시 쏘면(근접 거리에서도 원거리 공격) 세라 경직 0.1초 — 세라는 이미 이동 잠금이라 위치 변화 없음, 모션만 움찔(공격 모션 중이면 skip).
- 막힌 곳: 2번에서 화살이 0.1초 간격보다 촘촘히 오면(궁수 5명 집중) 세라가 계속 움찔하며 거의 못 움직일 수 있다. 측정상 궁수만 5 상대 31%로 범위 안이라 허용. 체감이 나쁘면 ⏸ Q6.

### 12.9 Open Questions
**이번 단계 막힘: 없음** (아래 ⏸는 구현·Play Mode 중 결정)
- ✅ 원거리 0.1초 / 근접 0.25초, 갱신 + 모션 재재생 — 사용자 결정 2026-11-10.
- ✅ 보호막 전부 흡수 = 경직 없음 — View의 "흡수" 처리와 맞추려는 제안(측정 영향 작음). 다르게 원하시면 검토 때 지적.
- ✅ **Q5 모션 길이 맞추는 방식** — **경직 종료 후 이동 모션으로 즉시 전환** (구현 결정 2026-11-10). AC_Hero(`HeroAnimatorBuilder` 생성)에 Hit 상태 속도 파라미터가 없어 코드만으로는 상태별 재생 속도를 바꿀 수 없다(`Animator.speed`는 전체 배속이라 배속 기능과 충돌). 그래서 `HeroModel`이 경직 시간(시각 시계, 배속 반영)이 지난 뒤 영웅이 다시 걷는데 Animator가 아직 Hit이면 `CrossFadeInFixedTime(Move, 0.1s)`로 넘긴다. 서 있는 영웅은 Hit 클립을 끝까지 보인다(위치가 안 변하니 미끄러짐 없음). 0.1초 경직은 "Hit 첫 0.1초 + Move로 블렌드"가 된다 — Play Mode에서 움찔이 약해 보이면 대안: `HeroAnimatorBuilder`에 float 파라미터 `HitSpeed` + Hit 상태 `speedParameterActive` 추가 후 메뉴 재실행(사용자 Editor), `HeroModel`이 `클립 길이 ÷ 경직 길이`를 세팅.
- ✅ **"흡수" 판정** — `hpLost <= 0 && absorbed > 0`(`FloatingTextRules.DecideDamage`의 Absorb 조건과 같음). 그 타격으로 죽은 경우도 경직·Serial 없음(시체는 움직이지 않고 모션 요청도 불필요 — sim 결과 영향 없음).
- ✅ **Q6 집중 사격 연속 움찔** — Play Mode 확인(2026-11-24): 궁수 여럿에게 맞아도 못 움직이는 경우가 없다. 경직 면역 규칙은 추가하지 않는다.

---

## 13. 공격 모션 맞춤 + 이동 잠금 0.6초 — 추가 (2026-11-10, 초안)

> **상태**: 구현됨(검증 대기, 2026-11-10). 구현 메모: 평타 상태 식별은 상태 이름 해시(`Attack`/`Attack2`, 스킬 상태와 태그 공유), Hit 클립 길이는 컨트롤러 `animationClips`에서 클립 이름 `Hit_A`로 1회 조회. 설정은 `AttackMotionSettings`(Match, 정적) ↔ `DebugMatch` Inspector. 애니메이터 재생성 필요(`Build Hero Animators`).
> **계기**: Play Mode 확인(2026-11-10, 사용자) — (1) 공격 중에도 미끄러지는 느낌, (2) 근접에게 맞을 때 나도 공격 중이라 피격 모션이 잘 안 보임.

### 13.1 원인
- 이동 잠금(§2)은 0.4초인데 평타 모션은 그보다 길다(30fps 기준): 전사 1.0~1.07초, 도적 1.17~1.6초, 궁수 1.33초, 마법사 0.93초, 힐러 0.67~0.93초. 피격 모션(Hit_A)은 0.67초. 평타 쿨다운은 1.0초.
- 잠금이 풀린 뒤에도 공격 모션이 0.6~1.2초 더 재생되면서 sim은 이동 → **미끄러짐**.
- hero-visuals §6.7은 공격 모션 중 피격 모션을 건너뛴다. 공격 모션이 쿨다운 대부분을 차지해서, 근접끼리 붙으면 피격 모션이 나올 틈이 거의 없다.

### 13.2 이동 잠금 0.6초 — 사용자 결정 (2026-11-10)
- `Combat_Action_MoveLock_Seconds` 0.4 → **0.6** (CSV + `CombatTuning` 기본값). 0.6초 = 18틱.
- 측정(`MeleeMovementExperiment.RunMoveLockLength` → `Logs/cli/move-lock.md`, 실제 구현 + 피격 경직, 300판/칸):

| 이동 잠금 | 근접 vs 원거리 혼성 | 근접 vs 궁수만 5 |
|---|---|---|
| 0.4초 (이전) | 59% | 27% |
| **0.6초 (채택)** | **67%** | **41%** |
| 0.8초 | 79% | 59% |
| 1.0초 | 95% | 89% |

- 대등 미러(50%, 2라운드 위주)와 압도 1라운드 종료(93~100%)는 잠금 길이와 무관하게 거의 같다.
- 1.0초면 원거리가 쏜 뒤 거의 못 움직여 거리 벌리기가 사라진다(근접 95%). 0.6초는 두 대전 모두 목표 범위 가운데 쪽.

### 13.3 공격 모션 맞춤 — B(빠르게) / C(걷기로 넘기기) 비교 장치
0.6초도 모션보다 짧으므로 남는 꼬리를 표시 쪽에서 처리한다. 어느 방식이 자연스러운지는 Play Mode에서 눈으로 고른다 — 그래서 **바꿔 가며 볼 수 있는 설정**으로 만든다. 전부 View 전용, sim·균형 영향 없음.

**설정 (`AttackMotionSettings`, Match 어셈블리의 정적 설정 + `DebugMatch` Inspector에서 Play 중 변경)**

| 항목 | 기본값 (TODO 잠정) | 의미 |
|---|---|---|
| `Mode` | `CutToMove` | `None` / `SpeedUp`(B) / `CutToMove`(C) / `SpeedUpAndCut`(B+C) |
| `AttackSpeedMul` | 1.3 | B: 평타 공격 상태 재생 배속 |
| `CutBlendSeconds` | 0.15 | C: 공격 → 걷기 블렌드 시간 |
| `AttackProtectFraction` | 0.45 | 공격 모션의 이 비율까지는 피격이 끊지 못함(§13.4) |
| `HitSpeedMax` | 2.0 | 피격 모션 최대 배속(§13.5) |

- `DebugMatch`는 `OnValidate`와 Play 중 값 변경 시 정적 설정에 써 넣는다. `HeroModel`은 매번 정적 설정을 읽는다(할당 없음). 스킬 시전 모션(SkillGenetic/SkillClass)은 대상 아님 — 평타 `Attack`/`Attack2`만.
- **B (SpeedUp)**: `HeroAnimatorBuilder`가 float 파라미터 `AttackSpeed`(기본 1)를 추가하고 `Attack`·`Attack2` 상태의 speed multiplier로 연결. `HeroModel.PlayAttack`이 트리거 직전 `AttackSpeed = Mode에 B 포함 ? AttackSpeedMul : 1`. 매치 배속(`Animator.speed`)과 곱해진다.
- **C (CutToMove)**: 평타 모션 재생 중 영웅이 다시 걷기 시작하면(`_moving` true, 즉 sim 이동 잠금이 풀림) `CrossFadeInFixedTime(Move, CutBlendSeconds)`. 서 있으면 모션을 끝까지 둔다. 경직 끝 전환(§12.2)과 같은 구조로, 공격 트리거 직후 보호(`_attackGuardUntil`) 안에서는 하지 않는다. Animator가 전환 중이면 **다음 상태**로 판단한다 — 공격 꼬리에서 피격·회피·스킬로 넘어가는 중이면 걷기 전환을 하지 않고 대기를 푼다(전환 중 현재 상태는 아직 Attack으로 읽히므로, 리뷰 2026-11-10). 정적 설정은 Play 진입 시(`SubsystemRegistration`) 기본값으로 리셋한 뒤 DebugMatch가 Inspector 값을 다시 넣는다(도메인 리로드 끔 대비).
- **B+C**: 빠르게 재생하고, 그래도 남는 꼬리는 C로 넘긴다.
- **Animator 재생성 필요**: B의 파라미터는 빌더 코드로 들어가므로 구현 후 Editor에서 `FantasyManager/Art/Build Hero Animators` 메뉴를 한 번 실행해야 한다(사용자). 재생성 전에도 C·`None`은 동작하고, B는 파라미터가 없으면 무시(배속 1).

### 13.4 피격이 공격 마무리를 끊을 수 있게
- hero-visuals §6.7의 "공격 중이면 피격 모션 skip"을 좁힌다: 평타 공격 상태의 `normalizedTime < AttackProtectFraction`(0.45, 대략 공격이 맞는 순간까지)일 때만 skip. 그 뒤 마무리 구간에 경직이 걸리면 피격 모션이 공격 모션을 끊는다.
- 공격 트리거 직후 보호(`_attackReactGuard` 0.2초, Animator가 아직 Attack에 들어가기 전)는 유지.
- 스킬 시전 모션은 지금처럼 전부 보호(끊지 않음).
- Dodge도 같은 규칙.

### 13.5 피격 모션 배속 (§12.2 ⏸Q5 보강)
- 빌더가 float 파라미터 `HitSpeed`(기본 1)를 추가해 `Hit` 상태 speed multiplier로 연결.
- `PlayStunHit(duration)`: `HitSpeed = Clamp(Hit 클립 길이 ÷ duration, 1, HitSpeedMax)`. 클립 길이는 컨트롤러의 `animationClips`에서 Hit 상태 모션을 처음 한 번 찾아 캐시.
- 근접 경직 0.25초 → 0.67 ÷ 0.25 = 2.7 → 2.0배(0.33초)로 재생, 남는 0.08초는 §12.2 전환으로 처리. 원거리 0.1초 → 2.0배로 시작해 0.1초 뒤 전환(움찔).
- 파라미터가 없으면(재생성 전) 무시.

### 13.6 테스트
- sim: `CombatBaselineTests`의 잠금 틱 수는 tuning에서 계산하므로 그대로. 기본값 변경 확인 1건(`CombatTuning` 기본 0.6).
- 골든(`MeleeGoldenTests`·`SkillGoldenTests`) 재캡처(잠금 0.6으로 이동이 바뀜). 절차는 §8.2와 같음.
- View(EditMode, `now` 오버로드 방식 — 기존 `HeroModelTests` 패턴): Mode별 `AttackSpeed` 값, 보호 비율 전/후 피격 허용, `HitSpeed` clamp 계산(순수 함수로 분리).
- 재측정: `RunBaselineCheck` 기대치를 67% / 41%로 갱신해 ±6%p 확인.

### 13.7 기존 spec 정정 (구현과 같은 턴)
| spec | 위치 | 정정 |
|---|---|---|
| `combat-baseline.md` | §2 / §7 | 0.4 → 0.6 |
| `combat-ai.md` | §13 키 표 | 0.4 → 0.6 |
| `hero-visuals.md` | §6.6 공격, §6.7 피격 | B/C 설정, 보호 비율, 피격 배속 |

### 13.8 Mental Simulation
> 그라르(전사)가 리나(궁수)에게 붙어 내려찍기(1.07초 모션)를 한다. Mode = CutToMove.
1. 평타 → sim 이동 잠금 0.6초. 모션 재생. 0.48초(0.45 비율)쯤 내려찍는 순간.
2. 리나가 그 사이 그라르를 쏜다 → 그라르 경직 0.1초. 모션 0.3초 지점이면 보호 구간이라 피격 모션 skip(틴트만). 0.6초 지점이었다면 피격 모션이 마무리를 끊고 2배속으로 움찔.
3. 0.6초 뒤 잠금 해제. 리나가 뒷걸음질 → 그라르가 따라 걷기 시작 → 공격 모션 꼬리를 0.15초 블렌드로 걷기로 넘긴다(미끄러짐 없음).
4. Mode = SpeedUpAndCut이면 1단계 모션이 1.3배(0.82초)로 짧아지고, 0.6초 뒤 남은 0.22초만 블렌드로 넘긴다.
- 막힌 곳 없음. 2단계의 "보호 구간 피격 skip"은 의도(공격 동작이 맞는 순간까지는 끊지 않음).

### 13.9 Open Questions
**이번 단계 막힘: 없음**
- ✅ 이동 잠금 0.6초 — 사용자 결정 2026-11-10.
- ✅ **Q7 공격 모션 모드** — **C(CutToMove)** 확정(사용자 결정 2026-11-10: "B는 모션 길이에 따라 애매한 순간이 나온다"). 기본값 `CutToMove` 그대로. B(`SpeedUp`) 코드와 `AttackSpeed` 파라미터는 DebugMatch 튜닝 옵션으로만 남긴다(기본 미사용). 블렌드 0.15초·보호 비율 0.45는 잠정값 유지.
- ⏸ **Q8 보호 비율을 모션별로** — 모션마다 맞는 순간이 다르다(도적 찌르기 1.6초 등). v1은 공통 0.45. 결정 시점: Play Mode에서 어색한 모션이 보이면.

---

## 구현 상태
- 2026-11-10 §13 공격 모션 맞춤 + 이동 잠금 0.6초 구현(검증 대기): `Combat_Action_MoveLock_Seconds` 0.4 → 0.6(CSV + `CombatTuning` 기본값), `AttackMotionSettings`(Mode/배속/블렌드/보호 비율/HitSpeedMax + 순수 계산 함수) + `DebugMatch` 미러 필드, `HeroAnimatorBuilder`에 `AttackSpeed`/`HitSpeed` float + 상태 speed 파라미터, `HeroModel`(PlayAttack 배속, 걷기 시작 시 평타→Move 컷, 보호 비율 `BlocksReaction`, `PlayStunHit` HitSpeed). 테스트: `HeroModelTests` §13 6건, `HeroAnimatorBuilderTests` 계약 확장, `CombatBaselineTests` 잠금 틱 18. 골든 4건 Placeholder로 되돌림(이전 값은 주석), `RunBaselineCheck` 기대 67%/41%. 남은 일: CSV→JSON 재임포트, `Build Hero Animators` 메뉴 재실행(사용자 Editor), EditMode 실행 + 골든 재캡처, `RunBaselineCheck` 재측정, Play Mode 모드 비교(Q7).
- 2026-11-09 구현 완료(§2~§7 코드·데이터, §8.1 테스트 `CombatBaselineTests` + `HeroAiMovementTests` Backpedal_* + `HeroRoleEvaluatorTests.ReactionLock_HoldsUntilTargetDies`, §9 spec 정정). 검증(2026-11-09): CSV→JSON 재임포트 완료. EditMode 1022 통과 + 골든 4건(`MeleeGoldenTests`·`SkillGoldenTests`) 재캡처 후 통과. §8.3 재측정(`MeleeMovementExperiment.RunBaselineCheck` → `Logs/cli/baseline-check.md`, 흉내 없이 실제 구현): 근접 vs 원거리 혼성 67%(기대 70), 근접 vs 궁수만 5 32%(31), 원거리 미러 1R/2R/3R 0/91/9%(0/89/11), 근접 미러 0/92/8%(0/90/10), 압도 1라운드 종료 96/99%(97/100) — 전부 ±5%p 안. 남은 일: Match.unity Ground 스케일 (2.4, 1, 1.6)(사용자 Editor), Play Mode 확인(사용자).
- 2026-11-10 §12 피격 경직 구현(검증 대기): sim — `HeroCombatant.HitStunRemaining/Serial/Duration`, `CombatSimulation.ApplyHitStunIfLanded/ApplyHitStun`(평타 `ApplyHit` + `SkillExecutor` Damage 부품에서 호출), 이동 단계 게이트 `MoveLock || HitStun`, `CombatTuning` 키 2개 + `ConstantTable.csv` 2행. View — `HeroView`가 `HitStunWatcher`로 Serial 폴링 → `HeroModel.PlayStunHit`(MinInterval 미적용, 경직 후 걸으면 Move로 전환 — Q5), `ShowHit`의 Hit 트리거 제거. 테스트 — `HitStunTests`(§12.5 sim 전부 + 부분 흡수·사망 타격), `HeroModelTests`에 StunHit 2건 + `HitStunWatcher` 1건. 골든 4건(`MeleeGoldenTests`·`SkillGoldenTests`)은 Placeholder로 되돌림(이전 값은 주석) — 첫 batchmode 실행 결과로 재캡처. 남은 일: CSV→JSON 재임포트, EditMode 실행 + 골든 재캡처, §12.6 재측정(`RunBaselineCheck`), Play Mode 확인(Q6 체감 포함).
- 2026-11-10 §12 피격 경직 검증: 리뷰(Opus)에서 경직이 한 틱 짧은 문제 발견 → 경직 감소를 이동 단계 뒤(`HeroCombatant.TickHitStun`)로 옮겨 0.25초 = 8틱, 0.1초 = 3틱(측정 흉내와 일치). 경직 종료 시 Move 전환은 공격 트리거 직후엔 생략. EditMode 1040 통과 + 골든 4건 재캡처 후 통과. §12.6 재측정(`RunBaselineCheck`): 근접 vs 원거리 혼성 59%(기대 58), 근접 vs 궁수만 5 27%(31), 원거리 미러 1R/2R/3R 0/95/5%, 근접 미러 0/93/7%, 압도 1라운드 종료 93/100% — 전부 ±6%p 안. 남은 일: Play Mode 확인(사용자).
- 2026-11-10 §13 검증: 리뷰(Sonnet) MED-1 수정 — Animator 전환 중에는 다음 상태로 판단해, 공격 꼬리에서 피격·회피·스킬로 넘어갈 때 걷기 전환이 덮어쓰지 않게 함. `AttackMotionSettings`를 Play 진입 시 기본값으로 리셋(도메인 리로드 끔 대비). CSV 재임포트(잠금 0.6), EditMode 1056 통과 + 골든 4건 재캡처 후 통과. 재측정(`RunBaselineCheck`): 근접 vs 원거리 혼성 67%(기대 67), vs 궁수만 5 41%(41), 미러 50%·2라운드 91%, 압도 1라운드 종료 94/100%. 남은 일: `Build Hero Animators` 메뉴 재실행(사용자), Play Mode에서 모드 비교(⏸ Q7).
