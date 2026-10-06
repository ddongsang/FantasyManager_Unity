# 프로젝트 기반 (Project Foundation) 구현 명세

> Unity 재구현 순서(`docs/migration/unreal-to-unity.md` §7) **1단계** 스펙.
> 작성 2026-09-11. 근거 아키텍처는 `docs/architecture.md`(Unity판), 결정 로그는 `docs/decisions.md`.
> 이 스펙은 **골격/규약 확립**이 목적 — 개별 시스템 로직은 후속 단계(2~10). 여기선 이후 모든 코드가 딛고 설 토대(어셈블리 계층 · 서비스 부팅 · 결정성 RNG · 데이터 프로바이더 계약 · 세이브)를 세운다.

---

## §0 목적 / 범위

### 이번 단계에 **포함**
1. **어셈블리(asmdef) 도메인 구조** — 8개 + 의존성 계층 강제 + 폴더 레이아웃
2. **부트스트랩 + 서비스 로케이터** — `GameBootstrap`(정적, `RuntimeInitializeOnLoadMethod`) + `GameServices`(정적 로케이터). ADR 확정: **정적 로케이터 + RuntimeInitializeOnLoad + 전투 시뮬 POCO 격리** (2026-09-11 대화)
3. **결정성 RNG** — `CombatRng`(xorshift128, 시드) + 단위 테스트. **`FantasyManager.Combat` 소유**(전투 전용, 공유 sim 계약 — Core/공용 아님)
4. **`IGameDataProvider` 골격** — 인터페이스 계약 + `StubGameDataProvider`(기본값). 타입드 테이블 조회는 §2단계에서 확장
5. **JSON 세이브 유틸** — `SaveService`(Core) + `SaveData`(Data POCO), 단일 슬롯, 기여자(contributor) 패턴 골격
6. **로거 래퍼** — `Log`(카테고리별) — raw `Debug.Log` 남발 방지(CLAUDE.md)

### 이번 단계에 **불포함** (후속)
- CSV→JSON 임포터 + `BundledJsonProvider` 실구현 (§2단계)
- POCO 데이터 모델 실필드(`HeroInfo`/`CharacterData`/`HeroClassData` 등) (§2~3단계)
- 전투 시뮬 / 씬 매니저 / UI / 서비스 실로직 (§4단계~)
- 서비스 10종의 실제 필드·메서드 (각 도메인 단계에서 `GameServices`에 등록)

### 게이트
CLAUDE.md "단계마다 확인": 이 스펙 검토·승인(GO) **후** 구현 착수. 구현은 승인 시점에 생성할 `unity-csharp-implementer`에 위임, 완료 후 `unity-csharp-reviewer`로 검증(둘 다 이 단계에서 신설).

---

## §1 어셈블리 구조 (asmdef)

> UE "모듈"(`Build.cs`) 대응. 도메인당 `.asmdef` 하나 = 컴파일 격리 + 의존성 계층 강제 + 테스트성. `references`가 UE `PublicDependencyModuleNames` 대응.

### §1.1 폴더 레이아웃
```
Assets/_Project/
  Scripts/
    Data/       FantasyManager.Data.asmdef        (POCO 모델 + JSON DTO + 인터페이스 계약)
    Core/       FantasyManager.Core.asmdef         (부트스트랩·로케이터·SaveService·Log)
    Combat/     FantasyManager.Combat.asmdef       (결정성 시뮬 — 이번 단계 CombatRng만)
    Genetics/   FantasyManager.Genetics.asmdef     (교배·발현 — 빈 골격)
    Meta/       FantasyManager.Meta.asmdef         (가챠·영입·덱·시즌 — 빈 골격)
    UI/         FantasyManager.UI.asmdef           (uGUI + UI Toolkit — 빈 골격)
    Editor/     FantasyManager.Editor.asmdef       (에디터 툴·임포터 — 빈 골격, Editor 플랫폼 한정)
  Tests/
    EditMode/   FantasyManager.Tests.EditMode.asmdef
```
> `_Project/` 하위로 우리 코드/자산을 스토어 임포트 패키지와 격리(CLAUDE.md Folder Structure). 이번 단계는 `Scripts/`·`Tests/`만; `Data/`·`Art/`·`UI/`(자산)·`Scenes/`는 후속 단계에서.

### §1.2 의존성 계층 (⚠️ architecture.md 대비 정정 — §13 Open Q1)

```
        Data  (최하위 · 의존 0)
          ▲
          │
        Core  (Data 참조)
          ▲
     ┌────┼────┬─────────┐
  Combat Genetics Meta  ...   (Data + Core 참조)
          ▲
         UI   (Data + Core + Combat + Meta + Genetics 참조)
```

- **`Data`** = 진짜 최하위. POCO 모델 + JSON DTO + **순수 계약 인터페이스**(`IGameDataProvider`, `SaveData`). 의존 없음.
- **`Core`** = **Data 참조**. 부트스트랩·로케이터·`SaveService`·`Log`. (RNG 아님 — 아래)
- **`Combat`** → `Data`+`Core`. **`CombatRng`(결정성 RNG) 소유** — 전투 sim의 **클라·서버 공유 결정성 계약**의 일부. Core/공용 아님(2026-09-11 결정).
- **`Genetics`/`Meta`** → `Data`+`Core`. 서버 권한 로직(교배·가챠·경제). **`CombatRng`에 의존 금지** — 교배가 결정성 RNG 필요 시 자체 RNG(독립 계약, step 7 결정).
- **`UI`** → `Data`+`Core`+`Combat`+`Meta`+`Genetics` (읽기 대상 전부).
- **`Editor`** → `Data`+`Core` (+ 후속 임포터 필요 시 확장). `includePlatforms: [Editor]`.
- **역방향 참조 금지.** 순환 금지.

> **architecture.md / CLAUDE.md 문구 충돌 2건** (→ 후속 정정, §13 Q1·Q4):
> 1. **계층**: architecture.md §어셈블리는 `IGameDataProvider`/`SaveService`를 **Core**에 넣으면서 "Core는 아무도 참조 안 함(최하위)"라고 기술. 그러나 provider는 Data POCO를 반환하므로 Core→Data 참조 불가피 → **Data가 최하위**. 본 스펙: 계약(`IGameDataProvider`)+`SaveData` POCO = **Data**, 구현(`SaveService`)·로케이터 = **Core**.
> 2. **CombatRng 위치**: architecture.md·CLAUDE.md(Folder Structure)는 `CombatRng`를 **Core**에 나열. 본 스펙: **Combat 소유**(전투 전용·공유 sim 계약, 서버 권한 교배와 계약 분리 — 2026-09-11 결정). → architecture.md·CLAUDE.md 정정 필요.

### §1.3 asmdef 작성 규칙
- **참조는 이름 기반**(GUID 아님) — 손 편집·리뷰 용이. 예: `"references": ["FantasyManager.Data", "FantasyManager.Core"]`.
- `Core`~`UI`는 표준 런타임 asmdef(별도 플랫폼 제약 없음).
- **`Editor`**: `"includePlatforms": ["Editor"]`.
- **`Tests.EditMode`**: `"references": ["FantasyManager.Core","FantasyManager.Data","FantasyManager.Combat","UnityEngine.TestRunner","UnityEditor.TestRunner"]`(Combat = `CombatRng` 테스트), `"precompiledReferences": ["nunit.framework.dll"]`, `"defineConstraints": ["UNITY_INCLUDE_TESTS"]`, `"includePlatforms": ["Editor"]`.
- 빈 도메인 asmdef(Genetics/Meta/UI/Editor)은 이번 단계 **.cs 없이 껍데기**로 생성 → 구조·의존성 그래프 선확정. 빈 어셈블리는 정상 컴파일. (Combat은 `CombatRng`만 들어감)
- ⚠️ CLAUDE.md: **asmdef 신규/수정은 사용자 확인 대상.** 8개 asmdef 내용(references 포함)은 구현 착수 전 diff로 승인.

---

## §2 부트스트랩 + 서비스 로케이터

> UE `UGameInstanceSubsystem` ×10 → 부트스트랩에서 생성·등록하는 영속 C# 서비스 + 정적 로케이터. ADR(2026-09-08) + 접근/부팅 방식 결정(2026-09-11).

### §2.1 `GameServices` — 정적 로케이터 (Core)
```csharp
namespace FantasyManager.Core {
  public static class GameServices {
    // 이번 단계에 등록되는 서비스: IGameDataProvider, SaveService.
    // 나머지(PlayerInfo/HeroCollection/Gacha/...)는 각 도메인 단계에서 추가.
    public static IGameDataProvider Data { get; private set; }
    public static SaveService Save { get; private set; }

    public static bool IsReady { get; private set; }

    // 부트스트랩 전용 등록 API (internal — 외부에서 임의 교체 금지)
    internal static void Register(IGameDataProvider data, SaveService save) { ... IsReady = true; }
    internal static void Reset() { Data = null; Save = null; IsReady = false; } // 테스트/재초기화용
  }
}
```
- **접근**: `GameServices.Data.GetConstant("Deck_MaxPresets", 3)` 처럼 어디서든. UE `GetSubsystem<T>()` 접근감 계승.
- **얇게 유지**: 프로퍼티 노출 + `Register`/`Reset`만. 로직 없음 → 후일 DI 스왑 시 lock-in 최소.
- **규율(ADR)**: **결정성 전투 시뮬은 `GameServices`에 절대 접근하지 않는다.** 시뮬 POCO(`CombatSim`/`HeroCombatant` 등, §4단계)는 `IGameDataProvider`·`CombatRng`를 **파라미터로 주입**받는다. → 로케이터의 단점(테스트 난이도·전역 상태)이 결정성 코어에 닿지 않게 하는 방어선.

### §2.2 `GameBootstrap` — 부팅 진입 (Core)
```csharp
namespace FantasyManager.Core {
  public static class GameBootstrap {
    // 단일 진입점. 첫 씬 Awake 전 1회 자동 실행.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Boot() => InitializeServices();

    // 실제 배선. RIOLM(Boot)와 테스트가 호출. 매 호출 클린 재구성.
    internal static void InitializeServices() {
      GameServices.Reset();                              // fast-enter-play 잔재 정리(아래 설명)
      var save = new SaveService();
      save.Load();                                       // persistentDataPath에서 SaveData 로드(없으면 신규)
      IGameDataProvider data = new StubGameDataProvider(); // §2단계에서 BundledJsonProvider로 교체
      GameServices.Register(data, save);
      Log.Info("GameBootstrap: services ready."); // 항상 로그 — 스모크 테스트 가시
    }
  }
}
```
- **`BeforeSceneLoad`**: 첫 씬 Awake 전에 실행 → 어느 씬에서 Play를 눌러도 서비스 존재(솔로 5분 스모크 최적). Boot 씬 **불필요**.
- **단일 메서드**: 리셋 → 생성 → 등록을 **한 메서드에서 순차 실행** → 순서가 자명(load type 간 순서 지식 불요). `SubsystemRegistration`/`BeforeSceneLoad` 2단계 분리는 채택 안 함(2026-09-11 결정).
- **Fast Enter Play Mode(도메인 리로드 꺼짐)**: static이 플레이 간 잔존할 수 있음. `[RuntimeInitializeOnLoadMethod]`는 도메인 리로드 on/off와 무관하게 **매 Play 실행**되므로, 첫 줄 `GameServices.Reset()`으로 잔재를 걷고 새로 구성 → **매 진입 동일 상태**. (도메인 리로드 켜짐이면 static이 이미 초기값이라 Reset은 무해.)
- **테스트 접근**: `InitializeServices()`는 `internal` — Core에 `[assembly: InternalsVisibleTo("FantasyManager.Tests.EditMode")]` 추가해 EditMode 테스트가 호출.
- **후일 Boot/Splash 씬 도입 시**: 그 씬의 MonoBehaviour `Awake`에서 `InitializeServices()`를 재사용(RIOLM 애트리뷰트는 제거/조건화). 세션 내 이중 호출을 막아야 하면 그때 멱등 가드 재도입(§14 백로그). v1은 호출자가 RIOLM 1곳뿐이라 가드 불요.
- **서비스가 Unity 콜백을 요구하는 경우**(코루틴/Update — 예: 시간 진행 슬롯, AssetPreload): 부트스트랩이 `DontDestroyOnLoad` 숨은 GameObject 하나(`GameServicesHost`)를 생성해 그 위에 러너 MonoBehaviour를 얹는다. **이번 단계 서비스(Provider/Save)는 순수 C#이라 불필요** — 훅만 마련하고 실제 호스트 생성은 필요 서비스가 생기는 단계에서.

### §2.3 서비스 수명 / 씬 초월
- 서비스는 **정적 참조가 잡고 있어** 씬 전환(`SceneManager.LoadSceneAsync`)에도 파괴 안 됨(`DontDestroyOnLoad` GameObject 불요, 순수 C#이므로).
- 앱 종료 = 프로세스 종료로 소멸. 저장은 이벤트 기반(§5.3).

---

## §3 결정성 RNG — `CombatRng`

> architecture.md: "xorshift, 시드=MatchSeed. 모든 매치 난수 이 헬퍼 경유. `UnityEngine.Random`/`System.Random` 금지." UE `FCombatRng`(LCG 기반 `FRandomStream`) → Unity는 **xorshift128 재작성**. bit-match 불필요(엔진 상이·v1 로컬), **API·결정성 계약만 계승**.
> **배치 = `FantasyManager.Combat`**(2026-09-11 결정). 전투 sim **전용**이며 클라·서버가 **함께 재시뮬**하는 공유 결정성 계약의 일부 → Core/공용 아님. 서버 권한 로직인 교배(Genetics)는 클라가 재실행하지 않는 **독립 계약**이므로 이 RNG를 쓰지 않는다(필요 시 자체 RNG, step 7). 그래서 이름도 `CombatRng` 유지가 정확.

### §3.1 알고리즘 (xorshift128, Marsaglia 2003 + SplitMix32 시드 확장)
```csharp
namespace FantasyManager.Combat {
  public struct CombatRng {
    uint _x, _y, _z, _w;

    public CombatRng(uint seed) {
      // 단일 seed → 128비트 상태로 확장(작은 seed 차이도 큰 상태 차이). 전부-0 금지.
      _x = SplitMix32(ref seed); _y = SplitMix32(ref seed);
      _z = SplitMix32(ref seed); _w = SplitMix32(ref seed);
      if ((_x | _y | _z | _w) == 0u) _x = 0x9E3779B9u;
    }

    static uint SplitMix32(ref uint s) {
      unchecked {
        s += 0x9E3779B9u;
        uint z = s;
        z = (z ^ (z >> 16)) * 0x85EBCA6Bu;
        z = (z ^ (z >> 13)) * 0xC2B2AE35u;
        return z ^ (z >> 16);
      }
    }

    public uint NextUInt() {
      unchecked {
        uint t = _x ^ (_x << 11);
        _x = _y; _y = _z; _z = _w;
        _w = _w ^ (_w >> 19) ^ (t ^ (t >> 8));
        return _w;
      }
    }

    // [0,1) — 24비트 가수(플랫폼 무관 정수→float 변환)
    public float NextFloat01() => (NextUInt() & 0xFFFFFFu) / 16777216f;

    public float Range(float min, float max) => min + (max - min) * NextFloat01();
    public int   Range(int minInclusive, int maxExclusive) =>
        minInclusive + (int)(NextUInt() % (uint)(maxExclusive - minInclusive));
  }
}
```
> **struct(값 타입)** 채택: 스트림을 값으로 넘겨 복사·격리 쉬움. 호출자가 상태를 보유(라운드별 스트림). UE의 `TMap<MatchId,TMap<Round,Stream>>` 캐시 대신 **호출자 보유** 패턴(§3.3).

### §3.2 롤 헬퍼 (UE API 계승, 확장 메서드로 제공)
```csharp
public static class CombatRngRolls {
  // 백분율 0~100. UE RollHit/RollEvade/RollCritical 계승. chance<=0 → false, >=100 → true.
  public static bool RollPercent(this ref CombatRng rng, float chancePercent) {
    if (chancePercent <= 0f) return false;
    if (chancePercent >= 100f) return true;
    return rng.NextFloat01() * 100f < chancePercent;
  }
  // 가중 추첨(§4 3계층 AI 의사결정). 누적합 + 균등 random. 합<=0 → -1.
  public static int WeightedPick(this ref CombatRng rng, IReadOnlyList<float> weights) {
    float sum = 0f; for (int i = 0; i < weights.Count; i++) if (weights[i] > 0f) sum += weights[i];
    if (sum <= 0f) return -1;
    float r = rng.NextFloat01() * sum, acc = 0f;
    for (int i = 0; i < weights.Count; i++) {
      if (weights[i] <= 0f) continue;
      acc += weights[i];
      if (r < acc) return i;
    }
    return weights.Count - 1; // 부동소수 잔차 방어
  }
}
```
- `RollPercent`가 UE `RollHit`/`RollEvade`/`RollCritical`을 **하나로 통합**(전부 "백분율 판정"). 호출부에서 의미 부여: `rng.RollPercent(stats.EvadeChance)` 등.

### §3.3 시드 패턴 (라운드 간 결정성 분리)
```csharp
// 매치+라운드 스트림 생성. UE: FRandomStream(MatchSeed ^ RoundIndex) 계승.
public static CombatRng ForRound(int matchSeed, int roundIndex)
    => new CombatRng(unchecked((uint)matchSeed ^ (uint)roundIndex));
```
- `MatchSeed`는 서버 발급(v1은 로컬 생성 — 시드 **생성**만 `UnityEngine.Random`/`System.Random` 허용, 그 외 매치 난수는 전부 `CombatRng`).
- 작은 round 차이의 XOR은 상태 변화가 작아 보이나, 생성자의 SplitMix32 확장이 이를 큰 상태 차이로 전개 → 라운드별 독립 스트림.

### §3.4 단위 테스트 (EditMode, UE §1.11 계승)
```
TEST CombatRng_SameSeed_SameSequence
  a = ForRound(42, 1); b = ForRound(42, 1)
  for i in 0..1000: assert a.NextUInt() == b.NextUInt()

TEST CombatRng_DifferentRound_DifferentSequence
  a = ForRound(42, 1); b = ForRound(42, 2)
  assert 첫 32개 시퀀스 상이 (동일하면 실패)

TEST CombatRng_RollPercent_Statistical
  rng = ForRound(7, 1); hit = count(rng.RollPercent(75) for 100000)
  assert hit/100000 in [0.735, 0.765]

TEST CombatRng_RollPercent_Bounds
  assert RollPercent(0) == false, RollPercent(100) == true (여러 시드)

TEST CombatRng_WeightedPick_Distribution
  weights=[1,3,6]; 60000회; 비율 ≈ [0.10, 0.30, 0.60] ±0.02
  assert WeightedPick(all-zero) == -1

TEST CombatRng_Float01_Range
  10000회 NextFloat01() ∈ [0,1)
```
> 이 테스트들이 §4단계 이후 **결정성 회귀 방지**의 기반(v2 서버 재시뮬 전제).

---

## §4 `IGameDataProvider` 골격

> 정적 게임 데이터 단일 책임(ADR 2026-09-08). 이번 단계는 **인터페이스 계약 + Stub 구현**만. 타입드 테이블 조회(GetHeroClass/Characters/...)는 **§2단계**(CSV→JSON 파이프라인 + POCO 정의)에서 확장. 배치는 **Data**(순수 계약). *(2026-10-06: 타입별 getter는 8단계 S4-0에서 제네릭 `GetRows<T>/GetById<T>/GetByKey<T>`로 대체 — `static-data-pipeline.md` §5.3. 아래 주석 블록은 1단계 당시 예고안.)*

### §4.1 인터페이스 (Data)
> **조회는 두 종류**: ① **리치 테이블**(11개 중 대부분) = 행이 컬럼 많은 struct → `key/id → struct`(정석·UE `UDataTable::GetRowByName<T>` 대응). ② **ConstantTable**(딱 하나) = `(Key,Value)` 스칼라 잡동사니 상수 모음 → 제네릭 `GetConstant<T>` 1개.

```csharp
namespace FantasyManager.Data {
  public interface IGameDataProvider {
    bool IsLoaded { get; }

    // ── ② ConstantTable: key → 스칼라. 값 타입이 key마다 달라 제네릭 1개로 통일.
    //    내부에서 typeof(T)로 int/long/float/bool/string 파싱 분기. 미존재/실패 → fallback.
    T GetConstant<T>(string key, T fallback);

    // ── ① 리치 테이블(key/id → struct)은 §2~3단계에서 struct(POCO) 정의 후 선언.
    //    이번 단계엔 struct가 없어 미선언 — 형태 예고:
    //      HeroClassData                GetHeroClass(string classId);
    //      CharacterData                GetCharacter(int id);
    //      IReadOnlyList<CharacterData> Characters { get; }
    //      TacticConditionData          GetTacticCondition(int id);
    //      TacticActionData             GetTacticAction(int id);
    //      EnemyPresetData              GetEnemyPreset(int matchSeed);
    //      ... (11개 테이블 나머지 — 전부 key/id → struct)
  }
}
```
- **파싱 계약**(리치 impl `BundledJsonProvider`, §2단계): 지원 `T` = `int`/`long`/`float`/`bool`/`string`. `typeof(T)` 분기로 파싱, 실패 시 `Log.Warn` + fallback. `string` T는 원문 그대로.
- 이번 단계엔 **①의 struct가 아직 없어 ②(Constant)만 실선언** → POCO 정의를 §2~3단계로 미루면서도 부팅·서비스가 상수(예: `Deck_MaxPresets`, `Breeding_Slot_Count`)에 접근 가능. 리치 getter는 POCO와 함께 추가. "골격"의 실체 = **인터페이스 존재 + 로케이터 보유 + 상수 접근 동작**.

### §4.2 Stub 구현 (Data 또는 Core)
```csharp
public sealed class StubGameDataProvider : IGameDataProvider {
  public bool IsLoaded => false;                                  // 아직 실데이터 없음
  public T GetConstant<T>(string key, T fallback) => fallback;    // 항상 fallback
}
```
- 부트스트랩이 등록 → v1 코드가 `BundledJsonProvider` 완성 전에도 **컴파일·실행**. §2단계에서 실구현으로 교체(1줄).

---

## §5 세이브 — `SaveService` + `SaveData`

> v1 로컬: JSON → `Application.persistentDataPath`. 단일 슬롯. 여러 서비스가 하나의 `SaveData`에 자기 섹션 기여. `SaveData`=Data POCO, `SaveService`=Core(File IO + 직렬화).

### §5.1 `SaveData` POCO (Data)
```csharp
namespace FantasyManager.Data {
  [Serializable]
  public class SaveData {
    public int SchemaVersion = 1;
    // ▼ 각 도메인 단계에서 자기 섹션 추가(예):
    //   public PlayerSaveSection Player;
    //   public HeroCollectionSaveSection Heroes;
    //   public BreedingSaveSection Breeding; ...
    // 이번 단계엔 SchemaVersion만(빈 껍데기) — 라운드트립 검증용.
  }
}
```
- `[Serializable]` POCO, **`UnityEngine` 타입 미사용**(엔진 무관, v2 서버 DTO 공유 대비 — CLAUDE.md).

### §5.2 `SaveService` (Core)
```csharp
namespace FantasyManager.Core {
  public class SaveService {
    const string FileName = "save_slot0.json";
    string Path => System.IO.Path.Combine(Application.persistentDataPath, FileName);

    public SaveData Data { get; private set; }

    public void Load() {
      if (File.Exists(Path)) {
        try { Data = JsonUtility.FromJson<SaveData>(File.ReadAllText(Path)) ?? new SaveData(); }
        catch (Exception e) { Log.Warn($"Save load failed, new slot: {e.Message}"); Data = new SaveData(); }
      } else Data = new SaveData();
      MigrateIfNeeded(Data);
    }

    public void Save() {
      try { File.WriteAllText(Path, JsonUtility.ToJson(Data, prettyPrint: true)); }
      catch (Exception e) { Log.Warn($"Save write failed: {e.Message}"); }
    }

    void MigrateIfNeeded(SaveData d) { /* SchemaVersion 상승 시 필드 마이그레이션 훅 */ }
  }
}
```
- **직렬화 라이브러리**: 이번 단계는 내장 **`JsonUtility`**(껍데기라 충분). ⚠️ `JsonUtility`는 `Dictionary`/다형성/최상위 배열 미지원 → `HeritageEssences`(Dictionary) 등 실필드가 들어오는 단계에서 **Newtonsoft 전환 검토**(§13 Open Q2, §14 백로그).
- **기여자 패턴**: 각 서비스가 `GameServices.Save.Data.<자기 섹션>`을 읽고 쓴다. `SaveService`는 컨테이너 IO만 담당(도메인 지식 없음). UE 공유 슬롯(`FantasyManagerSlot0`) 패턴 계승, 심볼 충돌 문제(UE Unity build)는 C#에선 무관.

### §5.3 저장 시점 (규약)
- 자원 변경 / 가챠·교배 시작·수령 / 앱 종료(`OnApplicationQuit` 또는 `OnApplicationPause(true)` 모바일). 각 서비스가 자기 변경 후 `GameServices.Save.Save()` 호출. **이번 단계엔 훅만 규약화**(실호출은 서비스 생기는 단계).

---

## §6 로거 래퍼 — `Log` (Core)

**2계층 설계** (2026-09-11 결정): `[Conditional]`은 컴파일 시 호출 제거라 "릴리스 생존/텔레메트리"엔 못 씀 → 성격별로 분리.
- **항상 로그**(`Info`/`Warn`/`Error`): 조건부 아님 → 모든 빌드(릴리스 Player.log 포함) 생존. 릴리스에서 봐야 할 마일스톤·문제. 후일 텔레메트리 싱크(§14)가 이 계층에서 라우팅.
- **Verbose 카테고리**(`General`/`Combat`/`Match`/`Genetics`/`Hero`): `[Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]` → 에디터+개발 빌드 자동 ON, 릴리스 컴파일 제거(비용 0). **수동 define 불요** (이전 `ENABLE_FM_LOG` 방식 폐기 — 정의처 없으면 로그 래퍼가 통째 침묵하는 함정).

```csharp
namespace FantasyManager.Core {
  public static class Log {
    // 항상 로그 (릴리스 생존, 텔레메트리 싱크 대상 — v2)
    public static void Info(string m)  => Debug.Log(m);
    public static void Warn(string m)  => Debug.LogWarning(m);
    public static void Error(string m) => Debug.LogError(m);
    // Verbose (에디터 + 개발 빌드 전용, 릴리스 제거)
    [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")] public static void General(string m)  => Debug.Log($"[General] {m}");
    [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")] public static void Combat(string m)   => Debug.Log($"[Combat] {m}");
    [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")] public static void Match(string m)    => Debug.Log($"[Match] {m}");
    [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")] public static void Genetics(string m) => Debug.Log($"[Genetics] {m}");
    [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")] public static void Hero(string m)     => Debug.Log($"[Hero] {m}");
  }
}
```
- UE `LogCombat`/`LogMatch`/... 카테고리 계승. 부팅 `services ready` 등 마일스톤은 `Info`(항상 로그) → 어느 빌드·define 없이 스모크 테스트에서 보임. raw `Debug.Log` 남발 금지(CLAUDE.md).
- **레벨 임계값 + 다중 싱크(Console/File/Telemetry) + 통계서버 전송**은 §14 v2 백로그. 호출부가 `Log`를 단일 초크포인트로 쓰므로 그때 호출부 변경 없이 확장.

---

## §7 라이프사이클 다이어그램 (Spec Writing Checklist §1)

```
[에디터 Play 버튼 / 빌드 실행]
        │
        ▼
RuntimeInitializeOnLoadMethod(BeforeSceneLoad)  ── GameBootstrap.Boot() → InitializeServices()
        │   GameServices.Reset()                 (fast-enter-play 잔재 정리)
        │   new SaveService(); Save.Load()        (persistentDataPath/save_slot0.json)
        │   new StubGameDataProvider()
        │   GameServices.Register(data, save)     → IsReady=true
        ▼
[첫 씬 로드]  (v1: Lobby = Build Settings index 0)
        │   각 씬 오브젝트 Awake/Start → GameServices.* 접근 (서비스 이미 존재)
        ▼
[씬 전환]  SceneManager.LoadSceneAsync(Match/DeckEdit/...)
        │   서비스는 정적 참조로 유지(파괴 안 됨) — 씬 초월
        ▼
[앱 종료 / Pause]  각 서비스가 변경분 GameServices.Save.Save()
        │
        ▼
[프로세스 종료]  정적 서비스 소멸
```
- **서비스 수명** = 프로세스 수명(정적). **씬 경계** 통과 불변. **부팅 시점** = 첫 씬 Awake 이전.
- **후일 Boot/Splash 씬 도입 시**: Splash가 index 0이 되고 `EnsureInitialized()` 재호출(멱등) 후 Lobby 로드 — 위 흐름에 Splash 단계만 앞에 삽입, 나머지 불변.

---

## §8 이벤트 인벤토리 (Spec Writing Checklist §2)

- **이번 단계 자체는 C# 이벤트 발행 거의 없음** — 기반 골격이라 상태 변화 이벤트는 후속 서비스(예: `PlayerInfoService.OnGoldChanged`)에서 도입.
- 유일한 "이벤트성" 신호 = `GameServices.IsReady`(부팅 완료 플래그, 이벤트 아닌 폴링 프로퍼티). 부팅이 첫 씬 Awake 전에 끝나므로 씬 코드는 항상 `IsReady==true`를 관측 → **이벤트 불요**.
- 저장은 이벤트가 아니라 **명시 호출**(`Save.Save()`) — 각 변경 경로가 직접 호출(누락 방지 위해 서비스 단계에서 "모든 변경 경로가 저장 호출" 체크리스트 적용, UE PlayerInfo delegate 교훈).

---

## §9 시스템 간 통신 패턴 (Spec Writing Checklist §3)

| 통신 | 메커니즘 | 비고 |
|---|---|---|
| 임의 코드 → 서비스 | **정적 로케이터** `GameServices.X` | UE Subsystem 접근 계승 |
| 코드 → 정적 데이터 | `GameServices.Data`(=`IGameDataProvider`) | 게임 로직은 인터페이스+POCO만 의존 → v1(Stub/Bundled)→v2(Server) 구현 교체 |
| **전투 시뮬 → 데이터/RNG** | **파라미터 주입**(로케이터 미접촉) | 결정성·테스트성 방어선(ADR 2026-09-11) |
| 서비스 → 영속 | `GameServices.Save.Data.<섹션>` 읽기/쓰기 + `Save.Save()` | 기여자 패턴, 컨테이너 IO는 SaveService |
| 씬 → 씬 (후속) | 서비스가 컨텍스트 보관 → 다음 씬이 소비 | UE GameInstance 보관 패턴 대응(§4단계~) |

- **경계 원칙**: 로케이터는 **메타/UI/오케스트레이션** 전용. **결정성 코어(전투 시뮬)는 순수 POCO + 주입** — 이 스펙이 세우는 가장 중요한 규약.

---

## §10 멘탈 시뮬레이션 (Spec Writing Checklist §4)

**시나리오 A — 개발자가 Match 씬을 직접 열고 Play**
1. Play 클릭 → `BeforeSceneLoad`에서 `Boot()` → `InitializeServices()`: 첫 줄 `GameServices.Reset()`이 이전 플레이 잔재 제거(fast-enter-play 대비), 이어서 Save 로드·Stub provider 등록·`IsReady=true`.
2. Match 씬 Awake — (후속) `MatchController`가 `GameServices.Data.GetConstant("Match_MaxRounds", 3)` 호출. Stub이면 fallback 3 반환 → **크래시 없이 진행**(Boot 씬 안 거쳐도 OK). ✔
3. "wait, 서비스가 어떻게 벌써 있지?" → RuntimeInitializeOnLoad가 씬 Awake 전에 보장. 갭 없음. ✔

**시나리오 B — EditMode 단위 테스트가 CombatRng 검증**
1. 테스트가 `CombatRng.ForRound(42,1)`을 **직접 new**(로케이터·씬·Play Mode 불요, POCO/struct라서). ✔
2. `NextUInt()` 시퀀스 동일성 assert. → 결정성 계약 검증. "데이터가 필요하면?" → 시뮬은 provider를 **파라미터로** 받으므로 테스트가 가짜 provider 주입 가능(§4단계). ✔

**시나리오 C — 앱 재시작 후 세이브 유지**
1. 1회차: `Save.Save()` → `persistentDataPath/save_slot0.json` 기록.
2. 종료 → 재실행 → `EnsureInitialized`의 `Save.Load()`가 파일 파싱 → `SchemaVersion` 확인 → 이후 서비스가 자기 섹션 복원. "파일 손상 시?" → try/catch → 새 슬롯 + 경고 로그. ✔

> 갭 점검 결과: 부팅↔씬 순서, 시뮬 테스트 격리, 세이브 라운드트립 모두 메꿔짐. Fast-enter-play-mode 정적 잔재만 위험 → `InitializeServices()` 첫 줄 `GameServices.Reset()`으로 매 진입 차단(§2.2).

---

## §11 구현 순서 (권장)

1. **폴더 + 8 asmdef 생성**(빈 도메인 포함) — 의존성 그래프 컴파일 확인(빈 어셈블리 OK). *[사용자 asmdef 승인]*
2. `Data`: `IGameDataProvider` 인터페이스 + `SaveData` POCO + `StubGameDataProvider`.
3. `Core`: `Log` → `GameServices` → `SaveService` → `GameBootstrap`.
4. `Combat`: `CombatRng`(+`CombatRngRolls`+`ForRound`) — 결정성 프리미티브(이 단계 Combat의 유일 파일).
5. `Tests.EditMode`: `CombatRng` 테스트 6종 + `SaveService` 라운드트립 1종 + `GameBootstrap` 초기화/재초기화 2종 + `GameServices` 리셋 1종.
6. 컴파일 확인(에디터 저장 자동) → EditMode 테스트 CLI 실행 → 사용자 Play Mode 스모크(빈 씬에서 부팅 로그 `GameBootstrap: services ready.` 확인).

---

## §12 단위 테스트 계획 (EditMode)

| 테스트 | 대상 | 핵심 assert |
|---|---|---|
| `CombatRng_SameSeed_SameSequence` | §3 | 동일 시드 1000개 일치 |
| `CombatRng_DifferentRound_DifferentSequence` | §3 | 라운드 다르면 시퀀스 상이 |
| `CombatRng_RollPercent_Statistical` | §3 | 75% ≈ [0.735,0.765] |
| `CombatRng_RollPercent_Bounds` | §3 | 0→false, 100→true |
| `CombatRng_WeightedPick_Distribution` | §3 | [1,3,6] 비율 ±0.02, all-zero→-1 |
| `CombatRng_Float01_Range` | §3 | [0,1) |
| `SaveService_RoundTrip` | §5 | Save→Load 후 SchemaVersion 보존(임시 경로/삭제) |
| `GameBootstrap_InitRegistersServices` | §2 | `InitializeServices()` 후 IsReady true + Data/Save 비null |
| `GameBootstrap_InitTwice_CleanState` | §2 | 2회 호출해도 서비스 1세트(Reset이 이전 걷음), 누수/중복 없음 |
| `GameServices_ResetClears` | §2 | Reset 후 IsReady false, Data/Save null |

> `SaveService_RoundTrip`은 `persistentDataPath` 대신 주입 가능한 경로/임시 파일 사용(테스트 격리) — SaveService에 경로 오버라이드 훅 필요할 수 있음(§13 Open Q3).

---

## §13 Open Questions (Spec Writing Checklist §5)

- **Q1 (계층 정정)** — ✅ **확정 (2026-09-11): Data 최하위.** `IGameDataProvider`+`SaveData`+POCO+DTO = Data(의존 0), `SaveService`·로케이터 = Core(Data 참조). → **후속 액션**: architecture.md §어셈블리 정정 + `decisions.md` ADR-lite 추가.
- **Q2 (JSON 라이브러리)** — ✅ **확정: `JsonUtility` 시작.** `Dictionary`/다형성/최상위 배열 필요한 최초 단계(유력: §3 `HeritageEssences` Dictionary)에서 **Newtonsoft 전환**(그때 "신규 기술 장단점 먼저" 적용). §14 백로그.
- **Q3 (SaveService 테스트 경로)** — ✅ **확정: 경로 주입 훅 둔다.** 생성자 `SaveService(string overridePath = null)` → 프로덕션은 기본 `persistentDataPath`, 테스트는 임시 파일 주입 후 삭제(테스트 격리: 실데이터 오염·간섭·flaky 방지). 런타임 "테스트 감지" 안 함 = 호출자가 경로 결정.
- **Q4 (CombatRng 배치/이름)** — ✅ **확정 (2026-09-11): 배치 = `FantasyManager.Combat`, 이름 = `CombatRng` 유지.** 전투 sim 전용·클라·서버 공유 결정성 계약 → Core/공용 아님. 서버 권한 로직(교배·가챠)은 이 RNG 미사용(독립 계약). 이름이 전투 전용이라 정확(개명 불필요). → **후속 액션**: architecture.md·CLAUDE.md의 "CombatRng in Core" 정정 + Q1과 동일 ADR-lite에 포함. **step 7 오픈**: 교배 결정성 RNG = 자체 구현 vs 중립 프리미티브 추출.
- **Q5 (`RuntimeInitializeLoadType`)** — ✅ **확정: `BeforeSceneLoad` 단일** (§2.2). 첫 씬 Awake 전 서비스 존재 보장에 충분. `SubsystemRegistration` 분리 미채택.

---

## §14 v2+ 확장 백로그

- **DI 전환 옵션**: 로케이터를 얇게 유지 → 규모 확대 시 VContainer 등으로 스왑(트레이드오프 먼저).
- **Newtonsoft JSON**: 복잡 스키마(Dictionary/다형성) 시점 도입 → 세이브·게임데이터 직렬화 공용.
- **Boot/Splash 씬**: 스플래시 연출 / Addressables 프리로드 바 / (v2)로그인·패치 체크. `EnsureInitialized` 재사용 + 애트리뷰트 공존.
- **클라/서버 로직 분리 (원칙, 2026-09-11)**: 3분류 — ① 클라 전용(UI/입력/표현) / ② 공유 결정성 sim(전투: 클라·서버 둘 다 실행, bit-identical) / ③ 서버 권한 로직(교배·가챠·경제·영웅 생성: v2엔 서버만, 클라는 요청·표시). v1은 ②③를 모두 클라에서 실행하되 ③를 "서버 권한"으로 설계. **정식 asmdef 분리(공유-sim 어셈블리 = 클라+서버 공통 빌드)는 v2**. combat RNG는 ②, 교배 RNG는 ③ — 계약 분리 유지.
- **교배 결정성 RNG (step 7)**: Genetics가 결정성 RNG 필요 시 자체 보유(서버 권한 독립 계약). xorshift 수학 재사용하려면 **중립 프리미티브 추출**(`CombatRng` 의존 아님) vs 자체 구현 — 그때 결정.
- **Addressables**: 자산 증가 시 `AssetPreloadService` 실구현(현재 훅만).
- **로그 레벨 + 다중 싱크 + 텔레메트리 (2026-09-11)**: `Log`를 단일 초크포인트로 유지 → v2에 (a) 런타임 레벨 임계값(카테고리별 verbosity 제어), (b) 다중 싱크(Console/File/Telemetry), (c) **통계서버 전송**을 호출부 변경 없이 확장. 텔레메트리는 Debug.Log가 아니라 **구조화 이벤트 API**(`Analytics.Track(name, payload)` 류) + 배치 HTTP 싱크로 별도 — "항상 로그"(Info/Warn/Error) 계층에서 릴리스 이벤트를 라우팅. 백엔드 생길 때 도입("신규 기술 장단점 먼저").
- **세이브 이관/버전 마이그레이션**: `MigrateIfNeeded` 실로직(스키마 상승 시).
- **`GameServicesHost`**: 코루틴/Update 필요 서비스(시간 슬롯·프리로드) 생기면 `DontDestroyOnLoad` 러너 생성.
- **v2 서버 결정성 계약**: `CombatRng` 코드를 서버 재시뮬과 **동일 소스** 공유. float 롤의 플랫폼 간 bit-identical 필요 시 정수 기반 롤로 강화 검토.
```
