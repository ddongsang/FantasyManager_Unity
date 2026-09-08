# 메타 사이클 (덱빌딩 + 컬렉션 + 재화 HUD + 브리딩 UI) — 구현 명세

> design `docs/design/02-systems/meta-cycle.md`의 **v1 구현 범위**를 코드로 옮기는 spec.
> **범위**: §3 덱빌딩(라인업+배치+전술 프리셋) / §5 컬렉션 뷰 / §6 화면별 재화 HUD / **§15 브리딩 UI**(2026-07-24 추가).
> **범위 밖**(design엔 있으나 이 spec 아님): 가챠/영입(hero-acquisition 완료) · 상점(v2) · 밴픽/20 로스터(v2 동기 PvP).
> 작성: 2026-07-21 → 사용자 결정 반영. 아키텍처 결정: **덱빌딩 = 전용 경량 맵 + `ADeckEditGameMode : AMatchGameMode` 상속(분기 없이 formation 코드 재활용)** / **프리셋 = 라인업+배치+전술 통째, 3슬롯**(미저장 슬롯 전환 시 확인 팝업) / **컬렉션 = 클래스+등급 필터, 획득·등급·세대 정렬**(등급 = `CharacterTable.Grade` 단일 소스, 획득순 = hero `AcquiredAt` 타임스탬프) / **재화 HUD = 화면별 필요 재화만**.

---

## 1. 시스템 개요 + 컴포넌트

### 1.1 재활용 (기존 코드 그대로)
| 컴포넌트 | 재활용 내용 |
|---|---|
| `UFormationTacticSetupWidget` | `EMatchSetupWidgetMode`에 **DeckEdit** 추가(Setup/TacticEdit에 이은 3번째 모드). 라인업 리스트/드래그 배치/HeroDetailPanel 전부 재사용 |
| `AMatchGameMode` | 라인업 API(AddHeroToPlayerLineup/RemoveHeroFromPlayerLineup/GetPlayerLineupPawns) · 드래그 5종(BeginNewPlacementDrag/BeginRelocateDrag/UpdateDragPosition/CommitDrag/CancelDrag) · MoveLineupPawnToWorldPos · ResolveSpawnClass · 배치구역(IsInPlayerZone/SpawnPlacementZoneIndicator) — **상속으로 물려받음** |
| `UHeroCollectionSubsystem` | `GetAllHeroes()` / `GetHero(FGuid)` / `GetHeroesByCharacterId(int32)` — 컬렉션 뷰 데이터 소스 |
| `UPlayerInfoSubsystem` | `OnGoldChanged`/`OnGemChanged`/`OnTicketChanged`/`OnEssenceChanged` delegate + `Gold`/`Gem`/`GachaTicket` — 재화 HUD 바인딩 |
| `UFantasyManagerSaveGame` | 프리셋 필드 추가(§2.2) — 기존 단일 슬롯 `FantasyManagerSlot0` 공유 |
| `AHeroPawn` | `TacticSlots`(TArray<FTacticSlot>) / `HeroRole`(FHeroRoleAssignment) / `SourceInfo`(UHeroInfo*) — 프리셋 직렬화 소스 |

### 1.2 신규
| 컴포넌트 | 종류 | 역할 |
|---|---|---|
| `FDeckHeroEntry` / `FDeckPreset` | USTRUCT (`Deck/DeckPreset.h`) | 프리셋 직렬화 표현 (§2.1) |
| `UDeckPresetSubsystem` | GameInstanceSubsystem (`Deck/DeckPresetSubsystem.h`) | 프리셋 3개 보관/저장/로드 + LastUsed 추적 (§2.3) |
| `ADeckEditGameMode` | AMatchGameMode 상속 (`Deck/DeckEditGameMode.h`) | 덱빌딩 진입/저장. formation 코드 상속 재활용 (§3) |
| `UCollectionScreenWidget` | UCommonActivatableWidget (`UI/Collection/`) | 컬렉션 뷰 + 필터/정렬 (§5) |
| `UCollectionEntryWidget` | UUserWidget (`UI/Collection/`) | TileView 엔트리 1칸 (§5) |
| `UHeroDetailScreenWidget` | UUserWidget (`UI/Collection/`) | 영웅 상세(스탯/인자풀/가계도) (§5.3) |
| `UCurrencyBarWidget` | UUserWidget (`UI/Common/`) | 화면별 재화 바 — 표시할 재화를 데이터로 지정 (§6) |
| `UConfirmPopupWidget` | UCommonActivatableWidget (`UI/Common/`) | 확인/취소 모달 — 미저장 프리셋 전환 확인 (§4.3). 재사용 |
| `DeckEdit_Default.umap` | 맵 (에디터 작업) | 지면 + 쿼터뷰 카메라만, 전투 환경 자산 없음 (§3.1) |

---

## 2. 데이터 모델

### 2.1 프리셋 USTRUCT (`Deck/DeckPreset.h`)
```cpp
// 영웅 1명의 프리셋 항목 — FDefenderSetup(Heroes+StartPositions+HeroRoles 1:1)과 동형 + TacticSlots 추가.
USTRUCT()
struct FANTASYMANAGER_API FDeckHeroEntry
{
    GENERATED_BODY()

    UPROPERTY() FGuid HeroId;                    // 컬렉션 참조 (인스턴스 ID, ADR 2026-05-19)
    UPROPERTY() FVector StartPosition = FVector::ZeroVector;   // 배치 좌표
    UPROPERTY() FHeroRoleAssignment HeroRole;    // 역할 3축 (Position/Target/Reaction)
    UPROPERTY() TArray<FTacticSlot> TacticSlots; // 작전 슬롯 (최대 8)
};

// 프리셋 1개 (슬롯 1칸).
USTRUCT()
struct FANTASYMANAGER_API FDeckPreset
{
    GENERATED_BODY()

    UPROPERTY() bool bInUse = false;             // 저장된 프리셋 존재 여부 (빈 슬롯 구분)
    UPROPERTY() FString DisplayName;             // "프리셋 1" 기본 (v1 편집 X, 슬롯 인덱스 기반)
    UPROPERTY() TArray<FDeckHeroEntry> Heroes;   // 라인업 (최대 5)
    UPROPERTY() int32 TeamInstructionPresetId = 0; // 팀지침 — v1 placeholder(비기능), 예약 필드
};
```
- **팀지침**: design상 프리셋에 포함되나 v1 팀지침은 비기능 placeholder(FormationTacticSetup `Cmb_Stance` 등). → `TeamInstructionPresetId`만 예약, v1엔 항상 0. (`FDefenderSetup.TeamInstructionPresetId` 미러)

### 2.2 SaveGame 확장 (`UFantasyManagerSaveGame`)
```cpp
// === 덱 프리셋 (UDeckPresetSubsystem, meta-cycle spec §2) ===
UPROPERTY(SaveGame) TArray<FDeckPreset> DeckPresets;   // 크기 = MaxPresets(3). 빈 슬롯도 채워둠(bInUse=false)
UPROPERTY(SaveGame) int32 LastUsedPresetIndex = 0;      // 매치 진입 기본 프리셋 (§4.2)
```

### 2.3 `UDeckPresetSubsystem` (GameInstanceSubsystem)
`UPlayerInfoSubsystem` 영속화 패턴 미러 — Initialize에서 LoadFromFile, 변경 시 SaveToFile.
```cpp
// 조회
int32 GetMaxPresets() const;                       // ConstantTable Deck_MaxPresets (fallback 3)
const FDeckPreset& GetPreset(int32 Index) const;   // 범위 밖이면 빈 static
bool IsPresetValid(int32 Index) const;             // IsValidIndex && bInUse
int32 GetLastUsedIndex() const;

// 수정 (SaveToFile 내부 호출)
void SavePreset(int32 Index, const FDeckPreset& Preset);  // 저장 + LastUsed=Index + Broadcast
void SetLastUsedIndex(int32 Index);

// 덱빌딩 진입 인자 (world 경계 넘김 — OpenLevel 후 GameMode가 읽음, §10)
int32 PendingEditIndex = 0;   // 로비 덱 버튼이 설정, ADeckEditGameMode::BeginPlay가 소비

// 영속화
void LoadFromFile();  void SaveToFile();

// delegate
UPROPERTY(BlueprintAssignable) FOnDeckPresetsChanged OnPresetsChanged;  // 슬롯 버튼 UI 갱신
```
- `Dede_MaxPresets` → **오타 방지**: ConstantTable 키 = `Deck_MaxPresets`. fallback 3.
- 첫 실행 시 `DeckPresets`를 크기 3으로 초기화(전부 bInUse=false).

### 2.4 기존 타입 확장 (의존)
- **CharacterTable — `Grade` 컬럼 추가** (사용자 결정 2026-07-21): 등급은 **캐릭터 고유 속성 = CharacterTable 단일 소스**(가챠/영입 풀 테이블에 두는 건 부자연스럽다는 사용자 지적). `FCharacterData`에 `EHeroGrade Grade` 필드 + CharacterTable.csv 마이그레이션. **모든 영웅이 CharacterId를 가지므로**(1세대 획득 / 브리딩 발현 외형 모두) `CharacterTable[Hero.CharacterId].Grade`로 등급을 일원 조회. **브리딩 영웅 = 발현된 외형(캐릭터)의 등급을 따름**(사용자 결정). ⚠️ hero-acquisition 풀 테이블(GachaBannerCharTable/RecruitPoolTable)의 기존 Grade와 **중복** — v1은 CharacterTable.Grade 신규 추가 + pool Grade 병존(가챠 pity 의존, 두 값 일치 가정). **pool→CharacterTable 파생 통합은 후속**(§12/§14).
- **Hero — `AcquiredAt` 타임스탬프 추가** (사용자 결정 2026-07-21): 컬렉션 획득순 정렬용. `FHeroSaveEntry` + `UHeroInfo`에 `FDateTime AcquiredAt`. 공용 `CreateFirstGenHero`/브리딩 산출 또는 `UHeroCollectionSubsystem::AddHero`에서 `FDateTime::UtcNow()` 기록. 마이그레이션 전 저장분은 기본값(정렬 시 일관 처리).

---

## 3. 덱빌딩 = DeckEdit 흐름

### 3.1 전용 경량 맵 + 상속 GameMode (아키텍처 결정 2026-07-21)
- **`DeckEdit_Default.umap`** (에디터 작업): 지면 plane + **쿼터뷰 카메라**(Match_Default 카메라 세팅 복사) + **`GameMode Override = BP_DeckEditGameMode`**. **전투 환경 자산/몬스터 없음 → 로드 빠름**. (Match_Default 재사용 안 함 — 무거운 로드 + 매치 코드 분기 회피, 사용자 결정)
  - ⚠️ **C++ `ADeckEditGameMode`를 맵에 직접 지정하면 안 된다** (PIE 확인 2026-07-22): `AMatchGameMode` 생성자가 `HUDClass = AMatchHUD`(C++)를 설정하는데, `AMatchHUD`의 위젯 클래스들(`HUDLayoutClass` / `FormationTacticSetupWidgetClass` / `MatchEndWidgetClass`)은 `EditDefaultsOnly`라 **`BP_MatchHUD`에서만 WBP가 지정**돼 있다. C++ 클래스로 진입하면 HUD 레이아웃이 생성되지 않아 **MainStack이 null → 덱빌딩 화면이 아예 뜨지 않는다.** 따라서 **`BP_DeckEditGameMode`(`ADeckEditGameMode` 자식)를 만들고 Class Defaults에서 `HUDClass = BP_MatchHUD`** 를 지정해 그 BP를 맵에 등록한다 — Match_Default가 `BP_MatchGameMode`를 쓰는 것과 동형.
- **`ADeckEditGameMode : public AMatchGameMode`** — 라인업/배치/드래그/배치구역 코드를 **상속으로 전부 재활용**. AMatchGameMode의 라운드/전투/보상 경로엔 **분기 0**(bDeckEditMode 같은 플래그 안 씀). 서브클래스가 **진입(BeginPlay)과 저장만** 추가:
  - `virtual void BeginPlay() override` — 매치 흐름(InitializeMatch의 매칭/적 preset 로드) 대신 **덱빌딩 init**: FormationTacticSetup(DeckEdit 모드) 진입 + 배치구역 인디케이터 spawn + `PendingEditIndex` 프리셋을 편집용 로드(§3.3). self-play TeamB·라운드 진입은 **애초에 트리거 안 함**.
  - `void SaveFormationAsPreset(int32 SlotIndex)` — 현재 필드 → 프리셋 직렬화 + 저장 + 로비 복귀(§3.4).
- **저위험 사전 변경**: AMatchGameMode의 formation 관련 protected 헬퍼 중 서브클래스가 쓰는 것(SpawnPlacementZoneIndicator 등)은 이미 protected. `BeginPlay`를 서브클래스에서 깔끔히 override하려면 AMatchGameMode의 "엔진 begin"과 "매치 init(InitializeMatch)"이 분리돼 있어야 함 — 현재 BeginPlay가 둘을 같이 하면 **매치 init 부분만 별도 protected 메서드로 추출**(로직 불변, 호출 위치만 분리). ue-cpp-implementer가 최소 변경으로 처리.

### 3.2 FormationTacticSetup DeckEdit 모드
`EMatchSetupWidgetMode`에 `DeckEdit` 추가:
```cpp
enum class EMatchSetupWidgetMode : uint8 { Setup, TacticEdit, DeckEdit };
```
- **DeckEdit 모드 동작** = Setup 모드와 거의 동일(라인업 드래그 + 배치 드래그 + HeroDetailPanel 편집 전부 활성) + 아래 차이:
  - **하단 버튼 = "저장"** (Setup의 "Ready"와 배타). `OnReadyClicked`가 WidgetMode 분기 — DeckEdit → `ADeckEditGameMode::SaveFormationAsPreset(CurrentSlot)` / Setup → `ConfirmFormationAndStart()`(기존). (TacticEdit가 이미 모드 분기 하는 패턴 계승)
  - **3슬롯 프리셋 버튼**(§4.3) 표시 — 편집 대상 슬롯 전환.
- **모드 주입**: 기존 `SetWidgetMode(EMatchSetupWidgetMode)` + `AddWidget(Class, InitFunc)` 패턴 그대로(TacticEdit와 동일, match-ui §14.2).

### 3.3 프리셋 편집 로드 (`LoadPresetIntoLineup` — AMatchGameMode에 신설, 부모 공유)
매치 진입(§4.2)과 덱빌딩 둘 다 쓰므로 **부모 AMatchGameMode에 신설**(서브클래스 상속). 분기 아닌 재사용 메서드:
```cpp
UFUNCTION(BlueprintCallable, Category="Match|Formation")
void LoadPresetIntoLineup(int32 PresetIndex);
```
동작: 현재 TeamA 라인업 전부 제거(RemoveHeroFromPlayerLineup 루프) → `UDeckPresetSubsystem::GetPreset(PresetIndex)`의 각 `FDeckHeroEntry`에 대해:
1. `UHeroCollectionSubsystem::GetHero(HeroId)` → 없으면(삭제된 영웅) skip + Warning
2. `AddHeroToPlayerLineup(Hero)` → 반환 pawn
3. `MoveLineupPawnToWorldPos(pawn, Entry.StartPosition)` (배치 복원, 기존 API 재사용)
4. `pawn->HeroRole = Entry.HeroRole; pawn->TacticSlots = Entry.TacticSlots;` (전술 복원)
- 빈 슬롯(bInUse=false)이면 라인업 비운 채 종료(신규 프리셋 작성 상태).

### 3.4 프리셋 저장 (`SaveFormationAsPreset`)
```cpp
void ADeckEditGameMode::SaveFormationAsPreset(int32 SlotIndex);
```
동작: `FDeckPreset P; P.bInUse = true; P.DisplayName = FString::Printf(TEXT("프리셋 %d"), SlotIndex+1);`
`GetPlayerLineupPawns()` 순회 → 각 pawn에서 `FDeckHeroEntry{ pawn->SourceInfo->HeroId, pawn->GetActorLocation(), pawn->HeroRole, pawn->TacticSlots }` Add
→ `UDeckPresetSubsystem::SavePreset(SlotIndex, P)`(SaveToFile + LastUsed=SlotIndex) → `OpenLevel("/Game/Maps/Lobby_Default")`.
- 라인업 0명이면 저장 거부(Warning) — 빈 프리셋 방지. (design: 라인업 ≥1 Ready 규칙과 일관)

---

## 4. 프리셋 저장/로드 + 매치 진입 연동

### 4.1 로비 덱 버튼 → 덱빌딩 진입
- `ULobbyMenuWidget::OnDeckClicked`(신규) → `UDeckPresetSubsystem::PendingEditIndex = GetLastUsedIndex()` → `OpenLevel("/Game/Maps/DeckEdit_Default")`.
- (프리셋 선택은 덱빌딩 화면 안 3슬롯 버튼으로 — 로비에서 선택 단계 없음, 최근 것 편집으로 진입.)

### 4.2 매치 진입 시 최근 프리셋 기본 로드
- `AMatchGameMode::InitializeMatch`가 FormationTacticSetup 진입 직후: `UDeckPresetSubsystem::IsPresetValid(GetLastUsedIndex())`면 `LoadPresetIntoLineup(GetLastUsedIndex())` 호출 → 라인업+배치+전술 자동 복원. 없으면 빈 라인업(기존 동작).
- `bAutoReadyFallback`(PIE 자동 검증)은 프리셋보다 우선 — 기존대로 GetAllHeroes 5명 자동 + 즉시 Ready.
- 매치 진입 후 편집은 **transient**(프리셋에 저장 안 됨 — 매치용 즉석 조정). 저장은 덱빌딩 화면에서만.

### 4.3 3슬롯 프리셋 교체 UI (덱빌딩 + 매치 진입 공통)
- FormationTacticSetup에 `Btn_Preset1`/`Btn_Preset2`/`Btn_Preset3`(BindWidgetOptional) — DeckEdit·Setup 모드 공통 표시.
- 클릭 → `CurrentSlot = N` + GameMode `LoadPresetIntoLineup(N)`으로 필드 교체. `UDeckPresetSubsystem::OnPresetsChanged`로 버튼 상태(빈 슬롯/현재 선택) 갱신.
- **미저장 전환 규칙(v1, 사용자 결정 2026-07-21)**: 덱빌딩(DeckEdit 모드)에서 **미저장 편집(bDirty)** 상태로 다른 슬롯 클릭 시 **확인 팝업**(`UConfirmPopupWidget`: "저장 안 한 변경이 있습니다. 저장 없이 전환할까요?" [전환]/[취소]). 전환 → `LoadPresetIntoLineup(N)` + bDirty=false / 취소 → no-op. **bDirty** = 라인업/배치/전술 편집 시 set, Load·Save 시 clear(FormationTacticSetup 편집 콜백에 훅; 정밀 추적이 부담이면 v1 fallback = 항상 팝업). 매치 진입(Setup 모드)은 저장 개념이 없어 팝업 없음(전환 = 즉시 재로드).
- 진입 기본 선택 = `GetLastUsedIndex()`.
- **닫기(`Btn_Close`)도 동일 확인 경유** (PIE 피드백 2026-07-24) — DeckEdit에서 미저장 상태로 "닫기"를 누르면 같은 `UConfirmPopupWidget`으로 확인 후 로비 복귀("저장 없이 나갈까요?"). 확인 없이 나가면 편집분이 조용히 사라진다. 팝업 보류 액션은 **슬롯 전환 / 닫기** 두 가지로 일반화.
- ⚠️ **알려진 한계 — `bDirty`는 거친 플래그** (v1 의도적 유지, 사용자 결정 2026-07-24): "편집 동작이 있었나"만 추적하므로 **배치→취소처럼 상태가 원복돼도 dirty로 남아** 확인 팝업이 뜬다. 내용 비교(현재 필드를 프리셋으로 재구성해 저장본과 대조) 방식은 정확하지만, 로드 시 `MoveLineupPawnToWorldPos`→`ClampToPlayerZone`(Z 고정/구역 clamp)를 거쳐 **round-trip이 정확히 일치하지 않을 위험**이 있어(=로드 직후에도 상시 dirty로 뜰 수 있음) v1은 채택하지 않는다. 실패 비용 비교: 거친 플래그 = 확인 한 번 더(데이터 안전) / 잘못된 내용비교 = 상시 팝업 또는 조용한 미저장. 개선은 §14 백로그.

---

## 5. 컬렉션 뷰 (v1 신규)

### 5.1 화면 구조
- `UCollectionScreenWidget`(UCommonActivatableWidget) — 로비 컬렉션 버튼 → `ALobbyHUD::GetMainStack()->AddWidget` push(가챠/영입 화면 패턴 동일).
- **목록** = `UTileView`(가상화, 대량 대응 — FormationTacticSetup의 UListView 선례). 엔트리 = `UCollectionEntryWidget`(이름 + **클래스색**(`FHeroClassData::ClassColor`, Txt_Name 틴트 — HeroPawn 패턴) + 세대 + **외형 아이콘**(`FHeroClassData::ClassIcon`, **v1 자산 대기** → `Img_ClassIcon` BindWidgetOptional, 자산 들어오면 async 표시 — HeroHealthBar 패턴)). 데이터 = `UHeroCollectionSubsystem::GetAllHeroes()`.
- 엔트리 클릭 → `UHeroDetailScreenWidget`에 대상 전달(§5.3).

### 5.2 필터 / 정렬 (사용자 결정 2026-07-21)
- **필터**: 클래스(ClassId, ComboBox) + **등급**(EHeroGrade, ComboBox). 성격 필터는 인자 시스템 도입 후(v2).
- **정렬**: 획득순(기본) / 등급 / 세대(Generation).
- 구현: `GetAllHeroes()` 결과를 위젯에서 필터/정렬 후 TileView `SetListItems`. 정렬 = 획득순(`Hero->AcquiredAt`, §2.4) / 등급(`CharacterTable[CharacterId].Grade`) / 세대(`Hero->Genetic.Generation`, genetics).
- **등급 소스 = `CharacterTable.Grade`**(결정 2026-07-21, §2.4). 필터·정렬 모두 `CharacterTable[Hero.CharacterId].Grade` 조회. 브리딩 영웅 = 발현 외형 캐릭터의 등급을 따름 — 모든 영웅에 CharacterId가 있어 일원 처리.

### 5.3 영웅 상세 (`UHeroDetailScreenWidget`)
- **스탯** — HP/공/방/속도 = **`CharacterData`(CharacterTable)** / 사거리·회피·크리 등 전투 보정 = `HeroClassData`(HeroClassTable). (정정 2026-07-21 — 초안이 HP/공/방을 HeroClassTable이라 했으나 실제 데이터 모델은 CharacterData. `HeroDetailPanelWidget::RefreshStatDisplay` 패턴 준수.)
- **인자 풀** — `Hero->Genetic`의 성격/기본 스킬 AllelePool 표시(genetics).
- **가계도** — 부모 스냅샷만(genetics §10: `CharacterId` 외형 lookup / 이름 / 세대 / 풀 사이즈). **부모 디테일 페이지 없음**. 1세대는 빈 부모.
- **클래스/역할** — ClassId + (해당 시) 기본 역할 3축.
- v1은 표시 전용(편집 없음). 덱빌딩 라인업 선택 셀렉터는 FormationTacticSetup의 HeroListView가 담당(별개) — 컬렉션 뷰는 열람용.

---

## 6. 화면별 재화 HUD (`UCurrencyBarWidget`)
- **재사용 위젯** — 어떤 재화를 표시할지 **데이터로 지정**(상시 전체 바 아님, 사용자 결정 2026-07-21).
```cpp
UENUM(BlueprintType) enum class ECurrencyType : uint8 { Gold, Gem, GachaTicket, Essence };

// 표시할 재화 집합 — WBP에서 지정 또는 소유 화면이 SetCurrencies로 주입
UPROPERTY(EditAnywhere, BlueprintReadOnly) TArray<ECurrencyType> DisplayedCurrencies;
```
- `NativeOnInitialized`에서 `UPlayerInfoSubsystem`의 해당 delegate(OnGoldChanged/OnGemChanged/OnTicketChanged/**OnEssenceChanged**)를 바인딩 → 자동 갱신. `NativeDestruct`에서 Unbind(ADR 2026-07-03 패턴). **Essence는 per-type(TMap)** — v1은 General 타입 표시(`GetEssence(General)`), `OnEssenceChanged`(TwoParams: 타입/값)는 General일 때만 텍스트 갱신.
- 화면별 사용: 가챠 화면 = {Gem, GachaTicket} / 영입 화면 = {Gold, Gem} / **브리딩 화면 = {Gold, Essence, Gem}**(사용자 결정 2026-07-22 — Essence를 v1 바에 포함) / 덱빌딩·컬렉션 = 필요 시 {Gold} 또는 미표시.
- **표시/숨김 = 재화별 컨테이너 단위**(사용자 결정 2026-07-22) — 재화는 보통 아이콘+텍스트 묶음이라 텍스트만 숨기면 아이콘이 남는다. 재화별 컨테이너 `Box_Gold`/`Box_Gem`/`Box_Ticket`/`Box_Essence`(UWidget, BindWidgetOptional)를 두고, `DisplayedCurrencies`에 없으면 그 컨테이너를 Collapsed. 컨테이너 미바인딩 시엔 텍스트만 숨김(graceful fallback).
- 기존 `ULobbyPlayerInfoWidget`(로비 상시 정보)와 별개 — 이건 화면 embed용 경량 바.

---

## 7. 로비 통합
- `ULobbyMenuWidget`에 **`Btn_Deck`**(BindWidget) + `OnDeckClicked`(§4.1) 추가. 기존 5버튼(가챠/영입/컬렉션/매치시작/브리딩) + 덱 = 6.
- `OnCollectionClicked`(현재 v2 stub 로그) → `UCollectionScreenWidget` push로 실동작화(§5).
- `Btn_Breeding`은 stub 유지(design §5 — v2).
- WBP_LobbyMenu에 `Btn_Deck` 추가(에디터 작업).

---

## 8. 라이프사이클 다이어그램 (Spec Writing Checklist §1)
```
[Lobby_Default]
  로비 메뉴 (ULobbyMenuWidget)
    ├─ 덱 버튼 → DeckPresetSubsystem.PendingEditIndex = LastUsed
    │            → OpenLevel(DeckEdit_Default)
    │                 [DeckEdit_Default]  ADeckEditGameMode::BeginPlay
    │                   → FormationTacticSetup(DeckEdit) + 배치구역
    │                   → LoadPresetIntoLineup(PendingEditIndex)   (편집 대상 복원)
    │                   → (사용자 편집: 라인업/배치/전술 + 슬롯 전환)
    │                   → "저장" → SaveFormationAsPreset(CurrentSlot)
    │                                → DeckPresetSubsystem.SavePreset(+SaveToFile)
    │                                → OpenLevel(Lobby_Default)   ← 복귀
    ├─ 컬렉션 버튼 → UCollectionScreenWidget push (같은 월드, OpenLevel 없음)
    └─ 매치 시작 → RequestMatchmaking → OpenLevel(Match_Default)
                     [Match_Default]  AMatchGameMode::InitializeMatch
                       → FormationTacticSetup(Setup) + 배치구역
                       → LoadPresetIntoLineup(LastUsed)   (최근 프리셋 자동)
                       → (슬롯 전환 가능 / 즉석 조정 = transient)
                       → "Ready" → ConfirmFormationAndStart → 라운드 …
```
- **월드 경계 3개**: 로비↔덱빌딩(OpenLevel 왕복), 로비↔매치(기존). 덱빌딩/매치 진입 인자·프리셋은 GameInstanceSubsystem(`UDeckPresetSubsystem`)이 OpenLevel 넘어 보존(SeasonSubsystem 패턴).
- **UDeckPresetSubsystem 생명주기** = GameInstance(앱 전체). OpenLevel 무관 유지.

## 9. 이벤트 / 델리게이트 인벤토리 (Spec Writing Checklist §2)
| delegate | broadcast 지점 | listener |
|---|---|---|
| `UDeckPresetSubsystem::OnPresetsChanged` | SavePreset / SetLastUsedIndex | 3슬롯 버튼 UI(FormationTacticSetup) |
| `UPlayerInfoSubsystem::OnGold/Gem/TicketChanged`(기존) | Add/Deduct 재화 | `UCurrencyBarWidget`(화면별) |
| `UHeroCollectionSubsystem` 변경 | AddHero/RemoveHero | **v1: delegate 없음** — 컬렉션 뷰는 NativeOnActivated에서 GetAllHeroes 재조회로 충분(획득 화면과 별 화면, 복귀 시 재활성). 필요 시 v2에 OnCollectionChanged 추가(§12) |

## 10. 통신 패턴 (Spec Writing Checklist §3)
- **덱빌딩 진입 인자**: 로비 → `UDeckPresetSubsystem::PendingEditIndex`(서브시스템 필드) → OpenLevel → `ADeckEditGameMode::BeginPlay`가 pull. (URL 파라미터 아님 — GameInstance 보관, §2.13 매치 패턴 동형)
- **프리셋 데이터**: 편집(DeckEdit 월드) → `UDeckPresetSubsystem`(GameInstance) + SaveGame → 로비 복귀 후에도, 이후 매치 진입(Match 월드)에서도 동일 서브시스템으로 pull. **SaveGame이 영속 + 서브시스템이 런타임 매개**.
- **pawn ↔ 프리셋**: 편집 중 값은 pawn의 `HeroRole`/`TacticSlots`/위치에 직접(옵션1 transient, match-ui §12.1) → 저장 시점에만 FDeckPreset로 flush.

## 11. Mental Simulation (Spec Writing Checklist §4)
> 시나리오: "플레이어가 프리셋 2에 새 라인업을 짜서 저장 → 매치 시작하니 그 라인업이 나온다."
1. 로비 덱 버튼 → PendingEditIndex=LastUsed(가령 0) → OpenLevel(DeckEdit_Default).
2. ADeckEditGameMode::BeginPlay → FormationTacticSetup(DeckEdit) → LoadPresetIntoLineup(0)(프리셋0 복원, 비었으면 빈 필드).
3. 사용자 `Btn_Preset2` 클릭 → CurrentSlot=2 → LoadPresetIntoLineup(2)(비었으면 빈 필드). *← "wait, 프리셋2가 비었는데 뭐가 로드되나?" → 빈 슬롯이면 라인업 비운 채 = 신규 작성 상태. OK(§3.3).*
4. 컬렉션 리스트에서 영웅 5명 드래그 배치 + HeroDetail로 역할/작전 편집.
5. "저장" → SaveFormationAsPreset(2): pawn 5개 → FDeckHeroEntry ×5 → SavePreset(2)(bInUse=true, LastUsed=2, SaveToFile) → OpenLevel(Lobby).
6. 로비 매치 시작 → OpenLevel(Match_Default) → InitializeMatch → LoadPresetIntoLineup(LastUsed=2) → 방금 저장한 라인업+배치+전술 복원. *← "즉석 조정하면 프리셋2 바뀌나?" → 아니오, 매치 진입 편집은 transient(§4.2). OK.*
7. Ready → ConfirmFormationAndStart → 라운드 진행.
- **채운 구멍**: 빈 슬롯 로드 규칙(3), 매치 즉석 편집 transient(6), 삭제된 영웅 skip(§3.3-1).

## 12. 결정 완료 / 잔여 (Spec Writing Checklist §5)
**✅ 결정 (2026-07-21)**:
- 컬렉션 등급 소스 = **CharacterTable.Grade 단일 소스**(§2.4/§5.2). 브리딩 = 발현 외형 등급.
- 미저장 슬롯 전환 = **확인 팝업**(§4.3).
- 획득순 정렬 = **Hero.AcquiredAt 타임스탬프 추가**(§2.4).
- 프리셋 DisplayName 편집 = **v2**(§14). v1 슬롯 인덱스 고정("프리셋 N").
- DeckEdit_Default 카메라/지면 = **Match_Default 복사**(에디터/PIE 작업, §3.1). 배치구역 좌표는 ConstantTable(MatchPlayerZone*) 공유 — 동일 프레이밍 가정, PIE 확인.

**잔여 (후속, 구현 비차단)**:
- 🟡 **hero-acquisition 풀 테이블 Grade 통합 = 후속 확정**(사용자 결정 2026-07-21) — CharacterTable.Grade 단일 소스화 후 GachaBannerCharTable/RecruitPoolTable의 Grade는 중복. v1은 병존(일치 가정), 가챠 pity가 CharacterTable.Grade를 읽도록 통합하는 리팩터는 **다음 작업 사이클**(hero-acquisition, §14). 이번 spec 구현 스코프 밖.

## 13. 구현 슬라이스 (순서)
1. **슬라이스 1 — 데이터/영속**: `FDeckHeroEntry`/`FDeckPreset` + SaveGame 필드 + `UDeckPresetSubsystem`(로드/저장/LastUsed) + **`FCharacterData.Grade` 컬럼**(CharacterTable.csv 마이그레이션) + **`AcquiredAt`**(FHeroSaveEntry/UHeroInfo + AddHero 기록). 단위 테스트(프리셋 저장→로드 round-trip).
2. **슬라이스 2 — DeckEdit GameMode/모드**: `ADeckEditGameMode` + `EMatchSetupWidgetMode::DeckEdit` + `LoadPresetIntoLineup`(부모) + `SaveFormationAsPreset` + `DeckEdit_Default` 맵(에디터). 로비 덱 버튼. → PIE: 로비→덱빌딩→배치/편집→저장→로비.
3. **슬라이스 3 — 매치 진입 연동 + 3슬롯 + 미저장 팝업**: InitializeMatch 최근 프리셋 로드 + FormationTacticSetup 3슬롯 버튼(공통) + `UConfirmPopupWidget`(미저장 전환, bDirty). → PIE: 저장한 프리셋이 매치에 로드 + 슬롯 전환 + 미저장 확인.
4. **슬라이스 4 — 컬렉션 뷰**: `UCollectionScreenWidget`+엔트리+상세+필터(클래스+CharacterTable.Grade)/정렬(AcquiredAt/등급/세대). 로비 컬렉션 버튼 실동작.
5. **슬라이스 5 — 재화 HUD**: `UCurrencyBarWidget` + 각 화면 embed.
6. **슬라이스 6 — 브리딩 UI (§15, 2026-07-24 추가)**: 컬렉션 셀렉터 모드(`UCollectionScreenWidget` 모드 플래그 + `OnHeroPicked` + `SetSelectableWithReason` 회색+사유) → `UBreedingScreenWidget`(부모 2슬롯 선택 + 슬롯 3개 컨테이너 + 재화바 + 0.5s 타이머) → `UBreedingSlotWidget`(빈/진행/완료, `URecruitSlotWidget` 미러, SpeedUp=즉시완료+`Breeding_SpeedUp_Gem_Per_Hour`) → `UBreedingResultWidget : UHeroDetailScreenWidget`(자식 상세+교배 헤더) → `GetPendingChild` getter + 로비 `Btn_Breeding` 실동작. → PIE: 부모 2명 선택(회색/사유 확인) → 교배 시작 → 타이머 → (치트 완료) → 수령(자식 상세 화면) → 컬렉션에 자식.

## 14. v2 확장 여지 (백로그)
- **밴픽 로스터(~20명)** — 동기 PvP 메뉴 소관(design §10). 이 프리셋 구조를 로스터로 확장 검토.
- **컬렉션 성격 필터** — 인자 시스템 도입 후.
- **프리셋 DisplayName 편집** — v1 슬롯 인덱스 고정("프리셋 N").
- **dirty 판정 정밀화(내용 비교)** — v1은 거친 `bDirty` 플래그라 배치→취소처럼 원복돼도 확인 팝업이 뜬다(§4.3 알려진 한계). 개선하려면 저장과 **같은 빌더**로 현재 필드를 프리셋으로 재구성해 저장본과 비교해야 하고, 그 전에 **로드 round-trip 정확도**(clamp/Z 보정 후에도 저장본과 일치하는지)를 먼저 확인해야 한다 — 안 그러면 로드 직후에도 상시 dirty가 된다.
- **hero-acquisition 풀 테이블 Grade → CharacterTable.Grade 파생 통합** — 중복 제거(§12), 가챠 pity가 CharacterTable 참조.
- **OnCollectionChanged delegate** — 획득 화면과 컬렉션 실시간 동기 필요 시.
- **배치 좌표 의미 확장** — v2 NavMesh + 이동 전술(match-ui 백로그).
- ~~**브리딩 UI**~~ **v1 승격 → §15**(2026-07-24). v2 잔여 = 교배 미리보기(예상 세대·풀·겹치는 인자) / SpeedUp 비용 밸런스 / 부모 슬롯 직접 교체 UX / 완료 slot push 알림.
- **상점** — design §6, 별도.

---

## 15. 브리딩 UI (v1 승격, 2026-07-24)

> design §5 승격. **백엔드는 완비** — 이 절은 순수 UI. 영입 화면(`URecruitScreenWidget` + `URecruitSlotWidget`)을 **미러**하고, 부모 선택만 컬렉션 셀렉터로 대체한다. Spec Writing Checklist 5항목은 §15.7~§15.11에 포함.

### 15.1 재활용 (기존 코드 — 백엔드 무수정)
| 컴포넌트 | 재활용 내용 |
|---|---|
| `UGeneticsSubsystem` | `CanBreed(SlotIndex, P1, P2)`→`FBreedingValidationResult` / `RequestBreed(SlotIndex, P1Id, P2Id)`→`FBreedingResult` / `ClaimChild(SlotIndex)`→`FBreedingResult`. 자원 차감·쿨다운·세대·슬롯 등록·영속은 전부 내부 처리(§genetics 구현) |
| `UBreedingSlotSubsystem` | `GetSlotCount()` / `FindEmptySlotIndex()` / `IsSlotInUse(i)` / `IsSlotReady(i, Now)` / `GetRemainingTime(i, Now)` / `SpeedUpSlot(i, sec)`. 3슬롯·세대합산 시간·SaveGame 영속 |
| `UHeroCollectionSubsystem` | `GetAllHeroes()` / `GetHero(FGuid)` — 부모 후보 소스(컬렉션 셀렉터가 이미 사용) |
| `UPlayerInfoSubsystem` | `OnGoldChanged`/`OnEssenceChanged`/`OnGemChanged` + `GetEssence(General)` + `CanAffordGem`/`AddGem`(SpeedUp 젬 차감, §15.4) — 재화 HUD·버튼 활성 |
| `UHeroDetailScreenWidget` | 수령 결과의 **부모 클래스** — `SetHero`/`RefreshDisplay` 상속(§15.5). 자식 상세(스탯/인자풀/가계도) 재사용 |
| `UCurrencyBarWidget` | 브리딩 화면 재화 바 = {Gold, Essence, Gem}(design §5, §6) |
| `UGeneticsSubsystem::Cheat_FinishSlotNowImpl(i)` | PIE 검증용 — 진행 슬롯 즉시 완료(타이머 대기 없이 Claim 테스트) |
| `UHeroInfo` | `HeroId` / `IsBreedReady(Now)` / `Genetic.CanBecomeParent()` / `Genetic.CharacterId` / `Genetic.Generation` — 부모 자격 판정 |

### 15.2 신규
| 컴포넌트 | 종류 | 역할 |
|---|---|---|
| `UBreedingScreenWidget` | UCommonActivatableWidget (`UI/Breeding/`) | 브리딩 화면. 부모 2슬롯 선택 + 슬롯 3개 컨테이너 + 재화바 + 0.5s 타이머. `URecruitScreenWidget` 미러 (§15.3) |
| `UBreedingSlotWidget` | UUserWidget (`UI/Breeding/`) | 슬롯 1개(빈/진행/완료). `URecruitSlotWidget` 미러 (§15.4) |
| `UBreedingResultWidget` | UHeroDetailScreenWidget **상속** (`UI/Breeding/`) | 수령 결과 = 자식 상세(스탯/인자풀/가계도) + **교배 결과 특화 표현**(부모 2명 + 상속받은 인자 강조). 가챠 카드 대신(§15.5, 사용자 결정 2026-07-24) |
| `UCollectionScreenWidget` **모드 확장** | 기존 위젯 수정 | `ECollectionScreenMode{Browse, SelectParent}` + `OnHeroPicked` delegate + `ExcludeHeroId`. Browse=현행(엔트리 클릭→상세 push), SelectParent=클릭→pick broadcast + pop (§15.2a) |
| `UCollectionEntryWidget` **확장** | 기존 위젯 수정 | `SetSelectableWithReason(bool, FText)` — SelectParent 모드에서 교배 불가 영웅을 회색 + **사유 라벨**("쿨다운 중"/"최종 세대") 표시(§15.2a, 사용자 결정 2026-07-24) |
| `UBreedingSlotSubsystem::GetPendingChild(int32) const` | 기존 서브시스템에 조회 getter 1개 | 수령 결과에 자식 정보 표시용(§15.5). 기존 조회 API(IsSlotReady 등)와 일관. `Slots` public 직접 접근 대신 캡슐화 |
| `WBP_BreedingScreen` / `WBP_BreedingSlot` / `WBP_BreedingResult` | 위젯 BP (에디터 작업) | 레이아웃. `BP_BreedingScreen`에 위젯 클래스(슬롯/결과/셀렉터) 지정. `WBP_BreedingResult`는 `WBP_HeroDetailScreen` 확장 |

### 15.2a 컬렉션 셀렉터 모드 (부모 선택 = 컬렉션 뷰 재활용)
- `UCollectionScreenWidget`에 모드 플래그 추가 — `FormationTacticSetup`의 `EMatchSetupWidgetMode` 패턴 동형:
  ```cpp
  enum class ECollectionScreenMode : uint8 { Browse, SelectParent };
  ECollectionScreenMode ScreenMode = ECollectionScreenMode::Browse;   // 기본 = 열람
  DECLARE_DYNAMIC_MULTICAST_DELEGATE_OneParam(FOnHeroPicked, UHeroInfo*, PickedHero);
  FOnHeroPicked OnHeroPicked;         // SelectParent 모드에서만 broadcast
  FGuid ExcludeHeroId;               // 이미 고른 다른 부모 — 리스트에서 제외
  ```
- **진입** = 브리딩 화면이 `ALobbyHUD::GetMainStack()->AddWidget(CollectionScreenClass, InitFunc)`로 push하며 InitFunc에서 `ScreenMode=SelectParent` + `ExcludeHeroId` 설정 + `OnHeroPicked` 바인딩(`AddWidget`의 InitFunc는 활성화 전 실행 — 가챠 결과 push 패턴).
- **엔트리 클릭 분기**(`HandleEntryClicked`): `Browse`면 현행대로 `UHeroDetailScreenWidget` push / `SelectParent`면 `OnHeroPicked.Broadcast(Hero)` 후 `DeactivateWidget()`(pop) → 브리딩 화면 복귀.
- **후보 필터 + 사유 회색 처리**(사용자 결정 2026-07-24 — 완전 회색 + 사유 라벨): `RefreshList`는 `ExcludeHeroId`와 같은 HeroId를 목록에서 제외하는 것까지만 담당한다. 나머지는 전부 표시하되, **교배 불가 영웅은 회색·비활성 + "왜 안 되는지" 사유 라벨**을 표시한다 — 단 이 판정은 `RefreshList`가 아니라 **각 엔트리가 자기 바인딩 시점(`UCollectionEntryWidget::InitFromHero`)에 스스로 조회**한다(구현 정정 2026-07-24 — TileView 가상화/lazy entry 대응: 엔트리가 재활용 생성될 때마다 판정이 따라와야 하므로 RefreshList 일괄 호출보다 엔트리-자기조회가 안전):
  - **세대 상한**(`!Genetic.CanBecomeParent()` — 4세대 도달): 회색 + "최종 세대".
  - **교배 쿨다운 중**(`!Hero->IsBreedReady(Now)`): 회색 + "쿨다운 중"(남은 시간 표기는 선택 — v1은 라벨만, 정확 시간은 폴리시). ⚠️ 셀렉터는 활성화 시점 `FDateTime::UtcNow()` 스냅샷 기준(리스트 정적, 열려 있는 동안 재평가 안 함 — 8h 쿨다운이라 무해).
  - 판정 우선순위 = 세대 상한 먼저(영구 불가) → 쿨다운(시간 지나면 해제). 두 사유 겹치면 "최종 세대" 표시.
  - 선택 가능 영웅만 클릭 시 `OnHeroPicked` broadcast. 회색 영웅은 클릭 무시(엔트리 비활성). 최종 안전망 `CanBreed`는 유지(§15.3, 클릭-확정 사이 상태 변화 이중 방어).
  - 엔트리 자기조회 경로: `UCollectionEntryWidget::InitFromHero`가 `GetTypedOuter<UCollectionScreenWidget>()`로 소유 화면을 얻어 `EvaluateSelectability(Hero)`(SelectParent 모드에서 세대상한/쿨다운 판정, Browse면 항상 selectable)를 호출한 결과로 자신의 `SetSelectableWithReason(bool bSelectable, FText Reason)`을 적용 — 회색 틴트(`SetRenderOpacity`/색) + `Txt_Reason`(BindWidgetOptional) + 내부 `bSelectable` 플래그. (Outer 체인 `Entry→WidgetTree→UCollectionScreenWidget`은 UMG `CreateWidgetInstance` 경로로 보장 — reviewer 엔진소스 확인.)
- **라이프사이클 룰 준수(2026-07-24 ADR)**: `OnHeroPicked` 바인딩은 InitFunc(push 시 1회) — 화면은 push마다 새로 만들거나 스택이 재활용할 수 있으므로, 브리딩 화면 쪽에서 **push 직전 `OnHeroPicked.Clear()` 후 AddDynamic**(멱등)으로 스택 재활용 대비. 모드/Exclude도 매 push InitFunc에서 재설정.

### 15.3 `UBreedingScreenWidget` (영입 화면 미러)
- `URecruitScreenWidget`과 **구조 동일** — 차이는 "태그 다중 선택" → "부모 2명 선택"뿐.
- **상태**:
  ```cpp
  FGuid SelectedParent1Id;   // 빈 = 미선택
  FGuid SelectedParent2Id;
  TArray<TObjectPtr<UBreedingSlotWidget>> SlotWidgets;   // Transient
  FTimerHandle RefreshTimerHandle;
  ```
- **UMG 요구**(WBP_BreedingScreen):
  - `Btn_Parent1`, `Btn_Parent2` (UButton) — 클릭 시 컬렉션 셀렉터 push(§15.2a). 각각 대응 부모 슬롯.
  - `Txt_Parent1`, `Txt_Parent2` (UTextBlock) — 선택된 부모 이름(미선택 시 "부모 선택"). (선택) `Img_Parent1/2` 외형 아이콘 — BindWidgetOptional, 자산 대기(CollectionEntry 패턴).
  - `Txt_Status` (UTextBlock, 선택) — `CanBreed` 실패 사유 등 피드백.
  - `SlotContainer` (UPanelWidget) — `GetSlotCount()`개 `UBreedingSlotWidget` 동적 add(영입 `PopulateSlotContainer` 미러).
  - `CurrencyBar` (UCurrencyBarWidget, BindWidgetOptional) — {Gold, Essence, Gem}.
  - `Btn_Close` (UButton) → `DeactivateWidget()`.
- **NativeOnActivated**(영입 미러): Btn_Close/Btn_Parent1/Btn_Parent2 OnClicked 바인딩(Remove-then-Add 멱등) + `OnGoldChanged`/`OnEssenceChanged`/`OnGemChanged` 구독 + `PopulateSlotContainer()` + 0.5초 `RefreshAllSlots` 타이머. **NativeOnDeactivated에서 짝 해제**(ClearTimer + RemoveDynamic) — 라이프사이클 ADR 2026-07-24.
- **부모 선택 흐름**: `Btn_Parent1` 클릭 → 컬렉션 셀렉터 push(`ExcludeHeroId=SelectedParent2Id`, `OnHeroPicked`→`HandleParent1Picked`) → 콜백에서 `SelectedParent1Id=Hero->HeroId` + `Txt_Parent1` 갱신 + `RefreshAllSlots()`(Start 버튼 활성 재평가). Parent2 대칭.
- **교배 시작 위임**(영입 `RequestStartRecruit` 미러): `UBreedingSlotWidget`의 Start 클릭 → `OwnerScreen->RequestStartBreed(SlotIndex)`:
  1. 부모 2명 다 선택됐는지 확인(미선택 시 `Txt_Status`="부모 2명을 선택하세요" + 반환).
  2. `HeroColl->GetHero(P1Id/P2Id)` → `UGeneticsSubsystem::CanBreed(SlotIndex, P1, P2)` 재검증(버튼 disable 이중 방어, 영입 관례). 실패 시 `Result.UserMessage`를 `Txt_Status`에 표시 + 반환.
  3. `UGeneticsSubsystem::RequestBreed(SlotIndex, P1Id, P2Id)` 호출. 성공 시 해당 슬롯만 즉시 재표시 + **선택 부모 초기화**(SelectedParent1/2Id 비움 + Txt 리셋 — 소비됨).

### 15.4 `UBreedingSlotWidget` (`URecruitSlotWidget` 미러)
- **상태 3종**(`RefreshFromSlot(BreedingSS, SlotIndex, Now)`):
  - **빈 슬롯**(`!IsSlotInUse`): `Txt_State`="대기", `Btn_Start`만 활성, 나머지 숨김. Start는 **부모 2명 선택 + 빈 슬롯 + 자원 충분**일 때만 활성(화면이 `AreParentsSelected()`/`CanAfford` 판정 주입, 또는 슬롯이 OwnerScreen 조회). 미충족이어도 클릭 시 `RequestStartBreed`가 사유 표시(이중 방어).
  - **진행 중**(`IsSlotInUse && !IsSlotReady`): `Txt_State`="교배중", `Txt_Timer`=`GetRemainingTime` 포맷(HH:MM:SS, 영입 `FormatRemainingTime` 재사용), `Btn_SpeedUp`만 활성. **부모/자식 정보 비노출**(영입과 동일 — claim 전 서프라이즈 보존).
  - **완료**(`IsSlotReady`): `Txt_State`="완료", `Btn_Claim`만 활성, 나머지 숨김.
- **버튼**:
  - `Btn_Start` → `OwnerScreen->RequestStartBreed(SlotIndex)`.
  - `Btn_SpeedUp` → **즉시 완료 방식**(사용자 결정 2026-07-24): 남은 시간 전체를 앞당겨 슬롯을 "완료"로 만든다.
    - **비용 = 남은 시간 × 시간당 젬** — `GemCost = CeilToInt(RemainingSeconds / 3600) × Breeding_SpeedUp_Gem_Per_Hour`. 남은 시간이 많을수록 비쌈(가챠겜 스킵 표준). ConstantTable 키 **`Breeding_SpeedUp_Gem_Per_Hour`**(신설, fallback 잠정값 — §15.11).
    - 흐름: `Now` 스냅샷 → `Remaining = GetRemainingTime(SlotIndex, Now)` → `GemCost` 계산 → `PlayerInfo->CanAffordGem(GemCost)` 확인(부족 시 `Txt_Status` + 반환, 버튼 disable 이중 방어) → `PlayerInfo->DeductGem(GemCost)`(젬 차감 — 내부에서 `CanAffordGem` 재확인 + `OnGemChanged` broadcast, `AddGem(-GemCost)` 대신 목적 전용 API 사용) → `BreedingSS->SpeedUpSlot(SlotIndex, Ceil(Remaining.TotalSeconds))`(남은 시간 전체) → 자기 재표시(→ "완료"). SpeedUpSlot은 백엔드가 FinishTime을 ServerNow로 클램프(음수 방지)하므로 남은 시간 전량이면 즉시 완료된다.
    - `Txt_Timer` 옆(또는 버튼 라벨)에 `GemCost` 표시(선택) — 얼마 드는지 노출.
  - `Btn_Claim` → `OwnerScreen->RequestClaim(SlotIndex)`(화면이 결과 팝업 push까지 담당, 영입 `ShowClaimResult` 위임 패턴).
- **UMG 요구**(WBP_BreedingSlot): `Txt_State`/`Txt_Timer` (UTextBlock) + `Btn_Start`/`Btn_Claim`/`Btn_SpeedUp` (UButton). `Bind(OwnerScreen, SlotIndex)` + `NativeDestruct`에서 버튼 언바인드 — `URecruitSlotWidget` 그대로.

### 15.5 수령 결과 (`UBreedingResultWidget : UHeroDetailScreenWidget`)
> **사용자 결정 2026-07-24**: 가챠 카드(`UGachaResultWidget`) 재사용 폐기. 가챠 카드는 겉모습(외형/등급)만 보여줘 "실제 무엇을 상속받았는지"는 한 뎁스 더 들어가야 확인됨 → 브리딩(Pillar 3 "내가 만든 영웅")엔 부적합. 대신 **자식 상세를 바로 보여주되**, `UHeroDetailScreenWidget`을 그대로 쓰지 않고 **상속해 "교배 결과"임을 알리는 UI를 얹은** 전용 위젯을 만든다.
- **`UBreedingResultWidget : public UHeroDetailScreenWidget`** — 부모의 자식 상세(스탯/인자풀/**가계도**/클래스·역할) 표시 로직을 전부 상속·재사용하고, 아래를 **추가**:
  - **교배 결과 헤더** — "새로운 후계자 탄생!" 류 타이틀 + 부모 2명 표시(이름/외형 — 자식 `Genetic.Parent1Snapshot`/`Parent2Snapshot`, genetics §10 스냅샷).
  - **상속 강조**(핵심 차별점) — 자식 인자 풀 중 **어느 부모에게서 온 인자인지 / 돌연변이 발현분**을 시각 강조. v1 최소 = 인자 풀 전체 표시 + (가능하면) 돌연변이 인자 하이라이트. 부모별 출처 색인은 데이터가 있으면 표기, 없으면 v2(§15.11).
  - **닫기 버튼 = 부모 클래스의 `Btn_Back` 재사용**(구현 정정 2026-07-24 — 별도 `Btn_Close` 신설 안 함): `UHeroDetailScreenWidget`이 이미 `Btn_Back`(BindWidgetOptional)+`OnBackClicked`→`DeactivateWidget()`을 제공하므로, `WBP_BreedingResult`에서 닫기 버튼을 **`Btn_Back` 이름으로** 배치하면 별도 바인딩 코드 없이 동작(중복 바인딩 경로 회피).
- `RequestClaim(SlotIndex)`(화면):
  1. **Claim 직전** 자식 핸들 확보 — `BreedingSS->GetPendingChild(SlotIndex)`(신규 getter, §15.2)로 `UHeroInfo* Child` 조회. *(ClaimChild가 슬롯을 비우므로 반드시 Claim 전에 read — 포인터를 로컬에 잡아둠.)*
  2. `UGeneticsSubsystem::ClaimChild(SlotIndex)` 호출 → 성공 시 자식이 컬렉션에 등록됨(백엔드). 등록 후에도 `Child` 포인터는 유효(컬렉션이 소유).
  3. `Stack->AddWidget<UBreedingResultWidget>(BreedingResultWidgetClass, InitFunc)` — InitFunc에서 `SetHero(Child)`(부모의 캐시+상세 초기화, `UHeroDetailScreenWidget::SetHero` — public) + 교배 헤더/부모 정보 세팅. `BreedingResultWidgetClass`는 `UBreedingScreenWidget`의 `EditDefaultsOnly` UPROPERTY(BP에서 `WBP_BreedingResult` 지정).
- 실패(아직 진행 중 등) 시 `Result.UserMessage`를 `Txt_Status`에 표시(0.5s 타이머가 곧 완료 상태로 갱신하므로 정상 흐름에선 안 뜸).
- ⚠️ **부모 확장점**: `UHeroDetailScreenWidget`은 `SetHero(UHeroInfo*)`(public — InitFunc에서 호출) + `RefreshDisplay()`(protected, NativeOnActivated에서 캐시 소비)를 가진다. 자식이 상세 표시 위에 교배 헤더/부모/상속 강조를 얹으려면 **`RefreshDisplay()`를 `virtual`로** 올리고 자식이 override(Super 호출 후 추가 갱신)하는 것이 최소 변경. `RefreshDisplay`가 참조하는 BindWidget 포인터는 protected여야 자식에서 접근 가능(현재 가시성 확인 후 필요분만 상향, 로직 불변).

### 15.6 로비 통합 + 재화 HUD
- `ULobbyMenuWidget::OnBreedingClicked`(현재 stub) → `ALobbyHUD::GetMainStack()->AddWidget(BreedingScreenClass)` 실동작화. `BreedingScreenClass` UPROPERTY 추가(가챠/영입/컬렉션 클래스 필드 패턴).
- 재화 바 = {Gold, Essence, Gem} — design §5/§6. `UCurrencyBarWidget`의 `DisplayedCurrencies` 지정(§6, Essence 컨테이너 포함).
- WBP_LobbyMenu의 `Btn_Breeding`은 이미 존재(BindWidget) — 코드만 실동작화, 에디터는 `BP_LobbyMenu`에 `BreedingScreenClass=WBP_BreedingScreen` 지정.

### 15.7 라이프사이클 (Checklist §1)
```
[Lobby_Default]  (OpenLevel 없음 — 전부 위젯 스택 push/pop)
  로비 메뉴 → 브리딩 버튼 → UBreedingScreenWidget push
     NativeOnActivated: 슬롯3 생성 + 재화바 + 0.5s 타이머 + delegate 구독
     ├─ Btn_Parent1/2 → UCollectionScreenWidget(SelectParent) push
     │      엔트리 클릭 → OnHeroPicked.Broadcast(Hero) → pop → 부모 확정
     ├─ 슬롯 Btn_Start → RequestStartBreed → CanBreed → RequestBreed
     │      (자원 차감·쿨다운·슬롯 등록·SaveGame = 백엔드 원자적)
     ├─ (0.5s 타이머) RefreshAllSlots → 슬롯 상태/타이머 갱신
     ├─ 슬롯 Btn_SpeedUp → SpeedUpSlot
     └─ 슬롯 Btn_Claim → RequestClaim → GetPendingChild(Child 핸들) → ClaimChild
            → 컬렉션 등록(백엔드) → UBreedingResultWidget(SetHero(Child)) push
     NativeOnDeactivated: ClearTimer + RemoveDynamic (짝)
```
- **월드 경계 없음** — 브리딩은 로비 단일 맵 내 위젯 스택(덱빌딩과 달리 OpenLevel 불필요). 데이터는 전부 GameInstance 서브시스템 + SaveGame.

### 15.8 이벤트 / 델리게이트 인벤토리 (Checklist §2)
| delegate | broadcast 지점 | listener |
|---|---|---|
| `UCollectionScreenWidget::OnHeroPicked`(신규) | SelectParent 모드 엔트리 클릭 | `UBreedingScreenWidget::HandleParent1/2Picked` |
| `UPlayerInfoSubsystem::OnGold/Essence/GemChanged`(기존) | RequestBreed 자원 차감 / SpeedUp / 치트 | `UBreedingScreenWidget`(Start 버튼 활성 재평가) + `UCurrencyBarWidget` |
| (없음) 슬롯 상태 변경 | — | **delegate 아님** — 0.5s 타이머 폴링(영입과 동일, spec §6 Tick 회피). BreedingSlotSubsystem은 상태 변경 delegate 없음 |
- **모든 자원 변경 경로가 Broadcast**(RequestBreed는 내부에서 `DeductResources`→`OnEssenceChanged`/`OnGoldChanged`). 화면은 콜백으로 슬롯 재평가.

### 15.9 통신 패턴 (Checklist §3)
- **부모 선택 반환**: 컬렉션 셀렉터(자식 위젯) → `OnHeroPicked` delegate → 브리딩 화면(부모 화면). 위젯 간 delegate(월드 경계 없음).
- **부모 ID → 백엔드**: 브리딩 화면이 `FGuid` 2개 + 빈 슬롯 인덱스를 `RequestBreed`에 전달. 부모 조회는 `HeroColl->GetHero(Id)`(백엔드가 HeroId로 non-const 핸들 획득 — 쿨다운 적용).
- **자식 정보 → 결과 화면**: Claim 전 `GetPendingChild`로 `UHeroInfo*` Child 핸들 확보 → ClaimChild(컬렉션 등록) → `UBreedingResultWidget::SetHero(Child)`(자식 상세 + 교배 헤더). 가챠식 카드 데이터 변환 없음 — 자식 UHeroInfo를 그대로 상세 위젯에 넘김.

### 15.10 Mental Simulation (Checklist §4)
> 시나리오: "부모 2명 골라 교배 시작 → 타이머 → 완료 → 수령하니 자식이 컬렉션에 있다."
1. 로비 브리딩 버튼 → BreedingScreen push. 슬롯 3개 전부 "대기". 부모 슬롯 2개 "부모 선택".
2. `Btn_Parent1` → 컬렉션 셀렉터(SelectParent, Exclude=빈). 4세대 영웅은 회색+"최종 세대", 방금 교배한 영웅은 회색+"쿨다운 중". 선택 가능한 영웅 A 클릭 → pop → `Txt_Parent1`="A". *← "회색 영웅 클릭하면?" → 엔트리 비활성이라 무시. OK. ← "슬롯 Start가 켜지나?" → 아직. 부모 1명뿐이라 Start 조건 미충족. OK.*
3. `Btn_Parent2` → 셀렉터(Exclude=A → A는 목록에 없음). 영웅 B 클릭 → `Txt_Parent2`="B". 이제 부모 2명 + 자원 충분 → 슬롯 Start 활성.
4. 슬롯0 `Btn_Start` → `RequestStartBreed(0)` → `CanBreed(0, A, B)`=OK → `RequestBreed(0, A.Id, B.Id)`. 자원 차감(재화바 갱신) + A/B 쿨다운 + 슬롯0 "교배중" + 부모 선택 초기화. *← "부모가 초기화되면 슬롯1에 또 교배?" → 그렇다, 새로 2명 골라야. 의도된 소비. OK.*
5. 0.5s 타이머가 `Txt_Timer` 카운트다운. (PIE: `Cheat_FinishSlotNow 0`으로 즉시 완료 → 슬롯0 "완료".)
6. 슬롯0 `Btn_Claim` → `RequestClaim(0)`: `GetPendingChild(0)`=자식 Child 핸들 확보 → `ClaimChild(0)`(컬렉션 등록) → `UBreedingResultWidget::SetHero(Child)` push — 자식 상세(스탯/인자풀/가계도) + "새 후계자 탄생" 헤더 + 부모 A/B 표시. *← "Claim 후 GetPendingChild 다시 부르면?" → 슬롯 비어 nullptr. 그래서 Claim **전** 핸들 확보. 등록 후에도 Child는 컬렉션 소유라 유효. OK.*
7. 결과 화면에서 자식이 무엇을 상속받았는지 확인 → 닫고 컬렉션 열면 자식이 목록에(획득순 최신). North Star 루프 닫힘.
- **채운 구멍**: 부모 1명 상태 Start 비활성(2), Exclude로 같은 영웅 재선택 차단(3), 부모 소비 후 초기화(4), GetPendingChild는 Claim 전(6).

### 15.11 결정 완료 / 잔여 (Checklist §5)
**✅ 결정 (2026-07-24)**:
- 브리딩 UI **v1 승격** — 영입 화면 미러(design §5, ADR 2026-07-24).
- 부모 선택 = **컬렉션 셀렉터 모드 재활용**(§15.2a) — 브리딩 전용 리스트 안 만듦.
- 부모 소비 = **교배 시작 시 선택 초기화**(슬롯마다 새로 2명, §15.3).
- 셀렉터 사전 회색 = **세대상한 + 쿨다운 둘 다 회색 + 사유 라벨**("최종 세대"/"쿨다운 중", §15.2a, 사용자 결정 2026-07-24). 클릭-확정 사이 `CanBreed` 이중 방어 유지.
- 수령 결과 = **`UBreedingResultWidget : UHeroDetailScreenWidget`**(§15.5, 사용자 결정 2026-07-24) — 자식 상세 + 교배 결과 특화. 가챠 카드 폐기.
- SpeedUp = **즉시 완료 + 남은시간 × 시간당 젬**(§15.4). ConstantTable `Breeding_SpeedUp_Gem_Per_Hour` 신설(사용자 결정 2026-07-24).

**잔여 (후속, 구현 비차단)**:
- 🟡 **`Breeding_SpeedUp_Gem_Per_Hour` fallback 값 = 잠정** — 키는 이번 도입, 실제 젬 페이스 밸런스는 밸런스 사이클에 확정. (쿨다운 8h 값도 여전히 코드 하드코딩 — 원하면 `Breeding_Cooldown_Seconds`로 같이 빼는 건 별도 판단.)
- 🟡 **상속 출처 색인**(자식 인자가 부모 중 누구에게서 왔는지 엔트리별 색 구분) — §15.5 결과 화면에서 데이터 있으면 표기, 정밀 출처 추적은 v2.
- 🟡 **교배 미리보기**(부모 2명 선택 시 예상 세대·풀 크기·겹치는 인자) — design §5 v2.

---

## 관련 문서
- `docs/design/02-systems/meta-cycle.md` — 이 spec의 design 원천(§3/§4/§5/§6)
- `docs/specs/match-ui.md` — FormationTacticSetup(§12~§14) / EMatchSetupWidgetMode / 드래그 배치(§13.14)
- `docs/specs/hero-acquisition.md` — EHeroGrade / 가챠·영입 풀(등급 소스) / **영입 화면(§6) = 브리딩 UI 미러 원본**
- `docs/design/02-systems/genetics.md` — 브리딩 백엔드 / 컬렉션 데이터 / 가계도(§10) / 세대(Generation)
- `docs/decisions.md` — 2026-07-21 메타 사이클 ADR / **2026-07-24 브리딩 UI v1 승격 ADR**
