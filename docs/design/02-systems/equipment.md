# 장비 시스템 (Equipment) — 자리잡기

> ⚠ 디자인 초기. 메커니즘 대부분 미정. 영웅 데이터 모델에 슬롯/스킬 부여만 자리 잡힘 (2026-05-15).

## 디자인 목표
- 영웅의 기본 스킬(유전) 외에 **장비로 추가 스킬을 부여**할 수 있게 함
- 가챠/유전 외에 영웅 강화의 또 다른 축 제공
- PvP 메타에서 "같은 영웅이라도 장비 조합이 다르면 다른 전술"이 가능하게 함
- 매니저 게임 특유의 "운영 결정" 깊이 강화

## Core Pillars와의 연결
- **Pillar 1 (Layered Tactics)**: 영웅 작전 계층에 "어떤 장비를 끼울까"가 추가됨
- **Pillar 2 (Read & Adjust)**: 상대의 장비 셋업을 추리해 카운터 가능

## 메커니즘 (잠정)

### 1. 슬롯 구조
영웅마다 정해진 장비 슬롯들. 슬롯 수와 종류 미정 (잠정 3종):
- **무기 (Weapon)**
- **갑옷 (Armor)**
- **악세서리 (Accessory)**

### 2. 장비 → 추가 스킬
각 장비는 **0개 이상의 추가 스킬**을 영웅에게 부여.
- 예: "화염검"을 끼면 "화염베기" 스킬이 추가됨
- 영웅의 기본 스킬(유전 발현)과는 별개로 작동

### 3. 데이터 구조 (영웅 데이터 모델과의 연결)

```cpp
UENUM(BlueprintType)
enum class EEquipmentSlotType : uint8
{
    Weapon,
    Armor,
    Accessory
    // 추가 슬롯은 본 시스템 디자인 완성 시 결정
};

USTRUCT(BlueprintType)
struct FANTASYMANAGER_API FEquipmentSlot
{
    GENERATED_BODY()

    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Equipment")
    EEquipmentSlotType SlotType;

    // 빈 슬롯이면 NAME_None
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Equipment")
    FName EquipmentId;

    // 이 장비가 부여하는 스킬 ID 목록 (장비 정의에서 로드됨)
    UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="Equipment")
    TArray<FName> GrantedSkillIds;
};
```

`UHeroData`가 `TArray<FEquipmentSlot> Equipment`를 보유.

## C++ / Blueprint 분담
- **C++**: 슬롯 데이터, 장착/해제 로직, 스킬 부여, 서버 권한 (이주 시점에 결정)
- **Blueprint**: 장비 UI, 비주얼 변형(메시 변경 등)

## 의존성
- **의존**: 영웅 데이터 모델 (`UHeroData`), 스킬 시스템 (미정)
- **사용처**: 자동전투(추가 스킬 사용), 덱 빌딩 UI, 영입 시장(장비 거래 여부 미정)

## Open Questions
- [ ] 슬롯 수와 종류 (3종으로 충분? 신발/투구/반지 등 추가?)
- [ ] **장비 자체의 획득 방법**: 가챠? 영입 시장? 매치 보상? 별도 시스템?
- [ ] **장비 강화/제련** 시스템 도입 여부
- [ ] **장비도 유전될까?** 부모의 장비가 자식에게 상속되는가? → 안 됨이 기본 가정 (장비는 탈착 가능한 외부 자원)
- [ ] **장비 스킬 vs 기본 스킬 우선순위**: 둘 다 자동전투에서 발동 조건이 충돌하면 어떤 게 우선?
- [ ] **PvP 공정성**: 비싼 장비 = 강함이 되면 P2W 우려. 어떤 안전장치?
- [ ] **장비별 영웅 호환성**: 모든 영웅이 모든 장비 착용 가능? 종족/직업 제한?
- [ ] **장비 메시 / 외형**: 장비가 외형에 시각적으로 반영되는가? (현재 외형 = 부모 유전이라 충돌 여지)

## 범위 외 (v1 후보)
- 장비 강화 / 제련 / 분해
- 세트 효과 (특정 장비 조합 시 추가 효과)
- 장비 거래 / 시장
- 장비 자체에 인자가 붙어서 유전되는 시스템

## 구현 상태
- **명세**: 자리잡기만 완료 (슬롯 구조 + 추가 스킬 부여 컨셉)
- **명세 위치**: `docs/specs/equipment.md` (디자인 완성 후 작성 예정)
- **마지막 업데이트**: 2026-05-15
