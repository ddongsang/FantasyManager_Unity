# 유전 시스템 구현 명세

> ⚠️ **SUPERSEDED (UE 시절 명세)** — Unity 재구현은 §1(영웅 데이터 모델)을 `docs/specs/hero-data-model.md`로, §2~§4(교배/발현/dominance 데이터)를 `docs/specs/genetics-breeding.md`로 이관했다. §5(자원/쿨다운/슬롯)는 9단계(획득 시스템) 소관. 이 문서는 UE(USTRUCT/UCLASS/Subsystem) 구현 청사진의 참조로만 남긴다 (migration §7 7단계, 2026-09-29). 알고리즘 정답지는 `docs/specs/_archive/genetics-§1-§5-implemented.md`.

> 디자인 문서: `docs/design/02-systems/genetics.md`
> 작성: 2026-05-18 / **수정: 2026-05-19 (ADR 2026-05-19 데이터 표현 규약 반영)**
> 깊이: 의사코드 수준 (UE/C++ 관용구는 구현자가 결정)

## 명세 구조

- **§1. 영웅 데이터 모델** — USTRUCT/UCLASS 정의, 직렬화, 기본 함수 ✅
- **§2. 교배 로직** (BreedChild, MergePools) — 미작성
- **§3. 발현 로직** (ExpressFromPool, 가중 추첨, 시드 RNG) — 미작성
- **§4. CSV / DataTable** (CharacterTable, AlleleTable 로드, 잠정 라인업) — 미작성
- **§5. 자원/쿨다운 통합** (UHeroInfo ↔ 자원 시스템) — 미작성

## 명명 규칙 (ADR 2026-05-19)

- **`Data` 접미사 = 기획 테이블 struct** (예: `FCharacterData`)
- **`Info` 접미사 = 런타임 인스턴스** (예: `UHeroInfo`)
- **기획 테이블 참조 ID = `int32`** (CharacterId, AlleleId, EquipmentId, SkillId 등)
- **런타임 인스턴스 ID = `FGuid`** (HeroId, OwnerPlayerId — 서버 발급)

---

# §1. 영웅 데이터 모델

## 1.1 파일/폴더 구조

```
Source/FantasyManager/
  Public/
    Genetics/
      AllelePool.h         — FAllelePool
      ParentSnapshot.h     — FParentSnapshot
      HeroGeneticInfo.h    — FHeroGeneticInfo
    Hero/
      HeroInfo.h           — UHeroInfo
      HeroPawn.h           — AHeroPawn (자리잡기만)
    Equipment/
      EquipmentSlot.h      — FEquipmentSlot, EEquipmentSlotType
  Private/
    Genetics/, Hero/, Equipment/ — 동일하게 미러링 (헤더-only USTRUCT는 .cpp 불필요)
```

## 1.2 로그 카테고리

**`Public/FantasyManagerLog.h`** (별도 헤더)에 선언:
```cpp
DECLARE_LOG_CATEGORY_EXTERN(LogGenetics, Log, All);
DECLARE_LOG_CATEGORY_EXTERN(LogHero, Log, All);
```
- 모듈 루트의 `FantasyManager.h`에 두지 않음 — UE include path에 자동 추가되지 않아 Private 하위 cpp에서 못 찾음
- LogTemp 금지 (CLAUDE.md 규칙)
- 정의는 `FantasyManager.cpp`에 `DEFINE_LOG_CATEGORY(LogGenetics)` / `DEFINE_LOG_CATEGORY(LogHero)`
- Private cpp에서 `#include "FantasyManagerLog.h"`

## 1.3 모듈 의존성 (`FantasyManager.Build.cs`)

```csharp
PublicDependencyModuleNames.AddRange(new string[] {
    "Core", "CoreUObject", "Engine",
    "Json", "JsonUtilities",   // JSON 직렬화 (비동기 PvP)
});
// Net 모듈은 동기 PvP 작업 단계에 추가
```

→ `.Build.cs` 변경 시 사용자 확인 후 진행 + VS 프로젝트 파일 재생성 안내 (CLAUDE.md 규칙)

---

## 1.4 `FEquipmentSlot` + `EEquipmentSlotType`

`EquipmentSlot.h`:

```cpp
UENUM(BlueprintType)
enum class EEquipmentSlotType : uint8
{
    Weapon      UMETA(DisplayName="무기"),
    Armor       UMETA(DisplayName="갑옷"),
    Accessory   UMETA(DisplayName="악세서리")
};

USTRUCT(BlueprintType)
struct FANTASYMANAGER_API FEquipmentSlot
{
    GENERATED_BODY()

    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Equipment")
    EEquipmentSlotType SlotType = EEquipmentSlotType::Weapon;

    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Equipment")
    int32 EquipmentId = 0;       // EquipmentTable.csv ID. 0 = 빈 슬롯

    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Equipment")
    TArray<int32> GrantedSkillIds;   // SkillTable.csv ID 목록

    bool IsEmpty() const { return EquipmentId == 0; }
};
```

> 장비 시스템 본격 디자인은 `docs/design/02-systems/equipment.md` — v1엔 슬롯/장착 구조만.

---

## 1.5 `FAllelePool`

`AllelePool.h`:

```cpp
USTRUCT(BlueprintType)
struct FANTASYMANAGER_API FAllelePool
{
    GENERATED_BODY()

    /** AlleleId → 개수 */
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics")
    TMap<int32, int32> Alleles;

    // === 기본 ===
    bool IsEmpty() const;
    int32 TotalCount() const;                       // 모든 개수 합
    int32 GetCount(int32 AlleleId) const;           // 없으면 0
    int32 UniqueAlleleCount() const;                // 종류 수 (TMap 사이즈)

    // === 조작 ===
    void AddAllele(int32 AlleleId, int32 Count = 1);
    void Clear();

    // === 결합 (교배 — §2에서 사용) ===
    static FAllelePool Merge(const FAllelePool& A, const FAllelePool& B);

    // === 동등성 / 디버그 ===
    bool operator==(const FAllelePool& Other) const;
    FString ToDebugString() const;                  // "{1:2, 4:1}" 식
};
```

**의사코드**:
```
TotalCount():
    sum = 0
    for (id, count) in Alleles:
        sum += count
    return sum

GetCount(id):
    return Alleles.Contains(id) ? Alleles[id] : 0

AddAllele(id, count):
    Alleles.FindOrAdd(id) += count

Merge(A, B):
    result = A
    for (id, count) in B.Alleles:
        result.AddAllele(id, count)
    return result
```

---

## 1.6 `FParentSnapshot`

`ParentSnapshot.h`:

```cpp
USTRUCT(BlueprintType)
struct FANTASYMANAGER_API FParentSnapshot
{
    GENERATED_BODY()

    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics")
    int32 CharacterId = 0;          // CharacterTable.csv ID — 외형/스탯/기본 이름 lookup

    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics")
    int32 ExpressedPersonality = 0;

    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics")
    int32 ExpressedBasicSkill = 0;

    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics")
    int32 Generation = 0;

    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics")
    int32 PersonalityPoolSize = 0;

    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics")
    int32 BasicSkillPoolSize = 0;

    /** CharacterId == 0 이면 1세대 영웅의 빈 부모 자리 */
    bool IsEmpty() const { return CharacterId == 0; }
    bool IsValid() const { return !IsEmpty(); }
    bool operator==(const FParentSnapshot& Other) const;
    FString ToDebugString() const;
};
```

> 1세대 영웅의 `Parent1`, `Parent2`는 기본값(빈 스냅샷). `IsEmpty()` true.

---

## 1.7 `FHeroGeneticInfo`

`HeroGeneticInfo.h`:

```cpp
USTRUCT(BlueprintType)
struct FANTASYMANAGER_API FHeroGeneticInfo
{
    GENERATED_BODY()

    // === 외형/스탯 묶음 (CharacterTable lookup) ===
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics")
    int32 CharacterId = 0;

    // === 출생 시 1회 결정된 발현형 ===
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics")
    int32 ExpressedPersonality = 0;

    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics")
    int32 ExpressedBasicSkill = 0;

    // === 인자 풀 (다음 세대 전달용) ===
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics")
    FAllelePool PersonalityPool;

    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics")
    FAllelePool BasicSkillPool;

    // === 가계 정보 ===
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics")
    int32 Generation = 1;       // 1 = 가챠/영입, 최대 4 (디자인 결정)

    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics")
    FParentSnapshot Parent1;

    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics")
    FParentSnapshot Parent2;

    // === 결정성 / 검증 ===
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics")
    int32 BirthSeed = 0;

    // === 함수 ===
    bool IsFirstGen() const { return Generation == 1; }
    bool CanBecomeParent() const { return Generation < 4; }   // N=4 상한
    bool IsValid() const;                                     // 필수 필드 확인
    bool operator==(const FHeroGeneticInfo& Other) const;
    FString ToDebugString() const;
};
```

**의사코드**:
```
IsValid():
    if CharacterId == 0: return false
    if ExpressedPersonality == 0 or ExpressedBasicSkill == 0: return false
    if Generation < 1 or Generation > 4: return false
    if Generation == 1:
        if not Parent1.IsEmpty() or not Parent2.IsEmpty(): return false
    else:
        if not Parent1.IsValid() or not Parent2.IsValid(): return false
    return true
```

---

## 1.8 `UHeroInfo`

`HeroInfo.h`:

```cpp
UCLASS(BlueprintType)
class FANTASYMANAGER_API UHeroInfo : public UObject
{
    GENERATED_BODY()

public:
    // === 식별 ===
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Hero")
    FGuid HeroId;

    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Hero")
    FGuid OwnerPlayerId;

    /** 사용자 지정 이름. 비어있으면 CharacterTable의 기본 이름 사용 */
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Hero")
    FString DisplayName;

    // === 유전 정보 ===
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics")
    FHeroGeneticInfo Genetic;

    // === 진행 상태 ===
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Hero")
    int32 Level = 1;

    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Hero")
    int32 Experience = 0;

    // === 장비 ===
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Equipment")
    TArray<FEquipmentSlot> Equipment;

    // === 교배 쿨다운 (서버 시각 기준) ===
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics")
    FDateTime BreedCooldownEndsAt;

    // === 함수 ===
    /** 1세대 영웅 초기화 (가챠/영입 직후) */
    void InitializeFirstGen(
        const FGuid& InHeroId,
        const FGuid& InOwnerPlayerId,
        int32 InCharacterId,
        int32 InitialPersonality,    // 호출자가 CharacterTable에서 미리 읽어와 전달
        int32 InitialBasicSkill);

    /** 쿨다운 상태 확인 (Now는 서버 시각이어야 함) */
    UFUNCTION(BlueprintPure, Category="Genetics")
    bool IsBreedReady(const FDateTime& ServerNow) const;

    /** 쿨다운 시작 (잠정: 8시간 = 28800초) */
    void StartBreedCooldown(const FDateTime& ServerNow, int32 Seconds = 28800);

    /** 부모로 사용 가능? (쿨다운 + 세대 상한) */
    bool CanBecomeParent(const FDateTime& ServerNow) const;

    // === 직렬화 ===
    /** JSON 변환 (비동기 PvP HTTP 페이로드) */
    FString ToJsonString() const;
    static UHeroInfo* FromJsonString(const FString& Json, UObject* Outer);

    // === 검증 / 디버그 ===
    bool IsValid() const;            // Genetic.IsValid() + HeroId.IsValid() 등
    FString ToDebugString() const;
};
```

**의사코드**:
```
InitializeFirstGen(id, owner, characterId, personality, skill):
    HeroId = id
    OwnerPlayerId = owner
    DisplayName = ""    // 빈 문자열 → CharacterTable 기본 이름 사용
    Genetic.CharacterId = characterId
    Genetic.ExpressedPersonality = personality
    Genetic.ExpressedBasicSkill = skill
    Genetic.PersonalityPool.AddAllele(personality, 2)  // 동형접합
    Genetic.BasicSkillPool.AddAllele(skill, 2)
    Genetic.Generation = 1
    Genetic.Parent1 = FParentSnapshot{} // 빈
    Genetic.Parent2 = FParentSnapshot{}
    Genetic.BirthSeed = 0  // 1세대는 외부 시드 없음
    BreedCooldownEndsAt = FDateTime{0}

IsBreedReady(serverNow):
    return serverNow >= BreedCooldownEndsAt

CanBecomeParent(serverNow):
    return IsBreedReady(serverNow) and Genetic.CanBecomeParent()
```

> `Equipment`, `Level`, `Experience`는 v1엔 데이터 모델만 정의. 실제 적용 로직은 후속 시스템.

---

## 1.9 `AHeroPawn` (자리잡기만)

`HeroPawn.h`:

```cpp
UCLASS()
class FANTASYMANAGER_API AHeroPawn : public APawn
{
    GENERATED_BODY()

public:
    AHeroPawn();   // PrimaryActorTick.bCanEverTick = false; (CLAUDE.md 규칙)

    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Hero")
    TObjectPtr<UHeroInfo> SourceInfo;

    /** 매치 시작 시 호출, UHeroInfo에서 매치용 상태 초기화 */
    void BindHeroInfo(UHeroInfo* InInfo);
};
```

> 매치 중 상태(HP, 위치, 전투 컴포넌트 등)는 자동전투 시스템 단계에 본격 추가.

---

## 1.10 직렬화 — JSON

**전략**: UE의 `FJsonObjectConverter`를 사용. USTRUCT 자동 변환.

`HeroInfo.cpp` 예시:
```cpp
FString UHeroInfo::ToJsonString() const
{
    // UHeroInfo 자체 또는 내용을 묶은 임시 struct로 직렬화
    // FJsonObjectConverter::UObjectToJsonObjectString 등 활용
    // 구체 선택은 구현자가 결정
}
```

**제약**:
- `TMap<int32, int32>` 직렬화 지원 확인 필요
- 지원 안 되면 `TArray<FAlleleEntry>{int32 Id, int32 Count}` 식 fallback 구조 도입

**JSON 라운드트립 테스트**: 작성 후 단위 테스트로 검증 (§1.13 참조).

## 1.11 직렬화 — UE Net (동기 PvP, 후속 단계)

- `UHeroInfo`에 `bReplicates = true` + `GetLifetimeReplicatedProps` 구현
- USTRUCT는 기본 NetSerialize 지원
- **이번 단계엔 구현 안 함**. 자리만 남기고 동기 PvP 작업 단계에 추가

## 1.12 검증 함수 정리

| 함수 | 책임 |
|---|---|
| `FHeroGeneticInfo::IsValid()` | 필수 필드, 세대-부모 일관성 |
| `UHeroInfo::IsValid()` | HeroId 유효성 + Genetic.IsValid() |
| `FAllelePool::Merge()` | 결과 풀이 양친의 합인지 (호출자가 확인) |

**런타임 사용**: 교배/발현 진입 시점에 호출. 실패 시 LogGenetics에 Warning + 작업 거부.

## 1.13 단위 테스트 (권장)

UE Automation Framework로 작성:

```
TEST: FAllelePool_Merge_CombinesCorrectly
    A = {1:2}                     // 인자ID 1을 2개 보유
    B = {1:1, 4:2}                // 인자ID 1을 1개, 4를 2개
    result = Merge(A, B)
    expect result.GetCount(1) == 3
    expect result.GetCount(4) == 2
    expect result.TotalCount() == 5

TEST: UHeroInfo_FirstGen_Initialization
    hero = NewObject<UHeroInfo>
    hero->InitializeFirstGen(heroId, ownerId, 1 /*characterId*/, 1 /*personality*/, 1 /*skill*/)
    expect hero->Genetic.IsFirstGen()
    expect hero->Genetic.CharacterId == 1
    expect hero->Genetic.PersonalityPool.GetCount(1) == 2
    expect hero->Genetic.BasicSkillPool.GetCount(1) == 2
    expect hero->Genetic.Parent1.IsEmpty()
    expect hero->IsBreedReady(FDateTime::UtcNow())

TEST: UHeroInfo_BreedCooldown_BlocksUntilElapsed
    hero->StartBreedCooldown(serverNow, 100)
    expect !hero->IsBreedReady(serverNow)
    expect !hero->IsBreedReady(serverNow + 50초)
    expect hero->IsBreedReady(serverNow + 100초)

TEST: UHeroInfo_Json_Roundtrip
    original = make 1G hero with known fields
    json = original->ToJsonString()
    decoded = UHeroInfo::FromJsonString(json, transient)
    expect decoded->Genetic == original->Genetic
    expect decoded->DisplayName == original->DisplayName
```

> 첫 구현 단계에 단위 테스트 부담스러우면 라운드트립 1개만이라도. §3 발현 로직 단계에서는 결정성 검증이 필수.

## 1.14 구현 순서 권장

1. `FantasyManager.Build.cs` — Json, JsonUtilities 추가 (사용자 확인 후)
2. 로그 카테고리 선언 (LogGenetics, LogHero)
3. `EEquipmentSlotType`, `FEquipmentSlot`
4. `FAllelePool`
5. `FParentSnapshot`
6. `FHeroGeneticInfo`
7. `UHeroInfo` (직렬화/쿨다운/검증)
8. `AHeroPawn` (자리잡기)
9. `.uproject` 모듈 카테고리 정리 (필요 시)
10. 빌드 + 에디터 재시작 (CLAUDE.md 규칙)
11. (선택) 단위 테스트 1~2개

## 1.15 미결정 / 명세 작성 중 발견

- **JSON 직렬화 시 `TMap<int32, int32>` 처리**: UE5 표준 지원 여부 확인 후 구현자가 결정 (fallback 구조 도입 가능)
- **`HeroId` 발급**: 서버 발급 (Server-Authoritative ADR). 1세대 영웅 생성 시점에 함께
- **`OwnerPlayerId` 발급**: 플레이어 가입 시 서버 발급한 FGuid
- **`CharacterId == 0`은 invalid 의미** (기획 테이블 ID는 1부터 시작 가정)

---

# §2. 교배 로직

> 작성: 2026-05-20. ADR 2026-05-20 "MVP 클라 단일 머신, 서버 마인드셋" 적용.
> §3 ExpressFromPool은 placeholder (시그니처만, 더미 구현 허용).
> 자원 차감 / 쿨다운 시작은 §5 책임 — `BreedChild`는 자식 생성만.

## 2.1 `UGeneticsSubsystem`

서버 권한 로직을 담는 컨테이너. MVP 단계엔 클라이언트의 `UGameInstanceSubsystem`으로 구현. **정적 데이터(테이블)는 보유하지 않음** — 모두 `UGameDataSubsystem`에서 참조 (ADR 2026-05-20).

```cpp
// Source/FantasyManager/Public/Genetics/GeneticsSubsystem.h
UCLASS()
class FANTASYMANAGER_API UGeneticsSubsystem : public UGameInstanceSubsystem
{
    GENERATED_BODY()

public:
    // === 교배 (§2) ===
    /**
     * 부모 둘로 자식 영웅 생성 (서버 권한 로직).
     * 입력 검증 실패 시 nullptr 반환 + LogGenetics Warning.
     * 부모 쿨다운 시작/자원 차감은 호출자 책임 (§5).
     *
     * @param RequestingPlayerId  요청 플레이어 ID. 양친 모두 이 플레이어 소유여야 함
     * @param Parent1, Parent2    부모 영웅 (둘 다 IsValid + CanBecomeParent)
     * @param Seed                결정성 RNG 시드 (호출자가 발급, 자식 BirthSeed에 박힘)
     * @param ServerNow           서버 UTC 시각 (쿨다운 판정용)
     * @param ChildOuter          자식 UObject의 Outer. 보통 GameInstance 또는 PlayerState
     */
    UHeroInfo* BreedChild(
        const FGuid& RequestingPlayerId,
        const UHeroInfo* Parent1,
        const UHeroInfo* Parent2,
        int32 Seed,
        const FDateTime& ServerNow,
        UObject* ChildOuter);

    // === 발현 (§3 — placeholder) ===
    int32 ExpressFromPool(
        const FAllelePool& Pool,
        const UDataTable* DominanceTable,
        FRandomStream& Rng);
};
```

**정적 데이터 접근**: 발현 가중 추첨에 필요한 dominance 테이블은 `UGameDataSubsystem`에서 참조 — `UGeneticsSubsystem`은 직접 보유하지 않음.

```cpp
// BreedChild 내부에서 (의사코드):
UGameDataSubsystem* GameData = GetGameInstance()->GetSubsystem<UGameDataSubsystem>();
const UDataTable* PersonalityDominance = GameData->GetPersonalityDominanceTable();
const UDataTable* SkillBasicDominance  = GameData->GetSkillBasicDominanceTable();
```

→ `UGameDataSubsystem` 자체 명세는 §4 CSV / DataTable 섹션에서 다룸.

## 2.2 시드 RNG — `FRandomStream`

UE 표준 `FRandomStream`을 사용. 결정성 보장 (같은 시드 → 같은 시퀀스).

```cpp
FRandomStream Rng(Seed);
int32 ParentPick = Rng.RandRange(0, 1);   // 0 또는 1
int32 WeightedPick = Rng.RandRange(0, TotalWeight - 1);
```

**주의**: `FRandomStream`은 호출할 때마다 내부 상태가 진행. **여러 추첨을 한 시드에서 하려면 같은 인스턴스 재사용**.

`BreedChild`는 한 RNG 인스턴스를 생성해 모든 추첨(CharacterId, 발현 성격, 발현 스킬)에 공유. **추첨 순서가 고정되어야 결정성 유지**.

## 2.3 알고리즘 — `BreedChild` 의사코드

```
BreedChild(RequestingPlayerId, P1, P2, Seed, ServerNow, ChildOuter) → UHeroInfo*

  // === 1. 입력 검증 ===
  if P1 == nullptr or P2 == nullptr:
      LogGenetics Error "BreedChild: null parent"
      return nullptr

  if not P1->IsValid() or not P2->IsValid():
      LogGenetics Warning "BreedChild: invalid parent"
      return nullptr

  if P1->HeroId == P2->HeroId:
      LogGenetics Warning "BreedChild: self-breeding not allowed (same HeroId)"
      return nullptr
  // 같은 CharacterId는 OK — 같은 종 다른 인스턴스끼리 교배 허용

  if P1->OwnerPlayerId != RequestingPlayerId or P2->OwnerPlayerId != RequestingPlayerId:
      LogGenetics Warning "BreedChild: parents must be owned by requesting player"
      return nullptr

  if not P1->CanBecomeParent(ServerNow) or not P2->CanBecomeParent(ServerNow):
      LogGenetics Warning "BreedChild: cooldown or generation limit"
      return nullptr

  // === 2. RNG 초기화 ===
  FRandomStream Rng(Seed)

  // === 3. 자식 세대 결정 ===
  childGen = max(P1->Genetic.Generation, P2->Genetic.Generation) + 1
  if childGen > 4:
      // 이론상 CanBecomeParent에서 걸러져야 하지만 안전망
      LogGenetics Warning "BreedChild: child gen exceeds N=4"
      return nullptr

  // === 4. CharacterId 통째 50:50 ===
  parentPick = Rng.RandRange(0, 1)
  childCharacterId = (parentPick == 0) ? P1->Genetic.CharacterId : P2->Genetic.CharacterId

  // === 5. 인자 풀 합산 ===
  childPersonalityPool = FAllelePool::Merge(P1->Genetic.PersonalityPool, P2->Genetic.PersonalityPool)
  childBasicSkillPool  = FAllelePool::Merge(P1->Genetic.BasicSkillPool,  P2->Genetic.BasicSkillPool)

  // === 6. 발현 인자 추첨 (§3 호출) ===
  // 추첨 순서 고정: 성격 → 스킬 (결정성)
  childExpressedPersonality = ExpressFromPool(childPersonalityPool, PersonalityDominance, Rng)
  childExpressedBasicSkill  = ExpressFromPool(childBasicSkillPool,  SkillBasicDominance,  Rng)

  // === 7. 부모 스냅샷 ===
  p1Snap = MakeParentSnapshot(P1)
  p2Snap = MakeParentSnapshot(P2)

  // === 8. 자식 UHeroInfo 생성 ===
  child = NewObject<UHeroInfo>(ChildOuter)
  child->HeroId = FGuid::NewGuid()       // 서버 발급 (MVP는 클라에서)
  child->OwnerPlayerId = RequestingPlayerId  // 검증에서 P1/P2와 동일 보장됨
  child->DisplayName = TEXT("")          // 빈 → CharacterTable 기본 이름
  child->Genetic = {
      CharacterId           = childCharacterId,
      ExpressedPersonality  = childExpressedPersonality,
      ExpressedBasicSkill   = childExpressedBasicSkill,
      PersonalityPool       = childPersonalityPool,
      BasicSkillPool        = childBasicSkillPool,
      Generation            = childGen,
      Parent1               = p1Snap,
      Parent2               = p2Snap,
      BirthSeed             = Seed
  }
  child->Level = 1
  child->Experience = 0
  child->Equipment = []
  child->BreedCooldownEndsAt = FDateTime{0}

  return child
```

**호출자(§5에서 다룸)의 후속 책임**:
- `P1->StartBreedCooldown(ServerNow)`, `P2->StartBreedCooldown(ServerNow)`
- 자원 차감 (골드 + 혈통 에센스, 별도 ResourceSubsystem 통해)
- 자식을 영웅 컬렉션에 등록 (PlayerState 또는 별도 컨테이너)

## 2.4 헬퍼 — `MakeParentSnapshot`

```cpp
FParentSnapshot UGeneticsSubsystem::MakeParentSnapshot(const UHeroInfo* Parent)
{
    FParentSnapshot Snap;
    Snap.CharacterId          = Parent->Genetic.CharacterId;
    Snap.ExpressedPersonality = Parent->Genetic.ExpressedPersonality;
    Snap.ExpressedBasicSkill  = Parent->Genetic.ExpressedBasicSkill;
    Snap.Generation           = Parent->Genetic.Generation;
    Snap.PersonalityPoolSize  = Parent->Genetic.PersonalityPool.TotalCount();
    Snap.BasicSkillPoolSize   = Parent->Genetic.BasicSkillPool.TotalCount();
    return Snap;
}
```

## 2.5 `ExpressFromPool` — §3 placeholder

§3 작성 전 더미 구현으로 컴파일 가능하게:
```cpp
int32 UGeneticsSubsystem::ExpressFromPool(
    const FAllelePool& Pool,
    const UDataTable* DominanceTable,
    FRandomStream& Rng)
{
    // §3 작성 전 placeholder — 풀의 첫 번째 인자 반환
    // TODO §3: dominance 가중 추첨 (dominant=3, recessive=1)
    for (const TPair<int32, int32>& Pair : Pool.Alleles)
    {
        return Pair.Key;
    }
    return 0;  // 빈 풀
}
```

§3에서 정식 구현 시 이 placeholder를 교체. 시그니처는 유지.

## 2.6 단위 테스트 (권장)

```
TEST: BreedChild_TwoFirstGen_ProducesSecondGen
    OwnerId = FGuid::NewGuid()
    P1 = 1G hero (Owner=OwnerId, CharacterId=1, Personality=1, Skill=1)
    P2 = 1G hero (Owner=OwnerId, CharacterId=2, Personality=4, Skill=4)
    child = BreedChild(OwnerId, P1, P2, 12345, ServerNow, transient)
    expect child != nullptr
    expect child->OwnerPlayerId == OwnerId
    expect child->Genetic.Generation == 2
    expect child->Genetic.CharacterId in {1, 2}
    expect child->Genetic.PersonalityPool.TotalCount() == 4   // P1.2 + P2.2
    expect child->Genetic.PersonalityPool.GetCount(1) == 2
    expect child->Genetic.PersonalityPool.GetCount(4) == 2
    expect child->Genetic.ExpressedPersonality in {1, 4}
    expect child->Genetic.BirthSeed == 12345
    expect child->Genetic.Parent1.CharacterId == 1
    expect child->Genetic.Parent2.CharacterId == 2

TEST: BreedChild_SameSeed_ReproducesSameChild  (결정성 검증)
    child1 = BreedChild(OwnerId, P1, P2, 12345, now, outer)
    child2 = BreedChild(OwnerId, P1, P2, 12345, now, outer)
    expect child1->Genetic == child2->Genetic

TEST: BreedChild_DifferentSeed_ProducesDifferentChild  (RNG 영향 검증)
    child1 = BreedChild(OwnerId, P1, P2, 100, now, outer)
    child2 = BreedChild(OwnerId, P1, P2, 999, now, outer)
    expect child1->Genetic != child2->Genetic

TEST: BreedChild_BothInCooldown_ReturnsNull
    P1->StartBreedCooldown(now, 100)
    child = BreedChild(OwnerId, P1, P2, 12345, now, outer)
    expect child == nullptr

TEST: BreedChild_FourthGenParent_ReturnsNull
    P1->Genetic.Generation = 4
    child = BreedChild(OwnerId, P1, P2, 12345, now, outer)
    expect child == nullptr  // CanBecomeParent에서 걸러짐

TEST: BreedChild_SelfBreeding_ReturnsNull  (같은 HeroId)
    child = BreedChild(OwnerId, P1, P1, 12345, now, outer)
    expect child == nullptr

TEST: BreedChild_SameCharacterDifferentInstance_Succeeds
    // 같은 종족(CharacterId 동일)이지만 다른 HeroId 인스턴스끼리는 OK
    P1 = hero (CharacterId=1, HeroId=A)
    P2 = hero (CharacterId=1, HeroId=B)  // 같은 그라르, 다른 인스턴스
    child = BreedChild(OwnerId, P1, P2, 12345, now, outer)
    expect child != nullptr

TEST: BreedChild_OtherPlayerHero_ReturnsNull
    OtherOwner = FGuid::NewGuid()
    P2 = 1G hero (Owner=OtherOwner)   // 다른 플레이어 소유
    child = BreedChild(OwnerId, P1, P2, 12345, now, outer)
    expect child == nullptr  // OwnerPlayerId 불일치
```

## 2.7 마이그레이션 친화 설계 메모 (ADR 2026-05-20)

`BreedChild`는 향후 서버 백엔드로 이전될 코드. 다음 원칙 준수:
- **입출력 모두 USTRUCT/UObject** (JSON 직렬화 가능)
- **전역 상태 / 싱글톤 참조 X** — 모든 의존성은 매개변수로
- **외부 부수효과 X** — 자원 차감/쿨다운/DB 저장 모두 호출자 책임
- **시드 입력 명시** — RNG 상태가 함수 외부에서 결정 가능

향후 HTTP wrapper:
```
POST /breed
  body: { parent1: <serialized>, parent2: <serialized>, seed: 12345 }
  response: { child: <serialized> } 또는 { error: "..." }
```

## 2.8 미결정 / §3, §4, §5 의존

- **`ExpressFromPool` 구체 알고리즘** — §3에서 작성
- **`UGameDataSubsystem` 명세** — §4에서 정의 (테이블 로드, 접근 API)
- **자원 차감 / 쿨다운 시작** — §5 호출자 책임
- **자식 DB 영속화** — §5 또는 별도 PersistenceSubsystem
- **`BirthSeed` 발급자** — MVP는 호출자(클라). 향후 서버 발급 (예: 서버 타임스탬프 + 부모 ID 해시)

## 2.9 결정 사항 (2026-05-20 확정)

- `BreedChild`는 **요청 플레이어 소유 영웅만 부모로 허용** (`RequestingPlayerId` 검증)
- 같은 `CharacterId`(같은 종족) 영웅끼리는 교배 가능, 같은 `HeroId`(자기 자신)는 불가
- 자식 `OwnerPlayerId` = `RequestingPlayerId` (검증 통과한 경우 양친과 동일)

---

# §3. 발현 로직

> 작성: 2026-05-20 / 수정: 2026-05-21 (함수 분리, DominanceTable 인자 제거, 돌연변이, 치트키 반영)
> ADR 2026-05-15 "발현 규칙 (A) 이분법 + 가중 추첨" 적용.
> "인자 강도" 원칙은 전술 시스템에서 다룸 — §3은 단일 발현만.

## 3.1 함수 시그니처 — 두 함수 분리

`UGeneticsSubsystem` 멤버 (DominanceTable 인자는 받지 않음 — 내부에서 `UGameDataSubsystem`에서 조회):

```cpp
/** 성격 인자 발현 */
int32 ExpressPersonality(const FAllelePool& Pool, FRandomStream& Rng) const;

/** 기본 스킬 인자 발현. 조건 충족 시 돌연변이(강화) 적용 */
int32 ExpressBasicSkill(const FAllelePool& Pool, FRandomStream& Rng) const;
```

**출력**: 발현된 AlleleId. 풀이 비었거나 가중치 합이 0이면 `0`. `ExpressBasicSkill`은 돌연변이 발생 시 강화된 AlleleId 반환 (3.5 참조).

## 3.2 공유 가중 추첨 (private helper)

두 함수의 공통 로직. T 기반 dispatch:

```cpp
private:
    /** TAlleleData = FPersonalityAlleleData 또는 FSkillBasicAlleleData */
    template<typename TAlleleData>
    int32 ExpressFromPoolInternal(const FAllelePool& Pool, FRandomStream& Rng) const;
```

ADR 2026-05-15에 따른 가중치:
- `Dominance == Dominant` → 가중치 **3**
- `Dominance == Recessive` → 가중치 **1**
- 인자별 가중치 = `weight(dominance) × count` (풀 내 보유 개수)
- 합산 후 가중 무작위 추첨

## 3.3 의사코드

```
ExpressPersonality(Pool, Rng) → int32:
    return ExpressFromPoolInternal<FPersonalityAlleleData>(Pool, Rng)

ExpressBasicSkill(Pool, Rng) → int32:
    expressed = ExpressFromPoolInternal<FSkillBasicAlleleData>(Pool, Rng)
    if expressed == 0: return 0

    // 돌연변이 후처리 (3.5 참조)
    if Pool.TotalCount() >= MutationThreshold:   // 잠정 N=8
        int32 count = Pool.GetCount(expressed)
        float chance = min(MutationRate * count, 2.0f)   // % 단위, cap 2
        if Rng.FRand() * 100.0f < chance:
            int32 mutated = ApplyMutation(expressed)
            LogGenetics Log "Mutation: {expressed} → {mutated}"
            return mutated
    return expressed

ExpressFromPoolInternal<T>(Pool, Rng) → int32:
    if Pool.IsEmpty():
        LogGenetics Warning "empty pool"
        return 0

    UGameDataSubsystem* GameData = GetGameInstance()->GetSubsystem<UGameDataSubsystem>()

    // 1. 가중치 계산
    TArray<TPair<int32, int32>> Weights
    int32 TotalWeight = 0
    for (alleleId, count) in Pool.Alleles:
        const T* domRow = GameData->GetRow<T>(alleleId)
        if domRow == nullptr:
            LogGenetics Warning "Unknown allele {alleleId}, skipping"
            continue
        int32 base = (domRow->Dominance == Dominant) ? 3 : 1
        Weights.Add({alleleId, base * count})
        TotalWeight += base * count

    if TotalWeight == 0: return 0

    // 2. AlleleId 오름차순 정렬 (결정성 보장)
    Weights.Sort([](a, b){ return a.Key < b.Key })

    // 3. 가중 무작위 추첨
    int32 pick = Rng.RandRange(0, TotalWeight - 1)
    int32 cumulative = 0
    for (alleleId, w) in Weights:
        cumulative += w
        if pick < cumulative:
            return alleleId
    return 0  // unreachable
```

**결정성 핵심**: `TMap` 순회는 키 순서 보장 ❌. AlleleId 오름차순 정렬 후 추첨 필수.

## 3.4 dominance 테이블 struct (§4 참조)

T 기반 매핑을 위해 두 struct로 분리 (구조 동일, 타입만 다름):
```cpp
USTRUCT() struct FPersonalityAlleleData : public FTableRowBase { ... };
USTRUCT() struct FSkillBasicAlleleData  : public FTableRowBase { ... };
```
정식 정의는 §4.3.

`UGameDataSubsystem::GetRow<T>(alleleId)`로 조회 — T 타입에 따라 자동으로 적절한 테이블 매핑.

## 3.5 돌연변이 (Mutation)

ADR 2026-05-15 "돌연변이 v1: 기본 스킬 강화" 따름. **v1엔 기본 스킬에만 적용**, 성격은 미적용.

### 조건
- 풀의 `TotalCount() ≥ MutationThreshold`
- 잠정 **MutationThreshold = 8** (3세대 무거운 케이스(2G+2G=8) 이상부터 발생 가능)

### 확률 공식
```
mutationChance(%) = MutationRate × expressedAlleleCount   (최대 2%로 cap)
```
- `MutationRate` 잠정 **0.4** (% 단위)
- `expressedAlleleCount` = 풀 내 발현된 인자 보유 개수

예시 (MutationRate=0.4):
| 발현 인자 보유 수 | 확률 |
|---|---|
| 1 | 0.4% |
| 2 | 0.8% |
| 3 | 1.2% |
| 4 | 1.6% |
| 5+ | **2.0%** (cap) |

### 강화 효과 (잠정 v1)
구체 강화 효과는 미정. v1 명세에서는 **임시 ID 매핑**으로:
```cpp
int32 ApplyMutation(int32 BaseAlleleId) const
{
    return BaseAlleleId + 100;   // 예: 화염구(2) → 강화 화염구(102)
}
```
별도 `EnhancedSkillTable` 도입 시 매핑 교체. 그때까지는 강화 인자는 ID + 100으로 표현 (csv 미정의 상태이므로 `GetRow<FSkillBasicAlleleData>(102)`는 nullptr 반환 — 별도 처리 필요. §3.9 미결정).

## 3.6 단위 테스트

```
TEST: ExpressPersonality_EmptyPool_ReturnsZero
TEST: ExpressPersonality_SingleDominant_ReturnsThat
TEST: ExpressPersonality_DominantVsRecessive_Statistically75to25
    pool = {1: 2, 4: 2}   // 우성 2, 열성 2 (가중치 6:2, 즉 75:25)
    // 10000회 통계, 허용 오차 ±3%
    expect counts[1] / 10000 in [0.72, 0.78]

TEST: ExpressPersonality_SameSeed_ReproducesSame  (결정성)
TEST: ExpressPersonality_PoolOrderIrrelevance  (정렬 결정성)
TEST: ExpressPersonality_UnknownAllele_LogsAndSkips

TEST: ExpressBasicSkill_BelowMutationThreshold_NoMutation
    pool.TotalCount() = 4 (< 8)
    // 다수 시드로 반복해도 ApplyMutation 호출 없어야 함
    for seed in 0..1000:
        result = ExpressBasicSkill(pool, Rng(seed))
        expect result < 100   // ID+100이 안 나옴

TEST: ExpressBasicSkill_MutationProbability_Statistical
    pool = {1: 5, 4: 3}   // TotalCount=8, 인자1 5개
    // 발현=1일 때 mutationChance = 0.4 × 5 = 2.0% (cap)
    mutationCount = 0
    for seed in 0..10000:
        result = ExpressBasicSkill(pool, Rng(seed))
        if result >= 100: mutationCount++
    // 발현이 1일 확률 75%, 그 중 2% 돌연변이 → 약 1.5% 전체
    expect mutationCount / 10000 in [0.012, 0.020]
```

## 3.7 치트키 (개발 / 디버그)

`UFUNCTION(Exec)`로 콘솔에서 호출 가능. `APlayerController` 또는 `UCheatManager`에 정의.

```cpp
UFUNCTION(Exec, Category="Cheat|Genetics")
void Cheat_BreedHero(const FString& Parent1HeroId, const FString& Parent2HeroId, int32 Seed);

/** AlleleId를 Count개 가진 풀로 N번 추첨, 통계를 로그에 출력 */
UFUNCTION(Exec, Category="Cheat|Genetics")
void Cheat_ExpressPersonalityN(int32 N, int32 AlleleId, int32 Count);

/** 특정 영웅의 PersonalityPool/BasicSkillPool 출력 */
UFUNCTION(Exec, Category="Cheat|Genetics")
void Cheat_DumpHeroPool(const FString& HeroIdStr);

/** 다음 ExpressBasicSkill 호출 시 강제 돌연변이 (테스트용 플래그) */
UFUNCTION(Exec, Category="Cheat|Genetics")
void Cheat_ForceMutation();
```

콘솔에서 `Cheat_ExpressPersonalityN 1000 1 2` 식으로 호출. 향후 필요 시마다 치트 추가.

## 3.8 인자 강도와의 관계

ADR 2026-05-15 "인자 강도" — 발현된 인자의 전술 영향력 = 풀 보유량 비례. **§3에선 단일 발현 ID만 반환**. 보유량 정보는 자식 `Genetic.PersonalityPool`에 유지되어 전술 시스템(매치 시점)이 참조.

## 3.9 미결정

- **돌연변이 강화 효과 구체 구현**: 임시 `BaseId + 100` 매핑 vs 별도 `EnhancedSkillTable.csv` — 첫 구현 시점 결정
- **돌연변이 성격 적용 여부**: v1은 기본 스킬만, 성격 적용은 추후 검토
- **MutationRate 최종값**: 잠정 0.4. 플레이테스트로 튜닝
- **(B) Rank 마이그레이션 시점**: 인자 15개 이상 / 메타 분석 신호 시 (ADR 2026-05-15 트리거)

---

# §4. CSV / DataTable + `UGameDataSubsystem`

> 작성: 2026-05-20 / 수정: 2026-05-21 (csv Name 제거, struct *Id 제거, template API, FAlleleData 분리)
> ADR 2026-05-20 "UGameDataSubsystem 단일 책임" 적용.

## 4.1 파일 위치 및 빌드 정책

```
Content/Data/
  CharacterTable.csv
  personality_dominance.csv
  skill_basic_dominance.csv
  (향후) EquipmentTable.csv, SkillTable.csv, EnhancedSkillTable.csv
```

UE 에디터에서 csv를 `UDataTable` 에셋으로 import. 빌드 시 `.uasset`로 패키징.

**빌드 정책**:
- **현재 (MVP, 서버 로직 분리 X)**: csv를 클라 빌드에 함께 포함 (`Content/Data/`)
- **향후 (클라/서버 분리)**:
  - 서버: `Content/Data/` 보유 + 디스크 로드
  - 클라이언트: 서버에서 다운로드 후 메모리 보관 (`Content/Data/`에서 제외)

## 4.2 csv 형식

UE의 csv→UDataTable import는 **첫 컬럼이 자동으로 RowName** (관례상 `---` 헤더). RowName = ID 역할 (별도 ID 컬럼 불필요).

### `CharacterTable.csv`
```csv
---,DisplayName,MeshPath,BaseHP,BaseAttack,BaseDefense,BaseSpeed,InitialPersonalityId,InitialBasicSkillId
1,오크 전사 그라르,/Game/Meshes/Orc.Orc,1000,80,50,100,1,1
2,엘프 궁수 리나,/Game/Meshes/Elf.Elf,800,90,40,120,3,2
3,인간 마법사 칼,/Game/Meshes/Human.Human,700,100,30,90,2,2
```

### `personality_dominance.csv`
```csv
---,AlleleName,Dominance
1,공격적,Dominant
2,신중,Dominant
3,침착,Dominant
4,방어적,Recessive
5,균형,Recessive
6,충동,Recessive
7,비겁,Recessive
```

### `skill_basic_dominance.csv`
```csv
---,AlleleName,Dominance
1,강타,Dominant
2,화염구,Dominant
3,치유,Dominant
4,방어막,Recessive
5,가속,Recessive
6,독격,Recessive
7,도발,Recessive
```

## 4.3 UDataTable Row Struct

**struct에 ID 필드 없음** — RowName이 ID 역할 (`GetRow<T>(int32 Id)` 내부에서 `FName::FromInt`로 변환).

### `FCharacterData`
```cpp
// Source/FantasyManager/Public/Data/CharacterData.h
USTRUCT(BlueprintType)
struct FANTASYMANAGER_API FCharacterData : public FTableRowBase
{
    GENERATED_BODY()

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Character")
    FString DisplayName;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Character")
    TSoftObjectPtr<USkeletalMesh> Mesh;   // csv MeshPath 호환

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Character|Stats")
    int32 BaseHP = 0;
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Character|Stats")
    int32 BaseAttack = 0;
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Character|Stats")
    int32 BaseDefense = 0;
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Character|Stats")
    int32 BaseSpeed = 0;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Character|Genetics")
    int32 InitialPersonalityId = 0;
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Character|Genetics")
    int32 InitialBasicSkillId = 0;
};
```

### `FPersonalityAlleleData` / `FSkillBasicAlleleData` — 분리 (T 기반 매핑용)

구조 동일하지만 타입 분리 → T로 어느 테이블인지 1:1 매핑 가능:

```cpp
// Source/FantasyManager/Public/Data/AlleleData.h

UENUM(BlueprintType)
enum class EAlleleDominance : uint8
{
    Recessive  UMETA(DisplayName="열성"),
    Dominant   UMETA(DisplayName="우성")
};

USTRUCT(BlueprintType)
struct FANTASYMANAGER_API FPersonalityAlleleData : public FTableRowBase
{
    GENERATED_BODY()

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Allele")
    FString AlleleName;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Allele")
    EAlleleDominance Dominance = EAlleleDominance::Recessive;
};

USTRUCT(BlueprintType)
struct FANTASYMANAGER_API FSkillBasicAlleleData : public FTableRowBase
{
    GENERATED_BODY()

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Allele")
    FString AlleleName;

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Allele")
    EAlleleDominance Dominance = EAlleleDominance::Recessive;
};
```

## 4.4 `UGameDataSubsystem` 클래스 — Template API

T 기반 매핑으로 enum/별도 함수 없이 깔끔하게 조회. id 이외 컬럼 검색은 `GetTable<T>` + `ForEachRow<T>`로 자유롭게.

```cpp
// Source/FantasyManager/Public/Data/GameDataSubsystem.h
UCLASS()
class FANTASYMANAGER_API UGameDataSubsystem : public UGameInstanceSubsystem
{
    GENERATED_BODY()

public:
    virtual void Initialize(FSubsystemCollectionBase& Collection) override;
    virtual void Deinitialize() override;

    // === Template 접근 API ===

    /** 정수 ID로 행 조회. T 타입으로 어느 테이블인지 자동 매핑 */
    template<typename T>
    const T* GetRow(int32 Id) const
    {
        return GetRowByName<T>(*FString::FromInt(Id));
    }

    /** FName으로 행 조회. id 이외 키가 필요한 특수 경우용 */
    template<typename T>
    const T* GetRowByName(FName RowName) const
    {
        const UDataTable* Table = GetTable<T>();
        if (!Table) return nullptr;
        return Table->FindRow<T>(RowName, TEXT("UGameDataSubsystem::GetRowByName"), /*WarnIfMissing=*/false);
    }

    /** 테이블 전체. 자유 검색용 */
    template<typename T>
    const UDataTable* GetTable() const
    {
        return GetTableForStruct(T::StaticStruct());
    }

    /** 모든 행 순회 (predicate 검색용) */
    template<typename T>
    void ForEachRow(TFunctionRef<void(FName, const T&)> Fn) const
    {
        const UDataTable* Table = GetTable<T>();
        if (!Table) return;
        for (const TPair<FName, uint8*>& Pair : Table->GetRowMap())
        {
            const T* Row = reinterpret_cast<const T*>(Pair.Value);
            if (Row) Fn(Pair.Key, *Row);
        }
    }

    // === 로드 진입점 ===
    /** MVP/서버: 디스크에서 직접 로드 */
    void LoadAllTables();

    /** 향후 클라이언트: 서버 수신 데이터로 메모리 채움 */
    // void ReceiveTablesFromServer(const TArray<uint8>& Serialized);

private:
    /** struct → table 매핑 (Initialize 시 채움) */
    UPROPERTY()
    TMap<TObjectPtr<UScriptStruct>, TObjectPtr<UDataTable>> StructToTable;

    const UDataTable* GetTableForStruct(UScriptStruct* Struct) const;

    // 로드된 UDataTable 보유
    UPROPERTY() TObjectPtr<UDataTable> CharacterTable;
    UPROPERTY() TObjectPtr<UDataTable> PersonalityDominance;
    UPROPERTY() TObjectPtr<UDataTable> SkillBasicDominance;
};
```

### LoadAllTables 의사코드
```
LoadAllTables():
    CharacterTable       = LoadObject<UDataTable>(nullptr, TEXT("/Game/Data/CharacterTable"))
    PersonalityDominance = LoadObject<UDataTable>(nullptr, TEXT("/Game/Data/personality_dominance"))
    SkillBasicDominance  = LoadObject<UDataTable>(nullptr, TEXT("/Game/Data/skill_basic_dominance"))

    StructToTable.Add(FCharacterData::StaticStruct(),          CharacterTable)
    StructToTable.Add(FPersonalityAlleleData::StaticStruct(),  PersonalityDominance)
    StructToTable.Add(FSkillBasicAlleleData::StaticStruct(),   SkillBasicDominance)

    for each (struct, table) in StructToTable:
        if table == nullptr:
            LogGameData Error "Failed to load table for {struct->GetName()}"
```

## 4.5 사용 예시

```cpp
// 캐릭터 정보
const FCharacterData* Character = GameData->GetRow<FCharacterData>(1);
if (Character)
{
    UE_LOG(LogHero, Log, TEXT("이름: %s, HP: %d"), *Character->DisplayName, Character->BaseHP);
}

// dominance 조회 (T로 자동 매핑)
const FPersonalityAlleleData* PersonalityAllele = GameData->GetRow<FPersonalityAlleleData>(1);
if (PersonalityAllele && PersonalityAllele->Dominance == EAlleleDominance::Dominant) { /* ... */ }

const FSkillBasicAlleleData* SkillAllele = GameData->GetRow<FSkillBasicAlleleData>(2);

// 자유 검색 (예: 이름으로 찾기)
GameData->ForEachRow<FPersonalityAlleleData>([](FName Key, const FPersonalityAlleleData& Row)
{
    if (Row.AlleleName == TEXT("공격적")) { /* ... */ }
});
```

## 4.6 로드 흐름

**MVP (단일 머신)**:
1. `GameInstance` 시작 → `UGameDataSubsystem::Initialize()` 자동 호출
2. `LoadAllTables()` 실행 — 디스크에서 로드 + `StructToTable` 매핑 채움
3. 다른 시스템이 `GetRow<T>(Id)` 등 사용

**향후 (클라/서버 분리)**:
- 서버: 동일 흐름
- 클라: HTTP API로 서버에서 직렬화 데이터 수신 → 메모리 채움 (UDataTable 또는 등가 구조)

## 4.7 의존 관계

```
UGeneticsSubsystem  ──depends on──▶  UGameDataSubsystem
UCombatSubsystem    ──depends on──▶  UGameDataSubsystem  (향후)
UDeckSubsystem      ──depends on──▶  UGameDataSubsystem  (향후)
```

`UGameDataSubsystem`은 어떤 시스템에도 의존하지 않음 (단방향). UE의 `UGameInstanceSubsystem` 초기화 순서 보장 방법은 구현자 판단.

## 4.8 로그 카테고리

`LogGameData` 신규 — `Public/FantasyManagerLog.h`에 추가:
```cpp
DECLARE_LOG_CATEGORY_EXTERN(LogGameData, Log, All);
```

## 4.9 단위 테스트

```
TEST: GameData_LoadAllTables_PopulatesData
    subsystem->LoadAllTables()
    expect subsystem->GetRow<FCharacterData>(1) != nullptr
    expect subsystem->GetRow<FCharacterData>(1)->DisplayName == "오크 전사 그라르"
    expect subsystem->GetRow<FPersonalityAlleleData>(1)->Dominance == EAlleleDominance::Dominant
    expect subsystem->GetRow<FSkillBasicAlleleData>(4)->Dominance == EAlleleDominance::Recessive

TEST: GameData_UnknownId_ReturnsNull
    expect subsystem->GetRow<FCharacterData>(999) == nullptr

TEST: GameData_GetRowByName_Works
    expect subsystem->GetRowByName<FCharacterData>(FName("1")) != nullptr
    expect subsystem->GetRowByName<FCharacterData>(FName("999")) == nullptr

TEST: GameData_ForEachRow_IteratesAll
    int count = 0
    subsystem->ForEachRow<FPersonalityAlleleData>([&](FName, const FPersonalityAlleleData&){ count++; })
    expect count == 7   // 잠정 라인업
```

## 4.10 미결정

- **csv → UDataTable import 방식**: 에디터 수동 import (.uasset 빌드) vs 런타임 csv 파싱. **MVP는 에디터 수동 import 권장** (UE 표준)
- **클라/서버 직렬화 포맷**: UDataTable 자체 직렬화 vs JSON (PvP 인프라 시점에 결정)
- **TSoftObjectPtr csv import 호환성**: 확인 필요. 호환 안 되면 FString 경로 + 런타임 LoadObject로 fallback
- **돌연변이 강화 매핑**: 별도 `EnhancedSkillTable.csv`가 필요한가? 현재는 BaseId+100 임시
- **잠정 라인업 7개**: MVP 검증 후 확장
- **다중 언어 지원**: 한국어 직접 박힘. 향후 로컬라이제이션 별도 시스템
- **모듈 분리**: 동일 모듈. MVP 검증 후 별도 모듈 분리 가능

---

# §5. 자원/쿨다운 통합 + Breeding Slot 시스템

> 작성: 2026-05-22. ADR 2026-05-22 3건 적용 (로비 모드 데이터 / SaveGame / 시간 진행 교배 슬롯).
> §2 BreedChild의 호출자 책임 통합 + 시간 진행 슬롯 메커니즘.
> 매치 시 데이터 흐름은 매치 시스템 단계 별도 설계 — §5는 로비 모드 한정.

## 5.1 시스템 구성도

```
+--------------------------------------+
| Breeding UI (Blueprint)              |
| - 슬롯 [1][2][3] → 빈 슬롯 선택      |
| - 부모 선택 / CanBreed 실시간 검증   |
| - 진행 중 카운트다운 / 수령 버튼     |
+-----------------+--------------------+
                  v
+--------------------------------------+
| UGeneticsSubsystem                   |
| - CanBreed(slot, P1, P2) → Result    |
| - RequestBreed(slot, P1Id, P2Id)     |  자식 생성 + 슬롯 등록 (컬렉션 X)
| - ClaimChild(slot)                   |  시간 완료 후 컬렉션 이동
| - BreedChild (§2 내부 호출만)
| - ExpressPersonality/BasicSkill (§3)
+--+----------+----------+----------+--+
   v          v          v          v
+-------+ +--------+ +--------+ +--------------+
|Player | |Hero    | |Breeding| |Save          |
|Info   | |Collec  | |Slot    | |Game          |
|Sub    | |tion    | |Sub     | |              |
+-------+ +--------+ +--------+ +--------------+

UGameDataSubsystem (ConstantTable / dominance / character) — 모든 시스템 참조
```

## 5.2 `UPlayerInfoSubsystem`

```cpp
// Source/FantasyManager/Public/Player/PlayerEnums.h
UENUM(BlueprintType)
enum class EHeritageEssenceType : uint8
{
    General  UMETA(DisplayName="일반"),
    // 향후: Fire, Water, Earth, Air, Lightning... (속성별)
};

// Source/FantasyManager/Public/Player/PlayerInfoSubsystem.h
UCLASS()
class FANTASYMANAGER_API UPlayerInfoSubsystem : public UGameInstanceSubsystem
{
    GENERATED_BODY()

public:
    virtual void Initialize(FSubsystemCollectionBase& Collection) override;
    virtual void Deinitialize() override;

    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Player") FGuid UserId;
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Player") FString Nickname;

    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Player|Resources")
    int64 Gold = 0;

    /** 다중 essence 미리 설계 — v1엔 General만 사용 */
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Player|Resources")
    TMap<EHeritageEssenceType, int32> HeritageEssences;

    UFUNCTION(BlueprintPure, Category="Player|Resources")
    int32 GetEssence(EHeritageEssenceType Type) const;

    UFUNCTION(BlueprintPure, Category="Player|Resources")
    bool CanAfford(int64 GoldCost, EHeritageEssenceType EssenceType, int32 EssenceCost) const;

    bool DeductResources(int64 GoldCost, EHeritageEssenceType EssenceType, int32 EssenceCost);
    void AddGold(int64 Gain);
    void AddEssence(EHeritageEssenceType Type, int32 Gain);

    void SaveToFile();
    void LoadFromFile();
};
```

**MVP 신규 사용자 초기값** (ConstantTable lookup):
- Gold: `Player_Initial_Gold` (2026-12-06 포트폴리오 체험용 1000000, 이전 10000)
- General Essence: `Player_Initial_Essence` (2026-12-06 1000, 이전 30)

> **튜토리얼 메모**: 실제 출시 버전에선 튜토리얼이 자원 지급. MVP는 튜토리얼 미구현이라 신규 사용자 진입 시 ConstantTable 초기값을 직접 부여.

## 5.3 `UHeroCollectionSubsystem`

`TMap<FGuid, TObjectPtr<UHeroInfo>> Heroes` + GetHero / AddHero / RemoveHero / GetAllHeroes + SaveGame 영속화.

```cpp
UFUNCTION(BlueprintPure) UHeroInfo* GetHero(const FGuid& HeroId) const;
void AddHero(UHeroInfo* Hero);
bool RemoveHero(const FGuid& HeroId);
TArray<UHeroInfo*> GetAllHeroes() const;
TArray<UHeroInfo*> GetHeroesByCharacterId(int32 CharacterId) const;
void SaveToFile(); void LoadFromFile();
```

## 5.4 `UBreedingSlotSubsystem` (신규)

시간 진행 교배의 핵심.

```cpp
// Source/FantasyManager/Public/Genetics/BreedingSlot.h
USTRUCT(BlueprintType)
struct FANTASYMANAGER_API FBreedingSlot
{
    GENERATED_BODY()
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Breeding") bool bInUse = false;
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Breeding") FGuid Parent1Id;
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Breeding") FGuid Parent2Id;
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Breeding") TObjectPtr<UHeroInfo> PendingChild;
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Breeding") FDateTime StartTime;
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Breeding") FDateTime FinishTime;
};

UCLASS()
class FANTASYMANAGER_API UBreedingSlotSubsystem : public UGameInstanceSubsystem
{
    GENERATED_BODY()

public:
    virtual void Initialize(FSubsystemCollectionBase& Collection) override;
    virtual void Deinitialize() override;

    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Breeding")
    TArray<FBreedingSlot> Slots;   // 크기는 ConstantTable의 Breeding_Slot_Count

    UFUNCTION(BlueprintPure, Category="Breeding") int32 GetSlotCount() const { return Slots.Num(); }
    UFUNCTION(BlueprintPure, Category="Breeding") int32 FindEmptySlotIndex() const;
    UFUNCTION(BlueprintPure, Category="Breeding") bool IsSlotInUse(int32 SlotIndex) const;
    UFUNCTION(BlueprintPure, Category="Breeding") bool IsSlotReady(int32 SlotIndex, const FDateTime& ServerNow) const;
    UFUNCTION(BlueprintPure, Category="Breeding") FTimespan GetRemainingTime(int32 SlotIndex, const FDateTime& ServerNow) const;

    bool StartBreedingInSlot(int32 SlotIndex, UHeroInfo* Child,
                              const FGuid& P1Id, const FGuid& P2Id,
                              const FDateTime& StartNow, const FDateTime& Finish);

    /** 시간 완료된 슬롯의 자식 추출 (호출자가 HeroCollection 등록) */
    UHeroInfo* ClaimChild(int32 SlotIndex, const FDateTime& ServerNow);

    /** 시간 단축 — 향후 BM 자리잡기. MVP는 자원 차감 흐름 미구현 */
    UFUNCTION(BlueprintCallable, Category="Breeding")
    void SpeedUpSlot(int32 SlotIndex, int32 SecondsToReduce);

    void SaveToFile();
    void LoadFromFile();
};
```

## 5.5 SaveGame (PlayerInfo + HeroCollection + BreedingSlot)

```cpp
USTRUCT() struct FHeroSaveEntry
{
    GENERATED_BODY()
    UPROPERTY() FGuid HeroId;
    UPROPERTY() FGuid OwnerPlayerId;
    UPROPERTY() FString DisplayName;
    UPROPERTY() FHeroGeneticInfo Genetic;
    UPROPERTY() int32 Level = 1;
    UPROPERTY() int32 Experience = 0;
    UPROPERTY() TArray<FEquipmentSlot> Equipment;
    UPROPERTY() FDateTime BreedCooldownEndsAt;
};

USTRUCT() struct FSlotSaveEntry
{
    GENERATED_BODY()
    UPROPERTY() bool bInUse = false;
    UPROPERTY() FGuid Parent1Id, Parent2Id;
    UPROPERTY() FHeroSaveEntry PendingChild;
    UPROPERTY() FDateTime StartTime;
    UPROPERTY() FDateTime FinishTime;
};

UCLASS()
class FANTASYMANAGER_API UFantasyManagerSaveGame : public USaveGame
{
    GENERATED_BODY()
public:
    UPROPERTY() FGuid UserId;
    UPROPERTY() FString Nickname;
    UPROPERTY() int64 Gold = 0;
    UPROPERTY() TMap<EHeritageEssenceType, int32> HeritageEssences;
    UPROPERTY() TArray<FHeroSaveEntry> Heroes;
    UPROPERTY() TArray<FSlotSaveEntry> Slots;
};
```

**슬롯명**: `FantasyManagerSlot0` 단일. 다중 슬롯 지원 X.

**저장 시점**: 가챠/교배 시작/수령, 자원 변경, 게임 종료.
**로드 시점**: GameInstance 초기화. 첫 실행 시 ConstantTable 초기값으로 신규 SaveGame 생성.

## 5.6 ConstantTable + FConstantData + ConstantKeys

`BreedingCostTable` 폐기 → **공용 ConstantTable** 통합.

```csv
# Content/Data/ConstantTable.csv
---,IntValue,FloatValue,StringValue
Breeding_Gold_Cost,1000,0,
Breeding_Essence_Cost,3,0,
Breeding_Essence_Type,0,0,General
Breeding_Time_1G_Seconds,3600,0,
Breeding_Time_2G_Seconds,7200,0,
Breeding_Time_3G_Seconds,14400,0,
Breeding_Slot_Count,3,0,
Player_Initial_Gold,10000,0,
Player_Initial_Essence,30,0,
```

```cpp
// Source/FantasyManager/Public/Data/ConstantData.h
USTRUCT(BlueprintType)
struct FANTASYMANAGER_API FConstantData : public FTableRowBase
{
    GENERATED_BODY()
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Constant") int64 IntValue = 0;
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Constant") float FloatValue = 0.0f;
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Constant") FString StringValue;
};

// Source/FantasyManager/Public/Data/ConstantKeys.h
namespace FConstantKeys
{
    inline const FName BreedingGoldCost      = TEXT("Breeding_Gold_Cost");
    inline const FName BreedingEssenceCost   = TEXT("Breeding_Essence_Cost");
    inline const FName BreedingEssenceType   = TEXT("Breeding_Essence_Type");
    inline const FName BreedingTime1GSeconds = TEXT("Breeding_Time_1G_Seconds");
    inline const FName BreedingTime2GSeconds = TEXT("Breeding_Time_2G_Seconds");
    inline const FName BreedingTime3GSeconds = TEXT("Breeding_Time_3G_Seconds");
    inline const FName BreedingSlotCount     = TEXT("Breeding_Slot_Count");
    inline const FName PlayerInitialGold     = TEXT("Player_Initial_Gold");
    inline const FName PlayerInitialEssence  = TEXT("Player_Initial_Essence");
}
```

**Lookup**:
```cpp
const FConstantData* Row = GameData->GetRowByName<FConstantData>(FConstantKeys::BreedingGoldCost);
int64 GoldCost = Row ? Row->IntValue : 1000;
```

**진행 시간 계산** (RequestBreed):
```cpp
int32 GetParentTimeSeconds(int32 Gen) const {
    FName Key = (Gen == 1) ? FConstantKeys::BreedingTime1GSeconds
              : (Gen == 2) ? FConstantKeys::BreedingTime2GSeconds
              : FConstantKeys::BreedingTime3GSeconds;
    const FConstantData* Row = GameData->GetRowByName<FConstantData>(Key);
    return Row ? (int32)Row->IntValue : 3600;
}
int32 TotalSec = GetParentTimeSeconds(P1Gen) + GetParentTimeSeconds(P2Gen);
```

## 5.7 검증 — `CanBreed` + `FBreedingValidationResult`

```cpp
// Source/FantasyManager/Public/Genetics/GeneticsEnums.h
UENUM(BlueprintType)
enum class EBreedingValidation : uint8
{
    OK,
    NullOrInvalidParent,
    SameHeroId,
    NotOwnedByPlayer,
    OnCooldown,
    GenerationLimit,
    InsufficientGold,
    InsufficientEssence,
    SlotAlreadyInUse,        // 신규
    SlotIndexInvalid,        // 신규
    SlotNotReady,            // 신규 (ClaimChild용)
};

USTRUCT(BlueprintType)
struct FANTASYMANAGER_API FBreedingValidationResult
{
    GENERATED_BODY()
    UPROPERTY(BlueprintReadOnly) bool bCanBreed = false;
    UPROPERTY(BlueprintReadOnly) EBreedingValidation Reason = EBreedingValidation::OK;
    UPROPERTY(BlueprintReadOnly) FText UserMessage;
};
```

```cpp
UFUNCTION(BlueprintCallable, Category="Genetics")
FBreedingValidationResult CanBreed(int32 SlotIndex, const UHeroInfo* P1, const UHeroInfo* P2) const;
```

**의사코드**:
```
CanBreed(SlotIndex, P1, P2) → FBreedingValidationResult

  Slots = GetSubsystem<UBreedingSlotSubsystem>()
  PlayerInfo = GetSubsystem<UPlayerInfoSubsystem>()
  GameData = GetSubsystem<UGameDataSubsystem>()

  // 1. 슬롯 검증
  if SlotIndex < 0 or SlotIndex >= Slots->GetSlotCount():
      return { false, SlotIndexInvalid, "유효하지 않은 슬롯" }
  if Slots->IsSlotInUse(SlotIndex):
      return { false, SlotAlreadyInUse, "선택한 슬롯이 이미 사용 중입니다" }

  // 2. 부모 검증
  if not IsValid(P1) or not IsValid(P2):
      return { false, NullOrInvalidParent, "부모 영웅이 유효하지 않습니다" }
  if P1->HeroId == P2->HeroId:
      return { false, SameHeroId, "같은 영웅끼리 교배 불가" }
  if P1->OwnerPlayerId != PlayerInfo->UserId or P2->OwnerPlayerId != PlayerInfo->UserId:
      return { false, NotOwnedByPlayer, "본인 소유 영웅만 부모 가능" }
  FDateTime Now = FDateTime::UtcNow()
  if not P1->IsBreedReady(Now) or not P2->IsBreedReady(Now):
      return { false, OnCooldown, "쿨다운 중" }
  if not P1->Genetic.CanBecomeParent() or not P2->Genetic.CanBecomeParent():
      return { false, GenerationLimit, "세대 한계 도달" }

  // 3. 자원 검증 (ConstantTable lookup)
  int64 GoldCost = GameData->GetRowByName<FConstantData>(FConstantKeys::BreedingGoldCost)->IntValue
  int32 EssenceCost = GameData->GetRowByName<FConstantData>(FConstantKeys::BreedingEssenceCost)->IntValue
  EHeritageEssenceType EssType = EHeritageEssenceType::General

  if PlayerInfo->Gold < GoldCost:
      return { false, InsufficientGold, ... }
  if PlayerInfo->GetEssence(EssType) < EssenceCost:
      return { false, InsufficientEssence, ... }

  return { true, OK, "" }
```

## 5.8 `RequestBreed` (SlotIndex 인자 추가)

```cpp
USTRUCT(BlueprintType)
struct FANTASYMANAGER_API FBreedingResult
{
    GENERATED_BODY()
    UPROPERTY(BlueprintReadOnly) bool bSuccess = false;
    UPROPERTY(BlueprintReadOnly) EBreedingValidation FailReason = EBreedingValidation::OK;
    UPROPERTY(BlueprintReadOnly) FText UserMessage;
    UPROPERTY(BlueprintReadOnly) int32 SlotIndex = -1;
    UPROPERTY(BlueprintReadOnly) FDateTime FinishTime;
};

UFUNCTION(BlueprintCallable, Category="Genetics")
FBreedingResult RequestBreed(int32 SlotIndex, const FGuid& Parent1HeroId, const FGuid& Parent2HeroId);
```

**의사코드**:
```
RequestBreed(SlotIndex, P1Id, P2Id) → FBreedingResult

  HeroColl = GetSubsystem<UHeroCollectionSubsystem>()
  PlayerInfo = GetSubsystem<UPlayerInfoSubsystem>()
  Slots = GetSubsystem<UBreedingSlotSubsystem>()
  GameData = GetSubsystem<UGameDataSubsystem>()

  // 1. 부모 non-const 핸들
  UHeroInfo* P1 = HeroColl->GetHero(P1Id)
  UHeroInfo* P2 = HeroColl->GetHero(P2Id)

  // 2. 사전 검증
  v = CanBreed(SlotIndex, P1, P2)
  if not v.bCanBreed:
      return { false, v.Reason, v.UserMessage, -1, FDateTime{0} }

  // 3. 비용 lookup
  int64 GoldCost = GameData->GetRowByName<FConstantData>(FConstantKeys::BreedingGoldCost)->IntValue
  int32 EssenceCost = GameData->GetRowByName<FConstantData>(FConstantKeys::BreedingEssenceCost)->IntValue
  EHeritageEssenceType EssType = EHeritageEssenceType::General

  // 4. 시드 발급 (MVP: FMath::Rand. 향후 서버 hash)
  int32 Seed = FMath::Rand()

  // 5. 자식 생성 (§2)
  FDateTime Now = FDateTime::UtcNow()
  UHeroInfo* Child = BreedChild(PlayerInfo->UserId, P1, P2, Seed, Now, GetGameInstance())
  if not IsValid(Child):
      LogGenetics Error "BreedChild returned null after CanBreed passed"
      return { false, NullOrInvalidParent, "내부 오류", -1, FDateTime{0} }

  // 6. 진행 시간 계산 (부모 세대별 합산)
  int32 TotalSec = GetParentTimeSeconds(P1->Genetic.Generation) + GetParentTimeSeconds(P2->Genetic.Generation)
  FDateTime Finish = Now + FTimespan::FromSeconds(TotalSec)

  // 7. 자원 차감 + 양친 쿨다운 + 슬롯 등록
  PlayerInfo->DeductResources(GoldCost, EssType, EssenceCost)
  P1->StartBreedCooldown(Now)
  P2->StartBreedCooldown(Now)
  Slots->StartBreedingInSlot(SlotIndex, Child, P1Id, P2Id, Now, Finish)

  // 8. 영속화 (자식은 컬렉션에 X — ClaimChild에서 이동)
  PlayerInfo->SaveToFile()
  Slots->SaveToFile()
  HeroColl->SaveToFile()   // 부모 쿨다운 갱신

  return { true, OK, "", SlotIndex, Finish }
```

## 5.9 `ClaimChild`

```cpp
UFUNCTION(BlueprintCallable, Category="Genetics")
FBreedingResult ClaimChild(int32 SlotIndex);
```

**의사코드**:
```
ClaimChild(SlotIndex) → FBreedingResult

  Slots = GetSubsystem<UBreedingSlotSubsystem>()
  HeroColl = GetSubsystem<UHeroCollectionSubsystem>()
  FDateTime Now = FDateTime::UtcNow()

  if SlotIndex < 0 or SlotIndex >= Slots->GetSlotCount():
      return { false, SlotIndexInvalid, "유효하지 않은 슬롯", -1, ... }
  if not Slots->IsSlotInUse(SlotIndex):
      return { false, SlotAlreadyInUse, "빈 슬롯", -1, ... }
  if not Slots->IsSlotReady(SlotIndex, Now):
      return { false, SlotNotReady, "아직 진행 중 (X 남음)", -1, ... }

  UHeroInfo* Child = Slots->ClaimChild(SlotIndex, Now)   // 슬롯 비움 + 자식 반환
  if not IsValid(Child):
      LogGenetics Error "ClaimChild returned null"
      return { false, NullOrInvalidParent, "내부 오류", -1, ... }

  HeroColl->AddHero(Child)
  HeroColl->SaveToFile()
  Slots->SaveToFile()

  return { true, OK, "", SlotIndex, FDateTime{0} }
```

## 5.10 UX 흐름

```
1. Breeding UI 진입
2. [슬롯 1: 빈] [슬롯 2: 진행 중 3h 12m] [슬롯 3: 빈]
   - 진행 중: 카운트다운 표시, 완료 시 "수령" 버튼 활성
   - 빈 슬롯 클릭 → 부모 선택 화면
3. P1 → P2 선택
4. 선택 변경 시마다 CanBreed(slot, P1, P2) 호출
5. 확인 버튼:
   - bCanBreed == true → 시각 활성, 클릭 시 RequestBreed
   - bCanBreed == false → 시각 회색, 클릭 가능 → UserMessage 토스트
6. 성공 → 슬롯에 진행 중 표시 (FinishTime 카운트다운)
7. 시간 완료 → "수령" 클릭 → ClaimChild → 새 영웅 팝업 + 컬렉션 등록
```

UE UMG: `IsEnabled=true` + 시각만 회색 + `OnClicked` 안 분기.

## 5.11 BreedChild const 유지

§2 `BreedChild` 시그니처는 `const UHeroInfo*` 유지. `RequestBreed`가 `HeroCollection->GetHero(Id)`로 non-const 핸들 받아 `StartBreedCooldown` 호출.

## 5.12 치트키 (자원/슬롯)

`UGeneticsCheatManager`에 추가 (총 9개):

```cpp
UFUNCTION(Exec, Category="Cheat|Resources")
void Cheat_AddGold(int64 Amount);

UFUNCTION(Exec, Category="Cheat|Resources")
void Cheat_AddEssence(int32 EssenceTypeIndex, int32 Amount);   // 0=General

UFUNCTION(Exec, Category="Cheat|Resources")
void Cheat_SetGold(int64 Amount);

UFUNCTION(Exec, Category="Cheat|Breeding")
void Cheat_FinishSlotNow(int32 SlotIndex);   // SpeedUpSlot 활용 즉시 완료

UFUNCTION(Exec, Category="Cheat|Breeding")
void Cheat_DumpSlots();   // 슬롯 상태 로그
```

기존 4개 + 신규 5개 = 9개.

## 5.13 단위 테스트 (권장)

```
TEST: CanBreed_AllValid_WithEmptySlot → OK
TEST: CanBreed_SlotInUse → SlotAlreadyInUse
TEST: CanBreed_SameHeroId → SameHeroId
TEST: CanBreed_DifferentOwner → NotOwnedByPlayer
TEST: CanBreed_OnCooldown → OnCooldown
TEST: CanBreed_InsufficientGold → InsufficientGold
TEST: CanBreed_FourthGenParent → GenerationLimit

TEST: RequestBreed_Success_RegistersInSlot_NotInCollection
    expect Slots->IsSlotInUse(0) == true
    expect HeroColl->GetHero(child.HeroId) == nullptr
    expect PlayerInfo->Gold == initial - 1000
    expect P1->IsBreedReady(now) == false

TEST: ClaimChild_BeforeReady → SlotNotReady (슬롯 유지)
TEST: ClaimChild_AfterReady → 슬롯 비워짐 + 컬렉션 등록됨

TEST: SaveLoad_SlotPersistence_RoundTrip
    슬롯 진행 중 → Save → 메모리 클리어 → Load → 슬롯 상태 유지

TEST: SpeedUpSlot_ReducesRemainingTime
```

## 5.14 잠정값 (모두 ConstantTable로 이동)

| 키 | 잠정값 | 설명 |
|---|---|---|
| `Breeding_Gold_Cost` | 1000 | 교배 1회 골드 |
| `Breeding_Essence_Cost` | 3 | 교배 1회 essence |
| `Breeding_Essence_Type` | General | essence 타입 |
| `Breeding_Time_1G_Seconds` | 3600 | 1G 부모 시간 (1h) |
| `Breeding_Time_2G_Seconds` | 7200 | 2G 부모 시간 (2h) |
| `Breeding_Time_3G_Seconds` | 14400 | 3G 부모 시간 (4h) |
| `Breeding_Slot_Count` | 3 | 슬롯 수 |
| `Player_Initial_Gold` | 10000 | 신규 사용자 초기 골드 |
| `Player_Initial_Essence` | 30 | 신규 사용자 초기 essence |

총 슬롯 시간 = 양친 시간 합산. 최소 2h (1G+1G), 최대 8h (3G+3G).

## 5.15 미결정 / 다른 시스템 의존

- **자원 획득 경로**: 매치 보상 / 일일 미션 — 매치 시스템 단계
- **가챠 시스템**: 별도 명세 (`DeductResources` + `AddHero` 재사용)
- **영입 시장 시스템**: Football Manager 패턴, 별도 명세
- **시드 발급**: MVP `FMath::Rand()`. 향후 서버 hash 기반 (P1Id ^ P2Id ^ timestamp)
- **SpeedUpSlot BM 흐름**: v1엔 시그니처만, BM 시점에 자원 차감 통합
- **다중 essence 사용 시점**: v1 General 단독. 향후 속성 시스템 도입 시 확장
- **SaveGame 슬롯 단일**: `FantasyManagerSlot0`. 다중 슬롯 지원 X
- **SaveGame 백업/롤백**: 파일 손상 대비. v1 단순 (백업 X)
- **매치 진입 시 데이터 위임**: GameInstanceSubsystem → APlayerState. 매치 시스템 단계
- **튜토리얼 시스템**: MVP 미구현. ConstantTable 초기값 직접 부여. 실제 출시 시 튜토리얼이 자원 지급

## 5.16 §1~§5 통합 흐름

```
1. 게임 시작:
   GameInstance 초기화
   → UGameDataSubsystem::LoadAllTables (Character/Allele/Constant)
   → UPlayerInfoSubsystem::LoadFromFile (자원/사용자)
   → UHeroCollectionSubsystem::LoadFromFile (영웅 컬렉션)
   → UBreedingSlotSubsystem::LoadFromFile (진행 중 슬롯)
   첫 실행: PlayerInfo 신규 생성 (ConstantTable Initial 값)

2. 가챠 (별도 명세):
   GachaSubsystem::Draw → CharacterTable 랜덤 → UHeroInfo 1세대
   → DeductResources + AddHero + Save

3. 교배 시작 (§5):
   UI: 슬롯 선택 → 부모 선택 → CanBreed → RequestBreed
   → BreedChild (§2) → 슬롯 보관 → 자원 차감 + 양친 쿨다운 + Save

4. 교배 완료 (§5):
   UI: 슬롯 카운트다운 0 → "수령" 클릭 → ClaimChild
   → 자식을 HeroCollection으로 이동 → Save

5. 매치 진입 (별도 명세):
   덱 선택 → 매치 시스템 데이터 위임

6. 게임 종료:
   각 Subsystem::Deinitialize → 최종 SaveToFile
```
