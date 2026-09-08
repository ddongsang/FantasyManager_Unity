# 기술 아키텍처

> 기술 결정의 현재 상태. 오늘의 현실을 반영.
> 결정이 왜 내려졌는지의 시간순 로그는 `decisions.md` 참조.

## 엔진 및 도구
- Unreal Engine 5.8 (2026-06-26 5.7 → 5.8 마이그레이션, ADR 2026-06-26)
- Visual Studio 2022
- 소스 컨트롤: Git + Git LFS
- 빌드: UE의 UBT

## 플랫폼
- **PC**: Windows (Steam) — 우선 개발
- **모바일**: iOS / Android — 핵심 시스템 검증 후 빌드
- UI/입력은 처음부터 모바일 호환 가능하도록 설계 (터치 친화, 세로/가로 모드 고려)
- **매치 길이 5분 이내** 제약 (모바일 세션 친화) — 결정 ADR 2026-05-14

## 모듈
- `FantasyManager` — 메인 게임 모듈 (프로젝트 폴더명 기반; 게임 가제는 **Pedigree Tactics**)
- 프로젝트 자라면서 서브시스템 모듈 추가 예정: `FantasyManagerCombat`, `FantasyManagerGenetics`, `FantasyManagerUI` 등
- **외부 의존 모듈** (Build.cs): `Core / CoreUObject / Engine / InputCore / EnhancedInput / Json / JsonUtilities / GameplayAbilities / GameplayTags / GameplayTasks / UMG / CommonUI / CommonInput / DeveloperSettings`(UI 컬러 팔레트, 2026-07-27)
- **활성 플러그인** (.uproject): `ModelingToolsEditorMode` (Editor), `GameplayAbilities` (GAS — ADR 2026-05-27), `CommonUI` (ADR 2026-06-25), `Unreal MCP` (ADR 2026-06-26 — AI 에이전트 통신 인프라, AgentSkillToolset만 활성)
- **Build settings**: V7 + Unreal5_8 (ADR 2026-06-26, UE 5.8 default)

## 게임 프레임워크
> ADR 2026-05-28 매치 프레임워크 구조 — **매치 GameMode 분리** 결정.

- **로비 GameMode**: `AFantasyManagerGameModeBase` (2026-06-18 신설, `AGameModeBase` 서브클래스) — 로비 + 일반 맵 디폴트. DefaultEngine.ini GlobalDefaultGameMode 등록. PlayerControllerClass = AFantasyManagerPlayerController. v1엔 생성자 한 줄, v2부터 hook 추가 (HandleStartingNewPlayer / PlayerStateClass / OnPostLogin)
- **매치 GameMode**: `AMatchGameMode` (`AGameModeBase` 서브클래스, **서버 권한**, Tick) — 매치 상태 머신 / 라운드 / 시뮬 호출 / 강제 종료. `OpenLevel(Match_Default)`로 진입
- **덱빌딩 GameMode**: `ADeckEditGameMode` (`AMatchGameMode` 서브클래스, meta-cycle 2026-07-24) — 덱 프리셋 편집 전용. 라인업/배치/드래그/배치구역 코드를 **상속으로 재활용**하고 부모의 라운드·전투·보상 경로엔 분기를 넣지 않는다(진입 `BeginPlay` + `SaveFormationAsPreset`만 추가). `OpenLevel(DeckEdit_Default)` 진입 → 저장/닫기 시 `OpenLevel(Lobby_Default)` 복귀. ⚠️ 맵의 GameMode Override는 **BP 서브클래스 `BP_DeckEditGameMode`(HUDClass=BP_MatchHUD)** 를 써야 함 — C++ 클래스를 직접 지정하면 `AMatchHUD`의 WBP 참조가 비어 화면이 뜨지 않는다
- **매치 GameState**: `AMatchGameState` (`AGameStateBase` 서브클래스, **Replicated**) — MatchState / CurrentRound / MatchElapsedTime / TacticEditElapsed / SpeedMultiplier / TeamA·BAccumulatedHP / Outcome
- **Player Controller**: `AFantasyManagerPlayerController` (2026-06-18 신설, `APlayerController` 서브클래스) — 생성자에서 CheatClass = `UGeneticsCheatManager` 등록 → 11개 Cheat_* 일괄 활성. AMatchGameMode/AFantasyManagerGameModeBase 둘 다 이 PlayerController 사용. C2엔 SetupInputComponent override + UI hook
- **Player State**: `AFantasyManagerPlayerState` — 플레이어별 영속 상태 (덱, 영웅 풀, 자원) — 향후
- **매치 Pawn**: `AMatchSpectatorPawn` (`ASpectatorPawn` 서브클래스) — 자동전투 관전 카메라. `AMatchGameMode::DefaultPawnClass`로 등록
- **영웅 Pawn**: `AHeroPawn` (`APawn` + `IAbilitySystemInterface`) — 매치 중 영웅 인스턴스. ASC + UHeroAttributeSet + SkeletalMeshComponent

## 서브시스템 (UGameInstanceSubsystem)
- **`UGameDataSubsystem`** — 정적 게임 데이터 단일 책임 (ADR 2026-05-20)
  - 보유 테이블: `CharacterTable`, `PersonalityDominance`, `SkillBasicDominance`
  - Template API: `GetRow<T>(Id)`, `GetRowByName<T>(FName)`, `GetTable<T>()`, `ForEachRow<T>(fn)`
  - struct → UDataTable 매핑 (`StructToTable` TMap)
  - MVP: `Initialize`에서 `LoadAllTables()` 자동 호출 / 향후 클라/서버 분리 시 클라이언트는 서버 수신
- **`UGeneticsSubsystem`** — 교배/발현 서버 권한 로직 (ADR 2026-05-15 / 2026-05-20)
  - `BreedChild(RequestingPlayerId, P1, P2, Seed, ServerNow, ChildOuter)` — 시드 RNG 기반 결정성
  - `ExpressPersonality` / `ExpressBasicSkill` — 가중 추첨 (Dominant=3 / Recessive=1)
  - 돌연변이 후처리 (TotalCount ≥ 8, MutationRate × count, cap 2%)
  - `CanBreed` / `RequestBreed(SlotIndex, ...)` / `ClaimChild(SlotIndex)` — §5 통합 layer (UX 친화 검증 + 슬롯 기반 시간 진행)
  - 정적 데이터는 `UGameDataSubsystem` 참조 (직접 보유 X)
- **`UPlayerInfoSubsystem`** — 사용자 정보 + 자원 (ADR 2026-05-22)
  - `UserId(FGuid)`, `Nickname`, `Gold(int64)`, `HeritageEssences(TMap<EHeritageEssenceType, int32>)`, **`Gem(int64)`, `GachaTicket(int32)`** (2026-07-16 hero-acquisition)
  - `CanAfford`, `DeductResources`, `AddGold`, `AddEssence`, **`AddGem/DeductGem`, `AddTicket/DeductTicket`** + `OnGold/Gem/TicketChanged` 델리게이트
  - SaveGame 영속화 (`SaveToFile`/`LoadFromFile`)
  - 첫 실행 시 ConstantTable의 `Player_Initial_*`로 초기화
- **`UHeroCollectionSubsystem`** — 영웅 인스턴스 컬렉션 (ADR 2026-05-22)
  - `TMap<FGuid, TObjectPtr<UHeroInfo>> Heroes`
  - `GetHero`, `AddHero`, `RemoveHero`, `GetAllHeroes`, `GetHeroesByCharacterId`
  - SaveGame 영속화
- **`UBreedingSlotSubsystem`** — 시간 진행 교배 슬롯 (ADR 2026-05-22)
  - `TArray<FBreedingSlot> Slots` (크기는 ConstantTable의 `Breeding_Slot_Count`, 잠정 3)
  - `StartBreedingInSlot`, `ClaimChild`, `SpeedUpSlot` (BM 자리잡기)
  - 진행 시간 = 양친 세대별 시간 합산 (1G=1h, 2G=2h, 3G=4h, 최소 2h~최대 8h)
  - SaveGame 영속화 (게임 종료 후 재시작 시 진행 시간 유지)
- **`UGachaSubsystem`** — 가챠 뽑기 + 천장 (hero-acquisition, 2026-07-16)
  - `PullGacha(BannerId, Count)` — 캐릭터별 직접 확률(GachaBannerCharTable) 1단 추첨 + 천장(60 SSR / 120 rate-up, 배너 공유 카운터) + 10뽑 SR보장. `GetBanners()` 데이터 드리븐
  - 티켓 소모(UPlayerInfoSubsystem) + `CreateFirstGenHero`(UGeneticsSubsystem) → UHeroCollectionSubsystem. PityCounter/RateUpCounter SaveGame 영속화
- **`URecruitSlotSubsystem`** — 태그 기반 시간제 영입 (hero-acquisition, 2026-07-16, BreedingSlot 미러)
  - `StartRecruit(SlotIndex, TagIds)` — 태그 편향 단일 추첨(RecruitPool) → 등급 편향 랜덤 대기시간(RecruitTimeTable). 시간은 결과의 일부(플레이어 선택 X)
  - `ClaimRecruit`(→FRecruitResult), `SpeedUpSlot`(Gem, v1=즉시완료+자동획득). Gold 소모 + Gem 스킵. RecruitSlots SaveGame 영속화
- **`UDeckPresetSubsystem`** — 덱 프리셋 슬롯 (meta-cycle, 2026-07-24)
  - `FDeckPreset` 3슬롯(ConstantTable `Deck_MaxPresets`) 보관 — 라인업(HeroId) + 배치 좌표 + 역할 3축 + 작전 슬롯을 **통째로** 저장. `GetPreset`/`IsPresetValid`/`SavePreset`/`GetLastUsedIndex`/`SetLastUsedIndex` + `OnPresetsChanged`
  - `PendingEditIndex` — 로비 덱 버튼이 설정하고 `ADeckEditGameMode::BeginPlay`가 소비(OpenLevel 경계를 넘는 진입 인자, SeasonSubsystem 패턴). DeckPresets/LastUsedPresetIndex SaveGame 영속화

## 매치 라이프사이클 (Match)
> ADR 2026-05-28 매치 프레임워크 구조 + PvP 모드 통합. `Source/FantasyManager/{Public,Private}/Match/`.

- **`UMatchSubsystem`** (GameInstanceSubsystem) — 매치 외부
  - `RequestMatchmaking(Mode)` / `StartMatch(Params)` / `HandleMatchEnded(Result)` / `IsInMatch()`
  - v1 stub: `Stub_RequestMatchmakingServer` (즉시 더미 상대) / `Stub_FetchDefenderSetup` (빈 setup). v2엔 HTTP/매칭 서버로 교체
  - 매치 진입: PreloadHeroes(EnemyHeroes) → OpenLevel(Match_Default)
  - 매치 종료: 보상 정산 (UPlayerInfoSubsystem) → OpenLevel(Lobby_Default)
- **`AMatchGameMode`** (서버 권한, Tick) — 매치 진행
  - 상태 머신 `EMatchState` (None / Matchmaking / Banpick / DefenderSetupReveal / FormationTacticSetup / RoundInProgress / TacticEdit / MatchEnd / Reward)
  - `TransitionToState` + `CanTransitionTo` (그래프 검증)
  - Tick: RoundInProgress 시간 누적 (`MatchElapsedTime += DeltaTime × SpeedMultiplier`) + 도트 누적기 (§3 예정) + 시뮬 호출 (§3 예정, 현재 TODO)
  - TacticEdit Tick 누적 (Raw DeltaTime, 배속 X)
  - `SetSpeedMultiplier` — SyncPvP 거부 / AsyncPvP clamp(1.0, 4.0)
  - `ForceEndMatchAtCurrentState` `UFUNCTION(Exec)` — 치트 강제 종료
  - **`InitializeMatch(Context)`** (2026-06-04 보강) — BeginPlay에서 `UMatchSubsystem::GetCurrentMatchContext()` pull → 4단계 전이 진행 (Matchmaking → DefenderSetupReveal|Banpick → FormationTacticSetup → RoundInProgress). v1엔 자동 진행, v2 UI 추가 시 사용자 입력 대기
  - **`SpawnHeroPawns` / `SpawnTeamPawns`** ((B)/(C) 갱신) — FormationTacticSetup 진입 시 자동 spawn 제거(`InitializeMatch`가 이 상태에서 정지). **TeamA**는 전장 드래그로 개별 배치(`AddHeroToPlayerLineupAtWorldPos` / §13.14 `BeginNewPlacementDrag`, 자유 좌표). **TeamB**는 Ready(`ConfirmFormationAndStart`) 시 `SpawnTeamPawns`로 spawn — EnemyPreset 지정 좌표, 없으면 우측(+1000) Y축 fallback. 이후 RoundInProgress 전이. (`AHeroPawn::InitializeForMatch`는 위치 안 건드림 — §1.6)
  - `EndMatch` — broadcast 직후 ComputeResult 직전에 영웅 Pawn TearDown + Destroy 루프 (World 소멸 전 명시)
  - 델리게이트 5종 (OnMatchStateChanged / OnRoundStart / OnRoundEnd / OnTacticEditStart / OnMatchEndedEvent)
- **`UAssetPreloadSubsystem`** (GameInstanceSubsystem)
  - `RequestPreload(Paths, OnComplete)` Core API + `PreloadHeroes(Heroes, OnComplete)` 도메인 헬퍼
  - v1 정책: 영구 보유 (Release 거의 호출 안 함). FStreamableManager ref-counting + 중복 자동 처리
  - v2 확장 여지 (GroupTag / LRU / 메모리 임계) — spec 마지막 백로그
- **PvP 모드 통합 (ADR 2026-05-28)**: 동기/비동기 같은 로직 + NetMode 자동 분기 (Replicated/RPC 코드는 Standalone에서 자동 무동작). v1 매칭/데디서버/백엔드 = stub
- **Self-play 매칭 stub (2026-06-04)**: `Stub_RequestMatchmakingServer`가 사용자 덱(`UHeroCollectionSubsystem::GetAllHeroes()` 최대 5명) 양쪽 팀 복사. 컬렉션 비면 `GenerateDummyHeroes_FromCharacterTable` (잠정 3명 CharacterTable 1~3번) fallback
- **`UFUNCTION(Exec)` 직접 호출** — v1 치트 활성 패턴: `ke * ForceEndMatchAtCurrentState` 등 (UFUNCTION(Exec)가 Actor/Subsystem에 직접 있는 경우). CheatManager 클래스의 Cheat_* 함수는 PlayerController의 CheatClass 지정 필요 — 2026-06-18 `AFantasyManagerPlayerController` C++ 신설로 활성화됨

## 시뮬레이션 (Combat §3, 2026-06-05)
> `Source/FantasyManager/{Public,Private}/Combat/CombatSubsystem.*`, `BehaviorEvaluator.*`, `GameplayAbility_BasicAttack.*`, `GE_Damage.*`, `GE_Cooldown_BasicAttack.*`, `GameplayAbility_Resurrect.*`.

- **`UCombatSubsystem`** (GameInstanceSubsystem) — 시뮬 호출 + 시뮬 틱 루프
  - `SimulateTick(MatchContext, EffectiveDelta)` — AMatchGameMode::Tick에서 호출
  - 시뮬 틱 30Hz (33.3ms) — 모바일 30fps 1:1 동기, 보간 코드 불필요
  - 도트 누적기 0.5s 별도 (MatchElapsedTime 기반, 33ms jitter)
  - `OnSimTick` → `EvaluateHeroAction` (각 살아있는 영웅)
  - `ApplyDefaultBehavior` — 사거리 밖 직선 이동 / 사거리 안 + 쿨다운 중 kiting (90%)
  - `ResetSimState` — 라운드 시작 시 누적기 리셋 (NextDotApplyTime = MatchElapsedTime + 0.5)
- **`FBehaviorEvaluator` namespace** — 영웅 행동 결정 (§4)
  - `Evaluate(Pawn, Context) → FCombatAction` — utility 합산 + 가중 추첨 framework
  - 3계층: 작전 슬롯 (§5) + Role (§6) + TeamInstruction (v2)
- **`FConditionEvaluator` / `FActionExecutor` namespace** — 영웅 작전 평가 (§5)
  - 작전 슬롯 csv 기반 조건/액션 평가. ConditionId=0 = always-true
  - TacticConditionTable / TacticActionTable / DefaultTacticTable (Content/Data/)
- **`FHeroRoleEvaluator` namespace** — 영웅 역할 3축 평가 (§6)
  - `GetDefaultAction(Pawn, Ctx)` — Target 우선순위 기반 default action
  - `GetReactionAction(Pawn, Ctx)` — Reaction trigger 우선 override (5초 timeout)
  - 3축: Position(HoldLine/Advance/Flank/Retreat/Roam) / Target(Nearest/LowestHP/HighestHP/HighestThreat) / Reaction(Independent/Protector/Assistant/Avenger/Opportunist)
  - DefaultHeroRoleTable.csv: 클래스 → 3축 매핑
- **`FReactionEvaluator` namespace** — Reaction trigger 추적 (§6)
  - `IsRecentlyAttacked` / `IsRecentlyKilled` — 5초 timeout 판단
- **`UCombatSubsystem::ApplyDefaultBehavior`** — Position 5 분기 (§6.9)
  - HoldLine: 자기보다 앞에 공격받는 동료 + 200cm 앞 보호 / 없으면 Roam
  - Retreat: stable zone `0.95 ~ 1.00 × AttackRange` (mirror deadlock 회피, 2026-06-15)
  - Roam/Advance/Flank: 각 패턴별 이동 로직
- **`UCombatSubsystem::MovePawnTowards`** (2026-06-24) — 이동 + Yaw 회전 통합 헬퍼
  - `SetActorLocation` + `Pawn->FaceDirection(Direction)` 묶음
  - Position 5 분기의 모든 이동 호출이 이 헬퍼 거침 (회전 빼먹지 않음 보장)
  - v2 NavMesh 도입 시 한 곳만 수정 (pathfinding 호출 추가)
- **`UGameplayAbility_BasicAttack`** — 기본 공격 어빌리티
  - `ComputeAttackResult(Pawn, Pawn, Ctx, Rng)` — Pawn에서 Stats 추출 + Raw 위임
  - `ComputeAttackResultRaw(FCombatStats, Rng)` — 순수 함수 (테스트 친화)
  - 데미지 공식: `max(Attack - Defense×0.5, 1) × Crit × Variance(±10%)`
  - v1 잠정: HitChance 95% / CritChance 5% / CritMultiplier 1.5
- **`UGE_Damage`** (Instant) — IncomingDamage Meta 어트리뷰트 (SetByCaller 패턴)
- **`UGE_Cooldown_BasicAttack`** — **v1 미사용 (ADR 2026-07-06)**. 쿨다운은 GAS GE(월드시계 감소)가 아니라 `AHeroPawn` sim-tick 구동으로 처리(배속 결정성). 클래스는 asset-ref 안전 위해 보존
- **`UGameplayAbility_Resurrect`** — v1 자리잡기 (사망 태그 제거 + Health 회복). §5+ SkillTable 도입 시 활성화
- **`AHeroPawn` 확장 (§3)** — `CurrentTarget` (어빌리티가 참조), `BasicAttackHandle` (GiveAbility 후 보관), `HasAvailableAbility()` (OnCooldown 태그 미보유), `StartBasicAttackCooldown()` / `TickCooldowns()` (**sim-tick 구동 쿨다운, ADR 2026-07-06** — 매치시간으로 `State.OnCooldown` Loose 태그 부여·차감. 배속 무관 결정성). `UGameplayAbility_BasicAttack`은 `ActivationBlockedTags=State.OnCooldown`으로 GAS 레벨 이중발동 차단 (방어 보강)
  - **`OnDeath()` (2026-06-24)** — v1엔 `SetActorHiddenInGame(true)`. v2 사망 anim/SFX/VFX 확장 자리
  - **`FaceDirection(FVector)` (2026-06-24)** — Yaw 즉시 회전 헬퍼 (수평 유지, Pitch/Roll=0). `MovePawnTowards` / `ExecuteAction` Target Facing에서 호출. v2 lerp + ConstantTable 회전 속도 키 확장 자리
- **결정성 RNG 통합** — 모든 random은 `FCombatRng` 경유 (`RollHit` / `RollCritical` / `RollFloat`). ADR 2026-05-27 + 단위 테스트 3건으로 회귀 방지
- **사망 처리** — `UHeroAttributeSet::PostGameplayEffectExecute` (§1.5)에서 State.Dead 태그 + `AHeroPawn::OnDeath()` 호출 (시각 위임). 매치 종료까지 영구 사망 (부활 어빌리티 예외). 시각: `OnDeath`가 `bIsDeadCosmetic=true` → AnimBP Die 상태 재생 (2026-09-03, 전투 시각화 트랙)
- **이동 시 자동 회전 (2026-06-24)** — 모든 이동 처리가 `UCombatSubsystem::MovePawnTowards`를 거치며 `Pawn->FaceDirection(Direction)` 동시 적용. 사거리 안 정지 시엔 `ExecuteAction` 시작에서 Target Facing 적용
- **전멸 시 매치 즉시 종료 (디자인 §4.3 보강)** — EndRound가 IsAnyTeamWiped 체크 → MatchEnd 직행

## 매치 / 전투 (Combat)
> ADR 2026-05-27 GAS 도입. `Source/FantasyManager/{Public,Private}/Combat/`.

- **GAS (Gameplay Ability System)** — 매치 중 전투 상태만 GAS 사용 (매치 외 상태는 비-GAS)
  - `UAbilitySystemGlobals::Get().InitGlobalData()` — 모듈 `StartupModule`에서 호출
  - ASC 모드: Replicated + Minimal
- **`UHeroAttributeSet`** — 영웅 매치 어트리뷰트
  - 어트리뷰트: `Health / MaxHealth / Attack / Defense / Speed / AttackRange`
  - Meta 어트리뷰트: `IncomingDamage / IncomingHeal` (`PostGameplayEffectExecute`에서 Health에 적용)
  - Stamina 폐기 (적극 관리 불가 자원이라 폐기 — 명세 §1.5)
  - Replicated (RepNotify) — 동기 PvP 대비 미리 설정
- **`FMatchContext` / `FTeamSnapshot`** — 매치 컨텍스트 (MatchId / MatchSeed / Round / TeamA·B / 시작 위치 / Role 매핑 / 팀 지침)
- **`FCombatRng`** — 결정성 RNG 헬퍼 (시드 기반). **모든 매치 무작위는 이 헬퍼 경유**. `FMath::Rand*()` 직접 호출 금지 (GAS 표준 패턴이 글로벌 RNG라 명시 통제 필요)
- **`FCombatTags`** — Native GameplayTag 네임스페이스
  - `State`: Alive / Dead / Stunned / Burning / OnCooldown / Retreating
  - `Role`: Guardian / Berserker / Stalker / Slayer / Sage
  - `Class`: Warrior / Rogue / Archer / Mage / Healer
  - `Damage` / `Heal` / `Buff` / `Debuff` 카테고리
  - v1 native만, v2 이후 `.ini` 확장 가능 (정적 안전성 우선)
- **`AHeroPawn`** — 매치 중 영웅 표현 (IAbilitySystemInterface 구현)
  - 컴포넌트: `USkeletalMeshComponent` (RootComponent) + `UAbilitySystemComponent` + `UHeroAttributeSet`
  - `InitializeForMatch(SourceInfo, Context)`: 메시 비동기 로드 (preload 우선 → fallback) → 기본 스탯 적용 → 클래스/역할 태그 부여 → State.Alive 태그 → 시작 위치 설정
  - `TearDownAfterMatch`: 모든 ActiveEffect 제거 + ClearAllAbilities + 상태 태그 정리 (클래스/역할 태그는 유지)
  - `IsAlive()`: State.Alive 보유 + State.Dead 미보유

## 로그 카테고리
- `LogFantasyManager` — 모듈 일반
- `LogGenetics` — 유전/교배
- `LogHero` — 영웅 라이프사이클
- `LogCombat` — 전투 행동 (스킬/데미지/어빌리티) — 2026-05-27 추가
- `LogMatch` — 매치 라이프사이클 (Setup/Round/Resolved) — 2026-05-27 추가

> `LogTemp` 사용 금지 (CLAUDE.md 규칙).

## 치트 매니저
- **`UGeneticsCheatManager`** (UCheatManager 서브클래스)
  - 디버그/테스트용 `UFUNCTION(Exec)` 10종 (기존 4 + §5 추가 5 + combat §1+§2 1)
    - 기존: `Cheat_BreedHero`, `Cheat_ExpressPersonalityN`, `Cheat_DumpHeroPool`, `Cheat_ForceMutation`
    - §5 추가: `Cheat_AddGold`, `Cheat_AddEssence`, `Cheat_SetGold`, `Cheat_FinishSlotNow`, `Cheat_DumpSlots`
    - combat §2 (2026-06-01): `Cheat_EndMatchNow` 실연결 — `AMatchGameMode::ForceEndMatchAtCurrentState` 호출
  - 활성화 (2026-06-18 C1): `AFantasyManagerPlayerController` 생성자에서 `CheatClass = UGeneticsCheatManager` 등록. AMatchGameMode + AFantasyManagerGameModeBase 둘 다 PlayerControllerClass로 사용 → 메타/매치 양쪽에서 모든 Cheat_* 콘솔 호출 가능. PIE에서 Cheat_AddGold 동작 확인
- **정적 검사 도구셋** (ADR 2026-06-01):
  - `.claude/agents/ue-cpp-reviewer.md` — Spec/ADR/UE 관용구 검증 read-only 에이전트
  - `.clang-format` — 자동 포맷팅 (Allman, 4-space, pointer-left, 120 cols)
  - `.clang-tidy` — UE friendly 화이트리스트 룰 (modernize-* / bugprone-* / performance-* 일부)

## 입력
- **시스템**: Enhanced Input (레거시 InputAction/InputAxis 아님)
- **Mapping Context**: 게임 상태별 (덱빌딩, 매치 관전, 전술 수정 등)
- **터치 입력**: 모바일 호환을 위해 처음부터 고려

## UI
- **프레임워크**: UMG
- **패턴**: 상태 중심 UI는 C++ 베이스 위젯, 레이아웃/스타일링은 BP
- **Common UI 플러그인**: **활성화** (ADR 2026-06-25, C2 도입 완료) — Activatable Widget Stack + Input Routing + PC/모바일 통합. `.uproject` + `Build.cs` (CommonUI + CommonInput + UMG) + `Config/DefaultEngine.ini`에 `GameViewportClientClassName=/Script/CommonUI.CommonGameViewportClient` 박힘 (Input Routing 정상화)
- **HUD 클래스 분리 (2026-07-03)**: `AFantasyManagerHUD` 통합 → `ALobbyHUD` + `AMatchHUD` 분리. 로비/매치 각 GameMode에 대응되는 HUD 소유. 공용 base 없음 (두 HUD 간 공용 로직이 없어 base 만들면 empty class 됨 — YAGNI. 진짜 공용 로직 생기면 그때 도입)
- **로비 HUDLayout 패턴** (C2, 2026-06-26 / rename 2026-07-03): `ALobbyHUD` → `ULobbyHUDLayoutWidget` (UUserWidget, BindWidget으로 `PlayerInfoWidget` + `MainStack` 보유) → MainStack에 `ULobbyMenuWidget` push. `ULobbyPlayerInfoWidget`이 layout 붙박이로 헤더(Gold/Essence/RankPoint) 표시
- **매치 HUDLayout 패턴** (2026-07-03): `AMatchHUD` → `UMatchHUDLayoutWidget` (BindWidget: `MatchHUDWidget` 붙박이 + `MainStack`). Lobby PlayerInfo 패턴과 대응 — 관전 UI(`UMatchHUDWidget`: HP bar 2 + Round + Time + Speed toggle)가 layout에 붙박이, MainStack엔 `UMatchEndWidget`만 매치 종료 시 push. `AMatchHUD`가 `UMatchSubsystem::OnMatchEnded` 리슨 (완성된 Result 담김 — GameMode delegate는 미완성)
- **BindWidget + delegate 컨벤션** (ADR 2026-07-03): state-driven WBP의 UI 로직은 C++ base class에서 처리. UMG 요소는 `UPROPERTY(meta=(BindWidget))`로 참조, delegate 바인딩은 `NativeOnInitialized` / `NativeDestruct`. WBP Event Graph는 시각 표현(anim/hover)만
- **HeroHealthBar (2026-07-03)**: `AHeroPawn::HealthBarWidgetComp` (UWidgetComponent, Screen Space + `SetUsingAbsoluteScale(true)`)에 `UHeroHealthBarWidget` (BindWidget: `ProgressBar_HP`) 붙박이. 위치는 `InitializeForMatch`에서 mesh scale로 나눠 world 300cm 통일 자동 계산
- **컬러 팔레트 (2026-07-27, ADR)**: `UUIColorSettings` (`UDeveloperSettings`, `config=Game` → Project Settings > Game > "UI Colors", 26색: Neutral/Accent/Rarity/Currency/Semantic/Stat) = 색 단일 출처 + `UUIColorLibrary` (`UBlueprintFunctionLibrary`, BlueprintPure getter 26 + `StatMaskColor(Ratio)` 값 마스킹). 위젯은 `NativePreConstruct`에서 소비(실적용 재스킨은 후속). 클래스색은 `HeroClassTable.csv` `ClassColor` 유지. spec `docs/specs/ui-color-palette.md`. Build.cs `DeveloperSettings` 모듈 추가

## AI 통합 (ADR 2026-06-26)
- **Unreal MCP 플러그인 (Epic 공식, UE 5.8+)**: AI 에이전트(Claude Code/Cursor/Codex)가 UE Editor를 HTTP+SSE로 조작. `.uproject` Plugin 활성화 + Editor Preferences "Auto Start" + 콘솔 `ModelContextProtocol.GenerateClientConfig ClaudeCode` → 프로젝트 루트 `.mcp.json` 생성. localhost:8000/mcp
- **현재 toolset 제한 (2026-06-26)**: `ToolsetRegistry.AgentSkillToolset` (Skill 관리) 1개만. Blueprint/UMG/Material 생성 도구 없음. 향후 Epic 출시 또는 비공식 MCP 도입 시점에 본격 활용
- **Live Coding 비호환**: MCP는 새 UFUNCTION 선언 전파 안 함 → 새 UFUNCTION 추가 시 Editor restart 필요

## 네트워킹
- **모드**: **PvP** — 비동기 + 동기 둘 다 지원 목표 (결정 ADR 2026-05-14)
- **권한 모델**: **Server-Authoritative** — 영웅 생성, 유전 발현, 교배 로직 모두 서버 권한 (ADR 2026-05-15)

### 전송 전략 (ADR 2026-05-15)
- **비동기 PvP**: **HTTP API + JSON** — 상대 덱/전술 데이터를 서버에서 받아 클라이언트가 시뮬레이션
- **동기 PvP**: **UE Replication (RPC + RepNotify)** — 매치 중 실시간 상태 동기화
- **동기 PvP의 데디서버 초기화**: HTTP API + JSON으로 영웅/덱 정보를 백엔드에서 로드 후 매치 시작

### 결정성 / 검증
- **시드 기반 RNG**: 자동전투 및 유전 발현 모두 시드 기반. 동일 입력 → 동일 결과 → PvP 재현/검증 가능
- C++ 측에서 시드 기반 RNG 유틸리티 구축 필수
- **자동전투 결정성**: `FCombatRng` 헬퍼로 단일화 (`Source/FantasyManager/Public/Combat/CombatRng.h`). 매치 시드(`FMatchContext::MatchSeed`)에서 파생된 `FRandomStream` 캐시. **GAS / 어디서도 `FMath::Rand*()` 직접 호출 금지** — GAS 표준 관용구가 글로벌 RNG라 명시 통제 필요 (ADR 2026-05-27)

### 직렬화
- 영웅 데이터(USTRUCT)는 **JSON ↔ UE Net 직렬화 둘 다** 변환 가능하도록 설계 (네트워크 모드마다 포맷이 다름)

### 매칭 / 데디케이티드 서버
- 매칭 인프라 / 데디 호스팅 선택 미정 (동기 PvP 작업 시점에 결정)

## 세이브 / 영속 데이터
- **MVP 로컬 영속화**: **UE SaveGame** (ADR 2026-05-22) — `UFantasyManagerSaveGame` (USaveGame 서브클래스)
  - 단일 슬롯 `FantasyManagerSlot0` — 슬롯 이름 / UserIndex 상수는 `Save/SaveConstants.h`의 공유 namespace `FantasyManagerSave::SlotName` / `UserIndex` (2026-06-18 도입, Unity build 심볼 충돌 근본 fix)
  - 4 서브시스템(PlayerInfo / HeroCollection / BreedingSlot / Season)이 같은 슬롯 공유 — 각 도메인이 자체 SaveToFile/LoadFromFile 헬퍼 (기존 SaveGame 로드 → 자기 필드만 갱신 → 재저장 패턴) — 향후 저장 매니저 단일화 검토
  - 저장 시점: 가챠/교배 시작/수령, 자원 변경, 게임 종료
- **향후 (백엔드 도입)**: 비동기 PvP를 위해 영웅 / 덱 / 유전 데이터는 **서버측 영속 저장** 필요. 백엔드 / DB 선택 미정. SaveGame은 HTTP wrapper로 교체 (Server-Auth ADR 호환)

## 클래스 시스템 (Combat §7, 2026-06-05 — §9 Migration 2026-06-17 명명 갱신)
> `Source/FantasyManager/Public/Data/HeroClassData.h` + `Content/Data/HeroClassTable.csv` (5 row).

- **`FHeroClassData`** (FTableRowBase) — 클래스 정의 (이전 `FClassData`, §9 ADR 2026-06-18 rename)
  - DisplayName / BaseAttackRange / BaseEvadeChance / BaseCritChance / BaseCritMultiplier
  - ClassId (FName 컬럼) — lookup 키
  - BaseClassId / TierLevel (승급 시스템 v2 자리잡기 — v1 모두 자기 자신/1)
- **5 클래스 잠정값** (디자인 §9.1 무기/스타일 기반):
  - Warrior: AttackRange 200 / EvadeChance 0 / CritChance 5 / CritMul 1.5
  - Rogue: 150 / 5 / 15 / 1.5
  - Archer: 700 / 5 / 10 / 1.5
  - Mage: 800 / 0 / 10 / 1.5
  - Healer: 500 / 0 / 5 / **2.0** (대박 힐 차별화)
- **`FCharacterData`** — `ClassId` FName 컬럼 (HeroClassTable.ClassId 컬럼 참조)
- **`UGameDataSubsystem::FindHeroClassByClassId(FName)`** — 컬럼 기반 linear scan (이전 `GetRowByName<FClassData>` 직접 lookup → §9 RowName int32 마이그레이션)
- **`GetClassTagForId(FName)`** — `Class.Warrior` 등 GameplayTag 매핑 (TMap)
- **`AHeroPawn::InitializeForMatch`** — HeroClassData 조회 후 `SetAttackRange(BaseAttackRange)` + `AddLooseGameplayTag(GetClassTagForId(ClassId))`
- **`UGameplayAbility_BasicAttack::ComputeAttackResult`** — Target.EvadeChance / Instigator.CritChance / CritMultiplier 모두 HeroClassData에서
- **미스율 → 회피율 전환** — 공격자 정확도 (HitChance) 제거. 방어자 회피 (EvadeChance) 만. `FCombatRng::RollEvade` 추가 (RollHit 유지 — v2 합산 가능성)

## 데이터 자산
- **위치**: `Content/Data/` — csv + UDataTable (.uasset)
- **빌드 정책 (MVP)**: csv를 클라 빌드에 함께 포함. 향후 클라/서버 분리 시 클라는 서버 다운로드 (ADR 2026-05-20)
- **csv 파일**:
  - `CharacterTable.csv` — 1세대 영웅 카탈로그 (외형/스탯/기본 발현형 묶음 + **ClassId** 컬럼 — §7 2026-06-05). RowName int32 (CharacterId)
  - `PersonalityDominanceTable.csv` — 성격 인자 (dominance). RowName int32 (AlleleId). §9 migration 2026-06-17 PascalCase rename
  - `SkillBasicDominanceTable.csv` — 기본 스킬 인자 (dominance). RowName int32. §9 migration 2026-06-17 PascalCase rename
  - `ConstantTable.csv` — 공용 const (교배 비용/시간, 슬롯 수, 신규 사용자 초기값, Match/Season 키 등) — ADR 2026-05-22 / 2026-06-18
    - struct: `FConstantData` (IntValue / FloatValue / StringValue)
    - **RowName FName 예외** — 키 자체가 의미 (`Match_RankPoint_Max`). 키 관리: `FConstantKeys` namespace (`Source/FantasyManager/Public/Data/ConstantKeys.h`)
  - **`HeroClassTable.csv` — 5 클래스 정의 (§7 + §9 migration)** — struct: `FHeroClassData`. RowName int32 + ClassId 컬럼 (FName)
  - **`TacticConditionTable.csv` / `TacticActionTable.csv` / `DefaultTacticTable.csv`** — §5 작전 슬롯 (struct: `FTacticConditionData` / `FTacticActionData` / `FDefaultTacticData`). RowName int32 (§9 migration 2026-06-17)
  - **`DefaultHeroRoleTable.csv` — §6 클래스 → 3축 Role 매핑** (struct: `FDefaultHeroRoleData`). RowName int32 + ClassId 컬럼 (FName)
  - **`MatchRewardTable.csv` — §8 PvPMode × Outcome 매치 보상** (struct: `FMatchRewardData`). RowName int32 + PvPMode/MatchOutcome 컬럼
  - **`SeasonRewardTable.csv` — §8 시즌 보상 9 티어** (struct: `FSeasonRewardData`). RowName int32 + RankAbsoluteMax/RankPercentTopMax 컬럼. csv 순서 first-match 룰
- **csv 형식 컨벤션 (ADR 2026-06-18)**: 모든 csv는 `---,` UE 표준 헤더 + PascalCase 컬럼명. RowName 디폴트 int32 (ConstantTable만 FName). 자세한 컨벤션은 `docs/specs/combat.md` §9
- **Row Struct** (Source/FantasyManager/Public/Data/):
  - `FCharacterData`, `FPersonalityAlleleData`, `FSkillBasicAlleleData`
  - struct에 ID 필드 없음 — RowName이 ID
  - `FAlleleData`는 두 종류로 분리 (T 기반 매핑 위해)
- **로드**: 에디터에서 csv → UDataTable 수동 import (.uasset 자동 생성, LFS 추적)

## AI
- **자동전투 AI**: 영웅별 작전 시스템 (유니콘 오버로드 참고: 조건 → 행동)
- **패러다임 미정**: Behavior Tree / Utility AI / 단순 우선순위 중 결정 필요 (genetics 명세 작업과 함께)

## 전투 시각화 — 애니메이션 + 프로젝타일 (2026-09-03)
> `docs/specs/combat-visuals.md`. **순수 코스메틱** — sim 상태를 읽기만, 데미지/RNG/HP/쿨다운 미접촉(불변식 P1/P2).
- **AnimBP Template**: `ABP_Hero_Template`(스켈레톤 무관) 1개 + 캐릭터별 thin child ABP 5개(Idle/Move/Death 변수만). 로코모션 State Machine(Idle↔Move=`bIsMovingCosmetic`, Any→Die=`bIsDeadCosmetic`) + `Slot 'DefaultSlot'`(몽타주 레이어).
- **상태 소스 = C++**: `AHeroPawn.bIsMovingCosmetic`(hold 타이머 파생, `UCombatSubsystem::MovePawnTowards`가 refresh) / `bIsDeadCosmetic`(`OnDeath`). AnimBP가 pawn을 pull.
- **공격 = 몽타주**: `AHeroPawn.AttackMontage`(BP child 지정), `PlayAttackCosmetic`이 DefaultSlot에 Montage_Play. `OnDeath`는 (이전 `PlayAnimation` 대신) `bIsDeadCosmetic=true`로 마이그레이션.
- **프로젝타일**: `ACombatProjectile`(`Combat/`, 콜리전·데미지 없음, `PrimaryActorTick` 이동, 경량 호밍, `SpeedMultiplier` 배속 스케일). Archer/Mage만 `AHeroPawn.ProjectileClass` 지정(근접 null). 스폰=`PlayAttackCosmetic`, 매치 종료 시 `AMatchGameMode::EndMatch`에서 `TActorIterator<ACombatProjectile>` 일괄 Destroy.
- **자산**: 스켈레톤별 AnimSequence(FBX 재임포트, spec §A). placeholder(Mega Monsters) 축·스케일 불일치는 컴포넌트 스케일 + Import Rotation으로 보정 — v2 정식 자산에서 해소.

## 사용 중인 플러그인
- (추가 시 기록 — 이름, 버전, 목적)

## 폴더 컨벤션
표준 레이아웃은 `CLAUDE.md`의 "폴더 구조" 섹션 참조.

## 빌드 및 실행
`CLAUDE.md`의 "빌드 명령어" 섹션 참조.
