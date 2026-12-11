# 덱 리더 — 구현 spec

> 상태: **spec 확정 (2026-11-25)** — Q-L1~3·Q-L5 사용자 결정 반영, 막는 항목 없음. 다음 = §12 문서 정정 → L1 구현 GO.
> design: `docs/design/02-systems/deck-leader.md` (확정 2026-11-25). ADR 2026-11-25 "덱 리더".
> 단계: **v1**. team-tactics ⏸Q13을 대신한다.
> **개정 2026-11-26** (L3 Play Mode 피드백, 사용자 — Q-L9): 30초 창 리더 자유 교체·"임시 리더" 삭제(§6.3), 리더 지정 = 아래 바 `리더` 드롭다운(§8.1), 리더 블록 삭제·설명 항목 앞 표시(§8.1.1), 결과 화면 기여 줄 삭제(§8.6). ADR 2026-11-26.

## 0. 범위

### 0.1 ✅ 포함
- 리더 자질 인자: 세 번째 인자 풀, 1세대 `[L, L]`, 브리딩 합치기·출생 시 발현(§2).
- 데이터: `LeaderTraitTable` 신규, `CharacterTable`·`EnemyPresetTable` 열 추가, ConstantTable 없음(§3).
- 세이브 초기화: `SchemaVersion` 1 → 2(§4).
- 덱 리더 지정: `DeckPresetData.LeaderHeroId`(§5).
- 경기 리더: 조립, 30초 창 리더 교체, 일점사 리더 통합(§6).
- 리더 효과 sim: v1 배정 8종(§7).
- 표시: 편성 화면 리더 드롭다운, 30초 창, 전투 중 왕관, 컬렉션·브리딩(§8). 리더 기여는 집계만 — 결과 화면에 표시하지 않음(§8.6, 2026-11-26).
- 측정: 리더 효과 8종 + 일점사 재측정(§10).

### 0.2 ❌ 범위 밖
- 카탈로그 중 배정하지 않은 35종의 구현 (design §4.2).
- 리더 자질 돌연변이, 인자 강도 (design ✅Q5·Q6).
- 상대 리더 효과 표시 (design D8 — 비공개).
- 라운드 사이·30초 창에서 발동하는 리더 효과 (design E 묶음 삭제).

## 1. 아키텍처 & 파일

| 파일 | 변경 |
|---|---|
| `Data/GeneticsTableData.cs` | `CharacterData.InitialLeaderTraitId` + 새 DTO `LeaderTraitData`(§3.1) |
| `Data/HeroGeneticInfo.cs` | `ExpressedLeaderTrait`, `LeaderTraitPool`, `ParentSnapshot.ExpressedLeaderTrait`·`LeaderTraitPoolSize`. `IsValid`에 `ExpressedLeaderTrait != 0` |
| `Data/HeroInfo.cs` | `InitializeFirstGen(..., initialLeaderTrait)` — `[L, L]` |
| `Data/DeckPresetData.cs` | `DeckPresetData.LeaderHeroId` (빈 문자열 = 첫 영웅) |
| `Data/CombatTableData.cs` (또는 EnemyPreset DTO 위치) | `EnemyPresetData.LeaderSlot` |
| `Data/SaveData.cs` | `SchemaVersion = 2` |
| `Core/SaveService.cs` | `MigrateIfNeeded`: 2 미만 → 백업 후 새 세이브(§4) |
| `Hero/HeroFactory.cs`, `Match/DebugStarterTeam.cs` | 1세대 생성에 `InitialLeaderTraitId` 전달 |
| `Genetics/BreedingService.cs` | 리더 자질 풀 합치기 + 발현(추첨 순서 맨 끝, §2.2) + 스냅샷 |
| `Genetics/AlleleExpression.cs` | `ExpressLeaderTrait` (돌연변이 없음 — `ExpressPersonality`와 같은 경로) |
| `Editor/CsvToJsonImporter.cs` | `LeaderTraitTable` 변환 + 두 열 추가 |
| `Combat/Leader/LeaderTraitDef.cs` (신규) | 해석된 효과 정의(불변, 조립 때 1회) — `EffectType`, `P1`, `P2`, `P3` |
| `Combat/Leader/LeaderEnums.cs` (신규) | `LeaderEffectType` |
| `Combat/Leader/LeaderRules.cs` (신규) | 순수 정적 규칙(난수 없음) — 배율 항, 문턱 판정, 자동 리더(`AutoLeader`, 이전 이름 `AutoInterim`) |
| `Combat/HeroCombatant.cs` | `LeaderTrait`(조립), 라운드 필드(§7.1) |
| `Combat/Tactics/TeamTactics.cs` | `WithLeader(id)` (2026-11-26: `LeaderIsInterim`·`interim` 인자 삭제) |
| `Combat/Tactics/TeamTacticRules.cs` | `ResolveLeader`: "라운드 시작 때 살아 있음"은 그대로, 리더 ID가 30초 창에서 바뀌므로 후임 규칙이 자연히 생김(§6.4) |
| `Combat/CombatSimulation.cs` | 리더 측(`LeaderSide`) 해석, 피해 3곳 + 치유 1곳 + 처치 1곳 + 틱 시작 1곳 훅(§7) |
| `Combat/Skills/SkillExecutor.cs` | 치유 배율, 스킬 처치 쿨 환급 훅 |
| `Combat/Leader/ILeaderObserver.cs` (신규) | 관찰 전용 이벤트 `OnLeaderEffect`·`OnLeaderProc` (§8.6) |
| `Combat/Leader/LeaderTraitCatalog.cs` (신규, L2 구현 기록) | 경기당 1개 리더 자질 해석 캐시(`SkillCatalog`와 같은 방식). 중복 ID = 첫 행 + Warn, 없는 ID = ID당 Warn 1번 |
| `Match/CompositeSimObserver.cs` | `ILeaderObserver` 전달 (L2) |
| (L3 추가) | `MatchController.RoundTickStartElapsed` — sim의 라운드 경과 시간(`TickStartElapsed`)을 읽기 전용으로 전달. 기선 제압 아이콘이 10초 뒤 꺼지게 (사용자 승인 2026-11-25) |
| (L2 공개 API 기록) | `MatchController.LeaderIdOf`·`RoundLeaderSide`, `CombatSimulation.LeaderSideOf`·`TickStartElapsed`·`TickCount`, `MatchAssembler.SetLeader` — L3 화면이 읽는다. (2026-11-26: `InterimPicked`·`IsLeaderInterim` 삭제) |
| `Match/MatchAssembler.cs` | 리더 = 덱 `LeaderHeroId` / 적 `LeaderSlot`, `ApplyTactics`는 리더 유지 |
| `Match/MatchController.cs` | 30초 창 리더 교체: `SetLeader`, 창 진입 때 쓰러진 리더 자동 교체, `LeaderAutoReplaced`(§6.3). (2026-11-26: `InterimPickOpen`·`InterimPicked`·`InterimCandidateId`·`SetInterimLeader` 삭제) |
| `Match/MatchStatsCollector.cs` | `ILeaderObserver` 구현, 스냅샷에 리더 기여 줄(결과 화면에는 표시하지 않음, §8.6) |
| `UI/Formation/*`, `UI/Screens/Formation.uxml`, `UI/Theme/Components.uss` | 리더 드롭다운, 리더 칩 규칙, 설명 영역 항목 앞 표시(배지·왕관)·높이 136px, 30초 창 리더 교체(§8.1·§8.1.1·§8.2). (2026-11-26: 리더 블록·팝업 지정 버튼 삭제) |
| `Match/Visuals/TacticVfxRules.cs`·`TacticVfxView.cs`, `Match/MatchLauncher.cs`, `Editor/CrownGreyGenerator.cs` | ~~임시 리더 은색 왕관~~ 삭제(2026-11-26, §8.3) — 왕관은 금색 하나 |
| `Combat/AttackResult.cs` | `BonusDamage` (관찰 전용, §8.3.2) |
| `Match/Visuals/StatusIconRules.cs`·`FloatingTextRules.cs`, `Match/MatchViewObserver.cs`, `Editor/StatusIconPlaceholderGenerator.cs` | 축복 아이콘, 순간 글자, 주황 `+N` (§8.3.1·§8.3.2) |
| `UI/HeroDetail/HeroDetailScreen.cs`·`UI/Acquisition/BreedingResultScreen.cs` | 리더 자질 줄·풀(§8.4·§8.5) |
| `UI/Match/MatchResultScreen.cs`·`MatchResultText.cs` | ~~리더 기여 줄~~ 삭제(2026-11-26, §8.6) |

- 어셈블리 참조 추가 없음: `LeaderTraitDef`는 Combat, DTO는 Data. Combat → Data 참조는 이미 있음.
- `LeaderTraitDef` 해석은 `CombatantFactory`가 조립 때 `IGameDataProvider`에서 1회(스킬 `SkillCatalog`와 같은 방식). sim 틱은 데이터를 읽지 않는다.

## 2. 리더 자질 인자 (유전)

### 2.1 모델
- `HeroGeneticInfo.LeaderTraitPool : AllelePool`, `ExpressedLeaderTrait : int`.
- **1세대**: `InitializeFirstGen`이 `LeaderTraitPool.AddAllele(initialLeaderTrait, 2)` + `ExpressedLeaderTrait = initialLeaderTrait`.
- 우열 표: `LeaderTraitData.Dominance` → `AlleleDominance` (성격 `PersonalityAlleleData`와 같은 파싱).

### 2.2 브리딩 (`BreedingService.BreedChild`)
- 풀 합치기: `AllelePool.Merge(p1.LeaderTraitPool, p2.LeaderTraitPool)`.
- 발현: `AlleleExpression.ExpressLeaderTrait` — 우성 3 / 열성 1 가중 추첨, **돌연변이 없음**.
- **추첨 순서 = parentPick → 성격 → 기본 스킬 → 리더 자질 (맨 끝에 추가)**. 기존 세 번의 추첨 위치가 그대로라 같은 (부모, seed)의 캐릭터·성격·스킬 결과가 바뀌지 않는다.
- 스냅샷: `MakeSnapshot`에 `ExpressedLeaderTrait`, `LeaderTraitPoolSize` 추가.
- 빈 풀(있어선 안 됨) → 기존과 같이 Warn + 0 → `IsValid` false.

## 3. 데이터

### 3.1 `LeaderTraitTable.csv` (신규)
```
---,DisplayName,Description,EffectType,Param1,Param2,Param3,Dominance
1,선봉 맹세,근접 아군이 주는 피해 3% 증가,MeleeDamageUp,0.03,0,0,Dominant
2,기선 제압,라운드 시작 10초 동안 아군 이동 속도 10% · 주는 피해 3% 증가,OpeningRush,10,0.1,0.03,Recessive
3,마력 순환,아군이 스킬을 쓸 때 20% 확률로 그 스킬의 재사용 대기시간 30% 감소,SkillCastRefund,0.2,0.3,0,Recessive
4,전리품 사냥꾼,적을 쓰러뜨린 아군이 최대 HP의 4% 회복,KillHeal,0.04,0,0,Dominant
5,축복,아군이 받는 치유 25% 증가,HealReceivedUp,0.25,0,0,Recessive
6,깃발 아래로,리더 반경 4m 안의 아군이 받는 피해 2% 감소,LeaderAuraTakenDown,400,0.02,0,Dominant
7,사냥 본능,HP 50% 미만인 적에게 주는 피해 4% 증가,ExecuteDamageUp,0.5,0.04,0,Recessive
8,수호 맹세,아군 HP가 라운드 중 처음 30% 아래로 떨어지면 3초간 받는 피해 12% 감소,GuardOath,0.3,3,0.12,Recessive
```
- 수치는 **§10.1.1 2차 변형 측정으로 확정** (사용자 2026-11-26). 기선 제압·전리품 사냥꾼은 기준(±8%p)을 0.2~0.8%p 넘는 경계값이지만 잡음(±4%p) 안이라 채택. 마력 순환은 통과 후보 2개 중 발동이 잦은 20%·30%(체감 우선).
- `Param1~3` 의미는 효과 종류마다 다르다(§7.2~§7.6 표). 쓰지 않는 칸 = 0 (✅ Q-L1, 2026-11-25).
- 반경 단위 = sim 단위(방진 `PhalanxRadius`와 같음).
- `Description`은 편성·컬렉션 화면 설명 그대로.
- `EffectType` 모르는 이름 → 조립 때 Warn + 그 리더 효과 없음(`LeaderTraitDef` null).
- **로드 (2026-11-25, L1 리뷰 M1)**: `LeaderTraitTable`은 **필수 표** — 파일이 없거나 읽기 실패면 `PersonalityDominanceTable`과 같이 Error + `IsLoaded = false`. 리더 자질은 영웅 유효성(`IsValid`)에 필요하므로, 빈 표로 계속 가면 브리딩 자식이 조용히 무효가 된다. 테스트 픽스처 데이터 폴더에도 이 표를 둔다.

### 3.2 `CharacterTable.csv`
- 열 추가 `InitialLeaderTraitId` (마지막 열). v1 값: 캐릭터 1~8 → 리더 자질 1~8 (design §4.3 배정 순서 그대로).
- **빈 칸 = 표 오류**(성격·스킬 열과 같은 엄격 정수 파싱, 2026-11-25). 0 또는 `LeaderTraitTable`에 없는 ID → 임포터 Warn(두 표 모두 변환에 성공했을 때 검사), 1세대 생성 때 리더 자질 없음 → `IsValid` false로 컬렉션에서 걸러짐(기존 성격 0과 같은 동작).

### 3.3 `EnemyPresetTable.csv`
- 열 추가 `LeaderSlot` (마지막 열, 0~4). 빈 칸 = 0. 범위 밖이거나 그 슬롯이 빈 칸(`CharId` 0) → Warn + 조립된 첫 영웅.
- v1 값: 기존 프리셋 전부 0 (동작 유지).
- 열 위치 = **맨 끝** (전술 두 열 뒤). 임포터는 열 이름으로 읽는다. team-tactics §2.4의 "전술 열을 마지막에"는 당시 열 교체 작업 순서였고 고정 규칙이 아니다 → 테스트 `EnemyPresetTableCsv_TacticColumnsLast_PresetValues`는 "전술 열이 있고 값이 맞음"으로 바꾼다(2026-11-25).

## 4. 세이브 초기화 (design D7)
- `SaveData.SchemaVersion` 기본값 1 → **2**.
- `SaveService.MigrateIfNeeded`: 로드한 `SchemaVersion < 2`이면
  1. 기존 파일을 `save.v1.bak`(같은 폴더)으로 복사 — 덮어쓰기 허용. 실패해도 계속.
  2. `Log.Warn("[Save] schema 1 → 2: save reset (deck-leader)")`.
  3. `Data = new SaveData()` → 이후 첫 실행과 같다(시작 영웅 5명 지급은 기존 `DebugStarterTeam` 경로).
- 파일이 없거나 파싱 실패는 기존 그대로(새 세이브).
- first-playable §7 세이브 백업 도구는 그대로 둔다(백업 파일 이름이 겹치지 않는다).

## 5. 덱 리더 지정

### 5.1 데이터
- `DeckPresetData.LeaderHeroId : string` (기본 `""`). `DeepCopy`는 값 복사라 그대로.

### 5.2 유효 리더 규칙 (`DeckLeaderRules.Resolve(IReadOnlyList<string> heroIds, string leaderId) → string`, Meta 순수 정적)
- 입력 = 순서 있는 영웅 ID 목록(편성 = draft 라인업 순서, 조립 = 실제로 조립된 Team0 순서). null·빈 ID는 건너뛴다.
- `leaderId`가 비어 있지 않고 목록에 있으면 → 그 ID.
- 아니면 → 목록의 첫 ID(없으면 null).
- (2026-11-25, L1 리뷰: 라인업 항목 대신 ID 목록을 받아 조립·편성·저장이 같은 함수를 쓴다. 동작 동일.)
- 이 함수 하나를 편성 화면 칩, 조립, 저장 정리가 함께 쓴다(셋이 어긋나지 않게).

### 5.3 저장 때 정리
- `DeckPresetService.Save`는 저장 전에 `LeaderHeroId`를 §5.2 결과로 다시 쓴다 → 저장된 덱의 리더 ID는 항상 라인업 안에 있다.
- 편성 중 리더를 라인업에서 빼면: draft의 `LeaderHeroId`를 그 자리에서 §5.2 결과(새 첫 영웅)로 바꾸고 토스트 `리더가 {이름}(으)로 바뀌었습니다` (Success 종류).

## 6. 경기 리더

### 6.1 조립 (`MatchAssembler.Build`)
- 플레이어: `TeamTactics.LeaderHeroId = DeckLeaderRules.Resolve(조립된 Team0 순서의 영웅, draft.LeaderHeroId)`.
  - 조립에서 빠진 영웅(삭제·중복)이 리더였으면 → 조립된 첫 영웅. Warn 없음(저장 정리 §5.3 이후엔 삭제된 영웅만 해당).
- 적: `LeaderSlot`의 영웅(§3.3).
- `Build(lineup, ...)` 시그니처에 `string leaderHeroId = null` 추가(`moveTactic`·`opTactic` 옆). 컬렉션 경로(`Build(data, heroes, seed, cfg)`)는 null → 첫 영웅.
- 미러(적 프리셋 데이터를 읽지 못했을 때의 비상 경로, enemy-preset §0): 적 리더 = 미러 팀 첫 영웅 (2026-11-25).
- 각 `HeroCombatant.LeaderTrait` = 그 영웅의 리더 자질 해석 결과(플레이어 = `ExpressedLeaderTrait`, 적·미러 = 캐릭터 `InitialLeaderTraitId`). **모든 영웅**에 채운다(30초 창에서 누구든 리더가 될 수 있으므로).
- `IsTacticLeader`(뷰 플래그)는 그대로 "일점사 팀의 리더"만. 왕관은 §8.3이 `LeaderHeroId`로 따로 그린다(지금과 같음).

### 6.2 경기 중 리더
- 팀의 **현재 리더** = `TeamTactics.LeaderHeroId`의 영웅. 경기 수명. 저장하지 않는다.
- 라운드 시작(sim 생성자): 현재 리더가 살아 있으면 그 라운드의 `LeaderSide.Leader`, 죽어 있으면 null(그 라운드 리더 효과 없음).
  - 정상 흐름에서는 30초 창이 죽은 리더를 반드시 바꾸므로(§6.3) null은 테스트·디버그 경로(`DebugMatch` 등)에서만 나온다.
- 리더가 라운드 도중 쓰러지면: 그 순간부터 리더 효과 없음(§7.2). `LeaderHeroId`는 바꾸지 않는다(30초 창이 바꾼다).

### 6.3 30초 창 — 리더 교체 (`MatchController`) (2026-11-26 개정 — 사용자 Play Mode 피드백)
- 30초 창에서는 **리더가 살아 있어도 바꿀 수 있다**. "임시 리더" 구분은 없다 — 누가 되든 그냥 현재 리더다. ~~리더가 살아 있으면 바꿀 수 없다·`InterimPickOpen`·창 끝 자동 지정~~ (2026-11-25 안, 삭제).
- **창 진입**(`SetState(TacticEdit)` 직전) — 두 팀 같은 규칙: 현재 리더가 쓰러졌거나 리더 ID가 비어 있으면(디버그 경로) → 즉시 `WithLeader(LeaderRules.AutoLeader(team))`.
  - Team0에서 이 자동 교체가 일어났으면 `LeaderAutoReplaced = true`(창마다 진입 때 false로 리셋, 읽기 전용) → 편성 화면이 토스트 1번(§8.2). 플레이어는 창 안에서 다시 바꿀 수 있다.
- `SetLeader(heroId)` (이전 `SetInterimLeader`): TacticEdit 상태 + 그 영웅이 Team0의 **살아 있는** 영웅일 때만 → `Team0Tactics = WithLeader(heroId)`, true. 지금 리더와 같으면 아무것도 안 바꾸고 true. 그 밖(창 밖·쓰러진 영웅·적 영웅·없는 ID·빈 값)은 false, 아무것도 안 바뀜. 창이 끝날 때까지 몇 번이든 바꿀 수 있다.
- `EndTacticEdit`(준비 완료·만료 공통): 리더에 관해 할 일 없음 — 창 진입 때 이미 살아 있는 리더가 정해져 있고, `SetLeader`는 살아 있는 영웅만 받는다.
- `LeaderRules.AutoLeader(team)` (이름 변경, 이전 `AutoInterim`) = 팀 목록(조립 순서 = `TeamSlot` 순서)에서 **살아 있는 첫 영웅의 HeroId**. 아무도 없으면 null(전멸 = 경기 끝이라 창이 열리지 않는다).
- 적(Team1): 창 진입 때 자동 교체만. 살아 있는 적 리더를 바꾸는 AI는 없다(v2 backlog §16).
- `ApplyTactics`(초안 적용)는 리더를 건드리지 않는다(`WithSlots`가 리더 ID를 유지).
- 경계: 창에서 바꾼 리더의 효과는 **다음 라운드 틱 0**(sim 생성자, §7.7)부터 켜진다. 창 안에서는 어떤 리더 효과도 발동하지 않는다(§0.2). 편성 화면의 왕관 칩·설명·일점사 리더 표시는 바꾸는 즉시 옮겨 간다.
- 덱의 `LeaderHeroId`는 바꾸지 않는다(경기 중 리더는 경기 수명 값, 저장 안 함).

### 6.4 일점사와의 관계
- 일점사 리더 = 현재 리더(30초 창에서 바꾼 리더 포함). `TeamTacticRules.ResolveLeader`는 코드 변경 없이 새 `LeaderHeroId`를 읽는다 → "후임 없음" 규칙은 사라진다.
- team-tactics spec §3.4·§7.3·Q13 문구를 이에 맞게 고친다(§12).

## 7. 리더 효과 sim

### 7.0 원칙
- 난수 없음 — **예외: §7.4.1 마력 순환의 시전 판정 1회**(경기 `CombatRng`, 효과가 있는 팀만). 나머지 판정은 순수 계산 → 결정성 유지 (2026-11-26 정정).
- 리더 효과가 없는 팀(`LeaderSide.Leader == null` 또는 `LeaderTrait == null`)은 모든 분기를 건너뛴다 → 리더 없는 테스트 경로는 **비트 단위로 같다**(team-tactics §11.1과 같은 원칙). 기존 3인자 sim 생성자는 리더 없음.
- **효과 조건 "리더가 살아 있음"은 쓰는 순간마다 확인**한다(`Leader.IsAlive`). 일점사 판정과 같은 방식.
- 대상 = 리더 팀 아군 전원(리더 포함), 따로 적지 않으면.

### 7.1 런타임 필드
| 위치 | 필드 | 수명 | 용도 |
|---|---|---|---|
| `HeroCombatant` | `LeaderTraitDef LeaderTrait` | 경기(조립) | 이 영웅이 리더일 때의 효과 |
| `HeroCombatant` | `float LeaderMoveMul = 1` | 라운드, 틱 시작마다 갱신 | 기선 제압 이속 |
| `HeroCombatant` | `bool GuardOathUsed` | 라운드 | 수호 맹세 1회 |
| `HeroCombatant` | `int GuardOathTicks` | 라운드 | 수호 맹세 남은 틱 |
| `CombatSimulation` | `LeaderSide _lead0, _lead1` | 라운드 | `{ HeroCombatant Leader; LeaderTraitDef Trait; }` — 라운드 시작에 살아 있는 리더만 |

- `ResetRoundAiState`에 `LeaderMoveMul = 1`, `GuardOathUsed = false`, `GuardOathTicks = 0` 추가.
- `EffectiveMoveSpeed`: 기존 곱 뒤에 `if (LeaderMoveMul != 1f) v *= LeaderMoveMul;`.

### 7.2 피해 배율 — 팀 전술과 한 곳에서 (주는 건 합, 받는 건 곱)
- 리더 항은 `TeamTacticRules.DamageMul`의 같은 계산에 들어간다 (team-tactics §4, 2026-11-25 개정): `mul = max(0, 1 + 전술 주는 항 + 리더 주는 항) × Π max(0, 1 + 받는 항 각각)`.
- 순서: 주는 합 = 전술 주는 항 → **리더 주는 항** (덧셈). 받는 곱 = 전술 받는 항 → **리더 받는 항** (각각 곱). float 순서 고정.
- ~~`mul = max(0, 1 + 전술 항 + 리더 항)` 한 번에 덧셈~~ (2026-11-25 L2 리뷰 후 개정 — 감소가 겹쳐 무적·상한 낭비가 생기는 문제, ADR "피해 공식").
- `_anyTacticDamage`는 "전술 또는 리더 효과 중 하나라도 피해 항을 더할 수 있음"으로 넓힌다.
- 쓰는 곳 3곳 그대로: 기본 공격 `ApplyHit`, 스킬 피해 `ApplyEffect(Damage)`, 지속 피해 `TickStatusList`.

| 효과 | 쪽 | 항 | 조건 (판정 순간 = 피해 적용 순간) | 피해 종류 |
|---|---|---|---|---|
| 1 선봉 맹세 | 주는 | +P1 | 공격자 = 리더 팀, 공격자가 근접(`!IsRanged`) | 기본·스킬·DoT |
| 2 기선 제압 | 주는 | +P3 | 공격자 = 리더 팀, **틱 시작 기준 라운드 경과 < P1초** | 기본·스킬·DoT |
| 6 깃발 아래로 | 받는 | −P2 | 대상 = 리더 팀, 대상과 리더 거리² ≤ P1² (리더 자신 = 0, 포함) | 전부 |
| 7 사냥 본능 | 주는 | +P2 | 공격자 = 리더 팀, **피해 적용 직전** 대상 HP < 대상 MaxHp × P1 | 기본·스킬·DoT |
| 8 수호 맹세 | 받는 | −P3 | 대상 = 리더 팀, `GuardOathTicks > 0` | 전부 |

- 공격자가 이미 죽은 경우(투사체·DoT 출처): 주는 항은 **공격자의 팀**으로 판정한다(공격자 생존은 보지 않음, 일점사와 같음). 리더 생존만 본다.
- 투사체: 도착 순간에 판정(team-tactics §4와 같음).

### 7.3 기선 제압 이속 — 틱 시작
- `Tick()` 맨 앞(초반 폭발 `RefreshBurstPhase`와 같은 지점, 그 뒤): 리더 효과가 기선 제압인 팀이 있으면 그 팀 영웅마다 `LeaderMoveMul = (리더 생존 && Elapsed < P1) ? 1 + P2 : 1`.
- 경계: `Elapsed`는 이 틱 진행 전 값. 10초 × 30Hz = 300번째 틱까지 켜짐(틱 시작 Elapsed 0 ~ 9.967), 301번째 틱부터 꺼짐.
- 리더가 틱 도중 쓰러지면 이속은 **다음 틱 시작**에 꺼진다(같은 틱의 남은 이동은 켜진 채). 피해 항은 §7.2대로 바로 꺼진다 — 의도한 차이(이속은 틱 단위 상태라서).

### 7.4 처치 훅 — `HandleKill` 직후
`HandleKill(target, killer)` 안에서 기존 처리 뒤에 `LeaderOnKill(killer, target, kind)` 호출. `kind`는 호출 지점이 넘긴다(기본 공격 / 스킬 피해 / DoT).

| 효과 | 조건 | 결과 |
|---|---|---|
| 4 전리품 사냥꾼 | killer가 리더 팀, **killer 생존**, 리더 생존 | killer `Heal(MaxHp × P1)` (치유 배율 §7.5 적용 대상 아님 — 리더 효과는 팀당 하나라 겹칠 일이 없지만 규칙은 명시) |
| ~~3 연쇄 마법~~ (2026-11-25 배정 해제 — 스킬 처치가 드물어 측정에서 효과 0. 카탈로그 C3로만 남고 코드는 유지) | kind = **스킬 피해**(DoT 아님), killer가 리더 팀, killer 생존, 리더 생존 | 그 스킬 슬롯 `CooldownRemaining *= (1 − P1)` |

- "그 스킬 슬롯" = 처치한 `SkillDef`를 가진 killer의 슬롯. 범위 스킬로 여러 명을 쓰러뜨리면 **한 번만** 줄인다(같은 `ApplyAt` 호출 안에서 첫 처치 때만 — `ApplyAt` 지역 플래그). 그 `SkillDef`가 killer의 어느 슬롯에도 없으면 환급 없음(플래그도 쓰지 않음).
- 연쇄 마법 `P1`은 **0~1**: 효과 해석(`LeaderTraitDef`) 때 0~1로 자르고, 벗어나면 Warn (2026-11-25).
- 전리품 사냥꾼은 **처치마다** 회복한다 — 범위 스킬로 3명을 쓰러뜨리면 3번(사용자 2026-11-25, 연쇄 마법의 "한 번만"과 다름).
- 처치당한 쪽이 리더 자신이면: 리더가 쓰러진 뒤라 효과 없음(리더 생존 조건). 리더가 적을 처치하면서 같은 순간 살아 있으면 정상 적용.

### 7.4.1 마력 순환 (`SkillCastRefund`, 캐릭터 3 칼 — 2026-11-25 연쇄 마법을 대체, 사용자)
- **발동 지점**: 리더 팀 아군(리더 포함)이 스킬을 **시전할 때** — `SkillExecutor.Cast` 한 곳(자동 시전·작전 슬롯 시전 공통). 리더 생존 조건(쓰는 순간 확인).
- **순서**: 그 슬롯의 쿨다운을 정한 **직후**(`CooldownRemaining = SkillCooldownOf(def)`, 강행군 배율 포함), `OnSkillCast`·효과 적용(`ApplyAt`)·투사체 발사 **전**에 확률 판정 1번.
- **확률**: `CombatRng`에서 1번 뽑아 `< P1`이면 발동(P1 = 확률 0~1). 리더가 쓰러져 있으면 뽑지 않는다(리더 생존 조건 — 난수 순서도 그대로). 이 효과가 없는 팀은 뽑지 않는다 → 다른 경로의 난수 순서는 그대로(비트 동일). 이 효과가 있는 팀은 그 판정 뒤의 난수가 한 칸씩 밀린다(의도 — 결정성은 유지).
- **결과**: `CooldownRemaining *= (1 − P2)` (P2 = 감소율 0~1). 해석 때 P1·P2를 0~1로 자르고 벗어나면 Warn.
- **표시**: 발동했고 줄어든 값 > 0이면 `OnLeaderProc(SkillCastRefund, subject = 시전자)` → 시전자 위 `쿨다운↓`. 집계 `OnLeaderEffect` = 줄인 초 → 결과 화면 `쿨다운 {N}초 단축`. 판정에 실패하면 이벤트를 보내지 않는다(합계 같음, 2026-11-26 구현 기록).
- 다른 리더 효과와 마찬가지로 상대에게는 이름을 보이지 않는다(D8).
- 회복은 피해가 아니므로 피격 경직·반응 기록 없음.

### 7.5 치유 배율 — 축복
- `SkillExecutor.ApplyEffect(Heal)`: `amount = caster.Stats.Attack × Power`, 대상이 리더 팀 + 리더 생존 + 리더 효과 = 축복이면 `amount *= (1 + P1)`, 그다음 `t.Heal(amount)`(MaxHp 상한 그대로).
- 대상 기준이다(시전자 아님). 적 사제가 치유하는 일은 없으므로 실제로는 같은 팀.
- 전리품 사냥꾼 회복에는 적용하지 않는다(§7.4).
- 흡혈(`LifeSteal`, hero-roster §3.4)의 회복에는 적용한다 — 같은 경로(`ApplySkillHeal`), 대상 = 시전자 자신(2026-12-11).

### 7.6 수호 맹세 — HP 문턱
- 판정 지점: **피해가 HP를 실제로 깎은 직후**, 3곳 모두(`ApplyHit`, 스킬 피해, DoT) — `hpLost > 0`이고 대상이 살아 있을 때.
- 발동: 대상이 리더 팀 + 리더 생존 + `!GuardOathUsed` + `CurrentHp < MaxHp × P1` → `GuardOathUsed = true`, `GuardOathTicks = round(P2 / dt)`(30Hz × 3초 = 90).
- **이 피해 자체는 줄이지 않는다**(발동 다음 피해부터).
- 라운드 시작 때 이미 HP가 30% 미만이던 영웅: 그 라운드 **첫 피해를 받는 순간** 발동한다(✅ Q-L2).
- 남은 틱 감소: 상태 틱 ①b에서 살아 있는 영웅마다 `GuardOathTicks--`(0 아래로 안 감). 90틱 = 발동한 틱 다음부터 90번.
- 리더가 쓰러지면 남은 틱이 있어도 감소 항은 즉시 없다(§7.2 리더 생존 조건). 틱은 계속 줄어든다(되살아날 일은 없음).
- 대상이 쓰러지면 끝(사망 정리에서 0으로).

### 7.7 라운드 시작 순서 (sim 생성자)
기존 team-tactics §7.3 순서 뒤에:
6. `LeaderSide` 해석: 팀마다 `LeaderHeroId` 영웅이 살아 있으면 `{영웅, 영웅.LeaderTrait}`, 아니면 비어 있음.
7. 기선 제압 첫 틱 값: 그 팀 영웅 `LeaderMoveMul = 1 + P2` (경과 0 < P1).
- 리더 효과는 이동 순서(`_processOrder`)에 영향 없음(기본 MoveSpeed 기준, 그대로).

## 8. 표시

### 8.1 편성 화면 — 리더 지정 (덱 편집·전투 준비·30초 창) (2026-11-26 개정 — 팝업 버튼 → 아래 바 드롭다운)
- 아래 바에 세 번째 드롭다운 **`리더`** (`tactic-leader`) — `기동`·`운영` 드롭다운 오른쪽, 같은 모양(라벨 + 값 세로 가운데 맞춤, 게임 스타일 펼침 목록 — team-tactics §8.2).
- 목록 항목 = 라인업 영웅(라인업 슬롯 순서), 글자 `{영웅 이름} · {리더 효과 이름}`. 리더 효과를 해석하지 못하면(데이터 없음) `{영웅 이름}`만.
  - 30초 창: 라인업 영웅 **모두**. 쓰러진 영웅은 **회색 글자 + 뒤에 ` (쓰러짐)`** — 보이지만 고를 수 없다(아래 "고르면"). 회색은 리치 텍스트 `<color>`(값 = 편성 화면의 비활성 글자색과 같은 hex). `DropdownField`에는 항목 하나만 비활성으로 만드는 기능이 없어 호버 강조는 다른 항목과 같다(사용자 2026-11-26 수용). ~~살아 있는 영웅만~~ (2026-11-26 Q-L10).
  - 같은 글자가 둘 이상이면(같은 캐릭터 두 명) 두 번째부터 뒤에 ` (2)`, ` (3)` — 라인업 순서대로. `DropdownField`는 글자로 값을 찾으므로 글자가 겹치면 안 된다.
- 닫힌 상태 값 = 현재 리더의 **영웅 이름만**(효과는 설명 영역 리더 줄에 있다). 리더 드롭다운 폭 TODO 잠정 **260px**(긴 이름 `서약의 수호자 브론`이 잘리지 않게, 2026-11-26 Q-L10). 라벨은 글자 폭에 맞춘다(기본 `min-width` 72px 없앰 — 세 드롭다운 모두).
- **펼친 목록 최소 폭 380px**(TODO 잠정, 사용자 2026-11-26) — 가장 긴 리더 항목 `{이름} · {효과 이름}`이 한 줄에 들어가 잘리지 않고 가로 스크롤이 생기지 않게. 목록이 칸보다 넓으면 칸 왼쪽에 맞춰 오른쪽으로 넓어진다. 규칙 위치 = `DropdownPopup.uss`(team-tactics §8.2, 패널 테마) — **모든 드롭다운 목록에 같은 최소 폭**이 걸린다(짧은 목록도 넓게 열림, 사용자 수용).
  - 경위: 처음 안 최소 320px → 짧은 목록까지 넓어 "내용에 맞춤"을 코드로 시도(열린 직후 폭 지정) → Play Mode에서 폭이 바뀌지 않음 → 사용자 결정으로 고정 최소 폭 380px로 되돌림(여기에 더 힘쓰지 않음). 내용에 맞춤은 ⏸ v2 UI 다듬기(§16).
- 고르면: 덱 편집·전투 준비 = draft `LeaderHeroId` 변경(→ `OnDraftChanged`, dirty), 30초 창 = `MatchController.SetLeader`. 왕관 칩·설명이 바로 갱신된다.
  - 30초 창에서 쓰러진 영웅을 고르면: `SetLeader`가 false → 드롭다운이 현재 리더로 돌아가고(`SetValueWithoutNotify`) 토스트 `쓰러진 영웅은 리더가 될 수 없습니다`. 그 밖의 거부(창이 끝난 뒤 등)는 토스트 없이 돌아가기만 한다.
- 라인업이 비면 드롭다운 비활성, 값 `—`.
- 리더를 라인업에서 빼면 지금 규칙 그대로(첫 영웅으로 + 토스트, §5.3) → 드롭다운 목록·값을 다시 만든다. 라인업 변경 경로마다 다시 만든다(기존 `RefreshTacticBar`).
- 리더 칩 위치 = `DeckLeaderRules.Resolve`(§5.2). `TacticBarRules.LeaderHeroId`는 이 함수를 부른다(그대로).
- **영웅 팝업**: ~~`리더로 지정` 버튼·흐린 `리더` 라벨~~ 삭제(지정 경로를 드롭다운 하나로, 2026-11-26). 팝업 헤더 아래 리더 효과 한 줄 `리더 효과 · {DisplayName}: {Description}`은 그대로 — 리더가 아닌 영웅도 보인다(누구를 리더로 둘지 고르는 근거).

### 8.1.1 아래 바 — 두 줄: 드롭다운 줄 + 설명 영역 (2026-11-26 개정, Q-L10)
```
┌──────────────────────────────────────────────────────────────────────────────┬────────┐
│ 기동 [강행군 ▼]     운영 [일점사 ▼]     리더 [서약의 수호자 브론 ▼]            │        │
│ ──────────────────────────────────────────────────────────────────────────── │        │
│ [기동] 강행군: 느린 영웅이 가장 빠른 영웅 쪽으로 최대 25% 빨라짐 / 대가: …     │  저장  │
│ [운영] 일점사: 리더의 표적을 함께 때리면 피해 10% 증가 / 대가: 리더가 받는 …   │        │
│ 👑 수호 맹세: 아군 HP가 라운드 중 처음 30% 아래로 떨어지면 3초간 받는 피해 …   │        │
└──────────────────────────────────────────────────────────────────────────────┴────────┘
```
- (2026-11-26 Q-L10) 한 줄(드롭다운 왼쪽 + 설명 오른쪽) 배치는 리더 드롭다운이 생기며 설명 폭이 더 좁아지고 리더 이름이 잘렸다(Play Mode) → **두 줄**로 바꾼다.
  - **위 줄**: `기동`·`운영`·`리더` 드롭다운 가로 배치, 사이 간격 24px(TODO), 줄 높이 52px(드롭다운 상자 44px = 다른 화면과 같은 크기 — 40px 줄은 상자가 넘쳤고, 상자 32·40px는 글자가 잘림, Play Mode 2026-11-26).
  - 위 줄 아래 1px `--color-band-line` 구분선.
  - **아래 줄**: 설명 영역(`tactic-desc`)이 저장 버튼 왼쪽까지 바 폭을 모두 쓴다.
  - **저장 버튼**은 두 줄 높이 전체(지금처럼 오른쪽 끝).
  - **바 높이 136px → 180px** (TODO 잠정, 처음 안 168px에서 위 줄과 함께 +12 — 위 줄 52 + 구분선 + 설명 최대 6줄 + 위아래 여백). 높이는 고정 — 내용에 맞춰 바뀌면 전술을 고를 때마다 위 필드가 출렁인다.
  - 30초 창·전투 준비·덱 편집 모두 같은 배치.
- ~~리더 블록(`leader-summary`: 왕관·`리더`·이름·효과 이름 3줄, 폭 180px)~~ 삭제 (사용자 2026-11-26 — 필드 이름표의 왕관으로 누가 리더인지 보이고 설명에 효과 줄이 있어 중복, 설명 영역이 좁아졌다). 블록을 눌러 리더를 선택하던 동작도 없어진다.
- 설명 영역(`tactic-desc`)의 항목 3개 = 기동 → 운영 → 리더 순(드롭다운 순서와 같음). 항목마다 **앞에 무엇에 대한 설명인지 표시**를 붙인다 (사용자 2026-11-26):
  - 기동·운영: **글자 배지** `기동`·`운영` — 글자 12px(TODO 잠정), `--color-on-band-soft` 글자, 1px `--color-band-line` 테두리, 좌우 안쪽 여백 4px, 모서리 2px. 전술 아이콘 아트가 없어서 글자 배지다(상태 아이콘을 빌리면 "이속↑" 같은 효과로 읽혀 헷갈림). 전술 아이콘 아트가 생기면 배지를 바꾼다(v2 아트 교체).
  - 리더: **금색 왕관 아이콘**(`icon_crown.png`) 16×16px.
  - 표시와 글자 사이 6px. 글자가 두 줄이 되면 둘째 줄은 글자 시작 위치에 맞춘다(표시 아래로 들어가지 않음). 표시는 첫 줄 높이에 맞춘다.
- 구조: `tactic-desc`를 Label 하나에서 **항목 줄 3개**(가로 `VisualElement` = 표시 + Label)로 바꾼다. 내용이 없는 항목 줄은 숨긴다(라인업이 비면 리더 줄 없음, 전술 데이터가 없으면 team-tactics §8.3 규칙대로 이름만).
- 한 항목 최대 2줄 → 모두 최대 6줄(바 폭을 거의 다 쓰므로 대부분 한 줄). 바 높이는 위 180px.
- 갱신 시점: 기존 `RefreshTacticBar` 한 곳(전술·리더·라인업 변경, 30초 창 리더 교체).

### 8.2 30초 창 (TacticEdit 모드) (2026-11-26 개정)
- 리더는 아래 바 `리더` 드롭다운으로 언제든 바꾼다(§6.3·§8.1). 목록 = 라인업 전원, 쓰러진 영웅은 회색 ` (쓰러짐)`이고 고르면 거부 + 토스트(§8.1, Q-L10).
- 창에 들어올 때 리더가 쓰러져 자동 교체됐으면(`MatchController.LeaderAutoReplaced`) 화면이 열릴 때 토스트 1번: `리더가 쓰러져 {영웅 이름}이(가) 리더가 됐습니다` (기존 편성 화면 토스트 경로).
- ~~`임시 리더로 지정` 버튼, 반투명 후보 칩, 흐린 `리더`·`임시 리더` 라벨, 리더 블록의 `고르세요` 안내~~ 삭제(2026-11-26).

### 8.3 전투 중 왕관 (design D9)
- 양 팀 리더의 HP 바 왼쪽 왕관은 지금 그대로 `LeaderHeroId`를 매 프레임 읽는다 → 30초 창에서 바뀐 리더로 자동으로 옮겨 간다.
- ~~임시 리더 왕관 = 은색 `#C9D1D9`, 회색 사본 `icon_crown_grey.png`~~ 삭제 (2026-11-26 — "임시 리더" 구분이 없어져 왕관은 원본 금색 하나). 지울 것: `Editor/CrownGreyGenerator.cs`(메뉴), `MatchLauncher._leaderCrownGreySprite`, `TacticVfxView`의 은색 분기, USS `leader-crown-icon--interim`. **`icon_crown_grey.png`는 사용자가 Editor에서 삭제**(`.meta`를 같이 지우기 위해 — 손으로 지우지 않는다).
- 적 리더 효과 이름은 띄우지 않는다(D8). 아래 표시는 **일어난 일**만 보여 준다(이름 없음) — 양 팀 모두.

### 8.3.1 효과별 전투 중 표시 (✅ Q-L5, 2026-11-25)
> 원칙: 리더 효과 8종 모두 전투 중에 무엇이든 보인다.

| 효과 | 표시 | 구현 |
|---|---|---|
| 선봉 맹세 | 근접 아군 "주는 피해↑" 아이콘 | 리더 주는 항이 `GivenTeamSum`에 들어감(영웅 자신 기준 조건) |
| 기선 제압 | 10초 동안 "주는 피해↑" + "이속↑" | 위 + 아이콘 규칙의 이속 곱에 `LeaderMoveMul` 포함 |
| 깃발 아래로 | 반경 안 아군 "받는 피해↓" (반경을 드나들면 켜졌다 꺼짐) | 리더 받는 항이 받는 곱 `TakenProduct`에 들어감(영웅 위치 기준) |
| 수호 맹세 | 3초 동안 "받는 피해↓" + 발동 순간 떠오르는 글자 **`수호`** | 받는 곱(아이콘) + `OnLeaderProc(GuardOath, subject = 발동한 아군)` → 그 아군 위 글자 |
| 축복 | **새 아이콘 "받는 치유↑"** | `StatusIcon.HealReceivedUp = 8` (버프, 마지막 칸) — 리더 팀 + 리더 생존 + 축복이면 켬 |
| 전리품 사냥꾼 | 회복 숫자 **`+N`** (기존 초록 회복 숫자) | `OnLeaderEffect(KillHeal, subject = 처치한 아군, 실제 회복량)` → 그 아군 `ShowHeal` (회복 0.5 미만은 기존 규칙대로 생략) |
| 마력 순환 (2026-11-25, 연쇄 마법 대체) | 시전자 위 떠오르는 글자 **`쿨다운↓`** | `OnLeaderProc(SkillCastRefund, subject = 시전자)` → 그 시전자 위 글자 |
| 사냥 본능 | 피해 숫자 옆 **주황 `+N`** (§8.3.2) | `AttackResult.BonusDamage` |

- 상태 아이콘 아트: `HealReceivedUp` 자리 표시 아이콘은 `FantasyManager/Art/Generate Status Icon Placeholders` 메뉴에 추가해 만든다(파일 이름 규칙 그대로). `MatchLauncher._statusIconSprites` 배열 9칸 — **사용자 Editor 작업**(배열 늘리고 스프라이트 끌어 넣기, 새 칸은 0으로 채워지므로 확인).
- 떠오르는 글자 `수호`·`쿨다운↓`: `FloatingTextKind.LeaderProc` 신규 — 흰색 글자, 크기는 기존 회복 숫자와 같음(TODO 잠정). 뷰는 `MatchViewObserver`가 `ILeaderObserver`도 구현해 받는다.

### 8.3.2 대상별 보너스 분리 표시 — 주황 `+N` (✅ 2026-11-25)
- 대상: **대상에 따라 달라지는 주는 항**만 — 일점사 보너스(team-tactics §3.4)와 사냥 본능. 상시 버프(선봉 맹세, 강행군 등)는 분리하지 않는다(아이콘으로 보임, 모든 숫자에 `+N`이 붙는 것을 막음).
- sim: `AttackResult`에 `float BonusDamage` (관찰 전용, sim이 읽지 않음). 피해 배율을 적용하는 곳(기본 공격 `ApplyHit`, 스킬 피해)에서 `BonusDamage = 굴린 피해 × (일점사 보너스 항 + 사냥 본능 항) × 받는 곱`(§7.2의 받는 곱과 같은 값) — 받는 쪽 감소가 보너스 몫에도 같은 비율로 걸리므로 보너스는 최종 피해를 넘지 않는다(2026-11-25 개정 — 곱 공식으로 바뀌며 "잘린 경우 min" 규칙은 필요 없어짐). 안전장치로 `0 ≤ BonusDamage ≤ 최종 피해`로 자른다(데이터가 음수 보너스를 줄 때 대비).
- 뷰 (2026-11-25 L3 리뷰 후 개정):
  - 표시 피해 `S` = **적용된 피해 − 보호막 흡수량** (skills §13.2 개정과 같은 기준 — 마지막 한 방은 남은 HP보다 크게 보인다).
  - 보너스 표시 `B` = `BonusDamage × S / 최종 피해` (보호막이 일부를 막았으면 같은 비율로 줄인다; 최종 피해 0이면 0). 본 숫자 = `S − B`.
  - 오른쪽에 `+round(B)` **주황 `#FF9A3C`**(USS·코드 상수 하나), 본 숫자의 0.75배 크기. `round(B) < 1`이면 붙이지 않고 **본 숫자 = `S` 그대로**(보너스를 빼지 않는다).
  - 예: 남은 HP 25인 적에게 최종 120(보너스 20) → `100 +20`. 보호막이 60을 막음 → `S` 60 → `50 +10`. 회피·보호막 전부 흡수 표시는 기존 그대로(보너스 없음).
- 지속 피해(DoT)는 분리하지 않는다(v1, `OnDotTick` 경로). 일점사는 원래 DoT에 적용되지 않으므로 해당되는 것은 사냥 본능의 DoT 몫뿐.
- 양 팀 모두 표시(D8·team-tactics Q6 — 이름 비공개, 효과 표시).
- 리더 기여 집계(§8.6)의 사냥 본능 "늘어난 피해"는 같은 계산을 쓴다(사냥 본능 몫만).

### 8.4 컬렉션·영웅 상세
- 상세 화면 유전 칸(성격·기본 스킬 줄이 있는 곳)에 세 번째 줄 `리더 자질 · {DisplayName}` + 설명 한 줄.
- 인자 풀 표시(있는 경우): 성격·스킬 풀과 같은 칩 모양으로 리더 자질 풀.

### 8.5 브리딩
- 브리딩 결과 화면(`BreedingResultScreen`): 성격·기본 스킬 줄 옆에 발현된 리더 자질 한 줄.
- 자식 발현 확률 미리보기: 지금 성격·스킬에도 미리보기 표가 없다(코드 확인 2026-11-25) → v1 없음(⏸ Q-L7). design §6의 "브리딩 미리보기" 문구를 이에 맞게 고친다(§12).

### 8.6 리더 기여 집계 (design D10 — 2026-11-26 개정: 결과 화면에 표시하지 않음)
- **결과 화면에는 표시하지 않는다** (사용자 2026-11-26 — 한 판 결과에서는 의미가 약하다). 집계(`ILeaderObserver.OnLeaderEffect` → `MatchStatsCollector` 스냅샷)는 그대로 남겨 v2 통계 화면이 쓴다(§16). 아래 문구 열은 그때 쓸 기록.
- 관찰 전용 인터페이스 `ILeaderObserver` (2026-11-25 L2 리뷰 후 개정 — 화면이 글자를 띄울 영웅을 알아야 함):
  - `OnLeaderEffect(HeroCombatant leader, HeroCombatant subject, LeaderEffectType type, float amount)` — 기여 수치(결과 화면 집계). 매 피해·회복·환급마다.
  - `OnLeaderProc(HeroCombatant leader, HeroCombatant subject, LeaderEffectType type)` — **발동 순간** 한 번(떠오르는 글자용): 수호 맹세 발동, 전리품 회복, 마력 순환(연쇄 마법도 같음) 쿨 감소. 피해 배율형 효과는 발동 이벤트가 없다.
  - **실제로 바뀐 게 없으면 발동 이벤트를 보내지 않는다** (사용자 2026-11-25): 전리품 회복량 = 0(체력이 가득 참), 마력 순환·연쇄 마법으로 줄인 쿨다운 = 0(이미 0)이면 `OnLeaderProc` 없음 → 화면에 글자가 뜨지 않는다. `OnLeaderEffect`(집계)는 0이어도 보낸다(합계에 영향 없음).
  - `subject` = 효과가 일어난 영웅: 수호 맹세 = 발동한 아군, 전리품 사냥꾼 = 처치한 아군, 마력 순환·연쇄 마법 = 시전자, 축복 = 치유받은 아군, 주는 피해형(선봉 맹세·기선 제압·사냥 본능) = 공격자, 받는 피해형(깃발 아래로·수호 맹세 감소) = 맞은 아군.
  - 관찰자가 `ILeaderObserver`도 구현하면 sim이 부른다(`ISkillObserver`와 같은 캐스트 방식, `CompositeSimObserver`가 전달). sim 상태를 바꾸지 않는다. 서버 재시뮬은 null.
- 효과별로 세는 값 (§7.2 공식 기준, `r` = 굴린 피해, `G` = 주는 합, `T` = 받는 곱, 문구 = v2 통계 화면용 기록):

| 효과 | amount | 결과 화면 문구 |
|---|---|---|
| 선봉 맹세·기선 제압·사냥 본능 | 리더 주는 항이 더한 피해 = `r × 리더 주는 항 × T` | `늘어난 피해 {N}` |
| 깃발 아래로·수호 맹세 | 리더 받는 항이 줄인 피해 = (리더 받는 항이 없을 때의 피해) − (실제 피해) = `r × max(0,1+G) × T_리더 제외 × (1 − max(0, 1 + 리더 받는 항))` | `막은 피해 {N}` |
| 전리품 사냥꾼 | 실제 회복량(`Heal` 반환값) | `회복 {N}` |
| 축복 | 늘어난 회복량 = 배율 적용 회복 − 배율 없는 회복(상한 반영 후) | `늘어난 치유 {N}` |
| 마력 순환 (연쇄 마법도 같음) | 줄인 쿨다운 초 | `쿨다운 {N}초 단축` |

- "굴린 피해" = 배율 적용 전 값.
- `MatchStatsCollector`는 **Team0 리더만** 센다(D8 — 적 리더 기여는 표시하지 않음). 리더별로 따로 모은다(경기 중 리더가 바뀌면 리더마다 한 줄).
- **줄이 생기는 규칙** (2026-11-25): 라운드 시작 때 살아 있고 리더 효과(`LeaderTrait`)가 있는 Team0 리더마다 한 줄(기여 0이어도). (2026-11-26: 줄의 임시 여부 칸 삭제.) 리더 효과가 없는 리더(없는 ID·잘못된 효과 이름)는 줄이 없고 경고 로그만 남는다 — 데이터 검증기(progress "다음 할 일")가 이런 데이터를 막는다는 전제.
- ~~결과 화면: 기존 통계 칸 아래 `리더 효과` 소제목 + 리더마다 한 줄~~ 삭제(2026-11-26). 결과 화면은 리더 이전과 같다.

## 9. 라이프사이클 · 이벤트 · 통신

### 9.1 라이프사이클
```
[출생] 가챠·영입·시작 지급 → InitializeFirstGen → LeaderTraitPool [L,L], Expressed 고정        ← 영구(세이브)
[출생] 브리딩 → 풀 합치기 + 발현 추첨(맨 끝)                                                  ← 영구(세이브)
[덱]   편성 화면 → draft.LeaderHeroId → DeckPresetService.Save(§5.3 정리)                    ← 영구(세이브)
[조립] MatchAssembler.Build → TeamTactics.LeaderHeroId + HeroCombatant.LeaderTrait            ← 경기 수명
[라운드] CombatSimulation 생성자 → LeaderSide(살아 있는 리더) + 라운드 필드 리셋               ← 라운드 수명
[창]   TacticEdit 진입 → 쓰러진 리더 자동 교체(두 팀) → 플레이어 SetLeader(몇 번이든) → TeamTactics 교체 ← 경기 수명
[끝]   리더 기여 스냅샷(표시 안 함) → Match 씬 종료와 함께 버림. 덱 LeaderHeroId는 그대로
```
- 씬 경계: 리더 지정은 Lobby(덱 편집)의 세이브 → Match 씬은 기존 배틀 draft 핸드오프로 `LeaderHeroId`를 받는다(필드 하나 추가, 기존 경로 그대로).

### 9.2 이벤트 인벤토리
| 이벤트 | 발생 | 구독 | 모든 경로에서 일관? |
|---|---|---|---|
| `ILeaderObserver.OnLeaderEffect(leader, subject, type, amount)` (신규) | sim: 피해 3곳·치유·처치 훅·스킬 시전(마력 순환) | `MatchStatsCollector`(Team0 리더만), `MatchViewObserver`(양 팀, 전리품 회복 숫자) | 피해 3곳은 같은 헬퍼, 처치 훅은 `HandleKill` 한 곳 |
| `ILeaderObserver.OnLeaderProc(leader, subject, type)` (신규, 2026-11-25) | sim: 수호 맹세 발동·전리품 회복·마력 순환(연쇄 마법) 쿨 감소 순간 | `MatchViewObserver`(양 팀, 떠오르는 글자) | 발동 지점마다 1번 — 수호 맹세는 3곳 피해 직후 공통 헬퍼 |
| `AttackResult.BonusDamage` (기존 이벤트에 칸 추가) | `ApplyHit`·스킬 피해 | 뷰 피해 숫자(주황 `+N`) | 기본 공격(근접·투사체 도착)·스킬 피해 모두 같은 헬퍼에서 채움. DoT는 0 | 피해 3곳 모두 같은 헬퍼에서 부름. 처치 훅은 `HandleKill` 한 곳(기본·스킬·DoT 공통). 치유는 스킬 치유 한 곳 + 전리품 회복 한 곳 |
| `ISimObserver.OnHeroDied` (기존) | 리더 사망 포함 | 뷰(왕관은 생존을 매 프레임 읽으므로 이벤트 불필요) | 변경 없음 |
| 30초 창 리더 교체 | 창 진입 자동 교체(두 팀) / `SetLeader`(드롭다운) | 이벤트 없음 — 편성 화면은 `SetLeader` 반환 뒤 `MatchController` 값을 다시 읽고(`RefreshTacticBar`), 왕관은 매 프레임 읽음. 자동 교체 토스트는 화면이 열릴 때 `LeaderAutoReplaced`를 1번 읽음 | 자동 교체는 창 진입 한 곳(라운드 끝 정상·`DebugMatch` 강제 종료 모두 같은 경로) |
| 덱 리더 변경 | 리더 드롭다운 | 편성 화면 자기 자신(`RefreshTacticBar` — 칩·드롭다운·설명) | 라인업 변경 경로(빼기·교체·드래그)마다 `RefreshTacticBar`가 이미 칩·목록을 다시 그림 |

### 9.3 통신 패턴
- 덱 → 경기: 저장된 `DeckPresetData` → 배틀 draft 복사 → `MatchAssembler.Build(..., leaderHeroId)` (기존 핸드오프).
- 경기 → 30초 창 UI: `MatchController` 읽기 전용 속성(현재 리더 ID `LeaderIdOf`, `LeaderAutoReplaced`) + 명령 `SetLeader` (`FormationScreen` 생성 인자 `SetLeader` 콜백 — 이전 `SetInterimLeader`).
- sim → 집계: 관찰자(`MatchStatsCollector`) → `Snapshot`의 리더 기여 줄. 결과 화면은 읽지 않는다(2026-11-26).

## 10. 측정 (Explicit 테스트, CI 아님)

### 10.1 리더 효과 개별 확인 — `LeaderTraitExperiment`
- 대전: team-tactics §12와 같은 4개 대전(근접 미러, 원거리 미러, 근접 대 원거리, 혼성) × 리더 효과 8종 × {리더 효과 있음 vs 같은 조합 리더 효과 없음}.
- 전술: 양 팀 기본 전술(강행군·일점사) 고정.
- 판정(TODO 잠정, 2026-11-25 개정): 효과 있음 쪽 승률이 **같은 대전의 효과 없음 기준 칸 대비 ±8%p 이내** → 통과(4개 대전 모두). 미러 대전에서는 기준이 50%라 42~58%와 같다. 비대칭 대전(근접 vs 원거리 등)은 조합 차이로 기준이 50%가 아니어서 차이로 본다.
- 측정 방식: 효과는 원래 리더에게만 준다. 리더가 쓰러지면 그 판은 효과 없이 진행(리더 교체 없음) — 효과 하나의 영향만 잰다. 리더 자동 교체 규칙은 §10.2에서 확인 (사용자 2026-11-25). 벗어난 효과는 수치를 줄이거나 늘려 다시 잰다(효과마다 최대 2회).
- 칸 수와 예상 시간은 실행 전에 다시 세서 알린다.

### 10.1.1 1차 결과와 수치 변형 측정 (2026-11-26)
- 1차(잠정 수치): 8종 중 6종이 대조 대비 +7 ~ +33%p로 초과(깃발 아래로 최대 +33), 연쇄 마법·축복은 ±2%p로 효과 거의 없음 → 연쇄 마법은 마력 순환(§7.4.1)으로 교체(사용자), 나머지는 수치 변형 측정으로 다시 정한다. 결과 = `Logs/cli/leader-effects.md`.
- 변형 측정 `RunLeaderTraitVariants`: 효과마다 후보 3개 × 4개 대전(+ 대조 4칸) ≈ 100칸(약 5분). 판정은 §10.1과 같다. 4개 대전 모두 통과하는 후보 중 대조 대비 차이가 가장 큰 값(효과가 느껴지는 쪽)을 추천하고, 사용자가 확정한다. "차이" = 4개 대전 평균 Δ(부호 포함 — 버프이므로 클수록 체감). 통과하는 후보가 없으면 최대 |Δ|가 가장 작은 후보를 "가장 가까운 값"으로 보여 준다(2026-11-26 구현 기록).

| 효과 | 1차 | 후보 |
|---|---|---|
| 선봉 맹세 | +8% | +3 / +4 / +5% |
| 기선 제압 | 10초, 이속 20%·피해 10% | 10%·5% / 15%·5% / 10%·3% (10초 고정) |
| 마력 순환 | (신규) | 확률 30%·감소 50% / 50%·50% / 30%·100% |
| 전리품 사냥꾼 | 10% | 4 / 5 / 6% |
| 축복 | +20% | +40 / +60 / +80% |
| 깃발 아래로 | −10% | −3 / −4 / −5% (반경 400 고정) |
| 사냥 본능 | +10% | +4 / +5 / +6% (문턱 50% 고정) |
| 수호 맹세 | −40% | −15 / −20 / −25% (문턱 30%·3초 고정) |

- **1차 변형 결과** (2026-11-26, `Logs/cli/leader-variants.md`, 칸당 300판): 통과 = 선봉 맹세 +3%, 전리품 사냥꾼 4%, 사냥 본능 +4%. 통과 후보 없음 = 기선 제압(가장 가까움 이속 10%·피해 3%, 최대 +8.3), 축복(+40%, 원거리 미러 +9.3), 깃발 아래로(−3%, 근접 vs 궁수만 5 +12), 수호 맹세(−15%, 같은 대전 +11), 마력 순환(30%·50%도 +11~18로 너무 셈).
- **2차 변형** `RunLeaderTraitVariants2` (사용자 2026-11-26): 칸당 **600판**(잡음 약 ±4%p), 통과 3종은 재확인 1칸씩, 나머지는 아래 후보. 판정·추천 규칙은 1차와 같다.

| 효과 | 2차 후보 |
|---|---|
| 선봉 맹세 | +3% (재확인) |
| 기선 제압 | 이속 10%·피해 3% / 5%·3% / 10%·2% |
| 마력 순환 | 확률 10%·감소 50% / 15%·50% / 20%·30% |
| 전리품 사냥꾼 | 4% (재확인) |
| 축복 | +25 / +30 / +35% |
| 깃발 아래로 | −1.5 / −2 / −2.5% |
| 사냥 본능 | +4% (재확인) |
| 수호 맹세 | −8 / −10 / −12% |

- **2차 결과·확정** (2026-11-26, `Logs/cli/leader-variants-2.md`, 칸당 600판): 선봉 맹세 +3%, 기선 제압 10초·이속 10%·피해 3%(경계 +8.2), 마력 순환 20%·30%, 전리품 사냥꾼 4%(경계 +8.8), 축복 +25%, 깃발 아래로 −2%, 사냥 본능 +4%, 수호 맹세 −12% → §3.1 표·`LeaderTraitTable.csv` 반영 (사용자 확정).

### 10.3 피해 공식 변경 확인 (2026-11-25 추가)
- 피해 공식이 "주는 건 합, 받는 건 곱"으로 바뀌어(team-tactics §4), team-tactics §12 측정(덧셈 방식)과 값이 조금 다르다. 전면 재측정 대신 **리더 효과 없음** 조건으로 team-tactics §12의 4개 대전 기준 칸을 한 번 다시 돌려, 11-21 결과와 비교한다.
- 판정(TODO 잠정): 전술 조합별 승률 변화 ±3%p 이내 → 통과. 넘는 조합은 사용자와 논의.
- L4 측정 시작 전에 칸 수·예상 시간을 함께 알린다.

### 10.2 일점사 재측정 — 리더 자동 교체 규칙
- (2026-11-26) 측정은 "쓰러지면 살아 있는 첫 영웅" 자동 교체로 했다. 30초 창의 자유 교체는 플레이어 선택이라 측정하지 않는다 — 결과(PASS 50.6%)는 그대로 유효. 일점사 대가를 매 라운드 다른 영웅에게 넘기는 운용의 영향은 Play Mode에서 본다.
- team-tactics §12 일점사 칸만 다시(11-21 `RunFocusFireVariants`의 +10/리더+20 열). 비교 기준 = 근접 미러 일점사 평균 51%.
- 판정(TODO 잠정): 근접 미러 일점사 평균 ≤ 54% → 통과. 넘으면 사용자와 수치 조정 논의.

## 11. 테스트 계획 (EditMode)

### 11.1 신규
- `LeaderTraitGeneticsTests`: 1세대 `[L,L]`·발현 = 캐릭터 값, 브리딩 풀 합치기, 같은 seed면 같은 자식, **기존 추첨(캐릭터·성격·스킬) 결과가 리더 자질 추가 전과 같음**, 스냅샷 필드.
  - **골든 값** (변경 전 코드에서 추출, 2026-11-25 `git stash` + batchmode): 우열 = 성격 1~7 중 3만 Recessive·나머지 Dominant, 스킬 1~7 중 2만 Recessive·나머지 Dominant. 부모 p1 = 1세대(캐릭터 1, 성격 1, 스킬 1), p2 = 1세대(캐릭터 2, 성격 3, 스킬 2), 돌연변이 0. 결과 (seed → 캐릭터/성격/스킬): `100 → 2/1/2`, `999 → 2/1/1`, `12345 → 2/1/1`, `7 → 1/1/1`, `88 → 1/3/1`, `20240918 → 1/1/1`. 새 코드에서는 부모에 리더 자질을 아무 값이나 주고 같은 세 값이 나오는지 본다. **값을 현재 코드로 다시 뽑지 않는다**(`.claude/rules/tests.md`).
- `DeckLeaderRulesTests`: 빈 ID·없는 ID·있는 ID·빈 라인업, 저장 정리.
- `LeaderRulesTests`: 효과별 항 값과 조건(근접/원거리, 경과 경계 299·300·301틱, 반경 경계 포함, HP 문턱 50% 직전·직후), 리더 사망 즉시 0, `AutoLeader`(생존 첫 영웅 / 전원 사망 null).
- `LeaderSimTests`: 리더 없음 = 기존과 비트 단위 동일(기존 골든 재사용), 전술 항 + 리더 항 덧셈 합, 전리품 회복(처치자 사망 시 없음), 연쇄 마법(스킬 처치만·범위 다중 처치 1회·DoT 처치 없음), 수호 맹세(발동 피해는 그대로·다음부터 감소·90틱·라운드당 1회·라운드 시작 30% 미만), 축복 배율·상한, 기선 제압 이속 틱 경계. 마력 순환(§7.4.1, 2026-11-26): 확률 0·1, 같은 seed 같은 결과, 강행군 배율 쿨다운, 효과 없는 팀은 난수 안 뽑음(골든 동일), 리더 사망 시 없음.
- `MatchLeaderTests` (2026-11-26, 이전 `InterimLeaderTests` — `MatchController` 경계, 순수 부분은 `LeaderRules`): 창 진입 때 쓰러진 리더 자동 교체(두 팀) + `LeaderAutoReplaced`(Team0만, 다음 창에서 리셋), **살아 있는 리더 교체 허용**, 같은 리더 다시 지정 = true·변화 없음, 다시 선택 → 마지막 값, 쓰러진 영웅·적 영웅·없는 ID·창 밖 거부(false·변화 없음), 살아 있는 적 리더는 그대로, 일점사 리더가 바뀐 리더를 따름, 덱 `LeaderHeroId`는 그대로.
- 편성 화면(`FormationScreenTests`·`LeaderBarRules` 테스트, 2026-11-26): 드롭다운 목록 글자(효과 이름 붙음·없음·같은 글자 ` (2)`), 30초 창 쓰러진 영웅 포함·회색 ` (쓰러짐)`·고르면 거부 + 토스트 + 현재 리더로 복귀(2026-11-26 Q-L10), 빈 라인업 비활성 `—`, 고르면 draft/`SetLeader`, 설명 항목 3줄의 표시 종류(배지 `기동`·`운영`, 왕관)와 빈 항목 숨김, 위 줄에 드롭다운 3개·아래 줄에 설명(요소 계층).
- `SaveMigrationTests`: schema 1 → 백업 + 새 세이브, schema 2는 그대로.
- `LeaderContributionTests`: 관찰자 amount 계산(표 §8.6), Team0만, 리더별 분리. (2026-11-26: 결과 화면 줄 테스트는 삭제, 집계 테스트는 유지.)
- `BonusDamageTests`: 일점사·사냥 본능 각각·둘 다 · 상시 버프만(0) · 잘림(`max(0,…)`) · DoT 0 · 리더 없음이면 0(비트 동일). 표시 규칙(반올림 1 미만 생략)은 `FloatingTextRules` 테스트.
- `StatusIconRulesTests`: `HealReceivedUp` 켜짐 조건, 리더 항이 들어간 주는·받는 피해 아이콘.

### 11.2 기존 테스트 정리
- `InitializeFirstGen` 시그니처 변경 → 호출하는 테스트 픽스처 갱신.
- `HeroGeneticInfo.IsValid` 조건 추가 → 손으로 만든 유효 영웅 픽스처에 `ExpressedLeaderTrait` 채움.
- team-tactics "리더 = 첫 조립 영웅" 테스트 → "덱 `LeaderHeroId` 없으면 첫 조립 영웅"으로 이름·내용 갱신.

## 12. 기존 문서 정정 (spec 확정 후, 구현 전)
- `docs/design/02-systems/genetics.md` §3: "매치마다 하나의 인자가 발현" → "태어날 때 하나의 인자가 발현되어 고정" + 리더 자질을 세 번째 풀로 언급.
- `docs/specs/team-tactics.md`: §3.4 "리더가 쓰러지면 효과 끝(후임 없음)" → "현재 리더(30초 창의 임시 리더 포함)", §7.1 리더 = 덱 리더, §8.4 리더 칩 규칙 = deck-leader §5.2, §9 일점사 표시에 "보너스 몫 주황 `+N`(deck-leader §8.3.2)" 한 줄, §9.2 아이콘 표에 `HealReceivedUp`, Q13 ✅ "deck-leader로 대체".
- `docs/design/02-systems/team-tactics.md` Q13: ✅ 대체 표기.
- `docs/specs/team-tactics.md` §8.2: 목업·"바 높이 104px, 모두 최대 4줄" → deck-leader §8.1.1(136px, 리더 항목 포함 최대 6줄)을 가리키게. (2026-11-25 반영)
- `docs/design/02-systems/deck-leader.md` §6: "브리딩 미리보기 발현 확률" → "브리딩 결과 화면에 발현 리더 자질" (미리보기 ⏸ Q-L7).
- `docs/specs/hero-data-model.md`: `HeroGeneticInfo`·`ParentSnapshot` 필드 표.
- `docs/specs/static-data-pipeline.md`: CSV 목록에 `LeaderTraitTable`.

## 13. 구현 단계 · 모델 제안
| 단계 | 내용 | 모델 제안 |
|---|---|---|
| L1 | 데이터·임포터·유전·세이브 초기화·덱 `LeaderHeroId`·`DeckLeaderRules` + 테스트 | Sonnet (정해진 기계적 작업) |
| L2 | sim 리더 효과 8종·조립·임시 리더·일점사 통합·관찰자 + 테스트 | **Opus** (결정성·sim 정확성) |
| L3 | 표시 §8 전부 | Sonnet |
| L4 | 측정 §10 | 메인 세션 + batchmode |
| L5 (2026-11-26) | Play Mode 피드백(Q-L9): 리더 드롭다운·설명 항목 표시·30초 창 자유 교체·임시 리더/은색 왕관 삭제·결과 화면 기여 줄 삭제 + 테스트 정리 | Sonnet (정해진 UI·규칙 변경, sim 무변경) |
| L5b (2026-11-26) | Play Mode 피드백(Q-L10): 아래 바 두 줄·폭, 펼친 목록 최소 폭, 스크롤바 테마, 30초 창 쓰러진 영웅 회색 표시·거부 토스트 | Sonnet |
- 각 단계 뒤 리뷰(같은 모델 기준) → CLI 컴파일·EditMode → 사용자 GO.

## 14. Mental Simulation
1. 업데이트 후 첫 실행 → 세이브 schema 1 → `save.v1.bak` 백업, 새 세이브 → 로비 → 시작 영웅 5명(그라르·리나·칼·시인·엘렌) 각자 리더 자질 = 캐릭터 값.
2. 덱 편집 → 아래 바 `리더` 드롭다운 → 목록 `오크 전사 그라르 · 선봉 맹세`, `엘프 궁수 리나 · 기선 제압`, … → 리나 → 칩이 리나로, 설명 리더 줄 `👑 기선 제압: …` → 저장 → `LeaderHeroId = 리나 HeroId`.
3. 리나를 라인업에서 빼면 → 칩이 첫 영웅 그라르로 + 토스트 `리더가 그라르(으)로 바뀌었습니다` → 저장된 리더 = 그라르. (다시 리나를 넣고 지정했다고 가정.)
4. 전투 준비 → 전투 시작 → `Build(..., leaderHeroId: 리나)` → `Team0Tactics.LeaderHeroId = 리나`, 적 = 프리셋 `LeaderSlot` 0 → 적 첫 영웅. 모든 영웅에 `LeaderTrait` 채움.
5. 1라운드 생성자 → `_lead0 = {리나, 기선 제압}` → Team0 `LeaderMoveMul = 1.1` → 틱 1~300 이속 ×1.1, 주는 피해 항 +0.03. 틱 301 시작에 `LeaderMoveMul = 1`.
6. 1라운드 40초 리나가 투사체에 쓰러짐 → `HandleKill` → 리더 효과 처치 훅은 killer(적) 쪽이라 무관 → 이후 Team0 리더 항 없음(이미 10초가 지나 차이 없음).
7. 라운드 끝 → TacticEdit 진입 → 적 리더 생존 → 그대로. Team0 리더(리나) 사망 → 즉시 `AutoLeader` = 그라르(살아 있는 첫 영웅) → `Team0Tactics = WithLeader(그라르)`, `LeaderAutoReplaced = true` → 편성 화면이 열리며 토스트 `리더가 쓰러져 오크 전사 그라르이(가) 리더가 됐습니다`, 칩·드롭다운 = 그라르.
8. 사용자가 드롭다운에서 엘렌 → `SetLeader(엘렌)` → true → 칩·설명 리더 줄이 엘렌(축복)으로.
9. 준비 완료 → `EndTacticEdit`(리더 할 일 없음) → 2라운드 생성자 → `_lead0 = {엘렌, 축복}` → 2라운드 동안 Team0 받는 치유 ×1.25. 운영이 일점사라면 일점사 리더도 엘렌.
10. 2라운드 끝 → 엘렌 생존, 적 근접이 많아 보임 → 창에서 엘렌이 살아 있어도 드롭다운으로 그라르 → 3라운드 리더 = 그라르(선봉 맹세). 자동 교체가 없었으므로 토스트 없음.
10a. 경기 종료 → 결과 화면에 리더 줄 없음. `MatchStatsCollector` 스냅샷에는 리나·엘렌·그라르 기여가 리더별로 남는다(표시 안 함).
11. 로비 → 덱 리더는 여전히 리나.
- 빈칸 점검:
  - (a) 8번을 안 했으면 → 창 진입 때 정해진 그라르 그대로 → 2라운드 리더 = 그라르(선봉 맹세).
  - (b) 2라운드에 엘렌도 쓰러지면 → 3라운드 전 창 진입 때 다시 자동 교체 + 토스트.
  - (c) 덱에 리더로 지정한 영웅이 컬렉션에서 삭제(브리딩 재료) → 조립에서 빠짐 → 조립된 첫 영웅(§6.1). 저장된 덱은 다음 저장 때 정리(§5.3).
  - (d) `DebugMatch` "End Round Now"(강제 종료)도 일반 라운드 끝 경로를 타므로 7번과 같다.
  - (e) 적 리더가 1라운드에 쓰러지면 → 창 진입 때 적 살아 있는 첫 영웅으로 → 플레이어에게는 왕관이 옮겨 가는 것만 보인다.
  - (f) 목록을 연 채로 상태가 바뀌는 경우(창이 끝나 전투로 넘어감) → `SetLeader`가 창 밖이라 false, 아무것도 안 바뀜.

## 15. Open Questions
> **막는 항목 없음** (Q-L1~3·Q-L5 ✅ 사용자 2026-11-25, Q-L9 ✅ 2026-11-26).

- ✅ **Q-L1 효과 수치 칸 수** — `Param3` 칸 추가. 기선 제압 = (초, 이속, 피해), 수호 맹세 = (문턱, 초, 감소량) 전부 데이터(§3.1).
- ✅ **Q-L2 수호 맹세 — 라운드 시작 때 이미 30% 미만** — 그 라운드 첫 피해를 받는 순간 발동(§7.6).
- ✅ **Q-L3 측정 합격선** — 리더 효과 개별 42~58%, 일점사 근접 미러 평균 ≤ 54%로 시작, 결과를 보고 조정(§10).
- ⏸ **Q-L4 연쇄 마법 — DoT 처치 포함** — v1 제외(스킬 피해 부분 처치만). 다시 볼 시점 = DoT 스킬을 가진 마법사가 생길 때.
- ✅ **Q-L5 효과 표시** (사용자 2026-11-25) — 축복 아이콘 추가 + 순간 글자(`수호`·`쿨다운↓`·회복 `+N`) + 대상별 보너스(일점사·사냥 본능) 주황 `+N` 분리 표시(§8.3.1·§8.3.2).
- ✅ **Q-L8 L2 리뷰 결정** (사용자 2026-11-25): (1) `ILeaderObserver`에 대상 영웅 + 발동 이벤트 분리(§8.6) (2) 피해 공식 "주는 건 합, 받는 건 곱"(§7.2, team-tactics §4, ADR) → 주황 `+N`은 받는 곱이 같이 걸려 최종 피해를 넘지 않음(§8.3.2) (3) 연쇄 마법 P1 0~1 제한 + Warn(§7.4), 데이터 범위 검사는 별도 데이터 검증기 과제 (4) 리더 효과 없는 리더 = 결과 줄 없음 + Warn, 검증기가 막음(§8.6) (5) 전리품 사냥꾼 처치마다 회복(§7.4) (6) 미러 적 리더 = 첫 영웅(§6.1).
- ⏸ **Q-L7 브리딩 자식 발현 확률 미리보기** — 성격·스킬·리더 자질 모두 없음. 다시 볼 시점 = 브리딩 UX 개선(가계도 UX, genetics §10) 때.
- ⏸ **Q-L6 결과 화면 적 리더 기여** — v1 비표시(D8). 다시 볼 시점 = 리플레이·전투 분석 기능(v2).
- ✅ **Q-L9 L3 Play Mode 피드백** (사용자 2026-11-26): (1) 아래 바 리더 블록 삭제(§8.1.1) (2) 리더 지정 = 아래 바 `리더` 드롭다운, 팝업 지정 버튼 삭제(§8.1) — 기각: `리더 지정` 버튼 → 영웅 탭(선택 모드 상태 필요), 왕관 끌어 놓기(알아채기 어려움) (3) 30초 창에서 살아 있는 리더도 교체, "임시 리더" 구분·은색 왕관 삭제, 쓰러진 리더는 창 진입 때 자동 교체 + 토스트(§6.3·§8.2·§8.3) — 교체 횟수 제한 없음(플레이해 보고 판단) (4) 결과 화면 리더 기여 줄 삭제, 집계는 v2 통계 화면용으로 유지(§8.6) (5) 설명 항목 앞 표시 — 기동·운영 글자 배지, 리더 금색 왕관(§8.1.1).
- ✅ **Q-L10 L5 Play Mode 피드백** (사용자 2026-11-26): (1) 아래 바 두 줄 — 위 드롭다운 3개, 아래 설명 전체 폭, 높이 180px(§8.1.1) — 리더 드롭다운 260px, 펼친 목록 최소 380px(§8.1 — 내용에 맞춤은 시도 후 보류) (2) 스크롤바 게임 스타일 — 패널 테마에서 모든 스크롤에 적용(team-tactics §8.2) (3) 30초 창 리더 목록에 쓰러진 영웅도 회색 ` (쓰러짐)`으로 보이고 고르면 거부 + 토스트(§8.1·§8.2) — 항목 단위 비활성은 `DropdownField`가 지원하지 않아 이 방식(직접 만든 목록은 비용이 커 기각).
- ✅ 리더 지정·효과·사망 대가·자동 지정·세이브 초기화·비공개 = design D1~D10 (D5·D6·D9·D10은 2026-11-26 개정, Q-L9).

## 16. v2 backlog
- [v2] 서버 재시뮬 입력에 30초 창 리더 교체(라운드별 리더 ID) 포함 — 지금은 `MatchController` 값이라 서버가 30초 창 선택을 알아야 한다.
- [v2] 적 AI 리더 교체 — 지금 적은 리더가 쓰러졌을 때만 바꾼다. 상황(상대 조합·남은 영웅)을 보고 리더를 바꾸는 AI (Q-L9).
- [v2] 통계 화면 — 리더 기여(§8.6 집계와 문구 열)를 경기 누적으로 보여 준다 (Q-L9).
- [v2] 전술 아이콘 아트 — 설명 영역 `기동`·`운영` 글자 배지 교체(§8.1.1).
- [v2] 펼친 드롭다운 목록 폭을 내용에 맞춤(지금 = 모든 목록 최소 380px, §8.1).
- [v2] 카탈로그 미배정 효과 구현 — 캐릭터 추가 때 (design ⏸Q9).
- [v2] 리더 자질 돌연변이·인자 강도 (design Q5·Q6).
- [v2] 적 리더 기여 표시·리플레이 (Q-L6).

## 구현 상태
- 2026-11-25: spec 초안.
- 2026-11-26: Q-L9 개정(L3 Play Mode 피드백) → L5 구현(EditMode 실패 0).
- 2026-11-26: Q-L10 개정(L5 Play Mode 피드백) — L5b 구현 대기.
