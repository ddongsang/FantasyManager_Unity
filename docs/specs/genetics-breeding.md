# 유전 시스템 — 교배/발현 구현 명세 [Unity]

> 작성: 2026-09-18. **migration §7 7단계** ("유전 시스템 — 교배 merge / 발현 추첨 / 세대 상한").
> 재활용: `docs/design/02-systems/genetics.md`(로직 100%). 알고리즘 이식 원천: `docs/specs/_archive/genetics-§1-§5-implemented.md` §2(BreedChild)·§3(ExpressFromPool 가중 추첨·돌연변이)·§4(dominance 데이터).
> 기반 결정: 서버 권한 로직 = `CombatRng` 미사용(ADR 2026-09-11) / `IGameDataProvider` 정적 데이터(ADR 2026-09-08) / 어셈블리 계층 `Genetics` = `Data`+`Core` 참조(ADR 2026-09-11 / 2026-09-16) / raw-primitive 직렬화(ADR 2026-09-16).
> Release Stage: **MVP (v1)**.
> 진행 방식: **한 번에 전체 포팅** — 이 spec 하나로 교배·발현·세대상한 전체를 명세하고, 구현·리뷰·EditMode CLI·Play Mode 스모크 각 1회.
> **원칙: 단순 포팅 아님.** 아카이브를 기계적으로 옮기지 않고, Unity/POCO/결정성 맥락에서 더 나은 방식이 있으면 개선한다(메모리 `improve-not-just-port`). 개선분은 §0.1.

---

## 0. 범위 (Scope)

3단계(영웅 데이터 모델)가 남긴 `AllelePool.Merge` / `HeroInfo`·`HeroGeneticInfo`(발현 필드·세대상한·쿨다운 판정)·dominance POCO·CSV를 재료로, **교배 실행(`BreedChild`)** 과 **발현 추첨(`ExpressFromPool`)** 을 채운다. 유전 코어는 순수 .NET(UnityEngine-free) — v2에 서버 백엔드로 이전될 코드(§1).

### ✅ 포함 (7단계)
- **`GeneticsRng`** — 유전 전용 결정성 RNG(xorshift128, `CombatRng`와 동일 알고리즘이지만 **Genetics 소유 별도 타입**; ADR 2026-09-11이 Genetics의 `CombatRng` 의존을 금지) (§2)
- **`GeneticsEnums`** — `AlleleDominance`(Dominant/Recessive) enum + string 파서(DTO의 `Dominance` 문자열 해석) (§3)
- **`GeneticsTuning`** — 조립 시 `IGameDataProvider.GetConstant`로 가중치·돌연변이 상수 1회 해석 (§4)
- **`AlleleExpression`** — 가중 추첨(dominant 3 / recessive 1, weight = 가중치×보유수, **AlleleId 오름차순 정렬 후 정수 누적 추첨**) + 기본 스킬 돌연변이 후처리(**구조 완비·v1 비활성**, §5)
- **`BreedingService.BreedChild`** — 순수 함수: 입력 검증 → 세대 결정 → CharacterId 통째 50:50 → 풀 merge → 발현 → 부모 스냅샷 → 자식 `HeroInfo` 반환. **부수효과 0**(자원 차감·쿨다운 착수·컬렉션 등록·저장은 호출자 = 9단계) (§6)
- **`BreedResult` / `BreedingValidation`** — 순수 교배 실패 사유 enum(9단계가 자원/슬롯 사유를 별도로 앞단 검증) (§6.1)
- **ConstantTable 신규 키 5개** — 가중치·돌연변이 파라미터(돌연변이율 = **0 = 비활성**) (§7)
- **디버그 스모크 경로** — 교배 UI가 아직 없으므로(UI=8단계) 개발용 트리거로 컬렉션의 두 영웅을 교배→추가→저장→로그 (§8)
- 결정성 재현 + merge/발현 통계/세대상한 단위 테스트 (§11)

### ❌ 범위 밖 (9단계 / v2)
- **브리딩 슬롯(시간 진행)·`RequestBreed`·`ClaimChild`·`CanBreed`(자원 포함)** — **9단계(획득 시스템)**. `BreedChild`는 순수 함수만; 슬롯·자원·쿨다운 착수는 호출자.
- **자원(골드/혈통 에센스) 차감·`PlayerInfo`·SaveData 자원/슬롯 섹션** — 9단계. SaveData는 현재 `UserId`+`Heroes`만(교배 자식은 기존 `HeroCollection` 경로로 저장).
- **양친 쿨다운 착수(`StartBreedCooldown`)** — 호출자(9단계). `BreedChild`는 쿨다운을 **판정만**(`IsBreedReady`), 착수 안 함.
- **돌연변이 실제 발동** — 코드는 완비하되 `Genetics_Mutation_Rate_Percent=0`으로 비활성. 스킬 시스템(v2) + `EnhancedSkillTable` 도입 시 값만 켜기(사용자 결정 2026-09-18, §5.4).
- **인자 강도(Trait Intensity → 전술 가중치)** — v2. 발현은 **단일 AlleleId만** 반환; 보유수 정보는 자식 풀에 보존되어 v2 전술 시스템이 참조(design §3-2).
- **발현 형질의 전투 반영** — 현재 전투 AI는 작전슬롯/역할/자세 3계층만 사용. `ExpressedPersonality`/`ExpressedBasicSkill`은 **데이터 전용**(UI·가계도·v2 전술용). 7단계는 값 생성까지.
- **(B) Dominance Rank 마이그레이션** — 인자 15개↑ / 메타 신호 시(design §3-1). v1은 (A) 이분법.
- **가챠/영입 1세대 생성** — `HeroFactory.CreateFirstGen`(3단계, 존재). 9단계 가챠가 이를 호출.

### 0.1 아카이브(UE) 대비 개선 (단순 포팅 아님)
| # | 개선 | 아카이브(UE) | 이 spec(Unity) | 이득 |
|---|---|---|---|---|
| I1 | **발현 정수 누적 추첨** | `Rng.RandRange(0, TotalWeight-1)` float 아님이나 UE Sort는 TMap→TArray 후 정렬 | 가중치가 전부 정수(가중치×보유수)이므로 **정수 산술**로 누적 추첨. float 경로 없음 | float residual 오차 없음·단순·테스트/디버그 재현 안정(교배는 서버가 결과를 **직접 계산**하므로 클라 재시뮬 검증은 불필요 — §13 시드) |
| I2 | **BreedChild = 순수 static** | `UGeneticsSubsystem` 멤버 + `GetGameInstance()->GetSubsystem` 내부 조회(숨은 전역 의존) | **static + 모든 의존 매개변수**(provider·부모·seed·now). 로케이터 접근 0 | UE §2.7 "마이그레이션 친화"를 구조로 강제(서버 이전 시 그대로) + 테스트 용이 |
| I3 | **결정성 RNG = Genetics 소유** | `FRandomStream`(UE 공용) | `GeneticsRng`(xorshift128, Genetics asmdef 소유). `CombatRng`(Combat 소유, 공유 sim 계약) 미참조 | ADR 2026-09-11 준수(도메인별 결정성 경계), Genetics→Combat 의존 없음 |
| I4 | **돌연변이 상수 = ConstantTable** | C++ 상수(`MutationThreshold=8`, `MutationRate=0.4`) 하드코딩 | ConstantTable 키(§7). v1 rate=0로 비활성, v2 값만 교체 | 재컴파일 없이 튜닝/활성, CombatTuning 패턴과 일관 |

> I1·I2·I3은 **동작 불변/순개선**(결과 동일, 방식만) → 바로 적용. I4는 동작 동일(값이 UE와 같으면 동일 결과)이나 v1은 rate=0으로 의도적 비활성(§5.4).

---

## 1. 아키텍처 & 어셈블리

- 위치: **`Assets/_Project/Scripts/Genetics/`** (asmdef 껍데기 이미 존재 — `FantasyManager.Genetics`, `Data`+`Core` 참조. **수정 불필요**).
- 타입 선택: 전부 **plain C#**(static 서비스 + POCO). MonoBehaviour는 §8 디버그 트리거만(별도 asmdef).
- **UnityEngine-free 제약(핵심)**: `Genetics/` 신규 코어 코드는 `using UnityEngine;`를 넣지 않는다. 교배/발현은 서버 권한 로직(design)이고 v2에 헤드리스 .NET 백엔드로 이전 예정 — `System`·`FantasyManager.Data`·`FantasyManager.Core`(Log)만 사용. `System.Random`/`UnityEngine.Random` 금지, 난수는 `GeneticsRng`.
- **로깅**: `Log.Warn`(데이터/입력 오류, 항상 켜짐) + `Log.Info`류(교배 성공 요약). 매 인자 로그 금지.
- 의존 방향: `Genetics` → `Data`(POCO·DTO·`IGameDataProvider`) + `Core`(`Log`). **`Combat`·`Hero`·`Meta` 미참조**(단방향, 하위만).

### 1.1 신규 파일
```
Genetics/
  GeneticsRng.cs        — 결정성 xorshift128 (Genetics 소유) (§2)
  GeneticsEnums.cs      — AlleleDominance + string 파서 (§3)
  GeneticsTuning.cs     — ConstantTable 해석(가중치·돌연변이) (§4)
  AlleleExpression.cs   — 발현 가중 추첨 + 돌연변이 후처리 (§5)
  BreedingService.cs    — BreedChild(순수) + BreedResult + BreedingValidation + MakeSnapshot (§6)
```
(별도 asmdef, App/개발용)
```
App/Debug/
  DebugBreed.cs         — 개발용 교배 트리거 MonoBehaviour (§8). App asmdef(Genetics·Core·Data 참조).
```

---

## 2. `GeneticsRng` (결정성 RNG)

`CombatRng`와 **동일 알고리즘**(xorshift128 + SplitMix32 시드 확장)이나 `FantasyManager.Genetics` 소유의 **별도 struct**. `CombatRng`는 Combat 소유(클라/서버 공유 sim 계약)이며 그 doc-comment가 "Genetics/Meta는 의존 금지"를 명시 → 복제가 아니라 **도메인 경계 준수**(ADR 2026-09-11).

```csharp
namespace FantasyManager.Genetics
{
    public struct GeneticsRng
    {
        private uint _x, _y, _z, _w;
        public GeneticsRng(uint seed) { /* SplitMix32 4회로 128비트 확장, all-zero 방지 */ }
        public uint NextUInt() { /* xorshift128 */ }
        public float NextFloat01() => (NextUInt() & 0xFFFFFFu) / 16777216f; // 24bit
        public int Range(int minInclusive, int maxExclusive)
            => minInclusive + (int)(NextUInt() % (uint)(maxExclusive - minInclusive));
        public bool RollPercent(float chancePercent) // <=0 → false(무추첨), >=100 → true, else NextFloat01*100<chance
    }
}
```

- **무추첨 조기반환**: `RollPercent(chance)`는 `chance<=0`이면 **`NextUInt` 미호출** 후 false(`CombatRng`와 동일). → 돌연변이 rate=0일 때 스트림 불변(§5.4).
- 값 타입: `BreedChild`가 한 인스턴스를 만들어 모든 추첨에 **`ref`로 공유**(추첨 순서 고정 = 결정성).

---

## 3. `GeneticsEnums`

```csharp
namespace FantasyManager.Genetics
{
    public enum AlleleDominance { Recessive = 0, Dominant = 1 }

    public static class GeneticsEnumParse
    {
        // DTO의 string Dominance("Dominant"/"Recessive") → enum. 대소문자 무시, 미상 → Recessive + Log.Warn.
        public static AlleleDominance ParseDominance(string s);
    }
}
```
- DTO(`PersonalityAlleleData`/`SkillBasicAlleleData`)가 `Dominance`를 **string**으로 보관하는 이유: `Data` asmdef이 `Genetics` enum을 참조할 수 없어서(하위 계층). 파싱은 발현 시점(Genetics)에서.

---

## 4. `GeneticsTuning`

조립(교배 1회) 시 `IGameDataProvider.GetConstant<T>`로 상수를 1회 해석해 보관. CombatTuning 패턴과 동형.

```csharp
public sealed class GeneticsTuning
{
    public readonly int WeightDominant;        // Genetics_Weight_Dominant (기본 3)
    public readonly int WeightRecessive;       // Genetics_Weight_Recessive (기본 1)
    public readonly int MutationThreshold;     // Genetics_Mutation_Threshold (기본 8)
    public readonly float MutationRatePercent; // Genetics_Mutation_Rate_Percent (기본 0 = 비활성)
    public readonly float MutationCapPercent;  // Genetics_Mutation_Cap_Percent (기본 2)

    public GeneticsTuning(IGameDataProvider data) { /* GetConstant(key, fallback) */ }

    public int WeightOf(AlleleDominance d) => d == AlleleDominance.Dominant ? WeightDominant : WeightRecessive;
}
```
- 세대 상한 N=4는 **여기 두지 않음** — `HeroGeneticInfo.CanBecomeParent()`(구조적 설계 상수, 이미 존재)가 단일 출처.

---

## 5. `AlleleExpression`

### 5.1 발현 시그니처
```csharp
public static class AlleleExpression
{
    // 성격: 돌연변이 없음
    public static int ExpressPersonality(
        AllelePool pool, IReadOnlyDictionary<int, AlleleDominance> dominance,
        GeneticsTuning tuning, ref GeneticsRng rng);

    // 기본 스킬: 발현 후 돌연변이 후처리(§5.3)
    public static int ExpressBasicSkill(
        AllelePool pool, IReadOnlyDictionary<int, AlleleDominance> dominance,
        GeneticsTuning tuning, ref GeneticsRng rng);

    // 공통 가중 추첨(private)
    private static int ExpressFromPool(
        AllelePool pool, IReadOnlyDictionary<int, AlleleDominance> dominance,
        GeneticsTuning tuning, ref GeneticsRng rng);
}
```
- **출력**: 발현된 AlleleId. 빈 풀 / 가중치 합 0 → `0`. dominance 딕셔너리는 `BreedingService`가 provider 리스트에서 1회 구축(§6.4).

### 5.2 `ExpressFromPool` 의사코드 (결정성 핵심)
```
ExpressFromPool(pool, dominance, tuning, ref rng):
    if pool.IsEmpty(): Log.Warn; return 0

    # 1. (id, weight) 수집. weight = tuning.WeightOf(dom) × count
    entries = []
    for e in pool.Entries:
        if not dominance.TryGet(e.Id, out dom): Log.Warn("unknown allele {e.Id}, skip"); continue
        entries.Add((e.Id, tuning.WeightOf(dom) * e.Count))

    # 2. AlleleId 오름차순 정렬 — AllelePool.Entries는 merge/삽입 순서라 비결정적 → 정렬 필수
    entries.SortBy(id ascending)

    total = sum(weight)
    if total <= 0: return 0

    # 3. 정수 누적 추첨
    pick = rng.Range(0, total)          # [0, total)
    acc = 0
    for (id, w) in entries:
        acc += w
        if pick < acc: return id
    return entries.last.id              # 도달 불가(가드)
```
> **결정성 핵심**: `AllelePool.Entries` 순서는 의미 없음(Merge가 삽입 순서로 쌓음). AlleleId 오름차순 정렬 후 추첨해야 같은 시드 → 같은 결과. (UE §3.3과 동일 원칙.)

### 5.3 `ExpressBasicSkill` 돌연변이 후처리
```
ExpressBasicSkill(pool, dominance, tuning, ref rng):
    expressed = ExpressFromPool(pool, dominance, tuning, ref rng)
    if expressed == 0: return 0

    # 돌연변이(§5.4): rate=0이면 블록 진입 안 함 → rng 스트림 불변
    if tuning.MutationRatePercent > 0 and pool.TotalCount() >= tuning.MutationThreshold:
        count  = pool.GetCount(expressed)
        chance = min(tuning.MutationRatePercent * count, tuning.MutationCapPercent)
        if rng.RollPercent(chance):
            mutated = ApplyMutation(expressed)   # BaseId + 100 (임시 매핑, §5.4)
            Log.Info("Mutation {expressed} → {mutated}")
            return mutated
    return expressed

ApplyMutation(baseId) => baseId + 100
```
- **돌연변이는 발현 필드에만** 반영. 자식 풀(`BasicSkillPool`)엔 **원본 인자만** 남아 다음 세대로 전파(강화값은 전파 안 됨) — UE §3.5와 동일. → 풀엔 항상 정의된 인자(1~7)만.

### 5.4 돌연변이 v1 비활성 (사용자 결정 2026-09-18)
- **결정**: 돌연변이 코드는 완비하되 **v1엔 발동 안 함**(`Genetics_Mutation_Rate_Percent=0`).
- **근거**: Unity 전투엔 아직 스킬 시스템이 없어(스킬/DoT=v2) 발현된 기본 스킬 자체가 전투 효과 0인 데이터 전용 값이고, `EnhancedSkillTable`이 없어 `BaseId+100`은 대응 행 없는 placeholder(발현 필드에만 있고 풀엔 안 남아 lookup 시 이름만 graceful null 처리하면 됨).
- **v2 활성화**: 스킬 시스템 + `EnhancedSkillTable` 도입 시 rate를 0.4로 교체(코드/스펙 변경 없음). rate>0이 되면 임계 이상 풀에서 스트림에 추첨 1회가 추가되므로 같은 시드라도 이전 자식과 달라짐(기능 활성의 자연 결과, §11 결정성 테스트는 rate 고정 가정).

---

## 6. `BreedingService.BreedChild`

### 6.1 결과 타입
```csharp
public enum BreedingValidation
{
    Ok,
    NullOrInvalidParent,
    SameHero,            // 같은 HeroId(자기 자신). 같은 CharacterId(같은 종족)는 허용
    NotOwnedByRequester,
    OnCooldown,
    GenerationLimit,
}

public readonly struct BreedResult
{
    public readonly bool Success;
    public readonly BreedingValidation Reason;
    public readonly HeroInfo Child;    // 실패 시 null
}
```
> 자원/슬롯 사유(InsufficientGold·SlotInUse 등)는 **9단계**가 `BreedChild` 호출 **전** 별도 검증(그 사유는 Meta enum). `BreedChild`는 순수 교배 사유만.

### 6.2 시그니처
```csharp
public static class BreedingService
{
    public static BreedResult BreedChild(
        IGameDataProvider data,
        HeroInfo parent1, HeroInfo parent2,
        string requestingOwnerId,
        int seed,
        DateTime serverNowUtc);
}
```

### 6.3 알고리즘 의사코드
```
BreedChild(data, p1, p2, requester, seed, now):
    # 1. 입력 검증 (실패 시 Log.Warn + BreedResult{false, reason, null})
    if p1 == null || p2 == null || !p1.IsValid() || !p2.IsValid(): → NullOrInvalidParent
    if p1.HeroId == p2.HeroId:                                       → SameHero
    if p1.OwnerPlayerId != requester || p2.OwnerPlayerId != requester: → NotOwnedByRequester
    if !p1.IsBreedReady(now) || !p2.IsBreedReady(now):              → OnCooldown
    if !p1.Genetic.CanBecomeParent() || !p2.Genetic.CanBecomeParent(): → GenerationLimit

    # 2. 세대 결정 + 안전망
    childGen = max(p1.Genetic.Generation, p2.Genetic.Generation) + 1
    if childGen > 4: Log.Warn("child gen exceeds N=4"); → GenerationLimit  # CanBecomeParent에서 걸러져야 하나 방어

    # 3. RNG(1개 인스턴스, 이하 모든 추첨 ref 공유 — 순서 고정)
    rng = new GeneticsRng((uint)seed)

    # 4. CharacterId 통째 50:50 (외형=스탯 묶음. 정확 복제, 변형 없음 — design §1)
    childCharacterId = (rng.Range(0, 2) == 0) ? p1.Genetic.CharacterId : p2.Genetic.CharacterId

    # 5. 인자 풀 합산
    childPersonalityPool = AllelePool.Merge(p1.Genetic.PersonalityPool, p2.Genetic.PersonalityPool)
    childBasicSkillPool  = AllelePool.Merge(p1.Genetic.BasicSkillPool,  p2.Genetic.BasicSkillPool)

    # 6. dominance 딕셔너리 구축(§6.4) + 튜닝
    tuning = new GeneticsTuning(data)
    personalityDom = BuildDominance(data.GetRows<PersonalityAlleleData>())
    skillDom       = BuildDominance(data.GetRows<SkillBasicAlleleData>())

    # 7. 발현 추첨 — 순서 고정: 성격 → 스킬 (결정성)
    expressedPersonality = AlleleExpression.ExpressPersonality(childPersonalityPool, personalityDom, tuning, ref rng)
    expressedBasicSkill  = AlleleExpression.ExpressBasicSkill (childBasicSkillPool,  skillDom,       tuning, ref rng)

    # 8. 부모 스냅샷
    p1Snap = MakeSnapshot(p1); p2Snap = MakeSnapshot(p2)

    # 9. 자식 HeroInfo
    child = new HeroInfo {
        HeroId        = Guid.NewGuid().ToString("N"),   # 정체성 — 비결정적. 유전 결정성은 Genetic만
        OwnerPlayerId = requester,
        DisplayName   = "",                              # → CharacterTable 기본 이름
        Genetic = new HeroGeneticInfo {
            CharacterId          = childCharacterId,
            ExpressedPersonality = expressedPersonality,
            ExpressedBasicSkill  = expressedBasicSkill,
            PersonalityPool      = childPersonalityPool,
            BasicSkillPool       = childBasicSkillPool,
            Generation           = childGen,
            Parent1 = p1Snap, Parent2 = p2Snap,
            BirthSeed = seed,
        },
        Level = 1, Experience = 0,
        Equipment = new(), BreedCooldownEndsAtTicks = 0,
    }
    return BreedResult{ true, Ok, child }
```
> **호출자(9단계) 후속 책임**: `parent1/2.StartBreedCooldown(now)` · 자원 차감 · 슬롯 등록(또는 즉시) · `HeroCollection.Add(child)` + `Save()`.
> **결정성 경계**: `child.HeroId`(Guid)와 `BirthSeed`만 비유전. **같은 (부모, seed) → `child.Genetic` 동일**(HeroId 제외). 단위 테스트는 `Genetic`을 비교(§11).

### 6.4 헬퍼
```
MakeSnapshot(HeroInfo h) → ParentSnapshot:
    { CharacterId, ExpressedPersonality, ExpressedBasicSkill, Generation,
      PersonalityPoolSize = h.Genetic.PersonalityPool.TotalCount(),
      BasicSkillPoolSize  = h.Genetic.BasicSkillPool.TotalCount() }

BuildDominance(IReadOnlyList<...AlleleData> rows) → Dictionary<int, AlleleDominance>:
    for r in rows: dict[r.Id] = ParseDominance(r.Dominance)
```
- 풀 크기가 작아(≤16) 교배당 딕셔너리 2개 구축은 무해(교배는 사용자 행동, 드묾).

---

## 7. ConstantTable 신규 키

`Assets/_Project/Data/ConstantTable.csv`에 5행 추가. **CSV 변경 → CsvToJsonImporter 재임포트 필요**(auto-run 규칙: 재임포트 후 EditMode).

```csv
Genetics_Weight_Dominant,3,0,
Genetics_Weight_Recessive,1,0,
Genetics_Mutation_Threshold,8,0,
Genetics_Mutation_Rate_Percent,0,0,
Genetics_Mutation_Cap_Percent,0,2,
```
(열 형식은 기존 ConstantTable 스키마에 맞춤 — Int/Float/String. rate·cap은 FloatValue 사용.)

| 키 | 값 | 설명 |
|---|---|---|
| `Genetics_Weight_Dominant` | 3 | 우성 가중치(ADR 2026-05-15) |
| `Genetics_Weight_Recessive` | 1 | 열성 가중치 |
| `Genetics_Mutation_Threshold` | 8 | 돌연변이 최소 풀 크기 |
| `Genetics_Mutation_Rate_Percent` | 0 | 보유수당 % (**0 = v1 비활성**, v2 0.4) |
| `Genetics_Mutation_Cap_Percent` | 2 | 돌연변이 확률 상한 % |

---

## 8. 디버그 스모크 경로

교배 UI = 8단계 이후. 7단계 Play Mode 스모크(필수)를 위해 개발용 트리거만.

- `App/Debug/DebugBreed.cs` (MonoBehaviour, App asmdef). ContextMenu 2개: `"Seed Starter Team (debug)"` + `"Breed First Two Heroes"`.
- 동작: `GameServices.Heroes.GetAll()`에서 서로 다른 두 영웅(둘 다 `CanBecomeParent(UtcNow)`) 선택 → `BreedingService.BreedChild(GameServices.Data, p1, p2, GameServices.Save.Data.UserId, seed, DateTime.UtcNow)` → 성공 시 `GameServices.Heroes.Add(child)` + 저장(`IHeroCollection`엔 `Save()`가 없어 `(Heroes as HeroCollection)?.Save()`) → `Log.Info`로 자식 요약 출력.
- seed: 개발용은 `Environment.TickCount`(9단계가 정식 발급).
- 시딩: 컬렉션이 비면 `"Seed Starter Team (debug)"` ContextMenu가 gen-1 3명을 `HeroFactory.CreateFirstGen`으로 직접 시딩(idempotent). `DebugStarterTeam`(static·Match asmdef)은 App에서 미참조라 재사용 대신 HeroFactory 직접 호출.
- **오케스트레이션 아님**: 자원/쿨다운/슬롯 없이 자식을 컬렉션에 즉시 추가하는 개발 하니스일 뿐(9단계가 정식 흐름). `#if UNITY_EDITOR` 또는 개발 빌드 한정.

---

## 9. asmdef / 테스트 영향

- `FantasyManager.Genetics.asmdef` — **수정 불필요**(이미 Data+Core 참조).
- `FantasyManager.Tests.EditMode.asmdef` — **`"FantasyManager.Genetics"` 참조 추가 필요**(현재 미참조). ⚠️ **asmdef 수정 = CLAUDE.md상 사용자 확인 대상** → 구현 GO 시 확인.
- `FantasyManager.App.asmdef` — App은 Core+전 도메인 참조(ADR 2026-09-16)이므로 `DebugBreed`가 Genetics 호출 가능. 참조 추가 필요 여부는 구현 시 확인(누락 시 1줄 추가, 사용자 확인).
- `ConstantTable.csv` 변경 → 재임포트(§7).

---

## 10. Spec Writing Checklist

### 10.1 라이프사이클
- **`GeneticsRng`**: `BreedChild` 진입 시 스택 생성(값 타입) → 모든 추첨 `ref` 공유 → 함수 종료 시 소멸. 상태 없는 서비스.
- **자식 `HeroInfo`**: `BreedChild`가 생성(transient, 아직 컬렉션 밖) → **호출자**가 `HeroCollection.Add` + `Save`로 영속화. 7단계 호출자 = `DebugBreed`(즉시 추가). 9단계 호출자 = 슬롯(시간 완료 후 추가).
- **부모 `HeroInfo`**: `BreedChild`는 **읽기 전용**(순수). 쿨다운 착수·저장은 호출자.
- **Scene 경계 없음**: 유전은 로비/메타 측 순수 로직. MonoBehaviour 라이프사이클은 `DebugBreed`만.

### 10.2 이벤트 인벤토리
- `BreedChild`는 이벤트를 발행하지 않음(순수 함수).
- 유일 이벤트: 호출자가 `HeroCollection.Add(child)` 시 기존 `HeroCollection.Changed` 발행(신규 아님). 7단계는 신규 이벤트 0.

### 10.3 시스템 간 통신
- `BreedingService`(Genetics, static) ← 매개변수로 `IGameDataProvider`(Data) + `HeroInfo`×2(Data) + requester/seed/now 수신. dominance/Constant는 provider로 조회. 결과 = `BreedResult`(자식 반환).
- 호출자(`DebugBreed`=App / 9단계 Meta)가 `GameServices.Heroes.Add` + `GameServices.Heroes.Save` 처리. **Genetics 내부는 로케이터 미접근**(locator-free, 1단계 규율).
- 계층: `Genetics` → `Data`+`Core`만(단방향 하위).

### 10.4 Mental Simulation
> 플레이어가 그라르(1G, char1, 성격1, 스킬1) + 리나(1G, char2, 성격3, 스킬2)를 교배(seed=12345):
> 1. 검증: 둘 다 valid·다른 HeroId·같은 owner·쿨다운 아님·1G<4 → 통과.
> 2. childGen = max(1,1)+1 = 2 (≤4).
> 3. rng(12345). parentPick=Range(0,2) → char1 또는 char2 채택(외형=스탯 통째).
> 4. Merge: 성격풀 {1:2, 3:2}, 스킬풀 {1:2(그라르 강타), 2:2(리나 화염구)}.
> 5. 발현(성격): dominance 1=Dominant(w3), 3=Dominant(w3) → 가중 {1:6, 3:6}, 정렬[1,3], total12, pick∈[0,12) → 1 또는 3 (50:50).
> 6. 발현(스킬): 1=Dominant, 2=Dominant → {1:6, 2:6} 50:50. 풀 TotalCount=4<8 → 돌연변이 블록 진입 안 함.
> 7. 부모 스냅샷 2개(각 char/발현/gen1/poolSize2).
> 8. 자식 2G HeroInfo 반환 → `DebugBreed`가 컬렉션 추가+저장.
> 9. (8단계) 컬렉션 뷰에서 2G 영웅 확인, 가계도에 그라르+리나 스냅샷.
> → "이게 어떻게 거기 가지?" 공백 없음. (열성 섞인 시나리오: 방어적(4,열성 w1) 포함 시 75:25 통계 — §11.)

### 10.5 Open Questions → §13

---

## 11. 단위 테스트 (EditMode)

`Assets/_Project/Tests/EditMode/` (asmdef에 Genetics 참조 추가 후).

```
# --- AllelePool (3단계 존재 시 skip 가능, 없으면) ---
Merge_CombinesCounts: A{1:2} + B{1:1,4:2} → {1:3, 4:2}, total 5

# --- 발현 ---
ExpressPersonality_EmptyPool_ReturnsZero
ExpressPersonality_SingleDominant_ReturnsThatId
ExpressPersonality_DominantVsRecessive_75to25:
    pool {1:2(dom), 4:2(rec)} → 가중 6:2. 10000회, counts[1]/10000 ∈ [0.72, 0.78]
ExpressPersonality_SameSeed_Reproduces: 같은 시드 → 같은 발현
ExpressPersonality_PoolOrderIrrelevant: Entries 순서 뒤집어도 같은 시드 → 같은 결과(정렬 결정성)
ExpressFromPool_UnknownAllele_SkipsWithWarn: 풀에 dominance 없는 id → skip
ExpressBasicSkill_RateZero_NeverMutates: 임의 풀·다수 시드 → 결과 항상 <100 (v1 비활성)
ExpressBasicSkill_RateEnabled_Statistical: (테스트용 tuning rate=0.4) pool{1:5,4:3}(total8) →
    발현=1(75%)일 때 chance=min(0.4*5,2)=2% → 전체 돌연변이율 ∈ [0.012, 0.020]

# --- 교배 ---
BreedChild_TwoFirstGen_ProducesSecondGen:
    child.Genetic.Generation==2, CharacterId∈{1,2}, PersonalityPool.TotalCount==4,
    GetCount(1)==2 && GetCount(3)==2, ExpressedPersonality∈{1,3}, BirthSeed==seed,
    Parent1/2.CharacterId 채워짐
BreedChild_SameSeed_ReproducesGenetic: child1.Genetic ~= child2.Genetic (HeroId 제외 필드 비교)
BreedChild_DifferentSeed_DiffersSomewhere: seed 100 vs 999 → Genetic 다름
BreedChild_SelfSameHeroId_ReturnsSameHero: p1,p1 → BreedingValidation.SameHero
BreedChild_SameCharacterDifferentInstance_Succeeds: char 동일·HeroId 다름 → 성공
BreedChild_OtherOwner_ReturnsNotOwned
BreedChild_OnCooldown_ReturnsOnCooldown: p1.StartBreedCooldown(now,100) → OnCooldown
BreedChild_FourthGenParent_ReturnsGenerationLimit: p1.Generation=4 → GenerationLimit
```
- `child.Genetic` 비교 헬퍼: CharacterId·Expressed 2종·Generation·BirthSeed·풀 2개(AllelePool.Equals) + Parent 스냅샷 비교(HeroId만 제외).
- 발현 테스트는 `AlleleExpression`을 직접 호출(테스트용 dominance dict + tuning 주입) — provider mock 불필요.

---

## 12. 결정 사항 (ADR-lite 제안 → `docs/decisions.md`)

1. **유전 전용 결정성 RNG `GeneticsRng`(Genetics 소유)** — `CombatRng`(Combat 소유, 공유 sim 계약) 미참조. 동일 xorshift128 알고리즘이나 도메인 경계 준수(ADR 2026-09-11 확장). 근거: 서버 이전 시 유전은 별도 결정성 경계.
2. **`BreedChild` = 순수 static(부수효과 0, 의존 전부 매개변수)** — 자원·쿨다운·컬렉션·저장은 호출자(9단계). UE §2.7 마이그레이션 친화를 구조로 강제.
3. **돌연변이 구조 완비·v1 비활성**(`Genetics_Mutation_Rate_Percent=0`) — 스킬 시스템(v2) + `EnhancedSkillTable` 도입 시 값만 켬(사용자 결정 2026-09-18).
4. (경미, ADR 아님) 가중치·돌연변이 상수 = ConstantTable(재컴파일 없이 튜닝, CombatTuning 패턴).

---

## 13. 열린 항목 (상태 표기)

> **이번(7단계) 결정 필요: 없음.** 돌연변이는 결정 완료(§5.4). 아래는 전부 **의도적 유예** — 정하지 않아도 7단계는 완결된다.
> 상태: `❗`=지금 결정 필요(블로킹) / `⏸`=유예(안 정해도 이번 단계 완결) / `✅`=확정.

| 상태 | 항목 | v1 처리 | 결정 시점 |
|---|---|---|---|
| ⏸ 유예 | **돌연변이 활성/표현** | 코드 완비·`rate=0` 비활성 | v2 스킬 + `EnhancedSkillTable`(id+100 대체·강화 효과 확정) |
| ⏸ 유예 | **인자 강도(Trait Intensity)** | 발현은 단일 ID만·보유수는 자식 풀에 보존 | v2 전술 확장(풀 보유수→가중치 α·곡선, design §3-2) |
| ⏸ 유예 | **발현 형질 전투 반영** | 데이터 전용(UI·가계도) | v2 전술/스킬 연동 |
| ⏸ 유예 | **시드 발급** | `seed`는 결정성/디버그용 파라미터 | 9단계. **서버(v1=로컬)가 결과를 직접 계산**·클라 재검증 없음(단발 요청 + `ParentSnapshot`은 풀 크기만 보관해 재구성 불가). v1 로컬 random / v2 서버 random(해시 불요) |
| ✅ 확정 | **자식 외형/스탯** | 통째 정확 복제(50:50, design §1) | — (변형 허용은 v2 후보, §14) |
| ⏸ 유예 | **(B) Dominance Rank** | (A) 이분법 가중치 3/1 | 인자 15개↑ / 메타 발현 편중 신호 시(design §3-1) |

> **표기 규칙(프로젝트 공통 제안)**: spec의 열린 항목은 `❗/⏸/✅` 상태 + "결정 시점"을 항상 병기한다. `- [ ]` 체크박스는 "지금 하라"로 읽혀 유예 항목과 혼동되므로 쓰지 않는다.

---

## 14. v2 / 9단계 백로그

- ✅ **9단계(획득 시스템) — 완료 2026-10-13** (`docs/specs/acquisition.md` §8 `BreedingSlotService` · §6·§7 가챠/영입이 `HeroFactory.CreateFirstGen` 호출): 브리딩 슬롯(시간 진행, 세대별 시간 합산) · `CanBreed`(자원/슬롯 포함 사유) · `RequestBreed` · `ClaimChild` · `PlayerInfo`(골드/혈통 에센스) · SaveData 자원/슬롯 섹션 · 양친 쿨다운 착수 · **seed 발급**(로컬 random; 서버 권한도 서버가 결과 직접 계산 — 재검증 핸드셰이크 아님) · 가챠/영입이 `HeroFactory.CreateFirstGen` 호출. (UE §5 = 이 단계의 이식 원천.)
- **v2**: 돌연변이 활성 + `EnhancedSkillTable` · 인자 강도 → 전술 가중치 · 발현 형질 전투 연동 · (B) Dominance Rank · 부모 풀에 없는 형질 등장(진짜 돌연변이) · 유료 인자 재추첨(BM).
