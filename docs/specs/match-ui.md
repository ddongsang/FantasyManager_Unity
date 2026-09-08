# 매치 UI 구현 명세

> 작성: 2026-06-30 (재작성)
> 의존 design: `docs/design/02-systems/match-ui.md` (2026-06-30 개정 + 사용자 검토 반영)
> 의존 spec: `docs/specs/combat.md` §1~§9 (백엔드 완결) / `docs/specs/c2-input-ui.md` (Common UI 인프라)
> 의존 ADR: 2026-06-25 Common UI / 2026-06-26 UE 5.8 + MCP

## 0. 목표 / 범위

### 목표 (v1 (A) 자리잡기 — 이번 사이클)
1. **RoundInProgress 관전 UI** — MatchHUDWidget (HP bar 2 + 라운드 시간 + 배속 토글)
2. **영웅 head HP** — HeroHealthBarWidget (UWidgetComponent로 영웅 위 attach, World Space)
3. **사망 시각화** — AHeroPawn::OnDeath에서 SetHidden 대신 **Death Anim 재생**
4. **MatchEnd 화면** — MatchEndWidget (결과 + 보상 + 로비 button)
5. **승패 판정 fix** — `AMatchGameState::GetWinningTeam` 정규화 % 비교로 변경 (사용자 결정 2026-06-30)
6. **TeamA/B MaxHP 필드** — AMatchGameState에 추가, 정규화 분모 사용
7. **combat.md §3.11 명세 보강** — Hide → Death Anim 재생

### 범위 외 ((B) / (C) / v1 후반)
- **(B) FormationTacticSetup 본격** — Hero Detail Panel + 작전 슬롯 ▲▼ + 역할 dropdown 3축 + 팀 지침 dropdown + **horizontal list (보유 영웅 모두 + 5명 드래그)** + TacticEdit 재사용
- **(C) 완결** — Battlefield View 드래그 배치 + head HP 본격 (Name + 시각 디자인)
- **v1 후반** — 도트 popup / 사망 알림 / 영웅별 stat / 작전 프리셋 / 덱빌딩 시스템 / horizontal list 정렬·필터
- **v2** — 동기 PvP Banpick / 방어자 setup 노출 / 카메라 조작 / 팀 지침 본격 재디자인 / 영웅 작전 카드 grid / 보상 애니메이션
- **v3** — 매치 리플레이

## 1. 파일/폴더 구조

### Source (C++ 신규)
```
Source/FantasyManager/
  Public/UI/
    MatchHUD.h                 — AMatchHUD (AHUD) — 매치 화면 전용 HUD
                                 (사용자 결정 2026-06-30 — Lobby/Match HUD 분리)
                                 ShowMatchUI / HandleMatchEnded
    MatchHUDLayoutWidget.h     — UMatchHUDLayoutWidget (UUserWidget)
                                 BindWidget: MainStack (CommonActivatableWidgetStack)
                                 PlayerInfoWidget 없음 (로비 전용)
    MatchHUDWidget.h           — UMatchHUDWidget (UCommonActivatableWidget)
                                 상단 헤더 — HP bar 2 + Round info + Speed toggle
                                 BlueprintImplementableEvent: UpdateTeamAHP / UpdateTeamBHP /
                                 UpdateRoundInfo / UpdateRoundTime / UpdateSpeedDisplay
    HeroHealthBarWidget.h      — UHeroHealthBarWidget (UUserWidget)
                                 영웅 위 World Space HP bar (UWidgetComponent attach)
                                 BlueprintImplementableEvent: UpdateHealth(Current, Max)
    MatchEndWidget.h           — UMatchEndWidget (UCommonActivatableWidget)
                                 결과 + 보상 + 로비 button
                                 BlueprintImplementableEvent: ShowResult / ShowReward
                                 UFUNCTION(BlueprintCallable): OnReturnToLobbyClicked
  Private/UI/  — mirror

Content/UI/Widgets/Match/
  WBP_HUDLayout_Match.uasset   — UMatchHUDLayoutWidget Blueprint child
  WBP_MatchHUD.uasset
  WBP_HeroHealthBar.uasset
  WBP_MatchEnd.uasset

Content/Blueprints/
  BP_MatchHUD.uasset           — AMatchHUD Blueprint child
                                 (HUDLayoutClass = WBP_HUDLayout_Match,
                                  MatchHUDWidgetClass / MatchEndWidgetClass / HealthBarWidgetClass)
```

### Source (기존 — rename)
- **`Public/UI/FantasyManagerHUD.h` → `Public/UI/LobbyHUD.h`** (사용자 결정 2026-06-30 — Match HUD 분리에 짝)
  - 클래스 `AFantasyManagerHUD` → `ALobbyHUD`
  - ShowMatchUI / HandleMatchEnded 제거 (AMatchHUD로 이전)
- `Private/UI/FantasyManagerHUD.cpp` → `Private/UI/LobbyHUD.cpp`
- BP child: `BP_FantasyManagerHUD` → `BP_LobbyHUD` (UE Editor 작업 — parent class 변경)
- BP_FantasyManagerGameModeBase의 HUDClass = `BP_LobbyHUD`

### Source (기존 수정)
- **`Public/Hero/HeroPawn.h`** — HealthBarWidgetComp + HealthBarWidgetClass + DeathAnim 추가
- **`Private/Hero/HeroPawn.cpp`** — OnDeath Death Anim 재생 + HealthBar attach
- **`Public/Data/CharacterData.h`** — **`SpawnClass` 필드 신규 (TSubclassOf<AHeroPawn>)** + **MeshPath/MeshScale 제거** (BP 권위)
- **`Content/Data/CharacterTable.csv`** — **MeshPath/MeshScale 컬럼 제거 + SpawnClass 컬럼 신규** + 5종 path 채움
- `Public/Match/MatchGameState.h` — TeamA/B MaxHP UPROPERTY Replicated
- `Private/Match/MatchGameState.cpp` — GetWinningTeam fix (정규화 % 비교)
- `Private/Match/MatchGameMode.cpp` — SpawnTeamPawns가 CharacterData.SpawnClass 사용 + TeamMaxHP 합 계산 + GameState 설정 + HUDClass = AMatchHUD

### Content (기존 수정 — BP child 5종 신규)
- **`Content/Characters/HeroPawn/`** (또는 적당 위치):
  - `BP_HeroPawn_Dragon.uasset` (parent: AHeroPawn) — Mesh = cute_dragon01 + DeathAnim = SceneImport_dragon_die
  - `BP_HeroPawn_Vegibi.uasset` — Mesh = Vegebi + DeathAnim = SceneImport_Vegebi_Die
  - `BP_HeroPawn_Magictree.uasset` — Mesh = Magictree + DeathAnim = SceneImport_Magictree_Die
  - `BP_HeroPawn_Snake.uasset` — Mesh = Snake + DeathAnim = SceneImport_Snake_Die
  - `BP_HeroPawn_Momo.uasset` — Mesh = momo_n1 + DeathAnim = SceneImport_momo_Die
- (UE Editor 작업 — 사용자가 5종 BP child 생성 + 각 BP Default에 Mesh / DeathAnim / HealthBarWidgetClass 지정)

### Build.cs 의존성 변경 없음 (기존 UMG / CommonUI / CommonInput 사용)

## 2. 라이프사이클 다이어그램

### 매치 진입 → MatchHUD 표시
```
UMatchSubsystem::RequestMatchmaking(SyncPvP)
  → OpenLevel(Match_Default)
  → AMatchGameMode::BeginPlay
    → InitializeMatch → SpawnHeroPawns → SpawnTeamPawns
      → 각 Hero: CharacterData.SpawnClass 사용해서 SpawnActor (BP_HeroPawn_*)
        → BP의 Default에서 Mesh / DeathAnim / HealthBarWidgetClass 자동 적용
        → AHeroPawn::InitializeForMatch:
            HealthBarWidgetComp Mesh attach (머리 위 200cm)
            HealthBarWidget UpdateHealth 초기값
      → TeamA MaxHP 합 계산 → AMatchGameState->TeamAMaxHP (Replicated)
      → TeamB MaxHP 합 계산 → AMatchGameState->TeamBMaxHP (Replicated)
    → TransitionToState(RoundInProgress)
  → AMatchHUD spawn (AMatchGameMode HUDClass 설정으로 자동)
  → AMatchHUD::BeginPlay
    → ShowMatchUI() 무조건 호출 (맵 이름 분기 X — GameMode가 보장)
      → UMatchHUDLayoutWidget 생성 (HUDLayoutClass) + AddToViewport
      → MatchHUDWidget → MainStack에 AddWidget
      → AMatchGameMode->OnMatchEndedEvent listen
```

> 변경 사항 (사용자 결정 2026-06-30):
> - **HUD 클래스 분리** — `AMatchHUD` (Match 전용) + `ALobbyHUD` (기존 AFantasyManagerHUD rename)
> - `AMatchHUD::BeginPlay`엔 맵 이름 분기 없음 (GameMode가 보장). 무조건 `ShowMatchUI`
> - **HUDLayout 분리** — `UMatchHUDLayoutWidget` (MainStack만) vs `UHUDLayoutWidget` (PlayerInfo + MainStack, 로비)
> - **영웅 자산 = BP child 권위** — SpawnTeamPawns가 `CharacterData.SpawnClass.LoadSynchronous()` 사용. Mesh/DeathAnim은 BP Default에서 자동
> - csv MeshPath / MeshScale / DeathAnimPath **제거** (BP 권위)

### RoundInProgress 동안 UI 갱신
```
AMatchGameMode::Tick (RoundInProgress)
  → GS->TeamAAccumulatedHP / TeamBAccumulatedHP 갱신 (Replicated)
    → OnRep_TeamAAccumulatedHP → MatchHUDWidget delegate broadcast → UpdateTeamAHP
  → GS->MatchElapsedTime 갱신
    → OnRep_MatchElapsedTime → MatchHUDWidget delegate → UpdateRoundTime
  → UCombatSubsystem::SimulateTick → 영웅 HP 변경
    → UHeroAttributeSet::PostGameplayEffectExecute
      → AHeroPawn::OnHealthChanged broadcast
      → HeroHealthBarWidget::UpdateHealth(Current, Max)
```

### 영웅 사망 흐름 (combat.md §3.11 보강)
```
UHeroAttributeSet::PostGameplayEffectExecute (Health ≤ 0)
  → Cast<AHeroPawn>(GetOwningActor())->OnDeath()
  → AHeroPawn::OnDeath:
      (제거) SetActorHiddenInGame(true)
      (신규) SkeletalMeshComponent->PlayAnimation(DeathAnim, /*bLooping=*/false)
              자산 path: CharacterTable.DeathAnimPath (TSoftObjectPtr<UAnimSequence>)
              예: Content/Characters/Dragon/Animation/SceneImport_dragon_die
      (신규) HealthBarWidgetComp->SetVisibility(false)   // 사망 영웅 head HP 숨김
      → 시뮬 틱에서는 IsAlive() == false → EvaluateHeroAction 건너뜀 (기존)
```

### 매치 종료 → MatchEnd 표시
```
AMatchGameMode::EndMatch(Outcome)
  → DetermineOutcome — AMatchGameState::GetWinningTeam (% 정규화 비교, fix됨)
  → ComputeResult — RewardGold / RewardEssence / RankPointDelta (combat.md §8 그대로)
  → OnMatchEndedEvent.Broadcast(FMatchResult)
  → AMatchHUD::HandleMatchEnded (listen 박혀있음)
    → MatchEndWidget → MainStack에 AddWidget (MatchHUD 위로 push)
    → EndWidget->ShowResult(Outcome) — WIN/LOSE/DRAW 색상 표시
    → EndWidget->ShowReward(Gold, Essence, RankPointDelta) — 보상 표시
```

### 로비 복귀
```
사용자 "확인" button click
  → MatchEndWidget::OnReturnToLobbyClicked (UFUNCTION)
    → UMatchSubsystem::HandleMatchEnded이 OpenLevel(Lobby_Default) 호출 흐름은 이미 박혀있음
    → 또는 명시적 OpenLevel(Lobby_Default)
  → World transition → 새 HUD spawn → ShowLobbyUI (C2 박힘)
```

## 3. 이벤트 / 델리게이트 인벤토리

### AMatchGameState (Replicated 필드)
| 필드 | 타입 | 신규? | 갱신 |
|------|------|-------|------|
| `TeamAAccumulatedHP` | float | 기존 | 매 시뮬 틱 |
| `TeamBAccumulatedHP` | float | 기존 | 매 시뮬 틱 |
| `TeamAMaxHP` | float | **신규** | InitializeMatch에서 1회 |
| `TeamBMaxHP` | float | **신규** | 동일 |
| `MatchElapsedTime` | float | 기존 | 매 Tick |
| `CurrentRound` | int32 | 기존 | TransitionTo(RoundInProgress) |
| `SpeedMultiplier` | float | 기존 | SetSpeedMultiplier |
| `MaxRounds` | int32 | 기존 또는 ConstantTable | InitializeMatch |

OnRep 함수 추가 (UI 갱신 hook):
- `OnRep_TeamAAccumulatedHP` → MatchHUDWidget delegate broadcast
- `OnRep_TeamBAccumulatedHP` → 동일
- `OnRep_MatchElapsedTime` → 동일
- `OnRep_CurrentRound` → 동일
- `OnRep_SpeedMultiplier` → 동일

### AMatchGameMode (기존 델리게이트)
- `OnMatchStateChanged` — RoundInProgress 진입 시 MatchHUD 활성
- `OnRoundStart / OnRoundEnd` — Round 카운터 갱신
- `OnMatchEndedEvent(FMatchResult)` — MatchEnd 표시 ★ 본 spec 핵심 hook

### AHeroPawn (기존 + 보강)
- `OnHealthChanged` — UHeroAttributeSet HP 변경 시 broadcast (head HP bar 갱신)
- `OnDeath` — **Hide 제거, Death Anim 재생** (Phase 2 변경)

### MatchHUDWidget (신규)
| 함수 | 종류 | 비고 |
|------|------|------|
| `UpdateTeamAHP(int32 Current, int32 Max)` | BlueprintImplementableEvent | Text Block / Progress Bar 갱신 |
| `UpdateTeamBHP(int32 Current, int32 Max)` | 동일 | |
| `UpdateRoundInfo(int32 CurrentRound, int32 MaxRounds)` | 동일 | "Round 1/3" 표시 |
| `UpdateRoundTime(float Elapsed, float Total)` | 동일 | "47s" 카운트다운 |
| `UpdateSpeedDisplay(float Multiplier, bool bIsAsync)` | 동일 | 1x/2x/4x 표시. bIsAsync=false면 disabled |
| `OnSpeedToggleClicked` | UFUNCTION(BlueprintCallable) | 비동기 PvP만 동작. 동기 PvP면 no-op |

### MatchEndWidget (신규)
| 함수 | 종류 | 비고 |
|------|------|------|
| `ShowResult(EMatchOutcome Outcome)` | BlueprintImplementableEvent | WIN(초록) / LOSE(빨강) / DRAW(노랑) |
| `ShowReward(int64 Gold, int32 Essence, int32 RankPointDelta)` | 동일 | 단순 텍스트 표시 (애님 X, v2) |
| `OnReturnToLobbyClicked` | UFUNCTION(BlueprintCallable) | OpenLevel(Lobby_Default) |

### HeroHealthBarWidget (신규)
| 함수 | 종류 |
|------|------|
| `UpdateHealth(float Current, float Max)` | BlueprintImplementableEvent. Progress Bar + Text |

## 4. 통신 패턴

| 통신 | 패턴 |
|------|------|
| **AMatchGameMode → AMatchGameState** | SpawnTeamPawns에서 TeamMaxHP 합 계산 → GS->TeamA/BMaxHP 설정 (서버 권한, Replicated) |
| **AMatchGameState → MatchHUDWidget** | OnRep_* 함수에서 widget delegate broadcast. Tick polling 안 함 (delegate 정도) |
| **AHeroPawn → HeroHealthBarWidget** | InitializeForMatch에서 HealthBarWidgetComp attach + UpdateHealth 초기값. HP 변경 시 OnHealthChanged delegate → UpdateHealth |
| **AMatchGameMode → AMatchHUD** | OnMatchEndedEvent listen → MatchEndWidget AddWidget. AMatchHUD가 매치 화면 전용 HUD (Lobby HUD와 분리) |
| **MatchEndWidget → World** | OnReturnToLobbyClicked → OpenLevel(Lobby_Default). UMatchSubsystem::HandleMatchEnded 흐름 중복 X (이미 매치 종료 흐름 박혀있음) |

## 5. GetWinningTeam fix (사용자 결정 2026-06-30)

### 위치
`Source/FantasyManager/Private/Match/MatchGameState.cpp:35-42`

### 현재 (절대값 비교, fix 필요)
```cpp
int32 AMatchGameState::GetWinningTeam() const
{
    if (FMath::IsNearlyEqual(TeamAAccumulatedHP, TeamBAccumulatedHP, 0.01f))
        return -1; // Draw
    return (TeamAAccumulatedHP > TeamBAccumulatedHP) ? 0 : 1;
}
```

### Fix (정규화 % 비교)
```cpp
int32 AMatchGameState::GetWinningTeam() const
{
    const float RatioA = (TeamAMaxHP > 0.0f) ? (TeamAAccumulatedHP / TeamAMaxHP) : 0.0f;
    const float RatioB = (TeamBMaxHP > 0.0f) ? (TeamBAccumulatedHP / TeamBMaxHP) : 0.0f;

    if (FMath::IsNearlyEqual(RatioA, RatioB, 0.001f))
    {
        return -1; // Draw
    }
    return (RatioA > RatioB) ? 0 : 1;
}
```

### TeamMaxHP 초기화 위치
`AMatchGameMode::SpawnTeamPawns(Team, ZoneCenter, SpawnRotation)` 끝부분 또는 `SpawnHeroPawns` 끝에서 양 팀 한 번에 계산:

```cpp
// SpawnTeamPawns 또는 SpawnHeroPawns 끝
float TeamMaxHP = 0.0f;
for (AHeroPawn* Pawn : Team.Pawns)
{
    if (IsValid(Pawn))
    {
        TeamMaxHP += Pawn->GetMaxHealth();
    }
}
if (AMatchGameState* GS = GetGameState<AMatchGameState>())
{
    // TeamA 또는 TeamB 구분 — implementer 판단 (호출자에 따라)
}
```

implementer 판단: SpawnTeamPawns에 TeamSide enum 인자 추가 vs SpawnHeroPawns 끝에 양 팀 한 번에 계산.

### 포인트 산출은 변경 X
combat.md §8 `ComputeRankPointDelta` (MatchSubsystem.cpp:166-219) — `Diff / MaxPossibleScore` 정규화 이미 적용. 그대로 사용.

## 6. AHeroPawn::OnDeath Death Anim 재생 (combat.md §3.11 보강)

### 위치
`Source/FantasyManager/Private/Hero/HeroPawn.cpp::OnDeath()`

### 현재
```cpp
void AHeroPawn::OnDeath()
{
    SetActorHiddenInGame(true);
}
```

### Fix
```cpp
void AHeroPawn::OnDeath()
{
    // 시각: Death Anim 재생 (사용자 결정 2026-06-30, SetHidden 제거)
    // APawn엔 GetMesh() 없음 — MeshComponent.Get() 사용 (2026-07-03 reviewer fix)
    USkeletalMeshComponent* MeshComp = MeshComponent.Get();
    if (IsValid(MeshComp) && IsValid(DeathAnim))
    {
        MeshComp->PlayAnimation(DeathAnim, /*bLooping=*/false);
    }
    else if (IsValid(MeshComp))
    {
        UE_LOG(LogCombat, Warning,
            TEXT("AHeroPawn::OnDeath - DeathAnim is null for Hero=%s. SkeletalMesh continues at idle."),
            *GetNameSafe(this));
    }

    // UI: head HP widget 숨김 (HP 0 표시 무의미)
    if (IsValid(HealthBarWidgetComp))
    {
        HealthBarWidgetComp->SetVisibility(false);
    }

    // 시뮬: IsAlive() == false로 자연 처리 (기존 §3.3에서 처리)
}
```

### ⚠️ DeathAnim 자산 미완 (2026-07-03)

코드는 위 fix 완료. 다만 자산 재임포트 미완 — 다음 anim 작업 사이클에 처리.

**원인**: 5종 캐릭터의 `SceneImport_*_Die.uasset` 자산이 **`UInterchangeSceneImportAsset` (또는 `UFbxSceneImportData`) 컨테이너 타입**이라 `TObjectPtr<UAnimSequence>` 필드에 직접 할당 불가 (BP Default에서 슬롯 잠김 / assign 시 튕김).

**해결 대기**: 5종 FBX 재임포트 시 **"Scene Import" 옵션 해제 + "Animation" 만 체크** → 순수 `UAnimSequence` 자산 별도 생성 → BP 각각 할당.

**v1 자리잡기 관점**: DeathAnim null 상태 유지 (코드 Warning log만 남기고 조용히 넘어감). 매치 자리잡기 검증엔 지장 없음. (사용자 결정 2026-07-03)

### DeathAnim 멤버 추가 (BP 권위 — 사용자 결정 2026-06-30)
`AHeroPawn.h`:
```cpp
/** Death Animation — Blueprint child (BP_HeroPawn_*)에서 지정 */
UPROPERTY(EditDefaultsOnly, BlueprintReadOnly, Category="Combat")
TObjectPtr<UAnimSequence> DeathAnim;
```

> **변경 (사용자 결정 2026-06-30)**: csv DeathAnimPath 컬럼 X. **BP child가 권위** — BP_HeroPawn_Dragon 등 5종 BP에 DeathAnim 직접 지정. UE Editor에서 캐릭터별 BP child의 Default 값 설정.
>
> 이유: Mesh와 Anim은 캐릭터별 자산 묶음 — 같이 관리해야 일관. csv는 기획 데이터 (HP/Atk/Def/ClassId 등)만.

### BP child 5종 신규 (UE Editor 작업)
| BP | Mesh | DeathAnim |
|----|------|-----------|
| BP_HeroPawn_Dragon | cute_dragon01 | SceneImport_dragon_die |
| BP_HeroPawn_Vegibi | Vegebi | SceneImport_Vegebi_Die |
| BP_HeroPawn_Magictree | Magictree | SceneImport_Magictree_Die |
| BP_HeroPawn_Snake | Snake | SceneImport_Snake_Die |
| BP_HeroPawn_Momo | momo_n1 | SceneImport_momo_Die |

### SpawnTeamPawns 변경 (CharacterData.SpawnClass 사용)
```cpp
// AMatchGameMode::SpawnTeamPawns 변경
TSubclassOf<AHeroPawn> SpawnClass = CharacterData.SpawnClass.LoadSynchronous();
if (!IsValid(SpawnClass))
{
    UE_LOG(LogMatch, Warning, TEXT("SpawnTeamPawns - CharacterData.SpawnClass null for CharacterId=%d, fallback to AHeroPawn"), CharacterData.CharacterId);
    SpawnClass = AHeroPawn::StaticClass();
}
AHeroPawn* Pawn = World->SpawnActor<AHeroPawn>(SpawnClass, Pos, SpawnRotation, SpawnParams);
```

### FCharacterData 변경
```cpp
// Source/FantasyManager/Public/Data/CharacterData.h
USTRUCT(BlueprintType)
struct FANTASYMANAGER_API FCharacterData : public FTableRowBase
{
    GENERATED_BODY()

    // 제거: MeshPath, MeshScale (BP 권위로 이동)

    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Character")
    FText DisplayName;

    /** Pawn Blueprint child class (BP_HeroPawn_* — Mesh / DeathAnim 박힘) */
    UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Character")
    TSoftClassPtr<AHeroPawn> SpawnClass;

    // 기획 stats 그대로 (HP / Atk / Def / ClassId 등)
    // ...
};
```

### CharacterTable.csv 마이그레이션
**제거**: `MeshPath`, `MeshScale` 컬럼
**신규**: `SpawnClass` 컬럼

```
---,DisplayName,SpawnClass,BaseHP,...,ClassId
1,오크 전사 그라르,/Game/Blueprints/Characters/BP_HeroPawn_Dragon.BP_HeroPawn_Dragon_C,1000,...,Warrior
2,엘프 궁수 리나,/Game/Blueprints/Characters/BP_HeroPawn_Vegibi.BP_HeroPawn_Vegibi_C,...,Archer
3,인간 마법사 칼,/Game/Blueprints/Characters/BP_HeroPawn_MagicTree.BP_HeroPawn_MagicTree_C,...,Mage
4,그림자 단검 시인,/Game/Blueprints/Characters/BP_HeroPawn_Snake.BP_HeroPawn_Snake_C,...,Rogue
5,빛의 사제 엘렌,/Game/Blueprints/Characters/BP_HeroPawn_MoMo.BP_HeroPawn_MoMo_C,...,Healer
```

> **경로 정정 (2026-07-03)**: BP 실제 위치 = `Content/Blueprints/Characters/` (초안 `Content/Characters/HeroPawn/` 아님). 이름도 대소문자 정확히 (`MagicTree`, `MoMo` 등).

### AHeroPawn::InitializeForMatch 변경
csv DeathAnimPath / MeshPath 비동기 로드 코드 **제거**. BP child Default에서 자동 설정됨.

```cpp
// AHeroPawn::InitializeForMatch
// (제거) MeshPath / DeathAnimPath csv lookup 코드
// (그대로) HealthBarWidgetComp attach + UpdateHealth
// (그대로) HeroInfo 저장 + ASC InitializeForMatch
```

### combat.md §3.11 명세 갱신 동반
combat.md §3.11 "사망 영웅 SetHidden" 부분 → "Death Anim 재생 + 그대로 둠" + Anim 자산 BP 권위로 변경. 본 spec 작업과 같이.

### 영향 — MeshScale ADR (2026-06-23)
ADR 2026-06-23 박힌 "csv MeshScale 컬럼"이 제거됨. ADR superseded — 새 ADR 박을 가치:
- 2026-06-30 "영웅 자산 위치 = AHeroPawn BP child 권위, csv MeshPath/MeshScale/DeathAnim 모두 제거"
- Mesh 스케일은 BP child의 SkeletalMeshComponent Transform에 직접 박음 (UE Editor 작업)

## 7. HeroHealthBarWidget Screen Space Attach 패턴 (2026-07-03 방향 전환)

### 방향 전환 이력

초기 spec은 **World Space** 방식이었으나 2026-07-03 자리잡기 iteration에서 세 문제가 겹쳐 **Screen Space**로 전환:

1. **회전 딸림**: SkeletalMesh 자식이라 캐릭터 Yaw 회전에 딸려감 → `SetUsingAbsoluteRotation(true)`로 부분 해결
2. **크기 상속**: 부모 mesh scale (캐릭터별 30~300)이 위젯에도 상속 → `SetUsingAbsoluteScale(true)`
3. **회전 90도 어긋남**: World Space는 위젯 표면이 X+ 방향인데 top-down 쿼터뷰 카메라는 -Z 향함 → **Screen Space 전환**

**결정**: Screen Space (항상 카메라 정면, 원근감 없음) + Absolute Scale (부모 상속 무시) + auto position (mesh scale로 나눠 world 높이 통일). 원근감 필요 시 v2에 Custom Billboard component(Tick으로 카메라 향함)로 upgrade.

### Attach — UWidgetComponent

`AHeroPawn.h` 멤버:
```cpp
UPROPERTY(VisibleAnywhere, BlueprintReadOnly, Category="UI")
TObjectPtr<UWidgetComponent> HealthBarWidgetComp;

UPROPERTY(EditDefaultsOnly, BlueprintReadOnly, Category="UI")
TSubclassOf<UHeroHealthBarWidget> HealthBarWidgetClass;
```

`AHeroPawn.cpp` 생성자 (Screen Space 세팅):
```cpp
HealthBarWidgetComp = CreateDefaultSubobject<UWidgetComponent>(TEXT("HealthBarWidgetComp"));
HealthBarWidgetComp->SetupAttachment(MeshComponent);
HealthBarWidgetComp->SetWidgetSpace(EWidgetSpace::Screen);
HealthBarWidgetComp->SetDrawAtDesiredSize(true);  // WBP UMG layout이 크기 결정
HealthBarWidgetComp->SetTwoSided(false);
// 회전/스케일 부모(SkeletalMesh) 상속 무시 — mesh scale 다양(30~300)에 대응.
HealthBarWidgetComp->SetUsingAbsoluteRotation(true);
HealthBarWidgetComp->SetUsingAbsoluteScale(true);
// Location은 InitializeForMatch에서 mesh scale 기반 자동 계산 (BP override 무의미).
HealthBarWidgetComp->SetRelativeLocation(FVector(0.0f, 0.0f, 200.0f));
```

### 위치 auto 계산 — mesh scale 기반

`AHeroPawn::InitializeForMatch`:
```cpp
if (IsValid(HealthBarWidgetClass) && IsValid(HealthBarWidgetComp))
{
    HealthBarWidgetComp->SetWidgetClass(HealthBarWidgetClass);

    // 위치 자동 계산: mesh scale이 캐릭터별로 다양해서 균일 world 높이 유지 위해
    // RelativeLocation.Z = 목표world높이 / MeshScale. BP Default 값은 무의미.
    if (IsValid(MeshComponent))
    {
        const float MeshScale = MeshComponent->GetRelativeScale3D().Z;
        if (MeshScale > KINDA_SMALL_NUMBER)
        {
            constexpr float DesiredWorldHeight = 300.0f;  // 캐릭터 위 world 300cm 잠정
            HealthBarWidgetComp->SetRelativeLocation(
                FVector(0.0f, 0.0f, DesiredWorldHeight / MeshScale));
        }
    }

    // 초기값 표시 (Widget 인스턴스는 GetUserWidgetObject()로 취득)
    if (UHeroHealthBarWidget* HealthBarWidget =
            Cast<UHeroHealthBarWidget>(HealthBarWidgetComp->GetUserWidgetObject()))
    {
        HealthBarWidget->UpdateHealth(GetCurrentHP(), GetMaxHP());
    }
}
```

### UI 갱신 — BindWidget 방식 (ADR 2026-07-03)

`UHeroHealthBarWidget`은 `BindWidget`으로 `ProgressBar_HP` 참조. C++에서 직접 `SetPercent(Current / Max)`:

```cpp
// UHeroHealthBarWidget.cpp
void UHeroHealthBarWidget::UpdateHealth(float Current, float Max)
{
    if (IsValid(ProgressBar_HP) && Max > 0.0f)
    {
        ProgressBar_HP->SetPercent(Current / Max);
    }
}
```

HP 변경 시 갱신 (UHeroAttributeSet PostGameplayEffectExecute 또는 OnHealthChanged delegate):
```cpp
if (IsValid(HealthBarWidgetComp))
{
    if (UHeroHealthBarWidget* HealthBarWidget =
            Cast<UHeroHealthBarWidget>(HealthBarWidgetComp->GetUserWidgetObject()))
    {
        HealthBarWidget->UpdateHealth(NewHealth, MaxHealth);
    }
}
```

### HealthBarWidgetClass 설정
**사용자 결정 2026-06-30**: BP child 권위 (Mesh와 일관).
- BP_HeroPawn_Dragon / Vegibi / MagicTree / Snake / MoMo 각 BP Default에서 `HealthBarWidgetClass = WBP_HeroHealthBar` 지정

## 8. AMatchHUD 신규 구현 + ALobbyHUD rename

### 8.1 ALobbyHUD rename (사용자 결정 2026-06-30)

**Rename**:
- `Source/FantasyManager/Public/UI/FantasyManagerHUD.h` → `Public/UI/LobbyHUD.h`
- `Source/FantasyManager/Private/UI/FantasyManagerHUD.cpp` → `Private/UI/LobbyHUD.cpp`
- 클래스: `AFantasyManagerHUD` → `ALobbyHUD`
- BP child: `BP_FantasyManagerHUD` → `BP_LobbyHUD` (UE Editor 작업 — parent class 변경)
- BP_FantasyManagerGameModeBase의 HUDClass = `BP_LobbyHUD`

**ALobbyHUD 책임 (rename 후 정리)**:
- ShowLobbyUI / ShowMatchUI / HandleMatchEnded → **ShowMatchUI / HandleMatchEnded 제거** (AMatchHUD로 이전)
- ShowLobbyUI만 유지
- BeginPlay 분기 로직 제거 (또는 ShowLobbyUI만 호출 — 무조건)

### 8.2 AMatchHUD 신규

`Source/FantasyManager/Public/UI/MatchHUD.h`:
```cpp
#pragma once

#include "CoreMinimal.h"
#include "GameFramework/HUD.h"
#include "MatchHUD.generated.h"

class UMatchHUDLayoutWidget;
class UMatchHUDWidget;
class UMatchEndWidget;
struct FMatchResult;

/**
 * 매치 화면 전용 HUD (사용자 결정 2026-06-30 — Lobby/Match HUD 분리).
 *
 * 책임:
 *   - BeginPlay에서 ShowMatchUI 무조건 호출 (AMatchGameMode가 HUDClass로 지정)
 *   - UMatchHUDLayoutWidget 생성 + viewport
 *   - 매치 사이클 4 화면 widget (FormationTacticSetup / RoundInProgress / TacticEdit / MatchEnd) 처리
 *   - v1 (A) 자리잡기엔 RoundInProgress + MatchEnd만
 *
 * Blueprint child (BP_MatchHUD)에서
 *   HUDLayoutClass / MatchHUDWidgetClass / MatchEndWidgetClass 지정.
 */
UCLASS()
class FANTASYMANAGER_API AMatchHUD : public AHUD
{
    GENERATED_BODY()

public:
    AMatchHUD();

    virtual void BeginPlay() override;

    UFUNCTION(BlueprintCallable, Category="UI")
    void ShowMatchUI();

    UPROPERTY(EditDefaultsOnly, BlueprintReadOnly, Category="UI|Classes")
    TSubclassOf<UMatchHUDLayoutWidget> HUDLayoutClass;

    UPROPERTY(EditDefaultsOnly, BlueprintReadOnly, Category="UI|Classes")
    TSubclassOf<UMatchHUDWidget> MatchHUDWidgetClass;

    UPROPERTY(EditDefaultsOnly, BlueprintReadOnly, Category="UI|Classes")
    TSubclassOf<UMatchEndWidget> MatchEndWidgetClass;

protected:
    UFUNCTION()
    void HandleMatchEnded(const FMatchResult& Result);

private:
    UPROPERTY(Transient, VisibleInstanceOnly, Category="UI|Internal")
    TObjectPtr<UMatchHUDLayoutWidget> HUDLayout;
};
```

`MatchHUD.cpp`:
```cpp
AMatchHUD::AMatchHUD()
{
    PrimaryActorTick.bCanEverTick = false;
}

void AMatchHUD::BeginPlay()
{
    Super::BeginPlay();
    ShowMatchUI();  // 무조건 호출 (GameMode가 보장)
}

void AMatchHUD::ShowMatchUI()
{
    APlayerController* PC = GetOwningPlayerController();
    if (!IsValid(PC) || !IsValid(HUDLayoutClass)) return;

    HUDLayout = CreateWidget<UMatchHUDLayoutWidget>(PC, HUDLayoutClass);
    if (!IsValid(HUDLayout)) return;
    HUDLayout->AddToViewport();

    if (IsValid(MatchHUDWidgetClass) && IsValid(HUDLayout->MainStack))
    {
        HUDLayout->MainStack->AddWidget<UMatchHUDWidget>(MatchHUDWidgetClass);
    }

    if (UWorld* World = GetWorld())
    {
        if (AMatchGameMode* MatchGM = Cast<AMatchGameMode>(World->GetAuthGameMode()))
        {
            MatchGM->OnMatchEndedEvent.AddDynamic(this, &AMatchHUD::HandleMatchEnded);
        }
    }
}

void AMatchHUD::HandleMatchEnded(const FMatchResult& Result)
{
    if (!IsValid(HUDLayout) || !IsValid(HUDLayout->MainStack) || !IsValid(MatchEndWidgetClass))
        return;

    UMatchEndWidget* EndWidget = HUDLayout->MainStack->AddWidget<UMatchEndWidget>(MatchEndWidgetClass);
    if (IsValid(EndWidget))
    {
        EndWidget->ShowResult(Result.Outcome);
        EndWidget->ShowReward(Result.RewardGold, Result.RewardEssence, Result.RankPointDelta);
    }
}
```

### 8.3 UMatchHUDLayoutWidget 신규

`Source/FantasyManager/Public/UI/MatchHUDLayoutWidget.h`:
```cpp
#pragma once

#include "CoreMinimal.h"
#include "Blueprint/UserWidget.h"
#include "MatchHUDLayoutWidget.generated.h"

class UCommonActivatableWidgetStack;

/**
 * 매치 화면 전용 HUD layout (사용자 결정 2026-06-30 — Lobby/Match HUD 분리).
 *
 * Blueprint child (WBP_HUDLayout_Match)에서 UMG Designer로
 *   MainStack 위젯 배치 (BindWidget). PlayerInfoWidget 없음 (로비 전용).
 */
UCLASS(Abstract)
class FANTASYMANAGER_API UMatchHUDLayoutWidget : public UUserWidget
{
    GENERATED_BODY()

public:
    UPROPERTY(BlueprintReadOnly, meta=(BindWidget), Category="UI|Layout")
    TObjectPtr<UCommonActivatableWidgetStack> MainStack;
};
```

### 8.4 AMatchGameMode 생성자 갱신

```cpp
// AMatchGameMode 생성자에 추가
HUDClass = AMatchHUD::StaticClass();
```

### 8.5 BP_MatchHUD 신규 (UE Editor 작업)
- Parent: AMatchHUD
- HUDLayoutClass = WBP_HUDLayout_Match
- MatchHUDWidgetClass = WBP_MatchHUD
- MatchEndWidgetClass = WBP_MatchEnd
- BP_MatchGameMode의 HUDClass = BP_MatchHUD

## 9. Mental Simulation

**시나리오**: 사용자 매치 시작 → 매치 관전 → 영웅 사망 → 매치 종료 → 로비 복귀

1. 로비 화면 "매치 시작" button click → `UMatchSubsystem::RequestMatchmaking(SyncPvP)` (C2 박힘)
2. Self-play stub: `Stub_RequestMatchmakingServer` → 양 팀 5명 (또는 GenerateDummyHeroes fallback) → `OpenLevel(Match_Default)`
3. World transition → `AMatchGameMode` spawn → `BeginPlay`
4. `InitializeMatch` → `SpawnHeroPawns` → `SpawnTeamPawns` 양 팀 호출
5. 각 영웅 spawn:
   - `AHeroPawn::InitializeForMatch`:
     - CharacterTable lookup → MeshPath / DeathAnimPath 비동기 로드
     - SkeletalMesh 설정 (기존)
     - **HealthBarWidgetComp에 WBP_HeroHealthBar 설정** (머리 위 200cm)
     - UHeroAttributeSet HP 초기 (300/300)
     - HealthBarWidget UpdateHealth(300, 300)
6. SpawnTeamPawns 끝 → **TeamA MaxHP 합 = 1500 (잠정) → GS->TeamAMaxHP 설정**
7. 동일하게 TeamB MaxHP = 750 (잠정)
8. `TransitionToState(RoundInProgress)` → 자동전투 시작
9. `AMatchHUD::BeginPlay` → 무조건 `ShowMatchUI` (GameMode가 Match_Default 보장)
10. `ShowMatchUI`:
    - HUDLayout (Black background — 로비와 같은 HUDLayout이 BindWidget으로 PlayerInfoWidget + MainStack 보유. 매치 화면엔 PlayerInfo는 의미 작지만 stack에 MatchHUD 위로 박힘. v1엔 OK, v2엔 매치 전용 HUDLayout 검토)
    - WBP_MatchHUD → MainStack에 AddWidget
    - WBP_MatchHUD가 GameState delegate listen
    - AMatchGameMode OnMatchEndedEvent listen
11. 사용자 관전:
    - 상단 HP bar: TeamA 1500/1500 (100%) → 1200/1500 (80%) → ... 진행
    - 라운드 시간: 60s → 0s 카운트다운
    - 영웅 위 head HP: 300/300 → 200/300 → 0/300 (각 영웅별)
    - 배속 토글 우상단 (SyncPvP니 disabled 표시)
12. 영웅 사망 (HP ≤ 0):
    - UHeroAttributeSet PostGameplayEffectExecute → AHeroPawn::OnDeath
    - **SetHidden X**, SkeletalMesh::PlayAnimation(SceneImport_dragon_die)
    - HealthBarWidgetComp::SetVisibility(false) — 사망 영웅 head HP 숨김
    - 시뮬 틱에서 IsAlive() == false → 건너뜀
    - 영웅 모델 사망 자세 그대로 (안 사라짐)
13. 라운드 종료 (60초 또는 한 쪽 wipe) → 다음 라운드 또는 매치 종료
14. 매치 종료 `AMatchGameMode::EndMatch`:
    - `DetermineOutcome` → `GS->GetWinningTeam()` (% 정규화 비교):
      - RatioA = TeamA AccumulatedHP / TeamAMaxHP (예: 850/1500 = 56.7%)
      - RatioB = 420/750 = 56.0%
      - → TeamA Win (% 비교 작동)
    - `ComputeResult` → Gold +100 / Essence +5 / RankPointDelta +7 (combat.md §8 그대로)
    - `OnMatchEndedEvent.Broadcast(FMatchResult{TeamAWin, 100, {General:5}, +7})`
15. `AMatchHUD::HandleMatchEnded` (OnMatchEndedEvent listen):
    - WBP_MatchEnd → MainStack AddWidget (MatchHUD 위로 push)
    - `ShowResult(TeamAWin)` → 화면에 "WIN" 초록색 표시
    - `ShowReward(100, 5, +7)` → "Gold +100 / Essence +5 / RP +7 (1000→1007)" 표시
16. 사용자 "확인" button click → `OnReturnToLobbyClicked` → `OpenLevel(Lobby_Default)`
17. World transition → 새 HUD spawn → `ShowLobbyUI` (C2 박힘) → 로비 화면

## 10. Open Questions

- **HealthBarWidgetComp socket attach vs offset**: 잠정 `SetRelativeLocation(0, 0, 200)`. MeshScale에 따라 어색할 수 있음 (Dragon scale 300 vs Magictree 30). v1 후반에 메시 socket "head" 정확히 지정 검토
- **TeamMaxHP 갱신 시점**: InitializeMatch / SpawnHeroPawns에서 1회. 영웅 사망 시 갱신 안 함 — 정규화 분모는 시작 MaxHP 합 유지 (사망해도 분모 그대로). 다른 의도 있으면 결정
- **MatchEndWidget Stack push 시 MatchHUD 자동 deactivate**: UCommonActivatableWidgetStack 표준 — top widget만 active. MatchHUD가 자동 deactivate되는지 PIE 검증
- **HUDLayout 재사용 vs Match 전용**: 로비/매치 같은 HUDLayout 사용 (현재 c2-input-ui.md 박힘). 매치 화면엔 PlayerInfoWidget이 의미 작음 (Gold/Essence 표시는 로비에) — v1엔 그대로 (visible로 둬도 무리 X), v2엔 Match 전용 HUDLayout 검토
- **CharacterTable.csv DeathAnimPath 컬럼 마이그레이션**: 신규 컬럼 추가 + 5종 path 채움. 빈 칸이면 warning log (PlayAnimation 호출 X)
- **HealthBarWidget 사망 후 처리 확장**: 잠정 hide. v1 후반에 "사망 아이콘" (skull 등) 표시 검토 (사망 영웅 그대로 두는 시각 의미 살림)
- **MatchSpectatorPawn vs PlayerController**: AMatchGameMode `DefaultPawnClass = AMatchSpectatorPawn`. UI 입력 / 배속 토글 클릭은 PlayerController 경유 — 검증 필요

## 11. v1 (B)/(C) + v1 후반 백로그

### (B) FormationTacticSetup 본격 UI → **§12에 본격 명세 (2026-07-06)**
> 아래는 초안 개요. 확정 명세는 §12 참조.
- Hero Detail Panel — 영웅 클릭 시 표시
- 작전 슬롯 8개 dropdown + ▲▼ 우선순위 버튼
- 영웅 역할 3축 dropdown (Position/Target/Reaction)
- 팀 지침 dropdown 4 카테고리 (자리만, v2에 본격 재디자인)
- **horizontal list** — 보유 영웅 모두 표시 + 드래그 선택
- Ready button (라인업 ≥ 1명이면 활성 — 5명 미만 OK, 결정 2026-07-06)

### (C) 완결 → **§13에 본격 명세 (2026-07-09)**
> 아래는 백로그 개요. 확정 명세는 §13 참조.
- **Battlefield View 드래그 영웅 배치 (자유 배치)** — 사용자 UX 확정 2026-07-06 (레퍼런스: gacha 오토배틀러 배치 화면). "하단 리스트에서 드래그 시작 → 드래그 도중 UI 포트레이트가 필드 오브젝트(고스트)로 전환 → 전장에 드롭한 **그 위치**에 배치".
  - **기술**: `NativeOnDrop`에서 드롭 스크린 좌표(`GetScreenSpacePosition`) → `PlayerController::DeprojectScreenPositionToWorld` → 지면(ground plane, spawn Z≈100) 교차 → 월드 위치 산출 → **내 배치 구역(좌측 1/3)으로 clamp** → pawn spawn/이동. 슬라이스 1의 "고정 슬롯 spawn"을 "역투영 드롭 위치 spawn"으로 확장.
  - **자유 배치 확정** (사용자 결정 2026-07-06): 그리드 칸 스냅 아님 — 연속 좌표. combat.md §3.1 "그리드 폐기 + 거리 기반"과 일관 (레퍼런스는 그리드지만 우리는 자유 배치).
  - **미리보기 고스트** (`NativeOnDragOver`에서 커서 따라 프리뷰 액터 이동) = "UI→필드 오브젝트 전환" 시각. 기능 필수 아님, 폴리시.
  - **순서** (사용자 결정 2026-07-06): (B) 슬라이스 2(Hero Detail Panel) 완료 후 착수. 그전 (B)는 고정 슬롯 spawn 유지.
- 영웅 head HP 본격 시각 디자인 (Name + 색 + 클래스 아이콘)

### v1 후반
- 도트 데미지 popup
- 영웅 사망 알림 (UI 메시지)
- 영웅별 stat 표시 (간소)
- 작전 프리셋 저장/불러오기 UI (combat.md §7.4)
- 덱빌딩 시스템 — 사전 라인업 프리셋 저장/관리 (별도 사이클)
- horizontal list 정렬 / 필터
- 사망 영웅 시각 보강 (skull 아이콘 등)

### v2
- 동기 PvP Banpick UI (combat.md §1.1)
- 동기 PvP 60초 시간 제한 + 상대방 전술 표시 split-view
- 비동기 PvP 방어자 setup 노출 UI
- **데이터 드리븐 TeamB preset** (§12.13 결정 2026-07-06 파생) — v1 self-play TeamB는 클래스 Default. 추후 적 팀 구성/전술을 csv(예: EnemyPresetTable)로 정의해 지정 상대 대체. `FDefenderSetup`(방어자 setup) 채우는 경로와 병합 — 비동기 PvP 실제 상대의 자연 확장
- 카메라 조작 (줌/회전)
- 영웅 작전 시각 디자인 (dropdown → 카드/그리드)
- 보상 시각 디자인 (아이콘 + 숫자 카운트 애님)
- **팀 지침 카테고리 본격 재디자인** (Football Manager스러움 우리 게임 정체성 맞춤. combat.md §7 갱신 또는 별도 design 문서)
- Match 전용 HUDLayout 검토

### v3
- 매치 리플레이

## 12. (B) FormationTacticSetup 본격 구현 명세 (2026-07-06)

> **의존 결정 (사용자 결정 2026-07-06)**: 영웅별 작전 슬롯 + 역할 3축 편집값 저장 = **옵션 1 (transient)**. 편집값은 매치 중 `AHeroPawn.TacticSlots` / `AHeroPawn.HeroRole`에 **직접** 담긴다 (pawn = 매치 단위 임시 저장소). 영속 X. 영속 프리셋(작전+역할+팀지침 세트 저장/전환)은 **덱빌딩(v1 후반)** 별도 사이클. 지금은 라인업/편집값이 매치 파라미터·pawn을 통해 흐르므로, 훗날 프리셋이 생겨도 "프리셋 → pawn 주입" 경로 재사용 가능 (forward-compatible).
>
> design 근거: `docs/design/02-systems/match-ui.md` §2 Screen 1 (결정 대부분 ✅ 박힘)

### 12.0 범위

**포함 (이번 (B) 사이클)**:
1. **FormationTacticSetup 상태 정지 + Ready 대기** — 현재 자동 통과 → 사용자 입력 대기로 배선 변경
2. **보유 영웅 horizontal list + 5명 선택 = 라인업** — `UHeroCollectionSubsystem::GetAllHeroes()` 전체 표시, 5명 선택
3. **Hero Detail Panel** — 영웅 선택 시: 역할 3축 dropdown (Position/Target/Reaction) + 작전 슬롯 8개 (Condition dropdown + Action dropdown + ▲▼ 우선순위)
4. **Team Instructions** — 4 dropdown **자리만** (v1 동작 X, 시각 placeholder)
5. **Ready button** — 라인업 **≥ 1명**이면 활성 (5명 미만도 시작 가능, 사용자 결정 2026-07-06. 상한 5) → RoundInProgress 진입

**제외**:
- 전장 드래그 **배치**(영웅 위치 조정) → **(C)**. (B)는 자동 슬롯 배치
- 영웅 head HP 본격 시각 디자인 → **(C)**
- 팀 지침 실제 동작(시뮬 영향) → **v2** (design §7)
- 프리셋 저장/전환 → **덱빌딩 v1 후반**
- TacticEdit(Screen 3) 편집 UI → (B) 위젯 완성 후 파생 (§12.9 참조, 별도 착수)

### 12.1 핵심 아키텍처 — pawn = transient 저장소 + spawn 시점 재배치

**현재 (A) 흐름**:
```
AMatchGameMode::InitializeMatch
  → TransitionToState 자동 진행: ... → FormationTacticSetup (switch case: SpawnHeroPawns) → RoundInProgress
  → 즉 라인업은 stub이 미리 정하고(GetAllHeroes 최대 5), pawn 즉시 spawn, 곧장 자동전투
```

**(B) 흐름 (재배치)**:
```
AMatchGameMode::InitializeMatch
  → TransitionToState(FormationTacticSetup)에서 **정지** (RoundInProgress 자동 전이 제거)
  → SpawnHeroPawns 자동 호출 안 함 (라인업 미확정 상태이므로)
  → AMatchHUD가 OnMatchStateChanged(FormationTacticSetup) 수신 → FormationTacticSetup 위젯 push
  → 사용자: 라인업 선택 → (선택 시점에 TeamA pawn spawn = 시각 피드백) → 편집 → Ready
  → Ready → AMatchGameMode::ConfirmFormationAndStart(선택 5명)
      → TeamB spawn (self-play, 클래스 Default 전술) → TransitionToState(RoundInProgress)
```

**저장 원리 (옵션 1)**:
- TeamA pawn은 선택 시점에 spawn되고 `InitializeForMatch`가 **클래스 Default 작전/역할**로 채운다 (LoadDefaultTactics/LoadDefaultHeroRole 기존).
- Hero Detail Panel은 그 **살아있는 pawn**의 `TacticSlots` / `HeroRole` 멤버를 C++에서 직접 수정 (둘 다 public — BlueprintReadOnly는 BP만 제한, C++ 쓰기 자유).
- Ready 시 편집된 값이 이미 pawn에 들어 있음 → 별도 주입·직렬화 불필요.
- **self-play TeamB**: TeamA 로스터를 복제해 spawn(같은 영웅) + 작전/역할은 **클래스 Default** 사용 (TeamA 편집 **미복사**, 사용자 결정 2026-07-06). 편집 효과가 양 팀 행동 divergence로 드러나 검증에 유리. 추후 **데이터 드리븐 TeamB preset**(적 구성/전술 csv)으로 확장 여지 — v2 `FDefenderSetup`과 병합.

> **spawn 시점 결정 (spec 결정 2026-07-06)**: **spawn-on-select** 채택 — 영웅을 라인업에 추가하는 순간 TeamA 슬롯(고정 5좌표)에 pawn spawn. 이유: (a) design §2.2 "선택한 5명만 표시" 시각 피드백 충족, (b) Hero Detail Panel이 편집할 live 대상 확보(옵션 1 전제), (c) (C)의 전장 드래그 배치가 이 pawn 위치를 조정하는 자연 확장. 대안(spawn-on-Ready 일괄)은 §12.13 Open Q 참조.

### 12.2 파일/폴더 구조

**Source (C++ 신규)**:
```
Public/UI/Match/
  FormationTacticSetupWidget.h  — UFormationTacticSetupWidget (UCommonActivatableWidget)
                                   Screen 1 최상위. 라인업 선택 상태 관리 + Ready.
                                   BindWidget: HeroListView(UListView, 가로/가상화) / HeroDetailPanel /
                                   TeamInstructionPanel / Btn_Ready / (Battlefield 슬롯 컨테이너는 (C))
  HeroListEntryWidget.h         — UHeroListEntryWidget (UUserWidget + IUserObjectListEntry)
                                   UListView 엔트리 (NativeOnListItemObjectSet). 이름/클래스 표시.
                                   드래그 소스 (NativeOnMouseButtonDown DetectDrag → NativeOnDragDetected).
                                   BindWidget: Txt_Name / Txt_Class
  HeroDetailPanelWidget.h       — UHeroDetailPanelWidget (UUserWidget)
                                   선택 영웅 stat + 역할 3축 dropdown + 작전 슬롯 8행.
                                   BindWidget: Txt_Name / Txt_Class / Txt_Stats /
                                   Cmb_Position / Cmb_Target / Cmb_Reaction / SlotContainer(8행 부모)
  TacticSlotRowWidget.h         — UTacticSlotRowWidget (UUserWidget)
                                   작전 슬롯 1행: Cmb_Condition / Cmb_Action / Btn_Up / Btn_Down
  Private/UI/Match/  — mirror

(TeamInstructionPanel: 4 dropdown 자리만 — 별도 위젯 없이 FormationTacticSetupWidget에 BindWidget
 Cmb_Stance / Cmb_Line / Cmb_Pressing / Cmb_Tempo 4개로 충분. v1 동작 X.)
```

**Source (기존 수정)**:
- `Public/UI/MatchHUD.h` / `.cpp` — `FormationTacticSetupWidgetClass` 추가 + `OnMatchStateChanged` 리슨 → FormationTacticSetup 위젯 push
- `Public/Match/MatchGameMode.h` / `.cpp` — 상태머신 정지 + 라인업 API (§12.6)
- `Public/Hero/HeroPawn.h` — 변경 **불필요** (`TacticSlots`/`HeroRole` public, C++ 직접 편집)

**Content (WBP 신규 — UE Editor 작업)**:
```
Content/UI/Widgets/Match/
  WBP_FormationTacticSetup.uasset  (parent: UFormationTacticSetupWidget)
  WBP_HeroListEntry.uasset         (parent: UHeroListEntryWidget)
  WBP_HeroDetailPanel.uasset       (parent: UHeroDetailPanelWidget)
  WBP_TacticSlotRow.uasset         (parent: UTacticSlotRowWidget)
```
- `BP_MatchHUD`에 `FormationTacticSetupWidgetClass = WBP_FormationTacticSetup` 지정

**Build.cs**: 의존성 변경 없음 (UMG / CommonUI / GameplayAbilities 기존).

### 12.3 라이프사이클 다이어그램

```
매치 진입 (Lobby "매치 시작" → RequestMatchmaking(AsyncPvP))
  → Stub_RequestMatchmakingServer
      · v1(B): 라인업 미리 선택 안 함. MatchContext.TeamA/TeamB.Heroes = 빈 배열로 시작.
        (컬렉션 조회는 in-match 위젯이 GetAllHeroes()로 직접)
  → OpenLevel(Match_Default)
  → AMatchGameMode::BeginPlay → InitializeMatch(Context)
      → TransitionToState(FormationTacticSetup)  ★ 여기서 정지 (RoundInProgress 자동 전이 제거)
      → SpawnHeroPawns 자동 호출 안 함
  → AMatchHUD::BeginPlay → ShowMatchUI (MatchHUD layout)
  → OnMatchStateChanged(FormationTacticSetup) broadcast
      → AMatchHUD::HandleStateChanged → WBP_FormationTacticSetup을 MainStack push

[FormationTacticSetup 화면 — 사용자 입력 대기]
  → 위젯 NativeOnActivated:
      · UHeroCollectionSubsystem::GetAllHeroes() → HeroListView->AddItem (엔트리는 ListView가 가상화 생성)
      · 라인업 슬롯 0/5, Ready disabled
  → 사용자가 list 항목을 라인업 드롭존으로 **드래그**:
      → AMatchGameMode::AddHeroToPlayerLineup(HeroInfo) → TeamA 다음 빈 슬롯에 pawn spawn +
        InitializeForMatch(Default 작전/역할) → 반환된 pawn을 위젯이 참조 보관
      → 라인업 ≥ 1명이면 Btn_Ready 활성 (0명이면 disable, 상한 5)
  → 사용자가 영웅 클릭 → HeroDetailPanel.SetTarget(pawn):
      → 역할 dropdown 3개 = pawn->HeroRole 현재값으로 초기화
      → 작전 슬롯 8행 = pawn->TacticSlots 현재값으로 초기화
  → 편집 (즉시 pawn에 반영):
      · Cmb_Position 변경 → pawn->HeroRole.Position = 선택값
      · Cmb_Condition 변경 → pawn->TacticSlots[i].ConditionId = 선택 RowName
      · ▲▼ → TacticSlots 순서 swap + SlotIndex 재부여
  → Btn_Ready click → AMatchGameMode::ConfirmFormationAndStart():
      → 라인업 ≥ 1명 검증
      → TeamB spawn (TeamA 로스터 복제 + 클래스 Default 작전/역할, +Y 진영)
      → 팀 MaxHP 합 → GameState (기존 §5 GetWinningTeam fix 연동)
      → TransitionToState(RoundInProgress)
  → AMatchHUD가 OnMatchStateChanged(RoundInProgress) → FormationTacticSetup 위젯 pop + MatchHUD active

[이후 RoundInProgress ~ MatchEnd = (A) 기존 흐름 그대로]
```

**(A) 호환 / PIE 테스트 fallback**: UI 없이(또는 self-play 자동 검증 시) 흐르도록 `AMatchGameMode`에 `bAutoReadyFallback`(기본 false). true면 InitializeMatch가 GetAllHeroes 최대 5 자동 선택 + 즉시 ConfirmFormationAndStart (기존 (A) 자동 흐름 재현). Cheat/PIE 편의.

### 12.4 이벤트 / 델리게이트 인벤토리

| 이벤트 | 발신 | 수신 | 비고 |
|--------|------|------|------|
| `OnMatchStateChanged(FormationTacticSetup)` | AMatchGameMode::TransitionToState | AMatchHUD | FormationTacticSetup 위젯 push |
| `OnMatchStateChanged(RoundInProgress)` | 동일 | AMatchHUD | FormationTacticSetup 위젯 pop |
| 라인업 추가/제거 | 위젯 → GM (직접 함수 호출) | AMatchGameMode | pawn spawn/despawn. delegate 아님 (동기 호출) |
| Ready | 위젯 → GM (직접 함수 호출) | AMatchGameMode::ConfirmFormationAndStart | delegate 아님 |
| 영웅 선택 (Detail 대상 변경) | HeroListEntry → FormationTacticSetupWidget | HeroDetailPanel | 위젯 내부 (C++ 델리게이트 또는 직접 호출) |

> **모든 경로 일관성 (Spec Writing Checklist §2)**: FormationTacticSetup 진입은 `TransitionToState` **단일 경로**. `OnMatchStateChanged`는 이 함수 경유 → 위젯 push 누락 없음. **FormationTacticSetup 중 `ForceEndMatchAtCurrentState` 치트는 지원 안 함** (사용자 결정 2026-07-06 — 라인업 확정 전 강제 종료는 의미 없음). 이 상태에선 no-op/무시 허용 (별도 방어 코드 불필요, RoundInProgress 이후에만 정상 동작).

### 12.5 통신 패턴

| 통신 | 패턴 |
|------|------|
| **위젯 → 보유 영웅 조회** | `UHeroCollectionSubsystem::GetAllHeroes()` 직접 (GameInstanceSubsystem, OpenLevel 생존). MatchContext 경유 X |
| **위젯 → 라인업/Ready** | `AMatchGameMode` 함수 직접 호출 (위젯이 `GetWorld()->GetAuthGameMode()` 캐스팅). 서버 권한 단일 머신(v1) 전제 |
| **위젯 → 편집값 저장** | 선택 pawn의 `TacticSlots`/`HeroRole` **직접 쓰기** (옵션 1 transient). 서브시스템/SaveGame 무개입 |
| **dropdown 라벨 소스** | `UGameDataSubsystem::ForEachRow<FTacticConditionData/FTacticActionData>` 순회 → `DisplayName`(FText) 라벨 + `RowName`(int32) 값. 역할 3축은 `UEnum` DisplayName |
| **GM → GameState (MaxHP)** | ConfirmFormationAndStart에서 팀 MaxHP 합 산출 → GameState (기존 §5 정규화 승패 판정 분모) |

### 12.6 AMatchGameMode 변경

```cpp
// MatchGameMode.h — 신규 public API

/** FormationTacticSetup: 영웅 1명을 내 팀 라인업에 추가. TeamA 다음 빈 슬롯에 pawn spawn + InitializeForMatch.
 *  @return spawn된 pawn (위젯이 Hero Detail 편집 대상으로 보관). 실패/이미 5명 시 nullptr. */
UFUNCTION(BlueprintCallable, Category="Match|Formation")
AHeroPawn* AddHeroToPlayerLineup(UHeroInfo* Hero);

/** FormationTacticSetup: 라인업에서 영웅 제거 + pawn destroy. */
UFUNCTION(BlueprintCallable, Category="Match|Formation")
void RemoveHeroFromPlayerLineup(AHeroPawn* Pawn);

/** FormationTacticSetup: 현재 내 팀 라인업 pawn 목록 (위젯 조회용). */
UFUNCTION(BlueprintPure, Category="Match|Formation")
TArray<AHeroPawn*> GetPlayerLineupPawns() const;

/** 해당 UHeroInfo가 이미 라인업에 배치됐는지 (SourceInfo 비교). 리스트 배치 표시 + 중복 방지. */
UFUNCTION(BlueprintPure, Category="Match|Formation")
bool IsHeroInLineup(const UHeroInfo* Hero) const;

/** Ready — 라인업 확정 → TeamB spawn (클래스 Default 전술) → RoundInProgress.
 *  라인업 0명이면 Warning + 무시. 1~5명 허용 (5명 미만 OK, 사용자 결정 2026-07-06). */
UFUNCTION(BlueprintCallable, Category="Match|Formation")
void ConfirmFormationAndStart();
```

**상태머신 변경**:
- `InitializeMatch`: 마지막 전이를 `RoundInProgress` → **`FormationTacticSetup`에서 정지**. FormationTacticSetup switch case의 `SpawnHeroPawns()` 자동 호출 **제거**.
- `AddHeroToPlayerLineup`: TeamA 고정 5슬롯 좌표(`ZoneCenter + 슬롯 오프셋`) 중 다음 빈 자리에 `SpawnActor` + `InitializeForMatch(Hero, MatchContext)` + `MatchContext.TeamA.Heroes/Pawns/StartPositions` 갱신.
- `ConfirmFormationAndStart`: `TeamA.Pawns.Num() >= 1` 검증(0명이면 Warning+무시, 상한 5) → TeamB spawn(각 TeamA pawn의 SourceInfo로 spawn + **클래스 Default 작전/역할** — 편집 미복사, +Y 진영, 적 향한 Rotator) → 팀 MaxHP 합 GameState 설정 → `TransitionToState(RoundInProgress)`.
- `bAutoReadyFallback`(기본 false): InitializeMatch에서 true면 GetAllHeroes 최대 5 AddHeroToPlayerLineup + ConfirmFormationAndStart 자동 (§12.3 fallback).

> **기존 `SpawnHeroPawns`/`SpawnTeamPawns` 재사용**: TeamB spawn은 기존 `SpawnTeamPawns` 로직(자동 배치 + InitializeForMatch → LoadDefaultTactics/HeroRole) **그대로** 재사용 — 복사 루프 불필요(Default가 곧 목표값). TeamA는 슬롯 단위 spawn이므로 `SpawnTeamPawns`를 슬롯 1개 버전으로 분해하거나 헬퍼 추출.

### 12.7 위젯 C++ 설계 (BindWidget + 로직, ADR 2026-07-03)

**UFormationTacticSetupWidget** (UCommonActivatableWidget):
- `meta=(BindWidget)`: `UListView* HeroListView` / `UHeroDetailPanelWidget* HeroDetailPanel` / `UButton* Btn_Ready` / 팀지침 `UComboBoxString* Cmb_Stance,Cmb_Line,Cmb_Pressing,Cmb_Tempo`
  - **HeroListView = UListView** (사용자 결정 2026-07-06): 엔트리 가상화/recycling으로 대량 컬렉션 메모리 bound. `UPanelWidget`+CreateWidget N개(전량 상주) 기각. `UHeroInfo`가 이미 UObject라 래퍼 없이 아이템으로 직접 사용. WBP에서 Orientation=Horizontal + Entry Widget Class=WBP_HeroListEntry 지정 (엔트리 클래스는 ListView 프로퍼티라 `HeroListEntryClass` TSubclassOf 불필요)
- `NativeOnActivated`: GetAllHeroes → `HeroListView->AddItem(Hero)` 등록 (엔트리는 ListView가 가상화 생성) / Btn_Ready disable / 팀지침 dropdown placeholder 채움
- 라인업 상태: `TArray<TObjectPtr<AHeroPawn>> SelectedPawns` (GM에서 pull하거나 위젯 로컬 캐시). 드롭 이벤트 시 GM `AddHeroToPlayerLineup`/`RemoveHeroFromPlayerLineup` 호출 + **라인업 ≥ 1명이면 Btn_Ready enable (0명 disable)**
- **드래그앤드롭 (사용자 결정 2026-07-06)**: `NativeOnDrop`에서 `UDragDropOperation.Payload`(UHeroInfo 또는 AHeroPawn)를 받아 add/remove 처리. list→드롭 = 라인업 추가, 라인업 슬롯→list(또는 밖) = 제외.
  - **슬라이스 1 drop 타겟 = 위젯 루트 전체** (구현 2026-07-06): 별도 드롭존 패널 위젯이 슬라이스 1엔 없어(전용 배치 슬롯 시각은 (C) 영역), `UFormationTacticSetupWidget` 루트가 `NativeOnDrop`/`NativeOnDragOver` 수신. 화면 아무 곳에 드롭해도 라인업 추가됨 — 슬라이스 1 허용 단순화. (C) 전장 배치에서 전용 드롭존/슬롯 도입 시 좁힘
  - **드래그 소스 트리거**: HeroListEntry는 `NativeOnMouseButtonDown`에서 `FReply::DetectDrag` 반환해야 `NativeOnDragDetected`가 발동 (UMG 규약, 누락 시 드래그 무동작 — reviewer/구현 2026-07-06)
- **영웅 선택 = 필드 pawn 클릭** (사용자 결정 2026-07-06): 배치된 TeamA pawn을 필드에서 클릭 → `HeroDetailPanel->SetTargetPawn(Pawn)`. 구현: 위젯 루트 `NativeOnMouseButtonDown`(드롭 배경 위에서 발동)에서 `PlayerController::GetHitResultUnderCursorByChannel(ETraceTypeQuery, ...)`(UE 5.8 — 구 `GetHitResultUnderCursor(ECollisionChannel)`은 deprecated) + `UEngineTypes::ConvertToTraceType(ECC_Visibility)` → 히트 액터가 TeamA 라인업 `AHeroPawn`이면 SetTargetPawn. 드래그(리스트→추가)와 별개 경로.
  - **전제 (슬라이스 2 구현 2026-07-06 충족)**: (a) pawn 클릭용 콜리전 — `AHeroPawn` 생성자에서 MeshComponent `QueryOnly` + 전 채널 Ignore + `Visibility=Block` 설정(SpawnActor는 `AlwaysSpawn` 오버라이드라 spawn 실패 없음, 이동은 SetActorLocation이라 무영향). (b) 커서 — `AFantasyManagerPlayerController` 생성자에서 **`#if PLATFORM_DESKTOP` 분기** `bShowMouseCursor=true`(로비/매치 공용, UI 주도). **게임 방향 PC+모바일이라 미리 분기**(사용자 결정 2026-07-06) — 모바일(터치)은 커서 개념 없음, 필드 선택을 v2에 `GetHitResultUnderFinger`/`OnTouchStarted` 터치로 (TODO). `GetHitResultUnderCursor(ECollisionChannel,...)`는 UE 5.8 deprecated → `GetHitResultUnderCursorByChannel(ETraceTypeQuery)` + `UEngineTypes::ConvertToTraceType(ECC_Visibility)` 사용.
  - **드롭 시 자동 선택 안 함** (사용자 결정 2026-07-06): 배치 직후 팝업이 뜨는 게 방해된다는 피드백 → Detail 팝업은 **영웅 필드 클릭 시에만** 표시. 배치(드롭)와 편집 진입(클릭) 분리.
- `Btn_Ready` OnClicked → GM `ConfirmFormationAndStart`

**UHeroListEntryWidget** (UUserWidget, **`IUserObjectListEntry`**):
- BindWidget: `Txt_Name / Txt_Class`
- **UListView 엔트리** (2026-07-06): `IUserObjectListEntry` 구현. `NativeOnListItemObjectSet(UObject*)`에서 UHeroInfo 캐스팅 → `InitFromHero`. ListView가 아이템(재활용 포함) 할당 시 호출
- `InitFromHero(UHeroInfo*)` — Txt_Name/Txt_Class 갱신 + Hero 약참조 보관(드래그 Payload용)
- **배치됨 표시** (사용자 결정 2026-07-06): `DeployedIndicator`(meta=BindWidgetOptional, 아무 UWidget — 오버레이/체크/하이라이트) + `RefreshDeployedState()`. `AMatchGameMode::IsHeroInLineup(BoundHero)` 조회 → 배치 시 Visible(HitTestInvisible), 아니면 Collapsed. `NativeOnListItemObjectSet`(엔트리 재활용)에서 호출 + 라인업 변경 시 `HeroListView->RegenerateAllEntries()`로 전 엔트리 재갱신. **중복 배치 방지**: `AddHeroToPlayerLineup`이 `IsHeroInLineup` true면 거부(같은 물리 영웅 1회만)
- **드래그 소스**: `NativeOnMouseButtonDown`에서 `FReply::DetectDrag` 반환 → `NativeOnDragDetected` → `UDragDropOperation` 생성 (Payload = 이 UHeroInfo). 상위 FormationTacticSetupWidget 루트가 `NativeOnDrop`으로 수신 (사용자 결정 2026-07-06 = 드래그 선택)

**UHeroDetailPanelWidget** (UUserWidget):
- BindWidget: `Txt_Name / Txt_Class / Txt_Stats / Cmb_Position / Cmb_Target / Cmb_Reaction / UPanelWidget* SlotContainer`
- `EditDefaultsOnly`: `TSubclassOf<UTacticSlotRowWidget> TacticSlotRowClass` / `FVector2D ScreenOffset`(팝업 오프셋, 기본 (0,-120))
- **컨텍스트 팝업** (사용자 결정 2026-07-06): 상시 노출 X. **선택 전 숨김 → 영웅 선택 시 그 영웅 화면 위치 근처에 팝업**.
  - `SetTargetPawn` → `SetVisibility(Visible)` + `PositionNearPawn`. `ClearTarget()` → `Collapsed`(초기 숨김 + 빈 필드 클릭 선택 해제)
  - `PositionNearPawn`: `UWidgetLayoutLibrary::ProjectWorldLocationToWidgetPosition`(DPI 안전)로 영웅 화면 위치 취득 → **앵커·정렬 (0,0) 좌상단 고정**(WBP 앵커 무관 절대좌표) → 좌상단 좌표 직접 계산. **WBP 요구: HeroDetailPanel을 Canvas Panel 직속으로**(아니면 위치 skip + 경고 로그, 표시만)
  - **배치 규칙** (사용자 결정 2026-07-06): `ForceLayoutPrepass`+`GetDesiredSize`로 패널 크기 취득. **가로 = 기본 영웅 오른쪽 → 오른쪽 짤림 시 왼쪽으로 반전(flip) → 그래도 넘치면 clamp**. **세로 = 영웅 중앙 기준 → 위/아래 짤림 시 뷰포트 안으로 clamp**(아래 짤리면 위로, 위 짤리면 아래로). `ScreenOffset` X=가로 간격 / Y=세로 바이어스 (기본 (60,0))
- `SetTargetPawn(AHeroPawn*)`:
  - stat 표시 (GetMaxHP 등 + ClassId)
  - `Cmb_Position/Target/Reaction`을 enum 값으로 채우고 pawn->HeroRole 현재값 선택
  - SlotContainer에 `pawn->TacticSlots.Num()`개 `WBP_TacticSlotRow` 생성, 각 행에 pawn->TacticSlots[i] 바인딩
  - **8슬롯 패딩** (2026-07-06): 디자인은 영웅당 8 우선순위 슬롯(TacticSlot.h SlotIndex 0~7). `AHeroPawn::LoadDefaultTactics`가 csv 기본값(클래스당 2행) 로드 후 **빈 슬롯(FTacticSlot 기본=ConditionId 0/ActionId 0/bEnabled true)으로 8개까지 패딩** → UI 항상 8행. 빈 슬롯은 `FActionExecutor::ResolveAction` 무효 → `FBehaviorEvaluator`가 `!IsValidAction`으로 skip → 시뮬 무영향. 사용자가 Action 지정 시 활성화
- dropdown 변경 콜백 → `pawn->HeroRole.Position = (EPositionBehavior)Idx` 등 직접 쓰기 (약참조 pawn 보관)

**UTacticSlotRowWidget** (UUserWidget):
- BindWidget: `Cmb_Condition / Cmb_Action / Btn_Up / Btn_Down`
- `Bind(AHeroPawn* Pawn, int32 SlotIdx)`:
  - Cmb_Condition = TacticConditionTable 순회로 채움(+ "없음(항상)" = ConditionId 0), 현재값 선택
  - Cmb_Action = TacticActionTable 순회로 채움, 현재값 선택
  - 변경 시 `Pawn->TacticSlots[SlotIdx].ConditionId/ActionId` 직접 쓰기
  - Btn_Up/Down → 상위 Detail 패널에 순서 변경 요청(SlotIndex swap + 8행 재바인딩)

### 12.8 dropdown 데이터 소스 (요약)

| dropdown | 소스 | 값 |
|----------|------|-----|
| Position | `EPositionBehavior` UEnum (None 제외 4종) | enum |
| Target | `ETargetPriority` UEnum (None 제외 4종) | enum |
| Reaction | `EReactionPattern` UEnum (None 제외 5종) | enum |
| Condition | `ForEachRow<FTacticConditionData>` → DisplayName | RowName(int32)=ConditionId. + "없음(항상)"=0 |
| Action | `ForEachRow<FTacticActionData>` → DisplayName | RowName(int32)=ActionId |
| 팀지침 4종 | **하드코딩 placeholder** (design §2.3 잠정 "Aggressive/Balanced/Defensive" 등) | v1 동작 X |

> UEnum DisplayName은 `StaticEnum<EPositionBehavior>()->GetDisplayNameTextByIndex(i)` 사용 (CombatEnums.h의 UMETA 한국어 라벨).

### 12.9 TacticEdit(Screen 3) 재사용 (부수, 별도 착수)

design §4: TacticEdit = 라운드 사이 30초, **배치 영역 비활성 + 카메라만 다름**, FormationTacticSetup 위젯 재사용. (B)에서 만든 `UHeroDetailPanelWidget` + 팀지침 dropdown을 그대로 얹고, HeroListView(라인업 변경) + AddHeroToPlayerLineup는 **비활성**(라운드 사이 영웅 교체 불가, design §4.3). (B) 위젯이 완성돼야 파생 가능하므로 (B) 다음 단계.

> **본격 명세 = §14** (2026-07-14). 단일 위젯 + 모드 플래그(`Setup`/`TacticEdit`) + InitFunc 주입으로 구현. 여기(§12.9)는 착수 시점 기록만.

### 12.10 Mental Simulation

**시나리오**: 컬렉션 7명 보유 → 매치 진입 → 5명 선택 + Warrior 작전/역할 편집 → Ready → 자동전투

1. Lobby "매치 시작" → RequestMatchmaking(AsyncPvP) → Stub (TeamA/B.Heroes 빈 채로) → OpenLevel(Match_Default)
2. AMatchGameMode::InitializeMatch → TransitionToState(FormationTacticSetup) **정지**. pawn 0명
3. AMatchHUD: MatchHUD layout + OnMatchStateChanged(FormationTacticSetup) → WBP_FormationTacticSetup push
4. 위젯 NativeOnActivated: GetAllHeroes()=7 → HeroListView에 7개 아이템 등록(보이는 만큼만 엔트리 생성). Ready disabled (0/5)
5. 사용자가 항목 #1(오크 전사)을 라인업 드롭존으로 **드래그** → GM AddHeroToPlayerLineup → TeamA 슬롯0에 BP_HeroPawn_Dragon spawn + InitializeForMatch(Warrior Default 작전/역할). 위젯 SelectedPawns=[pawn0]. list #1 = 선택 표시. **이 시점(1명)에 이미 Btn_Ready 활성** (5명 미만 OK)
6. #2~#5 드래그 반복 → 5/5 (여기선 5명 다 채움) → Btn_Ready 여전히 활성
7. 사용자가 전장(또는 list)에서 오크 전사 pawn 클릭 → HeroDetailPanel.SetTargetPawn(pawn0):
   - Txt: "오크 전사 그라르 / Warrior / HP 1000"
   - Cmb_Position="라인 유지"(HoldLine, Default), Cmb_Target="가장 가까운", Cmb_Reaction="독립"
   - 작전 슬롯 8행 = Warrior DefaultTactic 값
8. 사용자가 Cmb_Position → "전진(Advance)" 선택 → `pawn0->HeroRole.Position = EPositionBehavior::Advance` 즉시 반영
9. 슬롯 #1 Cmb_Condition → "HP < 30%"(ConditionId 예: 2) 선택 → `pawn0->TacticSlots[0].ConditionId = 2`
10. 슬롯 #1 ▼ → TacticSlots[0]↔[1] swap + SlotIndex 재부여 → 8행 재바인딩
11. Btn_Ready click → GM ConfirmFormationAndStart:
    - TeamA.Pawns=5 검증 OK
    - TeamB spawn: 각 TeamA pawn SourceInfo로 +Y 진영 spawn + **클래스 Default 작전/역할** (TeamB 오크 전사 = Warrior Default = HoldLine, 내 편집 Advance 미적용)
    - 팀 MaxHP 합 → GameState (TeamAMaxHP=TeamBMaxHP, mirror)
    - TransitionToState(RoundInProgress)
12. AMatchHUD: OnMatchStateChanged(RoundInProgress) → FormationTacticSetup pop → MatchHUD active → 자동전투 관전 ((A) 기존)
13. 자동전투: **TeamA 오크 전사는 Advance로 전진(내 편집), TeamB 오크 전사는 HoldLine(Default)** — 양 팀 행동 divergence로 편집이 실제 반영됐음을 눈으로 검증

**"wait, 어떻게 거기 도달?" 점검**:
- Q: pawn이 spawn 전인데 Hero Detail이 편집? → A: spawn-on-select라 선택 시점에 pawn 존재. 미선택 영웅은 Detail 열지 않음 (list 항목엔 stat 미리보기만, 편집 X)
- Q: 컬렉션 5명 미만이면? → A: **1명 이상이면 Ready 가능** (사용자 결정 2026-07-06). 1~5명 라인업 허용. 0명이면 Ready disable 가능
- Q: 편집 중 같은 pawn 다시 선택? → A: SetTargetPawn 재호출 = 현재값으로 재초기화 (idempotent)

### 12.11 UE Editor 작업 (WBP — 사용자)

- WBP 4종 생성 (parent = 각 C++ 클래스) + BindWidget 이름 정확히 일치 (§12.2 / §12.7 목록)
- WBP_FormationTacticSetup 레이아웃: 상단 Battlefield 여백(카메라) / 중앙 HeroDetailPanel + TeamInstruction / 하단 **HeroListView (List View, Orientation=Horizontal, Entry Widget Class=WBP_HeroListEntry)** / 우하단 Btn_Ready
- WBP_HeroDetailPanel: SlotContainer = VerticalBox (8행 동적 add)
- BP_MatchHUD Default: `FormationTacticSetupWidgetClass = WBP_FormationTacticSetup`, WBP들의 EntryClass/RowClass 지정
- Event Graph 로직 금지 (ADR 2026-07-03) — 시각(hover/선택 하이라이트 애니)만

### 12.12 구현 슬라이스 권장 순서

1. **슬라이스 1 (상태머신 + 라인업)**: InitializeMatch 정지 + AddHeroToPlayerLineup/ConfirmFormationAndStart + bAutoReadyFallback + AMatchHUD 상태 리슨 + UFormationTacticSetupWidget(라인업만, Detail 없이) + WBP_FormationTacticSetup + WBP_HeroListEntry. **PIE: 5명 선택 → Ready → 자동전투** 통과 목표
2. **슬라이스 2 (편집 패널)**: UHeroDetailPanelWidget + UTacticSlotRowWidget + dropdown 배선 + ▲▼. **PIE: 역할/작전 편집이 자동전투에 반영** 확인
3. (자연 파생) TacticEdit 재사용은 (B) 완료 후 별도

> 슬라이스 1은 ue-cpp-implementer 위임 → ue-cpp-reviewer → 빌드 → PIE. 슬라이스 2 동일.

### 12.13 Open Questions

- ✅ **컬렉션 < 5명** (결정 2026-07-06) — **라인업 1명 이상이면 Ready 가능** (5명 미만도 시작 OK). 0명이면 disable. 별도 경고 UI 불필요
- ✅ **FormationTacticSetup 중 ForceEndMatch 치트** (결정 2026-07-06) — **지원 안 함**. 이 상태에선 no-op/무시. RoundInProgress 이후에만 정상 동작. 별도 방어 코드 불필요
- ✅ **라인업 선택 = 드래그** (결정 2026-07-06) — UMG DragDropOperation (NativeOnDragDetected/NativeOnDrop). 클릭-토글 fallback 기각. 슬라이스 1부터 드래그로 구현
- ✅ **spawn-on-select vs spawn-on-Ready** (결정 2026-07-06) — **spawn-on-select** 채택(§12.1). (C) 전장 드래그 배치에서 "선택했지만 미배치" 상태가 필요하면 그때 재검토
- ✅ **팀 지침 저장 위치** (결정 2026-07-06) — v1은 **어디에도 저장 안 함 (순수 시각 placeholder)**. 시뮬 영향 0. 진짜 저장 위치/데이터모델은 **v2 팀지침 재디자인** 시점 결정 (design §7 v2)
- ✅ **self-play TeamB 전술** (결정 2026-07-06) — TeamB = 클래스 **Default** (TeamA 편집 **미복사**). 미러 폐기 — 편집 효과가 양 팀 행동 divergence로 가시화돼 검증 유리. StartPosition은 진영 대칭(+Y). **추후 확장: 데이터 드리븐 TeamB preset** (적 구성/전술을 csv로 정의) → v2 defender setup(`FDefenderSetup`)과 병합해 실제 상대 대체. §11 v2 백로그 참조
- ✅ **TacticEdit 착수 시점** (결정 2026-07-06) — **(B) 슬라이스 2 직후 슬라이스 3**으로 착수. HeroDetailPanel + 상태-정지 배선 재사용률 최고. → **본격 명세 §14 작성 완료 (2026-07-14)**

## 13. (C) 전장 드래그 배치 + head HP 본격 시각 구현 명세 (2026-07-09)

> **의존 결정 (사용자 결정 2026-07-09)**:
> - **(C-1) 전장 드래그 배치 = 풀** — (a) 리스트→전장 드롭 위치 배치(역투영) + (b) 이미 배치된 pawn 재배치 드래그 + (c) 드래그 중 고스트 프리뷰. 전부 포함.
> - **(C-2) head HP = 풀** — Name + HP바 **팀색**(A/B 구분) + **클래스색** 강조 + **클래스 아이콘**. 단 전용 아이콘 자산 미존재 → **코드/데이터 경로만 완비, 실제 아이콘 art는 자산 준비 전까지 슬롯 비움**(collapsed).
>
> design 근거: `docs/design/02-systems/match-ui.md` §2.3(자유 배치 ✅) / §2.4 step7(위치 드래그 조정) / §3.3(head HP) / §7 (C).

### 13.0 범위

**포함 (이번 (C) 사이클)**:
1. **드롭 위치 배치** — 리스트에서 드래그 → 역투영(`DeprojectScreenPositionToWorld`) → 지면(Z=100) 교차 → 배치구역 clamp → 그 위치에 spawn. 슬라이스 1의 "고정 슬롯 spawn"을 "드롭 위치 spawn"으로 확장.
2. **재배치 드래그** — 이미 배치된 필드 pawn을 다시 드래그해 위치 이동 (design §2.4 step7).
3. **고스트 프리뷰** — 드래그 중 SpawnClass 메시가 커서 역투영 위치를 따라 이동. "UI→필드 오브젝트 전환" 시각.
4. **head HP 본격 시각** — Name 텍스트 + HP바 팀색 + 클래스색 강조 + 클래스 아이콘 슬롯.

**제외**:
- 실제 5클래스 아이콘 **art** → 사용자 자산 후속 (경로/컬럼/위젯 슬롯은 완비).
- 팀 지침 실동작 → v2 (design §7).
- 사거리 시각화 → **폐기** (design §8 ✅).
- 배치 그리드 스냅 → 자유 배치 (combat.md §3.1 일관, design §2.3 ✅).

### 13.1 핵심 아키텍처

- **배치 상태 = 서버 권한 GameMode 소유**. 위젯은 스크린→월드 **역투영만** 수행하고 결과 좌표로 `AMatchGameMode` API 호출. spawn/이동/clamp/고스트 생명주기는 모두 GameMode (spawn-on-select 원칙 §12.1 연장).
- **좌표계**: TeamA 진영 X≈-1000, TeamB 진영 X≈+1000, midline X=0. 배치구역 = TeamA 쪽 직사각형(X<0 유지). 지면 Z=100 (기존 spawn Z 일치).
- **고스트** = 순수 시각 액터. `SpawnClass` 메시만 spawn하고 **`InitializeForMatch` 미호출** → GAS/AI/헬스바 없음. GameMode가 **1개만** 보유(중복 방지), 드롭·취소 시 파괴.
- **head HP 시각 초기화** = pawn의 `InitializeForMatch`에서 HeroInfo(`DisplayName`) + 클래스데이터(`ClassColor`/`ClassIcon`) + **팀색**을 조합해 위젯 `SetupVisual` **1회** 호출. 런타임 HP % 갱신은 기존 `UpdateHealth` 유지.
- **팀 지정** = pawn이 소속 팀을 알아야 head HP 팀색을 정함. spawn 경로별로 pawn에 팀 플래그 설정(TeamA 배치 경로 = A, `SpawnHeroPawns` = B).

### 13.2 파일/폴더 구조 (변경)

**C++ (수정)**:
```
Match/MatchGameMode.h·.cpp               — ClampToPlayerZone / AddHeroToPlayerLineupAtWorldPos /
                                            MoveLineupPawnToWorldPos / SpawnPlacementGhost /
                                            DestroyPlacementGhost / ResolveSpawnClass(추출) + ConstantTable 키
UI/Match/FormationTacticSetupWidget.h·.cpp — ScreenToGroundWorld / NativeOnDragOver(고스트) /
                                            NativeOnDrop(payload 분기) / NativeOnMouseButtonDown(DetectDrag) /
                                            NativeOnDragDetected / NativeOnDragCancelled(고스트 정리)
UI/HeroHealthBarWidget.h·.cpp            — Txt_Name / Img_ClassIcon BindWidget + SetupVisual
Hero/HeroPawn.h·.cpp                     — 팀 지정 멤버 + InitializeForMatch head HP 시각 초기화
Data/HeroClassData.h                     — ClassColor / ClassIcon 컬럼
```

**데이터 (수정)**: `Content/Data/HeroClassTable.csv` — ClassColor/ClassIcon 컬럼 추가 + 5행 색 채움 (+ DataTable .uasset reimport).

**Editor (WBP, 사용자 작업)**: `WBP_HeroHealthBar`에 `Txt_Name`(UTextBlock) + `Img_ClassIcon`(UImage) 추가 (C++ BindWidget 이름 정확 일치).

**Build.cs**: 변경 없음 예상 (Deproject/고스트 spawn=Engine, UMG 기존 의존).

### 13.3 라이프사이클 다이어그램

**(a) 신규 배치 (리스트 → 전장)**:
```
HeroListEntryWidget: NativeOnMouseButtonDown → DetectDrag
  → NativeOnDragDetected: UDragDropOperation.Payload = UHeroInfo (기존 슬라이스 1 경로)
FormationTacticSetupWidget(드롭 타겟):
  → NativeOnDragOver: ScreenToGroundWorld → 고스트 없으면 SpawnPlacementGhost / 있으면 이동
  → NativeOnDrop(payload=UHeroInfo): ScreenToGroundWorld → AddHeroToPlayerLineupAtWorldPos
      → DestroyPlacementGhost + RegenerateAllEntries + RefreshReadyButtonState
```

**(b) 재배치 (전장 pawn → 새 위치)**:
```
FormationTacticSetupWidget:
  NativeOnMouseButtonDown: 커서 아래 라인업 pawn 히트(GetHitResultUnderCursorByChannel)
    → 후보 pawn 저장 + FReply::Handled().DetectDrag(TakeWidget(), LeftMouseButton)
  NativeOnDragDetected: UDragDropOperation.Payload = AHeroPawn + SpawnPlacementGhost
  NativeOnDragOver: 고스트 이동 (payload 무관 공통)
  NativeOnDrop(payload=AHeroPawn): ScreenToGroundWorld → MoveLineupPawnToWorldPos
      → DestroyPlacementGhost
```

**(c) 클릭 선택 (드래그 미발동)**: DetectDrag가 threshold 미달로 드래그 안 되면 → 단순 클릭 → 기존 `HeroDetailPanel->SetTargetPawn`(§12.7). **드래그(이동) vs 클릭(선택) 공존** — UMG 표준(threshold).

**(d) 고스트 정리**: `NativeOnDrop`(성공/실패) / `NativeOnDragCancelled` 모두에서 `DestroyPlacementGhost` 호출 (드롭 밖/ESC 취소 누수 방지).

**(e) head HP 시각**: `SpawnTeamPawns`/`SpawnSingleHeroAtSlot`/`AddHeroToPlayerLineupAtWorldPos` → 팀 지정 → `InitializeForMatch` → `SetupVisual`(Name/팀색/클래스색/아이콘) 1회 + `UpdateHealth`(초기 HP).

### 13.4 이벤트 / 델리게이트 인벤토리

- **신규 델리게이트 없음.** 위젯 push는 기존 `AMatchHUD`의 `OnMatchStateChanged(FormationTacticSetup)` 리슨 그대로.
- 배치/이동/제거는 **즉시 함수 호출**(브로드캐스트 아님) — v1 단일 클라 로컬. `MatchContext.TeamA.Pawns/StartPositions`에 즉시 반영. 재배치는 `StartPositions[i]`만 갱신(Pawns 배열 순서 불변).
- Ready 버튼 상태는 배치 수 변화 시점(`AddHeroToPlayerLineupAtWorldPos` 후)에 `RefreshReadyButtonState` 호출(기존).

### 13.5 통신 패턴

- **위젯 → GameMode**: `GetWorld()->GetAuthGameMode()` Cast(기존 패턴, FormationTacticSetupWidget.cpp:101). 호출: `AddHeroToPlayerLineupAtWorldPos` / `MoveLineupPawnToWorldPos` / `SpawnPlacementGhost` / `DestroyPlacementGhost`.
- **위젯 → PlayerController**: `GetOwningPlayer()->DeprojectScreenPositionToWorld` (역투영), `GetHitResultUnderCursorByChannel`(pawn 히트, 기존).
- **GameMode → pawn**: `SetActorLocation`(이동), `InitializeForMatch`(spawn).
- **pawn → head HP 위젯**: `HealthBarWidgetComp->GetUserWidgetObject()` Cast → `SetupVisual`/`UpdateHealth`(기존 §7 패턴).
- **데이터**: 클래스 색/아이콘 = `UGameDataSubsystem::FindHeroClassByClassId` → `FHeroClassData.ClassColor/ClassIcon`. clamp 경계 = `GetRowByName<FConstantData>(FConstantKeys::MatchPlayerZone*)`(기존 타이밍 상수 패턴, MatchGameMode.cpp:116~).

### 13.6 AMatchGameMode 변경

```cpp
// 배치구역 clamp — TeamA 직사각형(X<0). 경계는 ConstantTable 캐시, fallback constexpr.
// (기존 GetRoundLengthSeconds ConstantTable 캐시 패턴과 동일. InitializeMatch에서 캐시.)
FVector AMatchGameMode::ClampToPlayerZone(const FVector& World) const
{
    const float X = FMath::Clamp(World.X, CachedPlayerZoneXMin, CachedPlayerZoneXMax);
    const float Y = FMath::Clamp(World.Y, CachedPlayerZoneYMin, CachedPlayerZoneYMax);
    return FVector(X, Y, 100.0f); // 지면 고정
}

// 드롭 위치 배치 — clamp 후 그 위치에 spawn. 기존 AddHeroToPlayerLineup(고정 슬롯)은
// bAutoReadyFallback 자동 경로 전용으로 유지 (내부적으로 GetPlayerLineupSlotPosition 사용).
AHeroPawn* AMatchGameMode::AddHeroToPlayerLineupAtWorldPos(UHeroInfo* Hero, FVector WorldPos);
//   중복/정원(5) 검사(기존 AddHeroToPlayerLineup과 동일) → ResolveSpawnClass →
//   SpawnActor(ClampToPlayerZone(WorldPos)) → InitializeForMatch → 팀=A 지정 →
//   TeamA.Heroes/Pawns/StartPositions Add.

// 재배치 — 라인업 소속 검증 → clamp → SetActorLocation + StartPositions[i] 갱신.
void AMatchGameMode::MoveLineupPawnToWorldPos(AHeroPawn* Pawn, FVector WorldPos);

// 고스트 생명주기 — 1개만 보유. InitializeForMatch 미호출(순수 메시).
AActor* AMatchGameMode::SpawnPlacementGhost(UHeroInfo* Hero, FVector WorldPos); // 있으면 이동, 없으면 spawn
void    AMatchGameMode::DestroyPlacementGhost();

// 중복 제거 리팩터 — SpawnTeamPawns / SpawnSingleHeroAtSlot의 CharacterData→SpawnClass 블록 추출.
TSubclassOf<AHeroPawn> AMatchGameMode::ResolveSpawnClass(const UHeroInfo* Hero) const;
```

**ConstantTable 키 신규** (`FConstantKeys` + `Content/Data/ConstantTable.csv`): `MatchPlayerZoneXMin/XMax/YMin/YMax`. **값 (사용자 결정 2026-07-09): 전체 전장(2000, X:−1000~+1000)의 2/5 = 800 전진** → XMin=−1000 / XMax=−200 / YMin=−700 / YMax=700 (미드라인 0은 200 여유 두고 못 넘음; px는 PIE 튜닝 — §13.12). 멤버 `CachedPlayerZone*` fallback constexpr 동일 값.

### 13.7 위젯 C++ 설계 (deproject / 고스트 / DetectDrag)

```cpp
// 스크린 → 지면(Z=100) 월드 좌표. 드롭·드래그오버 공용.
bool UFormationTacticSetupWidget::ScreenToGroundWorld(const FVector2D& ScreenPos, FVector& OutWorld) const
{
    APlayerController* PC = GetOwningPlayer();
    if (!IsValid(PC)) return false;
    FVector Origin, Dir;
    // (§13.13 정정) ScreenPos(절대 Slate)를 USlateBlueprintLibrary::AbsoluteToViewport로 뷰포트 픽셀 변환 후 Deproject.
    if (!PC->DeprojectScreenPositionToWorld(PixelPos.X, PixelPos.Y, Origin, Dir)) return false;
    if (FMath::IsNearlyZero(Dir.Z)) return false;                 // 지면과 평행 → 실패
    const float T = (100.0f - Origin.Z) / Dir.Z;
    if (T < 0.0f) return false;                                   // 카메라 뒤 → 실패
    OutWorld = Origin + Dir * T;
    return true;
}
```
- **드롭 스크린 좌표**: `InDragDropEvent.GetScreenSpacePosition()`(절대 Slate 좌표, 드래그오버/드롭 공통). **→ §13.13 정정: `USlateBlueprintLibrary::AbsoluteToViewport`로 뷰포트 픽셀(PixelPos) 변환 후 `DeprojectScreenPositionToWorld`.** 절대 좌표를 직접 넘기면 DPI/뷰포트 오프셋만큼 어긋남(고스트가 커서에서 밀림). `DeprojectMousePositionToWorld`는 드래그 중 실패라 미사용.
- **`NativeOnDragOver`**: `ScreenToGroundWorld` 성공 시 `SpawnPlacementGhost(payload로 Hero 추출, WorldPos)`(있으면 이동). payload=AHeroPawn(재배치)면 그 pawn의 `SourceInfo`로 고스트 메시 결정. `true` 반환 유지.
- **`NativeOnDrop`**: payload가 `UHeroInfo` → `AddHeroToPlayerLineupAtWorldPos`; `AHeroPawn` → `MoveLineupPawnToWorldPos`. 성공 후 `DestroyPlacementGhost` + (신규배치 한정) `RegenerateAllEntries` + `RefreshReadyButtonState`. 기존 §12.7 UHeroInfo 경로의 `AddHeroToPlayerLineup`(고정 슬롯) 호출을 `...AtWorldPos`로 교체.
- **`NativeOnMouseButtonDown`**: 커서 아래 라인업 pawn 히트(기존 `GetHitResultUnderCursorByChannel` 경로 재사용) → 후보 pawn 멤버 저장 + `return FReply::Handled().DetectDrag(TakeWidget(), EKeys::LeftMouseButton)`. **주의**: 히트 못하면 기존 `ClearTarget`/`Super` 유지. 클릭 선택(`SetTargetPawn`)은 드래그 미발동 시 처리 — DetectDrag는 threshold 미달이면 드래그 안 일어나므로, 선택은 여전히 동작(구현 시 up/미발동 경로 확인).
- **`NativeOnDragDetected`**: 저장한 후보 pawn으로 `UDragDropOperation` 생성(Payload=AHeroPawn) + `SpawnPlacementGhost`.
- **`NativeOnDragCancelled`**: `DestroyPlacementGhost`(ESC/드롭 밖 취소 누수 방지).

### 13.8 head HP 본격 시각

**HeroClassData.h + HeroClassTable.csv** — 컬럼 2개:
```cpp
UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="HeroClass|UI")
FLinearColor ClassColor = FLinearColor::White;

UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="HeroClass|UI")
TSoftObjectPtr<UTexture2D> ClassIcon;   // v1 임시 매핑(범용 스프라이트, §13.12). 유효 path면 아이콘, 빈 path면 collapsed.
```
csv 5행 ClassColor 잠정: Warrior=(0.8,0.15,0.15) / Rogue=(0.5,0.2,0.6) / Archer=(0.2,0.6,0.25) / Mage=(0.2,0.4,0.85) / Healer=(0.9,0.8,0.2). ClassIcon 임시 매핑(범용 스프라이트): Warrior=sword / Rogue=key / Archer=star / Mage=papyrus / Healer=heart (`/Game/UI/Sprites/*.*`, 모두 UTexture2D). 실제 아이콘 art 준비되면 path만 교체.

**AHeroPawn** — 팀 지정 + 시각 초기화:
- 멤버 `bool bIsTeamA`(또는 `EMatchTeam`이 있으면 사용). spawn 경로에서 설정.
- `InitializeForMatch` 끝에 head HP 시각 세팅 추가:
```cpp
// 클래스 데이터(색/아이콘) 조회 — 이미 AttackRange 위해 클래스 데이터 접근하는 지점 재사용
const FLinearColor TeamColor = bIsTeamA ? FLinearColor(0.2,0.45,0.9) : FLinearColor(0.9,0.25,0.2);
FLinearColor ClassColor = FLinearColor::White;
TSoftObjectPtr<UTexture2D> ClassIcon;
if (const FHeroClassData* C = GameData->FindHeroClassByClassId(ClassId)) { ClassColor=C->ClassColor; ClassIcon=C->ClassIcon; }
if (UHeroHealthBarWidget* W = Cast<UHeroHealthBarWidget>(HealthBarWidgetComp->GetUserWidgetObject()))
{
    // 이름 fallback (§13.13, 2026-07-09): 빈 DisplayName → CharData->DisplayName → HeroId
    // (UHeroListEntryWidget::InitFromHero와 동일 규칙). CharData는 위에서 이미 조회됨.
    FString NameStr = InSourceInfo->DisplayName;
    if (NameStr.IsEmpty() && CharData) { NameStr = CharData->DisplayName; }
    if (NameStr.IsEmpty()) { NameStr = InSourceInfo->HeroId.ToString(); }
    W->SetupVisual(FText::FromString(NameStr), TeamColor, ClassColor, ClassIcon);
    W->UpdateHealth(GetCurrentHP(), GetMaxHP());
}
```

**HeroHealthBarWidget** — BindWidget + SetupVisual:
```cpp
UPROPERTY(BlueprintReadOnly, meta=(BindWidget), Category="UI|Hero")
TObjectPtr<UTextBlock> Txt_Name;
UPROPERTY(BlueprintReadOnly, meta=(BindWidgetOptional), Category="UI|Hero")  // 자산 대기 대응
TObjectPtr<UImage> Img_ClassIcon;

void SetupVisual(const FText& Name, FLinearColor TeamColor, FLinearColor ClassColor,
                 TSoftObjectPtr<UTexture2D> ClassIcon);
//   Txt_Name->SetText(Name); Txt_Name->SetColorAndOpacity(ClassColor)(클래스색 강조);
//   ProgressBar_HP->SetFillColorAndOpacity(TeamColor)(팀색);
//   ClassIcon 빈 path면 Img_ClassIcon->SetVisibility(Collapsed);
//   유효 path면 async 로드(FStreamableManager::RequestAsyncLoad, CLAUDE.md 비동기 원칙) → 완료 콜백서 SetBrushFromTexture.
```

### 13.9 Mental Simulation

사용자가 매치 진입 → FormationTacticSetup 화면. 하단 리스트에 보유 영웅. Warrior "그라르" 엔트리를 잡고 드래그 시작 → **드래곤 메시 고스트**가 전장에 나타나 커서 역투영 위치를 따라 이동. 전장 좌측 앞쪽에 드롭 → 그 위치(배치구역 안이면 그대로, 밖이면 경계로 clamp)에 드래곤 pawn 배치. 머리 위 head HP = "그라르" + **파란 바**(TeamA) + **붉은색**(Warrior) 이름 강조. (아이콘 자산 없으니 아이콘 슬롯 collapsed.) 배치된 드래곤을 다시 드래그 → 고스트 따라 이동 → 드롭 위치로 **재배치**. 드래곤을 짧게 클릭(드래그 아님) → Hero Detail 팝업(역할/작전 편집, §12 기존). Ready → RoundInProgress. TeamB(붉은 바) 자동 배치돼 자동전투.

→ "wait, 어떻게?" 지점 없음. 단 재배치 드래그와 클릭 선택이 같은 mouse-down에서 갈리므로 **threshold 공존**을 구현에서 반드시 확인(§13.7 주의).

### 13.10 UE Editor 작업 (WBP — 사용자)

- **WBP_HeroHealthBar**: `Txt_Name`(TextBlock) + `Img_ClassIcon`(Image) 추가. 이름 = C++ BindWidget 정확 일치. `ProgressBar_HP` 유지. 레이아웃 = 이름/아이콘을 바 위 또는 옆(폴리시).
- **HeroClassTable.csv reimport**: ClassColor/ClassIcon 컬럼 추가 후 Content Browser에서 DataTable Reimport. `LogGameData: Loaded 'HeroClassTable'` 로그로 확인.
- **클래스 아이콘 자산(후속)**: 5장 import + csv `ClassIcon` path 채우면 자동 표시.

### 13.11 구현 슬라이스 권장 순서

1. **head HP 시각** (독립적, 검증 쉬움): HeroClassData 컬럼 + csv + HeroPawn 팀지정/SetupVisual + HeroHealthBarWidget. PIE: 이름/팀색/클래스색 확인.
2. **드롭 위치 배치**: ResolveSpawnClass 추출 + ClampToPlayerZone + AddHeroToPlayerLineupAtWorldPos + 위젯 NativeOnDrop 교체(고스트 없이 먼저). PIE: 드롭 위치에 배치.
3. **고스트 프리뷰**: SpawnPlacementGhost/Destroy + NativeOnDragOver/Cancelled. PIE: 커서 따라 고스트.
4. **재배치 드래그**: NativeOnMouseButtonDown DetectDrag + NativeOnDragDetected(AHeroPawn) + NativeOnDrop 분기 + MoveLineupPawnToWorldPos. PIE: 배치된 pawn 이동 + 클릭 선택 공존.

> 각 슬라이스 ue-cpp-implementer → ue-cpp-reviewer → 빌드 → PIE. 단 규모 작아 1~4 일괄 위임 후 통합 리뷰도 가능.

### 13.12 Open Questions

- ✅ **clamp 경계** (결정 2026-07-09) — **전체 전장(2000)의 2/5 = 800 전진**. 배치 X∈[−1000, −200], Y∈[−700, 700] (ConstantTable `Match_PlayerZone_*`). 미드라인(X≥0) 침범 금지는 하드 제약(InitializeMatch에서 XMax<0 강제). 정확한 px는 PIE 카메라 프레이밍 보고 튜닝.
- ✅ **클래스 아이콘** (결정 2026-07-09) — **v1 임시 매핑**(기존 범용 스프라이트): Warrior=sword / Rogue=key / Archer=star / Mage=papyrus / Healer=heart (`/Game/UI/Sprites/*`, 모두 UTexture2D). 실제 5클래스 아이콘 art 준비되면 csv `ClassIcon` path만 교체. 빈 path면 Image collapsed.
- ✅ **고스트 외형** (결정 2026-07-09) — **v1 불투명 메시**(SpawnClass 그대로). 반투명/색틴트/외곽선은 폴리시 후속.
- ✅ **재배치 후 slot 순서 + TeamB 배치** (결정 2026-07-09) — 자유 배치로 `GetPlayerLineupSlotPosition` 고정 슬롯은 `bAutoReadyFallback` 전용(StartPositions 좌표 그대로, Pawns 순서는 배치 순서·무해). **TeamB는 v1엔 고정 라인 유지**(SpawnTeamPawns 그대로). **데이터 드리븐 TeamB preset(EnemyPresetTable: 구성/좌표/역할·작전)은 (C) 커밋 후 자체 mini-spec의 별도 태스크** — v2 `FDefenderSetup`(비동기 방어자)과 병합 여지(§12.13 / §11 v2).
- ⏳ **드래그 threshold vs 클릭 선택 공존** — 결정 아님, **PIE 검증 항목**. UMG DetectDrag 기본 threshold 사용. 짧은 클릭이 이동으로 오인되면 그때 threshold 조정.

### 13.13 PIE 1차 피드백 반영 (2026-07-09)

> PIE 검증 중 사용자 피드백 3건. **아래는 위 §13.6~§13.9의 일부 동작을 정정(supersede)한다** — 구현은 §13.13을 우선한다.

**(1) head HP 이름 fallback** — `AHeroPawn::InitializeForMatch`의 SetupVisual 호출부: `SourceInfo->DisplayName`이 **빈 문자열**(생성 영웅 기본, `GeneticsSubsystem.cpp:143`)이면 head HP 이름이 공백. → `DisplayName` 빈 값이면 `CharData->DisplayName` → 그래도 비면 `HeroId` fallback (`UHeroListEntryWidget::InitFromHero` :26–47와 동일 규칙). pawn이 이미 조회한 `CharData` 재사용. (§13.8 코드 스케치 갱신됨.)

**(2) 드래그 UX 정정** — §13.7의 clamp·고스트 동작 대체:
- **2D 드래그 비주얼 제거** — `UHeroListEntryWidget::NativeOnDragDetected`의 `Operation->DefaultDragVisual = this;` **삭제**. 리스트 엔트리가 커서 따라다니는 2D 비주얼 제거 → **3D 고스트만** 표시(피드백: 둘 겹쳐 어색). (필드 pawn 재배치 드래그는 이미 DefaultDragVisual 없음.)
- **고스트 raw-follow** — `SpawnPlacementGhost`에서 `ClampToPlayerZone` **제거**, **raw WorldPos** 사용 → 고스트가 커서 원위치를 정확히 따라감(구역 밖도).
- **드롭 = 검증-취소 (clamp-on-drop 폐기)** — `NativeOnDrop`: 드롭 좌표가 **구역 안**(`IsInPlayerZone`)이면 그 자리에 배치/이동, **구역 밖**이면 **취소**. 신규(UHeroInfo payload)=배치 안 함(pawn 미생성), 기존(AHeroPawn payload)=이동 안 함(**원위치 유지** — 드래그 중 실제 pawn은 안 움직이고 고스트만 움직이므로 자연 revert). 성공/취소 모두 `DestroyPlacementGhost`.
- **신규 API** `bool AMatchGameMode::IsInPlayerZone(const FVector& World) const` — X/Y가 `CachedPlayerZone*` 경계 내부인지. `AddHeroToPlayerLineupAtWorldPos`/`MoveLineupPawnToWorldPos`의 `ClampToPlayerZone`은 방어용(위젯이 이미 in-zone 검증)으로만 잔존 → in-zone이면 no-op.
- **커서-고스트 어긋남 정정 (2차 PIE 2026-07-09)** — `ScreenToGroundWorld`가 드래그 이벤트의 `GetScreenSpacePosition()`(**절대 Slate 좌표**)를 `DeprojectScreenPositionToWorld`(**뷰포트 픽셀** 기대)에 직접 넘겨 DPI/뷰포트 오프셋만큼 고스트가 커서 우하단으로 밀림. → `USlateBlueprintLibrary::AbsoluteToViewport`로 **뷰포트 픽셀**(PixelPos) 변환 후 역투영. **주의: `DeprojectMousePositionToWorld`는 UMG 드래그 중 슬레이트 마우스 캡처로 실패해 드래그 자체가 안 됨 → 미채택**(1차 시도서 회귀 발생, 이벤트 좌표 변환 방식으로 확정). §13.7의 "절대 스크린 좌표 직접 사용" 지침 폐기.

**(3) 배치구역 시각 표시** (사용자 결정 2026-07-09: **채워진 반투명 사각형 + FormationTacticSetup 내내**):
- `AMatchGameMode`가 zone-indicator 액터를 **FormationTacticSetup 진입 시 spawn**(항상 표시), **RoundInProgress 전이 시 destroy**. (진입 = `TransitionToState(FormationTacticSetup)` 지점; destroy = `ConfirmFormationAndStart`/RoundInProgress 전이.)
- 형상 = `/Engine/BasicShapes/Plane`(100×100@scale1) → 스케일 `((XMax−XMin)/100, (YMax−YMin)/100, 1)` = (8, 14, 1), 중심 `((XMin+XMax)/2, (YMin+YMax)/2)` = (−600, 0), Z=바닥(PIE 튜닝, z-fighting 회피 위해 지면 살짝 위). 콜리전 없음(클릭 히트테스트 간섭 방지, 고스트와 동일).
- 머티리얼 = **translucent** `TSoftObjectPtr<UMaterialInterface> PlacementZoneMaterial`(EditDefaultsOnly, BP-assignable). 미할당 시 plane 기본 머티리얼(불투명)로 graceful(영역은 보임). **사용자 작업**: `M_PlacementZone`(Blend=Translucent, BaseColor 파랑 계열, Opacity≈0.2~0.3) 만들어 `AMatchGameMode`(또는 BP) Default에 할당.

**Open (PIE 튜닝)**: zone-indicator Z 높이 / 반투명 색·불투명도 / 고스트가 구역 밖일 때 색 틴트로 "불가" 표시할지(폴리시, v1 미포함 — 구역 인디케이터로 충분).

### 13.14 배치/재배치 원본 pawn 통일 — 고스트 폐기 (2026-07-10 방향 전환)

> **이 절은 §13.1의 "고스트" 불릿, §13.3(a)/(b)/(d), §13.6의 `SpawnPlacementGhost`/`DestroyPlacementGhost`, §13.7의 `NativeOnDragOver` 고스트 서술, §13.13(2)의 고스트 raw-follow를 전면 supersede한다. 구현은 §13.14를 우선한다.** 보존되는 것: `ScreenToGroundWorld`(AbsoluteToViewport 역투영, §13.13(2) 4항), `IsInPlayerZone` 검증-취소, 배치구역 인디케이터(§13.13(3)), head HP 시각(§13.8), 2D 드래그 비주얼 제거(§13.13(2) 1항).

**배경 (사용자 결정 2026-07-10)**: 재배치 드래그 시 원본 pawn이 원위치에 남고 고스트만 커서를 따라가 "복제" 느낌. 게다가 고스트는 `InitializeForMatch` 미호출이라 head HP(이름/팀색/클래스색)가 없어 "어떤 영웅"인지 드래그 중 불명확. 근본 원인 = 신규 배치(pawn 아직 없음) 때문에 도입한 고스트를 재배치에도 재사용한 것. **결정: 고스트 폐기. 신규 배치도 드래그 시작 시 원본 pawn을 생성해, 신규·재배치 모두 "실제 pawn을 든다"로 통일.** 트레이드오프(드래그 시작 시 `InitializeForMatch` 실행 + 취소 시 파괴)는 FormationTacticSetup 편집 단계의 저빈도 행위라 부하 무시 가능.

**핵심 아키텍처 (§13.1 대체)**:
- 드래그 중 시각 = **실제 `AHeroPawn`**(head HP 완비). 고스트 액터 없음.
- 드래그 상태는 **GameMode가 소유**(서버 권한 유지): `TWeakObjectPtr<AHeroPawn> DraggingPawn` / `bool bDraggingIsNew`. (재배치 취소=삭제로 전환되며 `RelocateStartPos` 폐기 — Open Q "재배치 취소 = 삭제", 2026-07-13.)
- 드래그 중 pawn은 **콜리전 off**(mesh `NoCollision`) — 커서 아래 pawn 클릭 히트테스트(`GetHitResultUnderCursorByChannel`) 간섭 방지(기존 고스트가 하던 역할). 확정(신규 등록 / 재배치 이동) 시 **콜리전 on**(재배치 취소는 삭제라 복원 무관).
- 위치는 **raw WorldPos**(clamp 없이 `ScreenToGroundWorld` 결과 그대로) — 커서를 정확히 따라감(구역 밖도). 구역 검증은 드롭 시점 `IsInPlayerZone`.

**GameMode API (§13.6 대체)**:
```cpp
// 제거: SpawnPlacementGhost / DestroyPlacementGhost

// 신규 배치 드래그 시작 — 임시 pawn spawn(InitializeForMatch=head HP 완비, 팀=A, mesh NoCollision),
//   라인업 미등록. DraggingPawn=신규 pawn, bDraggingIsNew=true. 반환=생성된 pawn(실패 시 nullptr).
AHeroPawn* AMatchGameMode::BeginNewPlacementDrag(UHeroInfo* Hero, FVector WorldPos);

// 재배치 드래그 시작 — 기존 라인업 pawn. mesh NoCollision. DraggingPawn=Pawn, bDraggingIsNew=false.
void AMatchGameMode::BeginRelocateDrag(AHeroPawn* Pawn);

// 드래그 중 이동 — DraggingPawn->SetActorLocation(raw WorldPos). 매 NativeOnDragOver.
void AMatchGameMode::UpdateDragPosition(FVector WorldPos);

// 드롭 확정/취소 — IsInPlayerZone(WorldPos) 검증.
//   내부: 신규=라인업 확정(중복/정원 검사 후 TeamA.Heroes/Pawns/StartPositions Add) /
//         재배치=SetActorLocation(WorldPos)+StartPositions[i] 갱신. 콜리전 on. 반환 true.
//   외부: CancelDrag() 호출 후 반환 false.
bool AMatchGameMode::CommitDrag(FVector WorldPos);

// 롤백 — 신규=DraggingPawn Destroy / 재배치=RemoveHeroFromPlayerLineup(라인업에서 빼고 Destroy,
//   배치 불가 지역 드롭=삭제, 2026-07-13). DraggingPawn Reset. NativeOnDragCancelled + CommitDrag 구역밖에서 호출.
void AMatchGameMode::CancelDrag();
```
> 확정 로직은 기존 `AddHeroToPlayerLineupAtWorldPos`(신규 등록 부분)·`MoveLineupPawnToWorldPos`(재배치 갱신)의 코드를 흡수/재사용 — 중복 신설 금지. `IsInPlayerZone`·`ClampToPlayerZone`(방어용)·`ResolveSpawnClass` 유지.

**라이프사이클 (§13.3 대체)**:
```
(a) 신규 배치:
  HeroListEntryWidget: 드래그 시작 → Payload=UHeroInfo (기존, DefaultDragVisual 없음 §13.13(2))
  FormationTacticSetupWidget:
    NativeOnDragOver: ScreenToGroundWorld →
        DraggingPawn 없으면 BeginNewPlacementDrag(Hero, WorldPos)   // 필드 첫 진입 시 생성
        있으면 UpdateDragPosition(WorldPos)
    NativeOnDrop(UHeroInfo): CommitDrag(WorldPos)
        true → RegenerateAllEntries + RefreshReadyButtonState
    NativeOnDragCancelled: CancelDrag()   // 임시 pawn 파괴

(b) 재배치:
  FormationTacticSetupWidget:
    NativeOnMouseButtonDown: 라인업 pawn 히트 → 후보 저장 + DetectDrag (기존)
    NativeOnDragDetected: Payload=AHeroPawn + BeginRelocateDrag(Pawn)
    NativeOnDragOver: UpdateDragPosition(WorldPos)
    NativeOnDrop(AHeroPawn): CommitDrag(WorldPos)   // 구역밖이면 라인업에서 빼고 삭제(2026-07-13)
    NativeOnDragCancelled: CancelDrag()   // 라인업에서 빼고 삭제

(c) 클릭 선택: 기존 §13.3(c) 그대로 (DetectDrag threshold 미달 → SetTargetPawn).
(d) 드래그 정리: CommitDrag(성공/구역밖)·NativeOnDragCancelled 모두 CancelDrag/Commit로 수렴 —
    DraggingPawn 항상 정리(누수·유령 pawn 방지). 고스트 파괴 개념 대체.
```
> **신규 pawn 생성 시점** = 리스트 위 드래그 시작(NativeOnDragDetected)이 아니라 **필드 첫 `NativeOnDragOver`**(첫 유효 `ScreenToGroundWorld`). 리스트 위 좌표는 역투영이 무의미하므로. 드래그가 필드에 안 들어오고 끝나면 pawn 미생성(자연 no-op).

**위젯 변경 (§13.7 대체 부분)**: `NativeOnDragOver`가 `SpawnPlacementGhost` 대신 `BeginNewPlacementDrag`(최초)/`UpdateDragPosition`(이후) 호출. `NativeOnDrop`이 `AddHeroToPlayerLineupAtWorldPos`/`MoveLineupPawnToWorldPos` 직접 호출 대신 `CommitDrag` 단일 호출. `NativeOnDragCancelled`가 `DestroyPlacementGhost` 대신 `CancelDrag`. `NativeOnDragDetected`(재배치)가 `SpawnPlacementGhost` 대신 `BeginRelocateDrag`. `ScreenToGroundWorld`는 불변.

**Mental Simulation 갱신 (§13.9 대체)**: 리스트에서 "그라르" 엔트리를 잡고 전장으로 드래그 → 전장 진입 순간 **드래곤 pawn이 생성되어 head HP("그라르"/파란 바/붉은 이름)와 함께 커서를 따라 이동**. 좌측 앞에 드롭(구역 안) → 그 자리 배치 확정. 구역 밖에 드롭 → pawn 사라짐(미배치). 배치된 드래곤을 다시 드래그 → **드래곤 본체가 head HP 그대로 커서를 따라감** → 드롭으로 재배치(구역 밖이면 라인업에서 빠지고 삭제 — 신규 배치 구역 밖 파괴와 동일). 짧게 클릭 → Hero Detail 팝업(기존). → "wait?" 지점 없음.

**Open Questions (§13.14)**:
- ⏳ **드래그 중 상태 이탈 방어** — FormationTacticSetup 중 드래그 진행 상태에서 예외 전이(ForceEnd 등) 시 `DraggingPawn` 정리. §12.13에서 FormationTacticSetup ForceEnd는 "no-op"이라 실질 위험 낮음. TransitionToState/EndMatch에 `if (DraggingPawn.IsValid()) CancelDrag()` 방어 1줄 권장 — 구현 시 확인.
- ⏳ **콜리전 복원 정확성** — mesh만 NoCollision했다가 확정/취소 시 원복. 원 콜리전 프로파일 캐시 후 복원 vs 기존 배치 pawn의 표준 프로파일 재적용. 기존 `SpawnTeamPawns`/`SpawnSingleHeroAtSlot` 배치 pawn의 콜리전 설정과 동일 상태로 맞춤(구현 시 grep).
- ✅ **spawn-on-select → spawn-on-drag** (결정 2026-07-10) — §12.13 "spawn-on-select"를 §13.14가 갱신: 신규는 **드래그 시작(필드 진입) 시 임시 spawn + 드롭 확정 시 라인업 등록**. 미확정 임시 pawn은 라인업 카운트/Ready에 미반영(드롭 확정에서 반영).
- ✅ **재배치 취소 = 삭제** (결정 2026-07-13) — 배치 불가 지역 드롭 / ESC 취소 시 **원위치 복귀가 아니라 `RemoveHeroFromPlayerLineup`(라인업에서 빼고 pawn Destroy)**. 신규 배치 구역 밖 파괴와 일관(오토배틀러식 "필드 밖으로 빼기"). `RelocateStartPos` 멤버 폐기. 콜리전 복원(QueryOnly)은 신규 확정·재배치 성공(구역 내) 경로에만 필요 — 취소는 삭제라 무관. 위젯은 취소 시 `RegenerateAllEntries`+`RefreshReadyButtonState`+`ClearTarget`으로 리스트·Ready·선택 갱신.

## 14. TacticEdit (Screen 3) 재사용 구현 명세 (2026-07-14)

> (B) 슬라이스 3 (착수 시점 결정 2026-07-06, §12.13). design §4. FormationTacticSetup 위젯을 **모드 플래그로 재사용** — 배치/라인업 편집만 끄고 Hero Detail(역할 3축 + 작전 슬롯) 편집 + 필드 클릭 선택은 그대로.

### 14.0 범위 / 목표

라운드 사이 30초 동안 사용자가 작전을 수정하는 화면. **서버 측 TacticEdit 상태 루프는 이미 완성**(§2 / MatchGameMode: `StartTacticEdit`/`EndTacticEdit`/Tick 카운트다운 + `EndRound`가 wipe·최종 라운드 아니면 `TransitionToState(TacticEdit)`). 이번 작업은 **UI 레이어 전용** — UI가 없어도 30초 후 자동 진행되던 것에 편집 화면을 얹는다.

**범위**:
- `UFormationTacticSetupWidget`에 모드 플래그(`Setup` / `TacticEdit`) 추가 — 한 위젯 두 모드
- Ready = 조기 종료 (`EndTacticEdit`), Setup 모드의 `ConfirmFormationAndStart`와 분기
- 30초 카운트다운 표시 — **WBP_MatchHUD의 `Txt_Time` 재활용**(별도 위젯 없음, 결정 2026-07-15, §14.5)
- 배치/라인업/재배치 드래그 **비활성** (design §4.3 배치·영웅 교체 불가)
- 필드 클릭으로 편집 대상 pawn 선택 (드래그 없이 즉시 선택)
- 편집 즉시 반영 (옵션1 transient — pawn->HeroRole/TacticSlots 직접 write, 별도 배선 불필요)

**범위 외 (v1)**:
- 팀 지침 실동작 — v1 no-op placeholder 유지 (§12.8, design §7 v2)
- 카메라 전환 — design §4.1 "카메라만 다름"은 v1 후반/v2. v1은 관전 카메라 그대로 (pawn이 필드에 정지해 있어 현재 뷰로 클릭 선택 가능)
- 동기 PvP 양자 Ready 동기 — v1 AsyncPvP는 단독 조기 종료 (design §4.3)

### 14.1 서버 측 현황 (변경 없음 — 재확인)

```
RoundInProgress ──(60초 or wipe)──> EndRound(RoundIndex)
  ├─ IsAnyTeamWiped()          → TransitionToState(MatchEnd)        [TacticEdit 스킵]
  ├─ RoundIndex >= MaxRounds    → TransitionToState(MatchEnd)        [TacticEdit 스킵]
  └─ else                       → TransitionToState(TacticEdit)
                                     └─ StartTacticEdit(): GS->TacticEditElapsed=0
                                        + OnTacticEditStart.Broadcast(Duration)
       Tick(TacticEdit): GS->TacticEditElapsed += DeltaSeconds (배속 X, raw)
                          >= GetTacticEditSeconds() → EndTacticEdit()
       EndTacticEdit(): TransitionToState(RoundInProgress) → StartRound(CurrentRound+1)
```

**핵심**: TacticEdit는 **비최종·비전멸 라운드 사이에만** 등장. MaxRounds=3이면 라운드 1·2 종료 후(전멸 없을 때)에만. 사망 영웅은 다음 라운드 미참여이고 `OnDeath`로 hidden → Visibility 트레이스에 안 걸림 → **필드 클릭 선택 대상에서 자연 제외**(편집해봐야 다음 라운드 미참여라 무의미).

- `AMatchGameMode::EndTacticEdit()`는 **public** — 위젯이 C++에서 직접 호출(조기 종료). BlueprintCallable/신규 API 불필요. **가드 추가(§14.12)**: 맨 앞에 `if (GS->MatchState != EMatchState::TacticEdit) return;` — Ready·timeout 경합 시 두 번째 호출 무해화(Warning 방지).
- `AMatchGameState::TacticEditElapsed`는 **Replicated + public + BlueprintReadOnly** — 위젯이 직접 읽음. per-tick 갱신 broadcast는 신설 `OnTacticEditElapsedChanged`(§14.5 Option B).
- `AMatchGameMode::OnTacticEditStart(float DurationSeconds)` 델리게이트 존재 — 카운트다운 총 시간 소스(`GetTacticEditSeconds()`가 protected라 이걸로 받음).

### 14.2 핵심 아키텍처 — 단일 위젯 + 모드 플래그 + InitFunc 주입

`UFormationTacticSetupWidget` 하나를 두 모드로. 모드는 **활성화 전에** 주입해야 `NativeOnActivated`가 올바르게 분기하므로 `UCommonActivatableWidgetContainerBase::AddWidget<T>(Class, InitFunc)` 오버로드 사용 — InitFunc는 위젯 생성 후 **활성화(NativeOnActivated) 전에** 호출된다(Lyra 표준 패턴).

```cpp
// AMatchHUD — TacticEdit 진입 시
HUDLayout->MainStack->AddWidget<UFormationTacticSetupWidget>(
    FormationTacticSetupWidgetClass,
    [](UFormationTacticSetupWidget& W){ W.SetWidgetMode(EMatchSetupWidgetMode::TacticEdit); });
// FormationTacticSetup 진입 시도 동일 오버로드로 EMatchSetupWidgetMode::Setup 주입(기존 push 교체)
```

**단일 WBP**: WBP_FormationTacticSetup 하나 그대로. TacticEdit 모드에선 `HeroListView`를 `Collapsed`. 카운트다운은 이 위젯이 아니라 **WBP_MatchHUD가 담당**(§14.5, 겹침 회피 + 중복 제거) — 사용자 editor 작업 **없음**(Txt_Time 기존 존재).

> **대안(기각)**: 별도 `WBP_TacticEditSetup`(WidgetMode 디폴트=TacticEdit) — WBP 2개로 늘어 유지비만 증가, InitFunc로 충분. / 런타임 `SetWidgetMode` 활성화 후 호출 — NativeOnActivated가 이미 리스트 populate → 되돌리기 낭비. InitFunc가 가장 깔끔.

### 14.3 파일/폴더 구조 (변경)

```
Source/FantasyManager/Public/UI/Match/FormationTacticSetupWidget.h   [변경] EMatchSetupWidgetMode enum + WidgetMode + SetWidgetMode (카운트다운 멤버 없음 — MatchHUD로 이관)
Source/FantasyManager/Private/UI/Match/FormationTacticSetupWidget.cpp [변경] 모드 분기 (NativeOnActivated / OnReadyClicked / NativeOnMouseButtonDown / 드래그 4핸들러)
Source/FantasyManager/Public/UI/MatchHUDWidget.h                      [변경] StartTacticEditCountdown 선언 + OnTacticEditElapsedChanged 핸들러 + CachedTacticEditTotal
Source/FantasyManager/Private/UI/MatchHUDWidget.cpp                   [변경] GS OnTacticEditElapsedChanged 구독(NativeOnInitialized)/해제(NativeDestruct) + 핸들러가 Txt_Time에 남은 초
Source/FantasyManager/Public/UI/MatchHUD.h                            [변경] HandleTacticEditStart 선언
Source/FantasyManager/Private/UI/MatchHUD.cpp                         [변경] HandleMatchStateChanged TacticEdit case + RoundInProgress pop 일반화 + OnTacticEditStart 구독 → MatchHUDWidget로 라우팅
Source/FantasyManager/Public/Match/MatchGameState.h                   [변경] OnTacticEditElapsedChanged 델리게이트 (기존 FOnMatchUIFieldChanged 타입 재사용, 카운트다운 소스 = Option B)
Source/FantasyManager/Private/Match/MatchGameMode.cpp                 [변경] Tick TacticEdit 분기에 OnTacticEditElapsedChanged.Broadcast() 1줄 + EndTacticEdit 상태 가드 1줄
```

`EMatchSetupWidgetMode`는 위젯에 tightly coupled → FormationTacticSetupWidget.h에 인라인(CLAUDE.md enum 헤더 규칙). Enums/ConstantTable **무변경**. GameState/GameMode 변경은 **카운트다운 델리게이트(Option B, 결정 2026-07-14)** + **조기종료 가드**뿐 — 라운드 타이머(`OnMatchElapsedTimeChanged`)와 동형 패턴이라 순증 ~3줄. **카운트다운 표시는 `UMatchHUDWidget`으로 이관(결정 2026-07-15)** — FormationTacticSetup에 카운트다운 위젯/코드 없음.

### 14.4 위젯 C++ 설계 — 모드 분기

`EMatchSetupWidgetMode { Setup, TacticEdit }` (UENUM BlueprintType uint8). 멤버 `WidgetMode`(기본 `Setup`) + `void SetWidgetMode(EMatchSetupWidgetMode)`.

| 함수 | Setup 모드 (기존) | TacticEdit 모드 (신규 분기) |
|------|------|------|
| `NativeOnActivated` | HeroListView populate + 팀지침 placeholder + Ready 바인딩 | HeroListView **Collapsed**(populate 스킵) + 팀지침 placeholder + Ready 바인딩. (카운트다운은 MatchHUD 담당 — 이 위젯 무관) |
| `RefreshReadyButtonState` | 라인업 ≥1명이면 enable | **항상 enable**(라인업 고정·≥1 보장, Ready=조기종료) |
| `OnReadyClicked` | `ConfirmFormationAndStart()` | `MatchState==TacticEdit` 확인 후 `EndTacticEdit()` + Btn_Ready 즉시 disable(더블클릭 방어, §14.12 가드) |
| `NativeOnMouseButtonDown` | 라인업 pawn 히트 → DragCandidate 저장 + `DetectDrag`(클릭 선택은 Up에서 완성) | 라인업 pawn 히트 → **즉시 `HeroDetailPanel->SetTargetPawn` + `FReply::Handled()`**(DetectDrag 안 함 = 재배치 드래그 불가). 빈 곳 → ClearTarget |
| `NativeOnDragOver` / `NativeOnDrop` / `NativeOnDragDetected` / `NativeOnDragCancelled` | (C) 배치/재배치 드래그 처리 | **early-return**(배치 변경 불가). DragOver는 `false`(드롭 타겟 아님) 반환 |

> TacticEdit 모드는 HeroListView가 Collapsed라 **신규 배치 드래그 소스 자체가 없음**. 재배치 드래그는 `NativeOnMouseButtonDown`이 DetectDrag를 안 걸어 **원천 차단**. 드래그 4핸들러 early-return은 이중 방어(정상 흐름에선 애초에 도달 안 함).

### 14.5 카운트다운 표시 — MatchHUD `Txt_Time` 재활용 + Option B 델리게이트 (결정 2026-07-14 소스 / 2026-07-15 위치)

**위치 (결정 2026-07-15)**: 카운트다운은 FormationTacticSetup이 아니라 **`UMatchHUDWidget`(WBP_MatchHUD 상단 헤더)의 기존 `Txt_Time`을 재활용**. 이유: (1) MatchHUD 헤더는 TacticEdit 중에도 layout 붙박이로 계속 떠 있음 (2) 그 `Txt_Time`(라운드 경과)은 라운드가 멈춘 TacticEdit 동안 놀고 있음(OnMatchElapsedTimeChanged 미발동) → 그 자리를 카운트다운으로 재활용하면 **겹침 제거 + 중복 제거 + WBP 추가 작업 0**. FormationTacticSetup에 카운트다운을 얹으면 MatchHUD 헤더와 겹침(2026-07-15 PIE 확인). 라운드 재개 시 `OnMatchElapsedTimeChanged`가 `Txt_Time`을 라운드 시간으로 자동 복원 — 별도 리셋 불필요.

**소스 결정 근거 (Option B, 2026-07-14)**: 라운드 타이머가 **이미 이 방식**으로 돈다 — `AMatchGameMode::Tick`의 RoundInProgress 분기(L1004/L1021)가 `MatchElapsedTime += ...` 후 `GS->OnMatchElapsedTimeChanged.Broadcast()`(NM_Standalone에서 OnRep_ 미발동이라 GameState delegate 직접 broadcast), `UMatchHUDWidget`이 구독해 라운드 시간 갱신. **"매 틱 UI 갱신 = GameState 델리게이트"가 이 프로젝트 확립 패턴** — TacticEdit 분기(같은 Tick 함수, L1035)만 안 하고 있을 뿐. 위젯 타이머(폴링)는 옆에서 델리게이트로 하는 걸 혼자 폴링으로 하는 불일치라 기각.

- **경과 (per-tick)**: GameState에 `OnTacticEditElapsedChanged` 델리게이트 신설(기존 `FOnMatchUIFieldChanged` 타입 재사용, `OnMatchElapsedTimeChanged`와 동형). GameMode Tick의 TacticEdit 분기에 `GS->OnTacticEditElapsedChanged.Broadcast()` **1줄** 추가. **`UMatchHUDWidget`**이 `NativeOnInitialized`에서 다른 GS 델리게이트와 함께 구독 → 핸들러가 `Remaining = FMath::Max(0, CachedTacticEditTotal - GS->TacticEditElapsed)` → `Txt_Time`에 남은 초(정수). `NativeDestruct`에서 해제. **Tick·타이머 미사용**.
- **총 시간 (CachedTacticEditTotal, 1회)**: `AMatchHUD`가 `OnTacticEditStart(Duration)` 수신 → `HUDLayout->MatchHUDWidget->StartTacticEditCountdown(Duration)` 전달해 MatchHUD 위젯이 total 캐시 + 즉시 `Txt_Time`에 total 표시(TacticEdit 진입 순간 "30"). (`GetTacticEditSeconds()`가 protected라 위젯이 직접 못 읽음 — 이 델리게이트가 정석 소스.)
  - **순서 보장**: `TransitionToState`가 `OnMatchStateChanged(TacticEdit)` broadcast **먼저**, 그 다음 진입 switch가 `StartTacticEdit()` → `OnTacticEditStart(Duration)` broadcast. MatchHUD 위젯은 매치 내내 존재하므로(붙박이) 항상 수신 가능 — push 순서 의존 없음(FormationTacticSetup 때보다 오히려 견고).

> **역할 분담**: `OnTacticEditStart`(총시간, 1회, HUD→MatchHUDWidget) + `GS->OnTacticEditElapsedChanged`(경과, per-tick, MatchHUDWidget이 GS 직접 구독). 표시 슬롯 = 기존 `Txt_Time`(라운드 시간과 시분할).

### 14.6 AMatchHUD 변경

`HandleMatchStateChanged`:
- **TacticEdit case 추가** — 위젯 push(InitFunc로 TacticEdit 모드 주입) + 인스턴스 저장. 중복 push 방지 guard(catch-up 대비, FormationTacticSetup case와 동형).
- **RoundInProgress case 일반화** — 현재 `FormationTacticSetupWidgetInstance`만 pop. FormationTacticSetup과 TacticEdit는 **시간상 상호배타**(전자는 매치 시작 1회, 후자는 라운드 사이)이므로 단일 멤버 `SetupWidgetInstance`로 통합해 어느 모드든 pop. push↔pop 교대라 충돌 없음.

`ShowMatchUI`: `OnTacticEditStart`에 `HandleTacticEditStart(float Duration)` 구독 추가 — `HUDLayout->MatchHUDWidget`이 유효하면 `StartTacticEditCountdown(Duration)` 호출(카운트다운은 MatchHUD 담당, §14.5).

> **catch-up 불요**: FormationTacticSetup catch-up은 GameMode::BeginPlay vs HUD::BeginPlay race 때문(§8). TacticEdit는 매치 시작 한참 후 발생 — HUD가 이미 존재하므로 race 없음.

### 14.7 이벤트 / 델리게이트 인벤토리

| 이벤트 | broadcast 위치 | listener | 동작 |
|--------|---------|----------|------|
| `OnMatchStateChanged(TacticEdit)` | `TransitionToState` L1083 | `AMatchHUD::HandleMatchStateChanged` | 위젯 push(TacticEdit 모드) |
| `OnTacticEditStart(Duration)` | `StartTacticEdit` (state broadcast 직후) | `AMatchHUD::HandleTacticEditStart` | `MatchHUDWidget->StartTacticEditCountdown(Duration)` (총시간 캐시 + 즉시 표시) |
| `OnMatchStateChanged(RoundInProgress)` | `TransitionToState` | `AMatchHUD::HandleMatchStateChanged` | 위젯 pop (라운드 재개 시 `OnMatchElapsedTimeChanged`가 `Txt_Time` 라운드 시간 복원) |
| `GS->OnTacticEditElapsedChanged` (신설) | GameMode `Tick` TacticEdit 분기 (매 틱) | **`UMatchHUDWidget`** 핸들러 | `Txt_Time` = Total − `GS->TacticEditElapsed` (남은 초) |
| Btn_Ready `OnClicked` | UMG | `OnReadyClicked` (TacticEdit 분기) | `MatchState==TacticEdit` 가드 → `EndTacticEdit()` + Btn 즉시 disable |

**단일 TransitionToState(TacticEdit) 내 순서**: `GS->MatchState=TacticEdit` → `OnMatchStateChanged.Broadcast(TacticEdit)`(HUD push) → switch → `StartTacticEdit()`(`OnTacticEditStart.Broadcast(Duration)` → HUD가 방금 push된 위젯에 전달). 위젯 push가 duration 전달보다 **먼저** 보장됨.

### 14.8 통신 패턴

- **편집값 → 시뮬**: HeroDetailPanel이 pawn->`HeroRole`/`TacticSlots`에 **직접 write**(옵션1 transient, §12.1). TacticEdit 대상은 **다음 라운드에 실제 행동할 live pawn 그대로** — "수정 즉시 반영"(design §4.3)이 별도 배선 없이 자동 충족.
- **카운트다운 → UI**: `OnTacticEditStart`(총시간, 1회) + `GS->OnTacticEditElapsedChanged`(경과, per-tick 델리게이트, Option B). `GS->TacticEditElapsed`는 Replicated라 v1 Standalone은 GameMode Tick이 직접 갱신+broadcast, v2 SyncPvP는 Replicated로 양 클라 동기.
- **조기 종료 → 서버**: 위젯 → `AMatchGameMode::EndTacticEdit()`(public C++ 직접 호출, 내부 `MatchState==TacticEdit` 가드). v1 AsyncPvP 단독 즉시 종료. v2 SyncPvP는 양자 Ready 대기 로직 추가(design §4.3, 백로그).

### 14.9 Mental Simulation

**시나리오**: 5명 라인업, 라운드 1 종료(전멸 없음) → 라운드 2 준비 중 Mage 역할 변경.

1. 라운드 1 60초 경과 → `EndRound(1)`: wipe 아님, `1 < 3` → `TransitionToState(TacticEdit)`
2. `OnMatchStateChanged(TacticEdit)` → HUD가 위젯 push(TacticEdit 모드) → `NativeOnActivated`: HeroListView **Collapsed**, 팀지침 placeholder, Ready 바인딩. HeroDetailPanel 숨김. (카운트다운은 MatchHUD 담당 — 이 위젯 무관)
3. `StartTacticEdit` → `OnTacticEditStart(30.0)` → HUD `HandleTacticEditStart(30)` → `MatchHUDWidget->StartTacticEditCountdown(30)`. MatchHUD 헤더 `Txt_Time` "30" 표시.
4. 매 GameMode Tick TacticEdit 분기가 `TacticEditElapsed += Δ` 후 `OnTacticEditElapsedChanged.Broadcast()` → MatchHUDWidget 핸들러가 `Txt_Time` "29" "28" … 갱신.
5. 사용자가 필드의 Mage pawn(그라르)을 **클릭** → `NativeOnMouseButtonDown`(TacticEdit 분기): 라인업 소속 확인 → `HeroDetailPanel->SetTargetPawn(Mage)` 즉시 → 팝업 표시(역할 dropdown 현재값 + 작전 8행). **드래그 안 됨**(DetectDrag 미장착).
6. Position dropdown을 HoldLine→Advance로 변경 → `OnPositionSelectionChanged` → `Mage->HeroRole.Position=Advance` 직접 write.
7. 사용자 Ready 클릭 → `OnReadyClicked`(TacticEdit 분기): `MatchState==TacticEdit` 확인 → `EndTacticEdit()` → `TransitionToState(RoundInProgress)`.
8. `OnMatchStateChanged(RoundInProgress)` → HUD가 위젯 pop. → `StartRound(2)` → `OnMatchElapsedTimeChanged`가 `Txt_Time`을 라운드 시간으로 복원. Mage가 방금 바꾼 Advance 역할로 라운드 2 개시. → "wait?" 지점 없음.

**변형 — Ready 안 누름**: 4에서 30초 초과 → GameMode Tick이 `EndTacticEdit()` 자동 호출 → 7~8 동일. 그전 편집(Advance)은 이미 pawn에 반영돼 있으므로 그대로 적용(design §4.3 "시간 초과 시 그전 변경사항 적용").

### 14.10 UE Editor 작업 (WBP — 사용자)

- **WBP 작업 없음** (결정 2026-07-15, Txt_Time 재활용). 카운트다운은 WBP_MatchHUD의 기존 `Txt_Time`(이미 BindWidget으로 존재)을 코드가 TacticEdit 동안 재활용. 신규 위젯/컨테이너 추가 불필요.
- 별도 신규 WBP/BP 없음. BP_MatchHUD의 `FormationTacticSetupWidgetClass`가 두 모드 공용.

### 14.11 구현 슬라이스

단일 슬라이스(부수 작업 규모). ue-cpp-implementer → ue-cpp-reviewer → 빌드 → PIE:
- **PIE 목표**: MaxRounds=3, 전멸 없이 라운드 1 종료 → TacticEdit 편집 화면 등장 + 카운트다운 감소 + Mage 클릭 선택 → 역할 변경 → Ready 조기 종료 → 라운드 2가 변경된 역할로 진행. 배치/리스트 드래그가 **불가**한지 확인.
- **PIE 편의**: 라운드 60초 대기가 길면 `Cheat_EndMatchNow`가 아닌 라운드 종료 치트가 없으므로, ConstantTable `Match_RoundLength_Seconds`를 임시 축소하거나 wipe 유도(단 wipe는 TacticEdit 스킵이라 부적합) — 라운드 길이 축소가 검증 편의. 검증 후 원복.

### 14.12 Open Questions

- ✅ **재사용 방식** = 단일 위젯 + 모드 플래그 + InitFunc 주입(§14.2). WBP 1개.
- ✅ **카운트다운 소스** (결정 2026-07-14) = **Option B 델리게이트** — `OnTacticEditStart`(총) + 신설 `GS->OnTacticEditElapsedChanged`(경과, per-tick)(§14.5). 라운드 타이머(`OnMatchElapsedTimeChanged`)와 동형 패턴. 위젯 타이머 대안은 기각(옆 코드와 불일치).
- ✅ **카운트다운 위치** (결정 2026-07-15, PIE 후) = **WBP_MatchHUD `Txt_Time` 재활용** — FormationTacticSetup에 얹으면 MatchHUD 헤더와 겹침. MatchHUD 헤더는 붙박이라 TacticEdit 중에도 떠 있고 라운드 시간이 놀고 있으므로 그 슬롯 재활용(겹침·중복 제거 + WBP 작업 0). FormationTacticSetup 카운트다운 멤버(`Txt_Countdown`/`CountdownContainer`)는 제거. MatchHUD 전용 텍스트 추가 대안은 기각(중복).
- ✅ **Ready = 조기 종료** = `EndTacticEdit()` 직접(§14.4). v1 AsyncPvP 단독.
- ✅ **카메라** (결정 2026-07-14) = **기존 관전 카메라 그대로** — 별도 카메라 없음. pawn이 필드에 정지해 현재 뷰로 클릭 선택 가능. design §4.1 "카메라만 다름"은 v1 후반/v2.
- ✅ **더블 Ready / Ready+timeout 동시** (결정 2026-07-14) = **가드 채택**. 실제 위험은 구조적으로 없음(`CanTransitionTo`가 RoundInProgress→RoundInProgress 거부 → StartRound 항상 1회). 유일 흠 = 두 번째 호출의 무해한 Warning 로그. 청결용 가드 2곳: (1) `EndTacticEdit()` 맨 앞 `if (GS->MatchState != EMatchState::TacticEdit) return;` (Ready·timeout 양쪽 중앙 방어), (2) 위젯 `OnReadyClicked` TacticEdit 분기가 호출 직후 `Btn_Ready->SetIsEnabled(false)` (UI 재클릭 차단).

## 15. 관련 문서

- `docs/design/02-systems/match-ui.md` — 본 디자인 (2026-06-30 개정 + 사용자 검토 반영)
- `docs/design/02-systems/combat.md` — 자동전투 본체 + 매치 상태 머신
- `docs/specs/combat.md` §1~§9 — 백엔드 완결 (§3.11 사망 처리 동반 갱신 필요)
- `docs/specs/c2-input-ui.md` — Common UI 인프라 (HUDLayout 패턴)
- `docs/decisions.md` — ADR 2026-06-25 Common UI / 2026-06-26 UE 5.8 + MCP
