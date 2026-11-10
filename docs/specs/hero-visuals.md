# 영웅 3D 비주얼 — 캐릭터 모델 · 애니메이션 · 투사체 (hero-visuals)

> **상태**: **V0~V3 전부 구현 완료 (2026-10-27)** — V3 투사체 뷰(풀·진행률 이동·라운드 종료 정리·무기 손 발사·Raise 제외) EditMode 813 통과 + Play Mode 스모크 통과. (이력: 초안 r3 2026-10-21 — Q1~Q7 전부 결정, Q2 = Generic, Q3 = **Addressables 지금 도입**, Q7 = **sim 투사체** → `combat-projectile.md`.)
> **범위**: 캡슐 placeholder → KayKit 3D 캐릭터 교체. 매치(`HeroView`) + 편성 무대(`FormationPawn`, 로비·Setup) + 원거리 투사체.
> **UE 대응 spec**: `combat-visuals.md`(UE-era, AnimBP Template + 몽타주 + `ACombatProjectile`) — 대조표 §1.
> **관련**: design `combat.md` §4.1("애니 동작 셋 최소화: 대기/이동/공격/스킬/사망"), `match-flow.md` §7(HeroView)·§549(아트 백로그), `meta-ui.md` §7(FormationPawn).
> **에셋**: KayKit Adventurers 2.0 FREE + KayKit Character Animations 1.1 (둘 다 CC0, Kay Lousberg). Defender 검사·형식 점검 완료(2026-10-21).

---

## §0 배경 / 목표

- 지금은 매치와 편성 무대의 영웅이 전부 **팀색/클래스색 캡슐**이고, 애니메이션은 없다(`HeroView.ShowAttackPose()`는 no-op).
- 목표: 캐릭터마다 **3D 모델 + 무기 + 대기/이동/공격/피격/회피/사망 애니** + 궁수·마법사·사제 **투사체**를 붙여 "전투 보는 맛"을 낸다.
- **에셋 사실 확인(2026-10-21, FBX 노드 파싱)**:
  - 캐릭터 6종(Barbarian, Knight, Mage, Ranger, Rogue, Rogue_Hooded)과 애니 FBX가 **같은 뼈대 `Rig_Medium`**(뼈 이름까지 동일, `handslot.l`/`handslot.r` 포함)을 쓴다. 따라서 애니 한 세트를 전원이 공유할 수 있다.
  - 캐릭터 FBX에는 **무기가 없다**. 무기는 별도 FBX 31종(`Assets/fbx(unity)`)이고 손 슬롯 뼈에 붙이는 구조다.
  - 캐릭터 FBX에는 애니 클립이 0개다. 애니는 애니 팩의 세트별 FBX에 들어 있다(§6.4 클립 표).

## §1 UE `combat-visuals.md` 대조표

| UE 결정 | Unity | 비고 |
|---|---|---|
| P1 데미지는 sim 틱에서 즉시 적용, 시각은 순수 코스메틱 | **변경** — 데미지는 여전히 sim이 확정하지만, 원거리는 **sim 투사체가 도착한 틱**에 적용(Q7 = C) | `combat-projectile.md`. 시각은 계속 순수 코스메틱 |
| P2 시각은 sim을 읽기만 함 | **유지** | |
| P3 배속 시 시각은 best-effort | **유지** | |
| P4 투사체 속도 = 배속 스케일 | **유지** | §9 |
| AnimBP Template 1개 + 캐릭터별 child ABP | **변경 → 베이스 AnimatorController 1개 + 클래스별 AnimatorOverrideController** | Unity의 직접 대응물. 에디터 스크립트로 생성(§6.2) |
| 공격 = 몽타주(로코모션 위 슬롯) | **변경 → Animator 상태(Any State → Attack, 자기 재진입 허용)** | 로코모션 레이어 분리 불필요(공격 중엔 이동 안 함) |
| 이동 hold 타이머 0.15s(플리커 방지) | **유지** | 뷰 쪽에서 계산(§6.5) — sim 무개입 |
| 피격 hit-react 제외(나중에) | **변경 → 포함** (throttle + 공격 중 skip 규칙) | UE가 미룬 이유(규칙 설계)는 §6.7에서 정함. 비용 작음 |
| 미스 시 연출 없음 | **변경 → 회피 시 Dodge 애니** | 애니 팩에 Dodge 4방향 있음. 개선 항목 |
| 사망 = Die 상태 마지막 프레임 유지 | **유지** (Q4 ✅ 시체 유지) | 현재 Unity는 캡슐을 숨김 → 변경 |
| 투사체: Archer·Mage만, Healer 없음 | **변경 → Healer도 발사** (Q5 ✅) | Unity 사제 공격 = 마법 시전 모션이라 투사체 없으면 어색 |
| 미스여도 투사체 발사 | **유지** | |
| 머즐 = 위치 + 높이 오프셋(소켓은 v2) | **유지** | KayKit `handslot` 뼈를 머즐로 쓰는 건 v2 백로그 |
| impact VFX 생략 | **유지** | §17 |
| 매치 종료 시 인플라이트 투사체 일괄 정리 | **유지(자동) + 라운드 종료 시에도 정리** | 매치 종료 = 씬 언로드. 라운드 종료 = sim이 비행 중 투사체를 버리므로(combat-projectile Q3) 뷰도 함께 정리 |
| 투사체 = 월드 시간 Actor, 자체 속도로 비행 | **변경 → sim이 정한 비행 시간에 맞춰 이동** | 화면 도착 = sim 도착 틱. 속도 튜닝은 sim 데이터(`ProjectileSpeed`) 한 곳 |

## §2 원칙 — 시각은 순수 코스메틱 (결정성 불변식)

- **P1** 데미지·사망은 sim 틱에서 확정한다. 근접은 공격 틱, 원거리는 **sim 투사체 도착 틱**이다(`combat-projectile.md`). 화면의 투사체 뷰·애니 타격 프레임이 데미지를 주는 구조는 **금지**. 뷰는 sim이 알려 준 비행 시간에 맞춰 그릴 뿐이다.
- **P2** 비주얼 코드는 `HeroCombatant`를 **읽기만** 한다. `CombatRng`, HP, 위치, 쿨다운, sim 시계를 건드리지 않는다. `UnityEngine.Random`은 비주얼 쪽에서도 쓰지 않는다(애니 변형 선택은 §6.6처럼 결정적 교대로).
- **P3** 2x/4x 배속에서 애니가 잘리거나 투사체 도착 전에 다음 공격이 나가도 된다.
- **P4** 애니 재생 속도와 투사체 속도는 **매치 배속**에 맞춘다(§6.3).
- `HeroCombatant`에 **`CharacterId` 필드 1개 추가**(§5.1)한다. 이건 식별 정보라 sim이 읽지 않는다(`ClassId`의 뷰 색칠 용도와 같은 위치). 결정성 골든 테스트는 바뀌지 않아야 한다.

## §3 에셋 반입

### §3.1 폴더 (Claude가 복사 — `.meta`는 Unity가 생성)
```
Assets/_Project/Art/Characters/KayKit/
  License_Adventurers.txt          ← 원본 License.txt (CC0 기록)
  License_Animations.txt
  Models/      Barbarian.fbx, Knight.fbx, Mage.fbx, Ranger.fbx, Rogue_Hooded.fbx, Rogue.fbx (+ *_texture.png)
               ← Rogue.fbx는 카탈로그 미사용 예비(2026-10-23 사용자 요청: 팩의 캐릭터 6종 전부 반입)
  Props/       무기·소품 FBX 31종 전부 (Assets/fbx(unity)) + 공용 텍스처 png
               ← §5.2 사용분 외에는 예비(장비·캐릭터 추가용, 2026-10-23 사용자 요청)
  Animations/  Rig_Medium_General / MovementBasic / MovementAdvanced / CombatMelee / CombatRanged / Simulation .fbx
               ← Simulation(Cheering 등)은 예비(§17 승리 연출, 2026-10-23 반입). 빌더 클립 표는 아직 미사용
  Animators/   (§6.2 빌더가 생성) AC_Hero.controller, AOC_<Class>.overrideController
  Materials/   (필요 시, §14 빌드시트)
```
- **제외**: glTF/GLB/OBJ 중복본, `Samples/` 그림, `.url` 바로가기, Rig_Large·마네킹·Special·Tools 세트.
- 용량은 약 18MB다. `.fbx`·`.png`는 기존 `.gitattributes` 규칙에 따라 **LFS**로 올라간다. `.controller`·`.overrideController`는 텍스트다(이미 등록됨).

### §3.2 임포트 설정 — `KayKitImportPostprocessor` (Editor asmdef, 신규)
Inspector에서 손으로 설정하지 않고 **코드로 고정**한다. 재임포트하거나 새 KayKit 팩을 추가해도 설정이 같게 유지된다.
- 대상: 경로가 `Assets/_Project/Art/Characters/KayKit/`로 시작하는 모델.
- `OnPreprocessModel`:
  - 공통: `animationType = Generic`(Q2 ✅), `importCameras/importLights = false`.
  - `Models/`·`Props/`: `importAnimation = false`.
  - `Animations/`: `importAnimation = true`, `optimizeGameObjects = false`.
- `OnPreprocessAnimation`: 이름이 루프 목록(`Idle_*`, `Walking_*`, `Running_*`, `*_Idle`, `Melee_Blocking`, `Ranged_Bow_Aiming_Idle`)에 해당하면 `loopTime = true`, 나머지는 `false`.
- 머티리얼: 기본값(`ImportViaMaterialDescription`) 그대로 둔다. URP가 Lit 머티리얼을 자동으로 만들고, 같은 폴더의 텍스처가 연결된다. 분홍색이나 흰색으로 나오면 §14 단계 2로 수동 처리한다.
- 스케일: `globalScale` 기본값을 쓴다. 캐릭터 키는 약 2m(캡슐과 비슷)로 예상하지만 **TODO: 첫 임포트 후 실측**한다. 차이가 나면 카탈로그 `ModelScale`(§5.1)로 맞춘다.

## §4 아키텍처 요약

```
 [부팅] GameBootstrap ─► AddressablesAssetService (Core, IAssetService) ── GameServices.Assets
           └─► HeroVisualPreload.Start (Match) : 주소 "HeroVisualCatalog" 로드
                 → 카탈로그의 모든 AssetReference(모델·Override·무기·투사체) 비동기 로드, 영구 보유

            HeroVisualCatalog (ScriptableObject, Addressable, 주소 "HeroVisualCatalog")
             CharacterId → 모델 · OverrideController · 무기 · 투사체 (전부 AssetReference)
                    │ (서비스 캐시에서 조회)
     ┌──────────────┴───────────────┐
 HeroView (Match 씬)           FormationPawn (Lobby/Match Setup)
     │ 생성                          │ 생성
     └──────► HeroModel (공용 MonoBehaviour) ◄─────┘
                  · 로드 완료 시 모델 인스턴스 + 무기 부착 + Animator 구동 + 틴트
                  · 로드 전/실패 시 캡슐 표시 → 완료되면 모델로 교체(swap-in)
 HeroView ──► ProjectilePool (Match 씬, 투사체 프리팹도 카탈로그 AssetReference)
```
- **`HeroModel`**: 모델 하나를 소유하는 공용 컴포넌트다. 매치와 편성 무대가 같은 코드를 쓴다.
- 카탈로그에 엔트리가 없거나 로드에 실패하면 **기존 캡슐로 fallback**한다(Warn 1회). 데이터가 빠져도 화면이 깨지지 않는다.

### §4.1 Addressables 로딩 (Q3 ✅ — 2026-10-21 사용자 결정)
- **패키지**: `com.unity.addressables` **2.9.1**(2026-10-22 사용자가 Package Manager로 설치 — 6000.3.23f1 권장 버전. 레지스트리 최신은 4.1.1이지만 메이저가 달라 권장 버전 채택). 의존성으로 `com.unity.scriptablebuildpipeline` 자동 설치.
- **asmdef 참조 추가 (승인 필요)**: `FantasyManager.Core` += `Unity.Addressables`, `Unity.ResourceManager` / `FantasyManager.Match` += 같은 2개(`AssetReference` 타입 사용) / `FantasyManager.App` += `FantasyManager.Match`(부팅이 `HeroVisualPreload.Start`를 부르기 위해 — "App은 모든 도메인을 참조하는 컴포지션 루트" 규칙과 일치, 지금까지는 쓸 일이 없어 빠져 있었음).
- **`IAssetService`** (Core, 신규) — `architecture.md`의 계획된 `AssetPreloadService`를 구체화한 것이다.
  ```csharp
  public interface IAssetService
  {
      // 캐시에 있으면 즉시(같은 호출 안에서) onLoaded, 없으면 로드 시작 후 완료 시 콜백. 실패 = onLoaded(null) + Warn.
      void Load<T>(object key, Action<T> onLoaded) where T : UnityEngine.Object;
      bool TryGet<T>(object key, out T asset) where T : UnityEngine.Object;   // 캐시 조회만
      void Preload(IReadOnlyList<object> keys, Action onComplete);          // 전부 끝나면 1회 (실패 포함)
  }
  ```
  - 구현 `AddressablesAssetService`: key(주소 문자열 또는 `AssetReference.RuntimeKey`) → `AsyncOperationHandle` 사전. **v1 정책 = 영구 보유**(Release 안 함, architecture.md 기존 결정). 같은 key의 중복 요청은 핸들 하나를 공유한다.
  - **동기 대기(`WaitForCompletion`) 금지**(CLAUDE.md Critical Don'ts).
  - 실패한 key는 캐시하지 않는다(다음 Load가 재시도). 실패 Warn은 **key당 1회**(재시도마다 로그 도배 방지). 캐시된 에셋이 파괴됐으면(Unity null) miss로 보고 다시 로드한다(V0 리뷰 반영, 2026-10-22).
- **언제 로드하나**: 부팅 직후 `HeroVisualPreload.Start`가 전부 미리 로드한다(5캐릭터 약 3MB). 로비가 먼저 뜨고 로드가 끝나기 전에 편성 무대 pawn이 생기면 **잠깐 캡슐 → 모델로 교체**된다(로딩 화면 없음). 매치 진입 시점엔 이미 캐시에 있으므로 전투 시작은 즉시 모델이다.
- **콜백 안전**: 로드 콜백이 올 때 `HeroModel`이 이미 파괴됐을 수 있다(로비에서 pawn 제거, 씬 전환). 콜백 첫 줄에서 `if (this == null) return;`(Unity null)로 무시한다.
- **Editor Play Mode**: Addressables 기본 Play Mode Script = "Use Asset Database"라 Play 전에 Addressables 빌드가 필요 없다.
- **Player 빌드**: Addressables 콘텐츠 빌드가 먼저 필요하다. 설정 "Build Addressables on Player Build"를 켜 둔다(§14). Player 빌드는 여전히 사전 승인 대상.
- **Addressable 표시**: Inspector에서 `AssetReference` 칸에 에셋을 끌어 넣으면 Unity가 자동으로 Addressable로 표시한다. 수동 표시는 카탈로그 에셋 1개(주소 `HeroVisualCatalog`)뿐이다.
- 테스트: `IAssetService`는 인터페이스라 EditMode 테스트에서 가짜 구현으로 대체한다(실제 Addressables 로드는 Play Mode 스모크로 확인).

## §5 캐릭터 매핑 + 카탈로그

### §5.1 `HeroVisualCatalog` (ScriptableObject, `FantasyManager.Match`, 신규)
```csharp
[CreateAssetMenu(menuName = "FantasyManager/Hero Visual Catalog")]
public sealed class HeroVisualCatalog : ScriptableObject
{
    public const string Address = "HeroVisualCatalog";
    [SerializeField] private HeroVisualEntry[] _entries;
    [SerializeField] private AssetReferenceGameObject _arrowProjectile;     // §9
    [SerializeField] private AssetReferenceGameObject _magicOrbProjectile;
    [SerializeField] private AssetReferenceGameObject _lightOrbProjectile;
    public HeroVisualEntry Find(int characterId);          // 선형 탐색(≤10개, 스폰 시점만). 중복 id = 첫 항목
    public AssetReferenceGameObject ProjectileRef(ProjectileKind kind); // None → null
    public void CollectAllKeys(List<object> into);         // 프리로드용: 엔트리·투사체의 RuntimeKey 전부
}

[Serializable]
public sealed class HeroVisualEntry
{
    public int CharacterId;
    public AssetReferenceGameObject Model;                          // KayKit 캐릭터 FBX
    public AssetReferenceT<AnimatorOverrideController> Animator;    // AOC_<Class> (§6.2)
    public AssetReferenceGameObject RightHandProp;                  // handslot.r 에 부착 (빈 칸 = 없음)
    public AssetReferenceGameObject LeftHandProp;                   // handslot.l 에 부착
    public Vector3 RightHandPropRotation;                           // 손 슬롯 기준 로컬 회전 보정(도) — 2026-10-23 스모크: 활이 반대로 쥐어짐
    public Vector3 LeftHandPropRotation;
    public ProjectileKind Projectile;                               // None / Arrow / MagicOrb / LightOrb (§9)
    public float ModelScale = 1f;                                   // TODO 실측 튜닝
    public MuzzleHand MuzzleHand;                                   // None / Right / Left — 투사체 발사 손 (§9, V3 스모크)
}
```
- 무거운 에셋은 전부 `AssetReference`로 둔다(Q3 ✅ Addressables, §4.1). 카탈로그 자체는 작은 데이터 SO이고 주소로 로드한다. 씬에는 카탈로그 참조가 없다(배선 칸이 줄어듦).
- 캡슐 fallback은 카탈로그가 아니라 각 프리팹(`HeroView`·`FormationPawn`)의 기존 캡슐 자식을 쓴다.
- `HeroCombatant.CharacterId`(신규, int)는 `CombatantFactory.Create` / `CreateFromCharacter` 양쪽에서 채운다. 데이터 오류로 fallback 스탯을 쓰는 경로에서도 id는 그대로 넣고, 그러면 카탈로그 miss로 캡슐이 나온다.
- 브리딩 자식은 `CharacterId`를 부모 중 한쪽에서 통째로 물려받으므로 외형도 그대로 따라간다(genetics 규칙). 추가 처리는 없다.

### §5.2 매핑 (Q1 ✅ 2026-10-21)

| CharacterId | 캐릭터 | 클래스 | 모델 | 오른손 | 왼손 | 투사체 |
|---|---|---|---|---|---|---|
| 1 | 오크 전사 그라르 | Warrior | **Barbarian** (곰 모자, 거친 인상) | axe_1handed | shield_round_barbarian | None |
| 2 | 엘프 궁수 리나 | Archer | **Ranger** (화살통) | — | bow_withString | Arrow |
| 3 | 인간 마법사 칼 | Mage | **Mage** | staff | — | MagicOrb |
| 4 | 그림자 단검 시인 | Rogue | **Rogue_Hooded** (복면) | dagger | dagger | None |
| 5 | 빛의 사제 엘렌 | Healer | **Knight** (투구 + 망토 → 성기사풍 사제) | wand | spellbook_open | LightOrb (Q5 ✅) |

- 5개 모델이 겹치지 않고, 텍스처 색 변경 같은 추가 아트 작업도 필요 없다.
- (기각) 사제 = Mage 텍스처 색 변경 — 마법사와 실루엣이 같아짐.
- 활은 KayKit 관례상 **왼손**(`handslot.l`)이다. TODO: 첫 배치 때 손이 맞는지 확인하고, 틀리면 엔트리에서 좌우만 바꾼다.

## §6 애니메이션

### §6.1 상태 · 파라미터 (베이스 컨트롤러 `AC_Hero`)

| 상태 | 진입 | 탈출 | 루프 |
|---|---|---|---|
| Idle (기본) | `Moving=false` | `Moving=true` → Move | O |
| Move | `Moving=true` | `Moving=false` → Idle | O |
| Attack / Attack2 | Any State + `Attack` / `Attack2` trigger (**자기 재진입 허용**) | exit time → `Moving`이면 Move, 아니면 Idle | X |
| Hit | Any State + `Hit` trigger (자기 재진입 허용 — 재생 중 들어온 트리거가 끝난 뒤 재생되지 않게) | 위와 같음 | X |
| DodgeL / DodgeR | Any State + `DodgeL` / `DodgeR` trigger (자기 재진입 허용) | 위와 같음 | X |
| Death | Any State + `Dead=true` (전이 1회, 재진입 금지) | 없음(마지막 프레임 유지) | X |

- 파라미터: `Moving`(bool), `Attack`·`Attack2`·`Hit`·`DodgeL`·`DodgeR`(trigger), `Dead`(bool). 해시는 `static readonly int`(`Animator.StringToHash`)로 둔다.
- Attack·Hit·Dodge 상태에는 **태그**를 단다(`Attack`, `React`). 코드 가드(§6.7)가 `GetCurrentAnimatorStateInfo(0).IsTag(...)`로 읽는다.
- 베이스 컨트롤러의 클립은 마네킹 기본값이고, 클래스별 실제 클립은 Override가 교체한다.

### §6.2 생성 방식 — `HeroAnimatorBuilder` (Editor, 신규)
- 메뉴 `FantasyManager > Art > Build Hero Animators`. `AC_Hero.controller`와 `AOC_Warrior/Archer/Mage/Rogue/Healer.overrideController`를 **코드로 생성하거나 덮어쓴다**(멱등).
- 클립은 §6.4 표(코드 내 정적 테이블)의 이름으로 애니 FBX 서브에셋에서 찾는다. 이름을 못 찾으면 **Error로 이름을 나열하고 아무 파일도 쓰지 않는다**(부분 생성 금지).
- 장점: Animator 창 수작업이 0이고, 클립을 바꿀 때 표 한 줄만 고치고 재실행하면 된다. Editor asmdef 참조 변경도 없다(`UnityEditor.Animations` 사용).
- 카탈로그에 OverrideController를 넣는 건 사용자 드래그다(§14). 빌더가 카탈로그까지 채우려면 Editor → Match asmdef 참조가 필요한데, 5칸뿐이라 수작업이 더 싸다.

### §6.3 배속 동기
- `MatchController`에 `public float VisualTimeScale => State == MatchState.RoundInProgress ? _speed : 1f;`를 추가한다.
- `HeroModel.SetTimeScale(float)` → `Animator.speed`. `HeroView.LateUpdate`가 매 프레임 넣는다(값이 같으면 대입 생략).
- TacticEdit·RoundEnd에서는 sim이 멈춰 있으니 전원 Idle로 1배속 재생한다(숨 쉬는 대기 모션).

### §6.4 클립 표 (추천 — 스모크 후 튜닝)

| 클래스 | Idle | Move | Attack (교대) | 비고 |
|---|---|---|---|---|
| Warrior | Idle_A | Walking_A | Melee_1H_Attack_Chop / Melee_1H_Attack_Slice_Diagonal | 방패 |
| Archer | Ranged_Bow_Idle | Walking_A | Ranged_Bow_Release / (동일) | TODO: Release 단독이 당기기를 포함하는지 확인. 아니면 Draw→Release 2단 |
| Mage | Idle_A | Walking_A | Ranged_Magic_Shoot / Ranged_Magic_Spellcasting | V3 스모크: Raise 제외 |
| Rogue | Idle_B | Walking_A | Melee_Dualwield_Attack_Stab / Melee_Dualwield_Attack_Slice | |
| Healer | Idle_A | Walking_A | Ranged_Magic_Spellcasting / Ranged_Magic_Shoot | V3 스모크: Raise 제외 |
| 공통 | — | — | — | Hit_A, Dodge_Left·Right, Death_A |

- **Move = Walking**: sim 이동 속도(BaseSpeed 90~140 × 0.01 → 약 0.9~1.4 m/s)가 걷는 속도라서 Running을 쓰면 발이 미끄러진다. TODO: Move 상태의 speed 배수로 발 미끄러짐을 튜닝한다.
- **공격 2종 교대**: Animator에 `Attack`(A)과 `Attack2`(B) 두 상태를 두고, `HeroModel`이 공격할 때마다 번갈아 트리거한다. 결정적이라 랜덤이 없다(P2). 2종이 같은 클래스는 같은 클립을 넣는다.
- 공격 쿨다운이 1.0s(`Combat_BasicAttack_Cooldown_Seconds`)라서 클립이 1초를 넘으면 다음 공격이 이전 공격을 끊고 재시작한다(P3, 허용).

### §6.5 이동 판정 (hold 타이머)
- `HeroView.LateUpdate`가 이미 위치 delta를 계산한다. delta가 있으면 `_moveHold = MoveHoldSeconds`(0.15s, TODO 튜닝), 없으면 `_moveHold -= Time.deltaTime × VisualTimeScale`. `Moving = _moveHold > 0`.
- 카이팅하는 영웅이 한 틱마다 움직였다 멈췄다 해도 Idle↔Move가 떨리지 않는다. sim은 건드리지 않는다(뷰 시간).
- **이동 중 회전 (2026-11-09, `combat-baseline.md` §3.3)**: 평소엔 이동 방향으로 회전한다. 단 sim `IsBackpedaling`(Retreat 뒷걸음질)이 true이고 `CurrentTarget`이 살아 있으면 **표적을 향해** 회전한다(정지 시 표적 바라보기와 같은 `RotateTowards`). 애니메이션은 기존 Move 클립 그대로 — 뒷걸음 전용 클립은 v2 backlog. sim 읽기 전용(§2 P2).

### §6.6 공격 (`OnAttackStarted` → 공격자)
- 관찰자 이벤트는 `combat-projectile.md` §4 기준으로 둘로 나뉜다: **Started**(공격 시작·발사) / **Resolved**(데미지가 실제로 들어가는 순간 — 근접은 같은 틱, 원거리는 도착 틱).
- `MatchViewObserver.OnAttackStarted` → `attackerView.ShowAttack(targetView, flightSeconds)`(기존 `ShowAttackPose()`를 대체·개명). 공격자를 타겟 방향으로 **즉시 회전**시킨다. 정지 상태에서 쏘면 delta 기반 회전이 갱신되지 않기 때문이다.
- 트리거는 `Attack`(교대)이고, `flightSeconds > 0`이면 투사체 뷰를 발사한다(§9).
- **정정 (2026-11-10, `combat-baseline.md` §13.3) — 평타 모션 맞춤**: sim 이동 잠금(0.6s)보다 평타 모션이 길어 꼬리에서 미끄러지므로 `AttackMotionSettings`(Match 정적 설정, `DebugMatch` Inspector로 Play 중 변경)의 `Mode`로 처리한다. `SpeedUp`(B): 빌더가 만든 float 파라미터 `AttackSpeed`를 `Attack`/`Attack2` 상태 speed로 연결, `PlayAttack`이 트리거 직전 `AttackSpeedMul`(1.3) 세팅. `CutToMove`(C): 평타 상태(이름 해시 `Attack`/`Attack2` — 스킬 상태와 태그를 공유하므로 이름으로 구분) 재생 중 `_moving`이 되면 `CrossFadeInFixedTime(Move, CutBlendSeconds 0.15)`(트리거 직후 보호 안에서는 생략). 서 있으면 끝까지 재생. 스킬 시전 모션은 대상 아님. 파라미터가 없으면(애니메이터 미재생성) B는 무시.
- **P1 반영 (2026-10-27)**: 공격자 `ShowAttack(targetView)`는 `OnAttackStarted`에서, 타겟 `ShowHit`은 `OnAttackResolved`에서 호출한다(V1~V2 과도기에는 둘 다 Resolved였음). `flightSeconds`를 받는 `ShowAttack` 오버로드와 투사체 뷰 발사는 V3.

### §6.7 피격 · 회피 (`OnAttackResolved` → 타겟)
- 원거리는 이 이벤트가 **투사체 도착 틱**에 오므로 피격 연출·HP바 감소·사망 연출이 화살 도착과 함께 일어난다(Q7 = C).
- 헛방(비행 중 타겟 사망)과 라운드 종료 소멸은 Resolved가 오지 않는다. 연출 없음.
- **명중**: 틴트 플래시(§7.3)는 **항상** 재생한다. `Hit` 애니는 다음 조건일 때 **건너뛴다**.
  - 사망 상태일 때
  - 공격 중일 때(공격 모션을 끊지 않음): 현재 상태 태그가 `Attack`이거나, Attack으로 전환 중이거나, **Attack 트리거 후 `_attackReactGuard`(0.2s) 이내**(같은 틱 상호 공격 — Animator가 아직 Attack에 들어가기 전, V1 리뷰 H1). 공격 트리거를 쏠 때 대기 중인 Hit/Dodge 트리거는 리셋한다.
  - 마지막 Hit 이후 `HitReactMinInterval`(0.3s × 배속 반영, TODO 튜닝) 이내일 때(연타 떨림 방지) — **2026-11-10부터 Dodge에만 적용, 경직 Hit에는 미적용(아래 정정)**. 경직 Hit도 이 간격 시계를 갱신하므로 경직 Hit 직후 0.3s 안의 Dodge는 생략된다.
- **회피**(`result.Evaded`): `DodgeL`/`DodgeR` 트리거를 교대로 쓴다(결정적). 사망·공격 중 skip 규칙은 Hit과 같다. 기존 TODO "miss 표시"를 대체한다.
- **정정 (2026-11-10, `combat-baseline.md` §12.2) — Hit 모션 출처 = 경직 Serial**: 위 "명중" 항의 `Hit` 애니는 더 이상 `OnAttackResolved`/`OnSkillHit` → `ShowHit`에서 트리거하지 않는다(`ShowHit`은 틴트 플래시·회피·흡수 처리만). `HeroView`가 매 프레임 `HeroCombatant.HitStunSerial`을 폴링해(바인드 때 현재 값으로 초기화) 바뀌면 `HeroModel.PlayStunHit(HitStunDuration)`을 부른다 → 경직이 (재)시작될 때마다 Hit을 처음부터 다시 재생(Any State 자기 재진입 트리거). 사망·공격 중 skip은 유지, **`HitReactMinInterval`은 경직 모션에 적용하지 않는다**(Dodge에는 계속 적용). **모션 길이 = 경직 길이(⏸Q5 결정: 이동 모션으로 전환)**: AC_Hero에 Hit 속도 파라미터가 없어 클립 길이는 그대로 두고, 경직 시간(시각 시계)이 지난 뒤 영웅이 다시 걷는데 아직 Hit이면 즉시 Move로 블렌드(0.1s)한다. 서 있으면 클립을 끝까지 둔다(미끄러짐 없음).
- **정정 (2026-11-10, `combat-baseline.md` §13.4–§13.5) — 평타 보호 비율 + Hit 배속**: 위 "공격 중 skip" 중 **평타(`Attack`/`Attack2`) 상태**는 `normalizedTime < AttackProtectFraction`(0.45)일 때만 Hit/Dodge를 막는다(그 뒤 마무리 구간은 피격 모션이 끊을 수 있음). 스킬 시전 상태는 전부 보호, Attack 트리거 직후 `_attackReactGuard`·전환 중 Attack 보호는 유지. Hit 속도: 빌더의 float `HitSpeed`를 `Hit` 상태 speed로 연결, `PlayStunHit(duration)`이 `Clamp(Hit 클립 길이 ÷ duration, 1, HitSpeedMax 2.0)`을 세팅(클립 길이는 컨트롤러 `animationClips`에서 `Hit_A`를 스폰 시 1회 조회, 모르면/파라미터 없으면 무시). 경직 후 Move 전환(⏸Q5)은 그대로 남아 잔여 구간을 처리한다.
- 데미지 숫자 팝업은 이번 범위가 아니다(§17).

### §6.8 사망 (`OnHeroDied`)
- `Dead=true` → Death_A, 마지막 프레임을 유지한다(Q4 ✅ 시체 유지). HP바와 팀 링은 숨긴다.
- 멱등이다(이미 사망 상태면 무시). 사망한 영웅은 이미 TacticEdit 토큰에서 빠져 있다(`CollectLiveAllies`). 변경 없음.
- 사망 이후 `LateUpdate` 위치 추종은 중단한다(기존 `_isDead` 동작 유지).

## §7 `HeroView` 변경 (Match)

### §7.1 프리팹 구조 (`HeroView.prefab`, 빌드시트 §14)
```
HeroView (HeroView)
├─ Capsule          ← 기존 _visualRoot (fallback 전용 — 모델 성공 시 끔)
├─ ModelAnchor      ← 신규: HeroModel이 여기에 모델 생성
└─ TeamRing         ← 신규: 발밑 원판(URP Unlit, 팀색) — Q6 ✅
```

### §7.2 Bind
```csharp
public void Bind(HeroCombatant combatant, HpBarView hpBar, float simToWorldScale,
                 float turnSpeedDegPerSec, HeroVisualContext ctx)
// HeroVisualContext = { IAssetService Assets; MatchController Clock; ProjectilePool Projectiles; }
```
- `MatchLauncher`가 컨텍스트를 한 번 만들어 모든 뷰에 넘긴다(`Assets` = `GameServices.Assets`). `MatchLauncher`에 `[SerializeField] ProjectilePool _projectilePool`을 추가한다.
- `HeroModel.Request(assets, combatant.CharacterId, _modelAnchor, onReady)`: 카탈로그(주소) → 엔트리 → 모델·Override·무기를 `IAssetService.Load`로 받는다. 전부 캐시에 있으면 **같은 프레임에 즉시** 모델이 생기고(평소 경로 — 부팅 프리로드), 없으면 캡슐을 보여 주다가 완료 시 교체한다. 실패하면 캡슐 유지 + Warn 1회.
- 모델이 늦게 붙는 경우에도 그 사이 들어온 상태(사망·이동)는 `HeroModel`이 마지막 값으로 기억했다가 모델 생성 직후 적용한다(예: `Dead=true`면 바로 Death 마지막 프레임).
- 팀색: 캡슐 tint(기존) 대신 **TeamRing 색**으로 표시한다. HP바 팀색은 기존과 같다.

### §7.3 틴트 (피격 플래시)
- `HeroModel.SetTint(Color)` → 모델의 **모든 Renderer**에 `MaterialPropertyBlock`으로 `_BaseColor`를 곱한다(머티리얼 인스턴스를 만들지 않음).
- 기본은 흰색(=원래 텍스처)이고, 플래시는 `_hitFlashColor`를 **연한 빨강**(TODO 튜닝)으로 둔다. 곱셈이라 흰색 플래시는 효과가 없다.
- Renderer 목록은 스폰 시 1회 `GetComponentsInChildren`으로 캐시한다(핫패스 아님).

## §8 `FormationPawn` 변경 (로비 편성 무대 · 매치 Setup)

- `Init(heroId, classColor)` → `Init(heroId, characterId, classColor, IAssetService assets, bool enemy)`로 바꾼다(구현 2026-10-23). `classColor`는 **캡슐 fallback 전용**으로 남긴다(클래스색 / 적 미리보기 색 — 카탈로그가 없을 때 기존 화면 그대로). `FormationStage`는 `GameServices.Assets`를 넘긴다(씬 배선 추가 없음). 로드 경로는 §7.2와 같은 `HeroModel.Request`다.
  - 아군 = `hero.Genetic.CharacterId`
  - 적 미리보기 = `EnemyPreviewSlot.CharacterId`(이미 있음)
- 모델은 Idle만 재생하고 `Moving`은 항상 false다. 드래그 중에도 Idle(v1).
- 기존 색 상태를 모델 틴트로 옮긴다.
  - 기본 = 흰색. 클래스는 모델로 구분되므로 클래스색 tint는 쓰지 않는다. 클래스색은 선택 링이나 팀 링에 쓰지 않고 HP바·UI에만 남는다.
  - `SetDimmed` = 회색 곱(`_dimBlend` 재사용)
  - `SetDropInvalid` = 어둡게 + 빨간 링(기존 규칙 유지). 알파는 Opaque라 무시된다(기존과 같음).
- 팀 링: 아군은 파랑, 적 미리보기는 빨강(Match `Team0Color`/`Team1Color`와 같은 값, `FormationPawn`의 SerializeField). 로비에서는 아군만 보인다. 기존 `SelectionRing`(지름 1.1, 높이 0.02) 위를 덮지 않도록 **팀 링은 더 작고(0.9) 더 낮게(0.01)** 둔다 — 선택 링이 바깥 테두리로 보인다.
- 카탈로그 miss·로드 전·로드 실패면 캡슐(기존 `_body` 경로 그대로). 로드 완료 시 모델로 교체되며, 그때 현재 dim/invalid/선택 상태를 다시 적용한다.
- TacticEdit는 `HeroView` transform을 토큰으로 쓰므로(meta-ui §8.8) §7에서 자동으로 모델이 된다. 추가 작업 없음.
- **V2 스모크 반영 (2026-10-23)**:
  - **방향**: 폰 생성 시 아군은 sim +X, 적 미리보기는 sim −X를 보게 회전(필드 좌표계 기준, `FormationStage.FaceOpponents`). 매치 `HeroView`는 생성 시 팀별로 상대 진영을 보고, **멈춘 뒤(이동 hold 만료)에는 현재 타겟 쪽으로 회전**(sim `CurrentTarget` 읽기 전용) — 교전·TacticEdit에서 서로 마주봄.
  - **팀 링 높이를 팀별로 다르게**(코드가 덮어씀): 편성 무대 아군 0.01 / 적 0.016, 매치 아군 0.02 / 적 0.03. 두 팀 링이 겹칠 때 z-fighting(빨↔파 깜빡임) 방지. 같은 팀끼리는 같은 색이라 무관.
  - **팀 링 모양 = 납작한 원기둥**(Quad 사각형 → 원, 빌드시트 §14).
  - **배치 구역 표시 자동 배치**: `FormationStage._zoneIndicator` 슬롯 → `SetZone(zone)` 때 구역 데이터 + 필드 좌표 변환으로 위치·크기·회전 계산(부모 배율 보정). 원인: Lobby 씬 `ZoneIndicator`가 배율 (2.4, 1, 1.6)인 `Ground`의 자식이라 표시가 실제 구역보다 왼쪽으로 밀리고 커져 있었음(S4부터). 손으로 맞춘 값이 판정과 어긋나는 일을 구조적으로 막음.
  - `SetDimmed`는 현재 호출처가 없음(TacticEdit 사망 영웅은 토큰 제외 방식, meta-ui §8.8) — 기능만 유지.

## §9 투사체 (원거리)

- **`ProjectilePool`**(MonoBehaviour, Match 씬 1개): 종류별 `UnityEngine.Pool.ObjectPool<ProjectileView>`. 프리팹 3종(Arrow / MagicOrb / LightOrb)은 **카탈로그의 AssetReference**를 `IAssetService`로 받는다(부팅 프리로드에 포함). 프리팹이 아직 없으면(로드 전·실패) 그 발사는 건너뛴다(코스메틱, Warn 1회).
- **`ProjectileView`**(MonoBehaviour): 발사 진입점은 `ProjectilePool.Launch(characterId, from, target, targetOffset, flightSimSeconds)`이고, 풀이 꺼낸 뷰에 `Begin(owner, MatchController clock, …)`을 부른다(배속은 `clock.VisualTimeScale`을 매 프레임 pull — 할당 없음).
  - **속도가 아니라 진행률로 움직인다**: `progress += Time.deltaTime × timeScale() / flightSimSeconds`. 위치 = `Lerp(from, 타겟 현재 위치 + 가슴 높이, progress)`(유도탄처럼 타겟을 따라감). 진행 방향을 바라본다.
  - `progress ≥ 1`이면 풀로 반환한다. 이 시점이 sim 도착 틱(= 피격 연출이 나오는 순간)과 프레임 단위로 맞는다.
  - 타겟이 파괴됐으면(Unity null) 마지막 위치를 목표로 쓴다.
  - 안전장치: 화면 시간 5초 초과 시 강제 반환.
- 발사 시점 = `ShowAttack`(`OnAttackStarted`). 명중/회피와 관계없이 발사한다(회피는 도착 때 Dodge로 보임). 머즐 = 공격자 위치 + 높이 오프셋(잠정 1.2m, TODO 튜닝).
- 속도 튜닝은 **sim 데이터 `HeroClassTable.ProjectileSpeed` 한 곳**에서 한다(combat-projectile §2). 뷰에는 속도 값이 없다.
- 에셋: Arrow = KayKit `arrow_bow.fbx`, MagicOrb·LightOrb = Sphere + URP Unlit 발광색(파랑/노랑) 머티리얼(placeholder).
- **라운드 종료 정리**: sim이 비행 중 투사체를 버리므로(combat-projectile Q3), `ProjectilePool.ReleaseAll()`을 라운드 종료 시 부른다. `MatchLauncher`가 `MatchController` 상태가 `RoundInProgress`에서 벗어나는 것을 감지해 호출한다(HUD처럼 상태 pull, 이벤트 구독 없음).
- 매치 종료는 씬 언로드로 일괄 소멸한다.
- **V3 구현 세부 (2026-10-27)**:
  - 풀은 `HeroVisualContext.Projectiles`로 각 `HeroView`에 전달한다(null 허용 = 투사체 없음, Warn 1회). `MatchLauncher`가 `Init(assets, clock)` 후 뷰 생성 전에 넣는다.
  - 종류는 `catalog.Find(CharacterId).Projectile`로 정한다. `HeroView.ShowAttack(target, flightSeconds)`가 `flightSeconds > 0`일 때 `pool.Launch(characterId, 머즐, target, 피격 높이, flightSeconds)`를 부른다.
  - 머즐 높이 1.2m, 피격 높이 1.0m는 `HeroView` 직렬화 값(TODO 튜닝).
  - **`ProjectileView`는 풀이 생성 시 `AddComponent`로 붙인다** — 프리팹은 모양만 있다(+Z가 진행 방향).
  - 프리팹이 캐시에 없으면 그 발사는 건너뛰고 `Load`로 데운다(Warn 1회/종류).
  - 진행률 계산은 순수 static 헬퍼(`ProjectileMotion`)로 분리해 EditMode 테스트한다.
- **V3 스모크 반영 (2026-10-27)**:
  - **발사 위치 = 무기 손**: 오브가 몸 중앙에서 나와 어색했다. 카탈로그 엔트리 `MuzzleHand`(마법사·사제 Right, 궁수 Left)의 손 슬롯 월드 위치에서 발사한다(`HeroModel.TryGetMuzzle`). None이거나 모델이 없으면 몸 중앙 + `_muzzleHeight`.
  - **`Ranged_Magic_Raise` 제외**: 손을 드는 준비 동작이 길어 모션 도중에 투사체가 나갔다. 발사는 sim 틱에 고정이라 뷰 지연으로 맞추기 어렵다(비행 0.3~0.8초) → 빨리 쏘는 클립 2개(Shoot / Spellcasting)를 교대한다. 공격 클립은 **동작 초반에 쏘는 것**만 쓴다.

## §10 라이프사이클 (체크리스트 1)

```
[부팅]      GameBootstrap (BeforeSceneLoad) → AddressablesAssetService 등록(GameServices.Assets)
            → HeroVisualPreload.Start: 카탈로그 + 전 AssetReference 비동기 로드 시작 (영구 보유, 앱 수명)
            → Lobby 씬 로드는 기다리지 않고 바로 진행

[Lobby 씬]  FormationStage.SpawnPawn → FormationPawn.Init → HeroModel.Request(assets, charId)
              → 캐시에 있으면 즉시 모델 / 아직이면 캡슐 → 로드 완료 콜백에서 모델로 교체 → Idle
            DespawnPawn → Destroy(pawn)  (모델은 자식이라 함께 파괴)
            SceneFlow.LoadScene(Match) → Lobby 전부 파괴

[Match 씬]  Setup: FormationStage 아군 + 적 미리보기 pawn (위와 같음)
            전투 시작: stage.Deactivate (pawn 정리, 기존)
                    → SpawnTeam: Instantiate(HeroView) → Bind(ctx) → HeroModel.Request (캐시 → 즉시) → Idle
            RoundInProgress: LateUpdate(위치/회전/Moving/TimeScale) + Observer(공격/피격/회피/사망)
                    → 투사체: 풀에서 Get → 도착/수명 → Release
            RoundEnd·TacticEdit: TimeScale 1, 전원 Idle(생존자) / Death 유지(사망자)
            MatchEnd → 결과 화면 → SceneFlow.LoadScene(Lobby) → 뷰·모델·풀·투사체 전부 파괴
```
- **앱 수명**: `AddressablesAssetService`와 그 캐시(로드된 카탈로그·모델·애니·무기·투사체 프리팹). v1은 해제하지 않는다.
- **씬 수명**: 뷰·pawn·모델 인스턴스·풀·인플라이트 투사체. 씬 언로드로 파괴되며, 에셋 캐시는 영향받지 않는다.
- **비동기 경계**: 로드 콜백이 파괴된 `HeroModel`에 도착할 수 있다 → 콜백 첫 줄 Unity-null 가드(§4.1). Fast Enter Play Mode: `GameServices.Reset()`이 서비스를 새로 만들므로 이전 세션 캐시는 버려진다(Addressables 자체 캐시는 Play 종료 시 정리됨).

## §11 이벤트 인벤토리 (체크리스트 2)

| 이벤트 | 발행 | 구독/처리 | 경로 일관성 |
|---|---|---|---|
| `OnAttackStarted` (신규, combat-projectile §4) | `CombatSimulation.Attack` 1곳 | `CompositeSimObserver` → `MatchViewObserver` → 공격자 `ShowAttack`(모션 + 투사체 뷰) | 근접·원거리 모든 공격에서 1회 |
| `OnAttackResolved` | `CombatSimulation.ApplyHit` 1곳 | `MatchViewObserver` → 타겟 `ShowHit` (+ `MatchStatsCollector`) | 근접 = Started와 같은 틱, 원거리 = 도착 틱. 헛방·라운드 종료 소멸 = 없음. 회피는 `ShowHit` 안에서 Dodge로 분기 |
| `OnHeroDied` | `CombatSimulation.ApplyHit` 1곳 | `MatchViewObserver` → `PlayDeath` | 근접·원거리 같은 경로. `DebugMatch` End Round Now는 사망을 만들지 않음 → 이벤트 없음(일관) |
| 라운드 종료 | `MatchController` 상태 전이 | `MatchLauncher`가 상태 pull → `ProjectilePool.ReleaseAll()` | 시간 만료·전멸·End Round Now 모두 같은 상태 전이를 거침 |
| 배속 변경 | `MatchController.SetSpeed` (HUD) | 이벤트 없음 — `VisualTimeScale`을 매 프레임 pull | |
| 상태 전이(RoundEnd 등) | `MatchController.SetState` | 이벤트 없음 — `VisualTimeScale`이 상태를 반영 | |
| 투사체 도착 | `ProjectileView` 자체 | 풀 Release만 (sim·뷰 통지 없음) | |

- 새로 구독하는 C# 이벤트는 없다. Observer는 생성자 주입(기존 패턴)이라 구독/해제 쌍 규칙의 대상이 아니다.

## §12 시스템 간 통신 (체크리스트 3)

- sim → 뷰: `ISimObserver` 콜백(이산) + `HeroCombatant` 필드 pull(연속, 기존).
- `MatchController` → 뷰·투사체: `VisualTimeScale` 속성 pull(같은 Match asmdef).
- 데이터 → 뷰: `HeroCombatant.CharacterId` → `HeroVisualCatalog.Find`(스폰 시 1회).
- 에셋 → 뷰: `GameServices.Assets`(앱 수명 서비스) → `HeroModel`·`ProjectilePool`이 key로 조회. 씬을 넘어 유지되는 건 이 캐시뿐이다.
- 로비 ↔ 매치: 씬 경계를 넘는 비주얼 **상태**는 없다. 두 씬이 같은 서비스 캐시를 쓴다.

## §13 Mental Simulation (체크리스트 4)

1. 로비 → 편성 무대: 5명이 **각자 모델 + 무기**로 Idle 숨쉬기. 단검 시인은 쌍단검, 엘렌은 완드 + 마법서. 드래그하면 Idle 그대로 따라오고, 구역 밖에서는 어두워지고 빨간 링이 뜸. ✔
2. 전투 준비(Match Setup): 아군 파란 링, 적 미리보기 빨간 링. 적 프리셋 1번 = 오크·단검·마법사·궁수·사제 모델. ✔
3. 전투 시작: 오크 그라르가 Walking으로 접근 → 사거리 진입 → 정지 0.15s 뒤 Idle → 쿨다운이 끝나면 Chop(타겟 쪽 회전) → 다음엔 Slice → 교대. 맞은 적은 빨갛게 번쩍이고 Hit 모션(공격 중이면 플래시만). ✔
4. 리나(궁수) 공격: Bow_Release + 화살 발사(sim 비행 0.4초) → 화살이 도착하는 순간 타겟 HP 감소 + 피격 모션(combat-projectile §8-1). 비행 중 타겟이 죽으면 화살은 시체 위치에서 사라지고 연출 없음. ✔
5. 시인이 회피: Dodge_Left, 다음 회피는 Dodge_Right. ✔
6. 4배속: 애니 4배, 화살 4배. 공격 클립이 쿨다운보다 길면 재시작(P3). ✔
7. 라운드 종료 → TacticEdit: 생존자 Idle 1배속, 사망자는 쓰러진 자세. 아군 모델 클릭 → 선택(HeroView transform 토큰, 변경 없음). ✔
8. 매치 종료 → 결과 화면 → 로비: 씬 언로드로 전부 정리. ✔
9. 카탈로그에 없는 CharacterId(데이터 오류): Warn 1회 + 캡슐로 진행, 전투는 정상. ✔
11. 앱을 켜자마자 로비 편성 무대가 뜸: 프리로드가 아직이면 0.x초 캡슐 → 모델로 교체. 그 사이 사용자가 pawn을 드래그 중이어도 교체는 자식(ModelAnchor) 안에서만 일어나므로 드래그는 끊기지 않음. ✔
12. 프리로드 중 로비 → 매치로 바로 넘어감(극단적으로 빠른 조작): 매치 pawn·HeroView도 같은 Request 경로 → 캡슐 후 교체. 전투 결과에는 영향 없음. ✔
10. 브리딩 자식(CharacterId = 부모 한쪽): 같은 모델로 등장. ✔

## §14 Editor 작업 (사용자 — 빌드시트)

> Claude가 먼저 할 일: 에셋 복사(§3.1), Postprocessor·Builder·런타임 코드 작성. 아래는 그 다음 Editor에서 하는 일.

1. Editor를 열면 임포트가 끝날 때까지 기다린다. Console에서 `KayKit` 관련 Error가 없는지 확인한다.
2. 모델 하나(`Barbarian.fbx`)를 씬에 끌어다 놓고 **텍스처가 보이는지** 확인한다. 분홍색이면 FBX Inspector → Materials → **Extract Materials** → `Materials/`, 각 머티리얼 Shader = URP/Lit, Base Map = `*_texture.png`.
3. 메뉴 `FantasyManager > Art > Build Hero Animators` 실행 → `Animators/`에 6개 파일이 생기는지 확인한다.
4. **Addressables 초기 설정**(최초 1회): `Window > Asset Management > Addressables > Groups` → **Create Addressables Settings**(→ `Assets/AddressableAssetsData/` 생성, 커밋 대상). 같은 창의 `Play Mode Script` = **Use Asset Database**. `AddressableAssetSettings` Inspector → **Build Addressables on Player Build** 켜기.
5. `Create > FantasyManager > Hero Visual Catalog` → `Assets/_Project/Art/Characters/KayKit/HeroVisualCatalog.asset`. Inspector 상단 **Addressable 체크 + 주소 `HeroVisualCatalog`**. 엔트리 5개를 §5.2 표대로 드래그한다(드래그한 모델·Override·무기는 자동으로 Addressable이 됨). 투사체 3칸은 V3에서 채운다.
6. **`HeroView.prefab`**:
   - `ModelAnchor`(빈 GameObject, 위치 0, 회전 0)를 추가한다.
   - `TeamRing`(Quad, 회전 X 90, Y 0.02, 스케일 1.2, 머티리얼 `M_SelectionRing`)을 추가한다.
   - HeroView 컴포넌트의 `_modelAnchor`·`_teamRing` 슬롯에 드래그한다.
7. **`FormationPawn.prefab`**: 같은 방식으로 `ModelAnchor`·`TeamRing`을 추가하고 슬롯에 연결한다.
8. **씬 배선 (V3)**: Match 씬에 `ProjectilePool` GameObject를 새로 만들고 → `MatchLauncher._projectilePool`. 투사체 프리팹 3종은 V3에서 만드는 방법을 안내하고, 카탈로그 투사체 칸에 드래그한다. (카탈로그는 주소로 로드하므로 씬 배선이 필요 없다.)
9. Play Mode 스모크(§15).

> 정확한 RectTransform 같은 값은 필요 없다(3D).
>
> **V1 스모크 확정값 (2026-10-23)**: `HeroView.prefab` **Hp Bar Height Offset = 3**(KayKit 모자·투구 포함 키가 캡슐보다 큼, 기존 2는 겹침) · 카탈로그 궁수(CharacterId 2) **Left Hand Prop Rotation = (0, 180, 0)**(활줄이 몸 쪽) · Model Scale = 1 전원(조정 불필요) · 활 = 왼손 확정.
> 카탈로그 작성 함정: Addressable 체크 시 주소 기본값이 **파일 경로**로 들어감 → `HeroVisualCatalog`로 직접 고쳐야 함. Inspector에서 배열을 늘리면 Id·Scale이 0으로 들어감 → `OnValidate` 경고/보정(2026-10-23 추가).

## §15 슬라이스 · 검증

| 슬라이스 | 내용 | 검증 |
|---|---|---|
| **V0 Addressables 기반** | 패키지 설치 + asmdef 참조(승인), `IAssetService`/`AddressablesAssetService`(Core), `GameServices.Assets` 등록 | EditMode + CLI → 빌드시트 4 |
| **V1 매치 모델 + 애니** | 에셋 복사, Postprocessor, AnimatorBuilder, `HeroVisualCatalog`, `HeroVisualPreload`, `HeroModel`, `HeroCombatant.CharacterId`, `VisualTimeScale`, HeroView §7, MatchViewObserver 개명 | EditMode + CLI → 빌드시트 1~3·5·6 → 매치 스모크(§13 3·5·6·7·9) |
| **V2 편성 무대 모델** | FormationPawn §8 | 로비·Setup 스모크(§13 1·2·11) |
| **V3 투사체** | ProjectilePool/View §9, 프리팹 3종, 라운드 종료 정리. **선행 = `combat-projectile.md` P1**(sim 투사체 + 관찰자 Started/Resolved) | 매치 스모크(§13 4·6) |

- **EditMode 테스트(신규)**:
  - `AddressablesAssetService`를 뺀 로직은 가짜 `IAssetService`로: `HeroModel.Request`가 즉시/지연/실패 세 경우에 캡슐↔모델을 맞게 전환하는지, 지연 중 받은 `Dead`가 모델 생성 후 적용되는지
  - `HeroVisualCatalog.Find`(히트/미스/중복 id는 첫 항목), `CollectAllKeys`(빈 칸 제외)
  - `CombatantFactory`가 두 경로 모두 `CharacterId`를 채우는지
  - `VisualTimeScale`(RoundInProgress = 배속, 그 외 1)
  - Editor 테스트: 빌더 클립 표의 **모든 이름이 애니 FBX에 실제로 있는지**(클립 이름 오타를 Play 전에 잡음)
  - 기존 결정성 골든 테스트가 그대로 통과해야 한다(CharacterId는 sim 무관).
- **구현 모델 제안**: Sonnet. 결정성 경로를 건드리지 않는 코스메틱이고 spec이 구체적이다. 리뷰도 Sonnet.
- 스모크 체크는 **동작 단위**로 적는다(11단계 I-2 교훈). 예: "공격 모션이 보인다"가 아니라 "오크가 Chop → Slice 교대", "회피 시 Dodge".

## §16 Open Questions

**이번 단계 차단: 없음** (Q1~Q7 결정 완료, 2026-10-21. 연계 spec `combat-projectile.md`도 2026-10-22 결정 완료).

- ✅ **Q1 캐릭터 ↔ 모델 매핑** → §5.2 표 그대로(사용자 2026-10-21).
- ✅ **Q2 리그 타입** → **Generic**(사용자 2026-10-21). 판단 근거:
  - Generic: 모델과 애니가 같은 뼈대(뼈 이름까지 일치 확인)라 그대로 재생된다. 리타깃 왜곡이 없고(큰 머리 비율의 KayKit에서 Humanoid 리타깃은 팔·손 위치가 살짝 어긋날 수 있음), 모바일에서 리타깃 비용도 없다.
  - Humanoid: Mixamo 등 **다른 뼈대의 애니를 섞을 수 있고**, Foot IK와 Avatar Mask를 쓸 수 있다. 학습 가치가 있다.
  - 바꾸는 비용: Postprocessor 한 줄 + 재임포트. 나중에 다른 팩 애니나 Rig_Large 전용 동작(§17)이 필요해지면 그때 바꿔도 된다.
- ✅ **Q3 에셋 참조** → **Addressables 지금 도입**(사용자 2026-10-21 — "직접 참조했다가 다시 바꿀 필요 없음"). 설계 §4.1. 기각안 = v1 직접 참조 + 나중 전환(전환 비용이 중복). ADR-lite 등재 대상. 패키지·asmdef 변경은 V0 GO 때 승인.
- ✅ **Q4 사망 처리** → **시체 유지**(쓰러진 자세 + HP바·링 숨김).
- ✅ **Q5 사제 투사체** → **발사(노란 빛 구체)**. UE 결정("Healer 발사 안 함")을 변경.
- ✅ **Q6 팀 구분** → **발밑 팀색 링**.
- ✅ **Q7 원거리 데미지 타이밍** → **C: sim 안에 투사체 비행 시간, 도착 틱에 데미지**(사용자 2026-10-21). 별도 spec `combat-projectile.md`(전투 규칙 변경, 결정성 핵심). 기각: (A) 즉시 데미지 + 코스메틱 투사체(화면 불일치), (B) 뷰에서만 연출 지연(sim과 화면이 어긋난 상태를 관리해야 함).
- ⏸ **Q8 이동 Walking 속도 배수 / 공격 클립 선택 / 스케일·손 위치** — 잠정값이다. **decide-by**: 각 슬라이스 스모크(튜닝 항목, 결정 아님).
- ✅ **애니 구동 방식** — AnimatorController + Override(UE AnimBP Template 대응). 대안인 Playables API 코드 구동은 기각했다. 에셋이 없는 대신 상태 디버깅이 Animator 창으로 안 보인다.

## §17 v2 확장 백로그

- **승리/패배 연출** — 매치 종료 시 승리팀 `Cheering`(Simulation 세트). 지금은 결과 화면이 전장을 덮어서 보이지 않음 → 결과 연출 단계(rewards-season 백로그)와 함께.
- **스킬 애니** — 스킬 시스템 도입 시(design combat §4.1 "스킬"). `Ranged_Magic_Summon`, `Melee_2H_Attack_Spin` 등 여분 클립 활용.
- **사제 힐 모션** — 힐 기능 도입 시 `Ranged_Magic_Spellcasting` + 아군 대상 빛 효과.
- **머즐 = `handslot` 뼈** — 지금은 위치 + 높이. 활·지팡이 끝에서 발사.
- **impact VFX(자리 표시 완료 — skills K3, 실제 에셋은 ⏸Q9), 데미지 숫자 팝업(완료 — skills K3), 회피 "MISS" 텍스트(완료 — skills K3), 근접 슬래시 트레일.**
- **Addressables 해제 정책** — v1은 영구 보유. 캐릭터 수가 늘어 메모리가 문제되면 씬/화면 단위 Release, v2 원격 카탈로그(서버 다운로드 캐릭터 패치).
- **Rig_Large** (애니 팩에 포함, 이번 반입 제외) — 덩치 큰 체형용 뼈대다. 뼈 이름은 Medium과 같고 비율만 다르다(2026-10-21 마네킹 비교). ① **보스·탱커 체형 캐릭터 도입 시** 해당 모델(다른 KayKit 팩)에 그대로 사용한다(Generic 가능). ② Large 전용 동작(`Melee_Unarmed_Smash`, `Melee_2H_Slam`, `Melee_Dualwield_SlashCombo`, `Flexing` 등)을 **Medium 캐릭터에 쓰려면 Humanoid 리타깃이 필요**하다(Generic은 비율이 덮어써져 체형이 왜곡됨) → 스킬 애니 도입 시 Q2 재검토.
- **캐릭터 추가 시** KayKit 다른 무료 팩(Skeletons 등, 같은 `Rig_Medium`) — 카탈로그 엔트리 + 빌더 표 한 줄 추가로 확장.
- **NavMesh(v2)** 이동 시 실제 속도 기반 Move 블렌드(Walk↔Run)로 교체.
- **장비 시스템**(design `equipment.md`) — 무기 슬롯이 장비에 따라 바뀜(`RightHandProp`/`LeftHandProp`를 런타임 교체).
