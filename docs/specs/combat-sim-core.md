# 전투 시뮬 코어 (Combat Sim Core) — 구현 명세 [Unity]

> 작성: 2026-09-16. **migration §7 4단계** ("전투 시뮬 코어").
> 재활용: `docs/design/02-systems/combat.md` §5(시뮬레이션) + §9(클래스/스탯). 알고리즘 이식 원천: `docs/specs/_archive/combat-§1-§9-implemented.md` §7(데미지/회피 공식).
> 기반 결정: 순수 C# 결정성 전투 모델(GAS 폐기, ADR 2026-09-08) / 결정성 RNG `CombatRng`(ADR 2026-09-11) / 클라·서버 공유 sim 계약(ADR 2026-09-11).
> Release Stage: **MVP (v1)**.

---

## 0. 범위 (Scope)

이 단계는 **매치도, Scene도, MonoBehaviour도 아니다.** 순수 C# 결정성 전투 코어 + 단일 라운드 틱 루프까지다.

### ✅ 포함
- `SimVec2` — 엔진 비의존 2D 벡터 값 타입 (§2.1)
- `CombatStats` — 매치 중 불변 스탯 struct (§2.2)
- `AttackResult` — 공격 1회 결과 struct (§2.3)
- `CombatMath.ComputeAttackResult` — 회피/크리/데미지 순수 함수 (§3)
- `HeroCombatant` — 런타임 전투 개체 POCO (HP·위치·쿨다운·생사) (§4)
- `CombatantFactory` — `CharacterData` + `HeroClassData` → `CombatStats`/`HeroCombatant` 조립 (`IGameDataProvider` 경유) (§5)
- `CombatSimulation` — 고정 dt 틱 루프. **단일 라운드**를 시간만료 또는 한쪽 전멸까지 시뮬 (§6)
- 임시 타겟팅/이동 — 최근접 살아있는 적, 직선 접근, 사거리 안 기본공격 (§6.3). **3계층 AI는 6단계**의 자리에 훅만.
- 결정성 재현 단위 테스트 (§9)

### ❌ 범위 밖 (다음 단계)
- **3계층 AI**(작전슬롯/역할/팀지침 utility 합산 + WeightedPick) → **6단계**. 이 단계 타겟팅은 임시 최근접.
- **Scene / `HeroView`(GameObject) / HP바 프리팹 / 관전 카메라** → **5단계**.
- **매치 흐름**(상태머신, 다중 라운드 HP 누적, 밴픽, 포메이션, 30초 전술편집), **보상/승점** → **5·10단계**. 이 단계는 라운드 1회만.
- **회전/Facing 보간**(`Hero_TurnSpeed_DegPerSec`) — 시각 표현이라 5단계 `HeroView`.
- **DoT / 버프 / 디버프 / 스킬** — 스킬 원천(유전 발현)이 없어 이 단계에 소스가 없음. 틱 루프에 누적기 자리(§6.5)만 문서화, 구현은 스킬 도입 시점.
- **NavMesh 경로탐색** — v1은 직선 이동(design §5.3). NavMesh는 v2.

---

## 1. 아키텍처 & 어셈블리

- 위치: `Assets/_Project/Scripts/Combat/` (기존 `CombatRng.cs` 옆, flat).
- 어셈블리: **`FantasyManager.Combat`** (기존). 이미 `FantasyManager.Data` + `FantasyManager.Core` 참조 → **asmdef 변경 없음**.
- **UnityEngine-free 제약 (핵심)**: 이 단계 신규 코드는 `using UnityEngine;`를 **넣지 않는다.** 근거 — 전투 sim은 클라/서버 공유 계약(ADR 2026-09-11)이라 v2에 헤드리스 .NET 서버가 같은 코드로 재시뮬해 결과를 검증한다. 서버는 `UnityEngine.Vector2/3`/`Mathf`/`Random`을 참조할 수 없다. `CombatRng`도 이미 순수 C#. → 수학은 `System.Math`, 벡터는 자체 `SimVec2`.
- 타입 선택: 전부 **plain C# (POCO/struct)** — MonoBehaviour/ScriptableObject 없음(CLAUDE.md 타입 선택 규칙: 엔진 독립 로직은 POCO + 단위 테스트).

---

## 2. 값 타입

### 2.1 `SimVec2` (struct)
엔진 비의존 2D 좌표/방향. 좌표계는 UE 시절과 연속(쿼터뷰 지면 평면; ConstantTable `Match_PlayerZone_*`의 단위 그대로 = 잠정 UE cm 스케일, "sim 단위"로 부름).

```
struct SimVec2 { float X, Y; }
  + - * (스칼라) 연산
  float SqrMagnitude()                       // X*X + Y*Y
  static float SqrDistance(a, b)             // 거리 비교 전용 — sqrt 회피(§7)
  static float Distance(a, b)                // System.Math.Sqrt — 표시/이동 마무리용
  static SimVec2 MoveTowards(cur, tgt, maxDelta)  // 직선 접근(초과 시 tgt로 스냅)
```

> **결정성 원칙**: 사거리/타겟 선정 등 **분기에 영향 주는 비교는 전부 `SqrDistance`**로. `Distance`(sqrt)는 분기에 안 쓰거나 이동 벡터 정규화 마지막 단계에만. (§7)

### 2.2 `CombatStats` (struct, 매치 중 불변)
매치 진입 시 1회 조립(§5) 후 불변. 아카이브 `FCombatStats` 확장.

| 필드 | 원천 | 비고 |
|---|---|---|
| `MaxHp` (float) | `CharacterData.BaseHP` | |
| `Attack` (float) | `CharacterData.BaseAttack` | |
| `Defense` (float) | `CharacterData.BaseDefense` | |
| `MoveSpeed` (float) | `CharacterData.BaseSpeed` | sim 단위/초 |
| `AttackRange` (float) | `HeroClassData.BaseAttackRange` | 사거리 |
| `EvadeChance` (float, %) | `HeroClassData.BaseEvadeChance` | **Target 스탯** |
| `CritChance` (float, %) | `HeroClassData.BaseCritChance` | **Instigator 스탯** |
| `CritMultiplier` (float) | `HeroClassData.BaseCritMultiplier` | |
| `AttackCooldown` (float, 초) | ConstantTable `Combat_BasicAttack_Cooldown_Seconds` | v1 전역 1.0. 클래스별 차등은 v2 |

### 2.3 `AttackResult` (struct)
```
struct AttackResult { bool Evaded; bool Critical; float Damage; }
```
회피 시 `Evaded=true, Critical=false, Damage=0`.

---

## 3. 데미지/회피 순수 함수 — `CombatMath.ComputeAttackResult`

아카이브 §7(`ComputeAttackResultRaw`) 이식. **롤 순서가 결정성 계약이다.**

```
static AttackResult ComputeAttackResult(in CombatStats attacker, in CombatStats target, ref CombatRng rng):
    // 1) 회피 판정 — Target.EvadeChance
    if rng.RollPercent(target.EvadeChance):
        return { Evaded=true, Critical=false, Damage=0 }   // ← 조기 반환: 이후 롤 소비 안 함
    // 2) 크리 판정 — Instigator.CritChance
    bool crit = rng.RollPercent(attacker.CritChance)
    // 3) 분산 ±10%
    float variance = rng.Range(0.9f, 1.1f)
    // 4) 데미지
    float baseDmg = Max(attacker.Attack - target.Defense * 0.5f, 1f)   // 최소 1 (분산 전)
    float dmg = baseDmg * (crit ? attacker.CritMultiplier : 1f) * variance
    return { Evaded=false, Critical=crit, Damage=dmg }
```

- 공식(아카이브 확정): `max(Attack − Defense×0.5, 1) × Crit × Variance(±10%)`.
- **롤 소비 계약**: 순서 = RollPercent(Evade) → [회피면 종료] → RollPercent(Crit) → Range(0.9,1.1). `CombatRngRolls.RollPercent`는 chance≤0 → false / ≥100 → true를 **draw 없이** 조기 반환(기존 구현). 즉 회피/크리 0%인 대상엔 해당 draw를 소비하지 않는다 — 이는 스트림 위치가 스탯에 의존한다는 의미이며 결정성엔 문제 없음(입력 동일 → 결과 동일).
- **UE 대비**: RNG 엔진 자체가 다르므로(xorshift vs FRandomStream) UE와 bit-identical 재현이 목표가 **아니다.** 목표는 Unity 내부 결정성(동일 시드 → 동일 결과) + 공식/의미 동치.

---

## 4. `HeroCombatant` (런타임 개체 POCO, class)

한 라운드 동안의 전투 개체. `HeroInfo`(영속 데이터)와 분리 — sim은 `HeroInfo`를 참조하지 않고 조립된 `CombatStats`만 든다.

```
class HeroCombatant:
    // 식별 (읽기 전용, 조립 시 세팅)
    string HeroId
    int TeamId               // 0 / 1
    string ClassId           // 6단계 AI 타겟팅용. v1 임시 타겟팅은 미사용
    string DisplayName
    CombatStats Stats        // 불변

    // 런타임 상태
    float CurrentHp
    SimVec2 Position
    float AttackCooldownRemaining

    bool IsAlive => CurrentHp > 0f
    void ApplyDamage(float dmg)  => CurrentHp = Max(0f, CurrentHp - dmg)
    void TickCooldown(float dt)  => AttackCooldownRemaining = Max(0f, AttackCooldownRemaining - dt)
```

- `CurrentHp` 초기값 = `Stats.MaxHp` (조립 시). **라운드 간 HP 누적은 5단계 매치 흐름 소관** — 이 단계는 개체를 받은 CurrentHp 상태 그대로 라운드를 돈다.
- 위치는 조립/배치 시점에 호출자(테스트 or 5단계)가 세팅. sim은 위치를 받고 이동만 갱신.

---

## 5. `CombatantFactory` — 데이터 → 스탯 조립

`IGameDataProvider`를 받아 매치용 개체를 만든다. (locator-free: 1단계 규칙대로 provider를 인자로 받음)

```
static class CombatantFactory:
    static CombatStats BuildStats(CharacterData ch, HeroClassData cls, float attackCooldown):
        return {
            MaxHp = ch.BaseHP, Attack = ch.BaseAttack, Defense = ch.BaseDefense,
            MoveSpeed = ch.BaseSpeed,
            AttackRange     = cls?.BaseAttackRange     ?? FALLBACK_RANGE,
            EvadeChance     = cls?.BaseEvadeChance     ?? 0f,
            CritChance      = cls?.BaseCritChance      ?? 0f,
            CritMultiplier  = cls?.BaseCritMultiplier  ?? 1f,
            AttackCooldown  = attackCooldown,
        }

    static HeroCombatant Create(IGameDataProvider data, HeroInfo hero, int teamId, SimVec2 pos):
        CharacterData ch = data.GetById<CharacterData>(hero.Genetic.CharacterId)
        HeroClassData cls = (ch != null) ? data.GetByKey<HeroClassData>(ch.ClassId) : null
        float cd = data.GetConstant("Combat_BasicAttack_Cooldown_Seconds", 1.0f)
        var stats = BuildStats(ch, cls, cd)
        return new HeroCombatant {
            HeroId = hero.HeroId, TeamId = teamId,
            ClassId = ch?.ClassId ?? "", DisplayName = hero.DisplayName → ch.DisplayName → hero.HeroId (never null),
            Stats = stats, CurrentHp = stats.MaxHp, Position = pos, AttackCooldownRemaining = 0f,
        }
```

- `ch == null`(잘못된 CharacterId = 데이터 무결성 버그) → **`Log.Warn`(항상 켜짐 티어)** + graceful 최소 스탯(MaxHp 1, 나머지 0, 사거리 `FALLBACK_RANGE`). `Log.Combat`(verbose)은 릴리즈 빌드에서 컴파일 제거되므로 데이터 오류엔 부적합(리뷰 2026-09-17). DisplayName은 `hero.DisplayName → ch.DisplayName → hero.HeroId` 체인으로 **null 안 됨**.
- `cls == null`(ClassId 미매칭) → 클래스 보정 없이 fallback(회피/크리 0, 사거리 `FALLBACK_RANGE`).
- `FALLBACK_RANGE` — 아카이브 잠정 400(§3). ConstantTable 키로 뺄지는 §11 Open Q.
- **적(TeamB) 조립**: v1은 `EnemyPresetData` 기반(캐릭터 직접). 프리셋→개체 조립은 5단계 매치 진입에서 이 팩토리를 재사용. 이 단계는 `HeroInfo`/직접 스탯 두 경로만 테스트.

---

## 6. `CombatSimulation` — 고정 dt 틱 루프 (단일 라운드)

### 6.1 구성
```
class CombatSimulation:
    CombatSimulation(IReadOnlyList<HeroCombatant> combatants, CombatRng rng, float tickInterval, float roundLength)
    // combatants: 양 팀 합친 리스트. sim이 생성 시 처리 순서를 Speed 내림차순
    //   (같은 속도는 §6.8: 팀 간 tieFirstTeam, 팀 안 TeamSlot)으로 1회 정렬(§6.2, §6.7) — Speed 불변이라 재정렬 불필요
    //   (2026-11-20) 끝에 int tieFirstTeam = 0 인자 추가 — §6.8
    // rng: CombatRng.ForRound(matchSeed, roundIndex)로 발급된 스트림 (값 복사 보관)
    // tickInterval: 고정 dt = 1 / SimTickRate (기본 1/30)
    // roundLength: 초 (기본 ConstantTable Match_RoundLength_Seconds = 60)

    bool Tick()            // 1틱 진행, 라운드 종료 여부 반환
    RoundResult RunToEnd() // 종료까지 Tick 반복 (테스트/헤드리스 구동)
    float Elapsed { get; }
```

### 6.2 틱 처리 순서 (한 틱)
> **개정 (2026-10-27)**: 이후 단계가 이 루프를 바꿨다 — 6단계 3계층 AI(`combat-ai.md` §11.2)와 **원거리 투사체**(`combat-projectile.md` §3.2: 틱 시작에 `ResolveImpacts`로 도착분을 발사 순번 순으로 먼저 처리 → 영웅 루프 → 전멸 → 시간). 아래는 4단계 원형 기록.
> **개정 (2026-11-09, `combat-baseline.md` §2·§4)**: 공격·스킬 후 0.4초 이동 잠금, 그리고 각 영웅의 이동 단계 직후 위치를 **대칭 맵 경계**(X ±1100, Y ±700 = `Combat_Arena_HalfX/HalfY`)로 clamp한다 — 이동 유무와 무관하게 매 틱, 살아 있는 모든 개체. 투사체는 clamp 안 함. 위치 연산만이라 RNG·결정성 무영향.
```
Tick():
    Elapsed += tickInterval
    foreach c in _processOrder (Speed 내림차순, 동속도 HeroId 오름차순):   // ← 속도 기반 순차, 즉시 적용 (§6.7)
        if not c.IsAlive: continue
        c.TickCooldown(tickInterval)                   // 쿨다운은 sim-tick dt로 감소 (§7 배속 결정성)
        target = SelectTarget(c)                        // §6.3
        if target == null: continue
        if SimVec2.SqrDistance(c.Position, target.Position) <= c.Stats.AttackRange^2:
            if c.AttackCooldownRemaining <= 0f:
                var r = CombatMath.ComputeAttackResult(c.Stats, target.Stats, ref rng)
                if not r.Evaded: target.ApplyDamage(r.Damage)
                c.AttackCooldownRemaining = c.Stats.AttackCooldown
                // (5단계에서 여기 이벤트 훅 — §6.6)
        else:
            c.Position = SimVec2.MoveTowards(c.Position, target.Position, c.Stats.MoveSpeed * tickInterval)
    // 종료 판정
    if IsTeamWiped(0) or IsTeamWiped(1): return true   // 한쪽 전멸 → 즉시 종료(design §4.3)
    if Elapsed >= roundLength: return true
    return false
```

- **속도 기반 순차 즉시 적용**(§6.7 확정): 처리 순서 = Speed 내림차순(같은 속도는 §6.8 — 2026-11-20부터 HeroId 아님). 같은 틱 안에서 빠른 영웅이 먼저 행동하고 데미지가 즉시 반영 → 뒤 순번은 이미 깎인 HP를 봄. 죽은 대상은 뒤 공격자의 `SelectTarget`에서 제외(오버킬 낭비 없음). 순서가 결정적이라 재현 보장.
- `AttackRange^2`는 `AttackRange * AttackRange` 사전 계산.
- **종료 시각 오버슈트**: 고정 dt 루프는 `Elapsed >= roundLength`가 되는 **첫 틱**에서 멈추므로, 최종 `Elapsed`는 `[roundLength, roundLength + tickInterval)` 구간(한 틱 ≈33ms 오버슈트 + float 누적오차)에 떨어진다. `roundLength`에 정확히 맞지 않음 — 5단계 UI 타이머/테스트는 이를 감안(TimeExpired 라운드의 `ElapsedSeconds ≈ roundLength`, 정확 일치 아님).

### 6.3 임시 타겟팅 (v1 자리, 6단계에서 교체)
```
SelectTarget(c):
    최근접 살아있는 적(TeamId != c.TeamId, IsAlive) — SqrDistance 최소
    동률이면 TeamSlot 오름차순 (결정성 tie-break — 2026-11-20부터 §6.8 규칙 4, 이전 HeroId)
    적 없으면 null
```
> 6단계에서 `SelectTarget` + 이동 결정이 3계층 AI(작전슬롯/역할/팀지침 + WeightedPick)로 교체된다. 이 단계 시그니처를 훅 포인트로 남긴다.

### 6.4 `RoundResult` (struct)
```
struct RoundResult:
    RoundEndReason Reason      // enum { TimeExpired, TeamWiped, Forced }  // Forced = ForceEnd() 개발용만(first-playable §8, ADR 2026-10-16) — Tick은 생성 안 함
    float ElapsedSeconds
    int TickCount
    float Team0SurvivingHp     // Σ CurrentHp (TeamId==0, 생존)
    float Team1SurvivingHp
    int WinningTeam            // 0/1, 동점이면 -1 (승부 판정은 5단계 정식; 여기선 편의)
```
> 정식 승부/승점(남은 HP 합, Wipe Bonus, 정규화)은 **10단계 보상**. 여기 `WinningTeam`/HP 합은 테스트·디버그 편의값.

### 6.5 DoT 누적기 (자리만, v1 미구현)
design §5.2/§5.3의 도트 누적기(`NextDotApplyTime`, 0.5s 간격 `Combat_DotInterval_Seconds`)는 **스킬/버프 소스가 생기는 단계**에서 이 틱 루프에 삽입한다. v1 sim 코어엔 DoT 소스가 없어 미구현. → §11 백로그.

### 6.6 이벤트 훅 (5단계 대비, 이 단계 미구현)
> **개정 (2026-10-27)**: 5단계에서 생성자 주입 `ISimObserver`로 구현됐고, 투사체 도입으로 `OnAttackStarted`(발사, 근접은 비행 0) / `OnAttackResolved`(실제 적용, 헛방이면 없음) / `OnHeroDied` 3개가 됐다(`combat-projectile.md` §4).
sim 코어는 이벤트를 **발행하지 않는다**(순수·헤드리스). 5단계가 `HeroView`/HP바/로그를 붙일 때, `Tick` 내부의 (a) 데미지 적용 (b) 사망 (c) 라운드 종료 지점에 콜백/이벤트를 주입할 수 있도록 자리를 문서화만. 결합 방식(C# event vs 콜백 인터페이스 vs 결과 폴링)은 5단계에서 결정 → §11.

### 6.7 행동 해결 모델 — 속도 기반 순차 (스냅샷 대안 기록)
**확정(2026-09-16): 속도 기반 순차 즉시 적용.** 한 틱 안에서 여러 개체가 행동할 때 Speed 내림차순으로 한 명씩 처리하고 데미지를 즉시 반영한다. "낮은 인덱스가 무조건 선제"라는 임의성을 **Speed 스탯(선제/initiative)** 으로 대체 — 빠른 영웅이 먼저 때린다. Speed가 이동 + 선제 이중 역할을 하는 건 의도된 깊이(FM/택틱스 결).
- **왜 순차인가**: 오버킬 딜 낭비 없음(대상이 죽으면 뒤 공격자 재타겟), 아카이브 sequential 구조 이식(포팅 리스크 최소), 구현이 생성 시 정렬 1회로 끝남.
- **실제 영향은 작다**: 공격 쿨다운 1s(=30틱)라 매 틱엔 소수만 공격 → 같은 틱·같은 대상·치명 상황이 드묾. 대부분 틱에서 순차/스냅샷 결과 동일(데미지는 가산·교환법칙). 차이는 극소수 치명 틱에서만.

**대안 기록 — 스냅샷 동시 적용 (미채택, 향후 전환 카드)**:
틱 시작 상태를 스냅샷 → 전원이 그 스냅샷 기준으로 판단·데미지 계산 → 틱 끝에 일괄 적용. 순서 이점 0(완전 대칭), 상호 사망 가능, Speed는 이동 전용. 단점: 오버킬 딜 낭비(스냅샷의 산 대상에 헛딜) + 이중 버퍼로 약간 복잡. RNG draw 순서는 스냅샷에서도 고정 순회가 필요(결정성엔 무방).
> **전환 조건(언제 스냅샷으로?)**: 속도 기반 선제가 밸런스를 왜곡하거나(빠른 영웅이 치명 틱 독식), 동시성이 게임 정체성에 더 맞다고 판단될 때. 그때 이 문단이 재작업 없는 전환 근거. (사용자 지시 2026-09-16 — 기록 보존)

### 6.8 진영 공정성 — 같은 속도 선후와 동률 기준 (2026-11-20)
**왜**: 같은 속도의 두 팀 영웅은 `HeroId` 문자열 순으로 선후가 갈렸다. 실험(`T0_*`/`T1_*`)에서는 늘 0팀 먼저, 실제 경기에서는 컬렉션 HeroId 대 `E{프리셋}_{슬롯}`·`Mirror_{i}`의 문자열 비교로 **늘 같은 쪽** 먼저. 같은 조합 거울전에서 이 고정 선후가 0팀 승률을 근접 42%·원거리 56%로 만든다(`Logs/cli/process-order-cause.md`, 600판). PvP에서 진영(레드/블루) 배정이 승률을 바꾸면 안 된다.

**계약 (진영 교환 불변)**: 덱 X·Y, 시드 s에 대해 "X=0팀·Y=1팀·선행 팀 c"의 경기와 "Y=0팀·X=1팀·선행 팀 1−c"의 경기는 **정확히 거울 결과**다(승리 팀 뒤바뀜, 같은 팀 순번 영웅끼리 HP·생사 같음, 종료 시각·사유 같음). 배치가 좌우 거울일 때. 선행 팀은 진영과 무관한 동전이므로 진영별 기대 승률 차이는 0이다. 한 판 안의 선후 운은 남는다(시드가 정함, §6.8 끝 v2 항목).

**규칙**:
1. **팀 순번(`TeamSlot`)**: sim 생성자가 입력 `combatants` 리스트에서 같은 팀 안 등장 순서(0부터)를 각 영웅의 `HeroCombatant.TeamSlot`에 쓴다. 라운드마다 새 sim이 같은 리스트로 같은 값을 다시 쓴다(값 불변). 실제 경기 리스트 순서 = 라인업 순서(`MatchAssembler`).
2. **선행 팀(`tieFirstTeam`)**: 생성자 인자 `int tieFirstTeam`(0 또는 1). 생성자에서 정해져 **그 라운드 내내 고정**. 0/1 밖의 값은 `ArgumentOutOfRangeException`.
   - 실제 경기: `MatchController`가 `CombatRng.TieFirstTeam(matchSeed, roundIndex)`를 넘긴다 = `(SplitMix32(matchSeed ^ 0x7F4A7C15) & 1) ^ (roundIndex & 1)` — 라운드 0은 시드로 정하고 라운드마다 뒤집는다(2라운드 경기는 정확히 1:1, 3라운드는 2:1). **라운드 RNG 스트림을 소비하지 않는다**(별도 해시) — 다른 모든 draw 불변, 서버 재시뮬은 같은 시드로 같은 값.
   - 생략 시 기본값 0(테스트·실험·도구 호출). 기존 `T0_*`/`T1_*` 동작과 같다.
3. **처리 순서 정렬 키**: ① `Stats.MoveSpeed` 내림차순(선제 — §6.7 그대로) → ② 팀이 다르면 `tieFirstTeam` 팀 먼저 → ③ 같은 팀이면 `TeamSlot` 오름차순. `HeroId`는 처리 순서에 쓰지 않는다.
4. **영웅 고르기 동률 기준**: 거리·HP 등이 같은 후보 사이의 tie-break도 `HeroId` 대신 같은 키 — `TeamSlot` 오름차순, 팀이 다르면 `tieFirstTeam` 팀 먼저. 대상: `CombatSimulation`의 최근접 적·최근접 아군·HP 기준 선택, `HeroRoleEvaluator`·`SkillTargeting`의 `IsHeroIdLess`(→ 이름도 바꾼다). 후보 순회 순서는 `_processOrder` 그대로(정렬 키가 거울이므로 첫 후보 우선 규칙도 거울).
5. **바뀌지 않는 것**: 속도가 다른 영웅 사이의 선제, 라운드 RNG 스트림과 draw 순서 규칙, `HeroId`의 다른 용도(전술 리더 식별·라인업 매칭·로그).

**경계·예외**:
- 같은 팀 안 같은 속도 → `TeamSlot`(팀 간 동전과 무관).
- `tieFirstTeam`은 **같은 속도 팀 간 쌍**에만 작용한다. 속도가 다르면 무관.
- 입력 리스트의 팀 순서(0팀 먼저든 섞였든)는 결과에 영향 없음 — `TeamSlot`은 팀별로 센다.
- 의도적으로 남기는 비대칭: 배치 자체가 거울이 아니면(예: v1 적 프리셋의 고정 좌표) 계약 밖이다. 진영 교환 불변은 배치가 거울일 때의 sim 계약이다.

**검증**:
- EditMode 단위: `TieFirstTeam` 결정성·라운드 교대·1만 시드 0/1 비율 50%±1%p. 정렬: 같은 속도 팀 간 쌍이 `tieFirstTeam`대로, 같은 팀 동속은 `HeroId`를 뒤집어 넣어도 `TeamSlot`대로.
- EditMode **진영 교환 거울 테스트**(핵심): 근접·원거리 조합과 서로 다른 덱(X≠Y), 시드 여러 개 — 위 계약을 정확히(같음 비교) 확인. 실패하면 sim에 다른 진영 비대칭이 남았다는 뜻 → 코드로 덮지 말고 원인 보고.
- 실험 재측정: `ProcessOrderCauseExperiment` 1부를 실제 동전 경로로 — 모든 조합에서 0팀 승률 50%±4%p.
- 골든 테스트: 기본값 0과 `TeamSlot`이 기존 `HeroId` 순서와 같은 테스트는 값 불변. 다르게 나오는 골든은 동작 변경이므로 재추출 전에 보고(`.claude/rules/tests.md`).

**기각한 대안**: 틱마다 선후 교대(접촉 틱의 홀짝이 대칭 대전에서 고정 → 새 편향, 전사 거울 49→43%), 라운드 스트림에서 동전 뽑기(뒤 draw 전부 밀림 → 골든·측정 전부 무효), 라운드마다 독립 동전(운 몫 증가), 경기당 동전 1회(한 경기 내내 한쪽).

**v2 백로그 (⏸ v2 PvP 공정성 검증 때)**: 한 판 안의 선후 운까지 없애기 — 같은 속도 영웅 동시 처리(§6.7 스냅샷 대안의 부분 적용) + 영웅별 RNG 스트림. 완벽히 같은 덱끼리는 항상 무승부가 되는 성질이 생긴다. 실제 PvP 데이터에서 선후 운이 문제로 보일 때 판단.

---

## 7. 결정성 원칙 (이 단계에서 지키는 계약)

1. **RNG는 오직 `CombatRng`** — `UnityEngine.Random`/`System.Random` 절대 금지(CLAUDE.md). sim은 생성자에서 받은 `CombatRng`만 소비. 라운드 스트림 = `CombatRng.ForRound(matchSeed, roundIndex)`.
2. **롤 순서 고정** — §3의 Evade→Crit→Variance. 조기 반환 시 이후 draw 미소비.
3. **처리 순서 고정** — Speed 내림차순, 같은 속도면 팀 간은 `tieFirstTeam` 팀 먼저·같은 팀은 `TeamSlot` 오름차순(§6.7, §6.8). 순차 즉시 적용. 타겟 동률 tie-break = `TeamSlot`(팀 간이면 `tieFirstTeam`) (§6.8). (Speed 불변 → 생성 시 1회 정렬)
4. **분기 비교는 제곱거리** — sqrt는 부동소수 플랫폼 편차 위험. 사거리/최근접 비교는 `SqrDistance`. (v2 서버 재시뮬 대비)
5. **쿨다운은 sim-tick dt 구동** — 월드 시계 금지. (UE 2026-07-06 "배속 결정성" 버그 교훈: GAS 쿨다운이 월드 시계로 감소해 배속마다 결과가 갈렸다. 여기선 `TickCooldown(고정 dt)`.)
6. **고정 dt** — 틱 간격 불변. 배속(5단계)은 프레임당 `Tick()` 호출 횟수만 늘림 → dt 동일 → 결과 동일.
7. **연산 순서 고정** — 데미지 계산 등 부동소수 연산 순서 유지(리팩터로 재배열 금지).

> v1 목표 = 단일 머신·동일 빌드 재현(달성). 진짜 크로스플랫폼 bit-identical(x86/ARM/JIT, sqrt)은 v2 서버 검증 시점 하드닝 대상(§11) — 위 원칙이 그 토대.

---

## 8. ConstantTable 키

| 키 | 상태 | 값 | 용도 |
|---|---|---|---|
| `Combat_BasicAttack_Cooldown_Seconds` | 기존 | 1.0 | 기본공격 쿨다운 |
| `Match_RoundLength_Seconds` | 기존 | 60.0 | 라운드 길이(기본) |
| `Combat_SimTickRate_Hz` | **신규 필요** | 30 | 틱레이트 → dt = 1/30. design §5.2 |
| `Combat_DotInterval_Seconds` | 신규(백로그) | 0.5 | DoT 간격 — DoT 구현 시 |
| ~~`Combat_Fallback_AttackRange`~~ | **코드 상수** | 400 | ClassData 미스(데이터 오류) 방어값 → ConstantTable 아님. 팩토리 인라인 상수(evade0/crit0/critmul1과 동렬, §5) |

> `Combat_SimTickRate_Hz` 추가 = `Assets/_Project/Data/ConstantTable.csv`에 1행 + **CSV→JSON 임포터 재실행**(사용자 Editor 작업). 임포트 전엔 sim 기본값 30f로 graceful.

---

## 9. 단위 테스트 계획 (EditMode, `FantasyManager.Tests.EditMode` — 기존 asmdef)

"아카이브 결정성 재현"이 이 단계의 검증 핵심.

**A. 데미지/회피 순수 함수 (`CombatMath`)**
1. `ComputeAttackResult_SameSeed_SameResult` — 동일 스탯 + 동일 시드 rng 2개 → N회 결과열 완전 일치.
2. `ComputeAttackResult_FullEvade_AlwaysMisses` — Target.EvadeChance=100 → 항상 `Evaded`, Damage=0.
3. `ComputeAttackResult_DefenseReducesDamage` — CritChance=0, EvadeChance=0로 크리·회피 제거, **동일 시드**로 Defense 0 vs 100 비교 → 방어 높은 쪽 데미지 < 낮은 쪽(같은 variance draw).
4. `ComputeAttackResult_MinDamageFloor` — Attack < Defense×0.5, Crit 0 → 데미지 ∈ [0.9, 1.1] (base 1 × variance).
5. `ComputeAttackResult_CritMultiplies` — CritChance=100, Crit 1.5 → 데미지 = base×1.5×variance 대역.

**B. 시뮬 결정성 (`CombatSimulation`) — 헤드라인**
6. `Simulation_SameSeed_IdenticalOutcome` — 동일 개체 구성 + 동일 시드로 sim 2개 `RunToEnd` → Reason/TickCount/Team0Hp/Team1Hp 완전 일치.
7. `Simulation_TeamWipe_EndsImmediately` — 강한 1 vs 약한 1(사거리 안 배치) → `TeamWiped`, Elapsed < roundLength.
8. `Simulation_TimeExpires_NoWipe` — 서로 데미지 0에 수렴(예: Defense 과대)하거나 사거리 밖 고정 → `TimeExpired`, Elapsed ≈ roundLength.
9. `Simulation_OutOfRange_ClosesDistance` — 멀리 떨어뜨리고 사거리 짧게 → 틱 진행에 따라 SqrDistance 감소, 최종 교전 성립.

**C. 팩토리 (`CombatantFactory`)**
10. `Factory_MapsCharacterAndClassStats` — `BuildStats` 직접: CharacterData+HeroClassData → CombatStats의 MaxHp/Attack/Defense(캐릭) + Evade/Crit/Range(클래스) 매핑 검증.
11. `Factory_MissingClass_GracefulFallback` — `BuildStats(cls:null)` → 회피/크리 0, fallback 사거리, 예외 없음.
12. `Factory_Create_MissingCharacter_GracefulNoThrow` — `Create` + `StubGameDataProvider`(ch==null) → 예외 없음, MaxHp 1/공격 0/fallback 사거리, AttackCooldown fallback, DisplayName=HeroId(null 아님), CurrentHp=MaxHp.
13. `Factory_Create_FromProvider_MapsStatsAndPosition` — `Create` + seeded fake provider(ch·cls 존재) → 스탯/사거리/쿨다운 라운드트립, DisplayName은 hero명 우선, Position 세팅.

**D. 값 타입 (`SimVec2`)**
14. `SimVec2_MoveTowards_SnapsAndClamps` — 잔여 거리 < maxDelta면 tgt 스냅, 아니면 정확히 maxDelta 전진. `maxDelta<=0`이면 이동 없음. SqrDistance 대칭성.

---

## 10. Spec Writing Checklist (필수 5항목)

### 10.1 라이프사이클 다이어그램
```
[조립 — 5단계 매치 진입 or 테스트]
  CombatantFactory.Create(IGameDataProvider, HeroInfo, teamId, pos)
    GetById<CharacterData>(charId) → GetByKey<HeroClassData>(classId) → GetConstant(cooldown)
    → BuildStats → HeroCombatant{CurrentHp=MaxHp}
  (적은 EnemyPreset 경로, 5단계에서 동일 팩토리 재사용)

[라운드 시작]
  rng = CombatRng.ForRound(matchSeed, roundIndex)   // 값 복사
  sim = new CombatSimulation(combatants, rng, 1/tickRate, roundLength)

[라운드 진행 — Tick 반복]
  5단계 MonoBehaviour가 프레임마다 dt 소진분 만큼 Tick() N회 호출(고정 dt)
  (이 단계 테스트는 RunToEnd로 직접 소진)
  각 Tick: 쿨다운 감소 → 타겟 → (사거리 안 & 쿨 0)공격 or 이동 → 종료판정

[라운드 종료]
  Tick()==true (TeamWiped or TimeExpired) → RoundResult
  HeroCombatant는 CurrentHp를 든 채 소유자(5단계)에 반환 → 다음 라운드 HP 누적
  sim 인스턴스 폐기 (상태는 combatants에 있음, sim은 순수 진행기)

[매치 종료 — 5·10단계]
  전 라운드 종료 후 남은 HP 합 → 승부/승점/보상
```
- **서비스 수명**: sim/개체/스탯은 전부 라운드-스코프 POCO. 영속 서비스 아님. `IGameDataProvider`(영속)만 조립 시 참조, sim 진행 중엔 미참조.
- **Scene 경계**: 이 단계엔 없음(Scene은 5단계). sim은 Scene 로드와 무관하게 헤드리스로 완주 가능(테스트가 그 증거).

### 10.2 이벤트 인벤토리
- **이 단계 sim은 이벤트를 발행하지 않는다**(순수·헤드리스, §6.6). 결과는 `RoundResult` 반환값 + `combatants`의 최종 상태로만 전달(폴링).
- 발행 지점 후보(5단계에서 결정): 데미지 적용 / 사망 / 라운드 종료. **모든 경로**(공격 명중·회피·전멸·시간만료)에서 일관 발행하도록 5단계 스펙이 명시할 것(체크리스트 2번 취지).

### 10.3 시스템 간 통신 패턴
- 조립: `IGameDataProvider` **인자 주입**(locator-free, 1단계 규칙). `GameServices` 정적 참조 안 함.
- 진행: sim은 `combatants` 리스트를 **직접 변이**(CurrentHp/Position). 소유자(5단계 or 테스트)가 같은 리스트를 들고 결과를 읽음 → 공유 참조 통신.
- RNG: **값 복사** 스트림(struct)을 sim이 소유·변이. 외부와 공유 안 함(재현하려면 같은 시드로 재발급).
- 크로스 Scene 통신 없음(이 단계).

### 10.4 Mental Simulation
> 테스트가 sim을 만든다: Warrior(HP1000/Atk80/Def50/Range400) 1명(Team0, pos(0,0)) vs Archer(HP800/Atk90/Def40/Range700/Evade5) 1명(Team1, pos(1000,0)). 시드 42, dt=1/30, 라운드 60s.
> - t=0: Warrior는 dist²=1e6 > 400²=1.6e5 → 이동. Archer는 dist 1000 < 700? 아니오(700²=4.9e5 < 1e6) → Archer도 이동... **둘 다 서로에게 이동 → 접근.** ✓
> - Archer 사거리(700)가 더 길어 먼저 사거리 진입 → 먼저 공격 시작. rng.RollPercent(Warrior.EvadeChance=0) → draw 없이 false → Crit roll → variance → 데미지. ✓ (Warrior Evade 0이라 회피 draw 미소비 — §3 계약대로)
> - 접근 계속 → Warrior도 400 안 진입 → 교전. 쿨다운 각자 1.0s = 30틱마다 1회. ✓
> - HP 누적 감소 → 한쪽 0 → `IsTeamWiped` true → 그 틱 끝에 종료(TeamWiped), Elapsed < 60. ✓
> - "wait, 이동 중 사거리 경계에서 진동?" → v1은 사거리 안이면 공격, 밖이면 접근. 접근으로 안에 들어오면 그 틱부터 공격. mirror 대치 진동(UE §6 이슈)은 **3계층 AI(6단계)** 문제지 최근접 단순 타겟팅엔 없음(항상 상대에게 접근). ✓
> - "wait, 팩토리 없이 스탯 어디서?" → 테스트가 CombatStats 직접 or 팩토리로 생성. 둘 다 §5/§2로 커버. ✓

---

## 11. Open Questions / v2 백로그

**이 단계 결정 확정 (2026-09-16, 사용자):**
- [x] `Combat_SimTickRate_Hz` 신규 CSV 키 **추가**(값 30). 미임포트 시 sim 기본 30f graceful.
- [x] `Combat_Fallback_AttackRange`(400) = **코드 인라인 상수**(ConstantTable 아님). evade0/crit0/critmul1 폴백과 동렬(§5·§8).
- [x] `MoveSpeed` = `CharacterData.BaseSpeed` **직결**(UE 값 90~120 sim단위/초). 플레이 느리면 5단계에서 스케일 검토.
- [x] 행동 해결 = **속도 기반 순차 즉시 적용**(§6.7). 스냅샷 동시는 대안으로 기록(향후 전환 카드).

**design combat.md Open Questions 중 이 단계 관련(이미 해소/확인):**
- 시뮬 틱레이트 30Hz(design 잠정) → 채택. 모바일 부하 검증 후 조정은 v2.
- 미스/크리 공식 → 아카이브 §7(Evade+Crit)로 해소.
- AI 시드 분기(라운드별 vs 매치 단일) → `CombatRng.ForRound(matchSeed, roundIndex)` = **라운드별** 스트림으로 해소(기존 코드).

**v2+ 백로그:**
- **3계층 AI**(6단계) — `SelectTarget`/이동 결정 교체. utility 합산 + WeightedPick(`CombatRngRolls.WeightedPick` 이미 존재).
- **DoT/버프/디버프**(§6.5) — 스킬 도입 시 누적기 삽입. `Combat_DotInterval_Seconds` 활성.
- **NavMesh 이동**(v2) — 직선 → 경로탐색. 결정성: 경로 좌표를 서버 재시뮬 입력에 포함 or 시드화(CLAUDE.md Release Stages v2).
- **크로스플랫폼 bit-identical 하드닝**(v2 서버 검증) — 부동소수 순서·sqrt·플랫폼 편차. 필요 시 고정소수점 검토.
- **클래스별 데미지 분산 차등**(v3+) — Mage ±20% 등.
- **미스율+회피율 합산**(v2) — 공격자 정확도 + 방어자 회피.
- **이벤트 발행 방식**(§6.6) — 5단계에서 C# event vs 콜백 인터페이스 vs 폴링 결정.
- **행동 해결 = 스냅샷 동시 전환**(§6.7 대안) — 속도 기반 선제가 밸런스 왜곡 시 재작업 없이 전환.

---

## 구현 상태
- **명세**: 결정 4건 확정 반영 완료. 최종 검토 → GO 후 구현.
- **명세 위치**: `docs/specs/combat-sim-core.md`
- **마지막 업데이트**: 2026-09-17 (결정 4건 확정 §11 / 행동 해결 모델 §6.7)
