> Archived from `docs/specs/genetics.md` on 2026-05-19 — status: implemented.
> This is an immutable snapshot. The living spec may differ.

---

# 유전 시스템 구현 명세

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

# §2~§5 — 미작성

다음 세션에 §1 구현 검증 후 작성 시작.
