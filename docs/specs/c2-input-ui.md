# C2 Enhanced Input + Common UI 구현 명세

> 작성: 2026-06-25
> 의존 ADR: 2026-06-25 Common UI 플러그인 도입 / 2026-06-18 PlayerController/GameModeBase 자리잡기
> 깊이: 자리잡기 + 메뉴 stub 수준 (본격 화면은 v1 후반/v2)

## 0. 목표 / 범위

### 목표
1. **Enhanced Input 자리잡기** — 로비 화면 + 매치 화면 양쪽 Input Action 셋업
2. **Common UI 도입 + 자리잡기** — Activatable Widget Stack 패턴 + Input Routing
3. **HUD base C++ 클래스** — 향후 다른 widget 상속 자리
4. **PlayerInfo widget** — Gold / Essence / RankPoint 표시 (delegate 기반 갱신)
5. **메뉴 화면 stub** — 메인 메뉴 button 5개 (각 click 시 콘솔 log + placeholder)

### 범위 외
- 본격 가챠/영입/컬렉션/덱빌딩 화면 — 별도 작업 사이클 (디자인 명세 선행 필요)
- 매치 결과 화면 UI — v2 작업
- 영웅 컬렉션 시각화 — v2 작업
- 사용자 설정 메뉴 (음량 / 그래픽) — v2 작업

## 1. 파일/폴더 구조

### Source (C++)
```
Source/FantasyManager/
  Public/UI/
    FantasyManagerHUD.h           — AFantasyManagerHUD (로비+매치 HUD base)
    PlayerInfoWidget.h            — UPlayerInfoWidget (UCommonActivatableWidget 직접 상속)
                                    Gold/Essence/RankPoint 표시
    LobbyMenuWidget.h              — ULobbyMenuWidget (UCommonActivatableWidget 직접 상속)
                                    button 5개 stub
  Private/UI/
    각 .cpp (mirror)
```

> Activatable base class 안 만듦 (CLAUDE.md "Don't design for hypothetical future requirements"). 공통 로직 생기면 그때 base 추가.

### Content (UMG/Blueprint)
```
Content/UI/
  Widgets/
    WBP_PlayerInfo.uasset         — UPlayerInfoWidget Blueprint child (UI 레이아웃)
    WBP_LobbyMenu.uasset           — ULobbyMenuWidget Blueprint child
  Input/
    IA_ToggleSpeed.uasset         — 매치 화면 배속 토글 (1/2/4)
    IMC_Lobby.uasset              — 로비 화면 Mapping Context
    IMC_Match.uasset              — 매치 화면 Mapping Context
```

### Build.cs 의존성 추가
- `CommonUI`
- `EnhancedInput` (이미 ADR 박힘, 추가 확인)
- `UMG` (이미)

## 2. 라이프사이클 다이어그램

### 로비 화면 (Lobby_Default)
```
AFantasyManagerGameModeBase::HandleStartingNewPlayer
  → AFantasyManagerPlayerController spawn
  → BeginPlay:
      → IMC_Lobby 등록 (Enhanced Input)
      → AFantasyManagerHUD spawn
      → HUD.ShowLobbyUI():
          → PlayerInfoWidget 생성 + 상단 헤더에 추가
          → LobbyMenuWidget push to CommonActivatableWidgetStack
          → PlayerInfoSubsystem delegate listen 시작
```

### 매치 화면 (Match_Default — `OpenLevel`로 진입)
```
AMatchGameMode::BeginPlay
  → AFantasyManagerPlayerController spawn (로비 화면에서 spawn된 PC와 별개 — World transition)
  → BeginPlay:
      → IMC_Match 등록 + IMC_Lobby 해제
      → AFantasyManagerHUD spawn
      → HUD.ShowMatchUI():
          → (v1 stub) 매치 진행 표시 widget 없음. cheat 콘솔만
```

### 매치 종료 → 로비 복귀
```
UMatchSubsystem::HandleMatchEnded
  → OpenLevel(Lobby_Default)
  → World transition → 새 PlayerController spawn → 새 HUD spawn
  → IMC_Lobby 등록 (자연 reset)
```

## 3. 이벤트 / 델리게이트 인벤토리

### PlayerInfoSubsystem (기존 — 신규 broadcast 추가 필요)
- `OnGoldChanged(int64 NewGold)` — `AddGold` / `DeductResources` / `SetGold` 변경 시
- `OnEssenceChanged(EHeritageEssenceType Type, int32 NewValue)` — `AddEssence` / `DeductResources` 변경 시
- **모든 변경 경로에서 fire 일관** (Spec Writing Checklist §2)

### SeasonSubsystem (기존)
- `OnRankPointChanged(int32 NewValue)` — 이미 존재 (§8)

### PlayerInfoWidget (신규)
- `UpdateGoldDisplay(int64)` — OnGoldChanged listen
- `UpdateEssenceDisplay(...)` — OnEssenceChanged listen
- `UpdateRankPointDisplay(int32)` — OnRankPointChanged listen
- BeginPlay 시 PlayerInfoSubsystem 현재 값으로 초기 표시

### LobbyMenuWidget (신규)
- `OnGachaClicked()` — 콘솔 log `[LobbyMenu] Gacha clicked (v2 stub)`
- `OnRecruitClicked()` — 콘솔 log (영입 시장)
- `OnCollectionClicked()` — 콘솔 log (영웅 컬렉션)
- `OnMatchStartClicked()` — **UMatchSubsystem::RequestMatchmaking(SyncPvP)** 호출 (실 동작)
- `OnBreedingClicked()` — 콘솔 log (교배 슬롯)

## 4. 통신 패턴

- **GameMode → HUD**: GameMode가 `HUDClass = AFantasyManagerHUD::StaticClass()` 등록. UE가 자동 spawn (PlayerController spawn 후)
- **HUD 자체 BeginPlay에서 맵 분기 결정** (2026-06-26 보강) — PlayerController의 HUD 캐스팅 호출 패턴 대신, HUD가 `GetWorld()->GetMapName()` 직접 체크 후 ShowLobbyUI / ShowMatchUI 자동 호출. 단순화 + PC BeginPlay 타이밍 의존성 제거
- **HUD ↔ HUDLayout**: HUD가 HUDLayout (UUserWidget) 생성 + AddToViewport. HUDLayout이 BindWidget으로 PlayerInfoWidget + MainStack 보유
- **HUD ↔ Stack**: HUDLayout.MainStack->AddWidget(LobbyMenuWidgetClass) — Activatable Stack push (C++ API `AddWidget` 사용. `PushWidget`은 BP UFUNCTION 전용)
- **Widget ↔ Subsystem**: Widget이 GameInstance에서 Subsystem 조회 후 delegate bind / 메서드 호출
- **LobbyMenuWidget → UMatchSubsystem**: MatchStart button → `RequestMatchmaking(SyncPvP)` 직접 호출 (기존 cheat 흐름과 동일)

## 5. Enhanced Input 셋업

### IA (Input Action)
- **IA_ToggleSpeed** — 매치 화면 배속 토글 (1/2/4 순환)
  - Trigger: Pressed
  - Value Type: Bool (Action만, 값 없음)
- (v2 후보) IA_UIBack, IA_UIConfirm 등 — Common UI Action Bar용. v1엔 stub

### IMC (Input Mapping Context)
- **IMC_Lobby**: 로비 화면용. 현재 v1엔 Action 없음 (button click 마우스 처리만). 자리만
- **IMC_Match**: 매치 화면용. `IA_ToggleSpeed` 등록 (key: Space 또는 숫자 1/2/4)

### PlayerController에 등록 흐름
```cpp
void AFantasyManagerPlayerController::SetupInputComponent()
{
    Super::SetupInputComponent();
    // Enhanced Input 시스템 활성화 + IMC 등록은 BeginPlay에서 (Subsystem 접근)
}

void AFantasyManagerPlayerController::BeginPlay()
{
    Super::BeginPlay();

    UEnhancedInputLocalPlayerSubsystem* InputSubsystem =
        ULocalPlayer::GetSubsystem<UEnhancedInputLocalPlayerSubsystem>(GetLocalPlayer());
    
    if (IsValid(InputSubsystem))
    {
        // 현재 맵에 따라 IMC 선택 (Lobby vs Match)
        const FString MapName = GetWorld()->GetMapName();
        if (MapName.Contains("Match"))
        {
            InputSubsystem->AddMappingContext(IMC_Match, /*Priority=*/0);
        }
        else
        {
            InputSubsystem->AddMappingContext(IMC_Lobby, /*Priority=*/0);
        }
    }
}
```

## 6. Common UI 셋업

### UMG 구조 — HUDLayout 패턴 (Lyra 일관, 2026-06-26 보강)

**핵심**: `UCommonActivatableWidgetStack`은 `UWidget` 기반 (UUserWidget 아님). C++의 `CreateWidget<T>`는 `T : UUserWidget` static_assert가 있어 직접 생성 불가. **Stack은 UMG Designer (Blueprint)에서 Panel로 배치 + `BindWidget` 패턴**이 관용.

구조:
```
AFantasyManagerHUD (AHUD)
  └ UHUDLayoutWidget* HUDLayout (UUserWidget, CreateWidget으로 생성, viewport 추가)
        ├ UPlayerInfoWidget* PlayerInfoWidget (BindWidget — UMG Designer에서 헤더 슬롯에 배치)
        └ UCommonActivatableWidgetStack* MainStack (BindWidget — UMG Designer에서 본문 슬롯에 배치)
              └ (런타임 push) ULobbyMenuWidget → 가챠 placeholder → ...
```

### Source 변경 (위 구조 반영)
```
Source/FantasyManager/Public/UI/
  FantasyManagerHUD.h        — AFantasyManagerHUD (HUDLayout 보유, ShowLobbyUI/ShowMatchUI)
  HUDLayoutWidget.h          — UHUDLayoutWidget (UUserWidget 상속, BindWidget 멤버)
  PlayerInfoWidget.h         — UPlayerInfoWidget (UCommonActivatableWidget 상속)
  LobbyMenuWidget.h           — ULobbyMenuWidget (UCommonActivatableWidget 상속)
```

`UHUDLayoutWidget` 핵심:
```cpp
UCLASS()
class FANTASYMANAGER_API UHUDLayoutWidget : public UUserWidget
{
    GENERATED_BODY()
public:
    UPROPERTY(meta=(BindWidget))
    UPlayerInfoWidget* PlayerInfoWidget;

    UPROPERTY(meta=(BindWidget))
    UCommonActivatableWidgetStack* MainStack;
};
```

`AFantasyManagerHUD` 핵심:
```cpp
UCLASS()
class FANTASYMANAGER_API AFantasyManagerHUD : public AHUD
{
    GENERATED_BODY()
public:
    void ShowLobbyUI();
    void ShowMatchUI();

protected:
    virtual void BeginPlay() override;

    // Blueprint child에서 지정 (HUDLayoutWidget Blueprint child 클래스)
    UPROPERTY(EditDefaultsOnly, Category="UI")
    TSubclassOf<UHUDLayoutWidget> HUDLayoutClass;

    UPROPERTY(EditDefaultsOnly, Category="UI")
    TSubclassOf<ULobbyMenuWidget> LobbyMenuWidgetClass;

private:
    UPROPERTY(Transient, Category="UI|Internal")
    TObjectPtr<UHUDLayoutWidget> HUDLayout;
};
```

### Activatable Widget 패턴
- **PlayerInfoWidget / LobbyMenuWidget**: `UCommonActivatableWidget` **직접 상속** (base class 안 만듦, CLAUDE.md "Don't design for hypothetical future requirements")
- 공통 로직 (사운드 / 트랜지션 효과 등) 필요해질 때 base class 추가
- LobbyMenuWidget이 `HUDLayout->MainStack->AddWidget(...)` 으로 push되어 Activatable 동작 (push/pop)

### 화면 stack 흐름 (v1 stub 자리잡기)
```
[Lobby_Default] AFantasyManagerHUD::BeginPlay:
  → 맵 이름 체크 (Match 포함 X → 로비)
  → ShowLobbyUI()
       → CreateWidget<UHUDLayoutWidget>(PC, HUDLayoutClass) → HUDLayout 생성
       → HUDLayout->AddToViewport() (UMG로 화면 표시)
       → HUDLayout이 BindWidget으로 PlayerInfoWidget + MainStack 이미 보유
       → PlayerInfoWidget: NativeOnInitialized에서 delegate listen
       → MainStack->AddWidget(LobbyMenuWidgetClass) — LobbyMenu push

[LobbyMenu] 가챠 button click (v1 stub 잠정 (a)):
  - 콘솔 log만 — placeholder widget push 안 함 (v1 자리잡기 최소화)
  - v2엔 본격 가챠 widget (디자인 명세 선행)
```

## 7. PlayerInfo widget 갱신 (Delegate 패턴)

### PlayerInfoSubsystem 변경 — broadcast 추가
- `AddGold` / `DeductResources` (Gold) / `SetGold`(cheat) 끝에 `OnGoldChanged.Broadcast(Gold)`
- `AddEssence` / `DeductResources` (Essence) 끝에 `OnEssenceChanged.Broadcast(Type, Value)`
- **모든 변경 경로에서 일관 fire** (Cheat_AddGold / Cheat_AddEssence도 같은 흐름)

### Widget 패턴
```cpp
void UPlayerInfoWidget::NativeOnInitialized()
{
    Super::NativeOnInitialized();

    UPlayerInfoSubsystem* PIS = GetGameInstance()->GetSubsystem<UPlayerInfoSubsystem>();
    if (IsValid(PIS))
    {
        PIS->OnGoldChanged.AddDynamic(this, &UPlayerInfoWidget::OnGoldChanged);
        PIS->OnEssenceChanged.AddDynamic(this, &UPlayerInfoWidget::OnEssenceChanged);
        // 초기값 표시
        UpdateGoldDisplay(PIS->GetGold());
        UpdateEssenceDisplay(EHeritageEssenceType::General, PIS->GetEssence(EHeritageEssenceType::General));
    }

    USeasonSubsystem* SS = GetGameInstance()->GetSubsystem<USeasonSubsystem>();
    if (IsValid(SS))
    {
        SS->OnRankPointChanged.AddDynamic(this, &UPlayerInfoWidget::OnRankPointChanged);
        UpdateRankPointDisplay(SS->GetCurrentRankPoint());
    }
}
```

### Cleanup
- `NativeDestruct`에서 delegate unbind (메모리 누수 방지)

## 8. Mental Simulation

**시나리오: 사용자가 첫 PIE 시작 → 가챠 button click**

1. PIE 시작 → Lobby_Default 로드
2. `AFantasyManagerGameModeBase::HandleStartingNewPlayer` → `AFantasyManagerPlayerController` spawn
3. PlayerController BeginPlay:
   - `UEnhancedInputLocalPlayerSubsystem`에 `IMC_Lobby` 등록
   - `AFantasyManagerHUD` spawn
4. HUD BeginPlay:
   - `UPlayerInfoWidget` 생성 → viewport 헤더 (alignment top)
   - `UCommonActivatableWidgetStack` 생성 → viewport 본문
   - `ULobbyMenuWidget` push to stack
5. **PlayerInfoWidget 초기화**:
   - PlayerInfoSubsystem `OnGoldChanged` listen + 현재 Gold 표시 (13950)
   - SeasonSubsystem `OnRankPointChanged` listen + 현재 RankPoint 표시 (0)
6. **LobbyMenuWidget 표시** — 5 button 보임
7. 사용자 "가챠" button click:
   - `ULobbyMenuWidget::OnGachaClicked()` 호출
   - 콘솔 log `[LobbyMenu] Gacha clicked (v2 stub)`
   - (v1 stub) widget push 없음 또는 placeholder push
8. 사용자 "매치 시작" button click:
   - `UMatchSubsystem::RequestMatchmaking(EMatchMode::SyncPvP)` 호출
   - 기존 흐름 — Stub matchmaking → OpenLevel(Match_Default)
   - World transition → 새 PC + 새 HUD spawn
   - PC BeginPlay: 맵 이름 "Match" 포함 → `IMC_Match` 등록 (IMC_Lobby는 자연 reset)
   - HUD BeginPlay: `ShowMatchUI()` — v1엔 stub

## 9. Open Questions

1. **Common UI Style Library 도입 시점** — v1엔 기본 스타일 + 색상만. v2엔 본격
2. **PlayerInfo widget 위치 디자인** — 잠정 상단 헤더 가로 layout. 디자인 다듬기는 v2
3. **LobbyMenu button 디자인** — 잠정 5 button vertical layout. 디자인 다듬기는 v2
4. **가챠/영입/컬렉션/교배 button click 시 placeholder widget push 여부**
   - (a) v1엔 콘솔 log만 — 자리잡기 최소 ★ **확정 (2026-06-26)**
   - (b) placeholder widget push (단순 "TODO: 가챠 UI" 텍스트 + Back button) — Common UI stack 패턴 동작 검증
   - **(a)로 확정** — v1 자리잡기 최소. Activatable Stack 동작은 LobbyMenu push만으로 충분 검증
5. **IMC 전환 패턴** — 맵 이름 기반 (v1) vs GameMode 직접 호출 (정도)
   - (a) PC BeginPlay에서 맵 이름 체크 (단순)
   - (b) AMatchGameMode가 BeginPlay에서 PC에게 SetMatchInputContext() 호출 (정도)
   - **잠정 (a)** — v1 자리잡기. v2엔 (b) 검토

## 10. 빌드 / 활성화 체크리스트

1. `.uproject` `CommonUI` 플러그인 활성화 (사용자 승인 받음)
2. `FantasyManager.Build.cs`에 `CommonUI` 모듈 추가
3. VS 프로젝트 파일 재생성 + Development 빌드
4. UE Editor 재시작 후 CommonUI 클래스 사용 가능 확인

## 11. v2 백로그 (이 spec 외)

- 본격 가챠 UI (디자인 명세 선행)
- 본격 영입 시장 UI
- 본격 영웅 컬렉션 UI
- 본격 덱빌딩 UI
- 본격 밴픽 UI
- 매치 결과 화면
- 사용자 설정 메뉴 (음량 / 그래픽)
- Common UI Action Bar (컨트롤러 지원 시점)
- Common UI Style Library 본격 (디자이너 작업)
