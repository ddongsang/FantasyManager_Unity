# 전투 투사체 — sim 안의 비행 시간 (combat-projectile)

> **상태**: **P1 구현 완료 (2026-10-27)** — Opus 구현·리뷰(근접 비트 동일 판정), CSV 재임포트, EditMode 통과. **근접 골든 테스트 통과** — `MeleeGoldenTests` 기대값은 P1 이전 코드(HEAD 785bc0f)에서 stash 후 batchmode로 뽑은 비트 지문이고, P1 코드에서 그대로 일치(근접 비트 동일 실증). EditMode 803 통과. **Play Mode 스모크 통과(2026-10-27)** — 원거리 피격 지연·근접 즉시·매치 완주·정산 정상. 화면 투사체는 `hero-visuals.md` V3.
> **동기**: `hero-visuals.md` Q7 = **C** (사용자 2026-10-21). 원거리 공격이 "공격 순간 즉시 데미지(히트스캔)"에서 **"투사체가 날아가 도착한 틱에 데미지"**로 바뀐다. 화면의 화살과 HP 감소가 일치하고, 비행 중 타겟이 죽으면 헛방이 되는 **진짜 전투 규칙**이 된다.
> **결정성 등급**: 🔴 높음. `CombatSimulation` 틱 루프, RNG 소비, AI 상태 갱신 시점을 바꾼다. CLAUDE.md 모델 선택 규칙에 따라 **구현·리뷰 = Opus**(effort high)로 제안.
> **관련**: `combat-sim-core.md` §3(롤 순서 계약)·§6.2(틱 순서)·§7(결정성 원칙), `combat-ai.md` §11(AI 상태 갱신), `rewards-season.md` §6(통계 수집), `hero-visuals.md` §9(투사체 뷰).
> **UE 대비**: UE `combat-visuals.md` P1("데미지는 sim 즉시, 투사체는 순수 코스메틱")을 **뒤집는다**. UE가 즉시 데미지를 고집한 이유는 투사체가 월드 시간 Actor라 배속마다 결과가 갈리기 때문이었다. 여기서는 투사체가 **sim 고정 틱 안의 데이터**라 배속과 무관하게 결정적이다.

---

## §0 범위

- ✅ 포함: 투사체 클래스 판정(데이터), 비행 틱 계산, 도착 처리(데미지·회피·AI 상태·사망), 헛방, 라운드 종료 시 처리, 관찰자 이벤트 분리, 테스트.
- ❌ 범위 밖: 투사체 충돌·관통·광역(AOE), 타겟 회피 이동(투사체를 보고 피하기), 투사체 요격, 스킬 투사체. → §13 백로그.
- 근접(Warrior, Rogue)은 **동작이 지금과 완전히 같다**(비행 0틱 = 같은 틱에 즉시 처리).

## §1 규칙 요약

| 항목 | 규칙 |
|---|---|
| 누가 쏘나 | `HeroClassTable.ProjectileSpeed > 0`인 클래스 = Archer, Mage, Healer. 0 = 근접(즉시) |
| 결과 롤 | **발사 시점**에 `CombatMath.ComputeAttackResult` (회피·크리·분산). RNG 소비 순서·시점이 지금과 같다 |
| 비행 시간 | 발사 시점 거리 기준 고정: `flightTicks = max(1, ceil(dist / (speed × tickInterval)))`. 비행 중 타겟 이동은 무시(유도탄 — 반드시 도착) |
| 도착 처리 | 발사 틱 + `flightTicks` 틱의 **시작 부분**(영웅 행동 전). 발사 순서대로 |
| 헛방 | 도착 시 타겟이 이미 죽었으면 **소멸**(데미지·AI 갱신·이벤트 없음) |
| 공격자 사망 | 이미 쏜 투사체는 **그대로 도착**한다 |
| 라운드 종료 | 끝나는 순간 비행 중인 투사체는 **소멸**(데미지 없음) — ❗Q3 |
| 공격자 쪽 상태 | 쿨다운·`RedecideBehavior`는 **발사 시점**(지금과 같음) |
| 타겟 쪽 상태 | `LastAttackedBy`·`AttackedRecency`(회피 포함)·`LastKilledBy`·`KilledRecency`는 **도착 시점** — ❗Q2 |

## §2 데이터

- `HeroClassTable.csv`에 **`ProjectileSpeed`** 열 추가(sim 단위/초, 0 = 근접). 잠정값(TODO 밸런스):

| ClassId | 사거리 | ProjectileSpeed | 최대 사거리 비행 시간 |
|---|---|---|---|
| Warrior | 200 | 0 | 즉시 |
| Rogue | 150 | 0 | 즉시 |
| Archer | 700 | 1400 | 0.50s (15틱) |
| Mage | 800 | 1000 | 0.80s (24틱) |
| Healer | 500 | 1000 | 0.50s (15틱) |

  - 화살은 빠르게, 마법 구체는 조금 느리게 해서 눈에 보이는 차이를 준다. 30Hz 기준, 사거리 끝에서 쏠 때 값이다.
- `HeroClassData`(DTO) += `float ProjectileSpeed`. `CsvToJsonImporter` 열 목록에 추가하고 재임포트한다(CLAUDE.md 배치모드 절차).
- `CombatStats` += `readonly float ProjectileSpeed`. `CombatantFactory.BuildStats`가 채운다. 데이터 누락·fallback 스탯 경로 = 0(근접 취급)으로, 기존 graceful fallback 원칙과 같다.
- 데이터 검증(기존 임포트 검증 패턴): 음수면 Error 후 0으로 처리.

## §3 sim 구조

### §3.1 `SimProjectile` (struct, Combat, 신규)
```csharp
internal struct SimProjectile
{
    public int Seq;                 // 라운드 내 발사 순번 (0부터) — 도착 정렬 키
    public HeroCombatant Attacker;
    public HeroCombatant Target;
    public AttackResult Result;     // 발사 시점에 확정
    public int ImpactTick;          // 이 틱의 시작 부분에서 처리
}
```
- `CombatSimulation`이 `List<SimProjectile> _inFlight`(초기 용량 16, 라운드 수명)를 소유한다. 틱마다 할당하지 않는다(제거는 제자리 compact).
- 라운드마다 새 `CombatSimulation`이 생기므로(match-flow 계약) 이전 라운드 투사체는 자동으로 사라진다.

### §3.2 틱 순서 (변경 — `combat-sim-core` §6.2 개정)
```
Tick():
  Elapsed += dt; _tickCount++
  ① ResolveImpacts(_tickCount)        ← 신규: ImpactTick == 현재 틱인 투사체를 Seq 오름차순으로 처리
  ② foreach hero in processOrder:      ← 기존 그대로 (TickTimers → 결정 → 공격/발사 → 이동)
  ③ 전멸 검사 → 시간 만료 검사         ← 기존 그대로
```
- ①이 영웅 행동보다 **먼저**다. 이번 틱에 도착한 투사체로 죽은 영웅은 이번 틱에 행동하지 못한다(근접에서 먼저 처리된 영웅에게 맞아 죽은 것과 같은 의미).
- 같은 틱에 여러 개가 도착하면 `Seq`(발사 순서) 순으로 처리한다. 앞선 투사체로 타겟이 죽으면 뒤의 것은 헛방이다.
- `ImpactTick ≥ 발사 틱 + 1`이 보장되므로 발사한 틱에 도착하는 경우는 없다.
- 구현은 `ImpactTick <= 현재 틱`으로 스캔한다(`==`과 동치 — 매 틱 스캔 + 최소 1틱 비행, 남는 투사체가 없게 하는 안전장치). 테스트·V3용 읽기 전용 노출: `CombatSimulation.ComputeFlightTicks(dist, speed, dt)`(정적, 비행 틱 계산을 테스트가 그대로 공유) · `InFlightCount`.
- 타겟의 `AttackedRecency`/`KilledRecency`는 ①에서 세팅된 뒤 같은 틱의 ② `TickTimers`에서 dt만큼 한 번 줄어든다(결정적 — 근접은 처리 순서에 따라 다름). 의도된 동작으로 기록(P1 리뷰 INFO-1).

### §3.3 `Attack(c, target)` (변경)
```
result = ComputeAttackResult(c.Stats, target.Stats, ref _rng)     // 롤 시점·순서 불변
c.AttackCooldownRemaining = c.Stats.AttackCooldown                 // 불변
c.RedecideBehavior = true                                          // 불변
if c.Stats.ProjectileSpeed <= 0:
    observer?.OnAttackStarted(c, target, flightSeconds: 0)
    ApplyHit(c, target, result)                                    // 근접: 지금과 같은 동작
else:
    flightTicks = max(1, ceil(dist(c, target) / (speed × dt)))
    _inFlight.Add({ Seq = _seq++, c, target, result, ImpactTick = _tickCount + flightTicks })
    observer?.OnAttackStarted(c, target, flightSeconds: flightTicks × dt)
```

### §3.4 `ApplyHit(attacker, target, result)` (신규 — 기존 `Attack` 후반부 추출)
```
if !target.IsAlive: return                       // 헛방 (근접은 여기 올 일 없음 — 행동 시점에 살아 있음)
wasAlive = true
if !result.Evaded: target.ApplyDamage(result.Damage)
target.LastAttackedBy = attacker; target.AttackedRecency = ReactionTimeout   // 회피 포함 (E2 유지)
observer?.OnAttackResolved(attacker, target, result)
if !target.IsAlive: target.LastKilledBy = attacker; target.KilledRecency = ReactionTimeout; observer?.OnHeroDied(target)
```
- **피격 경직 (2026-11-10, `combat-baseline.md` §12)**: 회피가 아니고 피해가 실제로 들어간 명중이면(보호막이 전부 흡수 = `hpLost == 0 && absorbed > 0` 제외, 그 타격으로 죽은 경우 제외) 피해 직후 `ApplyHitStun(target, attacker)` — 공격자 `ProjectileSpeed > 0`이면 0.1초, 아니면 0.25초, 남은 시간보다 길 때만 재시작. 근접 즉시·투사체 도착 공통. 헛방(위 첫 줄)은 경직 없음.
- 근접 경로는 이 함수를 같은 틱에 바로 부르므로 **근접만 있는 전투의 결과는 비트 단위로 지금과 같다**(§9 테스트로 고정).
- 공격자가 이미 죽었어도 처리한다(§1). `LastKilledBy`가 죽은 공격자를 가리킬 수 있다. Avenger 반응은 이미 `IsAlive` 검사로 죽은 대상을 건너뛴다(combat-ai §8). 구현 시 재확인한다.

### §3.5 라운드 종료
- 시간 만료·전멸·`ForceEnd` 모두: `_inFlight`는 그대로 버려진다(처리 안 함). `RoundResult`는 종료 시점 HP 기준(지금과 같음).
- 마지막 생존자가 쏜 투사체가 비행 중일 때 그 쏜 영웅이 죽어 전멸 판정이 나도, 그 투사체는 처리되지 않는다(③ 검사 → 종료).
- **마지막 틱에 도착하는 투사체는 적용된다**: ①이 ③보다 먼저라, `ImpactTick` = 시간 만료 틱인 투사체는 그 틱에 처리된 뒤 라운드가 끝난다("비행 중"이 아님). 버려지는 건 `ImpactTick` > 종료 틱인 것뿐(P1 리뷰 INFO-2, 테스트 고정).
- **양 팀 동시 전멸이 가능해진다**: 두 팀의 마지막 영웅이 서로에게 쏜 투사체가 같은 틱 ①에서 도착하면(쏜 영웅이 죽어도 도착) 둘 다 죽는다 → `TeamWiped`, `WinningTeam = -1`. 정산은 정규화 HP 판정(둘 다 0) + 전멸 항이 서로 상쇄 → **무승부**. 근접만으로는 불가능했던 경우(P1 리뷰 MED, 테스트 고정).

## §4 관찰자 이벤트 (`ISimObserver` 변경)

```csharp
public interface ISimObserver
{
    // 신규: 모든 공격의 시작(발사) — 근접은 flightSeconds = 0. 결과는 아직 화면에 적용 전.
    void OnAttackStarted(HeroCombatant attacker, HeroCombatant target, float flightSeconds);
    // 의미 변경: "데미지가 실제로 적용되는 순간" — 근접은 Started 직후 같은 틱, 원거리는 도착 틱. 헛방이면 호출 안 됨.
    void OnAttackResolved(HeroCombatant attacker, HeroCombatant target, in AttackResult result);
    void OnHeroDied(HeroCombatant hero);   // 불변
}
```
- **`flightSeconds`는 sim 시간**이다. 뷰가 배속(`VisualTimeScale`)으로 나눠 화면 시간으로 바꾼다.
- 구현체 영향:
  - `MatchViewObserver`: Started → 공격 모션 + 투사체 뷰 발사, Resolved → 피격·회피 연출(hero-visuals §6.6·§6.7을 이 두 이벤트로 재배치).
  - `MatchStatsCollector`: Resolved만 쓴다. 헛방·라운드 종료로 사라진 투사체는 **피해량에 들어가지 않는다**(실제로 들어간 피해만). Started는 빈 구현.
  - `CompositeSimObserver`: Started 전달 추가.
  - 테스트용 관찰자(`CombatSimulationObserverTests`): Started 기록 추가.
- 서버 재시뮬은 관찰자 null이라 비용 0이다(기존과 같음).

## §5 결정성

- **보장**: 투사체는 sim 틱 정수(`ImpactTick`)와 발사 순번(`Seq`)으로만 처리된다. 프레임·배속·뷰 상태와 무관하다. 같은 시드 = 같은 결과(서버 재시뮬 포함).
- **RNG**: 롤이 발사 시점에 일어나므로 **RNG draw 순서와 개수는 지금과 같다**. 바뀌는 건 데미지 적용 시점뿐이다. 다만 그 때문에 이후 AI 판단(누가 살아 있나, HP 순위)이 달라져 이후 RNG 소비도 결국 달라질 수 있다. 이건 규칙 변경의 정상적인 결과다.
- **부동소수점**: `ceil(dist / (speed × dt))` 한 번만 쓴다(누적 이동 없음). 기존 sim과 같은 수준의 플랫폼 부동소수점 가정을 따른다(v2 서버 재시뮬 크로스플랫폼 문제는 기존 백로그 그대로).
- **기존 골든 테스트**: 원거리 클래스가 들어간 테스트는 기대값이 **바뀐다**. 갱신 원칙:
  - 근접 전용 테스트는 **값이 그대로여야 한다**(바뀌면 버그).
  - 원거리 포함 테스트는 새 값으로 갱신하되, 리뷰어가 "바뀐 원인이 투사체 규칙뿐인지"를 확인한다. 실행해서 나온 값을 무검토로 붙여넣지 않는다.

## §6 라이프사이클 (체크리스트 1)
```
MatchController.StartRound → new CombatSimulation (_inFlight 빈 목록, _seq = 0)
  Tick N  : 궁수 발사 → _inFlight += {Seq 0, Impact N+12}, OnAttackStarted(0.4s)
  Tick N+12: ① ResolveImpacts → ApplyHit → OnAttackResolved (→ OnHeroDied)
  라운드 종료 → _inFlight 폐기 (CombatSimulation 자체가 버려짐)
TacticEdit → 다음 라운드 new CombatSimulation (투사체 없음에서 시작)
```

## §7 이벤트 인벤토리 (체크리스트 2)

| 이벤트 | 발행 위치 | 경로별 동작 |
|---|---|---|
| `OnAttackStarted` | `Attack()` 1곳 | 근접·원거리 모두 공격마다 정확히 1회 |
| `OnAttackResolved` | `ApplyHit()` 1곳 | 근접: Started 직후(같은 틱). 원거리: 도착 틱. **헛방 = 없음**, 라운드 종료로 소멸 = 없음 |
| `OnHeroDied` | `ApplyHit()` 1곳 | 근접·원거리 도착 모두 같은 경로. 전이 가드 유지(살아 있다 → 죽음일 때 1회) |
| `ForceEnd`(DebugMatch) | — | 이벤트 없음, 비행 중 투사체 폐기 |

- Started는 있는데 Resolved가 없는 경우는 헛방과 라운드 종료 소멸 두 가지뿐이다. 뷰는 이 경우를 처리해야 한다(투사체가 도착 지점에서 그냥 사라짐 — hero-visuals §9).

## §8 Mental Simulation (체크리스트 4)

1. 궁수 리나(사거리 700, 속도 1400)가 560 거리의 마법사를 쏨: flightTicks = ceil(560 / (1400 / 30)) = 12 → 0.4초 뒤 도착. 화면: 활 모션 + 화살 0.4초 비행 → 도착 순간 마법사 HP 감소 + 피격 모션. ✔
2. 화살 비행 중 오크가 그 마법사를 근접으로 처치: 화살 도착 → 타겟 사망 → 헛방(데미지·통계 없음). 화면: 화살이 시체 위치에서 사라짐. ✔
3. 마법사가 구체를 쏜 직후 사망: 구체는 그대로 도착 → 데미지 적용, 킬이면 `LastKilledBy` = 죽은 마법사. 적 Avenger는 살아 있는 대상만 노리므로 영향 없음. ✔
4. 4배속: sim 틱이 4배 빨리 돌 뿐, `ImpactTick`은 같음 → 결과 동일. 화면 투사체도 `flightSeconds / 4`에 도착. ✔
5. 라운드 시간 만료 0.2초 전 사제가 발사(비행 0.5초): 도착 전 라운드 종료 → 소멸. 화면에서 구체가 날아가다 TacticEdit로 넘어감 → 뷰가 라운드 종료 시 비행 중 투사체를 정리(hero-visuals §9 갱신). ✔
6. 근접만 있는 프리셋(전사 vs 전사): 모든 공격이 flight 0 → 기존과 비트 단위 동일. ✔
7. 같은 틱에 화살 2발이 HP 30 남은 타겟에 도착: Seq 낮은 것이 먼저 처리 → 타겟 사망 → 두 번째는 헛방. ✔

## §9 테스트 (EditMode)

- **근접 불변**: 근접 전용 매치 골든 결과가 변경 전과 같다(기존 테스트 그대로 통과).
- **도착 틱**: 거리·속도별 `flightTicks` 계산(최소 1, 올림), Started의 `flightSeconds` = flightTicks × dt.
- **데미지 시점**: 원거리 공격 후 도착 전까지 타겟 HP 불변, 도착 틱에 감소.
- **헛방**: 비행 중 타겟 사망 → 도착 시 HP·AI 상태 변화 없음, Resolved 미발행.
- **공격자 사망 후 도착**: 데미지 적용, `LastKilledBy` 설정.
- **라운드 종료 소멸**: 시간 만료·전멸·ForceEnd에서 비행 중 투사체 미처리.
- **같은 틱 다중 도착 순서**: Seq 순, 앞선 것으로 사망 시 뒤는 헛방.
- **RNG 소비 계약**: 발사 시점에 draw — 같은 시드에서 공격 결과(회피/크리/데미지) 시퀀스가 발사 순서와 일치.
- **결정성**: 같은 시드 2회 실행 결과 동일, 배속(틱 펌프 방식) 무관.
- **AI 타이밍**: 타겟의 `AttackedRecency`가 도착 틱에 설정(❗Q2 결정대로).
- **통계**: 헛방 피해가 `MatchStatsCollector`에 안 들어감.
- **데이터**: `ProjectileSpeed` 임포트, 음수 → 0 + Error.

## §10 구현 순서 · 모델

| 슬라이스 | 내용 | 모델 |
|---|---|---|
| **P1 sim 투사체** | §2 데이터(CSV 열·DTO·importer·`CombatStats`) + §3 sim + §4 관찰자 인터페이스(기존 구현체는 Started 빈 구현으로 컴파일만 유지) + §9 테스트 | **Opus**(결정성 핵심) — 구현·리뷰 모두 |
| (hero-visuals V3) | 투사체 뷰가 Started/Resolved를 사용 | hero-visuals 쪽 |

- P1은 hero-visuals V0~V2와 **독립**이다(Combat 어셈블리 + 데이터만 변경, 파일이 겹치지 않음). 순서는 GO 때 정한다.
- 재임포트(CSV 변경) → EditMode CLI 순서(CLAUDE.md).

## §11 문서 갱신 (같은 작업에서)

- `combat-sim-core.md` §6.2 틱 순서 · §6.6 이벤트 훅 → 이 spec 참조로 개정.
- `docs/design/02-systems/combat.md` 원거리 클래스 설명에 "투사체 비행 시간 — 도착 시 데미지, 비행 중 타겟 사망 시 헛방" 한 줄.
- `docs/decisions.md` ADR-lite: "원거리 공격 = sim 투사체(도착 틱 데미지). UE '데미지 즉시 + 코스메틱 투사체' 기각 — 화면 불일치 + 실제 규칙이 아님. 결정성은 고정 틱 정수로 유지."
- `hero-visuals.md` P1·§6.6·§6.7·§9·§11을 Started/Resolved 기준으로 개정(이번 초안에 반영함).

## §12 Open Questions

**이번 단계 차단: 없음** (Q1~Q4 결정 완료, 2026-10-22).

- ✅ **Q1 결과 롤 시점** → **발사**(사용자 2026-10-22 — "검증 쉬운 게 중요"). RNG 소비 순서가 지금과 같아 근접 불변 테스트로 검증된다. 기각: 도착 롤(결정적이지만 롤 시점이 비행 시간에 따라 섞여 RNG 순서 추적이 어려움).
- ✅ **Q2 타겟 AI 상태 갱신 시점** → **도착**. Protector·Avenger 반응이 화면(맞는 순간)과 맞는다.
- ✅ **Q3 라운드 종료 시 비행 중 투사체** → **소멸**. 라운드 결과가 종료 순간에 확정된다. 대가: 라운드 마지막 0.x초에 쏜 원거리 공격은 버려진다(영향 미미).
- ✅ **Q4 비행 시간 모델** → **발사 시 고정**(사용자 2026-10-22, "너무 어색하면 바꿔보자"). 둘 다 반드시 맞고 차이는 도착 시점뿐이다(이동 140 기준 최대 +2~4틱 ≈ 0.1초). 고정 = 도착 틱이 발사 때 확정 → 테스트·재시뮬 검증 단순, 부동소수점 누적 없음. 대가: 도망치는 타겟을 쫓을 때 화면 투사체가 최대 약 14% 빨라 보임. 기각(보류): 매 틱 추적(카이팅 미세 이득·일정한 화면 속도, 대신 이동 규칙과 얽힘).
  - **재검토 트리거**: V3 스모크에서 투사체 속도 변화가 어색하면 추적 방식으로 전환 검토(sim `SimProjectile`에 위치 필드 추가 + 도착 판정 변경, 뷰는 그대로).
- ⏸ **Q5 ProjectileSpeed 값** — §2 잠정값으로 시작(사용자 2026-10-22 OK). 근거: 사거리 끝 기준 비행 0.5~0.8초 = 30Hz에서 15~24틱으로 눈에 보일 만큼 길고, 쿨다운 1.0초보다 짧아 한 영웅의 투사체가 동시에 2발 이상 날지 않는다. 화살(1400)은 빠르고 마법(1000)은 묵직하게 구분. **decide-by**: 밸런스 작업(스킬·팀 전술 이후, first-playable I-1과 같이). V3 스모크에서 "안 보임/너무 느림"이면 그때 조정.

## §13 v2 백로그

- 비유도 투사체(발사 시 위치로 날아가 타겟이 움직이면 빗나감) — 이동·회피 플레이와 함께.
- 광역(AOE) 마법, 관통 화살, 투사체 요격.
- 스킬 투사체(스킬 시스템 도입 시).
- 발사 시 회피 확정을 이용한 "빗나가는 화살" 연출(Q1 = 발사일 때 가능).
- v2 서버 재시뮬: 투사체도 같은 sim 코드라 추가 작업 없음 — 재시뮬 검증 테스트에 원거리 포함 시나리오 추가.
