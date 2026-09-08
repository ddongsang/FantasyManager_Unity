# 자동전투 / 매치 시스템 구현 명세

> 디자인 문서: `docs/design/02-systems/combat.md`
> 작성: 2026-05-27 / 개정: 2026-05-28 (§2) / 2026-06-04 (§2 보강) / 2026-06-05 (§3) / 2026-06-05 (§7) / 2026-06-08 (§4) / 2026-06-09 (§5) / 2026-06-11 (§6) / **§1~§7 작성, §8~§9 미작성**
> 깊이: 의사코드 수준 (UE/C++ 관용구는 구현자가 결정)

## 명세 구조

- **§1. 영웅 매치 인스턴스 (GAS 자리잡기)** — AHeroPawn 본격, UHeroAttributeSet, FMatchContext, 결정성 RNG 헬퍼, GameplayTag ✅
- **§2. 매치 상태 머신 + UMatchSubsystem** — 매칭/밴픽/포메이션/라운드/종료 흐름, AMatchGameMode + AMatchGameState, UAssetPreloadSubsystem ✅
- **§3. 시뮬레이션 + UCombatSubsystem** — 시뮬 틱 30Hz / 도트 누적기 0.5s / 영웅 행동 사이클 / 기본 AI (직선 이동 + kiting) / GAS 어빌리티 활성화 / 데미지·미스·크리 공식 / 버프·디버프 GE / 사망·부활 ✅
- **§4. BehaviorEvaluator** — 3계층 utility 합산 (작전 슬롯 + 영웅 역할 + 팀 지침) + 가중 추첨. MVP 코드 기반 / v2 State Tree 마이그레이션 친화 ✅
- **§5. 영웅 작전 평가** — `FConditionEvaluator` / `FActionExecutor` 본격 + ConditionTable.csv (HP / Distance) + ActionTable.csv (Attack 3종 TargetSelector) + DefaultTacticTable.csv (클래스별 기본 작전 프리셋). v1 fallback 제거 ✅
- **§6. 영웅 역할** — `FHeroRoleEvaluator` (3축 enum: Position/Target/**Reaction**, 100 조합) + 5 Reaction trigger (Protector/Assistant/Avenger/Opportunist/Independent) + `GetReactionAction` 우선 override + `DefaultHeroRoleTable.csv` + `ApplyDefaultBehavior` Position 5 분기. **TeamInstruction은 v2 백로그** ✅
- **§7. 클래스 시스템 + CharacterTable 마이그레이션** — FClassData USTRUCT / ClassTable.csv (5 클래스 잠정값) / CharacterTable ClassId 컬럼 / GetClassTagForId 본격 / §3 잠정값 해소 (AttackRange / EvadeChance / CritChance / CritMul) / 미스율→회피율 전환 ✅
- **§8. 보상 + 승점 + 시즌** — 누적 HP 점수, Elo 비슷 차등, SeasonRewardTable — 미작성
- **§9. csv 잠정 라인업** — 신규 6종 csv 데이터 — 미작성

## 명명 규칙 (ADR 2026-05-19 / 2026-05-27)
- `Data` 접미사 = 기획 테이블 struct
- `Info` 접미사 = 영속 런타임 인스턴스 (로비 모드)
- 기획 테이블 ID = `int32`, 인스턴스 ID = `FGuid`
- **매치 중 어트리뷰트 = GAS의 `FGameplayAttributeData`** (ADR 2026-05-27)
- **매치 중 상태 = `FGameplayTag`**

---

# §1. 영웅 매치 인스턴스 (GAS 자리잡기)

## 1.1 파일/폴더 구조

```
Source/FantasyManager/
  Public/
    Combat/
      HeroAttributeSet.h       — UHeroAttributeSet
      MatchContext.h           — FMatchContext, FTeamSnapshot
      CombatRng.h              — FCombatRng 헬퍼 (시드 RNG 통합)
      CombatGameplayTags.h     — 게임플레이 태그 native 정의
    Hero/
      HeroPawn.h               — AHeroPawn 본격 구현 (AbilitySystemComponent 부착)
  Private/
    Combat/, Hero/ — 동일 미러링
```

## 1.2 로그 카테고리

`FantasyManagerLog.h`에 추가:
```cpp
DECLARE_LOG_CATEGORY_EXTERN(LogCombat, Log, All);
DECLARE_LOG_CATEGORY_EXTERN(LogMatch, Log, All);
```
- 구현부에 `DEFINE_LOG_CATEGORY` 추가

## 1.3 모듈 의존성 (`FantasyManager.Build.cs`)

GAS 사용 (ADR 2026-05-27)을 위해 의존성 추가:
```csharp
PublicDependencyModuleNames.AddRange(new string[] {
    "Core", "CoreUObject", "Engine", "InputCore", "EnhancedInput",
    "Json", "JsonUtilities",
    "GameplayAbilities",    // 신규 — GAS
    "GameplayTags",         // 신규 — FGameplayTag
    "GameplayTasks",        // 신규 — GAS의 비동기 작업
});
```

→ `.Build.cs` 변경 시 **사용자 확인 후 진행** + VS 프로젝트 파일 재생성 안내 (CLAUDE.md 규칙)

> **추가 셋업**: 프로젝트 모듈 첫 GAS 사용 시 `FantasyManagerModule::StartupModule()`에서 `UAbilitySystemGlobals::Get().InitGlobalData()` 호출 권장 (TargetData 직렬화 등 표준 절차).

## 1.4 게임플레이 태그 (CombatGameplayTags.h)

태그 네이밍은 `Combat.<Domain>.<Specific>` 패턴. C++ native 태그로 컴파일 타임 안전성 보장.

```cpp
// Source/FantasyManager/Public/Combat/CombatGameplayTags.h
#pragma once
#include "NativeGameplayTags.h"

namespace FCombatTags
{
    // 상태
    UE_DECLARE_GAMEPLAY_TAG_EXTERN(State_Alive);
    UE_DECLARE_GAMEPLAY_TAG_EXTERN(State_Dead);
    UE_DECLARE_GAMEPLAY_TAG_EXTERN(State_Stunned);
    UE_DECLARE_GAMEPLAY_TAG_EXTERN(State_Burning);
    UE_DECLARE_GAMEPLAY_TAG_EXTERN(State_OnCooldown);
    UE_DECLARE_GAMEPLAY_TAG_EXTERN(State_Retreating);

    // 영웅 역할 (§7 — 잠정)
    UE_DECLARE_GAMEPLAY_TAG_EXTERN(Role_Guardian);
    UE_DECLARE_GAMEPLAY_TAG_EXTERN(Role_Berserker);
    UE_DECLARE_GAMEPLAY_TAG_EXTERN(Role_Stalker);
    UE_DECLARE_GAMEPLAY_TAG_EXTERN(Role_Slayer);
    UE_DECLARE_GAMEPLAY_TAG_EXTERN(Role_Sage);

    // 클래스 (§7)
    UE_DECLARE_GAMEPLAY_TAG_EXTERN(Class_Warrior);
    UE_DECLARE_GAMEPLAY_TAG_EXTERN(Class_Rogue);
    UE_DECLARE_GAMEPLAY_TAG_EXTERN(Class_Archer);
    UE_DECLARE_GAMEPLAY_TAG_EXTERN(Class_Mage);
    UE_DECLARE_GAMEPLAY_TAG_EXTERN(Class_Healer);

    // 공격 / 효과 카테고리
    UE_DECLARE_GAMEPLAY_TAG_EXTERN(Damage_Physical);
    UE_DECLARE_GAMEPLAY_TAG_EXTERN(Damage_Magical);
    UE_DECLARE_GAMEPLAY_TAG_EXTERN(Damage_DoT);
    UE_DECLARE_GAMEPLAY_TAG_EXTERN(Heal_Direct);
    UE_DECLARE_GAMEPLAY_TAG_EXTERN(Buff_AttackUp);
    UE_DECLARE_GAMEPLAY_TAG_EXTERN(Buff_DefenseUp);
    UE_DECLARE_GAMEPLAY_TAG_EXTERN(Debuff_AttackDown);
    UE_DECLARE_GAMEPLAY_TAG_EXTERN(Debuff_DefenseDown);
}
```

구현부 (CombatGameplayTags.cpp):
```cpp
UE_DEFINE_GAMEPLAY_TAG(FCombatTags::State_Alive, "Combat.State.Alive");
UE_DEFINE_GAMEPLAY_TAG(FCombatTags::State_Dead, "Combat.State.Dead");
// ... 나머지 동일 패턴
```

### 태그 추가 정책

| 태그 종류 | 방식 | 이유 |
|---|---|---|
| **핵심 시스템 태그** (State / Role / Class / Damage / Heal / Buff / Debuff) | **Native C++** | 코드에서 자주 강하게 참조. 컴파일 타임 안전성 (오타 = 컴파일 에러), IDE 자동완성, 리팩토링 보호, Find Usages 작동 |
| **디자이너 콘텐츠 태그** (향후 추가, 미션/스토리 등) | **`.ini`** (Config/Tags/*.ini) | 빌드 없이 추가, 에디터 UI 친화. 디자이너 동료 합류 시 또는 콘텐츠 태그 양 증가 시 도입 |
| **csv** | ❌ 사용 안 함 | 우리 데이터 csv 패턴(ConstantTable/CharacterTable 등)과 혼동 방지 |

**v1 진행**: **Native만**. `.ini` 도입은 다음 조건 충족 시 검토:
- 디자이너 동료 합류 (Designer 분담 §C++/BP/Designer)
- 콘텐츠 태그 (미션/이벤트 등) 양 증가
- 사용자가 직접 자주 태그 추가하는 경우

**Native 패턴 (위 코드)이 v1 표준**.

**`.ini` 도입 시 마이그레이션**:
- 기존 native 태그는 그대로 유지 (안전성)
- 새 콘텐츠 태그만 `.ini`로 추가
- 두 방식 공존 가능 (UE 표준)

## 1.5 `UHeroAttributeSet`

매치 중 영웅의 어트리뷰트. GAS의 표준 `UAttributeSet` 서브클래스.

```cpp
// Source/FantasyManager/Public/Combat/HeroAttributeSet.h
#pragma once

#include "CoreMinimal.h"
#include "AttributeSet.h"
#include "AbilitySystemComponent.h"
#include "HeroAttributeSet.generated.h"

#define ATTRIBUTE_ACCESSORS(ClassName, PropertyName) \
    GAMEPLAYATTRIBUTE_PROPERTY_GETTER(ClassName, PropertyName) \
    GAMEPLAYATTRIBUTE_VALUE_GETTER(PropertyName) \
    GAMEPLAYATTRIBUTE_VALUE_SETTER(PropertyName) \
    GAMEPLAYATTRIBUTE_VALUE_INITTER(PropertyName)

UCLASS()
class FANTASYMANAGER_API UHeroAttributeSet : public UAttributeSet
{
    GENERATED_BODY()

public:
    UHeroAttributeSet();

    // === Health ===
    UPROPERTY(BlueprintReadOnly, Category="Attributes|Vital", ReplicatedUsing=OnRep_Health)
    FGameplayAttributeData Health;
    ATTRIBUTE_ACCESSORS(UHeroAttributeSet, Health)

    UPROPERTY(BlueprintReadOnly, Category="Attributes|Vital", ReplicatedUsing=OnRep_MaxHealth)
    FGameplayAttributeData MaxHealth;
    ATTRIBUTE_ACCESSORS(UHeroAttributeSet, MaxHealth)

    // === 전투 능력 ===
    UPROPERTY(BlueprintReadOnly, Category="Attributes|Combat", ReplicatedUsing=OnRep_Attack)
    FGameplayAttributeData Attack;
    ATTRIBUTE_ACCESSORS(UHeroAttributeSet, Attack)

    UPROPERTY(BlueprintReadOnly, Category="Attributes|Combat", ReplicatedUsing=OnRep_Defense)
    FGameplayAttributeData Defense;
    ATTRIBUTE_ACCESSORS(UHeroAttributeSet, Defense)

    UPROPERTY(BlueprintReadOnly, Category="Attributes|Combat", ReplicatedUsing=OnRep_Speed)
    FGameplayAttributeData Speed;
    ATTRIBUTE_ACCESSORS(UHeroAttributeSet, Speed)

    UPROPERTY(BlueprintReadOnly, Category="Attributes|Combat", ReplicatedUsing=OnRep_AttackRange)
    FGameplayAttributeData AttackRange;
    ATTRIBUTE_ACCESSORS(UHeroAttributeSet, AttackRange)

    // === 메타 (데미지 일회용 입력) ===
    // GAS 표준 패턴: Meta Attribute. PostGameplayEffectExecute에서 Health에 적용 후 0으로 리셋
    UPROPERTY(BlueprintReadOnly, Category="Attributes|Meta")
    FGameplayAttributeData IncomingDamage;
    ATTRIBUTE_ACCESSORS(UHeroAttributeSet, IncomingDamage)

    UPROPERTY(BlueprintReadOnly, Category="Attributes|Meta")
    FGameplayAttributeData IncomingHeal;
    ATTRIBUTE_ACCESSORS(UHeroAttributeSet, IncomingHeal)

    // === GAS hooks ===
    virtual void PreAttributeChange(const FGameplayAttribute& Attribute, float& NewValue) override;
    virtual void PostGameplayEffectExecute(const FGameplayEffectModCallbackData& Data) override;
    virtual void GetLifetimeReplicatedProps(TArray<FLifetimeProperty>& OutLifetimeProps) const override;

    UFUNCTION() void OnRep_Health(const FGameplayAttributeData& OldValue);
    UFUNCTION() void OnRep_MaxHealth(const FGameplayAttributeData& OldValue);
    UFUNCTION() void OnRep_Attack(const FGameplayAttributeData& OldValue);
    UFUNCTION() void OnRep_Defense(const FGameplayAttributeData& OldValue);
    UFUNCTION() void OnRep_Speed(const FGameplayAttributeData& OldValue);
    UFUNCTION() void OnRep_AttackRange(const FGameplayAttributeData& OldValue);
};
```

### 어트리뷰트 흐름 (의사코드)

```
PreAttributeChange(Attribute, NewValue):
    if Attribute == Health: NewValue = Clamp(NewValue, 0, MaxHealth)

PostGameplayEffectExecute(Data):
    // 메타 어트리뷰트 처리 (표준 GAS 패턴)
    if Data.EvaluatedData.Attribute == IncomingDamage:
        float DamageDone = GetIncomingDamage()
        SetIncomingDamage(0)
        SetHealth(GetHealth() - DamageDone)
        if GetHealth() <= 0:
            // 사망 처리 — GameplayTag 부여
            ASC->AddLooseGameplayTag(FCombatTags::State_Dead)
            ASC->RemoveLooseGameplayTag(FCombatTags::State_Alive)
            Broadcast OnHeroDied

    if Data.EvaluatedData.Attribute == IncomingHeal:
        float HealDone = GetIncomingHeal()
        SetIncomingHeal(0)
        SetHealth(GetHealth() + HealDone)
```

**Stamina 제거 결정 (2026-05-27)**: 스킬 비용으로 Stamina 사용 검토했으나 폐기.
- 이유: 자동전투에서 유저가 Stamina를 적극 관리할 수 없는데 부족 시 스킬 미발동이면 무력감 — 게임적 손실. 스킬 쿨다운만으로 충분
- 스킬 비용 = 쿨다운으로만 표현 (UGameplayAbility의 Cooldown / `Combat.State.OnCooldown` 태그)

## 1.6 `AHeroPawn` 본격 구현

§1 영웅 데이터 모델에서 자리잡기만 했음. 이번에 GAS 부착 + 매치 초기화/정리 흐름 추가.

```cpp
// Source/FantasyManager/Public/Hero/HeroPawn.h
#pragma once

#include "CoreMinimal.h"
#include "GameFramework/Pawn.h"
#include "AbilitySystemInterface.h"
#include "HeroPawn.generated.h"

class UAbilitySystemComponent;
class UHeroAttributeSet;
class UHeroInfo;
struct FMatchContext;

UCLASS()
class FANTASYMANAGER_API AHeroPawn : public APawn, public IAbilitySystemInterface
{
    GENERATED_BODY()

public:
    AHeroPawn();

    // === 영속 데이터 ===
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Hero")
    TObjectPtr<UHeroInfo> SourceInfo;

    // === 시각 표현 ===
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Hero")
    TObjectPtr<USkeletalMeshComponent> MeshComponent;

    // === GAS ===
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="GAS")
    TObjectPtr<UAbilitySystemComponent> AbilitySystemComponent;

    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="GAS")
    TObjectPtr<UHeroAttributeSet> Attributes;

    /** IAbilitySystemInterface */
    virtual UAbilitySystemComponent* GetAbilitySystemComponent() const override
    {
        return AbilitySystemComponent.Get();
    }

    /**
     * 매치 시작 시 호출. UHeroInfo의 기본 스탯 → AttributeSet 초기화.
     * 클래스/역할 GameplayTag 부여.
     */
    UFUNCTION(BlueprintCallable, Category="Hero")
    void InitializeForMatch(UHeroInfo* InSourceInfo, const FMatchContext& Context);

    /**
     * 매치 종료 시 호출. ActiveGameplayEffect / 임시 태그 정리.
     * UHeroInfo는 변경하지 않음.
     */
    UFUNCTION(BlueprintCallable, Category="Hero")
    void TearDownAfterMatch();

    /** 현재 살아있는지 (Dead 태그 없음) */
    UFUNCTION(BlueprintPure, Category="Hero")
    bool IsAlive() const;

protected:
    virtual void BeginPlay() override;
};
```

### 매치 초기화 흐름 (의사코드)

```
InitializeForMatch(SourceInfo, Context):
    this.SourceInfo = SourceInfo
    
    UGameDataSubsystem* GameData = GetSubsystem<UGameDataSubsystem>()
    const FCharacterData* CharData = GameData->GetRow<FCharacterData>(SourceInfo->Genetic.CharacterId)
    
    // 1. 메시 로드 — 비동기 로딩 원칙 (CLAUDE.md "Async asset loading by default")
    // 매치 진입 직전에 PreloadHeroAssets()가 이미 비동기 로딩을 시작했어야 함 (§2 매치 흐름 참조).
    // 여기서는 이미 로드 완료된 메시를 Get()으로 즉시 가져옴.
    USkeletalMesh* MeshAsset = CharData->Mesh.Get()
    if not IsValid(MeshAsset):
        // Fallback: preload 실패 또는 누락 — 동기 로딩 + 경고
        LogHero Warning "Mesh not preloaded for CharacterId {CharData->CharacterId}, loading synchronously as fallback"
        MeshAsset = CharData->Mesh.LoadSynchronous()
    if IsValid(MeshAsset):
        MeshComponent->SetSkeletalMesh(MeshAsset)
    else:
        LogHero Error "Mesh load failed for CharacterId {CharData->CharacterId}"

    // 2. 기본 스탯 적용 (CharacterTable 값 + Level/Equipment 보정)
    float BaseHP = CharData->BaseHP * LevelMultiplier(SourceInfo->Level)
    Attributes->SetMaxHealth(BaseHP)
    Attributes->SetHealth(BaseHP)   // 매치 시작 시 풀 HP
    Attributes->SetAttack(CharData->BaseAttack)
    Attributes->SetDefense(CharData->BaseDefense)
    Attributes->SetSpeed(CharData->BaseSpeed)
    Attributes->SetAttackRange(CharData->BaseAttackRange)  // CharacterTable 컬럼 추가 필요

    // 2. 장비 효과 적용 (Equipment의 GrantedSkillIds, stat 보너스 등 GameplayEffect로)
    for (Slot in SourceInfo->Equipment):
        // 장비 GameplayEffect 적용 (별도 명세 §7+에서)
        // ...

    // 3. 클래스 / 역할 태그 부여
    AbilitySystemComponent->AddLooseGameplayTag(GetClassTag(CharData->ClassId))
    // 역할은 PlayerController가 매치 시작 시 결정 → InitializeForMatch 인자로 받아도 OK
    AbilitySystemComponent->AddLooseGameplayTag(GetRoleTag(Context.GetRoleForHero(SourceInfo->HeroId)))

    // 4. 기본 살아있음 태그
    AbilitySystemComponent->AddLooseGameplayTag(FCombatTags::State_Alive)

    // 5. 영웅 기본 스킬 부여 (UGameplayAbility 인스턴스화)
    int32 SkillId = SourceInfo->Genetic.ExpressedBasicSkill
    GiveSkillAbility(SkillId)

    // 6. 장비 스킬 부여
    for (Slot in SourceInfo->Equipment):
        for (SkillId in Slot.GrantedSkillIds):
            GiveSkillAbility(SkillId)

    // 7. 위치는 호출자(GameMode의 SpawnTeamPawns)가 SpawnActor 시점에 결정.
    //    Pawn::InitializeForMatch는 위치를 안 건드림.
    //    이유: Self-play (같은 UHeroInfo 인스턴스 양 팀 공유)에서
    //         Context.GetStartPosition(HeroId)이 같은 위치 반환 → 위치 충돌.
    //         위치 책임을 호출자에 위임하면 SpawnActor의 Pos가 곧 위치.
    //    (UE 표준: Pawn 자기 위치 안 결정, GameMode/Spawn 책임)


TearDownAfterMatch():
    // 모든 ActiveGameplayEffect 제거
    AbilitySystemComponent->RemoveActiveGameplayEffectBySourceEffect(...)
    // 또는 매치 전용 그룹 태그 기반 일괄 제거
    
    // 부여한 어빌리티 제거
    AbilitySystemComponent->ClearAllAbilities()

    // 임시 태그 제거 (영구 태그 = 클래스/역할은 유지)
    AbilitySystemComponent->RemoveLooseGameplayTag(FCombatTags::State_Alive)
    AbilitySystemComponent->RemoveLooseGameplayTag(FCombatTags::State_Dead)
    // 등등


IsAlive():
    return AbilitySystemComponent->HasMatchingGameplayTag(FCombatTags::State_Alive)
        && !AbilitySystemComponent->HasMatchingGameplayTag(FCombatTags::State_Dead)
```

### 생성자
```cpp
AHeroPawn::AHeroPawn()
{
    PrimaryActorTick.bCanEverTick = false;   // CLAUDE.md 규칙 — 직접 Tick 안 함

    MeshComponent = CreateDefaultSubobject<USkeletalMeshComponent>(TEXT("MeshComponent"));
    RootComponent = MeshComponent;

    AbilitySystemComponent = CreateDefaultSubobject<UAbilitySystemComponent>(TEXT("AbilitySystemComponent"));
    AbilitySystemComponent->SetIsReplicated(true);
    AbilitySystemComponent->SetReplicationMode(EGameplayEffectReplicationMode::Minimal);

    Attributes = CreateDefaultSubobject<UHeroAttributeSet>(TEXT("Attributes"));
}
```

## 1.7 `FMatchContext` (매치 컨텍스트)

매치 한 번의 모든 정보를 담은 USTRUCT. 시뮬레이션 전반에서 참조.

```cpp
// Source/FantasyManager/Public/Combat/MatchContext.h
#pragma once

#include "CoreMinimal.h"
#include "MatchContext.generated.h"

class UHeroInfo;
class AHeroPawn;

USTRUCT(BlueprintType)
struct FANTASYMANAGER_API FTeamSnapshot
{
    GENERATED_BODY()

    UPROPERTY() FGuid PlayerId;
    UPROPERTY() FString PlayerNickname;
    UPROPERTY() TArray<TObjectPtr<UHeroInfo>> Heroes;   // 5명. SourceInfo 참조
    UPROPERTY() TArray<TObjectPtr<AHeroPawn>> Pawns;    // 매치 인스턴스
    UPROPERTY() TArray<FVector> StartPositions;          // 영웅별 시작 위치 (드래그앤드롭 결과)
    UPROPERTY() TArray<int32> HeroRoleIds;               // 영웅별 역할
    UPROPERTY() int32 TeamInstructionPresetId = 0;       // 팀 지침 프리셋
};

USTRUCT(BlueprintType)
struct FANTASYMANAGER_API FMatchContext
{
    GENERATED_BODY()

    UPROPERTY() FGuid MatchId;
    UPROPERTY() int32 MatchSeed = 0;          // 결정성 RNG 시드 (서버 발급)
    UPROPERTY() int32 CurrentRound = 0;       // 0 = 시작 전, 1~3 = 라운드, -1 = 종료

    UPROPERTY() FDateTime StartTime;          // 매치 시작 UTC

    UPROPERTY() FTeamSnapshot TeamA;          // 공격자 / Player A
    UPROPERTY() FTeamSnapshot TeamB;          // 방어자 / Player B

    // 매치 모드
    UPROPERTY() bool bIsAsync = false;        // true = 비동기 PvP, false = 동기 PvP

    // 헬퍼
    FGuid GetCurrentPlayerId() const;         // 매치 시점 "내" 플레이어 ID
    int32 GetRoleForHero(const FGuid& HeroId) const;
    FVector GetStartPosition(const FGuid& HeroId) const;
    AHeroPawn* GetPawnForHero(const FGuid& HeroId) const;
    TArray<AHeroPawn*> GetAllPawns() const;
    TArray<AHeroPawn*> GetEnemyPawnsOf(const FGuid& HeroId) const;
    TArray<AHeroPawn*> GetAllyPawnsOf(const FGuid& HeroId) const;
};
```

→ `FMatchContext`는 매치 진입 시 `UMatchSubsystem` (§2)이 생성, 매치 종료 시 폐기.

## 1.8 `FCombatRng` — 결정성 RNG 헬퍼

**GAS와의 관계**: GAS 자체는 RNG 정책에 중립이라 결정성 RNG와 완벽 호환. 단 표준 관용구가 글로벌 RNG(`FMath::FRand`)라 무심코 쓰면 비결정성. 모든 매치 RNG는 이 헬퍼를 통해 명시 사용.

**금지 패턴** (코드 리뷰에서 점검):
- `FMath::Rand()`, `FMath::FRand()`, `FMath::RandRange()` 직접 호출 — GameplayEffect / Ability / Subsystem 어디서든 금지
- `FGameplayEffectModifierMagnitude`의 random range 사용 — 사용 시 우리 RNG로 직접 계산해서 set
- 비동기 `AbilityTask`의 시간 기반 분기 — 자동전투에 필요 없음. 사용 시 결정성 패턴만

```cpp
// Source/FantasyManager/Public/Combat/CombatRng.h
#pragma once

#include "CoreMinimal.h"
struct FMatchContext;

namespace FCombatRng
{
    /** 매치 + 라운드의 RNG 스트림 가져오기 (캐시) */
    FANTASYMANAGER_API FRandomStream& GetStream(FMatchContext& Context, int32 RoundIndex);

    /** 시드 기반 미스 판정 — 명중률 % (0~100) */
    FANTASYMANAGER_API bool RollHit(FRandomStream& Rng, float HitChancePercent);

    /** 시드 기반 크리티컬 판정 */
    FANTASYMANAGER_API bool RollCritical(FRandomStream& Rng, float CritChancePercent);

    /** 가중 추첨 (§4 의사결정 등) */
    FANTASYMANAGER_API int32 WeightedPick(FRandomStream& Rng, const TArray<float>& Weights);
}
```

내부적으로 `TMap<FGuid MatchId, TMap<int32 Round, FRandomStream>>` 캐시 가능 (또는 호출자가 stream 보유).

**원칙**: GAS의 `UGameplayEffectExecutionCalculation` 안에서 데미지/효과 굴림은 모두 이 헬퍼 사용. GAS 기본 RNG 사용 금지.

## 1.9 GAS 초기화 (모듈 StartupModule)

```cpp
// FantasyManager.cpp
void FFantasyManagerModule::StartupModule()
{
    UAbilitySystemGlobals::Get().InitGlobalData();
    // ...기존 코드
}
```

→ GAS의 TargetData / EffectContext 직렬화에 필요.

## 1.10 검증 함수 정리

| 함수 | 책임 |
|---|---|
| `AHeroPawn::IsAlive()` | State.Alive 태그 보유 + State.Dead 미보유 |
| `UHeroAttributeSet::PreAttributeChange()` | Health/Stamina clamp |
| `FMatchContext::GetPawnForHero(HeroId)` | nullptr 반환 시 매치에 없는 영웅 |

## 1.11 단위 테스트 (권장)

```
TEST: HeroPawn_InitializeForMatch_SetsAttributesFromCharacterData
    SourceInfo = 1G hero (CharacterId=1)
    Pawn->InitializeForMatch(SourceInfo, Context)
    expect Pawn->Attributes->GetHealth() == CharData(1).BaseHP * LevelMul(1)
    expect Pawn->Attributes->GetAttack() == CharData(1).BaseAttack
    expect Pawn->IsAlive() == true
    expect ASC has Combat.Class.<X> 태그
    expect ASC has Combat.Role.<Y> 태그

TEST: HeroPawn_TakingFatalDamage_TransitionsToDead
    Pawn->Attributes->SetHealth(10)
    GameplayEffect with IncomingDamage=100 apply
    expect Pawn->Attributes->GetHealth() == 0
    expect ASC has State.Dead
    expect Pawn->IsAlive() == false

TEST: HeroPawn_TearDownAfterMatch_ClearsActiveEffects
    버프 효과 적용 후
    Pawn->TearDownAfterMatch()
    expect ASC has no ActiveGameplayEffects
    expect ASC has no temporary tags

TEST: CombatRng_SameSeed_SameSequence
    Stream1 = GetStream(ctx, 1)
    Stream2 = GetStream(ctx with same MatchSeed, 1)
    for i in 0..100:
        expect Stream1.FRand() == Stream2.FRand()

TEST: CombatRng_RollHit_Statistical
    HitChance = 75%, 10000 trials
    hitCount = count(RollHit(rng, 75) for i in 0..10000)
    expect hitCount / 10000 in [0.72, 0.78]
```

## 1.12 구현 순서 권장

1. `FantasyManager.Build.cs` — GameplayAbilities/Tags/Tasks 의존성 추가 (사용자 확인)
2. 로그 카테고리 추가 (LogCombat, LogMatch) — `FantasyManagerLog.h`, `FantasyManager.cpp`
3. `CombatGameplayTags.h/.cpp` — native 태그 선언/정의
4. `UHeroAttributeSet` — 어트리뷰트 + PreAttributeChange + PostGameplayEffectExecute
5. `FMatchContext` + `FTeamSnapshot` — 매치 컨텍스트 USTRUCT
6. `FCombatRng` — 결정성 RNG 헬퍼
7. `AHeroPawn` 본격 구현 (AbilitySystemComponent 부착, InitializeForMatch, TearDownAfterMatch, IsAlive)
8. `FantasyManagerModule::StartupModule()` — `InitGlobalData` 추가
9. 빌드 + 에디터 재시작 (CLAUDE.md 규칙 — GAS 모듈 첫 도입이라 필수)
10. (선택) 단위 테스트 1~2개

## 1.13 미결정 / 명세 작성 중 발견

- **CharacterTable.csv 확장**: `BaseAttackRange` 컬럼 추가 필요 (§7 마이그레이션 시점). 메시 경로(`MeshPath` → `Mesh: TSoftObjectPtr<USkeletalMesh>`)는 이미 §4 명세에 있음 — InitializeForMatch에서 `LoadSynchronous` 사용
- **장비 효과 적용**: GameplayEffect로 stat 보너스. 별도 명세 (§5 또는 별도)
- **클래스/역할 → 어트리뷰트 보정**: 예: Warrior 클래스가 Defense +20%. ClassTable에 어트리뷰트 보정 컬럼 추가? — §7 결정
- **MaxHealth Level 보정 공식**: `LevelMultiplier(Level)` — 잠정 `1 + (Level-1) * 0.1`. ConstantTable 키로
- **AbilitySystemComponent ReplicationMode**: Minimal 잠정. 동기 PvP 인프라 시점 재검토
- **태그 추가 방식**: v1 = Native만. `.ini` 도입 시점은 디자이너 동료 합류 또는 콘텐츠 태그 양 증가 시 (§1.4 태그 추가 정책 참조)
- **AttributeSet의 GAS RepNotify**: Replicated 마크업은 동기 PvP 대비. MVP 단계에선 사용 안 함 (단일 머신)
- **시드 RNG와 GAS Execution Calc 통합 디테일**: §3 시뮬레이션 + §5 Ability/Effect 작성 시 구체화
- **GAS 안의 글로벌 RNG 사용 정적 검사**: 코드 리뷰 / lint 룰로 `FMath::Rand*()` 금지 강제 (자동화 가능 여부 검토)
- **자산 비동기 preload 시스템** (CLAUDE.md "Async asset loading by default" 룰 적용):
  - **메시 / 사운드 / 이펙트** 등 큰 자산은 매치 진입 직전 비동기 preload
  - 책임: `UMatchSubsystem` 또는 신규 `UAssetPreloadSubsystem` (§2 매치 흐름에서 정식 정의)
  - preload 시점 후보:
    1. 덱 선택 화면 진입 시 — 가장 안전 (시간 충분)
    2. 매칭 성공 직후 — 5명 확정된 시점
    3. 포메이션 화면 — 가장 늦은 마지노선
  - 잠정 추천: **매칭 성공 직후** (포메이션 화면 진입 전)
  - InitializeForMatch는 preload 완료를 가정하고 `Get()`만 사용. 누락 시 fallback 동기 로딩 + Warning 로그
  - `TSoftObjectPtr` 형식으로 보유, `FStreamableManager::RequestAsyncLoad` 사용

## 1.14 매치 치트 (UGeneticsCheatManager 확장)

§5에서 본격 매치 치트가 다뤄지지만, **매치 강제 종료 치트는 §1 자리잡기 단계에 추가** (개발 중 매치 흐름 빠르게 테스트하기 위해).

```cpp
// UGeneticsCheatManager에 추가 (총 10개)
UFUNCTION(Exec, Category="Cheat|Combat")
void Cheat_EndMatchNow();
```

**동작**:
- 현재 진행 중 매치 즉시 종료
- 현재 시점의 누적 HP 합으로 즉시 승부 판정
- MatchEnd 상태로 전환 → 결과 화면 표시
- 라운드 중에 호출돼도 OK (다음 라운드 안 진행)

**의사코드** (`UCombatCheatManager_Impl` — UGeneticsSubsystem 또는 신규 UCombatSubsystem):
```
Cheat_EndMatchNow():
    UMatchSubsystem* Match = GetSubsystem<UMatchSubsystem>()
    if Match->GetCurrentState() == EMatchState::None:
        LogCombat Warning "No active match to end"
        return
    Match->ForceEndMatchAtCurrentState()
```

**`UMatchSubsystem` 신규 함수** (§2에서 정식 정의):
```cpp
/** 현재 매치를 강제 종료. 현재 상태의 누적 HP로 승부 판정 */
void ForceEndMatchAtCurrentState();
```

**향후 매치 치트 분리**: `UGeneticsCheatManager`가 매치 치트까지 갖는 게 어색해지면 다음 옵션:
- 통합 `UMasterCheatManager`로 rename
- `UGeneticsCheatManager` + `UCombatCheatManager` 별도 + PlayerController에 통합 dispatch (UE의 CheatClass는 단 하나라 dispatch 필요)

v1엔 `UGeneticsCheatManager`에 추가. 분리는 매치 치트가 5개 이상으로 늘어날 때 검토.

---

# §2. 매치 상태 머신 + UMatchSubsystem

> ADR 2026-05-28 두 건 적용:
> - 매치 프레임워크 구조: `AMatchGameMode` + `AMatchGameState` + `UMatchSubsystem` + `ASpectatorPawn`
> - PvP 모드 통합: 동기/비동기 같은 로직 + NetMode 자동 분기 + stub 패턴

## 2.1 파일/폴더 구조

```
Source/FantasyManager/
  Public/
    Match/
      MatchEnums.h               — EMatchState, EMatchMode, EMatchOutcome
      MatchTypes.h               — FMatchStartParams, FMatchResult, FDefenderSetup
      MatchGameMode.h            — AMatchGameMode (서버 권한, Tick 책임)
      MatchGameState.h           — AMatchGameState (Replicated)
      MatchSpectatorPawn.h       — AMatchSpectatorPawn (관전 카메라 자리잡기)
      MatchSubsystem.h           — UMatchSubsystem (매치 외부 관리)
      AssetPreloadSubsystem.h    — UAssetPreloadSubsystem
  Private/
    Match/ — 동일 미러링
```

## 2.2 매치 상태 enum + 모드 enum

`Source/FantasyManager/Public/Match/MatchEnums.h`:

```cpp
UENUM(BlueprintType)
enum class EMatchState : uint8
{
    None,                    // 매치 외 (로비 모드)
    Matchmaking,             // 매칭 대기 중
    Banpick,                 // 동기 PvP 전용 — 양쪽 동시 밴/픽
    DefenderSetupReveal,     // 비동기 PvP 전용 — 방어자 setup 노출
    FormationTacticSetup,    // 배치 + 영웅 역할 + 팀 지침 + 영웅 작전
    RoundInProgress,         // 1분 자동전투 (시뮬 진행)
    TacticEdit,              // 라운드 사이 30초 수정
    MatchEnd,                // 매치 종료, 결과 판정 완료
    Reward,                  // 보상 정산
};

UENUM(BlueprintType)
enum class EMatchMode : uint8
{
    SyncPvP,                 // 동기 PvP (실시간 1v1, ListenServer/Dedicated)
    AsyncPvP,                // 비동기 PvP (방어자 setup, Standalone)
};

UENUM(BlueprintType)
enum class EMatchOutcome : uint8
{
    InProgress,
    Win,
    Lose,
    Draw,
    ForcedEnd,               // 치트 / 연결 끊김 등
};
```

상태 전이 그래프:

```
None
 └→ Matchmaking
     ├→ (Sync)  Banpick               → FormationTacticSetup
     └→ (Async) DefenderSetupReveal   → FormationTacticSetup
                                          ↓
                                  RoundInProgress (1라운드)
                                          ↓
                                  TacticEdit (30초)
                                          ↓
                                  RoundInProgress (2라운드)
                                          ↓ ... (3라운드 옵션)
                                          ↓
                                       MatchEnd
                                          ↓
                                       Reward
                                          ↓
                                       None
```

## 2.3 `UMatchSubsystem` — 매치 외부 관리

매치 외부 책임. 매칭 큐 / `OpenLevel` / 보상 정산 / 로비 복귀. **매치 진행 자체는 `AMatchGameMode`에 위임** (ADR 2026-05-28).

```cpp
UCLASS()
class FANTASYMANAGER_API UMatchSubsystem : public UGameInstanceSubsystem
{
    GENERATED_BODY()

public:
    // === 매치 시작 ===
    /** 매칭 대기열 진입. 콜백으로 매칭 성공 통보 */
    UFUNCTION(BlueprintCallable, Category="Match")
    void RequestMatchmaking(EMatchMode Mode);

    /** 매칭 성공 → preload → OpenLevel(MatchMap) */
    void StartMatch(const FMatchStartParams& Params);

    UFUNCTION(BlueprintPure, Category="Match")
    const FMatchContext& GetCurrentMatchContext() const;

    UFUNCTION(BlueprintPure, Category="Match")
    bool IsInMatch() const;

    // === 매치 종료 (AMatchGameMode가 호출) ===
    void HandleMatchEnded(const FMatchResult& Result);

    // === 델리게이트 ===
    DECLARE_DYNAMIC_MULTICAST_DELEGATE_OneParam(FOnMatchFound, const FMatchStartParams&, Params);
    UPROPERTY(BlueprintAssignable) FOnMatchFound OnMatchFound;

    DECLARE_DYNAMIC_MULTICAST_DELEGATE_OneParam(FOnMatchEnded, const FMatchResult&, Result);
    UPROPERTY(BlueprintAssignable) FOnMatchEnded OnMatchEnded;

protected:
    UPROPERTY() FMatchContext CurrentMatch;
    UPROPERTY() bool bIsInMatch = false;

    // === stub 함수 (v2에 인프라 들어오면 내부만 교체) ===
    /** v1: 즉시 더미 상대 반환 또는 PIE 2nd client 연결. v2: 매칭 서버 HTTP 호출 */
    void Stub_RequestMatchmakingServer(EMatchMode Mode);

    /** v1: 로컬 SaveGame / 더미. v2: 백엔드 HTTP */
    FDefenderSetup Stub_FetchDefenderSetup(FGuid OpponentId);
};
```

### 매칭 + 시작 흐름 (의사코드)

```
RequestMatchmaking(Mode):
    Stub_RequestMatchmakingServer(Mode)
    // v1 stub은 즉시 OnMatchFound 발동, v2는 비동기 콜백

Stub_RequestMatchmakingServer(Mode):
    // v1: Self-play stub — 사용자 덱 영웅을 양쪽 팀에 복사
    //   선택 이유 (vs PIE 2nd client): 단일 PIE 검증 가능, 메타 게임 미진행에서도 시뮬 검증
    //   v2: 매칭 서버 HTTP 호출로 교체
    UHeroCollectionSubsystem* HeroSS = GetGameInstance()->GetSubsystem<UHeroCollectionSubsystem>()
    
    MyDeck = HeroSS ? HeroSS->GetAllHeroes() : []
    if MyDeck.Num() > 5: MyDeck.SetNum(5)   // 잠정 5명 (덱 정식 구현 전엔 전체 컬렉션)
    
    // Fallback: 컬렉션 비어있으면 CharacterTable 1~3번으로 더미 영웅 생성
    if MyDeck.Num() == 0:
        MyDeck = GenerateDummyHeroes_FromCharacterTable()   // 잠정 3명
        UE_LOG(LogMatch, Warning, "Stub: empty collection, using CharacterTable dummies")
    
    // Self-play: 양 팀에 같은 영웅 공유
    // TODO: UHeroInfo 인스턴스 공유 위험 — §3 시뮬 명세 시점에 deep-copy 필요 여부 재검토
    Params = FMatchStartParams{
        MatchId   = NewGuid(),
        MatchSeed = FMath::Rand(),   // ADR 2026-05-27 예외 — 시드 생성용 OK
        Mode      = Mode,
        MyDeck    = MyDeck,
        EnemyHeroes = MyDeck         // Self-play
    }
    OnMatchFound.Broadcast(Params)
    StartMatch(Params)

OnMatchFoundHandler(Params):
    StartMatch(Params)

StartMatch(Params):
    bIsInMatch = true
    CurrentMatch = MakeMatchContext(Params)
    
    // 1. 적 영웅 자산 preload (사용자 덱은 메인 메뉴에서 이미 로드됨, 중복 자동 처리)
    UAssetPreloadSubsystem* Preload = GetGameInstance()->GetSubsystem<UAssetPreloadSubsystem>()
    Preload->PreloadHeroes(Params.EnemyHeroes, FOnPreloadComplete::CreateUObject(this, &UMatchSubsystem::OnPreloadComplete))

OnPreloadComplete():
    // 2. 매치 맵으로 전환 — NetMode에 따라 자동 분기
    //   동기 PvP: ListenServer URL + ?listen 옵션 (v1) → v2엔 데디서버
    //   비동기 PvP: Standalone OpenLevel
    UGameplayStatics::OpenLevel(World, MatchMapName, true, BuildOpenLevelOptions(CurrentMatch))

HandleMatchEnded(Result):
    // 3. 보상 정산
    UPlayerInfoSubsystem* Player = GetGameInstance()->GetSubsystem<UPlayerInfoSubsystem>()
    Player->AddGold(Result.GoldReward)
    Player->AddEssence(EHeritageEssenceType::X, Result.EssenceReward)
    // 랭킹 포인트 — v2에 백엔드 RPC. v1엔 SaveGame stub
    
    // 4. 로비 복귀 — 자산은 영구 보유 (다음 매치/컬렉션 화면에서 즉시 사용, v1 정책)
    UGameplayStatics::OpenLevel(World, MetaMapName)
    
    OnMatchEnded.Broadcast(Result)
    bIsInMatch = false
```

## 2.4 `AMatchGameMode` + `AMatchGameState`

### `AMatchGameMode` — 매치 진행 (서버 권한, Tick)

```cpp
UCLASS()
class FANTASYMANAGER_API AMatchGameMode : public AGameModeBase
{
    GENERATED_BODY()

public:
    AMatchGameMode();

    virtual void Tick(float DeltaSeconds) override;
    virtual void BeginPlay() override;

    // === 상태 전이 ===
    UFUNCTION(BlueprintCallable, Category="Match")
    void TransitionToState(EMatchState NewState);

    /** Cheat_EndMatchNow 연결점 — 현재 상태에서 즉시 종료 + 결과 판정 */
    UFUNCTION(Exec, BlueprintCallable, Category="Match|Cheat")
    void ForceEndMatchAtCurrentState();

    // === 라운드 ===
    void StartRound(int32 RoundIndex);
    void EndRound(int32 RoundIndex);
    void StartTacticEdit();
    void EndTacticEdit();

    // === 배속 (비동기 PvP 전용) ===
    UFUNCTION(BlueprintCallable, Category="Match")
    void SetSpeedMultiplier(float NewMultiplier);

    // === 매치 종료 ===
    void EndMatch(EMatchOutcome Outcome);

    // === 델리게이트 ===
    DECLARE_DYNAMIC_MULTICAST_DELEGATE_OneParam(FOnMatchStateChanged, EMatchState, NewState);
    DECLARE_DYNAMIC_MULTICAST_DELEGATE_OneParam(FOnRoundStart, int32, RoundIndex);
    DECLARE_DYNAMIC_MULTICAST_DELEGATE_OneParam(FOnRoundEnd, int32, RoundIndex);
    DECLARE_DYNAMIC_MULTICAST_DELEGATE_OneParam(FOnTacticEditStart, float, DurationSeconds);
    DECLARE_DYNAMIC_MULTICAST_DELEGATE_OneParam(FOnMatchEndedEvent, const FMatchResult&, Result);

    UPROPERTY(BlueprintAssignable) FOnMatchStateChanged OnMatchStateChanged;
    UPROPERTY(BlueprintAssignable) FOnRoundStart OnRoundStart;
    UPROPERTY(BlueprintAssignable) FOnRoundEnd OnRoundEnd;
    UPROPERTY(BlueprintAssignable) FOnTacticEditStart OnTacticEditStart;
    UPROPERTY(BlueprintAssignable) FOnMatchEndedEvent OnMatchEndedEvent;

protected:
    /** UMatchSubsystem이 OpenLevel 전 전달 (URL parameter 또는 GameInstance 보유) */
    UPROPERTY() FMatchContext MatchContext;
};
```

생성자:
```cpp
AMatchGameMode::AMatchGameMode()
{
    PrimaryActorTick.bCanEverTick = true;     // 매치 시간 누적 + 시뮬 호출
    GameStateClass = AMatchGameState::StaticClass();
    DefaultPawnClass = AMatchSpectatorPawn::StaticClass();
    // PlayerControllerClass = AFantasyManagerPlayerController::StaticClass();  // 향후
}
```

### Tick (의사코드 — 배속 적용 핵심)

```
Tick(DeltaSeconds):
    AMatchGameState* GS = GetGameState<AMatchGameState>()
    if not IsValid(GS): return
    
    switch GS->MatchState:
      case RoundInProgress:
        // 매치 시간 누적 + 배속 곱 — 동기 PvP는 1.0 고정, 비동기는 1.0/2.0/4.0
        const float Effective = DeltaSeconds * GS->SpeedMultiplier
        GS->MatchElapsedTime += Effective
        
        // 시뮬 호출 (§3 시뮬레이션 명세) — v1 §2 단계엔 stub
        UCombatSubsystem* Combat = GetGameInstance()->GetSubsystem<UCombatSubsystem>()
        if IsValid(Combat):
            Combat->SimulateTick(MatchContext, Effective)
        
        // 도트 누적기는 MatchElapsedTime 기반이라 배속 자동 적용 (§3에서 처리)
        
        // 누적 HP 갱신 (UI 실시간 표시)
        GS->TeamAAccumulatedHP = SumHP(MatchContext.TeamA)
        GS->TeamBAccumulatedHP = SumHP(MatchContext.TeamB)
        
        // 라운드 마감 체크
        if GS->MatchElapsedTime >= GetRoundLengthSeconds():   // 잠정 60s
            EndRound(GS->CurrentRound)
        elif IsAnyTeamWiped():
            EndRound(GS->CurrentRound)
        break
      
      case TacticEdit:
        // 사용자 입력 시간 — 배속 X. Raw DeltaTime 누적.
        // Replicated 변수라 동기 PvP 시 양 클라 UI 카운트다운 자동 동기.
        // 사용자 Ready 버튼은 GS->TacticEditElapsed를 GetTacticEditSeconds()로 설정해 조기 종료.
        GS->TacticEditElapsed += DeltaSeconds
        if GS->TacticEditElapsed >= GetTacticEditSeconds():   // 잠정 30s
            EndTacticEdit()
        break
      
      // 그 외 상태는 Tick에서 처리 X (사용자 입력 / 외부 콜백 의존)
      default:
        break
```

### 매치 초기화 + 영웅 Pawn spawn (의사코드)

`UMatchSubsystem` ↔ `AMatchGameMode` 통신 = **GameInstance 보관** (옵션 A).
선택 이유 (옵션 B URL parameter / C TMap 대비):
- v1 단일 머신 / 단일 매치 — 글로벌 단일 매치 가정 OK
- USTRUCT 그대로 보관 가능 (URL parameter는 문자열 한계)
- v2 데디서버 도입 시 매치당 별도 프로세스 패턴 채택 시 인터페이스 그대로 유지 — 마이그레이션 비용 거의 0

```
BeginPlay():
    Super::BeginPlay()
    
    UMatchSubsystem* MatchSS = GetGameInstance()->GetSubsystem<UMatchSubsystem>()
    if not IsValid(MatchSS) or not MatchSS->IsInMatch():
        UE_LOG(LogMatch, Error, "AMatchGameMode::BeginPlay — UMatchSubsystem not in match")
        return
    
    InitializeMatch(MatchSS->GetCurrentMatchContext())

InitializeMatch(Context):
    MatchContext = Context   // 복사 — 서버 보유 (§2.13 MatchContext Replication 패턴)
    
    AMatchGameState* GS = GetGameState<AMatchGameState>()
    GS->MatchMode = MatchContext.bIsAsync ? AsyncPvP : SyncPvP
    GS->CurrentRound = 0
    
    // §2.2 그래프 단계별 전이 (CanTransitionTo 통과)
    TransitionToState(Matchmaking)   // 매칭 끝났지만 graph 통과
    TransitionToState(GS->MatchMode == SyncPvP ? Banpick : DefenderSetupReveal)
    TransitionToState(FormationTacticSetup)
    // FormationTacticSetup 진입 시 SpawnHeroPawns 호출됨 (switch case)
    // v1엔 UI 단계 자동 진행 — UI 명세 시점에 사용자 입력 대기 추가
    TransitionToState(RoundInProgress)

SpawnHeroPawns():
    // 잠정 배치 — 좌측 / 우측 진영 (디자인 §3.3 배치 구역)
    // v1엔 자동, v2 UI 추가 시 사용자 드래그
    LeftCenter  = FVector(-1000.0f, 0.0f, 100.0f)
    RightCenter = FVector( 1000.0f, 0.0f, 100.0f)
    SpawnTeamPawns(MatchContext.TeamA, LeftCenter)
    SpawnTeamPawns(MatchContext.TeamB, RightCenter)

SpawnTeamPawns(Team, ZoneCenter):
    N = Team.Heroes.Num()
    for i in 0..N:
        Hero = Team.Heroes[i]
        if not IsValid(Hero): continue
        
        // 잠정 자동 배치 — ZoneCenter 주변 직선
        Pos = ZoneCenter + FVector(0, (i - N*0.5) * 200, 0)
        
        Pawn = SpawnActor<AHeroPawn>(Pos, AlwaysSpawn)
        if not IsValid(Pawn): continue
        
        Pawn->InitializeForMatch(Hero, MatchContext)   // §1.6 본격 초기화
        Team.Pawns.Add(Pawn)
        Team.StartPositions.Add(Pos)
```

### 상태 전이 + 라운드 흐름 (의사코드)

```
TransitionToState(NewState):
    AMatchGameState* GS = GetGameState<AMatchGameState>()
    EMatchState OldState = GS->MatchState
    
    if not CanTransitionTo(OldState, NewState):
        UE_LOG(LogMatch, Warning, "Invalid transition: %s → %s", OldState, NewState)
        return
    
    GS->MatchState = NewState
    UE_LOG(LogMatch, "Transition: %s → %s", OldState, NewState)
    OnMatchStateChanged.Broadcast(NewState)
    
    switch NewState:
      case FormationTacticSetup:
        SpawnHeroPawns()
        break
      case RoundInProgress:
        StartRound(GS->CurrentRound + 1)
        break
      case TacticEdit:
        StartTacticEdit()
        break
      case MatchEnd:
        EndMatch(DetermineOutcome())
        break

StartRound(RoundIndex):
    AMatchGameState* GS = GetGameState<AMatchGameState>()
    GS->CurrentRound = RoundIndex
    MatchContext.CurrentRound = RoundIndex   // §3.8 FCombatRng::GetStream 라운드 시드 갱신 (라운드 간 결정성 분리)
    GS->MatchElapsedTime = 0.0f
    // 사망 영웅은 다음 라운드 미참여 (HP 누적, 사망은 매치 종료까지)
    OnRoundStart.Broadcast(RoundIndex)

EndRound(RoundIndex):
    OnRoundEnd.Broadcast(RoundIndex)
    
    // 한쪽 전멸 시 → 매치 즉시 종료 (사망 영웅 부활 X, 남은 라운드 의미 없음)
    if IsAnyTeamWiped():
        TransitionToState(MatchEnd)
        return
    
    if RoundIndex >= GetMaxRounds():   // 잠정 3
        TransitionToState(MatchEnd)
    else:
        TransitionToState(TacticEdit)

StartTacticEdit():
    AMatchGameState* GS = GetGameState<AMatchGameState>()
    GS->TacticEditElapsed = 0.0f
    OnTacticEditStart.Broadcast(GetTacticEditSeconds())   // 잠정 30s
    // 카운트다운 자체는 Tick에서 GS->TacticEditElapsed 누적으로 처리

EndTacticEdit():
    TransitionToState(RoundInProgress)

ForceEndMatchAtCurrentState():
    AMatchGameState* GS = GetGameState<AMatchGameState>()
    if GS->MatchState == None or GS->MatchState == MatchEnd:
        UE_LOG(LogCombat, Warning, "Cheat_EndMatchNow — no active match to end")
        return
    
    // Tick에서 RoundInProgress/TacticEdit 진행 중이었어도 MatchEnd 전이 즉시 중단됨
    EndMatch(EMatchOutcome::ForcedEnd)

EndMatch(Outcome):
    AMatchGameState* GS = GetGameState<AMatchGameState>()
    
    // 정상 경로 (TransitionToState(MatchEnd) → switch case → 여기)는 이미 broadcast됨.
    // ForceEnd 경로 (TransitionToState 우회 직접 호출)는 broadcast 누락 위험 → 명시 발동 + 중복 방지.
    const bool bAlreadyInMatchEnd = (GS->MatchState == MatchEnd)
    GS->MatchState = MatchEnd
    GS->Outcome = Outcome
    if not bAlreadyInMatchEnd:
        OnMatchStateChanged.Broadcast(MatchEnd)
    
    // 영웅 Pawn 정리 — World 소멸 전 명시 TearDown
    // OpenLevel(Lobby_Default) 시 World 소멸로 GC되지만, ASC TearDown 보장 + 명확성 위해 명시.
    for Pawn in MatchContext.GetAllPawns():
        if IsValid(Pawn):
            Pawn->TearDownAfterMatch()   // §1.6 — ActiveEffect / 임시 태그 정리
            Pawn->Destroy()
    
    const FMatchResult Result = ComputeResult(MatchContext, GS)
    
    // UMatchSubsystem에 위임 → 보상 정산 → 로비 복귀
    UMatchSubsystem* MatchSS = GetGameInstance()->GetSubsystem<UMatchSubsystem>()
    if IsValid(MatchSS):
        MatchSS->HandleMatchEnded(Result)
    
    OnMatchEndedEvent.Broadcast(Result)
```

### `AMatchGameState` — Replicated 매치 상태

```cpp
UCLASS()
class FANTASYMANAGER_API AMatchGameState : public AGameStateBase
{
    GENERATED_BODY()

public:
    UPROPERTY(Replicated, BlueprintReadOnly, Category="Match")
    EMatchState MatchState = EMatchState::None;

    UPROPERTY(Replicated, BlueprintReadOnly, Category="Match")
    EMatchMode MatchMode = EMatchMode::AsyncPvP;

    UPROPERTY(Replicated, BlueprintReadOnly, Category="Match")
    int32 CurrentRound = 0;

    UPROPERTY(Replicated, BlueprintReadOnly, Category="Match")
    float MatchElapsedTime = 0.0f;       // 현재 라운드 경과 (배속 적용 후)

    UPROPERTY(Replicated, BlueprintReadOnly, Category="Match")
    float TacticEditElapsed = 0.0f;      // TacticEdit 단계 경과 (배속 X, Raw DeltaTime)

    UPROPERTY(Replicated, BlueprintReadOnly, Category="Match")
    float SpeedMultiplier = 1.0f;        // 1.0 / 2.0 / 4.0 (비동기만 가변)

    UPROPERTY(Replicated, BlueprintReadOnly, Category="Match")
    float TeamAAccumulatedHP = 0.0f;     // 누적 HP (승부 판정 + UI)

    UPROPERTY(Replicated, BlueprintReadOnly, Category="Match")
    float TeamBAccumulatedHP = 0.0f;

    UPROPERTY(BlueprintReadOnly, Category="Match")
    EMatchOutcome Outcome = EMatchOutcome::InProgress;

    virtual void GetLifetimeReplicatedProps(TArray<FLifetimeProperty>& OutLifetimeProps) const override;
};
```

→ Replicated UPROPERTY들은 `NM_Standalone`(비동기)에선 자동 무동작, `NM_ListenServer/Dedicated`(동기)에선 자동 활성. **같은 코드 양 모드 호환** (ADR 2026-05-28).

## 2.5 `AMatchSpectatorPawn` — 관전 카메라 자리잡기

자동전투는 플레이어가 직접 조작 X → 관전 카메라만 필요. v1엔 자리잡기, 실 동작은 v2 BP에서 확장.

```cpp
UCLASS()
class FANTASYMANAGER_API AMatchSpectatorPawn : public ASpectatorPawn
{
    GENERATED_BODY()

public:
    AMatchSpectatorPawn();

    /** 자기 진영 view 자동 세팅 (동기 PvP 시 양 플레이어 각자 다른 시점) */
    UFUNCTION(BlueprintCallable, Category="Spectator")
    void SetupViewForTeam(const FGuid& OwnPlayerId, const FMatchContext& Context);

    /** 배속 토글 (비동기 PvP UI에서 호출 → GameMode로 위임) */
    UFUNCTION(BlueprintCallable, Category="Spectator")
    void RequestSpeedMultiplierChange(float NewMultiplier);
};
```

## 2.6 매치 시작 흐름 — 동기/비동기 분기 (ADR 2026-05-28)

### 동기 PvP (PIE 2-client + ListenServer 검증)

```
[Client A] RequestMatchmaking(SyncPvP)
    ↓
Stub_RequestMatchmakingServer
    v1: PIE 2nd client과 연결 (ListenServer mode)
    v2: 매칭 서버 HTTP 호출 → 양 클라 모두 OnMatchFound
    ↓
StartMatch → PreloadHeroes(EnemyOnly) → OpenLevel(MatchMap)
    ↓
AMatchGameMode::BeginPlay
    ↓
TransitionToState(Banpick)              ← 동기 전용
    ↓ (양쪽 사용자 밴픽 완료)
TransitionToState(FormationTacticSetup)
    ↓ (양쪽 사용자 배치 완료)
TransitionToState(RoundInProgress) — Round 1
    ↓ ... 라운드/TacticEdit 반복
TransitionToState(MatchEnd)
    ↓
UMatchSubsystem::HandleMatchEnded → 보상 → 로비 복귀
```

### 비동기 PvP (단일 PIE Standalone)

```
[Defender — 매치 외 시간]
SetupDefender(...)  → UMatchSubsystem이 SaveGame/HTTP로 등록 (v1: SaveGame stub)

[Attacker]
RequestMatchmaking(AsyncPvP)
    ↓
Stub_RequestMatchmakingServer
    v1: Self-play (사용자 덱 양쪽 복사, 컬렉션 비면 CharacterTable fallback). §2.3 의사코드 참조
    v2: 백엔드 매칭 풀에서 selection
    ↓
StartMatch → PreloadHeroes(EnemyOnly) → OpenLevel(MatchMap, Standalone)
    ↓
AMatchGameMode::BeginPlay
    ↓
TransitionToState(DefenderSetupReveal)   ← 비동기 전용
    ↓ (방어자 setup 노출, 공격자 카운터 작성 완료)
TransitionToState(FormationTacticSetup)
    ↓
RoundInProgress (배속 가능) → TacticEdit ...
    ↓
MatchEnd → HandleMatchEnded
```

## 2.7 라운드 진행 + Tick + 배속 + Timer 정리

| 항목 | 메커니즘 | 배속 영향 |
|---|---|---|
| 매치 시간 누적 (라운드 1분) | `AMatchGameMode::Tick`에서 `MatchElapsedTime += DeltaTime × SpeedMultiplier` | ✅ 적용 |
| 시뮬 호출 (`UCombatSubsystem::SimulateTick`) | Tick에서 `Effective DeltaTime` 전달 | ✅ 적용 |
| 도트 데미지 누적기 (§3 0.5s) | `MatchElapsedTime` 기반 | ✅ 자동 |
| 라운드 사이 30초 수정 | `AMatchGameMode::Tick`에서 `TacticEditElapsed += DeltaTime` (Raw, 배속 X). Replicated → UI 자동 동기 | ❌ 1.0 고정 |
| 매칭 / 밴픽 단계 타이머 | `FTimerManager` (필요 시) | ❌ 1.0 고정 |

> **Tick 누적 통일** (RoundInProgress와 TacticEdit 동일 패턴). 코드 흐름 한 곳에서 모든 상태 진행 읽힘. Replicated 변수라 동기 PvP 시 양 클라 카운트다운 UI 자동 동기 (서버 권한 시간). v2 일시정지 추가 시 Tick 안에서 `if !bPaused` 한 줄로 둘 다 멈춤.

### 배속 제약

```
SetSpeedMultiplier(NewMultiplier):
    AMatchGameState* GS = GetGameState<AMatchGameState>()
    if GS->MatchMode == EMatchMode::SyncPvP:
        UE_LOG(LogMatch, Warning, "SpeedMultiplier rejected — SyncPvP is 1.0 fixed (양 플레이어 동시 관전)")
        return
    GS->SpeedMultiplier = FMath::Clamp(NewMultiplier, 1.0f, 4.0f)
```

> **`World Time Dilation` 사용 X** — UI 애니메이션 / 사운드 / 입력 응답까지 영향. 매치 시뮬만 빠르게 하기 위해 매치 자체 시간 변수로 누적 (ADR 2026-05-28).

## 2.8 자산 preload — `UAssetPreloadSubsystem`

ADR 2026-05-28 Q1 결정 — 매치 외 컨텍스트 재사용 가능 책임이라 별도 Subsystem.

```cpp
UCLASS()
class FANTASYMANAGER_API UAssetPreloadSubsystem : public UGameInstanceSubsystem
{
    GENERATED_BODY()

public:
    DECLARE_DYNAMIC_DELEGATE(FOnPreloadComplete);

    /** 자산 비동기 로드. 한 번 로드된 자산은 게임 종료 시까지 메모리 보유. 같은 자산 재요청 시 즉시 콜백 */
    UFUNCTION(BlueprintCallable, Category="Asset")
    void RequestPreload(const TArray<FSoftObjectPath>& AssetPaths, FOnPreloadComplete OnComplete);

    /** 도메인 헬퍼 — 영웅들의 메시(+향후 사운드/이펙트) 경로 추출 후 RequestPreload */
    UFUNCTION(BlueprintCallable, Category="Asset")
    void PreloadHeroes(const TArray<UHeroInfo*>& Heroes, FOnPreloadComplete OnComplete);

    UFUNCTION(BlueprintPure, Category="Asset")
    bool IsLoading() const;

    /** 디버그 — 현재 로드된 자산 목록 출력 */
    UFUNCTION(Exec, Category="Asset|Debug")
    void DumpLoadedAssets() const;

    /** v2 비상용 (메모리 임계 대응 / 게임 종료 cleanup). v1엔 호출 안 함 */
    UFUNCTION(BlueprintCallable, Category="Asset")
    void ReleaseAll();

protected:
    /** 활성 핸들. 같은 자산 중복 요청 시 기존 핸들 반환 — ref-counting은 FStreamableManager 자동 */
    TMap<FSoftObjectPath, TSharedPtr<FStreamableHandle>> ActiveHandles;
};
```

### 설계 원칙 (v1)
- **한 번 로드된 자산은 게임 종료 시까지 메모리 보유** — 우리 게임 자산이 한정적 (모바일 친화 단순 메시 §4.1, 영웅 풀 v2까지 50~100종 잠정, 합계 ~150MB)
- **Release는 v1에 거의 호출 안 함** — 매번 Release/Reload 시 UI 지연 누적, 모바일 RAM(4-8GB)에 영구 보유 부담 적음
- **중복 요청 자동 처리** — `ActiveHandles` TMap이 `FSoftObjectPath`로 키잉. 같은 자산 두 번 요청 시 두 번째는 이미 로드된 상태로 즉시 콜백

### 동작 (의사코드)

```
RequestPreload(AssetPaths, OnComplete):
    TArray<FSoftObjectPath> NeedsLoad
    for Path in AssetPaths:
        if not ActiveHandles.Contains(Path):
            NeedsLoad.Add(Path)
    
    if NeedsLoad.IsEmpty():
        OnComplete.ExecuteIfBound()      // 모두 이미 로드됨 — 즉시 콜백
        return
    
    FStreamableManager& Streamable = UAssetManager::GetStreamableManager()
    TSharedPtr<FStreamableHandle> Handle = Streamable.RequestAsyncLoad(
        NeedsLoad,
        FStreamableDelegate::CreateLambda([this, NeedsLoad, Handle, OnComplete]() {
            // 콜백에서 ActiveHandles에 등록 (path별 핸들 또는 단일 group handle)
            for Path in NeedsLoad:
                ActiveHandles.Add(Path, Handle)
            OnComplete.ExecuteIfBound()
        })
    )

PreloadHeroes(Heroes, OnComplete):
    TArray<FSoftObjectPath> Paths
    UGameDataSubsystem* GameData = GetGameInstance()->GetSubsystem<UGameDataSubsystem>()
    for Hero in Heroes:
        if not IsValid(Hero): continue
        const FCharacterData* CharData = GameData->GetRow<FCharacterData>(Hero->Genetic.CharacterId)
        if CharData and not CharData->Mesh.IsNull():
            Paths.Add(CharData->Mesh.ToSoftObjectPath())
        // 향후: 사운드, 이펙트, 머터리얼 인스턴스 동일 패턴
    RequestPreload(Paths, OnComplete)
```

### 호출 시점 (단순)

```cpp
// 1. 메인 메뉴 진입 시 (한 번만) — 보유 영웅 전체 preload
TArray<UHeroInfo*> AllOwned = HeroCollectionSS->GetAllHeroes();
Preload->PreloadHeroes(AllOwned, OnAllReady);   // 첫 로딩 화면 동안

// 2. 가챠로 신규 영웅 획득 시 — 추가 preload (기존은 영구 보유)
Preload->PreloadHeroes({NewHero}, OnNewHeroReady);

// 3. 매치 시작 시 — 적 영웅만 preload (사용자 덱은 이미 로드됨, 중복 자동 처리)
Preload->PreloadHeroes(EnemyHeroes, OnEnemyReady);

// 4. Release — v1엔 호출 안 함
```

### §1.6 `AHeroPawn::InitializeForMatch` 변경 없음
`Mesh.Get()`로 즉시 취득. 누락 시 fallback `LoadSynchronous` + Warning (§1.6 패턴 유지). preload가 정상 동작하면 fallback에 빠지지 않음.

> **v2 확장 여지**: spec 마지막 `# v2 확장 여지 (백로그)` 섹션 참조.

## 2.9 매치 강제 종료 + `Cheat_EndMatchNow` 실연결

§1.14에서 placeholder만 박은 치트를 실연결.

### `UGeneticsCheatManager::Cheat_EndMatchNow` 수정

```cpp
void UGeneticsCheatManager::Cheat_EndMatchNow()
{
    UWorld* World = GetWorld();
    if (!IsValid(World))
    {
        UE_LOG(LogCombat, Warning, TEXT("Cheat_EndMatchNow — No World"));
        return;
    }
    
    AMatchGameMode* GM = Cast<AMatchGameMode>(World->GetAuthGameMode());
    if (!IsValid(GM))
    {
        UE_LOG(LogCombat, Warning, TEXT("Cheat_EndMatchNow — Not in a match (no AMatchGameMode)"));
        return;
    }
    
    GM->ForceEndMatchAtCurrentState();
}
```

`AMatchGameMode::ForceEndMatchAtCurrentState`가 다음을 보장:
- 진행 중 라운드 타이머 / 시뮬 중단
- 현재 누적 HP로 승부 판정 (잠정)
- `EMatchOutcome::ForcedEnd`로 종료
- `UMatchSubsystem::HandleMatchEnded` 자동 호출 → 결과 화면 → 로비 복귀

## 2.10 검증 함수

| 함수 | 책임 |
|---|---|
| `AMatchGameMode::CanTransitionTo(Old, New)` | 잘못된 전이 차단 (예: Banpick → MatchEnd 직행) |
| `AMatchGameMode::IsAnyTeamWiped()` | 한쪽 전멸 시 라운드 즉시 종료 |
| `AMatchGameState::GetWinningTeam()` | 누적 HP 비교 |
| `UMatchSubsystem::IsInMatch()` | 매치 중 메타 액션(가챠/교배) 차단 |
| `UAssetPreloadSubsystem::IsLoading()` | preload 진행 중에는 OpenLevel 막기 |

## 2.11 단위 테스트 (권장)

```
TEST: MatchSubsystem_RequestMatchmaking_TriggersStartMatch
    UMatchSubsystem->RequestMatchmaking(AsyncPvP)
    expect OnMatchFound 발동
    expect StartMatch 호출 (stub은 즉시 더미 응답)

TEST: MatchGameMode_RoundTimer_ExpiresInRoundLength
    SpeedMultiplier = 1.0
    PIE에서 라운드 시작
    Tick 누적 60초
    expect EndRound 호출

TEST: MatchGameMode_SpeedMultiplier_AppliesToElapsedTime
    SpeedMultiplier = 4.0
    World 시간 15초 경과
    expect MatchElapsedTime ≈ 60.0
    expect EndRound 호출

TEST: MatchGameMode_SyncPvP_RejectsSpeedChange
    MatchMode = SyncPvP
    SetSpeedMultiplier(2.0)
    expect GS->SpeedMultiplier == 1.0
    expect Warning 로그

TEST: MatchGameMode_ForceEndMatchAtCurrentState_TransitionsToMatchEnd
    RoundInProgress 중간
    GM->ForceEndMatchAtCurrentState()
    expect GS->MatchState == MatchEnd
    expect GS->Outcome == ForcedEnd
    expect UMatchSubsystem::HandleMatchEnded 호출

TEST: AssetPreloadSubsystem_PreloadHeroes_CompletesAsync
    Heroes = 10명
    PreloadHeroes(Heroes, callback)
    Tick until IsLoading == false
    expect callback 발동
    expect Heroes 메시 모두 Mesh.Get() 유효

TEST: AssetPreloadSubsystem_DuplicateRequest_ImmediateCallback
    PreloadHeroes(Heroes, first_callback)    // 첫 로드
    Tick until IsLoading == false
    PreloadHeroes(Heroes, second_callback)   // 같은 자산 재요청
    expect second_callback 즉시 발동 (재로드 없이)
    expect Mesh.Get() 즉시 유효
```

## 2.12 구현 순서 권장

1. `MatchEnums.h` — `EMatchState` / `EMatchMode` / `EMatchOutcome`
2. `MatchTypes.h` — `FMatchStartParams` / `FMatchResult` / `FDefenderSetup`
3. `AMatchGameState` — Replicated 상태
4. `AMatchGameMode` — Tick + 상태 전이 + 라운드 + 강제 종료 (시뮬 호출은 stub)
5. `AMatchSpectatorPawn` — 자리잡기
6. `UAssetPreloadSubsystem` — preload + release
7. `UMatchSubsystem` — 매칭 큐 / OpenLevel / 보상 정산 (stub 포함)
8. `UGeneticsCheatManager::Cheat_EndMatchNow` 실연결 (placeholder → 실제 호출)
9. `architecture.md` 갱신 — GameMode 두 개 분리, 신규 Subsystem 2개 추가, Default Pawn = `AMatchSpectatorPawn`
10. 매치 맵 자산 자리잡기 (`Content/Maps/Match_Default.umap`) — 사용자 결정 (BP/Content 영역)
11. (선택) 단위 테스트 1~2개

> §2 구현 시 시뮬 자체는 stub 가능. 실제 `UCombatSubsystem::SimulateTick`은 §3에서 정의.

## 2.13 미결정 / 명세 작성 중 발견

- **매치 맵 (`Content/Maps/Match_Default.umap`)** — v1엔 단일 맵. 배치 구역 / 카메라 위치 잠정값. 모바일 부하 측정 후 LOD/lighting 검토
- **사용자 덱 영웅 preload 시점** — 잠정 메인 메뉴 진입 시 1회 (한 번 로드되면 게임 종료까지 영구 보유). 어느 Subsystem이 호출 책임? — 잠정 `AFantasyManagerPlayerController::BeginPlay` 또는 향후 신규 `ULobbySubsystem`
- **첫 preload 동안 로딩 화면** — 메인 메뉴 진입 시 영웅 자산 비동기 로드 동안 splash/로딩 표시 패턴 (UI 명세 별도)
- **방어자 setup 저장 위치 (v1 stub)**: 로컬 SaveGame 추가 슬롯 vs 별도 JSON. 잠정 SaveGame 슬롯 (`PlayerInfoSubsystem`과 동일 슬롯 공유)
- **`MatchContext` Replication 패턴**: USTRUCT를 GameState가 Replicated로 갖는지 vs 서버만 보유 + 필요 부분만 GameState 통해 — 잠정 **서버 보유**, 클라엔 GameState의 Replicated 필드 + Pawn들의 Replicated 상태로 충분
- **라운드 사이 30초 수정 UI**: 어떤 위젯 / 어떤 인풋 처리 — UI 명세 별도
- **`TeamA/BAccumulatedHP` 갱신 주기**: 매 Tick vs 라운드 종료 — 잠정 **매 Tick** (UI 실시간 표시)
- **`ForceEndMatchAtCurrentState`의 Outcome 결정**: 현재 누적 HP로 승부 판정 vs 무조건 Draw — 잠정 **누적 HP 판정** (개발 중 결과 화면 검증 가능)
- **매치 도중 disconnection** — v2 시점. v1엔 처리 X
- **메타 ↔ 매치 OpenLevel 전환 시간** — preload 비동기 완료 대기 + 로드 시간. 모바일 부하 측정 필요
- **PIE 2-client 매칭 stub 구체 패턴**: URL parameter / GameInstance 보유 / Subsystem 통신 — 구현 시점 결정
- **`RoundLengthSeconds` / `TacticEditSeconds` / `MaxRounds`**: `ConstantTable`에 박을 키 잠정 — `Match_RoundLength_Seconds=60`, `Match_TacticEdit_Seconds=30`, `Match_MaxRounds=3`

## 2.14 §1 미결정 항목 갱신

§1.13의 "자산 비동기 preload 시스템" 결정 완료:
- **소유**: `UAssetPreloadSubsystem` 분리 (ADR 2026-05-28 Q1)
- **호출 시점**: `UMatchSubsystem::StartMatch`에서 `OpenLevel` 전
- **§1.6 `AHeroPawn::InitializeForMatch` 메시 로딩**: 변경 없음 — preload 가정 + fallback 유지

## 2.15 Spec Writing Checklist 적용

> CLAUDE.md `Spec Writing Checklist` 첫 적용 사례 (2026-06-04). 2026-06-01 §2 BeginPlay 흐름 누락 교훈 반영.
> 본문 (InitializeMatch / SpawnHeroPawns / Self-play stub / `AMatchGameMode::BootstrapTestMatch` 제거)은 §2.3, §2.4에 흡수. 이 섹션은 **§2 전체 관점의 메타 분석** — 라이프사이클 / 이벤트 / 통신 / Mental Simulation / Open Questions. §3~§9 spec도 같은 패턴으로 마무리.

### 2.15.1 라이프사이클 다이어그램

```
[Game Start]
  UMatchSubsystem (GameInstance 생명주기, 영구)
    CurrentMatch = empty / bIsInMatch = false

[User clicks Match]
  RequestMatchmaking
    → Stub_RequestMatchmakingServer (Self-play 더미 생성)
    → OnMatchFound.Broadcast
  StartMatch
    → CurrentMatch = MakeMatchContext(Params)
    → bIsInMatch = true
    → UAssetPreloadSubsystem.PreloadHeroes(EnemyHeroes)
       ↓ (preload complete)
    → OpenLevel(Match_Default)

[Meta World destroyed] / [Match World created]
  AMatchGameMode 생성              ← Match World 생명주기 시작
  AMatchGameState 생성 (Replicated)
  AMatchSpectatorPawn 생성

[AMatchGameMode::BeginPlay]
  MatchSS->GetCurrentMatchContext() → InitializeMatch(Context)
    MatchContext = Context (서버 보유, GameState엔 일부만 Replicated)
    단계별 TransitionToState:
      Matchmaking → DefenderSetupReveal | Banpick → FormationTacticSetup
        ↓ SpawnHeroPawns
        AHeroPawn × N (Match World 생명주기)
          InitializeForMatch (§1.6) — ASC/AttributeSet/Mesh/Tags/Abilities
      → RoundInProgress
        Tick 시작 — 시뮬 호출 (§3 TODO), MatchElapsedTime 누적

[Round Loop]
  RoundInProgress (1분) → EndRound → TacticEdit (30초) → ... → MaxRounds

[Match End — 정상]
  TransitionToState(MatchEnd) → EndMatch(DetermineOutcome())

[Match End — ForceEnd (Cheat)]
  ForceEndMatchAtCurrentState → EndMatch(ForcedEnd)

[EndMatch (정상/ForceEnd 합류)]
  AHeroPawn × N: TearDownAfterMatch + Destroy
  ComputeResult
  MatchSS->HandleMatchEnded(Result)

[UMatchSubsystem::HandleMatchEnded]
  UPlayerInfoSubsystem 보상 정산
  OpenLevel(Lobby_Default)
    [Match World destroyed]    ← GameMode/State/Pawns 모두 소멸
    [Meta World created]
  bIsInMatch = false
  OnMatchEnded.Broadcast

[UAssetPreloadSubsystem]
  영구 보유 (Release 안 함, v1 정책 §2.8)
  다음 매치 시 메시 즉시 재사용
```

### 2.15.2 이벤트 / 델리게이트 인벤토리

| 이벤트 | 발동 위치 | Listener (예상) | 모든 경로 발동? |
|---|---|---|---|
| `UMatchSubsystem::OnMatchFound` | `Stub_RequestMatchmakingServer` (v1) / 매칭 서버 응답 (v2) | UI 매칭 결과 화면 | ✅ stub 단일 경로 |
| `UMatchSubsystem::OnMatchEnded` | `HandleMatchEnded` | 로비 모드 UI (결과 화면) | ✅ |
| `AMatchGameMode::OnMatchStateChanged` | `TransitionToState` + `EndMatch`의 ForceEnd 경로 (중복 방지) | UI 상태 변경 알림 | ✅ 정상 + ForceEnd 둘 다 |
| `AMatchGameMode::OnRoundStart` | `StartRound` | UI 라운드 표시 | ✅ |
| `AMatchGameMode::OnRoundEnd` | `EndRound` | UI 라운드 결과 | ✅ |
| `AMatchGameMode::OnTacticEditStart` | `StartTacticEdit` | UI 30초 카운트다운 | ✅ |
| `AMatchGameMode::OnMatchEndedEvent` | `EndMatch` | UI 결과 화면 | ✅ 정상 + ForceEnd 둘 다 |

→ ForceEnd 경로 broadcast 누락 fix됨 (§2.4 EndMatch).

### 2.15.3 시스템 간 통신 패턴

```
[메타 World]                                    [Match World]

UMatchSubsystem (GameInstance, 영구)
  StartMatch ──→ OpenLevel(Match_Default) ──→ ┐
                                              │ World 경계 통과
  CurrentMatch (USTRUCT 보관)                 ↓
                                AMatchGameMode::BeginPlay
                                  GetGameInstance()->GetSubsystem<UMatchSubsystem>()
                                    ->GetCurrentMatchContext()
                                  ↓ InitializeMatch
                                  this->MatchContext = Context (복사)
                                  ↓ SpawnHeroPawns
                                  AHeroPawn × N (Match World)

                                AMatchGameState (Replicated)
                                  ↑ AMatchGameMode가 갱신
                                  MatchState / Round / HP / Time

                                AMatchGameMode::EndMatch
                                  └→ MatchSS->HandleMatchEnded(Result) ──→
                                                                          │ World 경계 통과
UMatchSubsystem::HandleMatchEnded ←─────────────────────────────────────────┘
  UPlayerInfoSubsystem 보상 정산
  OpenLevel(Lobby_Default)
```

**World 경계 (OpenLevel) 넘는 통신**:
- **메타 → 매치**: UMatchSubsystem CurrentMatch 보관 → AMatchGameMode BeginPlay에서 pull
- **매치 → 메타**: AMatchGameMode::EndMatch → UMatchSubsystem::HandleMatchEnded (FMatchResult 인자)
- **클라 → 서버 (v2 동기 PvP)**: NetMode 자동 분기, Replicated UPROPERTY로 GameState 동기. Standalone(비동기)에선 자동 무동작

### 2.15.4 Mental Simulation

**시나리오 1 — 정상 매치 (사용자 시점)**:
```
사용자 메인 메뉴 진입
  → UAssetPreloadSubsystem.PreloadHeroes(MyDeck) — 메인 메뉴 진입 시 1회 (잠정)
  → 로비 UI에서 [매치 시작] 누름
사용자 매치 시작
  → RequestMatchmaking → Stub 즉시 Self-play → OnMatchFound
  → 매칭 결과 로딩 화면
  → StartMatch → PreloadHeroes(EnemyHeroes — MyDeck과 동일, 중복 자동 처리 즉시 콜백)
  → OpenLevel(Match_Default)
  → AMatchGameMode::BeginPlay → InitializeMatch
  → 영웅 Pawn 10명 spawn (좌 5 + 우 5, 잠정 좌표)
  → RoundInProgress 진입 → Tick 시작
사용자 자동전투 관전 (1분)
  → 시뮬 §3 호출 (현재 stub) — MatchElapsedTime 누적
  → 60초 후 EndRound → TacticEdit (30초 카운트다운 UI)
사용자 작전 수정 (UI 미구현 — 자동)
  → 30초 후 EndTacticEdit → RoundInProgress 2라운드
  → ... 3라운드까지
  → MatchEnd → 결과 화면 (UI 미구현 — 로그)
  → HandleMatchEnded → 보상 정산 → OpenLevel(Meta) → 메타 메뉴
```

**시나리오 2 — 강제 종료 (Cheat)**:
```
RoundInProgress 중간
  → ke * ForceEndMatchAtCurrentState
  → EndMatch(ForcedEnd)
    → MatchState=MatchEnd + OnMatchStateChanged broadcast (중복 방지 체크)
    → AHeroPawn TearDown + Destroy
    → ComputeResult (현재 누적 HP)
    → HandleMatchEnded → 보상 정산 → 로비 복귀
```

**시나리오 3 — 사용자 컬렉션 비어있음 (메타 미진행)**:
```
첫 실행 — HeroCollectionSubsystem.Heroes 비어있음
  → Stub_RequestMatchmakingServer
  → MyDeck.Num() == 0
  → GenerateDummyHeroes_FromCharacterTable (1~3번)
  → MyDeck = 3명, Self-play로 EnemyHeroes도 3명
  → 정상 매치 진입 (양 팀 3명씩)
```

**시나리오 4 — preload 실패 (네트워크/디스크)**:
```
UAssetPreloadSubsystem.PreloadHeroes 콜백 발동 안 됨?
  → 현재 명세엔 timeout 없음
  → AHeroPawn::InitializeForMatch에서 fallback (Mesh.LoadSynchronous + Warning, §1.6)
  → 동기 로딩 진행. 매치 시작 약간 지연
  → v2 시점에 timeout/retry/사용자 알림 추가 (백로그)
```

**시나리오 5 — 매치 도중 disconnection** (v2):
```
v1엔 처리 X. v2 동기 PvP 인프라 시점에 명세.
```

### 2.15.5 Open Questions (이 명세 작성 중 발견)

- **Self-play의 UHeroInfo 인스턴스 공유 위험** — 양 팀이 같은 UHeroInfo 보면 mutable 필드 충돌 가능. AHeroPawn은 별도 Pawn이라 ASC 상태는 격리되지만, UHeroInfo의 mutable 필드(§3 시뮬에서 추가 가능)는 cross-contamination 위험. 결정 — 잠정 같은 인스턴스 사용, §3 시뮬 명세 시점에 deep-copy 필요 여부 재검토
- **영웅 Pawn 시작 위치 좌표** — 잠정 자동 배치 (`±1000 X-axis`, Y는 영웅 인덱스). 실제 좌표는 매치 맵 / 디자인 §3.3 배치 구역 결정 후
- **FormationTacticSetup 단계 UI 미구현** — v1엔 자동 진행 (즉시 RoundInProgress 전이). v2에 사용자 배치 UI 추가 시 사용자 입력 대기로 변경 — `TransitionToState` 자동 흐름 → 사용자 입력 dispatch 패턴
- **preload 실패 / timeout 처리** — v1엔 §1.6 fallback (sync load + Warning)만. v2에 timeout / retry / 사용자 알림 (spec 마지막 백로그 참조)

---

# §3. 시뮬레이션 — `UCombatSubsystem::SimulateTick`

> 매치 진행 중 매 시뮬 틱마다 영웅 행동 평가 + 데미지/효과 적용. ADR 2026-05-27 GAS 도입 + 결정성 RNG (`FCombatRng`) 기반.
>
> 시뮬 틱 30Hz (디자인 §5.2, 2026-06-04 갱신). 도트 데미지 0.5s 별도 누적기.
>
> Spec Writing Checklist 두 번째 적용 사례. 본문 (§3.1~§3.11) + 메타 (§3.12~§3.16).

## 3.1 파일/폴더 구조

```
Source/FantasyManager/
  Public/
    Combat/
      CombatSubsystem.h       — UCombatSubsystem (시뮬 호출 + 시뮬 틱 루프)
      BehaviorEvaluator.h     — FBehaviorEvaluator (§4에서 본격, §3엔 stub 인터페이스)
      DamageTypes.h           — FDamageInfo / FAttackResult (미스/크리/데미지 공식)
  Private/
    Combat/ — 동일 미러링
```

## 3.2 `UCombatSubsystem` — 시뮬 호출 + 시뮬 틱 루프

`AMatchGameMode::Tick`이 매 World 틱마다 호출. `UCombatSubsystem`은 시뮬 틱 30Hz로 자체 누적기 관리 + 영웅 행동 평가.

```cpp
UCLASS()
class FANTASYMANAGER_API UCombatSubsystem : public UGameInstanceSubsystem
{
    GENERATED_BODY()

public:
    /**
     * 매치 시뮬 틱 호출 (AMatchGameMode::Tick → 여기로 위임).
     * @param MatchContext  서버 보유 매치 컨텍스트 (영웅 Pawn / Seed / Round)
     * @param EffectiveDelta  배속 곱이 적용된 DeltaTime (RoundInProgress 시간 누적과 동일)
     *
     * 내부 누적기 패턴 — World 틱과 시뮬 틱 30Hz 분리 (시뮬 틱 누적기 + 도트 누적기).
     */
    void SimulateTick(FMatchContext& MatchContext, float EffectiveDelta);

    /** 매치 시작 시 시뮬 상태 리셋 — AMatchGameMode::StartRound 등에서 호출 */
    void ResetSimState(FMatchContext& MatchContext);

protected:
    // 시뮬 틱 누적기 (30Hz)
    float SimTickElapsed = 0.0f;
    const float SimTickInterval = 1.0f / 30.0f;   // ≈ 33.3ms

    // 도트 누적기 (0.5s 별도)
    float NextDotApplyTime = 0.0f;
    const float DotInterval = 0.5f;               // TODO(§9): ConstantTable "Combat_DotInterval_Seconds"

    // 내부 시뮬 처리
    void OnSimTick(FMatchContext& MatchContext);                          // 매 시뮬 틱 영웅 행동 평가
    void ApplyDoTForAllPawns(FMatchContext& MatchContext);                // 도트 누적기 호출
    void EvaluateHeroAction(AHeroPawn* Pawn, FMatchContext& MatchContext); // 영웅 1명 행동 사이클
};
```

### `SimulateTick` 의사코드 (누적기 분리)

```
SimulateTick(MatchContext, EffectiveDelta):
    // 1. 시뮬 틱 누적 — World 틱 ≠ 시뮬 틱
    SimTickElapsed += EffectiveDelta
    while SimTickElapsed >= SimTickInterval:
        OnSimTick(MatchContext)
        SimTickElapsed -= SimTickInterval

    // 2. 도트 누적기 — MatchElapsedTime 기반 (시뮬 틱과 별도, 정밀 timing)
    AMatchGameState* GS = ...
    while GS->MatchElapsedTime >= NextDotApplyTime:
        ApplyDoTForAllPawns(MatchContext)
        NextDotApplyTime += DotInterval   // 다음 적용 시각 = 이전 + 0.5
```

> **30Hz 시뮬 + 0.5s 도트는 33ms jitter 발생 (시뮬 틱에 묶임)**. 평균 간격은 정확히 0.5s — 게임 logic 영향 없음 (도트는 누적 데미지라 정확한 시점보다 정확한 평균 간격이 중요).

## 3.3 시뮬 틱 루프 — 영웅 행동 사이클

매 시뮬 틱 (`OnSimTick`)마다 살아있는 영웅 전부 행동 평가.

```
OnSimTick(MatchContext):
    for Pawn in MatchContext.GetAllPawns():
        if not IsValid(Pawn) or not Pawn->IsAlive(): continue
        EvaluateHeroAction(Pawn, MatchContext)


EvaluateHeroAction(Pawn, MatchContext):
    // 1. 쿨타임 진행
    Pawn->TickCooldowns(SimTickInterval)

    // 2. 행동 가능 여부 — 모든 어빌리티가 쿨다운 중이면 기본 AI로 (§3.5)
    if Pawn->HasAvailableAbility():
        // 3. 행동 결정 — §4 BehaviorEvaluator
        FCombatAction Action = FBehaviorEvaluator::Evaluate(Pawn, MatchContext)
        if Action.IsValid() and IsValid(Action.Target) and IsValid(Pawn->Attributes):
            AttackRange = Pawn->Attributes->GetAttackRange()
            Distance    = FVector::Dist(Pawn.Location, Action.Target.Location)
            if Distance <= AttackRange:
                // 사거리 안 → 어빌리티 실행
                ExecuteAction(Pawn, Action, MatchContext)
                return
            // 사거리 밖 → CurrentTarget 설정 후 ApplyDefaultBehavior로 이동 (2026-06-10 fix D)
            Pawn->CurrentTarget = Action.Target

    // 4. 행동 불가 (쿨다운 중 / 사거리 밖 / 후보 없음) → 기본 AI (이동 또는 kiting)
    ApplyDefaultBehavior(Pawn, MatchContext)
```

## 3.4 `FBehaviorEvaluator` stub — §4에서 본격

§4 본격 구현. 현재 §3엔 인터페이스만.

```cpp
USTRUCT()
struct FCombatAction
{
    GENERATED_BODY()

    UPROPERTY() int32 ActionId = 0;          // ActionTable ID (§5)
    UPROPERTY() TObjectPtr<AHeroPawn> Target;
    UPROPERTY() bool bValid = false;

    bool IsValid() const { return bValid; }
};

namespace FBehaviorEvaluator
{
    /**
     * 영웅의 다음 행동 결정 (§4 본격 구현 — 3계층 utility 합산 + 가중 추첨).
     * v1 §3엔 stub: 가장 가까운 적 공격 (기본 어빌리티) 또는 무효 액션.
     *
     * TODO(§4): 작전 슬롯 평가 + 영웅 역할 영향 + 팀 지침 영향 + 가중 추첨
     */
    FANTASYMANAGER_API FCombatAction Evaluate(AHeroPawn* Pawn, const FMatchContext& MatchContext);
}
```

§3 stub 구현 (v1 검증용):
```
Evaluate(Pawn, MatchContext):
    // v1 stub: 사거리 안 가장 가까운 적 공격
    AHeroPawn* Target = FindNearestEnemyInRange(Pawn, MatchContext)
    if Target:
        return FCombatAction{ ActionId=1, Target=Target, bValid=true }   // 잠정 ActionId=1 = "기본 공격"
    return FCombatAction{ bValid=false }
```

`FindNearestEnemyInRange` 헬퍼 — `Pawn`의 `AttackRange` 어트리뷰트 안 가장 가까운 적 팀 Pawn.

## 3.5 기본 AI — 사거리 밖 이동 / 대기

§4 본격 utility 평가 결과 행동이 없으면 (사거리 밖, 모든 어빌리티 쿨다운 중) 기본 AI.

```
ApplyDefaultBehavior(Pawn, MatchContext):
    // v1 단순 직선 이동 (Q5 D 결정 — NavMesh는 v2 백로그)
    AHeroPawn* NearestEnemy = FindNearestEnemy(Pawn, MatchContext)
    if not NearestEnemy:
        // 적 전멸 (라운드 종료 트리거는 AMatchGameMode::IsAnyTeamWiped)
        return

    Distance = (NearestEnemy.Pos - Pawn.Pos).Length()
    AttackRange = Pawn->Attributes->GetAttackRange()

    Speed = Pawn->Attributes->GetSpeed()   // GAS 어트리뷰트 (UU = cm/sec, 잠정 400)
    
    if Distance > AttackRange:
        // 사거리 밖 — 적을 향해 직선 이동
        Direction = (NearestEnemy.Pos - Pawn.Pos).Normalize()
        MovePawnTowards(Pawn, Direction, Speed)   // 이동 + Yaw 회전 통합
    else:
        // 사거리 안 + 쿨다운 중 — 사거리 끝 유지 (kiting)
        // 단순 대기 X — 거리 너무 가까우면 후퇴해서 사거리 끝 근처 유지
        SafeDistance = AttackRange * 0.9   // 잠정: 사거리의 90% — 안전 위치
        if Distance < SafeDistance:
            Direction = (Pawn.Pos - NearestEnemy.Pos).Normalize()   // 적 반대 방향 후퇴
            MovePawnTowards(Pawn, Direction, Speed)
        // else: 사거리 끝 근처 — 위치 유지 (다음 어빌리티 cd 대기)
        
        // TODO(§6): 영웅 역할 (Stalker=측면, Sage=후방 등) + 팀 지침 (진형 밀도/교전 거리)이
        //           위치 결정에 가중치 추가. v1엔 단순 kiting만.
```

### 이동/회전 통합 헬퍼 — `MovePawnTowards` (2026-06-24)

분산된 이동 처리(HoldLine 보호 / Advance / Flank / Retreat 접근/후퇴 / Roam 접근/kiting)를 한 헬퍼로 통합:

```
UCombatSubsystem::MovePawnTowards(Pawn, Direction, Speed):
    if not IsValid(Pawn) or Direction.IsNearlyZero(): return
    NewPos = Pawn->GetActorLocation() + Direction * Speed * SimTickInterval
    Pawn->SetActorLocation(NewPos)
    Pawn->FaceDirection(Direction)                // Yaw 회전 (수평 유지)
```

`AHeroPawn::FaceDirection(FVector Direction)`:
- Yaw만 변경 (Pitch/Roll=0). Direction이 zero 또는 Pawn dead면 무처리
- v1 즉시 회전. v2엔 `RInterpTo` lerp + ConstantTable 회전 속도 키 확장 자리

### Target Facing (사거리 안 정지 시)

`UCombatSubsystem::ExecuteAction` 시작에서 Target Facing 적용:
- 공격 직전 Pawn이 타겟을 바라봄 (사거리 안 정지 자세 자연스러움)
- 이동이 없는 idle 상태에서도 시각적으로 어색하지 않음

### 통합 효과
- **이동/회전 동시 보장** — 향후 새 이동 분기 추가 시 회전 빼먹지 않음
- **v2 NavMesh 도입 시 한 곳만 수정** — `MovePawnTowards` 내부에 pathfinding 호출 추가
- §6 Position 5종 분기 (HoldLine / Advance / Flank / Retreat / Roam) 모두 동일 헬퍼 사용

### v1 한계 — 매 시뮬 틱 Direction 재계산 진동 (2026-06-24)

v1은 **매 시뮬 틱(33ms)마다 AI가 Direction 재계산하여 직접 `SetActorLocation`** 패턴. 게임 표준 (롤/디아블로 등) 패턴과 구조적 차이:

| 항목 | 우리 v1 | 게임 표준 (롤 등) |
|------|---------|------------------|
| 이동 모델 | 매 시뮬 틱 SetActorLocation + Direction 재계산 | 명령 기반 (click→path, MoveToLocation) |
| 회전 처리 | 매 틱 SetActorRotation 직접 | UMovementComponent 자동 |
| Pathfinding | 직선 단순화 | NavMesh + A* |
| AI 의사결정 주기 | 매 33ms | 명령 끝날 때까지 같은 방향 |

→ **Retreat 패턴 alternation 시 시각 진동 발생**: stable zone 경계에서 한 틱 후퇴 (Yaw=A), 다음 틱 접근 (Yaw=A+180), 매 틱 정반대 방향 → 회전 lerp 따라가다 펄럭.

**v1 한정 회피 옵션 (적용 안 함, v2 fix 우선)**:
- Retreat hysteresis (한 번 후퇴 시작 시 N초 stick) — 명세 §3 보강 필요
- Direction smoothing — Pawn에 LastSmoothedDirection 멤버 + lerp
- stable zone 폭 늘림 (mirror deadlock fix와 트레이드오프, ADR 2026-06-15)

**v2 본격 fix (combat.md v2 백로그)**:
- **NavMesh + Pathfinding 도입** → 명령 기반 이동 (`MoveToLocation`)
- **AAIController 도입** → AI 의사결정이 path 끝 또는 이벤트 시점만 (매 틱 아님)
- **State Tree 본격 도입** → AI 흐름 재정비
- → MovePawnTowards 내부에서 pathfinding 호출로 자연 해소. 회전도 Movement Component가 자동 처리

v1 단계에선 시각 진동 일부 받아들이고 자동전투 로직 검증 우선. v2 NavMesh + AAIController 도입 시점에 본질 해소.

### 이동 디테일 (v1 잠정)
- **단순 직선** — 결정성 100% (NavMesh 없음). 영웅끼리 통과 가능 (충돌 무시)
- **이동 속도 (`UHeroAttributeSet::Speed` GAS 어트리뷰트)**:
  - 데이터 흐름: `FCharacterData::BaseSpeed` (CharacterTable csv) → `Attributes->SetSpeed(...)` (매치 시작 시 §1.6에서 초기화) → 시뮬 틱마다 `Attributes->GetSpeed()` 조회
  - 단위: **UU (= cm/sec)** — UE 기본. 잠정 400 units/sec (= 4 m/sec). PIE 검증 후 조정. 영웅별 차이 (Warrior 300 / Rogue 500 / Archer 350 등 잠정)
  - 버프/디버프로 Speed 변경되면 GAS `GameplayEffect`가 자동 반영 (§3.9)
- **단순 대기 X** — 사거리 안 + 쿨다운 중에도 사거리 끝 유지 (kiting). 더 복잡한 위치 결정 (시야 차단 / 측면 / 팀 동선)은 §6 영웅 역할 + 팀 지침
- **v2 백로그** — NavMesh + Pathfinding (지형 전략 + 팀 동선)

## 3.6 도트 데미지 누적기 — 0.5s 별도

§3.2의 `SimulateTick`에서 누적기 호출.

```
ApplyDoTForAllPawns(MatchContext):
    for Pawn in MatchContext.GetAllPawns():
        if not IsValid(Pawn) or not Pawn->IsAlive(): continue
        UAbilitySystemComponent* ASC = Pawn->GetAbilitySystemComponent()
        
        // 도트 GameplayEffect를 ASC에서 찾기 — Damage.DoT 태그 가진 ActiveEffect
        for ActiveEffect in ASC->GetActiveEffectsWithTag(FCombatTags::Damage_DoT):
            float TickDamage = ActiveEffect.GetTickDamage()   // GE에서 설정된 값
            ApplyDamageToPawn(Pawn, TickDamage, /*Source=*/ActiveEffect.GetInstigator())
```

> **도트 누적기 패턴 (§3.2)**: `MatchElapsedTime` 기반 절대 시각 — 시뮬 틱 30Hz와 무관. 33ms jitter는 게임 logic 영향 없음.

## 3.7 GAS 어빌리티 + GameplayEffect 적용 패턴

영웅 행동 실행 (`ExecuteAction`)은 GAS 어빌리티 활성화로 위임. 데미지 / 회복 / 버프 / 디버프는 모두 `UGameplayEffect`로 표현.

```
ExecuteAction(Pawn, Action, MatchContext):
    UAbilitySystemComponent* ASC = Pawn->GetAbilitySystemComponent()
    
    // 1. 타겟 설정 — 어빌리티가 Target을 알 수 있도록 (ASC TargetData 또는 Pawn 멤버)
    Pawn->CurrentTarget = Action.Target
    
    // 2. 어빌리티 활성화 — Action.ActionId가 어빌리티 ID와 매핑
    //    TODO(§5/§7): ActionTable / AbilityTable 도입 시 명시 매핑
    //    v1 잠정: ActionId=1 = BasicAttack
    FGameplayAbilitySpecHandle Handle = Pawn->GetBasicAttackHandle()   // §1.6에서 GiveAbility 한 핸들
    bool bActivated = ASC->TryActivateAbility(Handle)
    if not bActivated:
        UE_LOG(LogCombat, Warning, "ExecuteAction — ability activation failed (cooldown? cost?)")
```

### 어빌리티 패턴 (v1 잠정)

```cpp
UCLASS()
class UGameplayAbility_BasicAttack : public UGameplayAbility
{
    UFUNCTION()
    virtual void ActivateAbility(...) override
    {
        // 1. 사거리 / 타겟 검증
        AHeroPawn* Instigator = ...
        AHeroPawn* Target = Instigator->CurrentTarget
        if not InRange(Instigator, Target):
            EndAbility(...)
            return

        // 2. 데미지 계산 (§3.8) — FCombatRng 통합
        FAttackResult Result = ComputeAttackResult(Instigator, Target, MatchContext, ...)
        
        // 3. GameplayEffect로 데미지 적용 (Instant GE — IncomingDamage Meta 어트리뷰트)
        FGameplayEffectSpec Spec = MakeDamageSpec(Result.FinalDamage, Result.DamageType)
        Instigator->GetASC()->ApplyGameplayEffectSpecToTarget(Spec, Target->GetASC())
        
        // 4. 쿨다운 시작 — sim-tick 구동 (ADR 2026-07-06 배속 결정성)
        //    Instigator->StartBasicAttackCooldown()  (State.OnCooldown Loose 태그 + 매치시간 차감)
        //    ⚠️ GAS CooldownGE(HasDuration) 미사용 — 잔여 지속시간이 월드 시간(엔진 DeltaTime,
        //       배속 미반영)으로 감소해 매치시계로 도는 이동/AI와 어긋남
        // 5. 이펙트 / 사운드 (Blueprint 또는 어빌리티의 Notify) — 시각화
        
        EndAbility(...)
    }
};
```

> **쿨다운은 sim-tick 구동 (ADR 2026-07-06)**. GAS `CooldownGameplayEffect(HasDuration)`의 잔여 지속시간은 ASC가 월드 시간(엔진 DeltaTime, 배속 미반영)으로 감소시키는데, 이동/AI는 매치시간(`SimTickInterval` × 배속) 기준이라 배속이 높을수록 매치시간 대비 공격 빈도가 줄어 **배속마다 매치 결과가 갈렸음** (관찰: 1x round1 wipe / 4x no-wipe). `AHeroPawn::StartBasicAttackCooldown` / `TickCooldowns(SimTickInterval)`가 `State.OnCooldown` Loose 태그를 매치시간으로 부여·해제 — 도트 누적기가 GE Period를 무시하고 `MatchElapsedTime` 기반으로 도는 것과 동일 철학 (§3.2, §3.6). 결정성 RNG(§3.10)와 함께 배속 무관 결과 동일 보장. 또한 `UGameplayAbility_BasicAttack`은 `ActivationBlockedTags = State.OnCooldown`으로 GAS 레벨 게이트를 둠 — 정상 경로는 `HasAvailableAbility()`로 이미 게이트하지만, sim-loop 외 경로(이벤트/치트/AbilityTask)가 `TryActivateAbility`를 직접 불러도 쿨다운 중 이중 발동을 차단 (방어적 보강, 2026-07-06).

### 어빌리티 유형 (v1 잠정 5종)
| 유형 | 클래스 | 용도 |
|---|---|---|
| `UGameplayAbility_BasicAttack` | 기본 공격 (모든 영웅) | 사거리 안 적에 데미지. 잠정 1.0s 쿨다운 (sim-tick 구동, ConstantTable `Combat_BasicAttack_Cooldown_Seconds`) |
| `UGameplayAbility_BasicSkill` | 영웅 기본 스킬 (Genetic 발현, §1) | 강한 데미지 또는 회복 / AOE |
| `UGameplayAbility_EquipmentSkill` | 장비 부여 스킬 (§5+) | 장비 종속 효과 |
| `UGameplayAbility_Buff` | 버프 (Healer 등) | 아군 어트리뷰트 강화 |
| `UGameplayAbility_Debuff` | 디버프 | 적 어트리뷰트 약화 |

v1엔 BasicAttack만 본격 구현. 나머지는 §5+ 시점.

## 3.8 데미지 / 미스 / 크리티컬 공식

`FAttackResult` 산출:

```cpp
USTRUCT()
struct FAttackResult
{
    UPROPERTY() bool bHit = false;
    UPROPERTY() bool bCritical = false;
    UPROPERTY() float FinalDamage = 0.0f;
    UPROPERTY() FGameplayTag DamageType;   // Damage.Physical / Damage.Magical
};
```

### 미스 / 크리티컬 / 데미지 계산 (v1 잠정 단순 공식)

```
ComputeAttackResult(Instigator, Target, MatchContext) → FAttackResult:
    FRandomStream& Rng = FCombatRng::GetStream(MatchContext, MatchContext.CurrentRound)
    
    // 1. 미스 판정 — 잠정 HitChance 95%
    float HitChance = GetHitChance(Instigator)   // 직업별 잠정값 (Mage 90%, Healer 100%)
    if not FCombatRng::RollHit(Rng, HitChance):
        return FAttackResult{ bHit=false, FinalDamage=0 }
    
    // 2. 크리티컬 판정 — 잠정 CritChance 5% (직업별 차이 — Rogue 15%, Mage 10% 등)
    float CritChance = GetCritChance(Instigator)
    bool bCritical = FCombatRng::RollCritical(Rng, CritChance)
    float CritMultiplier = bCritical ? GetCritMultiplier(Instigator) : 1.0f   // 잠정 1.5x
    
    // 3. 데미지 공식 (잠정 단순)
    float Attack  = Instigator->Attributes->GetAttack()
    float Defense = Target->Attributes->GetDefense()
    float Base    = FMath::Max(Attack - Defense * 0.5f, 1.0f)   // 최소 데미지 1
    
    // 4. 랜덤 분산 — 잠정 ±10%
    float Variance = FCombatRng::RollFloat(Rng, 0.9f, 1.1f)
    
    float FinalDamage = Base * CritMultiplier * Variance
    
    return FAttackResult{
        bHit = true,
        bCritical = bCritical,
        FinalDamage = FinalDamage,
        DamageType = Damage.Physical   // 잠정 — 직업별 차이는 §7
    }
```

### 잠정값 (ClassTable / ConstantTable에 박힐 예정)
- HitChance: Warrior 95% / Rogue 95% / Archer 95% / Mage 90% / Healer 100%
- CritChance: Warrior 5% / Rogue 15% / Archer 10% / Mage 10% / Healer 0%
- CritMultiplier: 1.5x (공통)
- Damage Variance: ±10%
- 데미지 공식: `max(Attack - Defense*0.5, 1) * Crit * Variance`

§7 ClassTable / ConstantTable에 박힘. v1엔 헬퍼 함수 (`GetHitChance` 등)가 잠정값 반환.

## 3.9 버프 / 디버프 GameplayEffect 패턴

GAS `UGameplayEffect`의 4가지 Duration Policy:

| Policy | 용도 | 예시 |
|---|---|---|
| **Instant** | 즉시 1회 적용 | 데미지 (IncomingDamage Meta) / 직접 회복 (IncomingHeal Meta) |
| **Duration** | 일정 시간 효과 | Buff_AttackUp 10초 / Debuff_DefenseDown 5초 |
| **Infinite** | 수동 제거까지 무한 | (v1엔 사용 안 함) |
| **Periodic** (Duration + Period) | 주기적 효과 | 도트 데미지 (5초 동안 0.5초마다) — Damage.DoT 태그 |

### 버프 패턴 예시
```cpp
UGameplayEffect_AttackUp:
    Duration: 10초 (Duration Policy)
    Modifier: Attribute=Attack, Op=Add, Magnitude=20.0
    GrantedTag: Combat.Buff.AttackUp
    
적용:
    Healer.ASC->ApplyGameplayEffectToTarget(AttackUpSpec, Warrior.ASC)
효과:
    Warrior.Attack +20 (10초 동안). 만료되면 자동 원복.
```

### 도트 패턴 예시 (§3.6과 연결)
```cpp
UGameplayEffect_BurnDoT:
    Duration: 5초 (Periodic)
    Period: 0.5초   // 매 0.5초마다 트리거
    Modifier: Attribute=IncomingDamage, Op=Add, Magnitude=10.0
    GrantedTag: Combat.Damage.DoT
    
적용:
    Mage.ASC->ApplyGameplayEffectToTarget(BurnSpec, Warrior.ASC)
효과:
    Warrior가 매 0.5초마다 10 데미지 (5초 동안 = 총 100 데미지)
    Damage.DoT 태그 보유 — §3.6 도트 누적기가 탐지
```

> **§3.6 도트 누적기는 GE의 자동 Period 적용을 사용 안 함**. 우리는 `MatchElapsedTime` 기반 누적기로 명시 호출 — 결정성 보장 + 일관된 timing. GE의 Period는 무시 (또는 Period=infinity로 비활성).

## 3.10 결정성 RNG (`FCombatRng`) 통합

GAS 안에서 모든 random은 `FCombatRng`로. **`FMath::Rand*()` 직접 호출 금지** (ADR 2026-05-27 — MatchSeed 발급 예외).

```cpp
// ✅ OK — FCombatRng
FRandomStream& Rng = FCombatRng::GetStream(MatchContext, RoundIndex)
bool bHit = FCombatRng::RollHit(Rng, HitChance)
bool bCrit = FCombatRng::RollCritical(Rng, CritChance)
float Variance = FCombatRng::RollFloat(Rng, 0.9f, 1.1f)
int32 Pick = FCombatRng::WeightedPick(Rng, Weights)

// ❌ 금지
FMath::FRand()                                    // 글로벌 RNG — 비결정성
FGameplayEffectModifierMagnitude의 random range   // GAS 표준이지만 비결정성
```

### `FCombatRng::GetStream` 시드 패턴
- 매 라운드마다 `FRandomStream(MatchContext.MatchSeed ^ RoundIndex)` 생성
- 같은 매치 + 같은 라운드 = 같은 RNG 시퀀스 (서버 검증 가능)
- v2 서버 검증 시 동일 시드로 시뮬 재실행 → 같은 결과 보장

### GameplayEffectExecutionCalculation 패턴 (선택)

UE 표준 — 데미지 계산을 `UGameplayEffectExecutionCalculation` 서브클래스에 위임. v1엔 우리 `ComputeAttackResult` 직접 사용 (어빌리티 안에서 호출). 향후 GE Execution Calc 도입은 v2 검토.

## 3.11 사망 처리 + 부활 패턴

### 사망 (v1 default — 영구)

`UHeroAttributeSet::PostGameplayEffectExecute` (§1.5 이미 박힘):
```
Health 0 도달 시:
    ASC->AddLooseGameplayTag(FCombatTags::State_Dead)
    ASC->RemoveLooseGameplayTag(FCombatTags::State_Alive)
    if (AHeroPawn* Pawn = Cast<AHeroPawn>(ASC->GetOwnerActor()))
        Pawn->OnDeath()                          // 시각 처리 위임
    Broadcast OnHeroDied (델리게이트)
```

### 시각적 사망 처리 — `AHeroPawn::OnDeath()` (2026-06-30 보강)

> **변경 (사용자 결정 2026-06-30)**: SetHidden 제거 → Death Anim 재생. 영웅 모델 그대로 남음.
> Anim 자산은 BP child 권위 (BP_HeroPawn_*의 `DeathAnim` Default에서 지정).

```
AHeroPawn::OnDeath():
    MeshComp->PlayAnimation(DeathAnim, bLooping=false)  // DeathAnim null이면 LogCombat Warning
    HealthBarWidgetComp->SetVisibility(false)            // head HP bar 숨김
    // IsAlive() == false → 시뮬 틱에서 EvaluateHeroAction 건너뜀 (기존)
    // TODO(v2): SFX / VFX / 페이드 추가
```

설계 결정:
- 어트리뷰트 책임은 `UHeroAttributeSet` (Health 감소 / Dead 태그), 시각 책임은 `AHeroPawn::OnDeath()`로 분리
- **v1 (A) 자리잡기**: Death Anim 재생 + head HP bar 숨김. 영웅 모델 사망 자세 그대로 유지 (사라지지 않음)
- Anim 자산 = BP child 권위 (`DeathAnim` UPROPERTY `EditDefaultsOnly`). csv DeathAnimPath 컬럼 X
- v2 SFX/VFX 도입 시 `OnDeath()` 한 곳만 확장 (호출처 변경 불필요)

영향:
- `AHeroPawn::IsAlive()` → false
- §3.3 시뮬 틱에서 EvaluateHeroAction 건너뜀
- 매치 종료까지 영구 사망 (다음 라운드 미참여)
- **viewport에서 actor 보이지 않음** (mesh hide). 충돌/공간은 그대로 — 시각만

### 부활 (예외 — 부활 스킬 있는 경우)

GAS 어빌리티 `UGameplayAbility_Resurrect`:
```
ActivateAbility(Target):
    UAbilitySystemComponent* TargetASC = Target->GetAbilitySystemComponent()
    
    // 1. 사망 태그 제거 + 살아있음 태그 추가
    TargetASC->RemoveLooseGameplayTag(FCombatTags::State_Dead)
    TargetASC->AddLooseGameplayTag(FCombatTags::State_Alive)
    
    // 2. Health 회복 — GameplayEffect (Heal_Direct)
    FGameplayEffectSpec HealSpec = MakeHealSpec(MaxHealth * 0.5f)   // 잠정 50% 회복
    Target->GetASC()->ApplyGameplayEffectSpecToSelf(HealSpec)
    
    // 3. 다음 시뮬 틱부터 EvaluateHeroAction 다시 호출됨 (IsAlive == true)
    
    Broadcast OnHeroResurrected
```

조건:
- 대상이 같은 팀 (Healer 등이 발동)
- 또는 자기 자신 (특수 자가 부활 버프 — v2 후보)
- 시전자(자기)는 살아있어야 함. 대상은 사망 상태 OK

v1 default: **부활 스킬 없음**. CharacterTable / SkillTable에 부활 어빌리티 추가될 때 활성화 (§5+ 시점).

## 3.12 검증 함수

| 함수 | 책임 |
|---|---|
| `AHeroPawn::IsAlive()` (§1.6) | State.Alive 보유 + State.Dead 미보유. 시뮬 틱 루프에서 건너뜀 판단 |
| `FBehaviorEvaluator::Evaluate(Pawn, Context)` | v1 stub — 사거리 안 가장 가까운 적 행동 반환 / 무효 액션. §4 본격 |
| `ComputeAttackResult(Inst, Tgt, Ctx)` | FCombatRng 사용. 미스/크리/데미지 산출. 결정성 보장 |
| `FCombatRng::GetStream(Ctx, Round)` (§1.8) | 시드 기반 결정성 RNG 캐시 |
| `FindNearestEnemyInRange(Pawn, Ctx)` | AttackRange 어트리뷰트 안 가장 가까운 적 팀 Pawn |

## 3.13 단위 테스트 (권장)

```
TEST: CombatSubsystem_SimTickAccumulator_FiresAt30Hz
    SimulateTick(ctx, 0.1s)   // 100ms = 3 sim ticks
    expect OnSimTick 호출 3회

TEST: CombatSubsystem_DotInterval_FixedAcrossSimRates
    Round 시작 → 1.0s 시뮬
    expect ApplyDoTForAllPawns 호출 2회 (t=0.5, 1.0)

TEST: ComputeAttackResult_HitMiss_Deterministic
    동일 MatchSeed + 동일 입력 → 동일 결과 100회 반복
    expect 100/100 동일

TEST: ComputeAttackResult_DefenseReducesDamage
    Attack=100, Defense=50 → Base = max(100 - 50*0.5, 1) = 75
    expect Result.FinalDamage in [75 * 0.9, 75 * 1.1]  (variance ±10%)

TEST: ComputeAttackResult_Critical_AppliesMultiplier
    bCritical=true, CritMultiplier=1.5 → FinalDamage = Base * 1.5 * Variance
    expect Result.bCritical == true

TEST: BasicAI_OutOfRange_MovesToEnemy
    Pawn AttackRange=100, Distance=200
    ApplyDefaultBehavior 호출
    expect Pawn 위치 = OldPos + Direction × Speed × SimTickInterval
    expect Distance 감소

TEST: BasicAI_InRange_OnCooldown_Kites
    Pawn AttackRange=500, Distance=300 (SafeDistance=450)
    ApplyDefaultBehavior 호출
    expect Pawn 적 반대 방향 이동
    expect Distance 증가

TEST: HeroPawn_FatalDamage_SetsDeadTag
    Pawn Health=10, IncomingDamage=100 GE 적용
    expect ASC.HasTag(State.Dead) == true
    expect Pawn.IsAlive() == false

TEST: Resurrect_RestoresAlive
    Pawn 사망 상태에서 ResurrectAbility 활성화
    expect ASC.HasTag(State.Alive) == true
    expect Pawn.IsAlive() == true
    expect Health > 0
```

## 3.14 구현 순서

1. `DamageTypes.h` — `FCombatAction`, `FAttackResult`
2. `UCombatSubsystem.h/.cpp` — 자리잡기 (`SimulateTick` stub)
3. `BehaviorEvaluator.h` namespace + v1 stub (`Evaluate` 가장 가까운 적)
4. 시뮬 틱 루프 (`OnSimTick`) + 영웅 행동 사이클 (`EvaluateHeroAction`)
5. 시뮬 틱 누적기 + 도트 누적기 (§3.2)
6. 기본 AI (`ApplyDefaultBehavior`) — 사거리 밖 이동 / 사거리 안 kiting
7. `FindNearestEnemy(InRange)` 헬퍼
8. `UGameplayAbility_BasicAttack` — 기본 공격 어빌리티
9. `ComputeAttackResult` — 미스/크리/데미지 공식 + `FCombatRng` 통합
10. 데미지 GameplayEffect (Instant, IncomingDamage Meta 어트리뷰트)
11. 도트 GameplayEffect 자리잡기 (`Damage.DoT` 태그) — 누적기는 §3.6
12. 부활 어빌리티 자리잡기 (v1 미사용, §5+ 활성화)
13. `AMatchGameMode::Tick`에 `UCombatSubsystem::SimulateTick` 호출 연결 (현재 §3 TODO 주석 해제)
14. (선택) 단위 테스트

> `UHeroAttributeSet::PostGameplayEffectExecute`의 사망 처리는 §1.5에 이미 박힘. §3엔 호출자만.

## 3.15 미결정

- **사거리 안 + 쿨다운 중 행동 디테일** — v1엔 단순 kiting (사거리 90% 유지). v2 / §6 영웅 역할 (Stalker 측면 / Sage 후방 등) + 팀 지침 (진형 밀도 / 교전 거리)이 위치 결정에 가중치 추가
- **`BaseSpeed` 단위 / 잠정값** — UU (= cm) 기본. 잠정 400 units/sec (= 4 m/sec). 영웅별 차이 잠정 (Warrior 300 / Rogue 500 / Archer 350 등). PIE 검증 후 조정
- **미스 / 크리 직업별 잠정값** — §7 ClassTable 도입 시 박힘. v1엔 헬퍼 함수가 잠정값 반환
- **데미지 공식** — 잠정 `max(Attack - Defense*0.5, 1) * Crit * Variance`. 단순. 플레이테스트 후 조정
- **데미지 분산** — 잠정 ±10%. 너무 작으면 단조로움 / 너무 크면 비결정적 느낌
- **GameplayEffectExecutionCalculation 도입** — UE 표준이지만 v1엔 우리 `ComputeAttackResult` 직접 사용. v2 검토 (특히 v2 서버 검증과의 호환성)
- **어빌리티 ID → 핸들 매핑** — v1엔 `Pawn->GetBasicAttackHandle()` 헬퍼 직접. §5+ ActionTable / AbilityTable 도입 시 정식 매핑 (`TMap<int32 ActionId, FGameplayAbilitySpecHandle>`)
- **영웅 간 충돌** — v1엔 통과 가능 (충돌 무시, 단순). v2 충돌 검사 (sphere collision) 검토 — 자동전투 행동 자연스러움 향상
- **부활 스킬 본격 적용** — v1엔 패턴만 자리잡기. §5+ SkillTable에 부활 어빌리티 추가 시 활성화
- **GE의 Periodic 자동 vs 우리 누적기** — 우리는 `MatchElapsedTime` 기반 명시 누적기. GE Period는 무시 (또는 비활성). 두 방식 혼용 안 함 — 결정성 일관성
- **시뮬 틱 30Hz vs 도트 0.5s jitter** — 33ms jitter (게임 logic 영향 없음, §3.2 명시). 만약 정확 동기 필요해지면 도트 간격을 `33.3ms × 15 = 500ms` 정확 또는 0.5333s로 변경 검토 (현재 OK)
- **`UCombatSubsystem` 누적기 위치** — Subsystem이 보유 (v1 단일 매치 가정). v2 동시 매치 지원 시 `AMatchGameMode` 또는 매치별 TMap으로 이전 (인터페이스 보존 마이그레이션)

## 3.16 Spec Writing Checklist 적용

> CLAUDE.md `Spec Writing Checklist` 두 번째 적용 사례. §2.15 패턴 따름 — 본문 책임 위치 + 메타 분석을 마지막에.

### 3.16.1 라이프사이클 다이어그램

```
[Match World 진입 — AMatchGameMode::BeginPlay]
  UCombatSubsystem (GameInstance 생명주기, 영구 보유)
    SimTickElapsed = 0 / NextDotApplyTime = 0
  
  AHeroPawn × N (Match World 생명주기 — SpawnHeroPawns에서 생성)
    UAbilitySystemComponent / UHeroAttributeSet (Pawn 자식, §1)
    
[RoundInProgress 진입]
  UCombatSubsystem::ResetSimState 호출 (시뮬 누적기 + 도트 누적기 리셋)
  AMatchGameMode::Tick → UCombatSubsystem::SimulateTick(MatchContext, EffectiveDelta)
    매 시뮬 틱 (30Hz):
      OnSimTick → EvaluateHeroAction (각 영웅)
        FBehaviorEvaluator::Evaluate (§3 stub, §4 본격)
        ExecuteAction → ASC->TryActivateAbility
          UGameplayAbility_BasicAttack::ActivateAbility
            ComputeAttackResult (FCombatRng)
            ApplyGameplayEffectSpecToTarget (Instant Damage GE)
              UHeroAttributeSet::PostGameplayEffectExecute (§1.5)
                Health 0 → ASC.AddTag(State.Dead)
                Broadcast OnHeroDied
      ApplyDefaultBehavior (사거리 밖 이동 / kiting)
    
    매 0.5s (MatchElapsedTime 기반 누적기, 시뮬 틱과 별도):
      ApplyDoTForAllPawns
        ActiveGameplayEffects 중 Damage.DoT 태그 → 데미지 적용

[Round 종료 — AMatchGameMode::EndRound]
  UCombatSubsystem 누적기 그대로 유지 (다음 라운드까지 매치 시간 누적)

[MatchEnd]
  UCombatSubsystem::ResetSimState — 누적기 리셋 (다음 매치 대비)
  AHeroPawn TearDownAfterMatch + Destroy (§2.4)

[OpenLevel(Meta) — Match World 소멸]
  AHeroPawn × N 소멸 / ASC / AttributeSet 소멸
  UCombatSubsystem 그대로 (GameInstance, 영구)
```

### 3.16.2 이벤트 / 델리게이트 인벤토리

| 이벤트 | 발동 위치 | Listener (예상) | 모든 경로 발동? |
|---|---|---|---|
| `UHeroAttributeSet` 사망 — `OnHeroDied` (잠정) | `PostGameplayEffectExecute` Health 0 도달 | 시뮬 / UI / 통계 | ✅ 단일 경로 (Health → 0은 모두 PostGameplayEffectExecute 통과) |
| `OnHeroResurrected` (잠정) | `UGameplayAbility_Resurrect::ActivateAbility` | UI / 통계 | ✅ |
| GE 적용 (`OnGameplayEffectApplied`) | ASC 내부 (UE 표준) | 시뮬 안 직접 사용 안 함 | UE 표준 |
| `OnAttackResult` (잠정) | `UGameplayAbility_BasicAttack::ActivateAbility` 데미지 적용 후 | UI (데미지 표시) / 통계 | ✅ |

> v1 명세엔 `OnHeroDied` / `OnHeroResurrected` 자리잡기만. 본격 UI 연동은 §UI 명세 시점.

### 3.16.3 시스템 간 통신 패턴

```
AMatchGameMode (서버 권한, World)
  ↓ Tick (RoundInProgress 시) → SimulateTick(MatchContext, EffectiveDelta)
  
UCombatSubsystem (GameInstance)
  ↓ OnSimTick → EvaluateHeroAction (영웅별)
  
AHeroPawn (Match World, ASC 보유)
  ↓ FBehaviorEvaluator::Evaluate → FCombatAction
  ↓ ExecuteAction → ASC->TryActivateAbility
  
UGameplayAbility_BasicAttack (어빌리티)
  ↓ ComputeAttackResult (FCombatRng — 결정성)
  ↓ MakeDamageSpec → ApplyGameplayEffectSpecToTarget
  
TargetASC → UHeroAttributeSet::PostGameplayEffectExecute (§1.5)
  ↓ IncomingDamage Meta → Health 감소
  ↓ Health 0 → State.Dead 태그 / OnHeroDied
```

핵심:
- **단방향 흐름** — Tick → 시뮬 → 행동 평가 → 어빌리티 → 데미지. 역방향 의존 없음
- **World 경계 통신 없음** — 시뮬 전체가 Match World 안에서 일어남. AHeroPawn / ASC / AttributeSet 모두 Match World 생명주기
- **UCombatSubsystem만 GameInstance** — 누적기 보유 (라운드 간 / 매치 간 상태 관리)
- **결정성 보장** — `FCombatRng` 단일 진실 원천. GE의 Period 자동 / FMath::Rand 우회 없음

### 3.16.4 Mental Simulation

**시나리오 1 — 1라운드 자동전투 (60초, 30Hz 시뮬)**:
```
RoundInProgress 진입 (t=0)
  UCombatSubsystem.ResetSimState — 누적기 0
  
[t=0.0333s] AMatchGameMode::Tick (World 틱)
  EffectiveDelta = 0.0333 × SpeedMultiplier(1.0) = 0.0333s
  SimulateTick(ctx, 0.0333)
    SimTickElapsed = 0.0333 ≥ 0.0333 (SimTickInterval) → OnSimTick 호출
      for Pawn in (TeamA + TeamB):
        Pawn1 (Warrior, AttackRange=100):
          Distance to NearestEnemy = 500 (사거리 밖)
          ApplyDefaultBehavior → 직선 이동 (Speed=400 × 0.0333 = 13.3 units)
          NewPos = Pos + Direction × 13.3
        Pawn2 (Archer, AttackRange=600):
          Distance = 500 (사거리 안)
          HasAvailableAbility → BasicAttack 쿨다운 OK
          Evaluate → FCombatAction{ Action=BasicAttack, Target=Enemy1 }
          ExecuteAction → ASC.TryActivateAbility(BasicAttackHandle)
            ComputeAttackResult:
              Rng = FCombatRng.GetStream(matchSeed=42, round=1)
              HitChance=95% / RollHit → true
              CritChance=10% / RollCritical → false
              Damage = max(80 - 30*0.5, 1) × 1.0 × 1.05 = 68.25
            ApplyGEToTarget (Instant Damage)
              Enemy1.IncomingDamage = 68.25
              PostGameplayEffectExecute → Enemy1.Health -= 68.25
            StartBasicAttackCooldown → 쿨다운 1.0s (sim-tick 구동, State.OnCooldown Loose 태그)
        ...

[t=0.5s] (15 시뮬 틱 후)
  도트 누적기: MatchElapsedTime = 0.499 < NextDot = 0.5 → 아직 안 적용
  
[t=0.533s] (16 시뮬 틱)
  도트 누적기: MatchElapsedTime = 0.533 ≥ 0.5 → ApplyDoTForAllPawns
    Enemy1에 BurnDoT (Damage.DoT 태그) ActiveEffect 있음
    TickDamage = 10 → Enemy1.Health -= 10
    NextDot = 1.0
  
[t=60s] AMatchGameMode::Tick — MatchElapsedTime ≥ 60s
  EndRound → TransitionToState(TacticEdit)
  시뮬 잠시 중단 (TacticEdit 30s 동안 SimulateTick 호출 X)
```

**시나리오 2 — 영웅 사망 + 부활** (v1엔 부활 스킬 없음 — 향후 §5+):
```
Pawn1.Health 0 도달
  PostGameplayEffectExecute (§1.5):
    ASC.AddTag(State.Dead) / RemoveTag(State.Alive)
    OnHeroDied.Broadcast(Pawn1)
  
  다음 시뮬 틱: EvaluateHeroAction에서 if not Pawn.IsAlive() → continue
  Pawn1은 매치 종료까지 미참여
  
[향후 §5+ 부활 스킬 추가 시]
  Pawn2 (Healer)가 부활 어빌리티 발동, Target=Pawn1
    Pawn1.ASC.RemoveTag(State.Dead) / AddTag(State.Alive)
    Pawn1.Health = MaxHealth × 0.5
    OnHeroResurrected.Broadcast(Pawn1)
    Pawn1은 다음 시뮬 틱부터 EvaluateHeroAction 재참여
```

**시나리오 3 — 배속 4x (비동기 PvP)**:
```
SetSpeedMultiplier(4.0) — AsyncPvP
[t=0.0333s] World 틱
  EffectiveDelta = 0.0333 × 4.0 = 0.1333s
  SimulateTick(ctx, 0.1333)
    SimTickElapsed = 0.1333 ≥ 0.0333 → OnSimTick (1회)
      0.1 남음
    SimTickElapsed = 0.1 ≥ 0.0333 → OnSimTick (2회)
      0.0667 남음
    SimTickElapsed = 0.0667 ≥ 0.0333 → OnSimTick (3회)
      0.0333 남음
    SimTickElapsed = 0.0333 ≥ 0.0333 → OnSimTick (4회)
      0 남음
  → 1 World 틱에 시뮬 4 틱 처리 (4x 배속 정확히 반영)
```

### 3.16.5 Open Questions

§3.15 미결정 항목 참조. 핵심:
- 사거리 안 + 쿨다운 중 행동 → v2 §6 영웅 역할/팀 지침 가중치
- `BaseSpeed` / 미스·크리 잠정값 → PIE 검증 + §7 ClassTable
- 데미지 공식 / 분산 → 플레이테스트 후 조정
- GameplayEffectExecutionCalculation 도입 → v2
- 영웅 간 충돌 → v2 검토
- v2 NavMesh + Pathfinding (§3.5 Q5 결정 — 2026-06-08 사용자 결정으로 v3+ → **v2 이동**, 게임 정체성 측면) → spec 마지막 백로그

---

# §4. BehaviorEvaluator — 3계층 utility 합산 + 가중 추첨

> §3 시뮬에서 `FBehaviorEvaluator::Evaluate` stub만 박힘 (v1 가장 가까운 적 반환). §4에서 본격 구현 — 영웅 작전 슬롯 + 영웅 역할 + 팀 지침의 utility를 합산해 가중 추첨.
>
> **MVP (v1)**: 코드 기반 utility 합산 (CLAUDE.md "Release Stages"). State Tree는 v2 도입 (사용자 결정 2026-06-08, 디자인 §8.2).
>
> 작성: 2026-06-08. Spec Writing Checklist 네 번째 적용.

## 4.1 파일/폴더 구조

§3에서 신규된 파일 그대로. §4엔 본격 본문:
- `Public/Combat/BehaviorEvaluator.h` — namespace 선언 (§3 stub 시그니처 박힘)
- `Private/Combat/BehaviorEvaluator.cpp` — 본격 구현 (§3 stub 대체)

§5, §6에서 추가:
- `ConditionEvaluator.h/.cpp` (§5)
- `ActionExecutor.h/.cpp` (§5)
- `HeroRoleEvaluator.h/.cpp` (§6)
- `TeamInstructionEvaluator.h/.cpp` (§6)

## 4.2 3계층 utility 합산 구조

```
EvaluateBehavior(Hero, MatchContext) → FCombatAction:
    Candidates = []
    
    // 1. 영웅 작전 슬롯 평가 (§5)
    for slot in Hero.TacticSlots (priority order 0~7):
        if not slot.bEnabled: continue
        if FConditionEvaluator::EvaluateCondition(slot, Hero, MatchContext):
            base_utility = GetSlotPriorityWeight(slot.SlotIndex)   // 0번=1.5, 1번=1.4...
            base_utility *= slot.UtilityScore   // v2 인자 강도, v1엔 1.0
            Candidates.Add({ FActionExecutor::ResolveAction(slot, ...), base_utility, source="HeroTactics" })
    
    // 2. 영웅 역할 기본 행동 평가 (§6)
    role_action = FHeroRoleEvaluator::GetDefaultAction(Hero, MatchContext)
    if role_action.IsValid():
        Candidates.Add({ role_action, HeroRoleWeight=1.0, source="HeroRole" })
    
    // 3. 팀 지침 영향 (§6) — 후보 행동 utility 가감 (×0.5 ~ ×1.5)
    for c in Candidates:
        c.utility *= FTeamInstructionEvaluator::GetMultiplier(c.action, Hero, MatchContext)
    
    if Candidates.IsEmpty():
        return FCombatAction{ bValid=false }   // 기본 AI (§3.5 ApplyDefaultBehavior)
    
    // 4. 가중 추첨 (§1.8 FCombatRng::WeightedPick)
    return WeightedPick(Candidates, Rng).Action
```

## 4.3 가중 추첨 (WeightedPick) — 핵심 원칙

§1.8 `FCombatRng::WeightedPick(Rng, Weights)` 활용 — utility를 가중치로 추첨.

**최고 utility 단일 선택 X**:
- 단일 선택은 매 시뮬에 같은 행동 반복 → 자동전투 단조로움
- 가중 추첨은 utility 비례 확률로 다양성 유지
- 결정성 RNG 기반 (시드 동일 → 결과 동일, v2 서버 검증 가능)

예: A utility 1.4 / B utility 1.0
- A 확률 ≈ 58% / B ≈ 42% — A 자주 선택되지만 B도 가끔. 자동전투 다양성

## 4.4 utility 잠정값 (v1)

### 작전 슬롯 우선순위 가중치 — 선형 감소
```
0번 → 1.5
1번 → 1.4
2번 → 1.3
3번 → 1.2
4번 → 1.1
5번 → 1.0
6번 → 0.9
7번 → 0.8
```
공식: `1.5 - SlotIndex × 0.1`. ConstantTable 키 `Tactic_Slot_Weight_Base = 1.5` / `Tactic_Slot_Weight_Step = -0.1` 으로 확장 가능.

### 영웅 역할 가중치
- `HeroRoleWeight = 1.0` (잠정 공통)
- §6에서 각 역할의 DefaultAction이 어떻게 utility 기여하는지 결정

### 팀 지침 multiplier 범위
- 0.5 ~ 1.5 (잠정)
- 예: Combat Stance "Aggressive" → Attack action ×1.3 / "Defensive" → Attack ×0.7
- §6에서 각 팀 지침 카테고리별 multiplier 정의

## 4.5 §5, §6 의존성 — 인터페이스만 §4에 박음

§4 framework. §5, §6이 본격 구현.

### §5 ConditionEvaluator / ActionExecutor (인터페이스)
```cpp
namespace FConditionEvaluator
{
    /** §5 본격 — slot의 Condition을 Hero / Context에 평가 */
    FANTASYMANAGER_API bool EvaluateCondition(const FTacticSlot& Slot, AHeroPawn* Hero, const FMatchContext& Ctx);
}

namespace FActionExecutor
{
    /** §5 본격 — slot.ActionId를 FCombatAction으로 변환 (Target 결정 포함) */
    FANTASYMANAGER_API FCombatAction ResolveAction(const FTacticSlot& Slot, AHeroPawn* Hero, const FMatchContext& Ctx);
}
```

### §6 HeroRoleEvaluator / TeamInstructionEvaluator (인터페이스)
```cpp
namespace FHeroRoleEvaluator
{
    /** §6 본격 — 영웅 역할의 기본 행동 (Guardian = ProtectAlly 등) */
    FANTASYMANAGER_API FCombatAction GetDefaultAction(AHeroPawn* Hero, const FMatchContext& Ctx);
}

namespace FTeamInstructionEvaluator
{
    /** §6 본격 — 팀 지침이 행동 utility에 곱하는 multiplier (0.5~1.5) */
    FANTASYMANAGER_API float GetMultiplier(const FCombatAction& Action, AHeroPawn* Hero, const FMatchContext& Ctx);
}
```

## 4.6 `FBehaviorEvaluator` 본격 인터페이스 (§3 stub 대체)

```cpp
// BehaviorEvaluator.h
namespace FBehaviorEvaluator
{
    /**
     * MVP (v1) 본격 — 3계층 utility 합산 + 가중 추첨.
     * v2 State Tree 마이그레이션 시 utility 계산 함수는 Task/Evaluator 본문에서 호출.
     */
    FANTASYMANAGER_API FCombatAction Evaluate(AHeroPawn* Pawn, const FMatchContext& MatchContext);

    /** 작전 슬롯 우선순위 가중치 — index 0~7 → 1.5~0.8 (0.1 step). TODO(§9): ConstantTable */
    FANTASYMANAGER_API float GetSlotPriorityWeight(int32 SlotIndex);
}
```

### 본문 의사코드

```cpp
FCombatAction FBehaviorEvaluator::Evaluate(AHeroPawn* Pawn, const FMatchContext& Ctx)
{
    if (!IsValid(Pawn) || !Pawn->IsAlive()) return FCombatAction{};
    
    TArray<FCandidateAction> Candidates;
    
    // 1. 영웅 작전 슬롯 (§5)
    for slot in Pawn.TacticSlots:
        if not slot.bEnabled: continue
        if not FConditionEvaluator::EvaluateCondition(slot, Pawn, Ctx): continue
        Action = FActionExecutor::ResolveAction(slot, Pawn, Ctx)
        if not Action.IsValid(): continue
        utility = GetSlotPriorityWeight(slot.SlotIndex) * slot.UtilityScore
        Candidates.Add({ Action, utility, ESource::HeroTactics })
    
    // 2. 영웅 역할 (§6)
    RoleAction = FHeroRoleEvaluator::GetDefaultAction(Pawn, Ctx)
    if RoleAction.IsValid():
        Candidates.Add({ RoleAction, HeroRoleWeight=1.0, ESource::HeroRole })
    
    // 3. 팀 지침 영향 (§6)
    for c in Candidates:
        c.utility *= FTeamInstructionEvaluator::GetMultiplier(c.action, Pawn, Ctx)
    
    if Candidates.IsEmpty():
        return FCombatAction{ bValid=false }
    
    // 4. 가중 추첨 — 결정성 RNG
    FRandomStream& Rng = FCombatRng::GetStream(Ctx, Ctx.CurrentRound)
    TArray<float> Weights = [c.utility for c in Candidates]
    int32 PickedIdx = FCombatRng::WeightedPick(Rng, Weights)
    
    return Candidates[PickedIdx].Action
}

float FBehaviorEvaluator::GetSlotPriorityWeight(int32 SlotIndex)
{
    return FMath::Max(1.5f - SlotIndex * 0.1f, 0.1f)   // 잠정 (TODO §9: ConstantTable)
}
```

> §3 stub은 §5, §6 미존재라 작전 슬롯 / 영웅 역할 분기 미작동 — `FindNearestEnemyInRange`로 단순화. §4 본격은 §5, §6 명세 완료 후 활성. v1 점진적 진화.

## 4.7 v2 State Tree 호환 패턴

CLAUDE.md "Release Stages" v2 State Tree 마이그레이션 친화 설계:

1. **utility 계산 함수는 모두 순수 함수**:
   - `GetSlotPriorityWeight(int32) → float`
   - `FConditionEvaluator::EvaluateCondition(...) → bool`
   - `FHeroRoleEvaluator::GetDefaultAction(...) → FCombatAction`
   - `FTeamInstructionEvaluator::GetMultiplier(...) → float`
   - **State Tree Task/Evaluator 본문에서 그대로 호출 가능** (마이그레이션 비용 거의 0)
2. **`Evaluate` 진입점만 v2에 교체** — `UCombatSubsystem`이 State Tree Tick 호출로 변경. 내부 utility 로직은 그대로
3. **결정성 RNG (`FCombatRng`) 단일 진실 원천** — State Tree Task 안에서도 동일 RNG 사용. 결정성 회귀 없음

→ **MVP 코드 80~90% v2 재사용** 보장.

## 4.8 단위 테스트 (권장)

```
TEST: FBehaviorEvaluatorSlotPriorityTest
    expect GetSlotPriorityWeight(0) == 1.5
    expect GetSlotPriorityWeight(7) == 0.8
    expect GetSlotPriorityWeight(8) == 0.7  // 우선순위 무한 확장 가능
    expect GetSlotPriorityWeight(100) == 0.1  // 최소 clamp

TEST: FBehaviorEvaluatorDeterministicTest
    동일 시드 + 동일 입력 → 동일 결과 (100회 반복)

TEST: FBehaviorEvaluatorNoCandidatesTest
    빈 TacticSlots + Role DefaultAction null
    expect Result.bValid == false

TEST: FBehaviorEvaluatorWeightedPickDistributionTest
    Action A utility 10, Action B utility 1
    1000회 반복: A 선택률 ∈ [85%, 95%], B ∈ [5%, 15%]

TEST: FBehaviorEvaluatorTeamInstructionMultiplierTest
    Aggressive 지침 → Attack action utility ×1.3 (mock TeamInstructionEvaluator)
    Defensive 지침 → ×0.7
```

§3.13 ComputeAttackResult 단위 테스트와 동일 패턴 — `ApplicationContextMask` 대신 `EditorContext | ClientContext` (UE 5.7).

## 4.9 구현 순서

1. `FBehaviorEvaluator::GetSlotPriorityWeight` (단순 헬퍼)
2. `FCandidateAction` 내부 struct + `ESource` enum 정의
3. `FConditionEvaluator` / `FActionExecutor` / `FHeroRoleEvaluator` / `FTeamInstructionEvaluator` **stub** (§5, §6 미작성이라 빈 구현 + UE_LOG)
4. `FBehaviorEvaluator::Evaluate` 본격 — utility 합산 + 가중 추첨
5. `FCombatRng::WeightedPick` 검증 (§1.8 stub 본격 확인)
6. (선택) 단위 테스트 — SlotPriority / Deterministic / NoCandidates / Distribution
7. **§5 명세 + 구현** → `FConditionEvaluator` / `FActionExecutor` 본격
8. **§6 명세 + 구현** → `FHeroRoleEvaluator` / `FTeamInstructionEvaluator` 본격
9. §4 Evaluate 본격 동작 활성 (§5, §6 완료 후)

> §4 본격 동작은 §5 + §6 완료 의존. §4 명세는 framework + helper stub 박힘.

## 4.10 미결정

- **HeroRoleWeight 잠정 1.0** — 영웅 역할이 utility에 어떻게 기여하는지 §6 결정 (각 역할마다 다른 가중치? 또는 공통 1.0 + DefaultAction이 utility 영향?)
- **팀 지침 multiplier 0.5~1.5 범위** — 각 카테고리(전투 자세/진형 밀도/교전 거리/타겟 집중도)별 정확한 multiplier는 §6 결정
- **`Slot.UtilityScore` 필드의 v1 default** — 잠정 1.0 (인자 강도 통합은 v2 — 디자인 §8.2). FTacticSlot struct에 미리 박힌 필드 (§5에서 정의)
- **`FCombatRng::WeightedPick` 알고리즘** — §1.8에 박힌 namespace 헬퍼. v1 stub 검증 시점에 정확성 확인 (가중치 누적합 + 균등 random)
- **utility 음수/0 처리** — 0은 추첨 후보 자동 제외 (확률 0). 음수는 0으로 clamp + Warning 로그
- **`SlotPriorityWeight` ConstantTable 키** (`Tactic_Slot_Weight_Base` / `Tactic_Slot_Weight_Step`) — §9
- **`FBehaviorEvaluator::Evaluate` 호출 빈도** — §3.3 영웅 행동 사이클 매 시뮬 틱 (30Hz). v2 State Tree 시점엔 Task 안 호출
- **단일 작전 슬롯이 같은 행동을 여러 후보로 만드나** — 한 슬롯 = 한 Action. 작전 슬롯 8개 = 최대 후보 8개. 영웅 역할 1개 추가 → 총 최대 9개
- **`FCandidateAction.source` (ESource) 사용처** — 디버깅 / UI 표시용. v1엔 로그만 사용. v2에 사용자 매치 리플레이 UI에 노출

## 4.11 Spec Writing Checklist 적용

### 4.11.1 라이프사이클 다이어그램

```
[매치 시작 — §1, §2]
  UCombatSubsystem (GameInstance, 영구)
  AHeroPawn × N (Match World)
    TacticSlots (§5, csv 기반 user input)
    HeroRole / TeamInstructions (§6, csv 기반 user input)

[시뮬 틱 — §3 OnSimTick]
  for each Pawn:
    if Pawn.IsAlive() && Pawn.HasAvailableAbility():
      FCombatAction = FBehaviorEvaluator::Evaluate(Pawn, MatchContext)
        ↓ Candidates = []
        ↓ 1. 작전 슬롯 평가 (§5)
        ↓ 2. 영웅 역할 평가 (§6)
        ↓ 3. 팀 지침 multiplier (§6)
        ↓ 4. WeightedPick (FCombatRng)
        return Candidates[Picked].Action
      Pawn->ExecuteAction(Action)
    else:
      ApplyDefaultBehavior (§3.5 직선 이동 / kiting)

[Pawn 소멸 — §2.4 EndMatch]
  Candidates / FCandidateAction 객체는 시뮬 틱 단위 일시 — Pawn / 함수 스택과 함께 소멸 (TArray 자동 해제)
```

### 4.11.2 이벤트 / 델리게이트 인벤토리

§4는 매 시뮬 틱 호출되는 순수 평가 — **신규 이벤트 없음**.

§3, §5, §6의 기존 이벤트 (`OnHeroDied` / `OnAttackResult` 등) 그대로 작동.

> v2 State Tree 시점에 State 전환 이벤트 (`OnStateEntered` 등)가 추가될 수 있음 — v2 명세.

### 4.11.3 시스템 간 통신 패턴

```
UCombatSubsystem::OnSimTick (§3)
  ↓ EvaluateHeroAction
FBehaviorEvaluator::Evaluate (§4 framework)
  ↓ helper 함수 호출 (모두 순수 함수)
FConditionEvaluator (§5) / FActionExecutor (§5)
FHeroRoleEvaluator (§6) / FTeamInstructionEvaluator (§6)
  ↓ utility / action 반환 (부수 효과 없음)
FCombatRng::WeightedPick (§1.8)
  ↓ 추첨 인덱스
return FCombatAction
  ↓
UCombatSubsystem::ExecuteAction (§3.7)
  ↓
UGameplayAbility 활성화 (§3.7)
```

핵심:
- §4는 모든 helper의 **순수 함수성**에 의존 — Pawn / Context 입력 → 결과 반환. 부수 효과 없음
- 부수 효과는 `ExecuteAction` 이후 — 어빌리티가 GameplayEffect 적용 (§3.7)
- **결정성 RNG 단일 진실 원천** — `FCombatRng` 외 random 호출 없음

### 4.11.4 Mental Simulation

**시나리오 1 — 작전 슬롯 + 영웅 역할 + 팀 지침 모두 활성**:
```
Pawn (Mage, HP=300/700=43%, AttackRange=800)
  TacticSlots[0]: HP < 30% → Retreat → 조건 매치 X (43%)
  TacticSlots[1]: 사거리 안 적 + 쿨다운 OK → BasicAttack → ✅
    utility = GetSlotPriorityWeight(1) × 1.0 = 1.4
  TacticSlots[2]~[7]: 빈 슬롯

  HeroRole (Sage) DefaultAction = SupportAlly → utility = 1.0

  TeamInstructions:
    Combat Stance: Defensive
    Engagement Range: Ranged
    Effect: BasicAttack ×0.8 (Defensive 공격 utility 감소)
            SupportAlly ×1.3 (Defensive + Sage 지원)

  Candidates after multiplier:
    [0]: BasicAttack(EnemyA), utility 1.4 × 0.8 = 1.12
    [1]: SupportAlly(AllyB), utility 1.0 × 1.3 = 1.30

  WeightedPick → SupportAlly (≈54%) or BasicAttack (≈46%)
  → Sage가 Defensive 팀 지침일 때 지원 행동 약간 더 자주
```

**시나리오 2 — 빈 작전 슬롯 + 영웅 역할만 활성**:
```
사용자가 작전 슬롯 미편집 (default v1)
  TacticSlots 모두 bEnabled=false 또는 빈 ConditionId

  HeroRole (Guardian) DefaultAction = ProtectAlly → utility = 1.0
  TeamInstructions: Balanced → multiplier ×1.0

  Candidates: [{ ProtectAlly, 1.0 }]
  WeightedPick (단일 후보) → 항상 ProtectAlly

  → 작전 슬롯 미편집 시 영웅 역할이 default 행동 제공
```

**시나리오 3 — 모든 후보 무효 (기본 AI fallback)**:
```
사거리 밖 적 + 모든 슬롯 조건 미매치 + Role DefaultAction null
  Candidates.IsEmpty() == true
  Evaluate → FCombatAction{ bValid=false }
  UCombatSubsystem::EvaluateHeroAction:
    Candidate 없음 → ApplyDefaultBehavior (§3.5 직선 이동 / kiting)
```

**시나리오 4 — 결정성 검증 (v2 서버 재시뮬)**:
```
동일 MatchSeed + 동일 입력 (Pawn 상태 / Context 라운드 / TacticSlots)
  FBehaviorEvaluator::Evaluate 100회 반복
  → 100회 모두 동일 결과 (utility 값 / WeightedPick 인덱스 동일)
  v2 서버 검증: 같은 시드로 시뮬 재실행 → 클라 결과와 일치
```

**시나리오 5 — v2 State Tree 마이그레이션** (참고):
```
UCombatSubsystem::OnSimTick:
  for each Pawn:
    Pawn->StateTreeComponent->Tick(DeltaSeconds)   ← Evaluate 진입점 교체
      State Tree (HeroAI.uasset 또는 Guardian.uasset 등):
        Evaluator: UtilityScorer
          → GetSlotPriorityWeight (재사용)
          → FConditionEvaluator (재사용)
          → FHeroRoleEvaluator (재사용)
          → FTeamInstructionEvaluator (재사용)
        Task: ExecuteBestAction
          → FCombatRng::WeightedPick (재사용)
          → Pawn->ExecuteAction (재사용)
  → MVP 코드 80~90% 재사용. 진입점만 변경
```

### 4.11.5 Open Questions

§4.10 미결정 항목 참조. 핵심:
- HeroRoleWeight / 팀 지침 multiplier 정확값 — §6 결정
- WeightedPick 알고리즘 정확성 — §1.8 stub 검증 시점
- `Slot.UtilityScore` v1 default — §5 FTacticSlot 정의 (v1=1.0)
- utility 음수/0 처리 — clamp + 후보 제외

---

# §5. 영웅 작전 평가 — `FConditionEvaluator` + `FActionExecutor`

> 디자인 §6.1~§6.4 영웅 작전 시스템 + §6.3 행동 카테고리 구체화. §4 framework의 helper stub 본격화.

## 5.1 목표 + 결정 사항

§4가 박은 helper 인터페이스 4개 중 §5 영역(`FConditionEvaluator` / `FActionExecutor`) 본격 구현 + csv 데이터 박힘. §6은 별도.

**핵심 결정 (2026-06-09 사용자)**:
- **조건 v1 범위 = HP + Distance 2종** (옵션 B). 적 수 / 적 클래스는 v2 백로그
- **액션 v1 범위 = Attack 1종 + 3 TargetSelector** (Nearest / LowestHP / HighestHP). 스킬은 GAS 어빌리티 ID 매핑 자리잡기. 명시적 후퇴 v2 백로그
- **TacticSlots 초기 데이터 = `DefaultTacticTable.csv`** (옵션 A). FormationSubsystem 미존재라 v1엔 `AHeroPawn::InitializeForMatch`가 ClassId 기반 로드

**v1 fallback 제거**:
- DefaultTacticTable로 작전 슬롯이 채워지면 `FBehaviorEvaluator::Evaluate`가 Candidates ≥ 1 확보 → fallback 안 탐
- `BehaviorEvaluator.cpp`의 v1 fallback 블록 제거 (§4 TODO 주석 따라)

## 5.2 조건 카테고리 v1 + `ConditionTable.csv`

### 5.2.1 카테고리

```cpp
UENUM(BlueprintType)
enum class EConditionCategory : uint8
{
    None     UMETA(DisplayName="없음"),
    HP       UMETA(DisplayName="HP"),         // ConditionParam = 0~100 (백분율 int32)
    Distance UMETA(DisplayName="거리"),       // ConditionParam = 미터 단위 (csv 디자이너 친화)
    // v2 백로그:
    // EnemyCount     UMETA(DisplayName="적 수"),
    // EnemyClass     UMETA(DisplayName="적 클래스"),
};

UENUM(BlueprintType)
enum class EComparator : uint8
{
    None             UMETA(DisplayName="없음"),
    LessThan         UMETA(DisplayName="<"),
    LessEqual        UMETA(DisplayName="<="),
    Equal            UMETA(DisplayName="="),
    NotEqual         UMETA(DisplayName="!="),
    GreaterEqual     UMETA(DisplayName=">="),
    GreaterThan      UMETA(DisplayName=">"),
};
```

`EConditionCategory` + `EComparator`는 `Combat/CombatEnums.h` 또는 `Combat/ConditionEvaluator.h`에 박음 — 도메인 단위 헤더 (CLAUDE.md 룰).

### 5.2.2 거리 단위 — csv 미터 / 코드 cm 변환

- **csv `ConditionParam` 거리 = 미터** (디자인 §6.2 "n 미터 이내" 표현 통일, 디자이너 친화)
- **코드 평가 시 `* 100.0f` cm 변환** — `FVector::Dist`는 cm 반환 (UE 표준)
- **§7 `ClassTable.BaseAttackRange`는 cm 그대로 유지** — 두 단위 공존, ConditionParam만 미터 → cm 변환. v2 UI는 미터 표시 (변환)

### 5.2.3 ConditionTarget — v1 범위

`ETacticSlot.h`의 `ETacticTarget` enum (Self / Ally / Enemy / AllAlly / AllEnemy):

| Target | v1 평가 대상 |
|---|---|
| `Self` | Hero 자기 |
| `Ally` | **가장 가까운 살아있는 아군** (Self 제외) |
| `Enemy` | **가장 가까운 살아있는 적** |
| `AllAlly` | **v2 백로그** — v1엔 false 반환 + Warning |
| `AllEnemy` | **v2 백로그** — v1엔 false 반환 + Warning |

v2 확장 — AllAlly / AllEnemy는 평균/최저/최고 등 집계 평가. 평가 의미 정의 필요 (Comparator가 어디에 적용?).

### 5.2.4 `FConditionData` USTRUCT

```cpp
USTRUCT(BlueprintType)
struct FANTASYMANAGER_API FConditionData : public FTableRowBase
{
    GENERATED_BODY()

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Condition")
    EConditionCategory Category = EConditionCategory::None;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Condition")
    EComparator Comparator = EComparator::None;

    /** UI 표시용 (v2 작전 편집 UI). Localization 친화. v1엔 코드 동작에 영향 X. 디자이너 메모는 csv `#` 코멘트로 */
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Condition")
    FText DisplayName;
};
```

> `Target`은 `FConditionData`에 박지 않음 — 영웅 작전 슬롯별로 다름 (`FTacticSlot.ConditionTarget`). csv는 "어떤 조건 함수냐"만 박고, "누구를 평가할지"는 슬롯이 가진다.

### 5.2.5 잠정 csv

> ConditionId=0 = "조건 없는 기본 슬롯" — 항상 충족. DefaultTacticTable.csv 첫 슬롯에 박아 Candidates ≥ 1 보장 (영웅이 멈추는 일 방지). 코드는 발견 시 Warning 로그 — 디자이너가 csv 오타로 0 박은 경우 vs 의도된 기본 슬롯 구분 유도.

```csv
---,Category,Comparator,DisplayName
1,HP,LessThan,HP < X%
2,HP,LessEqual,HP <= X%
3,HP,GreaterThan,HP > X%
4,HP,GreaterEqual,HP >= X%
5,Distance,LessThan,거리 < X미터
6,Distance,LessEqual,거리 <= X미터
7,Distance,GreaterThan,거리 > X미터
8,Distance,GreaterEqual,거리 >= X미터
```

영웅 작전 슬롯이 `ConditionId` + `ConditionTarget` + `ConditionParam` 조합으로 구체화:
- `ConditionId=1, Target=Self, Param=30` → "자기 HP < 30%"
- `ConditionId=4, Target=Enemy, Param=50` → "가장 가까운 적 HP >= 50%"
- `ConditionId=5, Target=Enemy, Param=5` → "가장 가까운 적과의 거리 < 5미터"

> Equal / NotEqual은 HP·Distance같은 연속값에 의미 약함 — csv에서 제외. v2에서 EnemyClass 같은 enum 조건 추가 시 도입.

## 5.3 액션 카테고리 v1 + `ActionTable.csv`

### 5.3.1 카테고리 + TargetSelector

```cpp
UENUM(BlueprintType)
enum class EActionCategory : uint8
{
    None    UMETA(DisplayName="없음"),
    Attack  UMETA(DisplayName="공격"),       // v1 본격
    // v2 백로그:
    // Skill     UMETA(DisplayName="스킬"),
    // Retreat   UMETA(DisplayName="후퇴"),
};

UENUM(BlueprintType)
enum class ETargetSelector : uint8
{
    None        UMETA(DisplayName="없음"),
    Nearest     UMETA(DisplayName="가장 가까운"),
    LowestHP    UMETA(DisplayName="HP 가장 낮은"),
    HighestHP   UMETA(DisplayName="HP 가장 높은"),
    // v2 백로그:
    // PriorityTargetClass  UMETA(DisplayName="우선 타게팅 클래스"),   // ActionParam = ClassId (특정 클래스 우선, "같은 클래스만" 아님 — 임의 지정)
    // InRange              UMETA(DisplayName="사거리 안"),
};
```

### 5.3.2 GAS 어빌리티 매핑 자리잡기

`ActionTable.csv`의 `AbilityTag` 컬럼 = GameplayTag 문자열. v1엔 `Combat.Ability.BasicAttack` 한 종류. v2엔 Skill 어빌리티 추가 시 `Combat.Ability.Skill.Fireball` 등.

매핑 책임:
- `FActionExecutor::ResolveAction` — `ActionData.AbilityTag` → `FCombatAction.ActionId` (현재 ActionTable Id) 그대로 반환
- `UCombatSubsystem::ExecuteAction` — `FCombatAction.ActionId` → `Pawn->GetBasicAttackHandle()` (v1 한정. v2엔 ActionId → AbilitySpecHandle TMap)

> v1엔 `AbilityTag` 정보 평가 안 함 — BasicAttack 단일 가정. v2 어빌리티 추가 시 `UCombatSubsystem::ExecuteAction`에서 `AbilityTag` → `FGameplayAbilitySpecHandle` 매핑 도입.

### 5.3.3 `FActionData` USTRUCT

```cpp
USTRUCT(BlueprintType)
struct FANTASYMANAGER_API FActionData : public FTableRowBase
{
    GENERATED_BODY()

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Action")
    EActionCategory Category = EActionCategory::None;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Action")
    ETargetSelector TargetSelector = ETargetSelector::None;

    /** v2 GAS 어빌리티 매핑 — v1엔 평가 X (BasicAttack 단일 가정) */
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Action")
    FName AbilityTag;

    /** UI 표시용 (v2 작전 편집 UI). Localization 친화. v1엔 코드 동작에 영향 X. 디자이너 메모는 csv `#` 코멘트로 */
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Action")
    FText DisplayName;
};
```

### 5.3.4 잠정 csv

```csv
---,Category,TargetSelector,AbilityTag,DisplayName
1,Attack,Nearest,Combat.Ability.BasicAttack,가장 가까운 적 공격
2,Attack,LowestHP,Combat.Ability.BasicAttack,HP 낮은 적 공격
3,Attack,HighestHP,Combat.Ability.BasicAttack,HP 높은 적 공격
```

> `FTacticSlot.ActionParam`은 v1엔 unused. v2엔 영웅 작전 UI에서 ActionParam으로 TargetSelector overrides 가능 (예: ActionId=1 베이스 + ActionParam=2 → 결과적으로 LowestHP).

## 5.4 `DefaultTacticTable.csv` — 클래스별 기본 작전 프리셋

### 5.4.1 책임

- 매치 시작 시 영웅 작전 슬롯이 비어있으면 클래스별 기본 작전이 자동 채워짐
- 디자이너가 csv로 자유 튜닝 (Football Manager 패턴 — 디자인 §6.1+§7)
- v2 UI 작전 편집 도입 전 임시 데이터 — UI 도입 후엔 `SaveGame` per-hero 슬롯이 우선, 미설정 영웅만 기본값 적용

### 5.4.2 `FDefaultTacticData` USTRUCT

`UDataTable` row name = `{ClassId}_{SlotIndex}` 형식 (예: `Warrior_0` / `Archer_1`). 한 클래스가 여러 슬롯 가지므로 prefix 매칭으로 조회.

```cpp
USTRUCT(BlueprintType)
struct FANTASYMANAGER_API FDefaultTacticData : public FTableRowBase
{
    GENERATED_BODY()

    /** csv 컬럼 — 매핑/조회 키 */
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Tactic")
    FName ClassId;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Tactic")
    int32 SlotIndex = 0;

    /** Condition */
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Tactic|Condition")
    int32 ConditionId = 0;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Tactic|Condition")
    ETacticTarget ConditionTarget = ETacticTarget::Self;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Tactic|Condition")
    int32 ConditionParam = 0;

    /** Action */
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Tactic|Action")
    int32 ActionId = 0;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Tactic|Action")
    int32 ActionParam = 0;   // v1 unused

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Tactic")
    bool bEnabled = true;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Tactic")
    float UtilityScore = 1.0f;
};
```

### 5.4.3 잠정 csv (v1)

```csv
---,ClassId,SlotIndex,ConditionId,ConditionTarget,ConditionParam,ActionId,ActionParam,bEnabled,UtilityScore
Warrior_0,Warrior,0,0,Self,0,1,0,true,1.0       # 조건 없는 기본 Nearest 공격 (사거리 안 진입 후)
Warrior_1,Warrior,1,1,Enemy,30,2,0,true,1.2     # 적 HP < 30% → LowestHP (마무리)
Rogue_0,Rogue,0,0,Self,0,1,0,true,1.0           # 조건 없는 기본 Nearest 공격
Rogue_1,Rogue,1,1,Enemy,40,2,0,true,1.2         # 적 HP < 40% → LowestHP (마무리)
Archer_0,Archer,0,0,Self,0,2,0,true,1.0         # 조건 없는 기본 LowestHP 공격 (제압)
Archer_1,Archer,1,1,Enemy,50,3,0,true,1.1       # 적 HP < 50% → HighestHP (탱커 흔들기)
Mage_0,Mage,0,0,Self,0,3,0,true,1.0             # 조건 없는 기본 HighestHP 공격 (위협 우선)
Mage_1,Mage,1,1,Enemy,40,2,0,true,1.1           # 적 HP < 40% → LowestHP
Healer_0,Healer,0,0,Self,0,1,0,true,1.0         # 조건 없는 기본 Nearest 공격 (자기방어)
Healer_1,Healer,1,1,Self,50,1,0,true,1.0        # 자기 HP < 50% → Nearest (위협 제거. Heal은 v2)
```

> 슬롯 0은 모든 클래스에 ConditionId=0 (항상 충족) 패턴 — Candidates ≥ 1 보장으로 영웅 정지 방지.
> `Healer_1`은 v2 Heal 어빌리티 도입 전까지 "자기 방어 공격"으로 fallback. 디자인 §6.3 "스킬 사용" v2에서 ActionId 추가 후 row 교체.

### 5.4.4 매치 시작 시 TacticSlots 채움 흐름

```
AMatchGameMode::SpawnTeamPawns
  └→ SpawnActor<AHeroPawn>(Pos)
  └→ Pawn->InitializeForMatch(SourceInfo, Context)
       ├→ ASC + AttributeSet 초기화 (기존)
       ├→ Mesh / GameplayTag (기존)
       ├→ §5 신규: LoadDefaultTactics()
       │     ├→ GameData = GetGameInstance().GetSubsystem<UGameDataSubsystem>()
       │     ├→ TArray<FDefaultTacticData*> Rows = GameData->GetDefaultTacticsForClass(ClassId)
       │     ├→ for Row in Rows: TacticSlots.Add(ConvertToTacticSlot(Row))
       │     └→ TacticSlots.Sort by SlotIndex
       └→ BasicAttackHandle 등 (기존)
```

`UGameDataSubsystem::GetDefaultTacticsForClass(FName ClassId) → TArray<const FDefaultTacticData*>`:
- 내부 구현 옵션 A: `DefaultTacticTable->GetAllRows<FDefaultTacticData>()` 전체 순회 후 ClassId 일치 필터
- 옵션 B: 캐시 — startup 시 `TMap<FName ClassId, TArray<const FDefaultTacticData*>>` 미리 구축
- v1 단순 = **옵션 A** (5 클래스 × 2~3 슬롯 = 최대 25 row, 매치당 5번 호출 — 부하 무시 가능)
- v2엔 캐시로 마이그레이션 (영웅 100+ × csv 200 row 시점)

**ConditionId=0 슬롯 발견 시 Warning 1번** — 시뮬 틱마다 출력 X (PIE 로그 폭주 회피):
```cpp
// LoadDefaultTactics 안, 슬롯 추가 직후
if (Slot.ConditionId == 0)
{
    UE_LOG(LogHero, Warning,
        TEXT("LoadDefaultTactics — Hero=%s ClassId=%s SlotIndex=%d has ConditionId=0 (always-true). Verify designer intent."),
        *GetName(), *ClassId.ToString(), Slot.SlotIndex);
}
```
영웅 spawn 시점에 슬롯당 1번 → 의도 확인 효과 그대로, 빈도 30Hz × N hero → spawn당 1번.

## 5.5 `FConditionEvaluator` 본격

`Source/FantasyManager/Public/Combat/ConditionEvaluator.h` + cpp 갱신 — §4가 박은 stub (항상 false) 본격 교체.

### 5.5.1 인터페이스 변경 없음

```cpp
namespace FConditionEvaluator
{
    FANTASYMANAGER_API bool EvaluateCondition(const FTacticSlot& Slot, AHeroPawn* Hero, const FMatchContext& Ctx);
}
```

### 5.5.2 본문 의사코드

```cpp
bool FConditionEvaluator::EvaluateCondition(const FTacticSlot& Slot, AHeroPawn* Hero, const FMatchContext& Ctx)
{
    if (!IsValid(Hero) || !Hero->IsAlive()) return false;

    // ConditionId=0 = "조건 없는 기본 슬롯" — 항상 충족 (Candidates ≥ 1 보장 패턴), 조용히 반환.
    // 시뮬 30Hz × 영웅 5+ → Warning 폭주 — 디자이너 의도 확인 Warning은 AHeroPawn::LoadDefaultTactics 로드 시점에 슬롯당 1번 박음 (§5.4.4).
    if (Slot.ConditionId == 0)
    {
        return true;
    }

    UGameDataSubsystem* GameData = GetGameDataSubsystem(Hero);
    if (!GameData) return false;

    const FConditionData* CondData = GameData->GetRow<FConditionData>(Slot.ConditionId);
    if (!CondData)
    {
        UE_LOG(LogCombat, Warning, TEXT("ConditionId %d not found in ConditionTable"), Slot.ConditionId);
        return false;
    }

    switch (CondData->Category)
    {
        case EConditionCategory::HP:
            return EvaluateHPCondition(*CondData, Slot, Hero, Ctx);
        case EConditionCategory::Distance:
            return EvaluateDistanceCondition(*CondData, Slot, Hero, Ctx);
        case EConditionCategory::None:
            // ConditionId != 0인데 Category=None — csv 누락 / 디자이너 실수. 의도된 "조건 없는 슬롯"은 ConditionId=0 사용.
            UE_LOG(LogCombat, Warning, TEXT("ConditionId=%d Category=None — csv missing or designer error, returning false (use ConditionId=0 for intentional default slot)"), Slot.ConditionId);
            return false;
        default:
            // v2 백로그 — EnemyCount / EnemyClass 등 미지원 카테고리
            UE_LOG(LogCombat, Warning, TEXT("Unsupported ConditionCategory %d (v2 backlog)"), CondData->Category);
            return false;
    }
}
```

### 5.5.3 HP 평가

```cpp
bool EvaluateHPCondition(const FConditionData& CondData, const FTacticSlot& Slot, AHeroPawn* Hero, const FMatchContext& Ctx)
{
    AHeroPawn* TargetPawn = ResolveTacticTarget(Slot.ConditionTarget, Hero, Ctx);
    if (!IsValid(TargetPawn)) return false;

    const float CurrentHP = TargetPawn->GetCurrentHP();   // ASC AttributeSet 조회
    const float MaxHP = TargetPawn->GetMaxHP();
    if (MaxHP <= 0.0f) return false;
    const float Percentage = (CurrentHP / MaxHP) * 100.0f;

    return CompareValues(Percentage, static_cast<float>(Slot.ConditionParam), CondData.Comparator);
}
```

### 5.5.4 Distance 평가

```cpp
bool EvaluateDistanceCondition(const FConditionData& CondData, const FTacticSlot& Slot, AHeroPawn* Hero, const FMatchContext& Ctx)
{
    AHeroPawn* TargetPawn = ResolveTacticTarget(Slot.ConditionTarget, Hero, Ctx);
    if (!IsValid(TargetPawn)) return false;

    const float DistanceCm = FVector::Dist(Hero->GetActorLocation(), TargetPawn->GetActorLocation());
    const float ParamCm = static_cast<float>(Slot.ConditionParam) * 100.0f;   // 미터 → cm

    return CompareValues(DistanceCm, ParamCm, CondData.Comparator);
}
```

### 5.5.5 헬퍼

```cpp
/** Slot.ConditionTarget → 평가 대상 Pawn 결정. v1 = Self / Ally(가까운) / Enemy(가까운) */
AHeroPawn* ResolveTacticTarget(ETacticTarget Target, AHeroPawn* Hero, const FMatchContext& Ctx)
{
    switch (Target)
    {
        case ETacticTarget::Self:
            return Hero;
        case ETacticTarget::Ally:
            return FindNearestAliveAlly(Hero, Ctx);   // Self 제외
        case ETacticTarget::Enemy:
            return FindNearestAliveEnemy(Hero, Ctx);
        case ETacticTarget::AllAlly:
        case ETacticTarget::AllEnemy:
            UE_LOG(LogCombat, Warning, "AllAlly/AllEnemy not supported in v1 (TODO v2)");
            return nullptr;
        default:
            return nullptr;
    }
}

bool CompareValues(float Left, float Right, EComparator Comp)
{
    constexpr float Tolerance = 0.0001f;
    switch (Comp)
    {
        case EComparator::LessThan:     return Left < Right;
        case EComparator::LessEqual:    return Left <= Right;
        case EComparator::Equal:        return FMath::IsNearlyEqual(Left, Right, Tolerance);
        case EComparator::NotEqual:     return !FMath::IsNearlyEqual(Left, Right, Tolerance);
        case EComparator::GreaterEqual: return Left >= Right;
        case EComparator::GreaterThan:  return Left > Right;
        default:                        return false;
    }
}
```

> `FindNearestAliveAlly` / `FindNearestAliveEnemy` 헬퍼는 §3에 이미 박혀있을 가능성 — 위치 확인 후 재사용. 없으면 `Combat/CombatUtils.h` 등에 박음.

### 5.5.6 ASC HP 조회 자리잡기

`AHeroPawn::GetCurrentHP()` / `GetMaxHP()` 헬퍼가 미존재면 §5 구현 시 추가:

```cpp
float AHeroPawn::GetCurrentHP() const
{
    return IsValid(Attributes) ? Attributes->GetHP() : 0.0f;
}
float AHeroPawn::GetMaxHP() const
{
    return IsValid(Attributes) ? Attributes->GetMaxHP() : 0.0f;
}
```

## 5.6 `FActionExecutor` 본격

### 5.6.1 인터페이스 변경 없음

```cpp
namespace FActionExecutor
{
    FANTASYMANAGER_API FCombatAction ResolveAction(const FTacticSlot& Slot, AHeroPawn* Hero, const FMatchContext& Ctx);
}
```

### 5.6.2 본문 의사코드

```cpp
FCombatAction FActionExecutor::ResolveAction(const FTacticSlot& Slot, AHeroPawn* Hero, const FMatchContext& Ctx)
{
    if (!IsValid(Hero) || !Hero->IsAlive()) return FCombatAction{};
    if (Slot.ActionId <= 0) return FCombatAction{};

    UGameDataSubsystem* GameData = GetGameDataSubsystem(Hero);
    if (!GameData) return FCombatAction{};

    const FActionData* ActionData = GameData->GetRow<FActionData>(Slot.ActionId);
    if (!ActionData)
    {
        UE_LOG(LogCombat, Warning, "ActionId %d not found in ActionTable", Slot.ActionId);
        return FCombatAction{};
    }

    switch (ActionData->Category)
    {
        case EActionCategory::Attack:
            return ResolveAttackAction(*ActionData, Slot, Hero, Ctx);
        default:
            UE_LOG(LogCombat, Warning, "ActionCategory %d not supported in v1", ActionData->Category);
            return FCombatAction{};
    }
}
```

### 5.6.3 Attack 액션 + TargetSelector

```cpp
FCombatAction ResolveAttackAction(const FActionData& ActionData, const FTacticSlot& Slot, AHeroPawn* Hero, const FMatchContext& Ctx)
{
    AHeroPawn* Target = SelectAttackTarget(ActionData.TargetSelector, Hero, Ctx);
    if (!IsValid(Target)) return FCombatAction{};

    FCombatAction Action;
    Action.ActionId = Slot.ActionId;   // ActionTable Id 그대로
    Action.Target = Target;
    Action.bValid = true;
    return Action;
}

AHeroPawn* SelectAttackTarget(ETargetSelector Selector, AHeroPawn* Hero, const FMatchContext& Ctx)
{
    TArray<AHeroPawn*> Enemies = GetAliveEnemies(Hero, Ctx);
    if (Enemies.IsEmpty()) return nullptr;

    switch (Selector)
    {
        case ETargetSelector::Nearest:
        {
            return *Algo::MinElementBy(Enemies, [Hero](const AHeroPawn* P)
            {
                return FVector::DistSquared(Hero->GetActorLocation(), P->GetActorLocation());
            });
        }
        case ETargetSelector::LowestHP:
        {
            return *Algo::MinElementBy(Enemies, [](const AHeroPawn* P) { return P->GetCurrentHP(); });
        }
        case ETargetSelector::HighestHP:
        {
            return *Algo::MaxElementBy(Enemies, [](const AHeroPawn* P) { return P->GetCurrentHP(); });
        }
        default:
            UE_LOG(LogCombat, Warning, "Unknown TargetSelector %d", Selector);
            return nullptr;
    }
}
```

> 사거리 필터 적용 안 함 — Condition으로 "거리 < 사거리" 작전이 박혀있으면 그쪽이 거리 평가. 사거리 밖 적도 타게팅 가능 (이동 후 공격). 사거리 안 진입은 `UCombatSubsystem::ExecuteAction` + 기본 AI(§3.5)가 처리.

## 5.7 §4 v1 fallback 제거

`BehaviorEvaluator.cpp`의 v1 fallback 블록 (§4.6 TODO 주석 박힌 곳) 삭제:

```cpp
// 제거 대상
if (Candidates.IsEmpty())
{
    AHeroPawn* Target = FindNearestEnemyInRange(Pawn, MatchContext);
    if (IsValid(Target))
    {
        FCombatAction Fallback;
        Fallback.ActionId = 1;
        Fallback.Target = Target;
        Fallback.bValid = true;
        Candidates.Add({ Fallback, 1.0f, ESource::HeroRole });
    }
}
```

v1 fallback 블록 + `FindNearestEnemyInRange` 헬퍼 함수 자체도 제거 (§5 이후 호출처 0). `BehaviorEvaluator.h` 선언 + `.cpp` 정의 모두 삭제 완료 (reviewer fix 2026-06-09).

제거 후 Candidates 비어있으면 `FCombatAction{bValid=false}` 반환 — §3 `EvaluateHeroAction`이 `ApplyDefaultBehavior` (사거리 밖 직선 이동 / 사거리 안 + 쿨다운 중 kiting)로 분기.

### 5.7.1 PIE 회귀 방지 — DefaultTacticTable 채움 검증

v1 fallback 제거 후 `DefaultTacticTable.csv`가 PIE에서 정상 로드되는지 검증 필요:
- `UGameDataSubsystem` startup 로그에 "Loaded DefaultTacticTable: X rows" 출력
- 영웅 spawn 후 `TacticSlots.Num() > 0` (예: Warrior = 2 슬롯)
- 매치 시작 후 Output Log에서 BasicAttack 자동 발동 (작전 1번 Distance < 5m 만족 시)
- 발동 안 하면: `LoadDefaultTactics` 실패 / csv 컬럼 mismatch / GameDataSubsystem 초기화 timing 의심

## 5.8 단위 테스트

`Source/FantasyManager/Private/Tests/ConditionEvaluatorTest.cpp` + `ActionExecutorTest.cpp` 신규.

### 5.8.1 ConditionEvaluator

1. **HP_SelfLessThan** — Hero HP 50/100 (50%), ConditionId=1 (HP <), Target=Self, Param=60 → true
2. **HP_SelfGreaterThan** — Hero HP 50/100, ConditionId=3 (HP >), Target=Self, Param=40 → true
3. **HP_EnemyLessThan_NearestEnemy** — Enemy[0] HP 20%, Enemy[1] HP 80%, Hero 가까운 적은 Enemy[0]. ConditionId=1, Target=Enemy, Param=30 → true
4. **Distance_EnemyLessThan_MeterConversion** — Hero (0,0,0), Enemy (300,0,0) = 3m 거리. ConditionId=5 (Distance <), Target=Enemy, Param=5 (미터) → true (3m < 5m)
5. **InvalidConditionId** — ConditionId=999 → false + Warning
6. **DeadHero** — Hero.IsAlive=false → false (조건 평가 안 함)

### 5.8.2 ActionExecutor

1. **Attack_Nearest** — Enemies = [(500,0), (200,0), (800,0)]. Hero (0,0,0). TargetSelector=Nearest → Enemies[1]
2. **Attack_LowestHP** — Enemies HP = [80, 30, 60]. TargetSelector=LowestHP → Enemies[1]
3. **Attack_HighestHP** — Enemies HP = [80, 30, 60]. TargetSelector=HighestHP → Enemies[0]
4. **NoAliveEnemies** — Enemies all dead → invalid action
5. **InvalidActionId** — ActionId=999 → invalid + Warning

### 5.8.3 BehaviorEvaluator 통합 테스트 (선택, §4 framework 활성 검증)

1. **Evaluate_WithDefaultTacticsLoaded** — Hero with 2 slots (Distance<5m / HP<30%), Enemies in range → Candidates ≥ 1, WeightedPick 결정성
2. **Evaluate_NoCandidates_ReturnsInvalid** — DefaultTactic 미로드 + helper stub → invalid (v1 fallback 제거 검증)

> 통합 테스트는 Mock GameData 필요 — v1엔 생략 가능 (PIE smoke test로 대체). 가능하면 추가.

## 5.9 구현 순서

1. **csv + USTRUCT 박음** — `Combat/ConditionEvaluator.h`에 `EConditionCategory` + `EComparator` enum, `Data/ConditionData.h` + `Data/ActionData.h` + `Data/DefaultTacticData.h` USTRUCT
2. **`UGameDataSubsystem` 등록** — `LoadAllTables`에 ConditionTable / ActionTable / DefaultTacticTable 추가, `StructToTable.Add`, `GetDefaultTacticsForClass(FName)` 헬퍼
3. **`AHeroPawn::LoadDefaultTactics`** — `InitializeForMatch` 안에서 호출. ClassId 기반 row 조회 후 `TacticSlots` 채움 + SlotIndex 정렬. `GetCurrentHP()` / `GetMaxHP()` 헬퍼 추가
4. **`FConditionEvaluator` 본격** — §5.5 본문. helper (ResolveTacticTarget / CompareValues / FindNearestAlive*) 박음
5. **`FActionExecutor` 본격** — §5.6 본문. SelectAttackTarget + Enemies 조회 헬퍼
6. **§4 v1 fallback 제거** — `BehaviorEvaluator.cpp` 블록 삭제
7. **단위 테스트 5+5건** + 빌드 통과
8. **csv 자산화** — `Content/Data/`에 ConditionTable / ActionTable / DefaultTacticTable .uasset 생성 + csv re-import
9. **PIE smoke test** — Output Log에서 작전 슬롯 발동 확인 (Warrior Distance<5m → Nearest 공격)

## 5.10 미결정

- **Equal / NotEqual on float HP/Distance** — v1엔 csv에서 제외 (epsilon 비교 모호). v2에 EnemyClass 등 enum 조건 도입 시 정식
- **`Healer_1` 자기 HP < 50% 시 Heal 어빌리티** — v1엔 LowestHP 공격으로 fallback. v2 Skill 어빌리티 도입 후 row 교체
- **`ActionParam` 활용** — v1 unused. v2 UI 작전 편집 도입 시 TargetSelector overrides 정의
- **AllAlly / AllEnemy 평가 의미** — Comparator를 어디 적용 (평균 / 최소 / 최대 / 모두-AND / 임의-OR)? v2 결정
- **DefaultTacticTable v1 잠정값 검증** — 플레이테스트 후 슬롯 수 / Comparator / Param 튜닝
- **거리 단위 (미터/cm)** — csv 미터 + 코드 cm. v2 UI는 미터 표시. 사용자 합의 사항 (CLAUDE.md 룰 후보)
- **enum 헤더 분리** — `EConditionCategory` / `EComparator` / `EActionCategory` / `ETargetSelector` / `ETacticTarget` 5종을 `Combat/CombatEnums.h` 신규에 모음. Data→Combat 역참조 해소 (2026-06-09 reviewer 지적). USTRUCT 헤더(`ConditionData.h` / `ActionData.h` / `DefaultTacticData.h`)는 `CombatEnums.h`만 include. **완료.**
- **`FormationSubsystem` v2 도입 후 LoadDefaultTactics 책임 이전** — v1엔 `AHeroPawn::InitializeForMatch`. v2엔 FormationSubsystem이 SaveGame per-hero overrides + DefaultTacticTable fallback 결합
- ~~**Self-play HeroInfo 공유 위험** — 양 팀이 같은 `UHeroInfo` 인스턴스 공유 시 HeroId 동일 → `GetEnemyPawnsOf` 잘못된 팀 반환 → 자기 공격~~ **해소 (2026-06-10)**: `GetEnemyPawnsOf` / `GetAllyPawnsOf` 시그니처를 `const AHeroPawn* Self`로 변경. Pawn 포인터 단위 팀 식별. deep-copy는 v2 백로그 (UMatchSubsystem 본격화 시점).

## 5.11 Spec Writing Checklist 적용

### 5.11.1 라이프사이클 다이어그램

```
[UGameInstance Startup]
    ↓
UGameDataSubsystem::Initialize
    ↓ LoadAllTables — ConditionTable / ActionTable / DefaultTacticTable .uasset import
    ↓ StructToTable 매핑 등록
    ↓ (5 클래스 × 2 슬롯 = 10 row 로드)

[Match Start: AMatchGameMode::SpawnTeamPawns]
    ↓ SpawnActor<AHeroPawn>(Pos)
    ↓ Pawn->InitializeForMatch(SourceInfo, Context)
        ├→ ASC + AttributeSet (기존)
        ├→ §5 신규: LoadDefaultTactics
        │     ├→ GameData->GetDefaultTacticsForClass(ClassId)
        │     ├→ TArray<FDefaultTacticData*> rows
        │     ├→ for row: TacticSlots.Add(Convert(row))
        │     └→ Sort by SlotIndex
        └→ BasicAttackHandle (기존)

[Sim Tick: UCombatSubsystem::OnSimTick]
    ↓ for each alive Pawn: EvaluateHeroAction
        ↓ FBehaviorEvaluator::Evaluate(Pawn, Ctx)
            ├→ for slot in Pawn.TacticSlots:
            │     ├→ FConditionEvaluator::EvaluateCondition(slot, Pawn, Ctx)
            │     │     ├→ GameData->GetRow<FConditionData>(slot.ConditionId)
            │     │     ├→ ResolveTacticTarget(slot.ConditionTarget, Pawn, Ctx)
            │     │     └→ Evaluate HP% or Distance + CompareValues
            │     └→ if true → FActionExecutor::ResolveAction
            │           ├→ GameData->GetRow<FActionData>(slot.ActionId)
            │           └→ SelectAttackTarget(ActionData.TargetSelector, Pawn, Ctx)
            │
            ├→ FHeroRoleEvaluator::GetDefaultAction (§6 stub, v1 무효)
            ├→ FTeamInstructionEvaluator::GetMultiplier (§6 stub, v1 ×1.0)
            └→ FCombatRng::WeightedPick → FCombatAction

[Match End: AMatchGameMode::EndMatch]
    ↓ Pawn->TearDownAfterMatch
        └→ TacticSlots.Reset() (선택 — Pawn destroy 시 자동 GC)
```

### 5.11.2 이벤트 / 델리게이트 인벤토리

§5는 순수 함수 (no broadcast) — 새 델리게이트 없음.

§3 `OnSimTick` (UCombatSubsystem) → §4 `Evaluate` → §5 helpers 호출만. 결정성 RNG는 §1.8 `FCombatRng` 단일 진실 원천 유지.

### 5.11.3 시스템 간 통신 패턴

| From | To | 데이터 | 메커니즘 |
|---|---|---|---|
| `AMatchGameMode` | `AHeroPawn` | `SourceInfo`, `Context` | 직접 호출 `InitializeForMatch` |
| `AHeroPawn::InitializeForMatch` | `UGameDataSubsystem` | `ClassId` | `GetGameInstance()->GetSubsystem<UGameDataSubsystem>()` |
| `UGameDataSubsystem` | `AHeroPawn` | `TArray<FDefaultTacticData*>` | `GetDefaultTacticsForClass(FName)` 반환 |
| `AHeroPawn` | (자신) | `TArray<FTacticSlot>` | `TacticSlots` 멤버 |
| `UCombatSubsystem::OnSimTick` | `FBehaviorEvaluator::Evaluate` | `AHeroPawn*`, `FMatchContext&` | 정적 함수 호출 |
| `FBehaviorEvaluator` | `FConditionEvaluator` / `FActionExecutor` | `FTacticSlot&`, `AHeroPawn*`, `FMatchContext&` | namespace 정적 함수 |
| `FConditionEvaluator` / `FActionExecutor` | `UGameDataSubsystem` | `ConditionId` / `ActionId` | `GetRow<T>(int32)` |
| `FConditionEvaluator` | `AHeroPawn` | HP / Position | `GetCurrentHP` / `GetActorLocation` |

세계 경계 (`OpenLevel`) 통과 없음 — §5는 매치 World 안에서만 동작.

> **API 변경 (2026-06-10)**: `GetEnemyPawnsOf` / `GetAllyPawnsOf` 시그니처를 `const FGuid& HeroId` → `const AHeroPawn* Self`로 변경. Pawn 포인터 단위 팀 식별 — Self-play 스텁에서 양 팀이 같은 `UHeroInfo` 인스턴스를 공유할 때 HeroId가 동일해져 잘못된 팀이 반환되는 자기 공격 버그 해소. `BelongsToTeam` 내부 헬퍼도 `(FTeamSnapshot, FGuid)` → `(FTeamSnapshot, const AHeroPawn*)` 시그니처 변경. `GetAllyPawnsOf`는 Self를 결과에서 자동 제외.

### 5.11.4 Mental Simulation

**시나리오 1**: Warrior가 가까운 적 보고 공격
```
1. AMatchGameMode::SpawnTeamPawns → Warrior(ClassId=Warrior) spawn @ (0,0,0)
2. InitializeForMatch → LoadDefaultTactics
   - GetDefaultTacticsForClass("Warrior") → [Warrior_0, Warrior_1] 2 row
   - Slot 0: Cond=5(Distance<), Target=Enemy, Param=5(m), Act=1(Nearest)
   - Slot 1: Cond=1(HP<), Target=Enemy, Param=30, Act=2(LowestHP)
   - TacticSlots.Num() = 2
3. Sim Tick #1: EvaluateHeroAction(Warrior)
   - Slot 0 평가: 
     - ResolveTacticTarget(Enemy, Warrior, Ctx) → 가장 가까운 적 Enemy[0] @ (400,0,0)
     - Distance = 400cm = 4m, Param 5m → 4 < 5 → true ✅
     - ResolveAction(Slot 0) → ActionData=1 (Nearest), SelectAttackTarget → Enemy[0]
     - Candidate: { BasicAttack, Target=Enemy[0], utility=1.5*1.0=1.5 }
   - Slot 1 평가:
     - ResolveTacticTarget(Enemy) → Enemy[0] (가까운 적), HP 100%
     - HP% = 100, Param 30 → 100 < 30 → false (Comparator=LessThan)
     - 후보 추가 안 됨
   - FHeroRoleEvaluator::GetDefaultAction → 무효 (v1 stub)
   - FTeamInstructionEvaluator::GetMultiplier → 1.0 (v1 stub)
   - WeightedPick(weights=[1.5]) → idx=0 → Candidate[0].Action
4. UCombatSubsystem::ExecuteAction → BasicAttack 발동 → Enemy[0] HP 감소
```

**시나리오 2**: Enemy[0] HP가 20%로 떨어졌을 때 Warrior의 마무리 작전 발동 가능성
```
1. Sim Tick #N: Enemy[0] HP = 20/100
2. EvaluateHeroAction(Warrior)
   - Slot 0: Distance < 5m true → Candidate { Nearest=Enemy[0], utility=1.5 }
   - Slot 1: HP < 30% true (20 < 30) → Candidate { LowestHP=Enemy[0], utility=1.4 }
   - WeightedPick(weights=[1.5, 1.4]) — 결정성, 51.7% vs 48.3%
   - 다른 라운드 / 다른 Pawn 시드는 다른 추첨 결과 → 자동전투 다양성
```

**시나리오 3**: Healer가 가까운 적 없을 때
```
1. Healer spawn → TacticSlots = [Healer_0, Healer_1]
2. Sim Tick #1: 가장 가까운 적 거리 12m
   - Slot 0 (Distance < 8m): 12 < 8 false → 후보 X
   - Slot 1 (Self HP < 50%): 자기 100% → false → 후보 X
   - HeroRole/TeamInstruction stub → 후보 X
   - Candidates.IsEmpty() → FCombatAction{bValid=false} 반환
3. UCombatSubsystem::EvaluateHeroAction → ApplyDefaultBehavior (§3.5)
   - 사거리 밖 → 가장 가까운 적 향해 직선 이동
4. Sim Tick #N: Healer가 8m 안에 진입
   - Slot 0 true → 공격 시작
```

**v1 fallback 제거 확인**: 시나리오 3에서 BehaviorEvaluator가 `bValid=false` 반환 — §3 `ApplyDefaultBehavior`가 이동 담당. 즉 §5 작전 슬롯이 없거나 모든 조건이 false면 영웅이 멈추는 게 아니라 자동 이동.

### 5.11.5 Open Questions

§5.10 미결정 항목 외:
- `UGameDataSubsystem::GetDefaultTacticsForClass` 캐시 vs 매번 순회 — v1 단순 (옵션 A 매번 순회). 영웅 100+ 시점 캐시
- `ResolveTacticTarget` Ally / Enemy 평가 시 Self 제외 / 포함 정책 — Ally는 Self 제외. Enemy는 Self 포함 안 함 (다른 팀)
- 단위 테스트의 `UGameDataSubsystem` mock — v1엔 PIE smoke test로 대체

---

# §6. 영웅 역할 — `FHeroRoleEvaluator` (Position / Target / Reaction)

> 디자인 §7 팀 전술 시스템 구체화. §4 framework의 `FHeroRoleEvaluator` 본격화.
>
> 작성: 2026-06-11. Spec Writing Checklist 다섯 번째 적용.

## 6.1 목표 + 결정 사항

§4 framework의 `FHeroRoleEvaluator` 본격 활성. §3 기본 AI(`ApplyDefaultBehavior`)에 Position 기반 이동 패턴 분기 추가. Reaction trigger 시스템 신규.

**핵심 결정 (2026-06-11 사용자)**:
- **영웅 역할 = 3 축 조합 (Football Manager 패턴)**:
  - **Position** (5): `HoldLine` / `Advance` / `Flank` / `Retreat` / `Roam` — 어디서 싸울 것인가
  - **Target** (4): `Nearest` / `LowestHP` / `HighestHP` / `HighestThreat` — 누구를 공격할 것인가
  - **Reaction** (5): `Independent` / `Protector` / `Assistant` / `Avenger` / `Opportunist` — 동료 상태에 어떻게 반응
  - **100 조합 가능** (5×4×5). Position-Reaction 직교라 모순 가드 X
- **Reaction = 우선순위 override** — trigger 발동 시 Role의 Target을 **즉시 변경** (utility multiplier 가중치 X). 매니저가 명시 박은 의도라 Role 의도 위반 아님
- **TeamInstruction = v2 백로그** — v1엔 폐기. 표적 우선순위(HealerPriority 등)는 §5 `PriorityTargetClass`로, 협력 패턴은 Reaction으로 흡수. v2엔 매치 전 매니저가 박는 팀 모드 등으로 재도입 가능
- **csv 데이터 소스 = `DefaultHeroRoleTable.csv` 1종** (클래스 → 3축 매핑). v2엔 `HeroRoleTable.csv` (이름 lookup) + UI 매니저 overrides 추가
- **v1엔 매니저 UI 변경 권한 없음** — 클래스 기반 자동 매핑. v2엔 영웅별 UI overrides + SaveGame
- **Engagement Style 폐기** — 의도가 모호하고 Position과 중복 (사용자 지적 2026-06-11). Engagement 대신 Reaction 도입

**Reaction 우선 흐름 (§4 framework 갱신)**:
```
EvaluateHeroAction(Pawn):
    if HasAvailableAbility:
        // §6 신규: Reaction 우선 체크
        ReactionAction = FHeroRoleEvaluator::GetReactionAction(Pawn, Ctx)
        if ReactionAction.IsValid():
            ExecuteAction(Pawn, ReactionAction)
            return  // ← 작전 슬롯 / Role 기본 동작 건너뜀
        
        // Reaction 발동 X → 기존 §4 framework (작전 슬롯 + Role + WeightedPick)
        Action = FBehaviorEvaluator::Evaluate(Pawn, Ctx)
        ...
```

→ Reaction trigger 발동 X면 Role 기본 동작. 발동 ✓면 Reaction Target 즉시 override.

## 6.2 영웅 역할 — 3축 enum 정의

### 6.2.1 카테고리

```cpp
UENUM(BlueprintType)
enum class EPositionBehavior : uint8
{
    None      UMETA(DisplayName="없음"),
    HoldLine  UMETA(DisplayName="라인 유지"),     // 아군 전방 라인 고정
    Advance   UMETA(DisplayName="전진"),          // 적진 침투
    Flank     UMETA(DisplayName="측면"),          // 측면/후방 진입 (정면 회피)
    Retreat   UMETA(DisplayName="후퇴"),          // 거리 유지 (kiting 적극)
    Roam      UMETA(DisplayName="자유"),          // Target 따라 자유 이동
};

UENUM(BlueprintType)
enum class ETargetPriority : uint8
{
    None            UMETA(DisplayName="없음"),
    Nearest         UMETA(DisplayName="가장 가까운"),
    LowestHP        UMETA(DisplayName="HP 가장 낮은"),
    HighestHP       UMETA(DisplayName="HP 가장 높은"),
    HighestThreat   UMETA(DisplayName="가장 위협적 (Mage/Healer 클래스)"),
};

UENUM(BlueprintType)
enum class EReactionPattern : uint8
{
    None         UMETA(DisplayName="없음"),
    Independent  UMETA(DisplayName="독립 (반응 없음)"),       // 동료 무관, Role만 수행
    Protector    UMETA(DisplayName="보호"),                   // 동료 공격받을 때 그 적 즉시 추적
    Assistant    UMETA(DisplayName="지원 (focus fire)"),     // 동료의 Target 같이 공격
    Avenger      UMETA(DisplayName="응징"),                   // 동료 사망 시 그 사망 원인 적 추적
    Opportunist  UMETA(DisplayName="기회주의 (마무리)"),     // 적 HP 낮을 때 그 적 즉시 추적
};
```

`Combat/CombatEnums.h`에 추가. UI / DataTable / Blueprint 노출용.

> **`EEngagementStyle` 폐기 (2026-06-11)** — 의미가 Position과 중복 (Aggressive=Advance와 비슷 / Cautious=HoldLine과 비슷). 사용자 지적으로 폐기. 대신 `EReactionPattern`이 협력 차원 책임.

### 6.2.2 enum 의미 — 동작 매핑

**핵심 원칙 (2026-06-12 사용자 결정 — 진정한 매니저 게임 의미)**:
- HoldLine = **팀 보호 + 서브 딜** (탱커 정체성). 보호 대상 없으면 자유 전진.
- Retreat = **사거리 최대치 stable zone 유지** (kiting 본질). 진동 없는 hysteresis 자체 패턴.
- 단순 "위치 고정" / "후퇴"가 아니라 매니저가 의도한 운용 의미를 정확히 표현.

| Position | 동작 |
|---|---|
| `Advance` | Target 향해 항상 추격 (사거리 무관). 매치 종료까지 |
| `HoldLine` | **자기보다 앞에 공격받는 동료** 있음 → 그 동료 + 200cm 앞 보호 위치 / 없음 → Roam 패턴 (전진 + 사거리 안 BasicAttack) |
| `Flank` | Target 측면으로 우회 접근 후 측면 사거리 안 정지 |
| `Retreat` | 사거리 stable zone (`AttackRange × 0.95` ~ `× 1.00`) 유지. 멀음 → 접근 / 가까움 → 후퇴 / stable → Idle |
| `Roam` | Target 향해 접근 + 사거리 안 진입 후 표준 동작 (§3.5 sub-range kiting) |

**HoldLine 매치 흐름**:
1. 매치 시작 — 아무도 공격받지 X → Roam 패턴 (전진)
2. 첫 교전 — 사거리 긴 동료(Mage/Archer)가 먼저 적 사거리 안 → 공격받음
3. 그 동료가 자기보다 적과 가까움 → 보호 위치(동료 + 200cm 앞)로 이동 → 탱킹 시작
4. 자기가 최전선 → 적이 자기 공격 → 자기보다 앞에 공격받는 동료 X → Roam (전진)

→ 진짜 탱커 정체성. 매니저가 "Warrior에 HoldLine" 박은 의미 = "팀 후방 보호 + 사거리 안 적 공격".

**Retreat의 stable zone** (2026-06-15 축소 — mirror deadlock 회피):
- Distance > `AttackRange × 1.00` → 접근
- Distance < `AttackRange × 0.95` → 후퇴
- `0.95 ~ 1.00` 사이 → Idle (사거리 경계 내부)
- → stable zone 전체가 **사거리 안쪽**이라 Idle 시 BasicAttack 자연 발동.
- 이전 `0.85 ~ 1.05` zone은 일부가 사거리 밖이라 mirror 대치 시 양쪽 사거리 밖 stable zone에 갇혀 deadlock 발생 (2026-06-12 PIE 검증).

| Target | `FHeroRoleEvaluator::GetDefaultAction` Target 선택 |
|---|---|
| `Nearest` | `ActionExecutor::SelectAttackTarget(ETargetSelector::Nearest, ...)` |
| `LowestHP` | `SelectAttackTarget(LowestHP, ...)` |
| `HighestHP` | `SelectAttackTarget(HighestHP, ...)` |
| `HighestThreat` | 적 클래스 `Healer` > `Mage` > Nearest fallback |

| Reaction | trigger 조건 | Reaction Target |
|---|---|---|
| `Independent` | 발동 안 함 (항상 Role) | - |
| `Protector` | 동료 중 `LastAttackedBy.IsValid()` 있음 (5초 내) | 그 적 (가장 최근 공격자) |
| `Assistant` | 동료 중 `CurrentTarget.IsValid()` 있음 | 그 동료의 Target (focus fire) |
| `Avenger` | 동료 중 최근 사망 (5초 내) | 그 동료의 `LastKilledBy` |
| `Opportunist` | 적 중 HP < 30% 있음 | 그 약한 적 |

## 6.3 모순 가드 — 없음

**Position-Reaction은 직교** — 모순 조합 없음. 5 × 4 × 5 = **100 조합 모두 의미 있음**.

이전 spec에 박혔던 `FRoleValidator::IsCombinationContradictory` / `Engagement` 모순 가드 = 폐기.

> 일부 조합은 의미 약함:
> - `Independent` + 모든 조합 = 표준 (Reaction 영향 없음)
> - `Roam + Nearest + Independent` = §3.5 기본 동작과 동일
>
> 다만 동작 모순 X — 디자이너 csv 또는 매니저 UI(v2)에 박힌 그대로 동작.

## 6.4 `DefaultHeroRoleTable.csv` — 클래스 → 3축 직접 매핑

### 6.4.1 책임

- 매치 시작 시 영웅이 클래스 기반으로 자동 Role 할당 (Position / Target / Reaction 3 값)
- 디자이너가 csv로 자유 튜닝 — "이번 패치에서 Mage는 Avenger Roam으로 변경" 같은 가능
- v1엔 매니저 변경 불가, v2 UI 도입 후 영웅별 SaveGame overrides

### 6.4.2 `FDefaultHeroRoleData` USTRUCT

`Source/FantasyManager/Public/Data/DefaultHeroRoleData.h` (신규):
```cpp
USTRUCT(BlueprintType)
struct FANTASYMANAGER_API FDefaultHeroRoleData : public FTableRowBase
{
    GENERATED_BODY()

    /** csv 컬럼 — 매핑 키 (Row Name = ClassId 그대로 사용 가능) */
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="HeroRole")
    FName ClassId;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="HeroRole")
    EPositionBehavior Position = EPositionBehavior::None;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="HeroRole")
    ETargetPriority Target = ETargetPriority::None;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="HeroRole")
    EReactionPattern Reaction = EReactionPattern::None;
};
```

### 6.4.3 잠정 csv (v1)

```csv
---,ClassId,Position,Target,Reaction
Warrior,Warrior,HoldLine,Nearest,Protector       # 라인 탱커 + 동료 보호
Rogue,Rogue,Flank,LowestHP,Opportunist            # 측면 + 약자 마무리 + 기회주의
Archer,Archer,Retreat,HighestThreat,Independent   # 후방 위협 저격 + 독립
Mage,Mage,Retreat,HighestThreat,Avenger           # 후방 + 위협 + 응징 (동료 사망 시 폭발)
Healer,Healer,Retreat,LowestHP,Assistant          # 후방 + 약자 + 동료 합류 (focus fire 지원)
```

> 디자이너 의도 — 각 클래스에 가장 자연스러운 협력 패턴 박음:
> - Warrior = 라인 탱커. Protector로 동료 공격받을 때 그 적 차단
> - Rogue = 측면 마무리 + 약한 적 기회 마무리
> - Archer = 후방 저격수. 독립적 (자기 Target 우선)
> - Mage = 후방 캐스터. Avenger로 동료 사망 시 그 적 폭발
> - Healer = 후방 지원. v1엔 Heal X — Assistant로 동료 focus fire 합류

### 6.4.4 매치 시작 시 Role 로드 흐름

```
AMatchGameMode::SpawnTeamPawns
  └→ SpawnActor<AHeroPawn>(Pos)
  └→ Pawn->InitializeForMatch(SourceInfo, Context)
       ├→ ASC + AttributeSet (§1)
       ├→ Mesh / GameplayTag (§1)
       ├→ LoadDefaultTactics (§5)
       ├→ §6 신규: LoadDefaultHeroRole
       │     ├→ GameData->GetRowByName<FDefaultHeroRoleData>(ClassId)
       │     └→ Pawn.HeroRole.{Position/Target/Reaction} 설정
       ├→ StartPos 저장 (Position=HoldLine용)
       └→ BasicAttackHandle (§1)
```

### 6.4.5 `AHeroPawn` 멤버 추가

```cpp
// HeroPawn.h
USTRUCT(BlueprintType)
struct FANTASYMANAGER_API FHeroRoleAssignment
{
    GENERATED_BODY()

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="HeroRole")
    EPositionBehavior Position = EPositionBehavior::HoldLine;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="HeroRole")
    ETargetPriority Target = ETargetPriority::Nearest;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="HeroRole")
    EReactionPattern Reaction = EReactionPattern::Independent;
};

class AHeroPawn ...
{
    /** 영웅 매치 역할 — §6. v1엔 클래스 기반 자동, v2엔 매니저 UI overrides */
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="HeroRole")
    FHeroRoleAssignment HeroRole;
    
    /** spawn 위치 — 기록용 (디버그 / 향후 UI 표시). InitializeForMatch에서 저장 */
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="HeroRole")
    FVector StartPos = FVector::ZeroVector;
    
    // (HoldLinePos 멤버 폐기 2026-06-12) — 라인 위치가 정적 X, 보호 대상 동료 따라 매 틱 동적 결정.
    
    /** §6 Reaction trigger 추적 */
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="HeroRole")
    TWeakObjectPtr<AHeroPawn> LastAttackedBy;   // 5초 timeout
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="HeroRole")
    TWeakObjectPtr<AHeroPawn> LastKilledBy;
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="HeroRole")
    float LastAttackedTime = 0.0f;   // Reaction trigger 5초 만료 체크용
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="HeroRole")
    float DeathTime = 0.0f;          // Avenger trigger 5초 만료 체크용

    // 이벤트 기반 로그 cache (2026-06-15) — 매 sim tick 로그 폭주 회피.
    // UPROPERTY X (로그 전용 transient 상태, GC 우려 시 TWeakObjectPtr로 안전).
    EReactionPattern LastLoggedReactionType = EReactionPattern::None;
    TWeakObjectPtr<AHeroPawn> LastLoggedReactionTarget;

private:
    void LoadDefaultHeroRole();   // InitializeForMatch에서 호출
};
```

## 6.5 Reaction trigger 추적 — 신규 메커니즘

### 6.5.1 trigger 5 가지 + 동료 다수 시 선택 기준

| Reaction | Trigger 조건 | 추적 데이터 | **동료 다수 시 선택** |
|---|---|---|---|
| `Independent` | 발동 안 함 | - | - |
| `Protector` | 동료 중 누군가 5초 내 공격받았음 | 동료의 `LastAttackedBy` + `LastAttackedTime` | **가장 HP 낮은 + LastAttackedBy 유효 동료** (가장 위급) |
| `Assistant` | 동료 중 누군가 현재 적 공격 중 | 동료의 `CurrentTarget` (§3 기존) | **가장 가까운 + CurrentTarget 유효 동료** (focus fire + 자기 이동 ↓) |
| `Avenger` | 동료 중 누군가 5초 내 사망 | 동료의 `LastKilledBy` + `DeathTime` | **가장 최근 사망 동료** (최대 분노 trigger) |
| `Opportunist` | 적 중 누군가 HP < 30% | 적 영웅 순회 + GetCurrentHP | (동료 무관) **가장 HP 낮은 적** |

> 선택 기준은 의미 일관: Protector=위급도 / Assistant=거리 효율 / Avenger=최근성. v2엔 디자이너가 csv로 변경 가능 (HP 우선 vs 거리 우선 toggle).

### 6.5.2 변경 빈도 + Reaction Target Lock (2026-06-24 보강)

#### 사거리 안 — cooldown 1초 stick (의도된 동작)
`GetReactionAction`은 **`HasAvailableAbility == true`일 때만 호출** (§6.8.3 EvaluateHeroAction 흐름). BasicAttack 1초 쿨다운 중엔 Reaction 재평가 안 됨 — **cooldown이 자연 lock 역할**.

→ 시뮬 30Hz × 30 틱 동안 같은 Target. 영웅 갈팡질팡 없음.

#### 사거리 밖 — Reaction Target Lock (필수)

**문제 케이스 (2026-06-24 PIE 발견)**: 사거리 밖에서 Reaction trigger 발동 → 어빌리티 발동 안 됨 → cooldown 시작 안 됨 → **매 시뮬 틱마다 Reaction 재평가 → 같은 우선순위 후보 둘 있으면 target 33ms 간격 진동**.

예: Self-play mirror에서 Healer (Assistant Reaction)가 동료 5/9 사이 매 틱 target swap → 회전이 좌→우 펄럭.

**해결 — Reaction Target Lock**:
- Reaction trigger 발동 시 **target + type을 `Pawn->ReactionLockedTarget/Type/UntilTime`에 박음**
- Lock 유효 동안 `GetReactionAction`은 새 후보 무시하고 **같은 target 반환**
- Lock 만료 조건:
  - `WorldTime >= ReactionLockUntilTime` (잠정 1.0초, ConstantTable `Reaction_Lock_Duration_Seconds`)
  - Target 사망 (`!IsAlive()`) → 즉시 만료 + 재선정
  - Target 거리 너무 멀어짐 (잠정 사거리 × 5 이상) → 즉시 만료 + 재선정 (의미 잃은 Reaction 폐기)
  - Pawn 자신이 Reaction trigger 조건 안 맞게 됨 (예: Avenger인데 모든 동료가 5초 이상 전에 사망) → 즉시 만료

#### Lock duration
- 잠정 **1.0초** — BasicAttack cooldown과 동일 사이클. 사거리 안 도달하면 cooldown lock으로 자연 인계
- ConstantTable 키 `Reaction_Lock_Duration_Seconds` (FloatValue) — fine-tune 가능

#### Lock 해제 후 재평가 — `GetReactionAction`의 normal path
Lock 만료 시 새 후보 평가. trigger 조건 다시 안 맞으면 `Independent` (Reaction 없음) → ApplyDefaultBehavior로 fall-through.

#### 의사코드
```cpp
FCombatAction FHeroRoleEvaluator::GetReactionAction(Pawn, Context):
    CurrentTime = World->GetTimeSeconds()
    
    // 1. Lock 유효 체크
    if Pawn->ReactionLockedTarget.IsValid() && CurrentTime < Pawn->ReactionLockUntilTime:
        Target = Pawn->ReactionLockedTarget.Get()
        if IsValid(Target) && Target->IsAlive():
            Distance = (Target->Pos - Pawn->Pos).Length()
            if Distance < Pawn->Attributes->GetAttackRange() * 5.0f:   // 너무 멀면 폐기
                return FCombatAction{bValid=true, Target=Target, ActionId=1}
        // Lock 무효 케이스 (사망 / 너무 멀음) → 만료 처리 + fall-through
        Pawn->ReactionLockedTarget.Reset()
    
    // 2. 새 후보 평가 (기존 Reaction trigger 로직)
    NewAction = EvaluateReactionTriggers(Pawn, Context)
    
    // 3. 새 target 잡혔으면 Lock 설정
    if NewAction.IsValidAction() && IsValid(NewAction.Target):
        Pawn->ReactionLockedTarget   = NewAction.Target
        Pawn->ReactionLockedType     = Pawn->HeroRole.Reaction
        Pawn->ReactionLockUntilTime  = CurrentTime + LockDuration   // ConstantTable
    
    return NewAction
```

### 6.5.2 데이터 추적 위치

**Protector / Avenger** — `AHeroPawn`에 멤버 + ASC 이벤트 연결:
- `OnTakingDamage(Instigator)` — ASC `OnGameplayEffectAppliedDelegateToTarget` 이벤트. `LastAttackedBy = Instigator`, `LastAttackedTime = WorldTime`
- `OnDeath(Killer)` — `§3` Hero died 이벤트 확장. `LastKilledBy = Killer`, `DeathTime = WorldTime`. Avenger 발동 후에도 영구 저장

**Assistant** — 동료의 `CurrentTarget` (§3 `AHeroPawn::CurrentTarget` 기존 멤버). 별도 추적 불필요

**Opportunist** — 시뮬 틱마다 적 영웅 HP 직접 조회 (별도 추적 불필요)

### 6.5.3 5초 timeout 적용

```cpp
bool FReactionEvaluator::IsRecentlyAttacked(const AHeroPawn* Ally, float CurrentTime)
{
    return Ally->LastAttackedBy.IsValid() &&
           (CurrentTime - Ally->LastAttackedTime) < 5.0f;
}

bool FReactionEvaluator::IsRecentlyKilled(const AHeroPawn* Ally, float CurrentTime)
{
    return Ally->LastKilledBy.IsValid() &&
           !Ally->IsAlive() &&
           (CurrentTime - Ally->DeathTime) < 5.0f;
}
```

5초 = 잠정값 (ConstantTable 키 `Combat_Reaction_TimeoutSeconds` v2 마이그레이션 후보).

## 6.6 팀 전략 (TeamInstruction) — v1 폐기, v2 본격 framework 박힘

디자인 §7 팀 전술 시스템의 specs 본격 명세 위치. v1엔 폐기 (영웅 역할로 흡수). v2 본격 시점의 큰 그림 미리 박음 — v2 작업 시 §6.6만 보면 됨.

### 6.6.1 v1 폐기 이유 + v2 본격 시점

**v1 폐기 (2026-06-11 사용자 결정)**:
- 협력 패턴 = `EReactionPattern`이 영웅별로 흡수 (Protector / Assistant / Avenger / Opportunist)
- 표적 우선순위 (HealerPriority 등) = §5 `PriorityTargetClass` (v2 백로그)와 중복 책임 → §5로 통합
- 단순 multiplier 메커니즘은 사용자 검증 시 "전략 느낌 약함" — 진짜 전술은 영웅별 다른 운용 (Reaction) + 팀 전체 큰 결정 (v2 매치 모드/페이즈)으로 분리

**v2 본격 시점**:
- 매니저가 매치 전 "**이번 매치의 전략 톤**"을 박을 수 있어야 (예: AllOut Offense / Defensive / Balanced)
- 라운드별 자동 변화 (라운드 1 = 정찰 → 2~3 = 공세 → HP < 30% = 마무리)
- 영웅 역할(§6) + 매치 전략(§6.6) = 두 레이어 결합

### 6.6.2 v2 책임 분담

| 레이어 | 결정 시점 | 결정 주체 | 영향 범위 | v1 / v2 |
|---|---|---|---|---|
| **Class** | 영구 (CharacterTable) | 디자이너 csv | 영웅 영구 | v1 ✅ |
| **Hero Role** (Position/Target/Reaction) | 매치 전 | 매니저 UI | 영웅별 | v1 hardcoded csv / v2 UI |
| **Match Mode** (TeamInstruction 1) | 매치 전 | 매니저 UI | 팀 전체 매치 | **v2 신규** |
| **Phase** (TeamInstruction 2) | 라운드별 자동 | 시뮬레이션 | 팀 전체 라운드 | **v2 신규** |
| **Targeting Boost** (옛 HealerPriority 등) | 매치 전 | 매니저 UI | 팀 전체 매치 | **§5 PriorityTargetClass로 통합 (v2)** |

→ Hero Role과 TeamInstruction은 **다른 책임의 다른 차원** — Role = 영웅별 행동 패턴, TeamInstruction = 팀 전체 큰 결정.

### 6.6.3 v2 데이터 구조 — TeamInstructionTable.csv 부활

v2 시점 csv 데이터 구조 (v1엔 박지 않음, v2 시점 디자이너 csv 시작):

```cpp
// v2 신규
UENUM(BlueprintType)
enum class EMatchMode : uint8
{
    None         UMETA(DisplayName="없음"),
    AllOutOffense UMETA(DisplayName="전면 공세"),       // 공격 utility +30% / 후퇴 -50%
    Balanced      UMETA(DisplayName="균형"),             // 기본 1.0
    Defensive     UMETA(DisplayName="방어적"),           // 공격 -20% / 후퇴 +30%
    LastStand     UMETA(DisplayName="배수의 진"),       // HP 낮을수록 공격 ↑↑↑ (Berserker 매치)
};

UENUM(BlueprintType)
enum class EBattlePhase : uint8
{
    None       UMETA(DisplayName="없음"),
    Reconnaissance UMETA(DisplayName="정찰 (라운드 1)"),  // 공격 0.8 (보수적)
    Engagement     UMETA(DisplayName="교전 (라운드 2~3)"), // 공격 1.0
    Cleanup        UMETA(DisplayName="마무리 (누적 HP < 30%)"), // LowestHP 적 utility ×1.5
};

USTRUCT(BlueprintType)
struct FTeamInstructionData : public FTableRowBase
{
    GENERATED_BODY()
    
    UPROPERTY() EMatchMode Mode = EMatchMode::Balanced;
    UPROPERTY() EBattlePhase Phase = EBattlePhase::Engagement;
    UPROPERTY() float AttackMultiplier = 1.0f;     // Action.ActionId가 BasicAttack인 후보에 곱
    UPROPERTY() float RetreatMultiplier = 1.0f;    // Reaction이 후퇴 관련일 때 (Avenger 등)
    UPROPERTY() float LowestHPMultiplier = 1.0f;   // Target이 LowestHP 적인 후보 (Cleanup phase)
    UPROPERTY() FText DisplayName;
};
```

v2 csv 예시:
```csv
---,Mode,Phase,AttackMultiplier,RetreatMultiplier,LowestHPMultiplier,DisplayName
1,AllOutOffense,Engagement,1.3,0.5,1.0,전면 공세
2,Balanced,Engagement,1.0,1.0,1.0,균형
3,Defensive,Engagement,0.8,1.3,1.0,방어적
4,LastStand,Engagement,1.5,0.3,1.0,배수의 진
5,Balanced,Reconnaissance,0.8,1.1,1.0,정찰 단계
6,Balanced,Cleanup,1.0,0.8,1.5,마무리 단계
```

### 6.6.4 v2 §4 framework 통합 — multiplier vs Reaction 책임 분리

v2 시점 §4 framework 의사코드:
```cpp
EvaluateHeroAction(Pawn):
    if HasAvailableAbility:
        // 1. Reaction 우선 (영웅별, §6.8) — 다른 차원이라 multiplier 영향 X
        ReactionAction = GetReactionAction(Pawn)
        if ReactionAction.IsValid: ExecuteAction; return
        
        // 2. 기존 framework — 작전 슬롯 + Role + WeightedPick
        Candidates = SlotCandidates + RoleCandidates
        
        // 3. v2 신규: TeamInstruction multiplier 적용 (팀 전체 큰 결정)
        for c in Candidates:
            c.utility *= TeamInstructionEvaluator.GetMultiplier(c.Action, Pawn, Ctx)
        
        // 4. WeightedPick
        Action = WeightedPick(Candidates)
```

**책임 분리**:
- **Reaction (영웅별)** = override 권한 (Role의 Target 즉시 변경)
- **TeamInstruction (팀 전체)** = utility 가중치만 (Role/작전 결정 흔들지 않음, WeightedPick 추첨 확률만 조정)

→ 영웅 의도(Role/Reaction)는 매니저 명시 결정 → 우선. 팀 모드/페이즈는 큰 그림 흐름 → multiplier로 약하게 영향.

### 6.6.5 v2 UI 패턴 — 매니저 결정 흐름

```
[매치 전 (Banpick + Formation)]
    ↓ 매니저가 영웅별 Role 선택 (§6.4 v2 UI)
    ↓ 매니저가 팀 Match Mode 선택 — AllOutOffense / Balanced / Defensive / LastStand
    ↓ 매치 시작

[Round 1 시작]
    ↓ Phase = Reconnaissance 자동
    ↓ TeamInstruction = (Mode, Phase) 조합 → multiplier
    
[Round 1 종료 → Round 2 시작]
    ↓ 매니저가 30초 안에 Mode 변경 가능 (라운드 사이 UI)
    ↓ Phase = Engagement 자동

[누적 HP 합 < 30% 시점]
    ↓ Phase = Cleanup 자동 (모든 영웅이 LowestHP 우선)
```

매니저가 "이번 매치는 LastStand로 도박" / "보수적으로 Defensive 유지" 같은 큰 결정. 영웅별 Role은 그대로 + 팀 전체 톤이 달라짐.

### 6.6.6 v1 코드 영향

§4 framework 의사코드는 `FTeamInstructionEvaluator::GetMultiplier` 호출 유지 (**v1 stub = `return 1.0f`**). v2 본격 시 stub만 본격 구현 → 코드 한 곳 변경.

→ v1 코드 영향 X. §6.6 본문은 v2 작업 시점에 따를 청사진.

## 6.7 `FHeroRoleEvaluator::GetDefaultAction` 본격

### 6.7.1 인터페이스 변경 없음

```cpp
namespace FHeroRoleEvaluator
{
    FANTASYMANAGER_API FCombatAction GetDefaultAction(AHeroPawn* Hero, const FMatchContext& Ctx);
    
    /** §6 신규 — Reaction trigger 발동 시 즉시 Action 반환 (Role override). 발동 X면 invalid */
    FANTASYMANAGER_API FCombatAction GetReactionAction(AHeroPawn* Hero, const FMatchContext& Ctx);
}
```

### 6.7.2 GetDefaultAction 본문 의사코드 (평소 Role 기본 동작)

```cpp
FCombatAction FHeroRoleEvaluator::GetDefaultAction(AHeroPawn* Hero, const FMatchContext& Ctx)
{
    if (!IsValid(Hero) || !Hero->IsAlive()) return FCombatAction{};
    
    const FHeroRoleAssignment& Role = Hero->HeroRole;
    
    // Target 결정 — Role.Target 기반
    AHeroPawn* Target = SelectRoleTarget(Role.Target, Hero, Ctx);
    if (!IsValid(Target)) return FCombatAction{};
    
    FCombatAction Action;
    Action.ActionId = 1;   // BasicAttack (ActionTable.csv Row 1)
    Action.Target = Target;
    Action.bValid = true;
    return Action;
}

AHeroPawn* SelectRoleTarget(ETargetPriority Priority, AHeroPawn* Hero, const FMatchContext& Ctx)
{
    TArray<AHeroPawn*> Enemies = Ctx.GetEnemyPawnsOf(Hero);
    if (Enemies.IsEmpty()) return nullptr;
    
    switch (Priority)
    {
        case ETargetPriority::Nearest:
            return FindMinBy(Enemies, [Hero](Pawn) { return Distance(Hero, Pawn); });
        case ETargetPriority::LowestHP:
            return FindMinBy(Enemies, [](Pawn) { return Pawn->GetCurrentHP(); });
        case ETargetPriority::HighestHP:
            return FindMaxBy(Enemies, [](Pawn) { return Pawn->GetCurrentHP(); });
        case ETargetPriority::HighestThreat:
            return FindHighestThreat(Enemies, Hero, Ctx);
        default:
            return nullptr;
    }
}

AHeroPawn* FindHighestThreat(TArray<AHeroPawn*>& Enemies, AHeroPawn* Hero, const FMatchContext& Ctx)
{
    // 1순위: Healer 클래스 적
    for (Pawn in Enemies) if (Pawn.ClassId == "Healer") return Pawn;
    // 2순위: Mage 클래스 적
    for (Pawn in Enemies) if (Pawn.ClassId == "Mage") return Pawn;
    // 3순위: 가장 가까운 적 (fallback)
    return FindMinBy(Enemies, [Hero](Pawn) { return Distance(Hero, Pawn); });
}
```

> `RoleAction`은 BasicAttack에 다른 Target 지정. 작전 슬롯의 ResolveAttackAction과 같은 메커니즘 다른 Target 우선순위. §4 framework가 둘 다 후보 추가 후 WeightedPick.

## 6.8 `FHeroRoleEvaluator::GetReactionAction` 신규 — Reaction 우선 override

### 6.8.1 본문 의사코드

```cpp
FCombatAction FHeroRoleEvaluator::GetReactionAction(AHeroPawn* Hero, const FMatchContext& Ctx)
{
    if (!IsValid(Hero) || !Hero->IsAlive()) return FCombatAction{};
    
    const FHeroRoleAssignment& Role = Hero->HeroRole;
    if (Role.Reaction == EReactionPattern::None || Role.Reaction == EReactionPattern::Independent)
        return FCombatAction{};   // 발동 안 함
    
    AHeroPawn* ReactionTarget = nullptr;
    const float WorldTime = Ctx.GetCurrentWorldTime();
    
    switch (Role.Reaction)
    {
        case EReactionPattern::Protector:
            ReactionTarget = FindProtectorTarget(Hero, Ctx, WorldTime);
            break;
        case EReactionPattern::Assistant:
            ReactionTarget = FindAssistantTarget(Hero, Ctx);
            break;
        case EReactionPattern::Avenger:
            ReactionTarget = FindAvengerTarget(Hero, Ctx, WorldTime);
            break;
        case EReactionPattern::Opportunist:
            ReactionTarget = FindOpportunistTarget(Hero, Ctx);
            break;
        default:
            return FCombatAction{};
    }
    
    if (!IsValid(ReactionTarget)) return FCombatAction{};   // trigger 발동 X
    
    FCombatAction Action;
    Action.ActionId = 1;   // BasicAttack
    Action.Target = ReactionTarget;
    Action.bValid = true;
    return Action;
}
```

### 6.8.2 trigger Target 결정 함수

```cpp
AHeroPawn* FindProtectorTarget(AHeroPawn* Hero, const FMatchContext& Ctx, float WorldTime)
{
    // 동료 중 5초 내 공격받은 영웅 + 살아있음 → 가장 HP 낮은 동료 (가장 위급) 선택
    AHeroPawn* MostUrgent       = nullptr;
    float      LowestHPRatio    = FLT_MAX;
    
    for (AHeroPawn* Ally : Ctx.GetAllyPawnsOf(Hero))   // Self 자동 제외
    {
        if (!IsValid(Ally) || !Ally->IsAlive()) continue;
        if (!FReactionEvaluator::IsRecentlyAttacked(Ally, WorldTime)) continue;
        
        AHeroPawn* Attacker = Ally->LastAttackedBy.Get();
        if (!IsValid(Attacker) || !Attacker->IsAlive()) continue;
        
        const float HPRatio = Ally->GetCurrentHP() / Ally->GetMaxHP();
        if (HPRatio < LowestHPRatio)
        {
            LowestHPRatio = HPRatio;
            MostUrgent    = Ally;
        }
    }
    
    return IsValid(MostUrgent) ? MostUrgent->LastAttackedBy.Get() : nullptr;
}

AHeroPawn* FindAssistantTarget(AHeroPawn* Hero, const FMatchContext& Ctx)
{
    // 동료 중 CurrentTarget 유효 + 가장 가까운 동료의 Target (focus fire, 자기 이동 ↓)
    AHeroPawn* NearestAlly  = nullptr;
    float      NearestDistSq = FLT_MAX;
    const FVector HeroPos   = Hero->GetActorLocation();
    
    for (AHeroPawn* Ally : Ctx.GetAllyPawnsOf(Hero))
    {
        if (!IsValid(Ally) || !Ally->IsAlive()) continue;
        if (!IsValid(Ally->CurrentTarget) || !Ally->CurrentTarget->IsAlive()) continue;
        
        const float DistSq = FVector::DistSquared(HeroPos, Ally->GetActorLocation());
        if (DistSq < NearestDistSq)
        {
            NearestDistSq = DistSq;
            NearestAlly   = Ally;
        }
    }
    
    return IsValid(NearestAlly) ? NearestAlly->CurrentTarget : nullptr;
}

AHeroPawn* FindAvengerTarget(AHeroPawn* Hero, const FMatchContext& Ctx, float WorldTime)
{
    // 동료 중 5초 내 사망 + 가장 최근 사망 동료의 LastKilledBy (최대 분노 trigger)
    AHeroPawn* MostRecentlyDead = nullptr;
    float      LatestDeathTime  = -FLT_MAX;
    
    for (AHeroPawn* Ally : Ctx.GetAllyPawnsOf(Hero))   // 사망 동료 포함
    {
        if (!FReactionEvaluator::IsRecentlyKilled(Ally, WorldTime)) continue;
        
        AHeroPawn* Killer = Ally->LastKilledBy.Get();
        if (!IsValid(Killer) || !Killer->IsAlive()) continue;
        
        if (Ally->DeathTime > LatestDeathTime)
        {
            LatestDeathTime  = Ally->DeathTime;
            MostRecentlyDead = Ally;
        }
    }
    
    return IsValid(MostRecentlyDead) ? MostRecentlyDead->LastKilledBy.Get() : nullptr;
}

AHeroPawn* FindOpportunistTarget(AHeroPawn* Hero, const FMatchContext& Ctx)
{
    // 적 중 HP < 30% 있나? → 그 적 반환 (있으면 가장 약한 적)
    TArray<AHeroPawn*> WeakEnemies;
    for (AHeroPawn* Enemy : Ctx.GetEnemyPawnsOf(Hero))
    {
        if (!IsValid(Enemy) || !Enemy->IsAlive()) continue;
        const float HPRatio = Enemy->GetCurrentHP() / Enemy->GetMaxHP();
        if (HPRatio < 0.3f) WeakEnemies.Add(Enemy);
    }
    if (WeakEnemies.IsEmpty()) return nullptr;
    
    // 약한 적이 여럿이면 가장 HP 낮은 적
    return FindMinBy(WeakEnemies, [](Pawn) { return Pawn->GetCurrentHP(); });
}
```

> `Ctx.GetAllyPawnsOf(Hero)` — Avenger trigger의 사망 동료 포함을 위해 살아있는 영웅 + 최근 사망 영웅 둘 다 반환 필요. v1 단순 = 전체 팀 영웅 반환 (살아있음/사망 무관). 호출자가 trigger별 필터.
>
> 또는 `FMatchContext`에 별도 `GetAllPawnsOnTeam(Hero, ETeam Side)` 신규 헬퍼 추가.

### 6.8.3 §3 EvaluateHeroAction 흐름 갱신

```cpp
void UCombatSubsystem::EvaluateHeroAction(AHeroPawn* Pawn, FMatchContext& Ctx)
{
    Pawn->TickCooldowns(SimTickInterval);
    
    if (Pawn->HasAvailableAbility())
    {
        // §6 신규: Reaction 우선 체크
        const FCombatAction ReactionAction = FHeroRoleEvaluator::GetReactionAction(Pawn, Ctx);
        if (ReactionAction.IsValidAction() && IsValid(ReactionAction.Target) && IsValid(Pawn->Attributes))
        {
            // 이벤트 기반 로그 (2026-06-15) — Reaction type 또는 target 변경 시점만 1회.
            // 매 틱 로그는 mirror 대치 시 폭주 (30Hz × hero 수).
            if (Pawn->LastLoggedReactionType   != Pawn->HeroRole.Reaction
                || Pawn->LastLoggedReactionTarget.Get() != ReactionAction.Target)
            {
                UE_LOG(LogCombatReaction, Log,
                    TEXT("Reaction:%d -- Hero=%s triggered, target=%s"),
                    static_cast<int32>(Pawn->HeroRole.Reaction),
                    *GetNameSafe(Pawn), *GetNameSafe(ReactionAction.Target));
                Pawn->LastLoggedReactionType   = Pawn->HeroRole.Reaction;
                Pawn->LastLoggedReactionTarget = ReactionAction.Target;
            }
            
            const float Distance = FVector::Dist(Pawn->GetActorLocation(), ReactionAction.Target->GetActorLocation());
            if (Distance <= Pawn->Attributes->GetAttackRange())
            {
                ExecuteAction(Pawn, ReactionAction, Ctx);
                return;
            }
            // 사거리 밖이어도 ReactionTarget을 CurrentTarget으로 → ApplyDefaultBehavior가 그 방향 이동
            Pawn->CurrentTarget = ReactionAction.Target;
            ApplyDefaultBehavior(Pawn, Ctx);
            return;
        }
        
        // Reaction 미발동 → cache 초기화 (다음 발동 시 다시 1회 로그)
        if (Pawn->LastLoggedReactionTarget.IsValid())
        {
            UE_LOG(LogCombatReaction, Log,
                TEXT("Reaction cleared -- Hero=%s (trigger no longer fires)"),
                *GetNameSafe(Pawn));
            Pawn->LastLoggedReactionType = EReactionPattern::None;
            Pawn->LastLoggedReactionTarget.Reset();
        }
        
        // 기존 §4 framework (작전 슬롯 + Role + WeightedPick)
        const FCombatAction Action = FBehaviorEvaluator::Evaluate(Pawn, Ctx);
        if (Action.IsValidAction() && IsValid(Action.Target) && IsValid(Pawn->Attributes))
        {
            const float Distance = FVector::Dist(Pawn->GetActorLocation(), Action.Target->GetActorLocation());
            if (Distance <= Pawn->Attributes->GetAttackRange())
            {
                ExecuteAction(Pawn, Action, Ctx);
                return;
            }
            Pawn->CurrentTarget = Action.Target;
        }
    }
    
    ApplyDefaultBehavior(Pawn, Ctx);
}
```

**로그 카테고리** (2026-06-15 이벤트 기반화):
- `LogCombatReaction` — Reaction trigger 발동/해제 시점만 1회. `FHeroRoleEvaluator::GetReactionAction` 내부 로그 X (호출자가 cache 비교 후 로그).
- `LogCombatRole` — Position 분기 전환 시점만 1회 (Roam/HoldLine/Retreat approach↔kite 등).
- 매 sim 틱(33ms) 로그 = polling이라 mirror 대치 시 수천 line/초 폭주. **이벤트 기반 필수**.

## 6.9 `ApplyDefaultBehavior` 확장 — Position 5 분기

### 6.9.1 의도

기존 `ApplyDefaultBehavior` (§3.5)는 단순 직선 이동 + kiting. §6엔 Role의 Position에 따라 5가지 이동 패턴 분기:

```cpp
void UCombatSubsystem::ApplyDefaultBehavior(AHeroPawn* Pawn, FMatchContext& Ctx)
{
    if (!IsValid(Pawn)) return;
    
    AHeroPawn* TargetEnemy = IsValid(Pawn->CurrentTarget) ? Pawn->CurrentTarget : FBehaviorEvaluator::FindNearestEnemy(Pawn, Ctx);
    if (!IsValid(TargetEnemy)) return;
    
    const EPositionBehavior Pos = Pawn->HeroRole.Position;
    
    switch (Pos)
    {
        case EPositionBehavior::HoldLine: ApplyHoldLineBehavior(Pawn, TargetEnemy, Ctx); break;
        case EPositionBehavior::Advance:  ApplyAdvanceBehavior(Pawn, TargetEnemy, Ctx); break;
        case EPositionBehavior::Flank:    ApplyFlankBehavior(Pawn, TargetEnemy, Ctx); break;
        case EPositionBehavior::Retreat:  ApplyRetreatBehavior(Pawn, TargetEnemy, Ctx); break;
        case EPositionBehavior::Roam:
        default:                           ApplyRoamBehavior(Pawn, TargetEnemy, Ctx); break;
    }
}
```

### 6.9.2 5 Position 이동 패턴 — 2-phase 의사코드

**HoldLine** (팀 보호 + 서브 딜):
```cpp
void ApplyHoldLineBehavior(Pawn, TargetEnemy, Ctx)
{
    // 자기보다 앞에 있는 공격받는 동료 (적과 더 가까운) 찾기
    AHeroPawn* ProtectTarget = FindFrontmostAttackedAllyAheadOfMe(Pawn, TargetEnemy, Ctx);
    
    if (IsValid(ProtectTarget)) {
        // 보호 모드 — 그 동료 + 200cm 앞 (적 방향)
        AHeroPawn* EnemyOfAlly = ProtectTarget->LastAttackedBy.Get();
        if (IsValid(EnemyOfAlly)) {
            FVector Direction = (EnemyOfAlly->Pos - ProtectTarget->Pos).GetSafeNormal();
            FVector ProtectPos = ProtectTarget->Pos + Direction * 200.0f;
            MoveTowardLocation(Pawn, ProtectPos);
            return;
        }
    }
    
    // 보호 대상 없음 (자기뿐이 공격받거나 자기가 최전선) → Roam 패턴
    const float Distance    = FVector::Dist(Pawn.Pos, TargetEnemy.Pos);
    const float AttackRange = Pawn->Attributes->GetAttackRange();
    if (Distance > AttackRange) {
        MoveTowardTarget(Pawn, TargetEnemy);
    }
    // else 사거리 안 → BasicAttack 자연 발동 (Idle)
}

AHeroPawn* FindFrontmostAttackedAllyAheadOfMe(AHeroPawn* Hero, AHeroPawn* TargetEnemy, const FMatchContext& Ctx)
{
    const float OwnDist  = FVector::Dist(Hero->Pos, TargetEnemy->Pos);
    AHeroPawn*  Best     = nullptr;
    float       MinDist  = OwnDist;   // 자기보다 앞 동료만 후보
    const float WorldTime = Hero->GetWorld()->GetTimeSeconds();
    
    for (AHeroPawn* Ally : Ctx.GetAllyPawnsOf(Hero)) {
        if (!IsValid(Ally) || !Ally->IsAlive()) continue;
        if (!FReactionEvaluator::IsRecentlyAttacked(Ally, WorldTime)) continue;
        if (!Ally->LastAttackedBy.IsValid()) continue;
        
        const float AllyDist = FVector::Dist(Ally->Pos, TargetEnemy->Pos);
        if (AllyDist < MinDist) {   // 자기보다 앞 + 가장 앞
            MinDist = AllyDist;
            Best    = Ally;
        }
    }
    return Best;
}
```

**Advance** (전진):
```cpp
void ApplyAdvanceBehavior(Pawn, TargetEnemy, Ctx)
{
    // 사거리 무관 추격 — Phase 1 / 2 동일
    MoveTowardTarget(Pawn, TargetEnemy);
}
```

**Flank** (측면 침투):
```cpp
void ApplyFlankBehavior(Pawn, TargetEnemy, Ctx)
{
    Distance    = FVector::Dist(Pawn.Pos, TargetEnemy.Pos);
    AttackRange = Pawn->Attributes->GetAttackRange();
    
    if (Distance > AttackRange) {
        // Phase 1: 측면으로 우회 접근
        FlankPos = TargetEnemy.Pos + TargetEnemy.Right × 300cm;
        MoveTowardLocation(Pawn, FlankPos);
    }
    // Phase 2: 사거리 안 진입 후 Idle (측면 위치 유지)
}
```

**Retreat** (사거리 경계 내부 stable zone 유지 — 2026-06-15 축소):
```cpp
void ApplyRetreatBehavior(Pawn, TargetEnemy, Ctx)
{
    const float Distance    = FVector::Dist(Pawn.Pos, TargetEnemy.Pos);
    const float AttackRange = Pawn->Attributes->GetAttackRange();
    // Stable zone을 사거리 안쪽 5% 폭으로 좁힘 — 사거리 경계에서 Idle 시 공격 자동 발동.
    // 이전 0.85~1.05 zone은 mirror 대치 시 사거리 밖 stable로 빠져 deadlock 유발.
    const float MaxDistance = AttackRange * 1.00f;   // 사거리 경계
    const float MinDistance = AttackRange * 0.95f;   // 사거리 안쪽 5%
    
    if (Distance > MaxDistance) {
        // 너무 멀음 → 접근
        MoveTowardTarget(Pawn, TargetEnemy);
    }
    else if (Distance < MinDistance) {
        // 너무 가까움 → 후퇴
        MoveAwayFromTarget(Pawn, TargetEnemy);
    }
    // else stable zone (0.95 ~ 1.00) → Idle. 사거리 안이라 EvaluateHeroAction이 BasicAttack 자연 발동.
}
```

→ stable zone 전체가 사거리 안. 진동 hysteresis 폭 0.05. Phase 1/2 분리 X (단순 거리 유지 로직).
→ 양쪽 mirror Retreat 상황에서도 양쪽 모두 사거리 경계에서 stable → 자연 결판.

**Roam** (자유 이동):
```cpp
void ApplyRoamBehavior(Pawn, TargetEnemy, Ctx)
{
    // 기존 §3.5 동작 — 사거리 밖 직선 이동 + 사거리 안 sub-range kiting
    ...
}
```

→ **데드락 해소** (사용자 지적 2026-06-12 반영). 양 팀 모두 Phase 1에서 자연 접근.

> `StartPos`는 spawn 위치 — `AHeroPawn::StartPos` 멤버 (§6.4.5). `Target.Right`는 Target의 오른쪽 측면 벡터 (간단 = `Target.Forward.RotateAxis(Up, 90°)`).

## 6.10 단위 테스트

`Source/FantasyManager/Private/Tests/HeroRoleEvaluatorTest.cpp` 신규.

### GetDefaultAction (4건)
1. **RoleTarget_Nearest** — Enemies 3명, Hero (0,0), Target=Nearest → 가장 가까운 적 반환
2. **RoleTarget_LowestHP** — Enemies HP=[80, 30, 60], Target=LowestHP → HP 30 영웅
3. **RoleTarget_HighestThreat_HealerFirst** — Enemies = [Warrior, Mage, Healer] → Healer 반환
4. **InvalidRole_ReturnsInvalid** — Hero=nullptr 또는 Role.Target=None → invalid

### GetReactionAction (5건)
1. **Independent_NoReaction** — Reaction=Independent → invalid (발동 X)
2. **Protector_AllyAttacked** — Ally `LastAttackedBy=Enemy_X`, time within 5s → Enemy_X 반환
3. **Protector_AllyNotRecent** — Ally `LastAttackedTime` 10초 전 → invalid
4. **Assistant_AllyCurrentTarget** — Ally `CurrentTarget=Enemy_Y` → Enemy_Y 반환
5. **Opportunist_LowHPEnemy** — Enemy HP 20% → 그 적 반환

### Reaction trigger 추적 (2건)
1. **LastAttackedBy_RecordedOnDamage** — OnTakingDamage 발생 시 `LastAttackedBy` / `LastAttackedTime` 갱신
2. **LastKilledBy_PreservedAfterDeath** — OnDeath 시 `LastKilledBy` 저장 + Avenger 5초 내 조회 가능

총 11건. WITH_DEV_AUTOMATION_TESTS 가드.

## 6.11 구현 순서

1. **enum + USTRUCT** — `Combat/CombatEnums.h`에 3 enum (Position/Target/Reaction). `Data/DefaultHeroRoleData.h` USTRUCT
2. **`UGameDataSubsystem` 등록** — `DefaultHeroRoleTable` 추가
3. **`AHeroPawn` 확장**:
   - `FHeroRoleAssignment HeroRole` 멤버
   - `StartPos`, `LastAttackedBy/Time`, `LastKilledBy`, `DeathTime` 멤버
   - `LoadDefaultHeroRole()` (InitializeForMatch 호출)
   - ASC `OnGameplayEffectAppliedDelegateToTarget` 이벤트 → `LastAttackedBy/Time` 갱신
   - `OnDeath`에 `LastKilledBy` 저장
4. **`FReactionEvaluator` 헬퍼** — IsRecentlyAttacked / IsRecentlyKilled (`Combat/ReactionEvaluator.h`)
5. **`FHeroRoleEvaluator::GetDefaultAction`** 본격 — SelectRoleTarget + FindHighestThreat
6. **`FHeroRoleEvaluator::GetReactionAction`** 신규 — 4 Find*Target 함수
7. **`UCombatSubsystem::EvaluateHeroAction`** — Reaction 우선 분기 추가
8. **`UCombatSubsystem::ApplyDefaultBehavior`** — 5 Position 분기 (ApplyHoldLine / Advance / Flank / Retreat / Roam)
9. **`FTeamInstructionEvaluator::GetMultiplier`** — v1엔 stub 유지 (`return 1.0f`)
10. **단위 테스트 11건** + 빌드 통과
11. **csv 자산화** — `Content/Data/DefaultHeroRoleTable.csv` + .uasset (사용자 import)
12. **PIE smoke test** — 5 클래스 각자 Role 따라 다른 행동 확인 + Reaction trigger 발동 (예: Warrior 공격받으면 Mage가 그 적 Avenger 발동)

## 6.12 미결정

- **HighestThreat 정의** — v1 = Healer > Mage > Nearest fallback. v2 = 상대 영웅 위협도(공격력/scene Influence) 계산
- **Flank의 측면 정의** — `Target.Right × 300cm`이 적절한지 (시작 위치/Pawn 회전 방향 의존). v1엔 단순화, v2 NavMesh + 지형 다양성과 결합
- **`StartPos` 저장 시점** — `InitializeForMatch` 호출 시점 (위치 설정 직후)
- **Reaction trigger timeout** — 5초 잠정값. ConstantTable 키로 v2 마이그레이션 (`Combat_Reaction_TimeoutSeconds`)
- **Reaction trigger 발동 우선순위** — 영웅별 1 Reaction이라 동시 발동 X. 다만 Protector + Avenger 둘 다 trigger되면? v1엔 영웅별 Reaction이 1종이라 발생 안 함
- **Role + 작전 슬롯 utility 합산 균형** — Slot 가중치 (1.5~0.8) vs RoleWeight (1.0). 플레이테스트 후 튜닝
- **`Ctx.GetCurrentWorldTime()` 명세** — Reaction 5초 timeout 체크용. `FMatchContext`에 `WorldTime` 멤버 또는 `World->GetTimeSeconds()` 호출 — 결정성 RNG와 격리 (timer 무관)

## 6.13 Spec Writing Checklist 적용

### 6.13.1 라이프사이클 다이어그램

```
[UGameInstance Startup]
    ↓
UGameDataSubsystem::Initialize
    ↓ LoadAllTables — DefaultHeroRoleTable
    ↓ (5 클래스 Role row 로드)

[Match Spawn: AMatchGameMode::SpawnTeamPawns]
    ↓ SpawnActor<AHeroPawn>(Pos)
    ↓ Pawn->InitializeForMatch(SourceInfo, Context)
        ├→ ASC + AttributeSet (§1)
        ├→ ASC OnGameplayEffectAppliedDelegateToTarget → LastAttackedBy/Time 갱신 binding
        ├→ LoadDefaultTactics (§5)
        ├→ §6 신규: LoadDefaultHeroRole
        │     ├→ GameData->GetRowByName<FDefaultHeroRoleData>(ClassId)
        │     └→ Pawn.HeroRole = (Position, Target, Reaction)
        ├→ StartPos = GetActorLocation() 저장
        └→ BasicAttackHandle (§1)

[Sim Tick: UCombatSubsystem::OnSimTick]
    ↓ for each alive Pawn: EvaluateHeroAction
        ├→ §6 신규: ReactionAction = FHeroRoleEvaluator::GetReactionAction(Pawn, Ctx)
        │     ├→ Reaction=Independent → invalid
        │     ├→ Protector → FindProtectorTarget (동료 LastAttackedBy 5초 내)
        │     ├→ Assistant → FindAssistantTarget (동료 CurrentTarget)
        │     ├→ Avenger → FindAvengerTarget (동료 LastKilledBy 5초 내)
        │     └→ Opportunist → FindOpportunistTarget (적 HP < 30%)
        ├→ ReactionAction.IsValid → 사거리 안 → ExecuteAction (Reaction override)
        ├→ Reaction 발동 X → 기존 §4 framework
        │     ├→ 작전 슬롯 후보 (§5)
        │     ├→ Role 후보 (GetDefaultAction §6)
        │     ├→ TeamInstruction multiplier (v1 = 1.0)
        │     └→ WeightedPick
        └→ ApplyDefaultBehavior (사거리 밖 / 쿨다운)
            ├→ §6 신규: switch (Pawn->HeroRole.Position)
            │     ├→ HoldLine: 시작 위치 유지
            │     ├→ Advance: Target 직선 추격
            │     ├→ Flank: 측면 우회
            │     ├→ Retreat: SafeDistance 유지
            │     └→ Roam: 기존 §3.5

[Damage Event: ASC GameplayEffectApplied]
    ↓ OnGameplayEffectAppliedDelegateToTarget(Instigator, Target, ...)
    └→ Target->LastAttackedBy = Instigator, LastAttackedTime = WorldTime

[Death Event: §3 Hero died]
    ↓ Pawn->LastKilledBy = Killer
    ↓ Pawn->DeathTime = WorldTime
    ↓ → Pawn 사망 후에도 LastKilledBy 영구 유지 (Avenger trigger 위해 사망 5초 내 조회)

[Match End: AMatchGameMode::EndMatch]
    ↓ Pawn->TearDownAfterMatch (HeroRole / StartPos 정리 — Pawn destroy 시 자동 GC)
```

### 6.13.2 이벤트 / 델리게이트 인벤토리

§6 신규 이벤트:
- **`AHeroPawn::OnTakingDamage`** — ASC `OnGameplayEffectAppliedDelegateToTarget` 바인딩. `LastAttackedBy/Time` 갱신. **broadcast 없음 (자기 멤버 기록만)**
- **`AHeroPawn::OnDeath` 확장** — §3 기존 `Hero died` 로그 위치에 `LastKilledBy/DeathTime` 저장 추가. broadcast 없음

→ 새 멀티캐스트 델리게이트 없음. 모두 ASC 콜백 / 직접 멤버 갱신.

### 6.13.3 시스템 간 통신 패턴

| From | To | 데이터 | 메커니즘 |
|---|---|---|---|
| `AHeroPawn::InitializeForMatch` | `UGameDataSubsystem` | `ClassId` | `GetRowByName<FDefaultHeroRoleData>` |
| `UGameDataSubsystem` | `AHeroPawn` | `FDefaultHeroRoleData*` | row pointer 반환 |
| `ASC OnGameplayEffectApplied` | `AHeroPawn` | `Instigator` | callback → `LastAttackedBy/Time` 갱신 |
| `§3 Hero died` | `AHeroPawn` | `Killer` | 직접 멤버 설정 → `LastKilledBy/DeathTime` |
| `FHeroRoleEvaluator::GetReactionAction` | `AHeroPawn` (자기 + 동료) | `Role.Reaction`, 동료 `LastAttackedBy/CurrentTarget/LastKilledBy` | 멤버 조회 |
| `FHeroRoleEvaluator` | `FMatchContext` | `Allies` (Self 제외), `Enemies` | `Ctx.GetAllyPawnsOf(Hero)` / `GetEnemyPawnsOf(Hero)` |
| `FHeroRoleEvaluator` | `FMatchContext` | WorldTime (Reaction 5초 timeout) | `Ctx.GetCurrentWorldTime()` (신규 헬퍼) |
| `UCombatSubsystem::EvaluateHeroAction` | `FHeroRoleEvaluator::GetReactionAction` | `Pawn`, `Ctx` | 우선 분기 호출 (§4 framework 전) |
| `UCombatSubsystem::ApplyDefaultBehavior` | `AHeroPawn` | `HeroRole.Position`, `StartPos`, `CurrentTarget` | 멤버 조회 |

세계 경계 (`OpenLevel`) 통과 없음 — §6 모두 매치 World 안에서.

### 6.13.4 Mental Simulation

**시나리오 1**: Warrior가 HoldLine — 사거리까지 접근 후 라인 형성
```
1. AHeroPawn::InitializeForMatch → LoadDefaultHeroRole
   - ClassId=Warrior → Position=HoldLine, Target=Nearest, Reaction=Protector
   - StartPos = (-1000, -300, 100) / HoldLinePos = ZeroVector (Phase 1)
2. Sim Tick #1: EvaluateHeroAction(Warrior)
   - GetReactionAction → 아무도 공격받지 않음 → invalid
   - §4 framework → BasicAttack target=NearestEnemy(Warrior_B, Distance 2000cm)
   - 사거리 200 < 2000 → ApplyDefaultBehavior
3. ApplyDefaultBehavior → Position=HoldLine
   - Phase 1: Distance 2000 > AttackRange 200 → 접근 (Roam과 동일)
   - HoldLinePos = ZeroVector 유지
4. Sim Tick #N (5초 후): Warrior 위치 X=-500 (1500cm 이동)
   - 여전히 Phase 1: Distance 1500 > 200 → 계속 접근
5. Sim Tick #M (15초 후): 양 팀 Warrior가 중간 X=0 부근 접근. Distance 200 도달
   - Phase 2 전환: HoldLinePos = 현재 위치 (X=0 부근) 기록
   - LogCombatRole: "HoldLine — Hero=HeroPawn_0 formed line at X=0"
   - BasicAttack 발동 (사거리 안)
6. Sim Tick #M+1: 적 Warrior_B가 -10cm 후퇴 (예: Retreat 영웅이라)
   - Distance 220 > 200 다시 사거리 밖. **그러나 HoldLinePos 설정됨 → Phase 2 유지**
   - DistanceFromLine = 0 < 200cm → Idle (적 추격 X, 라인 유지)
7. → Warrior는 적이 사거리 안 다시 진입할 때까지 라인 유지. Advance와 차이 명확.
```

**시나리오 2**: Warrior가 공격받을 때 Mage가 Avenger 발동
```
1. Warrior_A (Reaction=Protector) HP=100 / Mage_A (Reaction=Avenger) HP=700
2. Sim Tick #N: Mage_B가 Warrior_A 공격 → Damage 적용
   - Warrior_A.LastAttackedBy = Mage_B, LastAttackedTime = WorldTime
3. Sim Tick #N+1: EvaluateHeroAction(Mage_A)
   - GetReactionAction → Avenger trigger 체크
   - 동료 중 최근 사망 (5초 내) 있나? 사망자 없음 → invalid
   - 기존 §4 framework: Role Target=HighestThreat → Healer/Mage 적 → Healer_B target
   - WeightedPick → Healer_B 공격 (Role 정상 동작)
4. Sim Tick #M: Warrior_A HP=0 → 사망
   - Warrior_A.LastKilledBy = Mage_B, DeathTime = WorldTime
5. Sim Tick #M+1: EvaluateHeroAction(Mage_A)
   - GetReactionAction → Avenger trigger 체크
   - Warrior_A.IsRecentlyKilled = true (5초 내)
   - Mage_A.ReactionTarget = Mage_B (Warrior_A를 죽인 적)
   - ReactionAction = BasicAttack on Mage_B → ExecuteAction (사거리 안이면)
6. → Mage_A가 동료(Warrior_A)를 죽인 Mage_B를 즉시 추적 (Role의 HighestThreat 무시, Reaction override)
```

**시나리오 3**: Healer가 Assistant — 동료 focus fire 합류
```
1. Healer_A (Reaction=Assistant) — 평소 Role: Retreat + LowestHP
2. Sim Tick: Warrior_A가 Mage_B 공격 중 (Warrior_A.CurrentTarget = Mage_B)
3. EvaluateHeroAction(Healer_A)
   - GetReactionAction → Assistant trigger 체크
   - 동료 중 CurrentTarget 있나? Warrior_A.CurrentTarget = Mage_B → 발동
   - Healer_A.ReactionTarget = Mage_B (Warrior_A의 Target과 같음)
   - ReactionAction = BasicAttack on Mage_B
4. 사거리 안이면 즉시 BasicAttack. 사거리 밖이면 ApplyDefaultBehavior → Position=Retreat → SafeDistance 유지하면서 Mage_B 방향 조정
5. → Healer_A가 Warrior_A와 같은 적(Mage_B)에 focus fire. 약자(Mage_B) HP 빠르게 0으로
```

### 6.13.5 Open Questions

§6.12 미결정 항목 외:
- **Position=Flank의 측면 좌표 계산** — Target.Right × 300cm이 v1 단순. 다만 두 Flanker가 같은 측면 향하면 동선 충돌 가능 — v2 NavMesh + Flank 슬롯 시스템
- **HoldLine StartPos가 매치 중 동적 변경 가능?** — v1엔 spawn 위치 고정. v2엔 매니저 UI에서 라운드 사이 변경 가능?
- **HighestThreat 정의 v2 본격** — 적 영웅의 위협도 점수 (Atk × HP × Threat coefficient). 현재 v1 = Healer > Mage hardcoded
- **Reaction trigger 동시 발동 처리** — Protector + Avenger 둘 다 동시에 가능한 영웅? v1엔 영웅별 1 Reaction이라 발생 X. v2 다중 Reaction 도입 시 우선순위 결정 필요

---

# §7. 클래스 시스템 + CharacterTable 마이그레이션

> 5 클래스 (Warrior / Rogue / Archer / Mage / Healer) 데이터 정식 박힘 + §3 잠정값 (AttackRange 400 단일 / HitChance·CritChance 모든 클래스 동일) 해소. **미스율 → 회피율 전환** (2026-06-05 사용자 결정).
>
> 작성: 2026-06-05. Spec Writing Checklist 세 번째 적용 사례.

## 7.1 파일/폴더 구조

```
Source/FantasyManager/
  Public/Data/
    ClassData.h              — FClassData USTRUCT (신규)
  Private/Data/ — 동일 미러링

Content/Data/
  ClassTable.csv             — 5 클래스 정의 (신규)
  CharacterTable.csv         — ClassId 컬럼 추가 (마이그레이션)
```

## 7.2 `FClassData` USTRUCT

```cpp
USTRUCT(BlueprintType)
struct FANTASYMANAGER_API FClassData : public FTableRowBase
{
    GENERATED_BODY()
    
    // === 표시 ===
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Class")
    FText DisplayName;
    
    // === 전투 잠정값 (§3.8 데미지 공식 사용) ===
    /** 사거리 (UU = cm). §3.5 기본 AI / §3.7 BasicAttack 사거리 검증에 사용 */
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Class|Combat")
    float BaseAttackRange = 400.0f;
    
    /** 방어자 회피율 (%). 적이 이 클래스 영웅 공격 시 회피 확률.
     *  §3.8 ComputeAttackResult에서 Target.EvadeChance로 사용 (2026-06-05 미스율→회피율 전환) */
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Class|Combat")
    float BaseEvadeChance = 0.0f;
    
    /** 공격자 크리티컬 확률 (%). §3.8 ComputeAttackResult에서 Instigator.CritChance로 사용 */
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Class|Combat")
    float BaseCritChance = 5.0f;
    
    /** 크리티컬 데미지 배율. §3.8 ComputeAttackResult에서 Instigator.CritMultiplier로 사용 */
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Class|Combat")
    float BaseCritMultiplier = 1.5f;
    
    // === 승급 시스템 자리잡기 (v2 후보 — 디자인 §9.2) ===
    /** 기본 클래스 ID (자기 자신이면 1차, 다른 클래스 가리키면 승급). v1엔 모두 자기 자신 */
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Class|Tier")
    FName BaseClassId;
    
    /** 1 = 1차 (기본) / 2 = 2차 승급 / 3 = 3차 승급. v1엔 모두 1 */
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Class|Tier")
    int32 TierLevel = 1;
};

// 디자이너 메모(클래스 설명/밸런싱 의도)는 `docs/design/02-systems/combat.md §9.1`에 박힘.
// USTRUCT엔 런타임 의존만 — 게임 내 UI 표시 필요 시점에 DisplayName + 별도 FText DescriptionUI 추가.
```

## 7.3 `ClassTable.csv` — 5 클래스 잠정값

`Content/Data/ClassTable.csv`:

```csv
---,DisplayName,BaseAttackRange,BaseEvadeChance,BaseCritChance,BaseCritMultiplier,BaseClassId,TierLevel
Warrior,전사,200.0,0.0,5.0,1.5,Warrior,1
Rogue,도적,150.0,5.0,15.0,1.5,Rogue,1
Archer,궁수,700.0,5.0,10.0,1.5,Archer,1
Mage,마법사,800.0,0.0,10.0,1.5,Mage,1
Healer,힐러,500.0,0.0,5.0,2.0,Healer,1
```

> 클래스 설명 / 밸런싱 의도는 `docs/design/02-systems/combat.md §9.1` 참조. CSV / USTRUCT에 중복 안 둠.

### 잠정값 근거
- **AttackRange**: 무기 사거리. 단검 150 < 검 200 < 활 700 < 마법 800 (자연스러운 순서). Healer 500은 중장거리.
- **EvadeChance**: Rogue / Archer만 회피 능력 (각 5%). 다른 클래스 0%
- **CritChance**: Rogue 15% (가장 높음), Mage/Archer 10%, Warrior/Healer 5%
- **CritMultiplier**: Healer 2.0 (대박 힐 — 드물지만 강력). 다른 클래스 1.5
- **BaseClassId / TierLevel**: v1엔 모두 자기 자신 / 1. 디자인 §9.2 승급 시스템 v2 후보

## 7.4 `CharacterTable.csv` 마이그레이션

신규 `ClassId` 컬럼 (FName, ClassTable RowName 참조):

```csv
# 마이그레이션 후 CharacterTable.csv
---,DisplayName,MeshPath,BaseHP,BaseAttack,BaseDefense,BaseSpeed,InitialPersonalityId,InitialBasicSkillId,ClassId
1,오크 전사 그라르,...,1000,80,50,100,1,1,Warrior
2,엘프 궁수 리나,...,800,90,40,120,3,2,Archer
3,인간 마법사 칼,...,700,100,30,90,2,2,Mage
```

기존 3 row에 ClassId 매핑 — Warrior / Archer / Mage. v2에 Rogue / Healer 캐릭터 추가.

### `FCharacterData` USTRUCT 갱신

```cpp
USTRUCT(BlueprintType)
struct FCharacterData : public FTableRowBase
{
    // ... 기존 필드 ...
    
    /** 클래스 ID — ClassTable RowName 참조 */
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Character")
    FName ClassId;
};
```

## 7.5 클래스 GameplayTag 매핑 — `GetClassTagForId` 본격

`HeroPawn.cpp`의 `GetClassTagForId` 헬퍼 (현재 TODO §7) 본격 구현:

```cpp
static FGameplayTag GetClassTagForId(FName ClassId)
{
    // ClassId (FName) → FCombatTags::Class_X 매핑
    // v1엔 5종만. 향후 승급 클래스 추가 시 BaseClassId로 fallback (Champion → Warrior 등)
    static const TMap<FName, FGameplayTag> ClassTagMap = {
        { TEXT("Warrior"), FCombatTags::Class_Warrior },
        { TEXT("Rogue"),   FCombatTags::Class_Rogue },
        { TEXT("Archer"),  FCombatTags::Class_Archer },
        { TEXT("Mage"),    FCombatTags::Class_Mage },
        { TEXT("Healer"),  FCombatTags::Class_Healer },
    };
    
    if (const FGameplayTag* Tag = ClassTagMap.Find(ClassId))
    {
        return *Tag;
    }
    return FCombatTags::Class_Warrior;   // fallback
}
```

호출 측 변경 (`AHeroPawn::InitializeForMatch`):
```cpp
// 이전: GetClassTagForId(CharData->CharacterId)  // 모두 Warrior 반환 (TODO §7)
// 이후:
const FGameplayTag ClassTag = GetClassTagForId(CharData->ClassId);
```

## 7.6 §3 잠정값 해소

### `AHeroPawn::InitializeForMatch` — AttackRange를 ClassData에서

```cpp
// 이전 (§3 잠정):
//   Attributes->SetAttackRange(400.0f);   // TODO(§7): 클래스별 차이로 교체

// 이후 (§7 활성화):
const FClassData* ClassData = GameData->GetRow<FClassData>(CharData->ClassId);
if (ClassData)
{
    Attributes->SetAttackRange(ClassData->BaseAttackRange);
}
else
{
    UE_LOG(LogHero, Warning, TEXT("ClassData not found for ClassId=%s, using fallback 400"),
        *CharData->ClassId.ToString());
    Attributes->SetAttackRange(400.0f);
}
```

### `UGameplayAbility_BasicAttack` — 클래스별 잠정값 활성화

기존 `GetHitChance` / `GetCritChance` / `GetCritMultiplier` (헤더 헬퍼) 제거 + `ClassData`에서 직접 가져옴:

```cpp
// 이전 (§3 잠정):
//   static float GetHitChance(AHeroPawn* Pawn) { return 95.0f; }
//   static float GetCritChance(AHeroPawn* Pawn) { return 5.0f; }
//   static float GetCritMultiplier(AHeroPawn* Pawn) { return 1.5f; }

// 이후 (§7 활성화):
static const FClassData* GetClassDataForPawn(AHeroPawn* Pawn)
{
    if (!IsValid(Pawn) || !IsValid(Pawn->SourceInfo)) return nullptr;
    UGameDataSubsystem* GameData = ...;
    const FCharacterData* CharData = GameData->GetRow<FCharacterData>(Pawn->SourceInfo->Genetic.CharacterId);
    if (!CharData) return nullptr;
    return GameData->GetRow<FClassData>(CharData->ClassId);
}
```

### `ComputeAttackResult` 흐름 (§3.8 갱신)

```cpp
FAttackResult UGameplayAbility_BasicAttack::ComputeAttackResult(
    AHeroPawn* Instigator, AHeroPawn* Target, const FMatchContext& Ctx, FRandomStream& Rng)
{
    const FClassData* InstClass = GetClassDataForPawn(Instigator);
    const FClassData* TgtClass  = GetClassDataForPawn(Target);
    
    FCombatStats Stats;
    Stats.Attack          = Instigator->Attributes->GetAttack();
    Stats.Defense         = Target->Attributes->GetDefense();
    Stats.EvadeChance     = TgtClass  ? TgtClass->BaseEvadeChance  : 0.0f;     // ← Target 기준
    Stats.CritChance      = InstClass ? InstClass->BaseCritChance  : 5.0f;     // ← Instigator
    Stats.CritMultiplier  = InstClass ? InstClass->BaseCritMultiplier : 1.5f;  // ← Instigator
    
    return ComputeAttackResultRaw(Stats, Rng);
}
```

## 7.7 §3.8 미스율 → 회피율 전환

명세 §3.8 흐름 갱신 (2026-06-05 사용자 결정 — 미스율보다 회피율이 직관적):

### 의미 변경
| 이전 (HitChance) | 이후 (EvadeChance) |
|---|---|
| 공격자 정확도 | 방어자 회피 능력 |
| 100 - HitChance% 확률로 미스 | EvadeChance% 확률로 회피 |
| Instigator의 스탯 | Target의 스탯 |
| 모든 공격자 95% 기본 | 모든 공격자 100% 정확 (기본), Target만 회피 |

### `FCombatStats` 갱신
```cpp
// 이전:
//   float HitChance = 95.0f;   // 공격자 정확도
// 이후:
struct FCombatStats
{
    float Attack;
    float Defense;
    float EvadeChance;       // ← 변경: 방어자 회피 (Target 스탯)
    float CritChance;
    float CritMultiplier;
};
```

### `ComputeAttackResultRaw` 갱신
```cpp
FAttackResult ComputeAttackResultRaw(const FCombatStats& Stats, FRandomStream& Rng)
{
    // 1. 회피 판정 (이전: 미스 판정)
    if (FCombatRng::RollEvade(Rng, Stats.EvadeChance))   // ← RollHit → RollEvade
    {
        return FAttackResult{ /*bHit=*/false, /*bCritical=*/false, /*Damage=*/0.0f, ... };
    }
    
    // 2. 크리 판정 + 데미지 (변경 없음)
    bool bCrit = FCombatRng::RollCritical(Rng, Stats.CritChance);
    float CritMul = bCrit ? Stats.CritMultiplier : 1.0f;
    float Variance = FCombatRng::RollFloat(Rng, 0.9f, 1.1f);
    float Base = FMath::Max(Stats.Attack - Stats.Defense * 0.5f, 1.0f);
    float FinalDamage = Base * CritMul * Variance;
    
    return FAttackResult{ true, bCrit, FinalDamage, ... };
}
```

### `FCombatRng::RollEvade` 추가
```cpp
// CombatRng.h
namespace FCombatRng
{
    /** 회피 판정 — Target.EvadeChance% 확률로 true (공격 회피 성공) */
    FANTASYMANAGER_API bool RollEvade(FRandomStream& Rng, float EvadeChancePercent);
}

// CombatRng.cpp
bool FCombatRng::RollEvade(FRandomStream& Rng, float EvadeChancePercent)
{
    return Rng.FRand() * 100.0f < EvadeChancePercent;
}
```

기존 `RollHit`는 v1엔 미사용. 향후 `미스율` 개념 도입 시 활용 가능 (현재는 deprecation 안 하고 미사용 함수로 유지 — 코드 작아서 부담 없음).

> **v2 검토**: 미스율과 회피율 둘 다 도입 가능 (공격자 정확도 + 방어자 회피). 합산 확률 `HitChance × (1 - EvadeChance)`. 현재 v1엔 단순 회피만.

## 7.8 단위 테스트 갱신

`Tests/ComputeAttackResultTest.cpp` 갱신 — `HitChance` → `EvadeChance` + 의미 반전:

```cpp
TEST: FComputeAttackResultDeterministicTest
    FCombatStats Stats{ Attack=100, Defense=50, EvadeChance=0, Crit=5, CritMul=1.5 };
    동일 시드 → 동일 결과 (변경 없음)

TEST: FComputeAttackResultEvadeBlocksHitTest   ← 신규 (DefenseReducesDamage 대체)
    Stats.EvadeChance = 100.0f   // 100% 회피
    10회 반복 → 모두 bHit=false / Damage=0

TEST: FComputeAttackResultDefenseReducesDamageTest   ← 유지 (의미 동일)

TEST: FComputeAttackResultCriticalTest   ← 유지
```

신규 `EvadeBlocksHit` 추가 + 의미 명확화. 총 4건 (기존 3 + 신규 1) 또는 기존 3개 유지 + EvadeChance 검증 추가.

## 7.9 구현 순서

1. `FClassData.h` USTRUCT + UDataTable 생성
2. `Content/Data/ClassTable.csv` 5 row + UDataTable .uasset import (사용자 작업)
3. `FCharacterData`에 `ClassId` FName 컬럼 추가
4. `Content/Data/CharacterTable.csv` 마이그레이션 (기존 3 row에 ClassId 추가) + UDataTable .uasset 재import
5. `UGameDataSubsystem`에 ClassTable 등록 (`StructToTable.Add(FClassData::StaticStruct(), ClassTable)`)
6. `HeroPawn.cpp::GetClassTagForId` — FName 인자로 변경 + ClassTagMap 매핑
7. `AHeroPawn::InitializeForMatch` — ClassData 조회 후 `SetAttackRange(ClassData->BaseAttackRange)` + `GetClassTagForId(CharData->ClassId)`
8. `FCombatStats.HitChance` → `EvadeChance` 이름 변경 + 의미 반전 (Target 기준)
9. `FCombatRng::RollEvade` 추가 (RollHit 유지)
10. `UGameplayAbility_BasicAttack::GetClassDataForPawn` helper + `ComputeAttackResult` 갱신 (Target의 EvadeChance + Instigator의 Crit*)
11. `ComputeAttackResultRaw` 갱신 (RollHit → RollEvade)
12. 단위 테스트 갱신 (`EvadeBlocksHit` 신규 또는 기존 3건 갱신)

## 7.10 미결정

- **승급 시스템 활성화 (v2 후보)** — `BaseClassId` / `TierLevel` 컬럼 자리잡기만. 실제 승급 조건 (레벨 / 아이템 / 퀘스트)은 v2 결정 (디자인 §9.3)
- **클래스별 BaseHP / BaseAttack / BaseDefense / BaseSpeed 보정** — 현재 CharacterTable에 캐릭터별 박힘. 클래스 평균값 / 영웅 별 보정 패턴 도입 여부 — 디자이너 영역
- **Rogue / Healer 캐릭터 추가** — 현재 CharacterTable 3 row 모두 Warrior / Archer / Mage. v1 검증을 위해 Rogue / Healer 캐릭터 추가 필요 (사용자 결정 — Content 영역)
- **`v2` 미스율 + 회피율 합산** — 공격자 정확도 + 방어자 회피 둘 다 도입 시 합산 확률 패턴. v1엔 회피만
- **클래스별 데미지 분산 (Variance)** — v1엔 모든 클래스 공통 ±10%. v2에 Mage = ±20% (마법 불안정) 등 차별화 가능

## 7.11 Spec Writing Checklist 적용

### 7.11.1 라이프사이클 다이어그램

```
[Game Start]
  UGameDataSubsystem::Initialize → LoadAllTables
    ClassTable.csv → UDataTable (3 row, Warrior/Archer/Mage v1 / Rogue/Healer v2 추가)
    CharacterTable.csv → UDataTable (ClassId 컬럼 포함)

[매치 진입 — AHeroPawn::InitializeForMatch (§1.6, §7.6 갱신)]
  GameData->GetRow<FCharacterData>(Hero.CharacterId)
    ↓ CharData->ClassId
  GameData->GetRow<FClassData>(CharData->ClassId)
    ↓
  Attributes->SetAttackRange(ClassData->BaseAttackRange)   ← §3 잠정 400 해소
  AddLooseGameplayTag(GetClassTagForId(CharData->ClassId)) ← TODO 해소

[시뮬 틱 — UGameplayAbility_BasicAttack::ActivateAbility (§3.7, §7.6 갱신)]
  GetClassDataForPawn(Instigator) → CritChance / CritMultiplier
  GetClassDataForPawn(Target)     → EvadeChance
  ComputeAttackResultRaw(Stats, Rng)
    RollEvade(EvadeChance) — 회피 성공 시 bHit=false
    RollCritical(CritChance)
    Damage = max(Attack-Defense×0.5, 1) × CritMul × Variance

[매치 종료]
  UDataTable 영구 보유 (UGameDataSubsystem)
  다음 매치도 같은 ClassData 재사용
```

### 7.11.2 이벤트 / 델리게이트 인벤토리

§7은 데이터 추가 + §3 함수 갱신만. **신규 이벤트 없음**. 기존 이벤트 (§3.16.2) 그대로 작동:
- 회피 시 데미지 GE 적용 안 함 → `PostGameplayEffectExecute` 호출 안 됨 → `OnHeroDied` 발동 안 됨 (정상)
- 크리 적용 시 더 큰 데미지 → 사망 더 빠를 수 있음

### 7.11.3 시스템 간 통신 패턴

```
[데이터 흐름]
ClassTable.csv (정적 csv)
  ↓ UDataTable import
UGameDataSubsystem (GameInstance, 영구)
  ↓ GetRow<FClassData>(ClassId)
[매치 시작 시]
AHeroPawn::InitializeForMatch
  ↓ ClassData → Attributes.AttackRange / ClassTag (Loose)
[시뮬 시]
UGameplayAbility_BasicAttack
  ↓ ClassData → ComputeAttackResult (Target.EvadeChance / Instigator.Crit*)
```

핵심:
- **ClassData는 정적** — 매치 중 변경 없음 (버프/디버프는 GameplayEffect로 어트리뷰트만 변경)
- **CharacterTable의 ClassId가 ClassTable 키 (FName)** — UDataTable 표준 패턴
- **GameplayTag 매핑은 코드 하드코딩** — v1 단순. v2에 ClassTable 컬럼 `GameplayTag FName` 추가 검토

### 7.11.4 Mental Simulation

**시나리오 1 — Rogue가 Warrior 공격**:
```
Rogue.Attack = 100 / Warrior.Defense = 70
Rogue.CritChance = 15% / CritMul = 1.5 / Warrior.EvadeChance = 0%

ComputeAttackResult:
  RollEvade(0%) → false (Warrior 회피 능력 X)
  RollCritical(15%) → true (15% 확률)
  Base = max(100 - 70×0.5, 1) = 65
  FinalDamage = 65 × 1.5 × Variance(±10%) ≈ 87.75~107.25
```

**시나리오 2 — Warrior가 Rogue 공격**:
```
Warrior.Attack = 80 / Rogue.Defense = 30
Warrior.CritChance = 5% / Rogue.EvadeChance = 5%

ComputeAttackResult:
  RollEvade(5%) → 5% 확률로 true (Rogue 회피)
    → 회피 성공: bHit=false, Damage=0
    → 회피 실패 (95%): 계속 진행
  RollCritical(5%) → 5% 확률
  Base = max(80 - 30×0.5, 1) = 65
  FinalDamage = 65 × CritMul × Variance ≈ 58.5~107.25
```

**시나리오 3 — Healer 회복 크리 (대박 힐)**:
```
Healer가 아군에게 힐 어빌리티 사용 (§5+ Skill 시스템)
Healer.CritChance = 5% / CritMul = 2.0

ComputeHealResult:
  RollCritical(5%) → 5% 확률로 true
    → 회복량 = Base × 2.0 (다른 클래스 1.5x보다 강력)
    → 매치 turning point 가능
```

**시나리오 4 — 사용자 컬렉션에 Rogue/Healer 없음 (v1)**:
```
CharacterTable v1에 Warrior/Archer/Mage만
GenerateDummyHeroes_FromCharacterTable (§2.15.2) → 3명 모두 이 3 클래스
Self-play → 양 팀 동일 구성
회피율 0% 적용 (Rogue/Archer 회피 없음, Archer만 5%)
PIE 검증 — Archer가 공격 받을 때 5% 회피 확인 가능
```

### 7.11.5 Open Questions

§7.10 미결정 항목 참조. 핵심:
- 승급 시스템 활성화 → v2 (구조만 자리잡기)
- Rogue / Healer 캐릭터 추가 → 사용자 결정 (Content)
- v2 미스율 + 회피율 합산
- 클래스별 데미지 분산 차별화

---

# §8. 보상 시스템 — `UMatchSubsystem::HandleMatchEnded` + `USeasonSubsystem`

> 매치 종료 시 점수/승점 계산 + 매치 보상 지급 + 시즌 시스템 자리잡기.
> 디자인 §10 (매치 종료 + 보상) + §11 (매치 상태 흐름의 `Reward & RankingUpdate` 단계) 구현.

## 8.1 목표 + 결정 사항

**목표** — 매치 종료 직후 다음을 처리:
1. 양 팀 누적 HP 합산 → 점수 차이(`Diff`) 계산
2. 승점 차등 (선형 공식) → 플레이어 RankPoint 갱신
3. 매치 보상 (Gold / Essence / HeroExp) — PvP 모드/승패별 차등
4. 시즌 진행 상태 갱신 — RankPoint 누적
5. 시즌 종료 보상 = **v2 서버 권한** (백엔드 API), v1엔 stub만

**핵심 결정 (2026-06-15)**:

| 항목 | 결정 | 근거 |
|---|---|---|
| 점수 합산 시점 | 매치 종료 시 1회 (모든 라운드 끝) | 디자인 §10.1 기본. 라이브 점수 표시는 UI v2 |
| 승점 차등 곡선 | 선형 `clamp(\|Diff\|/MaxScore × MaxRP, MinRP, MaxRP)` + 전멸 보너스/페널티 ±2 | 디자인 §10.2 잠정 + 사용자 결정 2026-06-16 (전멸 매치 차별화). sigmoid 도입은 §8.14 백로그 |
| Wipe Bonus / Penalty | 적 전멸 +2 / 아군 전멸 -2 (Final clamp 없음, 최대 ±12 가능) | 전멸 매치는 base 곡선 위 추가 보상/페널티로 "확실한 승부" 가치 부여. 단일 ConstantTable 키 `Match_RankPoint_FullWipeBonus = 2` 잠정 |
| v1 stub 범위 | 매치 보상 본격 + 시즌 시스템 자리잡기 (RankPoint 누적, 종료 보상 stub) | CLAUDE.md "League = code stubs" |
| 시즌 책임 분리 | 신규 `USeasonSubsystem` (GameInstance) | 책임 분리 명확 — 시즌 ID / 시작일 / 종료일 / RankPoint stub. v2 서버 본격 시 API call로 마이그레이션 친화 |
| 시즌 종료 보상 증정 | **v2 서버 권한** (백엔드 API) | 서버 권한 정책 (조작 방지). v1엔 RequestSeasonEndReward stub만 — TODO 마커 |
| 보상 지급 hook | `UMatchSubsystem::HandleMatchEnded` 안 | 이미 존재 hook (§2). 추가 Subsystem 분리 부담 X |
| 매치 보상 데이터 | 신규 `MatchRewardTable.csv` (PvPMode × Outcome) | ConstantTable 단일 키보다 차등 표현 자연. 동기/비동기 보상 차등 (디자인 §10.3) |
| 곡선 파라미터 | `ConstantTable` 키 | 디자이너 튜닝 친화. `Match_RankPoint_Max/Min` 등 |

**Release 단계별 책임** (CLAUDE.md Release Stages):
- **v1 (MVP)**: 매치 보상 정상 지급 + 시즌 시스템 자리잡기 + 시즌 종료 보상 stub
- **v2**: 매치마다 RankPoint 누적이 서버에서 검증되도록 백엔드 통합. 시즌 종료 시점에 서버가 SeasonRewardTable 참조하여 일괄 지급 (백엔드 API call 본격)
- **v3+**: 시즌 정책 정교화 (유료 재화 BM / 시즌 길이 검증 / 보상 등급 세분화)

## 8.2 책임 분담

```
┌──────────────────────────────────────────────────────────────────┐
│ AMatchGameMode (매치 진행, 서버 권한)                            │
│   ↓ EndMatch → MatchOutcome (Win/Lose/Draw) + 양 팀 HP 합        │
└──────────────────────────────────────────────────────────────────┘
                      ↓ 위임 (이미 §2 hook 존재)
┌──────────────────────────────────────────────────────────────────┐
│ UMatchSubsystem::HandleMatchEnded (보상 정산 책임자)             │
│   1. 점수 계산        → §8.3                                     │
│   2. 승점 차등 계산   → §8.4                                     │
│   3. 매치 보상 lookup → §8.5 (MatchRewardTable)                  │
│   4. UPlayerInfoSubsystem.Add*  (Gold/Essence/HeroExp)           │
│   5. USeasonSubsystem.AddRankPoint                               │
└──────────────────────────────────────────────────────────────────┘
              ↓ 위임                       ↓ 위임
┌─────────────────────────┐  ┌─────────────────────────────────────┐
│ UPlayerInfoSubsystem    │  │ USeasonSubsystem (신규)             │
│   AddGold(int32)        │  │   GetCurrentSeasonId() → int32      │
│   AddEssence(int32)     │  │   AddRankPoint(int32 Delta)         │
│   AddHeroExp(...)       │  │   GetCurrentRankPoint() → int32     │
│                         │  │   RequestSeasonEndReward()  // v2   │
└─────────────────────────┘  └─────────────────────────────────────┘
                                ↓ stub: TODO v2 백엔드 API call
                              [서버 권한: SeasonRewardTable lookup]
```

**경계 명확화**:
- `UMatchSubsystem`: 매치-범위 책임 (한 매치 점수/보상 계산 → 다른 Subsystem 위임)
- `USeasonSubsystem`: 시즌-범위 책임 (시즌 ID / 시작일 / 종료일 / RankPoint 누적)
- `UPlayerInfoSubsystem`: 플레이어 영구 데이터 (Gold / Essence / HeroExp 누적)
- **서버 권한 영역** (v2): 시즌 종료 시 SeasonRewardTable lookup + 보상 일괄 지급. v1엔 stub TODO 마커만.

## 8.3 점수 계산 — 매치 종료 시 1회 합산

```cpp
// UMatchSubsystem::HandleMatchEnded 안
struct FMatchScoreResult
{
    float TeamAScore;             // Σ(Hero.CurrentHP for Hero in TeamA at MatchEnd)
    float TeamBScore;             // Σ(Hero.CurrentHP for Hero in TeamB at MatchEnd)
    float Diff;                   // MyScore - EnemyScore (Outcome 결정 시 sign)
    float MaxPossibleScore;       // Σ(Hero.MaxHP for Hero in MyTeam) -- 승점 비율 계산 정규화
    EMatchOutcome Outcome;        // Win / Lose / Draw
    bool  bMyTeamFullyWiped;      // 아군 전부 !IsAlive() -- Wipe Bonus 판정 (§8.4)
    bool  bEnemyTeamFullyWiped;   // 적 전부 !IsAlive() -- Wipe Bonus 판정 (§8.4)
};

FMatchScoreResult ComputeMatchScore(const FMatchContext& Ctx, AMatchGameMode* GameMode)
{
    FMatchScoreResult Result;
    Result.TeamAScore = 0;
    Result.TeamBScore = 0;
    Result.MaxPossibleScore = 0;
    bool bTeamA_AnyAlive = false;
    bool bTeamB_AnyAlive = false;

    for (AHeroPawn* Pawn : Ctx.TeamA_Pawns)
    {
        if (!IsValid(Pawn) || !IsValid(Pawn->Attributes)) continue;
        Result.TeamAScore       += FMath::Max(0.0f, Pawn->Attributes->GetHealth());
        Result.MaxPossibleScore += Pawn->Attributes->GetMaxHealth();
        if (Pawn->IsAlive()) bTeamA_AnyAlive = true;
    }
    for (AHeroPawn* Pawn : Ctx.TeamB_Pawns)
    {
        if (!IsValid(Pawn) || !IsValid(Pawn->Attributes)) continue;
        Result.TeamBScore += FMath::Max(0.0f, Pawn->Attributes->GetHealth());
        if (Pawn->IsAlive()) bTeamB_AnyAlive = true;
    }

    Result.Diff = Result.TeamAScore - Result.TeamBScore;
    if (FMath::Abs(Result.Diff) < KINDA_SMALL_NUMBER) {
        Result.Outcome = EMatchOutcome::Draw;
    } else {
        Result.Outcome = (Result.Diff > 0) ? EMatchOutcome::Win : EMatchOutcome::Lose;
    }

    // Wipe Bonus 판정 -- IsAlive() 기준 (§2 IsAnyTeamWiped와 동일 정의).
    // MyTeam 관점: 현재 클라이언트가 TeamA라고 가정 (Self-play 환경 / TODO v2 플레이어 팀 식별).
    Result.bMyTeamFullyWiped     = !bTeamA_AnyAlive;
    Result.bEnemyTeamFullyWiped  = !bTeamB_AnyAlive;
    return Result;
}
```

**Note**:
- 사망 영웅 HP는 0 (Health 음수 방지 `Max(0, ...)`). MaxPossibleScore는 **MyTeam만** 합산 (승점 정규화 분모 — 풀 HP 대비 점수 비율). 디자인 §10.1의 `MaxPossibleScore`를 명확히 정의.
- Wipe 판정은 `IsAlive()` 기준 — `IsAnyTeamWiped`와 일관 (§2). HP 0이라도 부활 어빌리티 등으로 살아있을 가능성 v2 고려.
- v1엔 클라이언트의 MyTeam = TeamA hardcoded (Self-play). v2 백엔드 + matchmaking 본격 시 플레이어 팀 식별 별도 (TODO).

## 8.4 승점 차등 — 선형 공식 + Wipe Bonus/Penalty

**전체 공식** (2026-06-16):
```
BaseDelta = sign(Diff) × clamp(|Diff|/MaxScore × MaxRP, MinRP, MaxRP)   // Draw 시 0
WipeBonus = (적 전멸 시 +Bonus) + (아군 전멸 시 -Bonus)                  // ±Bonus, 동귀어진 시 0
RankDelta = BaseDelta + WipeBonus                                        // 최종 clamp 없음
```

```cpp
// UMatchSubsystem 내부 헬퍼
static int32 ComputeRankPointDelta(const FMatchScoreResult& Score, const UGameDataSubsystem* GameData)
{
    // 1. Base delta -- 선형 공식 (디자인 §10.2)
    int32 BaseDelta = 0;
    if (Score.Outcome != EMatchOutcome::Draw)
    {
        const float MaxRP = GameData->GetConstantInt(TEXT("Match_RankPoint_Max"), /*default=*/10);
        const float MinRP = GameData->GetConstantInt(TEXT("Match_RankPoint_Min"), /*default=*/1);
        const float MaxScore  = FMath::Max(Score.MaxPossibleScore, 1.0f);
        const float Ratio     = FMath::Abs(Score.Diff) / MaxScore;          // [0, ~2]
        const float Magnitude = FMath::Clamp(Ratio * MaxRP, MinRP, MaxRP);  // [MinRP, MaxRP]

        const int32 Sign = (Score.Outcome == EMatchOutcome::Win) ? +1 : -1;
        BaseDelta = Sign * FMath::RoundToInt(Magnitude);
    }

    // 2. Wipe Bonus -- 전멸 매치 차별화 (2026-06-16 결정)
    //    적 전멸: +Bonus / 아군 전멸: -Bonus. 동귀어진(양 팀 전멸)은 자연 상쇄 = 0.
    const int32 Bonus = GameData->GetConstantInt(TEXT("Match_RankPoint_FullWipeBonus"), /*default=*/2);
    int32 WipeBonus = 0;
    if (Score.bEnemyTeamFullyWiped) WipeBonus += Bonus;   // 내가 적을 전멸시킴
    if (Score.bMyTeamFullyWiped)    WipeBonus -= Bonus;   // 적이 나를 전멸시킴

    return BaseDelta + WipeBonus;   // 최종 clamp 없음 (Bonus는 kicker — Max ±12 가능)
}
```

**`FMatchScoreResult` 확장 필드** (§8.3 struct 갱신 필요):
- `bool bMyTeamFullyWiped` — 모든 아군 영웅 `!IsAlive()`
- `bool bEnemyTeamFullyWiped` — 모든 적 영웅 `!IsAlive()`
- 판정 기준: `IsAlive()` (이미 `IsAnyTeamWiped` 로직 사용 중. §2.x EndMatch 흐름과 일관성)

**잠정값**:
- `Match_RankPoint_Max = 10` (base 곡선 최대)
- `Match_RankPoint_Min = 1` (base 곡선 최소 — 근소승/패)
- `Match_RankPoint_FullWipeBonus = 2` (전멸 보너스/페널티, 단일 키)

**산출값 예시**:
| 시나리오 | BaseDelta | WipeBonus | RankDelta |
|---|---|---|---|
| 전멸승 (적 전멸, 아군 풀 HP) | +10 | +2 | **+12** |
| 전멸패 (아군 전멸, 적 풀 HP) | -10 | -2 | **-12** |
| 박빙 승리 + 적 전멸 (아군도 거의 사망) | +1 ~ +3 | +2 | **+3 ~ +5** |
| 박빙 승리 (적 생존) | +1 | 0 | **+1** |
| 동귀어진 (양 팀 전멸, Draw) | 0 | +2 - 2 = 0 | **0** |
| 무승부 (양 팀 동일 HP, 생존) | 0 | 0 | **0** |

**v2 백로그**: sigmoid / 지수 곡선 도입은 PvP 밸런스 검증 후 (§8.14).

## 8.5 매치 보상 — `MatchRewardTable.csv` 신규

**csv 컬럼**:

```csv
---,PvPMode,MatchOutcome,GoldReward,EssenceReward,HeroExpReward,Notes
SyncWin,Sync,Win,200,20,100,동기 PvP 승리 (보상 우위)
SyncLose,Sync,Lose,50,5,30,동기 PvP 패배
SyncDraw,Sync,Draw,100,10,50,동기 PvP 무승부
AsyncWin,Async,Win,100,10,50,비동기 PvP 승리
AsyncLose,Async,Lose,25,3,15,비동기 PvP 패배
AsyncDraw,Async,Draw,50,5,25,비동기 PvP 무승부
```

**USTRUCT**:

```cpp
USTRUCT(BlueprintType)
struct FANTASYMANAGER_API FMatchRewardData : public FTableRowBase
{
    GENERATED_BODY()

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="MatchReward")
    EMatchPvPMode PvPMode = EMatchPvPMode::Sync;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="MatchReward")
    EMatchOutcome MatchOutcome = EMatchOutcome::Win;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="MatchReward")
    int32 GoldReward = 0;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="MatchReward")
    int32 EssenceReward = 0;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="MatchReward")
    int32 HeroExpReward = 0;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="MatchReward")
    FString Notes;
};
```

**Lookup 헬퍼** (`UGameDataSubsystem`):

```cpp
const FMatchRewardData* FindMatchReward(EMatchPvPMode Mode, EMatchOutcome Outcome) const
{
    if (!IsValid(MatchRewardTable)) return nullptr;

    // RowName 규약: PvPMode + Outcome (예: "SyncWin", "AsyncLose")
    const FName RowName = MakeRowName(Mode, Outcome);
    return MatchRewardTable->FindRow<FMatchRewardData>(RowName, TEXT("FindMatchReward"));
}
```

**잠정값 근거** (디자인 §10.3 "동기 > 비동기" 차등):
- 동기 승리(200G) > 비동기 승리(100G) — 2배 차이
- 패배도 보상 있음 (좌절 방지) — 승리의 1/4 ~ 1/8

**v2 백로그**: 매치당 경험치 분배 로직 (전체 영웅 균등 vs 활약도 가중), 시즌 도중 보상 보너스 이벤트.

## 8.6 시즌 시스템 v1 stub — `USeasonSubsystem`

**책임** (v1):
- 현재 시즌 ID 보관 (잠정 1)
- 시즌 시작일 / 종료일 stub (v2 백엔드에서 받아옴)
- 매치 종료 시 RankPoint 누적 + **floor 0 적용** (음수 방지)
- **시즌 시작 baseline** (잠정 1000, `Match_RankPoint_StartingValue` ConstantTable 키)
- **SaveGame 영속화** — `FantasyManagerSaveGame` 단일 슬롯 공유 (ADR 2026-05-22, PlayerInfoSubsystem 패턴 미러). SeasonId 비교로 시즌 변경 시 baseline 리셋
- 시즌 종료 보상 요청 stub (v2 서버 API)

```cpp
UCLASS()
class FANTASYMANAGER_API USeasonSubsystem : public UGameInstanceSubsystem
{
    GENERATED_BODY()

public:
    virtual void Initialize(FSubsystemCollectionBase& Collection) override;

    // 시즌 정보 -- v1 stub, v2엔 백엔드 호출
    UFUNCTION(BlueprintPure, Category="Season")
    int32 GetCurrentSeasonId() const { return CurrentSeasonId; }

    UFUNCTION(BlueprintPure, Category="Season")
    FDateTime GetSeasonStartDate() const { return SeasonStartDate; }

    UFUNCTION(BlueprintPure, Category="Season")
    FDateTime GetSeasonEndDate() const { return SeasonEndDate; }

    // RankPoint -- 매치 종료 후 호출 (UMatchSubsystem::HandleMatchEnded)
    UFUNCTION(BlueprintCallable, Category="Season")
    void AddRankPoint(int32 Delta);

    UFUNCTION(BlueprintPure, Category="Season")
    int32 GetCurrentRankPoint() const { return CurrentRankPoint; }

    // 시즌 종료 보상 요청 -- v2 백엔드 API. v1엔 로그 + stub
    UFUNCTION(BlueprintCallable, Category="Season")
    void RequestSeasonEndReward();

    // §8.11 stub broadcast -- AddRankPoint 안에서 호출. UI 리스너 v2부터.
    DECLARE_DYNAMIC_MULTICAST_DELEGATE_OneParam(FOnRankPointChanged, int32, NewRankPoint);
    UPROPERTY(BlueprintAssignable, Category="Season")
    FOnRankPointChanged OnRankPointChanged;

private:
    UPROPERTY(VisibleAnywhere, Category="Season")
    int32 CurrentSeasonId = 1;

    UPROPERTY(VisibleAnywhere, Category="Season")
    FDateTime SeasonStartDate;

    UPROPERTY(VisibleAnywhere, Category="Season")
    FDateTime SeasonEndDate;

    UPROPERTY(VisibleAnywhere, Category="Season")
    int32 CurrentRankPoint = 0;

    /** SaveGame에서 SeasonId/RankPoint 복원. SeasonId 불일치 또는 SaveGame 없을 시 baseline. */
    void LoadFromSaveGame();

    /** 현재 SeasonId + RankPoint를 SaveGame에 저장. AddRankPoint 끝에 자동 호출. */
    void SaveToFile() const;

    /** baseline을 ConstantTable에서 조회 (없으면 1000 fallback). */
    int32 GetStartingRankPointBaseline() const;
};
```

**Initialize**:

```cpp
void USeasonSubsystem::Initialize(FSubsystemCollectionBase& Collection)
{
    Super::Initialize(Collection);

    // 시즌 정보 stub -- 잠정값 (디자인 §10.4 시즌 4주). v2엔 백엔드 응답.
    CurrentSeasonId  = 1;
    SeasonStartDate  = FDateTime::Now();
    SeasonEndDate    = SeasonStartDate + FTimespan::FromDays(28);  // 4주

    // SaveGame 복원 (baseline fallback 포함)
    LoadFromSaveGame();

    // TODO(v2): 백엔드 API call -- 서버가 권한있는 시즌 정보 응답
    //   USeasonHttpClient::RequestSeasonInfo() -> CurrentSeasonId / StartDate / EndDate / 서버 권한 RankPoint
}
```

**AddRankPoint** (floor + 영속화):

```cpp
void USeasonSubsystem::AddRankPoint(int32 Delta)
{
    if (Delta == 0) return;

    const int32 OldValue = CurrentRankPoint;
    CurrentRankPoint = FMath::Max(0, CurrentRankPoint + Delta);   // floor 0

    if (CurrentRankPoint == OldValue) return;  // floor clamped, skip broadcast/save

    UE_LOG(LogSeason, Log,
        TEXT("USeasonSubsystem::AddRankPoint -- SeasonId=%d Delta=%d Total=%d"),
        CurrentSeasonId, Delta, CurrentRankPoint);

    OnRankPointChanged.Broadcast(CurrentRankPoint);
    SaveToFile();

    // TODO(v2): 백엔드 API call -- 서버 권한 RankPoint 동기화
    //   USeasonHttpClient::SubmitMatchResult(MatchId, Delta) -> 서버 검증 후 응답
}
```

**LoadFromSaveGame + SaveToFile** (PlayerInfoSubsystem 패턴 미러):

```cpp
void USeasonSubsystem::LoadFromSaveGame()
{
    UFantasyManagerSaveGame* SaveGame = nullptr;
    if (UGameplayStatics::DoesSaveGameExist(SaveSlotName, SaveUserIndex))
    {
        SaveGame = Cast<UFantasyManagerSaveGame>(
            UGameplayStatics::LoadGameFromSlot(SaveSlotName, SaveUserIndex));
    }

    const int32 Baseline = GetStartingRankPointBaseline();

    if (!IsValid(SaveGame) || SaveGame->SeasonId != CurrentSeasonId)
    {
        // SaveGame 없거나 시즌 변경 -> baseline 적용
        CurrentRankPoint = Baseline;
        return;
    }

    CurrentRankPoint = FMath::Max(0, SaveGame->SeasonRankPoint);  // floor 0 보강
}
```

**baseline / 영속화 시나리오**:

| 상황 | 동작 |
|---|---|
| 첫 PIE (SaveGame 없음) | LoadFromSaveGame -> baseline 1000 적용 |
| 매치 패배 Delta=-3 | `Max(0, 1000-3)` = 997 -> SaveToFile |
| 다음 PIE | LoadFromSaveGame -> SeasonId 일치 (1==1) -> RankPoint=997 복원 |
| 시즌 변경 (saved=1, current=2) | mismatch -> baseline 1000 리셋 |
| floor clamped (RankPoint=2, Delta=-5) | `Max(0, -3)` = 0 -> OldValue 동일이면 broadcast/save skip |

**RequestSeasonEndReward** (v1 stub):

```cpp
void USeasonSubsystem::RequestSeasonEndReward()
{
    // TODO(v2): 백엔드 API call -- 서버가 SeasonRewardTable lookup 후 일괄 지급
    //   USeasonHttpClient::RequestSeasonEndReward(SeasonId) -> 서버 응답에 따라 PlayerInfo 갱신
    //   클라이언트는 결과만 받아 UI 표시
    UE_LOG(LogMatch, Warning,
        TEXT("USeasonSubsystem::RequestSeasonEndReward -- v1 stub (v2 백엔드 API call 예정)"));
}
```

## 8.7 보상 지급 흐름 — `HandleMatchEnded` 통합

```cpp
void UMatchSubsystem::HandleMatchEnded(EMatchOutcome InOutcome,
                                       float TeamAHP,
                                       float TeamBHP,
                                       const FMatchContext& Context)
{
    // §2 기존 동작 -- Outcome / HP 누적 / 로비 복귀 OpenLevel
    // §8 신규 -- 점수 → 승점 → 보상 → 갱신

    // 1. 점수 계산 (§8.3) -- 매치 종료 시 1회
    const FMatchScoreResult Score = ComputeMatchScore(Context, /*GameMode*/);

    // 2. 승점 차등 (§8.4)
    UGameDataSubsystem* GameData = GetGameInstance()->GetSubsystem<UGameDataSubsystem>();
    const int32 RankDelta = ComputeRankPointDelta(Score, GameData);

    // 3. 매치 보상 lookup (§8.5)
    const FMatchRewardData* RewardData = GameData->FindMatchReward(/*PvPMode*/ Context.PvPMode, Score.Outcome);
    if (!RewardData)
    {
        UE_LOG(LogMatch, Warning,
            TEXT("UMatchSubsystem::HandleMatchEnded -- MatchReward lookup failed (Mode=%d Outcome=%d). 보상 미지급."),
            static_cast<int32>(Context.PvPMode), static_cast<int32>(Score.Outcome));
        return;
    }

    // 4. PlayerInfo 갱신
    UPlayerInfoSubsystem* PlayerInfo = GetGameInstance()->GetSubsystem<UPlayerInfoSubsystem>();
    PlayerInfo->AddGold(RewardData->GoldReward);
    PlayerInfo->AddEssence(RewardData->EssenceReward);
    PlayerInfo->AddHeroExpForAll(RewardData->HeroExpReward);

    // 5. Season RankPoint 누적
    USeasonSubsystem* Season = GetGameInstance()->GetSubsystem<USeasonSubsystem>();
    Season->AddRankPoint(RankDelta);

    UE_LOG(LogMatch, Log,
        TEXT("UMatchSubsystem::HandleMatchEnded -- Outcome=%d Diff=%.1f RankDelta=%d (Wipe MyTeam=%d EnemyTeam=%d) Gold+%d Essence+%d HeroExp+%d"),
        static_cast<int32>(Score.Outcome), Score.Diff, RankDelta,
        Score.bMyTeamFullyWiped ? 1 : 0, Score.bEnemyTeamFullyWiped ? 1 : 0,
        RewardData->GoldReward, RewardData->EssenceReward, RewardData->HeroExpReward);

    // 메타 OpenLevel은 §2 기존 흐름
}
```

**호출 순서 보장**:
- `AMatchGameMode::EndMatch` → `UMatchSubsystem::HandleMatchEnded` 호출 (§2 hook 이미 존재)
- 호출 시점 = 모든 Pawn이 아직 `TearDownAfterMatch` 전 (Health 어트리뷰트 유효)
- `HandleMatchEnded` 종료 후 GameMode가 `TearDownAfterMatch` 루프 진행 → `OpenLevel(Lobby_Default)`

## 8.8 ConstantTable 키 신규

```csv
# Content/Data/ConstantTable.csv 추가 row
---,Key,IntValue,FloatValue,Notes
Match_RankPoint_Max,Match_RankPoint_Max,10,,승점 차등 base 곡선 최대값 (디자인 §10.2)
Match_RankPoint_Min,Match_RankPoint_Min,1,,승점 차등 base 곡선 최소값 (근소승/패)
Match_RankPoint_FullWipeBonus,Match_RankPoint_FullWipeBonus,2,,전멸 보너스/페널티 (사용자 결정 2026-06-16)
Season_Length_Weeks,Season_Length_Weeks,4,,시즌 길이 (디자인 §10.4 잠정)
```

**v2 백로그**:
- 곡선 형태 키 (`Match_RankPoint_Curve` — 선형/지수/sigmoid switch). v1엔 코드 hardcoded "Linear".
- Wipe Bonus/Penalty 비대칭 분리 (`Bonus` / `Penalty` 별도 키) — 검증 후 결정.

## 8.9 `SeasonRewardTable.csv` — v2 백로그 자리잡기

**v1 미구현**. csv 자리잡기 + USTRUCT만 도입 (서버 권한 보상 증정 시 사용).

**티어 구조** (2026-06-16 사용자 결정 — 9 티어):
- **절대 등수 5단**: 1등 / 2등 / 3등 / Top 10 / Top 50
- **백분율 4단**: 상위 10% / 상위 30% / 상위 50% / 참가상
- **Best Reward 선택 룰** (2026-06-16):
  1. csv 정의 순서대로 평가, **첫 번째 자격 충족 row 1건만 지급** (중복 지급 X)
  2. csv 순서가 우선순위 = 디자이너 책임. **상위 보상은 csv 위쪽에 배치** (T1 → ... → Participate)
  3. 유저 수 적을 때 절대 등수 티어가 자연히 우선 (csv 위쪽 = T1~T50 → 백분율 티어보다 먼저 매칭)

```csv
# Content/Data/SeasonRewardTable.csv (v1 잠정 자리잡기)
---,RankAbsoluteMax,RankPercentTopMax,GoldReward,EssenceReward,PremiumCurrencyReward,Title
T1,1,0,200000,2000,1000,시즌 챔피언
T2,2,0,150000,1500,750,시즌 준우승
T3,3,0,120000,1200,600,시즌 3위
T10,10,0,80000,800,400,Top 10
T50,50,0,40000,400,200,Top 50
Top10p,0,10,30000,300,150,상위 10%
Top30p,0,30,15000,150,75,상위 30%
Top50p,0,50,8000,80,40,상위 50%
TParticipate,0,100,1000,10,0,참가상
```

**컬럼 규약**:
- `RankAbsoluteMax`: 절대 등수 상한. 값 > 0이면 활성 (예: 10 = Rank ≤ 10에 적용). 0 = 미사용.
- `RankPercentTopMax`: 백분율 상위 상한. 값 > 0이면 활성 (예: 10 = Top 10%에 적용). 0 = 미사용.
- **두 컬럼은 mutually exclusive** — 한 row는 둘 중 하나만 활성. `RankAbsoluteMax > 0`인 row가 우선 평가 (구현 디테일은 `QualifiesFor` 참조).
- **csv 순서가 우선순위** — 상위 보상은 위쪽에 배치 (T1 → ... → Participate). 첫 매칭 row 선택 (중복 지급 X).

```cpp
USTRUCT(BlueprintType)
struct FANTASYMANAGER_API FSeasonRewardData : public FTableRowBase
{
    GENERATED_BODY()

    /** 절대 등수 상한. 0 = 미사용, > 0 이면 Rank ≤ RankAbsoluteMax 에 적용 (1, 2, 3, Top 10, Top 50) */
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="SeasonReward")
    int32 RankAbsoluteMax = 0;

    /** 백분율 상위 상한. 0 = 미사용, > 0 이면 Rank/TotalUsers × 100 ≤ RankPercentTopMax 에 적용 */
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="SeasonReward")
    int32 RankPercentTopMax = 0;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="SeasonReward")
    int32 GoldReward = 0;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="SeasonReward")
    int32 EssenceReward = 0;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="SeasonReward")
    int32 PremiumCurrencyReward = 0;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="SeasonReward")
    FString Title;

    /** 이 row가 (Rank, TotalUsers) 조합에 적용되는지 판정 */
    bool QualifiesFor(int32 Rank, int32 TotalUsers) const
    {
        if (Rank <= 0 || TotalUsers <= 0) return false;
        if (RankAbsoluteMax > 0)
        {
            return Rank <= RankAbsoluteMax;
        }
        if (RankPercentTopMax > 0)
        {
            const float Percent = static_cast<float>(Rank) / static_cast<float>(TotalUsers) * 100.0f;
            return Percent <= static_cast<float>(RankPercentTopMax);
        }
        return false;
    }
};
```

**Best Reward 선택 알고리즘** (v2 서버 권한, v1 stub):

csv 정의 순서대로 평가 → 첫 자격 충족 row 반환. csv 순서가 우선순위 (디자이너 책임).

```cpp
// v2 서버에서 동작 (USeasonSubsystem::RequestSeasonEndReward 응답)
const FSeasonRewardData* FindBestSeasonReward(
    const UDataTable* SeasonRewardTable, int32 Rank, int32 TotalUsers)
{
    if (!IsValid(SeasonRewardTable)) return nullptr;

    // GetRowNames()는 csv 정의 순서를 보존 -- DataTable importer가 csv 원본 행 순서로 RowMap 채움.
    // (v2 검증 필요: UE DataTable 내부 TMap 순서 의존 시 OrderedRowNames 별도 보관 필요할 수 있음)
    const TArray<FName> RowNames = SeasonRewardTable->GetRowNames();
    for (const FName& RowName : RowNames)
    {
        const FSeasonRewardData* Row =
            SeasonRewardTable->FindRow<FSeasonRewardData>(RowName, TEXT("FindBestSeasonReward"));
        if (Row && Row->QualifiesFor(Rank, TotalUsers))
        {
            return Row;   // 첫 매칭 row 즉시 반환 (중복 지급 X)
        }
    }
    return nullptr;
}
```

**구현 주의**: UE `UDataTable::GetRowNames()`가 csv 원본 순서를 보존하는지 v2 본격 구현 시 검증. 보존 안 될 경우 `RowMap.GenerateKeyArray()` 대신 csv 임포트 시 별도 `TArray<FName>` 순서 보관 필요.

**선택 룰 시나리오 검증** (csv 첫 매칭):

| TotalUsers | UserRank | 자격 티어 (csv 순) | 첫 매칭 = Best | Notes |
|---|---|---|---|---|
| 100 | 1 | T1 / T10 / T50 / Top10p / Top30p / Top50p / Participate | **T1** (200000G) | csv 첫 row 매칭 |
| 100 | 5 | T10 / T50 / Top10p / Top30p / Top50p / Participate | **T10** (80000G) | T1/T2/T3 skip → T10 매칭 |
| 100 | 50 | T50 / Top50p / Participate | **T50** (40000G) | csv 위쪽 절대 등수 우선 |
| 1000 | 100 | Top10p / Top30p / Top50p / Participate | **Top10p** (30000G) | 절대 등수 X → 백분율 최상위 |
| 50 | 5 | T10 / T50 / Top10p / Top30p / Top50p / Participate | **T10** (80000G) | **유저 수 적을 때 절대 등수 자연 우선 (사용자 의도 핵심)** |
| 5 | 1 | T1 / Participate (5/5=100%) | **T1** (200000G) | 작은 풀에서도 1등 |
| 5 | 5 | T10 / T50 / Participate (5/5=100%) | **T10** (80000G) | Rank=5 ≤ 10이므로 T10 csv 첫 매칭 (작은 풀에서도 절대 등수 우선) |
| 10 | 1 | T1 / T10 / Top10p / Top30p / Top50p / Participate | **T1** (200000G) | 1등 |
| 10 | 5 | T10 / Top50p / Participate | **T10** (80000G) | 5/10=50%라 Top10p/Top30p 매칭 X. T10이 csv 위쪽에서 선택 |

**v1 사용 X**. `USeasonSubsystem::RequestSeasonEndReward`가 v2엔 백엔드에 `(Rank, TotalUsers)` 보내고 서버가 Best Reward lookup 결과 응답. v1엔 stub UE_LOG.

**서버 권한 이유** (v2):
- 클라이언트가 직접 lookup 시 변조 가능 (Gold 키 더 큰 row 조작)
- 서버가 정확한 TotalUsers / Rank 보유 (백엔드 DB)
- SeasonRewardTable.csv는 클라+서버 양쪽 sync 필요 (디자이너 1회 작성 → 양쪽 deploy)

## 8.10 라이프사이클 다이어그램 (Spec Writing Checklist 1)

```
[GameInstance Init]
    ↓
USeasonSubsystem::Initialize
    - CurrentSeasonId=1, StartDate=Now, EndDate=Now+28d, RankPoint=0
    - TODO(v2): 백엔드 응답으로 덮어쓰기

[매치 진행 -- §1~§7]
    ↓
[매치 종료 -- AMatchGameMode::EndMatch]
    ↓ UMatchSubsystem::HandleMatchEnded 호출 (§2 hook)
        1. ComputeMatchScore (Pawn HP 합산)
        2. ComputeRankPointDelta (선형 공식)
        3. GameData->FindMatchReward (PvPMode × Outcome)
        4. PlayerInfo->AddGold/Essence/HeroExp
        5. SeasonSubsystem->AddRankPoint(Delta)
    ↓ AMatchGameMode가 TearDownAfterMatch (모든 Pawn)
    ↓ OpenLevel(Lobby_Default)

[시즌 종료 -- 잠정 28일 후, 또는 v2 백엔드 trigger]
    ↓ (v1 stub) USeasonSubsystem::RequestSeasonEndReward
        - TODO(v2): 백엔드 API call -> SeasonRewardTable lookup -> 보상 일괄 지급
    ↓ 다음 시즌 시작 (CurrentSeasonId++)

[GameInstance Shutdown]
    ↓
USeasonSubsystem::Deinitialize (자동, 별 일 안 함)
```

**World 경계 횡단**:
- `USeasonSubsystem`은 `GameInstanceSubsystem` — `OpenLevel` 거쳐도 보존됨
- `UMatchSubsystem` 역시 GameInstance — 매치 → 로비 복귀 후 정보 유지
- `UPlayerInfoSubsystem` 동일 — Gold/Essence 누적치 보존

## 8.11 이벤트 / 델리게이트 인벤토리 (Spec Writing Checklist 2)

| 이벤트 | 발생 위치 | 청취자 | 의도 |
|---|---|---|---|
| `AMatchGameMode::EndMatch` | 라운드 종료 또는 전멸 | `UMatchSubsystem::HandleMatchEnded` | 보상 정산 시작 trigger |
| `UPlayerInfoSubsystem::OnGoldChanged` (기존) | `AddGold` 호출 시 | UI 갱신 (v2) | 골드 잔액 표시 |
| `UPlayerInfoSubsystem::OnEssenceChanged` (기존) | `AddEssence` 호출 시 | UI 갱신 (v2) | 에센스 잔액 표시 |
| `USeasonSubsystem::OnRankPointChanged` (신규) | `AddRankPoint` 호출 시 | UI 갱신 (v2 — 시즌 화면) | 랭킹 점수 표시 |
| `USeasonSubsystem::OnSeasonEnded` (신규, v2 본격) | 시즌 종료 시점 (v1 X / v2 백엔드 push) | UI (시즌 보상 화면 trigger) | 시즌 보상 일괄 |

**v1 이벤트 미발동 항목**:
- `OnSeasonEnded` — 시즌 종료가 v1엔 시간 기반 stub만 (실제 trigger X)
- `OnRankPointChanged` — UPROPERTY로 정의만, BindUFunction 청취자 v2부터

**모든 호출 경로 동일성 보장**:
- `HandleMatchEnded`는 **항상** 위 5단계 (점수→승점→보상 lookup→PlayerInfo→Season) 순서로 실행
- ForceEndMatch 치트 / 정상 종료 / 전멸 종료 모두 동일 hook 통과

## 8.12 시스템 간 통신 패턴 (Spec Writing Checklist 3)

| 송신 | 수신 | 데이터 | 매커니즘 |
|---|---|---|---|
| `AMatchGameMode::EndMatch` | `UMatchSubsystem::HandleMatchEnded` | `EMatchOutcome` + `TeamAHP` + `TeamBHP` + `FMatchContext&` | 직접 함수 호출 (GameInstance pull). 이미 §2에 hook 존재 |
| `UMatchSubsystem` | `UGameDataSubsystem` | `EMatchPvPMode + EMatchOutcome → FMatchRewardData*` | `GetSubsystem` + `FindMatchReward` lookup |
| `UMatchSubsystem` | `UGameDataSubsystem` | `FName Key → int32` | `GetSubsystem` + `GetConstantInt(Key, Default)` (ConstantTable 키) |
| `UMatchSubsystem` | `UPlayerInfoSubsystem` | `int32 Gold + int32 Essence + int32 HeroExp` | `GetSubsystem` + `Add*` 호출 |
| `UMatchSubsystem` | `USeasonSubsystem` | `int32 RankDelta` | `GetSubsystem` + `AddRankPoint` |
| `USeasonSubsystem` | (v2 백엔드) | `int32 SeasonId` | TODO HTTP API call (v1엔 stub UE_LOG) |
| `USeasonSubsystem` | UI (v2) | `int32 NewRankPoint` | `OnRankPointChanged` 델리게이트 broadcast |

**World 경계 횡단**:
- `HandleMatchEnded`는 `OpenLevel(Lobby_Default)` **이전**에 호출됨 → Pawn / Subsystem 모두 유효
- `OpenLevel` 후 로비 화면에서도 `UPlayerInfoSubsystem`, `USeasonSubsystem` 그대로 유지 (GameInstance 보존)
- 보상 UI 표시는 로비 화면 BeginPlay 시점에서 `UPlayerInfoSubsystem` 폴링 (v2 — 이벤트 기반 갱신)

## 8.13 Mental Simulation (Spec Writing Checklist 4)

**시나리오 1 — 동기 PvP 전멸승**:
```
Player A: TeamAHP=2500 (5명 풀 HP) / TeamBHP=0 (전멸)
1. Diff = +2500, MaxPossibleScore = 2500, Ratio = 1.0
2. BaseDelta = +clamp(1.0 × 10, 1, 10) = +10
3. bEnemyTeamFullyWiped = true -> WipeBonus = +2
4. RankDelta = +10 + 2 = +12
5. FindMatchReward(Sync, Win) -> Gold=200 Essence=20 HeroExp=100
6. PlayerInfo: Gold +200, Essence +20, HeroExp +100 (각 영웅에 분배)
7. Season: RankPoint +12
```

**시나리오 2 — 비동기 PvP 근소패 (전멸 X)**:
```
Defender: TeamAHP=800 (5명 거의 죽음, 살아있긴 함) / TeamBHP=1100
공격자(이 클라이언트)는 비동기 모드로 매치 진행
플레이어 본인은 TeamB (방어자 — 비동기 모드는 공격자 카운터)
Diff for 방어자 = -300
1. Diff = -300, MaxPossibleScore = 2500, Ratio = 0.12
2. BaseDelta = -clamp(0.12 × 10, 1, 10) = -1.2 → round → -1
3. 양 팀 모두 영웅 살아있음 -> WipeBonus = 0
4. RankDelta = -1 + 0 = -1
5. FindMatchReward(Async, Lose) -> Gold=25 Essence=3 HeroExp=15
6. PlayerInfo: 보상 지급 (패배도 약간 보상)
7. Season: RankPoint -1
```

**시나리오 3 — 무승부 (양쪽 HP 동일, 양 팀 살아있음)**:
```
TeamAHP = TeamBHP = 1500
1. Diff = 0 -> Outcome = Draw
2. BaseDelta = 0
3. WipeBonus = 0 (양 팀 살아있음)
4. RankDelta = 0
5. FindMatchReward(Sync, Draw) -> Gold=100 Essence=10 HeroExp=50
6. PlayerInfo: 보상 지급 (Draw도 참가상)
7. Season: RankPoint 변화 X
```

**시나리오 3b — 동귀어진 (양 팀 동시 전멸, Draw)**:
```
TeamAHP = TeamBHP = 0 (이론상 같은 sim tick에 양 팀 마지막 영웅 사망)
1. Diff = 0 -> Outcome = Draw
2. BaseDelta = 0
3. bMyTeamFullyWiped = true (-2) + bEnemyTeamFullyWiped = true (+2) -> WipeBonus = 0
4. RankDelta = 0
5. FindMatchReward(Sync, Draw) -> 무승부 보상
6. Season: RankPoint 변화 X
```

**시나리오 3c — 박빙 승리 + 적 전멸 (아군도 거의 죽음)**:
```
TeamAHP=300 (5명 중 4명 죽고 1명 풀에 가까움) / TeamBHP=0 (전멸)
1. Diff = +300, MaxPossibleScore = 2500, Ratio = 0.12
2. BaseDelta = +clamp(0.12 × 10, 1, 10) = +1.2 → round → +1
3. bEnemyTeamFullyWiped = true (+2), bMyTeamFullyWiped = false -> WipeBonus = +2
4. RankDelta = +1 + 2 = +3
5. 박빙 승리지만 전멸시킨 가치 추가 보상 (디자인 의도)
```

**시나리오 4 — MatchRewardTable lookup 실패 (csv 오타 / 빈 row)**:
```
FindMatchReward(Sync, Win) -> nullptr (PvPMode/Outcome 일치 row 없음)
1. UE_LOG Warning "MatchReward lookup failed"
2. 보상 지급 안 함 (early return)
3. RankPoint 갱신도 안 함 (혹은 갱신만 진행 — 결정 필요)
   → 잠정 결정: 보상 lookup 실패 시 RankPoint도 미갱신 (5단계 일괄 처리)
4. 매치는 정상 종료, 로비 복귀
```

**시나리오 5 — 시즌 종료 시점 도달 (v1)**:
```
SeasonEndDate < FDateTime::Now() 조건 도달
v1엔 자동 trigger 안 함 (백엔드 push 없음)
사용자가 메타에서 "시즌 보상 받기" 버튼 누르면 RequestSeasonEndReward 호출
1. v1 stub -> UE_LOG Warning만
2. TODO(v2): 백엔드 API call -> SeasonRewardTable lookup -> Gold + Premium 일괄 지급
```

## 8.14 Open Questions (Spec Writing Checklist 5)

- [ ] **승점 곡선 sigmoid/지수 도입 시점** — v1 선형 jankness 발견 시 (PvP 매치 데이터 축적 후 검증)
- [ ] **Wipe Bonus/Penalty 비대칭 분리** — v1 단일 키 (`Match_RankPoint_FullWipeBonus = 2`). 운영 데이터로 +/- 비대칭 필요성 검증 시 `Bonus` / `Penalty` 별도 키 마이그레이션
- [ ] **시즌 길이 4주** — 디자인 §10.4 잠정. v2 운영 데이터로 검증
- [ ] **유료 재화 BM** (`PremiumCurrencyReward`) — 시즌 보상 본격화(v2) 시 결정
- [ ] **시즌 종료 자동 trigger** — v1엔 백엔드 미존재라 사용자 수동 트리거 stub. v2엔 백엔드 push or 클라 폴링
- [x] ~~SeasonRewardTable Best Reward 평가 기준~~ — **해결 (2026-06-16)** csv 정의 순서 첫 매칭 row 1건 선택. 디자이너가 csv 순서로 우선순위 표현. Gold 기반 평가 폐기
- [x] ~~SeasonRewardTable RankAbsoluteMax + RankPercentTopMax AND 동작~~ — **해결 (2026-06-16)** 한 row가 두 컬럼 동시 활성하지 않음 (mutually exclusive). 중복 지급 X (csv 순서로 첫 매칭만 선택)
- [ ] **HeroExp 분배 로직** — 전체 영웅 균등 vs 활약도 가중. v1엔 균등 (단순). v2 백로그
- [ ] **MatchRewardTable lookup 실패 시 정책** — 보상 0 + RankPoint도 0 (잠정 채택). 또는 RankPoint만 처리?
- [ ] **무승부 보상 비율** — 현재 승리의 절반 잠정. 실제 무승부 빈도 검증 후 조정
- [ ] **연승/연패 보너스** — 디자인 §10 미언급. v2/v3+ 후보 (시즌 시스템 정교화)
- [ ] **시즌 도중 RankPoint 페널티 (탈주/도배 방지)** — 비동기 PvP "공격자 카운터 시간 제한" Open Q와 연결. v2 운영 시점

## 8.15 v2 백로그 (구체 항목)

> 본 spec 마지막 v2 백로그 섹션에 추가될 항목 — 발견성 유지.

| 확장 | 무엇 | 도입 시점 |
|---|---|---|
| **백엔드 매치 결과 검증** | 클라 시뮬 결과를 서버가 동일 seed로 재시뮬 후 RankPoint 갱신 권한 가짐 | v2 (matchmaking 서버 본격) |
| **백엔드 시즌 보상 일괄 지급** | `RequestSeasonEndReward` 실제 동작 — 서버가 SeasonRewardTable lookup + 일괄 지급 | v2 |
| **OnSeasonEnded broadcast** | 시즌 종료 푸시 → 시즌 보상 UI trigger | v2 |
| **MatchRewardTable 차등 확장** | 라운드 수 / 경기 길이 / 영웅 손실 등 차등 컬럼 추가 | v2 (튜닝 단계) |
| **유료 재화 (PremiumCurrency)** | 시즌 보상 + 매치 보상 추가 통화 | v2 (BM 도입) |
| **연승/연패 보너스** | streak 보상/페널티 | v3+ |
| **시즌 페널티 (탈주)** | 비동기 공격자 미응답 시 RankPoint 차감 | v2 |
| **HeroExp 활약도 가중** | 매치 중 데미지/킬/생존 시간 기반 분배 | v2 |
| **시즌 도중 보너스 이벤트** | 특정 기간 보상 ×2 등 운영 이벤트 | v3+ |

---

# §9. csv 라인업 + GameData 카탈로그

> 프로젝트 전체 csv 카탈로그 + 작성/임포트/로딩/lookup 규약 메타 가이드.
> 디자이너가 신규 csv 추가 시 따라야 할 컨벤션 + 기존 csv 마이그레이션 plan.

## 9.1 목적 + 결정 사항

**목적**:
- 프로젝트 모든 csv를 한 곳에 카탈로그화 → 신규 csv 추가 시 일관성 확보
- RowName / USTRUCT 명명 / 컬럼 / 파일명 / 임포트 워크플로우 컨벤션 정의
- 디자이너 작업 흐름 명시 (csv 편집 → reimport → PIE 검증)

**핵심 결정 (2026-06-17)**:

| 항목 | 결정 | 근거 |
|---|---|---|
| 파일명 표기 | **PascalCase 통일** (`CharacterTable.csv`) | 기존 9/11이 이미 PascalCase. 일관성. |
| 컬럼명 표기 | **PascalCase** (`BaseAttackRange`) | UE C++ 컨벤션과 일치 |
| Base 접두사 | **필요한 경우만** (`BaseHP` = 인스턴스 누적 전 원본값) | ConditionTable 같은 메타 컬럼은 Base 없음 |
| RowName 기본 | **int32** (1, 2, 3, ...) | 디자이너가 자동 증가 ID로 추가, 중간 빈 숫자 허용 (1,2,3,4,5,10,11,12,100,101,102 같은 카테고리 구분) |
| RowName 예외 | **ConstantTable만 FName** (`Match_RankPoint_Max`) | 키 자체가 의미 (`FConstantKeys` namespace 활용). int32 변환 시 lookup 헬퍼 추가 부담 큼 |
| Generic 이름 회피 | **Hero/Tactic 등 도메인 접두** (`HeroClassTable`, `TacticActionTable`, `TacticConditionTable`) | `UClass` 같은 UE 핵심 타입과 충돌 회피 |
| 다국어 | **v1 한국어 hardcoded. v3+ Hybrid (csv source + StringTable .uasset auto-gen)** | csv 친숙 + UE 표준 양쪽 잡음. v3+ 출시 검토 시점 결정 |
| 에디터 reimport | **v1: 수동 (Content Browser → Reimport 버튼). v2+: Source Path 자동 / Python script 백로그** | v1 단순, v2 디자이너 친화성 ↑ |
| 공유 SaveGame 슬롯 | **`FantasyManagerSlot0` 단일 슬롯** (PlayerInfo + Season 공유) | ADR 2026-05-22 단일 슬롯 패턴 |

## 9.2 csv 카탈로그 (11개 테이블)

> 도메인별 그룹화. RowName 컬럼은 본 결정 후 (= 신규 convention) 기준.
> "현재 RowName" 컬럼은 마이그레이션 전 상태 — §9.11 Migration Plan 참조.

### Genetics 도메인

| csv 파일 | USTRUCT | RowName | 책임 | 신규 명? |
|---|---|---|---|---|
| `CharacterTable.csv` | `FCharacterData` | int32 (CharacterId) | 영웅 캐릭터 정의 (HP/Atk/Def/Spd + ClassId 등) | 그대로 |
| `PersonalityDominanceTable.csv` | `FPersonalityAlleleData` | int32 (AlleleId) | 성격 alleles dominance | `personality_dominance.csv` → PascalCase |
| `SkillBasicDominanceTable.csv` | `FSkillBasicAlleleData` | int32 (AlleleId) | 기본 스킬 alleles dominance | `skill_basic_dominance.csv` → PascalCase |

### Combat 도메인

| csv 파일 | USTRUCT | RowName | 책임 | 신규 명? |
|---|---|---|---|---|
| `HeroClassTable.csv` | `FHeroClassData` | int32 (RowId, ClassId 컬럼 별도) | 5 클래스 정의 (AttackRange / EvadeChance / Crit) | `ClassTable` / `FClassData` → 이름 변경 |
| `TacticConditionTable.csv` | `FTacticConditionData` | int32 (ConditionId) | 작전 조건 (HP/거리/적 클래스 등) | `ConditionTable` / `FConditionData` → 이름 변경 |
| `TacticActionTable.csv` | `FTacticActionData` | int32 (ActionId) | 작전 액션 (BasicAttack / Skill / Move) | `ActionTable` / `FActionData` → 이름 변경 |
| `DefaultTacticTable.csv` | `FDefaultTacticData` | int32 (RowId) | 클래스별 기본 작전 슬롯 | RowName int32 마이그레이션 |
| `DefaultHeroRoleTable.csv` | `FDefaultHeroRoleData` | int32 (RowId) | 클래스 → 3축 Role 매핑 | RowName int32 마이그레이션 |
| `MatchRewardTable.csv` | `FMatchRewardData` | int32 (RowId) | PvPMode × Outcome 보상 | RowName int32 마이그레이션 |
| `SeasonRewardTable.csv` | `FSeasonRewardData` | int32 (RowId) | 시즌 랭킹 보상 (v1 자리잡기) | RowName int32 마이그레이션 |

### Global 도메인

| csv 파일 | USTRUCT | RowName | 책임 | 신규 명? |
|---|---|---|---|---|
| `ConstantTable.csv` | `FConstantData` | **FName (Key)** | 전역 상수 키-값 저장 (Breeding/Player/Match/Season 등) | **그대로 (FName RowName 유지 — 예외)** |

## 9.3 로딩 흐름

```
[GameInstance 시작]
    ↓
UGameDataSubsystem::Initialize
    ↓
LoadAllTables:
    1. LoadObject<UDataTable>(Path) for each csv asset path
    2. StructToTable.Add(FXxxData::StaticStruct(), TableAsset) -- 11개 등록
    3. (선택) ConstantTable Key → RowName 캐시 빌드 (FName 그대로라 캐시 X)
    ↓
조회: GameData->GetRowByName<FXxxData>(RowName) -> const FXxxData*
```

**디폴트 자산 경로 컨벤션**:
```cpp
// GameDataSubsystem.h - UPROPERTY 디폴트
UPROPERTY(EditDefaultsOnly, Category="GameData")
TObjectPtr<UDataTable> HeroClassTable = LoadObject<UDataTable>(
    nullptr, TEXT("/Game/Data/HeroClassTable.HeroClassTable"));
```

→ 모든 csv는 `/Game/Data/{TableName}.{TableName}` 경로. 디자이너 이동/이름 변경 시 코드와 함께.

## 9.4 RowName 규약

### int32 (디폴트)

**언제**: 디자이너가 자동 증가 ID로 row 추가 + 키 자체가 의미를 가지지 않을 때.

**csv 예시**:
```csv
---,DisplayName,...
1,첫 row,...
2,두번째 row,...
10,범주 변경 (10단위 점프 OK),...
11,범주 내 두번째,...
100,다른 범주 (100단위),...
```

**번호 정책**:
- 순차 증가 (1, 2, 3, ...) — 일반적
- 중간 빈 숫자 허용 (1, 2, 3, 5, 6 — 4 삭제 OK)
- 카테고리 구분 (1~9 = 카테고리 A, 10~19 = 카테고리 B, 100~ = 특수 등) — 디자이너 정의

**Lookup 코드 패턴**:
```cpp
// 컬럼 기반 lookup (예: ClassId="Warrior" 검색)
const FHeroClassData* FindByClassId(FName ClassId) const
{
    if (!IsValid(HeroClassTable)) return nullptr;
    TArray<FName> RowNames = HeroClassTable->GetRowNames();
    for (const FName& RowName : RowNames) {
        const FHeroClassData* Row = HeroClassTable->FindRow<FHeroClassData>(RowName, TEXT("FindByClassId"));
        if (Row && Row->ClassId == ClassId) return Row;
    }
    return nullptr;
}
```

→ Linear scan. v1엔 csv row 수 (≤100) 작아서 부담 X. v2 100+ row 시 캐시 헬퍼 검토.

### FName (예외: ConstantTable)

**왜 예외인가**: ConstantTable의 RowName 자체가 키 의미 (`Match_RankPoint_Max`). int32로 가면 `FConstantKeys::MatchRankPointMax` namespace의 의미가 사라지고 매번 별도 lookup 캐시 필요. 디자이너가 의미 외워야 함.

**예시**:
```csv
---,IntValue,FloatValue,StringValue
Breeding_Gold_Cost,1000,0,
Match_RankPoint_Max,10,0,
...
```

```cpp
namespace FConstantKeys {
    inline const FName MatchRankPointMax = TEXT("Match_RankPoint_Max");
    ...
}

// Lookup
const FConstantData* Row = GameData->GetRowByName<FConstantData>(FConstantKeys::MatchRankPointMax);
int64 MaxRP = Row ? Row->IntValue : 10;
```

→ 단일 FName lookup. 캐시 불필요.

## 9.5 USTRUCT 작성 컨벤션

```cpp
// {Domain}{Concept}Data.h
#pragma once
#include "CoreMinimal.h"
#include "Engine/DataTable.h"
#include "{Domain}/{Concept}Enums.h"   // 필요한 enum 도메인 헤더
#include "{Concept}Data.generated.h"

USTRUCT(BlueprintType)
struct FANTASYMANAGER_API F{Concept}Data : public FTableRowBase
{
    GENERATED_BODY()

    /** 의미 설명 (csv 컬럼명과 1:1) */
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="{Domain}")
    EXxxEnum Field1 = EXxxEnum::Default;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="{Domain}")
    int32 IntField = 0;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="{Domain}")
    FString TextField;

    /** (선택) 인라인 헬퍼 — 자주 쓰는 derived 값 */
    bool IsXxx() const { return IntField > 0; }
};
```

**컨벤션 체크리스트**:
- ✅ `FTableRowBase` 상속
- ✅ `USTRUCT(BlueprintType)` (csv import + BP 노출)
- ✅ `FANTASYMANAGER_API` (모듈 외부 접근 가능)
- ✅ 모든 `UPROPERTY`에 `Category=` 명시 (UHT WarningsAsErrors 회피)
- ✅ `EditAnywhere` 또는 `EditDefaultsOnly` + `BlueprintReadOnly` (디자이너 편집 + 코드 읽기)
- ✅ 디폴트값 명시 (`= 0`, `= EXxxEnum::Default`)
- ✅ 도메인 enum은 별도 헤더 (`PlayerEnums.h` / `CombatEnums.h` 등 — CLAUDE.md 룰)

## 9.6 csv 작성 규약

### 표준 헤더 형식

모든 csv는 `---,` UE 표준 헤더로 시작:

```csv
---,Col1,Col2,Col3,...
{RowName},val1,val2,val3,...
```

- `---` 첫 컬럼은 UE DataTable importer가 RowName으로 해석
- 한국어 컬럼명 X (영문 PascalCase)
- 빈 컬럼은 `,,` (예: `Notes` 컬럼 비우면 `,,` — `,"",`도 OK)

### 잠정값 / TODO 마커

csv에서 디자이너 결정 대기 값은:

```csv
---,DisplayName,BaseAttackRange,Notes
Warrior,전사,200.0,잠정 — v2 밸런싱
Rogue,도적,150.0,잠정 — v2
```

또는 컬럼명에 `_Tentative` 접두 (드물게):

```csv
---,DisplayName,BaseAttackRange_Tentative,...
```

→ 일반적으로 **Notes 컬럼에 "잠정"** 명시. 별도 컬럼은 csv 복잡도만 ↑.

### 빈 값 / NULL 처리

- 숫자 컬럼: 빈 값 = 0 (UE importer 디폴트). 명시적으로 0 권장.
- 문자열 컬럼: 빈 값 = `""` (빈 FString). 디폴트 처리는 코드 측 (`if (Str.IsEmpty()) ...`).
- Enum 컬럼: 빈 값 = 첫 enum value (default). 명시적으로 enum 이름 권장.

### 가독성

- 행 정렬 권장 (각 컬럼 자릿수 맞춤) — Excel/sheets에서 자동
- 그룹별 빈 줄 분리는 안 됨 (UE importer가 빈 줄을 row 종료로 해석할 수 있음)
- 주석 X (csv 표준에 주석 없음. 메모는 Notes 컬럼 또는 별도 docs)

## 9.7 에디터 임포트 워크플로우 (v1 매뉴얼)

**csv → DataTable .uasset 생성 (최초 1회)**:

1. 에디터 Content Browser → `Content/Data/` 폴더 우클릭
2. Import → 해당 csv 파일 선택
3. Import Settings:
   - **Row Struct**: 해당 USTRUCT (예: `FHeroClassData`)
   - **Import Type**: Data Table
   - **Show Import Dialog**: 체크 (오류 시 알림)
4. Import → `.uasset` 생성 (`/Game/Data/HeroClassTable.uasset`)
5. 자산 저장 (Save All 또는 Ctrl+S)
6. **`GameDataSubsystem.h` UPROPERTY 디폴트에 경로 추가**:
   ```cpp
   UPROPERTY(EditDefaultsOnly, Category="GameData")
   TObjectPtr<UDataTable> HeroClassTable;  // 디폴트 경로 설정
   ```

**csv 수정 후 Reimport (반복)**:

1. VS Code/Excel/sheets로 `Content/Data/HeroClassTable.csv` 편집
2. 에디터 Content Browser → `HeroClassTable.uasset` 더블클릭 → DataTable 에디터 열림
3. **Reimport 버튼** 클릭 (위쪽 toolbar) → csv 재로드
4. Save All
5. PIE Stop → Play → 변경 확인

**TODO(v2)**: Source Path 등록 + 자동 reimport on save (Editor Preferences → Source Control → Auto Reimport). 디자이너 단순화.
**TODO(v3+)**: Python script 일괄 reimport (build step / CI 친화).

## 9.8 ConstantTable 키 카탈로그

> `FConstantKeys` namespace (`Public/Data/ConstantKeys.h`)에 정의된 모든 키 목록.
> 사용 시 `FConstantKeys::XxxKey` 참조 — 문자열 typo 회피.

```cpp
namespace FConstantKeys {
    // Breeding (genetics §5)
    inline const FName BreedingGoldCost      = TEXT("Breeding_Gold_Cost");
    inline const FName BreedingEssenceCost   = TEXT("Breeding_Essence_Cost");
    inline const FName BreedingEssenceType   = TEXT("Breeding_Essence_Type");
    inline const FName BreedingTime1GSeconds = TEXT("Breeding_Time_1G_Seconds");
    inline const FName BreedingTime2GSeconds = TEXT("Breeding_Time_2G_Seconds");
    inline const FName BreedingTime3GSeconds = TEXT("Breeding_Time_3G_Seconds");
    inline const FName BreedingSlotCount     = TEXT("Breeding_Slot_Count");

    // Player (player_info §5)
    inline const FName PlayerInitialGold     = TEXT("Player_Initial_Gold");
    inline const FName PlayerInitialEssence  = TEXT("Player_Initial_Essence");

    // Match (combat §8)
    inline const FName MatchRankPointMax           = TEXT("Match_RankPoint_Max");
    inline const FName MatchRankPointMin           = TEXT("Match_RankPoint_Min");
    inline const FName MatchRankPointFullWipeBonus = TEXT("Match_RankPoint_FullWipeBonus");
    inline const FName MatchRankPointStartingValue = TEXT("Match_RankPoint_StartingValue");

    // Season (combat §8)
    inline const FName SeasonLengthWeeks     = TEXT("Season_Length_Weeks");
}
```

**키 명명 규약**: `{Domain}_{Concept}_{Detail}` (`PascalCase_PascalCase_PascalCase`). underscore 구분.

**신규 키 추가 시**:
1. `ConstantKeys.h` namespace에 `inline const FName` 추가
2. `ConstantTable.csv`에 row 추가 (RowName = TEXT 문자열 그대로)
3. 코드에서 `GameData->GetRowByName<FConstantData>(FConstantKeys::NewKey)` 사용

## 9.9 공유 SaveGame 슬롯 패턴

> ADR 2026-05-22 — 단일 SaveGame 슬롯. 도메인별 분리하지 않음.

```cpp
// FantasyManagerSaveGame.h - 모든 도메인이 한 슬롯 공유
UCLASS()
class FANTASYMANAGER_API UFantasyManagerSaveGame : public USaveGame
{
    GENERATED_BODY()

public:
    // Player domain
    UPROPERTY() FGuid UserId;
    UPROPERTY() FString Nickname;
    UPROPERTY() int64 Gold;
    UPROPERTY() TMap<EHeritageEssenceType, int32> HeritageEssences;

    // Heroes domain (genetics)
    UPROPERTY() TArray<FHeroInfoSave> Heroes;
    UPROPERTY() TArray<FBreedingSlotSave> BreedingSlots;

    // Season domain (combat §8)
    UPROPERTY(SaveGame) int32 SeasonId = 0;
    UPROPERTY(SaveGame) int32 SeasonRankPoint = 0;
};
```

**슬롯 정보**:
- Slot name: `FantasyManagerSlot0` (단일)
- User index: 0
- 저장 시점: 각 Subsystem이 도메인 필드 변경 시 자체적으로 `SaveToFile` 호출 (LoadGame → 필드 갱신 → SaveGame)
- 충돌 처리: 마지막 호출이 이김 (race condition은 v1 단일 thread라 X)

## 9.10 디자이너 작업 흐름

**시나리오: 신규 영웅 추가 (CharacterTable)**:

1. **csv 편집** — `Content/Data/CharacterTable.csv` open
   - 다음 RowName (마지막 + 1 또는 카테고리 정책에 따라)
   - 컬럼 채우기 (Notes에 "잠정" 명시)
2. **에디터 reimport** — Content Browser → `CharacterTable.uasset` 더블클릭 → Reimport
3. **DataTable 확인** — 에디터에서 새 row 표시되는지 확인 (오류 시 빨간 표시)
4. **PIE 검증** — Play → 매칭 stub → 새 영웅 spawn 확인 (CharacterId로 참조)
5. **Save All** — 자산 저장 (`.uasset` 변경 반영)
6. **git 커밋** — csv + uasset 둘 다 (`Content/Data/CharacterTable.csv` + `Content/Data/CharacterTable.uasset`). uasset은 binary라 LFS 추적 권장 (`.gitattributes`).

**시나리오: 기존 csv 컬럼 추가**:

1. csv에 컬럼 추가 (헤더 + 모든 row에 값)
2. USTRUCT에 `UPROPERTY` 추가 (헤더 컬럼명과 정확히 일치)
3. **빌드 + 에디터 재시작 필요** (UHT 재실행)
4. csv reimport
5. PIE 검증

## 9.11 Migration Plan (현재 → convention) — 다음 세션

> v1 spec convention 적용. 현재 코드와 csv의 불일치 정리.
> 이 마이그레이션은 별도 세션에서 ue-cpp-implementer 위임 예정.

### 마이그레이션 작업 목록

#### A. 파일명 PascalCase 통일 (2개)
- [ ] `personality_dominance.csv` → `PersonalityDominanceTable.csv`
- [ ] `skill_basic_dominance.csv` → `SkillBasicDominanceTable.csv`
- [ ] 에디터에서 `.uasset` 자산명도 함께 변경
- [ ] `GameDataSubsystem.cpp` 디폴트 경로 갱신

#### B. csv/USTRUCT 이름 변경 (3개)
- [ ] `ClassTable` → `HeroClassTable`, `FClassData` → `FHeroClassData`
- [ ] `ActionTable` → `TacticActionTable`, `FActionData` → `FTacticActionData`
- [ ] `ConditionTable` → `TacticConditionTable`, `FConditionData` → `FTacticConditionData`
- [ ] 모든 include / 참조 코드 갱신 (수십 군데)

#### C. RowName int32 마이그레이션 (5개)
- [ ] `HeroClassTable` (전 ClassTable) — RowName "Warrior"/"Rogue"/... → 1/2/3/4/5. ClassId 컬럼 별도 (이미 존재)
- [ ] `DefaultHeroRoleTable` — RowName 동일하게 변경. **ClassId 컬럼 중복 해소!**
- [ ] `MatchRewardTable` — RowName "SyncWin"/... → 1/2/3/4/5/6. PvPMode + Outcome 컬럼 기반 lookup으로 변경
- [ ] `SeasonRewardTable` — RowName "T1"/"Top10p" → 1/2/.../9. csv 순서 first-match 그대로
- [ ] `DefaultTacticTable` — RowName "Warrior_0"/... → 1/2/... ClassId + SlotIndex 컬럼 기반 lookup
- [ ] **ConstantTable은 예외 — FName RowName 유지**

#### D. 코드 변경
- [ ] `MakeRowName` 헬퍼 함수 제거 (MatchRewardTable / DefaultTacticTable)
- [ ] 컬럼 기반 linear scan lookup 헬퍼 작성 (`FindByClassId`, `FindMatchReward`, `FindByClassAndSlot` 등)
- [ ] 모든 호출처 갱신

#### E. 검증
- [ ] 빌드 통과
- [ ] 단위 테스트 통과 (RankPointCompute / SeasonRewardLookup 등)
- [ ] PIE 검증 (5 vs 5 매치 → 보상 정상 지급 → RankPoint 영속화)
- [ ] Automation 테스트 전체 통과

### 마이그레이션 위험

- USTRUCT 이름 변경 시 기존 `.uasset` 데이터 호환성 깨질 수 있음 — 에디터 재임포트 필요
- RowName 변경 시 디자이너 csv 파일 데이터 손실 X (RowName만 int로 바뀜)
- Cooked / packaged build엔 영향 X (개발 환경만)

## 9.12 Open Questions

- [ ] **다국어 도입 시점** — v3+ 해외 출시 검토. Hybrid 패턴 (csv source + StringTable .uasset auto-gen via Python script)
- [ ] **Source Path 자동 reimport** — v2 디자이너 워크플로우 개선. 잘못된 row 입력 silent 처리 위험 vs 단순화 ↑
- [ ] **csv 검증 도구** — row 누락 / 잘못된 enum / 잘못된 참조 ID 등 검증. v2 build step에 통합 검토
- [ ] **csv row 수 한도** — v1엔 ≤100. v2 100+ 시 linear scan → TMap 캐시 마이그레이션 시점 정의
- [ ] **카테고리 ID 정책** — 1~9 = A, 10~19 = B 같은 묵시 정책 명문화 (도메인별 정의)
- [ ] **csv 빈 row / 주석 처리** — UE importer 행동 검증 (실험적 결과 명세)

## 9.13 v2 / v3+ 백로그 (구체 항목)

| 확장 | 무엇 | 도입 시점 |
|---|---|---|
| **Source Path 자동 reimport** | DataTable 자산 설정 → Source Path 등록 + Editor Preferences 활성 | v2 (디자이너 워크플로우 개선) |
| **Python script 일괄 reimport** | 모든 DataTable csv를 한 번에 reimport (build/CI 친화) | v3+ |
| **csv 검증 commandlet** | 빌드 전 csv 무결성 검사 (row 누락, 잘못된 enum, 잘못된 참조 ID 검증) | v2 (디자이너 실수 차단) |
| **다국어 Hybrid** | csv source of truth + StringTable .uasset auto-gen (Python script) + FText runtime culture swap | v3+ (해외 출시 검토 시점) |
| **Localization Dashboard 통합** | UE 표준 Localization Dashboard로 진행도 추적 + 번역자 워크플로우 (.po/.mo export/import) | v3+ |
| **csv row 캐시 헬퍼** | 100+ row 도달 시 linear scan → `TMap<Key, RowName>` 캐시 startup 1회 빌드 | v2 (성능 임계 도달 시) |
| **HotReload csv** | runtime에 csv 변경 감지 + DataTable 갱신 (디자이너 실시간 튜닝) | v3+ |
| **백엔드 csv 다운로드** | 클라이언트 시작 시 백엔드에서 최신 csv 받아 갱신 (밸런스 핫픽스) | v2 (운영 단계) |
| **카테고리 ID 정책 명문화** | 1~9 / 10~19 / 100~ 같은 카테고리 구분 도메인별 명시 | v2 (csv 규모 ↑ 시) |

---

# v2 확장 여지 (백로그)

> v1엔 도입 안 함. v2 작업 시작 시점 또는 도입 트리거 발생 시 검토.
> 도메인 spec(§1~§9) 안에서 결정된 v2 사항을 여기에 모음 — 발견성 우선.
> 명세 본문에서는 "spec 마지막 백로그 참조" 한 줄로 가리킴.

## 자산 preload — `UAssetPreloadSubsystem` (§2.8)

영웅 종류가 수백 종 + DLC 누적 + 모바일 저사양 디바이스 지원 시점에 도입 검토:

| 확장 | 무엇 | 도입 트리거 |
|---|---|---|
| `GroupTag` 매개변수 | `RequestPreload(Paths, GroupTag, ...)` + `ReleaseGroup(GroupTag)` 추가. 매치/컬렉션/가챠 단위로 자산 분류 | 영웅 종류 200+ 또는 OOM 보고 발생 |
| LRU 자동 정리 | 사용 빈도 낮은 자산 자동 해제 (마지막 사용 시각 기반) | 메모리 사용량 ≥ 80% RAM |
| 메모리 임계 추적 | `GetUsedMemory()` + 임계 도달 시 자동 `ReleaseAll` fallback | 모바일 저사양(RAM 2-3GB) 디바이스 지원 |
| 점진적 로딩 | 영웅 컬렉션 첫 진입 시 화면에 보이는 영웅 먼저, 스크롤 시 추가 | 영웅 수 500+ |
| 자산 우선순위 | 메시 먼저, 사운드/이펙트 나중에 (`FStreamableManager` priority 활용) | 매치 시작 응답 시간 단축 필요 |
| 자산 그룹 사전 정의 | enum 또는 `FGameplayTag`로 정형화 (`Common`/`Match`/`Collection`/`Gacha`/`UI`) | GroupTag 패턴 안정화 후 |

→ v1 인터페이스(`RequestPreload` / `PreloadHeroes`)가 v2 확장에 자연스러움 (GroupTag는 매개변수 default 값으로 추가, 기존 호출 측 변경 없음).

## 시뮬레이션 — `UCombatSubsystem` (§3)

자동전투 시뮬의 v2 확장 항목:

| 확장 | 무엇 | 도입 트리거 |
|---|---|---|
| ~~**🔴 Fixed-timestep 시뮬 loop (결정성 위반 fix)**~~ **gross 해결 (2026-07-06)** | ~~2026-07-03 관찰: 1x → Round 1 wipe로 종료 / 4x → wipe 못 만들어 Round 2 진행~~. **원인 재진단 (오진 정정)**: 백로그가 지목한 "raw delta / 이동 discretization"은 오진 — `SimulateTick`엔 이미 fixed sub-tick 누적 loop이 있고 `MovePawnTowards`도 `SimTickInterval` 고정값 사용. **진짜 원인**은 GAS `CooldownGE(HasDuration 1.0s)`의 잔여 지속시간을 ASC가 월드 시간(엔진 DeltaTime, 배속 미반영)으로 감소시키는데 이동/AI는 매치시간(배속×) 기준이라 두 시간축이 어긋난 것. 배속↑ → 매치시간 대비 공격 빈도↓ → 라운드당 누적 데미지↓ → wipe 실패. **해결**: BasicAttack 쿨다운을 `AHeroPawn` sim-tick 구동(`StartBasicAttackCooldown`/`TickCooldowns`, `State.OnCooldown` Loose 태그)으로 전환. GE는 `GE_Cooldown_BasicAttack` 미사용 보존. ADR 2026-07-06. **향후 duration 기반 전투 GE(DoT/버프/디버프)도 동일하게 sim-tick 구동 필수**. PIE 검증(2026-07-06): 라운드 넘어감/결과 등급 갈림 해소 확인. **단 완전 bit-identical은 아님** — 아래 '라운드종료 체크 fixed-timestep 편입' 행 참조 | ~~v2 최우선~~ **v1 gross 완료** |
| **라운드종료/wipe 체크 fixed-timestep 편입 (완전 bit-identical)** | 쿨다운 시계 불일치는 v1 해결(위 행)됐으나, 라운드 종료/wipe 판정이 여전히 프레임 단위(`AMatchGameMode::Tick`에서 매 frame 체크)라 배속·프레임레이트에 따라 wipe 감지 시점이 sub-tick 단위로 미세하게 어긋남 + `DeltaSeconds×SpeedMultiplier` float 누적 오차로 라운드 경계 근처 sim-tick 수 ±1. PIE에서 1x/4x 결과가 등급(승패)은 같아도 bit-identical은 아님(2026-07-06 관찰). 해결: 라운드 종료/wipe 체크를 sim-tick 누적 루프 안으로 넣어 프레임 독립화 + 매치시간 누적을 정수 tick 카운트 기반으로. | **v2** (서버 재시뮬 bit-identical 전제) |
| **NavMesh + AI Pathfinding (v2 인프라)** | 단순 직선 이동 → NavMesh 기반 경로. 매치 맵 기본 지형 (장애물 몇 개). 결정성 검증 위해 path 좌표를 서버 재시뮬 입력에 포함. **2026-06-08 사용자 결정 — v2 (게임 정체성 측면, 출시 후 추가 시 game feel 본질적 변화 위험)** | **v2** (첫 출시) |
| **지형 다양성 확장 (v3+)** | 높이 차이 (마법사 언덕 위), 시야 차단 (벽 뒤 안전), 좁은 통로 (Guardian 차단 의미 ↑), 매치 맵 다양화 (3~5개) | **v3+** (운영 확장) |
| **영웅 간 충돌 검사** | sphere collision으로 영웅끼리 통과 안 함 | 자동전투 시각적 자연스러움 향상 필요 시점 |
| **GameplayEffectExecutionCalculation** | UE 표준 데미지 계산 패턴 도입. 우리 `ComputeAttackResult`를 GE Execution Calc로 통합 | GAS 도입 안정화 + 서버 검증 패턴 호환 검증 후 |
| **GE Periodic 자동 vs 우리 누적기 통합** | 도트 timing을 GE 자동 Period에 위임 가능? 결정성 검증 필요 | 서버 검증 패턴 결정 + GE 결정성 검증 후 |
| **자가 부활 버프** | 영웅 자신이 사망 시 자동 부활하는 특수 어빌리티 (1회 한정 등) | Skill 시스템 (§5+) 도입 후 |
| **시뮬 틱 가변** | 모바일 저사양 디바이스 (RAM 2-3GB) 지원 시 20Hz 다운, 고사양 30Hz/60Hz 유지 | 모바일 디바이스 부하 측정 + 저사양 지원 시점 |
| **AHeroPawn 동시 매치 지원** | `UCombatSubsystem` 누적기 위치를 `AMatchGameMode` 또는 `TMap<MatchId, FSimState>`로 이전 | v2 데디서버에서 한 프로세스 여러 매치 호스팅 필요 시점 |

→ v1 결정성 RNG 기반 (`FCombatRng` 단일 진실 원천) 패턴이 모든 v2 확장의 전제. ADR 2026-05-27 그대로 유지.

## 클래스 시스템 — `FClassData` / `ClassTable.csv` (§7)

| 확장 | 무엇 | 도입 트리거 |
|---|---|---|
| 승급 시스템 활성화 | `BaseClassId` / `TierLevel` 컬럼 활용 — 2차 / 3차 승급 클래스 (Champion / Warlord / Assassin 등). 승급 조건 (레벨 / 아이템 / 퀘스트) | 메타 게임 시스템 확장 시점 (디자인 §9.2~§9.3) |
| 미스율 + 회피율 합산 | 공격자 정확도 (HitChance) + 방어자 회피 (EvadeChance) 둘 다 도입. 합산 확률 `HitChance × (1 - EvadeChance)` | 자동전투 행동 다양성 부족 시점 |
| 클래스별 데미지 분산 (Variance) | 현재 모든 클래스 ±10%. Mage = ±20% (마법 불안정) / Healer = ±5% (안정) 등 차별화 | 플레이테스트 후 클래스 game feel 강화 필요 시점 |
| ClassTable GameplayTag 컬럼 | 현재 `GetClassTagForId` 하드코딩. ClassTable에 `GameplayTag FName` 컬럼 추가 — 데이터 주도 매핑 | 클래스 추가 빈도 증가 시점 |

## BehaviorEvaluator — `FBehaviorEvaluator` (§4)

MVP (v1) → v2 진화 항목:

| 확장 | 무엇 | 도입 시점 |
|---|---|---|
| **State Tree 도입** | UE 5 State Tree로 영웅 AI 흐름 제어. Schema/Task/Condition/Evaluator 노드. MVP 코드 80~90% 재사용 (utility 계산 함수는 Task/Evaluator 본문에서 호출). **사용자 결정 2026-06-08 — 디자인 §8.2 v2** | **v2** |
| **영웅 역할별 다른 State Tree 자산** | Guardian.uasset / Stalker.uasset / Sage.uasset 등. 디자이너 비주얼 편집. AI 교체 = 자산 교체 | **v2** |
| **인자 강도 utility 통합** | Slot.UtilityScore에 발현 인자 강도 반영. 공식 `utility *= 1 + count × α` (디자인 §8.2) | **v3+** |
| **Behavior Tree 추가** | State Tree로 표현 어려운 복잡 의사결정 (다단계 시퀀스, 메모리 기반) — 디자인 §8.3 | **v3+ 옵션** |

→ MVP utility 계산 함수는 순수 함수로 박힘 — v2 마이그레이션 친화.

## 영웅 작전 평가 — `FConditionEvaluator` / `FActionExecutor` (§5)

| 확장 | 무엇 | 도입 시점 |
|---|---|---|
| **적 수 조건 (EnemyCount)** | 시야 내 적 N명 이상/이하 조건. ConditionTable에 `EConditionCategory::EnemyCount` row 추가 | **v2** (전술 깊이 부족 시점) |
| **적 클래스 조건 (EnemyClass)** | 특정 클래스(Warrior/Mage 등) 적 있을 때 조건. `ConditionParam` = ClassId hash 또는 enum 변환 | **v2** (역할 카운터 플레이 도입 시) |
| **`PriorityTargetClass` TargetSelector** | `ETargetSelector::PriorityTargetClass` — 특정 클래스 우선 타게팅 (`ActionParam` = 우선시할 ClassId). 예: Mage가 Healer 우선 (heal 차단), Warrior가 Mage 우선 (캐스터 카운터). "같은 클래스만" 지정 X — 임의 지정 | **v2** (역할 카운터 플레이) |
| **스킬 사용 액션 (Skill)** | 기본 스킬 (Genetic 발현) + 장비 스킬. `EActionCategory::Skill` + ActionTable.AbilityTag = `Combat.Ability.Skill.{Name}`. `UCombatSubsystem::ExecuteAction`에 ActionId→AbilitySpecHandle 매핑 | **v2** (스킬 어빌리티 자산 박은 후) |
| **명시적 후퇴 액션 (Retreat)** | `EActionCategory::Retreat` — HP 위험 시 N미터 후퇴 (이동 명령). 기본 AI(§3.5)와 동선 충돌 해결 필요 | **v2** |
| **AllAlly / AllEnemy 평가** | Comparator 적용 방식 정의 (평균/최저/최고/모두-AND/임의-OR). `ResolveTacticTarget` 확장 | **v2** |
| **`ActionParam` 활용** | v1 unused 자리잡기 → v2 UI 작전 편집 도입 시 TargetSelector overrides | **v2** (UI 도입 후) |
| **UI 작전 편집** | 디자인 §6.4. 영웅 상세 → 작전 탭, 슬롯 8개 드래그/드롭, 작전 프리셋 저장/불러오기 | **v2** |
| **`FCombatPreset` 작전 프리셋** | 팀 지침 + 영웅 역할 + 영웅 작전 묶음. 매치 전 빠른 전환 | **v2** |
| **GetDefaultTacticsForClass 캐시** | startup 시 `TMap<FName, TArray<const FDefaultTacticData*>>` 구축. 매치당 5번 호출이 100+ 영웅일 때 부하 | **v2** (영웅 수 100+ 또는 csv row 200+) |
| **FormationSubsystem 작전 책임 이전** | `AHeroPawn::InitializeForMatch::LoadDefaultTactics` → `FormationSubsystem`이 SaveGame per-hero overrides + DefaultTacticTable fallback 결합 | **v2** (UI 작전 편집 + SaveGame 도입 시) |

## 영웅 역할 — `FHeroRoleEvaluator` (§6)

| 확장 | 무엇 | 도입 시점 |
|---|---|---|
| **HeroRoleTable.csv 신규 — Role 이름 매핑** | 100 조합에 판타지 이름 부여 (Bulwark / Vanguard / Skirmisher 등). UI에서 3축 선택 시 자동 표시 | **v2** (UI 도입과 함께) |
| **매니저 UI — 영웅별 Role 선택** | 매치 전 / 라운드 사이 영웅별 3축 변경 | **v2** |
| **영웅별 SaveGame Role overrides** | DefaultHeroRoleTable fallback + SaveGame per-hero 우선 | **v2** (UI 도입과 함께) |
| **HighestThreat 본격 정의** | 적 영웅 위협도 점수 (Atk × HP × Threat coefficient). v1엔 Healer > Mage hardcoded | **v2** |
| **Flank 측면 좌표 본격** | v1 단순 (Target.Right × 300cm) → NavMesh + 측면 슬롯 시스템 | **v2** (NavMesh와 함께) |
| **Reaction timeout ConstantTable 마이그레이션** | 5초 잠정값 → ConstantTable 키 (`Combat_Reaction_TimeoutSeconds`) | **v2** |
| **HoldLine 동적 StartPos** | 매치 중 매니저 UI에서 라인 위치 변경 (라운드 사이) | **v2** |
| **TeamInstruction 재도입 — 매치 모드** | 매니저가 매치 전 박는 팀 모드 (AllOut Offense / Defensive / Balanced 등). 매치 전체 일률 영향. `FTeamInstructionEvaluator::GetMultiplier` 본격 | **v2** |
| **TeamInstruction — 페이즈 시스템** | 라운드별 utility 자동 변화 (라운드 1 = 정찰 / 2~3 = 공세 / HP < 30% = 마무리). 디자인 §7.2 "전투 자세" | **v2** |
| **TeamInstruction — 진형 밀도** | Compact / Spread. 아군 간 거리 유지 — 위치 영역, 지형 다양성 결합 | **v3+** |
| **TeamInstruction — 교전 거리** | Melee / Mixed / Ranged. 영웅 사거리 활용 — 위치 영역 | **v3+** |
| **Reaction 다중 발동 + 우선순위** | 영웅이 여러 Reaction 동시 보유 (Protector + Avenger 등). trigger 우선순위 정의 필요 | **v2** |
| **위기 대응 트리거 (자기 HP)** | 자기 HP < 30% 시 자동 후퇴 등. 현재는 영웅 작전 슬롯(§5)이 담당 — Reaction과 분리 유지 | **v3+** (별도 시스템) |
| **영웅 시너지 효과 (Role 조합 보너스)** | 2 Protector = 라인 견고 / 3 Assistant = focus fire 강화 등 덱 빌딩 시너지 | **v3+** |

## (§8~§9 작성 시 추가)
