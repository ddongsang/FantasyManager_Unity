# 영웅 풀 확장 + 성격 전투 연결 — 구현 명세 [Unity, v2]

> design: `docs/design/02-systems/hero-roster.md` (확정 2026-12-09). 이 문서는 단계별로 채운다.
> **이번 판(2026-12-09) = R1 에셋 · R2 스킬 · R2b 이동.** R3 리더 · R4 영웅 · R5 성격 · R6 측정은 §9 자리만 잡아 두고, 앞 단계가 끝난 뒤 이어서 쓴다.
> 상태: **R1·R2·R2b 확정 (사용자 2026-12-09)** — 수치는 전부 `TODO` 잠정. R1 구현 완료(2026-12-10), R2 구현 완료(2026-12-11), R2b 구현 완료(2026-12-11). 다음 = R3.

## 0. 범위

### 0.1 단계와 이 판의 범위
| 단계 | 내용 | 이 판 |
|---|---|---|
| R1 에셋 | KayKit Skeletons · Fantasy Weapons 반입, `HeroVisualCatalog` 12칸 | ✅ §2 |
| R2 스킬 | 이동 없는 새 유전 스킬 9종 + 강화판 | ✅ §3 |
| R2b 이동 | 스킬 이동(도약·순간이동·이탈 도약) sim·뷰 + 스킬 3종 | ✅ §4 |
| R3 리더 | 리더 효과 12종 | ⏸ §9 |
| R4 영웅 | `CharacterTable` 12행 + 가챠·영입 풀 | ⏸ §9 |
| R5 성격 | 성격 효과 데이터·sim·영웅 상세 표시 | ⏸ §9 |
| R6 측정 | design §7 | ⏸ §9 |

- 순서: R1 → R2 → R2b → R3 → R4 → R5 → R6. R2는 R1과 독립이지만 커밋 단위를 작게 하려고 순서대로 간다.
- **새 영웅 12명은 R4에서야 게임에 나온다.** 데이터 검증기가 `CharacterTable`의 스킬·리더 참조를 검사하므로(`DataValidator` — `SkillBasicDominanceTable`·`LeaderTraitTable`에 없는 Id = 오류), 스킬(R2·R2b)과 리더(R3) 행이 먼저 있어야 한다. 그래서 R1의 모델 확인은 기존 캐릭터 칸을 잠깐 바꿔 보는 수동 확인으로 한다(§2.5).

### 0.2 이 spec이 design과 다르게 / 더 정한 것 (전부 ✅ 사용자 2026-12-09)
| # | design | spec | 이유 |
|---|---|---|---|
| ✅ S1 | (§2 ※, ⏸Q13) 도약 강타는 이동·피해·감속 효과 3개 | **(사용자 2026-12-09 확정)** **이동은 효과 칸이 아니라 스킬 자체의 속성**(`SkillTable`에 `MoveKind`·`MoveDistance`·`MoveSeconds` 열). 효과 칸은 기존 2칸 그대로 → 피해 + 감속 | 효과 칸을 3개로 늘리면 모든 스킬 코드·검증·UI가 바뀐다. 이동은 "대상에게 거는 효과"가 아니라 "시전자가 하는 동작"이라 스킬 속성이 자연스럽다 |
| ✅ S2 | (§2.1) 도착 칸 반경 안에 빈 칸이 없으면 스킬을 쓰지 않고 쿨다운도 소모하지 않음 | **항상 가장 가까운 빈 칸으로 내린다**(기존 `NavGrid.SnapToFree` — 경유 지점·Flank와 같은 규칙). "못 쓰는 경우"가 없다 | 맵 검증기가 빈 칸이 하나도 없는 맵을 막으므로(map-terrain §8) 실패 경로는 오지 않는다. 쿨다운을 되돌리는 경로가 없어 단순하고 결정적이다 |
| ✅ S3 | (⏸Q14) 비행 중 영웅에게 이미 날아오던 투사체 | **그대로 맞는다**(목표 = 그 순간의 영웅 위치). 보존 후퇴 중 영웅과 같은 규칙 | 기존 투사체는 "대상이 살아 있으면 맞는다"(combat-projectile). 비행만 예외를 두면 규칙이 둘이 된다. 새로 노릴 수 없는 것만 다르다 |
| ✅ S4 | (§2 17 생명 흡수) | **(사용자 2026-12-09 확정)** 스킬 선택의 "HP 가득한 대상 제외" 필터(skills §8.2)를 **대상에게 거는 Heal(Scope = Target)**만 보게 고친다 | 지금은 Heal 부품이 하나라도 있으면(자신에게 거는 Heal 포함) 필터가 걸려, 적 대상 스킬이 HP 가득한 적을 고르지 못한다. 생명 흡수는 S5로 Heal 부품이 없어져 직접 걸리지 않지만, 앞으로 "적 공격 + 자신 회복" 스킬이 생기면 같은 문제가 나므로 미리 고친다. 기존 Heal 스킬은 전부 Scope = Target이라 동작이 바뀌지 않는다 |
| ✅ S5 | (§2 17) 효과 2 = Heal 자신 0.8 (= 시전자 공격력 × 0.8, 입힌 피해와 무관) | **(사용자 2026-12-09 확정)** 새 효과 부품 **`LifeSteal`** — 이번 시전에서 **실제로 깎은 HP × Power**만큼 시전자 회복(§3.4). 생명 흡수 E2 = `LifeSteal Caster 0.7` | 흡혈이라면 회피당하면 회복도 없어야 한다. 기존 Heal(Caster)은 공격력 기준이라 회피·보호막·높은 방어와 무관하게 같은 양을 회복한다. 입힌 피해 기준이면 회피 = 0이 자연스럽게 된다. design "새 부품은 이동 1개"에 부품이 하나 더 늘어난다 |
| ✅ S6 | (§2 13 뒤로 도약) "가장 가까운 적에게서 멀어짐" | 멀어지는 기준 = **스킬의 주 대상**. 자동 규칙(`EnemyWithin`)이 고르는 주 대상이 가장 가까운 적이다 | 작전 슬롯으로 쓸 때(예: "HP 낮은 적") 그 적에게서 멀어진다 — 슬롯 의도와 맞다 |
| ✅ S7 | (§2 18 축복의 기도) 자동 규칙 "표적 있음" | **`AllyRecentlyAttacked`**(최근 맞은 아군 중 HP 비율 최저) | "표적 있음"은 주 대상이 시전자 자신이라 남에게 걸 수 없다 |
| ✅ S8 | (§2 19 성역) 사거리 없음 | **`Range = 250`**(반경과 같게) | 반경이 시전자 중심이라, 사거리가 공격 사거리(500)면 HP 낮은 아군이 반경 밖에 있는 채로 시전해 정작 그 아군은 못 받는다. 사거리 250이면 아군 스킬 접근(skills §8.4)으로 다가간 뒤 쓴다 |
| ✅ S9 | (§3.1) 투사체 스킬 14~17 `Range = 0` (검증기가 Warn) | **(사용자 2026-12-11 확정)** `Range = 0` = 시전자 기본 공격 사거리는 원래 규칙(skills §2.2·§8)이다. 검증기의 "`Delivery=Projectile`인데 `Range <= 0`" **Warn을 없앤다**(skills §2.2 정정). 14~17은 의도적으로 0 — 사거리를 따로 정하고 싶으면 그 행의 `Range`만 고친다 | 범위 투사체는 기본 공격 사거리에서 쏘는 게 자연스럽고, 기본 사거리가 클래스마다 달라 한 값으로 못 박기도 어렵다. 0이 유효한 값인데 Warn이 나면 "경고 0" 검사(`ShippedRows_NoIssues`)가 계속 실패한다 |
| ✅ S10 | (§3.4) `LifeSteal` 회복 = `caster.Heal(amount)` | **(사용자 2026-12-11 확정)** 회복은 **`_sim.ApplySkillHeal(caster, amount)`** — 치유 스킬과 같은 경로라 시전자 팀의 리더 효과 `HealReceivedUp`(축복)이 적용된다. 처치 회복(전리품 사냥꾼)은 여전히 제외(deck-leader §7.4) | 흡혈도 스킬이 주는 "받는 치유"라 축복이 있으면 늘어나는 게 자연스럽다. deck-leader §7.5에 한 줄 추가 |

---

## 1. 아키텍처 & 파일

### 1.1 신규
| 파일 | 어셈블리 | 단계 |
|---|---|---|
| `Art/Characters/KayKit/Models/Skeletons/*.fbx` + `skeleton_texture.png` | (에셋) | R1 |
| `Art/Characters/KayKit/Props/Weapons/*.fbx` + 무기 팩 텍스처 | (에셋) | R1 |
| `Art/Characters/KayKit/License_Skeletons.txt` · `License_FantasyWeapons.txt` | (에셋) | R1 |
| `Scripts/Editor/HeroVisualCatalogBuilder.cs` | Editor | R1 |
| `Scripts/Combat/Skills/SkillMove.cs` — 도착 지점 계산(순수 함수) | Combat | R2b |
| `Tests/EditMode/…/SkillMoveTests.cs` · `HeroRosterSkillTests.cs` | Tests | R2·R2b |

### 1.2 수정
| 파일 | 변경 | 단계 |
|---|---|---|
| `Data/SkillTable.csv` · `SkillBasicDominanceTable.csv` | 행 추가, `SkillTable` 열 3개 추가(맨 끝) | R2·R2b |
| `Data/ConstantTable.csv` | 키 2개 | R2b |
| `Scripts/Data/CombatTableData.cs` (`SkillData`) | 필드 3개(맨 끝) | R2b |
| `Scripts/Data/SkillDataValidator.cs` | `LifeSteal` 이름·검사(R2), 이동 열 검사·자동 규칙 이름 2개(R2b) | R2·R2b |
| `Scripts/Combat/Skills/SkillEnums.cs` | `SkillEffectType.LifeSteal`(R2), `SkillMoveKind`·`SkillAutoRule` 값 2개(R2b) | R2·R2b |
| `Scripts/Combat/Skills/SkillDef.cs` | `HasHeal` 정의(S4), 이동 필드 | R2(S4)·R2b |
| `Scripts/Combat/Skills/SkillTargeting.cs` | 새 자동 규칙 2개 | R2b |
| `Scripts/Combat/Skills/SkillExecutor.cs` | `LifeSteal` 적용(R2), 이동 처리·착지 적용(R2b) | R2·R2b |
| `Scripts/Combat/Skills/ISkillObserver.cs` | `OnSkillMoved` | R2b |
| `Scripts/Combat/HeroCombatant.cs` | 비행 상태, `IsTargetable` | R2b |
| `Scripts/Combat/CombatSimulation.cs` | 비행 턴, 사망·라운드 리셋 정리 | R2b |
| `Scripts/Match/HeroView.cs` · `MatchViewObserver` · `Visuals/SkillVisualCatalog` 칸 | 포물선 높이, 순간이동 연출, 스킬 모션 | R2·R2b |
| `ISkillObserver` 구현체 전부(뷰·통계·테스트 가짜) | 빈 `OnSkillMoved` 추가 | R2b |

- asmdef·`manifest.json`·`ProjectSettings` 변경 없음.

---

## 2. R1 — 에셋 반입

### 2.1 반입할 파일
원본 = `D:\Download\KayKit_Skeletons_1.1_FREE.zip`, `D:\Download\KayKit_FantasyWeaponsBits_1.0_FREE.zip` (둘 다 CC0). 압축은 **스크래치 폴더**에 풀고 필요한 파일만 복사한다(zip 안의 `.gltf`·`.bin`·`.glb`·Unity 패키지 폴더는 가져오지 않는다).

| 팩 | 가져올 것 | 위치 |
|---|---|---|
| Skeletons | `Skeleton_Warrior.fbx`, `Skeleton_Rogue.fbx`, `Skeleton_Mage.fbx`, `Skeleton_Minion.fbx`, `skeleton_texture.png` | `Models/Skeletons/` |
| Skeletons | `Skeleton_Axe.fbx`, `Skeleton_Blade.fbx`, `Skeleton_Staff.fbx`, `Skeleton_Crossbow.fbx`, `Skeleton_Quiver.fbx`, `Skeleton_Shield_Large_A.fbx` | `Props/Skeletons/` |
| Fantasy Weapons | §1.2 명단에 쓰는 것만: `hammer_A`, `hammer_C`, `dagger_B`, `bow_A_withString`, `bow_B_withString`, `staff_A`, `staff_B`, `wand_A`, `shield_C` (`.fbx`) + 팩 텍스처 png | `Props/Weapons/` |
| 둘 다 | `License.txt` → 이름 바꿔 `License_Skeletons.txt`, `License_FantasyWeapons.txt` | `KayKit/` |

- 루트 = `Assets/_Project/Art/Characters/KayKit/`. 하위 폴더라서 `KayKitImportPostprocessor`의 `Models/`·`Props/` 접두사 검사에 그대로 걸린다(코드 수정 없음).
- 스켈레톤 팩의 `Rig_Medium_General.fbx`·`Rig_Medium_MovementBasic.fbx`는 **가져오지 않는다** — 이미 `Animations/`에 같은 리그의 애니가 있다.
- 쓰지 않는 무기(검·도끼·창 등)는 지금 가져오지 않는다. 필요할 때 같은 폴더에 추가.
- `.fbx`·`.png`는 `.gitattributes`상 LFS. `.meta`는 Unity가 만든다(손대지 않음).
- **파일 복사는 Editor가 닫혀 있을 때** 한다. 다음 Editor 실행 때 import된다(또는 batchmode import).

### 2.2 텍스처·머티리얼
- KayKit 모델은 팩 텍스처 한 장을 쓴다. Adventurers 반입 때와 같은 방식(hero-visuals §3)으로 FBX 머티리얼이 그 텍스처를 쓰는지 확인 — 깨지면(분홍·흰색) Adventurers 때 기록한 절차를 따른다.

### 2.3 `HeroVisualCatalogBuilder` (Editor 메뉴)
`HeroVisualEntry` 12칸을 Inspector에서 손으로 채우면 칸 × 필드 수가 많아 실수가 나기 쉽다. 그래서 기존 `SkillVisualCatalogBuilder`처럼 **코드 표 → 카탈로그 칸 추가/갱신** 메뉴를 둔다.

- 메뉴: `FantasyManager/Visuals/Update Hero Visual Catalog (Roster)`.
- 코드 표 한 줄 = `CharacterId, 모델 경로, 오른손 소품 경로, 왼손 소품 경로, 오른손 회전, 왼손 회전, 클래스(→ AOC), 투사체 종류, 틴트, 스케일`.
- 동작: 경로 → GUID → `AssetReferenceGameObject`. 같은 `CharacterId` 칸이 있으면 **덮어쓰고**, 없으면 추가. **표에 없는 칸(1~8)은 건드리지 않는다.** 경로가 하나라도 없으면 아무것도 쓰지 않고 오류 목록을 출력.
- Addressables: 새 모델·소품을 카탈로그가 참조하려면 Addressable 항목이어야 한다(hero-visuals V0 규칙). 메뉴가 기존 그룹에 없으면 추가한다(기존 칸이 어떤 그룹에 있는지 따라감).
- 회전·스케일 초기값 = 같은 몸체를 쓰는 기존 칸 값. 무기 쥐는 각도는 R1 스모크에서 맞춘다(`TODO` 표기).

**코드 표 (초안 — 경로는 `KayKit/` 기준)**
| Id | 모델 | 오른손 | 왼손 | 클래스 | 투사체 | 틴트(잠정) |
|---|---|---|---|---|---|---|
| 9 | Models/Skeletons/Skeleton_Warrior | Props/Skeletons/Skeleton_Axe | Props/Skeletons/Skeleton_Shield_Large_A | Warrior | None | 흰색 |
| 10 | Models/Barbarian | Props/Weapons/hammer_C | — | Warrior | None | 갈색 계열 |
| 11 | Models/Skeletons/Skeleton_Rogue | Props/Skeletons/Skeleton_Blade | Props/Skeletons/Skeleton_Blade | Rogue | None | 흰색 |
| 12 | Models/Rogue_Hooded | Props/Weapons/dagger_B | — | Rogue | None | 회색 계열 |
| 13 | Models/Skeletons/Skeleton_Minion | Props/Skeletons/Skeleton_Crossbow | — | Archer | Arrow | 흰색 |
| 14 | Models/Ranger | — | Props/Weapons/bow_B_withString | Archer | Arrow | 짙은 초록 |
| 15 | Models/Rogue | — | Props/Weapons/bow_A_withString | Archer | Arrow | 황토 |
| 16 | Models/Skeletons/Skeleton_Mage | Props/Skeletons/Skeleton_Staff | — | Mage | MagicOrb | 흰색 |
| 17 | Models/Mage | Props/Weapons/staff_B | — | Mage | MagicOrb | 붉은 계열 |
| 18 | Models/Rogue_Hooded | Props/Weapons/wand_A | — | Mage | MagicOrb | 청록 |
| 19 | Models/Knight | Props/Weapons/hammer_A | Props/Weapons/shield_C | Healer | LightOrb | 금색 |
| 20 | Models/Ranger | Props/Weapons/staff_A | — | Healer | LightOrb | 연두 |

- 활을 왼손에 쥐는 것은 기존 리나 칸(Ranger + bow)의 손 배치를 따른다 — 기존 칸과 다르면 기존 칸 쪽에 맞춘다.
- 석궁 사격 모션: 궁수 AOC는 활 모션이다. 석궁에 어색하면 ⏸Q2(§8).

### 2.4 애니메이션
- 스켈레톤 모델은 Adventurers와 같은 `Rig_Medium`이라고 KayKit이 밝힌다 → 기존 `AC_Hero` + 클래스 AOC를 그대로 쓴다. `KayKitImportPostprocessor`가 `Models/` 아래를 기존 모델과 같은 rig 설정으로 import한다.
- 맞지 않으면(T-포즈, 뒤틀림) R1에서 멈추고 보고한다 — 설정 변경은 import 후처리기 수정이라 판단이 필요하다(⏸Q3).

### 2.5 R1 확인
1. batchmode: 컴파일 + EditMode 전체(카탈로그 빌더 순수 로직 테스트 포함).
2. Editor에서 메뉴 실행 → 오류 0, 카탈로그에 9~20칸.
3. **모델 수동 확인 (사용자, 약 5분)**: 카탈로그의 `CharacterId 1` 칸 `Model`을 잠깐 `Skeleton_Warrior`로 바꿔 매치 Play → 대기·이동·공격·피격·사망 모션 확인 → 되돌림. 스켈레톤 4종 중 Warrior·Minion(석궁) 둘이면 충분하다(같은 리그).
4. 새 영웅 12명의 실제 모습 확인은 R4 Play Mode에서.

---

## 3. R2 — 새 유전 스킬 9종 (이동 없음)

### 3.1 `SkillTable.csv` 행 (잠정 `TODO`)
열 순서는 기존 그대로. 표에 없는 열 = 빈 값/0(기존 행과 같은 기본값), `E*_Mul` 기본 1.

| Id | 이름 | 설명 | TargetSide | Delivery | Range | Radius | Center | Cd | AutoRule | Param | E1 | E2 |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 9 | 전투 함성 | 주변 아군의 공격 속도와 방어를 높임 | Ally | Instant | 0 | 300 | Caster | 12 | HasTarget | 0 | StatMod Target, 4초, AttackCooldown ×0.85 | StatMod Target, 4초, Defense ×1.15 |
| 11 | 연막 | 주변 적의 공격을 늦추고 빠르게 빠짐 | Self | Instant | 0 | 250 | Caster | 12 | EnemiesInRadius | 1 | StatMod Target, 3초, AttackCooldown ×1.3 | StatMod Caster, 3초, MoveSpeed ×1.3 |
| 12 | 저격 | 먼 적을 강하게 쏨. 약해진 적에게 더 강함 | Enemy | Projectile | 1100 | 0 | Target | 12 | TargetInRange | 0 | Damage 2.0 (HP 50% 미만 2.6) | — |
| 14 | 독화살 비 | 착탄 지점 주변 적을 중독 | Enemy | Projectile | 0 | 200 | Target | 10 | TargetInRange | 0 | DoT Target 0.25, 5초 | — |
| 15 | 화염 폭풍 | 넓은 범위에 화염 피해 | Enemy | Projectile | 0 | 250 | Target | 12 | TargetInRange | 0 | Damage 1.0 | — |
| 16 | 마력 약화 | 착탄 지점 주변 적의 방어를 낮춤 | Enemy | Projectile | 0 | 150 | Target | 10 | TargetInRange | 0 | Damage 0.6 | StatMod Target, 4초, Defense ×0.75 |
| 17 | 생명 흡수 | 적에게 피해를 주고 입힌 피해만큼 회복 | Enemy | Projectile | 0 | 0 | Target | 8 | TargetInRange | 0 | Damage 1.2 | LifeSteal Caster 0.7 (§3.4) |
| 18 | 축복의 기도 | 공격받는 아군의 공격 속도와 방어를 높임 | Ally | Instant | 600 | 0 | Target | 10 | AllyRecentlyAttacked | 0 | StatMod Target, 4초, AttackCooldown ×0.75 | StatMod Target, 4초, Defense ×1.2 |
| 19 | 성역 | 주변 아군을 회복하고 방어를 높임 | Ally | Instant | 250 | 250 | Caster | 12 | AllyHpBelow | 80 | Heal Target 0.6 | StatMod Target, 4초, Defense ×1.25 |

- `ProjectileSpeed` = 0(클래스 → 상수 fallback, 기존 규칙).
- 투사체 스킬 14·15·16·17의 `Range` = 0은 의도 — "시전자 기본 공격 사거리"(S9). 12 저격만 1100으로 못 박는다.
- **강화판** 108·109·111·112·114~119 — 기존 규칙(skills §12.2): Power ×1.3, StatMod 배율은 1에서 먼 쪽으로 30% (`1 + (Mul − 1) × 1.3`), 지속 +1초. HP 문턱(`BonusHpBelow`)·반경·사거리·쿨다운은 그대로. 이름 = 원래 이름 + `+`, 설명 끝 ` (강화)`.
- 8·10·13(이동 스킬)은 R2b(§4.6).

### 3.2 `SkillBasicDominanceTable.csv`
| Id | AlleleName | Dominance |
|---|---|---|
| 8 | 도약 강타 | Recessive |
| 9 | 전투 함성 | Recessive |
| 10 | 그림자 걸음 | Recessive |
| 11 | 연막 | Recessive |
| 12 | 저격 | Dominant |
| 13 | 뒤로 도약 | Recessive |
| 14 | 독화살 비 | Recessive |
| 15 | 화염 폭풍 | Dominant |
| 16 | 마력 약화 | Recessive |
| 17 | 생명 흡수 | Dominant |
| 18 | 축복의 기도 | Recessive |
| 19 | 성역 | Recessive |

- 8·10·13 행은 **R2b에서** 추가한다. 우성 스킬 행만 있고 `SkillTable` 행이 없으면 `SkillCatalog.Find`가 null(스킬 없음) — 그 상태로 커밋하지 않는다.

### 3.3 S4 — Heal 필터 범위 (`SkillDef.HasHeal`)
- 지금: `Effects` 중 `Type == Heal`이 하나라도 있으면 true.
- 변경: `Type == Heal && Scope == Target`인 부품이 있을 때만 true. 이름은 그대로(주석으로 뜻 명시).
- 영향: 기존 Heal 스킬 3(치유)·103·205는 모두 Scope = Target → 동작 동일. 이번 새 스킬 중에도 영향받는 스킬은 없다(17은 `LifeSteal`이라 Heal 아님) — 앞으로 "적 공격 + 자신 Heal" 스킬을 위한 방어적 수정.

### 3.4 S5 — 새 부품 `LifeSteal`
- `SkillEffectType`에 `LifeSteal` 추가(맨 끝). `SkillDataValidator.EffectTypeNames`에도.
- **뜻**: 같은 시전에서 이 스킬의 `Damage` 부품이 대상들에게 **실제로 깎은 HP의 합 × `Power`**만큼 시전자를 회복한다.
- **"실제로 깎은 HP"** = `ApplyDamage`의 반환값(skills §4.2 — 보호막이 흡수한 양은 빼고, 처치 시 남은 HP까지만). 그래서:
  - 회피 → 0 (피해 없음) → 회복 0.
  - 보호막에 전부 막힘 → 0 → 회복 0. 보호막이 흡혈의 카운터가 된다.
  - 처치 → 남은 HP까지만 센다(과잉 피해 제외).
- **적용 시점**: skills §6.3 루프에서 `Damage` 부품을 적용할 때마다 `stolen += lost`를 쌓는다(대상 루프 동안, 처리 순서 순). 대상 루프가 끝난 뒤 Caster 단계에서 `LifeSteal` 차례가 오면 `amount = (float)(stolen × Power)` → `stolen > 0`이고 시전자가 살아 있을 때만 `_sim.ApplySkillHeal(caster, amount)`(S10 — 시전자 팀 `HealReceivedUp` 적용, MaxHp 상한 그대로) → `OnHealed(caster, caster, skill, 실제 회복량)`. Caster 부품 여럿이면 E1 → E2 순서(기존).
- **투사체 스킬**: 착탄 때(`ApplyAt`) 계산한다. 주 대상이 날아가는 동안 죽었으면 단일 스킬은 맞을 대상이 없음 → 회복 0. 시전자가 이미 죽었으면 Caster 부품 생략(기존 규칙).
- **반경 스킬**: 맞은 대상들의 합(지금 17은 단일 대상이라 해당 없음).
- **세지 않는 것**: 이후 DoT 틱 피해, 다른 스킬·기본 공격 피해. 오직 이 시전의 `Damage` 부품.
- **결정성**: RNG를 쓰지 않는다(피해 굴림 결과만 읽음). `stolen`은 시전마다 0에서 시작하는 지역 값.
- **검증**:
  | 조건 | 등급 |
  |---|---|
  | `LifeSteal`의 `Scope != Caster` | Error |
  | 같은 스킬에 `Damage` 부품이 없음 | Warn (절대 회복하지 않음) |
  | `Power <= 0` | Error |
- **표시**: 회복 떠다니는 글자는 기존 `OnHealed` 경로(치유와 같은 초록 숫자). 상태 아이콘 없음.
- **강화판**: 기존 숫자 규칙대로 Power ×1.3 (117 = 0.91).
- **HP 가득 필터(S4)**: `LifeSteal`은 Heal이 아니라 필터와 무관하다 — HP 가득한 적에게도 쓴다. 시전자 HP가 가득해도 쓴다(피해가 주목적).

### 3.5 뷰
- `SkillVisualCatalog`에 9칸 — 자리 표시 VFX 색과 스킬 모션만(진짜 VFX는 ⏸skills Q11 그대로). 색: 함성 주황, 연막 회색, 저격 흰색, 독화살 보라, 화염 폭풍 붉은 주황, 마력 약화 남색, 생명 흡수 진홍, 축복 금색, 성역 연한 금색. 모션은 클래스 기본 스킬 모션(미지정 = Animator 자리 표시 클립).
- 상태 아이콘: 새 조합은 기존 `StatusKind`로 전부 표현된다(공격 간격 ↓ = Haste, ↑ = Slow, 방어 ↑/↓ = DefenseUp/Down — `SkillExecutor.StatusKindOf`).
- TacticEdit·영웅 상세의 스킬 이름·설명은 데이터에서 읽으므로 코드 변경 없음.

### 3.6 R2 테스트 (EditMode)
- 스킬별 1개 이상: 대상 집합·부품 적용(9 아군 전원 버프, 11 적 둔화 + 자신 가속, 12 사거리 1100·HP 문턱, 14 범위 DoT, 15·16 범위, 17 피해 + 자신 회복, 18 최근 맞은 아군, 19 사거리 250 접근 후 범위).
- S4: 적 공격 + 자신 Heal(Scope = Caster) 시험용 스킬이 HP 가득한 적을 고른다 / 치유(3)는 HP 가득한 아군을 고르지 않는다(회귀).
- S5 `LifeSteal`: 명중 → 회복 = 깎은 HP × 0.7 / 회피 → 회복 0, `OnHealed` 없음 / 보호막 전부 흡수 → 0 / 처치 → 남은 HP 기준 / 착탄 전 주 대상 사망 → 0 / 시전자 사망 후 착탄 → 회복 없음 / HP 가득한 적에게 시전됨.
- 회귀: 기존 스킬 골든·근접 골든·투사체 테스트 그대로 통과.
- 데이터: `SkillDataValidator` 오류 0, 강화판 숫자 규칙(§3.1) 검사.

---

## 4. R2b — 스킬 이동

### 4.1 데이터 — `SkillTable` 열 3개 (맨 끝에 추가)
| 열 | 형식 | 뜻 |
|---|---|---|
| `MoveKind` | `None` / `Leap` / `Blink` / `Vault` (빈 값 = None) | 이동 종류 |
| `MoveDistance` | float | `Vault`만 — 이동 거리. 나머지는 0 |
| `MoveSeconds` | float | `Leap`·`Vault` — 비행 시간(초). `Blink` = 0 |

- 기존 행은 `MoveKind` 빈 값(= None), `MoveDistance`·`MoveSeconds` = 0 → 지금과 완전히 같다(임포터의 float 파서가 빈 칸을 거부해 0으로 채움. 옛 JSON에 필드가 없어도 기본값 = None/0).
- `SkillData`에 같은 이름 필드 3개(맨 끝). `SkillDef`에 `SkillMoveKind MoveKind`, `float MoveDistance`, `float MoveSeconds` + 메서드 `MoveTicks(dt)`(= `StatusTicks.FromSeconds`, 조립 때는 dt가 없어 시전 때 계산).

### 4.2 enum (`SkillEnums.cs`)
```
enum SkillMoveKind { None, Leap, Blink, Vault }
enum SkillAutoRule { None, TargetInRange, AllyHpBelow, AllyRecentlyAttacked, HasTarget, EnemiesInRadius,
                     TargetBeyond, EnemyWithin }          // 2개 추가 (맨 끝)
```

### 4.3 검증 (`SkillDataValidator`)
| 조건 | 등급 |
|---|---|
| `MoveKind` 이름이 목록에 없음 | Error |
| `MoveKind != None`인데 `Delivery != Instant` | Error |
| `MoveKind != None`인데 `TargetSide != Enemy` | Error (v1 이동 스킬은 전부 적 대상 — 아군 쪽으로 뛰는 스킬은 이번 범위 밖) |
| `Leap`·`Vault`인데 `MoveSeconds <= 0` | Error |
| `Blink`인데 `MoveSeconds != 0` | Warn (무시하고 즉시) |
| `Vault`인데 `MoveDistance <= 0` | Error |
| `Leap`·`Blink`인데 `MoveDistance != 0` | Warn (무시 — 거리는 `Range`가 정함) |
| 강화판(Id−100)의 `MoveKind`가 원본과 다름 | Error |
| `AutoRule = TargetBeyond`인데 `Range <= 0` | Error ("TargetBeyond은 Range를 명시해야 함" — 0은 시전자 기본 사거리라 검증기가 알 수 없다) (2026-12-11) |
| `AutoRule = TargetBeyond`인데 `AutoParam >= Range` (Range > 0) | Error (절대 발동 안 함) |
| `Leap`인데 `Radius <= 0` 또는 `RadiusCenter != Caster` | Error (착지 효과는 착지 지점 둘레 범위로만 정의한다) (2026-12-11) |
| `AutoRule = EnemyWithin`인데 `AutoParam <= 0` | Error |

### 4.4 도착 지점 (`SkillMove.cs`, 순수 함수)
`d = 주 대상 위치 − 시전자 위치`, `dist = |d|`, `u = d / dist` (dist = 0이면 아래 "방향 없음").

| 종류 | 원하는 지점 `p` |
|---|---|
| `Leap` | `dist > LandOffset` → `대상 − u × LandOffset` / 아니면 시전자 위치 그대로(제자리 도약) |
| `Blink` | `대상 + u × BehindOffset` (표적 너머) |
| `Vault` | `시전자 − u × MoveDistance` (주 대상 반대쪽) |

- **방향 없음**(시전자와 대상이 정확히 같은 위치): `u` = 시전자 팀의 "자기 진영 쪽" 단위 벡터의 반대(= 적 진영 쪽). Vault는 그 반대(자기 진영 쪽)로 뛴다. 진영 방향은 combat-baseline의 팀 시작 쪽 규칙과 같다. RNG 없음.
- **최종 지점** = `map != null ? map.Grid.SnapToFree(ClampToArena(p), team) : ClampToArena(p)` — 경유 지점·Flank와 같은 2단계(경기장 경계 → 막힌 칸이면 가장 가까운 빈 칸, 팀 거울 순서). S2.
- `LandOffset` = `Skill_Leap_LandOffset`(잠정 100), `BehindOffset` = `Skill_Blink_BehindOffset`(잠정 100). `ConstantTable`.
- 최대 거리는 따로 없다 — 시전 조건이 `Range` 안이라서(§4.5) Leap 이동 거리 ≤ Range − LandOffset, Blink ≤ Range + BehindOffset.
- 계산은 기존 `SimVec2` 연산(+ − × ÷, `Math.Sqrt` 한 번)만 쓴다. 결정성 규칙(`(float)` 고정)을 지킨다.

### 4.5 자동 규칙 2개 (`SkillTargeting.AutoTarget`)
| 규칙 | 주 대상 | 충족 조건 |
|---|---|---|
| `TargetBeyond` | `c.CurrentTarget`(engaged) | `IsTargetable` && `AutoParam < 거리` && `InSkillRange` |
| `EnemyWithin` | 가장 가까운 노릴 수 있는 적(`ctx.NearestEnemy` — 기존 동률 규칙) | `거리 < AutoParam` && `InSkillRange` |

- 비교: 제곱거리(`SqrDistance` vs `AutoParam²`). 경계: `TargetBeyond`는 **초과**, `EnemyWithin`은 **미만**(정확히 같으면 발동 안 함).
- 작전 슬롯(`GeneticSkill` 행동)으로 이동 스킬을 쓸 때는 기존 셀렉터 규칙 그대로(skills §8.3). 붙어 있을 때 도약을 쓰면 제자리 도약(§4.4).

### 4.6 스킬 행 (`SkillTable.csv`, 잠정 `TODO`)
| Id | 이름 | TargetSide | Delivery | Range | Radius | Center | Cd | AutoRule | Param | E1 | E2 | MoveKind | MoveDistance | MoveSeconds |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 8 | 도약 강타 | Enemy | Instant | 700 | 200 | Caster | 14 | TargetBeyond | 300 | Damage 1.0 | StatMod Target, 3초, MoveSpeed ×0.7 | Leap | 0 | 0.6 |
| 10 | 그림자 걸음 | Enemy | Instant | 600 | 0 | Target | 12 | TargetBeyond | 300 | Damage 1.5 | — | Blink | 0 | 0 |
| 13 | 뒤로 도약 | Enemy | Instant | 200 | 0 | Target | 12 | EnemyWithin | 200 | StatMod Target, 2초, MoveSpeed ×0.7 | — | Vault | 400 | 0.4 |

- 설명: 8 "멀리 있는 적에게 뛰어들어 주변을 내려찍음", 10 "그림자를 타고 적의 등 뒤로 이동해 찌름", 13 "붙은 적을 늦추고 뒤로 뛰어 거리를 벌림".
- 8은 `Radius 200 · Center Caster` → **착지 지점** 중심 반경 안의 적(skills §6.2 — 중심 = 시전자 위치 = 착지 지점).
- 강화판 108·110·113: §3.1 규칙 + 이동 열은 원본과 같다(거리·시간 그대로).
- 우열 행 §3.2(8·10·13 = 열성).

### 4.7 시전과 비행 (sim)

**시전 (`SkillExecutor.Cast` 공통 처리 뒤 — skills §7.1)**
| 종류 | 처리 순서 (시전 틱) |
|---|---|
| `None` | 기존 그대로 |
| `Blink` | ① 도착 지점 계산(§4.4) ② `c.Position = 도착` ③ 지도 있으면 `Path.Dirty = true` ④ `OnSkillMoved(c, skill, Blink, from, to, 0)` ⑤ 효과 적용(§6.3 — 주 대상에게, 굴림 포함) |
| `Vault` | ① 효과 적용(주 대상 둔화) ② 도착 지점 계산 ③ 비행 시작 ④ `OnSkillMoved(…, Vault, from, to, MoveSeconds)` |
| `Leap` | ① 도착 지점 계산 ② 비행 시작(착지 효과 = 이 스킬, 주 대상 기억) ③ `OnSkillMoved(…, Leap, from, to, MoveSeconds)` — **효과는 착지 때** |

- Blink 도착 지점은 시전 순간의 대상 위치 기준. ⑤의 피해는 이동 뒤라 사거리 검사를 다시 하지 않는다(시전 조건에서 이미 확인).
- 시전 공통 처리(쿨다운·`AttackCooldownRemaining`·`RedecideBehavior`·`OnSkillCast`·이동 잠금)는 기존 그대로 먼저.

**비행 상태 (`HeroCombatant`)**
```
int AirborneTicksLeft, AirborneTicksTotal     // > 0 = 비행 중
SimVec2 AirborneFrom, AirborneTo
SkillDef AirborneLandSkill                    // Leap = 착지 때 적용할 스킬, Vault = null
HeroCombatant AirbornePrimary                 // 뷰·이벤트용 (착지 효과 대상 집합은 반경으로 정함)
bool IsAirborne => AirborneTicksLeft > 0
float AirborneProgress                        // VIEW-ONLY: (Total − Left) / Total, 비행 아니면 0
IsTargetable => IsAlive && RetreatRemaining <= 0f && !IsAirborne      // 변경
void ClearAirborne()                          // 전부 0/null
```
- 비행 시작: `Total = Left = MoveTicks`(≥ 1), From = 현재 위치, To = 도착 지점.

**틱 루프 (`CombatSimulation.Tick` ② 영웅 루프)**
```
TickTimers                                    — 기존 (쿨다운·경직 시간 등 그대로 흐름)
if !IsAlive continue
if c.IsAirborne: AirborneTurn(c); continue    — 신규. 보존 후퇴 판정보다 앞
(보존 판정·RetreatTurn·결정·스킬·공격·이동 — 기존)
```

**`AirborneTurn(c)`**
1. `Left--`, `k = Total − Left`.
2. `Left > 0` → `Position = From + (To − From) × (k / (float)Total)`. `Left == 0` → `Position = To`(정확히).
3. 지도 있으면 칸이 바뀌었을 때 `Path.Dirty`(기존 `HeroAi.MarkDirtyIfCellChanged`).
4. **경기장 고정·장애물 밀어내기를 하지 않는다**(비행 중에는 벽 위를 지나간다. 도착 지점은 이미 빈 칸).
5. `c.TickHitStun(dt)` — 경직 시간은 흐르지만 비행을 멈추지 않는다.
6. `Left == 0`이면 **착지**: `AirborneLandSkill != null`이면 `OnSkillDetonated(c, skill, c.Position)` → `SkillExecutor.ApplyAt`(중심 = 착지 지점, 대상 = 반경 안 살아 있는 적, `_processOrder` 순, 굴림 포함 — skills §6.2·§6.3). 그 뒤 `ClearAirborne()`.
- 착지 틱에는 다른 행동(결정·공격·이동)을 하지 않는다. **다음 틱부터 평소대로**(보존 판정 포함).
- **시전 틱의 이동 단계 (2026-12-11)**: Leap·Vault를 시전한 그 틱에는 이동 단계를 건너뛴다(`IsAirborne` 조건). 규칙이 이동 잠금 값(0.6초/Skirmish 0.4초)에 기대지 않게 하려는 것이며, 잠금이 있는 지금 데이터의 결과는 같다. 경기장 고정·장애물 밀어내기 단계는 그대로 둔다. 게임 규칙(경직·CC·피해)은 바뀌지 않는다.

### 4.8 경계와 상호작용 (체크리스트 6)
| 상황 | 규칙 |
|---|---|
| 비행 중 피해(투사체·DoT·범위 스킬) | 받는다(S3). 투사체는 그 순간의 영웅 위치로 날아온다(기존 추적). 범위 스킬은 "살아 있는 영웅" 기준이라 비행 중이어도 반경 안이면 맞는다 |
| 비행 중 사망 | `ClearAirborne()`을 **`ClearStatusesOnDeath()` 안에서** 부른다 — 사망 경로(기본 공격·투사체·스킬 피해·DoT)가 모두 이 함수를 지나므로 한 곳으로 충분하다. 그 자리(보간 위치)에 쓰러진다. 착지 효과 없음 |
| 비행 중 라운드 종료 | 라운드 리셋(`ResetRoundAiState`)에서 비행 중이면 **`Position = AirborneTo`로 이동을 마친 뒤** `ClearAirborne()`(착지 효과·`OnSkillDetonated` 없음). 위치는 라운드 사이에 이월되므로 보간 위치(벽 위일 수 있음)에서 시작하지 않게 한다. `To`는 이미 빈 칸 (사용자 2026-12-11) |
| 아군 스킬(치유·방어막) 대상 | 비행 중인 아군도 대상이 된다(아군 선택은 `IsAlive`, 후퇴 중 아군과 같음. 보간 위치로 사거리 판정) (2026-12-11) |
| 비행 중 새 공격·스킬의 표적 | 안 됨(`IsTargetable` false). 그 영웅을 노리던 적은 다음 행동 박자에 다시 고른다(보존 후퇴와 같은 경로) |
| 역할 반응 고정 표적이 비행 중 | `GetReactionTarget`이 그 동안 null(기존 `locked.IsTargetable` 검사). 고정은 풀리지 않는다 |
| 비행 중인 영웅이 건 도발 | 기존 `IsTaunted`가 `TauntedBy.IsTargetable`을 보므로 **비행 동안 멈춤**, 착지 뒤 남은 시간만큼 다시 유효 |
| 비행 중 도발·상태 효과를 받음 | 걸린다. 도발은 착지 뒤부터 행동에 반영 |
| 보존(후퇴) 문턱을 비행 중 넘음 | 비행 중엔 판정하지 않는다 → 착지 다음 틱 판정(이미 넘었으면 그때 발동) |
| 보존 후퇴 중 영웅 | 이동 스킬을 쓰지 않는다(`RetreatTurn`이 스킬 단계 전에 `continue`, 기존) |
| 도발당한 영웅 | 도발한 적이 주 대상 → 도약·순간이동도 그 적에게(기존 "도발 = 표적 고정") |
| 경유 지점 이동 중 | 스킬 단계는 이동 단계 전이라 이동 스킬을 쓸 수 있다. 착지 뒤 `RouteStep`이 현재 경유 지점(`RouteIndex` 유지)으로 이어 간다 |
| 방진 등 거리 판정 | 비행 중인 영웅은 보간 위치로 계산된다(별도 예외 없음) |
| 이동 잠금·경직 | 시전 시 기존 이동 잠금이 걸리지만 비행은 이동 단계가 아니라 막히지 않는다. 착지 뒤 남은 잠금이 있으면 기존대로 이동 단계를 건너뜀 |
| 아군 스킬 접근 | 비행 중엔 하지 않는다(`AirborneTurn`에서 `continue`) |
| 처리 순서(`_processOrder`) | 바꾸지 않는다. 착지 피해 굴림은 그 영웅 차례에 일어난다 → 결정적 |

### 4.9 관찰자 (`ISkillObserver`)
```
void OnSkillMoved(HeroCombatant caster, SkillDef skill, SkillMoveKind kind, SimVec2 from, SimVec2 to, float seconds);
```
- 발행: §4.7 시전 시 1회(Blink·Vault·Leap 모두). 착지는 기존 `OnSkillDetonated`(Leap만), 피해는 기존 `OnSkillHit`.
- 구현체: `MatchViewObserver`(연출), 통계 수집기(빈 구현), 테스트 가짜(기록). 기존 계약 그대로 — 관찰자는 sim 상태를 바꾸지 않는다.

**이벤트 인벤토리 (체크리스트 2)**
| 이벤트 | 발행 지점 | 경로 | 구독 |
|---|---|---|---|
| `OnSkillCast` | Cast 공통 | 자동·슬롯 동일 | 뷰(모션), 통계 |
| `OnSkillMoved` | Cast 직후(§4.7 표) | 자동·슬롯 동일. 이동 거리가 0인 제자리 도약도 발행 | 뷰 |
| `OnSkillDetonated` | Leap 착지(`AirborneTurn`) | 비행 중 사망·라운드 종료면 **발행 안 함** | 뷰(착지 VFX) |
| `OnSkillHit` | 효과 적용(기존) | Blink = 시전 틱, Vault = 시전 틱, Leap = 착지 틱 | 뷰, 통계 |

### 4.10 뷰 (Match)
- **도약·이탈 도약**: `HeroView`가 매 프레임 sim 위치를 읽는다(기존). 비행 중이면 높이 `y += 4 × H × p × (1 − p)`(`p = AirborneProgress`, `H` = 뷰 상수 잠정 1.5m `TODO`). sim은 높이를 모른다.
- **모션**: `SkillVisualCatalog` 스킬 모션 칸 — 8 = `Jump_Chop`, 13 = `Jump_Full_Short`(이름은 R1에서 확인, 없으면 `Jump_Start`), 10 = 자리 표시(기존 공격 모션). 모션 길이와 비행 시간이 다르면 `HeroModel`의 기존 스킬 속도 조정을 쓴다 — 어색함은 Play Mode에서 조정.
- **순간이동**: sim 위치가 한 틱에 바뀌므로 뷰도 그대로 순간 이동한다. `OnSkillMoved(Blink)` → 출발 지점에 사라짐 VFX, 도착 지점에 나타남 VFX(자리 표시 — 보라·검정), **도착 즉시 주 대상을 바라보게 회전**(기존 회전은 이동 방향을 따라가 표적 반대쪽을 보게 된다).
- HP바·상태 아이콘은 모델을 따라간다(기존 구조) — 비행 높이도 따라가는지 Play Mode에서 확인.
- 진짜 VFX는 skills ⏸Q11 그대로.

### 4.11 `ConstantTable` 키
| 키 | 값(잠정) | 뜻 |
|---|---|---|
| `Skill_Leap_LandOffset` | 100 | 도약 착지 지점이 표적 앞에서 떨어진 거리 |
| `Skill_Blink_BehindOffset` | 100 | 순간이동 도착 지점이 표적 너머로 떨어진 거리 |

### 4.12 R2b 테스트 (EditMode)
- **도착 지점(순수 함수)**: 세 종류 × (열린 맵 / 막힌 칸 → 가장 가까운 빈 칸 / 경기장 경계 밖 → 안으로 / 방향 없음 / Leap 제자리) + 팀 거울 대칭(팀 1 결과 = 팀 0 결과의 X 반전).
- **비행**: 틱 수 = `MoveTicks`, 마지막 틱 위치 = 도착 지점 정확히, 중간 위치 = 선형 보간, 비행 중 `IsTargetable == false`, 착지 다음 틱부터 행동.
- **착지 효과**: 반경 안 적만, 처리 순서 순, 회피 규칙 그대로. 비행 중 사망 → 착지 효과·`OnSkillDetonated` 없음.
- **상호작용**: 비행 중 투사체 명중(S3), 비행 중 라운드 종료 → 리셋, 보존 문턱 지연, 도발당한 영웅의 도약 대상, 경유 지점 이어 가기.
- **자동 규칙 경계**: `TargetBeyond` 정확히 같은 거리 = 미발동, `EnemyWithin` 정확히 같은 거리 = 미발동.
- **결정성**: 이동 스킬이 든 매치를 같은 시드로 2번 → 모든 틱 위치·HP 동일. 팀을 뒤바꾼 거울 매치 = 거울 결과.
- **회귀**: 이동 스킬 없는 매치는 기존 골든 그대로(`MoveKind = None` 경로는 기존 코드).

---

## 5. 라이프사이클 (체크리스트 1)
| 대상 | 생성 | 끝 |
|---|---|---|
| 에셋·카탈로그 칸 | R1 메뉴 실행(Editor) | 영구 |
| `SkillDef`(이동 필드 포함) | 매치 조립 `SkillCatalog.Build` | 매치 끝 |
| 비행 상태 | 이동 스킬 시전 틱 | 착지 틱 / 사망 / 라운드 리셋 |
| 뷰 비행 높이 | 매 프레임 `AirborneProgress` 읽기 | 비행 끝(0) |
| 순간이동 VFX | `OnSkillMoved(Blink)` | 자리 표시 VFX 수명(기존) |
- 씬 경계: 전부 Match 씬 안. 씬을 건너는 상태 없음.

## 6. 시스템 간 통신 (체크리스트 3)
- 데이터 → sim: `SkillTable` JSON → `SkillData` → `SkillCatalog`(조립 1회) → `SkillDef` → `HeroCombatant.Skills`.
- sim → 뷰: 위치·`AirborneProgress`는 **폴링**(기존 Position·HP와 같은 방식), 순간 연출은 `ISkillObserver.OnSkillMoved`.
- 카탈로그(뷰 전용) ↔ sim: 없음(`CharacterId`는 뷰만 읽음 — 기존).

## 7. 머릿속 시뮬레이션 (체크리스트 4)
1. 성채 맵, 우리 팀 두르크(유전 스킬 8)가 성벽 너머 적 궁수(engaged, 거리 650)를 노림 → 행동 박자, 쿨 0 → `TargetBeyond`: 300 < 650 ≤ 700 ✓ → Cast: 쿨 14초, 공격 쿨, `OnSkillCast` → 도착 = 궁수 − u×100 → 그 칸이 성벽 칸 → `SnapToFree` → 가까운 빈 칸 → 비행 시작(0.6초 = MoveTicks), `OnSkillMoved(Leap)` → 뷰: `Jump_Chop` 재생 + 포물선.
2. 비행 중 적 마법사의 화염구가 날아옴 → 대상 살아 있음 → 두르크에게 명중(S3), 경직 시간 생기지만 비행 계속. 적 전사들은 두르크를 노릴 수 없어 다른 표적을 고름.
3. 마지막 틱: 위치 = 도착 지점 → `OnSkillDetonated` → 반경 200 안 적(궁수 + 옆 마법사)에게 피해 1.0 + 감속 → `OnSkillHit` 2회 → 비행 끝. 다음 틱: 두르크는 평소 결정(Reaction/행동 추첨)부터.
4. 적 랫치(유전 스킬 13)는 두르크가 180까지 다가오자 `EnemyWithin`(180 < 200) → 두르크 둔화 → 반대쪽으로 400 뒤 지점 → 경기장 밖이라 안으로 고정 → 비행 0.4초. **빈칸 확인**: 랫치가 구석이면 이탈 거리가 줄어든다 — design D9 "구석에서 의도된 약점"과 일치.
5. 크릭(10)이 그림자 걸음 → 적 힐러 너머 100으로 즉시 이동, 뷰는 사라짐/나타남 + 힐러를 바라봄 → 피해 1.5 굴림. **빈칸 확인**: 힐러가 벽에 붙어 있으면 너머 = 벽 칸 → 빈 칸으로 내림 → 힐러 옆에 선다(괜찮음).

## 8. Open Questions
> **이번 단계에서 막혀 있는 것: 없음** (§0.2 S1~S8 사용자 2026-12-09 확정). 나머지는 ⏸.

- ✅ **Q1 §0.2 결정 S1~S8** — 전부 확정(사용자 2026-12-09). design §2·§2.1·⏸Q13·⏸Q14에 반영.
- ⏸ **Q2 석궁 모션** — 궁수 AOC(활 모션)가 석궁에 어색하면 석궁 전용 AOC를 만들지(애니 팩에 `Ranged_1H`/`2H` 계열이 있는지 확인). decide-by: R1 스모크.
- ⏸ **Q3 스켈레톤 리그 불일치** — 생기면 import 후처리기 설정 분기. decide-by: R1 import.
- ⏸ **Q4 비행 높이 `H`·모션 속도** — decide-by: R2b Play Mode.
- ⏸ **Q5 이동 스킬 수치(거리·쿨·시간)** — design D9 "가끔 넘는다". decide-by: R6 측정(이동 스킬 덱 vs 없는 덱, 두 맵).
- ⏸ **Q6 아군 쪽 이동 스킬**(아군에게 뛰어가 보호 등) — 이번 범위 밖(검증기가 Enemy만 허용). decide-by: 다음 스킬 추가 때.

## 9. 다음 판에서 쓸 것 (R3~R6)
- **R3 리더 효과 12종** — `deck-leader.md` §4.2 효과별 sim 지점·데이터(`LeaderTraitTable` 행·`EffectType`), 표시(리더 바·아이콘). design hero-roster §3.
- **R4 영웅** — `CharacterTable` 12행(design §1.2), `GachaBannerCharTable`·`RecruitPoolTable` 확률·가중(⏸design Q7), 시작 영웅/`DebugStarterTeam`(⏸design Q10), R1 카탈로그 연결 확인 Play Mode.
- **R5 성격** — 효과 데이터 위치(`PersonalityDominanceTable` 열 vs 새 표), AI 수치를 영웅별 배율로 바꾸는 지점(`Combat_EngageHoldMul`·`Combat_Reaction_Timeout_Seconds`·대형 오프셋·`Skill_InitialCooldown_Ratio`·`Combat_Backpedal_SpeedMul`), 능력치 배율 적용 지점(`CombatantFactory`)과 영웅 상세 표시가 같은 계산을 쓰게 하는 공용 함수, 골든 갱신 범위.
- **R6 측정** — design §7 + 이 spec ⏸Q5.

## v2 백로그 (이 spec)
- 아군 쪽 이동 스킬(⏸Q6), 방향 개념·기습 보너스(design 범위 외), 진짜 VFX(skills ⏸Q11).
