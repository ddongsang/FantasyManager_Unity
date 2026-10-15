# 매치 UI 디자인

> 작성: 2026-06-30 (초안)
> 의존: `docs/design/02-systems/combat.md` (자동전투 본체 디자인) — 매치 상태 머신 / 자동전투 / 작전 시스템 / 영웅 역할 / 클래스 등
> 분리 이유: combat.md = 자동전투 본질 디자인, match-ui.md = UI 표현/UX 디자인

## 0. 개요 / 목표

매치 사이클의 4 화면 (FormationTacticSetup / RoundInProgress / TacticEdit / MatchEnd)이 사용자에게 어떻게 표현되고 작동하는지 박음. combat.md의 매치 상태 머신 (`EMatchState`)의 각 단계에 1:1 대응.

게임 정체성과의 연결:
- **자동전투 매니저 게임** — 사용자는 입력으로 캐릭터 조작 X. 배치 + 작전 + 관전이 핵심
- **3계층 의사결정** (combat.md) — 영웅 작전 / 영웅 역할 / 팀 지침. 매치 UI는 이 3계층을 UX로 표현
- **누적 HP 승부** — RoundInProgress 화면은 양 팀 누적 HP 진행을 시각화 (실시간 점수표)
- **사용자 머리 쓰는 게임** — Football Manager 영감. 결정의 무게 = 매치 전 작전 짜기, 매치 중 관전 + 라운드 사이 조정

## 1. 매치 사이클 4 화면

```
┌─────────────────────────────────────────────────────────────────┐
│  매치 진입 (UMatchSubsystem::RequestMatchmaking)                  │
│  → OpenLevel(Match_Default) → AMatchGameMode spawn                │
└─────────────────────────────────────────────────────────────────┘
              ↓
[Banpick (동기 PvP만, v1엔 stub)]  또는  [DefenderSetupReveal (비동기, v1엔 stub)]
              ↓
┌──────────────────────────────────┐
│  Screen 1: FormationTacticSetup   │   ← 매치 시작 시 작전 준비
│  - 영웅 배치 (드래그 자유)         │
│  - 작전 슬롯 8개 편집             │
│  - 영웅 역할 3축                  │
│  - 팀 지침 (v1 단계 결정)         │
│  - Ready button                  │
└──────────────────────────────────┘
              ↓
┌──────────────────────────────────┐
│  Screen 2: RoundInProgress        │   ← 자동전투 관전
│  - 양 팀 누적 HP bar              │
│  - 라운드 시간 카운트다운         │
│  - 영웅 head HP (각 영웅 위)      │
│  - 배속 토글 (비동기만)           │
└──────────────────────────────────┘
              ↓
┌──────────────────────────────────┐
│  Screen 3: TacticEdit             │   ← 라운드 사이 30초
│  - 작전 슬롯 편집 (재사용)        │
│  - 영웅 역할 변경                 │
│  - 30초 카운트다운                │
│  - Ready button (조기 종료)       │
└──────────────────────────────────┘
              ↓ (라운드 N회 반복)
┌──────────────────────────────────┐
│  Screen 4: MatchEnd               │   ← 매치 종료
│  - 결과 (승/패/무)                │
│  - 보상 (Gold/Essence)            │
│  - RankPoint 변화                 │
│  - 로비 복귀 button               │
└──────────────────────────────────┘
              ↓
              로비 화면 (OpenLevel(Lobby_Default))
```

## 2. Screen 1 — FormationTacticSetup

### 2.1 목적
매치 시작 시 사용자가 영웅 5명의 **배치 + 작전 + 역할 + 팀 지침**을 결정. 매치의 핵심 결정 단계 — Football Manager의 "라인업 + 전술 설정"에 해당.

### 2.2 와이어프레임 (잠정)
```
┌──────────────────────────────────────────────────────────────┐
│ [Header] Match Setup | 시간 제한 없음 (v1) / X초 (v2 동기 PvP) │
├──────────────────────────────────────────────────────────────┤
│                                                              │
│  [Battlefield View — 쿼터뷰, Match_Default 안]               │
│  ┌──────────────────────────────────────────┐                │
│  │  [Team A 배치 구역, 잠정 직사각형 1/3]   │  ← 드래그 영역  │
│  │   영웅1  영웅2  영웅3  영웅4  영웅5       │                │
│  │   (선택한 5명만 표시. 비어있는 슬롯은 빈 자리)             │
│  └──────────────────────────────────────────┘                │
│                                                              │
│ ┌─[Hero Detail Panel - 선택된 영웅]──────────┐                │
│ │ Name: 오크 전사 그라르 | Class: Warrior     │                │
│ │ HP 300 / Atk 50 / Def 5                    │                │
│ │ ─────────────────────                       │                │
│ │ [Role 3축 편집]                            │                │
│ │   Position: [Dropdown ▾] HoldLine          │                │
│ │   Target:   [Dropdown ▾] Nearest           │                │
│ │   Reaction: [Dropdown ▾] Independent       │                │
│ │ ─────────────────────                       │                │
│ │ [Tactic Slots 8개 - dropdown + ▲▼]         │                │
│ │   #1 Slot: [Condition ▾] [Action ▾] ▲▼     │                │
│ │   #2 Slot: [Condition ▾] [Action ▾] ▲▼     │                │
│ │   ...                                       │                │
│ │   #8 Slot: [Condition ▾] [Action ▾] ▲▼     │                │
│ └────────────────────────────────────────────┘                │
│                                                              │
│ ┌─[Team Instructions]─────────────────────────┐               │
│ │ Stance: [Dropdown ▾] Balanced               │               │
│ │ Line:   [Dropdown ▾] MidLine                │               │
│ │ Pressing:[Dropdown ▾] Standard              │               │
│ │ Tempo:  [Dropdown ▾] Standard               │               │
│ └────────────────────────────────────────────┘                │
│                                                              │
│ ┌─[Owned Hero List — horizontal scroll]──────────────┐        │
│ │ [H1] [H2] [H3] [H4] [H5] [H6] [H7] [H8] ...        │        │
│ │  ↑ 보유 영웅 모두 표시. 드래그해서 Battlefield      │        │
│ │    View 슬롯으로. 슬롯 채우면 5명 라인업 완성       │        │
│ │  ↑ Battlefield View에서 이 list로 드래그 = 제외     │        │
│ └────────────────────────────────────────────────────┘        │
│                                                              │
│                       [Ready Button] (5명 채워야 활성) →     │
└──────────────────────────────────────────────────────────────┘
```

### 2.3 디자인 결정 사항

**[✅ 결정 박힘]**:
- **영웅 배치 = 드래그 자유 배치** (사용자 결정 2026-06-26). v1에 도입. combat.md §3.1 "그리드 폐기 + 거리 기반" 일관
- **작전 슬롯 편집 = 8 slot 유지 + dropdown + ▲▼ 우선순위 변경** (사용자 결정 2026-06-30). 각 slot = (Condition dropdown, Action dropdown) + 위/아래 화살표 버튼으로 우선순위 변경. 드래그앤드롭 X (모바일 친화 + UMG 단순)
- **영웅 역할 3축 노출 = dropdown 3개** (사용자 결정 2026-06-30). Position / Target / Reaction 각각 dropdown
- **팀 지침 v1 노출 = 편집 가능 dropdown 자리만** (사용자 결정 2026-06-30). 4 카테고리 각각 dropdown 자리만 박음. **카테고리 내용 / 선택지 본격 디자인은 v2 사이클** — combat.md §7 갱신 또는 별도 design 문서 (예: `team-instructions.md`)에서 본격 박음. v1엔 UI 자리 + 잠정값 (예: "Aggressive / Defensive / Balanced" 추상값) 정도. **현재 잠정값 (Stance / Line / Pressing / Tempo)은 Football Manager 영감 — 우리 게임 정체성 맞춰 v2에 재디자인 필요**
- **Battlefield View 카메라 = Match_Default 안에서만 쿼터뷰** (사용자 결정 2026-06-30). Lobby_Default는 UI 위주 (환경 자산 없음 — 검은 화면 + UI만). 사용자가 매치 진입 button click → OpenLevel(Match_Default) → 쿼터뷰 자동
- **HUD 클래스 분리 = AMatchHUD + ALobbyHUD** (사용자 결정 2026-06-30):
  - **`ALobbyHUD`** (기존 `AFantasyManagerHUD` rename) — 로비 전용. WBP_HUDLayout_Lobby 사용 (PlayerInfo + MainStack)
  - **`AMatchHUD`** 신규 — 매치 전용. WBP_HUDLayout_Match 사용 (MainStack만). 매치 사이클 4 화면 (FormationTacticSetup / RoundInProgress / TacticEdit / MatchEnd) 모두 처리. Stack에 widget push/pop
  - AFantasyManagerGameModeBase HUDClass = ALobbyHUD / AMatchGameMode HUDClass = AMatchHUD
- **영웅 자산 위치 = AHeroPawn Blueprint child 5종 + SpawnClass** (사용자 결정 2026-06-30):
  - BP_HeroPawn_Dragon / Vegibi / Magictree / Snake / Momo 5종 (UE Editor 작업)
  - 각 BP에 Mesh + DeathAnim (향후 IdleAnim / AttackAnim 추가) 박힘
  - **CharacterTable.csv MeshPath / MeshScale 컬럼 제거** — BP 권위
  - CharacterTable.csv `SpawnClass` 컬럼 신규 (TSubclassOf<AHeroPawn>)
  - AMatchGameMode::SpawnTeamPawns가 `CharacterData.SpawnClass.LoadSynchronous()` 사용
- **영웅 선택 (라인업) UI = 보유 영웅 모두 horizontal list + 5명 드래그 선택** (사용자 결정 2026-06-30):
  - 하단 horizontal list에 컬렉션의 모든 영웅 표시 (`UHeroCollectionSubsystem::GetAllHeroes()`)
  - 사용자가 영웅을 Battlefield View 슬롯으로 드래그 → 라인업 추가
  - 반대 방향 드래그 = 라인업에서 제외 (list로 복귀)
  - 5명 채워져야 Ready 활성화
  - **덱빌딩 시스템과 별개** — 덱빌딩 = 사전 라인업 프리셋 저장/관리 (별도, v1 후반/v2)

**[✅ 결정 박힘 — 2026-06-30 추가]**:
- **시간 제한**:
  - **v1 비동기 PvP = 무제한** (사용자 결정)
  - **v2 동기 PvP = 60초 + 상대방 전술 표시** (사용자 결정). 60초 동안 사용자가 자기 전술 편집 + 상대 전술 (영웅 5명 라인업 / 역할 3축 / 팀 지침 + 영웅 작전 슬롯 일부 또는 전체 표시) split-view로 볼 수 있어야 함. 본격 디자인은 v2 사이클
- **영웅 작전 dropdown 데이터 소스 = ConditionTable + ActionTable csv 그대로 모두 노출** (사용자 결정 2026-06-30). 클래스별 / 영웅 stat별 필터링 없음. csv에 박힌 모든 Condition/Action 표시. 사용자 책임으로 무의미 조합 (예: Healer에 공격 action) 회피

**[잠정 — Open Question]**:
- **horizontal list 정렬 / 필터** — v1엔 단순 순서. v2엔 클래스별 그룹 / 등급 정렬 / 검색
- **보유 영웅 < 5명** — 컬렉션이 4명 이하인 경우 Ready 불가. UI에 경고 메시지? 또는 stub (현재 self-play stub은 `GenerateDummyHeroes_FromCharacterTable` fallback)

### 2.4 상호작용 흐름
1. 매치 진입 → FormationTacticSetup 화면 표시
2. **하단 horizontal list**에 보유 영웅 모두 표시. Battlefield View 슬롯 5개 비어있음
3. 사용자가 list의 영웅을 슬롯으로 드래그 → 라인업 1명 추가. list에서 그 영웅은 disabled (또는 visual cue)
4. 5명 채워질 때까지 반복. Ready button은 5명 미만이면 비활성
5. (선택) 영웅 클릭 → Hero Detail Panel 표시 (역할 3축 + 작전 슬롯 8개). 작전 / 역할 편집
6. (선택) 팀 지침 4 카테고리 편집
7. (선택) Battlefield View에서 영웅 위치 드래그 조정 (자유 배치)
8. Ready button → RoundInProgress 진입

### 2.5 v1 단계 한정 (구현 우선순위)
- (A) 자리잡기 — Hero Detail Panel 없음, horizontal list 없음 (self-play stub 그대로 자동 5명). FormationTacticSetup UI 자체 stub
- (B) 본격 — Hero Detail Panel + 작전 슬롯 ▲▼ + 역할 3축 + 팀 지침 dropdown + **horizontal list (영웅 드래그 선택)**
- (C) 완결 — 드래그 배치 (Battlefield View)

## 3. Screen 2 — RoundInProgress

### 3.1 목적
사용자가 자동전투를 관전. 매치 흐름 + 양 팀 누적 HP 진행을 실시간 시각화. 사용자 입력은 배속 토글만 (비동기 PvP).

### 3.2 와이어프레임 (잠정)
```
┌──────────────────────────────────────────────────────────────┐
│ [Header]                                                     │
│ ┌──────────────┬─────────────────┬──────────────┐            │
│ │ Team A HP    │ Round 1/3       │ Team B HP    │            │
│ │ ████████ 850 │ Time: 47s       │ ████   420   │            │
│ │              │ [Speed: 1x ▾]   │              │            │
│ └──────────────┴─────────────────┴──────────────┘            │
│                                                              │
│  [Battlefield View — 자동전투 진행]                          │
│  ┌──────────────────────────────────────────┐                │
│  │  영웅1 (HP) ────→ ▽                       │                │
│  │     HP 80/100                              │                │
│  │                                            │                │
│  │  영웅2 (HP) ←──── △                       │                │
│  │     HP 45/120                              │                │
│  │   ...                                      │                │
│  └──────────────────────────────────────────┘                │
│                                                              │
│  [v2: 영웅 사망 알림 / 도트 데미지 popup]                    │
└──────────────────────────────────────────────────────────────┘
```

### 3.3 디자인 결정 사항

**[✅ 결정 박힘]**:
- **누적 HP bar layout = 상단 가로 bar** (TeamA 좌 / Round info 중앙 / TeamB 우). Football Manager 스코어보드 패턴
- **영웅 head HP 표시 = World Space Widget** (3D attach, 카메라 angle 자동 추적). UE 표준 패턴, Screen-projected보다 정도. v1엔 단순 HP bar + 숫자 (Name 표시 후순위)
- **배속 토글 = 우상단 button** (1x → 2x → 4x → 1x 순환). 비동기 PvP만, 동기 PvP에선 disabled
- **사망 영웅 표시 = Death Animation 재생 후 그대로 둠** (사용자 결정 2026-06-30). combat.md §3.11의 SetHidden 패턴 변경 필요. 5종 캐릭터 모두 Death Anim 자산 보유 (Phase 1 검증 2026-06-30):
  - Dragon: `Content/Characters/Dragon/Animation/SceneImport_dragon_die.uasset`
  - Vegibi: `Content/Characters/Vegibi/Animation/SceneImport_Vegebi_Die.uasset`
  - Magictree: `Content/Characters/Magictree/Animation/SceneImport_Magictree_Die.uasset`
  - Snake: `Content/Characters/Snake/Animation/SceneImport_Snake_Die.uasset`
  - momo: `Content/Characters/MoMo/Animation/SceneImport_momo_Die.uasset`
  - → 회색+tilt fallback 불필요. AnimSequence 직접 재생
- **카메라 조작 = v1엔 fixed 쿼터뷰** (Match_Default 안에서만). v2에 줌/회전 검토

**[디자인 결정 사항]**:
- **라운드 카운트다운 = 60초 → 0** — combat.md 잠정값. 마지막 5초 빨간색 깜박임 (긴장감)
- **누적 HP bar = 양 팀 모든 영웅 HP 합** — combat.md §5.1 누적 HP 승부 패턴. 매 시뮬 틱 갱신 (30Hz라 부드러움)

### 3.4 상호작용 흐름
1. 진입 시 자동전투 시작 (combat.md §3 시뮬)
2. 사용자 관전 — UI 입력은 배속 토글만 (비동기)
3. 라운드 종료 조건 (60초 또는 한 쪽 전멸) — TacticEdit 진입 또는 매치 종료
4. cheat 콘솔로 강제 종료 가능 (이미)

### 3.5 v1 단계 한정 (구현 우선순위 — A 자리잡기 최우선)
- (A) 자리잡기 ★ — 누적 HP bar / 라운드 시간 / 영웅 head HP / 배속 토글 stub
- (B) 본격 — 영웅 head HP 본격 (Name + 시각 디자인), 사망 표시 시각화
- (C) 완결 — 도트 데미지 popup, 영웅 사망 알림

## 4. Screen 3 — TacticEdit

### 4.1 목적
라운드 사이 30초 동안 사용자가 작전을 수정. FormationTacticSetup의 부분 (배치 X, 작전 + 역할 + 팀 지침만) 재사용.

### 4.2 와이어프레임 (잠정)
```
┌──────────────────────────────────────────────────────────────┐
│ [Header] Round 1 종료 → Tactic Edit | Time: 28s              │
├──────────────────────────────────────────────────────────────┤
│                                                              │
│  [FormationTacticSetup 재사용 — Hero Detail + Team Instr]    │
│  (배치 영역 비활성화 — 라운드 사이엔 영웅 위치 고정)         │
│                                                              │
│                              [Ready Button] → 조기 종료      │
└──────────────────────────────────────────────────────────────┘
```

### 4.3 디자인 결정 사항

**[✅ 결정 박힘]** (combat.md):
- **시간 제한 = 30초** (잠정, ConstantTable `Match_TacticEdit_Seconds`)
- **배치 변경 불가** (라운드 사이 영웅 이동 X, combat.md §4.2)
- **장비 변경 불가** (combat.md §4.2)
- **영웅 교체 불가** (combat.md §4.2)

**[수정 가능 항목]**:
- 작전 슬롯 우선순위 / 작전 프리셋 변경
- 영웅 역할 3축
- 팀 지침 (선택 시)

**[✅ 결정 박힘]**:
- **Ready button 조기 종료 = 가능** (사용자 결정 2026-06-30). 동기 PvP에선 양 플레이어 모두 Ready 또는 시간 초과
- **수정 사항 적용 시점 = 즉시 반영** (사용자 결정 2026-06-30). dropdown / ▲▼ 변경 즉시 underlying data 반영. Ready 안 눌러도 시간 초과 시 그전 변경사항 적용됨

### 4.4 상호작용 흐름
1. 라운드 종료 (60초 또는 wipe) → TacticEdit 진입
2. 사용자 30초 동안 작전 / 역할 / 팀 지침 편집
3. Ready 또는 시간 초과 → 다음 라운드 시작

### 4.5 v1 단계 한정
- (A) 자리잡기 — 30초 카운트다운만 표시, 편집 UI는 stub (현재 명세대로 자동 진행)
- (B) 본격 — FormationTacticSetup 편집 UI 재사용
- (C) 완결 — 조기 종료 UX, 사용자 알림

## 5. Screen 4 — MatchEnd

### 5.1 목적
매치 결과 + 보상 표시 + 로비 복귀.

### 5.2 와이어프레임
> **개정 2026-10-14 (ADR)**: 목업 09 기준으로 확정 — 판정 + 점수 줄 + **전투 통계 패널**(전투 시간 · 진행 라운드 · 총 피해량 · 받은 피해 · MVP) + **획득 보상 패널**(골드 · 혈통 에센스 · 랭크 포인트 이전→이후) + [로비로] [⚔ 한번 더]. 라운드별 승패는 표시하지 않음(승패는 매치 단위 1개). 목업의 별점 ★은 스테이지(PvE) 전용 개념이라 PvP 결과엔 없음. UITK 화면으로 구현. 상세 레이아웃 = `docs/specs/rewards-season.md` §7.1. 아래는 UE 시절 원안(참조용).
```
┌──────────────────────────────────────────────────────────────┐
│                                                              │
│                  [WIN / LOSE / DRAW]                         │
│                                                              │
│  ┌─[Score]─────────────────────────────────┐                  │
│  │ Team A: 2350 HP                           │                  │
│  │ Team B: 1450 HP                           │                  │
│  │ Outcome: WIN (Wipe Bonus +2)              │                  │
│  └──────────────────────────────────────────┘                  │
│                                                              │
│  ┌─[Reward]────────────────────────────────┐                  │
│  │ Gold: +100                                │                  │
│  │ Heritage Essence (General): +5            │                  │
│  │ RankPoint: +7 (1000 → 1007)               │                  │
│  └──────────────────────────────────────────┘                  │
│                                                              │
│                              [로비 복귀 Button] →            │
└──────────────────────────────────────────────────────────────┘
```

### 5.3 디자인 결정 사항

**[✅ 결정 박힘]** (combat.md §8):
- 보상 = Gold + Heritage Essence + RankPoint (선형 공식 + Wipe Bonus ±2)
- 매치 종료 시 1회 정산
- ConstantTable 잠정값

**[✅ 결정 박힘]** (사용자 결정 2026-06-30):
- **승패 판정 방식 = 남은 HP % 정규화 비교**. 절대 HP 비교 X.
  - `(TeamA AccumulatedHP / TeamA MaxHP)` vs `(TeamB AccumulatedHP / TeamB MaxHP)` 비교
  - 같은 비율 (오차 0.001 이내) → Draw
  - **포인트 산출은 combat.md §8 그대로** (이미 `MaxPossibleScore` 정규화). 변경 X
  - **승패 판정만 fix 필요** — 현재 `AMatchGameState::GetWinningTeam()` 절대값 비교 중 (Phase 1 검증 2026-06-30):
    ```
    위치: Source/FantasyManager/Private/Match/MatchGameState.cpp:35-42
    현재: return (TeamAAccumulatedHP > TeamBAccumulatedHP) ? 0 : 1;
    fix:  TeamA/B MaxHP 필드 추가 + 정규화 비교
    ```
- **로비 복귀 = 확인 button click**. 자동 다음 단계 X (보상 확인 시간 보장)

**[잠정 — Open Question]**:
- **결과 표시 방식** — 잠정 단순 텍스트 + 색상 (WIN=초록, LOSE=빨강, DRAW=노랑). v1 후반/v2에 애니메이션
- **보상 표시** — 잠정 즉시 표시 (애니메이션 X). v2엔 아이콘 + 숫자 카운트 애니메이션
- **영웅별 stat 표시** — 잠정 X (v1 자리잡기). v1 후반/v2엔 영웅별 데미지 / 킬 / 사망 등 stat

### 5.4 상호작용 흐름
1. 매치 종료 (combat.md `EMatchOutcome` — TeamAWin/TeamBWin/Draw)
2. MatchEnd 화면 표시 + 보상 정산 (이미 구현됨, §8)
3. 사용자 "로비 복귀" click → `OpenLevel(Lobby_Default)`

### 5.5 v1 단계 한정
- (A) 자리잡기 — 결과 + 보상 단순 텍스트 표시 + 로비 복귀 button
- (B) 본격 — 보상 시각 디자인 정비
- (C) 완결 — 영웅별 stat, 애니메이션

## 6. Banpick / DefenderSetupReveal (v1엔 stub, v2 본격)

combat.md §1.1 / §1.2 박힘 — 매치 진입 전 단계.

**v1**: stub. UI 없음. 자동 진행 (combat.md §2 BeginPlay 흐름)
**v2**: 동기 PvP 밴픽 UI + 비동기 PvP 방어자 setup 노출 UI 본격 디자인

→ **match-ui.md 안에 같이 박음** (사용자 결정 2026-06-30). 매치 UI 영역이라 별도 문서 분리 가치 작음. v2 작업 시점에 §6 디테일 보강 (와이어프레임 / 결정 사항 / UX 흐름)

## 7. v1 → v1 후반 → v2 → v3 단계 분리 (사용자 결정 2026-06-30 재정렬)

### v1 (이번 사이클 — 첫 플레이어블 프로토타입 핵심)
- (A) 자리잡기 — RoundInProgress 관전 UI (HP bar / 시간 / head HP / 배속 토글 stub) + MatchEnd 단순 (결과 + 보상)
- (B) 본격 — FormationTacticSetup 편집 UI (작전 슬롯 ▲▼ / 역할 dropdown / 팀 지침 dropdown) + **영웅 horizontal list (보유 영웅 모두 + 5명 드래그 선택)** + TacticEdit 재사용
- (C) 완결 — Battlefield View 드래그 배치 + 영웅 head HP 본격 (Name + 시각 디자인)

### v1 후반 (출시 전 본격화)
- 도트 데미지 popup
- 영웅 사망 알림 (UI 메시지)
- 영웅별 stat 표시 (간소 — 데미지/킬/사망)
- 작전 프리셋 저장/불러오기 UI (combat.md §7.4)
- **덱빌딩 시스템** — 사전 라인업/전술 프리셋 저장/관리 (로비 메뉴 "덱" button). **본격 설계는 `meta-cycle.md` §3(2026-07-21)으로 이관.** FormationTacticSetup을 **DeckEdit 모드**로 재활용 + 매치 진입 시 프리셋 quick-load
  - ⚠️ **아래 2026-06-30 결정은 meta-cycle 2026-07-21이 supersede**:
    - ~~프리셋 = 작전+역할+팀지침만, 배치 좌표 제외~~ → **배치 좌표 포함** (라인업+배치+전술 통째 프리셋 3개, "배치까지 해둬야 전략의 완성")
    - ~~Lobby_Default UI 작업만, 별도 맵 로딩 X~~ → 배치 편집 위해 **배틀필드 편집 맵 open**(DeckEdit 모드, Match_Default 재사용 잠정)
  - 매치 진입 시 최근 프리셋 기본 로드 + **프리셋 교체 UI**(언제든 3개 스왑)
- horizontal list 정렬 / 필터 (클래스별 / 등급별)

### v2 (첫 출시)
- 동기 PvP Banpick UI (combat.md §1.1)
- 비동기 PvP 방어자 setup 노출 UI (combat.md §1.2)
- 카메라 조작 (줌/회전)
- 영웅 작전 시각 디자인 (dropdown → 카드/그리드)
- 보상 시각 디자인 (아이콘 + 숫자 카운트 애니메이션)
- 결과 표시 애니메이션
- 팀 지침 카테고리 / 선택지 본격 재디자인 (combat.md §7 또는 별도 design 문서). 현재 잠정 Football Manager스러운 카테고리 → 우리 게임 정체성 맞춰 변경
- **NavMesh + 특정 포인트 이동 전술 도입 시 배치 좌표 의미 확장** (2026-06-30 박힘 → 2026-07-21 갱신) — v2엔 NavMesh + AI Pathfinding 도입. **배치 좌표는 이미 v1 프리셋에 포함**(meta-cycle 2026-07-21 — 위 "배치 제외" supersede). v2에서 "특정 포인트로 이동" 전술이 가능해지면 배치가 "시작 위치"에서 **"이동 전술의 일부"로 확장**. 상세 = `meta-cycle.md` §10 v2 백로그

### v3 (라이브 운영 확장)
- 매치 리플레이 (구현 난이도에 따라)

## 8. Open Questions

**[✅ 결정 박힘 — 2026-06-30]**:
- ✅ 영웅 역할 3축 노출 = dropdown 3개
- ✅ 팀 지침 v1 노출 = 편집 가능 4 카테고리 dropdown (카테고리 내용은 v2 본격 디자인)
- ✅ 영웅 head HP = World Space Widget
- ✅ 누적 HP bar layout = 상단 가로 (TeamA / Round / TeamB)
- ✅ TacticEdit 수정 사항 = 즉시 반영
- ✅ MatchEnd 로비 복귀 = 사용자 click
- ✅ 사망 영웅 시각 처리 = Death Anim 재생 후 그대로 둠 (5종 자산 보유)
- ✅ 승패 판정 = HP % 정규화 비교
- ✅ 영웅 선택 (라인업) UI = FormationTacticSetup horizontal list (보유 영웅 모두 + 5명 드래그)
- ✅ 덱빌딩 시스템 = 별도. 본격 설계 = `meta-cycle.md` §3(2026-07-21). ⚠️ **이전 "배치 제외 + Lobby UI만"은 meta-cycle 2026-07-21이 supersede** → 라인업+**배치**+전술 통째 프리셋 3개 + 배틀필드 편집 맵(FormationTacticSetup DeckEdit 모드)
- ✅ FormationTacticSetup 시간 제한 = v1 비동기 무제한 / v2 동기 60초 + 상대 전술 표시
- ✅ 영웅 작전 dropdown = csv 모두 노출 (필터링 없음)
- ✅ 팀 지침 카테고리 = v1엔 dropdown 자리만, v2에 본격 재디자인 (Football Manager스러움 정체성 맞춰 변경)
- ✅ **사거리 시각화 = 폐기** (v1 자동 배치 위주 + 자동전투라 의미 작음. v2/v3 추가 검토 X)
- ✅ HUD 분리 = AMatchHUD + ALobbyHUD (책임 명확. GameMode별 별도 HUD)
- ✅ 영웅 자산 위치 = AHeroPawn BP child 5종 + SpawnClass csv 컬럼 (Mesh / DeathAnim BP에 박힘. csv MeshPath/MeshScale 제거)

**[잠정 — 향후 결정]**:
- [ ] **horizontal list 정렬 / 필터** — v1엔 단순 순서. v2엔 클래스별 그룹 / 등급 정렬 / 검색
- [ ] **보유 영웅 < 5명** — 컬렉션이 4명 이하인 경우 Ready 불가. UI 경고 메시지 디자인 (v1 후반)

## 9. 관련 문서

- `docs/design/02-systems/combat.md` — 자동전투 본체 + 매치 상태 머신
- `docs/specs/combat.md` — §1~§9 백엔드 구현 (UI 흐름 hook 박혀있음)
- `docs/specs/c2-input-ui.md` — Common UI 도입 + HUDLayout 패턴 (UI 인프라)
- `docs/specs/match-ui.md` — 본 디자인 구현 명세 (작성 예정)
- `docs/decisions.md` — ADR 2026-06-25 Common UI 도입 / 2026-06-26 UE 5.8 + MCP
