# 자동전투 / 매치 시스템 (Combat) — 디자인

> 작성: 2026-05-26 / 개정: 2026-05-26 (사용자 피드백 12건 반영).
> ADR 2026-05-26 8건 적용 (매치 본체 / 비대칭 PvP / AI 패러다임 / 영웅 작전 / 팀 전술 시스템 / 포메이션 자유 배치 / 클래스 승급 / 승점 차등).
> Core Pillars 1·2 (Layered Tactics, Read & Adjust)의 매치 안 구현체.
> 유전 시스템(`genetics.md`)에서 만든 영웅이 이 시스템에서 실제로 싸움.

## 디자인 목표
- **계층화된 전술의 매치 안 표현** — 덱 빌딩(외부) / 팀 전체 전략(매치 시작 전 + 라운드 사이) / 영웅별 작전(매치 안)
- **3계층 의사결정** — 팀 지침 + 선수 역할 + 영웅 작전이 동시에 영웅 행동에 기여 (Football Manager 패턴)
- **라운드 사이 적응이 진짜 승부** — 1분 자동전투는 정보 수집, 30초 수정이 실제 의사결정
- **유전이 매치에서 의미 있게 작동** — 인자 강도가 작전 발동 utility에 영향 (v2)
- **모바일 호환 매치 길이** — 총 5분 이내, 라운드 2~3회
- **결정성 보장** — 시드 RNG 기반, 동일 시뮬레이션 재현 가능 (PvP 페어니스)

## Core Pillars와의 연결
- **Pillar 1 (Layered Tactics)**: 3계층(팀 지침 / 선수 역할 / 영웅 작전) = 게임 정체성. 전술 프리셋으로 빠른 변경
- **Pillar 2 (Read & Adjust)**: 라운드 1 정보 → 30초 수정 → 라운드 2 카운터. HP 누적이 이 사이클 강화
- **Pillar 3 (Bred Not Just Drawn)**: 인자 강도가 매치 안 작전 utility에 영향 (v2) — 키운 영웅의 성격이 전투에 드러남

---

## 1. 매치 흐름

### 1.1 동기 PvP
```
1. 매칭 대기열 진입
2. 매칭 성공 → 양쪽 덱(20명) 정보 노출
3. 밴픽 (LOL/랑그릿사식): 각자 N명 밴 → M명 픽
4. 포메이션 배치 + 전술 설정 (통합 단계)
   - 5명 영웅을 배치 구역에 자유 배치 (드래그앤드롭)
   - 각 영웅별 선수 역할 선택
   - 팀 지침 선택 (프리셋 불러오기 가능)
   - 영웅별 작전 슬롯 확인/조정 (프리셋 불러오기 가능)
5. 라운드 1 (1분 자동전투, 1배속) → 30초 전술 수정
6. 라운드 2 (1분) → 30초 수정
7. 라운드 3 (1분) — 옵션 (최대 3 라운드)
8. 매치 종료 → 누적 HP 합 비교 → 승부 + 승점 차등 → 보상
```

### 1.2 비동기 PvP (연습장 모델, ADR 2026-05-26)
```
[방어자 setup — 매치 외 시간]
A. 방어 setup 작성:
   - 영웅 5명 + 자유 배치 + 선수 역할 + 팀 지침 + 영웅 작전
   - 저장 후 다른 플레이어 매칭 풀에 등록

[공격자 매치 진행]
1. 매칭 대기열 진입
2. 매칭 성공 → 방어자 setup 전체 노출 (영웅/배치/역할/팀지침/작전 다 보임)
3. 공격자 카운터 setup (5명 + 배치 + 역할 + 팀지침 + 작전)
4. 라운드 1 (1분, 클라 시뮬, 시드 RNG, 배속 가능) → 30초 수정
5. 라운드 2 (1분) → 30초 수정
6. 라운드 3 (1분) — 옵션
7. 매치 종료 → 승부 + 승점 (동기보다 작음) + 보상

방어자에게 결과 통보 (랭킹 반영).
```

**배속**: 비동기 PvP 한정. 동기 PvP는 1배속 고정 (양 플레이어 동시 관전 필요).

## 2. 매치 본체 룰 (ADR 2026-05-26)

| 항목 | 결정 |
|---|---|
| 매치당 영웅 수 | **5명** (덱 20명 중) |
| 라운드 수 | 2~3 (잠정 3) |
| 라운드 길이 | 1분 자동전투 |
| 라운드 간 수정 시간 | 30초 |
| 매치 총 길이 | 5분 이내 |
| 라운드 종료 조건 | 1분 시간 또는 한쪽 전멸 (둘 중 빠른 것) |
| HP 처리 | **라운드 간 누적** |
| 승부 판정 | **남은 HP 합** |
| 포메이션 배치 | **사용자 자유 배치** (드래그앤드롭, 그리드 없음) |
| 배속 | **비동기 PvP만** 가능. 동기 PvP는 1배속 |

## 3. 포메이션 — 자유 배치 + 거리 기반 (ADR 2026-05-26)

### 3.1 배치 구역
- **그리드 없음**. 배치 구역(잠정 직사각형 — 좌측 또는 우측 1/3 영역) 안에 자유 좌표 (픽셀/유닛 단위)
- 5명 영웅을 드래그앤드롭으로 자유 배치
- 영웅끼리 겹침 X (충돌 반지름 안에서 최소 거리 유지)
- 모바일 친화 UI: 드래그 + 위치 미세 조정 버튼 (모바일 작은 화면 대응)

### 3.2 위치 효과 = 거리 기반
- **전열/중열/후열 용어 폐기**. 위치별 데미지 보정 폐기
- 위치 효과는 **거리/사거리/시야**가 자연스럽게 결정:
  - 영웅의 사거리 안에 적이 있어야 공격
  - 마법사/원거리는 자연스럽게 뒤에 배치 (사거리 길어서)
  - 디펜더/근접은 자연스럽게 앞에 배치 (사거리 짧음, 적 진입 차단)
- **거리 표현 예시** (작전/팀지침 조건에 사용):
  - "n 미터 이내" — 자기/특정 대상 기준
  - "가장 가까운/먼 적"
  - "사거리 안" — 영웅의 attack range 기준
  - "시야 안" — 영웅의 perception range 기준

### 3.3 배치 구역 잠정값
- 좌측 진영: x = 0~1/3 맵 너비
- 우측 진영: x = 2/3~1 맵 너비
- 중간 1/3은 전투 진행 공간 (영웅들이 적 향해 이동)
- ConstantTable에 잠정값 (`Formation_Zone_Width` 등). 플레이테스트 튜닝

## 4. 라운드 구조

### 4.1 1분 자동전투
- 시뮬레이션 시작 → 영웅들이 3계층 의사결정(팀 지침 + 선수 역할 + 영웅 작전) 따라 자동 행동
- 결정성: 시작 시점 시드 RNG (`FRandomStream`)
- 매 프레임/틱 영웅 상태 갱신 (HP, 위치, 쿨다운, 버프 등)
- **시각 표현 — 모바일 친화 단순 메시**:
  - 로우폴리 메시 (캐릭당 1-2k 폴리)
  - 디퓨즈+노멀 텍스처만 (PBR 풀세트 X)
  - 애니메이션 동작 셋 최소화 (대기/이동/공격/스킬/사망)
  - 자동전투 카메라가 멀어서 디테일이 안 보임 → 의도적 단순화
  - PC/모바일 동일 메시 (LOD 별도 X). 매니저 게임이라 캐릭이 화면에서 작게 표시
- **배속**: 비동기 PvP만. 1x / 2x / 4x 옵션 (잠정)

### 4.2 30초 전술 수정 (라운드 사이)
플레이어가 다음 라운드 전에 변경 가능한 것:

✅ **변경 가능**:
- **영웅 작전 슬롯** 우선순위 변경 (각 영웅별 드래그/위아래 버튼)
- **영웅 작전 프리셋** 빠른 적용 (전체 영웅 일괄 또는 영웅별)
- **팀 지침** 변경 (공격성/라인/압박/템포)
- **팀 전술 프리셋** 적용
- **선수 역할** 변경 (영웅별 매치 안 역할 변경 가능)

❌ **변경 불가** (배치 고정):
- **포메이션 위치** — 매치 시작 시 고정, 라운드 사이 이동 X
- **장비 교체** — 작전이 장비 스킬 의존 시 교체 시 전술 재구성 부담 큼
- **영웅 교체** — 매니저 게임이지만 스포츠 게임이 아님. 전투 중 멤버 변경은 개연성 X

→ 30초 안 의미 있는 변경을 위해 **프리셋 시스템** 핵심 (Core Pillar 1).

### 4.3 라운드 종료 처리
- 시간 만료 또는 한쪽 전멸 시 라운드 종료
- 영웅들의 현재 HP 그대로 다음 라운드로 전달 (누적)
- 사망 영웅: 다음 라운드 미참여 (영구 사망 X — 매치 종료 후 회복)
- 부활 시스템: v1엔 X
- **한쪽 전멸 시 매치 즉시 종료** (2026-06-05 명세 보강) — 사망 영웅 부활 없으니 남은 라운드 무의미. EndRound에서 IsAnyTeamWiped 체크 → MatchEnd 직행

## 5. 자동전투 시뮬레이션

### 5.0 매치 중 상태 = Unreal GAS (ADR 2026-05-27)
**매치 중 영웅 상태는 GAS(Gameplay Ability System)로 관리**:
- `AHeroPawn`에 `UAbilitySystemComponent` 부착
- `UHeroAttributeSet`: HP / Stamina / Defense / Attack / Speed 등 매치 중 어트리뷰트
- 스킬 = `UGameplayAbility` 서브클래스 (기본 스킬 / 장비 스킬)
- 데미지 / 회복 / 도트 / 버프 / 디버프 = `UGameplayEffect`
- 상태 (스턴/번/쿨다운) = `FGameplayTag`
- **매치 외 (로비 모드)**: 기존 `UHeroInfo` 영속 데이터 그대로. GAS 사용 X
- **매치 진입**: `UHeroInfo` 기본 스탯 → AttributeSet 초기화
- **매치 종료**: AttributeSet 폐기 (HP는 임시)
- **Build.cs 의존성**: `GameplayAbilities`, `GameplayTags`, `GameplayTasks` 추가

### 5.1 결정성 RNG
- 매치 시작 시 `int32 MatchSeed` 발급 (서버 발급 — Server-Auth ADR)
- 라운드마다 `FRandomStream Rng(MatchSeed ^ RoundIndex)`
- 모든 무작위 (공격 미스, 크리티컬, 작전 발동 가중 추첨 등)는 이 Rng 사용
- 비동기 PvP: 클라 시뮬. 같은 시드 = 같은 결과 (서버 검증 가능)
- 동기 PvP: 서버 시뮬 + Replication
- **GAS와의 통합 (ADR 2026-05-27)**: GAS 자체는 RNG 정책에 중립 — 결정성 RNG와 호환. 단 표준 GAS 관용구가 글로벌 RNG(`FMath::FRand`) 사용이라 무심코 쓰면 비결정성. **모든 GAS 안의 무작위를 `FCombatRng` 헬퍼로 명시 통일**. `FMath::Rand*()` 직접 호출 / GameplayEffect random range / 비동기 AbilityTask 시간 분기 회피

### 5.2 시뮬 틱 + 도트 데미지
- **시뮬 틱**: 잠정 **30 Hz** (33.3ms 간격). 모바일 30fps 렌더와 1:1 동기 → 위치 보간 코드 불필요. 행동 자연스러움 ↑. CPU 부담 미미 (영웅 10명 × 시뮬 틱 = 1-2% CPU)
- **도트 데미지 적용 간격**: 잠정 **0.5s** 별도 (ConstantTable `Combat_DotInterval_Seconds`로 변경 가능)
- 즉 시뮬 틱마다 영웅 행동 평가, 도트는 0.5s마다 1회 누적 적용
- 향후 스킬별 다른 도트 간격 필요 시 확장

### 5.3 영웅 행동 사이클 (매 틱)
```
매 틱:
  for each Hero in MatchHeroes:
    if Hero.IsDead: continue
    if Hero.ActionCooldown > 0: Hero.ActionCooldown -= dt; continue
    
    // 3계층 의사결정 — 동시 평가 / Utility 합산 (§7)
    Action = EvaluateBehavior(Hero, MatchState)
    if Action:
      Hero.ExecuteAction(Action)
      Hero.ActionCooldown = Action.Cooldown
    else:
      // 기본 AI 자동 처리 (사거리에 적 X 또는 모두 쿨다운 중)
      Hero.ApplyDefaultBehavior(MatchState)
      // 선수 역할/팀 지침이 이동 방향/거리 결정
```

> **영웅 이동 메커니즘 단계** (2026-06-08 사용자 결정 — CLAUDE.md "Release Stages" 참조):
> - **MVP (v1)**: 단순 직선 이동. NavMesh 없음. 결정성 100%
> - **v2**: NavMesh + AI Pathfinding 인프라 + 기본 지형 (장애물 몇 개). 게임 정체성 측면 v2 필수 — 출시 후 추가는 game feel 본질적 변화 위험
> - **v3+**: 지형 다양성 본격 (높이 차이 / 시야 차단 / 좁은 통로 / 매치 맵 3~5개)

도트 데미지 별도 누적기:
```
매 틱:
  if Now >= NextDotApplyTime:
    for each Hero with active DoT:
      Hero.ApplyDamage(dot.TickDamage)
    NextDotApplyTime = Now + DotInterval (0.5s)
```

## 6. 영웅 작전 시스템 (ADR 2026-05-26, 개정)

### 6.1 작전 슬롯 구조
영웅당 최대 **8개 슬롯**, 우선순위 순:

```cpp
USTRUCT(BlueprintType)
struct FTacticSlot
{
    GENERATED_BODY()

    UPROPERTY(EditAnywhere) int32 SlotIndex = 0;        // 0~7

    UPROPERTY(EditAnywhere) int32 ConditionId = 0;       // ConditionTable ID
    UPROPERTY(EditAnywhere) ETacticTarget ConditionTarget = ETacticTarget::Self;
    UPROPERTY(EditAnywhere) int32 ConditionParam = 0;

    UPROPERTY(EditAnywhere) int32 ActionId = 0;          // ActionTable ID
    UPROPERTY(EditAnywhere) int32 ActionParam = 0;

    UPROPERTY(EditAnywhere) bool bEnabled = true;

    // v1: 슬롯 순서 기반 가중치 자동 계산 (0번=1.5, 1번=1.4 등 점진 감소)
    // v2: utility 점수 추가 통합 (인자 강도 반영)
    UPROPERTY(EditAnywhere) float UtilityScore = 1.0f;
};
```

### 6.2 조건 카테고리 (ConditionTable.csv)
- **HP** — 자기/적/아군의 HP %
- **거리** — 자기/특정 대상의 거리 (n 미터 이내, 가장 가까운/먼)
- **적 수** — 시야 내 적 개수
- **적 직업/클래스** — 특정 클래스 (Defender/Warrior/Mage/Healer/Support)

각 조건은 비교 연산자 (`< / > / == / !=`)와 파라미터 (값) 가짐.

잠정 csv 형식:
```csv
---,Category,Target,Comparison,DisplayName
1,HP,Self,LessThan,자기 HP가 X% 이하
2,HP,Enemy,LessThan,적 HP가 X% 이하
3,Distance,Enemy,LessThan,적과의 거리가 X 미터 이내
4,EnemyCount,Enemy,GreaterEqual,시야 내 적이 X명 이상
5,EnemyClass,Enemy,Equal,적 직업이 X
...
```

### 6.3 행동 카테고리 (ActionTable.csv) — 단순화
**이동/가만히 행동 제거** — 기본 AI가 자동 처리.

작전 슬롯 행동:
- **공격** — 가장 가까운 / HP 낮은 / HP 높은 / 같은 직업 / 사거리 안 적
- **스킬 사용** — 기본 스킬 (Genetic 발현) + 장비 스킬
- **명시적 후퇴** — HP 위험 시 특수 작전 (예: "HP < 30% → 후퇴 1초")

기본 AI 자동 처리:
- 사거리 내 공격 대상 있음 + 쿨타임 OK → 작전 평가 (공격/스킬 작전 발동)
- 사거리 밖 → 자동 이동 (선수 역할 + 팀 지침이 이동 방향/거리/대상 결정)
- 모든 쿨타임 중 → 최적 위치 유지 (선수 역할/팀 지침 기반)

잠정 csv:
```csv
---,Category,Param,Cooldown,DisplayName
1,Attack,Nearest,1.0,가장 가까운 적 공격
2,Attack,LowestHP,1.0,HP 낮은 적 공격
3,Skill,Basic,3.0,기본 스킬 사용
4,Retreat,Distance,0.5,N미터 후퇴
...
```

### 6.4 UI — 작전 편집
- **영웅 상세 → 작전 탭**
- 슬롯 8개 표시. 각 슬롯:
  - 조건 드롭다운 + 대상 드롭다운 + 파라미터 입력
  - 행동 드롭다운 + 행동 파라미터
- 우선순위 변경: **위/아래 버튼** (모바일 친화) + 데스크탑 드래그 지원
- **작전 프리셋** 저장/불러오기

## 7. 팀 전술 시스템 (신규, ADR 2026-05-26)

Football Manager 패턴 차용. 3계층 의사결정.

### 7.1 영웅 역할 (Hero Role)
영웅별 기본 AI 역할. 매치 시작 시 배치와 함께 결정. 30초 수정 시 변경 가능.

> 명명: "선수 역할" → "영웅 역할". 판타지 RPG 톤으로 통일.

잠정 5종 (HeroRoleTable.csv 자유 확장):
- **Guardian** (수호자) — 아군 보호, 가까운 적 차단
- **Berserker** (광전사) — 전진 압박, 적극 교전
- **Stalker** (추적자) — 약한 적 / 측면 / 후방 처치
- **Slayer** (학살자) — 강한 적 처치, 데미지 집중
- **Sage** (현자) — 스킬 / 버프 / 지원

각 역할 = 기본 AI 행동 패턴 정의 (이동 방향, 타겟 우선순위, 사거리 활용 등).

```csv
# HeroRoleTable.csv (잠정)
---,DisplayName,DefaultTargetPriority,DefaultMoveBehavior,DefaultStanceDistance
Guardian,수호자,WeakAlly,ProtectAlly,2.0
Berserker,광전사,NearestEnemy,Engage,1.0
Stalker,추적자,LowHPEnemy,FlankToBack,8.0
Slayer,학살자,HighestHPEnemy,Engage,1.5
Sage,현자,AllAlly,KeepDistance,5.0
```

### 7.2 팀 지침 (Team Instructions)
> **대체됨 (2026-11-13)**: 팀 지침 4카테고리와 전투 자세는 **팀 전술 2칸**(기동 / 운영, 8종)으로 대체됐다. 설계 = `team-tactics.md` §6.9, 구현 = `docs/specs/team-tactics.md`. 교전 거리는 상수 0.85로 고정(team-tactics Q15). 아래는 이력.

팀 전체 행동 방침. 매치 시작 시 + 30초 수정 시 변경.

> 명명: 축구 용어("라인 형태", "압박 강도", "템포") 폐기. **판타지 전투 표현**으로 재정의.

잠정 4 카테고리 (TeamInstructionTable.csv 자유 확장):
- **전투 자세 (Combat Stance)**: Defensive / Balanced / Aggressive
  - 영웅 utility 영향: Defensive → 후퇴/방어 utility↑, Aggressive → 공격/전진 utility↑
- **진형 밀도 (Formation Density)**: Compact (밀집) / Spread (분산)
  - 영웅 이동 시 아군과의 거리 유지 패턴 조정
- **교전 거리 (Engagement Range)**: Melee (근접) / Mixed (혼합) / Ranged (원거리)
  - 영웅 사거리 활용 — 근접은 적에게 더 가까이, 원거리는 사거리 끝 유지
- **타겟 집중도 (Target Focus)**: Spread (분산) / Focus (집중)
  - 분산: 각 영웅이 다른 적 타게팅 / 집중: 모두 같은 적 우선

각 카테고리는 영웅 utility 점수에 가중치 기여 (§7.3 참조).

```csv
# TeamInstructionTable.csv (잠정)
---,Category,Value,DisplayName,Effect
1,CombatStance,Defensive,방어적,적 접근 시까지 사거리 유지/후퇴 utility↑
2,CombatStance,Balanced,균형,사거리 유지
3,CombatStance,Aggressive,공격적,적극 진격 + 공격 utility↑
4,FormationDensity,Compact,밀집,아군과 짧은 거리 유지
5,FormationDensity,Spread,분산,아군 사이 넓은 간격
6,EngagementRange,Melee,근접,적에게 가까이 (사거리 안쪽 진입)
7,EngagementRange,Mixed,혼합,영웅 사거리 표준
8,EngagementRange,Ranged,원거리,사거리 끝 유지
9,TargetFocus,Spread,분산,영웅마다 다른 적 우선
10,TargetFocus,Focus,집중,모든 영웅이 같은 적 (가장 약한/강한)
```

### 7.3 의사결정 흐름 — 동시 평가 / Utility 합산
사용자 확정 (ADR 2026-05-26).

```
EvaluateBehavior(Hero, MatchState) → Action:
  Candidates = []
  
  // 1. 영웅 작전 슬롯 평가
  for slot in Hero.TacticSlots (priority order):
    if not slot.bEnabled: continue
    if EvaluateCondition(slot.Condition, Hero, MatchState):
      utility = SlotPriorityWeight(slot.SlotIndex)   // 0번=1.5, 1번=1.4...
              × slot.UtilityScore                     // v2: 인자 강도 반영
      Candidates.Add({slot.Action, utility, source="HeroTactics"})
  
  // 2. 선수 역할 기본 행동 평가
  RoleAction = HeroRole.GetDefaultAction(Hero, MatchState)
  if RoleAction:
    utility = RoleWeight   // 잠정 1.0
    Candidates.Add({RoleAction, utility, source="HeroRole"})
  
  // 3. 팀 지침 영향
  TeamInfluence = TeamInstructions.GetInfluence(Hero, MatchState)
  // 팀 지침은 후보 행동들의 utility를 가감 (예: Aggressive → Attack utility ×1.2)
  for c in Candidates:
    c.utility *= TeamInfluence.GetMultiplier(c.Action)
  
  if Candidates.IsEmpty():
    return null   // 기본 AI 자동 처리 (이동/대기)
  
  // 4. 최종 행동 = 가중 추첨 (utility 점수가 가중치)
  //   합산 utility를 가중치로 보고 Rng.RandRange로 추첨
  //   단일 최고 utility 선택 X — 매번 동일 행동만 하면 단조로움
  return WeightedPick(Candidates, Rng)
```

**핵심 원칙 (사용자 확정)**:
- **절대 cutoff X**. 작전 슬롯 0번이 만족해도 utility 합산 결과에 따라 다른 행동 가능
- 작전 슬롯이 일반적으로 우선 (가중치 1.5~1.0 점진 감소)하지만 팀 지침이 큰 영향이면 뒤집힐 수도
- **최고 utility 단일 선택 X — 가중 추첨**: 매번 동일 행동만 반복하면 자동전투가 단조로워짐. utility 점수를 가중치로 한 추첨으로 다양성 보장

### 7.4 팀 전술 프리셋
> **폐기 (2026-11-13, team-tactics Q5)**: 별도 프리셋은 만들지 않는다. 덱 프리셋 탭(3개)이 라인업·역할·작전 슬롯·팀 전술 2칸을 함께 저장한다. 아래는 이력.

- 팀 지침 + 선수 역할 + 영웅 작전을 한 프리셋으로 저장
- 라운드 사이 30초에 빠른 적용
- 사용자가 매치 전 미리 프리셋 N개 생성 (예: "공격형", "방어형", "지원중심")
- Football Manager의 [team-tactics-preset] 패턴

```cpp
USTRUCT(BlueprintType)
struct FCombatPreset
{
    UPROPERTY() FString PresetName;
    UPROPERTY() TArray<FTeamInstruction> TeamInstructions;     // 팀 지침 묶음
    UPROPERTY() TMap<FGuid, int32> HeroRoles;                  // 영웅별 역할 (HeroId → RoleId)
    UPROPERTY() TMap<FGuid, TArray<FTacticSlot>> HeroTactics;  // 영웅별 작전 슬롯
};
```

## 8. AI 패러다임 (ADR 2026-05-26)

> Release Stages 정의는 `CLAUDE.md "Release Stages"` 참조. 2026-06-08 사용자 결정으로 State Tree를 v2에 박음 (이전 §8.3 "v3+ 후보"에서 이동).

### 8.1 MVP (v1) — 단순 우선순위 + 가중치 (코드 기반)
- 영웅 작전 슬롯: 슬롯 순서 기반 가중치 자동 계산 (0번=1.5, 1번=1.4, 점진 감소)
- 영웅 역할: 잠정 가중치 1.0
- 팀 지침: 후보 행동의 utility 가감 (×0.5 ~ ×1.5 범위)
- **최종: utility 점수 가중 추첨** (`WeightedPick`). 최고 utility 단일 선택 X — 자동전투 단조로움 방지
- **코드 기반 `FBehaviorEvaluator::Evaluate`** — State Tree 미사용. v2 마이그레이션 시 utility 계산 로직 80~90% 재사용

### 8.2 v2 — State Tree + 영웅 역할별 트리 + Utility AI 본격
- **State Tree 도입** (2026-06-08 사용자 결정 — 이전 v3+에서 이동) — UE 5 표준 비주얼 + 데이터 주도 AI:
  - 영웅 역할별 State Tree 자산 (`Guardian.uasset` / `Stalker.uasset` / `Sage.uasset` 등)
  - 디자이너 비주얼 편집 (Schema / Task / Condition / Evaluator 노드)
  - AI 교체 = 자산 교체 (코드 변경 X)
  - MVP의 utility 계산 코드를 Task / Evaluator 본문에서 호출
- **Utility AI 본격 통합** — 작전 슬롯 utility 점수에 **인자 강도 반영**:
  - 발현 인자가 "공격적"이고 풀에 5개 보유 → 공격 작전 utility ×(1 + 0.1×5) = ×1.5
  - 공식 잠정 (ADR 2026-05-15): `utility *= 1 + count × α` (α=0.1~0.2)
- MVP와 v2 인터페이스 호환 (UtilityScore 필드 미리 추가)

### 8.3 v3+ — Behavior Tree (옵션)
- State Tree로 표현 어려운 복잡 의사결정 (다단계 시퀀스, 메모리 기반) 시 추가 도입
- v2 범위 외

## 9. 캐릭터 클래스 + 역할 (ADR 2026-05-26)

### 9.1 기본 5 클래스 (CharacterTable의 ClassId)

판타지 RPG 표준 분류 — 무기 / 전투 스타일 기반:

- **Warrior** (전사) — 중병기 계열 (검/방패/도끼 등). 근접 데미지 + 어느 정도 방어. HP/방어 적당, 짧은 사거리
- **Rogue** (도적) — 민첩 근접 (단검/단도). 회피 ↑, 측면 / 후방 공격 자연스러움. 짧은 사거리
- **Archer** (궁수) — 원거리 물리 (활/석궁). 사거리 길고 데미지 안정. HP/방어 ↓
- **Mage** (마법사) — 마법 데미지 (속성). 원거리, AOE 가능. HP/방어 낮음
- **Healer** (힐러) — 회복 중심 + 약간의 신성 데미지. 중장거리

> 초안의 "Tanker" / "Support" 폐기. 무기 계열 기반 표준 5종으로 정리.
>
> **원거리 공격 = 투사체** (2026-10-22, ADR): Archer·Mage·Healer의 공격은 투사체가 날아가 **도착한 순간** 데미지가 들어간다(비행 0.5~0.8초 수준). 날아가는 동안 타겟이 다른 공격에 죽으면 **헛방**, 쏜 영웅이 죽어도 이미 쏜 투사체는 도착. 라운드가 끝나면 날던 투사체는 사라진다. 근접(Warrior·Rogue)은 즉시. 구현 = `docs/specs/combat-projectile.md`.
> "Defender" 역할은 **클래스가 아닌 영웅 역할 (Guardian)** 에 흡수됨 — Warrior 클래스가 Guardian 역할 맡으면 탱커처럼 작동.

### 9.2 ClassTable.csv (잠정)
```csv
---,DisplayName,BaseClassId,TierLevel,Description
Warrior,전사,Warrior,1,중병기 근접 — 검/방패/도끼
Rogue,도적,Rogue,1,민첩 근접 — 단검 회피
Archer,궁수,Archer,1,원거리 물리 — 활/석궁
Mage,마법사,Mage,1,마법 데미지 — 원거리 속성
Healer,힐러,Healer,1,회복 중심
```

`BaseClassId` = 기본 클래스 (자기 자신이면 1차). `TierLevel` = 1(기본) / 2(승급) / 3(2차 승급).

### 9.3 승급 시스템 (v2 후보)
- 기본 5종에서 파생된 2차/3차 승급 직업
- 예: Warrior → Champion (2차) → Warlord (3차) / Rogue → Assassin → Shadowblade / Mage → Sorcerer → Archmage 등
- **v1엔 기본 5종만** (TierLevel=1 고정). 승급은 v2 작업
- ClassTable 구조 미리 확장 (BaseClassId / TierLevel 컬럼 존재)
- 승급 조건 (레벨업 / 특정 아이템 / 퀘스트) — v2 시점 결정

### 9.4 CharacterTable.csv 마이그레이션
구현 시점에 `ClassId` 컬럼 추가:
```csv
---,DisplayName,MeshPath,BaseHP,BaseAttack,BaseDefense,BaseSpeed,InitialPersonalityId,InitialBasicSkillId,ClassId
1,오크 전사 그라르,...,1000,80,50,100,1,1,Warrior
2,엘프 궁수 리나,...,800,90,40,120,3,2,Archer
3,인간 마법사 칼,...,700,100,30,90,2,2,Mage
```

### 9.5 클래스 vs 영웅 역할 — 별개 (사용자 확정)
- **클래스 = 영웅 본성** (CharacterTable에 박힘, 고정. 무기/전투 스타일)
- **영웅 역할 = 매치별 임무** (배치 시 선택, 자유 조합. 행동 패턴)
- 같은 Warrior 클래스도 매치마다 다른 역할 (Guardian / Berserker / Slayer 등)
- 클래스가 가능한 역할을 제한하지 않음 (자유 조합)
- 일부 조합은 비효율적 (예: Mage 클래스에 Guardian 역할 = 마법사가 탱커 흉내) — 게임적 손실은 플레이어 자유

**클래스-역할 시너지 예시 (참고용, 강제 X)**:
- Warrior + Guardian = 전형 탱커
- Warrior + Berserker = 전사
- Rogue + Stalker = 어쌔신
- Archer + Slayer = 저격수
- Mage + Sage = 후방 지원 마법사
- Healer + Sage = 정통 힐러/버프

## 10. 매치 종료 + 보상 (ADR 2026-05-26)

### 10.1 점수 계산
```
MyScore = Σ(Hero.CurrentHP for Hero in MyHeroes)  // 모든 라운드 끝 시점
EnemyScore = Σ(Hero.CurrentHP for Hero in EnemyHeroes)
Diff = MyScore - EnemyScore
```
Diff 양수 = 승, 음수 = 패. 절대값이 클수록 차이 큼.

### 10.2 승점 차등 (Elo 비슷)
> **개정 2026-10-14 (ADR)**: 승패 판정이 정규화 HP 비율(`match-ui.md` §5.3, 2026-06-30)로 바뀌었으므로 승점도 **같은 비율 척도**를 쓴다. 절대 HP 차(`|Diff| / MaxPossibleScore`)는 "판정 승 + 절대 HP 차 음수"(작은 팀이 비율로 이김)를 만들 수 있어 폐기. 구현 = `docs/specs/rewards-season.md` §5.2.
```
r_my = 아군 남은 HP / 아군 MaxHP,  r_enemy = 적 남은 HP / 적 MaxHP     // 각 [0,1]
Base = Draw ? 0 : sign(승/패) × round(clamp(|r_my − r_enemy| × MaxRankPoint, MinRankPoint, MaxRankPoint))
RankPointDelta = Base + 전멸 보너스(적 전멸 +2 / 아군 전멸 −2)                 // 최종 clamp 없음
```
~~`RankPointDelta = sign(Diff) × clamp(|Diff| / MaxPossibleScore × MaxRankPoint, MinRankPoint, MaxRankPoint)`~~ (UE 원안, 2026-10-14 대체)
- 전멸승 (적 0 HP, 우리 풀 HP) → +10점
- 근소승 → +1~2점
- 근소패 → -1~2점
- 완패 → -10점

ConstantTable 키:
- `Match_RankPoint_Max` (잠정 10)
- `Match_RankPoint_Min` (잠정 1)
- `Match_RankPoint_Curve` (선형/지수 등)

### 10.3 매치 보상 (매번 지급)
> **개정 2026-10-14**: 보상 값은 `MatchRewardTable.csv`(PvPMode × 승/패/무) — ConstantTable 단일 키 아님. 에센스는 다종(genetics §8, ADR 2026-10-12)이므로 행마다 **`EssenceKey`**(v1 `General`)로 종류 지정. 영웅 경험치는 성장 시스템(레벨업 곡선) 설계 전까지 **지급 보류**(열만 유지).
- 골드
- 혈통 에센스 (`EssenceKey`로 종류 지정)
- 영웅 경험치 (소량 — ⏸ 보류, 성장 시스템 설계 시)
- 동기 PvP > 비동기 PvP (ADR 2026-05-26 비대칭 PvP — 동기 보상 우위)

### 10.4 시즌 보상 (시즌 종료 시 일괄)
- 시즌 길이: 잠정 4주
- 시즌 종료 시 랭킹 기반 일괄 지급
- **유료 재화 가능** (다이아 등 BM 화폐)
- 잠정 보상 구간: Top 1% / Top 10% / Top 50% / 참가상

```csv
# SeasonRewardTable.csv (잠정)
---,RankPercentTop,GoldReward,EssenceReward,PremiumCurrencyReward,Title
T1,1,100000,1000,500,시즌 챔피언
T10,10,50000,500,200,상위 10%
T50,50,10000,100,50,상위 50%
TParticipate,100,1000,10,0,참가상
```

## 11. 매치 상태 흐름

```
[Idle] → 매칭 → [Matchmaking]
                ↓ 성공
       [Banpick (동기 PvP only)]
        또는 [DefenderSetupReveal (비동기 PvP only)]
                ↓
       [Formation + TacticSetup]   ← 배치 + 선수 역할 + 팀 지침 + 영웅 작전 한 단계
                ↓
       [Round 1 — AutoBattle 1분]
                ↓
       [TacticEdit 30초]            ← 작전/역할/팀지침 변경
                ↓
       [Round 2 — AutoBattle 1분]
                ↓
       [TacticEdit 30초]   (선택)
                ↓
       [Round 3 — AutoBattle 1분]   (선택)
                ↓
       [MatchEnd]
                ↓
       [Reward & RankingUpdate]
        (시즌 종료 시 시즌 보상 일괄)
                ↓
       [Idle]
```

## C++ / Blueprint / Designer 분담 (잠정)

### C++
- 매치 상태 머신 (StateMachine 또는 GameMode 기반)
- 자동전투 시뮬레이션 (CombatSimulator, 시드 RNG 결정성)
- 작전 평가 엔진 (BehaviorEvaluator — 3계층 utility 합산)
- 선수 역할 / 팀 지침 영향 계산 (HeroRoleEvaluator, TeamInstructionEvaluator)
- 네트워크 (비동기 HTTP / 동기 Replication)
- 보상 / 승점 계산 시스템

### Blueprint
- 매치 UI (밴픽, 자유 배치 드래그앤드롭, 작전 편집, 라운드 진행 표시)
- 시각 표현 (영웅 메시, 애니메이션, 이펙트)
- 매치 종료 화면, 보상 연출
- 시즌 보상 화면

### Designer (기획자)
> 혼자 개발이지만 향후 동료 가정.

- **csv 데이터 작성 / 밸런싱**: CharacterTable, ConstantTable, ConditionTable, ActionTable, ClassTable, HeroRoleTable, TeamInstructionTable, dominance, equipment, SeasonRewardTable
- **작전 프리셋 디자인**: 메타 가이드용 기본 프리셋, 신규 사용자 추천 프리셋
- **팀 전술 프리셋 디자인**: Football Manager식 [공격형/방어형/지원중심] 등 라이브러리
- **선수 역할 정의**: Guardian / Sweeper / Pressurer 등 각 역할의 기본 행동 패턴
- **클래스 / 승급 트리** (v2): 기본 5종 → 2차/3차 분기 디자인, 승급 조건
- **수치 밸런싱**: HP/공격/방어/사거리/시야/쿨다운/도트 간격 등 모든 잠정값
- **시즌 정책**: 시즌 길이, 보상 분배, 유료 재화 BM 디자인
- **튜토리얼 / UX 흐름**: 신규 사용자 경험 (클래스 vs 역할 구분 안내 등)
- **UI 와이어프레임**: BP UI 구현 전 시안

## 의존성
- **`UGameDataSubsystem`** (정적 데이터: Condition/Action/Class/HeroRole/TeamInstruction/SeasonReward Table)
- **`UHeroCollectionSubsystem`** (덱 사용 영웅 보유)
- **`UPlayerInfoSubsystem`** (보상 → 자원 추가, 랭킹 포인트 누적)
- **`UGeneticsSubsystem`** (영웅의 ExpressedPersonality/BasicSkill 참조, v2 인자 강도)
- **신규 `UCombatSubsystem`** (매치 시뮬레이션 책임)
- **신규 `UMatchSubsystem`** (매치 흐름 관리, 매칭/밴픽/라운드 진행)
- **신규 `UCombatPresetSubsystem`** 또는 `UPlayerInfoSubsystem` 확장 (전술 프리셋 저장)
- **Unreal GAS (Gameplay Ability System)** — ADR 2026-05-27. `UAbilitySystemComponent`, `UHeroAttributeSet`, `UGameplayAbility`, `UGameplayEffect`, `FGameplayTag`
- **Build.cs 신규 의존성**: `GameplayAbilities`, `GameplayTags`, `GameplayTasks`

## Open Questions
- [ ] **시뮬 틱 레이트** — 잠정 30Hz (2026-06-04 갱신). 모바일 부하 검증 후 조정 (저사양 디바이스 지원 시 20Hz로 다운 검토)
- [ ] **도트 데미지 간격** — 잠정 0.5s. 스킬별 다른 간격 필요 시 확장
- [ ] **명시적 후퇴 작전의 구체 동작** — 사거리 / 시간 / 안전 위치 판단
- [ ] **장비 스킬 통합** — `장비 → 추가 스킬`이 작전 시스템에서 어떻게 노출되나
- [ ] **사망 영웅 부활** — 매치 안 부활 시스템 필요? v1엔 X
- [ ] **공격 미스/크리티컬 공식** — 스탯/속성 기반
- [ ] **버프/디버프 시스템** — 작전 조건에 추가? 별도 시스템?
- [ ] **시각 가속 모드 단계** (1x/2x/4x) — v1엔 비동기 PvP만
- [ ] **클래스 상성** — 단순 stat 기반? 또는 명시적 상성 매트릭스?
- [ ] **밴픽 디테일** (동기 PvP) — 몇 명 밴/픽? 순서? 별도 명세
- [ ] **방어자 setup 노출 범위** (비동기) — 작전 슬롯 8개 모두? 일부만?
- [ ] **배치 구역 형태** — 잠정 직사각형 1/3. 검증 후
- [ ] **선수 역할 종류** — 잠정 5종 (Guardian/Sweeper/Pressurer/Playmaker/Striker). 추가 필요?
- [ ] **팀 지침 카테고리** — 잠정 4종 (공격성/라인/압박/템포). 추가 필요?
- [ ] **3계층 가중치 비율** — 작전 슬롯 vs 선수 역할 vs 팀 지침 utility 가중치 잠정값
- [ ] **인자 강도 α 값** (v2) — 0.1~0.2 잠정
- [ ] **승점 차등 공식** — 선형/지수/sigmoid? 잠정 선형
- [ ] **시즌 길이** — 잠정 4주, 검증 후
- [ ] **승급 시스템 디테일** (v2) — 승급 조건, 효과
- [ ] **공격자 카운터 시간 제한** (비동기) — 무제한? 일정 시간 제약?
- [ ] **방어 측 지형 요소** (v2 후보) — 공성전식 비대칭 정당화
- [ ] **AI 시드 분기** — 라운드별 시드 vs 매치 단일 시드

## 범위 외 (v1)
- 동기 PvP 매칭 인프라 (v2)
- 데디케이티드 서버 (v2)
- 매치 안 영웅 부활
- 매치 안 영웅/장비/포메이션 교체
- 클래스 승급 시스템 (v2)
- 방어 측 지형 (공성전식, v2 후보)
- 인자 강도 v2 utility 통합 (v1엔 자리잡기만)
- BT 패러다임 (v3+ 후보)
- 시즌 유료 재화 BM (시즌 시스템 구현 후)

## 구현 상태
- **명세**: 디자인 초안 (이 문서, 1차 개정). 구현 명세 미작성
- **명세 위치**: `docs/specs/combat.md` (작성 예정, 디자인 합의 후)
- **마지막 업데이트**: 2026-05-26
