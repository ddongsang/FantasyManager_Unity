# 전투 시각화 명세 (combat-visuals)

> **상태**: 슬라이스 1(애니) + 슬라이스 2(프로젝타일) **C++ 구현 + 빌드 + 에디터 배선 + PIE 검증 완료** (2026-09-03). implementer + reviewer 각 통과(BLOCKER 0) + LOW 2 반영, 풀 빌드 green. 에디터 자산(재임포트 25 AnimSequence·`ABP_Hero_Template`+child 5·Attack 몽타주 5·`BP_CombatProjectile`·Archer/Mage `ProjectileClass`) 완료. **미커밋.** 남은 것: 커밋 → archive → 첫 플레이어블 통합. 프로젝타일 정식 자산·impact VFX·hit-react는 §10(v2).
> **범위**: 캐릭터 애니메이션(슬라이스 1) + 원거리 프로젝타일(슬라이스 2).
> **관련**: 디자인 `docs/design/02-systems/combat.md` §4.1 (시각 표현 — 모바일 친화 단순 메시, "애니메이션 동작 셋 최소화: 대기/이동/공격/스킬/사망"), 구현 spec `docs/specs/combat.md` §3 (시뮬레이션).
> **동기**: 사용자 — "전투가 너무 밋밋하다. 캐릭터 애니 적용 + 원거리 공격 시 프로젝타일이 날아가는 것."

---

## §0 배경 — 현재 왜 밋밋한가

세 가지가 겹쳐 있다.

1. **정지 포즈 슬라이딩** — `AHeroPawn::MeshComponent`는 AnimBP 없이 `PlayAnimation` 단일 노드만 사용. 실제 호출되는 건 사망 시 `DeathAnim` 하나뿐(`HeroPawn.cpp` `OnDeath`). 대기/이동/공격 애니가 없어 레퍼런스 포즈 그대로 `SetActorLocation`으로 미끄러진다.
2. **원거리 = 즉시 히트스캔** — `UGameplayAbility_BasicAttack::ActivateAbility`가 데미지 GE를 그 자리에서 타겟에 즉시 적용. Archer/Mage도 투사체 없이 HP만 깎임.
3. **사망 애니조차 막힘** — 아래 §0.1 블로커.

### §0.1 최우선 블로커 — FBX → AnimSequence 재임포트

매핑된 5종은 애니 풀세트를 이미 갖고 있다:

| 캐릭터 | 클래스 | 사거리 | 보유 애니 (SceneImport + .fbx) |
|---|---|---|---|
| Dragon | Warrior | 200 | idle, move, atk, damage, die |
| Snake | Rogue | 150 | idle, move, attack, damage, die |
| Vegibi | Archer | 700 | idle, move, atk, damage, die, buff |
| Magictree | Mage | 800 | idle, move, atk, damage, die |
| MoMo | Healer | 500 | idle, run, atk, damage, die |

**문제**: 이것들이 `SceneImport_*`(UInterchange 컨테이너) + 원본 `.fbx` 형태로만 들어와 있어 `UAnimSequence` 필드에 직접 할당이 안 된다. `DeathAnim`이 막힌 그 원인과 동일(progress.md 블로커, 2026-07-03). **애니 작업 전체가 이 재임포트에 걸려 있다.** → §3.7 에디터 작업 목록 참조. 이 환경엔 UE 에디터 임포트가 없어 사용자 몫.

---

## §1 핵심 원칙 — 시각은 순수 코스메틱 (결정성 불변식)

이 코드베이스는 결정성에 민감하다(배속 결정성 ADR 다수: 2026-07-03, 2026-07-06). 시각화는 다음 불변식을 **절대** 깨지 않는다:

- **P1. 데미지는 지금처럼 sim 틱에서 즉시 적용** (`ActivateAbility` 내부, 변경 없음). 프로젝타일이 "도착해서" 데미지를 주는 방식 **금지** — 시각↔시뮬 결합 시 배속마다 결과가 갈린다.
- **P2. 시각(애니/프로젝타일)은 sim 상태를 읽기만 한다.** sim으로의 피드백 없음. 시각 코드가 `MatchElapsedTime`/RNG/HP/위치/쿨다운을 **바꾸지 않는다**.
- **P3. 배속(2x/4x) 시 시각은 best-effort.** 애니가 잘리거나 프로젝타일이 도착 전 다음 공격이 나가도 무방.
- **P4. 프로젝타일 이동 속도는 `SpeedMultiplier`로 스케일**해 배속과 시각적으로 동기(§4.3).

> 이 §1은 스펙의 전제. ADR-lite 후보(사용자 승인 후 `decisions.md` 등재 제안): "전투 시각화 = 순수 코스메틱, 데미지는 sim 즉시 적용 유지".

---

## §2 아키텍처 결정 요약 (사용자 결정 2026-09-02)

- **애니 구동 = Animation Blueprint Template** (스켈레톤 무관 템플릿 1개 + 캐릭터별 thin child ABP). 대안(코드 구동 PlayAnimation / 캐릭터별 개별 AnimBP)은 기각. → ADR-lite 후보.
- **슬라이싱 = 애니 먼저(슬라이스 1) → 프로젝타일(슬라이스 2).** 한 스펙, 두 슬라이스. 공격 애니 타이밍과 프로젝타일 발사 시점이 맞물려 애니 기반이 서면 프로젝타일이 자연스럽게 얹힌다.

---

## §3 슬라이스 1 — 캐릭터 애니메이션 (AnimBP Template)

### §3.1 시각 상태 모델 (C++ → AnimBP)

이동이 `SetActorLocation` 기반이라 Pawn에 velocity가 없다(`GetVelocity()` = 0). 따라서 **상태는 sim이 명시적으로 세팅**하고 AnimBP는 읽기만 한다.

`AHeroPawn`에 코스메틱 필드 추가 (모두 `Transient`, `BlueprintReadOnly`, 매치 단위):

| 필드 | 타입 | 세팅 지점 | AnimBP 용도 |
|---|---|---|---|
| `bIsMovingCosmetic` | bool | §3.3 hold 타이머로 파생 | Idle ↔ Move 블렌드 |
| `bIsDeadCosmetic` | bool | `OnDeath()`에서 true | Die 상태 진입 |
| (AttackMontage) | 몽타주 | 발사 시 `PlayAttackCosmetic()` | 슬롯 원샷 |

- **Idle / Move (로코모션)** = 연속 상태. `bIsMovingCosmetic`로 블렌드.
- **Attack / (Damage)** = 원샷. **AnimMontage**로 슬롯에 얹어 재생(로코모션과 충돌 안 함). §3.4.
- **Die** = 종료 상태. `bIsDeadCosmetic`가 Any State → Die 전이, 마지막 프레임 유지.

> **명명 주의**: `SourceInfo->...Speed`(스탯) 및 `MovePawnTowards`의 `Speed`(이동 속력)와 혼동 방지 위해 코스메틱 필드는 `...Cosmetic` 접미.

### §3.2 이동 플리커 방지 — hold 타이머

30Hz sim에서 kiting 영웅은 한 틱 이동/다음 틱 정지를 반복 → `bIsMoving`이 매 틱 뒤집히면 Idle/Move 블렌드가 떨린다. **hold 타이머**로 흡수:

- `AHeroPawn`에 `float MoveCosmeticHoldRemaining = 0.0f` (Transient).
- `MovePawnTowards`가 실제 이동한 틱마다 `Pawn->RefreshMoveCosmetic()` 호출 → `MoveCosmeticHoldRemaining = MoveCosmeticHoldDuration`(잠정 0.15s, ConstantTable 키 후보).
- `EvaluateHeroAction` 진입부(또는 `TickCooldowns` 옆)에서 매 sim 틱 `MoveCosmeticHoldRemaining -= SimTickInterval` 차감 → `bIsMovingCosmetic = (MoveCosmeticHoldRemaining > 0)`.
- 결과: 이동 멈춘 뒤 ~0.15s(매치시간) 동안 Move 유지 → 자연스러운 블렌드. 배속 무관(매치시간 차감).

> hold은 **코스메틱**이라 결정성 무관(P2). 값은 시각 튜닝용.

### §3.3 C++ ↔ AnimBP 통신 + 훅 지점

| sim 이벤트 | 소스 위치 | 코스메틱 처리 |
|---|---|---|
| 이동 | `CombatSubsystem.cpp` `MovePawnTowards` | `Pawn->RefreshMoveCosmetic()` |
| 이동 없음(hold 만료) | `EvaluateHeroAction` 진입부 | hold 차감 → `bIsMovingCosmetic=false` |
| 공격 발사 | `GameplayAbility_BasicAttack::ActivateAbility` (데미지 적용 직후, §3.4) | `Instigator->PlayAttackCosmetic(Target)` |
| 피격 | `HeroPawn.cpp` `OnGameplayEffectApplied` (데미지 GE 감지 분기) | **슬라이스 1 제외 — 나중에**(§3.6) |
| 사망 | `HeroPawn.cpp` `OnDeath` | `bIsDeadCosmetic=true` (PlayAnimation 제거, §3.5) |

**AnimBP 읽기 경로**: 템플릿 Event Graph → Try Get Pawn Owner → Cast To `AHeroPawn`(전 캐릭터 공통 C++ base) → `bIsMovingCosmetic`/`bIsDeadCosmetic` 읽어 템플릿 로컬 bool 세팅. 스레드 안전 업데이트 가능(읽기 전용).

### §3.4 AnimBP Template 구조 (에디터 산출물)

- **`ABP_Hero_Template`** (Animation Blueprint Template, 스켈레톤 무관) 1개:
  - 변수: `IdleAnim`, `MoveAnim`, `DeathAnim` (`UAnimSequenceBase`, child에서 세팅).
  - State Machine: `Idle` ↔ `Move`(`bIsMoving`로 전이), `Die`(Any State → `bIsDead`, 마지막 프레임 hold).
  - 출력 앞에 **`DefaultSlot`** 노드 — 몽타주(Attack/Damage)를 로코모션 위에 레이어.
- **캐릭터별 thin child ABP** 5개 (`ABP_Dragon`, `ABP_Vegibi`, `ABP_Magictree`, `ABP_Snake`, `ABP_MoMo`): 부모=템플릿, Class Defaults에서 `IdleAnim`/`MoveAnim`/`DeathAnim`을 해당 캐릭터 재임포트 시퀀스로 지정. 로직 0.
- **Attack/Damage 몽타주** 캐릭터별 (`AM_Dragon_Attack` 등): 재임포트한 Atk/Damage 시퀀스에서 우클릭 → Create AnimMontage. `BP_HeroPawn_*` Default의 `AttackMontage`/`DamageMontage` UPROPERTY에 배선.

> 왜 이 분리인가: 로코모션·사망은 **연속/종료 상태**라 SM 변수가 적합, 공격·피격은 **원샷**이라 몽타주(자동 블렌드 아웃)가 적합. 템플릿 1개로 5 스켈레톤 커버(개별 AnimBP 5개 대비 저작·유지보수 대폭 절감).

### §3.5 사망 애니 마이그레이션

- 현재: `OnDeath()` → `MeshComp->PlayAnimation(DeathAnim, false)`. AnimBP를 덮어써 로코모션과 공존 불가.
- 변경: `OnDeath()` → `bIsDeadCosmetic = true` (템플릿 Die 상태가 처리). `PlayAnimation` 호출 제거.
- `AHeroPawn::DeathAnim` UPROPERTY: 사망 애니 참조가 child ABP의 `DeathAnim` 변수로 이전 → **UPROPERTY 제거**(superseded). BP_HeroPawn_* Default의 기존 DeathAnim 배선도 정리 대상. (기존 blocker "Death Anim 재임포트"가 이 슬라이스에 흡수됨.)

### §3.6 피격 hit-react — 슬라이스 1 제외 (나중에, 사용자 결정 2026-09-02)

liveliness에 기여하나 우선순위·throttle이 까다로워 **이번 트랙에서 제외**한다. atk/idle/move/die만 구현. Damage 몽타주 생성/배선 생략.

- 재도입 시 참고: 재생 위치 = `OnGameplayEffectApplied`의 데미지 GE 감지 분기(`bIsDamageGE`) 안. 규칙 = 사망/공격 중이면 skip(공격 몽타주 방해 금지) + throttle(직전 hit-react 후 최소 간격, 잠정 0.3s 매치시간)로 도트/연타 떨림 방지. → §10 백로그.

### §3.7 에디터 작업 목록 (사용자, 순서대로)

1. **재임포트** — 부록 §A 절차대로 5종 × 5애니 = AnimSequence 25개 생성. (슬라이스 1은 idle/move/attack/die 4종만 배선, damage는 §3.6 hit-react용으로 함께 만들어 두면 재작업 없음.)
2. `ABP_Hero_Template` 작성 (§3.4).
3. child ABP 5개 + anim 변수(Idle/Move/Death) 배선.
4. 각 `BP_HeroPawn_*` Mesh의 **Anim Class**를 해당 child ABP로 지정.
5. Attack 몽타주 5개 생성 + `BP_HeroPawn_*`의 `AttackMontage` UPROPERTY 배선. (Damage 몽타주는 §3.6 재도입 시.)
6. PIE 검증(§8).

---

## 부록 §A — FBX → AnimSequence 재임포트 가이드 (2026-09-02)

**왜 필요한가**: 현재 애니는 `SceneImport_*`(내부 클래스 `InterchangeSceneImportAsset` + `LevelSequence`, 바이너리 확인 2026-09-02) 컨테이너로만 존재 → `UAnimSequence` 필드/AnimBP/몽타주에 할당 불가. 원인 = 예전 임포트가 **Skeleton 미지정**으로 Interchange 씬 경로를 타서 씬 에셋이 생성됨. 스켈레톤을 지정하면 AnimSequence로 들어온다(임포터 무관 핵심 규칙).

**대상 스켈레톤 (게임이 실제 쓰는 메시 기준, BP_HeroPawn_* 참조 확인)**:

| 캐릭터 | 클래스 | 애니 FBX (`Content/Characters/<C>/Animation/`) | 지정할 Skeleton |
|---|---|---|---|
| Dragon | Warrior | `dragon@idle/move/atk/damage/die.fbx` | `cute_dragon01_Skeleton` |
| Vegibi | Archer | `Vegebi@Idle/Move/Atk/Damage/Die.fbx` | `Vegebi_Skeleton` |
| Magictree | Mage | `Magictree@Idle/Move/Atk/Damage/Die.fbx` | `Magictree_Skeleton` |
| Snake | Rogue | `Snake@Idle/Move/Attack/Damage/Die.fbx` | `Snake_Skeleton` |
| MoMo | Healer | `momo@Idle/run/Atk/Damage/Die.fbx` | `momo_n1_Skeleton` |

> 애니 파일명이 캐릭터마다 다름(move vs run, atk vs Attack) — 논리 상태 5종 = idle / move(=run) / attack(=atk) / damage / die로 매핑.

**절차 (캐릭터당 1회, 5애니 다중선택 일괄)**:
1. Content Browser → 해당 캐릭터 `Animation/` 폴더.
2. **Import** → 그 캐릭터 `@` FBX 5개 다중선택.
3. 임포트 설정 창 **핵심 2가지**: **Skeleton** = 위 표 대상 지정(씬 임포트로 새는 걸 막는 결정적 설정) / **Import Animations** = ON (Import Mesh 토글 보이면 OFF).
4. **Import** → 에셋 타입이 **Animation Sequence**로 뜨는지 확인.
5. 5종 반복.

**정리 (성공 후)**: `SceneImport_*` 5개 + `RootNode_TrackSetNode` 삭제 — **삭제 전 우클릭 → Reference Viewer로 참조 0 확인**(BP Default 오배선 대비). 원본 `@*.fbx`는 유지 가능.

**검증**: 타입 = Animation Sequence / 더블클릭 시 해당 메시 위에서 재생 / `UAnimSequence` 필드·AnimBP 변수·몽타주에 할당 가능.

**fallback (그래도 씬으로 들어오면)**: `Project Settings` → "Interchange" 검색 → FBX를 legacy 파이프라인으로 매핑(레거시 다이얼로그는 Skeleton 드롭다운 + Import Animations 체크가 명확). 막히면 세션에서 화면 보며 같이 잡음.

> 출처: Epic UE5.8 문서 "Importing Animations Using FBX" / "FBX Animation Pipeline". 5.8 Interchange 다이얼로그 정확 라벨은 문서 미기재라 실제 창 기준 위 핵심 2설정으로 진행.

---

## §4 슬라이스 2 — 원거리 프로젝타일

### §4.1 대상 클래스

- **프로젝타일 발사**: Archer(Vegibi, 700), Mage(Magictree, 800).
- **근접(발사 없음)**: Warrior(200), Rogue(150), **Healer(MoMo, 500)** (사용자 결정 2026-09-02 — Healer 발사 안 함). 공격 몽타주만(v1). 근접 슬래시 VFX는 v2 백로그.
- **데이터 소스**: `BP_HeroPawn_*` Default의 `TSubclassOf<ACombatProjectile> ProjectileClass` UPROPERTY(EditDefaultsOnly). **null이면 발사 안 함** → 근접 클래스는 비워둠. (HeroClassTable 컬럼 대안도 있으나 시각 자산은 BP child 권위 패턴과 일관되게 UPROPERTY 채택 — DeathAnim/몽타주와 동일.)

### §4.2 `ACombatProjectile` 액터

신규 Actor (`Source/.../Combat/CombatProjectile.h/.cpp`):

- 구성: `USceneComponent` 루트 + 시각 컴포넌트(`UStaticMeshComponent` 또는 `UNiagaraComponent` — 플레이스홀더 §4.5). **콜리전 없음**(QueryOnly도 불필요, 순수 시각).
- `PrimaryActorTick.bCanEverTick = true` — 진짜 매 프레임 이동 필요(CLAUDE.md 예외 사유 성립).
- 상태: `TWeakObjectPtr<AHeroPawn> TargetPawn`, `FVector TargetSnapshot`(발사 시 타겟 위치), `float BaseSpeed`(cm/s, 잠정 2000).
- 이동(Tick): 타겟 방향으로 `BaseSpeed × SpeedMultiplier × DeltaTime`(§4.3) 전진. 도착(거리 < 임계, 잠정 50cm) 시 `Destroy()` + 옵션 impact VFX. **경량 호밍**: `TargetPawn` 유효 시 현재 위치로, 무효 시 `TargetSnapshot`으로.
- 수명 안전장치: 최대 수명(잠정 3s 월드시간) 초과 시 강제 `Destroy()`(타겟 소멸/도달 실패 대비). 사망 Pawn은 잔존(OnDeath 미제거)이라 대개 호밍 성립.

> **데미지 없음**(P1). 스폰 시점에 이미 sim이 데미지 적용 완료. 프로젝타일은 "이미 깎인 HP"를 시각적으로 설명할 뿐.

### §4.3 발사 훅 + 배속 스케일

- **발사 지점**: `UGameplayAbility_BasicAttack::ActivateAbility` — **명중/미스 무관 발사**(사용자 결정 2026-09-02 — "일단 날라는 가자"). 미스여도 화살은 날아감. §3.3의 `PlayAttackCosmetic(Target)` 안에서 함께 처리하거나 별도 호출.
  - 미스 시 데미지 미적용이지만 프로젝타일은 그대로 타겟에 날아가 소멸 → 시각상 명중처럼 보이는 경미한 불일치(미스는 Rogue/Archer 회피 5%로 드묾). v1 허용, 진짜 "빗나가는" 연출(fly-past)은 §10 백로그.
  - `Instigator->ProjectileClass`가 set이면 `SpawnActor<ACombatProjectile>` → 머즐에서 Target으로. **머즐 = 액터 위치 + Z 오프셋(사용자 결정 2026-09-02, Z는 가슴 높이 잠정 PIE 튜닝)**, 소켓 방식은 v2 폴리시.
- **배속 스케일**: 프로젝타일 Tick에서 `World->GetGameState<AMatchGameState>()->SpeedMultiplier`(Replicated, 1.0~4.0) 읽어 `BaseSpeed × SpeedMultiplier`. 4x면 4배 빨리 날아 sim과 시각 동기. (매치 배속은 World Time Dilation이 아니라 매치시계라 프로젝타일 월드 Tick이 자동 가속 안 됨 — 명시 스케일 필요.)

### §4.4 결정성 재확인

- 프로젝타일은 별개 Actor, 자체 Tick, sim 미접촉(P2). RNG/`MatchElapsedTime`/HP 안 건드림.
- 스폰 실패/조기 파괴도 sim 결과 불변.

### §4.5 에셋 / 플레이스홀더

- 프로젝타일 시각 자산 부재 가능성 큼 → **플레이스홀더**(엔진 기본 Sphere/Cone mesh 또는 단순 Niagara). Archer=화살형, Mage=구체형 잠정. 정식 자산은 후속.
- **impact VFX = v1 생략**(사용자 결정 2026-09-02). 정식 프로젝타일 자산 시 후속(§10). 프로젝타일은 도착 시 impact 없이 `Destroy()`.

### §4.6 에디터 작업 (슬라이스 2, 사용자)

C++는 배선 완료(2026-09-02) — 아래가 되어야 화살이 실제로 보인다:
1. **`BP_CombatProjectile`** 1~2종 — `ACombatProjectile` 상속 BP, `MeshComponent`에 **placeholder 메시**(엔진 Sphere/Cone 등) 지정. Archer=화살형, Mage=구체형 잠정(1종 공유도 가능).
2. **`BP_HeroPawn_Vegibi`(Archer) · `BP_HeroPawn_Magictree`(Mage)**의 `ProjectileClass`에 위 BP 배정. 근접 3종(Dragon/Snake/MoMo)은 `ProjectileClass = null` 유지(발사 안 함).
3. (선택) `MuzzleHeightCosmetic` / `BaseSpeed` / `ArrivalThreshold` / `MaxLifetimeSeconds`는 BP child EditDefaultsOnly라 PIE에서 캐릭터별 튜닝.

---

## §5 라이프사이클 (Spec Writing Checklist 1)

```
매치 시작 (SpawnTeamPawns → InitializeForMatch)
  └ BP_HeroPawn_* 스폰 시 Mesh의 Anim Class(child ABP) 자동 인스턴스화 → Idle 상태
  └ bIsMovingCosmetic=false, bIsDeadCosmetic=false, MoveCosmeticHoldRemaining=0 (매치 리셋)

RoundInProgress (매 sim 틱, 30Hz 매치시간)
  ├ EvaluateHeroAction 진입: MoveCosmeticHold 차감 → bIsMovingCosmetic 파생
  ├ 이동 분기: MovePawnTowards → RefreshMoveCosmetic (Move 유지)
  ├ 공격 분기: ActivateAbility → 데미지 즉시 적용 → PlayAttackCosmetic → (몽타주 + 프로젝타일 스폰)
  │    └ 프로젝타일: 자체 Tick(월드)로 SpeedMultiplier 스케일 이동 → 도착 시 Destroy
  └ 피격(옵션): OnGameplayEffectApplied → PlayDamageReactCosmetic (throttle)

사망 (HP 0 → OnDeath)
  └ bIsDeadCosmetic=true → Die 상태(마지막 프레임 hold), head HP 숨김(기존)

매치 종료 (TearDownAfterMatch)
  └ 재사용 Pawn 대비: 코스메틱 플래그 리셋은 InitializeForMatch에서 (재진입 안전)
  └ 인플라이트 프로젝타일: **매치 종료 시 일괄 정리**(사용자 결정 2026-09-02). 수명 안전장치(§4.2)는 인게임 도달 실패용 백업. 정리 구현: EndMatch/TearDown 시점에 스폰된 프로젝타일 추적 목록 Destroy, 또는 매치 월드 언로드로 자연 소멸(구현 시 확정).
```

## §6 이벤트/상태 인벤토리 (체크리스트 2)

- `bIsMovingCosmetic` 세팅 경로: (a) hold 차감(false), (b) `RefreshMoveCosmetic`(true 갱신). **모든 이동은 `MovePawnTowards` 단일 초크포인트** 경유 → 누락 위험 낮음.
- `PlayAttackCosmetic` 호출 경로: `ActivateAbility` 1곳. (ExecuteAction의 `TryActivateAbility` 실패 시 ability body 미진입 → 코스메틱도 미발동, 일관.)
- `bIsDeadCosmetic`: `OnDeath` 1곳. `OnDeath` 호출처는 `HeroAttributeSet` 사망 판정(기존) — 단일 경로 확인 필요(구현 시 재확인).
- 프로젝타일 스폰: `ActivateAbility`의 명중 분기 1곳(잠정).

## §7 시스템 간 통신 (체크리스트 3)

- sim(`UCombatSubsystem`) → `AHeroPawn` 코스메틱 필드(직접 멤버 write). World 경계 없음(단일 매치, 서버 권한).
- `AHeroPawn` → AnimBP: BlueprintReadOnly 필드 pull (AnimInstance가 매 업데이트 읽음).
- `ACombatProjectile` → `AMatchGameState`: `SpeedMultiplier` **직접 필드 pull**(`GS->SpeedMultiplier`, Replicated 값 — getter 아님. MatchGameMode/MatchHUDWidget과 동일한 코드베이스 관례). GameState는 매치 월드에 존재.
- 몽타주/프로젝타일 클래스: `BP_HeroPawn_*` Default(EditDefaultsOnly) → 스폰 시 자동 적용(기존 HealthBarWidgetClass/DeathAnim 패턴과 동일).

## §8 Mental Simulation (체크리스트 4)

1. Archer가 사거리 밖 → `MovePawnTowards` 매 틱 → `bIsMovingCosmetic=true` → **Move 애니**. 접근 완료(사거리 진입) → 이동 중단 → hold 0.15s 후 `false` → **Idle**. 쿨다운 끝 → `ActivateAbility` → 데미지 즉시 → **Attack 몽타주** + **화살 프로젝타일** 스폰 → 화살이 SpeedMultiplier 스케일로 타겟에 날아가 도착 시 소멸(HP는 이미 깎여 있음). ✔
2. 4x 배속: sim 4배 빠름 → 화살도 `×4` 속도 → 시각 동기. 공격 몽타주가 다 안 끝나고 다음 공격 → 몽타주 재시작(P3 허용). ✔
3. Warrior(ProjectileClass=null): 공격 시 몽타주만, 화살 없음. ✔
4. 피격 옵션 ON: Mage가 연타당함 → hit-react throttle로 0.3s 간격만 재생, 공격 중이면 skip. ✔
5. 사망: `bIsDeadCosmetic=true` → Die hold. 이후 sim이 dead Pawn skip(기존) → 애니 갱신 없음, 자세 유지. ✔
6. 인플라이트 화살 중 타겟 사망: 타겟 Pawn 잔존 → 호밍 계속 → 도착 소멸. (타겟이 어떤 이유로 무효면 `TargetSnapshot`으로.) ✔

## §9 Open Questions (체크리스트 5)

**해결 (사용자 결정 2026-09-02)**
- [x] **피격 hit-react(§3.6)** — **나중에**(슬라이스 1 제외). → §10 백로그.
- [x] **Healer 프로젝타일(§4.1)** — **발사 안 함**(근접 취급).
- [x] **미스 시 프로젝타일(§4.3)** — **명중/미스 무관 발사**("일단 날라는 가자"). 진짜 빗나가는 연출은 백로그.
- [x] **매치 종료 인플라이트 프로젝타일** — **일괄 정리**(§5).

**해결 (사용자 결정 2026-09-02, 추가분)**
- [x] **머즐 위치(§4.3)** — **B(액터 위치 + Z 오프셋)**. 소켓은 v2. Z 오프셋 잠정값 PIE 튜닝.
- [x] **impact VFX(§4.5)** — **v1 생략**(정식 자산 시 후속). → §10 백로그.

**잠정값 — PIE 튜닝 (결정 아님, 코드 박고 조정. 필요 시 ConstantTable 승격)**
- [ ] **BaseSpeed / 수명 / 도착 임계(§4.2)** — 2000cm·s / 3s / 50cm 잠정.
- [ ] **MoveCosmeticHoldDuration(§3.2)** — 0.15s 잠정.
- [ ] **머즐 Z 오프셋(§4.3)** — 가슴 높이 잠정.

## §10 v2 확장 백로그

- **피격 hit-react**(§3.6) — Damage 몽타주 + throttle/우선순위 규칙. 이번 트랙 제외분.
- **미스 fly-past 연출**(§4.3) — 미스 시 프로젝타일이 타겟을 스쳐 지나가는 시각(현재는 명중처럼 소멸).
- 근접 슬래시/타격 VFX(Warrior/Rogue), 히트 스파크, 데미지 넘버 플로팅.
- 스킬 애니(디자인 §4.1 "스킬") — §5+ 스킬 시스템 도입 시. Vegibi `buff` 애니 활용 여지.
- 프로젝타일 정식 자산(화살 mesh + trail Niagara, 마법 구체 등) + impact VFX.
- NavMesh 도입(v2) 후 이동이 Movement Component 기반이 되면 `bIsMovingCosmetic`을 실제 velocity 파생으로 단순화 검토.
- 카메라 연출(공격 시 미세 줌/셰이크) — 매니저 게임 톤 유지 범위에서.

---

## 부록 §B — 배선/PIE 실전 노트 (2026-09-03)

에디터 배선 + PIE 검증에서 실제로 걸린 지점들 (v2 정식 자산 재작업 시 재사용):

1. **재임포트 = `Animation/` 폴더의 `@` FBX** — `FBX/` 폴더의 메시 FBX(`cute_dragon01.fbx`)를 "Import Only Animations"로 넣으면 "nothing to import" 에러. 애니는 `Animation/<name>@<clip>.fbx`.
2. **State 안 Sequence Player → Output Animation Pose 연결 필수** (§3.4) — 미연결 시 빈 포즈 → 애니 0. 각 State(Idle/Move/Die)에서 반드시 연결.
3. **placeholder 스케일 인플레** — 애니 적용 후 커지면 `BP_HeroPawn_*` MeshComponent(=루트) `RelativeScale3D`로 축소(런타임 코드가 스케일 미개입). 헬스바 높이는 `GetRelativeScale3D().Z` 자동 보정.
4. **placeholder 축(눕기) = anim 재임포트 Import Rotation으로만** — `MeshComponent`가 루트라 `FaceDirection`의 `SetActorRotation`(yaw-only)이 매 시뮬 틱 Pitch/Roll을 덮어씀 → BP 컴포넌트 회전 보정은 PIE에서 다시 누움. 반드시 애니 Import Rotation(±90) 재임포트로 세울 것.
5. **프로젝타일 가시성 튜닝** — 카메라 원거리 + 짧은 사거리(700~800)라 `BaseSpeed=2000`은 너무 빠름. `BP_CombatProjectile`에서 BaseSpeed ↓(800~1000)·메시 스케일 ↑·발광 머티리얼로 가시성 확보(코스메틱이라 sim 무관).
