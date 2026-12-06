# 9단계 획득 시스템 (가챠 / 영입 / 브리딩 슬롯 + 재화) — Unity 구현 명세

> **단계**: migration §7 9단계 "획득" (ADR 2026-09-30 — 획득 UI·재화 바 포함). **릴리스**: MVP(v1).
> **design 원천**: `docs/design/02-systems/hero-acquisition.md`(가챠·영입) · `docs/design/02-systems/genetics.md` §8(자원·쿨다운, **에센스 다종 개정 2026-10-12**) · `docs/design/02-systems/meta-cycle.md`(재화 HUD·브리딩) · 목업 `docs/design/mockups/ui-mockup-v1.html` 05/05b/06/07/07b/10.
> **UE 원천(대조 완료 §1)**: `docs/specs/hero-acquisition.md`(가챠·영입) · `docs/specs/meta-cycle.md` §6(재화 바)·§15(브리딩 UI) · `docs/specs/_archive/genetics-§1-§5-implemented.md` §5(RequestBreed/ClaimChild).
> **선행 Unity 자산(재사용)**: `HeroFactory.CreateFirstGen`(3단계) · `BreedingService.BreedChild`(7단계, 순수) · `HeroInfo.StartBreedCooldown/IsBreedReady/CanBecomeParent` · UITK `ScreenStack`/`ScreenController`/`ModalLayer`/`UiScreenCatalog`(8단계) · `CollectionScreen`/`HeroDetailScreen`(8단계 S3) · 획득 CSV 5종 + DTO(2단계).
> 작성: 2026-10-12. 상태: **검토 완료 — A1 진행 중**.

---

## 0. 범위 (Scope)

### ✅ 포함
1. **재화(지갑)** — Gold / Gem / Ticket / **Essence(다종, 데이터 정의)**. `IPlayerWallet` + 변경 이벤트 + 세이브 섹션 + 신규/기존 세이브 초기 지급.
2. **공용 기반** — `IClock`(시간 주입) · `MetaRng`(Meta 소유 결정성 RNG) · 정수 가중 추첨 · **공용 시간 슬롯**(`TimedSlotData` + `SlotTimer`) · 스킵 비용 공식 통일.
3. **가챠** — 배너 데이터 기반 목록 · 캐릭터 직접 확률 1/10뽑 · 천장 60(SSR)/120(rate-up) · 10연 SR+ 보장 · 공용 티켓.
4. **영입** — 태그(클래스+성격) 편향 단일 추첨 → 등급 편향 대기 시간 → 슬롯 3개 · Gold 시작 · 보석 스킵(즉시 완료+수령).
5. **브리딩 슬롯** — `BreedChild` 오케스트레이션(자원·쿨다운·슬롯·저장) · 세대별 시간 합산 · 보석 스킵(즉시 완료+수령).
6. **UI** — 재화 바(공용 컴포넌트, 로비 상단 + 획득 화면) · 가챠 화면 · 획득 결과(가챠/영입 공용) · 영입 화면 · 브리딩 화면 · 컬렉션 **부모 선택 모드** · 영웅 상세 **교배 결과 배너**. 로비 가챠/영입/브리딩 버튼 활성화.
7. **데이터 정리** — 등급 단일 출처 = `CharacterTable.Grade`(풀 테이블 Grade 열 제거) · `EssenceTypeTable` 신설 · ConstantTable 키 추가.
8. **디버그 하니스** — `DebugAcquisition`(Editor 전용: 재화 지급 · 시계 앞당기기 · 천장 출력/리셋).

### ❌ 범위 밖 (→ §19 백로그)
- 보석 현금 구매 / 한정 배너 전용 티켓 / 다중 배너 **데이터**(파이프라인은 N개 대응) / 배너 기간
- 중복 → 돌파 → 돌파 재화(v1 중복 = 그냥 컬렉션 추가 + NEW 없음)
- 교배 미리보기(예상 등급·세대·확률) / 상속 출처 색 / 진행 중 슬롯 결과 미리보기
- 서버 시간·시계 조작 방지 / 결과 시드 로그(서버 재시뮬)
- 매치 보상으로 재화 지급 → **10단계**
- `DebugStarterTeam` 제거 → 유지(매치 테스트용, ⏸ §18)

---

## 1. UE 확정 결정 대조표 (CLAUDE.md "Design cross-check before UI specs")

> 사용자 확인 2026-10-12. ✅ = 유지 / 🔄 = 변경(사용자 OK) / ❗ = 이 spec 검토에서 확인 필요(§18).

| # | UE 확정 결정 | 판정 | 이 spec |
|---|---|---|---|
| 1 | 가챠 = 캐릭터 직접 확률 1단 추첨(2단계 폐기), 1/10뽑, 공용 티켓만 | ✅ | §6.2 |
| 2 | 천장 60 SSR / 120 rate-up, 카운터 배너 공유, 동시 도달 시 120 우선, 대상 행 없으면 SSR 폴백 | ✅ + 폴백 시 보장 소모(카운터 리셋) + 매번 Error 로그 + 데이터 검증기(사용자 2026-10-13) | §6.3·§6.4 |
| 3 | 10연 SR+ 보장(마지막 1회 보정) + 보정 시 천장 카운터 재계산 | 🔄 **동치 단순화**: 10번째 뽑기를 처음부터 SR+ 행으로 제한해 추첨(분포 수학적 동일 — §6.3 증명) → 카운터 되돌리기 불필요 | §6.3 |
| 4 | 배너 = 데이터 기반 목록(N개 대응, v1 데이터 1개) | ✅ | §6.1·§10.3 |
| 5 | 영입 = 태그 편향 단일 추첨 → 등급 편향 랜덤 시간 → **결과는 시작 시점 확정**, 슬롯 3, Gold 시작 | ✅ | §7 |
| 6 | 중복 v1 = 그냥 컬렉션 추가, 결과에 NEW 표시 | ✅ | §5.6 |
| 7 | 1세대 생성 공용화 | ✅ 기존 `HeroFactory.CreateFirstGen` | — |
| 8 | 재화 = Gold/Gem/Ticket/Essence, 변경 이벤트, 모든 경로 Add/Spend 경유 | ✅ `IPlayerWallet`(Meta 구현) | §4 |
| 9 | Essence = 타입별 맵(v1 General) | 🔄 **다종 + 데이터 정의**(`EssenceTypeTable`) — design 개정(ADR 2026-10-12) | §3.3·§4 |
| 10 | 재화 바 = 화면별 표시 재화 지정, 컨테이너(아이콘+숫자) 단위 표시/숨김 | ✅ UITK `CurrencyBar` + 로비 상단 칩 | §10.1 |
| 11 | 영입 슬롯 / 브리딩 슬롯 각각 "미러" 구현 | 🔄 **공용 `TimedSlotData` + `SlotTimer`** + 공용 행 템플릿 | §5.4·§10.6 |
| 12 | SpeedUp: 영입 = 고정 젬 full skip + 자동 수령 / 브리딩 = 남은시간×시간당 젬 → 완료 → Claim | 🔄 **통일(사용자 2A)**: 둘 다 `ceil(남은 시간[h]) × 시간당 젬` → 즉시 완료 **+ 바로 수령** | §5.5 |
| 13 | 등급 = 풀 테이블 Grade 열(메타) | 🔄 **단일 출처 = `CharacterTable.Grade`(사용자 3A)** — 풀 테이블 Grade 열 제거 | §3.1 |
| 14 | 가챠 풀 ∩ 영입 풀 = ∅ | 🔄 v1 데이터는 5명이 양쪽에 → **겹침 허용 + TODO**, 코드 강제 없음 | §3.1 |
| 15 | RNG = `FRandomStream`(시간 시드) | 🔄 Meta 소유 `MetaRng` + 시드 공급자 주입 + `IClock` 주입(테스트 결정성) | §5.1~§5.3 |
| 16 | 부모 선택 = 컬렉션 셀렉터 모드, 불가 영웅 회색+사유("최종 세대" > "쿨다운 중"), 다른 부모 제외, 시작 시 선택 초기화, 시작 직전 재검증 | ✅ | §10.7 |
| 17 | 교배 결과 = 영웅 상세 상속 + "새로운 후계자 탄생!" 헤더 + 부모 표시(가챠 카드 폐기) | 🔄 **A4 개정(사용자 2026-10-13)**: 가계도가 더 드러나야 함 → 전용 `BreedingResultScreen`(목업 07b 좌우 2단 + 큰 "부모 → 자식" 가계도 + 상속 강조) | §10.8 |
| 18 | 진행 중 슬롯 = 결과 비노출(서프라이즈), 0.5s 폴링 갱신 | ✅ (목업 06 "예상 SR+·G3"은 v2 미리보기로 이관) | §10.6 |
| 19 | 교배 쿨다운 8h 코드 하드코딩 | 🔄 `Breeding_Cooldown_Seconds` CSV 키 | §3.4 |
| 20 | 치트 = CheatManager 콘솔 | 🔄 `DebugAcquisition`(ContextMenu) + **시계 오프셋**(타이머 대기 없이 검증) | §11 |
| 21 | 로비 진입점 = 기존 stub 버튼 재사용 | ✅ 8단계 비활성 버튼 3개 활성화 | §10.2 |
| 22 | 영입 시작 = 슬롯별 Start 버튼(UE) / 목업 10 = 화면 하단 단일 "모집 시작" | 🔄 **목업 채택(사용자 Q1)** → **개정(A3 스모크 2026-10-13)**: 좌우 2단 + 슬롯 선택(A3.1) → **재개정(A3.1 스모크, A3.2)**: 목업 06 틀 슬롯 카드 3장 + 빈 슬롯 클릭 시 모집 팝업(브리딩 동일 예정) | §10.5·§10.6·§10.7 |

---

## 2. 아키텍처 & 어셈블리

### 2.1 코드 배치

| 레이어 | 신규/변경 | 내용 |
|---|---|---|
| **Data** | 신규 | `HeroGrade`(enum + 파서) · `CurrencyType`/`CurrencyId`/`CurrencyCost` · `IPlayerWallet` · `IGachaService`/`IRecruitService`/`IBreedingSlots` + 결과/뷰 타입 · `AcquisitionFailReason` · 세이브 섹션 DTO(`WalletSaveData`/`GachaSaveData`/`TimedSlotData`/`RecruitSlotData`/`BreedingSlotData`) · `EssenceTypeData` |
| **Data** | 변경 | `SaveData` += 섹션 4개 · `GachaBannerCharData`/`RecruitPoolData` −`Grade` · `CharacterData.Grade` 주석 갱신 |
| **Core** | 신규 | `IClock` + `SystemClock` + `OffsetClock`(디버그 오프셋) |
| **Core** | 변경 | `GameServices` += `Clock`/`Wallet`/`Gacha`/`Recruit`/`Breeding` |
| **Meta** | 신규 | `PlayerWallet` · `MetaRng` · `WeightedPick` · `SlotTimer` · `GachaService` · `RecruitService` · `BreedingSlotService` · `AcquisitionTuning`(ConstantTable 해석) |
| **App** | 변경/신규 | `GameBootstrap` 배선 · `Debug/DebugAcquisition`(#if UNITY_EDITOR) |
| **UI** | 신규 | `CurrencyBar` · `GachaScreen` · `AcquireResultScreen` · `RecruitScreen` · `BreedingScreen` · `TimedSlotRowView` · `AcquisitionText`(실패 사유 → 한국어) |
| **UI** | 변경 | `LobbyScreen`/`LobbyEntry`(버튼·재화 칩·화면 열기) · `CollectionScreen`(부모 선택 모드) · `HeroDetailScreen`(배너 옵션) · `UiScreenCatalog`(+5 슬롯) |
| **Editor** | 변경 | `CsvToJsonImporter`(EssenceTypeTable, Grade 열 제거) · `CsvTableValidator`(등급 정합 검증) |

- **Meta = 서버 권한 로직**(ADR 2026-09-11 3계층): UnityEngine 비의존 순수 .NET, 로케이터 미접근(의존은 전부 ctor 주입). v2에서 백엔드로 이전 가능한 형태.
- **UI는 시계를 모른다** — 남은 시간·스킵 비용·부모 자격은 전부 서비스 조회 API가 주입된 `IClock`으로 계산해 돌려준다.

### 2.2 asmdef 참조 변경 ⚠️ 승인 필요
- `FantasyManager.Meta` += `FantasyManager.Hero`(HeroFactory) · `FantasyManager.Genetics`(BreedChild). 순환 없음: Hero/Genetics는 Data+Core만 참조.
- `FantasyManager.Meta` `AssemblyInfo.cs` 신설 — `InternalsVisibleTo("FantasyManager.Tests.EditMode")`(테스트 주입 ctor) + **`InternalsVisibleTo("FantasyManager.App")`**(A2 — `DebugAcquisition`의 천장 리셋 `GachaService.ResetPity()` 전용. 공개 인터페이스는 조회·뽑기만 유지).
- UI asmdef는 이미 Meta·Genetics 참조 — 변경 없음. App은 Meta 참조 — 변경 없음.

### 2.3 파일 레이아웃 (UXML/USS — 내가 작성)
```
Assets/_Project/UI/Screens/
  Gacha.uxml  AcquireResult.uxml  Recruit.uxml  Breeding.uxml
Assets/_Project/UI/Components/
  TimedSlotRow.uxml          (영입·브리딩 공용 슬롯 행)
Assets/_Project/UI/Theme/Components.uss   += currency-chip / gacha / recruit / breeding / slot-row / new-badge / pick-disabled
Assets/_Project/UI/Theme/Theme.uss        += --color-currency-gold/gem/ticket/essence (style-guide §3.4)
```
> UXML 주석에 `--` 금지(CLAUDE.md) — `UxmlTemplateTests`가 신규 템플릿도 자동 검사하도록 목록 갱신.

---

## 3. 데이터 (CSV · DTO)

### 3.1 등급 단일 출처 = `CharacterTable.Grade` (사용자 3A)
- **`HeroGrade` enum**(Data, `HeroGrade.cs`): `N = 0, R = 1, SR = 2, SSR = 3` + `HeroGrades.TryParse(string, out HeroGrade)`(대소문자 무시) / `HeroGrades.Of(CharacterData)`(파싱 실패 → `N` + Warn 1회).
- **`CharacterTable.Grade` 실제 값 기입** (잠정 — 배너 표기 이관, `TODO` 영웅 기획):

  | Id | 캐릭터 | Grade |
  |---|---|---|
  | 1 | 오크 전사 그라르 | SSR |
  | 2 | 엘프 궁수 리나 | SR |
  | 3 | 인간 마법사 칼 | SR |
  | 4 | 그림자 단검 시인 | R |
  | 5 | 빛의 사제 엘렌 | R |

- **`GachaBannerCharTable` / `RecruitPoolTable` 에서 `Grade` 열 제거**(CSV + DTO 필드 + 임포터). 등급이 필요한 모든 곳(천장·보장·영입 시간 버킷·결과 표시·컬렉션 필터)은 `HeroGrades.Of(CharacterData)` 하나만 본다.
- **`RecruitPoolTable.Weight` 재조정**(등급 변경에 맞춘 잠정값, `TODO` 밸런스): 1:5 / 2:15 / 3:15 / 4:30 / 5:30.
- **검증**(`CsvTableValidator`, Editor 임포트 시): 배너 `RateUpCharacterId`의 캐릭터 등급 = SSR 아니면 Warn · 배너별 `Probability` 합 ≠ 100(±0.01) Warn · 풀/배너가 참조하는 `CharacterId`가 CharacterTable에 없으면 Error. 런타임 서비스도 같은 조건을 방어(§6.3 폴백).
- 가챠 풀 ∩ 영입 풀 = ∅(design §5)은 **v1 미강제**(5명뿐) — `TODO` 영웅 풀 확장 시 검증 추가(§19).

### 3.2 기존 획득 CSV (구조 유지)
`GachaBannerTable`(BannerId · DisplayName · RateUpCharacterId) · `GachaBannerCharTable`(BannerId · CharacterId · Probability %) · `RecruitPoolTable`(CharacterId · Weight · Tags `|`) · `RecruitTagTable`(TagId · TagToken · DisplayName · Category) · `RecruitTimeTable`(Grade · DurationSeconds · Weight).

### 3.3 `EssenceTypeTable.csv` (신설 — 에센스 다종, ADR 2026-10-12)
```
---,Key,DisplayName
1,General,혈통 에센스
```
- DTO `EssenceTypeData : IStringKeyedRow`(RowKey = `Key`) — `GetByKey<EssenceTypeData>("General")` / `GetRows<EssenceTypeData>()`. 프로바이더 레지스트리 + 임포터 등록(레지스트리 완전성 테스트가 누락을 잡음).
- 종류 추가 = **이 CSV에 행 추가만**(코드 변경 0). 색은 v1 공통 Essence 색(style-guide §3.4) — 종류별 색/아이콘은 §19.

### 3.4 ConstantTable

| 키 | 값 | 상태 |
|---|---|---|
| `Player_Initial_Gold` / `_Gem` / `_Ticket` | 1000000 / 100000 / 1000 | 2026-12-06 포트폴리오 체험용으로 상향 (이전 10000 / 0 / 10) — 젬은 교배·영입 대기 가속용 |
| `Player_Initial_Essence` | 1000 | 2026-12-06 상향 (이전 30) — **`General`에만** 지급 |
| `Gacha_Pity_SSR_Count` / `_RateUp_Count` | 60 / 120 | 기존 |
| `Gacha_TenPull_MinGrade` | 2 (= SR) | 기존 — `HeroGrade` 정수 |
| `Gacha_Ticket_Cost_Single` / `_Ten` | 1 / 10 | 기존 |
| `Recruit_Slot_Count` | 3 | 기존 |
| `Recruit_Gold_Cost` | 500 | 기존 |
| `Recruit_TagBias_Multiplier` | 3.0 | 기존 |
| **`Recruit_Max_Tags`** | **3** | 신규(목업 10 "최대 3", `TODO` 밸런스) |
| **`Recruit_SpeedUp_Gem_Per_Hour`** | **10** | 신규(`TODO` 경제) |
| `Breeding_Gold_Cost` / `_Essence_Cost` | 1000 / 3 | 기존 |
| `Breeding_Essence_Type` | `General`(StringValue) | 기존 — `EssenceTypeTable.Key` 참조 |
| `Breeding_Time_1G/2G/3G_Seconds` | 3600 / 7200 / 14400 | 기존 — **부모 2명 시간 합산**(UE §5.14) |
| `Breeding_Slot_Count` | 3 | 기존 |
| `Breeding_SpeedUp_Gem_Per_Hour` | 10 | 기존 |
| **`Breeding_Cooldown_Seconds`** | **28800** | 신규(UE 8h 하드코딩 이관) |

- 전부 `AcquisitionTuning`(Meta, `GeneticsTuning` 패턴)이 서비스 생성 시 1회 해석. 테스트는 raw 값 주입 ctor(internal).

---

## 4. 지갑 — `IPlayerWallet` (Data) / `PlayerWallet` (Meta)

### 4.1 식별자
```csharp
public enum CurrencyType { Gold, Gem, Ticket, Essence }

public readonly struct CurrencyId : IEquatable<CurrencyId>
{
    public readonly CurrencyType Type;
    public readonly string EssenceKey;          // Type==Essence일 때만 (EssenceTypeTable.Key), 그 외 null
    public static readonly CurrencyId Gold, Gem, Ticket;
    public static CurrencyId Essence(string key);
    // Equals/GetHashCode = (Type, EssenceKey ordinal)
}

public readonly struct CurrencyCost { public readonly CurrencyId Id; public readonly long Amount; }
```

### 4.2 API
```csharp
public interface IPlayerWallet
{
    long Get(CurrencyId id);                                // 미지 에센스 키 → 0
    bool CanAfford(IReadOnlyList<CurrencyCost> costs);
    bool TrySpend(IReadOnlyList<CurrencyCost> costs);       // 전부 or 전무(원자적). 성공 시 바뀐 재화마다 Changed
    void Add(CurrencyId id, long amount);                   // amount > 0만. 미지 에센스 키 → Error + 무시
    IReadOnlyList<string> EssenceKeys { get; }              // EssenceTypeTable 파일 순서
    event Action<CurrencyId> Changed;                       // 실제 값이 바뀐 경로에서만
}
```
- 편의 오버로드: `CanAfford(CurrencyId, long)` / `TrySpend(CurrencyId, long)`.
- **저장하지 않는다** — 지갑은 `SaveData.Wallet`(메모리)만 변경. **저장은 오케스트레이션 연산(가챠/영입/브리딩/디버그)이 끝에서 1회** `SaveService.Save()`(§5.7 원자성 규칙).
- 금액 타입 = `long`(전 재화 공통 — Gold 고액 대비, 타입 분기 없음).
- 비용 0 이하 항목은 무시(항상 지불 가능).

### 4.3 세이브 섹션
```csharp
[Serializable] public class WalletSaveData
{
    public bool Initialized;                    // 초기 지급 완료 플래그
    public long Gold, Gem, Ticket;
    public List<EssenceAmountData> Essences = new();   // JsonUtility는 Dictionary 불가 → 리스트
}
[Serializable] public class EssenceAmountData { public string Key; public long Amount; }
```
- 런타임은 `Dictionary<string,long>`로 들고, 변경 시 리스트에 반영(Key 순서 = 첫 등장 순, 결정적).
- **테이블에 없는 키가 세이브에 있으면 보존**(삭제 안 함) + Warn 1회 — 데이터 롤백 시 손실 방지. `EssenceKeys`에는 노출 안 함.

### 4.4 초기 지급
- `PlayerWallet` 생성 시 `!Initialized` → Gold/Gem/Ticket = `Player_Initial_*`, `Essence[General] = Player_Initial_Essence`, `Initialized = true` → `EnsureInitialized()`가 `true` 반환 → **부트스트랩이 Save 1회**.
- 8단계 이전 세이브(Wallet 섹션 없음 → JsonUtility 기본값 `Initialized=false`)도 같은 경로로 1회 지급. `SchemaVersion` 유지(1).
- `General` 키가 테이블에 없으면(데이터 누락·재임포트 전) **초기 지급 전체를 보류**(아무것도 지급 안 함, `Initialized=false` 유지, `false` 반환) + Error → 데이터를 고친 뒤 다음 부팅에서 전부 지급. (부분 지급 후 `Initialized=true`로 굳으면 에센스 0에 영구 고착 — A1 리뷰 MED 반영 2026-10-12.)

---

## 5. 공용 기반

### 5.1 `IClock` (Core)
```csharp
public interface IClock { DateTime UtcNow { get; } }
public sealed class SystemClock : IClock { public DateTime UtcNow => DateTime.UtcNow; }
public sealed class OffsetClock : IClock      // 디버그 시간 이동(§11). 부트스트랩이 SystemClock을 감싸 등록
{
    public TimeSpan Offset { get; private set; }
    public void Advance(TimeSpan delta);      // 누적, 음수 거부
    public DateTime UtcNow => _inner.UtcNow + Offset;
}
```
- 서비스 3종 + 부모 자격 판정 + 쿨다운 착수 전부 같은 `IClock` 사용 → 디버그 앞당기기가 슬롯·쿨다운에 일관 적용.
- 오프셋은 **영속 안 함**(재시작 시 0) — 개발 전용.

### 5.2 `MetaRng` (Meta)
- `GeneticsRng`와 동일 알고리즘(xorshift128 + SplitMix32 시드 확장)의 **Meta 소유 struct**. 선례: 도메인별 RNG 소유(ADR 2026-09-11 — `CombatRng`/`GeneticsRng` 분리). `Range(int minInclusive, int maxExclusive)`.
- **연산 1회 = 인스턴스 1개, `ref`로 공유** → 추첨 순서 고정 = (시드, 입력) → 결과 재현.

### 5.3 시드 공급
- 서비스 ctor에 `Func<int> nextSeed` 주입. 기본값(부트스트랩) = `Environment.TickCount ^ (++counter * 0x9E3779B9)`(같은 ms 연속 호출 충돌 방지). 테스트 = 고정 시드.
- 시드는 저장하지 않는다(v1 로컬 권한). 서버 재시뮬용 시드 로그 = §19.

### 5.4 공용 시간 슬롯 — `TimedSlotData` (Data) + `SlotTimer` (Meta, static)
```csharp
[Serializable] public class TimedSlotData { public bool InUse; public long StartTicks; public long FinishTicks; }

public enum SlotState { Empty, Running, Ready }

public static class SlotTimer
{
    SlotState State(TimedSlotData s, DateTime now);         // !InUse → Empty / now >= Finish → Ready / else Running
    TimeSpan Remaining(TimedSlotData s, DateTime now);      // >= 0
    void Start(TimedSlotData s, DateTime now, int durationSeconds);
    void FinishNow(TimedSlotData s, DateTime now);          // FinishTicks = now
    void Clear(TimedSlotData s);
    long SkipGemCost(TimeSpan remaining, int gemPerHour);   // §5.5
}
```
- 영입 슬롯·브리딩 슬롯 = `TimedSlotData` + 각자 페이로드(§7.3·§8.3). 슬롯 리스트 크기는 서비스 생성 시 `*_Slot_Count`로 정규화: 부족분 = 빈 슬롯 추가 / 초과분 = **빈 슬롯만 잘라냄**, 사용 중인 초과 슬롯은 유지 + Warn(진행 중 결과 유실 방지).

### 5.5 스킵(SpeedUp) — 영입·브리딩 통일 (사용자 2A)
- **비용** = `Remaining <= 0 ? 0 : ceil(Remaining.TotalHours) × GemPerHour`(영입 `Recruit_SpeedUp_Gem_Per_Hour` / 브리딩 `Breeding_SpeedUp_Gem_Per_Hour`). 예: 남은 2:14:30 → 3h × 10 = 30젬.
- **효과** = 젬 차감 → `FinishNow` → **바로 Claim**(결과 화면까지). 서비스 API는 `SkipAndClaim(slot)` 하나(§7.2·§8.2).
- 비용은 UI 표시용으로 `GetSlot(i).SkipGemCost`에 매 조회 계산(0.5s 폴링). 클릭 시점에 **서비스가 다시 계산**한 값으로 차감(표시값과 1시간 경계에서 달라질 수 있음 — 서비스 값이 권위).

### 5.6 결과 타입 · NEW 판정
```csharp
public readonly struct AcquiredHero { string HeroId; int CharacterId; HeroGrade Grade; bool IsNew; }
```
- **IsNew** = 이 연산 **직전** 컬렉션에 같은 `CharacterId`가 없고, **같은 연산 안에서도 첫 등장**일 때만(10연에 같은 캐릭 2명 → 첫째만 NEW).
- 브리딩 자식도 같은 규칙(교배 자식이 새 CharacterId일 일은 없지만 계약 통일).

### 5.7 원자성 규칙 (모든 오케스트레이션 연산 공통)
1. **검증 전부 먼저**(슬롯·입력·자원·데이터) — 실패 시 상태 변경 0 + 실패 사유 반환.
2. **순수 계산**(추첨·교배) — 아직 상태 변경 0.
3. **커밋**: `TrySpend` → 상태 변경(카운터/슬롯/쿨다운/컬렉션 Add) → **`Save()` 1회**.
- **영웅 영속 계약**: `HeroCollection.Add/Remove`가 `SaveData.Heroes`를 즉시 미러(hero-data-model §4 정정, A2 구현 중 발견 2026-10-13) → 커밋 끝의 `SaveService.Save()` 1회에 새 영웅이 포함된다. (이전엔 `HeroCollection.Save()`만 섹션을 갱신해 영웅이 누락됐음.)
- 2→3 사이 `TrySpend` 실패는 1에서 검증했으므로 정상 흐름에선 불가 — 그래도 실패 시 커밋 중단 + Error + `DataError` 반환(이중 방어).
- 실패 사유 = `AcquisitionFailReason`(Data enum): `None, InvalidSlot, SlotBusy, SlotEmpty, SlotNotReady, NoEmptySlot, InsufficientTicket, InsufficientGold, InsufficientEssence, InsufficientGem, InvalidBanner, InvalidCount, InvalidTags, InvalidParent, SameParent, ParentOnCooldown, ParentGenerationLimit, DataError`. 한국어 문구는 UI `AcquisitionText`(Meta는 문구 모름).

---

## 6. 가챠 — `IGachaService` (Data) / `GachaService` (Meta)

### 6.1 API
```csharp
public interface IGachaService
{
    IReadOnlyList<GachaBannerView> GetBanners();            // GachaBannerTable 파일 순서. View = BannerId, DisplayName, RateUpCharacterId
    GachaStatus GetStatus();                                // PityCount, PityThreshold(60), RateUpCount, RateUpThreshold(120)
    long GetTicketCost(int count);                          // 1 → Single, 10 → Ten, 그 외 → -1
    GachaPullOutcome Pull(int bannerId, int count);         // Success, Reason, Results(IReadOnlyList<AcquiredHero>, 뽑기 순서)
}
```
- 세이브: `SaveData.Gacha = GachaSaveData { int PityCount; int RateUpCount; }`(배너 공유 — design §1.1).

### 6.2 추첨 가중치 (정수화)
- 행 집합 = 해당 배너의 `GachaBannerCharTable` 행을 **Id 오름차순**(결정적 순서).
- 가중치 = `round(Probability × 1000)`(0.001% 단위 정수). 0 이하 행 제외.
- `WeightedPick.Pick(IReadOnlyList<int> weights, ref MetaRng)` → `Range(0, total)` 1회 + 누적 비교. 합 0 → -1(호출자가 폴백).

### 6.3 `Pull` 흐름
```
검증: count ∈ {1,10} (InvalidCount) · 배너 존재 + 유효 행 ≥ 1 (InvalidBanner) · Ticket ≥ cost (InsufficientTicket)
rng = new MetaRng(nextSeed()); p = PityCount; r = RateUpCount; hasSrPlus = false
for i in 1..count:
    pool =
      (r + 1 >= RateUpThreshold && 배너 RateUp 캐릭 행 존재)  → { RateUp 캐릭 행 }         ① 120 천장 (우선)
      (p + 1 >= PityThreshold)                                 → SSR 행                    ② 60 천장
      (count == 10 && i == 10 && !hasSrPlus)                   → Grade >= MinGrade 행      ③ 10연 보장
      그 외                                                     → 전체 행
    빈 pool → 다음 단계로 폴백(①→②→③→전체) + **매 발생마다 Log.Error**(배너·단계·뽑기 순번, 중복 억제 없음 — 서버 이전 후에도 남길 것)
    row = WeightedPick(pool)
    grade = HeroGrades.Of(CharacterTable[row.CharacterId])
    p = (grade == SSR || 시작 단계 == ②) ? 0 : p + 1
    r = (row.CharacterId == RateUpCharacterId || 시작 단계 == ①) ? 0 : r + 1
        ← ✅ §18 Q2: 가챠 결과가 픽업 캐릭이면 리셋 (확률 당첨·120 확정 모두)
        ← ✅ 폴백 규칙(사용자 2026-10-13): 천장 단계(①/②)가 선택됐으면 실제로 대체 지급됐어도 **보장 소모 = 리셋**
           (대상 행 없음 = 데이터 오류 시 매 뽑기 SSR 확정 폭주 방지, UE 동작과 일치)
    hasSrPlus |= grade >= MinGrade
    draws += row.CharacterId
커밋: TrySpend(Ticket, cost) → 각 draw: HeroFactory.CreateFirstGen → heroes.Add → PityCount=p, RateUpCount=r → Save()
반환: AcquiredHero × count (IsNew §5.6)
```
- **③ 10연 보장 동치 증명**(UE "뽑고 SR 미만이면 SR+로 재추첨" 대비): 마지막 뽑기에서 SR+ 행 `x`가 나올 최종 확률 = `P(x) + (1 − P(SR+)) · P(x)/P(SR+) = P(x)/P(SR+)` = SR+ 행으로 제한한 직접 추첨과 동일. → 분포 동일, 카운터를 되돌릴 필요가 없어 UE의 "보정 시 카운터 재계산" 버그 표면이 사라짐.
- 천장 ①이 SSR을 보장(RateUp 캐릭 = SSR 전제, §3.1 검증) → ②와 동시 도달 시 ①만으로 둘 다 충족.
- `CreateFirstGen` null(미지 CharacterId) → 커밋 **전에** 검증 단계에서 걸러야 하므로, 검증 단계에 "배너 행의 CharacterId 전부 존재" 포함(없으면 그 행 제외 + Error 1회).

### 6.4 가챠 데이터 검증기 — `GachaDataValidator` (Data, 사용자 요청 2026-10-13)
> 목적: 픽업·천장 대상 누락 같은 데이터 실수를 **서비스 전에** 잡는다. 순수 함수(엔진 무관) → Editor·런타임·v2 서버가 같은 규칙 공유.
- `Validate(banners, bannerChars, characters, tenPullMinGrade) → List<DataIssue{IsError, Message}>`. 배너별:
  - **Error**: 유효 행 0개 · 픽업 캐릭 지정됐는데(CharacterTable 없음 / 이 배너에 유효 행 없음 / 등급 ≠ SSR) · 유효 SSR 행 0개(60 천장 지급 불가) · 등급 ≥ MinGrade 유효 행 0개(10연 보장 불가) · 행 CharacterId가 CharacterTable에 없음.
  - **Warn**: 확률 합 ≠ 100(±0.01) · 배너 내 CharacterId 중복 · CharacterTable.Grade 파싱 불가.
- 사용처 3곳: ① Editor 임포트(`CsvTableValidator`가 위임 — 로그만, JSON 차단 안 함) ② **런타임 부팅**(`GachaService` 생성 시 1회 실행·이슈별 로그) ③ **배포 데이터 게이트 테스트**(EditMode: 실제 번들 JSON에 Error 0개 단언 — CLI 테스트가 실패하면 출시 데이터 불량).

---

## 7. 영입 — `IRecruitService` (Data) / `RecruitService` (Meta)

### 7.1 추첨
- **캐릭터**: `RecruitPoolTable` 전체(Id 오름차순). 가중치 = `Weight × 100`, 행의 `Tags` 중 하나라도 선택 태그와 일치하면 `round(Weight × 100 × Recruit_TagBias_Multiplier)`(일치 개수와 무관 — 1배수, ⏸ §18 Q4). → `CharacterId`, 등급 = `HeroGrades.Of`.
- **대기 시간**: `RecruitTimeTable`에서 `Grade == 그 등급`인 행(Id 오름차순)을 `Weight`로 추첨 → `DurationSeconds`. 해당 등급 행이 없으면 3600 + **매 발생마다 Error**(§7.4, `TODO` 데이터).
- 같은 `MetaRng`로 캐릭터 → 시간 순서 고정.

### 7.2 API
```csharp
public interface IRecruitService
{
    int SlotCount { get; }
    int MaxTags { get; }
    long GoldCost { get; }
    RecruitSlotView GetSlot(int index);                      // State, Remaining, SkipGemCost  (결과 비노출, 시간 = 서비스 IClock)
    int FindEmptySlot();                                     // 없으면 -1
    RecruitStartOutcome Start(IReadOnlyList<string> tagTokens);   // 첫 빈 슬롯 사용 (✅ §18 Q1). Success, Reason, SlotIndex
    AcquireOutcome Claim(int slot);                          // Ready만
    AcquireOutcome SkipAndClaim(int slot);                   // Running만 (§5.5)
}
```
- **`SlotCount` = 슬롯 리스트 길이**(설정값 + 설정 축소 시 보존된 사용 중 초과 슬롯 — UI에 계속 표시). **`FindEmptySlot()`은 설정 개수(`Recruit_Slot_Count`) 미만 인덱스만 탐색** → 초과 슬롯은 수령 후 다시 시작 대상이 되지 않음(A3 구현 2026-10-13).
- **Start 검증**: 빈 슬롯 존재(`NoEmptySlot`) · 태그 수 ≤ `MaxTags`, 중복 없음, 전부 `RecruitTagTable.TagToken`에 존재(`InvalidTags`; **0개 허용** = 편향 없음) · Gold ≥ `GoldCost`(`InsufficientGold`).
- **커밋**: `TrySpend(Gold)` → 슬롯 = 캐릭터·태그 저장 + `SlotTimer.Start(now, duration)` → `Save()`.
- **Claim**: `CreateFirstGen(ownerId = SaveData.UserId)` → `heroes.Add` → `SlotTimer.Clear` + 페이로드 초기화 → `Save()` → `AcquiredHero`.
- **SkipAndClaim**: Empty → `SlotEmpty` / Ready → 비용 0으로 `Claim`과 동일 / Running → 젬 부족이면 `InsufficientGem` · 커밋: `TrySpend(Gem)` → `FinishNow` → Claim 커밋 → `Save()` 1회.

### 7.3 세이브
`SaveData.RecruitSlots = List<RecruitSlotData { TimedSlotData Timer; int CharacterId; List<string> TagTokens; }>` — 결과(캐릭터)는 **Start 시점 확정·저장**(claim 재추첨 아님, UE 계승). `Timer.InUse`가 권위(빈 슬롯의 CharacterId 값은 무시).

### 7.4 영입 데이터 검증기 — `RecruitDataValidator` (Data, §6.4와 같은 패턴, 2026-10-13)
- `Validate(pool, tags, times, characters) → List<DataIssue>`:
  - **Error**: 유효 풀 행 0개(CharacterId 존재 + Weight > 0) · 풀 행 CharacterId가 CharacterTable에 없음 · 풀에 등장하는 등급에 대해 `RecruitTimeTable`의 유효 행(Duration > 0, Weight > 0)이 0개(대기 시간 추첨 불가) · `RecruitTagTable.TagToken` 중복/빈 값.
  - **Warn**: 풀 행의 태그 토큰이 `RecruitTagTable`에 없음(그 태그는 편향에 안 쓰임) · 어떤 태그도 풀에서 쓰이지 않음(선택해도 효과 없음) · Category가 Class/Personality 외.
- 사용처: `GachaDataValidator`와 동일 3곳(임포트 로그 · `RecruitService` 부팅 로그 · 배포 데이터 게이트 테스트 Error 0개). 임포터의 기존 인라인 풀 CharacterId 검사는 이 검증기로 이관(A3). 추가 Warn: `RecruitTimeTable.Grade` 파싱 불가.
- 런타임 폴백(§7.1 등급 버킷 없음 → 3600초)은 유지하되 **매 발생마다 Log.Error**(가챠 폴백과 같은 규칙).

---

## 8. 브리딩 슬롯 — `IBreedingSlots` (Data) / `BreedingSlotService` (Meta)

### 8.1 부모 자격
```csharp
public enum ParentEligibility { Ok, GenerationLimit, OnCooldown }
ParentEligibility EvaluateParent(HeroInfo hero);   // 우선순위: GenerationLimit(영구) → OnCooldown(시간 해제) — UE §15.2a
```

### 8.2 API
```csharp
public interface IBreedingSlots
{
    int SlotCount { get; }
    BreedingCostView GetCost();                       // Gold, EssenceKey, EssenceAmount
    int ConfiguredSlotCount { get; }                  // A4: 설정 개수(보존 초과 슬롯은 수령 전용 — 영입과 동일)
    BreedingSlotView GetSlot(int index);              // State, Remaining, SkipGemCost, Parent1Id, Parent2Id  (자식 비노출)
    int FindEmptySlot();
    ParentEligibility EvaluateParent(HeroInfo hero);
    BreedStartOutcome Start(int slotIndex, string parent1Id, string parent2Id);   // A4: 슬롯 지정(영입 A3.2와 동일)
    AcquireOutcome Claim(int slot);
    AcquireOutcome SkipAndClaim(int slot);
}
```

### 8.3 `Start` 흐름 (UE §5.8 RequestBreed 이식)
```
검증: 슬롯 범위·설정 개수 안 (InvalidSlot) · 빈 슬롯 (SlotBusy) · 두 부모 heroes.Get 존재 (InvalidParent) · 같은 HeroId (SameParent)
      · EvaluateParent 각각 (ParentGenerationLimit / ParentOnCooldown)
      · TrySpend 가능? Gold=Breeding_Gold_Cost + Essence(Breeding_Essence_Type)=Breeding_Essence_Cost
        (InsufficientGold / InsufficientEssence — 부족한 것 중 Gold 먼저 보고)
계산: now = clock.UtcNow; seed = nextSeed()
      r = BreedingService.BreedChild(data, p1, p2, SaveData.UserId, seed, now)
      r 실패 → 사유 매핑(OnCooldown→ParentOnCooldown, GenerationLimit→ParentGenerationLimit, 그 외→InvalidParent)
      duration = Time(p1.Generation) + Time(p2.Generation)      (Time(1/2/3) = Breeding_Time_{n}G_Seconds)
커밋: TrySpend(Gold, Essence) → p1/p2.StartBreedCooldown(now, Breeding_Cooldown_Seconds)
      → 슬롯.PendingChild = r.Child, 슬롯.Parent1Id/Parent2Id = 입력, SlotTimer.Start(now, duration) → Save()
```
- 부모 쿨다운은 컬렉션이 소유한 `HeroInfo` 객체를 직접 변경 → `SaveData.Heroes`와 같은 인스턴스라 `Save()`로 영속. `IHeroCollection.Changed`는 발생하지 않음(Add/Remove 아님) — 셀렉터는 열릴 때마다 새로 평가하므로 무해(§12).
- **Claim**(A3 커밋 패턴 동일): 자식에 NEW 배지 부여(§10.12) → **슬롯 Clear + `PendingChild = new HeroInfo()` + 부모 Id 비움을 먼저** → `try { heroes.Add(child) } finally { Save() }` → `AcquiredHero`(UI가 HeroId로 `BreedingResultScreen`을 연다 — 상세 열기가 아니므로 NEW 유지).
- **SkipAndClaim**: §7.2와 동일 패턴(브리딩 젬 단가).

### 8.4 세이브
`SaveData.BreedingSlots = List<BreedingSlotData { TimedSlotData Timer; HeroInfo PendingChild; string Parent1Id; string Parent2Id; }>`(A4: 부모 Id = 진행 카드 표시용 입력, 기존 필드 추가 — 이전 세이브는 null). JsonUtility는 null 클래스를 빈 객체로 직렬화 → **`Timer.InUse`가 권위**, 빈 슬롯의 `PendingChild`는 무시. 로드 시 `InUse && !PendingChild.IsValid()` → 슬롯 비움 + Error(손상 세이브 방어).

### 8.5 브리딩 데이터 검증기 — `BreedingDataValidator` (Data, §6.4·§7.4와 같은 패턴, A4)
- `Validate(constants, essenceTypes) → List<DataIssue>`:
  - **Error**: `Breeding_Essence_Type`이 `EssenceTypeTable.Key`에 없음(교배 비용 지불 불가) · `Breeding_Time_1G/2G/3G_Seconds` ≤ 0 · `Breeding_Cooldown_Seconds` < 0 · `Breeding_Slot_Count` ≤ 0.
  - **Warn**: `Breeding_Gold_Cost`/`Breeding_Essence_Cost` < 0 · `Breeding_SpeedUp_Gem_Per_Hour` ≤ 0(스킵 무료).
- 사용처 3곳 동일(임포트 로그 · `BreedingSlotService` 부팅 로그 · 배포 데이터 게이트 테스트 Error 0개).

---

## 9. 서비스 등록 · 부트스트랩

```
GameBootstrap.InitializeServices:
  ... (기존 data/save/heroes/deckPresets/sceneFlow)
  clock   = new OffsetClock(new SystemClock())
  seeds   = SeedSource.Default()                              // §5.3
  wallet  = new PlayerWallet(data, save)    → if (wallet.EnsureInitialized()) save.Save()
  gacha   = new GachaService(data, save, wallet, heroes, seeds)
  recruit = new RecruitService(data, save, wallet, heroes, clock, seeds)
  breeding= new BreedingSlotService(data, save, wallet, heroes, clock, seeds)
  GameServices.Register(..., clock, wallet, gacha, recruit, breeding)
```
- `GameServices` += `IClock Clock` / `IPlayerWallet Wallet` / `IGachaService Gacha` / `IRecruitService Recruit` / `IBreedingSlots Breeding`. `Register` 시그니처 확장 → `GameBootstrapTests` 갱신.
- `OffsetClock`은 `GameServices.Clock`으로 `IClock` 타입 노출. 디버그는 `as OffsetClock`으로 접근(§11).
- 마일스톤 로그 1줄: `GameBootstrap: wallet Gold=… Gem=… Ticket=… Essence[General]=…`.

---

## 10. UI (UI Toolkit)

### 10.1 `CurrencyBar` (공용 컴포넌트, `UI/Acquisition/`)
- 일반 C# 클래스 `IDisposable`: `CurrencyBar(VisualElement container, IPlayerWallet wallet, IGameDataProvider data, IReadOnlyList<CurrencyId> shown)`.
- 재화마다 **칩 컨테이너**(`.currency-chip` = 색 점 `.currency-dot--{gold|gem|ticket|essence}` + 숫자 Label `tabular`)를 코드로 생성 — 목록에 없는 재화는 **아예 만들지 않음**(UE "컨테이너 단위 숨김"의 상위 호환).
- 숫자 = `N0`(천 단위 구분). Essence 칩 tooltip = `EssenceTypeData.DisplayName`.
- 구독: ctor에서 `wallet.Changed -= OnChanged; += OnChanged`, `Dispose()`에서 `-=`. **소유 화면이 ctor에서 생성, `OnDispose`에서 Dispose**(ScreenController 쌍 규칙). 해당 칩만 갱신.
- 화면별 표시: 로비 = {Gold, Gem, Ticket, Essence:General} / 가챠 = {Gem, Ticket} / 영입 = {Gold, Gem} / 브리딩 = {Gold, Essence:General, Gem}. Essence 키는 `Breeding_Essence_Type`에서 읽음(하드코딩 금지).

### 10.2 로비 변경 (`LobbyScreen` / `LobbyEntry` / `Lobby.uxml`)
- 가챠/영입/브리딩 버튼 **활성화** + "준비 중" 힌트 제거 — 각 슬라이스(§15)에서 해당 버튼만 켬.
- `lobby-top`의 "currency chips: 9단계" 자리에 `currency-bar` 컨테이너 → `CurrencyBar`.
- `LobbyScreen` ctor += `IPlayerWallet wallet`, `Action openGacha`, `Action openRecruit`, `Action openBreeding`. 화면 생성은 `LobbyEntry`(기존 `OpenCollection` 패턴 — 서비스는 `GameServices`에서 꺼내 ctor 주입).

### 10.3 `GachaScreen` (목업 05, 전체 화면)
- 상단: ◂ 뒤로 · 제목 "소환" · `CurrencyBar{Gem, Ticket}`.
- 배너 탭 목록(`GetBanners()` → 버튼 N개, v1 = 1개, 선택 상태 transient) + 선택 배너 패널: 이름 · "{RateUp 캐릭 이름} 등장 확률 UP"(RateUp 0이면 숨김) · "10연 SR+ 보장" · **"천장 {p} / 60 · SSR 확정"** · "픽업 확정 {r} / 120".
- **배치(플랫 스포티 2026-10-20, style-guide §7a)**: 배너 목록 = **왼쪽 세로 목록**(`banner-tabs` = ScrollView, 선택 = 잉크 면 + 금색 왼쪽 줄) · 선택 배너의 **캐릭터 그림 = 화면 전체 배경**(v1 placeholder) · 오른쪽 = 배너 정보 패널 + 1회(보조) / 10회(큰 금색 블록) 버튼. 배너 썸네일·`PICK UP` 캡션은 배너 데이터가 필요해 보류.
- 버튼: "1회 소환 · 🎫 1" / "10회 소환 · 🎫 10" — `wallet.CanAfford`로 enabled, `Changed` 구독으로 재평가.
- 클릭 → `Pull` → 성공: `AcquireResultScreen` overlay push / 실패: 토스트 `AcquisitionText.Of(reason)`(meta-ui §19, 2026-11-21).
- 목업의 💎 가격은 v2(보석→티켓 구매) — v1은 티켓.

### 10.4 `AcquireResultScreen` (목업 05b, overlay — 가챠 결과) — *A5 개정 2026-10-20: 영입은 §10.4a로 분리*
- **가챠 전용**(1회·10회 모두 — 1회도 카드 그리드 유지, ✅Q-A5-2). 영입 결과는 1명 리빌 화면 `RecruitResultScreen`(§10.4a).
- 인자: `IReadOnlyList<AcquiredHero>`, 제목, `string footer`(가챠 = "천장 {p} / 60"), `Action again`(같은 횟수 재뽑기, null → 버튼 숨김), `Action<string> openHero`.
- 요약 줄: "SSR ×a · SR ×b · R ×c · N ×d"(0인 등급 생략).
- 카드 그리드: 기존 `CollectionCard` 템플릿 재사용 + **NEW 배지**(`.new-badge`) + 등급 틴트(기존 `.grade-*`). 카드 탭 → `HeroDetailScreen` overlay(기존 경로).
- "다시" 버튼은 이 결과를 pop한 뒤 `again()` — 연속 결과가 스택에 쌓이지 않음. **`againEnabled: Func<bool>`(가챠 = 티켓 `CanAfford`)로 활성 판정**, 지갑 `Changed`에 재평가. "확인" = pop. Esc/배경 = pop.

### 10.4a `RecruitResultScreen` — 영입 결과 (1명 리빌) — *A5 신규 2026-10-20*
> 이유(사용자 2026-10-20, 플랫 스포티 리스킨 Play Mode): 영입 결과는 항상 1명인데 10연용 카드 그리드(§10.4)를 그대로 써서 빈 공간이 큼. 시안 N절 A안(아티팩트 `artifact/8XWC71n9o3MmiHQgCCiRox`) 채택. 가챠 1회는 그리드 유지(✅Q-A5-2).
- **overlay**(`ScreenStack.Push(overlay:true)`), 영웅 상세·교배 결과와 같은 딤 + 다이얼로그 프레임. 폭 1300px(최대 94%), **스크롤 없이 한 화면**.
- **헤더**(잉크 띠): "영입 결과" + NEW 알약(`AcquiredHero.IsNew` = 처음 보는 캐릭터일 때만, §10.4의 NEW와 같은 의미) + 보조 "영입 완료 · 컬렉션 등록".
- **좌(폭 420px, panel-2 면) 리빌**:
  - 아트 자리 = 클래스색 면 + 클래스 아이콘(컬렉션 카드 `.card-band`와 같은 규칙) + **등급색 테**(컬렉션 카드 `.card-frame`과 같은 규칙). 클래스·등급 클래스가 둘 다 `background-color`를 쓰므로 **요소 2개**: `rr-art`(`.cls-*`) + 그 위 `rr-frame`(`.grade-*`, 테만).
  - 등급 배지 · `G{n}` · `Lv.{n}` · 큰 이름 · 클래스 배지.
  - **"모집 태그: {태그들}"** — 그 슬롯에서 고른 태그(진행 카드의 보조 줄과 같은 문구 규칙, 0개 = "태그 없음").
- **우**:
  - **능력치** = 기본 4(HP/공격/방어/속도) + 클래스 보정 4 — `HeroDetailSections.BuildBaseStats` / `BuildClassStats` 재사용(영웅 상세와 같은 계산).
  - **인자** = 발현 성격 · 발현 기본 스킬 + 성격 풀 · 기본 스킬 풀(`xN`). 풀 행 빌드는 `HeroDetailScreen.FillPool`을 **`HeroDetailSections.BuildPool`로 추출**해 두 화면이 공유(코드 중복 금지 — §10.8 헬퍼 추출과 같은 원칙). 이름 조회 = `PersonalityNameOrNull` / `SkillNameOrNull`(실패 시 "?").
- **하단**: **"확인"**(primary) 하나 = pop. "다시"·"상세 보기" 없음(✅Q-A5-1 — 결과 화면에 상세 내용이 이미 있음). Esc / 배경 클릭(눌렀다 뗀 곳이 모두 배경) = pop.
- **NEW 배지(§10.12)**: 결과 화면은 "상세 열기"가 아님 → 영웅 NEW 유지(가챠·교배 결과와 동일).
- **인자(ctor)**:
  ```csharp
  public sealed class RecruitResultArgs
  {
      public VisualTreeAsset Tree;        // RecruitResult.uxml
      public AcquiredHero Hero;           // Claim / SkipAndClaim 결과
      public string TagsText;             // "전사 · 냉정함" / "태그 없음" (RecruitScreen이 수령 직전 슬롯에서 계산)
      public IGameDataProvider Data;
      public IHeroCollection Heroes;      // HeroId → HeroInfo(Genetic·Level)
      public Action Close;                // pop (확인 / 배경 / Esc)
  }
  ```
  영웅 조회 실패(Heroes에 없음)·데이터 누락 = `Log.Warn` 1회 + 해당 칸 "?", 예외 없음(영웅은 이미 컬렉션에 추가된 상태).
- **요소 이름 계약**(`RecruitResult.uxml`, 이름으로 찾음): `backdrop` · `result-title` · `result-new` · `rr-art` · `rr-frame` · `rr-grade` · `rr-gen` · `rr-level` · `rr-name` · `rr-class` · `rr-tags` · `stats-list` · `class-stats-list` · `expressed-personality` · `expressed-skill` · `pool-personality` · `pool-skill` · `btn-confirm`.
- **스타일**: 기존 공용 클래스 재사용(`.overlay-*`, `.screen-header`, `.new-pill`, `.child-reveal` 계열, `.panel.detail-section` + `.section-title`, `.stat-*`, `.gene-*`, `.pool-*`, `.badge`, `.chip`, `.result-actions`) + 이 화면 전용 `.recruit-result-*` 몇 개(폭·2열·아트 크기)만 `Components.uss`에 추가.
- **`RecruitScreen` 변경**: 수령/스킵 버튼 클릭 시 **수령 전에** 그 슬롯의 `TagTokens`로 `TagsText`를 계산(기존 진행 카드 보조 줄 헬퍼 재사용) → 성공 시 `RecruitResultScreen` push. `RecruitScreenArgs.ResultTree`는 `RecruitResult.uxml`을 가리키도록 의미 변경, `CardTree`는 영입에서 더 쓰지 않으면 제거.

### 10.5 `RecruitScreen` (목업 06 틀 + 10 내용, 전체 화면) — *A3.2 개정 2026-10-13*
> 개정 이력: A3 초판(세로 1단) → A3.1(목업 10 좌우 2단 + 슬롯 선택·우 상세) → **A3.2(사용자 결정 2026-10-13)**: 화면을 반으로 나눌 의미가 약함 → **브리딩 목업 06과 같은 틀**(슬롯 카드 3장) + **빈 슬롯 클릭 시 모집 팝업**. 슬롯 "선택" 개념 폐기.
- 상단: ◂ · "영입 시장 · 공개 모집" · `CurrencyBar{Gold, Gem}` · 보조 표기 "슬롯 {사용 중} / {설정 개수} 사용".
- **본문 = 슬롯 카드 `TimedSlotRowView` × `SlotCount`를 가로로 가운데 정렬**(목업 06: 카드 폭 고정·세로로 긴 카드, 간격 일정). 카드 상태별:
  - **빈 슬롯**: 점선(대체: 진한 테두리) + "＋" + **"모집 시작 ▸"** → 클릭 시 **모집 팝업**(아래). 설정 개수 밖 보존 슬롯(§7.2)은 빈 카드로 표시하지 않음(수령 후 사라짐).
  - **진행 중**: "● 모집 중" + 큰 `HH:MM:SS` + **이 슬롯에 고른 태그(작게, 0개면 "태그 없음")** + "보석 {cost} 즉시 완료" 버튼(젬 부족 시 비활성). 결과 캐릭터 비노출.
  - **완료**: "모집 완료" + 고른 태그 + **"수령"** 버튼.
- **모집 팝업 `RecruitStartPopup`**(overlay, `ScreenStack.Push(overlay:true)` — 영웅 상세와 같은 방식, ✕/배경/Esc = 취소): 제목 "모집 · 슬롯 {n}" + 태그 그리드(4열, Class → Personality 순, 파일 순서, 최대 `MaxTags` 초과 시 미선택 버튼 비활성) + 안내 박스("선택 태그: … — 해당 태그 영웅 등장 확률↑ (유일 조건 아님)" + "대기 시간은 결과(등급 편향) — 긴 대기 = 좋은 결과의 신호") + **"모집 시작 · Gold {cost}"**(골드 부족 등 막히면 흐림 + 클릭 가능, 누르면 사유 토스트 — meta-ui §19.5.1). 시작 → `Start(slot, tags)` → 성공 시 팝업 닫힘 → 그 카드가 진행 중으로 / 실패 시 팝업 유지 + 실패 토스트.
  - 태그 선택은 **화면(RecruitScreen) 수명 동안 기억** → 다음 팝업에 이전 선택이 미리 채워짐(반복 모집 편의).
- 수령/스킵 결과 → **`RecruitResultScreen`(1명 리빌, §10.4a — A5 개정 2026-10-20)**. (A3~A3.2 = `AcquireResultScreen` 1장 그리드였음.)
- 서비스 API(A3.1 그대로): `Start(int slotIndex, IReadOnlyList<string> tagTokens)` · `RecruitSlotView.TagTokens` · `ConfiguredSlotCount`.

### 10.6 `TimedSlotRowView` — 공용 **동작** + 화면별 **카드 템플릿** — *A4 개정 2026-10-13*
> 개정 이유(사용자 지적): UXML까지 공용이면 브리딩만 캡슐 그림(목업 06)·넓은 카드(부모 이름 2줄)를 입힐 수 없음 → **로직과 모양 분리**.
- **`TimedSlotRowView`(공용 C#)** = 상태 판정 결과를 카드에 반영 + 버튼 바인딩만 담당. 템플릿에서 **이름으로 찾는 요소 계약**: 필수 `slot-status`(상태 라벨) · `slot-time` · `btn-skip` · `btn-claim` / 선택 `slot-sub`(보조 줄 — 없으면 무시) · `slot-empty-action`(빈 카드 행동 문구) · `slot-index`. 템플릿에만 있는 장식 요소(캡슐 그림 등)는 코드가 모름. 상태별 클래스 `slot-row--empty/running/ready`를 카드 루트에 토글 → 장식의 상태별 모양은 각 템플릿 USS가 담당.
- **화면별 템플릿**(카탈로그 슬롯 각각):
  - 영입 `RecruitSlotCard.uxml`(= A3.2 `TimedSlotRow.uxml` 이름 변경·내용 동일, 폭 300px — 플랫 스포티 2026-10-20: 카드 300×540, `slot-index` = 잉크 사선 머리띠(완료 시 금색)). 이름 변경은 메인 세션이 **`git mv`로 .uxml + .meta 함께**(GUID 보존 → 카탈로그 참조 유지, 8단계 `MatchHud` 이관 선례).
  - 브리딩 `BreedingSlotCard.uxml`(목업 06): **넓은 카드(폭 380px, 높이 600 — 2026-10-20)** + **배양 탱크 SVG**(`Sprites/Acquisition/tank_empty / tank_running / tank_ready.svg` — 유리 원통 + 영웅 실루엣, 상태별 액체색 빈·호박·초록, `.slot-row--*`로 교체; 실제 아트는 v2) + `slot-sub` 2줄(부모1·부모2 이름).
- 상태 3종 의미·문구 규칙은 A3.2 그대로: **Empty** = "＋" + 행동 문구(영입 "모집 시작 ▸" / 브리딩 "교배 시작 ▸") / **Running** = "● {진행 라벨}" + `HH:MM:SS` + 보조 줄 + "보석 {cost} 즉시 완료" / **Ready** = "완료" + 보조 줄 + "수령". 결과(캐릭터·자식) 비노출. 이모지 대신 텍스트.
- **빈 카드 클릭 → `onEmptyClicked(i)`**. 진행/완료 카드 본문 클릭은 무동작(버튼만). 카드 폭은 템플릿 USS가 결정(`TemplateContainer` 래퍼는 grow/shrink 0).
- **갱신 = 0.5s 폴링**(A3.2 그대로): `OnShow` Resume / `OnHide`·`OnDispose` Pause. 팝업이 위에 뜨면 일시정지.

### 10.7 `BreedingScreen` (목업 06 + 07 + 07b) — *A4 개정 2026-10-13, A3.2 틀*
> **목업 레이아웃 요약**(교훈 메모리: 레이아웃 명시) — **06** 슬롯: 헤더(◂ · "브리딩 챔버" · "캡슐 n / 3 사용" · 재화) + 본문 = **고정 폭(~200px) 세로 카드 3장 가로 가운데 정렬**(진행: "● 배양 중" + 캡슐 그림 + 큰 시간 + 보조 줄 + "즉시 완료" / 빈: 점선 + "＋ 빈 슬롯" + "교배 시작 ▸"). **07** 교배 편성: **가로 3분할 가운데 정렬** = [부모1 컬렉션 카드] · [캡슐 + (예상 결과 = v2) + "🧬 교배 시작 · Gold 1,000"] · [부모2 컬렉션 카드]. **07b** 결과: 좌 40% 자식 리빌 / 우 상세 + "부모 → 자식" 약식 가계도 + 하단 확인 버튼.
- **화면 = 영입(§10.5)과 같은 틀**: 상단 ◂ · "브리딩" · "슬롯 {사용 중} / {설정} 사용" · `CurrencyBar{Gold, Essence:Breeding_Essence_Type, Gem}`. 본문 = `TimedSlotRowView`(공용 동작) + **`BreedingSlotCard.uxml`(브리딩 전용 넓은 캡슐 카드, §10.6)** × 표시 슬롯(설정 개수 + 사용 중 보존 슬롯).
  - **빈 카드**: "＋" + "교배 시작 ▸" → 클릭 시 **교배 편성 팝업**.
  - **진행 중 카드**: "● 배양 중" + 큰 `HH:MM:SS` + 보조 2줄 = **부모 2명 이름**(✅Q-A4-1, 넓은 카드로 수용) + "보석 {cost} 즉시 완료". 자식 비노출.
  - **완료 카드**: "배양 완료"(소유 화면이 지정하는 완료 라벨 — 영입은 "모집 완료") + 부모 이름 + "수령".
- **교배 편성 팝업 `BreedingStartPopup`**(overlay, 영입 팝업과 같은 프레임, ✕/배경/Esc = 취소) — 목업 07 내용:
  - 가로 3분할: **[부모1 칸]** · **[가운데: 비용 "Gold 1,000 · 에센스 3" + 상태/사유 라벨 + "교배 시작"]** · **[부모2 칸]**. 부모 칸 = 선택 시 컬렉션 카드 모양(`CollectionCardBinder` 재사용), 미선택 시 "＋ 부모 선택".
  - 부모 칸 클릭 → `CollectionScreen` **pick 모드** push(§10.9, 팝업 위) → 카드 탭 → `OnPicked(heroId)` → pop → 팝업으로 복귀해 칸 갱신. 다른 부모는 `ExcludeHeroId`로 목록에서 제외.
  - "교배 시작": 부모 2명 + 자원이 충분하지 않으면 흐림 + 클릭 가능, 누르면 사유 토스트(meta-ui §19.5.1). 막힘 없이 클릭 → `Start(slot, p1, p2)` → 성공 = 팝업 닫힘 + 그 카드 진행 중 + **부모 선택 초기화**(UE §15.3 소비) / 실패 = 팝업 유지 + 실패 토스트(클릭-확정 사이 상태 변화 이중 방어).
  - 부모 선택은 **화면 수명 동안 기억**(팝업 취소 후 다시 열면 유지 — 영입 태그 기억과 동일), 시작 성공 시 비움. 다시 열 때 기억된 부모가 그새 자격을 잃었으면(쿨다운 등) 칸은 유지하되 칸에 사유 표시 + 시작 버튼 흐림(누르면 사유 토스트).
  - 예상 결과("SSR 15% · G3")는 **v2**(§19 교배 미리보기).
- 수령/스킵 → **전용 교배 결과 화면 `BreedingResultScreen`**(§10.8, 목업 07b — 사용자 2026-10-13: 영입 결과와 달리 **가계도가 크게 보여야 함**).
- 서비스 API(§8.2 개정): `Start(int slotIndex, string parent1Id, string parent2Id)`(영입과 같이 슬롯 지정 — 빈 슬롯 아니면 `SlotBusy`, 설정 개수 밖 `InvalidSlot`) · `BreedingSlotView` += `Parent1Id`/`Parent2Id`(입력 — 결과 아님, ✅Q-A4-1 노출) · `ConfiguredSlotCount`.
- 컬렉션 pick 모드에서는 NEW가 해제되지 않음(상세를 열지 않으므로 §10.12 규칙과 자연히 일관).

### 10.8 `BreedingResultScreen` — 교배 결과 (목업 07b) — *A4 개정 2026-10-13*
> 개정: 초판 "영웅 상세 + 배너 옵션"(✅#17)은 가계도가 상세 하단의 작은 섹션에 묻힘 → 사용자 요구로 **가계도를 전면에** 둔 전용 화면. 영입·가챠 결과(`AcquireResultScreen`, 카드 그리드)와는 별개.
- overlay(영웅 상세와 같은 딤 + 다이얼로그 프레임, 폭 넓게 ~80%), 헤더: "새로운 후계자 탄생!" + NEW + 보조 "교배 완료 · 컬렉션 등록".
- **레이아웃 = 목업 07b 좌우 2단**:
  - **좌(약 40%) 자식 리빌 + 능력치**: 등급 배지 · 큰 이름 · 클래스 띠 · `G{n}` · 캐릭터 아트 자리(v1 = 클래스색 + 클래스 아이콘, 높이 230px — 실제 아트 v2) · 그 아래 **능력치 요약 패널**(사용자 2026-10-20: 오른쪽이 잘려 보여 왼쪽으로 이동, **스크롤 없이 한 화면**).
  - **우 상세 + 가계도**:
    - 상단 요약 줄: 인자 풀 크기("인자 풀 {n}개 · {세대}세대").
    - **"부모 → 자식" 가계도(가장 큰 영역)**: 부모1·부모2 노드(위, 좌우) → 자식 노드(아래 가운데, 강조 테두리) + 연결선. 부모 노드 = 부모 스냅샷(§genetics `ParentSnapshot`: `CharacterId` → 이름·클래스색 / `Generation` / 발현 성격·기본 스킬 / 풀 크기). 자식 노드 = 이름 · `G{n}` · "(신규)".
    - **상속 강조**: 자식의 발현 성격·기본 스킬을 태그로 표시하고, 각 태그에 **같은 인자를 발현했던 부모 쪽 색 띠**(부모1 = 왼쪽 노드 색, 부모2 = 오른쪽, 둘 다면 둘, 어느 쪽도 아니면 "풀에서 발현" 표기). 정밀 출처(풀 엔트리별)는 v2(§19).
    - (능력치 요약은 왼쪽 리빌 아래로 이동 — 2026-10-20. HP/공격/방어/속도 막대, 영웅 상세의 막대 빌드 로직 재사용, 별도 행렬 없이 같은 계산.)
  - 하단: **"확인"** 버튼(= 닫기, 이미 컬렉션 등록됨) + "상세 보기"(일반 영웅 상세 overlay로 — 상세 열기 단일 지점 경유).
- NEW: 결과 화면은 **상세 열기가 아님** → NEW 유지(컬렉션에서 확인 전까지). "상세 보기"를 누르면 해제(§10.12 규칙 그대로). ※ 이전 초안의 "결과 상세가 열리는 순간 NEW 해제"는 폐기.
- 구현: 영웅 상세의 섹션 빌드 로직(능력치 막대·인자 이름 조회)을 공용 헬퍼로 추출해 두 화면이 공유(코드 중복 금지). `HeroDetailScreen`의 `resultBanner` 옵션은 **만들지 않음**(초판 폐기).

### 10.9 `CollectionScreen` 부모 선택 모드 (UE §15.2a)
- ctor 선택 인자 `CollectionPickArgs pick = null`(null = 기존 Browse):
  ```csharp
  public sealed class CollectionPickArgs
  {
      public string Title;                                 // "부모 선택"
      public string ExcludeHeroId;                         // 이미 고른 다른 부모 — 목록에서 제외
      public Func<HeroInfo, string> DisabledReason;        // null = 선택 가능, 문자열 = 회색 + 사유 라벨
      public Action<string> OnPicked;                      // 선택 시 호출 → 화면이 스스로 pop
  }
  ```
- 필터/정렬 로직(`CollectionQuery`) 그대로 + `ExcludeHeroId` 제외.
- 카드 바인딩 시 `DisabledReason(hero)` 평가 → `.pick-disabled`(흐림) + 사유 라벨("최종 세대" / "쿨다운 중"). 가상화 행 재사용 시에도 바인딩마다 재평가(UE 구현 정정 계승).
- 카드 탭: 선택 가능 → `OnPicked(heroId)` → `requestBack()`(pop) / 회색 → 무시.
- 교배 편성 팝업(`BreedingStartPopup`)이 `DisabledReason = h => AcquisitionText.Of(breeding.EvaluateParent(h))`를 넘긴다(시간 판정은 서비스 시계).

### 10.10 `AcquisitionText` (UI, static)
`AcquisitionFailReason` / `ParentEligibility` / `HeroGrade` → 한국어 문구. 예: `InsufficientTicket` → "티켓이 부족합니다", `NoEmptySlot` → "빈 슬롯이 없습니다", `ParentOnCooldown` → "쿨다운 중", `ParentGenerationLimit` → "최종 세대".

### 10.12 영웅 배지 — 컬렉션 NEW (사용자 결정 2026-10-13, A3 스모크 피드백)
> 문제: 획득 직후 컬렉션에서 어느 영웅이 새로 들어왔는지 알 수 없음. (`AcquireResultScreen`의 NEW = "처음 보는 캐릭터"와는 별개 — 이건 "아직 컬렉션에서 확인 안 한 영웅 인스턴스".)
- **데이터**: `HeroInfo.Badges`(int, 직렬화) + `[Flags] enum HeroBadge { None = 0, New = 1 }`(Data). 이전 세이브 = 0(배지 없음) — 마이그레이션 불필요.
- **배지마다 해제 기준이 따로**(사용자 요구): 배지 종류를 추가할 때 각자 부여 시점·해제 시점을 정의. 공통 API는 비트 단위로만 다룸 — 한 배지 해제가 다른 배지에 영향 없음.
  - `IHeroCollection` += `void ClearBadge(HeroBadge badge)`(전체 영웅에서 그 비트만 해제, 바뀐 게 있으면 세이브 섹션 미러 + `Changed` 1회) · **`bool ClearBadge(string heroId, HeroBadge badge)`**(A3.2 — 한 영웅의 그 비트만, 바뀌었으면 미러 + `Changed`, 반환 = 바뀜 여부) · `int CountWithBadge(HeroBadge badge)`. 모두 파일은 안 씀(호출자가 저장).
  - 부여: `HeroInfo.Badges |= flag`는 부여 주체가 Add 전에 설정.
- **NEW 규칙(v1 유일 배지)**:
  - **부여**: 획득 연산 커밋 시 — 가챠 `Pull` · 영입 `Claim`/`SkipAndClaim` · 브리딩 `Claim`(A4). `DebugStarterTeam`·디버그 지급은 부여 안 함.
  - **표시**: 컬렉션 카드에 NEW 배지(`.new-badge`, 결과 화면과 같은 스타일) + **로비 컬렉션 버튼에 개수 배지**(`CountWithBadge(New) > 0`일 때 숫자, `Heroes.Changed`에 갱신).
  - **해제(A3.2 개정, 사용자 2026-10-13)**: A3.1 "컬렉션을 나갈 때 일괄 해제"는 한꺼번에 사라져 당황스러움 → 폐기.
    - **그 영웅의 상세를 열면 그 영웅만 해제**: 상세를 여는 **모든 경로**(컬렉션 카드 · 획득 결과 카드 · A4 교배 결과)가 거치는 `LobbyEntry.OpenHeroDetail`에서 `ClearBadge(heroId, New)` → 바뀌었으면 저장 1회(try/finally). 컬렉션 카드는 `Changed`로 즉시 갱신.
    - **"NEW 모두 확인" 버튼**: 컬렉션 상단, `CountWithBadge(New) > 0`일 때만 표시 → `ClearBadge(New)` + 저장 1회.
    - 컬렉션을 닫아도 해제되지 않음. 부모 선택 모드(A4)도 열람만 하므로 해제 없음(상세를 열 때만 해제 규칙과 일관).
  - 구현: A3.1의 `clearNewOnClose`/`OnDispose` 일괄 해제 제거. `CollectionScreen`은 "모두 확인"용 `Action save`만 유지. 획득 결과 화면 카드는 영웅 NEW 알약을 숨김(자체 "처음 보는 캐릭터" NEW와 중복 방지 — `CollectionCardBinder.Bind(showHeroBadges)`).

### 10.11 `UiScreenCatalog` += 5 슬롯
`Gacha` · `AcquireResult` · `Recruit` · `Breeding` · `RecruitStartPopup`(A3.2) · **A5: `RecruitResult`(§10.4a)** · **A4: `TimedSlotRow` → `RecruitSlotCard`로 의미 변경(같은 슬롯·파일 이름 변경) + `BreedingSlotCard` · `BreedingStartPopup` · `BreedingResult`**. 사용자가 Inspector에서 드래그(§16).

---

## 11. 디버그 하니스 — `DebugAcquisition` (App/Debug, `#if UNITY_EDITOR`)

MonoBehaviour + `[ContextMenu]`(DebugBreed 패턴). Lobby 씬 아무 GameObject에 부착(⚠️ 사용자 배치).
- **Grant Currencies** — Gold +10000 · Gem +1000 · Ticket +10 · 모든 Essence 키 +30 → `Save()`.
- **Zero Gem / Zero All Currencies** — 보유량 전부를 `TrySpend`로 소진(지갑에 Set API 없음 — 정상 `Changed` 경로로 UI 갱신) → `Save()`. 재화 부족 상태 테스트용(A3 스모크 요청 2026-10-13).
- **Advance Clock +1h / +24h** — `OffsetClock.Advance` → 영입·브리딩 슬롯 완료 + 부모 쿨다운 해제를 대기 없이 검증.
- **Dump Gacha Pity** — `Log.Info` PityCount/RateUpCount.
- **Reset Gacha Pity** — 0/0 → `Save()`. (`internal GachaService.ResetPity()`, App IVT §2.2)

---

## 12. 라이프사이클 (Checklist §1)

```
[부트스트랩, BeforeSceneLoad — 1회]
  SaveService.Load → HeroCollection → DeckPresets → SceneFlow
  → OffsetClock → PlayerWallet(EnsureInitialized → Save) → Gacha / Recruit / Breeding (슬롯 정규화)
  → GameServices.Register      (서비스 = 앱 수명, 씬 로드와 무관)

[Lobby 씬]
  LobbyEntry.Start → LobbyScreen push (CurrencyBar 생성 ↔ Dispose)
   ├─ 가챠 → GachaScreen push ── Pull → AcquireResultScreen overlay push ── 카드 → HeroDetail overlay
   ├─ 영입 → RecruitScreen push (0.5s 폴링 Resume/Pause) ── 빈 카드 → RecruitStartPopup overlay → Start → pop / Skip·Claim → RecruitResultScreen overlay(A5)
   └─ 브리딩 → BreedingScreen push (0.5s 폴링)
          ├─ 빈 카드 → BreedingStartPopup overlay ── 부모 칸 → CollectionScreen(pick) push → 탭 → OnPicked → pop(팝업 복귀) ── Start → pop
          └─ Skip·Claim → BreedingResultScreen overlay ── "상세 보기" → HeroDetail overlay(OpenHeroDetail = NEW 해제)
  매치 시작 → SceneFlow.LoadMatch → 로비 화면 전부 DisposeAll (구독·폴링 해제)
  매치 종료 "로비로" → Lobby 재진입 → 새 화면 인스턴스 (슬롯 상태는 서비스·세이브에서 재구성)

[앱 종료/재시작]
  슬롯 = FinishTicks(UTC) 저장 → 재시작 후에도 실시간 진행 (UE 동일). OffsetClock 오프셋은 0으로 리셋.
```
- 씬 경계를 넘는 데이터 = 전부 서비스(앱 수명) + `SaveData`. 화면 간 전달 = ctor 인자/콜백만.

## 13. 이벤트 인벤토리 (Checklist §2)

| 이벤트 | 발행 지점(전 경로) | 구독자 (쌍) |
|---|---|---|
| `IPlayerWallet.Changed(CurrencyId)` | `TrySpend` 성공(가챠 티켓 / 영입 Gold / 브리딩 Gold+Essence / 스킵 Gem) · `Add`(초기 지급·디버그·v10단계 보상) — **값이 바뀐 재화마다 1회**, 실패·0 변화 경로는 미발행 | `CurrencyBar`(ctor↔Dispose) · `GachaScreen`/`RecruitScreen`/`BreedingScreen` 버튼 재평가(ctor↔Dispose via `Subscribe`) |
| `IHeroCollection.Changed` | 가챠 커밋(뽑은 수만큼) · 영입/브리딩 Claim(1회) — 기존 Add 경로 | `LobbyScreen`(대표 영웅) · `CollectionScreen`(목록) — 기존 |
| (없음) 슬롯 상태 | — | 0.5s 폴링(§10.6) |
| (없음) 천장 카운터 | — | `GachaScreen.OnShow` + Pull 직후 재조회 |
| `CollectionPickArgs.OnPicked` | pick 모드 카드 탭(선택 가능만) | `BreedingStartPopup` 람다 — 화면 수명 내 1회성 콜백(구독 아님) |

- 가챠 10연 = `Heroes.Changed` 10회 → 로비 `RefreshHero` 10회(가벼움, 로비는 가려진 상태). ⏸ 배치 Add API는 필요 시(§18).
- 초기 지급(`EnsureInitialized`)은 구독자가 생기기 전(부트스트랩)이라 이벤트가 있어도 무해.
- A5 `RecruitResultScreen`: 구독 없음(표시 전용, 생성 시 1회 바인딩). 닫기 3경로(확인 버튼 · 배경 클릭 · Esc→`UiRoot.HandleBack`)가 모두 같은 `Close`(pop) — 버튼 클릭은 `RegisterClick`(ctor↔Dispose 쌍).

## 14. 시스템 간 통신 (Checklist §3)

| 무엇 | 누가 → 누구 | 방식 |
|---|---|---|
| 서비스 핸들 | `LobbyEntry` → 각 화면 | `GameServices`에서 꺼내 **ctor 주입**(화면은 로케이터 미접근) |
| 뽑기/모집/교배 결과 | 서비스 → 화면 | **동기 반환값**(`*Outcome`) |
| 결과 → 결과 화면 | 화면 → `AcquireResultScreen`(가챠) / `RecruitResultScreen`(영입, A5) / `HeroDetailScreen` | ctor 인자(`AcquiredHero` 목록 / `AcquiredHero` + 태그 문구 / HeroId) |
| 부모 선택 | `CollectionScreen`(pick) → `BreedingScreen` | 콜백 `OnPicked(heroId)` |
| 남은 시간·스킵 비용·자격 | 서비스(`IClock`) → 화면 | 조회 API(`GetSlot`/`EvaluateParent`) |
| 재화 변화 | 지갑 → 재화 바/버튼 | C# 이벤트 |
| 영속 | 서비스 → `SaveService` | 연산 끝 `Save()` 1회 (§5.7) |

## 15. Mental Simulation (Checklist §4)

**A. 신규 유저 가챠 10연**
1. 첫 실행 → 부트스트랩: Wallet 섹션 없음 → 초기 지급(Ticket 1000, Gold 1000000, Gem 100000, Essence[General] 1000) → Save. 로비 상단 칩 4개 표시.
2. "가챠" → GachaScreen: 배너 1개, 천장 0/60, 10회 버튼 활성(티켓 1000 ≥ 10).
3. 10회 → `Pull(1,10)`: 9번째까지 R만 → 10번째 pool = SR+ 행(③) → SR 확정. 커밋: 티켓 −10(`Changed(Ticket)` → 재화 바 990, 버튼 유지) → 10명 Add → PityCount = 10. *← "SR도 천장 리셋?" → 아님, SSR만 리셋 → p=10 ✔︎*
4. AcquireResultScreen: 요약 "SR ×1 · R ×9", 같은 캐릭 반복 → 첫 등장만 NEW. footer "천장 10 / 60". *← "티켓 0인데 '다시' 버튼은?" → 빈 구멍 발견 → `againEnabled`(CanAfford)로 비활성 규칙 추가(§10.4 반영 ✔︎).*
5. 확인 → GachaScreen 복귀(`OnShow`가 천장 재조회 10/60) → ◂ 로비 → 대표 영웅 갱신(Heroes.Changed).

**B. 영입 → 스킵**
1. 영입 → 태그 "전사"+"공격적" → 모집 시작(Gold 500) → `Start`: 슬롯0, 캐릭터 1(SSR, 태그 일치 ×3) 확정, 시간 버킷 SSR → 86400 → Save. 슬롯0 "모집 중 23:59:59 · 💎 240 즉시"(젬 0 → 비활성).
2. DebugAcquisition Grant → 젬 1000 → `Changed(Gem)` → *wait, 행 버튼은 폴링 갱신 → 최대 0.5s 지연* → 허용(재화 이벤트로 즉시 재평가할 필요 없음, 폴링이 커버).
3. 스킵 → (수령 전 슬롯 태그 "전사 · 공격적" 계산) → `SkipAndClaim(0)`: 서비스가 비용 재계산 240 → Gem −240 → FinishNow → Claim → Add → Save → **RecruitResultScreen**(왼쪽 리빌 + "모집 태그: 전사 · 공격적", 오른쪽 능력치·인자, NEW 알약 = 처음 보는 캐릭터일 때만) → 확인 = pop → 영입 화면(슬롯0 빈 카드). *← "결과 화면에서 상세를 보려면?" → 능력치·인자가 이미 결과에 있음, 장비·가계도는 컬렉션에서(✅Q-A5-1).*
4. *wait, 앱을 모집 중에 끄면?* → FinishTicks 저장, 재시작 후 남은 시간 이어짐 ✔︎.

**C. 브리딩**
1. 브리딩 → 빈 카드 → 편성 팝업 → 부모1 칸 → 컬렉션(pick, Exclude 없음): 4세대는 "최종 세대", 방금 교배한 영웅은 "쿨다운 중" 회색. A 탭 → pop → 칸 "A". 부모2 칸 → Exclude=A → B 탭.
2. 교배 시작 활성(Gold 1000·에센스 3 충분) → `Start(A,B)`: BreedChild(seed) → 시간 = Time(1G)+Time(1G) = 2h → Gold/Essence 차감(`Changed` ×2) → A,B 쿨다운 8h → 슬롯0 PendingChild → Save. 부모 칸 초기화.
3. 바로 다시 부모 칸 → A, B가 "쿨다운 중" 회색 ✔︎ (서비스 시계 평가).
4. Debug +1h → 아직 Running(1h 남음, 💎 10) / +24h → Ready → "수령" → Claim → Add(자식) → BreedingResultScreen("새로운 후계자 탄생!", 큰 가계도에 A/B → 자식, 상속 태그 색 띠; NEW는 "상세 보기"를 열 때 해제). 닫기 → 브리딩 화면, 슬롯0 빈 슬롯.
5. *wait, 교배 시작~수령 사이 부모 A를 다른 경로로 잃으면?* → v1에 영웅 삭제 경로 없음; 자식은 이미 PendingChild에 스냅샷 보유 → 무관 ✔︎.
6. *wait, +24h 후 부모 쿨다운도 풀림?* → 같은 OffsetClock → 풀림 ✔︎ (일관성 의도).

**D. 매치 왕복** — 영입 진행 중 매치 시작 → Lobby 화면 Dispose(폴링 정지) → 매치 → 로비로 → 새 LobbyScreen → 영입 화면 열면 서비스에서 남은 시간 재구성 ✔︎.

## 16. 단위 테스트 계획 (EditMode)

| 묶음 | 핵심 케이스 |
|---|---|
| `PlayerWalletTests` | 초기 지급 1회(재생성 시 재지급 없음) · TrySpend 원자성(일부 부족 → 전무) · Changed 발행 재화/횟수 · 미지 에센스 키(Add 거부, 세이브 보존) · 라운드트립(JsonUtility) |
| `SlotTimerTests` | 상태 3종 경계(now == Finish → Ready) · Remaining ≥ 0 · SkipGemCost(0 / 59분 → 1h / 정확히 2h → 2h / 2h+1s → 3h) |
| `WeightedPickTests` | 결정성(같은 시드 = 같은 결과) · 0 가중치 제외 · 합 0 → -1 · 분포 근사(10만 회, 허용 오차) |
| `GachaServiceTests` | 티켓 부족 → 상태 불변 · 60 천장 정확 발동 · 120 천장 우선 · RateUp 행 없음 → SSR 폴백 · 10연 보장(9번 R 강제 데이터) · 카운터 갱신 · NEW 판정(연산 내 중복) · 저장 1회 |
| `RecruitServiceTests` | 태그 검증(초과/중복/미지/0개) · 태그 편향 분포 · 등급별 시간 버킷 · Start 시점 확정(Claim이 같은 캐릭) · Skip 비용·젬 부족 · 슬롯 정규화(초과 사용 중 슬롯 보존) |
| `BreedingSlotServiceTests` | 자격 우선순위(세대 > 쿨다운) · 자원 부족 사유 순서 · Start 커밋(쿨다운 양친·자원·PendingChild) · 시간 합산 · Claim 후 컬렉션 · 손상 슬롯 로드 방어 · 시드 동일 → 자식 Genetic 동일 |
| `HeroBadgeTests` (A3.1) | 획득 3경로 NEW 부여 / 스타터 미부여 · `ClearBadge(New)`가 다른 비트 보존 · 바뀐 게 없으면 `Changed`·저장 없음 · `CountWithBadge` · 세이브 라운드트립 · 이전 세이브(필드 없음) = 0 |
| `RecruitScreen`/슬롯 선택 (A3.1) | `Start(slot, tags)` 선택 슬롯 지정 · 사용 중 슬롯 `SlotBusy` · 기본 선택 규칙(완료 → 빈 → 0) · `RecruitSlotView.TagTokens` 노출 · 진행 중 결과 비노출 |
| 영입 팝업·카드 (A3.2) | 빈 카드 클릭 → onEmptyClicked(i) · 진행/완료 카드 본문 클릭 무동작 · 팝업 시작 성공 → 팝업 닫힘 + 그 슬롯 진행 중 · 막힘 → 버튼 흐림 + 누르면 사유 토스트(`Start` 미호출) · 실패 → 팝업 유지 + 실패 토스트 · 태그 선택이 다음 팝업에 유지 · `ClearBadge(heroId, New)` 단건 해제·다른 영웅/비트 보존 · 상세 열기 경로가 NEW 해제 + 저장 · "모두 확인" 버튼 표시 조건 |
| `CollectionPickTests` | Exclude 제외 · DisabledReason 회색 카드 탭 무시 · OnPicked 1회 |
| `GameBootstrapTests` | 신규 서비스 등록 · 기존 세이브(Wallet 없음) 초기 지급 |
| `UxmlTemplateTests` | 신규 UXML 4 + 컴포넌트 1 파싱(비어 있지 않음) · A5: `RecruitResult.uxml` |
| `RecruitResultScreenTests` (A5) | 일반 `VisualElement` 트리로 바인딩: 이름·등급·G·Lv·클래스·태그 문구 채움 · `IsNew` false → NEW 알약 숨김 · 태그 0개 = "태그 없음" · 영웅이 Heroes에 없음 → 예외 없이 "?" + 경고 · 확인/배경 → `Close` 1회 · 능력치 행 4 + 클래스 보정 행 생성 · 풀 행 수 = 풀 엔트리 수(`HeroDetailSections.BuildPool` 공유 — 영웅 상세 기존 테스트 유지) |

시간은 전부 가짜 `IClock`, 시드는 고정 — 실시간 의존 테스트 없음.

## 17. 구현 슬라이스 (사용자 1A — 기능 단위 4개, 각 끝 = CLI 검증 + Play Mode 스모크)

| 슬라이스 | 내용 | 스모크 | 모델 제안 |
|---|---|---|---|
| **A1 기반** | Data 타입/세이브 섹션 · CSV 변경(Grade 이관·EssenceTypeTable·신규 키) + 임포터/검증기 · `IClock`/`OffsetClock` · `PlayerWallet` · `MetaRng`/`WeightedPick`/`SlotTimer`/`AcquisitionTuning` · `GameServices`/부트스트랩 · `CurrencyBar` · 로비 재화 칩 · `DebugAcquisition` · asmdef | 로비 칩 4개 · Grant → 즉시 갱신 · 재시작 후 유지 · 컬렉션 등급 필터가 SSR/SR/R 반영 | Sonnet / Sonnet |
| **A2 가챠** | `GachaService` · `GachaScreen` · `AcquireResultScreen` · 로비 가챠 버튼 | 로비 → 가챠 → 10연 → 결과(NEW·요약) → 컬렉션 반영 · 천장 표시 | **Opus / Opus**(가중 추첨·천장 경계 = CLAUDE.md "weighted pick" 승격 기준) |
| **A3 영입** | `RecruitService` · `TimedSlotRow` · `RecruitScreen` · 로비 영입 버튼 | 태그 → 모집 → 타이머 → +24h → 수령 / 스킵 즉시 수령 · 재시작 후 타이머 유지 | Sonnet / Sonnet |
| **A3.1 영입 UI 개정 + NEW 배지** (A3 스모크 피드백) | 영입 화면 좌우 2단(목업 10) · 슬롯 선택 + 우 상세 패널 · `Start(slot, tags)` · `RecruitSlotView.TagTokens` · `HeroBadge`/`ClearBadge`/`CountWithBadge` · 가챠·영입 커밋 NEW 부여 · 컬렉션 카드 NEW + 나갈 때 해제 · 로비 컬렉션 버튼 개수 배지 | 슬롯 클릭 선택·상태별 우 패널 · 선택 슬롯에 시작 · 가챠/영입 후 컬렉션 NEW 표시 → 나갔다 오면 해제 · 로비 배지 숫자 · 재시작 후 NEW 유지 | Sonnet / Sonnet |
| **A3.2 영입 팝업 + NEW 해제 개정** (A3.1 스모크 피드백) | 영입 화면 = 슬롯 카드 3장(목업 06 틀) + `RecruitStartPopup`(overlay) · 슬롯 선택 제거 · `TimedSlotRowView` onEmptyClicked · `ClearBadge(heroId, badge)` · 상세 열기 시 NEW 해제(`LobbyEntry.OpenHeroDetail`) · 컬렉션 "NEW 모두 확인" · 나갈 때 일괄 해제 제거 · 카탈로그 += `RecruitStartPopup` | 빈 카드 → 팝업 → 시작 → 진행 카드 · 진행 카드에 고른 태그 · 상세 열면 그 영웅만 NEW 해제 · 모두 확인 · 컬렉션 닫아도 NEW 유지 | Sonnet / Sonnet |
| **A5 영입 결과 리빌** (§10.4a, 리스킨 피드백 2026-10-20) | `RecruitResultScreen` + `RecruitResult.uxml` + 전용 USS 몇 개 · `HeroDetailSections.BuildPool` 추출(영웅 상세 공유) · `RecruitScreen` 수령/스킵 → 태그 문구 계산 후 새 화면 push · `RecruitScreenArgs`/`LobbyEntry`/`UiScreenCatalog` += `RecruitResult` 슬롯(사용자 Inspector 드래그) · 테스트 | 영입 수령 → 1명 리빌(왼쪽 그림·이름·태그, 오른쪽 능력치·인자, 스크롤 없음) → 확인 / 스킵도 같은 화면 · 가챠 1회·10회는 기존 그리드 · 영웅 상세 인자 풀 표시 그대로 | Sonnet / Sonnet |
| **A4 브리딩** (§10.6~§10.8 A4 개정) | 카드 로직/템플릿 분리(`TimedSlotRow.uxml` → `RecruitSlotCard.uxml`, `BreedingSlotCard.uxml` 신규) · `BreedingResultScreen`(07b, 가계도 전면·상속 강조, 상세 섹션 빌드 헬퍼 추출) · `IBreedingSlots`/`BreedingSlotService`(`Start(slot, p1, p2)`, 부모 Id 저장, 커밋 예외 안전, 자식 NEW) · `BreedingDataValidator`(교배 상수·세대 시간·에센스 키 검증, §6.4 패턴) · `BreedingScreen`(슬롯 카드 — `TimedSlotRowView` 공용) + `BreedingStartPopup`(목업 07 가로 3분할) · `CollectionScreen` pick 모드(§10.9) · 로비 브리딩 버튼 · 카탈로그 += Breeding·BreedingSlotCard·BreedingStartPopup·BreedingResult (TimedSlotRow → RecruitSlotCard) | 빈 카드 → 편성 팝업 → 부모 칸 → 컬렉션 pick(회색 사유·다른 부모 제외) → 교배 시작 → 진행 카드(부모 이름) → 쿨다운 회색 확인 → +24h → 수령 → 교배 결과 화면(가계도·상속 태그) → 상세 보기 · 즉시 완료 · 재시작 유지 | Sonnet 구현 / **Opus 리뷰**(세이브 원자성·부모 객체 변경·교배 결정성 경로) |

> 각 슬라이스 GO 시 모델 재확인. A1 착수 시 asmdef 변경(§2.2) 승인 필요.

## 18. Open Questions (Checklist §5)

**차단 항목: 없음** (A4 검토 2026-10-13 — Q-A4-1·2 확정). 아래 ⏸는 decide-by 조건부 유예.

- ✅ **Q1 영입·브리딩 "시작" 버튼 위치**(사용자 2026-10-12): 목업대로 하단 단일 버튼 + 첫 빈 슬롯 자동 배정 → **개정(사용자 2026-10-13, A3 스모크)**: 모든 슬롯 선택 가능 + 우 패널이 선택 슬롯 상세(빈=태그·시작 / 진행=고른 태그·남은 시간·즉시 완료 / 완료=수령), 시작은 **선택된** 빈 슬롯에(§10.5). → **재개정(사용자 2026-10-13, A3.1 스모크 → A3.2)**: 반으로 나눌 의미가 약함 → 슬롯 카드 3장(목업 06 틀) + 빈 슬롯 클릭 시 모집 팝업, 슬롯 선택 개념 폐기(§10.5).
- ✅ **Q11 컬렉션 NEW**(사용자 2026-10-13): 획득 시 부여, **컬렉션 화면을 나갈 때 일괄 해제**, 로비 컬렉션 버튼에 개수 배지. 향후 다른 배지는 **각자 별도 해제 기준**(§10.12).  → **해제 규칙 개정(사용자 2026-10-13, A3.2)**: 일괄 해제는 당황스러움 → 상세를 열면 그 영웅만 해제 + 컬렉션 "NEW 모두 확인" 버튼, 닫아도 유지(§10.12).
- ✅ **Q2 픽업(120) 카운터 리셋**(사용자 2026-10-12): **가챠 뽑기 결과가 픽업 캐릭터이면 0** — 일반 확률로 당첨되든 120 확정으로 나오든 동일. 영입·교배·디버그로 같은 캐릭터를 얻는 것은 카운터와 무관. (UE = 120 도달 시에만 리셋 → 확률 당첨 후에도 120에 또 확정되던 문제 해소.)
- ✅ **Q3 CharacterTable 등급 잠정값**(사용자 2026-10-12): §3.1 표대로(1 SSR · 2/3 SR · 4/5 R). 스타터가 SSR·SR이 되는 점 수용.
- ⏸ **Q4 태그 편향 중첩**: v1 = 일치 태그 수와 무관하게 1배수. 클래스+성격 둘 다 맞으면 더 올릴지 → **decide-by**: 영웅 풀 확장(밸런스 사이클).
- ⏸ **Q5 잠정 수치** — `Recruit_Max_Tags` 3 · 스킵 젬 단가 10/h(영입·브리딩) · 쿨다운 8h · 영입 Weight · 시간 버킷 → **decide-by**: 경제 밸런스 기획.
- ⏸ **Q6 `DebugStarterTeam` 제거** — 가챠가 생겼지만 매치 테스트 편의로 유지 → **decide-by**: 10단계(보상) 또는 신규 유저 온보딩 설계 시. → **10단계 검토(2026-10-14)에서 유지 확정, `rewards-season.md` Q5로 이관**(튜토리얼 시작 영웅 5명 지급 시 대체).
- ⏸ **Q7 `UserId` → PlayerInfo 승격**(hero-data-model §5 예고): 지갑은 UserId를 다루지 않으므로 `SaveData.UserId` 유지 → **decide-by**: v2 계정/백엔드.
- ⏸ **Q8 컬렉션 Add 배치 API**(10연 = Changed 10회) → **decide-by**: 결과 연출에서 프레임 스파이크가 관측되면.
- ✅ **Q-A4-1 진행 중 브리딩 카드에 부모 이름 표시**(사용자 2026-10-13) — **표시**, 카드가 넓어져야 하므로 브리딩 전용 카드 템플릿(§10.6)(부모는 입력이지 결과가 아님 — 영입 카드가 고른 태그를 보여주는 것과 같은 기준. 자식은 계속 비노출). UE §15.4는 부모·자식 모두 비노출.
- ✅ **Q-A4-2 교배 팝업 부모 기억**(사용자 2026-10-13) — **기억**(화면 수명 동안, 시작 성공 시 비움 — 영입 태그 기억과 동일). 기억된 부모가 그새 자격을 잃으면 칸 유지 + 사유 + 시작 비활성.
- ⏸ **Q10 영입 슬롯 저장된 CharacterId가 데이터에서 사라진 경우**(A3 리뷰 2026-10-13): 현재 = Claim/Skip이 `DataError`로 거부(상태 무변경) → 슬롯이 영구 점유되고 지불한 Gold 손실. 복구안 후보: 환불+슬롯 비우기 / 개발용 강제 비우기 → **decide-by**: 캐릭터 데이터 삭제·교체가 실제로 생기는 시점(v2 라이브 데이터 운영 전). 브리딩 슬롯의 손상 PendingChild(§8.4 = 슬롯 비움 + Error)와 정책 통일 검토.
- ⏸ **Q9 에센스 종류별 색/아이콘** → **decide-by**: 두 번째 에센스 종류 추가 시(ADR 2026-10-12).
- ✅ **Q-A5-1 영입 결과에 "상세 보기"·"다시"**(사용자 2026-10-20, 시안 N절) — **없음**. 확인 하나. 능력치·인자가 결과에 이미 있고, 장비·가계도는 컬렉션 → 상세에서.
- ✅ **Q-A5-2 가챠 1회 결과 배치**(사용자 2026-10-20) — **기존 카드 그리드 유지**(10연과 같은 화면, "다시" 반복 흐름 유지). 1명 리빌은 영입만.
- ✅ 슬라이스 = 기능 단위 4개(1A) · 스킵 통일 + 즉시 수령(2A) · 등급 단일 출처 = CharacterTable(3A) · 에센스 다종 데이터 정의(design 개정) — 사용자 2026-10-12.

## 19. Spec 동기화 대상 (같은 사이클 정정)
- `docs/specs/static-data-pipeline.md` — EssenceTypeTable 등록 · Grade 열 제거 · 신규 상수.
- `docs/specs/genetics-breeding.md` §1·§14 — 9단계 위임 항목 완료 표시(BreedingSlotService 링크).
- `docs/specs/hero-data-model.md` — UserId 승격 ⏸(Q7), CreateFirstGen 호출자 = Gacha/Recruit.
- `docs/specs/meta-ui.md` §5.3·§6 — 로비 재화 칩·버튼 활성, 컬렉션 pick 모드, 상세 배너.
- `docs/specs/match-flow.md` — DebugStarterTeam 유지(Q6).
- `docs/migration/unreal-to-unity.md` §7 9단계 — spec 링크.
- UE `docs/specs/hero-acquisition.md` · `meta-cycle.md` §15 — 상단에 "SUPERSEDED → acquisition.md" 표기.

## 20. v2+ 백로그
- **v2**: 보석 현금 구매 · 보석→티켓 구매(목업 💎 가격) · 한정 배너 전용 티켓 · 다중 배너 데이터 + 기간 · 서버 시간 권위(시계 조작 방지) + 결과/시드 서버 발급 · 가챠/영입 풀 분리 검증(풀 확장 시) · 교배 미리보기(예상 등급·세대·확률, 목업 06/07) · 상속 출처 색 · SSR 결과 연출(카드 샤인·리빌 애니메이션) · 배치 Add.
- **v2+**: 중복 → 돌파 → 돌파 재화 → 상점 · 에센스 종류별 획득 경로·비용 연동 · 영입 태그 심화(스카우팅).

---

## 구현 상태
- 2026-10-12: 초안 → 검토 완료(Q1~Q3 확정). A1 GO(asmdef Meta += Hero·Genetics 승인, Sonnet 구현/리뷰).
- 2026-10-12: **A1 구현** — Sonnet implementer/reviewer(BLOCKER 0, MED 1·LOW 1 반영: 초기 지급 전부-또는-전무 §4.4, CharacterTable.Grade 값 검증). CSV 재임포트 + **CLI 컴파일·EditMode 전건 통과(exit 0)** → **Play Mode 스모크 통과**(2026-10-13: 재화 칩 4개 · Grant 즉시 갱신 · 재시작 유지 · 등급 필터). static-data-pipeline §3 동기화.
- 2026-10-13: **A2 구현** — Opus implementer/reviewer. 구현 중 발견: `HeroCollection.Add`가 세이브 섹션을 갱신 안 해 획득 영웅 누락 → 근본 수정(Add/Remove 즉시 미러, hero-data-model §4.2). 리뷰 HIGH(천장 대상 행 없음 시 SSR 확정 폭주) → 사용자 결정: 폴백 = 보장 소모(리셋) + 매번 Error 로그 + `GachaDataValidator`(§6.4, 임포트·부팅·배포 데이터 게이트 테스트). CSV 재임포트 + **CLI 컴파일·EditMode 전건 통과(exit 0)** → **Play Mode 스모크 통과**(소환 화면·10연 결과·NEW·컬렉션 반영·재시작 후 영웅/티켓/천장 유지·디버그 메뉴).
- 2026-10-13: **A3 구현** — Sonnet implementer/reviewer(BLOCKER/HIGH 0). `RecruitDataValidator`(§7.4) 추가. 리뷰 MED 반영: 수령/뽑기 커밋 예외 안전(상태 변경 → Add → `finally` Save, 가챠 동일), 저장 횟수·Id 순서·스킵 DataError·행 클릭 테스트, `SaveService.Save()` virtual(테스트 seam). MED-2(저장 캐릭 소실 슬롯) → ⏸Q10. **CLI 컴파일·EditMode 전건 통과(exit 0)** → **Play Mode 스모크 통과**. 스모크 피드백 3건(슬롯 선택 불가 · 목업과 다른 레이아웃 · 컬렉션 NEW 없음) → A3.1.
- 2026-10-13: **A3.1 구현** — 영입 화면 좌우 2단(목업 10) + 슬롯 선택·우 상세 패널 + `Start(slot, tags)` + `HeroBadge`/컬렉션 NEW(나갈 때 해제)·로비 개수 배지. Sonnet implementer/reviewer → 리뷰 HIGH(카드가 높이를 안 채움)·MED 2 직접 반영. CLI 통과 → Play Mode 스모크 통과. 스모크 피드백 2건(반으로 나눈 화면 의미 약함 · NEW 일괄 해제 당황) → A3.2.
- 2026-10-13: **A3.2 구현** — 영입 = 슬롯 카드 3장(목업 06 틀) + `RecruitStartPopup`(overlay, 태그 기억·prefill) · NEW = 상세 열면 그 영웅만 해제(`HeroBadgeActions`, `LobbyEntry.OpenHeroDetail` 단일 지점) + 컬렉션 "NEW 모두 확인" · 일괄 해제 제거. Sonnet implementer/reviewer(BLOCKER/HIGH 0, LOW 2 반영: 사용 수 표시는 설정 슬롯만 · 배지 해제 예외가 상세 열기를 막지 않음). CLI 통과 → Play Mode 스모크 통과.
- 2026-10-13: **A4 구현** — 카드 로직/템플릿 분리(`RecruitSlotCard` git mv, `BreedingSlotCard` 넓은 캡슐 카드) · `BreedingSlotService`(+`BreedingDataValidator`) · 브리딩 화면 + 편성 팝업(목업 07) + 컬렉션 pick 모드 · `BreedingResultScreen`(07b, 큰 가계도·상속 태그, `HeroDetailSections` 추출) · 로비 브리딩 버튼. Sonnet 구현 / Opus 리뷰(BLOCKER/HIGH 0) → MED·LOW 반영(쿨다운 영속 테스트, 자식 Id 중복 사전검사, TrySpend 후 커밋 예외 안전 — 영입 포함, 완료 라벨 화면 지정) + spec §12·§13·§15·§17 정정. **CLI 컴파일·EditMode 전건 통과(exit 0)** → 스모크 피드백 4건 USS 반영(가계도 영역 확대·자식 노드 찌그러짐, 선택 불가 사유 선명하게, 편성 팝업 가운데 폭 축소, 브리딩 카드 고정 높이) → **Play Mode 스모크 통과. 9단계 완료.**
