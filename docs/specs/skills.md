# 12단계 — 스킬 시스템

> design: `docs/design/02-systems/skills.md` (2026-10-28 승인). 이 spec은 그 설계를 코드 구조로 옮긴다.
> 관련 spec: `combat-sim-core.md`(틱 루프)·`combat-ai.md`(3계층 AI·작전 슬롯)·`combat-projectile.md`(sim 투사체)·`genetics-breeding.md` §5(돌연변이)·`hero-visuals.md`(모델·애니·카탈로그).
> 작성 2026-10-28, Q1~Q3 결정 반영 2026-10-29, **클래스 스킬 반영 개정 2026-10-29**(영웅 1명 = 유전 스킬 + 클래스 스킬). 상태: **K1~K3 구현 완료(2026-11-02)**.

## 0. 범위

### ✅ 이번 단계
- **스킬 데이터**: `SkillTable.csv`(유전 7행 + 강화 7행 + 클래스 5행) → DTO → `IGameDataProvider`, `HeroClassTable.ClassSkillId` (§2)
- **영웅 1명 = 스킬 2칸**: 0번 = 유전 스킬, 1번 = 클래스 스킬. 쿨다운·자동 여부는 칸별, 우선순위 = 칸 순서(유전 먼저) (§4·§7·§8)
- **sim 스킬 코어**(UnityEngine-free, 결정성): 스킬 정의 해석, 효과 부품 6종(Damage/Heal/Shield/StatMod/DoT/Taunt), 상태 효과, 스킬 투사체, 쿨다운 (§3~§7)
- **발동**: 자동 사용 규칙 + 작전 슬롯 `Skill` 행동(슬롯에 있으면 자동 끔) + 아군 대상 스킬 접근 이동 (§8)
- **관찰자**: `ISkillObserver`(새 인터페이스, 기존 `ISimObserver` 무변경) (§9)
- **메뉴**: 작전 편집 `Skill` 행동 3종, 영웅 상세 스킬 이름·설명·쿨다운·강화 표시 (§10)
- **신규 영웅 3명** + 모델 색 입히기(`HeroVisualEntry.Tint`) (§11)
- **돌연변이 활성**: 강화 스킬 101~107 + `Genetics_Mutation_Rate_Percent = 0.4` (§12)
- **매치 연출**: 스킬 애니, 떠다니는 글자(스킬 이름·회복·피해), `SkillVisualCatalog` + 자리 표시 VFX, 상태 지속 VFX (§13)

### ❌ 범위 밖
- 클래스 패시브(design ⏸Q13)·장비 스킬, 마나, 캐스팅 시간·인터럽트·스턴(⏸Q7), 인자 강도 반영(⏸Q9)
- HUD 스킬 쿨다운 표시, 팔레트 텍스처 복사 방식 재색칠(design §5a 대안)
- 실제 VFX 에셋 연결 — 사용자가 무료 팩을 구한 뒤 카탈로그 칸만 채운다(⏸Q11). 이번 단계는 자리 표시 VFX로 완결.

### 0.1 이 spec이 정한 구현 선택 (design에 없던 것)
| # | 선택 | 이유 |
|---|---|---|
| S1 | **상태 효과 시간 = 정수 틱 카운트다운**(적용 시 `round(초/dt)`로 변환) | float 누적 오차 없음 → DoT 횟수가 플랫폼·배속과 무관하게 정확(4초/0.5초 = 정확히 8회). v2 서버 재시뮬에 유리 |
| S2 | **스킬 슬롯은 `WeightedPick`에 참여하지 않는다** — SlotIndex 순 첫 충족 슬롯 1개 | 스킬은 "쓸까 말까"라 가중 추첨이 필요 없음. 공격 슬롯의 RNG 흐름이 그대로 → 스킬 슬롯을 추가해도 타겟 추첨이 안 흔들림 |
| S3 | **새 관찰자 인터페이스 `ISkillObserver`**(기존 `ISimObserver` 무변경) | 기존 구현체 4개(뷰·통계·합성·테스트 가짜)를 건드리지 않음. sim은 ctor에서 `observer as ISkillObserver`로 한 번 캐스팅 |
| S4 | **투사체 스킬은 착탄 틱에 굴린다**(기본 공격은 발사 시 굴림) | 광역 대상은 착탄 시점에야 정해진다. 스킬은 기존 골든이 없으므로 굴림 시점을 맞출 필요 없음. 착탄 순서는 이미 Seq로 결정적 |
| S5 | **자동 사용 임계값 = `SkillTable` 열**(design §7의 "ConstantTable 키"에서 변경) | 스킬마다 값이 달라서(치유 70%, 도발 적 1명) 행에 두는 게 자연스럽다. design §7 같은 턴에 정정 |
| S6 | **스킬 칸 = 고정 길이 2 배열 `SkillState[] Skills`**(0 유전, 1 클래스), 우선순위 = 인덱스 순 | "유전 먼저" 규칙이 루프 순서 자체가 됨. v2 장비 스킬은 칸만 늘리면 됨(배열 길이·우선순위 표만 확장) |

---

## 1. 아키텍처 & 어셈블리

- **sim 코드**: `Assets/_Project/Scripts/Combat/Skills/`(신규 하위 폴더), 어셈블리 `FantasyManager.Combat`(변경 없음). **`using UnityEngine;` 금지**(클라·서버 공유 계약, ADR 2026-09-11). `System.Math`, `SimVec2`, `CombatRng`만.
- **DTO**: `Data/CombatTableData.cs`에 `SkillData`/`SkillTable` 추가(engine-agnostic, enum 열은 string — Data는 Combat enum 참조 불가).
- **뷰**: `Match/Visuals/`(SkillVisualCatalog·자리 표시 VFX·떠다니는 글자), `Match/MatchViewObserver.cs` 확장.
- **UI**: `UI/HeroDetail/`(스킬 표시). 작전 편집은 데이터 행 추가만으로 드롭다운에 자동 노출(`FormationScreen`이 `TacticActionData` 전체를 나열).
- **asmdef 변경 없음**: Combat·Match·UI는 이미 필요한 참조를 가진다.

### 1.1 신규 파일
```
Combat/Skills/
  SkillEnums.cs          — 스킬 enum + 파싱 (§3.1)
  SkillDef.cs            — 조립된 스킬 정의(불변, enum 굽기) + SkillEffectDef + SkillState(칸) (§3.2·§4.1)
  SkillCatalog.cs        — SkillData 행 → SkillDef 해석·조회 (§3.3)
  StatusEffect.cs        — 상태 효과 struct + StatusTicks(초→틱) + HeroCombatant(partial) 상태 적용 절반 (§5)
  SkillTargeting.cs      — 자동 사용 규칙·셀렉터 → 대상 (§8.2)
  SkillExecutor.cs       — 시전·효과 부품 적용·DoT 틱 (§6·§7)
  ISkillObserver.cs      — 스킬 관찰자 (§9)
Match/Visuals/
  SkillVisualCatalog.cs  — 스킬 ID → VFX (Addressable SO) (§13.3)
  PlaceholderVfx.cs      — 에셋 없을 때 코드로 만드는 단색 파티클 (§13.4)
  FloatingTextPool.cs    — 떠다니는 글자 풀 (MonoBehaviour, 씬 배치) (§13.2)
  StatusVfxView.cs       — 영웅별 상태 지속 VFX (§13.5)
Data/ (CSV)
  SkillTable.csv         — 신규 (§2.1)
```

### 1.2 수정 파일
- `Combat/HeroCombatant.cs` — 스킬·상태 필드, 실효 능력치, 보호막 흡수 (§4)
- `Combat/CombatSimulation.cs` — 틱 순서에 상태 틱·스킬 결정·시전·접근 이동 삽입, 스킬 투사체 (§7)
- `Combat/SimProjectile.cs` — 스킬 투사체 필드 (§6.4)
- `Combat/CombatMath.cs` — `ComputeSkillDamage` 추가(기존 `ComputeAttackResult` 무변경) (§6.1)
- `Combat/CombatantFactory.cs` — 스킬 해석·부착 (§3.4)
- `Combat/AI/AiEnums.cs` — `ActionCategory.GeneticSkill`/`ClassSkill`, `TargetSelector.Default` (§8.3)
- `Combat/AI/HeroAi.cs` — 이동 속도를 실효값으로 (§4.3)
- `Combat/AI/CombatTuning.cs` — 키 2개 (§2.3)
- `Data/CombatTableData.cs`, `Data/IGameDataProvider.cs` 구현체(`BundledJsonProvider`·`StubGameDataProvider`), `Editor/CsvToJsonImporter.cs`, `Editor/CsvTableValidator`(또는 동등 위치) — SkillTable (§2)
- `Match/MatchViewObserver.cs`, `Match/CompositeSimObserver.cs`, `Match/MatchStatsCollector.cs`, `Match/HeroView.cs`, `Match/Visuals/HeroModel.cs`, `Match/Visuals/HeroVisualCatalog.cs`, `Match/Visuals/HeroVisualPreload.cs`(또는 프리로드 지점), `Editor/HeroAnimatorBuilder.cs` (§11·§13)
- `UI/HeroDetail/HeroDetailSections.cs`, `HeroDetailScreen.cs` + 해당 UXML (§10)
- CSV: `CharacterTable`·`HeroClassTable`(`ClassSkillId`)·`GachaBannerCharTable`·`RecruitPoolTable`·`TacticActionTable`·`ConstantTable` (§2·§11·§12)
- `Data/CombatTableData.cs`(또는 `HeroClassData` 정의 위치) — `HeroClassData.ClassSkillId` 필드, 임포터 열 매핑 (§2.5)

---

## 2. 데이터

### 2.1 `SkillTable.csv` (신규)
```
---,DisplayName,Description,BaseSkillId,TargetSide,Delivery,Range,ProjectileSpeed,Radius,RadiusCenter,Cooldown,AutoRule,AutoParam,E1_Type,E1_Scope,E1_Power,E1_Duration,E1_Stat,E1_Mul,E2_Type,E2_Scope,E2_Power,E2_Duration,E2_Stat,E2_Mul
1,강타,적 하나에게 강한 일격,1,Enemy,Instant,0,0,0,Target,6,TargetInRange,0,Damage,Target,2.2,0,,1,None,Target,0,0,,1
2,화염구,착탄 지점 주변 적 모두에게 화염 피해,2,Enemy,Projectile,800,1000,150,Target,8,TargetInRange,0,Damage,Target,1.4,0,,1,None,Target,0,0,,1
3,치유,아군 하나의 체력 회복,3,Ally,Instant,600,0,0,Target,5,AllyHpBelow,70,Heal,Target,2.5,0,,1,None,Target,0,0,,1
4,방어막,아군 하나에게 피해 흡수 보호막,4,Ally,Instant,600,0,0,Target,10,AllyRecentlyAttacked,0,Shield,Target,3.0,5,,1,None,Target,0,0,,1
5,가속,잠시 이동·공격 속도 증가,5,Self,Instant,0,0,0,Caster,10,HasTarget,0,StatMod,Caster,0,4,MoveSpeed,1.4,StatMod,Caster,0,4,AttackCooldown,0.7
6,독격,일격 후 독으로 지속 피해,6,Enemy,Instant,0,0,0,Target,8,TargetInRange,0,Damage,Target,1.0,0,,1,DoT,Target,0.3,4,,1
7,도발,주변 적의 공격을 자신에게 끌어옴,7,Self,Instant,0,0,300,Caster,12,EnemiesInRadius,1,Taunt,Target,0,3,,1,StatMod,Caster,0,3,Defense,1.5
101,강타+,…,1,Enemy,Instant,0,0,0,Target,6,TargetInRange,0,Damage,Target,2.86,0,,1,None,Target,0,0,,1
… (102~107 = §12.2 규칙으로 숫자만 키움)
201,휩쓸기,주변 적을 크게 베어 넘김,201,Self,Instant,0,0,200,Caster,9,EnemiesInRadius,2,Damage,Target,1.2,0,,1,None,Target,0,0,,1
202,약점 사격,적의 약점을 쏘아 방어를 낮춤,202,Enemy,Projectile,900,0,0,Target,9,TargetInRange,0,Damage,Target,1.6,0,,1,StatMod,Target,0,4,Defense,0.7
203,서리 폭발,착탄 지점 주변 적에게 냉기 피해와 감속,203,Enemy,Projectile,800,0,200,Target,10,TargetInRange,0,Damage,Target,0.8,0,,1,StatMod,Target,0,3,MoveSpeed,0.6
204,급소 찌르기,빈틈을 찌름. 약해진 적에게 치명적,204,Enemy,Instant,0,0,0,Target,10,TargetInRange,0,Damage,Target,1.5,0,,1,None,Target,0,0,,1
205,치유의 빛,주변 아군 모두를 회복,205,Ally,Instant,300,0,300,Caster,12,AllyHpBelow,80,Heal,Target,1.2,0,,1,None,Target,0,0,,1
```
- **끝에 조건부 배율 열 4개를 덧붙인다**: `E1_BonusHpBelow,E1_BonusPower,E2_BonusHpBelow,E2_BonusPower`. 204만 `E1_BonusHpBelow=50, E1_BonusPower=2.5`, 나머지는 전부 0(= 없음). 위 예시는 가독성 때문에 이 4열을 생략했다.
- **Id 구간**: 유전 1~7 / 강화 101~107 / 클래스 201~205. 구간 규칙은 검증기가 확인한다(§2.2).
- **201 휩쓸기**: `Self` + 반경 → 대상 = 반경 안 **적**(§6.2 규칙). **205 치유의 빛**: `Ally` + `Caster` 중심 반경 300 → 대상 = 시전자 주변 아군(자신 포함). `Range = 300`이라 자동 규칙이 고른 다친 아군이 300 밖이면 접근한다(§8.4) — 그 아군이 반경 안에 들어오면 시전.
- **열 의미**
  - `BaseSkillId` — 기본 스킬은 자기 Id, 강화판은 원본 Id. 상태 효과 중첩 키·VFX 조회·"강화" 판정(`Id != BaseSkillId`)에 쓴다.
  - `TargetSide` — `Enemy` / `Ally`(자신 포함) / `Self`.
  - `Delivery` — `Instant` / `Projectile`.
  - `Range` — 0이면 시전자 기본 공격 사거리. `Self` 스킬은 무시.
  - `ProjectileSpeed` — `Projectile`만. 0이면 시전자 클래스 `ProjectileSpeed`, 그것도 0이면 `Skill_DefaultProjectileSpeed`(§2.3).
  - `Radius` > 0이면 광역. `RadiusCenter` = `Target`(주 대상 위치) / `Caster`(시전자 위치).
  - `AutoRule`/`AutoParam` — 자동 사용 규칙(§8.2).
  - 효과 부품 2칸 `E1_*`·`E2_*`: `Type` = `None`/`Damage`/`Heal`/`Shield`/`StatMod`/`DoT`/`Taunt`, `Scope` = `Target`(스킬 대상들) / `Caster`(시전자 자신), `Power`, `Duration`(초), `Stat` = `MoveSpeed`/`AttackCooldown`/`Defense`(StatMod만), `Mul`(StatMod 배율), `BonusHpBelow`(%, 0 = 없음)·`BonusPower`(Damage만 — 대상 HP 비율이 기준 **미만**이면 `Power` 대신 사용, design §5b).
- **`Description`**: 영웅 상세 표시용(§10). 강화판 설명은 원본과 같은 문장 + "(강화)"로 둔다(`TODO` 문구).
- **잠정 수치는 전부 design §5 표 그대로**(`TODO` 튜닝, design ⏸Q6).

### 2.2 DTO·로더·검증
- `SkillData : IIntKeyedRow`(열 이름 그대로, enum 열은 string, 숫자는 float/int). `SkillTable { List<SkillData> rows; }`.
- `CsvToJsonImporter` — `TryConvertSkillTable` 추가, 출력 `SkillTable.json`.
- `BundledJsonProvider` — **graceful 로드**(`TeamInstructionTable`과 같은 방식): 파일이 없거나 실패하면 Warn + 빈 목록, `IsLoaded`에는 영향 없음. 이유: CSV 재임포트 전에도 게임이 뜨고, 스킬만 없는 상태로 동작해야 한다. `StubGameDataProvider`는 빈 목록.
- **검증(임포트 시)**: 규칙 본체는 `Data/SkillDataValidator.cs`(Breeding/Gacha 검증기와 같은 패턴), `CsvTableValidator.ValidateSkills`가 감싼다. Data는 Combat enum을 못 보므로 enum 이름 목록을 복제해 두고, 실제 enum과 같은지 테스트가 확인한다.
  - Error: Id 중복, `BaseSkillId`가 존재하지 않는 행을 가리킴, 강화판(`Id != BaseSkillId`)의 `Id != BaseSkillId + 100`(유전 `ApplyMutation` 규칙과 어긋남), 강화판인데 원본이 1~99 구간이 아님(클래스 스킬엔 강화판 없음), `Cooldown <= 0`.
  - Warn: 알 수 없는 enum 문자열, `Radius < 0`, (~~`Delivery=Projectile`인데 `Range <= 0`~~ — 2026-12-11 제거: `Range = 0`은 "시전자 기본 공격 사거리"라는 유효한 값, hero-roster S9), `SkillBasicDominanceTable`의 인자 Id(1~7)에 대응하는 SkillTable 행이 없음, 1~7 각각에 강화판(+100)이 없음, `BonusHpBelow > 0`인데 부품이 `Damage`가 아님, `HeroClassTable.ClassSkillId`가 0이 아닌데 SkillTable에 없음.

### 2.3 `ConstantTable` 신규 키
| 키 | 값 | 용도 |
|---|---|---|
| `Skill_InitialCooldown_Ratio` | 0.5 | 라운드 시작 쿨다운 = Cooldown × 이 값 |
| `Combat_DotInterval_Seconds` | 0.5 | DoT 간격(design combat §5.2 — 지금까지 키가 없었음) |
| `Skill_DefaultProjectileSpeed` | 1000 | 근접 클래스가 투사체 스킬을 쓸 때 속도 |
- `CombatTuning`에 3필드 추가 + `Resolve` fallback(위 값). ctor는 **끝에 기본값 매개변수**로 추가해 기존 호출부를 바꾸지 않는다.
- `Genetics_Mutation_Rate_Percent` 0 → **0.4**(§12).

### 2.4 `TacticActionTable` 신규 행
```
4,GeneticSkill,Default,Skill,유전 스킬 사용
5,GeneticSkill,LowestHP,Skill,유전 스킬 사용 (HP 낮은 대상)
6,GeneticSkill,Nearest,Skill,유전 스킬 사용 (가까운 대상)
7,ClassSkill,Default,Skill,클래스 스킬 사용
8,ClassSkill,LowestHP,Skill,클래스 스킬 사용 (HP 낮은 대상)
9,ClassSkill,Nearest,Skill,클래스 스킬 사용 (가까운 대상)
```
- 셀렉터는 **그 스킬의 진영**에서 해석한다(§8.3). 적 스킬이면 적 중, 아군 스킬이면 아군(자신 포함) 중.

### 2.5 `HeroClassTable.ClassSkillId` (신규 열, 맨 끝)
| ClassId | ClassSkillId |
|---|---|
| Warrior | 201 |
| Archer | 202 |
| Mage | 203 |
| Rogue | 204 |
| Healer | 205 |
- `HeroClassData.ClassSkillId`(int). 재임포트 전 JSON엔 필드가 없어 `JsonUtility`가 0으로 읽음 → 클래스 스킬 없음(graceful).

---

## 3. 스킬 정의 (`Combat/Skills/`)

### 3.1 enum (`SkillEnums.cs`)
```
enum SkillTargetSide { None, Enemy, Ally, Self }
enum SkillDelivery   { Instant, Projectile }
enum RadiusCenter    { Target, Caster }
enum SkillAutoRule   { None, TargetInRange, AllyHpBelow, AllyRecentlyAttacked, HasTarget, EnemiesInRadius }
enum SkillEffectType { None, Damage, Heal, Shield, StatMod, DoT, Taunt }
enum EffectScope     { Target, Caster }
enum StatKind        { None, MoveSpeed, AttackCooldown, Defense }
```
파싱 = `AiEnums.ParseEnum`(조립 시 1회, 오타 Warn + fallback).

### 3.2 `SkillDef` / `SkillEffectDef`
```
sealed class SkillDef            // 불변, 매치 동안 공유(영웅 여럿이 같은 인스턴스를 참조)
    int Id, BaseSkillId
    string DisplayName           // 뷰 전용(sim은 읽지 않음)
    bool IsEnhanced => Id != BaseSkillId
    SkillTargetSide TargetSide
    SkillDelivery Delivery
    float Range                  // 0 = 시전자 AttackRange (해석은 사용 시점 — 시전자마다 다름)
    float ProjectileSpeed        // 0 = 시전자 클래스 → 상수 순 fallback (CastSkill에서 해석)
    float Radius; RadiusCenter RadiusCenter
    float Cooldown
    SkillAutoRule AutoRule; float AutoParam
    SkillEffectDef[] Effects     // None 칸 제외, 0~2개

readonly struct SkillEffectDef
    SkillEffectType Type; EffectScope Scope
    float Power; float Duration; StatKind Stat; float Mul
    float BonusHpBelow; float BonusPower      // Damage만. BonusHpBelow <= 0 = 조건부 배율 없음
    float PowerAgainst(HeroCombatant target)  // BonusHpBelow > 0 && target HP비율×100 < BonusHpBelow ? BonusPower : Power  (RNG 없음)
```
- 스킬 정의는 유전/클래스 구분을 갖지 않는다. 같은 `SkillDef`가 어느 칸에 들어가느냐로 역할이 정해진다(§4.1).

### 3.3 `SkillCatalog`
- `static SkillCatalog Build(IGameDataProvider data)` — 조립 시 1회, 모든 `SkillData`를 `SkillDef`로 해석해 `Dictionary<int, SkillDef>`에 보관.
- `SkillDef Find(int id)`:
  - 있으면 반환.
  - 없고 `100 < id < 200`(강화 구간)이면 원본(`id - 100`)으로 fallback + Warn(1회). 강화판 행을 빠뜨린 데이터에서도 스킬이 사라지지 않게. 클래스 구간(201~)은 fallback 없음.
  - 그래도 없거나 `id <= 0`이면 `null` = 스킬 없음.
- 매치 1개당 1개를 만들어 양 팀 조립에 같이 쓴다(`MatchAssembler`가 생성해 `CombatantFactory`에 넘김 — §3.4).

### 3.4 조립 (`CombatantFactory`)
- `Create(data, hero, team, pos, SkillCatalog skills = null)` → 유전 칸 = `skills?.Find(hero.Genetic.ExpressedBasicSkill)`, 클래스 칸 = `skills?.Find(cls?.ClassSkillId ?? 0)`.
- `CreateFromCharacter(data, characterId, …, SkillCatalog skills = null)` → 유전 칸 = `skills?.Find(ch.InitialBasicSkillId)`, 클래스 칸 = 위와 같음. 적 프리셋도 두 스킬을 쓴다.
- `skills == null`(기존 테스트·호출부) → 두 칸 모두 비어 있음 → 지금과 완전히 같은 동작. **이게 비트 동일 회귀의 근거다**(§14.1).
- 두 칸에 **같은 스킬**이 들어갈 수 있는가: 데이터상 Id 구간이 달라(1~107 vs 201~) 불가능. 검증기도 클래스 스킬 Id가 200 이상인지 Warn으로 확인.
- `MatchAssembler`: 매치 조립 시작에 `SkillCatalog.Build(data)` 1회 → 모든 Create 호출에 전달.

---

## 4. `HeroCombatant` 확장

### 4.1 신규 필드
```
// 스킬 칸 (S6) — 길이 2 고정, 조립 시 생성. 인덱스 = 우선순위
const int GeneticSkillIndex = 0, ClassSkillIndex = 1
SkillState[] Skills                  // 항상 길이 2 (칸이 비면 Def == null)

sealed class SkillState
    SkillDef Def                     // null = 이 칸 스킬 없음 (조립 시, 매치 동안 불변)
    SkillSlotKind Kind               // Genetic / Class
    bool AutoEnabled                 // 조립 시 계산: Def != null && TacticSlots에 이 Kind의 스킬 행동 슬롯이 없음 (✅Q1, 칸별)
    float CooldownRemaining          // 런타임(라운드 범위). 기본 공격 쿨다운과 같은 float 방식

enum SkillSlotKind { Genetic, Class }

// 런타임 (라운드 범위)
HeroCombatant SkillApproachTarget    // 아군 스킬 접근 대상 (§8.4). 매 틱 다시 결정 — 보존 상태 아님(디버그·뷰용으로만 남김)
List<StatusEffect> Statuses          // 개수 제한 없음 — 걸리는 대로 다 걸린다(✅Q6). 조립 시 capacity 8로 미리 잡아 평소엔 틱 중 할당 없음
float ShieldHp                       // 남은 흡수량 (0 = 없음)
int ShieldTicks                      // 남은 틱
HeroCombatant TauntedBy; int TauntTicks
```
- `Shield`·`Taunt`는 "하나만" 규칙이라 배열 밖 전용 필드로 둔다(조회가 단순해짐).

### 4.2 메서드
- `ApplyDamage(float dmg)` 변경: **보호막 먼저** — `absorbed = min(ShieldHp, dmg)`, `ShieldHp -= absorbed`, 나머지를 HP에서 깎음. 보호막이 0이면 기존과 비트 동일(`min(0, d) = 0`, `d - 0 = d` — 그래도 구현은 `if (ShieldHp > 0f)` 분기로 감싸 기존 경로의 연산을 바꾸지 않는다). 반환값 = 실제 HP 감소량(뷰 숫자용 — 기존 호출부는 무시).
- `Heal(float amount)` → `CurrentHp = min(MaxHp, CurrentHp + amount)`, 반환 = 실제 회복량.
- 실효 능력치(§4.3): `EffectiveMoveSpeed`, `EffectiveAttackCooldown`, `RollStats`(굴림용 CombatStats).
- `ResetRoundSkillState(float initialRatio)` — 각 칸 `CooldownRemaining = Def != null ? Def.Cooldown × ratio : 0`, 상태 전부 해제, 보호막·도발 0/null, `SkillApproachTarget = null`. `CombatSimulation` ctor에서 `ResetRoundAiState` 다음에 호출.
- `RecomputeSkillAuto()` — 각 칸 `AutoEnabled` 재계산. 조립 직후와 TacticEdit 슬롯 교체 직후 호출(§8.3).
- `ClearStatusesOnDeath()` — 사망 전환 시 상태·보호막·도발 해제(관찰자 이벤트 없음 — 뷰는 사망 처리에서 상태 VFX를 함께 끈다, §9.2).
- `TickTimers(dt)`에 두 칸의 `CooldownRemaining` 감소 추가(살아있든 죽었든 — 기존 규칙과 동일). 쿨다운은 칸별로 독립. **상태 효과 틱은 여기서 하지 않는다**(DoT 피해가 생기므로 sim의 별도 단계 §7.1 ①b).

### 4.3 실효 능력치
- `StatMod` 배율은 같은 `StatKind`끼리 **곱한다**. 활성 StatMod가 없으면 `Stats` 값을 **그대로 반환**(곱셈 없음 → 기존 경로 비트 동일).
- `EffectiveMoveSpeed` → `HeroAi.ApplyMovement`의 `step = c.EffectiveMoveSpeed * dt`로 교체.
- `EffectiveAttackCooldown` → 기본 공격·스킬 시전 후 `AttackCooldownRemaining = c.EffectiveAttackCooldown`. **이미 돌고 있는 쿨다운에는 소급하지 않는다**(설정 시점에만 반영).
- `RollStats` → Defense 배율이 있으면 `new CombatStats(...)`(Defense만 곱한 복사, struct라 할당 없음), 없으면 `Stats`. `CombatMath` 호출 시 **대상 쪽**에 넘긴다 — **기본 공격도 포함**(약점 사격의 방어 감소가 평타에도 적용됨). 원거리 기본 공격은 발사 시점의 값을 읽는다(굴림이 발사 시점이라서). 공격자 쪽은 `Stats` 그대로(공격력 버프 없음).
- **처리 순서(`_processOrder`)는 바꾸지 않는다** — 매치 시작 시 기본 MoveSpeed로 한 번 정렬한 순서 그대로. 가속이 처리 순서를 흔들면 결정성 추론이 어려워진다.

---

## 5. 상태 효과 (`StatusEffect.cs`)

```
struct StatusEffect
    bool Active
    int FamilyId                 // = SkillDef.BaseSkillId — 중첩 키 (강화판과 원본은 같은 가족)
    SkillEffectType Type         // StatMod / DoT  (Shield·Taunt는 전용 필드)
    StatKind Stat                // StatMod만
    float Value                  // StatMod = 배율, DoT = 1회 피해량(적용 시점에 계산해 고정)
    int TicksRemaining
    int IntervalTicks, IntervalRemaining   // DoT만
    HeroCombatant Source         // DoT 처치 시 LastKilledBy
```
- **시간 변환(S1)**: `ticks = max(1, (int)Math.Round(seconds / dt, MidpointRounding.AwayFromZero))`. DoT 간격도 같은 식. `dt`·`seconds` 모두 고정 값이라 결정적.
- **적용 규칙** — 키 `(FamilyId, Type, Stat)`:
  - 같은 키가 있으면: `TicksRemaining = max(기존, 새)`, `Value` = StatMod는 **1에서 더 먼 쪽**(가속 1.4 vs 1.3 → 1.4; 0.7 vs 0.8 → 0.7), DoT는 큰 쪽. DoT의 `IntervalRemaining`은 유지(재적용으로 박자가 밀리지 않게). DoT의 `Source`는 **처음 건 시전자를 유지**한다(처음 시전자가 죽은 뒤 독으로 처치되면 `LastKilledBy`는 죽은 시전자 — Avenger는 기존대로 죽은 처치자를 건너뜀).
  - 없으면 목록 **끝에 추가**한다. 개수 제한 없음(✅Q6). 만료된 상태는 ①b에서 순서를 유지한 채 제거(앞에서부터 압축 — `ResolveImpacts`와 같은 방식)하므로 처리 순서 = 걸린 순서로 결정적.
  - capacity 8을 넘으면 `List`가 한 번 늘어난다(드문 할당 — 허용). 동작은 바뀌지 않는다.
- **Shield**: `ShieldHp = max(ShieldHp, 새 흡수량)`, `ShieldTicks = max(…)`. 틱이 0이 되면 남은 흡수량도 0. **흡수량이 먼저 0이 되면**(피해로 깨짐) 다음 ①b에서 보호막을 끝내고 `OnStatusEnded(Shield)` — 깨진 보호막이 화면에 남지 않게(리뷰 MED-4, 2026-10-29).
- **Taunt**: 마지막으로 건 시전자가 이긴다 — `TauntedBy = 새 시전자`, `TauntTicks = 새 틱`(같은 시전자면 max). 유효 조건 = `TauntTicks > 0 && TauntedBy.IsAlive`(사용 시점 확인). **시전자가 죽으면** 다음 ①b에서 도발을 지우고 `OnStatusEnded(Taunt)`(리뷰 MED-2). 도발이 끝나면(만료·시전자 사망) 대상의 `RedecideBehavior = true` — 도발 동안 공격을 못 해 재추첨 플래그가 안 섰던 경우에도 다음 박자에 타겟을 다시 고른다(리뷰 LOW-4).
- **DoT 1회 피해** = 시전자 `Attack × Power`(방어 무시, 굴림 없음, 적용 시점 고정). 첫 피해 = 적용 후 `IntervalTicks` 틱 뒤.

---

## 6. 효과 적용 (`SkillExecutor.cs`)

### 6.1 피해 계산 — `CombatMath.ComputeSkillDamage(attacker, targetRoll, power, ref rng)`
- `power`는 호출자가 굴림 **전에** `effect.PowerAgainst(target)`로 정한다(조건부 배율 — 대상의 피해 적용 직전 HP 비율, 엄격히 "미만"). 판정은 RNG를 쓰지 않으므로 굴림 순서에 영향 없음.
- **기존 `ComputeAttackResult`와 같은 굴림 순서**: ① 회피(대상) → 회피면 즉시 반환(추가 소비 없음) ② 치명(시전자) ③ 편차 ±10% ④ `base = max(Attack × power − Defense × 0.5, 1)`, `damage = base × (crit ? CritMul : 1) × variance`.
- 반환 `AttackResult`(기존 struct 재사용).

### 6.2 대상 집합
- `Radius <= 0`: 대상 = 결정된 주 대상 1명(Self 스킬은 시전자).
- **Self 스킬의 주 대상은 항상 시전자**다. 그래서 주 대상이 시전자인 투사체(Self, 또는 Ally 스킬이 자신을 고른 경우)는 비행 없이 즉시 처리한다. 데이터 오류 방어: 자기 자신에게 거는 Taunt, `Stat = None`인 StatMod는 무시한다.
- `Radius > 0`: 중심(`RadiusCenter` = 주 대상 위치 또는 시전자 위치)에서 `SqrDistance <= Radius²`인 `TargetSide` 진영의 **살아있는** 영웅 전부. **`_processOrder` 순서로 순회**(결정적). 도발(`Self`·Caster 중심)은 `Taunt`의 Scope가 `Target`이라 대상 = **반경 안 적**이다 — 반경 스킬에서 `Self`는 "중심이 나"일 뿐 적용 진영은 효과 부품이 정한다. 그래서 반경 대상 진영은 다음 규칙으로 정한다:
  - `TargetSide = Enemy` 또는 (`Self` + 반경 > 0) → **적** 진영.
  - `TargetSide = Ally` → 아군(자신 포함).
- 버퍼: `SkillExecutor` 인스턴스가 가진 배열(크기 = 참가 영웅 수, sim 생성 시 1회 할당) — 틱 중 할당 없음. 정적 배열이 아니라서 v2 서버가 여러 매치를 병렬로 재시뮬해도 안전하다.

### 6.3 부품 적용 순서 (대상마다)
```
for each target in 대상 집합 (processOrder 순):
    evaded = false
    for each effect in Effects (E1 → E2):
        if effect.Scope == Caster: continue          // Caster 부품은 대상 루프 뒤에 1번만
        switch effect.Type:
          Damage: r = ComputeSkillDamage(caster.Stats, target.RollStats, effect.PowerAgainst(target), ref rng)
                  if r.Evaded: evaded = true
                  else lost = target.ApplyDamage(r.Damage)
                       ApplyHitStunIfLanded(target, caster, lost, absorbed)   // 2026-11-10 combat-baseline §12 — 시전자 기준 길이
                  target.LastAttackedBy = caster; target.AttackedRecency = ReactionTimeout   // 기본 공격과 동일(E2: 회피 포함)
                  observer.OnSkillHit(caster, target, skill, r)
                  사망 전환이면 → KilledBy/KilledRecency/ClearStatusesOnDeath/OnHeroDied (기존 ApplyHit와 같은 순서)
          (이후 부품은 evaded이면 건너뜀 — design §3 "회피되면 나머지 부품도 안 걸림")
          Heal:   amount = target.Heal(caster.Stats.Attack × Power); observer.OnHealed(...)
          Shield: target에 보호막 적용; observer.OnStatusApplied(target, Shield, skill, ticks)
          StatMod / DoT / Taunt: target에 상태 적용; observer.OnStatusApplied(...)
        if !target.IsAlive: break                    // 죽은 대상에 나머지 부품 금지
then for each effect with Scope == Caster: caster에 적용 (caster가 살아있을 때만)
```
- **피격 경직 (2026-11-10, `combat-baseline.md` §12)**: Damage 부품이 실제로 들어가면(회피 아님, 보호막 전부 흡수 아님, 그 타격으로 죽지 않음) 대상에 경직 — 길이는 **시전자** `ProjectileSpeed`로(> 0 원거리 0.1초, 아니면 근접 0.25초), 남은 시간보다 길 때만 재시작. 범위 스킬은 맞은 대상마다. DoT 틱·Heal·Shield·StatMod·Taunt는 경직 없음.
- **회피는 Damage가 있는 스킬에서만 생긴다**. Heal/Shield/StatMod/Taunt만 있는 스킬은 굴림이 없다(RNG 소비 0).
- 도발: Taunt 부품에 회피 굴림 없음 → 반경 안 적 전부에 걸린다.
- 힐은 **대상 HP가 가득이면 결정 단계에서 걸러진다**(§8.2) — 적용 단계는 그대로 실행.

### 6.4 스킬 투사체
- `SimProjectile`에 `SkillDef Skill`(null = 기본 공격) 추가.
- 시전 시: 비행 틱 = 기존 `ComputeFlightTicks(발사 거리, speed, dt)`, `_inFlight`에 Seq 순으로 추가. **굴림 없음**(S4). `Result`는 쓰지 않음.
- 착탄(`ResolveImpacts`, 같은 Seq 순서): `Skill != null`이면 `SkillExecutor.ApplyAt(caster, primary, skill)`:
  - **도착하면 무조건 터진다**(✅Q5, 사용자 2026-10-29): 중심 = 그 순간 주 대상의 위치(주 대상이 비행 중에 죽었으면 **죽은 자리** — 사망한 `HeroCombatant.Position`은 그대로 남아 있음). 기본 공격 투사체의 헛방(fizzle) 규칙과 다르다 — 스킬은 "그 지점에서 터지는 것"이고 기본 공격은 "그 대상에게 맞는 것"이라서.
  - 대상 집합(§6.2)은 그 중심 기준으로 **살아있는 영웅만**. 그래서:
    - 광역(화염구·서리 폭발): 주 대상이 죽었어도 주변 적에게는 들어간다.
    - 단일(약점 사격): 주 대상이 죽었으면 맞을 대상이 없다 — 폭발 이벤트만 나고 효과 없음.
  - **이벤트**: 효과 적용 전에 `OnSkillDetonated(caster, skill, centerPosition)`(§9.1)를 항상 1번 — 뷰가 착탄 VFX를 대상 생사와 무관하게 터뜨리게. 대상별 `OnSkillHit`은 맞은 대상마다.
  - 시전자가 이미 죽었어도 적용된다(기본 공격과 동일). 시전자가 죽었으면 Caster 부품은 생략.
  - 회피 규칙은 그대로(§6.3): 폭발은 일어나고, 회피한 대상에게는 그 스킬의 나머지 부품도 걸리지 않는다(사용자 2026-10-29 재확인).
- 라운드 종료 시 비행 중 스킬 투사체는 기존과 같이 버려진다.

---

## 7. 틱 루프 변경 (`CombatSimulation.Tick`)

### 7.1 순서
```
① ResolveImpacts(tick)                    — 기존 (스킬 투사체 포함, §6.4)
①b TickStatuses()                          — 신규: _processOrder 순, 살아있는 영웅만
      각 영웅: 상태 슬롯 인덱스 순으로
        DoT: IntervalRemaining--, 0이면 피해(Source 기준) → ApplyDamage, OnDotTick, 사망 처리, IntervalRemaining = IntervalTicks
        모든 상태: TicksRemaining--, 0이면 해제 + OnStatusEnded
      ShieldTicks--/TauntTicks-- 도 같이 (0이면 해제 + OnStatusEnded)
      ※ DoT 틱은 LastAttackedBy/AttackedRecency를 바꾸지 않는다(독 때문에 Protector가 계속 반응하는 걸 막음)
② 영웅 루프 (기존 구조에 아래 삽입)
    TickTimers                              — 두 칸 CooldownRemaining 포함
    if !IsAlive continue
    canAct = AttackCooldownRemaining <= 0

    [도발] taunted = TauntTicks > 0 && TauntedBy.IsAlive
    1) 타겟 결정(기존처럼 canAct 틱에만): taunted면 CurrentTarget = TauntedBy (Reaction·행동 추첨 건너뜀, RNG 소비 없음)
                  아니면 기존 로직 그대로
       ※ 도발이 걸린 직후 다음 박자 전까지는 이전 타겟 쪽으로 움직인다(타겟 결정이 canAct 틱에만 있어서 — 기존 결정 구조 유지). 아군 스킬 접근은 도발 중 매 틱 막힌다.
    2) engaged 결정 — 기존 그대로
    3) [스킬 의도] 칸 순서(0 유전 → 1 클래스)로 훑는다 — 우선순위 = 루프 순서 (S6, design §2 "유전 먼저")
       castable = null; approach = null
       for s in c.Skills:
           if s.Def == null || s.CooldownRemaining > 0: continue
           intent = SkillTargeting.Decide(c, s, ctx)                   (§8)
           if intent == null: continue
           if InSkillRange(c, s.Def, intent):
               if castable == null: castable = (s, intent)             // 먼저 찾은(우선순위 높은) 칸이 이김
           else if s.Def.TargetSide == Ally && !taunted && approach == null:
               approach = intent
    4) cast = false
       if castable != null:
           if canAct: SkillExecutor.Cast(c, castable.s, castable.intent); cast = true
           // canAct 아님 → 다음 박자까지 대기. 이 틱은 접근하지 않는다(이미 사거리 안인 스킬이 있음)
       else if approach != null:
           c.SkillApproachTarget = approach                            (§8.4)
    5) if !cast && inRange && canAct: Attack(c, engaged)              — 기존
    6) 이동: SkillApproachTarget != null ? 접근 이동(§8.4) : HeroAi.ApplyMovement(c, engaged, …)
       (SkillApproachTarget는 매 틱 시작 시 null로 초기화 — 4)에서만 세워짐)
③ 종료 판정 — 기존
```
- **`Cast(c, s, intent)` 공통 처리**: `s.CooldownRemaining = s.Def.Cooldown`(그 칸만 — 다른 칸 쿨은 그대로), `AttackCooldownRemaining = EffectiveAttackCooldown`(스킬이 이번 행동을 씀), `RedecideBehavior = true`, `observer.OnSkillCast(c, s.Kind, s.Def, primary, flightSeconds)`, 그다음 Instant면 즉시 적용(§6.3), Projectile이면 투사체 추가(§6.4).
- **한 행동에 스킬 하나**: 두 칸이 모두 사거리 안이고 쿨이 찼으면 이번 박자에 0번(유전), 다음 박자에 1번(클래스). 한 틱에 둘 다 쓰는 경로는 없다.
- **`InSkillRange(c, def, intent)`**: `Self` → 항상 true. 그 외 `range = def.Range > 0 ? def.Range : c.Stats.AttackRange`, `SqrDistance(c, intent) <= range²`.

### 7.2 스킬 없는 영웅의 비트 동일 보장
스킬 없는 영웅(두 칸 모두 `Def == null`)에게 새 코드가 하는 일은 다음뿐이고, 모두 기존 상태·RNG에 영향이 없다:
- `①b`: 상태 없음 → 아무것도 안 함.
- `TickTimers`: 두 칸 `CooldownRemaining`(0 유지) 감소.
- 도발 확인: `TauntTicks == 0` → 기존 경로.
- 3)~4): 두 칸 모두 건너뜀 → castable·approach null → 기존 경로.
- 실효 능력치: 활성 StatMod 없음 → `Stats` 그대로.
- `ApplyDamage`: `ShieldHp == 0` 분기 → 기존 연산.
→ 매치 전원이 스킬 없음이면 **기존 근접 골든·투사체 테스트가 그대로 통과해야 한다**(§14.1).

---

## 8. 발동 (`SkillTargeting.cs`)

### 8.1 경로 선택 (칸별)
```
Decide(c, s, ctx):                                          // s = 한 칸 (유전 또는 클래스)
    if s.AutoEnabled: return AutoTarget(c, s.Def, ctx)      // 자동 규칙
    else:             return SlotTarget(c, s, ctx)          // 작전 슬롯 중 s.Kind 행동만 (✅Q1)
```
- 한 영웅 안에서 칸마다 경로가 다를 수 있다(유전 = 슬롯 통제, 클래스 = 자동).

### 8.2 자동 규칙 (`AutoRule`)
| 규칙 | 대상 | 충족 조건 |
|---|---|---|
| `TargetInRange` | `c.CurrentTarget`(engaged) | 살아있고 스킬 사거리 안 |
| `AllyHpBelow` | 아군(자신 포함) 중 HP 비율 최저 | 그 비율 < `AutoParam`% |
| `AllyRecentlyAttacked` | 아군(자신 포함) 중 `AttackedRecency > 0`인 영웅 가운데 HP 비율 최저 | 그런 아군이 있음 |
| `HasTarget` | 시전자 자신 | `c.CurrentTarget`이 살아있음 |
| `EnemiesInRadius` | 시전자 자신 | 시전자 중심 `Radius` 안 살아있는 적 수 ≥ `AutoParam` |
- 동률은 `TeamSlot` 오름차순, 팀이 다르면 `tieFirstTeam` 팀 먼저(기존 셀렉터와 같은 규칙 — combat-sim-core §6.8, 2026-11-20 이전 HeroId). HP 비율 비교는 `CurrentHp / MaxHp` float.
- **`TargetInRange`만 사거리를 조건에 넣는다**(적 스킬은 접근하지 않으므로, 사거리 밖이면 의도 자체가 없음). 아군 규칙은 사거리와 무관하게 대상을 고르고, 사거리 밖이면 §8.4 접근.
- **공통 필터**: `Heal` 부품이 있는 스킬은 HP가 가득인 대상을 고르지 않는다(낭비 방지).

### 8.3 작전 슬롯 (`ActionCategory.GeneticSkill` / `ClassSkill`)
- `AiEnums`: `ActionCategory { None, Attack, GeneticSkill, ClassSkill }`, `TargetSelector`에 `Default` 추가(스킬 전용 — Attack 슬롯에 `Default`면 `None` 취급 + 조립 시 Warn). 칸 Kind ↔ 행동 Category: `Genetic ↔ GeneticSkill`, `Class ↔ ClassSkill`.
- `BehaviorEvaluator`는 **변경 없음**: `ActionExecutor.ResolveTarget`이 `Attack` 외에는 null을 돌려주므로 스킬 슬롯은 후보에서 자동으로 빠진다 → 공격 슬롯의 `WeightedPick` 흐름이 그대로(S2).
- `SlotTarget(c, s, ctx)`: `TacticSlots`를 SlotIndex 순으로 보며 `Enabled && ActionCategory == (s.Kind에 대응) && ConditionEvaluator.Eval(...)`인 **첫 슬롯**의 대상을 셀렉터로 결정해 반환. 대상이 null이면 다음 슬롯. 전부 실패 → null. **RNG 소비 없음.** 다른 칸의 스킬 슬롯은 보지 않는다.
- 두 칸이 같은 박자에 모두 슬롯 조건을 충족하면 §7.1 루프 순서대로 유전이 먼저다 — 슬롯 SlotIndex는 **같은 칸의 슬롯끼리만** 우선순위를 정한다(design §2).
- 그 칸의 스킬이 비어 있으면(`Def == null`, 예: 클래스 스킬 데이터 누락) 그 칸 행동 슬롯은 무시된다(Warn 없음 — `CombatantFactory`가 스킬을 붙일 때 1회 Info 로그).
- 스킬 슬롯의 셀렉터가 표에 없는 값(`HighestHP`·`None`)이면 대상 없음(그 슬롯은 영원히 발동 안 함) — 조립 시 Warn.
- 셀렉터 해석(스킬 진영 기준):
  | 셀렉터 | Enemy 스킬 | Ally 스킬 | Self 스킬 |
  |---|---|---|---|
  | `Default` | engaged(살아있고 사거리 안일 때) | `AllyHpBelow`·`AllyRecentlyAttacked` 규칙의 대상 선택부(임계값 없이 — 슬롯 조건이 임계값 역할) | 자신 |
  | `LowestHP` | 적 중 HP 최저(절대값, 기존 `SelectEnemy`) | 아군 중 HP 비율 최저 | 자신 |
  | `Nearest` | 가장 가까운 적 | 가장 가까운 아군(자신 제외, 없으면 자신) | 자신 |
  - Enemy 스킬 + `LowestHP`/`Nearest`로 고른 적이 사거리 밖이면 null(적 스킬은 접근 안 함).
  - `EnemiesInRadius` 스킬(도발)을 슬롯으로 쓸 때도 반경 안 적이 0명이면 null(헛시전 방지).
- 조건 대상 `Ally`는 기존대로 **가장 가까운 아군**을 본다. "가장 가까운 아군 HP < 40%면 → HP 낮은 아군 치유"처럼 조건과 대상이 다른 영웅일 수 있다 → ⏸Q4.
- `AutoEnabled` 계산(칸별, `RecomputeSkillAuto`): 그 칸의 Category 슬롯이 **Enabled 여부와 무관하게** 하나라도 있으면 false. TacticEdit에서 슬롯이 바뀌면(combat-ai §11.4 기존 교체 경로) 다시 계산한다.

### 8.4 아군 스킬 접근 이동 (✅Q8)
- 조건: 어느 칸도 사거리 안에서 쓸 수 없고(`castable == null`), 아군 스킬 칸 중 우선순위가 가장 높은 칸의 대상이 사거리 밖이며, 도발 상태가 아님(§7.1 3)~4)). 사제는 유전 치유·클래스 치유의 빛 두 칸 모두 아군 스킬일 수 있다 — 유전 칸 대상이 먼저.
- 이동: `c.Position = SimVec2.MoveTowards(c.Position, intent.Position, c.EffectiveMoveSpeed × dt)` — 그 틱의 `HeroAi.ApplyMovement`를 대신한다.
- 매 틱 `Decide`를 다시 하므로 대상이 죽거나 조건이 풀리면(다른 힐로 회복, `AttackedRecency` 만료) 자연히 멈추고 다음 틱부터 평소 이동.
- 접근 중에도 5) 기본 공격은 그대로(engaged가 사거리 안이고 canAct면 공격). 공격해도 접근은 계속.
- 접근 이동은 그 칸 쿨다운이 0일 때만 생긴다 → 아군 스킬이 모두 쿨 중이면 평소 역할 이동.

---

## 9. 관찰자 (`ISkillObserver`)

### 9.1 인터페이스
```
interface ISkillObserver
    void OnSkillCast(HeroCombatant caster, SkillSlotKind kind, SkillDef skill, HeroCombatant primaryTarget, float flightSeconds)   // kind = 어느 칸 (뷰가 Animator 상태를 고름)
    void OnSkillDetonated(HeroCombatant caster, SkillDef skill, SimVec2 center)                          // 투사체 스킬 착탄 — 대상 생사와 무관하게 항상 (§6.4)
    void OnSkillHit(HeroCombatant caster, HeroCombatant target, SkillDef skill, in AttackResult result)   // Damage 부품, 회피 포함
    void OnHealed(HeroCombatant caster, HeroCombatant target, SkillDef skill, float amount)             // 실제 회복량(0 가능)
    void OnStatusApplied(HeroCombatant target, StatusKind kind, SkillDef skill, int ticks)
    void OnStatusEnded(HeroCombatant target, StatusKind kind)                                           // 자연 만료만
    void OnDotTick(HeroCombatant source, HeroCombatant target, float damage)                            // 원시 피해(통계용)
    void OnDamageTaken(HeroCombatant target, float hpLost, float absorbed)                              // 모든 피해(기본 공격·스킬·DoT) 직후 — 실제 HP 감소량 + 보호막 흡수량 (리뷰 MED-1)
enum StatusKind { Shield, Taunt, Haste, Slow, DefenseUp, DefenseDown, Poison }   // 뷰 표시 단위
```
- **StatMod → StatusKind는 의미로 매핑**한다: MoveSpeed >1 = Haste, <1 = Slow / AttackCooldown <1 = Haste(쿨이 짧아짐), >1 = Slow / Defense >1 = DefenseUp, <1 = DefenseDown. ("Mul > 1"로만 보면 가속의 공격 쿨 ×0.7이 Slow로 잘못 분류됨.)
- `OnDamageTaken`은 그 피해의 `OnAttackResolved`/`OnSkillHit`/`OnDotTick`보다 **먼저**, 사망 이벤트보다도 먼저 발생한다. 떠다니는 숫자(§13.2)는 이 값을 쓰고, 통계는 원시 피해 이벤트를 쓴다. 관찰자 전용이라 스킬 없는 매치의 비트 동일성에 영향 없음.
- `OnStatusApplied`의 `ticks`는 이번 적용이 **요청한** 틱 수다(갱신 시 실제 남은 시간은 max라 더 길 수 있음).
- `OnStatusEnded`는 ①b의 목록 압축 도중에 발생한다 → 관찰자는 이 이벤트 안에서 `Statuses` 목록을 읽지 않는다.
- `CombatSimulation` ctor: `_skillObserver = observer as ISkillObserver`(1회). 모든 호출은 `_skillObserver?.…` — 서버 재시뮬(observer null)은 비용 0.
- **계약**: 기존 `ISimObserver`와 동일 — 관찰자는 sim 상태를 절대 바꾸지 않는다.
- 사망은 원인과 관계없이 기존 `ISimObserver.OnHeroDied`로 1회.

### 9.2 이벤트 인벤토리 (체크리스트 2)
| 이벤트 | 발생 위치 | 모든 경로 일관성 | 구독자 |
|---|---|---|---|
| `OnSkillCast` | `SkillExecutor.Cast` (자동·슬롯 경로 공통 함수) | 자동/슬롯/투사체 모두 Cast 1곳을 지남 ✔ | 뷰(애니·스킬 이름·시전 VFX·투사체 뷰) |
| `OnSkillDetonated` | §6.4 착탄 (투사체 스킬만) | 주 대상 생사·회피와 무관하게 착탄마다 1번 ✔. 라운드 종료로 버려진 투사체는 발생 안 함 | 뷰(착탄 VFX) |
| `OnSkillHit` | §6.3 Damage (Instant·착탄 공통 `ApplyAt`) | Instant/Projectile 동일 함수 ✔. 살아있는 대상에게만 | 뷰(피격·피해 숫자), 통계 |
| `OnHealed` | §6.3 Heal | ✔ | 뷰(회복 숫자) |
| `OnStatusApplied` | §5 적용 함수 1곳 (갱신 포함 — 매번 발생) | ✔ | 뷰(상태 VFX 켜기/유지) |
| `OnStatusEnded` | ①b — 자연 만료, 보호막 흡수량 소진, 도발 시전자 사망 | **본인 사망·라운드 리셋 때는 발생 안 함** → 뷰가 `PlayDeath`와 라운드 시작(§9.3)에서 상태 VFX를 직접 전부 끈다 | 뷰 |
| `OnDamageTaken` | 피해 적용 3경로(기본 공격 `ApplyHit`·스킬 Damage·DoT) 모두 `ApplyDamage` 직후 | ✔ 세 경로 동일 | 뷰(떠다니는 숫자 — 적용된 피해 − 흡수(2026-11-25), 전부 흡수면 "흡수") |
| `OnDotTick` | ①b | ✔ | 뷰(독 피해 숫자), 통계 |
| `OnHeroDied`(기존) | 기본 공격·스킬 피해·DoT 세 경로 모두 같은 사망 처리 블록 | 세 경로 공통 헬퍼로 묶는다(구현 지시) ✔ | 기존 |

### 9.3 라이프사이클 (체크리스트 1)
```
Match 씬 로드
 └ MatchLauncher: MatchViewObserver(ISimObserver+ISkillObserver) 생성, MatchStatsCollector 생성 → Composite
 └ MatchAssembler: SkillCatalog.Build(data) 1회 → CombatantFactory.Create(..., skills) → HeroCombatant.Skills[0 유전, 1 클래스] 부착 (매치 동안 불변) → RecomputeSkillAuto
 └ 라운드 N 시작: new CombatSimulation(...)  → ResetRoundAiState + ResetRoundSkillState (상태 비움, 쿨 = Cooldown×0.5)
                  뷰 쪽 리셋 호출 없음: HeroView.LateUpdate가 상태 오라를 sim 상태에서 맞추므로(§13.5) 자동으로 꺼진다
     틱마다: 상태 틱 → 스킬 결정·시전 → 관찰자 이벤트 → 뷰가 다음 프레임 연출
 └ 라운드 종료: CombatSimulation 폐기 (비행 중 스킬 투사체·상태는 다음 ctor에서 리셋)
     TacticEdit: 슬롯 교체 → RecomputeSkillAuto (칸별 자동 여부, §8.3)
 └ 매치 종료 / 씬 언로드: SkillCatalog·SkillDef는 HeroCombatant와 함께 GC. 뷰 풀(글자·VFX)은 씬과 함께 파괴
```
- `SkillVisualCatalog`는 부팅 프리로드로 **영구 보유**(`HeroVisualCatalog`와 같은 정책, hero-visuals V0) — 씬 경계와 무관.

### 9.4 시스템 간 통신 (체크리스트 3)
| 무엇 | 누가 → 누구 | 방식 |
|---|---|---|
| 스킬 효과 데이터 | `IGameDataProvider` → `SkillCatalog` → `HeroCombatant.Skills[i].Def` | 조립 시 1회 해석, 참조 공유 |
| 영웅의 발현 스킬 Id | `HeroInfo.Genetic.ExpressedBasicSkill` → Factory | 기존 핸드오프(`MatchRequest` 경유 HeroInfo) 그대로 |
| 클래스 스킬 Id | `HeroClassData.ClassSkillId` → Factory | 조립 시 클래스 행 조회(이미 `BuildStats`가 조회하는 행) |
| 슬롯 → 자동 여부 | 조립된 `TacticSlots` → 칸별 `AutoEnabled` | 조립 시 계산, TacticEdit 교체 시 재계산 |
| 전투 순간 → 연출 | sim → `ISkillObserver` → `MatchViewObserver` → `HeroView` | ctor 주입(구독/해제 없음) |
| 스킬 이름·VFX | `SkillDef.DisplayName`, `SkillVisualCatalog`(BaseSkillId 키) | 뷰가 직접 조회 |
| 영웅 상세 표시 | `IGameDataProvider.GetById<SkillData>` → `HeroDetailSections` | 화면 바인딩 시 조회 |
- 씬 경계를 넘는 새 통신은 없다(스킬 Id는 이미 HeroInfo에 있음).

---

## 10. 메뉴 (UI Toolkit)

- **작전 편집**: §2.4 행 추가만으로 `FormationScreen` 행동 드롭다운에 노출. 코드 변경 없음(확인만).
- **영웅 상세**(`HeroDetailScreen` + UXML) — 오른쪽 열 맨 위에 새 "스킬" 패널, 안에 칸 **2개**(위 = 유전, 아래 = 클래스). 기존 인자 패널의 "발현 기본 스킬" 줄은 이 패널로 옮기면서 삭제(K2 구현):
  - 유전 칸: 기존 `expressed-skill` 라벨(이름 조회는 `SkillNameOrNull`, §10.1), 신규 `skill-desc`·`skill-cooldown`("쿨다운 6초"). 강화판(돌연변이로 생긴 스킬)이면 `.skill-enhanced` 클래스로 이름 색을 금색(`--color-gold`)으로 하고, **이름 옆에 작은 금색 칩 "변이"**를 붙인다(2026-12-11 사용자 확정; `.skill-mutant-chip`, 브리딩 결과의 `.inherit-src--mutation` 칩과 같은 모양, 이름 `Label` 안이 아니라 바깥 줄 컨테이너에 넣는다 — Label에 자식을 넣으면 자동 크기가 꺼진다). 데이터 이름 끝의 "+"는 그대로 둔다(칩이 없는 영입·브리딩 결과 화면에서 원본과 구분하는 용도). 칩은 영웅 상세에만 붙인다. `TODO` 문구. 칸 머리글 "유전 스킬".
  - 클래스 칸: 신규 `class-skill`·`class-skill-desc`·`class-skill-cooldown`. 칸 머리글 "클래스 스킬". 스킬 Id = 영웅 클래스의 `HeroClassData.ClassSkillId`. Id가 0이거나 `SkillTable`에 행이 없으면 칸 숨김(알 수 없는 영웅도 숨김).
  - UXML 주석에 `--` 금지(CLAUDE.md 함정). USS 변경 시 `+`·`:nth-child` 등 금지 선택자 주의 + 로그 확인.
- 영입·브리딩 결과 화면은 유전 스킬만 계속 보여 준다(유전 결과 화면이라 — 클래스 스킬은 클래스로 이미 정해짐).
- **`HeroDetailSections.SkillNameOrNull(data, id)`** 변경: `SkillData.DisplayName` 우선 → 없으면 기존 `SkillBasicAlleleData.AlleleName` → null. 영입·브리딩 결과 화면이 이 함수를 이미 쓰므로 강화 스킬 이름(101+)도 자동으로 표시된다(지금은 "알 수 없음"이 나옴).
- 브리딩 결과의 "출처" 표시: 강화 Id(101)가 부모 풀의 원본(1)과 다르다 → 기존 `SourceOf`(성격 경로)는 그대로 두고, 스킬 전용 **`BreedingUiRules.SkillSourceOf(data, child, p1, p2)`**를 추가해 **base Id로 비교**(`SkillData.BaseSkillId`, 행이 없으면 101~199는 Id−100). 강화면 `IsSkillMutation` → "변이" 칩(`.inherit-src--mutation`, 금색; 2026-12-11 "돌연변이" → "변이"로 통일 — 영웅 상세의 칩과 같은 단어, `TODO` 문구).

---

## 11. 신규 영웅 3명 + 색 입히기

### 11.1 `CharacterTable.csv` 행 추가 (잠정값 `TODO`)
```
6,강철 수호자 브론,…,1100,70,70,90,4,7,Warrior,SR
7,바람 추적자 세라,…,650,85,30,160,6,5,Rogue,SR
8,서약의 수호사제 이네스,…,800,55,45,95,5,4,Healer,SR
```
- `SpawnClass` 열(UE 경로, Unity 미사용)은 기존 UE placeholder 경로를 재사용(6 = Dragon, 7 = Snake, 8 = MoMo).
- 성격/스킬 Id(잠정 `TODO`): 6 = (4, 7), 7 = (6, 5), 8 = (5, 4).
- **파일 순서상 뒤에 붙인다** → `DebugStarterTeam`(앞에서 5행 지급)은 그대로 기존 5명을 준다.

### 11.2 획득 경로
- `GachaBannerCharTable`: 6·7·8 행 추가. 확률 합 100 유지 — 잠정 재분배: 1=2, 2=7, 3=7, 4=28, 5=28, 6=10, 7=9, 8=9 (`TODO`). 검증기 Warn(합 ≠ 100)이 없어야 한다.
- `RecruitPoolTable`: 6·7·8 행(Weight 10씩). 태그 이름은 `RecruitTagTable`에 있는 것만 — 방어적·충동 태그가 없어서 `Class_Warrior|Pers_Calm`, `Class_Rogue|Pers_Aggressive`, `Class_Healer|Pers_Calm`(`TODO` 조정).
- `EnemyPresetTable`: 프리셋 1에서 한 칸을 6(도발 전사)으로 바꿔 적이 도발을 쓰는 장면을 스모크에서 볼 수 있게(`TODO` — 프리셋 밸런스는 관찰 항목).

### 11.3 비주얼
- `HeroVisualEntry.Tint`(Color, 기본 흰색 = 변화 없음) 추가. 새 직렬화 필드 — 기존 엔트리는 흰색으로 읽힘(데이터 손실 없음).
- `HeroModel`: 카탈로그 Tint를 `_baseTint`로 기억하고, 모든 `Renderer`(소품 포함)에 `MaterialPropertyBlock`으로 `_BaseColor`를 설정(머티리얼 복사 없음). 피격 번쩍임·편성 흐림이 쓰는 기존 `SetTint`와 겹치므로 **실제 색 = 런타임 틴트 × 카탈로그 틴트**(성분별 곱) — 흰색 복원 시 카탈로그 틴트로 돌아간다. 알파 0 틴트(필드 추가 전 직렬화된 엔트리)는 흰색으로 읽는다. `FormationPawn`도 `HeroModel`을 지나므로 편성 무대에도 적용된다.
- **카탈로그 엔트리 빌드 시트**(사용자 Inspector 작업, 경로 `Assets/_Project/Art/Characters/KayKit/`):
  | CharacterId | Model | Animator | Right / Left Prop | Projectile | Tint (알파 1) |
  |---|---|---|---|---|---|
  | 6 | Models/Knight.fbx | AOC_Warrior | Props/sword_1handed / Props/shield_square | None | (0.55, 0.6, 0.7) 강철 |
  | 7 | Models/Rogue.fbx | AOC_Rogue | Props/dagger / Props/dagger | None | 흰색 |
  | 8 | Models/Mage.fbx | AOC_Healer | Props/staff / — | LightOrb (Muzzle Right) | (1.0, 0.92, 0.7) 금빛 |
  - 틴트가 소품에도 곱해진다(강철 검·방패가 푸른 회색) — 스모크에서 어색하면 조정.
  - Addressable 체크 필요(사용자): `Rogue.fbx`, `sword_1handed.fbx`, `shield_square.fbx`.

---

## 12. 돌연변이 활성

### 12.1 값
`Genetics_Mutation_Rate_Percent = 0.4`, `Cap = 2`, `Threshold = 8`(기존 키, 값만 변경). 유전 코드 변경 없음(`ApplyMutation = baseId + 100`이 SkillTable 101~107과 맞물림).

### 12.2 강화판 숫자 규칙 (잠정 `TODO`)
- `Power × 1.3`(Damage/Heal/Shield/DoT), `Duration + 1`(Duration > 0인 부품), StatMod `Mul`은 1에서의 거리 × 1.3(1.4 → 1.52, 0.7 → 0.61, 1.5 → 1.65), 쿨다운·사거리·반경 동일. 행에 직접 적는다. (2026-12-11 추가, 잠정 `TODO`: 계산 결과는 **소수 둘째 자리 반올림(half-up)**으로 행에 적는다 — 런타임 계산이 아니라 데이터 값이라 서버 재시뮬도 같은 값. 조건부 위력(`E*_BonusPower`)도 같은 ×1.3 — 예: 저격 112 = 2.6 → 3.38.)
- 이름 = 원본 + "+".

### 12.3 테스트 영향
- 기존 브리딩 테스트는 `FakeGameData`(돌연변이 키 미설정 → fallback 0)를 쓰므로 그대로 통과해야 한다. **rate > 0 경로 테스트를 새로 추가**(§14).
- 실제 CSV를 읽는 테스트가 있다면 기대값이 바뀔 수 있다 → 구현 시 확인, 바뀌면 rate=0을 명시하는 쪽으로 고친다.

---

## 13. 매치 연출 (Match 어셈블리)

### 13.1 스킬 애니 — 스킬별 (✅Q2)
- 근거: 캐릭터 6종과 애니 FBX가 모두 같은 뼈대 `Rig_Medium`이라 어떤 영웅이든 어떤 클립이든 재생할 수 있다(hero-visuals §2). 클래스별로 묶을 이유가 없다 → **애니는 스킬에 종속**.
- **베이스 컨트롤러**(`HeroAnimatorBuilder`): 트리거·상태 **2쌍** 추가 — `SkillGenetic`, `SkillClass`(공격 상태와 같은 전이 규칙). 각 상태의 기본 클립 = 서로 다른 자리 표시 클립(상수): `GeneticSkillBaseClipName = "Melee_Unarmed_Attack_Kick"`, `ClassSkillBaseClipName = "Melee_Unarmed_Attack_Punch_A"`.
  - 자리 표시 클립은 **다른 어떤 베이스 상태도 쓰지 않는 클립**이어야 한다(AOC override는 원본 클립 단위라 겹치면 엉뚱한 상태까지 바뀜). 위 두 클립은 지금 아무 데서도 안 쓴다. 빌더가 겹침을 검사해 Error로 멈춘다.
  - 클래스 AOC는 두 칸을 **덮어쓰지 않는다**(클래스 표에 열 추가 없음). 빌더 재실행(사용자 Editor 메뉴) 필요.
- **영웅별 런타임 override**(`HeroModel`): 컨트롤러를 꽂을 때 두 칸 중 클립이 있는 칸이 하나라도 있으면 클래스 AOC의 베이스 컨트롤러로 새 AOC를 만들어 클래스 override를 복사하고(AOC 중첩을 피함), 원본 이름이 각 자리 표시 이름인 칸을 그 칸 스킬 클립으로 교체한 뒤 `runtimeAnimatorController`에 꽂는다. 둘 다 없으면 클래스 AOC를 그대로 쓴다(복제 없음).
  - 복제한 AOC는 `UnityEngine.Object`라 **`HeroModel.OnDestroy`에서 `Destroy`**한다(누수 방지 — 영웅 1명당 최대 1개).
  - 두 칸의 `BaseSkillId`를 `Bind` 시점에 넘긴다. 편성 무대 모델(스킬 연출 없음)은 override하지 않는다.
  - 시전 시 `OnSkillCast`의 `kind`로 `SkillGenetic`/`SkillClass` 트리거를 고른다.
- **클립 출처** = `SkillVisualEntry.SkillClip`(§13.3). Addressable이 아니라 **직접 `AnimationClip` 참조**로 둔다. 이유: 클립은 작고, 같은 클립을 클래스 AOC들이 이미 직접 참조해서 메모리에 올라와 있으며, 카탈로그 자체가 부팅 프리로드로 영구 보유된다. 애니 FBX를 Addressable 서브에셋으로 등록하는 작업도 피한다.
- **잠정 클립**(전부 `Rig_Medium` FBX 메타에서 이름 확인됨, `TODO` 스모크 튜닝):
  | 강타 | 화염구 | 치유 | 방어막 | 가속 | 독격 | 도발 |
  |---|---|---|---|---|---|---|
  | Melee_1H_Attack_Jump_Chop | Ranged_Magic_Spellcasting | Ranged_Magic_Spellcasting_Long | Melee_Block | Ranged_Magic_Raise | Melee_Dualwield_Attack_Stab | Melee_2H_Attack_Spin |
  | 휩쓸기 | 약점 사격 | 서리 폭발 | 급소 찌르기 | 치유의 빛 |
  |---|---|---|---|---|
  | Melee_2H_Attack_Spinning | Ranged_Bow_Release | Ranged_Magic_Shoot | Melee_Dualwield_Attack_Chop | Ranged_Magic_Summon |
  - 화염구·약점 사격·서리 폭발은 투사체가 시전 틱에 나가므로 **동작 초반에 쏘는 클립**만 쓴다(hero-visuals V3 교훈 — `Raise`는 준비 동작이 길어 투사체 스킬에는 부적합. 가속은 투사체가 없어 괜찮다).
  - 강화판(101~107)은 원본 `BaseSkillId`의 클립을 쓴다.
- 감수하는 점: 손에 든 소품과 동작이 안 맞을 수 있다(활 든 궁수가 한손 찍기). ✅Q2b.
- Editor 테스트: 카탈로그의 `SkillClip`이 비어 있지 않은 칸은 `Rig_Medium` FBX의 클립인지(뼈대 호환), 빌더의 두 자리 표시 클립이 FBX에 존재하고 다른 상태와 겹치지 않는지.

### 13.2 떠다니는 글자 (`FloatingTextPool`)
- 씬 배치 MonoBehaviour(Match 씬, 사용자가 배치 + `[SerializeField] TMP_FontAsset _font` = `NotoSansKR-Black TMP SDF`). 3D `TextMeshPro`를 코드로 만들어 풀링(프리팹 불필요), 카메라를 향해 billboard, 위로 떠오르며 0.8초 페이드.
- 종류: 스킬 이름(흰색, 크게, 영웅 머리 위), 회복(초록 "+120"), 스킬 피해·DoT 피해(주황/보라 숫자), **기본 공격 피해 숫자(흰색, 치명은 크게 — ✅Q1)**, 회피("MISS"). 숫자는 `MatchViewObserver`가 `DamageNumberGate`로 `OnDamageTaken`과 원 이벤트를 짝지어 `HeroView.ShowDamageNumber`로 띄운다(이벤트 1건당 1개). `ShowHit`은 피격 연출과 MISS만 맡는다.
- 숫자는 ~~**실제 HP 감소량**(`OnDamageTaken.hpLost` — 보호막 흡수분 제외)~~ → **적용된 피해 − 보호막 흡수량**(원 이벤트의 최종 피해 `AttackResult.Damage`/DoT 피해 − `OnDamageTaken.absorbed`)을 쓴다 (2026-11-25 개정, deck-leader §8.3.2 — 마지막 한 방에서 남은 HP보다 큰 피해가 그대로 보인다. HP는 숫자로 보이지 않으므로 문제없음). 보호막이 일부를 막으면 그만큼 빠진 숫자, 다 막으면 "0" 대신 "흡수"(하늘색) — 판정은 지금처럼 `hpLost`·`absorbed`로. 회피("MISS")는 기존 `OnAttackResolved`/`OnSkillHit`의 `Evaded`로.
- 연출 시간은 매치 배속을 따른다(기존 애니 배속 연동과 같은 시간 스케일).

### 13.3 `SkillVisualCatalog` (Addressable SO, 주소 `SkillVisualCatalog`)
```
SkillVisualEntry
    int BaseSkillId                       // 유전 1~7 + 클래스 201~205 = 12칸 (강화 101~107은 원본 칸 사용)
    AssetReferenceGameObject CastVfx      // 시전자 위치
    AssetReferenceGameObject ImpactVfx    // 대상(또는 광역 중심) 위치
    AssetReferenceGameObject ProjectileVfx// 투사체 스킬 (비면 시전자의 ProjectileKind, 그것도 없으면 MagicOrb)
    AnimationClip SkillClip               // 시전 애니 (직접 참조, §13.1). 비면 Skill 상태의 자리 표시 클립
    Color PlaceholderColor                // 에셋이 비었을 때 자리 표시 색
    float EnhancedScale = 1.3             // 강화판은 같은 VFX를 키워서
StatusVisualEntry
    StatusKind Kind; AssetReferenceGameObject LoopVfx; Color PlaceholderColor
```
- 부팅 프리로드(`HeroVisualPreload`와 같은 지점, 같은 `IAssetService`). 카탈로그 자체가 없으면 Warn 1회 + 전부 자리 표시.
- 사용자가 VFX 에셋을 받으면 칸만 채운다(⏸Q11). 에셋 조건(URP 호환·라이선스·`Assets/_Project/Art/VFX/`)은 design §9.

### 13.4 자리 표시 VFX (`PlaceholderVfx`)
- 코드로 `ParticleSystem`을 만든다(파티클 셰이더를 `Shader.Find`로 찾아 머티리얼 1개를 런타임 생성·캐시한다. 셰이더가 빌드에서 빠지는 Player 빌드는 `MatchLauncher._placeholderVfxMaterial`로 머티리얼을 넣는다). 종류 3가지: 터짐(시전·착탄, 0.4초), 고리(광역 반경 표시 — 반경 크기에 맞춤), 지속(상태 — 영웅에 붙어 반복).
- 색 = 카탈로그 `PlaceholderColor`(없으면 스킬별 기본색 표 — 코드 상수 `TODO`).
- 풀링(스킬 VFX는 라운드당 수십 번).

### 13.5 상태 지속 VFX (`StatusVfxView`)
- `HeroView`의 자식 컴포넌트. `StatusKind`별로 지속 VFX 1개를 켜고 끈다(같은 종류 재적용 = 유지).
- **이벤트가 아니라 상태에서 맞춘다**(K3 구현, 리뷰 반영): `HeroView.LateUpdate`가 `StatusVfxView.ComputeMask`(영웅의 `Statuses`·`ShieldTicks`·`IsTaunted`를 읽기 전용, 할당 없음)로 원하는 종류 집합을 만들어 `Reconcile`한다. 이벤트로 켜고 끄면 같은 종류가 두 출처에서 걸렸을 때 먼저 끝난 쪽이 오라를 꺼 버리고, 갱신은 Applied만 나와 개수를 셀 수도 없기 때문이다. `RoundInProgress`가 아니면 0으로 맞춰 라운드 사이엔 꺼진다. `OnStatusApplied`/`OnStatusEnded`의 뷰 처리는 비워 두었고, `PlayDeath`는 `ClearStatusVisuals`로 전부 끈다. `StatusKind` 매핑은 `SkillExecutor`가 Combat internal이라 `StatusVfxView.KindOfStatMod`에 중복(테스트로 고정).
- HP바 프리팹은 **바꾸지 않는다**(빌드 시트 작업 회피). 상태는 VFX로만 표시.

### 13.6 `MatchViewObserver` / 통계
- `MatchViewObserver : ISimObserver, ISkillObserver` — 각 이벤트를 `HeroView` 메서드로 라우팅(`ShowSkillCast`, `ShowDetonation`, `ShowHit`, `ShowDamageNumber`, `ShowHeal`). 상태 이벤트는 라우팅하지 않는다(§13.5). Unity-null 확인은 기존과 같은 방식.
- `CompositeSimObserver`: 두 자식 중 `ISkillObserver`인 쪽에 전달하도록 `ISkillObserver` 구현.
- `MatchStatsCollector : ISkillObserver` — **스킬 피해·DoT 피해도 팀 피해 통계·영웅별 피해(MVP)에 넣는다**(✅Q3). 기본 공격과 같은 기준(원시 피해량, 오버킬 포함, 회피 제외 — rewards-season Q3). DoT는 `source` 영웅의 기여로 센다. 회복은 통계 밖(v1).
- 피해 숫자 표시와 통계는 서로 다른 값이다(숫자 = 적용된 피해 − 보호막 흡수(2026-11-25 개정), 통계 = 원시 피해 — 기존 통계 기준 유지). 보호막 때문에 둘이 달라질 수 있으며 의도한 차이다.
- 투사체 스킬의 투사체 뷰: 기존 `ProjectilePool`을 재사용(`OnSkillCast`의 `flightSeconds > 0`이면 발사). **대상이 비행 중에 죽어도 사라지지 않고** 대상의 마지막 위치까지 날아간다(✅Q5 — sim이 그 자리에서 터뜨림). 착탄 VFX는 `OnSkillDetonated`의 중심 좌표에서.

---

## 14. 테스트 (EditMode)

### 14.1 회귀 (필수 통과)
- `MeleeGoldenTests` **무수정 통과** — 스킬 없는 매치 비트 동일(§7.2).
- `CombatProjectileTests`·`CombatSimulationAiTests`·`CombatSimulationTests`·`BehaviorEvaluatorTests` 무수정 통과.
- 기존 브리딩 결정성 테스트 무수정 통과(§12.3).

### 14.2 신규
- **SkillCatalog**: 행 해석(enum·부품 2칸·조건부 배율), `Find` 강화 fallback(101 없음 → 1 + Warn), 클래스 구간은 fallback 없음, 없는 Id → null.
- **두 스킬 칸**:
  - 조립: 유전 칸 = 발현 스킬, 클래스 칸 = `ClassSkillId`. 적 프리셋도 두 칸. `ClassSkillId` 0/누락 → 클래스 칸 빈칸.
  - 쿨다운 독립: 유전 시전이 클래스 쿨을 안 바꿈(역도 같음), 라운드 시작 쿨 = 각자 ×0.5.
  - 우선순위: 두 칸 모두 쿨·사거리·조건 충족 → 이번 박자 유전, 다음 박자 클래스. 유전이 쿨 중이면 클래스.
  - 자동 끄기 칸별: `GeneticSkill` 슬롯만 있으면 유전 자동 끔 + 클래스 자동 유지.
  - 사거리 안 칸이 있으면 다른 칸 접근 안 함 / 둘 다 아군 스킬이고 둘 다 사거리 밖이면 유전 칸 대상으로 접근.
- **조건부 배율(급소 찌르기)**: 대상 HP 50.0% → 1.5배, 49.9% → 2.5배(엄격히 미만), 판정이 RNG를 소비하지 않음(같은 시드에서 굴림 값 동일).
- **효과 부품**(작은 2v2 시나리오, 고정 시드):
  - Damage: `ComputeSkillDamage` 굴림 순서·회피 시 추가 소비 없음, 회피 시 E2(DoT) 미적용.
  - Heal: 최대 HP 초과 없음, 반환값 = 실제 회복량.
  - Shield: 흡수 후 남은 피해만 HP 감소, 만료 시 흡수량 0, 재적용 = max.
  - StatMod: 가속 중 이동 거리 = ×1.4, 기본 공격 쿨 ×0.7(설정 시점만), Defense 배율이 피해식에 반영, 같은 가족 재적용 = 시간 갱신·1에서 먼 값.
  - DoT: 4초/0.5초 = 정확히 8회(30Hz), 방어 무시, DoT 처치 시 `LastKilledBy = Source`, DoT 틱은 `AttackedRecency` 불변.
  - Taunt: 도발당한 적의 `CurrentTarget = 시전자`(canAct 틱), 시전자 사망 시 다음 ①b에서 해제 + `OnStatusEnded` + `RedecideBehavior`, 도발 중 행동 추첨 RNG 소비 없음.
  - Shield 소진: 흡수량 0이 되면 다음 ①b에서 종료 이벤트. `OnDamageTaken`: 일부 흡수(hpLost + absorbed = 원시 피해), 전부 흡수(hpLost 0).
  - 광역: 반경 경계(같음 포함), processOrder 순 적용.
- **발동**: 자동 규칙 5종 각각 충족/불충족, 칸별 `AutoEnabled`(슬롯 유무), 슬롯 첫 충족 우선·RNG 미소비(스킬 슬롯 추가 전후 공격 타겟 추첨 결과 동일), 다른 칸 슬롯은 무시, 셀렉터 표(§8.3) 각 칸.
- **시전 규칙**: 스킬 = 행동 1회(같은 틱 기본 공격 없음, 공격 쿨 재설정), canAct 대기, 라운드 시작 쿨 = ×0.5, 라운드 리셋 시 상태 비움.
- **아군 접근**: 사거리 밖 아군 → 접근 이동, 사거리 진입 틱에 시전, 대상 회복 시 접근 중단, 도발 중엔 접근 안 함, 접근 중 기본 공격 유지.
- **투사체 스킬**: 착탄 틱 적용, 주 대상 사망 시 죽은 자리에서 폭발(`OnSkillDetonated` 발생, 광역은 주변 생존자에게 적용, 단일은 효과 없음), 시전자 사망 후 착탄 적용.
- **결정성**: 스킬 있는 5v5(유전 7종 + 클래스 5종이 모두 등장하도록 구성) 같은 시드 2회 → 결과 비트 동일. 새 골든 지문을 캡처해 고정(이후 스킬 회귀 기준).
- **관찰자**: 이벤트 인벤토리(§9.2) 각 행의 발생/미발생, 관찰자 null이어도 결과 동일.
- **데이터 검증**: `ValidateSkills` Error/Warn 케이스, 실제 테이블 19행 확인(재임포트 전이면 실패 — CLI는 재임포트 후 실행), CSV ↔ 테스트용 행 복사본 필드 일치.
- **유전**: rate 0.4·풀 8 이상에서 돌연변이 발생 시 발현 = 원본+100, 풀에는 원본만.
- **UI**: `SkillNameOrNull`(SkillTable 우선 → 인자 이름 → null), 강화 `SourceOf`가 BaseSkillId로 비교, 영웅 상세 클래스 스킬 칸(있음/`ClassSkillId` 0이면 숨김).
- **Editor**: 빌더 클립 표 새 열 이름이 FBX에 존재.

---

## 15. 머릿속 시뮬레이션 (체크리스트 4)

**A. 사제 힐 (자동)** — 라운드 시작: 사제 엘렌(유전 치유 쿨 5초 → 2.5, 클래스 치유의 빛 쿨 12초 → 6.0). 2.5초 뒤 유전 칸 쿨 0. 매 틱 `Decide` → `AllyHpBelow(70)`: 아군 HP 비율 최저 = 전사 그라르 82% → 조건 미충족, null. 평소 이동·공격. 6초째 그라르 64% → 대상 그라르. 거리 700 > 600 → `SkillApproachTarget = 그라르`, 엘렌이 그라르 쪽으로 이동(평소 Retreat 이동 대신). 다음 틱 590 → 사거리 안, `canAct` true → `Cast`: 쿨 5초, 공격 쿨 1초, `OnSkillCast` → 뷰: Spellcasting_Long 애니 + 머리 위 "치유" + 시전 VFX. `Heal` → 그라르 +150 → `OnHealed` → 그라르 머리 위 "+150"(초록). 6초째 클래스 칸(치유의 빛) 쿨 0, `AllyHpBelow(80)`: 최저 = 궁수 리나 76% → 거리 450 > 300 → 유전 칸은 쿨 중이라 후보 없음 → 클래스 칸 대상으로 접근 → 300 안 → `Cast(SkillClass)` → 엘렌 주변 300 안 아군(엘렌·리나·그라르) 모두 회복. 뷰는 `SkillClass` 트리거 → Summon 애니. ✔ 빈 곳 없음.

**B. 도발 전사 vs 적 궁수** — 적 프리셋의 브론(도발)이 반경 300 안에 적 2명이 들어오자(`EnemiesInRadius ≥ 1`) 시전. 대상 집합 = 반경 안 **적**(§6.2 규칙) 2명 → 각자 `TauntedBy = 브론, TauntTicks = 90`. Caster 부품 → 브론 Defense ×1.5 3초. 우리 궁수 리나는 다음 canAct 틱에 도발 확인 → `CurrentTarget = 브론`(Reaction·추첨 건너뜀). 뷰: 리나 머리 위 붉은 도발 VFX. 3초 후 ①b에서 만료 → `OnStatusEnded(Taunt)` → VFX 끔 → 리나는 `RedecideBehavior`가 true면 다음 canAct에 추첨 재개. ✔ — 확인: 도발 중 리나의 `RedecideBehavior`는 기본 공격마다 true가 되지만 도발 분기가 추첨을 막는다. 만료 후 첫 canAct에서 추첨 → 결정적.

**C. 화염구가 날아가는 동안 대상 사망** — 마법사 칼이 적 도적에게 화염구(비행 0.5초). 날아가는 동안 우리 전사가 도적 처치. 착탄 틱: 중심 = 도적이 죽은 자리 → `OnSkillDetonated` → 반경 150 안 살아있는 적(옆에 있던 적 궁수)에게 피해 굴림 → `OnSkillHit(궁수)`. 도적은 이미 죽어 대상에서 빠짐. 뷰: 투사체 뷰는 죽은 자리까지 날아가 착탄 VFX. ✔ — 확인: 투사체 뷰가 "대상 사망 시 사라짐" 기존 규칙을 스킬 투사체엔 적용하지 않고 마지막 위치까지 날아가야 한다(§13.6에 반영).

**D. 매니저가 슬롯으로 힐 통제** — TacticEdit에서 엘렌의 슬롯 0 = "자신 HP < 50% → 유전 스킬 사용(기본 대상)" 추가 → 유전 칸 `AutoEnabled = false`(클래스 칸 치유의 빛은 자동 유지). 다음 라운드: 엘렌 HP 80%인 동안 유전 치유는 안 쓴다(아군이 다쳐도 — 광역 치유의 빛은 자동 규칙대로 씀). HP 45% → 슬롯 0 충족 → `Default` 셀렉터 = HP 비율 최저 아군(자신 45%가 최저면 자신) → 시전. ✔ — 의도한 대로 "조건이 대상과 다를 수 있음"이 드러남 → ⏸Q4에 기록됨.

**E. 3세대 교배 돌연변이** — 3세대 부모 둘(스킬 풀 8) 교배 → 발현 강타(1) → `count(1)=3` → 확률 min(0.4×3, 2) = 1.2% → 당첨 → 발현 101. 브리딩 결과 화면: `SkillNameOrNull(101)` = "강타+", 출처 = BaseSkillId 1이 부모 풀에 있음 → "돌연변이" 표시. 매치: `SkillCatalog.Find(101)` → 강타+ (Power 2.86). VFX = BaseSkillId 1 항목 × 1.3 크기. ✔

**G. 도적: 독격(유전) + 급소 찌르기(클래스)** — 라운드 시작 유전 쿨 4.0, 클래스 쿨 5.0. 4초째 독격 시전(적 전사 HP 90% → 1.0배 + 독 4초). 5초째 클래스 쿨 0이지만 공격 쿨(1초)이 아직 → 대기. 6초째(다음 박자): 유전 쿨 중 → 클래스 칸만 후보 → 급소 찌르기, 대상 HP 72% → `PowerAgainst` = 1.5배. 독·평타로 적 전사 HP 45%가 된 15초째 다시 급소 → 2.5배 → 처치. 처치 시 `LastKilledBy = 도적`, 남은 독은 `ClearStatusesOnDeath`로 사라짐. ✔ — 확인: 독격(12초째 쿨 0)과 급소(15초째)가 겹치는 박자가 오면 유전(독격) 먼저 → 급소는 다음 박자.

**F. CSV 재임포트 전 실행** — `SkillTable.json` 없음 → graceful 빈 목록 + Warn → `Find`가 전부 null → 모든 영웅 두 칸 모두 비어 있음 → 기존과 같은 전투. (`HeroClassTable.json`이 옛 버전이면 `ClassSkillId = 0` → 클래스 칸만 비고 유전 스킬은 동작.) 작전 편집에 "스킬 사용" 행이 안 보임(TacticActionTable도 재임포트 전). ✔

---

## 16. 구현 슬라이스 (각 슬라이스 = 구현 → 리뷰 → CLI → 스모크 → 확인)

| 슬라이스 | 내용 | 제안 모델 |
|---|---|---|
| **K1 sim 스킬 코어** | §2(데이터 전부 — SkillTable 19행·`ClassSkillId`·TacticAction 6행)·§3~§9(두 칸 sim·발동·관찰자 인터페이스)·§14.1~14.2 sim 테스트. 뷰는 로그만(`Log.Combat`) | **Opus** (결정성 핵심 — CLAUDE.md 승격 기준) |
| **K2 콘텐츠·메뉴** | §10 영웅 상세(스킬 2칸)·이름 조회·출처, §11 신규 영웅·획득 경로·Tint, §12 돌연변이 활성 | Sonnet |
| **K3 매치 연출** ✅ 완료(2026-11-02) | §13 애니·떠다니는 글자·VFX 카탈로그·자리 표시·상태 VFX·통계 | Sonnet |
- K1 스모크: 매치에서 Console 로그로 시전·효과·상태 만료가 보이는지, 기존 매치 흐름이 안 깨지는지.
- K3 다음에 사용자 VFX 에셋이 오면 카탈로그 칸 채우기 + 스모크(별도 소작업).

---

## 17. Open Questions

> **이번 단계에서 막혀 있는 것: 없음**(2026-10-29 Q1~Q3 결정).

- ✅ **Q1 기본 공격 피해 숫자** — 띄운다(사용자 2026-10-29, §13.2). 화면이 시끄러우면 스모크 후 조정.
- ✅ **Q2 스킬 애니** — **스킬별**. 같은 `Rig_Medium` 뼈대라 클래스와 무관하게 공유 가능(사용자 지적 2026-10-29). 영웅별 런타임 AOC override로 구현(§13.1).
- ✅ **Q2b 소품과 스킬 동작 불일치**(활 든 궁수가 한손 찍기 등) — K3 스모크 통과, 현재 클립 유지(2026-11-02). 나중에 어색하면 스킬 클립을 "무기 무관" 동작(Spellcasting·Raise 계열) 위주로 바꾸거나, 무기 계열별 클립 2종을 둔다.
- ✅ **Q3 스킬·DoT 피해 통계** — 넣는다(사용자 2026-10-29, §13.6). 회복량 통계는 ⏸(v2 결과 화면 개편 때).
- ⏸ **Q4 슬롯 조건 대상과 스킬 대상이 다를 수 있음** — 조건 `Ally` = 가장 가까운 아군, 스킬 `Default`/`LowestHP` = HP 비율 최저 아군. decide-by: 스모크에서 매니저 입장에서 헷갈리면 조건 대상에 `LowestHpAlly` 추가(combat-ai 조건 확장과 함께).
- ✅ **Q5 투사체 스킬은 도착하면 무조건 터짐** — 주 대상이 죽었으면 죽은 자리에서 터지고, 살아있는 주변 대상에게 적용. 회피는 그 대상의 피해와 나머지 부품만 막는다(사용자 2026-10-29, §6.4).
- ✅ **Q6 상태 개수 제한 없음** — 걸리는 대로 다 걸린다(사용자 2026-10-29). 처음 초안의 "6칸 고정 배열"은 할당을 피하려는 구현 방식이었을 뿐 게임 규칙이 아니었다 → 미리 크기를 잡은 `List`로 바꿔 제한을 없앰(§4.1·§5).
- ⏸ **Q10 두 스킬 대기 중 손실** — 유전 스킬이 사거리 안에서 canAct를 기다리는 동안 클래스 아군 스킬 접근을 하지 않는다(§7.1 4)). 사제가 유전 강타(근접)를 들고 있으면 힐하러 못 가는 순간이 생길 수 있다. decide-by: K1 스모크 관찰.
- ⏸ **Q7 신규 영웅 이름·스탯·확률·프리셋 배치** — 전부 잠정. K2 스모크(2026-11-02)는 동작만 확인했고 값은 미정. decide-by: 팀 전술 이후 밸런스 조정 때.
- ⏸ **Q9 VFX 에셋 연결**(design ⏸Q11) — 후보 4개 검토(2026-10-29):
  - **Game VFX - Buff Collection (URP)**(Eric VFX Studio, Asset Store $5.99, URP 호환, 4.9MB) — 사용 가능 후보. 상태 VFX(보호막·가속·방어 증가·독)에 맞는 버프 계열. 효과 목록·Particle System 여부는 페이지에 없음 → 구매 전 Package Content 탭 확인.
  - **VFX Graph - Fire Ball 02**(TwoUncles, Asset Store 무료, URP 전용) — **VFX Graph 기반** → `com.unity.visualeffectgraph` 패키지 추가 필요(manifest 변경 = 사용자 승인 대상, 새 기술 트레이드오프 검토 대상). 뷰는 `ParticleSystem`과 `VisualEffect` 두 종류를 재생할 수 있어야 함.
  - **Slash Trail FX Elemental**(SoftTofuVFX, Fab 유료) · **Mixed Magic - Spell VFX Pack**(Ugur VFX Studios, Fab) — **언리얼 전용(Niagara)** → Unity에서 사용 불가.
  - **보류(사용자 2026-10-29)**: 후보가 모두 애매해서 실제 에셋 연결은 미룬다. K3는 **자리 표시 VFX만으로 완결**하고(§13.4), 카탈로그 칸은 비워 둔다. decide-by: 맞는 팩을 찾았을 때(VFX Graph 도입 여부도 그때 트레이드오프 검토).

## v2 백로그
- **(v2)** 서버 재시뮬: 스킬 상태가 정수 틱이라 유리. 남은 위험 = StatMod float 곱(크로스플랫폼 IEEE 동일성 — 기존 이동 연산과 같은 수준).
- **(v2)** 데이터 드리븐 AI 그래프의 스킬 노드(Release Stages v2).
- **(v2)** 장비 스킬 — `Skills` 배열에 칸 추가(S6), `ActionCategory`에 `EquipmentSkill`, 우선순위 표 확장.
- **(v3+)** 클래스 승급 시 `ClassSkillId` 교체·강화(design §5b).
- **(v2)** 캐스팅 시간·인터럽트·스턴·침묵(design ⏸Q7).
- **(v3+)** 인자 강도 → Power 보정(design ⏸Q9).
