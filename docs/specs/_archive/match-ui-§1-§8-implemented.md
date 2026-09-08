> Archived from `docs/specs/match-ui.md` on 2026-07-03 — status: §1~§8 implemented ((A) 자리잡기 완결).
> This is an immutable snapshot. The living spec may differ.
>
> §7 Screen Space 방향 전환 반영 (2026-07-03). §6 Death Anim 자산 재임포트 미완 (SceneImport_* 컨테이너 → UAnimSequence 재임포트 다음 anim 사이클).
>
> §11 이후 ((B)/(C) FormationTacticSetup / TacticEdit): 미구현, 백로그.

---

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

### (B) FormationTacticSetup 본격 UI (다음 사이클)
- Hero Detail Panel — 영웅 클릭 시 표시
- 작전 슬롯 8개 dropdown + ▲▼ 우선순위 버튼
- 영웅 역할 3축 dropdown (Position/Target/Reaction)
- 팀 지침 dropdown 4 카테고리 (자리만, v2에 본격 재디자인)
- **horizontal list** — 보유 영웅 모두 표시 + 5명 드래그 선택
- Ready button (5명 채워야 활성)

### (C) 완결
- Battlefield View 드래그 영웅 배치 (자유 배치)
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
- 카메라 조작 (줌/회전)
- 영웅 작전 시각 디자인 (dropdown → 카드/그리드)
- 보상 시각 디자인 (아이콘 + 숫자 카운트 애님)
- **팀 지침 카테고리 본격 재디자인** (Football Manager스러움 우리 게임 정체성 맞춤. combat.md §7 갱신 또는 별도 design 문서)
- Match 전용 HUDLayout 검토

### v3
- 매치 리플레이

## 12. 관련 문서

- `docs/design/02-systems/match-ui.md` — 본 디자인 (2026-06-30 개정 + 사용자 검토 반영)
- `docs/design/02-systems/combat.md` — 자동전투 본체 + 매치 상태 머신
- `docs/specs/combat.md` §1~§9 — 백엔드 완결 (§3.11 사망 처리 동반 갱신 필요)
- `docs/specs/c2-input-ui.md` — Common UI 인프라 (HUDLayout 패턴)
- `docs/decisions.md` — ADR 2026-06-25 Common UI / 2026-06-26 UE 5.8 + MCP
