# 매치 흐름 (Match Flow) — 구현 명세 [Unity]

> 작성: 2026-09-17. **migration §7 5단계** ("매치 흐름").
> 선행: 4단계 `combat-sim-core.md`(순수 C# 결정성 sim, `CombatSimulation.Tick()`/`RunToEnd()`/`Elapsed`, 이벤트 미발행 §6.6). 이 단계가 그 헤드리스 sim을 **Scene에서 실시간·시각화·다중 라운드**로 구동한다.
> 재활용: `docs/design/02-systems/combat.md` §1(매치 흐름)/§4(라운드 구조)/§11(매치 상태 흐름). 데이터 계층 `EnemyPreset`(이미 이식됨, `enemy-preset.md`)·ConstantTable 매치 키(이미 존재).
> 기반 결정: 순수 C# 결정성 sim(ADR 2026-09-08) / uGUI HP바 프리팹(ADR 2026-09-10) / Scene 매니저 + C# 서비스(ADR 2026-09-08).
> Release Stage: **MVP (v1)**.

---

## 0. 범위 (Scope)

이 단계는 **헤드리스 sim을 "관전 가능한 매치"로 만드는 최소 수직 슬라이스**다. 4단계 sim은 1라운드를 헤드리스로 완주할 뿐 Scene도, 시각화도, 다중 라운드도 없다. 5단계가 그 위에 Scene 상태머신 · 프레임 틱펌프 · GameObject 시각화 · HP바 · 관전 카메라 · 다중 라운드 HP 누적을 얹는다.

### ✅ 포함
- **Match Scene**(프로젝트 최초 Scene) + Scene 상태머신 `MatchController` (design §11 v1 축소판) (§2)
- **매치 어셈블리** — 플레이어 팀(HeroCollection) + 적 팀(EnemyPreset, `MatchSeed`로 선택) → `HeroCombatant` 리스트 (§3)
- **틱루프 프레임 펌핑** — 고정 dt sim을 프레임마다 N회 Tick, 배속(1x/2x/4x) = 프레임당 Tick 횟수 (§4)
- **다중 라운드 HP 누적** — 같은 `HeroCombatant` 재사용, 라운드마다 새 `CombatRng.ForRound`, 라운드 사이 HP·사망 유지 (§5)
- **sim ↔ View 결합** — `ISimObserver` 콜백 인터페이스(이산 전투 순간) + 공유 참조 폴링(연속 상태) (§6)
- **`HeroView`**(GameObject) — combatant Position 읽어 이동/Facing, 사망 처리 (§7)
- **프리팹 HP바**(uGUI 월드스페이스 빌보드, `HpBarView`, ADR 2026-09-10) (§8)
- **관전 카메라**(Cinemachine + Group Framing — 전투 전체 자동 프레이밍) (§9)
- **최소 매치 HUD**(uGUI: 라운드#/타이머/배속) (§10)
- **디버그 매치 진입**(Lobby 없음 → in-Scene 런처) (§11)
- 결정성 재현 EditMode 단위 테스트 (§13)

### ❌ 범위 밖 (경계 유지 — 다른 단계)
- **3계층 AI**(작전슬롯/역할/팀지침 + WeightedPick) → **6단계**. 이 단계 sim은 4단계 최근접 타겟팅 그대로. EnemyPreset의 역할 3축 컬럼은 **캐리하되 sim이 소비 안 함**(6단계에서 소비).
- **실제 포메이션 자유배치 드래그 UI · 30초 전술편집 UI · 밴픽 · 방어자 setup 노출** → **8단계 메타 UI**. 이 단계 라운드 사이 = **자동 진행 stub**, 배치 = **코드 배치**.
- **보상/승점/랭크포인트 정산** → **10단계**. 이 단계 `RoundResult`/누적 HP는 표시·디버그용.
- **DoT/버프/디버프/스킬** → 스킬 소스(유전 발현) 도입 이후. sim 틱루프의 누적기 자리(§6.5 sim-core)만 문서화.
- **NavMesh 경로탐색** → v2. v1은 직선 이동(design §5.3).
- **캐릭터별 실 메시/애니메이션** → 아트 단계. 이 단계 `HeroView`는 **플레이스홀더 프리팹**(캡슐 + 팀/클래스 색). `CharacterData.SpawnClassKey`는 향후 메시 매핑용으로 보존만.
- **Lobby ↔ Match 정식 핸드오프**(영속 서비스로 MatchRequest 전달) → **8단계**. v1은 in-Scene 디버그 런처.

---

## 1. 아키텍처 & 어셈블리

### 1.1 코드 배치

| 코드 | 어셈블리 | UnityEngine | 비고 |
|---|---|---|---|
| `ISimObserver`(인터페이스) | **Combat**(기존) | **없음** | sim이 호출 → sim 계약. 순수 C#(struct/POCO 인자). 서버 재시뮬 시 `null` 주입 = 무비용 |
| `CombatSimulation` 수정(observer 주입 + `Result`) | **Combat**(기존) | 없음 | §6.1 |
| `CombatantFactory.CreateFromCharacter` 오버로드 | **Combat**(기존) | 없음 | 적 개체(HeroInfo 없음) 조립 §3.4 |
| `MatchController`(상태머신+라운드 루프+HP 누적)/`MatchState`/`MatchConfig`/`MatchSetup`/`MatchAssembler`/`MatchViewObserver`/`HeroView`/`HpBarView`/`SpectatorCameraRig`/`MatchLauncher`/`MatchHud`/`DebugStarterTeam`/`SimWorld` | **`FantasyManager.Match`**(신규 asmdef) | 있음 | Scene 런타임 MonoBehaviour + 어셈블리 헬퍼 |

### 1.2 신규 asmdef `FantasyManager.Match` ⚠️ 승인 필요
```
Assets/_Project/Scripts/Match/FantasyManager.Match.asmdef
  references: FantasyManager.Data, FantasyManager.Core, FantasyManager.Combat,
              Unity.Cinemachine (관전 카메라), Unity.TextMeshPro (HUD TMP)
  (UnityEngine 참조 허용 — MonoBehaviour. UnityEngine.UI는 auto-reference라 명시 불필요.
   TextMeshPro는 auto-reference 아님 → 명시 필요, 누락 시 CS0246. 2026-09-17 컴파일에서 확인.)
```
- 그래프 위치: `Combat`(+Data+Core) 위. `App`/`UI`와 형제. **어떤 asmdef도 Match를 참조하지 않음**(단방향, 최상위 소비자).
- CLAUDE.md 규칙: **신규 asmdef는 사용자 승인 후 생성**. 참조 배선(위 3개)도 함께.
- **HUD 위치 결정**(확정 2026-09-17): CLAUDE.md 컨벤션상 매치 HUD(uGUI)는 `UI` asmdef 소관이나, **v1 HUD는 순수 표시뿐**(전술편집 화면은 8단계 별도라 Match 포함이 컨벤션과 상충 없음 — 사용자 규칙 "순수 HUD면 Match 포함 OK") → `MatchHud`를 **Match asmdef에 자체 포함**. `UI` asmdef 성숙(8단계) 시 opportunistic 이관(그때 `UI`가 `Match` 참조).

### 1.3 EditMode 테스트 asmdef 수정 ⚠️ 승인 필요
`MatchAssembler`(순수 static)를 헤드리스로 검증하려면 EditMode 테스트 asmdef(`FantasyManager.Tests.EditMode`)에 `FantasyManager.Match` 참조 1줄 추가. (Combat 수정분 테스트는 기존 참조로 충분 — 추가 불필요.)

### 1.4 UnityEngine-free 계약 유지
`ISimObserver`·`CombatSimulation`·`CombatantFactory`는 계속 `using UnityEngine` 없음(sim = 클라/서버 공유 계약, sim-core §1). 인자는 `HeroCombatant`(class)·`AttackResult`/`RoundResult`(struct)뿐 — 전부 UnityEngine-free. View 결합은 **인터페이스 경유**라 Combat이 Unity 타입을 몰라도 된다.

---

## 2. 매치 상태 머신 (`MatchController`)

design §11을 v1으로 축소. 밴픽·방어자노출·실전술편집 제거, 라운드 사이 = 자동 stub.

### 2.1 상태 (`MatchState` enum)
```
Booting        // 런처가 어셈블 중 (HeroView/HP바/카메라 배치)
RoundInProgress// 라운드 진행 — 프레임마다 sim.Tick() 펌핑 (§4)
RoundEnd       // 라운드 종료 짧은 정산 표시(누적 HP) — 짧은 딜레이(ConstantTable 없음, 코드 상수 ~1.5s)
TacticEdit     // design §11의 30초 전술편집 자리 — v1은 stub(자동 진행, §2.3)
MatchEnd       // 매치 종료 — 승부/누적 HP 표시, 정지
```
> `TacticEdit`는 **상태로 존재**하되 v1은 편집 UI 없이 자동 통과. 6단계 AI + 8단계 UI가 이 상태에 편집 흐름을 채운다. (자리를 남기는 이유 = 나중에 상태 추가로 흐름이 바뀌지 않게.)

### 2.2 전이
```
Booting ──(어셈블 완료)──► RoundInProgress(round 0)
RoundInProgress ──(sim.Tick()==true)──► RoundEnd
RoundEnd ──(정산 딜레이 경과)──► 판정:
    ├ 한쪽 전멸(RoundResult.Reason==TeamWiped)                → MatchEnd   // design §4.3 즉시 종료
    ├ 마지막 라운드(round+1 >= Match_MaxRounds)                → MatchEnd
    └ 그 외                                                   → TacticEdit
TacticEdit ──(Match_TacticEdit_Seconds 경과 or 즉시 stub)──► RoundInProgress(round+1)
MatchEnd  ──(정지)  // v1: 로비 없음 → 종료 표시 후 대기. 재시작은 런처 재진입(디버그)
```
- **한쪽 전멸 즉시 종료**(design §4.3): `TeamWiped`면 남은 라운드 무의미(부활 없음) → MatchEnd 직행.
- 각 상태 진입/종료 로그(`Log.Match`) — smoke test 관전.

### 2.3 라운드 사이 = 자동 진행 stub (사용자 결정 2026-09-17)
`RoundEnd` → 짧은 정산 표시(누적 HP) → `TacticEdit`(즉시/짧은 카운트다운) → 다음 `RoundInProgress` 자동 시작. **편집 상호작용 없음.** `Match_TacticEdit_Seconds`(=30) 상수는 존재하나 v1 stub 대기는 **`[SerializeField]` 값(잠정 2s)**으로 Play Mode 페이스 조절(§12). 실 30초 편집은 8단계.

---

## 3. 매치 어셈블리 (`MatchAssembler`, Match asmdef, 순수 static)

locator-free: `IGameDataProvider`+`IHeroCollection`를 인자로 받음(1단계 규칙, `CombatantFactory` 선례).

### 3.1 시그니처
```
static class MatchAssembler:
    static MatchSetup Build(IGameDataProvider data, IHeroCollection heroes, int matchSeed, MatchConfig cfg)
```
`MatchSetup`(POCO): `List<HeroCombatant> Team0`(플레이어), `List<HeroCombatant> Team1`(적), `int MatchSeed`, `MatchConfig`(MaxRounds/RoundLength/TickRate). 초기 배치 좌표는 각 `combatant.Position`에 담겨 라운드 0 spawn에 쓰임 — **라운드 사이 리셋 없음**(위치 이어서 재개, §5.2).

### 3.2 플레이어 팀(Team0)
- `heroes.GetAll()`에서 앞 **최대 5명**(design §2: 매치당 5명). 덱/밴픽 선택은 8단계 — v1은 컬렉션 앞 순서.
  - **8단계 갱신(meta-ui §3.3/§8.7)**: 이 경로는 `LineupDefaults.AutoFill`(결정적 순서 = 획득순, 같은 코드 배치 좌표) 경유로 재구현 — 결과 동일. 프리셋/편성 draft는 신규 오버로드 `Build(data, heroes, lineup, seed, cfg, stance)`가 소비. 적 선택은 공개 `PickEnemyPreset(data, seed)`.
- **컬렉션을 항상 정상 경로로 읽는다**(사용자 결정 2026-09-17 = B). 어셈블러엔 빈-컬렉션 특수분기 없음(빈 컬렉션이면 Team0 빈 리스트 반환 — 지급 책임은 진입 단계).
- **디버그 스타터 지급**(§11 `DebugStarterTeam`): 지금은 영웅 획득 경로(가챠/영입/브리딩=9단계)가 없어 신규 세이브 컬렉션이 0명 → 매치 테스트 불가. 별도 디버그 유틸이 `CharacterTable` 앞 N개로 `HeroInfo.InitializeFirstGen`(Data-layer, Hero asmdef 의존 없음 — `CharacterData.Initial{Personality,BasicSkill}Id` 사용)를 만들어 `GameServices.Heroes.Add`+세이브 **1회 지급** → 이후 컬렉션이 채워짐. 9단계 가챠가 이 자리를 대체. (어셈블러가 아니라 진입 단계 책임 — 관심사 분리.)
- 위치: `Match_PlayerZone_{XMin,XMax,YMin,YMax}` 안에 **코드 배치**(세로 등간격 라인). 자유배치 드래그는 8단계.

### 3.3 적 팀(Team1) — EnemyPreset 소비 (사용자 결정 2026-09-17)
데이터 계층은 **이미 이식됨**(`EnemyPresetData`/`GetEnemyPreset`/`EnemyPresets`/`EnemyPresetTable.csv`+`.json`). 이 단계는 **소비만**.
```
presets = data.GetRows<EnemyPresetData>()
if presets 비었거나 로드 실패:
    fallback = 플레이어 팀 미러(Team0 CharacterId 복제, 우측 배치)  // 안전망(enemy-preset.md §0)
else:
    ids = presets.Select(p=>p.Id) 정렬(결정성)
    picked = presets[ abs(matchSeed) % ids.Count ]                  // MatchSeed 결정 선택(재시뮬 재현)
    for slot k in 0..4:
        charId = picked.SlotK_CharId
        if charId == 0: continue                                    // 빈 슬롯 skip
        pos = SimVec2(picked.SlotK_PosX, picked.SlotK_PosY)
        combatant = CombatantFactory.CreateFromCharacter(data, charId, id:"E{picked.Id}_{k}", teamId:1, pos)
        Team1.Add(combatant)
        // SlotK_Position/Target/Reaction(역할 3축)은 v1 sim 미소비 — 6단계 캐리
```
- 선택이 `matchSeed % count` → 같은 시드 = 같은 상대(v2 서버 재시뮬 정합, enemy-preset.md §7).
- 비대칭 인원(적 3 vs 플레이어 5 등) 정상 — 승부 판정은 10단계, v1은 남은 HP 합 표시.

### 3.4 `CombatantFactory.CreateFromCharacter` (Combat asmdef 신규 오버로드)
적 개체는 `HeroInfo`(유전/소유 정체성)가 없다 → CharacterId 직결 오버로드 추가:
```
static HeroCombatant CreateFromCharacter(IGameDataProvider data, int characterId, string combatantId, int teamId, SimVec2 pos):
    ch = data.GetById<CharacterData>(characterId)
    cls = ch != null ? data.GetByKey<HeroClassData>(ch.ClassId) : null
    cd = data.GetConstant("Combat_BasicAttack_Cooldown_Seconds", 1f)
    stats = ch != null ? BuildStats(ch, cls, cd) : <graceful 최소 스탯>   // 기존 Create의 데이터오류 방어와 동일
    return HeroCombatant { HeroId=combatantId, TeamId=teamId, ClassId=ch?.ClassId ?? "",
                           DisplayName= ch?.DisplayName ?? combatantId, Stats=stats,
                           CurrentHp=stats.MaxHp, Position=pos, AttackCooldownRemaining=0 }
```
- 기존 `Create(…, HeroInfo, …)`와 `BuildStats`/graceful 폴백 **공유**(중복 없음). `HeroId`가 combatant 식별자(sim 결정성 tie-break에 쓰임 — 프리셋별 고유 문자열이라 안정).

---

## 4. 틱루프 프레임 펌핑 (`MatchController.RoundInProgress`)

헤드리스 sim(고정 dt)을 실시간 프레임에 접합. **dt 불변, 배속 = 프레임당 Tick 횟수**(sim-core §7.6 결정성).

### 4.1 펌프 (매 프레임, `Update`)
```
tickInterval = 1 / Combat_SimTickRate_Hz        // 기본 1/30, 매치 내 불변
_accumulator += Time.deltaTime * _speed          // _speed ∈ {1,2,4}
int pumped = 0
while _accumulator >= tickInterval and pumped < MaxTicksPerFrame:
    bool ended = _sim.Tick()
    _accumulator -= tickInterval
    pumped++
    if ended: → RoundEnd 전이; break
```
- **`_speed`는 dt를 바꾸지 않고 누적기 유입 속도만 바꾼다** → 4x는 프레임당 Tick 4배 → sim 입력(dt) 동일 → 결과 동일(sim-core §7.5/§7.6, UE 2026-07-06 "배속 결정성" 버그 교훈 이식: 월드시계 금지, 고정 dt만).
- **`MaxTicksPerFrame`**(코드 상수, 예: 120=4초분): 프레임 드랍 시 death-spiral 방지. 초과분은 다음 프레임으로(누적기에 남김) — 배속·저프레임에서 결과는 같고 관전만 잠깐 느려짐.
- `Time.deltaTime`만 사용(월드시계 `Time.time` 분기 금지).

### 4.2 라운드 타이머(HUD 표시)
`_sim.Elapsed`(sim 누적)로 표시. 라운드 종료 시각 오버슈트(sim-core §6.2: `[roundLength, roundLength+dt)`)라 정확히 60.000이 아님 — HUD는 `max(0, RoundLength - Elapsed)` 표시(0 하한).

---

## 5. 다중 라운드 HP 누적 (`MatchController`)

> 구현 정정(2026-09-17): 라운드 루프 + HP 누적은 별도 `MatchRuntime` 타입 없이 **`MatchController`**(`StartRound`/`AdvanceToNextRound`)에 통합. 아래 로직은 동일.

### 5.1 개체 재사용으로 자연 누적
- `MatchSetup.Team0/Team1`의 `HeroCombatant` 객체를 **매치 내내 재사용**. 라운드마다 **새 `CombatSimulation`**을 **같은 combatants**로 생성 → `CurrentHp`가 그대로 이어짐 = HP 누적(design §4.3).
- **사망 유지**: `CurrentHp<=0`이면 `IsAlive=false` → sim이 처리 순회에서 skip + 타겟 후보 제외 → 다음 라운드도 미참여(부활 없음, design §4.3). 별도 처리 불필요.
- 라운드 RNG: `CombatRng.ForRound(matchSeed, roundIndex)` — 라운드별 독립 스트림(sim-core §7.1).

### 5.2 라운드 사이 위치 = 이어서 재개 (사용자 결정 2026-09-17)
- 라운드 종료 시 **위치를 리셋하지 않는다** — 생존 개체는 **끝난 자리에서 다음 라운드를 이어간다.** HP·사망과 함께 위치도 연속.
- 근거: HP가 누적되는 게임이라 "하나의 연속 전투를 관전+수정 창으로 끊는" 구조(Core Pillar 2)와 결이 맞음. design §4.2 "배치 고정"은 **플레이어가 라운드 사이 재배치를 못 한다**는 뜻(v1은 어차피 재배치 UI 없음)이지 위치가 리셋된다는 뜻이 아님 → 이어서 재개가 위반 아님.
- 부수: `MatchSetup`에 리셋용 초기위치 스냅샷 불필요(단순화). 초기 좌표는 라운드 0 spawn에만 쓰임.

### 5.3 라운드 루프
```
for roundIndex in 0 .. MaxRounds-1:
    // 위치 리셋 없음 — 생존 개체는 이전 라운드 끝난 자리에서 이어감(§5.2)
    rng = CombatRng.ForRound(matchSeed, roundIndex)
    sim = new CombatSimulation(combatants=Team0+Team1, rng, tickInterval, roundLength, observer:_viewObserver)
    → RoundInProgress: 프레임 펌핑(§4)
    → sim.Tick()==true: result = sim.Result
    → RoundEnd: 정산 표시
    → TeamWiped or 마지막 라운드: break → MatchEnd
    → 그 외: TacticEdit(stub) → 다음 라운드
MatchEnd: 누적 HP 합 비교 표시(승부/승점은 10단계)
```

---

## 6. sim ↔ View 결합 — `ISimObserver` 콜백 (사용자 위임 → 추천 확정 2026-09-17)

### 6.0 결정 근거 (→ ADR)
- **연속 상태(Position/CurrentHp)** = View가 매 프레임 공유 `HeroCombatant` 참조에서 **직접 읽어 렌더**(sim-core §10.3 shared-reference, 폴링 아님·그냥 그리기용 읽기).
- **이산 전투 순간(타격/크리/회피/사망)** = **`ISimObserver` 콜백**. 폴링으로는 배속 4x에서 한 프레임 내 다중 타격을 놓침(HP 델타만 보임) → 데미지 숫자·히트 플래시·사망 트리거에 부적합.
- **콜백 인터페이스 채택(이벤트/폴링 배제)**: (a) 이 프로젝트 최대 버그원(이벤트 구독/해제 라이프사이클, CLAUDE.md 2026-07-24)을 **생성 시 1회 주입**으로 원천 차단 — `OnEnable/OnDisable` 짝 없음. (b) sim이 라운드 스코프라 콜백 수명 = sim 수명, 재구독 불필요. (c) 서버 재시뮬 = `observer:null` = 순수 무비용. 단일 옵저버지만 필요 시 composite로 팬아웃(v1 YAGNI).

### 6.1 `ISimObserver` (Combat asmdef, UnityEngine-free)
```
public interface ISimObserver:
    void OnAttackResolved(HeroCombatant attacker, HeroCombatant target, in AttackResult result)  // 매 공격(명중/크리/회피 모두)
    void OnHeroDied(HeroCombatant hero)                                                          // 그 공격으로 사망한 순간(1회)
```
- **계약**: 옵저버는 **순수 관찰**만 — combatants/rng/sim 상태를 절대 변이 금지(변이 시 결정성 붕괴). 인자 struct(`AttackResult`) `in`으로 무할당.
- 라운드 종료는 옵저버 미포함 — 컨트롤러가 `Tick()` 반환값 + `sim.Result`로 직접 인지(권위 단일화).

### 6.2 `CombatSimulation` 수정 (최소)
- ctor에 `ISimObserver observer = null` 추가(기본 null → 기존 테스트/헤드리스 불변).
- `Tick()` 공격 처리부(sim-core §6.2 훅 포인트):
  ```
  result = CombatMath.ComputeAttackResult(...)
  bool wasAlive = target.IsAlive
  if !result.Evaded: target.ApplyDamage(result.Damage)
  c.AttackCooldownRemaining = c.Stats.AttackCooldown
  _observer?.OnAttackResolved(c, target, result)          // 명중/크리/회피 모두
  if wasAlive && !target.IsAlive: _observer?.OnHeroDied(target)  // 전이 1회
  ```
- `RoundResult Result { get; private set; }` 추가 — `Tick()`이 종료 반환하는 지점(양 분기)에서 `BuildResult()` 저장. `RunToEnd()`도 이를 반환(기존 동작 동일). 컨트롤러가 증분 Tick 후 결과 획득 경로.
- **결정성 불변**: 옵저버 호출은 side-channel — rng draw/처리순서/데미지 연산 불변. 옵저버 유무로 `Result` 동일(테스트 §13-B로 보장).

### 6.3 `MatchViewObserver` (Match asmdef, `ISimObserver` 구현)
- `Dictionary<HeroCombatant, HeroView>`(spawn 시 구축)로 라우팅.
- `OnAttackResolved(a,t,r)` → `views[t].ShowHit(r)`(회피면 "miss", 명중이면 플래시+데미지 숫자, 크리 강조) + (옵션)`views[a].ShowAttackPose()`.
- `OnHeroDied(h)` → `views[h].PlayDeath()`(v1 = hide + 사망 마커).
- Unity 파괴 대비: `views[x]`가 파괴됐으면 `!= null`(Unity null) 체크 후 skip.

---

## 7. `HeroView` (Match asmdef, MonoBehaviour)

한 `HeroCombatant`에 바인딩된 시각 표현. **플레이스홀더**(캡슐 + 팀/클래스 색) — 실 메시/애니는 아트 단계.

### 7.1 좌표 매핑 `SimWorld`
- sim 2D 지면 평면 → Unity XZ 지면(Y=up): `world = new Vector3(sim.X, 0, sim.Y) * SimToWorldScale`.
- **8단계 확장(meta-ui §7.4/§7.5)**: 역변환 `FromWorld(world, scale) → SimVec2` + 높이 샘플링 오버로드 `ToWorld(p, scale, IGroundHeightSampler)`(v1 `FlatGround`, v3 지형). 높이는 뷰 전용 — sim은 2D 유지.
- `SimToWorldScale`(**`[SerializeField]` Inspector 노출**, View 전용, **결정성 무관** — sim은 sim단위 그대로 계산): 잠정 `0.01`(UE cm→m 감각, 1000 sim = 10m). Play Mode 중 Inspector로 실시간 조정(§12).

### 7.2 매 프레임 (`Update` or `LateUpdate`)
```
transform.position = SimWorld.ToWorld(_combatant.Position)
// Facing: 이동 방향으로 Hero_TurnSpeed_DegPerSec 보간(RotateTowards). 정지 시 유지.
// (Position 델타로 이동 방향 추정 — 미세 이동/정지 임계값 처리)
```
- HP바 연동: `_hpBar.SetFill(_combatant.CurrentHp / _combatant.Stats.MaxHp)`(연속 상태, 매 프레임 읽기).
- **사망 hide**는 옵저버 `PlayDeath()` 경유(이산 순간). 단, 사망 상태에서 재진입(라운드 리셋)해도 여전히 죽어 있으면 hide 유지 — `PlayDeath`/`Show` 멱등.

### 7.3 라이프사이클
- spawn: 런처가 어셈블 직후 combatant마다 1개 생성, `Bind(combatant, hpBarPrefab)`.
- despawn: Scene 언로드 시 파괴(매치 스코프). 서비스 아님.

---

## 8. 프리팹 HP바 (`HpBarView`, uGUI 월드스페이스, ADR 2026-09-10)

- **프리팹**: World Space Canvas + 배경 Image + Fill Image(`fillMethod=Horizontal`). 빌보드(카메라 바라봄, 매 프레임 `forward = camera.forward`).
- `HpBarView`: `SetFill(float ratio01)`(0~1 clamp), `SetTeamColor`/`SetClassColor`(A=블루/B=레드 틴트 + 클래스색, `HeroClassData.ClassColorHex`), 머리 위 오프셋 유지(HeroView 추종 or 자식).
- 로직 C#(`HpBarView`), 레이아웃 = 프리팹(빌드시트 §15). CLAUDE.md UI 컨벤션(로직 C#, 레이아웃 프리팹).
- 바인딩 없음(구독 없음) — HeroView가 매 프레임 `SetFill` 호출(폴링 아님, 연속 상태 push). 라이프사이클 버그 무관.

---

## 9. 관전 카메라 (`SpectatorCameraRig`, Cinemachine + Group Framing)

- **v1 = Cinemachine Group Framing 쿼터뷰**(사용자 결정 2026-09-17): 하나의 vcam이 **영웅 전원(Target Group)**을 담도록 자동 프레이밍 — 유닛이 흩어지면 줌아웃, 뭉치면 줌인해 **전투 전체가 항상 화면에 유지**된다. 고정 샷보다 v1부터 관전감이 낫다.
- **줌 토글 + 접근 한계**(사용자 결정 2026-11-02, K3 스모크): 범위 제한 없는 Group Framing은 막판에 영웅이 모이면 화면이 끝까지 당겨져 전체가 안 보인다. 그래서 카메라가 **가까이 갈 수 있는 한계를 항상 두고**, HUD 버튼으로 두 한계 사이를 바꾼다.
  - **줌 OFF(기본)**: 전체 보기. 넓은 거리 한계(`_wideDolly` = -10, TODO 튜닝)보다 가까이 가지 않는다.
  - **줌 ON**: 가까이 보기. 가까운 거리 한계(`_closeDolly` = -4, TODO 튜닝)까지만 다가간다.
  - 두 상태 모두 유닛이 더 넓게 퍼지면 줌아웃하고, 그룹 중심을 따라 좌우로 움직인다. 상태 전환은 Group Framing의 Damping으로 부드럽게 이어진다.
  - FOV는 좁히지 않는다: `FovRange.x`를 렌즈값 60으로 고정해 거리로만 프레이밍한다.
  - 구현: `SpectatorCameraRig.SetCloseUp(bool)`이 `CinemachineGroupFraming.DollyRange.y`를 바꾸고, `Awake`에서 `FovRange.x`와 OFF 한계를 적용한다. 값의 소유자는 Rig이므로 Match 씬의 Group Framing 수치는 손대지 않는다. (`DollyRange`의 양수 = 시작 위치보다 앞으로. 시작 위치는 원점에서 10유닛.)
  - 입력: `MatchHud.ToggleCameraZoom()`(공개, 버튼 OnClick에 연결)이 Rig를 호출하고, 라벨은 `줌 OFF`/`줌 ON`으로 매 프레임 갱신한다. 버튼은 배속 버튼과 같은 경로로 Formation/MatchEnd에 숨긴다. TacticEdit에서는 잠그지 않는다(관전 카메라 그대로, 조작 가능).
  - 수명: 상태는 Rig 인스턴스에만 있고 저장하지 않는다. 매치를 새로 시작하면 OFF로 돌아온다. (⏸ 저장 여부: 매치마다 다시 켜는 게 번거롭다는 피드백이 나오면 그때 결정.)
  - 씬 작업(사용자): `SpectatorCameraRig._framing` ← SpectatorVCam, `MatchHud._cameraRig` ← SpectatorCameraRig, `MatchHud._zoomButton`/`_zoomButtonLabel` ← 배속 버튼을 복제한 `Btn_Zoom`/`Txt_Zoom`, 버튼 OnClick ← `MatchHud.ToggleCameraZoom`.
- 구성: Main Camera(+ CinemachineBrain) + Group Framing vcam(쿼터뷰 각도) + `CinemachineTargetGroup`(멤버 = spawn된 HeroView 전원). `SpectatorCameraRig`가 spawn 시 타깃그룹 멤버를 채우고, 사망 시 제외(선택 — v1은 유지해도 무방).
- 패키지: `com.unity.cinemachine`(설치됨 3.1.7). Match asmdef가 Cinemachine asmdef 참조.
- **트레이드오프**(CLAUDE.md 신규기술 규칙, 사용자와 합의): Group Framing은 자동전투처럼 유닛이 퍼지는 판에서 **v1부터 실효** + v2 추종/줌/킬캠 확장 시 재작업 없음 + 학습가치. 비용 = 패키지 의존 1개(이미 설치)·러닝커브 소. 순수 Camera 1개(정적 고정샷) 대비 이 값어치로 채택.
- 각도/거리/여백은 빌드시트(§15) + Play Mode 튜닝. v2에서 추종/줌/킬캠.

---

## 10. 최소 매치 HUD (`MatchHud`, uGUI)

- 표시(연속 상태 **폴링** — 매 프레임 `MatchController`에서 읽음, 이벤트 구독 없음):
  - 라운드 번호(`round+1 / MaxRounds`)
  - 라운드 타이머(`max(0, RoundLength - sim.Elapsed)`, §4.2)
  - 매치 상태 라벨(RoundInProgress/RoundEnd/TacticEdit/MatchEnd)
- 조작: **배속 순환 버튼 1개** — 누를 때마다 1x→2x→4x→1x (`MatchHud.CycleSpeed` → `MatchController.SetSpeed`), 버튼 라벨은 현재 배속 표시. UE `IA_ToggleSpeed` 토글 패턴 이식(버튼 3개 아님). (design §4.1 배속은 비동기 PvP만이나 v1 단일 플레이어라 항상 노출.)
- MatchEnd 시 누적 HP 합(Team0/Team1) 표시(승부/보상은 10단계).
- uGUI Canvas + TMP. 빌드시트(§15). 로직 C#(`MatchHud`).

---

## 11. 디버그 매치 진입 (`MatchLauncher`, Match asmdef)

Lobby Scene가 아직 없다(8단계) → Match Scene 자체에서 디버그 진입.

- `Start()`: `GameServices.IsReady` 확인(부트스트랩 `GameBootstrap` RIOLM 선행) → **`DebugStarterTeam.EnsureTeam()`**(컬렉션 비었으면 스타터 1회 지급, §3.2 B) → `MatchAssembler.Build(GameServices.Data, GameServices.Heroes, seed, cfg)` → HeroView/HP바 spawn → 카메라 타깃그룹 채움 → `MatchController` 시작.
- **`DebugStarterTeam`**(Match asmdef, 디버그 유틸): `heroes.Count==0`이면 `CharacterTable` 앞 N개로 `HeroInfo.InitializeFirstGen` 생성 → `heroes.Add` + `GameServices.Save.Save()`. 멱등(이미 있으면 no-op). 9단계 가챠/영입이 대체.
- `[SerializeField] int _debugSeed`(기본 고정값) + `[SerializeField] bool _randomizeSeed`(켜면 `System.DateTime` 기반 시드 — **시드 소스만** 비결정, 하위 sim은 시드 given 결정적. v2는 서버 발급 시드).
- `MatchConfig`는 ConstantTable에서 로드: `Match_MaxRounds`/`Match_RoundLength_Seconds`/`Combat_SimTickRate_Hz`/`Match_TacticEdit_Seconds`.
- Lobby → Match 정식 핸드오프(MatchRequest를 영속 서비스로 전달, Scene 로드 파라미터)는 8단계. v1은 이 런처가 대신.

---

## 12. ConstantTable 키

**전부 이미 존재**(신규 CSV/임포터 작업 없음):

| 키 | 값 | 용도 |
|---|---|---|
| `Match_MaxRounds` | 3 | 최대 라운드(§5) |
| `Match_RoundLength_Seconds` | 60 | 라운드 길이(§4) |
| `Match_TacticEdit_Seconds` | 30 | 전술편집 시간(§2.3 v1 stub은 짧게) |
| `Match_PlayerZone_XMin/XMax/YMin/YMax` | -1000/-200/-700/700 | 플레이어 배치구역(§3.2) |
| `Combat_SimTickRate_Hz` | 30 | 틱레이트 → dt(§4) |
| `Hero_TurnSpeed_DegPerSec` | 360 | Facing 보간(§7.2) |
| `Combat_BasicAttack_Cooldown_Seconds` | 1.0 | 기본공격 쿨다운(§3.4) |

- 적 배치구역 상수 **불필요** — 적 좌표는 EnemyPreset의 절대 PosX/PosY(§3.3).
- `SimToWorldScale`(§7.1)·`MaxTicksPerFrame`(§4.1)·`RoundEnd 정산 딜레이`(§2.3)·`TacticEdit stub 대기`(§2.3)는 **`[SerializeField]` Inspector 노출**(sim 결정성 무관 = ConstantTable/CSV 아님, 클라 표현 값). **Play Mode 중 Inspector로 리컴파일·재진입 없이 실시간 조정** — 단, Play Mode에서 바꾼 값은 Play 종료 시 Unity가 되돌리므로(직렬화 리셋) 맘에 드는 값은 Edit 모드에서 다시 넣어 확정.

---

## 13. 단위 테스트 계획 (EditMode)

sim/어셈블리 순수부만 헤드리스 검증. MonoBehaviour(HeroView/컨트롤러/HUD)는 **Play Mode smoke test**(§14.5) 소관.

**A. `CombatSimulation` 옵저버 + Result (기존 EditMode asmdef, 참조 추가 불필요)**
1. `Observer_ReceivesAttackResolved_PerAttack` — fake 옵저버 → 공격마다 `OnAttackResolved` 1회, 회피/명중/크리 result 플래그 정확.
2. `Observer_OnHeroDied_FiresOnceOnLethal` — 사망 개체당 `OnHeroDied` 정확히 1회(다음 틱 재발 없음).
3. `Observer_DoesNotAffectDeterminism` — 동일 시드·구성으로 (a)observer=null (b)fake observer 두 sim `RunToEnd` → `Result`(Reason/TickCount/Team0Hp/Team1Hp) 완전 일치.
4. `Result_PopulatedAfterEnd` — 증분 `Tick()` 루프로 종료까지 → `sim.Result`가 `RunToEnd()` 반환과 동일.

**B. `CombatantFactory.CreateFromCharacter` (기존 asmdef)**
5. `CreateFromCharacter_MapsStats` — seeded fake provider(ch·cls 존재) → MaxHp/Attack/Defense(캐릭)+Range/Evade/Crit(클래스) 매핑, Position/TeamId/DisplayName/CurrentHp=MaxHp.
6. `CreateFromCharacter_MissingCharacter_GracefulNoThrow` — ch==null → 예외 없음, 최소 스탯(MaxHp1), DisplayName=combatantId(null 아님).

**C. `MatchAssembler` (EditMode asmdef에 Match 참조 추가 §1.3)**
7. `Assembler_EnemyPreset_SelectedBySeed_Deterministic` — 2행 프리셋 + fake provider → 동일 seed 반복 = 같은 프리셋. 다른 seed = `seed%count` 규칙대로.
8. `Assembler_EnemyPreset_SkipsEmptySlots` — CharId=0 슬롯 skip, Team1 인원 = 유효 슬롯 수, 위치 = 프리셋 좌표.
9. `Assembler_EmptyPresets_FallsBackToMirror` — `EnemyPresets` 빈 provider → 미러 fallback(Team1 = Team0 CharacterId, 예외 없음).
10. `Assembler_PlayerTeam_FromCollection_MaxFive` — 7명 컬렉션 → Team0 5명, 위치 ∈ PlayerZone.
11. `DebugStarterTeam_PopulatesCollection` — 빈 `IHeroCollection` + fake provider → `EnsureTeam` 후 컬렉션 ≥1명(유효 `HeroInfo`), 재호출 멱등(중복 없음). *(어셈블러는 빈 컬렉션이면 Team0 빈 리스트 — 특수분기 없음, 진입 단계가 지급 책임.)*

---

## 14. Spec Writing Checklist (필수 5항목)

### 14.1 라이프사이클 다이어그램
```
[앱 부팅] GameBootstrap(RIOLM, BeforeSceneLoad) → GameServices 준비(Data/Save/Heroes)   // 기존, Scene 무관

[Match Scene 로드]
  MatchLauncher.Start:
    MatchAssembler.Build(data, heroes, seed, cfg) → MatchSetup{Team0, Team1, 초기위치, seed, cfg}
      (Team1 = EnemyPreset 소비, CombatantFactory.CreateFromCharacter)
    각 combatant → HeroView spawn(+HP바 프리팹) → views 딕셔너리
    카메라 프레이밍 → MatchController.Begin(MatchSetup, viewObserver)

[매치 진행] MatchController 상태머신(§2):
  for roundIndex:
    rng=ForRound(seed,roundIndex) → sim=new CombatSimulation(Team0+Team1, rng, dt, len, observer)  // 위치 리셋 없음, 이어서 재개(§5.2)
    RoundInProgress: 프레임 펌핑(§4) — sim.Tick() N/frame
        Tick 내부: 공격 → observer.OnAttackResolved / OnHeroDied → MatchViewObserver → HeroView.ShowHit/PlayDeath
        HeroView.Update: combatant.Position/CurrentHp 읽어 렌더(공유 참조)
    Tick==true → sim.Result → RoundEnd(정산) → 판정 → TacticEdit(stub) or MatchEnd

[매치 종료] MatchEnd: 누적 HP 표시. (로비 없음 → 대기; 재시작=런처 재진입 디버그)

[Scene 언로드] HeroView/HP바/combatant/sim = 전부 매치 스코프 → 파괴/GC. GameServices(영속)만 잔존.
```
- **Scene 경계**: 이 단계가 **프로젝트 최초 Scene 로드**. `GameServices`는 Scene 무관 영속(RIOLM 생성) — Match Scene가 `GameServices.Data/Heroes`를 읽기만. sim/개체/뷰는 Scene 스코프.
- **서비스 수명**: `GameServices`(영속) vs `MatchSetup`/sim/HeroView(매치 스코프). 혼동 없음.

### 14.2 이벤트 인벤토리
| 발행 | 지점 | 모든 경로 일관? | 구독자 |
|---|---|---|---|
| `ISimObserver.OnAttackResolved` | `CombatSimulation.Tick` 공격 처리 후 | ✅ 명중/크리/회피 **전부**(회피도 발행, result.Evaded=true) | `MatchViewObserver` → HeroView.ShowHit |
| `ISimObserver.OnHeroDied` | 동 지점, `wasAlive && !IsAlive` 전이 | ✅ 사망당 1회(전이 가드) | `MatchViewObserver` → HeroView.PlayDeath |
| (라운드 종료) | `Tick` 종료 반환(TeamWiped **and** TimeExpired 양 분기) | ✅ `sim.Result` 저장 — 컨트롤러 폴링 | `MatchController` 상태 전이 |
| (상태 변경/타이머/배속) | `MatchController` 상태 | — 폴링(이벤트 아님) | `MatchHud`(매 프레임 읽기) |
- **일관성 주의(체크리스트 2번 취지)**: 공격이 명중/회피 어느 쪽이든 `OnAttackResolved` 발행(회피 시각화 "miss" 위함). 사망은 데미지 적용 직후 전이 1회. 라운드 종료는 전멸/시간만료 **양 경로**에서 `Result` 저장(한쪽만 빠지면 컨트롤러가 멈춤 = 스펙 홀).
- **구독/해제 라이프사이클 = 없음**: 옵저버는 sim ctor 주입(수명 일치), HUD/HP바는 폴링/push. → CLAUDE.md 이벤트 라이프사이클 버그류 원천 회피(§6.0).

### 14.3 시스템 간 통신 패턴
```
GameServices.Data(IGameDataProvider) ─┐
GameServices.Heroes(IHeroCollection) ─┴─► MatchAssembler.Build ──► MatchSetup(combatants+위치+seed)
                                                                        │ 공유 참조
CombatRng.ForRound(seed,round)[값복사] ──► CombatSimulation ◄── ISimObserver(주입)
      combatants(공유 참조, 직접 변이) ──► HeroView(매 프레임 읽기: Position/CurrentHp)
      CombatSimulation ──콜백──► MatchViewObserver ──► HeroView(ShowHit/PlayDeath)
      MatchController(상태/타이머/배속) ◄──폴링── MatchHud
```
- 주입: provider/heroes/observer 전부 **인자·ctor 주입**(locator-free). `GameServices` 정적 참조는 **런처 1곳**(Scene 진입점)만 — sim/어셈블러/뷰는 미참조(sim-core §10.3 규율).
- 공유 참조 통신: sim이 combatants를 직접 변이 → HeroView·컨트롤러가 같은 리스트를 읽음.
- **크로스 Scene**: v1 없음(Lobby 없음). 8단계 Lobby↔Match는 영속 서비스로 MatchRequest 전달 예정 — 그때 이 통신도(런처가 서비스에서 setup 수신) 확장.

### 14.4 Mental Simulation
> 디버그 런처가 Match Scene에서 매치 시작. 컬렉션 3명(Warrior/Archer/Mage), EnemyPreset 2행, seed=12345.
- Booting: `Build` → Team0 3명(PlayerZone 좌측 세로 배치), Team1 = `presets[12345%2]` → 예: preset 1의 5명(우측 산개). HeroView 8개 + HP바 8개 spawn, 카메라가 아레나 프레이밍. ✅
- RoundInProgress(round0): rng=ForRound(12345,0). 프레임마다 `deltaTime*1` 누적 → 30fps면 프레임당 ~1 Tick(1x). Warrior가 사거리 밖 → 이동(HeroView가 매 프레임 Position 읽어 캡슐 이동, 진행 방향 Facing 보간). ✅
  - "wait, HP바가 어떻게 줄지?" → 사거리 진입 후 공격 → `Tick`이 ApplyDamage + `OnAttackResolved` → MatchViewObserver → `views[target].ShowHit`(플래시+숫자). 동시에 HeroView.Update가 `CurrentHp/MaxHp`로 `SetFill` → 바 감소. ✅ (숫자=이산 콜백, 바=연속 폴링)
  - "wait, 배속 4x면 숫자 놓치나?" → 프레임당 Tick 4회 각각 `OnAttackResolved` 발행 → 4개 히트 다 콜백. 폴링이면 HP 델타 1개로 뭉쳤을 것. → 콜백 채택 근거 실증. ✅
- 사망: Archer HP 0 → `wasAlive&&!IsAlive` → `OnHeroDied` → `views[archer].PlayDeath`(hide). sim은 다음 틱부터 skip/타겟제외. ✅
- Tick==true(TeamWiped): `sim.Result`(Reason=TeamWiped) → RoundEnd 정산(누적 HP) → 전멸이라 MatchEnd 직행(design §4.3). ✅
  - "wait, 전멸 아니고 시간만료면?" → Result.Reason=TimeExpired → 마지막 라운드 아니면 TacticEdit(stub, 짧게) → round1 시작: ForRound(seed,1), 생존자는 **끝난 자리 그대로**(위치 리셋 없음, §5.2), HP 이어짐. ✅
- MatchEnd: Team0/Team1 누적 HP 합 표시. 승점/보상 없음(10단계). 대기. ✅
  - "wait, 컬렉션 비었으면(신규 세이브)?" → 런처가 `DebugStarterTeam.EnsureTeam`으로 1회 지급(§3.2 B) → 컬렉션 정상 경로로 매치 → smoke test 성립. ✅

### 14.5 Play Mode Smoke Test (CLAUDE.md 필수, 5분)
컴파일 + EditMode 통과 후: Match Scene 진입 → 런처 자동 매치 → 한 매치 **끝까지** 관전(양 팀 이동/교전/HP 감소/사망/라운드 전이/MatchEnd). Console에서 상태 전이 로그 확인. 배속 1x/2x/4x 각각 라운드 진행 확인(결과 갈리면 배속 결정성 회귀 = sim-core §7 위반, 조사). 흐름 정지 지점 = 스펙 홀.

---

## 15. 빌드시트 핸드오프 (Editor 작업 = 사용자)

Editor MCP 없음(CLAUDE.md) → Scene/프리팹 GameObject는 **빌드시트로 핸드오프**. 아래는 코드가 컴파일+테스트 통과한 상태(2026-09-17)의 실제 `[SerializeField]` 슬롯 기준. **배선은 이름이 아니라 Inspector 드래그**(Unity는 참조로 바인딩) — 노드 이름은 가독용.

### 15.0 좌표/스케일 참고 (Play Mode 감 잡기용)
- `SimToWorldScale=0.01` 기준: 플레이어 구역(sim X[-1000,-200]) → world X[-10,-2] / 적(preset X~800~1100) → world X[+8,+11] / Y[-700,700] → world Z[-7,7].
- ~~**아레나 월드 범위 ≈ X[-10,+11], Z[-7,+7]**~~ (이건 영웅이 **배치되는** 범위였다). **정정 2026-11-09 (`combat-baseline.md` §4)**: sim에 대칭 맵 경계가 생겼다 — sim X ±1100 / Y ±700 → **월드 X[−11, +11]·Z[−7, +7]**(중심 (0,0,0)). 영웅은 이 밖으로 못 나간다. 화면이 너무 작/크면 `MatchController._simToWorldScale`를 Play 중 조정.

### 15.1 Scene: `Assets/_Project/Scenes/Match.unity` (신규)
```
Match (Scene)
├─ Directional Light            (기본, 회전 ~ (50,-30,0))
├─ Ground                        Plane, Transform pos(0,0,0) scale(2.4,1,1.6)  [≈24×16 유닛 = 경계 + 여유 1]
│                                (2026-11-09 정정, combat-baseline §4.2 — 이전 scale(3,1,2) 30×20은 경계보다 넓어
│                                 바닥 가운데서 보이지 않는 벽에 막혀 보였다. Editor 작업 = 사용자)
│                                MeshRenderer material = URP 아무 바닥재(어두운 무채색 권장)
├─ Main Camera                   Camera + CinemachineBrain
│                                (Transform은 Brain이 vcam 따라 덮어씀 — 값 무관)
├─ SpectatorVCam                 CinemachineCamera (CM3)
│                                ★생성: 우클릭 ▸ Cinemachine ▸ **Targeted Cameras ▸ Target Group Camera**
│                                  → vcam + TargetGroup을 한 번에 생성(Tracking Target 자동 연결) + Main Camera에 Brain 자동 부착.
│                                  ("Cinemachine Camera"·"Target Group" 단독 메뉴는 없음 — 이 버전 메뉴 구조.)
│                                Transform rotation ~ (50,0,0)  [쿼터뷰 내려보기]
│                                CinemachinePositionComposer의 **Group Framing = ON** 확인(대개 자동 세팅)
├─ SpectatorTargetGroup          위 Target Group Camera가 만든 CinemachineTargetGroup (멤버는 런타임에 Rig가 채움)
├─ SpectatorCameraRig            빈 GO + SpectatorCameraRig
│                                └ _targetGroup ← SpectatorTargetGroup   ★배선
├─ MatchSystem                   빈 GO + MatchController + MatchLauncher
│                                MatchController: 튜닝 4값은 기본(0.01/120/1.5/2) 그대로 두고 Play 중 조정
│                                MatchLauncher 배선 ↓ (★)
│                                  _controller     ← MatchSystem(자기 MatchController)
│                                  _cameraRig      ← SpectatorCameraRig
│                                  _heroViewPrefab ← HeroView.prefab (15.2)
│                                  _hpBarPrefab    ← HpBar.prefab (15.3)
│                                  _heroViewParent ← HeroViews(빈 컨테이너)
│                                  _hpBarParent    ← HpBars(빈 컨테이너)
│                                  _debugSeed=12345, _randomizeSeed=off
├─ HeroViews                     빈 GO (스폰된 HeroView 부모)
├─ HpBars                        빈 GO (스폰된 HP바 부모)
├─ HUD (Canvas)                  Canvas(Screen Space-Overlay) + CanvasScaler + GraphicRaycaster + MatchHud
│                                MatchHud 배선 ↓ (★)
│  │                               _controller  ← MatchSystem(MatchController)
│  │                               _roundText/_timerText/_stateText/_speedButtonLabel ← 각 TMP (아래)
│  │                               _matchEndPanel ← MatchEndPanel / _matchEndText ← 그 안 TMP
│  ├─ Txt_Round                  TMP_Text (좌상단, "1 / 3")
│  ├─ Txt_Timer                  TMP_Text (상단중앙, "01:00")
│  ├─ Txt_State                  TMP_Text (우상단, "RoundInProgress")
│  ├─ Btn_Speed                  Button 1개 (하단), 자식 TMP=Txt_Speed("1x")
│  │                               OnClick → MatchSystem.MatchHud.CycleSpeed
│  │                               (_speedButtonLabel ← Txt_Speed — 라벨이 매 프레임 현재 배속 표시)
│  ├─ Btn_Zoom                   Btn_Speed 복제, 자식 TMP=Txt_Zoom("줌 OFF")
│  │                               OnClick → MatchHud.ToggleCameraZoom
│  └─ MatchEndPanel              Panel(기본 비활성) + 자식 TMP(Txt_MatchEnd, "Team0 HP … - Team1 HP …")
└─ EventSystem                   (버튼 입력용, GO 우클릭 > UI > Event System)
```
- **TMP 에센셜**: 최초 1회 `Window > TextMeshPro > Import TMP Essential Resources` 안 돼 있으면 TMP 텍스트가 안 보임.
- **Build Settings에 Match 씬 추가**(File > Build Settings) — 단독 진입/Player 빌드용. (지금은 Play Mode만이면 열어놓고 Play해도 됨.)

### 15.2 프리팹: `HeroView.prefab` (신규)
```
HeroView (root)                  HeroView 컴포넌트
│                                  _visualRoot   ← Visual(자식)          ★
│                                  _bodyRenderer ← Visual의 MeshRenderer  ★
│                                  _hpBarHeightOffset=2, _hitFlashColor=white, _hitFlashSeconds=0.12
└─ Visual                        Capsule (3D Object > Capsule), Transform pos(0,1,0)  [캡슐 중심 올려 바닥에 세움]
                                 MeshRenderer material = **URP/Lit 또는 URP/Unlit** (프로퍼티 `_BaseColor` 필요 — MPB 틴트/플래시가 이걸 씀)
                                 Collider 제거 가능(시각 전용)
```
> 캡슐 = 플레이스홀더. 실 메시(`CharacterData.SpawnClassKey` 매핑)는 아트 단계. 팀색은 런처가 `_BaseColor`로 틴트(Team0 파랑/Team1 빨강).

### 15.3 프리팹: `HpBar.prefab` (신규, 월드스페이스)
```
HpBar (root)                     Canvas(Render Mode=**World Space**) + HpBarView
│                                  RectTransform sizeDelta ~ (100,12), Transform scale ~ (0.01,0.01,0.01)  [→ 월드 ~1×0.12]
│                                  HpBarView: _fill/_teamTint/_classTint 배선 ★, _billboardCamera=비움(Camera.main 자동)
│  (Hierarchy 형제 순서 = 그리기 순서: 위=뒤, 아래=앞)
├─ TeamTint (Image)              [뒤] 앵커 stretch 전체(offset 0), Type=Simple, Src=UISprite
│                                  색=자리표시자(런타임 팀색으로 덮임) → HpBarView._teamTint  ★
├─ Fill (Image)                  [중] 앵커 stretch 전체(offset 0), **Type=Filled / Fill Method=Horizontal / Fill Origin=Left**, 색=초록(유지)
│                                  → HpBarView._fill  ★
└─ ClassTint (Image)             [앞] 앵커 bottom-stretch, Left/Right 0, Height 3, PosY 0, Type=Simple
                                   색=자리표시자(런타임 클래스색으로 덮임) → HpBarView._classTint  ★
```
> 월드스페이스 Canvas는 기본 크기가 거대 → scale 0.01로 낮춰 머리 위 작은 바로. HeroView가 매 프레임 위치(머리+오프셋)와 카메라 빌보드를 갱신하므로 앵커/추종 스크립트 불필요.

### 15.4 ★배선 체크리스트 (드래그 대상 요약)
| 컴포넌트 | 슬롯 | ← 드롭 |
|---|---|---|
| MatchLauncher | _controller / _cameraRig / _heroViewPrefab / _hpBarPrefab / _heroViewParent / _hpBarParent | MatchController / SpectatorCameraRig / HeroView.prefab / HpBar.prefab / HeroViews / HpBars |
| SpectatorCameraRig | _targetGroup / _framing | SpectatorTargetGroup / SpectatorVCam |
| SpectatorVCam | Tracking Target | SpectatorTargetGroup |
| MatchHud | _controller / _roundText / _timerText / _stateText / _speedButtonLabel / _matchEndPanel / _matchEndText | MatchController / Txt_Round / Txt_Timer / Txt_State / Txt_Speed / MatchEndPanel / Txt_MatchEnd |
| Btn_Speed OnClick | — | MatchHud.CycleSpeed |
| MatchHud (줌 토글) | _cameraRig / _zoomButton / _zoomButtonLabel | SpectatorCameraRig / Btn_Zoom / Txt_Zoom |
| Btn_Zoom OnClick | — | MatchHud.ToggleCameraZoom |
| HeroView(프리팹) | _visualRoot / _bodyRenderer | Visual / Visual.MeshRenderer |
| HpBarView(프리팹) | _fill / _teamTint / _classTint | Fill / TeamTint / ClassTint |

> **주의**: `GameServices`는 `GameBootstrap`(RIOLM, BeforeSceneLoad)이 채운다 — Match 씬을 **에디터에서 직접 Play**해도 부트스트랩이 먼저 돌아 서비스가 준비됨(런처가 `GameServices.IsReady` 확인 후 진행). 컬렉션이 비어도 `DebugStarterTeam`이 스타터 지급(§3.2).

---

## 16. Open Questions / 결정 필요 (스펙 검토 게이트)

**사용자 결정 확정(2026-09-17):**
- [x] 라운드 사이 = **자동 진행 stub**(§2.3). TacticEdit 상태 자리만.
- [x] 적 팀 = **EnemyPreset 소비**(§3.3, 데이터 계층 이미 이식 → 신규 CSV 작업 0).
- [x] View 결합 = **`ISimObserver` 콜백**(§6, 이벤트/폴링 배제). → ADR 예정.
- [x] 매치 HUD = **최소 포함**(§10, 라운드#/타이머/배속).

**검토 결정 확정(2026-09-17, 사용자):**
- [x] **신규 `FantasyManager.Match` asmdef 생성 승인**(§1.2) + EditMode 테스트 asmdef 참조 추가(§1.3).
- [x] **라운드 사이 위치 = 이어서 재개**(§5.2, 리셋 안 함).
- [x] **HUD asmdef 위치 = Match 포함**(§1.2) — v1 HUD는 순수 표시뿐(전술편집 화면은 8단계 별도 UI asmdef). 8단계에 opportunistic 이관.
- [x] **플레이어 팀 = 컬렉션 정상 경로 + 디버그 스타터 지급**(§3.2 B).
- [x] **관전 카메라 = Cinemachine + Group Framing**(§9).
- [x] **튜닝 값 = `[SerializeField]` Inspector 노출**(§12, 코드 const 아님) — Play Mode 실시간 조정: `SimToWorldScale`(0.01)/`MaxTicksPerFrame`(120)/`RoundEnd 딜레이`(1.5s)/`TacticEdit stub`(2s). 값은 Play Mode 후 확정.

**design combat.md Open Questions 중 이 단계 관련(해소/확인):**
- 시뮬 틱레이트 30Hz → 채택(§4). AI 시드 분기 → 라운드별 `ForRound`(§5.1) 해소. 배속(1x/2x/4x) → §4 고정 dt로 결정성 보존.

---

## 17. v2+ 백로그
- **3계층 AI**(6단계) — sim `SelectTarget`/이동 교체. EnemyPreset 역할 3축 컬럼(현재 캐리만) 소비.
- **실 포메이션 자유배치·전술편집·밴픽 UI**(8단계) — 코드 배치/자동 stub 대체.
- **보상/승점/랭크포인트**(10단계) — MatchEnd 정산.
- **Lobby↔Match 정식 핸드오프**(8단계) — 영속 서비스로 MatchRequest 전달, 디버그 런처 대체.
- **캐릭터별 실 메시/애니메이션**(아트) — 플레이스홀더 캡슐 대체(`SpawnClassKey` 매핑, Addressables 도입 시).
- **관전 카메라 연출**(v2) — 추종/줌/전환/킬 캠.
- **DoT/버프/디버프**(스킬 도입) — sim 틱루프 누적기(sim-core §6.5) + 옵저버 콜백 확장.
- **HUD → UI asmdef 이관**(8단계 opportunistic) — 컨벤션 정합.
- **결정성 setup을 공유 계약으로**(v2 서버 재시뮬) — EnemyPreset 선택/팀 어셈블을 서버 재현 경로에 포함.

---

## 구현 상태
- **명세**: 초안. 사용자 결정 4건 반영. **검토 게이트 — §16 확정 필요 항목 5건 답 + GO 후 구현.**
- **명세 위치**: `docs/specs/match-flow.md`
- **마지막 업데이트**: 2026-09-17 (초안)
