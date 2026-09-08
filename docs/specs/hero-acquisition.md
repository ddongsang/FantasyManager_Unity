# 영웅 획득 (가챠 / 영입) 구현 명세

> design: `docs/design/02-systems/hero-acquisition.md` (완결 2026-07-15). 순서 = **가챠 먼저, 영입 순**.
> 의존 인프라: `UHeroCollectionSubsystem`(AddHero) / `UPlayerInfoSubsystem`(Gold·자원·델리게이트) / `UGeneticsSubsystem`(1세대 생성 로직) / `UBreedingSlotSubsystem`(타이머 슬롯 패턴) / `UGameDataSubsystem`(테이블) / `FantasyManagerSave`(공유 슬롯) / `UGeneticsCheatManager`(치트).
> 작성: 2026-07-15.

## 0. 목표 / 범위 (v1 골격)
- **가챠**: 단일 배너(데이터 드리븐 파이프라인, 데이터는 1개), 등급(N/R/SR/SSR) 확률 **1뽑/10뽑**, **공용 티켓**(치트/무료 지급), 천장 **60 SSR / 120 rate-up 캐릭**, 즉시 결과.
- **영입**: 태그(**클래스+성격**) 선택 → **타이머**(브리딩 슬롯 패턴) → 등급 가중 랜덤. **Gold 시작 + 보석 시간단축**.
- 두 경로 **별도 풀 테이블 + 별도 확률**. 산출물 = 1세대 동형접합, **기존 `AddHero`(+Save) 재사용**.
- 로비 진입점 2개(**기존 `ULobbyMenuWidget` 버튼 재사용**) + 최소 결과 UI.

**범위 외 (v2, design §9)**: 돌파/중복 정식 처리(v1 = 그냥 컬렉션 추가), 보석 현금 구매, 다중 배너 데이터, 한정 배너 전용 티켓, 명일방주식 시간-등급 확률, 영웅 기획/경제 밸런스/상점.

## 1. 파일/폴더 구조

```
Source/FantasyManager/Public|Private/Acquisition/          [신규 폴더]
  AcquisitionTypes.h        — EHeroGrade + FGachaPullResult 등 공용
  GachaSubsystem.h/.cpp     — UGachaSubsystem (뽑기 로직 + 천장)
  RecruitSlotSubsystem.h/.cpp — URecruitSlotSubsystem (태그 모집 + 타이머, 브리딩 슬롯 미러)
  RecruitSlot.h             — FRecruitSlot (BreedingSlot 미러)

[확장]
  Hero/HeroCollectionSubsystem 또는 Genetics/GeneticsSubsystem — CreateFirstGenHero(CharacterId) 추출(공용화)
  Player/PlayerInfoSubsystem — Gem(int64) + GachaTicket(int32) + Add/Deduct + 델리게이트 + Save
  Data/GameDataSubsystem — 신규 테이블 등록(GachaPool/RecruitPool/GachaBanner/RecruitTag)
  Save/FantasyManagerSaveGame — Gem/Ticket/PityCounter/RecruitSlots 필드
  Genetics/GeneticsCheatManager — Cheat_AddTicket/AddGem/Gacha/Recruit/DumpPity

Source/.../UI/Acquisition/                                 [신규]
  GachaScreenWidget / GachaBannerEntryWidget(ListView 엔트리) / GachaResultWidget
  RecruitScreenWidget / RecruitSlotWidget

Content/Data/  GachaBannerTable.csv / GachaBannerCharTable.csv / RecruitPoolTable.csv / RecruitTimeTable.csv / RecruitTagTable.csv
Content/UI/... WBP_GachaScreen / WBP_GachaBannerEntry / WBP_GachaResult / WBP_RecruitScreen  (사용자 editor)
```

## 2. 데이터 모델

### 2.1 등급 enum
`EHeroGrade : uint8 { N, R, SR, SSR }` — `Acquisition/AcquisitionTypes.h`(도메인 인라인). UMETA 한국어 라벨.

### 2.2 csv 테이블 (RowName int32, §9 컨벤션)

**가챠 — 캐릭터별 직접 확률** (design §1.1, 2단계 폐기):
- **GachaBannerTable**: `BannerId`(int32) · `DisplayName`(FText) · `RateUpCharacterId`(int32, 120천장 대상) · `PeriodStart/End`(선택). **배너 메타 only** (등급 확률 컬럼 없음). **v1 = 1행**.
- **GachaBannerCharTable**: `BannerId`(int32) · `CharacterId`(int32) · `Grade`(EHeroGrade, 표시·천장 메타) · `Probability`(float, **이 캐릭터가 뽑힐 직접 확률 %**). 배너당 여러 행. **한 배너 행들의 Probability 합 = 100%** (뽑기 = 이 확률로 캐릭터 직접 추첨, 공지값 그대로). GachaPoolTable 대체.

**영입 — 태그 편향 단일 추첨 + 등급 편향 랜덤 시간** (design §1.2 개정 2026-07-15):
- **RecruitPoolTable**: `CharacterId` · `Grade`(EHeroGrade, 메타) · `Weight`(뽑힐 상대 가중치) · `Tags`(FString, `|` 구분 — 예 `"Class_Warrior|Pers_Aggressive"`). = 영입 전용 목록. **뽑기 = 이 테이블 전체를 Weight+태그가중으로 1회 추첨**(등급 중간 단계 없음, 가챠 직접확률과 유사하되 태그 가중).
- **RecruitTimeTable**: `Grade`(EHeroGrade) · `DurationSeconds`(int32) · `Weight`(float). **등급별 대기시간 버킷**(등급당 여러 행). 뽑힌 캐릭터의 Grade로 이 테이블 행들을 Weight 가중 추첨 → 대기 시간. **고등급 행일수록 긴 DurationSeconds에 Weight 몰아** "고등급=긴 시간 확률↑, 단 완전 결정 아님"(짧은 SSR도 가능) 구현. `RecruitGradeRateTable` 대체.
- **RecruitTagTable**: `TagId`(int32) · `TagToken`(FName, RecruitPool.Tags 매칭) · `DisplayName`(FText) · `Category`(FString: `Class`/`Personality`). 영입 UI 태그 버튼 소스.

- **ConstantTable 신규 키**: `Gacha_Pity_SSR_Count`(60) · `Gacha_Pity_RateUp_Count`(120) · `Gacha_TenPull_MinGrade`(SR — 10뽑 보장) · `Gacha_Ticket_Cost_Single`(1)/`_Ten`(10) · `Recruit_Slot_Count`(**3**) · `Recruit_Gold_Cost`(잠정) · `Recruit_TagBias_Multiplier`(잠정, 태그 매칭 가중치 배수) · `Player_Initial_Gem`/`_Ticket`(테스트 초기값).

> 확률(캐릭터 Weight·등급별 시간 버킷)·태그 가중치·풀 구성 실제 값 = **영웅/경제 밸런스 기획**(design §7). 여기선 잠정값 + TODO. (시간 = 결과의 일부라 플레이어가 안 고름 → 시간-티어 선택 UI 없음.)

### 2.3 화폐 확장 (`UPlayerInfoSubsystem`)
Gold 패턴 미러: `int64 Gem` + `int32 GachaTicket` UPROPERTY + `AddGem/DeductGem`, `AddTicket/DeductTicket` + `FOnGemChanged`/`FOnTicketChanged` 델리게이트(로비 자원 표시 갱신) + `SaveToFile/LoadFromFile`에 필드 추가 + `ApplyNewPlayerDefaults`에 초기값. (보석 현금 구매는 v2 — v1은 치트/무료 지급.)

### 2.4 Save 확장 (`FantasyManagerSaveGame`)
`Gem`/`GachaTicket`(PlayerInfo) · `GachaPityCounter`(int32, 마지막 SSR 이후 뽑기 수) · `GachaRateUpCounter`(int32, 120 천장) · `RecruitSlots`(TArray<FRecruitSlot>). 공유 슬롯 `FantasyManagerSlot0`.

## 3. 가챠 서브시스템 (`UGachaSubsystem`, GameInstanceSubsystem)

### 3.1 뽑기 흐름 `PullGacha(int32 BannerId, int32 Count)` (Count = 1 또는 10)
각 뽑기마다 (**캐릭터 직접 확률 1단 추첨**, design §1.1):
1. **캐릭터 추첨** — 배너의 GachaBannerCharTable 행들을 `Probability`(%) 가중으로 **캐릭터 직접 추첨**. (등급 중간 단계 없음 — 공지 확률 = 이 값 그대로.) **천장 override**: `PityCounter+1 >= 60`이면 **SSR-grade 행들 중에서만** 추첨(카운터 리셋). `RateUpCounter+1 >= 120`이면 배너 `RateUpCharacterId` 강제.
   - **동시 도달 tie-break (결정 2026-07-15)**: 한 뽑기에서 60·120 천장이 동시 도달하면 **RateUp(120) 우선** — `RateUpCharacterId`는 **SSR 등급 전제**라 RateUp 강제가 SSR 천장도 자동 충족. **단 RateUp 대상 행이 없으면(데이터 오류) SSR 천장으로 폴백**(평문 추첨으로 빠지지 않게). 데이터 로드 시 RateUpCharacterId가 SSR인지 검증 권장.
2. **영웅 생성** — `CreateFirstGenHero(CharacterId)`(§5) → `HeroColl->AddHero` + Save.
3. **카운터 갱신** — 뽑힌 캐릭터 Grade가 SSR이면 PityCounter=0, 아니면 +1. RateUpCounter +1(120에서 리셋).

**10뽑 SR+ 보장** (`Gacha_TenPull_MinGrade`, design §1.1): Count=10에서 SR 이상이 하나도 없으면 마지막 1회를 **SR+ grade 행 중에서** 재추첨.
   - **보장 재추첨 시 카운터 정합 (결정 2026-07-15)**: 교체된 마지막 뽑기 결과로 **PityCounter를 재계산** — 재추첨이 SSR이면 `PityCounter=0`(원 draw의 +1을 되돌림). SR이면 +1 유지. (교체 전 원 draw 기준으로만 카운터를 갱신하면 천장 시계가 실제 SSR 이력과 어긋난다 — reviewer HIGH 2026-07-16.)

- 티켓 차감(`Gacha_Ticket_Cost_*`) 후 Save. 반환: `TArray<FGachaPullResult>`(CharacterId + Grade + bIsNew) — 결과 UI용.
- **RNG**: `FRandomStream`(시드 = 시간/카운터 조합). v1 클라 로컬. **v2 서버 권한 재시뮬 대비 시드 저장 여부는 백로그**(결정성 시드 인프라 = combat `FCombatRng` 참고).
- **선차감/검증**: 티켓 부족 시 Warning + 빈 배열(UI가 CanAfford 선체크).

### 3.2 배너 데이터 드리븐
`GetBanners()` → GachaBannerTable 전 행을 읽어 `TArray<FGachaBannerView>`(BannerId/DisplayName/RateUp) 반환. UI ListView가 이걸로 엔트리 생성(N개 대응, v1 데이터 1행).

## 4. 영입 서브시스템 (`URecruitSlotSubsystem`, GameInstanceSubsystem)

`UBreedingSlotSubsystem` **패턴 미러**(별도 슬롯 풀 — 교배와 독립). `FRecruitSlot`(bInUse/StartTime/FinishTime + **SelectedTagIds** + **ResolvedCharacterId** + **ResolvedGrade**). 슬롯 수 = ConstantTable `Recruit_Slot_Count`(**3**). (`TimeTierId` 필드 폐기 — 플레이어가 시간 안 고름.)

### 4.1 흐름 (태그 편향 추첨 + 등급 편향 랜덤 시간, design §1.2 개정)
- `StartRecruit(int32 SlotIndex, const TArray<int32>& TagIds)` (TimeTierId 인자 폐기):
  1. Gold `CanAfford`/`DeductResources`(`Recruit_Gold_Cost`).
  2. **캐릭터 추첨 (단일 단계)** — RecruitPool **전체** 행을 `Weight` 가중, 단 **선택 태그 매칭 행은 `Recruit_TagBias_Multiplier` 배수 상승**(태그 = 유일 조건 아님, 등급 중간 단계 없음). → CharacterId + Grade(뽑힌 행의 메타) 확정.
  3. **대기 시간 추첨 (등급 편향)** — 확정된 Grade로 RecruitTimeTable의 그 등급 행들을 `Weight` 가중 추첨 → `DurationSeconds`. (고등급일수록 긴 버킷 Weight↑ = 긴 대기 확률↑, 완전 결정 아님.) `FinishTime = Now + DurationSeconds`.
  4. ResolvedCharacterId/ResolvedGrade/SelectedTagIds 슬롯 저장. Save. (**결과는 StartRecruit 시점 확정** — claim 재추첨 아님.)
- **타이머 진행**: `IsSlotReady`(BreedingSlot 미러). `SpeedUpSlot(SlotIndex, GemCost)` — 보석 차감 후 FinishTime 앞당김. **v1 = full skip (결정 2026-07-15)**: Gem→초 환율이 아직 없어(§9 경제 TODO) 보석 비용이 **즉시 완료**(FinishTime=Now)를 게이트. BreedingSlot의 비례 감소(SecondsToReduce)와 다른 v1 단순화 — 환율 도입 시 v2 재검토. **Gem 차감 성공 시 반드시 `PlayerInfo->SaveToFile()`도 호출**(슬롯 Save와 함께 — 크래시 시 "무료 스킵" 데스크 desync 방지, reviewer HIGH 2026-07-16). **UI: SpeedUp 성공 시 곧바로 ClaimRecruit까지 수행 = 즉시 완료+획득**(별도 Claim 탭 생략, 사용자 결정 2026-07-16). 자연 대기 완료는 기존대로 Claim 버튼.
- `ClaimRecruit(SlotIndex)` → **`FRecruitResult`**(CharacterId + Grade + bIsNew, `FGachaPullResult` 미러): ready면 `CreateFirstGenHero(ResolvedCharacterId)` → `AddHero`+Save, 슬롯 비움. **슬롯 clear가 ResolvedGrade를 지우므로 clear 전에 Grade를 결과에 담아 반환**(슬라이스 5 UI가 "SSR 획득!" 표시에 필요, reviewer MED 2026-07-16).

> **결과 확정 시점 주의**: 캐릭터·등급·대기시간 모두 **StartRecruit(모집 시작)** 시점에 확정해 슬롯에 저장 — claim 시점 재추첨 아님. 대기 시간은 확정된 등급에 따라 편향 추첨된 값(플레이어 선택 아님) → **긴 대기 = 좋은 결과의 soft tell**.

## 5. 1세대 영웅 생성 공용화 (`CreateFirstGenHero`)
현재 `UGeneticsSubsystem::Cheat_AddHeroImpl`에 인라인된 "CharacterTable 조회 → `InitializeFirstGen(InitialPersonalityId, InitialBasicSkillId)` → HeroInfo" 로직을 **`UGeneticsSubsystem::CreateFirstGenHero(int32 CharacterId, UObject* Outer)` → UHeroInfo\*** 로 추출. `Cheat_AddHeroImpl` / 가챠 / 영입이 공용 호출(컬렉션 등록·Save는 호출자 책임 — Cheat 패턴 유지). CharacterTable 미존재 시 Warning + nullptr.

## 6. UI (§ADR 2026-07-03 C++ base + WBP)
- **로비 진입점**: `ULobbyMenuWidget`의 기존 가챠/영입 stub 버튼 2개를 각 화면 push로 rewire(추가 진입점 여지 — 이벤트/배너 알림은 v2).
- **가챠**: `UGachaScreenWidget`(배너 `UListView` — `UGachaBannerEntryWidget` 엔트리, `GetBanners()` 바인딩) + 1뽑/10뽑 버튼(티켓 CanAfford로 enable) → `PullGacha` → `UGachaResultWidget`(결과 리스트, bIsNew 표시).
- **영입**: `URecruitScreenWidget`(RecruitTagTable 태그 버튼 토글 + 슬롯 상태/타이머 + 모집/수령/스킵 버튼). **시간-티어 선택 UI 없음**(시간은 결과의 일부, 플레이어가 안 고름 — design §1.2 개정). → `URecruitTimeTierItem`/`URecruitTimeTierEntryWidget` + `TimeTierListView` 제거.
- 자원 표시(Gold/Gem/Ticket)는 `ULobbyPlayerInfoWidget` 델리게이트 확장(OnGem/OnTicketChanged).

## 7. 라이프사이클 / 이벤트 / 통신 (Spec Writing Checklist)

**라이프사이클**: 서브시스템 3종(Gacha/RecruitSlot + PlayerInfo 확장) = `UGameInstanceSubsystem`(로비·매치 공통 생존, 매치 World 경계 무관). Save 로드 = 각 `Initialize`. RecruitSlot 타이머는 실시간(FDateTime::UtcNow) — 앱 재시작해도 진행(BreedingSlot와 동일).

**이벤트/델리게이트**:
- `OnGoldChanged`(기존) + 신규 `OnGemChanged`/`OnTicketChanged` → 로비 자원 위젯. **모든 변경 경로**(가챠 티켓 차감/영입 Gold 차감/보석 스킵/치트)가 Add/Deduct 경유 → 델리게이트 일관 broadcast(C2 패턴).
- 컬렉션 변경: `AddHero` 후 UI 갱신 필요 시 `UHeroCollectionSubsystem` 델리게이트(있으면 재사용, 없으면 v2).
- 뽑기/영입 결과는 함수 반환값으로 UI에 직접 전달(델리게이트 불요 — 동기 호출).

**통신 패턴**: UI → 서브시스템 직접 호출(BlueprintCallable), 결과 반환값. 자원/컬렉션/Save는 서브시스템이 소유. 매치 World와 무관(로비 전용).

## 8. Mental Simulation
**시나리오**: 티켓 10장 보유 → 가챠 10뽑 → 컬렉션 확인 → 로비.
1. 로비 "가챠" 버튼 → `GachaScreenWidget` push. `GetBanners()` → 배너 1개 ListView 표시.
2. "10뽑"(티켓 10 CanAfford OK) → `PullGacha(BannerId, 10)`. 각 뽑기: **캐릭터 직접 확률 추첨**(천장 카운터 확인) → `CreateFirstGenHero` → `AddHero`. 10연에 SR+ 없으면 마지막 보정. 티켓 10 차감 → `OnTicketChanged` broadcast → 로비 티켓 표시 갱신.
3. `UGachaResultWidget`에 10명 결과(등급색 + 신규 표시). → "확인" → 화면 pop.
4. 컬렉션(매치 진입 FormationTacticSetup 리스트)에 10명 추가 확인. → "wait?" 없음.

**변형 — 영입**: 태그(Warrior+Aggressive) 선택 → 모집(Gold 차감 → **태그 편향 단일 추첨**으로 캐릭터+등급 즉시 확정 → **등급 편향 랜덤**으로 대기 시간 확정 → 슬롯 저장) → 타이머 → (보석 스킵 or 대기) → 수령 → 컬렉션. 태그 매칭 캐릭 확률↑지만 태그 밖도 나올 수 있음. **긴 대기 = 좋은 결과 soft tell**(플레이어가 시간 안 고름).

**천장 확인**: SSR 없이 59뽑 → 60번째 SSR-grade 추첨 강제(PityCounter 리셋). 특정 배너 119뽑 → 120번째 RateUpCharacterId 확정.

## 9. Open Questions

**✅ 결정됨 (2026-07-15)**: 화폐 위치 = `UPlayerInfoSubsystem` 확장. 가챠 확률 = **캐릭터 직접 확률**(GachaBannerCharTable, 2단계 폐기). 영입 결과 = **태그 편향 단일 추첨**(RecruitPool Weight+태그가중). 영입 대기 시간 = **등급 편향 랜덤**(RecruitTimeTable, 고등급=긴 시간 확률↑, 완전 랜덤 아님). RecruitSlot = **3**. 10뽑 SR+ 보장 = **v1 포함**. (초안의 "플레이어가 시간 선택→등급↑" 명일방주식은 가짜 선택이라 폐기.)

**남은 (구현/밸런스)**:
- [ ] **RNG 시드 소스**: v1 로컬 `FRandomStream` 시드(시간 vs 뽑기 카운터). v2 서버 재시뮬 대비 시드 저장 여부 — 구현 시
- [ ] **RecruitSlot 시간 구간/비용, 캐릭터별 확률, 등급 확률, 태그 배수 잠정값** → 경제/영웅 밸런스 기획 (v1 TODO 잠정값)

## 10. 구현 슬라이스 (권장 순서 — 가챠 먼저)
1. **슬라이스 1 — 데이터+화폐 기반**: EHeroGrade / csv 5종 + GameDataSubsystem 등록 / PlayerInfoSubsystem Gem·Ticket 확장 + Save / `CreateFirstGenHero` 추출 / 치트(AddTicket/AddGem). **검증: 치트로 티켓 지급 + 저장/로드**.
2. **슬라이스 2 — 가챠 백엔드**: `UGachaSubsystem` PullGacha + 천장 + GetBanners + 치트 Cheat_Gacha/DumpPity. **검증: 콘솔 뽑기 → 컬렉션 등록 + 천장 로그**.
3. **슬라이스 3 — 가챠 UI**: GachaScreen/BannerEntry(ListView)/Result + 로비 버튼 rewire + 자원 위젯 델리게이트. **PIE: 로비 → 가챠 → 10뽑 → 결과 → 컬렉션**.
4. **슬라이스 4 — 영입 백엔드**: `URecruitSlotSubsystem`(브리딩 슬롯 미러) + StartRecruit/Claim/SpeedUp + 치트. **검증: 콘솔 모집 → 스킵 → 수령**.
5. **슬라이스 5 — 영입 UI**: RecruitScreen(태그/슬롯/타이머). **PIE: 로비 → 영입 → 태그 → 모집 → 수령**.

> 각 슬라이스 = ue-cpp-implementer → reviewer → 빌드 → PIE. 슬라이스 1~2는 UI 없이 치트 검증 가능.

## 11. 관련 문서
- `docs/design/02-systems/hero-acquisition.md` — design(완결)
- `docs/design/02-systems/genetics.md` §5(1세대) / §8(자원) / 브리딩 슬롯
- `docs/decisions.md` — ADR 2026-07-15(획득 방향)
- `docs/specs/genetics.md` — BreedingSlot / GeneticsSubsystem / CreateFirstGen 인프라
- `docs/specs/c2-input-ui.md` — 로비 UI / PlayerInfo 델리게이트 패턴
