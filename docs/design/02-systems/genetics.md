# 유전 시스템 (Genetics)

> 초안 완료. 2026-05-15. 세부 수치(N값, 자원 종류, 쿨다운 길이 등)는 명세 단계에서 결정.

## 디자인 목표
- "내가 영입한 영웅"이 아니라 **"내가 키워낸 영웅"** 으로 덱을 짜는 감각 제공
- 세대를 거듭할수록 어떤 형질이 발현될지 **예측이 어려워지는** 다이내믹
- 한번 가계에 들어온 형질은 **사라지지 않고 보존됨** — 수 세대 후 우연히 다시 발현될 수 있음
- 매치 결과 → 매치 밖 행동(브리딩) → 다음 매치의 루프를 닫는 매크로 동기

## Core Pillars와의 연결
- **Pillar 3 (Bred, Not Just Drawn)**: 이 시스템의 정체성 = 이 시스템 자체
- **Pillar 1 (Layered Tactics, 덱 빌딩 계층)**: 유전 결과가 덱 빌딩의 재료가 됨
- **Pillar 2 (Read & Adjust)**: 외형 = 전략 신호 (덱 1캐릭 제한과 결합)

## 메커니즘

### 1. 유전되는 항목과 모델

| 항목 | 유전 모델 | 비고 |
|---|---|---|
| **기본 스탯** (HP, 공격, 방어 등) | **통째 50:50** | 부모 한쪽의 스탯 세트를 통째로 복제 |
| **외형** | **통째 50:50, 스탯과 묶음** | 외형 ID = 전략 신호. 덱에 동일 외형 ID는 1명만 |
| **성격** | **인자 풀 누적 + 가중 발현** | 아래 §2 참조 |
| **기본 스킬** | **인자 풀 누적 + 가중 발현** | 아래 §2 참조 |
| **리더 자질** | **인자 풀 누적 + 가중 발현** | 아래 §2 참조. 리더로 지정됐을 때만 쓰임 (`deck-leader.md`, 2026-11-25) |

> 스탯과 외형은 묶음으로 처리 — 외형으로 스탯/전략을 시각적으로 추론 가능하게 함.

### 2. 인자 풀 누적 모델 (성격/기본 스킬/리더 자질)

**핵심 규칙**: 자식은 **양친의 인자 풀을 모두 합쳐서** 보유함. (정통 멘델의 "양친에서 1개씩"이 아님)

예시:
- 1세대 (가챠/영입): 동형접합 → `[A, A]` 2개
- 2세대 (1G × 1G): `[A,A]` + `[a,a]` = `[A,A,a,a]` 4개
- 3세대 (2G × 1G): `[A,A,a,a]` + `[A,a]` = `[A,A,A,a,a,a]` 6개
- 영웅의 인자 개수 = 부모 인자 개수의 합

### 3. 발현 규칙 — (A) 이분법 + 가중 추첨 (확정)

영웅이 인자 풀을 갖고 있을 때, **태어날 때 하나의 인자**가 발현되어 고정됨(출생 스냅샷 ADR — 2026-11-25 정정, 옛 문구 "매치마다"). 발현 방식은 다음과 같다:

**규칙**:
- csv에 인자마다 `dominant` 또는 `recessive` 라벨 부여
- 가중치: **dominant = 3, recessive = 1**
- 풀 안의 각 인자에 가중치를 곱해 합산 후 **가중 무작위 추첨**으로 1개 발현

**예시 1 — 가장 단순한 시나리오 (1세대 × 1세대)**
- P1 (가챠): `[공격적, 공격적]` (둘 다 우성)
- P2 (가챠): `[방어적, 방어적]` (둘 다 열성)
- 2세대 자식 풀: `[공격적, 공격적, 방어적, 방어적]`
- 가중치 합 = (3+3) + (1+1) = 8
- 발현 확률: 공격적 6/8 = **75%**, 방어적 2/8 = **25%**
- → 사용자가 처음 말한 "우성 75% / 열성 25%" 직관과 자연스럽게 일치

**예시 2 — 다세대 누적 풀**
- 영웅의 성격 풀: `[공격적, 공격적, 신중, 방어적, 방어적, 균형]` (6개)
- csv: 공격적/신중 = dominant, 방어적/균형 = recessive
- 가중치: 공격적 6 (3×2), 신중 3, 방어적 2 (1×2), 균형 1 → 합 12
- 발현 확률: 공격적 50%, 신중 25%, 방어적 16.7%, 균형 8.3%

### 3-1. 확장 경로: (B) Dominance Rank — 추후 검토

게임 깊이가 부족하다고 판단되면 (B)로 마이그레이션 가능. 데이터 변환만 하면 코드 분기로 즉시 전환됨.

**(B) 규칙 (확장 시)**:
- csv 컬럼 `dominance`(dominant/recessive) → `dominance_rank`(1~N 정수)로 변경
- 가중치 = `(maxRank - rank + 1)`로 계산
- 마이그레이션 룰 예시: dominant → rank 1~3 영역, recessive → rank 4~N 영역
- 인자별 미세 차별화 가능 (예: 같은 우성 안에서도 "공격적 > 신중 > 침착" 식 순위)
- 단점: 사용자가 처음 의도한 75:25 직관이 깨짐 (Aa × Aa 자식이 우성:열성 66.7:33.3 등으로 변함)

**(B)로 마이그레이션을 검토할 트리거**:
- 인자 종류가 15개 이상으로 늘어나서 "단순 우성/열성 2분"으로는 차이 표현이 부족할 때
- 메타 분석에서 "특정 인자가 너무 자주 발현된다 / 너무 안 발현된다"는 패턴이 강하게 나올 때
- 디자이너가 인자별 미세 튜닝을 자주 원하게 될 때

**(B)의 변형 (rank 중복 허용)**: 여러 인자가 동일 rank 가능 → (A)와 (B)의 중간 형태로 그룹화된 우선순위 관리. 마이그레이션 시 검토.

### 3-2. 인자 강도 (Trait Intensity) — 풀 보유량이 전술에 영향

발현된 인자(예: 성격=공격적)는 영웅이 가진 단일 표현형. 단순히 0/1로 "이 성격을 가짐/안 가짐"만 표현하면, 풀 누적 모델이 매치 안에서는 의미를 잃음. 따라서:

**원칙**: 발현된 인자의 **전술 영향력**이 영웅의 풀 내 해당 인자 **보유량에 비례**.

- 영향력은 **"데미지 강화"가 아님**. P2W 우려를 피함
- 영향력은 **"전술 수행 빈도/강도"**에 작용
- 예: 발현=공격적인 두 영웅이 있을 때, 공격적 인자를 8개 보유한 영웅이 2개 보유한 영웅보다 공격 전술을 더 자주(또는 더 결단력 있게) 수행

**구체 공식 (잠정 / 전술 시스템 디자인 시 확정)**:
```
전술_X_가중치 = 기본_가중치 × (1 + 해당_인자_보유량 × α)
```
α 값과 적용 곡선(선형/로그/지수)은 명세 단계 + 플레이테스트로 튜닝.

**효과**:
- 매치 시작 시 클라이언트가 영웅의 풀 데이터(개수 정보)를 받아야 함 → 네트워크 페이로드에 포함
- 깊은 가계의 영웅 = "성격이 더 뚜렷하게 드러나는 영웅"이라는 게임적 표현
- 풀 누적 모델이 매치 밖(가계 시각화)과 매치 안(전술 강도) 양쪽에서 의미를 가짐

> 자세한 결정 근거: `decisions.md` "인자 강도" ADR 참조 (2026-05-15).

### 4. 우성/열성 데이터 (.csv)

**파일 분리**:
- `personality_dominance.csv` — 성격 인자
- `skill_basic_dominance.csv` — 기본 스킬 인자

**ID 규칙**: 모든 기획 테이블의 ID는 **int32** (ADR 2026-05-19 참조).

**형식 (확정 — (A) 이분법용)**:
```csv
allele_id,allele_name,dominance
1,공격적,dominant
2,신중,dominant
3,침착,dominant
4,방어적,recessive
5,균형,recessive
6,충동,recessive
7,비겁,recessive
```

```csv
allele_id,allele_name,dominance
1,강타,dominant
2,화염구,dominant
3,치유,dominant
4,방어막,recessive
5,가속,recessive
6,독격,recessive
7,도발,recessive
```

> personality와 skill의 ID는 각자 독립적인 네임스페이스. 같은 1이라도 테이블이 다르면 다른 인자.

**CharacterTable.csv** (1세대 영웅 카탈로그):
```csv
character_id,name,mesh_path,base_hp,base_attack,base_defense,base_speed,initial_personality_id,initial_skill_id
1,오크 전사 그라르,/Game/Meshes/Orc.Orc,1000,80,50,100,1,1
2,엘프 궁수 리나,/Game/Meshes/Elf.Elf,800,90,40,120,3,2
3,인간 마법사 칼,/Game/Meshes/Human.Human,700,100,30,90,2,2
```

UE에서는 `UDataTable` 또는 CSV 파서로 로드. 위 예시는 잠정값 — 실제 라인업은 명세 단계에서 확정.

**(B) 확장 시 형식** (참고):
```csv
allele_id,allele_name,dominance_rank
1,공격적,1
2,신중,2
3,침착,3
4,방어적,4
...
```

### 5. 1세대 영웅의 유전 모델
- 가챠/영입으로 등장하는 모든 영웅은 **동형접합**(`[A,A]`)
- 미발현 인자(숨은 형질) 없음
- "복권" 효과는 가챠 자체의 무작위성으로 충분

### 6. 돌연변이 / 재추첨
- **v1 (구현)**: 자식의 **기본 스킬이 강화 변이**되어 발현될 확률 (확률 값 = 명세 단계 결정)
- **v2 후보 (기록)**: 부모 풀에 없는 형질도 낮은 확률로 등장 — 게임 깊이 ↑ 가능성 있으나 v1엔 제외
- **v2 BM 후보**: 특정 인자만 **유료 재추첨** 가능 — 돌연변이로 강화된 인자는 보존하면서 다른 인자만 다시 발현시키는 식. 출생 시 1회 고정 원칙을 보존하면서도 BM 옵션으로 제공

### 7. 세대 상한 (N)
- **규칙**: "N-1세대를 부모로 갖는 N세대 영웅은 부모로 사용 불가"
- 즉 **N세대가 가계의 최종 세대**, N+1은 존재 불가
- 게임적 효과: 가계의 자연 종료 + 인자 풀 폭발 방지
- **N = 4 (확정, 2026-05-15)** — 4세대 영웅 풀 크기 최대 16개
- 근친 방지 룰은 별도로 두지 않음 — N세대 상한이 자연스럽게 가계 사이클을 강제

세대별 풀 크기(이론적 최대):
| 세대 | 풀 크기 (양친 모두 같은 세대일 때) |
|---|---|
| 1 (가챠/영입) | 2 (동형접합) |
| 2 (1G × 1G) | 4 |
| 3 (2G × 2G) | 8 |
| 4 (3G × 3G) — 가계 최종 | 16 |

### 8. 부모 영웅의 운명 (교배 액션 비용)
- **무한 사용** (영웅은 죽지 않음, 은퇴 없음)
- 교배 시 **자원 소모**:
  - **골드** (기본 화폐, 모든 영입/교배 공통)
  - **혈통 에센스 (Heritage Essence)** — 교배 전용 특수 자원. **여러 종류 가능**(개정 2026-10-12 — 구현 과정에서 종류가 늘어날 수 있다고 판단, 이전 "단일 1종" 번복). 종류는 **데이터로 정의**(`EssenceTypeTable`, 코드 수정 없이 행 추가). **v1 데이터 = `General` 1종**. 매치 보상 / 이벤트 / 영웅 해방 등에서 획득
  - 교배가 어떤 종류를 소모하는지 = ConstantTable `Breeding_Essence_Type`(v1 = General). 세대·클래스별로 다른 종류가 필요해지면 비용 테이블로 확장
  - **비용은 세대 무관 일정** (잠정값: 골드 1000 + 혈통 에센스 3)
- 교배 후 **쿨다운**: **8시간 (잠정)** — 양친 모두에 적용, 한 명이라도 쿨다운 중이면 교배 불가
- 모든 잠정값은 플레이테스트로 튜닝

### 9. 덱 빌딩 제약
- 한 덱에 **동일 외형 ID는 1명만** 포함 가능
- 외형은 스탯과 묶여 있으므로 = 동일 스탯 세트는 1명만
- 다양성 강제 + 외형이 전략 신호로 작동

### 10. 가계도 UX
- **부모 디테일 페이지 없음** — 1세대는 부모 없고 부모 영웅이 삭제될 수도 있어 일관성 어려움
- 가계도는 부모 스냅샷 데이터만 표시: 외형(`CharacterId` lookup) / 이름 / 세대 / 풀 사이즈
- 같은 `CharacterId` 인스턴스 구분은 안 함 — 가계도는 "어떤 종족이 조상이었는지" 수준의 추적

## 데이터 모델 (C++)

> 자세한 결정 근거: `decisions.md`의 Server-Authoritative / 네트워크 전송 / 부모 스냅샷 / **데이터 표현 규약** ADR 참조.
>
> **명명 규칙** (ADR 2026-05-19):
> - `Data` 접미사 = 기획 테이블 struct (정적)
> - `Info` 접미사 = 런타임 인스턴스 (동적)
> - 기획 테이블 참조 ID는 `int32`, 인스턴스 ID는 `FGuid`

### `FAllelePool` (USTRUCT)
인자 풀. `TMap<int32, int32>`로 **AlleleId → 개수** 저장.

```cpp
USTRUCT(BlueprintType)
struct FANTASYMANAGER_API FAllelePool
{
    GENERATED_BODY()

    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics")
    TMap<int32, int32> Alleles;   // AlleleId → 개수

    int32 TotalCount() const;
    static FAllelePool Merge(const FAllelePool& A, const FAllelePool& B);
};
```

### `FParentSnapshot` (USTRUCT)
부모 정보의 출생 시점 스냅샷 (부모 삭제 후에도 정보 유지). DisplayName은 CharacterTable에서 lookup 가능하므로 제거.

```cpp
USTRUCT(BlueprintType)
struct FANTASYMANAGER_API FParentSnapshot
{
    GENERATED_BODY()

    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics") int32 CharacterId;        // CharacterTable.csv ID
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics") int32 ExpressedPersonality;
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics") int32 ExpressedBasicSkill;
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics") int32 Generation;
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics") int32 PersonalityPoolSize;
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics") int32 BasicSkillPoolSize;
};
```

### `FHeroGeneticInfo` (USTRUCT)
영웅의 유전 정보 (출생 시 결정된 발현형 + 풀 + 가계). 외형/스탯은 `CharacterId` 하나로 통합 (부모 한쪽에서 통째 50:50).

```cpp
USTRUCT(BlueprintType)
struct FANTASYMANAGER_API FHeroGeneticInfo
{
    GENERATED_BODY()

    // 외형/스탯 묶음 (CharacterTable lookup)
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics") int32 CharacterId;

    // 출생 시 1회 결정된 발현형
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics") int32 ExpressedPersonality;
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics") int32 ExpressedBasicSkill;

    // 인자 풀 (다음 세대 전달용)
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics") FAllelePool PersonalityPool;
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics") FAllelePool BasicSkillPool;

    // 가계 정보 (1세대면 Parent1/Parent2 빈 스냅샷)
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics") int32 Generation;
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics") FParentSnapshot Parent1;
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics") FParentSnapshot Parent2;

    // 서버 결정성 / 검증용
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics") int32 BirthSeed;
};
```

### `UHeroInfo` (UObject)
영웅의 런타임 영속 인스턴스. UI에서 직접 참조하므로 UObject로 둠.

```cpp
UCLASS(BlueprintType)
class FANTASYMANAGER_API UHeroInfo : public UObject
{
    GENERATED_BODY()

public:
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Hero") FGuid HeroId;
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Hero") FGuid OwnerPlayerId;
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Hero") FString DisplayName;
    // ↑ 비어있으면 CharacterTable의 기본 이름 사용

    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics") FHeroGeneticInfo Genetic;

    // 진행 상태
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Hero") int32 Level;
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Hero") int32 Experience;

    // 장비 (equipment.md 참조)
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Equipment") TArray<FEquipmentSlot> Equipment;

    // 교배 쿨다운 (서버 시각 기준)
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Genetics") FDateTime BreedCooldownEndsAt;
};
```

### `AHeroPawn` (APawn)
매치 중 씬에 배치되는 영웅 인스턴스. 영속 데이터(`UHeroInfo`)와 분리.

```cpp
UCLASS()
class FANTASYMANAGER_API AHeroPawn : public APawn
{
    GENERATED_BODY()

public:
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Hero")
    TObjectPtr<UHeroInfo> SourceInfo;

    // 매치 중 상태 (HP, 쿨다운, 위치 등)
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Combat") float CurrentHP;
    // ... 전투 컴포넌트들
};
```

### `UGeneticsSubsystem` (UGameInstanceSubsystem)
**서버 권한 서비스**. 교배/발현/csv 로드. 클라이언트에선 호출 불가.

```cpp
UCLASS()
class FANTASYMANAGER_API UGeneticsSubsystem : public UGameInstanceSubsystem
{
    GENERATED_BODY()

public:
    // 부모 둘로 자식 생성 (서버에서 호출, 시드 기반 결정성)
    UHeroInfo* BreedChild(const UHeroInfo* Parent1, const UHeroInfo* Parent2, int32 Seed);

    // 풀에서 인자 발현 추첨 (가중 추첨)
    int32 ExpressFromPool(const FAllelePool& Pool, const UDataTable* DominanceTable, int32 Seed);

    // CSV → UDataTable 로드
    void LoadDominanceTables();

private:
    UPROPERTY() TObjectPtr<UDataTable> CharacterTable;
    UPROPERTY() TObjectPtr<UDataTable> PersonalityDominance;
    UPROPERTY() TObjectPtr<UDataTable> SkillBasicDominance;
};
```

## C++ / Blueprint 분담
- **C++**: 위 USTRUCT/UCLASS 모두. 데이터 모델, 서버 로직, 결정성 RNG, CSV 로드
- **Blueprint**:
  - 교배 UI 위젯 (WBP_BreedingScreen)
  - 가계도 시각화 위젯 (WBP_Pedigree)
  - 자원/쿨다운 표시
  - 발현 결과 연출 (이펙트, 사운드)

## 의존성
- **의존**: 영웅 데이터 모델 (UHero base class), 자원 시스템, 시간/쿨다운 시스템
- **사용처**: 자동전투 시스템 (발현된 성격/스킬 사용), 덱 빌딩 UI, PvP 매칭 (재현성)
- **외부 모듈**: 없음 (자체 구현)

## Open Questions
- [ ] **인자 강도 공식 (Trait Intensity)** — 풀 보유량 → 전술 가중치 매핑 공식. α값 / 적용 곡선(선형/로그/지수). 전술 시스템 디자인과 함께 결정
  - 성격의 전투 효과(발현 성격 1개 기준)는 `hero-roster.md` §4에서 정함 (2026-12-09). 인자 강도는 3단계로 R5에 포함(2026-12-16 ADR).
- [ ] **돌연변이 v1**: 기본 스킬 강화의 구체적 효과와 확률
- [ ] **혈통 에센스 획득 경로**: 매치 보상량 / 이벤트 빈도 / 영웅 해방 메커니즘
- ⏸ **에센스 종류 구성** (2026-10-12 다종 개정): 어떤 종류를 둘지(클래스별? 속성별? 등급별?) · 종류별 획득 경로 · 교배 비용에서 어떤 종류를 쓸지(세대/클래스 연동 여부). v1 = General 1종. **decide-by**: 두 번째 에센스 종류가 기획에 등장할 때
- [ ] **외형 ID 풀 크기**: 영웅 풀 크기와 어떻게 매핑? 가챠/유전 단계에서 충돌 빈도?
- [ ] **자식 외형/스탯의 변형 여부**: 부모 한쪽의 정확 복제? 약간의 변형 허용?
- ⏸ **교배 장치 확장 (포켓몬 교배 조사, 2026-12-09)** — ① 조합 발현: 부모 풀에 특정 두 인자가 있으면 낮은 확률로 교배 전용 스킬(v2 "부모 풀에 없는 형질"의 구체화) ② 유전 고정 에센스: 에센스 종류별로 성격/몸체 등 하나를 고정(에센스 다종 ⏸·유료 재추첨 BM과 연결) ③ 색 변이(틴트 재사용) ④ 개체치(스탯 편차 유전 — 위 "자식 스탯 변형"과 같은 축). 알 그룹(교배 궁합)은 제외. **decide-by**: 브리딩 트랙 시작 때(영웅 풀 확장 뒤).
- [ ] **잠정값 튜닝**: 골드 1000 / 에센스 3 / 쿨다운 8시간 — 플레이테스트 단계에서 결정
- [ ] **(v2 후보)** 돌연변이로 부모 풀에 없는 형질 등장
- [ ] **(v2 BM 후보)** 유료 인자 재추첨 — 디자인/가격 결정

## 범위 외 (v1)
- 부모에 없는 형질이 등장하는 진짜 돌연변이
- 환경/이벤트 기반 인자 변화
- 능동적 인자 편집 (유저가 인자 선택 가능하게 하는 시스템)
- 인자 거래/시장

## 구현 상태
- **명세**: 디자인 초안 합의됨. 구현 명세 미작성
- **명세 위치**: `docs/specs/genetics.md` (작성 예정)
- **마지막 업데이트**: 2026-05-15
