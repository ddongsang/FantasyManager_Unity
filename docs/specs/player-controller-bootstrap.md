# PlayerController / GameModeBase 자리잡기 구현 명세

> 작성: 2026-06-18 (retroactive — 이미 구현된 작업 명세 보강. 원칙적으로는 구현 전 작성이 정상)
> 깊이: 클래스 + ini 설정 수준 (작은 인프라 단위)

## 0. 개요 / 동기

CLAUDE.md "Architecture Decisions"는 **Game Framework full split (GameMode + GameState + PlayerState + PlayerController + Pawn)**을 채택. 하지만 v1 초반엔 모든 맵이 UE 디폴트 `AGameModeBase` + 디폴트 `APlayerController`를 사용 중이었음 → 다음 두 가지가 막힘:

1. **CheatManager 활성화 안 됨** — `UGeneticsCheatManager`는 `UCLASS(Within=PlayerController)`로 선언되어 PlayerController의 `CheatClass` 필드를 통해 attach되어야 콘솔에서 호출 가능. 디폴트 `APlayerController`는 `CheatClass`가 비어 있음 → `Cheat_AddGold` 등 11개 cheat 동작 안 함 (combat.md §8.11 / genetics.md cheat 정의가 무효).
2. **향후 hook 자리 없음** — Enhanced Input Action 바인딩, UI 진입점, PlayerState 분기, OnPostLogin override 등 게임 framework 확장이 모두 PlayerController/GameMode를 거쳐야 함. 디폴트 클래스에는 override 자리가 없음.

→ 프로젝트 표준 PlayerController + GameModeBase 클래스 2종을 자리잡기 (v1엔 최소한, v2부터 hook 추가).

## 1. 파일/폴더 구조

```
Source/FantasyManager/
  Public/Player/
    FantasyManagerPlayerController.h     — AFantasyManagerPlayerController
    FantasyManagerGameModeBase.h         — AFantasyManagerGameModeBase
  Private/Player/
    FantasyManagerPlayerController.cpp
    FantasyManagerGameModeBase.cpp
```

(기존 `Source/FantasyManager/Public/Player/` 폴더에 합류 — `PlayerInfoSubsystem`, `PlayerEnums.h` 등과 동일 도메인.)

## 2. AFantasyManagerPlayerController

```cpp
UCLASS()
class FANTASYMANAGER_API AFantasyManagerPlayerController : public APlayerController
{
    GENERATED_BODY()
public:
    AFantasyManagerPlayerController();
};
```

생성자:
```cpp
CheatClass = UGeneticsCheatManager::StaticClass();
```

**책임 (v1)**:
- `CheatClass = UGeneticsCheatManager` 등록만 — 다른 로직 없음.

**책임 (v2 — C2 단계)**:
- Enhanced Input MappingContext / Action 바인딩 (`SetupInputComponent` override)
- UI hook (HUD widget, 로비 화면 navigate)
- PlayerState 분기 (`OnPossess` override)

## 3. AFantasyManagerGameModeBase

```cpp
UCLASS()
class FANTASYMANAGER_API AFantasyManagerGameModeBase : public AGameModeBase
{
    GENERATED_BODY()
public:
    AFantasyManagerGameModeBase();
};
```

생성자:
```cpp
PlayerControllerClass = AFantasyManagerPlayerController::StaticClass();
```

**책임 (v1)**:
- 일반 (non-match) 맵 디폴트 GameMode. `Lobby_Default` + 향후 로비 화면 맵에서 사용.
- `PlayerControllerClass` 지정만 — 다른 로직 없음.

**책임 (v2 / 향후)**:
- 로비 화면 진입 흐름 (`HandleStartingNewPlayer` override)
- PlayerState class 지정 (v2 PlayerState 분리 시점)
- 백엔드 로그인 hook (`OnPostLogin` override)

**AMatchGameMode (별도, 기존)**:
- combat.md §2에서 정의. 매치 진행 책임.
- §2 spec에는 `PlayerControllerClass`가 미지정 상태였음 → C1에서 `AFantasyManagerPlayerController`로 통일.

## 4. DefaultEngine.ini 등록

`Config/DefaultEngine.ini`:
```ini
[/Script/EngineSettings.GameMapsSettings]
GameDefaultMap=/Game/Maps/Lobby_Default.Lobby_Default
GlobalDefaultGameMode=/Script/FantasyManager.FantasyManagerGameModeBase
```

→ Project Settings → Maps & Modes → Default GameMode UI에 노출. 새 맵이 추가될 때 자동으로 `AFantasyManagerGameModeBase` 적용 (World Settings에서 override 가능).

**왜 GlobalDefaultGameMode인가**: 디자인 §10의 "로비 화면 / 매치 화면 분리" 흐름에서 메타 쪽은 디폴트가 자연스럽고, 매치 쪽만 `AMatchGameMode`로 override (World Settings 또는 `OpenLevel`의 GameMode URL 파라미터).

## 5. AMatchGameMode 연결

기존 `AMatchGameMode::AMatchGameMode()` 생성자에 한 줄 추가:
```cpp
PlayerControllerClass = AFantasyManagerPlayerController::StaticClass();
```

→ 매치 맵에서도 CheatClass 활성화 (매치 중 `Cheat_*` 호출 가능).

## 6. Lifecycle / 통신 (mental simulation)

PIE 시작 → `Lobby_Default` 로드 흐름:
1. UE가 `DefaultEngine.ini`의 `GlobalDefaultGameMode` 참조 → `AFantasyManagerGameModeBase` 인스턴스 spawn (월드당 1개)
2. GameMode가 자신의 `PlayerControllerClass` 참조 → `AFantasyManagerPlayerController` spawn (로컬 플레이어당 1개)
3. PlayerController 생성자에서 `CheatClass = UGeneticsCheatManager`
4. UE 콘솔에 `~` 누르고 `Cheat_AddGold 1000` → 정상 동작 (이전엔 "Command not found")

매치 진행 → `OpenLevel("Match_*")` 흐름:
1. World transition → 새 월드의 `AMatchGameMode` spawn
2. GameMode가 `AFantasyManagerPlayerController` spawn (combat.md §2 의도와 일치)
3. CheatClass 동일하게 attach → 매치 중에도 cheat 동작

## 7. PIE 검증

빌드 성공 후 PIE에서 5분 안에:
1. PIE start → `~` 콘솔 → `Cheat_AddGold 5000` → 로그 `AddGold: +5000 → Total=15000` 확인
2. `Cheat_AddEssence General 10` → 로그 확인
3. `Cheat_AddHero` (genetics §5.5 cheat) → 동작 확인
4. Output Log에서 `AFantasyManagerGameModeBase` / `AFantasyManagerPlayerController` 스폰 흔적 (기본 UE log) 확인

## 8. v2 확장 백로그

- **Enhanced Input** (C2): `SetupInputComponent` override + MappingContext add/remove
- **UI 진입점** (C2): HUD widget 생성, `BeginPlay`에서 로비 화면 widget push
- **PlayerState 분리** (v2): `APlayerState` 상속 클래스 + GameMode `PlayerStateClass` 지정
- **Online subsystem hook** (v2): `OnPostLogin` override → 백엔드 로그인 API call

## 9. Open Questions

(v1 시점에는 없음 — 단순 자리잡기. v2 hook 추가 시점에 결정 필요)

- v2 매치 흐름에서 **PlayerController persist across `OpenLevel`?** UE 디폴트는 World transition마다 spawn → 매치 진입/이탈 사이 상태 유지 X. `seamless travel`로 바꾸려면 GameMode에서 `bUseSeamlessTravel = true` 필요 (현재 미설정, 별도 결정)
- v2 PlayerState 분리 시점에 SaveGame 슬롯 책임이 PlayerInfoSubsystem ↔ PlayerState 사이 어떻게 나뉠지

## 10. 관련 ADR / 명세

- CLAUDE.md "Architecture Decisions" — Game Framework full split
- combat.md §2 — `AMatchGameMode` (PlayerControllerClass = AFantasyManagerPlayerController로 통일)
- combat.md §8.11 — `Cheat_AddRankPoint` (현재 dead, CheatClass 활성으로 콘솔 호출 가능)
- genetics.md cheat 명세 — `Cheat_AddHero` 등 (동일하게 CheatClass 통해 활성)

---

# v2 확장 여지 (백로그)

§8 참조. v2 진입 시점에 별도 spec 또는 combat.md §2 후속 개정에서 다룸.
