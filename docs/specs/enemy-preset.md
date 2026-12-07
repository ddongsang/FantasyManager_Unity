# 적 팀 preset (EnemyPreset) 구현 명세 — mini-spec

> ⚠️ **SUPERSEDED (2026-12-07, M6)** — CSV `EnemyPresetTable`은 폐지되고 덱 통째 스냅샷 `EnemyDeckTable.json`으로 대체됐다. 현행 규칙 = `map-terrain.md` §2.4·§8.2·§10. 아래 내용 중 거울 대체(`BuildMirrorFallback`, §0 안전망)만 그대로 유효하다. 이 문서는 기록용.

> **스테이지**: MVP (v1)
> **작성**: 2026-07-10 (스키마/선택방식/좌표 확정 + §9 사전검증 완료 2026-07-10)
> **파생 근거**: match-ui.md §12.13 (결정 2026-07-06) + §11 v2 백로그 + ADR 2026-07-09 "TeamB 배치". self-play TeamB의 "TeamA 로스터 복제(mirror)" 고정 라인을 **데이터 드리븐 preset**으로 대체.
> **관계**: v2 비동기 PvP 방어자 setup(`FDefenderSetup`)의 자연 선행 — 로더 출력을 `FDefenderSetup`으로 통일해 v2에서 로컬 csv → HTTP 응답 교체만으로 병합.

---

## 0. 목표 / 범위

### 목표 (v1 — 이번 사이클)
- 적 팀(TeamB)을 **csv preset**으로 정의: 구성(캐릭터 5칸) + **배치 좌표** + 역할(3축). **1행 = 1 preset**.
- 여러 preset 중 매치마다 **랜덤 선택**(`MatchSeed` 기반 → 결정성 보존).
- self-play mirror(`ConfirmFormationAndStart`의 TeamA 복제 루프) 대체 — **지정된 상대**와 붙는 감각.
- 로더 출력 = `FDefenderSetup` — v2 방어자 setup 경로와 **동일 타입**으로 forward-compatible.
- preset 테이블 비었거나 로드 실패 시 **기존 self-play 복제로 fallback** (안전망, 회귀 없음).

### 범위 외 (v2 이후 — §11 백로그)
- 적 **작전 슬롯**의 데이터화(Condition/Action preset) — v1은 클래스 Default 작전 유지.
- preset **선택 로직 고도화**(RankPoint 구간별 / 난이도 티어) — v1은 단순 랜덤.
- 팀 지침(`TeamInstructionPresetId`) 실동작 — v1 시뮬 영향 0 (필드만 예약).
- `FDefenderSetup` 백엔드 직렬화 / HTTP 수신 — v1은 로컬 csv.

### 비목표 (명시)
- TeamA(플레이어) 흐름은 **일절 변경 없음** — 이 작업은 TeamB 구성 경로만 건드린다.

---

## 1. 현황 / 대체 지점

### 현재 흐름 (self-play mirror)
```
UMatchSubsystem::Stub_RequestMatchmakingServer   (MyDeck/EnemyHeroes 빈 배열)
  → StartMatch → OpenLevel(Match_Default)
AMatchGameMode::BeginPlay → InitializeMatch       (FormationTacticSetup에서 정지)
  [사용자] 위젯 드래그로 TeamA 라인업 배치 → Ready
AMatchGameMode::ConfirmFormationAndStart          ← ★ 대체 지점
  MatchContext.TeamB.Heroes = TeamA.Heroes 복제   ← ★ 이 루프를 preset 로드로 교체
  SpawnHeroPawns()
    → SpawnTeamPawns(TeamB, RightCenter=(1000,0,100), Yaw=180)  ← Y축 직선 자동 배치
        → 각 Hero: ResolveSpawnClass → SpawnActor → bIsTeamA=false
          → InitializeForMatch → LoadDefaultTactics / LoadDefaultHeroRole (클래스 Default)
```

### 대체 후 흐름
```
AMatchGameMode::ConfirmFormationAndStart
  FDefenderSetup Preset = MatchSubsystem->LoadEnemyPreset(MatchSeed)   // 랜덤 선택
  if (Preset.Heroes.Num() > 0):
    TeamB.Heroes         = Preset.Heroes
    TeamB.StartPositions = Preset.StartPositions   // preset 좌표 (SpawnTeamPawns가 읽음)
    PendingEnemyRoles    = Preset.HeroRoles        // spawn 후 역할 오버라이드용
  else:
    (기존 self-play 복제 fallback — StartPositions 비움)
  SpawnHeroPawns()
    → SpawnTeamPawns: StartPositions 채워졌으면 그 좌표, 비었으면 기존 Y축 직선 자동
       → InitializeForMatch (클래스 Default 로드) → PendingEnemyRoles[i]로 HeroRole 오버라이드
```
> preset이 바꾸는 것: (1) 누가 나오나(Heroes) (2) 어디 서나(StartPositions) (3) 각자 역할(HeroRoles). 작전은 클래스 Default 유지.

---

## 2. 데이터 모델

### 2.1 `EnemyPresetTable.csv` 스키마 (신규)
`Content/Data/EnemyPresetTable.csv`. **1행 = 1 preset**. 5개 슬롯을 컬럼으로 전개 → 인원 초과 구조적 불가, PresetId 중복 실수 불가.

- **RowName(`---`)** = **PresetId 그 자체** (int32, combat.md §9 RowName int32 정책). 별도 PresetId 컬럼 없음.
- 슬롯 `k`(0~4)마다 6컬럼: `SlotK_CharId`, `SlotK_PosX`, `SlotK_PosY`, `SlotK_Position`, `SlotK_Target`, `SlotK_Reaction`.
- 총 컬럼 = RowName + 5×6 = **31**.

| 컬럼 | 타입 | 설명 |
|---|---|---|
| `SlotK_CharId` | int32 | `CharacterTable` 참조. **0이면 빈 슬롯**(그 자리 영웅 없음 → 5명 미만 preset) |
| `SlotK_PosX` | float | 배치 X (월드). 우측 배치구역(X 양수). Z는 로더가 100 고정 |
| `SlotK_PosY` | float | 배치 Y (월드) |
| `SlotK_Position` | **EPositionBehavior** (enum) | 역할 Position 축. csv 문자열(`HoldLine` 등) → DataTable import가 enum 자동 변환 |
| `SlotK_Target` | **ETargetPriority** (enum) | 역할 Target 축 |
| `SlotK_Reaction` | **EReactionPattern** (enum) | 역할 Reaction 축 |

> **역할은 enum 컬럼**(`FDefaultHeroRoleData` 선례 — Position/Target/Reaction 전부 enum). csv 값은 enum 이름 그대로: Position=`HoldLine`/`Retreat`/`Flank`/`None`, Target=`Nearest`/`LowestHP`/`HighestThreat`/`None`, Reaction=`Protector`/`Opportunist`/`Independent`/`Avenger`/`Assistant`/`None`. **채워진 슬롯은 좌표+역할 3축을 반드시 유효값으로 지정**. 빈 슬롯(CharId=0)은 좌표 0 + 역할 `None`(import 안전용, 로더가 어차피 skip).

**예시 데이터 (preset 2종)**
```csv
---,Slot0_CharId,Slot0_PosX,Slot0_PosY,Slot0_Position,Slot0_Target,Slot0_Reaction,Slot1_CharId,Slot1_PosX,Slot1_PosY,Slot1_Position,Slot1_Target,Slot1_Reaction,Slot2_CharId,Slot2_PosX,Slot2_PosY,Slot2_Position,Slot2_Target,Slot2_Reaction,Slot3_CharId,Slot3_PosX,Slot3_PosY,Slot3_Position,Slot3_Target,Slot3_Reaction,Slot4_CharId,Slot4_PosX,Slot4_PosY,Slot4_Position,Slot4_Target,Slot4_Reaction
1,1,1000,-400,HoldLine,Nearest,Protector,4,900,-200,Flank,LowestHP,Opportunist,3,1100,0,Retreat,HighestThreat,Avenger,2,900,200,Retreat,HighestThreat,Independent,5,1000,400,Retreat,LowestHP,Assistant
2,1,800,-150,HoldLine,Nearest,Protector,1,800,150,HoldLine,Nearest,Protector,2,1000,0,Flank,Nearest,Opportunist,3,1100,-300,Retreat,HighestThreat,Avenger,5,1100,300,Retreat,LowestHP,Assistant
```
> preset 1 = 5명(넓게 산개). preset 2 = 5명(전방 밀집 Warrior 2 + 중앙 Archer 1 + 후방 Mage·Healer) — 2026-11-18 3명→5명으로 확장. 3명일 때는 1라운드 전멸이 97%였는데 5명으로 늘리자 1%가 됨(시작 팀 상대 4,500판). 기본 전술(강행군·집중) 상대 승률은 23%로 어렵지만, 유격 전술로 바꾸면 약 50%까지 올라가는 "전술 대응형" 프리셋. 값은 잠정 — Play Mode 튜닝 대상.

### 2.2 `FDefenderSetup` 개정 (MatchTypes.h)
현재 `HeroRoleIds`(TArray<int32>)는 **역할 5종 시절 잔재**. 현행 3축 struct `FHeroRoleAssignment`로 정정:

```cpp
// 변경 전
UPROPERTY(...) TArray<int32> HeroRoleIds;   // Heroes와 1:1

// 변경 후
/** 영웅별 역할 3축. Heroes와 1:1. spawn 후 HeroRole 오버라이드에 사용 */
UPROPERTY(...) TArray<FHeroRoleAssignment> HeroRoles;
```
- **개정 안전 확인됨**(§9 grep): `FDefenderSetup.HeroRoleIds`는 **읽는 코드 없음**(선언만). `GetRoleForHero`가 쓰는 건 별개 필드 **`FTeamSnapshot.HeroRoleIds`**(MatchContext.h:42) — 이 작업은 **건드리지 않는다**.
- `StartPositions`(TArray<FVector>) — **v1 EnemyPreset부터 실사용**(preset 좌표). Heroes와 1:1. v2 방어자 좌표와 동일 필드 → 병합 시 채우는 코드 재사용.
- `TeamInstructionPresetId`(int32) — **유지**(v2 예약, v1 미사용).

**`FHeroRoleAssignment` 헤더 이동 (권장)**: 현재 `Hero/HeroPawn.h:31`에 정의 → 무거운 pawn 헤더. **가벼운 헤더 `Combat/HeroRoleAssignment.h`로 추출**(`Combat/CombatEnums.h`만 의존). `HeroPawn.h`는 그 헤더 include로 교체, `MatchTypes.h`도 include.
- 순환 안전 확인됨: `HeroPawn.h`는 `FMatchContext`를 **전방선언만**(MatchContext/MatchTypes를 include 안 함) → `MatchTypes.h → HeroRoleAssignment.h` 단방향, 순환 없음.
- (추출이 부담이면 `MatchTypes.h`가 `HeroPawn.h` 직접 include도 컴파일은 됨 — 단 무거워 비권장.)

---

## 3. 로더 설계

### 3.1 위치 / 시그니처
`UMatchSubsystem::LoadEnemyPreset(int32 MatchSeed) → FDefenderSetup`
- 기존 orphan `GenerateDummyHeroes_FromCharacterTable`(2026-07-06 NOTE)을 **대체·제거**. UHeroInfo 생성 패턴 재사용.

### 3.2 절차
1. `UGameDataSubsystem` 조회 → `EnemyPresetTable` 접근. 없거나 행 0개면 empty `FDefenderSetup` 반환(→ 호출부 fallback).
2. **랜덤 preset 선택**: 테이블의 모든 RowName(PresetId) 수집 → 정렬(결정성) → `index = FMath::Abs(MatchSeed) % Count` → 해당 행 선택.
   - `MatchSeed` 기반이라 같은 시드면 같은 preset — v2 서버 재시뮬 시 동일 상대 재현.
   - `FMath::Abs`: 현재 시드원 `FMath::Rand()`는 항상 비음수라 무영향이나, 필드가 v2 "서버 발급 hash"로 문서화돼 있어 음수 시드 시 `%`의 음수 결과(배열 OOB) 방어 (구현 반영, 2026-07-10).
3. 선택된 행(`FEnemyPresetData`)의 슬롯 0~4 순회 (유효 슬롯만 push → Heroes/StartPositions/HeroRoles 인덱스 1:1):
   - `CharId == 0` → 빈 슬롯, **skip**.
   - `CharId != 0`:
     - `NewObject<UHeroInfo>(this)` → `Genetic.CharacterId = CharId`, `HeroId = FGuid::NewGuid()` → `Heroes.Add`.
     - `StartPositions.Add(FVector(PosX, PosY, 100))` — Z 지면 고정.
     - `HeroRoles.Add(FHeroRoleAssignment{ Position, Target, Reaction })` — **enum 직접 조립, 파서 불필요**(§3.4).
   - CharId 유효성: `CharacterTable`에 없으면 Warning 후 skip(spawn 단계 `ResolveSpawnClass` fallback와 이중 방어).
4. `FDefenderSetup{ Heroes, StartPositions, HeroRoles }` 반환 (`PlayerId` 빈 Guid).

### 3.3 `FEnemyPresetData` USTRUCT (신규, Data 도메인)
`Source/.../Public/Data/EnemyPresetData.h` — csv 컬럼 1:1 **flat 30필드**(UE DataTable csv import 안정성 우선, 중첩 struct 배열 회피). `Combat/CombatEnums.h` include(enum).
```cpp
USTRUCT(BlueprintType)
struct FEnemyPresetData : public FTableRowBase
{
    GENERATED_BODY()
    UPROPERTY(EditAnywhere, Category="EnemyPreset") int32 Slot0_CharId = 0;
    UPROPERTY(EditAnywhere, Category="EnemyPreset") float Slot0_PosX = 0.0f;
    UPROPERTY(EditAnywhere, Category="EnemyPreset") float Slot0_PosY = 0.0f;
    UPROPERTY(EditAnywhere, Category="EnemyPreset") EPositionBehavior Slot0_Position = EPositionBehavior::None;
    UPROPERTY(EditAnywhere, Category="EnemyPreset") ETargetPriority   Slot0_Target   = ETargetPriority::None;
    UPROPERTY(EditAnywhere, Category="EnemyPreset") EReactionPattern  Slot0_Reaction = EReactionPattern::None;
    // Slot1 ~ Slot4 동일 6필드 반복
};
```
`UGameDataSubsystem`에 DataTable 등록(기존 11개 테이블 등록부에 1줄 추가).

### 3.4 역할 값 처리 — 파서 불필요
`FEnemyPresetData`의 Position/Target/Reaction을 **enum 타입으로 선언**하면 csv 문자열(`HoldLine`)을 **DataTable import가 enum으로 자동 변환**(`FDefaultHeroRoleData` 선례, `LoadDefaultHeroRole`이 이미 `RoleRow->Position` enum 직접 사용). 로더는 값 3개를 `FHeroRoleAssignment`에 담기만 함. **런타임 문자열 파서 신규 작성 금지.**

---

## 4. 통합 지점

### 4.1 `AMatchGameMode::ConfirmFormationAndStart` (§1 대체)
- TeamA 복제 루프(806~812)를 다음으로 교체:
  ```cpp
  FDefenderSetup Setup = MatchSubsystem->LoadEnemyPreset(MatchContext.MatchSeed);
  if (Setup.Heroes.Num() > 0) {
      MatchContext.TeamB.Heroes         = Setup.Heroes;
      MatchContext.TeamB.StartPositions = Setup.StartPositions;  // preset 좌표
      PendingEnemyRoles                 = Setup.HeroRoles;       // 신규 멤버 TArray<FHeroRoleAssignment>, Heroes와 1:1
  } else {
      // fallback: 기존 self-play 복제 (경고 로그). StartPositions 비움 → 자동 배치
      for (Hero : TeamA.Heroes) TeamB.Heroes.Add(Hero);
      PendingEnemyRoles.Reset();
  }
  ```
- `MatchSubsystem` 접근: GameInstance → `UMatchSubsystem`(기존 참조 패턴).
- `MatchContext.MatchSeed`: `FMatchStartParams.MatchSeed` → `StartMatch`에서 `CurrentMatch.MatchSeed`에 이미 저장됨(확인됨).

### 4.2 `AMatchGameMode::SpawnTeamPawns` — 좌표 분기 (변경 있음)
- 현재 SpawnTeamPawns는 매 i마다 `Pos = ZoneCenter + Y축 직선` 계산 후 `Team.StartPositions.Add(Pos)`로 **쓰기**만 함(299, 326).
- 변경: **`Team.StartPositions`가 이미 채워져 있으면(preset 경로, Num==Heroes.Num) 그 좌표를 읽어 쓰고, 비어 있으면(fallback/TeamA) 기존 Y축 직선 계산 후 Add**.
  ```cpp
  const bool bHasPreset = (Team.StartPositions.Num() == Team.Heroes.Num());
  // 루프 안:
  const FVector Pos = bHasPreset
      ? Team.StartPositions[i]
      : ZoneCenter + FVector(0, (i - N*0.5f)*200, 0);
  // ... SpawnActor(Pos) ...
  if (!bHasPreset) { Team.StartPositions.Add(Pos); }   // 자동 경로만 기록
  ```
- fallback(self-play)·TeamA(`SpawnSingleHeroAtSlot`) 경로는 StartPositions 안 채워짐 → 기존 자동 배치 그대로. **회귀 0**.

### 4.3 역할 오버라이드 적용
- `SpawnTeamPawns` 루프 내에서 `InitializeForMatch`(클래스 Default 로드) **직후**, `PendingEnemyRoles.IsValidIndex(i)`면 `Pawn->HeroRole = PendingEnemyRoles[i]`로 덮어씀.
- `Pawn->HeroRole`은 `FHeroRoleAssignment` 타입(HeroPawn.h:196) — 시뮬(`FHeroRoleEvaluator`)이 참조하는 실제 역할 소스. 오버라이드가 정확히 반영됨.
- SpawnTeamPawns가 TeamA/TeamB 공용이지만 TeamA는 이 경로 미사용(`SpawnSingleHeroAtSlot`) + `PendingEnemyRoles` 비어 있음 → 방어적 인덱스 체크로 충분.
- 작전(TacticSlots)은 오버라이드 안 함 → 클래스 Default 유지(v1).

---

## 5. 라이프사이클 다이어그램

```
[csv 로드] 에디터/게임 시작: EnemyPresetTable → UGameDataSubsystem (기존 테이블과 동일 타이밍)

[매치 준비] ConfirmFormationAndStart 시점(1회):
    LoadEnemyPreset(MatchSeed)
      → preset 랜덤 선택 (MatchSeed 결정적)
      → UHeroInfo N개 생성 (outer=UMatchSubsystem)
        └ 소유: MatchContext.TeamB.Heroes (TObjectPtr) → GC 안전
           (확인됨: MatchGameMode.h:278 `UPROPERTY() FMatchContext MatchContext` → GC 추적)
      → TeamB.StartPositions (preset 좌표) + PendingEnemyRoles (AMatchGameMode 멤버, TArray<FHeroRoleAssignment>)

[spawn] SpawnTeamPawns → 좌표=StartPositions[i] → InitializeForMatch → HeroRole 오버라이드

[매치 종료] EndMatch → TeamB TearDown:
    Pawn 파괴. UHeroInfo/StartPositions/PendingEnemyRoles는 다음 매치 진입 시 새로 생성 → 자연 GC
```
> **World 경계**: preset 로드는 Match World 내부(ConfirmFormationAndStart)에서만 — OpenLevel 이전 GameInstance 보관 불필요. self-play와 동일하게 매치 World 안에서 완결.

---

## 6. 이벤트 / 델리게이트 인벤토리
- **신규 델리게이트 없음.** `LoadEnemyPreset`은 동기 함수(로컬 csv, 즉시 반환).
- v2 HTTP 전환 시에만 비동기 콜백 필요 → 그때 `OnDefenderSetupFetched` 델리게이트 도입(§11). v1은 함수 반환값으로 충분.
- 기존 `OnMatchFound`/`OnMatchEnded` 흐름 **불변**.

---

## 7. 통신 패턴
```
EnemyPresetTable.csv
   │ (에디터 import → uasset, enum 컬럼 자동 변환)
   ▼
UGameDataSubsystem (DataTable 보관)
   │ ForEachRow / GetRowByName<FEnemyPresetData>
   ▼
UMatchSubsystem::LoadEnemyPreset(MatchSeed) ──returns──►  FDefenderSetup
   │                                              (Heroes / StartPositions / HeroRoles)
   ▼ (직접 호출, 동기)
AMatchGameMode::ConfirmFormationAndStart
   │  TeamB.Heroes ← Setup.Heroes
   │  TeamB.StartPositions ← Setup.StartPositions
   │  PendingEnemyRoles ← Setup.HeroRoles
   ▼
SpawnTeamPawns (좌표=StartPositions) → InitializeForMatch → (HeroRole 오버라이드)
```
- **crossing 없음**: 전부 Match World 내부, 동일 프레임. GameInstance/URL 파라미터 불필요.
- **결정성**: preset 선택이 `MatchSeed` 기반 → v2 서버 재시뮬에서 동일 시드 → 동일 상대. `FMath::Rand` 미사용(ADR 2026-05-27 정신 준수).
- v2 병합점: `LoadEnemyPreset` 반환 타입이 이미 `FDefenderSetup`(Heroes+StartPositions+HeroRoles 다 채움) → HTTP 버전(`Stub_FetchDefenderSetup` 대체)과 **같은 소비 코드** 재사용.

---

## 8. Mental Simulation

**시나리오: 로비에서 매치 시작 → 랜덤 지정 상대와 대결**
1. 로비 "매치 시작"(AsyncPvP) → `Stub_RequestMatchmakingServer`(EnemyHeroes 빈 배열 — preset은 게임모드 단계 로드, MatchSeed 여기서 발급) → OpenLevel(Match).
2. FormationTacticSetup 정지 → 사용자가 TeamA 3명 배치 → Ready.
3. `ConfirmFormationAndStart`: `LoadEnemyPreset(MatchSeed)`.
   - EnemyPresetTable 2행 → `MatchSeed % 2`로 preset 선택(예: preset 1) → UHeroInfo 5개 + StartPositions 5개 + HeroRoles 5개.
4. TeamB(5) ≠ TeamA(3) — **비대칭 편성 정상**. preset이 5 vs 3 만듦.
5. SpawnTeamPawns: `StartPositions.Num()==5==Heroes.Num()` → preset 좌표로 spawn(산개 진형) → InitializeForMatch(클래스 Default) → PendingEnemyRoles로 역할 오버라이드.
6. 시뮬 진행 → TeamB가 preset 좌표·역할대로 행동 → 결과 정산.

**"wait, 어떻게?" 체크**
- Q: 테이블 비었으면? → empty 반환 → fallback 복제 → StartPositions 비어 자동 배치 → **기존 동작 그대로**(회귀 0). ✅
- Q: TeamA 3 vs TeamB 5 → 정규화 분모(§5/§8) 깨지나? → 분모 `MaxPossibleScore = Σ TeamA MaxHP`(TeamA 기준) → TeamB 인원 무관. ✅
- Q: preset 3명(CharId 0 2개)이면? → 로더 skip → Heroes/StartPositions/HeroRoles 각 3개 1:1 → SpawnTeamPawns `Num==3` 분기 정상. ✅
- Q: preset 좌표가 배치구역 밖이면? → **검증 생략(디자이너 책임)** — clamp 안 함. 신뢰 데이터. [결정 §10] ✅
- Q: 역할 enum 오타(csv)면? → **import 단계에서 잡힘**(잘못된 enum명 = import 경고, 런타임 파서 없음). 최악 `None` → pawn 클래스 Default 유지. ✅
- Q: UHeroInfo GC? → **확인됨**: MatchContext UPROPERTY → 안전. ✅
- Q: 같은 시드 두 번이면 같은 상대? → `MatchSeed % Count` 결정적 → 그렇다. v2 재시뮬 정합. ✅

---

## 9. 파일 / 변경 목록

### 신규
- `Content/Data/EnemyPresetTable.csv` — preset 데이터 (사용자 에디터 import)
- `Source/.../Public/Data/EnemyPresetData.h` — `FEnemyPresetData` USTRUCT (flat 30필드, enum 역할)
- `Source/.../Public/Combat/HeroRoleAssignment.h` — `FHeroRoleAssignment` 추출(§2.2). HeroPawn.h에서 이동
- `docs/specs/enemy-preset.md` — 본 문서

### 수정 (C++)
- `Hero/HeroPawn.h` — `FHeroRoleAssignment` struct 제거 + `#include "Combat/HeroRoleAssignment.h"` (정의 이동)
- `MatchTypes.h` — `FDefenderSetup.HeroRoleIds`(int32) → `HeroRoles`(FHeroRoleAssignment) + `HeroRoleAssignment.h` include. `StartPositions` v1 실사용
- `MatchSubsystem.h/.cpp` — `LoadEnemyPreset(MatchSeed)` 신규 (orphan `GenerateDummyHeroes_FromCharacterTable` 대체·제거)
- `MatchGameMode.h/.cpp` — `ConfirmFormationAndStart` 대체 + `PendingEnemyRoles`(TArray<FHeroRoleAssignment>) 멤버 + `SpawnTeamPawns` 좌표 분기(§4.2) + 역할 오버라이드(§4.3)
- `GameDataSubsystem.h/.cpp` — `EnemyPresetTable` DataTable 등록 + `FEnemyPresetData` include

### §9 사전 검증 결과 (2026-07-10, 완료)
- ✅ `MatchContext`는 `AMatchGameMode`에서 `UPROPERTY()` (MatchGameMode.h:278) — GC 안전
- ✅ `FHeroRoleAssignment` 정의 = HeroPawn.h:31. HeroPawn.h는 MatchContext/MatchTypes를 include 안 함(전방선언) → 추출 후 순환 없음
- ✅ `FDefenderSetup.HeroRoleIds` 읽는 코드 없음 → 개정 안전. `FTeamSnapshot.HeroRoleIds`(별개, GetRoleForHero 사용)는 미변경
- ✅ 역할 파서 불필요 — `FDefaultHeroRoleData`가 enum 저장, DataTable import 자동 변환
- (reviewer 재확인 권장: `HeroPawn.h` struct 이동 후 기존 include처 컴파일, `PendingEnemyRoles` 헤더 가시성)

---

## 10. Open Questions — **전부 해소**

- ✅ **스키마** — 1행=1preset, 5칸 flat, RowName=PresetId. 인원초과 구조적 불가.
- ✅ **preset 선택** — 랜덤(`MatchSeed % Count`, 결정성 보존).
- ✅ **인원 5 미만** — CharId=0 빈 슬롯 허용. 초과는 구조상 불가.
- ✅ **좌표 지정** — preset이 각 칸 PosX/PosY 지정(진형 다양화). `SpawnTeamPawns` 좌표 분기. Z=100.
- ✅ **좌표 검증** — 생략(디자이너 책임).
- ✅ **역할** — enum 컬럼, 항상 유효값 지정. csv 오타는 import 단계 검출(런타임 파서 없음).
- ✅ **작전 오버라이드** — v1 클래스 Default. preset 작전화는 v2.
- ✅ **`FDefenderSetup` 개정** — `HeroRoles`(3축) + `StartPositions` v1 실사용. `HeroRoleIds` 제거 안전 확인.
- ✅ **`FHeroRoleAssignment` include** — `Combat/HeroRoleAssignment.h`로 추출, 순환 없음 확인.

---

## 11. v2 확장 여지 (백로그)

- **preset 선택 로직** (v2) — RankPoint 구간별 / 난이도 티어 / 가중 풀. `LoadEnemyPreset` 앞단에 선택기.
- **작전 슬롯 preset화** (v2) — `EnemyPresetTacticTable`(PresetId×SlotIndex×Condition/Action). 적 팀 세밀 전술 색깔.
- **`FDefenderSetup` HTTP 전환** (v2) — `Stub_FetchDefenderSetup` → 실제 백엔드 GET. `LoadEnemyPreset`과 소비 코드 통합 — 이 mini-spec이 그 소비 경로(Heroes+StartPositions+HeroRoles)를 미리 깐다.
- **팀 지침 실동작** (v2) — `TeamInstructionPresetId` 시뮬 반영 (design §7 팀지침 재디자인과 연동).
- **방어자 실 데이터** (v2) — 실제 플레이어가 저장한 방어 라인업을 preset처럼 소비 (비동기 PvP 본체).

---

## 12. 관련 문서
- `docs/specs/match-ui.md` §11 v2 백로그 / §12.13 (결정 2026-07-06) / §13 (C)
- `docs/specs/combat.md` §9 (csv 컨벤션 / RowName int32) / §2 (매치 흐름) / §6 (역할 3축)
- `docs/decisions.md` ADR 2026-07-09 "TeamB 배치" / 2026-07-06 "self-play TeamB 전술"
- `Source/.../Match/MatchTypes.h` `FDefenderSetup` / `Match/MatchGameMode.cpp` `ConfirmFormationAndStart`·`SpawnTeamPawns` / `Hero/HeroPawn.h` `FHeroRoleAssignment`
