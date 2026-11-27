# 정적 데이터 파이프라인 (Static Data Pipeline) 구현 명세

> Unity 재구현 순서(`docs/migration/unreal-to-unity.md` §7) **2단계** 스펙.
> 작성 2026-09-14. 선행 = 1단계 `project-foundation.md`(asmdef 계층 · 부트스트랩 · `IGameDataProvider` 골격+Stub · `SaveService` · `Log`).
> 근거 결정: ADR 2026-09-08(CSV→JSON→POCO+`IGameDataProvider`) / ADR 2026-09-11(`Data` 최하위·engine-agnostic POCO) / **ADR 2026-09-14(JSON 라이브러리 = `JsonUtility` 런타임 + Editor 변환기)**.
> UE 시절 스키마 원천: `docs/specs/_archive/combat-§1-§9-implemented.md` §9(csv 라인업 규약).

---

## §0 목적 / 범위

1단계가 세운 `IGameDataProvider` **골격 + Stub**을, CSV 원천에서 생성한 JSON을 읽는 **실 데이터 프로바이더**로 채운다. 이 단계가 끝나면 v1 코드가 실제 게임 수치(캐릭터/클래스/보상/가챠/영입/작전/상수)를 조회할 수 있다.

### 이번 단계에 **포함**
1. **DTO POCO 17종** (`Data`) — CSV 17개 테이블 각각 `[Serializable]` POCO + `rows` 래퍼. engine-agnostic.
2. **Editor CSV→JSON 변환기** (`Editor`) — quote 인식 CSV 파서 + 검증 + UE 종속 필드 reshape + `JsonUtility.ToJson` → `StreamingAssets/GameData/*.json`.
3. **`BundledJsonProvider`** (`Core`) — `IGameDataProvider` 실구현. `GetConstant<T>` 실동작 + 리치 테이블 getter. `StreamingAssets` JSON 로드 → 딕셔너리 빌드. (`Data` 아님 — `Log` 사용, §13 Q7)
4. **`IGameDataProvider` 확장** — 1단계에서 예고만 한 리치 getter 정식 선언.
5. **부트스트랩 교체** — `StubGameDataProvider` → `BundledJsonProvider`(1줄).
   > (`GameData` 파사드는 Q5=미채택 확정 — 짓지 않음. `GameServices.Data` 직접 사용.)
7. **EditMode 테스트** — CSV 파서 / 변환기 / `GetConstant<T>` / 리치 getter / 색 파싱.

### 이번 단계에 **불포함** (후속)
- 데이터를 **소비**하는 게임 로직(전투 수치 적용·가챠 추첨·교배 등) — §3단계~
- `SpawnClass`/`ClassIcon`의 **실제 프리팹·스프라이트 해석**(Addressables/프리팹 참조) — 각각 §5(매치)·§8(UI) 단계. 이번 단계는 **문자열 키까지만**.
- `ServerJsonProvider`(v2 서버 데이터) · Newtonsoft · 다국어(v3+).
- 모바일(Android) `StreamingAssets` 비동기 로드 — v1은 Windows 우선(§13 Q6).

### 게이트
CLAUDE.md "단계마다 확인": **이 스펙 검토·승인(GO) 후 구현 착수.** 구현은 `unity-csharp-implementer` 위임 → `unity-csharp-reviewer` 검증 → 컴파일/EditMode → 사용자 Play Mode 스모크.

---

## §1 파이프라인 라이프사이클 (Spec Writing Checklist §1)

```
[에디터 타임 — 데이터 저작]
  디자이너가 Assets/_Project/Data/*.csv 편집 (사람이 편집하는 원천)
        │
        ▼  메뉴: FantasyManager ▸ Data ▸ Convert CSV → JSON  (수동 트리거)
  CsvToJsonImporter (Editor asmdef, 플레이어 빌드 미포함)
        │   1. 각 csv 읽기 → quote 인식 파서 → string[][]
        │   2. 행 → DTO POCO 매핑 + 타입 파싱
        │   3. UE 종속 필드 reshape (색/경로/태그)
        │   4. 검증 (필수 컬럼·타입·중복 Id·색 포맷) — 실패 시 큰 소리 + 해당 테이블 중단
        │   5. { "rows":[...] } 래퍼 → JsonUtility.ToJson(pretty) → 파일 기록
        ▼
  Assets/StreamingAssets/GameData/{Table}.json  ×17  (생성물, git 커밋 — v1 런타임 원천)
        │   AssetDatabase.Refresh()

- - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - -

[런타임 — 데이터 로드]
  GameBootstrap.InitializeServices() (1단계, BeforeSceneLoad)
        │   var data = new BundledJsonProvider(); data.LoadAll();   // Stub 대체
        │     · StreamingAssets/GameData/*.json 동기 읽기(File.ReadAllText, v1 desktop·소용량)
        │     · JsonUtility.FromJson<{Table}> → List<DTO>
        │     · Id/Key → Dictionary 빌드, IsLoaded=true
        │   GameServices.Register(data, save)
        ▼
  씬 코드 / 서비스 → GameServices.Data.* 로 조회 (파사드 미채택)
  전투 시뮬 → IGameDataProvider를 파라미터 주입(로케이터 미접촉, 1단계 규약)
```

- **CSV·JSON 둘 다 git 커밋**: CSV = 사람 편집 원천, JSON = 런타임이 읽는 생성물(CLAUDE.md Folder Structure "StreamingAssets/ baked gamedata JSON (v1 data source)"). 생성물이지만 런타임 의존이라 커밋(§13 Q9).
- **변환은 수동 트리거**(자동 임포트 훅 아님) — 디자이너가 csv 저장 후 메뉴 1회. 자동 `AssetPostprocessor` 훅은 v2 백로그(§14).
- **런타임은 읽기 전용** — 런타임이 JSON을 쓰지 않음. 생성은 오직 에디터 변환기.

---

## §2 JSON 스키마 규약

- **테이블 1개 = JSON 파일 1개**: `StreamingAssets/GameData/{TableName}.json`.
- **최상위 래퍼**: `JsonUtility`가 최상위 배열을 못 읽으므로 `{ "rows": [ … ] }` 오브젝트로 감싼다. 필드명 `rows`(소문자) — `JsonUtility`는 대소문자·이름 정확 일치.
  ```json
  { "rows": [
    { "Id": 1, "DisplayName": "오크 전사 그라르", "ClassId": "Warrior", ... },
    { "Id": 2, ... }
  ] }
  ```
- **RowName/Key 처리**: CSV 첫 컬럼 `---`(UE RowName) →
  - int32 테이블: DTO에 명시 `int Id` 필드(csv `---` 값).
  - `ConstantTable`(예외): DTO에 `string Key` 필드.
- **래퍼 타입**(Data): 테이블마다 `[Serializable] class {Table} { public List<{Row}Data> rows; }`. `JsonUtility`는 `List<T>`(직렬화 가능 T) 지원.
- **DTO는 public 필드**(JsonUtility 역직렬화 요건) — `[SerializeField] private`는 인스펙터 직렬화용 규약이고, JSON DTO는 예외로 public 필드 사용(엔진 타입 미포함 유지).
- **enum 컬럼은 DTO에서 string**: `Position`/`Target`/`Reaction`(Combat enum), `Dominance`(Genetics enum) 등은 **문자열로 보관**하고 소비 도메인이 파싱. `Data`가 `Combat`/`Genetics` enum을 참조할 수 없음(계층 역방향 금지) → 문자열이 계층상 유일 정답.

---

## §3 DTO POCO 17종 (`Data`)

> 명명: UE `F{Concept}Data` → Unity `{Concept}Data`(F 접미 제거, "Data 접미 = 기획 테이블" 규약 유지). 전부 `Data` asmdef, `[Serializable]`, `UnityEngine` 타입 미포함(engine-agnostic).
> ⚠️ 실제 **17종**(migration "11종"·archive §9 "11개"는 stale — opportunistic 정정 대상).

### §3.1 Genetics 도메인
```csharp
[Serializable] public class CharacterData {          // CharacterTable
  public int Id;                    // ---
  public string DisplayName;
  public string SpawnClassKey;      // ⚠ UE BP 경로 → 프리팹 키로 reshape (Q1)
  public int BaseHP, BaseAttack, BaseDefense, BaseSpeed;
  public int InitialPersonalityId, InitialBasicSkillId;
  public int InitialLeaderTraitId;  // deck-leader §3.2 (2026-11-25)
  public string ClassId;            // "Warrior" 등 (HeroClassTable.ClassId 참조)
  public string Grade;              // N/R/SR/SSR — 등급 단일 출처 (acquisition §3.1, 2026-10-12). 런타임 해석 = HeroGrades.Of
}
[Serializable] public class PersonalityAlleleData {  // PersonalityDominanceTable
  public int Id; public string AlleleName; public string Dominance;   // "Dominant"/"Recessive"
}
[Serializable] public class SkillBasicAlleleData {   // SkillBasicDominanceTable
  public int Id; public string AlleleName; public string Dominance;
}
[Serializable] public class LeaderTraitData {        // LeaderTraitTable (deck-leader §3.1, 2026-11-25)
  public int Id; public string DisplayName, Description, EffectType;
  public float Param1, Param2, Param3; public string Dominance;
}
```

### §3.2 Combat 도메인
```csharp
[Serializable] public class HeroClassData {          // HeroClassTable
  public int Id; public string ClassId; public string DisplayName;
  public float BaseAttackRange, BaseEvadeChance, BaseCritChance, BaseCritMultiplier;
  public string BaseClassId; public int TierLevel;
  public string ClassColorHex;      // ⚠ UE FLinearColor "(R=..,G=..)" → "#RRGGBBAA" reshape (Q2)
  public string ClassIconKey;       // ⚠ UE 스프라이트 경로 → 키 reshape (Q3)
}
[Serializable] public class TacticConditionData {    // TacticConditionTable
  public int Id; public string Category; public string Comparator; public string DisplayName;
}
[Serializable] public class TacticActionData {       // TacticActionTable
  public int Id; public string Category; public string TargetSelector;
  public string AbilityId;          // ⚠ UE GameplayTag "Combat.Ability.BasicAttack" → "BasicAttack" reshape (Q4)
  public string DisplayName;
}
[Serializable] public class DefaultTacticData {      // DefaultTacticTable
  public int Id; public string ClassId; public int SlotIndex;
  public int ConditionId; public string ConditionTarget; public int ConditionParam;
  public int ActionId; public int ActionParam; public bool bEnabled; public float UtilityScore;
}
[Serializable] public class DefaultHeroRoleData {    // DefaultHeroRoleTable
  public int Id; public string ClassId; public string Position; public string Target; public string Reaction;
}
[Serializable] public class EnemyPresetData {        // EnemyPresetTable (flat 5슬롯×6 = 30필드)
  public int Id;
  public int Slot0_CharId; public float Slot0_PosX, Slot0_PosY;
  public string Slot0_Position, Slot0_Target, Slot0_Reaction;
  // Slot1_ ~ Slot4_ 동일 6필드 반복 (총 30) …
}
[Serializable] public class MatchRewardData {        // MatchRewardTable
  public int Id; public string PvPMode; public string MatchOutcome;
  public int GoldReward, EssenceReward, HeroExpReward; public string Notes;
}
[Serializable] public class SeasonRewardData {       // SeasonRewardTable
  public int Id; public int RankAbsoluteMax, RankPercentTopMax;
  public int GoldReward, EssenceReward, PremiumCurrencyReward; public string Title;
}
```

### §3.3 Meta 도메인 (가챠·영입)
```csharp
[Serializable] public class GachaBannerData {        // GachaBannerTable
  public int Id; public int BannerId; public string DisplayName; public int RateUpCharacterId;
}
[Serializable] public class GachaBannerCharData {    // GachaBannerCharTable
  public int Id; public int BannerId; public int CharacterId; public float Probability;   // Grade 열 제거 (acquisition §3.1)
}
[Serializable] public class RecruitPoolData {        // RecruitPoolTable
  public int Id; public int CharacterId; public int Weight;                               // Grade 열 제거 (acquisition §3.1)
  public string[] Tags;             // csv "Class_Warrior|Pers_Aggressive" → split('|') (JsonUtility string[] 지원)
}
[Serializable] public class RecruitTagData {         // RecruitTagTable
  public int Id; public string TagToken; public string DisplayName; public string Category;
}
[Serializable] public class RecruitTimeData {        // RecruitTimeTable
  public int Id; public string Grade; public int DurationSeconds; public int Weight;
}
[Serializable] public class EssenceTypeData : IStringKeyedRow {   // EssenceTypeTable (9단계 신설, RowKey = Key)
  public int Id; public string Key; public string DisplayName;    // 에센스 다종 — 행 추가 = 종류 추가 (ADR 2026-10-12)
}
```
> 9단계 A1(2026-10-12): 테이블 **19종**(core 18 + TeamInstruction). 임포트 검증 `CsvTableValidator.ValidateBanners` 추가 — 배너/풀 CharacterId 누락 = **Error 로그**, RateUp 캐릭 비-SSR · 배너 확률 합 ≠ 100 · CharacterTable.Grade 값 오류 = Warn. 모두 **JSON 쓰기는 차단하지 않음**(Q11 "변환 중단 없음" 원칙 유지, 로그 등급만 Error로 강화).

### §3.4 Global 도메인
```csharp
[Serializable] public class ConstantData {           // ConstantTable (RowName = FName Key, 예외)
  public string Key;                // ---
  public long IntValue;             // int64(UE 계승, 안전). GetConstant<int>가 다운캐스트
  public float FloatValue;
  public string StringValue;
}
```

> **타입 결정 노트**: 좌표(`Slot*_PosX/Y`) = `float`(월드 좌표). `ConditionParam` = `int`(HP%/미터, 현 데이터 정수). `ConstantData.IntValue` = `long`(안전 여유). 이후 소비 도메인이 enum/Color/키를 파싱.

---

## §4 Editor CSV→JSON 변환기 (`Editor`)

### §4.1 진입점 + 흐름
```csharp
// FantasyManager.Editor
public static class CsvToJsonImporter {
  [MenuItem("FantasyManager/Data/Convert CSV → JSON")]
  public static void ConvertAll() {
    // 테이블 명세 테이블(파일명 → DTO 매핑 함수) 순회
    // 각 테이블: ReadCsv → MapRows<T> → Validate → WriteJson
    // 요약 로그(성공 N / 실패 M) + AssetDatabase.Refresh()
  }
}
```
- 입력 `Assets/_Project/Data/{Table}.csv` → 출력 `Assets/StreamingAssets/GameData/{Table}.json`.
- 출력 디렉터리 없으면 생성(`StreamingAssets/GameData/`).

### §4.2 quote 인식 CSV 파서 (필수)
- ⚠️ `HeroClassTable.ClassColor` 값 `"(R=0.8,G=0.15,B=0.15,A=1.0)"`에 **따옴표 안 쉼표** → 순진한 `Split(',')` 깨짐. RFC4180 최소 준수 파서 필요: 따옴표 필드, 따옴표 내 쉼표, `""` 이스케이프.
- 순수 static 함수(`static List<string[]> ParseCsv(string text)`)로 분리 → **EditMode 테스트 대상**(§12).
- 첫 행 = 헤더(`---,DisplayName,...`). 첫 컬럼 = RowName/Key.
- 빈 줄·`#` 시작 주석 줄 스킵(§9.6 규약 계승).

### §4.3 UE 종속 필드 reshape 함수
| 원본(UE) | 변환 | 결과(Unity DTO) |
|---|---|---|
| `ClassColor` `(R=0.8,G=0.15,B=0.15,A=1.0)` | 4 float 파싱 → 0–255 → hex | `ClassColorHex` `#CC2626FF` (Q2) |
| `ClassIcon` `/Game/UI/Sprites/ClassIcons/class-warrior.class-warrior` | 리프 토큰 추출 | `ClassIconKey` `class-warrior` (Q3) |
| `SpawnClass` `/Game/Blueprints/Characters/BP_HeroPawn_Dragon.BP_HeroPawn_Dragon_C` | 리프 정규화(`BP_HeroPawn_`·`_C` 제거) | `SpawnClassKey` `Dragon` (Q1) |
| `AbilityTag` `Combat.Ability.BasicAttack` | 마지막 세그먼트 | `AbilityId` `BasicAttack` (Q4) |
| `Tags` `Class_Warrior|Pers_Aggressive` | `Split('|')` | `string[] Tags` |
| `bEnabled` `true/false` | `bool.Parse`(대소문자 무시) | `bool` |
- reshape도 순수 static 함수로 → 테스트 가능.

### §4.4 검증 (엄격 — 이 단계가 유일한 스키마 인지 지점)
`JsonUtility`가 런타임에 누락/오타 필드를 조용히 default로 채우는 함정을 **여기서 차단**(ADR 2026-09-14):
- 헤더 컬럼 == DTO 기대 컬럼 집합(누락/오타 컬럼 = 에러).
- 셀 타입 파싱 실패(예: `BaseHP`에 비수) = 에러(행·컬럼 지목).
- **Id 중복** 검출(테이블 내) = 에러. `ConstantTable`은 Key 중복.
- `ClassColorHex` 파싱 실패 = 에러. `Tags` 토큰 형식(비어있지 않은 세그먼트).
- 실패 시: `Debug.LogError`(테이블·행·사유) + 해당 테이블 **JSON 미기록**(부분 성공 방지) + 요약에 실패 집계. 다른 테이블은 계속 진행.
- **크로스 참조 검증은 경고 수준**(Q11 = 확정): `CharacterData.ClassId`가 `HeroClassTable`에 존재? `GachaBannerCharData.CharacterId`가 `CharacterTable`에 존재? — v1은 `Log.Warn`(변환 중단 아님), 변환 순서 의존/순환 문제 회피.

### §4.5 결정적 출력
- 행 순서 = CSV 순서 유지(정렬 안 함) → JSON git diff 안정. `JsonUtility.ToJson(pretty:true)`.

---

## §5 `BundledJsonProvider` (`Core`)

> `IGameDataProvider`(Data 계약) 실구현이지만 **배치는 `Core`**(§13 Q7). 이유: File IO + `Log`(Core) 사용 → `SaveService`와 동일 성격. `Data`는 `Core`를 참조 못 하므로(역방향 금지) `Log`를 쓰는 provider는 `Data`에 못 둔다. 인터페이스·DTO·`StubGameDataProvider`는 그대로 `Data`. `Core`는 이미 `Data` 참조 → 계약 구현 가능.

### §5.1 로드
```csharp
public sealed class BundledJsonProvider : IGameDataProvider {
  public bool IsLoaded { get; private set; }
  Dictionary<string, ConstantData> _constants;
  Dictionary<int, CharacterData> _characters; List<CharacterData> _characterList;
  Dictionary<string, HeroClassData> _heroClassByClassId;
  Dictionary<int, TacticActionData> _tacticActions;
  Dictionary<int, TacticConditionData> _tacticConditions;
  Dictionary<int, EnemyPresetData> _enemyPresetsById; List<EnemyPresetData> _enemyPresetList;
  // … 테이블별 딕셔너리/리스트

  public void LoadAll() {
    _constants   = LoadTable<ConstantTable>("ConstantTable").rows.ToDictionary(r => r.Key);
    var chars    = LoadTable<CharacterTable>("CharacterTable").rows;
    _characterList = chars; _characters = chars.ToDictionary(r => r.Id);
    _heroClassByClassId = LoadTable<HeroClassTable>("HeroClassTable").rows.ToDictionary(r => r.ClassId);
    // … 나머지 16종
    IsLoaded = true;
  }

  static T LoadTable<T>(string name) {
    string path = Path.Combine(Application.streamingAssetsPath, "GameData", name + ".json");
    return JsonUtility.FromJson<T>(File.ReadAllText(path));   // v1 desktop 동기(소용량 예외)
  }
}
```
- **동기 로드 정당화**: CLAUDE.md "sync load only for (a) tiny data" — 17개 소형 JSON(합 수십 KB). 부팅 1회. desktop 우선. Android 압축 APK는 `UnityWebRequest` 필요 → §13 Q6/§14 백로그.
- 로드 시 `Dictionary`/`List` 1회 빌드 → 조회는 O(1)(UE linear scan 대비 개선; v1 row 수 작지만 사전 빌드가 깔끔).
- 파일 누락/파싱 실패 시 `Log.Error` + 해당 테이블 빈 컬렉션(부팅은 계속, `IsLoaded`는 전체 성공 시만 true) — 방어. 정상 경로는 변환기가 보장.

### §5.2 `GetConstant<T>`
```csharp
public T GetConstant<T>(string key, T fallback) {
  if (_constants == null || !_constants.TryGetValue(key, out var row)) { Log.Warn($"Constant missing: {key}"); return fallback; }
  object v =
      typeof(T) == typeof(int)    ? (object)(int)row.IntValue :
      typeof(T) == typeof(long)   ? (object)row.IntValue :
      typeof(T) == typeof(float)  ? (object)row.FloatValue :
      typeof(T) == typeof(bool)   ? (object)(row.IntValue != 0) :   // 상수 bool은 IntValue 0/1 관례
      typeof(T) == typeof(string) ? (object)row.StringValue :
      null;
  if (v == null) { Log.Warn($"Constant type unsupported for {key}"); return fallback; }
  return (T)v;
}
```
- 지원 `T`: `int`/`long`/`float`/`bool`/`string`(1단계 §4.1 예고 계승). 값 컬럼 3개(Int/Float/String) 중 `T`에 맞는 것 선택. `bool`은 `IntValue!=0`.
- ⚠️ **분기는 `typeof(T)`로** — 초안의 `default(T) switch { … }`는 `T=string`에서 깨진다(`default(string)`=null → 타입 패턴 불일치 → 항상 fallback). 구현·리뷰에서 확정(2026-09-15).

### §5.3 리치 테이블 조회 — ⚠️ **2026-10-06 개정: 제네릭 조회로 대체 (S4-0, ADR 2026-10-06)**

**현행 API**(아래 "원안" 블록의 타입별 getter 16개는 삭제됨):
```csharp
// Data/TableRow.cs — DTO 마커 (명시적 인터페이스 속성, JsonUtility 직렬화·CSV/JSON 스키마 무영향)
interface ITableRow { }
interface IIntKeyedRow : ITableRow    { int RowKey { get; } }     // 대부분 Id / GachaBannerData = BannerId
interface IStringKeyedRow : ITableRow { string RowKey { get; } }  // HeroClassData·DefaultHeroRoleData = ClassId / ConstantData = Key

IReadOnlyList<T> GetRows<T>()        where T : class, ITableRow;        // 테이블 전체, 파일 순서(재정렬 없음 — 결정성 보존)
T                GetById<T>(int id)  where T : class, IIntKeyedRow;     // 미스 → Log.Warn + null
T                GetByKey<T>(string key) where T : class, IStringKeyedRow; // 미스/null/빈 → Log.Warn + null (대소문자 구분 유지)
// 유지되는 특수 조회: GetConstant<T>(key, fallback) / GetDefaultTactics(classId)(다행) / GetMatchReward(mode, outcome)(복합키) / GetGachaBannerChars(bannerId)(다행)
```
- 키 타입이 행 타입에 묶여 **컴파일 타임 검사**: `GetById<HeroClassData>(1)`·`GetRows<HeroInfo>()`는 컴파일 에러. 새 테이블/목록이 필요해도 인터페이스 불변(구현체 `Register` 1줄).
- `BundledJsonProvider` = 타입 키 레지스트리(행 리스트 + 키 인덱스, 로드 시 1회). 미등록 타입 `GetRows` → 타입당 1회 Warn + 빈 리스트. **중복/빈 키는 비치명**: 첫 행 유지 + `Log.Error` + `IsLoaded=false`(변환기가 `Id` 외 보조 키(ClassId/BannerId)는 중복 검사 안 함 → 부팅이 예외로 죽지 않게). `TeamInstructionTable`은 기존대로 graceful(Warn만).
- 테스트: 공용 `FakeGameData`(`Add<T>(rows)`/`SetConstant`) + 레지스트리 완전성(Data 어셈블리의 모든 `ITableRow` 구현체가 등록됐는지 리플렉션 검사).

**원안 (2026-09-15, 참조용 — S4-0에서 대체)** — 1단계에서 주석 예고만 한 것들을 정식 선언·구현:
```csharp
CharacterData                GetCharacter(int id);
IReadOnlyList<CharacterData> Characters { get; }
HeroClassData                GetHeroClass(string classId);
TacticActionData             GetTacticAction(int id);
TacticConditionData          GetTacticCondition(int id);
DefaultTacticData[]          GetDefaultTactics(string classId);   // 클래스별 슬롯 다행
DefaultHeroRoleData          GetDefaultHeroRole(string classId);
EnemyPresetData              GetEnemyPreset(int presetId);         // Id로 조회 (Q10 = 에디터 선택)
IReadOnlyList<EnemyPresetData> EnemyPresets { get; }              // 선택 드롭다운/디버그용 목록
MatchRewardData              GetMatchReward(string pvpMode, string outcome);
IReadOnlyList<SeasonRewardData> SeasonRewards { get; }
GachaBannerData              GetGachaBanner(int bannerId);
IReadOnlyList<GachaBannerCharData> GetGachaBannerChars(int bannerId);
IReadOnlyList<RecruitPoolData>     RecruitPool { get; }
IReadOnlyList<RecruitTagData>      RecruitTags { get; }
IReadOnlyList<RecruitTimeData>     RecruitTimes { get; }
IReadOnlyList<PersonalityAlleleData> PersonalityAlleles { get; }
IReadOnlyList<SkillBasicAlleleData>  SkillBasicAlleles { get; }
```
- 미존재 id/키 → `Log.Warn` + `null`(리스트는 빈). 소비자가 방어.
- `GetEnemyPreset(presetId)` = `_enemyPresetsById[presetId]`(단순 Id 조회). **어떤 프리셋을 쓸지의 선택은 provider가 아니라 매치 셋업 호출자(§5) 몫** — v1은 에디터/디버그에서 선택 가능, v2는 EnemyPresetTable 자체가 실 상대 유저 디펜더 셋업으로 대체(Q10).
- **선언 위치**: 리치 getter 전부 `IGameDataProvider`에 선언 → `StubGameDataProvider`도 스텁 구현 필요(null/빈 반환). Stub 유지 이유: 테스트·데이터 없는 조기 실행 fallback.

---

## §6 `GameData` 파사드 — ❌ 미채택 (Q5 확정 2026-09-15)

migration §7이 "`GameData` 파사드"를 산출물로 명시했으나, **짓지 않기로 확정**. 소비 코드는 `GameServices.Data`(=`IGameDataProvider`)를 직접 사용한다.
- **근거(반 채택)**: `GameServices.Data`가 이미 인터페이스를 노출하므로 별도 정적 파사드는 **중복**. 또 파사드가 정적이면 "전투 시뮬은 로케이터 미접촉" 규약과 혼동될 여지가 생김. migration의 "파사드"는 `GameServices.Data`가 그 역할을 충족한다고 해석.
- **호출 규약(확정)**:
  - Meta/UI/오케스트레이션 → `GameServices.Data.GetXxx(...)` 직접.
  - 전투 시뮬 → `IGameDataProvider`를 **파라미터 주입**(로케이터 미접촉, 1단계 규약).
- v2에 만약 편의 단축이 필요해지면 그때 얇은 파사드를 재검토(§14는 아님 — 필요 시 별건).

---

## §7 이벤트 인벤토리 (Spec Writing Checklist §2)
- **정적 데이터는 불변 로드-원스** — 상태 변화 이벤트 없음. `IsLoaded` 폴링 프로퍼티 하나(부팅이 첫 씬 Awake 전 완료 → 씬 코드는 항상 true 관측, 1단계와 동일).
- 변환기는 에디터 액션(이벤트 아님). 런타임 재로드 없음(v1). 핫 리로드(변환 후 재생성 JSON 즉시 반영)는 에디터 재진입으로 충분.
- ⚠️ **부팅↔데이터 결합 (1단계 테스트에 영향, 리뷰 2026-09-15)**: `GameBootstrap.InitializeServices()`가 이제 `BundledJsonProvider.LoadAll()`을 호출 → **부팅이 `StreamingAssets/GameData/*.json` 존재에 의존**한다. JSON이 없으면(변환기 미실행) `LoadAll`이 테이블별 `Log.Error`를 찍고, Unity 테스트 프레임워크는 예기치 않은 `LogError`에 자동 실패하므로 **1단계 `GameBootstrapTests`가 "변환 전"에 실행되면 실패**한다. 정상 순서(§10: 변환 → 테스트)를 지키면 통과. → 결합 처리 방식은 §13 Q12(문서화된 선행조건 vs 픽스처 시드 vs 프로바이더 주입 seam) 결정 대상.

---

## §8 시스템 간 통신 패턴 (Spec Writing Checklist §3)

| 통신 | 메커니즘 | 비고 |
|---|---|---|
| 디자이너 CSV → 런타임 JSON | Editor 변환기(파일 기록) | 수동 메뉴, 생성물 커밋 |
| 코드 → 정적 데이터 | `GameServices.Data`(=`IGameDataProvider`) 직접 (파사드 미채택, Q5) | v1 Bundled → v2 Server 구현 교체(계약 불변) |
| **전투 시뮬 → 데이터** | **파라미터 주입**(로케이터 미접촉) | 1단계 결정성 방어선 계승 |
| 변환기 → DTO | 파일명→DTO 매핑 테이블 | 신규 테이블 추가 = 매핑 1줄 + DTO 1개 |

- **v2 교체점**: `BundledJsonProvider`(StreamingAssets) ↔ `ServerJsonProvider`(HTTP)는 `IGameDataProvider` 뒤에서 스왑. 부트스트랩 1줄. 소비 코드 불변.

---

## §9 멘탈 시뮬레이션 (Spec Writing Checklist §4)

**A — 디자이너가 상수 변경** `Deck_MaxPresets` 3→4
1. `ConstantTable.csv` 편집 → 메뉴 Convert → `ConstantTable.json` 재생성 → git diff 1줄. ✔
2. Play → `GameServices.Data.GetConstant("Deck_MaxPresets", 3)` = 4. ✔

**B — 미존재 상수 조회** `GetConstant("Nope", 7)`
1. 딕셔너리 miss → `Log.Warn` + fallback 7. 크래시 없음. ✔

**C — 오타 CSV** `BaseHP` 셀에 `abc`
1. 변환기 파싱 실패 → `Debug.LogError`(CharacterTable, row 1, BaseHP) → 그 테이블 JSON 미기록. 디자이너 즉시 인지. 런타임은 오염된 데이터 안 받음. ✔ (JsonUtility의 조용한 default 함정을 변환기가 선제 차단)

**D — 리치 조회** `GetHeroClass("Archer")`
1. 로드 시 빌드된 `_heroClassByClassId["Archer"]` → BaseAttackRange 700. ✔
2. "색은?" → `ClassColorHex="#33994..."` 문자열, UI 층에서 Color 파싱(DTO는 engine-agnostic). ✔

**E — Android 빌드(미래)** — `File.ReadAllText(streamingAssetsPath)`가 압축 APK에서 실패 → §13 Q6: v1 desktop 범위 밖, v2 `UnityWebRequest`/Addressables. "wait, 지금 깨지나?" → v1 타깃 Windows이므로 현 스코프 OK, 백로그 명시. ✔

> 갭 점검: 저작→로드→조회→오류 처리 경로 메꿔짐. 유일 미해결 = 모바일 로드(의도적 v2 이연).

---

## §10 구현 순서 (권장)

1. **DTO 17종 + 래퍼 타입**(`Data`) — engine-agnostic POCO.
2. **`IGameDataProvider` 확장** — 리치 getter 선언(+ `StubGameDataProvider` 스텁 구현 갱신).
3. **Editor 변환기** — quote CSV 파서(순수 static) → reshape(순수 static) → 검증 → 기록. *[asmdef 참조 변경 시 사용자 승인]*
4. **변환 실행** — 메뉴 1회 → `StreamingAssets/GameData/*.json` 17개 생성. 눈으로 JSON 확인.
5. **`BundledJsonProvider`**(`Data`) — LoadAll + GetConstant + 리치 getter.
6. **부트스트랩 교체** — `new StubGameDataProvider()` → `new BundledJsonProvider(); .LoadAll()`.
7. **EditMode 테스트**(§11).
8. 컴파일(에디터 자동) → EditMode CLI → Play Mode 스모크(부팅 로그 + `IsLoaded=true` + 샘플 상수 1건 로그).

---

## §11 단위 테스트 계획 (EditMode)

> 변환기 파서/reshape는 순수 static → `Tests.EditMode`가 `FantasyManager.Editor` 참조(둘 다 Editor 플랫폼). `BundledJsonProvider`는 임시 JSON 주입 또는 실 StreamingAssets 로드로 검증.

| 테스트 | 대상 | 핵심 assert |
|---|---|---|
| `Csv_Quotes_CommaInsideField` | §4.2 | `"(R=0.8,G=0.1)"` 1필드로 파싱 |
| `Csv_SkipsCommentAndBlank` | §4.2 | `#`·빈줄 무시 |
| `Reshape_LinearColorToHex` | §4.3 | `(R=0.8,G=0.15,B=0.15,A=1)`→`#CC2626FF` |
| `Reshape_StripAbilityTag` | §4.3 | `Combat.Ability.BasicAttack`→`BasicAttack` |
| `Reshape_TagsSplit` | §4.3 | `A|B`→`["A","B"]` |
| `Validate_DuplicateId_Fails` | §4.4 | 중복 Id 검출 |
| `Validate_MissingColumn_Fails` | §4.4 | 헤더 누락 검출 |
| `Provider_GetConstant_Types` | §5.2 | int/long/float/bool/string 각 반환 |
| `Provider_GetConstant_Missing` | §5.2 | 미존재→fallback+warn |
| `Provider_GetHeroClass_Lookup` | §5.3 | "Archer"→AttackRange 700 |
| `Provider_GetCharacter_Missing` | §5.3 | 미존재 id→null |
| `Provider_EnemyPreset_SeedIndex` | §5.3 | seed→안정 index |
| `Json_Wrapper_RoundTrip` | §2 | `{rows:[…]}` FromJson→ToJson 보존 |

---

## §12 라이프사이클/asmdef 영향

- **신규 파일**: `Data/`에 DTO 17종 + 래퍼; `Core/`에 `BundledJsonProvider`(Log 사용, Q7); `Editor/`에 변환기 + 파서. (`GameData` 파사드는 Q5=미채택 → 신규 없음.)
- **asmdef 변경(사용자 승인 대상)**:
  - `Tests.EditMode.asmdef` → `FantasyManager.Editor` 참조 추가(변환기 테스트). Editor 플랫폼 한정이라 양립.
  - 그 외 asmdef 참조 **변경 없음**(`Data`는 여전히 의존 0, `Editor`는 이미 `Data`+`Core` 참조).
- **신규 폴더**: `Assets/StreamingAssets/GameData/`(생성 JSON). `StreamingAssets`는 신규(1단계엔 없었음) — 빌드 시 그대로 패키징.
- CLAUDE.md 리마인더: 새 asmdef 참조 = 승인 / `StreamingAssets`는 빌드 포함(플레이어 빌드 시 자동, 별도 Build Settings 등록 불요).

---

## §13 Open Questions (Spec Writing Checklist §5)

- **Q1 (SpawnClass 변환)** — ✅ **확정 (2026-09-15): 리프 프리팹 키.** UE BP 경로 → `SpawnClassKey`에 리프 정규화(`Dragon`)만 저장. 실제 프리팹/Addressables 해석은 §5 매치 단계.
- **Q2 (ClassColor 표현)** — ✅ **확정 (2026-09-15): hex 문자열 `#RRGGBBAA`.** engine-agnostic·간결. UI 층에서 Color 파싱.
- **Q3 (ClassIcon 키)** — ✅ **확정 (2026-09-15): 리프 키 `class-warrior`.** 스프라이트 해석은 §8 UI 단계.
- **Q4 (AbilityTag→AbilityId)** — ✅ **확정 (2026-09-15): 마지막 세그먼트 `BasicAttack`.** 순수 C# 전투라 GameplayTag 폐기, 문자열 id로. §4단계 전투 코어가 이 id를 어빌리티에 매핑.
- **Q5 (GameData 파사드)** — ✅ **확정 (2026-09-15): 미채택.** `GameServices.Data`(=`IGameDataProvider`)를 직접 사용. 파사드는 중복이라 짓지 않음 — migration §7의 "GameData 파사드" 산출물은 `GameServices.Data`가 충족한다고 해석. → §6 미구현(근거만 보존).
- **Q6 (모바일 StreamingAssets)** — ✅ **확정 (2026-09-15): v1 동기 로드 유지(desktop).** Android 압축 APK는 `UnityWebRequest` 또는 Addressables/Resources 이전 필요 → **v2 백로그**(§14).
- **Q7 (BundledJsonProvider 위치)** — ✅ **확정 (2026-09-15): `Core`.** (당초 권장 `Data`를 구현 분석 중 정정.) provider가 `Log`(Core)·File IO를 쓰므로 `Data`(Core 참조 불가·역방향 금지)에 둘 수 없음 → `SaveService`와 동일하게 `Core`. 인터페이스·DTO·`StubGameDataProvider`는 `Data` 유지. `Core→Data` 단방향 참조로 계약 구현.
- **Q8 (좌표/파라미터 타입)** — ✅ **확정 (2026-09-15): 좌표 `float` / `ConditionParam` `int` / `ConstantData.IntValue` `long`.**
- **Q9 (생성 JSON 커밋)** — ✅ **확정 (2026-09-15): CSV·JSON 둘 다 커밋.** JSON = v1 런타임 원천(CLAUDE.md StreamingAssets).
- **Q10 (EnemyPreset 선택 방식)** — ✅ **확정 (2026-09-15): 에디터 선택 + Id 조회.** provider는 `GetEnemyPreset(int presetId)`(Id 조회) + `EnemyPresets` 목록만 노출하고, **어느 프리셋을 적으로 쓸지는 매치 셋업 호출자(§5)가 결정** — v1은 에디터/디버그에서 선택. seed→index 자동 매핑은 **폐기**(실게임 무의미: v2 async PvP는 실제 상대 유저의 디펜더 셋업을 상대로 쓰며, EnemyPresetTable 전체가 그 v1 플레이스홀더). → **후속**: §5 매치 단계에서 개발용 프리셋 선택 필드(직렬화/디버그) 제공.
- **Q11 (크로스참조 검증 수준)** — ⚠️ **SUPERSEDED (2026-11-27)** by `data-validator.md`: Error 하나면 JSON 전체 미기록. 아래는 당시 기록. — ✅ **확정 (2026-09-15): 경고 수준.** 테이블 간 참조(예: `CharacterTable.ClassId`→`HeroClassTable`, `GachaBannerCharTable.CharacterId`→`CharacterTable`) 깨짐은 `Log.Warn`만(변환 중단·JSON 차단 아님). 테이블 **내부** 검증(타입/Id 중복/컬럼 누락)은 여전히 하드 에러. 근거: 크로스참조를 에러로 하면 변환에 테이블 의존 순서가 생기고 편집 중 일시적 깨짐이 전체 파이프라인을 막음(§4.4).
- **Q12 (`GameBootstrapTests`의 데이터 결합)** — ✅ **확정 (2026-09-15): (a) 문서화된 선행조건 + 변환 실행으로 해소.** 이 결합은 **에디터 테스트 전용 이슈이며 실게임 동작과 무관**(실런타임엔 JSON이 커밋돼 있어 `IsLoaded=true`; JSON 부재 시 `Log.Error`는 올바른 데이터-패키징 오류 신호). 변환기를 돌려 JSON을 생성하면 즉시 해소 — 실제로 batchmode 변환 후 **EditMode 23/23 통과(`GameBootstrapTests` 포함)** 확인. 선택지 (b) `LogAssert.Expect` / (c) `InitializeServices(IGameDataProvider inject=null)` 주입 seam은 **CI 견고성이 필요해질 때의 선택적 후속**(현재 미적용). 근거: v1 로컬 워크플로는 §10 순서(변환→테스트)로 충분.

---

## §14 v2+ 확장 백로그

- **`ServerJsonProvider`** — 백엔드 HTTP에서 동일 스키마 JSON 수신. `IGameDataProvider` 뒤 스왑. 이때 다형/다양 스키마면 **Newtonsoft 국한 도입**(ADR 2026-09-14) + `manifest.json` 명시.
- **모바일 비동기 로드** — Android `StreamingAssets`(압축 APK) → `UnityWebRequest` 또는 데이터 Addressables/Resources 이전. 부팅 async 흐름(로딩 바).
- **프리팹/스프라이트 해석** — `SpawnClassKey`/`ClassIconKey` → Addressables `AssetReference` 매핑(§5/§8 단계에서 키→자산, 대규모화 시 Addressables).
- **자동 변환 훅** — `AssetPostprocessor`로 csv 저장 시 JSON 자동 재생성(수동 메뉴 대체). CI/pre-commit 검증(스키마 드리프트 방지).
- **다국어(v3+)** — archive §9.12 Hybrid(csv source + 런타임 culture swap). DisplayName류를 locale 테이블로.
- **리치 getter 캐싱/인덱스** — row 수 100+ 시 추가 인덱스. v1은 O(1) 딕셔너리로 충분.
- **핫 리로드** — 에디터 재진입 없이 런타임 JSON 재로드(개발 편의).

---

> **후속 문서 정정(opportunistic)**: migration §7("11종")·archive §9("11개")를 실제 **17종**으로. 해당 파일 다음 수정 시 반영(지금 강제 아님, ADR 2026-09-14에 기록).
