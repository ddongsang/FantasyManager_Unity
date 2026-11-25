# 영웅 데이터 모델 구현 명세 (Unity 3단계)

> 디자인 근거: `docs/design/02-systems/genetics.md`
> 이식 원본: `docs/specs/genetics.md` §1(영웅 데이터 모델) + §5.3(컬렉션) + §5.5(저장). UE `docs/specs/_archive/genetics-§1-§5-implemented.md`은 대조용.
> 재구현 순서: `docs/migration/unreal-to-unity.md` §7 **3단계**.
> 작성: 2026-09-16 / 깊이: 의사코드 수준 (구체 관용구는 구현자 판단).
> 선행: 1단계(부트스트랩·SaveService·GameServices), 2단계(BundledJsonProvider·CharacterData 등 DTO 17종).

---

## §0. 범위 (3단계가 하는 것 / 안 하는 것)

migration §7이 genetics 스펙을 둘로 가른다. **3단계 = 순수 데이터 모델 + 컬렉션 + 저장**. 교배/발현 로직은 7단계.

| 넣는다 (3단계) | 뺀다 (후속) |
|---|---|
| 데이터 모델 POCO 5종 (§2) | 교배 `BreedChild` → 7단계 |
| `HeroCollection` 서비스 (§3) | 발현/돌연변이 → 7단계 |
| 세이브 연동 + round-trip (§4) | 브리딩 슬롯·자원·CanBreed → 9단계 |
| 부트스트랩 배선 (§5) | 가챠/영입(1세대 생성 호출자) → 9단계 |
| `InitializeFirstGen` (1세대 생성) | `PlayerInfo`(권위 UserId 발급) → 9단계 (§8 Open Q) |
| **구조 정비: 꼭대기 컴포지션 루트** (§1) | 매치 진입 시 데이터 위임 → 5단계 |

**테스트 가능 슬라이스**: 부팅 → 세이브 로드(첫 실행 = 빈 컬렉션) → `InitializeFirstGen`으로 1세대 영웅 생성(2단계 `GetCharacter`(8단계 S4-0 이후 `GetById<CharacterData>`)에서 초기 인자 읽음) → 컬렉션 등록 → 저장 → 재부팅 → 로드 → 영웅 복원 확인. 교배 없이 자족적으로 닫힘.

---

## §1. 아키텍처 정비 — 꼭대기 컴포지션 루트 (ADR 2026-09-16)

### 1.1 문제

서비스 로케이터(`GameServices`)와 조립(`GameBootstrap`)이 **Core(바닥)**에 있다. asmdef는 순환 참조 불가라, Core는 도메인(Hero/Meta/…)을 **거꾸로 참조 못 한다**. 따라서 새 서비스를 Core 부트스트랩에서 `new` 하려면 그 서비스가 **Core 안이나 Data(더 아래)에 있어야만** 하고 → 모든 서비스가 Core로 쏠린다(예정 서비스 10종, migration §5). god-module 위험.

### 1.2 결정 — 컴포지션 루트를 꼭대기로

- **`FantasyManager.App` asmdef 신설** (최상위). Core + 모든 도메인 참조. 조립(`GameBootstrap`)을 여기로 이동.
- **Core는 순수 인프라만** 유지: `GameServices`(로케이터) / `SaveService`(IO) / `Log` / `BundledJsonProvider`(2단계, opportunistic 이동 대상이나 이번엔 유지).
- **도메인 서비스는 각 도메인 asmdef**. `HeroCollection` → 신설 `FantasyManager.Hero`.
- **로케이터는 인터페이스만 보유**: `GameServices`가 `IHeroCollection`(Data)을 들고, 구현은 Hero, 조립은 App. Core는 impl을 몰라도 됨 → 순환 없음.

### 1.3 asmdef 그래프

```
현재:
  Data(무의존) ← Core ← {Combat, Genetics, Meta, UI}
                         (GameBootstrap이 Core에 있음)

3단계 후:
  Data(무의존)
    └ Core            (GameServices/SaveService/Log/BundledJsonProvider — 도메인 무참조)
        ├ Hero        (HeroCollection : IHeroCollection)   ← 신설
        ├ Combat, Genetics, Meta, UI
        └ App         (GameBootstrap — Core+전 도메인 참조, 조립)  ← 신설, 최상위
```

- **신설 asmdef 2종**: `FantasyManager.App`(refs: Core, Data, Hero, …), `FantasyManager.Hero`(refs: Data, Core). ⚠️ **asmdef 신설/수정은 CLAUDE.md상 사용자 확인 대상** — §9 요약 참조.
- `Combat`은 `HeroCollection`을 참조하지 않는다(sim은 `HeroInfo`를 파라미터로만 받음, 1단계 규율). Hero asmdef를 낮게 두는 근거.

### 1.4 `GameServices` 확장

```csharp
// Core — 인터페이스 추가 + 등록 시그니처 확장
public static IHeroCollection Heroes { get; private set; }

internal static void Register(IGameDataProvider data, SaveService save, IHeroCollection heroes)
{
    Data = data; Save = save; Heroes = heroes; IsReady = true;
}
```

- `Register`/`Reset`은 현재 `internal`. App(별 asmdef)에서 호출하려면 **`[assembly: InternalsVisibleTo("FantasyManager.App")]`을 Core에 추가**(로케이터의 "임의 외부 swap 금지" 의도 보존 — public화보다 이쪽 권장). §8 Open Q 참조.

### 1.5 `GameBootstrap` 이동 (Core → App)

```csharp
// App
internal static void InitializeServices()
{
    GameServices.Reset();

    var save = new SaveService();
    save.Load();
    EnsureLocalUserId(save);                // Q2=b: SaveData.UserId 비었으면 생성·영속 (§5)

    var data = new BundledJsonProvider();   // Core
    data.LoadAll();

    var heroes = new HeroCollection(save);  // Hero — SaveService 주입(§4)
    heroes.Load();                          // SaveData.Heroes → 메모리

    GameServices.Register(data, save, heroes);
    Log.Info("GameBootstrap: services ready.");
    Log.Info($"GameBootstrap: heroes loaded={heroes.Count}.");   // 3단계 마일스톤
}
```

`[RuntimeInitializeOnLoadMethod]` 훅은 App asmdef에서도 동일 동작(빌드에 포함되면 됨).

---

## §2. 데이터 모델 POCO (`FantasyManager.Data`)

**직렬화 규약(ADR 2026-09-16)**: `JsonUtility`가 `Dictionary`/`Guid`/`DateTime`를 직렬화 못 하므로 **원시타입 직접 직렬화**를 채택 — 별도 Save DTO 없이 모델 자체가 세이브 형태. 2단계 DTO(`CharacterData` 등)와 동일하게 **`public` 필드**(engine-agnostic, `[SerializeField]` 미사용 → `UnityEngine` 의존 없음). 모든 클래스 `[Serializable]`.

- 맵 → `List<AlleleEntry>`
- `Guid` → `string` (`Guid.NewGuid().ToString("N")`)
- `DateTime` → `long`(UTC ticks)

### 2.1 `AlleleEntry` + `AllelePool`

```csharp
namespace FantasyManager.Data
{
    [Serializable]
    public struct AlleleEntry { public int Id; public int Count; }

    [Serializable]
    public class AllelePool
    {
        public List<AlleleEntry> Entries = new();   // 직렬화 필드. 직접 변형 대신 AddAllele 사용

        public bool IsEmpty()            => Entries.Count == 0;
        public int  TotalCount()         { sum Count } // 모든 Count 합
        public int  GetCount(int id)     { 매칭 Entry.Count ?? 0 }
        public int  UniqueCount()        => Entries.Count;
        public void AddAllele(int id, int count = 1)   // 있으면 += , 없으면 새 Entry
        public void Clear()              => Entries.Clear();

        public static AllelePool Merge(AllelePool a, AllelePool b) // 교배(§7)에서 사용
        // result = a 복제; b의 각 Entry를 AddAllele; return result

        public bool Equals(AllelePool other)  // id별 count 동일 비교(순서 무관)
        public string ToDebugString()         // "{1:2, 4:1}"
    }
}
```

> `Merge`는 순수 결합이라 Data POCO의 메서드로 유지. 교배 오케스트레이션(`BreedChild`)만 Genetics(7단계).
> `List` 순회는 순서 비보장 이슈 없음(발현 추첨의 결정성 정렬은 7단계 §3 소관).

### 2.2 `ParentSnapshot`

```csharp
[Serializable]
public class ParentSnapshot
{
    public int CharacterId;          // 0 = 빈 부모 자리(1세대)
    public int ExpressedPersonality;
    public int ExpressedBasicSkill;
    public int Generation;
    public int PersonalityPoolSize;
    public int BasicSkillPoolSize;
    public int ExpressedLeaderTrait;   // deck-leader §2 (2026-11-25)
    public int LeaderTraitPoolSize;

    public bool IsEmpty() => CharacterId == 0;
    public bool IsValid() => !IsEmpty();
}
```

### 2.3 `HeroGeneticInfo`

```csharp
[Serializable]
public class HeroGeneticInfo
{
    public int CharacterId;              // 외형/스탯 = CharacterTable lookup
    public int ExpressedPersonality;     // 출생 시 1회 결정
    public int ExpressedBasicSkill;
    public AllelePool PersonalityPool = new();   // 다음 세대 전달용
    public AllelePool BasicSkillPool   = new();
    public int ExpressedLeaderTrait;     // 출생 시 1회 결정 (deck-leader §2)
    public AllelePool LeaderTraitPool  = new();
    public int Generation = 1;           // 1 = 가챠/영입, 최대 4
    public ParentSnapshot Parent1 = new();
    public ParentSnapshot Parent2 = new();
    public int BirthSeed;                // 결정성 재현용(1세대 = 0)

    public bool IsFirstGen()      => Generation == 1;
    public bool CanBecomeParent() => Generation < 4;   // N=4 상한(디자인)
    public bool IsValid();        // 아래 의사코드
}
```

```
IsValid():
    if CharacterId == 0: false
    if ExpressedPersonality == 0 or ExpressedBasicSkill == 0 or ExpressedLeaderTrait == 0: false
    if Generation < 1 or Generation > 4: false
    if Generation == 1: Parent1/Parent2 모두 IsEmpty 여야 함
    else:              Parent1/Parent2 모두 IsValid 여야 함
    true
```

### 2.4 `HeroInfo`

UE `UHeroInfo`(UObject) → **plain C# POCO**(CLAUDE.md: 순수 데이터는 POCO). MonoBehaviour/SO 아님.

```csharp
[Serializable]
public class HeroInfo
{
    // 식별 (string = Guid 직렬화 대응)
    public string HeroId;
    public string OwnerPlayerId;
    public string DisplayName;       // "" → CharacterTable 기본 이름

    public HeroGeneticInfo Genetic = new();

    public int Level = 1;            // v1: 데이터만, 적용 로직은 후속
    public int Experience = 0;
    public List<EquipmentSlot> Equipment = new();  // v1: 슬롯 구조만

    public long BreedCooldownEndsAtTicks = 0;       // UTC ticks (교배 쿨다운)
    public long AcquiredAtTicks = 0;                // UTC ticks (획득 시각, HeroCollection.Add가 스탬프 — 8단계 meta-ui §3.4)

    // === 함수 ===
    // 1세대 초기화. 초기 인자는 호출자가 미리 읽어 전달(§5 배선)
    public void InitializeFirstGen(string heroId, string ownerPlayerId,
                                   int characterId, int initialPersonality, int initialBasicSkill);

    public bool IsBreedReady(DateTime serverNowUtc)
        => serverNowUtc.Ticks >= BreedCooldownEndsAtTicks;
    public void StartBreedCooldown(DateTime serverNowUtc, int seconds)  // ticks 저장
    public bool CanBecomeParent(DateTime serverNowUtc)
        => IsBreedReady(serverNowUtc) && Genetic.CanBecomeParent();

    public bool IsValid();   // !string.IsNullOrEmpty(HeroId) && Genetic.IsValid()
    public string ToDebugString();
}
```

```
InitializeFirstGen(heroId, owner, characterId, personality, skill, leaderTrait):
    HeroId = heroId;  OwnerPlayerId = owner;  DisplayName = ""
    Genetic.CharacterId = characterId
    Genetic.ExpressedPersonality = personality
    Genetic.ExpressedBasicSkill  = skill
    Genetic.PersonalityPool.AddAllele(personality, 2)   // 동형접합
    Genetic.BasicSkillPool.AddAllele(skill, 2)
    Genetic.ExpressedLeaderTrait = leaderTrait
    Genetic.LeaderTraitPool.AddAllele(leaderTrait, 2)
    Genetic.Generation = 1
    Genetic.Parent1 = new();  Genetic.Parent2 = new()   // 빈 스냅샷
    Genetic.BirthSeed = 0
    BreedCooldownEndsAtTicks = 0
```

> **쿨다운은 데이터/헬퍼만** 3단계에 존재. 실제 교배가 이를 세팅하는 건 7/9단계. `DateTime`은 **런타임 계산용**(직렬화는 ticks). "server now" 주입은 후속 서버 권한 대비.

### 2.5 `EquipmentSlot` + `EquipmentSlotType`

```csharp
public enum EquipmentSlotType { Weapon, Armor, Accessory }

[Serializable]
public struct EquipmentSlot
{
    public EquipmentSlotType SlotType;
    public int EquipmentId;              // EquipmentTable ID, 0 = 빈 슬롯
    public List<int> GrantedSkillIds;    // SkillTable ID 목록
    public bool IsEmpty() => EquipmentId == 0;
}
```

> v1은 슬롯/장착 구조만. 장비 효과 적용은 후속. `enum`은 도메인 묶음 파일(`GeneticsEnums`처럼) — 배치는 §8 Open Q.

---

## §3. `HeroCollection` 서비스 (`FantasyManager.Hero`)

런타임 영웅 보관 + 저장 글루. UE `UHeroCollectionSubsystem` → 부트스트랩 주입 C# 서비스.

### 3.1 인터페이스 (`FantasyManager.Data`)

`GameServices`(Core)가 들 수 있게 인터페이스는 Data(최하위). `IGameDataProvider`와 동일 패턴.

```csharp
namespace FantasyManager.Data
{
    public interface IHeroCollection
    {
        int Count { get; }
        HeroInfo Get(string heroId);              // 없으면 null
        IReadOnlyList<HeroInfo> GetAll();
        IReadOnlyList<HeroInfo> GetByCharacterId(int characterId);
        void Add(HeroInfo hero);                   // 중복 HeroId 거부(경고)
        bool Remove(string heroId);
        event Action Changed;                      // Add/Remove 시 fire (UI 구독 대비, 8단계)
    }
}
```

### 3.2 구현 (`FantasyManager.Hero`)

```csharp
namespace FantasyManager.Hero
{
    public class HeroCollection : IHeroCollection
    {
        private readonly Dictionary<string, HeroInfo> _heroes = new();  // 런타임 인덱스(직렬화 X)
        private readonly SaveService _save;

        public HeroCollection(SaveService save) { _save = save; }

        public int Count => _heroes.Count;
        public event Action Changed;

        public HeroInfo Get(string id) => _heroes.TryGetValue(id, out var h) ? h : null;
        public IReadOnlyList<HeroInfo> GetAll() => _heroes.Values.ToList();  // 캐시 고려(§8)
        public IReadOnlyList<HeroInfo> GetByCharacterId(int cid) => filter;

        public void Add(HeroInfo hero)
        {
            if (hero == null || string.IsNullOrEmpty(hero.HeroId)) { Log.Warn(...); return; }
            if (_heroes.ContainsKey(hero.HeroId))                 { Log.Warn("dup"); return; }
            _heroes[hero.HeroId] = hero;
            Changed?.Invoke();
        }
        public bool Remove(string id) { removed = _heroes.Remove(id); if (removed) Changed?.Invoke(); return removed; }

        public void Load();   // §4
        public void Save();   // §4
    }
}
```

- **런타임 인덱스는 `Dictionary<string,HeroInfo>`**(빠른 lookup). 직렬화는 `SaveData.Heroes`(List) ↔ Dictionary 변환(§4). Dictionary 자체는 저장 안 함.
- **순서 계약(8단계 갱신, meta-ui §3.4)**: Dictionary 나열 순서는 규격상 비보장(삭제 후 추가 시 빈자리 재사용) → 위 코드의 `_heroes.Values.ToList()`는 대체됨. `GetAll`/`GetByCharacterId`/`Save` 모두 **`AcquiredAtTicks` 오름차순 → 동률 `HeroId` ordinal**. `Add`는 `AcquiredAtTicks==0`이면 `max(UtcNow.Ticks, 직전+1)`로 스탬프(엄격 단조). `Load`는 스탬프 안 함(구 세이브 = 0 → HeroId 순으로 맨 앞).
- `Changed`는 **구독자 없어도 정의**만(8단계 UI가 붙을 자리). 구독 시 CLAUDE.md 매칭 페어(`OnEnable↔OnDisable`) 규율 적용 — 3단계엔 구독자 없음.

---

## §4. 저장 연동 (contributor 패턴)

1단계 `SaveData`가 이미 자리를 비워둠(`// public HeroCollectionSaveSection Heroes;`). 원시타입 직접 직렬화라 **별도 섹션 클래스 없이 `List<HeroInfo>` 직접**.

### 4.1 `SaveData` 확장 (`FantasyManager.Data`)

```csharp
[Serializable]
public class SaveData
{
    public int SchemaVersion = 1;
    public string UserId;                   // ← 3단계 추가 (Q2=b): 첫 실행 생성 로컬 소유자 ID. 9단계 PlayerInfo가 승격
    public List<HeroInfo> Heroes = new();   // ← 3단계 추가 (원시타입 직접 직렬화)
    // 후속: Player(자원), Breeding, ...
}
```

### 4.2 `HeroCollection` Load/Save

```
Load():
    _heroes.Clear()
    foreach h in _save.Data.Heroes:
        if h.IsValid() and not dup: _heroes[h.HeroId] = h
        else: Log.Warn(skip)
    // Changed는 부팅 로드에선 미발화(구독자 없음)

Add(h) / Remove(id):   // 성공 시
    ... 인덱스 갱신
    _save.Data.Heroes = GetAll 순서 리스트      // ← 9단계 A2 정정: 변경 즉시 세이브 섹션 미러
    Changed?.Invoke()

Save():                 // 편의 메서드 — 섹션 재동기화 후 전체 파일 기록
    _save.Data.Heroes = GetAll 순서 리스트
    _save.Save()
```
- **⚠️ 정정 (2026-10-13, 9단계 A2)**: 원래는 `Save()`에서만 Dictionary→List를 반영해, "`Add` 후 `SaveService.Save()`" 경로(가챠 커밋·`DebugStarterTeam`)가 **새 영웅을 조용히 누락**했다(티켓·카운터만 저장). 이제 Add/Remove가 섹션을 즉시 미러 → **어느 서비스가 `SaveService.Save()`를 부르든 영웅 포함**. 획득 연산의 "저장 1회" 규칙(acquisition §5.7)이 이 계약에 의존.

- **저장 시점(3단계)**: `InitializeFirstGen` 후 `Add` → 명시적 `Save()`(테스트/치트 경로). 후속엔 가챠/교배/수령이 트리거.
- **JsonUtility 제약 준수 확인**: `List<HeroInfo>` → `HeroInfo`(public 필드) → `HeroGeneticInfo` → `AllelePool.Entries`(List) → `AlleleEntry`(struct). 전부 `[Serializable]` public 필드 → round-trip 가능. `Guid`/`DateTime`/`Dictionary` 없음.

---

## §5. 부트스트랩 배선 (§1.5 재확인)

App `InitializeServices` 순서: `SaveService.Load` → **`EnsureLocalUserId`** → `BundledJsonProvider.LoadAll` → **`new HeroCollection(save)` → `heroes.Load()`** → `GameServices.Register(data, save, heroes)`.

> **테스트 seam**: `InitializeServices(SaveService saveOverride = null)` — null이면 production 실제 경로, 테스트는 temp 경로 `SaveService` 주입(EditMode가 실제 세이브 미오염, reviewer MED 반영).

**로컬 UserId 보장 (Q2=b)** — 첫 실행 시 소유자 ID 생성·영속. 9단계 `PlayerInfo`가 이 필드를 승격(래핑)한다.

```
EnsureLocalUserId(save):
    if string.IsNullOrEmpty(save.Data.UserId):
        save.Data.UserId = Guid.NewGuid().ToString("N")
        save.Save()
```

**1세대 생성 헬퍼** — `HeroFactory`(Hero asmdef의 static, Q3 결정). 3단계 테스트/치트용 + 9단계 가챠(Meta)가 재사용:

```
HeroFactory.CreateFirstGen(provider, ownerId, characterId) → HeroInfo:
    CharacterData c = provider.GetById<CharacterData>(characterId)
    if c == null: Log.Warn; return null
    HeroInfo h = new()
    h.InitializeFirstGen(Guid.NewGuid().ToString("N"), ownerId,
                         characterId, c.InitialPersonalityId, c.InitialBasicSkillId)
    return h
```

> `ownerId`는 호출자가 `save.Data.UserId`를 넘긴다(3단계 테스트/치트 경로). Hero asmdef 배치 근거: Meta·App 둘 다 아래라 가챠가 재사용 가능(App에 두면 Meta가 참조 못 함).

---

## §6. 단위 테스트 (EditMode)

```
// 모델
AllelePool_AddAllele_Accumulates          // Add(1,2)+Add(1,1) → GetCount(1)==3
AllelePool_Merge_CombinesCounts           // {1:2}+{1:1,4:2} → {1:3,4:2}, Total==5
AllelePool_Equals_OrderIndependent        // Entries 순서 달라도 동일
HeroInfo_InitializeFirstGen_SetsHomozygous// Pool.GetCount(p)==2, Gen==1, Parent.IsEmpty, IsBreedReady
HeroGeneticInfo_IsValid_FirstGenRules     // 1세대 부모 비어야 valid, 채워지면 invalid
HeroInfo_BreedCooldown_BlocksUntilElapsed // Start(now,100): !ready@now/+50s, ready@+100s

// 컬렉션
HeroCollection_Add_Get_Remove
HeroCollection_Add_DuplicateHeroId_Rejected
HeroCollection_GetByCharacterId_Filters
HeroCollection_Changed_FiresOnAddRemove

// 저장 (round-trip — 3단계 핵심)
Save_HeroRoundTrip_PreservesGenetic       // 1G hero Add→Save→새 SaveService.Load→동일 필드
Save_EmptyCollection_FirstRun             // 세이브 없을 때 빈 컬렉션
```

> 저장 테스트는 `SaveService(overridePath)`로 temp 파일 주입(1단계가 이미 지원).

---

## §7. Spec Writing Checklist

### 7.1 라이프사이클
- `HeroCollection`/`SaveService`/`BundledJsonProvider` = **앱 수명 서비스**. App 부트스트랩에서 1회 생성·`GameServices` 등록, 앱 종료까지 유지. **3단계엔 Scene 경계 없음**(전부 매치 이전 로비/서비스 계층). 매치 진입 시 `HeroInfo` 위임은 5단계.
- `HeroInfo`: 생성(`InitializeFirstGen`/후속 교배) → `Add`로 컬렉션 등록 → `Save`로 파일 → 재부팅 `Load`로 복원. 소유 = 컬렉션.

### 7.2 이벤트 인벤토리
- **발행**: `IHeroCollection.Changed` — `Add`(유효+비중복 시), `Remove`(제거 성공 시)에서만 fire. 실패 경로(null/중복/미존재)는 미발화.
- **구독**: 3단계 없음. 8단계 UI(로스터/컬렉션 뷰)가 첫 구독자 — 그때 `OnEnable↔OnDisable` 매칭 페어 + `-=` 후 `+=` 규율(CLAUDE.md).
- 부팅 `Load`는 `Changed` 미발화(구독자 없음 + 대량 초기화라 의미 없음).

### 7.3 통신 패턴
- **App(조립)** → 서비스 `new` + `GameServices.Register`. 유일하게 전 도메인 참조.
- **소비자**(테스트/치트, 후속 UI/Meta) → `GameServices.Heroes`(IHeroCollection) 읽기.
- **저장** → `HeroCollection`이 `SaveService.Data.Heroes`에 자기 섹션 기여(contributor). `SaveService`는 도메인 무지, `JsonUtility`로 전체 파일 IO.
- **정적 데이터** → `InitializeFirstGen` 초기 인자는 `GameServices.Data.GetById<CharacterData>()`에서. combat sim 규율(로케이터 미접근)은 3단계 무관(sim 아님).

### 7.4 멘탈 시뮬레이션
1. 첫 실행: 세이브 파일 없음 → `SaveService.Load` = 새 `SaveData`(빈 Heroes) → `HeroCollection.Load` = 빈 → `Count==0`. ✅
2. 치트/테스트: `CreateFirstGenHero(provider, owner, 1)` → `GetById<CharacterData>(1)`=그라르 → `InitializeFirstGen`(personality/skill=1/1) → `Heroes.Add` → `Changed` fire → `Heroes.Save`. ✅
3. 재부팅: `SaveService.Load` = 파일에서 `Heroes[1]` 역직렬화 → `HeroCollection.Load` = Dictionary 재구성 → `Get(id)` 복원, `Genetic.PersonalityPool.GetCount(1)==2` 유지. ✅
   - "wait" 지점: `HeroId`가 string이라 Dictionary 키 그대로 round-trip. `AllelePool.Entries`가 List라 JsonUtility OK. 빈 `Parent`는 `CharacterId==0`으로 복원. → 구멍 없음.

---

## §8. 결정 사항 (2026-09-16 확정) + 잔여 백로그

**결정 완료:**
- [x] **(Q1) `GameServices.Register` 접근** → **`[InternalsVisibleTo("FantasyManager.App")]`**. Core `AssemblyInfo.cs`에 App 한 줄 추가(테스트용 `FantasyManager.Tests.EditMode` 이미 존재). `public`화보다 캡슐화 보존.
- [x] **(Q2) `OwnerPlayerId` 소스** → **(b) `SaveData.UserId` 최소 도입**. 첫 실행 시 `EnsureLocalUserId`가 Guid 생성·영속(§5). `HeroInfo.OwnerPlayerId`는 이 값. 9단계 `PlayerInfo`가 승격.
- [x] **(Q3) 1세대 생성 헬퍼 배치** → **Hero asmdef `HeroFactory` static**. Meta(가챠)·App 둘 다 아래라 재사용 가능(App은 Meta가 참조 불가).
- [x] **(Q4) `EquipmentSlotType` enum 위치** → **`EquipmentSlot` 옆 인라인**. 강결합·Data 계층 enum 소수 → CLAUDE.md "인라인" 조항. Data enum 늘면 그때 묶음.
- [x] **(Q5) `GetAll()` 할당** → **3단계는 `.ToList()` 유지**. 8단계 UI 실제 호출 빈도 보고 필요 시 캐시(Changed invalidate)/read-only 뷰.
- [x] **(Q6) `BundledJsonProvider` Core 잔류** → **이번 미이동**(opportunistic). Core 잔류가 명백한 오류도 아님("데이터 로딩 인프라").
- [x] **(Q7) `Level`/`Experience`/`Equipment` 로직** → **v1 데이터만, 로직 없음**(의도적 inert). 성장/장비 효과 시스템 후속.

**잔여 백로그(v2/후속):** 서버 권한 `HeroId`/`UserId` 발급, 클라/서버 세이브 직렬화 포맷, 매치 진입 데이터 위임(APlayerState 대응).

---

## §9. asmdef / 기존 코드 변경 요약 (⚠️ 사용자 확인 대상)

CLAUDE.md: asmdef 신설·수정, ProjectSettings, .gitignore 등은 확인 후 진행.

| 변경 | 종류 | 비고 |
|---|---|---|
| `FantasyManager.App` asmdef 신설 | **신설** | refs: Core, Data, Hero (+후속 도메인). 조립 전담 |
| `FantasyManager.Hero` asmdef 신설 | **신설** | refs: Data, Core |
| `GameBootstrap.cs` Core→App 이동 | 이동 | 로직 동일 + HeroCollection 배선 추가 |
| `GameServices` `Heroes`/`Register` 확장 | 수정 | `IHeroCollection` 추가, `[InternalsVisibleTo]` |
| `SaveData.Heroes` 추가 | 수정 | `List<HeroInfo>` |
| 신규 파일 | 신설 | 모델 5종(Data), `IHeroCollection`(Data), `HeroCollection`(Hero) |

> **v2 백로그**: 서버 권한 `HeroId`/`UserId` 발급, 클라/서버 세이브 직렬화 포맷, 매치 진입 데이터 위임(APlayerState 대응).
