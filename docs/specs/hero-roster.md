# 영웅 풀 확장 + 성격 전투 연결 — 구현 명세 [Unity, v2]

> design: `docs/design/02-systems/hero-roster.md` (확정 2026-12-09). 이 문서는 단계별로 채운다.
> **이번 판(2026-12-09) = R1 에셋 · R2 스킬 · R2b 이동.** R3 리더 · R4 영웅 · R5 성격 · R6 측정은 §9 자리만 잡아 두고, 앞 단계가 끝난 뒤 이어서 쓴다.
> 상태: **R1·R2·R2b 확정 (사용자 2026-12-09)** — 수치는 전부 `TODO` 잠정. R1 구현 완료(2026-12-10), R2 구현 완료(2026-12-11), R2b 구현 완료(2026-12-11). **R3 spec 확정(사용자 2026-12-14) — §10**, ✅Q21·Q22 확정(2026-12-14), 구현 대기.

## 0. 범위

### 0.1 단계와 이 판의 범위
| 단계 | 내용 | 이 판 |
|---|---|---|
| R1 에셋 | KayKit Skeletons · Fantasy Weapons 반입, `HeroVisualCatalog` 12칸 | ✅ §2 |
| R2 스킬 | 이동 없는 새 유전 스킬 9종 + 강화판 | ✅ §3 |
| R2b 이동 | 스킬 이동(도약·순간이동·이탈 도약) sim·뷰 + 스킬 3종 | ✅ §4 |
| R3 리더 | 리더 효과 12종 + 스킬 태그(M2용) | ✅ §10 (확정 2026-12-14) |
| R4 영웅 | `CharacterTable` 12행 + 가챠·영입 풀 + 신규 영웅 배너 | ✅ §11 (완료 2026-12-16) |
| R5 성격 | 성격 효과 데이터·sim·영웅 상세 표시 | 구현 완료 2026-12-17 §12 |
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
- R3 파일은 §10.11에 따로 둔다(`SkillTable` 태그 열 2개 `Tag1`·`Tag2` 포함 — 이동 열 3개 뒤 맨 끝).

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
- R3 질문(Q7~Q23)은 §10.13에 있다.

## 9. 다음 판에서 쓸 것 (R3~R6)
- **R3 리더 효과 12종** — **§10 (확정 2026-12-14)**. Open Questions는 §10.13(Q7~Q23).
- **R4 영웅** — `CharacterTable` 12행(design §1.2), `GachaBannerCharTable`·`RecruitPoolTable` 확률·가중(⏸design Q7), 시작 영웅/`DebugStarterTeam`(⏸design Q10), R1 카탈로그 연결 확인 Play Mode.
- **R5 성격** — 효과 데이터 위치(`PersonalityDominanceTable` 열 vs 새 표), AI 수치를 영웅별 배율로 바꾸는 지점(`Combat_EngageHoldMul`·`Combat_Reaction_Timeout_Seconds`·대형 오프셋·`Skill_InitialCooldown_Ratio`·`Combat_Backpedal_SpeedMul`), 능력치 배율 적용 지점(`CombatantFactory`)과 영웅 상세 표시가 같은 계산을 쓰게 하는 공용 함수, 골든 갱신 범위.
- **R6 측정** — design §7 + 이 spec ⏸Q5.

---

## 10. R3 — 리더 효과 12종

> 상태: **spec 확정 (사용자 2026-12-14)** — ❗Q7~Q16 결정 반영(§10.13). ✅Q21(Error)·Q22(열성)도 확정. design: hero-roster §3(배정·우열·등급), deck-leader design §4.2 카탈로그(F1·H1·G3·B4·G4·L4·A2·M1·L2·M2·J2·H2 행 — 2026-12-14 개정).
> 기존 리더 규칙(deck-leader spec §7 — 쓰는 순간 리더 생존 확인 §7.0, 주는 건 합·받는 건 곱 §7.2, 처치 훅 §7.4, 치유 §7.5, 라운드 시작 순서 §7.7)을 **그대로 따르고**, 여기에는 새로 정하는 것만 적는다.
> **이 단계에서 막혀 있는 것: 없음.** 남은 ⏸는 §10.13.

### 10.0 범위
- **포함**: `LeaderTraitTable` 9~20행, `LeaderEffectType` 12개, 해석(`LeaderTraitDef.Resolve`)·검증(`DataValidator`), **스킬 태그**(`SkillTable` 열 2개 — M2용, §10.2.1), sim 12종, 전투 중 표시, EditMode 테스트, 측정 계획.
- **제외 — R4**: `CharacterTable.InitialLeaderTraitId` 연결(새 영웅 9~20 행과 같이 들어간다). 그래서 **R3가 끝나도 게임 화면에는 새 효과가 나오지 않는다** — 기존 8명의 리더 자질은 1~8이고 브리딩 풀에도 9~20이 없다. R3 검증 = EditMode + 측정 도구. Play Mode 확인은 R4(⏸Q19).
- **배정 변경 (사용자 2026-12-14)**: 16 네크라 = ~~I1 세대의 무게~~ → **M1 한마음**. I1은 카탈로그에 미배정으로 남는다. B4는 "첫 피 냄새"(첫 처치 뒤) → **"피 냄새"**(HP 낮은 적이 있는 동안)로 바뀌고, H2 희생의 깃발도 "아군이 쓰러질 때마다" 효과로 새로 정했다. 지속 피해 리더(L1 독한 상처)는 지금 넣지 않는다 — DoT 스킬이 늘면 그때(카탈로그에 남김).
- deck-leader spec §0.2 "카탈로그 미배정 35종 = 범위 밖"·§16 "[v2] 카탈로그 미배정 효과 구현 — 캐릭터 추가 때"의 실행이다. 나머지는 그대로 범위 밖.
- 난수: **12종 모두 RNG를 쓰지 않는다.** 기존 시드 추첨 순서는 바뀌지 않는다(마력 순환 §7.4.1 그대로).

### 10.1 확정한 해석 요약 (사용자 2026-12-14)
| # | 효과 | 결정 | 질문 |
|---|---|---|---|
| R3-1 | F1 명령 전달 | 운영 전술의 **효과 쪽만** ×1.5, 대가는 그대로. 초반 폭발 = 폭발 구간만. **보존 = 후퇴 문턱 HP 40% → 50%**(후퇴 시간 6초 그대로) | ✅Q7 |
| R3-2 | G3 사냥감 지목 | **최대 HP**가 가장 높은 살아 있는 적("탱커 사냥"). 그 적이 쓰러지면 **다음으로 최대 HP가 높은 살아 있는 적**으로 옮김. 동률 = 낮은 `TeamSlot` | ✅Q8 |
| R3-3 | B4 **피 냄새** | **HP 비율 50% 이하인 살아 있는 적이 하나라도 있는 동안** 아군 공격 간격 −8%. 없으면 꺼짐. 매 틱 판정. 처치 훅 없음 | ✅Q9 |
| R3-4 | L4 바람 가르기 | 투사체 = 기본 원거리 공격 착탄 + 투사체 스킬 착탄 피해. DoT·즉발·자기 대상 투사체 스킬 제외 | ✅Q10 |
| R3-5 | L2 주문 증폭 | 스킬 피해 = **스킬 `Damage` 부품만**(즉발·투사체 모두). **DoT 제외** | ✅Q11 |
| R3-6 | M1 한마음 (I1 대체) | 리더와 **발현 성격이 같은** 아군 공격 간격 −10%, 리더 포함 | ✅Q12 |
| R3-7 | M2 같은 가르침 | **스킬 태그**: 리더 유전 스킬과 태그를 **하나 이상 공유**하는 유전 스킬을 가진 아군 — 유전 스킬 칸 쿨 −15%, 리더 포함, 시전 + 라운드 시작 초기 쿨 | ✅Q13 |
| R3-8 | J2 생명 순환 | `ApplySkillHeal` 경로(치유 부품·흡혈)의 실제 회복량 × 20% → HP 비율 최저 다른 아군 | ✅Q14 |
| R3-9 | H2 희생의 깃발 (새 효과) | 리더가 살아 있는 동안 **아군(리더 제외)이 쓰러질 때마다** 살아 있는 아군 최대 HP 5% 회복, 라운드당 3번까지 | ✅Q15 |
| R3-10 | A2·G4 | "원거리" = `TeamTacticRules.IsRanged`(`ProjectileSpeed > 0`) — 사제 포함 | ✅Q16 |

### 10.2 데이터 — `LeaderTraitTable.csv` 9~20행 (수치 전부 `TODO` 잠정)
열·형식은 기존 그대로(deck-leader §3.1). `Id` = 그 효과를 들고 오는 영웅 Id(design §1.2·§3 순서). 수치는 카탈로그·사용자 결정 값에서 시작한다 — **기존 8종도 카탈로그 값이 +7~+33%p로 세서 측정으로 줄였다**(deck-leader §10.1.1). 이번에도 R6 측정으로 줄일 것을 전제로 한다(⏸Q18).

```
9,명령 전달,운영 전술의 효과 50% 강화 (예: 일점사 피해 10% → 15%) · 보존은 후퇴 문턱 HP 50%,OpTacticAmplify,1.5,0.5,0,Recessive
10,불굴의 기수,리더가 받는 피해 15% 감소,LeaderTakenDown,0.15,0,0,Dominant
11,사냥감 지목,최대 HP가 가장 높은 적이 받는 피해 10% 증가 (쓰러지면 다음 적),MarkHighestHp,0.1,0,0,Recessive
12,피 냄새,HP 50% 이하인 적이 있으면 아군 공격 간격 8% 감소,BloodScent,0.08,0.5,0,Recessive
13,발묶기,적 원거리 영웅의 이동 속도 10% 감소,SlowEnemyRanged,0.1,0,0,Recessive
14,바람 가르기,아군 투사체(원거리 공격·투사체 스킬) 피해 8% 증가,ProjectileDamageUp,0.08,0,0,Dominant
15,후열 엄호,원거리 아군이 받는 피해 10% 감소,RangedTakenDown,0.1,0,0,Dominant
16,한마음,리더와 성격이 같은 아군 공격 간격 10% 감소,SamePersonalityHaste,0.1,0,0,Recessive
17,주문 증폭,아군 스킬 피해 10% 증가 (지속 피해 제외),SkillDamageUp,0.1,0,0,Dominant
18,같은 가르침,리더의 유전 스킬과 스킬 태그 {0}를 하나 이상 공유하는 아군의 유전 스킬 쿨 −15%,SharedSkillCooldownDown,0.15,0,0,Recessive
19,생명 순환,아군이 받은 스킬 치유의 20%를 HP 비율이 가장 낮은 다른 아군도 회복,HealShare,0.2,0,0,Recessive
20,희생의 깃발,아군이 쓰러질 때마다 살아 있는 아군이 최대 HP의 5% 회복 (라운드당 3번까지),SacrificeHeal,0.05,3,0,Recessive
```

| Id | 카탈로그 | `EffectType` | Param1 | Param2 | Param3 | 우열 | 등급 |
|---|---|---|---|---|---|---|---|
| 9 | F1 | `OpTacticAmplify` | 운영 효과 배율 1.5 | 보존 후퇴 문턱(HP 비율, 절대값) 0.5 | 0 | 열성 | ① |
| 10 | H1 | `LeaderTakenDown` | 리더 받는 피해 감소 0.15 | 0 | 0 | 우성 | ① |
| 11 | G3 | `MarkHighestHp` | 지목된 적 받는 피해 증가 0.1 | 0 | 0 | 열성 | ② |
| 12 | B4 | `BloodScent` | 공격 간격 감소 0.08 | 적 HP 비율 문턱 0.5 | 0 | 열성 | ② |
| 13 | G4 | `SlowEnemyRanged` | 적 원거리 이속 감소 0.1 | 0 | 0 | 열성 | ① |
| 14 | L4 | `ProjectileDamageUp` | 투사체 주는 피해 0.08 | 0 | 0 | 우성 | ① |
| 15 | A2 | `RangedTakenDown` | 원거리 아군 받는 피해 감소 0.1 | 0 | 0 | 우성 | ① |
| 16 | M1 | `SamePersonalityHaste` | 공격 간격 감소 0.1 | 0 | 0 | 열성 (✅Q22) | ① |
| 17 | L2 | `SkillDamageUp` | 스킬 주는 피해 0.1 | 0 | 0 | 우성 | ① |
| 18 | M2 | `SharedSkillCooldownDown` | 쿨다운 감소율 0.15 | 0 | 0 | 열성 | ① |
| 19 | J2 | `HealShare` | 나눠 주는 비율 0.2 | 0 | 0 | 열성 | ② |
| 20 | H2 | `SacrificeHeal` | 회복 비율(최대 HP) 0.05 | 라운드당 최대 횟수 3 | 0 | 열성 | ② |

- F1 Param2: 사용자 결정 "보존 문턱 40% → 50%"를 **절대값**으로 둔다(운영 배율 1.5를 문턱에 곱하면 60%가 되어 결정과 다르다). 수치 조정이 CSV만으로 되게 하려는 표현 방식이다.
- 설명 문구는 편성 드롭다운·설명 영역·영웅 팝업·상세·브리딩 결과가 데이터에서 그대로 읽는다(코드 변경 없음). 문구는 Play Mode(R4)에서 다듬는다(`TODO`).
- **enum** (`Combat/Leader/LeaderEnums.cs`) — 기존 값 뒤에 **맨 끝에** 이 순서로 붙인다(값 안정). 주석 번호 = `LeaderTraitTable` Id(기존 관례):
  ```
  OpTacticAmplify,          // 9  명령 전달
  LeaderTakenDown,          // 10 불굴의 기수
  MarkHighestHp,            // 11 사냥감 지목
  BloodScent,               // 12 피 냄새
  SlowEnemyRanged,          // 13 발묶기
  ProjectileDamageUp,       // 14 바람 가르기
  RangedTakenDown,          // 15 후열 엄호
  SamePersonalityHaste,     // 16 한마음
  SkillDamageUp,            // 17 주문 증폭
  SharedSkillCooldownDown,  // 18 같은 가르침
  HealShare,                // 19 생명 순환
  SacrificeHeal,            // 20 희생의 깃발
  ```
- `CharacterTable.InitialLeaderTraitId`는 **R4**에서 9~20을 넣는다(이번에는 건드리지 않음). `DataValidator`의 "`CharacterTable` → 없는 리더 Id = 오류" 검사는 R3 행이 먼저 있으면 R4에서 그대로 통과한다(§0.1).

#### 10.2.1 스킬 태그 — `SkillTable` 열 2개 (M2용, ✅Q13)
- **열**: `Tag1`, `Tag2` — `SkillTable` **맨 끝**(R2b 이동 열 3개 뒤). 빈 칸 = 태그 없음.
- **enum** (`Combat/Skills/SkillEnums.cs`, 새 enum):
  ```
  enum SkillTag { None, Strike, Shot, Fire, Dark, Poison, Heal, Protect, Buff, Debuff, Movement }
  //              없음  타격   사격  화염  암흑  독     회복  보호     강화  약화    이동
  ```
- **DTO·임포터**: `SkillData`에 `string Tag1, Tag2`(맨 끝). `CsvToJsonImporter`의 `SkillTable` 열 목록 끝에 두 열(문자열, 빈 칸 허용). 옛 JSON에 필드가 없으면 빈 값 = 태그 없음.
- **해석**: `SkillCatalog.Build`(조립 1회)가 이름 → `SkillTag`(대소문자 구분, 기존 이름 파싱 규칙). 빈 칸 = `None`. 모르는 이름 = Warn + `None`(검증기가 막으므로 실제로는 오지 않음). `SkillDef`에 `SkillTag Tag1, Tag2` + `bool SharesTagWith(SkillDef other)` = 두 스킬의 `None`이 아닌 태그 중 같은 것이 하나라도 있음.
- **배정** (강화판 101~119 = 원본과 같음):
  | Id | 스킬 | Tag1 | Tag2 |
  |---|---|---|---|
  | 1 | 강타 | Strike | |
  | 2 | 화염구 | Fire | |
  | 3 | 치유 | Heal | |
  | 4 | 방어막 | Protect | |
  | 5 | 가속 | Buff | |
  | 6 | 독격 | Strike | Poison |
  | 7 | 도발 | Protect | |
  | 8 | 도약 강타 | Strike | Movement |
  | 9 | 전투 함성 | Buff | |
  | 10 | 그림자 걸음 | Strike | Movement |
  | 11 | 연막 | Debuff | |
  | 12 | 저격 | Shot | |
  | 13 | 뒤로 도약 | Debuff | Movement |
  | 14 | 독화살 비 | Shot | Poison |
  | 15 | 화염 폭풍 | Fire | |
  | 16 | 마력 약화 | Dark | Debuff |
  | 17 | 생명 흡수 | Dark | Heal |
  | 18 | 축복의 기도 | Buff | |
  | 19 | 성역 | Heal | Protect |
- 클래스 스킬(2xx 등 유전 스킬이 아닌 행)은 이번에 태그를 넣지 않는다 — M2는 유전 스킬 칸만 본다.
- **검증 (`SkillDataValidator`)**:
  | 조건 | 등급 |
  |---|---|
  | `Tag1`·`Tag2`가 10개 이름에 없음(`None` 글자 포함 — 태그 없음은 빈 칸으로) | Error |
  | `Tag1`이 비었는데 `Tag2`가 있음 | Error |
  | `Tag1 == Tag2` | Error |
  | 강화판(Id − 100)의 태그 집합이 원본과 다름 | Error |
  | 유전 기본 스킬(1~99)에 태그가 하나도 없음 | Error (✅Q21) — 같은 가르침이 절대 일치하지 않는 누락 |
- 표시(영웅 상세·작전 편집에 태그 보이기)는 ✅Q23.

### 10.3 해석·검증 — 수치 범위
`LeaderTraitDef.Resolve`(조립 때 1회)와 `DataValidator.ValidateLeaderTrait`(Editor)가 **같은 범위**를 본다. 해석은 기존처럼 잘라서 쓰고 Warn, 검증기는 Error(배포 데이터 "오류 0" 유지).

| 효과 | 칸 | 허용 범위 | 해석(`Resolve`) | 검증기 | 이유 |
|---|---|---|---|---|---|
| F1 | P1 | ≥ 1 | 1 미만(또는 NaN) → 1 + Warn | Error | 1 미만이면 운영 효과를 오히려 줄인다 |
| F1 | P2 | 0~1 | 자름 + Warn | Error | HP 비율 |
| G3·L4·L2 | P1 | ≥ 0 | 음수 → 0 + Warn | Error | 음수 = 피해 감소로 뒤집힘 |
| H1·A2 | P1 | 0~1 | 0~1로 자름 + Warn | Error | 받는 항 바닥은 `max(0, 1 + t)`가 지키지만 1 넘는 값은 데이터 실수 |
| B4·M1·M2 | P1 | 0~0.95 (`TODO` 상한) | 0~0.95로 자름 + Warn | Error | 1에 가까우면 공격 간격·쿨다운이 0에 가까워진다 |
| B4 | P2 | 0~1 | 자름 + Warn | Error | HP 비율 |
| G4 | P1 | 0~1 | 자름 + Warn | Error | 1 = 이속 0 |
| J2·H2 | P1 | 0~1 | 자름 + Warn | Error | 비율 |
| H2 | P2 | 1 이상의 정수 | 내림, 1 미만 → 1 + Warn | Error (정수가 아니거나 1 미만) | 라운드당 횟수 |

- 기존 8종의 범위 규칙은 그대로(연쇄 마법·마력 순환만 0~1). 기존 1·2·6·7·8의 "자르지 않음"도 그대로 둔다 — 이번에 넓히지 않는다(의도적 예외).
- 모르는 `EffectType` 이름 → 기존 그대로 Warn + 효과 없음.

### 10.4 공통 sim 변경

**런타임 필드**
| 위치 | 필드 | 수명 | 용도 |
|---|---|---|---|
| `HeroCombatant` | `int PersonalityId` | 경기(조립) | M1 — 플레이어·적 덱 = `HeroInfo.Genetic.ExpressedPersonality`, 미러(`CreateFromCharacter`) = `CharacterData.InitialPersonalityId`. 0 = 모름(일치하지 않음). R5 성격 효과도 이 필드를 쓴다 |
| `HeroCombatant` | `float LeaderAttackCdMul = 1` | 라운드, 틱 시작마다 갱신 | B4·M1 (팀당 리더 효과는 하나라 한 칸으로 충분 — 상대 리더는 이 칸을 건드리지 않는다) |
| `HeroCombatant` | `float LeaderEnemyMoveMul = 1` | 라운드, 틱 시작마다 갱신 | G4 (자기 리더의 `LeaderMoveMul`과 따로 — 한 영웅이 아군 기선 제압과 적 발묶기를 같이 받을 수 있다) |
| `CombatSimulation` | `HeroCombatant _mark0, _mark1` | 라운드 | G3 — 팀 0(1) 리더가 지목한 상대 영웅 |
| `CombatSimulation` | `int _sacrificeCount0, _sacrificeCount1` | 라운드 | H2 — 이번 라운드 발동 횟수 |
| `CombatSimulation` | 관문 플래그 `_anyAmplify`, `_anyMark`, `_anyBloodScent`, `_anySamePersonality`, `_anySlowRanged`, `_anySharedCd`, `_anyHealShare`, `_anySacrifice` | 라운드 | 효과가 없는 경기는 새 분기를 하나도 타지 않게(비트 동일) |

- `ResetRoundAiState`: `LeaderAttackCdMul = 1`, `LeaderEnemyMoveMul = 1` 추가. sim 라운드 필드는 생성자에서 새로 정한다.
- `EffectiveAttackCooldown`: 기존 곱(StatMod → 유격 `TacticAttackCdMul` → 초반 폭발 `TacticPhaseAttackCdMul`) 뒤에 `if (LeaderAttackCdMul != 1f) v *= LeaderAttackCdMul;`. 강행군은 이속·스킬 쿨 배율이라 공격 간격과 무관하다.
- `EffectiveMoveSpeed`: `LeaderMoveMul` 뒤에 `if (LeaderEnemyMoveMul != 1f) v *= LeaderEnemyMoveMul;`. 기존 줄과 같은 모양.
- `LeaderSide.AffectsDamage`에 `OpTacticAmplify`, `LeaderTakenDown`, `MarkHighestHp`, `ProjectileDamageUp`, `RangedTakenDown`, `SkillDamageUp` 추가 → `_anyTacticDamage`가 넓어진다. 항이 0이면 `DamageMul`이 정확히 1을 돌려주고 곱하지 않으므로 값은 같다.
- 처리 순서(`_processOrder`)는 바뀌지 않는다(기본 `MoveSpeed` 기준 — G4·B4·M1 영향 없음).

**라운드 시작 순서 (sim 생성자 — deck-leader §7.7 6·7 뒤에 이어서)**
8. **G3 지목**: 팀마다 리더 효과가 `MarkHighestHp`이면(`LeaderSide` = 라운드 시작 때 살아 있는 리더) 상대 팀 살아 있는 영웅 중 `Stats.MaxHp` 최대 → `_markT` (§10.5.3).
9. **F1 초반 폭발 첫 구간**: 리더 효과가 `OpTacticAmplify`이고 운영 = 초반 폭발인 팀 → 그 팀 영웅의 `TacticPhaseMoveMul`·`TacticPhaseAttackCdMul`을 §10.5.1 식으로 다시 쓴다(team-tactics §7.3 2의 값 위에).
10. **첫 틱 배율**: G4 팀의 상대 원거리 영웅 `LeaderEnemyMoveMul = (float)(1 − P1)`. M1 팀의 일치 영웅 `LeaderAttackCdMul = (float)(1 − P1)`. B4 팀은 틱 0 시작 상태로 판정(§10.5.4) — 생성자에서 한 번 `RefreshLeaderTickState`를 부르는 것과 같다.
11. **M2 초기 쿨**: §10.5.10 — 일치하는 영웅의 유전 스킬 칸 `CooldownRemaining *= (1 − P1)` (강행군 배율 적용 뒤, team-tactics §7.3 3의 값 위에).
- 전부 RNG 없음 → 순서는 결정성과 무관하지만, 11은 3 뒤여야 한다. `_sacrificeCount = 0`.

**틱 시작 (`Tick()` 맨 앞 — `RefreshBurstPhase` → `RefreshRushMove` 뒤)**
- `RefreshLeaderTickState(tickStartElapsed)` — `_anyBloodScent || _anySamePersonality || _anySlowRanged`일 때만: 영웅마다 B4·M1·G4 값을 다시 정한다(§10.5.4·§10.5.5·§10.5.8). "리더 생존"도 **틱 시작에** 본다 — 기선 제압 이속과 같은 규칙(deck-leader §7.3: 리더가 틱 도중 쓰러지면 다음 틱부터 꺼짐).
- `RefreshBurstPhase`는 F1 팀이면 폭발 구간 값을 §10.5.1 식으로 바꾼다(같은 지점, 리더 생존을 그 틱 시작에 판정).

**피해 배율 (`TeamTacticRules.DamageMul` — deck-leader §7.2 확장)**
- 인자 추가 (내부 표현): `bool projectile`(L4), 상대 팀 `LeaderSide` + 그 팀의 지목 영웅(G3).
  - `projectile` = 기본 공격은 `ResolveImpacts`에서 온 `ApplyHit`만 true(근접 즉시 `ApplyHit`는 false), 스킬 `Damage` 부품은 `ApplyAt(detonation: true)`일 때 true, DoT는 늘 false.
  - `ApplyHit`·`ScaleDamage`에 이 값을 넘기는 인자를 하나 늘린다. 값 계산에는 L4가 있을 때만 쓰인다.
- **주는 합** = 전술 주는 항 → 리더 주는 항 1개(팀당 효과 하나). 새 주는 항: F1(운영 항 × (P1 − 1)), L4, L2. float 순서 그대로.
- **받는 곱** = 전술 받는 항(표 순서) → **대상 팀 리더의 받는 항**(기존 6·8 + 새 H1·A2) → **상대 팀 리더의 지목 항**(G3, 맨 끝). 각각 `max(0, 1 + t)`로 곱한다.
- `DamageTerms`(관찰 전용)에 G3 몫을 계산할 값(지목 항, 지목 항을 빼고 곱한 받는 곱)을 추가한다. `TakenProductExceptLeader` = 받는 곱에서 **자기 리더 항만** 뺀 값(지목 항은 포함)으로 뜻을 분명히 한다 — 리더 효과가 하나도 겹치지 않는 지금 경로의 값은 그대로다.
- 대상별 보너스(주황 `+N`, deck-leader §8.3.2) = 일점사 + 사냥 본능 + **F1의 일점사 몫**(대상에 따라 달라지는 주는 항이라서). G3 지목은 받는 항이라 주황 `+N`에 넣지 않는다(결사 항전 대가처럼 아이콘으로 보임).

**사망 훅 (`HandleKill`)**
- 기존 처리(`LastKilledBy`·`ClearStatusesOnDeath`·`OnHeroDied`) → 처치한 쪽 훅(기존 `LeaderOnKill` — 전리품 사냥꾼) → **죽은 쪽 훅** `LeaderOnDeath(target)` (신규, `_anyMark || _anySacrifice`일 때만):
  - G3 다시 지목(§10.5.3) — 죽은 영웅이 상대 팀 리더의 지목 대상일 때.
  - H2 회복(§10.5.12) — 죽은 영웅이 H2 팀의 리더가 아닌 아군일 때.
  - 둘은 서로 다른 팀의 효과라 한 사망에서 둘 다 일어날 수 있다. 순서 = G3(상대 팀 효과) → H2(죽은 팀 효과). 서로 영향을 주지 않는다(G3는 지목만, H2는 회복만).
- 모든 사망 경로(기본 공격 근접·투사체 착탄, 스킬 `Damage` 부품 — 도약 착지·순간이동·투사체 착탄 포함, DoT)가 `HandleKill` 한 곳을 지난다(skills §9.2). 전력 투구 지불은 죽이지 않고, `ForceEnd`는 피해가 없다 → 다른 사망 경로 없음.
- B4는 이제 처치 훅을 쓰지 않는다(§10.5.4) — `_anyKillHook`은 바뀌지 않는다.

**시전 훅 (`LeaderOnCast`)** — M2를 같은 함수에 넣는다(쿨다운을 정한 직후, `OnSkillCast` 전). 팀당 리더 효과는 하나라 마력 순환과 겹치지 않는다.

**치유 (`ApplySkillHeal`)** — 끝에 J2 나눔(§10.5.11). 지금의 `mul == 1f`이면 `target.Heal(amount)`를 바로 돌려주는 빠른 경로는, J2가 없을 때 그대로 같은 값이 되도록 고친다.

**보존 후퇴 시작** — F1이면 문턱을 바꾼다(§10.5.1). `TeamTacticRules.ShouldStartRetreat`에 문턱 인자를 받는 오버로드를 두고, 기존 호출 모양은 그대로(비트 동일).

### 10.5 효과별 규칙
> 공통: "리더 생존"은 쓰는 순간 확인(deck-leader §7.0). 리더가 라운드 시작 때 쓰러져 있으면 `LeaderSide`가 비어 그 라운드 효과 없음(§6.2). 효과가 없는 팀·리더 없는 경로는 새 분기를 건너뛴다 → **비트 단위로 같다**. 모든 곱·비교는 `(float)(...)`로 고정(기존 `IsExecuteHp` 규칙).

#### 10.5.1 F1 명령 전달 `OpTacticAmplify` (✅Q7)
이번 라운드 팀 운영 칸(`TeamTactics.Op`)의 **효과 쪽 수치만** 바꾼다. 대가는 그대로.

| 운영 | 바꾸는 것 | 식 | 지점·판정 시점 | 바꾸지 않는 것 |
|---|---|---|---|---|
| 일점사 | 효과 +0.1 | 리더 주는 항 `= (float)(FocusFireBonus × (P1 − 1))` → 합 0.15. 일점사 효과가 **그 피해에 실제로 붙었을 때만**(DoT 제외 — 기존) | `DamageMul` ①, 피해 적용 순간 | 리더 받는 피해 +0.2 |
| 전력 투구 | +0.15 | `(float)(AllInDamageBonus × (P1 − 1))` → 0.225 | 같음, 기본·스킬·DoT | 라운드 시작 HP 10% 지불 |
| 결사 항전 | +0.07 × 쓰러진 수 | `(float)((float)(PerDeath × stacks) × (float)(P1 − 1))`(결사 항을 먼저 고정한 뒤 곱한다) — 쌓이는 상한(4명)은 그대로 | 같음 | 받는 피해 +0.08 |
| 초반 폭발 | 폭발 구간 [0, 15초)의 공격 간격 ×0.8·이속 ×1.2 | 각 배율 `m' = (float)(1 + (float)((m − 1) × P1))` → 간격 0.7·이속 1.3. **하한 0.1**(`TODO` — 데이터 실수 방어) | 틱 시작(`RefreshBurstPhase`) + 생성자 9 | 탈진 구간 [15, 30초) 1.15·0.9 |
| 보존 | 후퇴 문턱 HP 40% | 문턱 = **P2(0.5)** — `CurrentHp <= (float)(MaxHp × P2)` | 후퇴 시작 판정(그 영웅 차례 시작) | **후퇴 시간 6초**, 동시 후퇴 상한, 복귀 대가 +0.1, 후퇴 중 공격 불가 |
| 없음(`None`) | — | 효과 없음 | — | — |

- 주는 항 3종은 기존 리더 주는 항 칸(`LeaderGiven`)으로 들어간다 → 합 = `전술 항 + 전술 항 × (P1 − 1)`. `전술 항 × P1`과 마지막 자리 float가 다를 수 있지만 이 식으로 고정한다(테스트는 이 식으로 기대값을 만든다).
- **보존 문턱의 경계** (team-tactics §5.1과 같은 뜻): 판정 = `!RetreatUsed && RetreatRemaining <= 0 && CurrentHp <= MaxHp × 문턱`(**이하** — 정확히 50%면 후퇴), 그 영웅 차례 시작(`TickTimers`·생존 확인 뒤), 동시 후퇴 상한 안일 때. F1이면 그 순간 리더가 살아 있을 때만 문턱 = P2, 아니면 기존 `Tactic_Preserve_HpFrac`(0.4). F1 쪽 곱은 `(float)` 고정(기존 경로 식은 그대로).
  - 리더가 라운드 도중 쓰러지면 그 뒤 판정은 40%. HP 40~50% 사이에서 아직 후퇴하지 않은 영웅은 40% 아래로 내려갈 때까지 후퇴하지 않는다. 이미 시작한 후퇴는 그대로 6초.
  - 라운드 시작 때 이미 HP 50% 이하인 영웅은 첫 차례에 후퇴를 시작한다(기존 40% 규칙과 같은 모양).
  - P2가 0.4 이하면 사실상 기존 문턱보다 늦게 후퇴한다 — 데이터 값 그대로 쓴다(검증은 0~1만).
- 리더가 라운드 도중 쓰러지면: 주는 항은 그 순간부터 0(§7.0). 초반 폭발은 **다음 틱 시작**에 원래 배율(기선 제압 이속과 같은 이유).
- 30초 창에서 운영을 바꾸면 다음 라운드 생성자부터 새 운영에 적용(team-tactics §7.2).
- 관찰자: 주는 항 3종은 기존 계산(`r × 리더 주는 항 × T`, subject = 공격자). 보존은 F1 문턱 덕분에 후퇴가 시작됐을 때(HP가 기존 문턱 40% 초과 ~ P2 이하) `OnLeaderProc(F1, subject = 후퇴한 영웅)` — 횟수 전용. 피해량 합계(`OnLeaderEffect`)에 섞지 않는다(2026-12-14). 화면 글자 없음. 초반 폭발은 집계 없음. 성격(§12)이 문턱을 옮긴 영웅은 "기존 문턱" = 성격이 반영된 문턱(기본 40% ± 이동)이다 — 리더가 없었다면 후퇴했을지를 센다(2026-12-16).

#### 10.5.2 H1 불굴의 기수 `LeaderTakenDown`
- 받는 항 `−P1`, 대상 = **리더 자신만**(`ReferenceEquals(target, side.Leader)`). 기본·스킬·DoT 전부.
- 일점사 대가(리더 받는 +0.2)와 곱: `1.2 × 0.85 = 1.02`. 리더가 죽으면 맞을 일이 없으므로 끝 경계는 따로 없다.

#### 10.5.3 G3 사냥감 지목 `MarkHighestHp` (✅Q8)
- **고르는 규칙** `LeaderRules.PickMark(combatants, enemyTeam)`: 상대 팀 **살아 있는** 영웅 중 `Stats.MaxHp` 최대(float `>`). 같으면 `CombatSimulation.IsTieBreakLess`(같은 팀 → 낮은 `TeamSlot`). 살아 있는 상대가 없으면 null.
- **처음 지목**: 생성자 8 — 리더가 라운드 시작 때 살아 있을 때만.
- **다시 지목 (지점·시점)**: `HandleKill`의 죽은 쪽 훅(§10.4) — 죽은 영웅 == `_markT`이고 **팀 T 리더가 그 순간 살아 있으면** 그 자리에서 `PickMark`로 바꾼다. 같은 틱의 이후 피해(같은 범위 스킬의 다음 대상 포함)부터 새 지목에 +10%.
  - 팀 T 리더가 이미 쓰러져 있으면 다시 고르지 않는다(항이 어차피 0 — 리더는 되살아나지 않는다).
  - 최대 HP는 경기 중 바뀌지 않으므로(design §4.1, 최대 HP 채널 없음) 죽음 외에는 다시 고를 일이 없다.
- **항**: 받는 곱의 **마지막** 인자 `max(0, 1 + P1)`. 조건 = 대상 == `_markT` && 팀 T 리더 생존(쓰는 순간). 모든 피해 종류, 모든 공격자(DoT 출처 포함).
- **끝**: 리더 사망(그 순간부터 항 0, 다시 지목 없음) / 상대 전멸 / 라운드 끝(다음 라운드 생성자가 다시 — 같은 적일 수 있음).
- 지목된 적이 후퇴·비행 중: 살아 있으므로 지목 유지. 그 동안 받는 범위 피해·날아오던 투사체에도 +10%.
- 양 팀 모두 G3: 각자 따로 지목.
- 관찰자: `OnLeaderEffect(leader, subject = 지목된 적, MarkHighestHp, 늘어난 피해)` — `늘어난 피해 = (float)((float)(r × max(0, 1 + G)) × T_지목 제외) × P1`(G = 주는 항의 합 — 주는 항이 없으면 계수 1). 발동 이벤트 없음(다시 지목도 이벤트 없음 — 아이콘이 옮겨 감).
- 읽기 API: `CombatSimulation.LeaderMarkOf(int leaderTeamId)` (아이콘·테스트).

#### 10.5.4 B4 피 냄새 `BloodScent` (✅Q9)
- **판정 (틱 시작, `RefreshLeaderTickState`)**: 팀 T 리더 생존 && 상대 팀에 `IsAlive`이고 `CurrentHp <= (float)(Stats.MaxHp × P2)`인 영웅이 **하나라도** 있음 → 팀 T 영웅마다 `LeaderAttackCdMul = (float)(1 − P1)`, 아니면 1.
  - 문턱은 **이하**(정확히 50%면 켜짐).
  - **살아 있는 적만** 센다. 쓰러진 적은 세지 않는다. **후퇴 중·비행 중인 적도 살아 있으므로 센다.**
  - 판정은 틱 시작의 HP 기준이다 — 틱 도중 적 HP가 문턱 아래로 떨어지거나 그 적이 쓰러져도 **다음 틱 시작**에 반영된다.
  - 생성자 10에서 틱 0 기준으로 한 번 판정(라운드 시작부터 HP 낮은 적이 있으면 첫 틱부터 켜짐 — HP는 라운드 사이에 이월된다).
- **효과**: 공격 간격만. 이미 돌고 있는 `AttackCooldownRemaining`은 고치지 않는다 — 다음 공격·시전부터(team-tactics §3.0). 스킬 쿨다운·이속·표적 고르기에는 아무 영향 없음.
- 다른 배율과 곱: StatMod(전투 함성 ×0.85·축복의 기도 ×0.75·연막 ×1.3), 유격 ×1.1, 초반 폭발 구간 배율 → `EffectiveAttackCooldown`의 기존 곱 뒤.
- 리더 사망 → 다음 틱 시작에 1. 라운드 끝 → 리셋.
- 처치 훅을 쓰지 않는다(이전 "첫 처치" 규칙 전부 삭제).
- 관찰자: 집계·발동 이벤트 없음(배율 변화). 표시는 아이콘(§10.6).

#### 10.5.5 G4 발묶기 `SlowEnemyRanged`
- 대상 = 팀 T의 **상대 팀** 원거리 영웅(`TeamTacticRules.IsRanged` — ✅Q16). 근접 상대는 그대로.
- 틱 시작 갱신 + 생성자 10: `LeaderEnemyMoveMul = 팀 T 리더 생존 ? (float)(1 − P1) : 1`.
- `EffectiveMoveSpeed`를 쓰는 모든 이동에 걸린다(역할 이동·경유 지점·아군 스킬 접근·보존 후퇴·뒷걸음질 — 구현 때 호출 지점 확인). **스킬 이동(도약·이탈 도약 비행, 순간이동)은 이속을 쓰지 않아 영향 없음.**
- 다른 배율과 곱: 그 영웅 자기 팀의 기선 제압(`LeaderMoveMul`)·강행군·방진·초반 폭발·StatMod. 예: 강행군 1.25 × 발묶기 0.9 = 1.125.
- 리더 사망 → 다음 틱 시작에 1. 관찰자 집계·발동 이벤트 없음.

#### 10.5.6 L4 바람 가르기 `ProjectileDamageUp` (✅Q10)
- 주는 항 `+P1`, 공격자 팀 = 리더 팀(공격자 생존은 보지 않음 — §7.2), `projectile == true`일 때만.
- **투사체로 치는 것**: ① 원거리 기본 공격의 착탄(`ResolveImpacts` → `ApplyHit`) ② 투사체 스킬이 착탄할 때(`ApplyAt(detonation: true)`) 적용되는 `Damage` 부품 — 범위 투사체 스킬의 반경 안 모든 대상 포함.
- **치지 않는 것**: 근접 기본 공격, `Instant` 스킬(도약 착지·순간이동 포함), 주 대상이 시전자 자신이라 즉시 적용되는 `Projectile` 스킬(`detonation: false`), DoT 틱(투사체 스킬이 건 DoT라도).
- 흡혈(`LifeSteal`)은 늘어난 피해만큼 회복도 늘어난다(§3.4).

#### 10.5.7 A2 후열 엄호 `RangedTakenDown`
- 받는 항 `−P1`, 대상 = 리더 팀 원거리 영웅(`IsRanged`, ✅Q16). 모든 피해 종류.

#### 10.5.8 M1 한마음 `SamePersonalityHaste` (✅Q12 — I1 대체)
- **일치**: 리더 팀 영웅 `a`가 `a.PersonalityId != 0 && a.PersonalityId == Leader.PersonalityId`. **리더 자신 포함.** 리더 성격이 0이면 아무도 일치하지 않는다.
- **성격 출처** (조립): 플레이어 = 영웅의 `ExpressedPersonality`(태어날 때 정해진 발현 성격), 적 덱 = 스냅샷 `HeroInfo`의 같은 값, 미러 적 = 캐릭터의 `InitialPersonalityId`. 적 팀도 자기 리더와 같은 규칙(팀 안에서만 비교).
- **효과**: 틱 시작 갱신 + 생성자 10 — 일치 영웅 `LeaderAttackCdMul = 리더 생존 ? (float)(1 − P1) : 1`, 일치하지 않는 영웅 1.
- 다른 배율과 곱: §10.5.4와 같은 자리(StatMod → 유격 → 초반 폭발 → 이 배율). 강행군은 공격 간격을 바꾸지 않는다. B4와는 팀당 효과 하나라 같은 팀에서 겹치지 않는다(같은 칸을 써도 충돌 없음).
- 리더 사망 → 다음 틱 시작에 1. 이미 정해진 쿨은 소급 없음.
- 관찰자: 집계·발동 이벤트 없음. 표시는 일치 영웅의 "공격 속도↑" 아이콘.

#### 10.5.9 L2 주문 증폭 `SkillDamageUp` (✅Q11)
- 주는 항 `+P1`, 공격자 팀 = 리더 팀, 피해 종류 = **`Skill`만**(모든 스킬 `Damage` 부품 — 즉발·도약 착지·순간이동·투사체 착탄). **DoT 제외**, 기본 공격 제외.
- 지속 피해 리더(L1 독한 상처)는 이번에 넣지 않는다(카탈로그에 남김 — DoT 스킬이 늘면 다시 본다).

#### 10.5.10 M2 같은 가르침 `SharedSkillCooldownDown` (✅Q13)
- **일치 판정**: 아군 `a`와 리더 `L` 모두 `Skills[GeneticSkillIndex].Def != null`이고 `a`의 유전 스킬이 `L`의 유전 스킬과 **태그를 하나 이상 공유**(`SharesTagWith`, §10.2.1). 강화판은 원본과 태그가 같다. **리더 자신도 일치**(태그가 하나라도 있으면). 리더 유전 스킬에 태그가 없으면 아무도 일치하지 않는다.
  - 예: 리더 = 8 도약 강타(타격·이동) → 1 강타(타격)·6 독격(타격·독)·10 그림자 걸음·13 뒤로 도약(이동)이 일치.
- **줄이는 칸 = 유전 스킬 칸만.** 클래스 스킬 칸은 그대로.
- **지점 1 — 시전** (`LeaderOnCast`): 그 칸의 쿨다운을 정한 직후(강행군 배율 포함) 리더 생존이면 `CooldownRemaining = (float)(cd × (float)(1 − P1))`. `OnSkillCast` 전.
- **지점 2 — 라운드 시작** (생성자 11): 일치하는 **살아 있는** 영웅의 유전 스킬 칸 초기 쿨(`Def.Cooldown × 비율 × 강행군 배율`)에 같은 곱.
- 리더가 라운드 도중 쓰러지면 그 뒤 시전부터 원래 쿨. 이미 정해진 쿨은 그대로.
- 관찰자: `OnLeaderEffect(leader, subject = 그 영웅, SharedSkillCooldownDown, 줄인 초)` — 시전마다, 라운드 시작마다. 발동 이벤트 없음.

#### 10.5.11 J2 생명 순환 `HealShare` (✅Q14)
- **지점**: `CombatSimulation.ApplySkillHeal(target, amount)`의 끝 — 이 함수를 지나는 회복 = 스킬 `Heal` 부품, 흡혈(`LifeSteal`, S10).
- **조건**: target 팀 리더 효과 = J2 && 리더 생존 && 이번 실제 회복량 `healed > 0`.
- **받는 아군**: target 팀의 살아 있는 영웅 중 **target이 아닌** 영웅에서 HP 비율 `(float)(CurrentHp / MaxHp)` 최저(MaxHp ≤ 0인 영웅은 건너뜀). 같으면 `IsTieBreakLess`(낮은 `TeamSlot`). 후퇴·비행 중인 아군도 받는다(아군 선택은 `IsAlive` — §4.8).
- **양**: `share = (float)(healed × P1)` → `got = r.Heal(share)`(MaxHp 상한). **직접 `Heal`** — `ApplySkillHeal`을 다시 부르지 않으므로 나눔이 또 나뉘지 않는다.
- **세지 않는 것**: 전리품 사냥꾼 회복, H2 회복, 나눔 자체(모두 `Heal` 직접 경로).
- 경계: 다른 살아 있는 아군이 없음 → 없음. 받는 아군 HP가 가득 → `got = 0`(이벤트는 보내되 숫자는 0.5 미만 생략 규칙으로 안 뜸). target이 가득 차 `healed = 0` → 나눔 없음.
- **이벤트 순서**: 나눔의 `OnLeaderEffect`가 호출자의 `OnHealed`(원래 회복)보다 **먼저** 나간다(나눔이 `ApplySkillHeal` 안이라서). 의도.
- 관찰자: `OnLeaderEffect(leader, subject = 받은 아군, HealShare, got)` → 뷰가 회복 숫자 `+N`. 발동 이벤트 없음.

#### 10.5.12 H2 희생의 깃발 `SacrificeHeal` (✅Q15 — 새 효과)
- **지점**: `HandleKill`의 죽은 쪽 훅 `LeaderOnDeath(target)`(§10.4) — 모든 사망 경로가 이 한 곳.
- **조건**: `target.TeamId == T`, 팀 T 리더 효과 = H2, `target`이 **리더가 아님**(`!ReferenceEquals(target, Leader)`), 팀 T 리더가 **그 순간 살아 있음**, `_sacrificeCountT < P2`(내림한 정수, 3).
- **결과**: `_sacrificeCountT++` → 팀 T의 **지금 살아 있는** 영웅마다(리더·후퇴 중·비행 중 포함) `_processOrder` 순으로 `healed = a.Heal((float)(a.Stats.MaxHp × P1))`. 쓰러진 아군은 되살리지 않는다.
- **리더 자신의 죽음은 발동하지 않고**, 리더가 쓰러진 뒤의 아군 사망도 발동하지 않는다.
- **한 틱의 여러 사망**: 사망은 일어난 순서대로 `HandleKill`을 하나씩 지난다 — ① 투사체 착탄(발사 순서 `Seq`) → ①b 상태 틱(처리 순서) → ② 영웅 차례(처리 순서), 범위 스킬 안에서는 대상 처리 순서. **사망마다 1번씩 센다**(같은 틱에 둘이 쓰러지면 2번). 앞 사망의 회복을 받은 아군이 같은 틱 뒤에서 다시 맞을 수 있다 — 결정적, 의도.
  - 같은 범위 스킬에 리더가 먼저 쓰러지면 뒤 순서 아군의 사망은 발동하지 않는다(리더 생존 조건).
- **라운드당 최대 P2번**(라운드 시작에 0). 라운드 마지막 틱의 사망도 발동한다(HP는 이월된다).
- 다른 효과와: 전리품 사냥꾼(처치한 쪽 팀의 효과)은 처치한 쪽 훅에서 먼저 — 서로 무관. 축복(받는 치유↑)·생명 순환은 팀당 효과 하나라 같은 팀에 없고, 이 회복은 `Heal` 직접 경로라 **J2 나눔 대상도 아니다**.
- 관찰자: 회복한 아군마다 `OnLeaderEffect(leader, subject = 그 아군, SacrificeHeal, healed)` → 회복 숫자 `+N`. 발동 글자 없음(✅Q17).

### 10.6 표시 (deck-leader §8.3.1 원칙 "리더 효과는 전투 중 무엇이든 보인다" 그대로)
| 효과 | 전투 중 표시 | 구현 경로 |
|---|---|---|
| F1 | 늘어난 운영 효과가 기존 아이콘에 그대로(전력 투구·결사 항전 "주는 피해↑", 초반 폭발 공격·이속 아이콘), 일점사 몫은 주황 `+N`. 보존 문턱 변화는 후퇴가 일찍 시작되는 것으로 보인다 | `GivenTeamSum`(리더 오버로드)에 F1 몫 포함, 초반 폭발 배율은 영웅 필드라 자동 |
| H1·A2 | "받는 피해↓" (리더만 / 원거리 아군) | `TakenTerm` → 받는 곱(기존 경로) |
| G3 | 지목된 적에게 "받는 피해↑" (리더 생존 동안, 다시 지목되면 옮겨 감) | `StatusIconRules`의 받는 곱에 상대 리더 지목 항 추가 — `HeroView`가 `LeaderMarkOf`·상대 `LeaderSide`를 넘김 |
| B4·M1 | 켜진 동안 해당 아군 "공격 속도↑" | 공격 간격 곱에 `LeaderAttackCdMul` 포함 |
| G4 | 적 원거리 영웅 "이속↓" | 이속 곱에 `LeaderEnemyMoveMul` 포함 |
| L4 | 원거리 아군 "주는 피해↑" (✅Q17) | 표시 규칙만 — `IsRanged`이면 켬 |
| L2 | 스킬을 가진 아군 "주는 피해↑" (✅Q17) | 표시 규칙만 — `HasAnySkill`이면 켬 |
| M2 | 일치하는 아군에 새 아이콘 "스킬 쿨↓"(**강행군 "스킬 쿨↑"과 겹치면 유전 칸 기준 곱 `TacticSkillCdMul × (1 − P1)`로 한쪽만 켠다 — 1에서 0.001 안이면 둘 다 끔, team-tactics §9.2 "같은 능력치 증감 동시 금지" 유지**, 사용자 2026-12-15) `StatusIcon.SkillCooldownDown = 9`(버프, 맨 끝) (✅Q17) | 자리 표시 아이콘 생성 메뉴에 추가, `MatchLauncher._statusIconSprites` 10칸 — **사용자 Editor 작업** |
| J2·H2 | 받은 아군 위 회복 숫자 `+N` | `FloatingTextRules.LeaderEffectShowsHeal`에 두 효과 추가 |

- L4·L2 아이콘은 "항상 붙는 항"이 아니라(투사체·스킬일 때만) 근사 표시다 — 아이콘이 sim 항과 정확히 같아야 한다는 원칙(team-tactics §9.2)의 **의도적 예외**.
- 편성 화면·영웅 팝업·상세·브리딩 결과의 리더 줄은 데이터(`DisplayName`·`Description`)를 읽으므로 코드 변경 없음. 스킬 태그 표시는 ✅Q23(§10.13).
- 적 리더 효과 이름은 여전히 띄우지 않는다(D8) — 위 표시는 모두 "일어난 일"만 보인다.

### 10.7 라이프사이클 (체크리스트 1)
| 대상 | 생성 | 끝 |
|---|---|---|
| `LeaderTraitDef` 9~20 | 경기 조립 `LeaderTraitCatalog` (기존) | 매치 끝 |
| `SkillDef.Tag1/Tag2` | 경기 조립 `SkillCatalog.Build` | 매치 끝 |
| `HeroCombatant.PersonalityId` | 조립(`CombatantFactory.Create` / `CreateFromCharacter`) | 매치 끝 |
| `_mark0/1` (G3) | sim 생성자 8 → 지목 대상 사망 때 다시 | 라운드 끝(다음 생성자가 새로) |
| `_sacrificeCount0/1` (H2) | 생성자 0 → 발동마다 +1 | 라운드 끝 |
| `LeaderAttackCdMul`·`LeaderEnemyMoveMul` | 생성자 첫 값 → 틱 시작마다 갱신 | `ResetRoundAiState`(1) |
| J2 나눔·H2 회복 | 그 순간 1회(상태 없음) | — |
- 씬 경계: 전부 Match 씬 안. 씬을 건너는 상태 없음(성격은 세이브의 `HeroInfo`에서 조립 때 읽음).

### 10.8 이벤트 인벤토리 (체크리스트 2)
| 이벤트 | 효과 | 발행 지점 | 모든 경로 일관? | 구독 |
|---|---|---|---|---|
| `OnLeaderEffect` (주는 피해) | F1(일점사·전력·결사)·L4·L2 | `ScaleDamage` (피해 3곳 공통) | 기본 근접·투사체 착탄·스킬·DoT 모두 같은 헬퍼 | `MatchStatsCollector`(Team0 리더만) |
| `OnLeaderEffect` (받는 피해) | H1·A2 | 같음 | 같음 | 같음 |
| `OnLeaderEffect` (지목) | G3 | 같음 | 같음 | 같음 |
| `OnLeaderProc` (보존 발동 횟수) | F1 | 후퇴 시작(`Tick` 보존 판정) | 후퇴 시작은 그 한 곳 | 통계 수집기·뷰는 무시(글자 없음), 측정·테스트가 센다 |
| `OnLeaderEffect` (쿨 초) | M2 | `LeaderOnCast`(자동·작전 슬롯 시전 공통) + 생성자 11 | 시전 경로는 `SkillExecutor.Cast` 하나 | 같음 |
| `OnLeaderEffect` (회복) | J2 | `ApplySkillHeal`(치유 부품·흡혈 공통) | 회복 경로 둘 다 이 함수 | 집계 + `MatchViewObserver`(회복 숫자) |
| `OnLeaderEffect` (회복) | H2 | `HandleKill` 죽은 쪽 훅 | 모든 사망 경로가 `HandleKill` | 같음 |
| (없음) | F1 초반 폭발, G3 다시 지목, B4, M1, G4 | — | 배율·지목 변화라 이벤트 없음 — 아이콘은 매 프레임 읽기 | — |
- 새 효과 중 `OnLeaderProc`을 보내는 것은 F1 보존뿐이고 화면 글자는 없다(H2 글자는 없음 — ✅Q17).
- 기존 계약 그대로: 관찰자는 sim 상태를 바꾸지 않고, 서버 재시뮬은 null, 양 팀 모두 발행(소비자가 거름). 기존 8종 이벤트는 바뀌지 않는다.

### 10.9 시스템 간 통신 (체크리스트 3)
- 데이터 → sim: `LeaderTraitTable` JSON → `LeaderTraitData` → `LeaderTraitCatalog`(조립 1회) → `LeaderTraitDef` → `HeroCombatant.LeaderTrait`(기존).
- **스킬 태그 (신규)**: `SkillTable.csv` `Tag1/Tag2` → 임포터 → `SkillData` → `SkillCatalog.Build` → `SkillDef.Tag1/Tag2` → `HeroCombatant.Skills[0].Def`. sim 틱은 데이터를 읽지 않는다.
- **성격 (신규)**: `HeroInfo.Genetic.ExpressedPersonality` → `CombatantFactory.Create`가 `HeroCombatant.PersonalityId`에 복사(플레이어·적 덱 스냅샷 공통). 미러는 `CreateFromCharacter`에서 `CharacterData.InitialPersonalityId`.
- sim → 뷰: 지목·배율은 폴링(`LeaderMarkOf`, `LeaderSideOf`, 영웅 필드 — 기존 아이콘 방식), 순간 연출은 `ILeaderObserver`.
- 30초 창: 리더가 바뀌면 다음 라운드 생성자에서 새 효과(기존 §6.3). 리더 효과 상태(지목·희생 횟수)는 라운드를 건너지 않는다.

### 10.10 머릿속 시뮬레이션 (체크리스트 4)
1. **F1 + 보존**: 팀 0 리더 = 모르그(F1), 운영 = 보존. 그라르(MaxHp 6000) HP 3100(51.7%) → 다음 피해로 2990(49.8%) → 그라르 다음 차례 시작: 리더 생존 → 문턱 `(float)(6000 × 0.5) = 3000`, 2990 ≤ 3000 ✓ + 동시 후퇴 상한 안 → 후퇴 6초, `OnLeaderProc(F1, 그라르)`. 이후 모르그가 쓰러짐 → 리나(HP 45%)의 다음 차례 판정은 문턱 40% → 후퇴하지 않음. **빈칸 확인**: 정확히 3000이면 후퇴(이하) ✓.
2. **G3 다시 지목**: 팀 1 리더 = 크릭(G3). 생성자: 팀 0 최대 HP = 모르그 6300 → `_mark1 = 모르그` → 팀 1 궁수 화살 착탄 시 받는 곱 = (팀 0 전술 받는 항) → (팀 0 리더 받는 항) → 지목 ×1.1. 30초에 모르그 사망 → `HandleKill(모르그)` 죽은 쪽 훅 → 크릭 생존 → 팀 0 살아 있는 영웅 중 최대 HP = 두르크 5700 → `_mark1 = 두르크`, 아이콘이 옮겨 감. 같은 틱 뒤 순서의 두르크 피해부터 ×1.1. **빈칸 확인**: 크릭이 먼저 쓰러져 있었다면 다시 지목 없음(항 0) ✓.
3. **B4 피 냄새**: 팀 0 리더 = 피오(B4, 문턱 50%). 틱 299 도중 적 칼의 HP가 52% → 48%로 떨어짐 → 틱 300 시작 판정에서 켜짐 → 팀 0 `LeaderAttackCdMul = 0.92` → 그 틱 공격하는 그라르의 다음 쿨 = 1.0 × 0.92. 틱 310에 칼이 쓰러지고 다른 적은 모두 60% 이상 → 틱 311 시작에 1. 적 엘렌이 보존 후퇴 중 HP 45% → 살아 있으므로 다시 켜짐. **빈칸 확인**: 이미 1.0으로 정해진 쿨은 소급 없음 ✓.
4. **J2 + 흡혈**: 팀 0 리더 = 볼크(J2), 네크라가 생명 흡수로 120 깎음 → `ApplySkillHeal(네크라, 84)` → 실제 84 → 나눔: 네크라 제외 HP 비율 최저 = 후퇴 중인 그라르(35%) → `Heal(16.8)` → `OnLeaderEffect(HealShare, 그라르, 16.8)` → 그다음 `OnHealed(네크라, 84)`. 그라르가 받은 16.8은 `Heal` 직접이라 다시 나뉘지 않음 ✓.
5. **H2 희생의 깃발**: 팀 1 리더 = 미라(H2, 5%·3번). 팀 0 이그니스의 화염 폭풍이 팀 1 실바·랫치·미라를 맞힘(처리 순서 실바 → 랫치 → 미라). 실바 사망 → `HandleKill(실바)` → 미라 생존, 횟수 0 < 3 → 1, 팀 1 생존자(랫치·미라·…) 최대 HP 5% 회복 → 랫치 피해(회복된 HP에서 깎임, 생존) → 미라 피해로 사망 → 리더 자신이라 발동 없음. 다음 틱 DoT로 랫치 사망 → 리더 사망 상태라 발동 없음. **빈칸 확인**: 처치한 쪽(팀 0)의 전리품 사냥꾼이 있었다면 그 회복이 먼저, 서로 무관 ✓.
6. **M2 태그**: 팀 0 리더 = 오린(16 마력 약화: 암흑·약화), 아군 네크라(17 생명 흡수: 암흑·회복) → 암흑 공유 → 일치. 랫치(13 뒤로 도약: 약화·이동) → 약화 공유 → 일치. 그라르(1 강타: 타격) → 불일치. 라운드 시작 오린·네크라·랫치의 유전 칸 초기 쿨 × 0.85, 클래스 칸 그대로. 네크라 시전 → 쿨 `8 × 0.85 = 6.8`.
7. **M1 한마음**: 팀 0 리더 = 네크라(공격적), 아군 두르크(공격적)·그라르(공격적)·리나(침착) → 네크라·두르크·그라르 `LeaderAttackCdMul = 0.9`, 리나 1. 그라르가 전투 함성(×0.85)을 받으면 다음 공격 간격 `1.0 × 0.85 × 0.9`. 네크라 사망 → 다음 틱 시작에 모두 1.

### 10.11 파일 (R3)
| 파일 | 변경 | 단계 |
|---|---|---|
| `Data/LeaderTraitTable.csv` (+ 생성 JSON) | 9~20행 | R3a |
| `Data/SkillTable.csv` (+ 생성 JSON) | `Tag1`·`Tag2` 열(맨 끝), 1~19·101~119 값 | R3a |
| `Scripts/Data/CombatTableData.cs` (`SkillData`) | `Tag1`·`Tag2` 필드(맨 끝) | R3a |
| `Scripts/Editor/CsvToJsonImporter.cs` | `SkillTable` 열 2개 | R3a |
| `Scripts/Data/SkillDataValidator.cs` | 태그 검사(§10.2.1) | R3a |
| `Combat/Skills/SkillEnums.cs`·`SkillDef.cs`·`SkillCatalog.cs` | `SkillTag`, `Tag1/Tag2`, `SharesTagWith`, 해석 | R3a |
| `Combat/Leader/LeaderEnums.cs` | enum 12개(맨 끝) | R3a |
| `Combat/Leader/LeaderTraitDef.cs` | `Resolve` 범위 규칙(§10.3) | R3a |
| `Editor/DataValidation/DataValidator.cs` | 리더 범위 검사(§10.3) | R3a |
| `Combat/Leader/LeaderRules.cs` | `LeaderSide.AffectsDamage`, 새 주는·받는 항, 지목 선택, B4 판정, M1 일치, G4 배율, M2 일치, J2 받는 아군 선택(순수 함수) | R3b |
| `Combat/Tactics/TeamTacticRules.cs` | `DamageMul`(투사체 인자·지목 항·F1 몫), `DamageTerms`, `GivenTeamSum`·`TakenProduct` 리더 오버로드, `ShouldStartRetreat` 문턱 오버로드 | R3b |
| `Combat/HeroCombatant.cs` | `PersonalityId`, `LeaderAttackCdMul`, `LeaderEnemyMoveMul`, 리셋, 유효 배율 | R3b |
| `Combat/CombatantFactory.cs` | `PersonalityId` 채움(플레이어·적 덱 / 미러) | R3b |
| `Combat/CombatSimulation.cs` | 생성자 8~11, 틱 시작 갱신, F1 초반 폭발·보존 문턱, `ScaleDamage`·`ApplyHit` 투사체 인자, 죽은 쪽 훅(G3·H2), `LeaderOnCast` M2, `ApplySkillHeal` J2, `LeaderMarkOf` | R3b |
| `Combat/Skills/SkillExecutor.cs` | `ApplyAt`의 `detonation`을 피해 배율에 전달 | R3b |
| `Combat/Leader/ILeaderObserver.cs` | 주석(새 효과의 subject·amount) | R3b |
| `Match/Visuals/StatusIconRules.cs`·`Match/HeroView.cs` | 지목·B4·M1·G4·L4·L2·M2 아이콘 | R3c |
| `Match/Visuals/FloatingTextRules.cs`·`Match/MatchViewObserver.cs` | J2·H2 회복 숫자 | R3c |
| `Editor/StatusIconPlaceholderGenerator.cs`, `MatchLauncher` 배열(사용자 Editor) | `SkillCooldownDown` 아이콘 | R3c |
| `Tests/EditMode/…` (R3 전용 새 파일: `LeaderR3RulesTests`(순수 규칙)·`LeaderR3SimTests`(sim·결정성·회귀·거울)·`LeaderDisplayTests`(표시)·`SkillMenuContentTests`(태그·`{0}` 치환). 기존 파일 보강: `LeaderRulesTests`·`LeaderContributionTests`·`StatusIconRulesTests`·`DataValidatorTests`·`SkillDataValidatorTests`·`SkillCatalogTests`·`LeaderTestSupport`) | §10.12 | R3a~c |
| `Tests/EditMode/LeaderTraitExperiment.cs` | 9~20 측정 칸(`RunLeaderTraitSanityR3`·`RunLeaderTraitEffectsR3`, 대전 6개) | R3d |
- asmdef·`manifest.json`·`ProjectSettings` 변경 없음. 새 어셈블리 참조 없음.

### 10.12 테스트 (EditMode) · 측정
- **데이터**: 배포 `LeaderTraitTable` 20행, 9~20의 `EffectType`이 enum 이름과 일치·모두 해석됨, `DataValidator` 배포 데이터 오류 0, §10.3 범위 밖 값마다 Error(검증기)·자름 + Warn(`Resolve`).
- **스킬 태그**: 배포 `SkillTable` 태그 값이 §10.2.1 표와 같음(1~19·101~119), 검증 규칙 5종(모르는 이름·`Tag2`만·중복·강화판 불일치·태그 없는 유전 기본 스킬) Error(기존 검증기 테스트 데이터의 유전 스킬 행에도 태그를 채운다), 옛 JSON(필드 없음) = 태그 없음, `SharesTagWith`(공유 1개·2개·없음·`None`끼리는 불일치).
- **순수 규칙 (`LeaderRulesTests`)**: H1 리더만, A2 원거리/근접, L4 `projectile` × 피해 종류, L2 기본 0·스킬 +·DoT 0, F1 운영 5종 + None(보존 문턱 0.5 — 정확히 50% 후퇴·50% 초과 미후퇴·리더 사망 시 0.4), G3 고르기(최대 HP·동률 `TeamSlot`·살아 있는 적만), B4 판정(정확히 50% 켜짐·50% 초과 꺼짐·쓰러진 적 제외·후퇴·비행 중 적 포함), M1 일치(같은 성격·다른 성격·0), J2 받는 아군, M2 태그 일치, 모든 항 "리더 사망 → 0".
- **sim (`LeaderR3SimTests`)**:
  - F1: 일점사 합 0.15·전력 0.225·결사(쌓인 수 × 0.105), 대가 그대로, 초반 폭발 0.7/1.3·탈진 그대로·리더 사망 다음 틱 원래 값, 보존 문턱 50%·후퇴 시간 6초 그대로·리더 사망 뒤 40%.
  - G3: 처음 지목, 지목 대상 사망 → 같은 순간 다음 최대 HP(같은 범위 스킬의 다음 대상에 +10%), 리더 사망 뒤 다시 지목 없음, 라운드 시작 때 리더 사망(지목 없음), 양 팀 G3.
  - B4: 틱 도중 문턱 통과 → 다음 틱부터 0.92, 문턱 적 사망 → 다음 틱 1, 라운드 시작부터 HP 낮은 적 → 첫 틱 켜짐, 이미 정해진 쿨 소급 없음, 리더 사망 다음 틱 1, 스킬 쿨 그대로.
  - M1: 일치 영웅만 0.9, 리더 포함, StatMod·유격·초반 폭발과 곱, 미러 적의 성격 출처, 리더 사망 다음 틱 1.
  - G4: 원거리만, 기선 제압·강행군과 곱, 스킬 비행 영향 없음, 리더 사망 다음 틱 1.
  - L4·L2·H1·A2: 대표 대전에서 피해 값(기대값은 spec 식으로 계산).
  - M2: 시전 쿨·라운드 시작 초기 쿨·강행군과 곱·클래스 칸 그대로·리더 자신·태그 없는 리더 → 아무도·리더 사망 뒤 원래 쿨.
  - J2: 치유 부품·흡혈 나눔, 받는 아군 가득 → 0, 원래 회복 0 → 나눔 없음, 재귀 없음. "전리품·H2 회복은 안 나눔"은 **테스트로 만들 수 없다** — 회복받는 팀의 리더 효과가 하나뿐이라 나눔 조건과 전리품·H2 조건이 동시에 참이 될 수 없다. 코드 구조(나눔은 `ApplySkillHeal` 안에서만, 전리품·H2는 `Heal` 직접 호출)로 보장한다.
  - H2: 아군 사망 → 생존 아군(리더·후퇴·비행 포함) 5% 회복, 리더 사망 → 없음, 리더 사망 뒤 아군 사망 → 없음, 라운드당 3번 상한(4번째 없음)·다음 라운드 다시 0, 한 틱 두 사망 = 2번, 범위 스킬 처리 순서, DoT 사망도 발동.
- **결정성**: 새 효과마다 같은 시드 2번 → 모든 틱 위치·HP 동일. 팀을 뒤바꾼 거울 매치 = 거울 결과. RNG 호출 수가 효과 유무로 바뀌지 않음(피해 굴림 수가 같은 짧은 고정 시나리오로 확인).
- **회귀**: 리더 없는 경기 골든·기존 8종 테스트·`BonusDamageTests`·스킬 골든 그대로(태그 열·`projectile` 인자·`TakenProductExceptLeader` 뜻 정리가 값에 영향 없음).
- **관찰자 (`LeaderContributionTests`·`LeaderR3SimTests`)**: §10.5 각 amount 식, subject, J2 이벤트가 `OnHealed`보다 먼저.
- **표시**: `StatusIconRulesTests`(지목·B4·M1·G4·L4·L2·M2), `FloatingTextRules`(J2·H2 회복 숫자).
- **측정 (R3d 구현·실행 2026-12-15, deck-leader §10 방식)** — `LeaderTraitExperiment`를 1~20으로 넓혔다(대전 = 기존 4 + "지원 혼성(A) vs 원거리 혼성(B)" + "궁수만 5 미러", M1·M2·J2가 걸릴 조합). 판정은 기존과 같다: **발동하는가 + 효과 없음 칸 대비 ±8%p 안**. **발동 0인 칸은 판정에서 빼고 `—`로 표시**한다(기존 1~8 측정도 같은 규칙으로 바뀜). 발동 횟수 기준은 효과마다 다르다 — 피 냄새·한마음 = 리더 아닌 아군의 틱 수, 발묶기 = 적 영웅 틱 수, 같은 가르침 = 리더 아닌 아군 대상 이벤트 수, F1 = 이벤트 + 보존 proc. 실행 전 칸 수·시간을 다시 세어 알린다. 수치 조정 후보 측정(변형 표)은 R6.
  - **먼저 발동 횟수 확인**(실험 knob 점검): 대전마다 효과별 적용 수를 센다 — M2는 태그가 겹치는 유전 스킬 조합, M1은 같은 성격 조합, J2는 사제, H2는 아군 사망이 나오는 대전, F1은 운영 전술별 칸이 따로, G4·A2·L4는 원거리가 있는 대전에서만 0이 아니다. 0인 칸은 측정에서 빼고 이유를 적는다.

### 10.13 Open Questions (R3)
> **이 단계에서 막혀 있는 것: 없음.** Q7~Q16·Q21·Q22 확정(사용자 2026-12-14). ⏸는 R3 구현을 막지 않는다.

- ✅ **Q7 F1이 바꾸는 것** (사용자 2026-12-14) — 운영 전술 효과 쪽만 ×1.5, 대가 그대로. 일점사 0.15, 전력 0.225, 결사 쓰러진 수당 0.105(상한 4명 그대로), 초반 폭발 폭발 구간만 0.7·1.3. **보존 = 후퇴 문턱 HP 40% → 50%**(이하 판정, 후퇴 시간 6초 그대로). 일점사 몫은 주황 `+N`에 포함. ~~보존 후퇴 시간 9초~~(추천안 기각).
- ✅ **Q8 G3 지목 대상** (사용자 2026-12-14) — 살아 있는 적 중 **최대 HP** 최고("탱커 사냥"), 그 적이 쓰러지면 그 순간(`HandleKill`) 다음 최대 HP 적으로, 동률 낮은 `TeamSlot`. 리더가 쓰러지면 항 0·다시 지목 없음. ~~현재 HP 절대값·라운드 안 고정~~(추천안 기각).
- ✅ **Q9 B4 → "피 냄새"** (사용자 2026-12-14) — HP 비율 50% 이하(`TODO`, Param2)인 살아 있는 적이 하나라도 있는 동안 아군 공격 간격 −8%, 없으면 꺼짐, 매 틱 시작 판정, 쓰러진 적 제외·후퇴·비행 중 적 포함, 리더 생존 필요, 이속·표적 요소 없음. ~~첫 처치 뒤 라운드 끝까지~~ 삭제.
- ✅ **Q10 L4 "투사체"** (사용자 2026-12-14) — 원거리 기본 공격 착탄 + 투사체 스킬 착탄 피해(범위 대상 포함). DoT·즉발 스킬·자기 대상 투사체 스킬 제외.
- ✅ **Q11 L2 "스킬 피해"** (사용자 2026-12-14) — 스킬 `Damage` 부품만(즉발·투사체 모두), **DoT 제외**. 지속 피해 리더(L1)는 지금 넣지 않음.
- ✅ **Q12 I1 → M1 한마음** (사용자 2026-12-14) — I1은 구현하지 않고 카탈로그 미배정. 16 네크라 = M1: 리더와 발현 성격이 같은 아군(리더 포함) 공격 간격 −10%, 리더 생존 필요(§10.5.8).
- ✅ **Q13 M2 = 스킬 태그** (사용자 2026-12-14) — `SkillTable` `Tag1`·`Tag2`, 태그 10종, 강화판 = 원본. 리더 유전 스킬과 태그를 하나 이상 공유하는 아군의 유전 스킬 칸 쿨 −15%, 리더 포함, 시전 + 라운드 시작(§10.2.1·§10.5.10). 태그 데이터 작업은 R3a.
- ✅ **Q14 J2 범위** (사용자 2026-12-14) — 추천안대로(§10.5.11).
- ✅ **Q15 H2 = 새 효과** (사용자 2026-12-14) — 리더가 살아 있는 동안 아군(리더 제외)이 쓰러질 때마다 살아 있는 아군 최대 HP 5% 회복, 라운드당 3번까지(`TODO` 수치). ~~리더 사망 순간 20% 회복~~ 삭제.
- ✅ **Q16 "원거리" 정의** (사용자 2026-12-14) — `ProjectileSpeed > 0`(사제 포함).
- ✅ **Q21 태그 없는 유전 기본 스킬** — **Error**(사용자 2026-12-14: 나중에 추가하는 스킬도 무조건 Error, 데이터 검증에서 적발). CSV → JSON 변환의 데이터 검증이 잡으며, 오류가 있으면 JSON을 쓰지 않고(배치 실행은 exit 1) 커밋 훅도 CSV 커밋을 막는다. 클래스 스킬은 대상이 아니다.
- ✅ **Q22 16번 한마음의 우열** — **열성**(사용자 2026-12-14). 조건(성격 일치)은 맞추기 쉽고 다 맞췄을 때 보상이 커서 효과까지 쉽게 퍼지지 않게 한다. R3d 측정에서 약하면 다시 본다.
- ✅ **Q17 표시 세부** (사용자 2026-12-14) — L4 = 원거리 아군, L2 = 스킬 가진 아군에게 "주는 피해↑" 아이콘(근사, §10.6). M2 = 새 아이콘 `SkillCooldownDown`(사용자 Editor 작업). G3 = 지목 아이콘만(글자 없음). H2 = 회복 숫자만(효과 이름 글자 없음).
- ⏸ **Q18 수치 12개** — 카탈로그·결정 값에서 시작(`TODO`: B4 문턱 50%, H2 5%·3번 포함). decide-by: R6 측정(§10.12).
- ⏸ **Q19 R3 Play Mode 확인 수단** — 새 영웅(R4) 전에는 게임에서 새 효과를 볼 수 없다. 추천: R4 Play Mode로 미룸. decide-by: R3c 끝.
- ⏸ **Q20 F1 × 보존·운영 없음** — 보존 문턱 50%가 득인지(일찍 빠져 살아남음) 실인지(공격 시간 손실), 운영 None 팀의 F1 = 효과 0. decide-by: R6 측정.
- ✅ **Q23 스킬 태그 표시** (사용자 2026-12-14, 위치 정정 2026-12-15 두 번) — 한국어 태그 `[타격·이동]`(이름: 타격·사격·화염·암흑·독·회복·보호·강화·약화·이동 — 코드 상수 표 enum → 글자). **표시 위치**: ① 영웅 상세의 스킬 줄(구현됨). ② **리더 효과 설명의 `{0}` 자리** — `LeaderTraitTable.Description`에 `{0}`가 있으면 그 설명을 보여 주는 모든 곳(작전 편집 아래 막대·영웅 팝업·영웅 상세)에서 **그 영웅의 유전 스킬 태그**로 바꾼다(예: `리더의 유전 스킬과 스킬 태그 [타격·이동]를 하나 이상 공유하는 …`). 태그가 없거나 유전 스킬이 없으면 `[없음]`. 치환은 `string.Replace("{0}", …)`(string.Format 아님 — 다른 글자의 중괄호를 건드리지 않는다). `{0}`가 없는 설명은 그대로. 검증기: M2 아니면서 `{0}`가 있는 설명 = Warn. 처음에 정한 "리더 줄 뒤에 `/ 유전 스킬: …` 덧붙이기"는 어색해서 폐기(2026-12-15).
- ✅ **배정** — 12종·영웅 배정·우열·등급 = design §3 (사용자 2026-12-09, 2026-12-14 개정: 16 = M1).

### 10.14 구현 단계 · 모델 제안 (CLAUDE.md 모델 규칙)
| 단계 | 내용 | 모델 제안 |
|---|---|---|
| R3a | 리더 데이터 9~20행·enum·`Resolve` 범위·리더 검증기 + **스킬 태그**(CSV 열·DTO·임포터·`SkillTag`·`SkillDef`·`SkillCatalog`·`SkillDataValidator`) + 데이터 테스트. sim 효과 코드 없음(캐릭터가 참조하지 않아 경기에 영향 없음) | Sonnet (기계적) |
| R3b | sim 12종 전부 — 피해 배율(투사체 인자·지목 항·F1 몫), 생성자 8~11, 틱 시작 갱신(B4·M1·G4), 보존 문턱, 죽은 쪽 훅(G3·H2), 시전·치유 훅, 성격 필드, 관찰자 + 순수·sim·결정성·회귀 테스트 | **Opus** (피해 공식 float 순서·비트 동일성·결정성 — deck-leader L2와 같은 근거). effort 높임 |
| R3c | 표시(아이콘·회복 숫자, ✅Q17·Q23 결정분) + 표시 테스트 | Sonnet |
| R3d | 측정 도구 확장(발동 횟수 확인 먼저) — 실행은 R6에서 한 번에 해도 됨 | 메인 세션 + batchmode |
- R3b가 크면 둘로 나눌 수 있다: R3b-1 = 피해 배율형 6종(F1 피해 몫·H1·G3·L4·A2·L2 — G3 다시 지목 포함), R3b-2 = 상태·훅형(F1 초반 폭발·보존 문턱, B4, M1, G4, M2, J2, H2). 둘 다 Opus.
- 각 단계 뒤 리뷰(같은 모델 기준) → CLI 컴파일·EditMode → 사용자 GO.

## 11. R4 — 새 영웅 12명 + 뽑기·영입 풀

> 상태: **확정 (사용자 2026-12-15) · 완료 (Play Mode 확인 2026-12-16).** design Q7(비율 그대로 분배)·Q10(시작 영웅 그대로) 사용자 결정 반영, "신규 영웅 배너" 추가는 사용자 제안(2026-12-15).
> **코드 변경 없음 — 데이터(CSV 4개 수정 + 배너 1줄)와 검증·Play Mode 확인만.** 스킬 9~19(R2·R2b)·리더 9~20(R3)·카탈로그 9~20(R1)은 이미 들어 있다.
> **이 단계에서 막혀 있는 것: 없음.** ⏸는 §11.9.

### 11.0 범위
- **포함**: `CharacterTable.csv` 9~20행, `GachaBannerCharTable.csv`(기본 배너 20행 + 신규 영웅 배너 12행), `GachaBannerTable.csv` 배너 2, `RecruitPoolTable.csv` 9~20행, 데이터 테스트, R3 Play Mode 확인 목록과 R1·R2·R2b 미룬 확인을 한 번에 하는 Play Mode.
- **제외**: 성격 전투 효과(R5), 적 덱에 새 영웅 넣기(design ⏸Q11), 측정(R6), 영입 태그 표의 성격 이름 정리(⏸Q-R4-2).
- **브리딩 풀**: 따로 없다 — 자식 인자는 부모가 가진 스킬·리더·성격에서 나오므로(`BreedingService`), 새 영웅을 뽑으면 자동으로 풀에 들어온다. 고칠 파일 없음.
- **시작 영웅(design ⏸Q10)** ✅ (사용자 2026-12-15): `DebugStarterTeam`은 그대로 — 파일 앞 5행(1~5번, 클래스별 1명)만 지급한다. 새 12행은 뒤에 붙으므로 코드·테스트 변경 없음.

### 11.1 `CharacterTable.csv` 9~20행 (이름·수치·등급 잠정 `TODO`, 출처 = design §1.2)
열 순서는 기존 그대로(`DisplayName, SpawnClass, BaseHP, BaseAttack, BaseDefense, BaseSpeed, InitialPersonalityId, InitialBasicSkillId, ClassId, Grade, InitialLeaderTraitId`).

| Id | 이름 | HP/공/방/속 | 성격 Id | 스킬 Id | 클래스 | 등급 | 리더 Id |
|---|---|---|---|---|---|---|---|
| 9 | 해골 기사단장 모르그 | 6300/115/60/105 | 3 침착 | 9 | Warrior | SR | 9 (F1) |
| 10 | 망치 투사 두르크 | 5700/135/45/115 | 1 공격적 | 8 | Warrior | SR | 10 (H1) |
| 11 | 뼈칼 암살자 크릭 | 3500/150/30/150 | 7 비겁 | 10 | Rogue | R | 11 (G3) |
| 12 | 연막술사 피오 | 3800/135/35/150 | 2 신중 | 11 | Rogue | SR | 12 (B4) |
| 13 | 해골 석궁병 랫치 | 4400/95/35/105 | 7 비겁 | 13 | Archer | R | 13 (G4) |
| 14 | 엘프 저격수 실바 | 4500/105/35/105 | 3 침착 | 12 | Archer | SSR | 14 (L4) |
| 15 | 독화살 사냥꾼 하겐 | 4900/85/45/115 | 4 방어적 | 14 | Archer | SR | 15 (A2) |
| 16 | 해골 강령술사 네크라 | 4000/110/25/85 | 1 공격적 | 17 | Mage | SR | 16 (M1) |
| 17 | 화염 마도사 이그니스 | 4100/115/28/85 | 2 신중 | 15 | Mage | SSR | 17 (L2) |
| 18 | 룬 학자 오린 | 4300/95/32/90 | 7 비겁 | 16 | Mage | R | 18 (M2) |
| 19 | 전투 사제 볼크 | 5000/70/50/90 | 4 방어적 | 19 | Healer | R | 19 (J2) |
| 20 | 엘프 약초사 미라 | 4300/50/38/95 | 5 균형 | 18 | Healer | SR | 20 (H2) |

- 성격 Id = `PersonalityDominanceTable` 순서(1 공격적·2 신중·3 침착·4 방어적·5 균형·6 충동·7 비겁), 스킬 Id = `SkillBasicDominanceTable`, 리더 Id = `LeaderTraitTable`(R3에서 9~20 = F1·H1·G3·B4·G4·L4·A2·M1·L2·M2·J2·H2 순서로 넣음) — 구현 때 세 표와 한 줄씩 대조한다.
- `SpawnClass`는 옛 UE 경로 열(소비처 없음 — `SpawnClassKey`는 DTO에만 있음)이라 **같은 클래스 기존 행의 값을 복사**한다(전사 Dragon·도적 Snake·궁수 Vegibi·마법사 MagicTree·사제 MoMo). 외형은 `HeroVisualCatalog`가 `CharacterId`로 고른다(R1).
- 등급 분포 SSR 3(1·14·17) / SR 11 / R 6.

### 11.2 `GachaBannerCharTable.csv` — 기본 배너(1): 등급 비율 그대로 (✅ 사용자 2026-12-15, "비율은 그대로")
지금 SSR 2% / SR 42% / R 56%이다. **등급 합계를 그대로 두고 등급 안에서 균등 분배한다.**

| 등급 | 합계 | 영웅 | 각 확률 |
|---|---|---|---|
| SSR | 2.0 | 1 그라르 | 1.0 (배너 1 확률 업 대상) |
| | | 14 실바 · 17 이그니스 | 0.5 · 0.5 |
| SR | 42.0 | 2·3·6·7·8·9·10·12·15·16 (10명) | 각 3.8 (= 38.0) |
| | | 20 미라 | 4.0 |
| R | 56.0 | 4·5·11·13 | 각 9.3 (= 37.2) |
| | | 18·19 | 각 9.4 (= 18.8) |

- 합 = 2.0 + 42.0 + 56.0 = 100.0 (검증기 `Probability sum` = 100 ±0.01 통과). 행 Id 1~8은 그대로 두되 확률만 고치고, 새 영웅 12행을 9~20으로 추가한다.
- 효과: 기존 R(시인·엘렌)이 28% → 9.3%로, 기존 SR이 7~10% → 3.8%로 크게 준다 — 이게 "등급 비율 유지 + 영웅 수 증가"의 필연이다. 영웅 출시로 기본 풀이 늘면 개별 확률이 주는 것은 정상이며 대응하지 않는다(✅Q-R4-1).
- 10연 보장(SR 이상)·60 천장(SSR)은 데이터 변경 없이 동작한다. 확률 업 천장(120)은 배너 1 = 그라르 그대로.

### 11.3 신규 영웅 배너 (배너 2, 테스트용 — 사용자 제안 2026-12-15)
새 영웅만 나오는 배너 하나를 추가해 Play Mode에서 새 영웅 12명을 빨리 얻어 본다. **코드 변경 없음** — `GachaScreen`이 배너마다 탭을 만든다(`GachaScreen.cs`).

| 항목 | 값 |
|---|---|
| `GachaBannerTable` | `2,2,TODO 신규 영웅 배너,14` (이름은 테스트용 잠정, 확률 업 = 14 실바 SSR) |
| 구성 | 새 영웅 12명만(9~20) — 기존 8명 없음 |
| SSR 2.0 | 14 실바 1.0 · 17 이그니스 1.0 |
| SR 42.0 | 9·10·12·15·16·20 (6명) 각 7.0 |
| R 56.0 | 11·13·18·19 (4명) 각 14.0 |

- 합 100.0. 등급 비율은 기본 배너와 같으므로 비용·천장 느낌이 같다.
- **천장 카운터는 배너끼리 공유**한다(`SaveData.Gacha`: `PityCount`·`RateUpCount`가 하나 — `GachaService` 주석 "banner-shared"). 그래서 배너 2에서 확률 업 천장(120)이 차면 배너 2의 확률 업 영웅(실바)이 나온다. 기존 동작 그대로이며 코드는 안 바꾼다.
- **유지**(✅Q-R4-3, 사용자 2026-12-16): 테스트 뒤에도 배너를 남긴다. 이름의 `TODO`는 정식 문구를 정할 때 고친다.
- 배너 확률 합·SSR 행·확률 업 행은 기존 `GachaDataValidator`가 배너마다 검사한다(합 ≠ 100·SSR 없음·확률 업 대상이 SSR 아님 = Error/Warn).

### 11.4 `RecruitPoolTable.csv` 9~20행 (영입 가중)
현재 가중 = SSR 1명 5 / SR 5명 15·15·10·10·10(합 60) / R 2명 30·30(합 60) (합계 125 — 등급 합 비율 5 : 60 : 60). 등급 합을 그대로 두고 **정수 가중**으로 맞춘다.

| 등급 | 영웅 | 각 가중 | 합 |
|---|---|---|---|
| SSR | 1·14·17 | 2 | 6 |
| SR | 2·3·6·7·8·9·10·12·15·16·20 (11명) | 6 | 66 |
| R | 4·5·11·13·18·19 | 11 | 66 |

- 등급 비율은 4.3 : 47.8 : 47.8 %로 이전(4.0 : 48.0 : 48.0 %)과 0.3%p 안쪽 차이 — 정수 가중 때문에 생기는 오차이며 허용한다. 행 Id 1~8의 가중도 위 표로 덮어쓴다.
- **태그(`Tags`)**: 영입 태그 표에는 `Class_*` 5개와 `Pers_Aggressive·Calm·Curious·Sly·Kind` 5개가 있어 7개 성격 이름과 맞지 않는다(기존 데이터가 그렇다 — 예: 방어적 브론 = `Pers_Calm`). **기존 행의 대응을 그대로 따른다**: 공격적 → Aggressive, 침착·방어적 → Calm, 신중 → Curious, 비겁·충동 → Sly, 균형 → Kind. 새 행 태그: 9 `Class_Warrior|Pers_Calm`, 10 `Class_Warrior|Pers_Aggressive`, 11 `Class_Rogue|Pers_Sly`, 12 `Class_Rogue|Pers_Curious`, 13 `Class_Archer|Pers_Sly`, 14 `Class_Archer|Pers_Calm`, 15 `Class_Archer|Pers_Calm`, 16 `Class_Mage|Pers_Aggressive`, 17 `Class_Mage|Pers_Curious`, 18 `Class_Mage|Pers_Sly`, 19 `Class_Healer|Pers_Calm`, 20 `Class_Healer|Pers_Kind`. 성격 태그를 7개 성격에 맞게 고치는 일은 ⏸Q-R4-2.
- 영입 시간 표(`RecruitTimeTable`)는 등급별이라 변경 없음(SSR·SR·R 모두 이미 있음).

### 11.5 라이프사이클·이벤트·통신 (체크리스트 1~3)
- 새 객체·이벤트·통신 경로 없음. 영웅은 기존 `GachaService`·`RecruitService` → `HeroFactory`/`HeroInfo.InitializeFirstGen` 경로로 만들어지고, 외형은 `HeroVisualCatalog`가 `CharacterId`로 고르며, 리더·스킬은 `CharacterData`의 `Initial*` 값이 `HeroInfo`로 복사된다. **세이브**: 새 영웅이 없는 옛 세이브는 영향 없음(보유 영웅 `CharacterId`가 1~8 그대로). 새 영웅을 보유한 세이브를 새 영웅이 없는 옛 빌드로 열 일은 없다(이 트랙은 한 방향).
- 데이터 흐름: CSV → `CsvToJsonImporter.ConvertAll`(검증 포함, 오류면 JSON 안 씀) → `StreamingAssets/` JSON → `BundledJsonProvider`.

### 11.6 경계·타이밍 (체크리스트 6)
- 확률 합 = 100.0 ±0.01. 각 행 > 0. 등급은 `HeroGrades.Of`가 `CharacterTable.Grade`에서 읽는다(뽑기·영입 공통, 한 곳).
- 영입 가중 0 이하 행은 없다(전부 ≥ 2). 영입 풀에 등급별 시간 행이 없으면 Error — SSR·SR·R 모두 있음.
- `DebugStarterTeam`: `count = 5`, 파일 순서 → 1~5번. 새 행을 중간에 끼우지 말고 **뒤에만** 추가한다(Id 순서 = 파일 순서).

### 11.7 머릿속 시뮬레이션 (체크리스트 4)
1. 새 세이브로 시작 → 시작 영웅 1~5 → 뽑기 화면에 탭 2개(기본 / 신규 영웅 배너).
2. 신규 영웅 배너 10연 → 합 100%·SR 이상 보장 → 새 영웅이 나옴 → 영웅 상세에서 스킬(예: 8 도약 강타 + 태그 `[타격·이동]`), 리더(예: H1 불굴의 기수) 확인. **빈칸 확인**: 영웅 상세·컬렉션 목록이 20명 + 중복 보유로 늘어난 목록을 한 화면에서 소화하는지(스크롤) — Play Mode 확인 항목에 넣는다.
3. 두르크(10)·랫치(13)·크릭(11)를 편성 → 경기 → 도약·뒤로 도약·그림자 걸음을 실제로 쓰는지, 비행 높이·팀 링·HP바 추종(design Q4).
4. 이그니스(17, L2)·네크라(16, M1)·오린(18, M2)·미라(20, H2)를 리더로 → R3 Play Mode 확인 목록 한 번에 확인.
5. 브리딩 슬롯에 새 영웅 둘 → 자식 인자 풀에 새 스킬·새 리더 ID가 나오는지.

### 11.8 파일 · 테스트 · 단계
| 파일 | 변경 |
|---|---|
| `Data/CharacterTable.csv` | 9~20행 추가 |
| `Data/GachaBannerCharTable.csv` | 1~8행 확률 수정 + 9~20 추가(기본 배너) + 새 영웅 배너 12행 |
| `Data/GachaBannerTable.csv` | 배너 2 한 줄 |
| `Data/RecruitPoolTable.csv` | 1~8행 가중 수정 + 9~20 추가 |
| `StreamingAssets/*.json` | 변환기가 다시 만듦(커밋 포함) |
| `Tests/EditMode/…` | **`HeroRosterRosterTests.cs`(새)** — 아래 |
| docs | design Q7·Q10 ✅, progress, decisions(ADR-lite) |

**EditMode 테스트(새)**: ① `CharacterTable` 20행·등급 분포 3/11/6·클래스당 4명 ② 새 12행의 성격·스킬·리더 Id가 각 표에 있음(검증기 통과 = "경고 0" 기존 검사 `ShippedRows_NoIssues`) ③ 각 배너 확률 합 100 ④ 기본 배너 20명 전원 포함·신규 배너 9~20만 포함·확률 업 대상 = SSR ⑤ 영입 풀 20명 포함·등급별 시간 행 존재 ⑥ `DebugStarterTeam` 1~5번 그대로(기존 테스트가 이미 있으면 갱신 없음) ⑦ 새 영웅 12명 전원이 `HeroVisualCatalog`에 칸이 있음(R1 카탈로그, 없으면 Error — 보이지 않는 영웅 방지). 기존 하드코딩 8명 단언이 있는 테스트는 구현 때 찾아 고친다(`CharacterTable` 행 수 의존 테스트 — 지금까지 찾은 건 없음).

| 단계 | 내용 | 모델 |
|---|---|---|
| R4a | 데이터 CSV 4개 + 테스트 + CLI(재변환·EditMode) | **Sonnet** (기계적, 이 세션에서 직접) |
| R4b | **Play Mode 확인(사용자 수작업)** — §11.7, R3 확인 목록(Editor 아이콘 먼저), design Q4 비행 높이, 석궁·방패 손 배치·틴트(R1 TODO) | — |
- R4a 뒤 리뷰(`unity-csharp-reviewer`)는 코드 변경이 없어 **생략**하고 데이터 테스트와 CLI 컴파일·EditMode로 대신한다(사용자 확인 요청).
- R4b에서 나오는 값 조정(스탯·확률·위치)은 CSV만 고친다.

### 11.9 Open Questions (R4)
> **이 단계에서 막혀 있는 것: 없음.** Q7·Q10은 사용자 2026-12-15 결정.

- ✅ **design Q7 뽑기·영입 비율** — 등급 합계를 그대로 두고 등급 안에서 균등 분배(§11.2·§11.4).
- ✅ **design Q10 시작 영웅** — 그대로, 앞 5행(§11.0).
- ✅ **신규 영웅 배너 추가** — 테스트용(사용자 제안 2026-12-15, §11.3).
- ✅ **Q-R4-1 기존 영웅 확률 감소** (사용자 2026-12-16) — 시인·엘렌 28% → 9.3% 등. 영웅이 출시될수록 기본 풀이 늘어 개별 확률이 주는 것은 어느 게임이나 같다. 문제로 남기지 않는다.
- ⏸ **Q-R4-2 영입 성격 태그 5개 ≠ 성격 7개** — 기존 데이터 문제(방어적 브론 = `Pers_Calm` 등). 추천: R5(성격 전투 연결) 때 태그 표를 7개 성격으로 정리. decide-by: R5.
- ✅ **Q-R4-3 신규 영웅 배너** (사용자 2026-12-16) — 남긴다.
- ⏸ **Q-R4-4 영입 가중 정수 오차** — 4.3 : 47.8 : 47.8 %(원래 4 : 48 : 48). 정확한 비율이 필요하면 가중을 2배로(SSR 4·SR 12·R 22 × …). decide-by: R6 측정.

## 12. R5 — 성격 전투 연결

> 상태: **초안 2판 (2026-12-16) — 사용자 검토 대기.** 첫 초안(교전 거리·경직 같은 AI 수치 배율)은 효과가 거의 없어 폐기했다. 새 방향 = **능력치 한 쌍 + 팀 전술을 얼마나 충실히 따르는가 + 인자 개수 3단계** (사용자 2026-12-16).
> **막혀 있는 것: 없음.** 수치는 전부 `TODO` 잠정.

### 12.0 범위
- **포함**: 성격 7종의 능력치 배율, 성격 × 팀 전술 따름(◎/△), 인자 개수 단계, 전술 선택·영웅 상세·영입/브리딩 결과 표시, 영입 성격 태그 7개 정리(Q-R4-2), EditMode 테스트.
- **제외**: 밸런스 측정·적 덱 재측정(R6), 경기 중 강조 연출·도움말 전체 표(v2 백로그), 새 행동 추가, AI 표적·위치 규칙 변경.
- 적 덱 스냅샷·미러 상대도 성격 효과를 받는다(`ExpressedPersonality` / 미러 = `InitialPersonalityId`, 기존 `PersonalityId` 경로).

### 12.1 규칙

#### 12.1.1 능력치 한 쌍 (전술과 무관, 항상 적용)
| Id | 성격 | HP | 공 | 방 | 속 | 한 줄 설명(`Description`) |
|---|---|---|---|---|---|---|
| 1 | 공격적 | 1 | 1.08 | 0.92 | 1 | 기회를 보면 몰아친다 |
| 2 | 신중 | 1 | 0.92 | 1.08 | 1 | 계산하고 움직인다 |
| 3 | 침착 | 1 | 1.08 | 1 | 0.92 | 흔들리지 않는다 |
| 4 | 방어적 | 1.08 | 1 | 1 | 0.92 | 자리를 지킨다 |
| 5 | 균형 | 1 | 1 | 1 | 1 | 어떤 지시도 무난하게 따른다 |
| 6 | 충동 | 0.92 | 1 | 1 | 1.08 | 일단 뛰어든다 |
| 7 | 비겁 | 1 | 0.92 | 1 | 1.08 | 제 몸부터 챙긴다 |

#### 12.1.2 성격 × 팀 전술 따름
◎ = 잘 따름, △ = 덜 따름, 빈칸 = 보통. 성격당 3~4칸(설명 두 줄에 들어가게).

| 전술 (`enum`) | 공격적 | 신중 | 침착 | 방어적 | 균형 | 충동 | 비겁 |
|---|---|---|---|---|---|---|---|
| 강행군 `ForcedMarch` | | △ | | △ | | ◎ | |
| 유격 `Skirmish` | | ◎ | | | | | ◎ |
| 방진 `Phalanx` | △ | | | ◎ | | △ | |
| 일점사 `FocusFire` | | ◎ | ◎ | | | △ | |
| 초반 폭발 `OpeningBurst` | ◎ | | △ | | | ◎ | |
| 보존 `Preserve` | △ | ◎ | | | | | ◎ |
| 전력 투구 `AllIn` | ◎ | | | | | | △ |
| 결사 항전 `LastStand` | | | ◎ | ◎ | | | △ |

#### 12.1.3 인자 개수 단계
개수 = 그 영웅 `PersonalityPool`에서 **발현 성격**의 개수(`GetCount`). 태어날 때 정해지고 바뀌지 않는다.

| 최소 개수 | 단계 이름 | ◎ 배율 | △ 배율 | 보존 문턱 이동 |
|---|---|---|---|---|
| 1 | 옅음 | 1.3 | 0.7 | 0.12 |
| 4 | 뚜렷함 | 1.5 | 0.5 | 0.15 |
| 8 | 아주 뚜렷함 | 1.7 | 0.3 | 0.18 |

- 뽑기·영입 1세대 = 2개(옅음). 미러 상대 = 2개로 본다. 개수 0(데이터 이상)은 첫 단계.

#### 12.1.4 전술별 적용 (m = 그 영웅의 배율, 보통 = 1)
**원칙: 효과와 대가를 함께** 키우거나 줄인다. 배수 `f`는 `1 + (f − 1) × m`, 더하는 항 `t`는 `t × m`. **m = 1이면 계산을 건너뛴다**(기존과 비트 동일).

| 전술 | m을 곱하는 것 | 곱하지 않는 것 |
|---|---|---|
| 강행군 | 가속 비율 `r` → 이속·스킬 쿨 둘 다 | — (상한 ×1.25는 성격 적용 **전**의 `r`에 건다. ◎는 상한을 넘을 수 있다) |
| 유격 | 공격 후 정지(기본값 → 0.4초 사이의 차이, 바닥 0), 뒷걸음 속도(기본 0.6 → 0.9 사이의 차이, 상한 1), 공격 간격 +10% | 근접은 유격 자체가 없으므로 ◎/△도 효과 없음 |
| 방진 | 이속 −15%, 받는 피해 −2% / −8% / +7% | 반경 300 |
| 일점사 | 추가 피해 +10% | 리더의 받는 피해 +20% |
| 초반 폭발 | 폭발·탈진 두 구간의 이속·공격 간격 | 구간 시간(15초·30초) |
| 보존 | 후퇴 문턱 = 기본 40% **±문턱 이동**(◎ +, △ −, 0~1로 자름), 복귀 후 받는 피해 +10% | 후퇴 시간 6초, 동시 후퇴 제한, 라운드당 1회 |
| 전력 투구 | 주는 피해 +15%, 시작 HP 지불 10% | 바닥 1 HP 규칙 |
| 결사 항전 | 사망 1명당 +7%, 받는 피해 +8% | 최대 4명 |

- 두 전술 칸은 따로 판정한다(기동 ◎ + 운영 △ 가능).
- 리더 효과 `OpTacticAmplify`와의 순서: **성격 먼저, 리더 증폭은 그 결과에** 적용. 보존은 리더가 바꾼 문턱(P2)에 문턱 이동을 더한다.

### 12.2 데이터
**`PersonalityDominanceTable.csv`에 열 추가(맨 끝)**: `HpMul, AttackMul, DefenseMul, SpeedMul, BoostTactics, ReducedTactics, Description`
- `BoostTactics`/`ReducedTactics` = 전술 `enum` 이름을 `|`로 나열. 빈 값 = 없음.

**새 표 `PersonalityTierTable.csv`**: `MinCount, Name, BoostMul, ReduceMul, PreserveShift` (§12.1.3의 3행).
- 단계 끄기 = 첫 행(`1`)만 남기고 `1.5, 0.5, 0.15`. 개수 경계·배율·단계 수를 CSV 변환만으로 바꾼다.

**검증(Error, 변환 중단)**
- 능력치 배율 누락·숫자 아님·`<= 0`.
- 모르는 전술 이름, 같은 전술이 두 열에 동시에.
- 단계 표: 행 없음, 첫 `MinCount` ≠ 1, `MinCount` 비오름차순·중복, `BoostMul < 1`, `ReduceMul`이 0 이하이거나 1 초과, `PreserveShift`가 0~0.4 밖.
- `Description`·`Name` 빈 값 = Warn.
- DTO 능력치 배율 기본값 `1`(열 없는 옛 JSON에서 능력치가 0이 되지 않게).

### 12.3 sim 적용
`Combat`에 `PersonalityCatalog`(경기 조립 때 1회 생성)를 두고 `CombatantFactory.Create`/`CreateFromCharacter`가 `LeaderTraitCatalog`처럼 선택 인자로 받는다. 영웅마다 `PersonalityProfile`(능력치 배율, 따름 전술 집합, 단계 배율)을 `HeroCombatant`에 건다. **카탈로그 `null` 또는 Id를 못 찾음 = 프로필 없음 → 기존과 비트 동일.** `MatchAssembler`는 항상 넘긴다.

| 값 | 지점 |
|---|---|
| HP·공·방·속 | `CombatantFactory` — `BuildStats` 결과에 한 번, `(float)(base × mul)`. 팀 전술·리더 배율은 그 위에 곱한다. `CurrentHp` = 적용된 `MaxHp`. 속도 배율은 `MoveSpeed` 자체를 바꾸므로 행동 처리 순서(§6.8)와 강행군의 목표 속도에도 영향을 준다 |
| 강행군·유격·방진 이속 | `TeamTacticRules.ApplyMoveSlot` (유격의 기본값은 `CombatTuning`에서 인자로 받는다) |
| 초반 폭발 | `CombatSimulation.ApplyRoundTactics` 첫 구간 + `RefreshBurstPhase` |
| 전력 투구 HP 지불 | `ApplyRoundTactics` |
| 보존 문턱 | `CombatSimulation.Tick`의 후퇴 시작 판정 |
| 주는 피해(일점사·전력·결사) | `TeamTacticRules.DamageMul`·`AddGivenTeamTerms`·`OpGivenTeamTerm` — **때리는 쪽**의 m |
| 받는 피해(방진·결사·보존 복귀) | `MulTakenTerms` — **맞는 쪽**의 m |

- 상태 아이콘(`StatusIconRules`)은 위 함수를 같이 쓰므로 값이 자동으로 일치한다.
- 결정성: RNG를 쓰지 않는다. 곱은 `(float)`로 고정.
- 시점: 능력치 배율은 생성 때 1회. 전술 배율은 기존 전술 배율이 정해지는 시점 그대로(라운드 시작 / 틱 시작 / 피해 적용 순간). 새 타이머·상태 없음.

### 12.4 표시
유저가 표를 외우지 않아도 되게 **필요한 자리에서만** 보여준다.

| 화면 | 내용 |
|---|---|
| **편성·경기 중 전술 편집**(`FormationScreen`) | 라인업 영웅마다 선택한 두 전술의 ◎/△ — **전술 이름으로 적는다**(예: `강행군 ◎ · 일점사 △`, 사용자 2026-12-17) — 위치 = **영웅 머리 위 이름표**(두 편집 모드에 모두 있는 자리). 보통이면 표시 없음. 전술을 바꾸거나 라인업이 바뀌면 즉시 갱신. **효과가 없는 칸은 표시하지 않는다**: 근접 영웅의 유격, 팀에서 가장 빠른 영웅(동률 포함, 강행군 비율 1)의 강행군 |
| 범례 | `◎ 잘 따름 · △ 덜 따름` — 기동·운영·리더 드롭다운 줄의 **오른쪽 끝**(설명 영역에 한 줄을 더 쓰지 않는다, 사용자 2026-12-17) |
| 영웅 상세 | 성격 이름 + 단계(`비겁 (뚜렷함 · 인자 4개)`) + `Description` + `잘 따름: …` / `덜 따름: …` + 능력치 바의 초록/빨강 `+8%`/`−8%`. 근접 영웅의 줄에서는 유격을 뺀다. 균형은 두 줄을 숨긴다(`Description`이 대신 설명) |
| 영입·브리딩 결과 | 성격 이름 + 단계 + 잘 따름/덜 따름 두 줄(영웅 상세와 같은 규칙) + **능력치 바는 성격 적용 값**(영웅 상세·경기 HP와 같은 수치) |

- 판정·계산은 `Data`의 순수 함수 `PersonalityRules` 하나를 sim과 UI가 같이 쓴다(asmdef 변경 없음).
- 전술 화면 이름은 `TeamInstructionTable` 데이터(`Value`·`DisplayName`)에서 읽는다.
- 능력치 바 최댓값 = 캐릭터 기본값의 최댓값 × 1.08(가장 큰 배율).
- **이름표 위치**(사용자 2026-12-17, Play Mode 확인 후 정정): 이름표(두 줄)는 항상 영웅 **위**에 둔다. 위쪽 한계를 넘으면 이름표를 한계선에 붙여 고정하고, 그만큼 영웅 머리 위에 겹쳐 뜬다(아래로 내리지 않는다 — 위치가 튀어 보임). 한계선 = 이름 레이어 상단, 전술 편집 중에는 헤더 아래. 리더 왕관은 이름표와 같이 움직인다. 그 외에는 지금 위치 그대로. 카메라는 바꾸지 않는다.
- 영웅 상세의 `잘 따름/덜 따름`은 팀과 무관한 성격 자체의 성질이므로 강행군은 그대로 적는다. 편성 화면의 표시만 팀(가장 빠른 영웅)에 따라 달라진다. 가장 빠른 영웅 판정은 sim과 같은 함수(`TeamTacticRules.TeamMaxMoveSpeed`·`ForcedMarchRatio`)를 쓴다(사용자 2026-12-17).
- ◎·△ 글리프가 NotoSansKR에서 나오는지 구현 때 확인.

### 12.5 영입 성격 태그 (Q-R4-2)
- `RecruitTagTable`의 `Pers_*` 5개 → 7개: `Pers_Aggressive 공격적 · Pers_Careful 신중 · Pers_Calm 침착 · Pers_Defensive 방어적 · Pers_Balanced 균형 · Pers_Impulsive 충동 · Pers_Coward 비겁`.
- `RecruitPoolTable` 20행의 성격 태그를 각 영웅 `InitialPersonalityId`에 맞춰 다시 쓴다.
- **태그 토큰은 추가만 한다** (사용자 2026-12-16): 이후 업데이트에서 태그를 지우거나 토큰 이름을 바꾸지 않는다(표시 이름은 바꿔도 된다). 그래서 저장된 영입 칸의 모르는 토큰을 처리하는 코드를 두지 않는다. 이번 교체만 예외다(진행 중인 영입 없음). 테스트가 출시된 토큰이 모두 남아 있는지 확인한다.

### 12.6 라이프사이클 · 이벤트 · 통신 (체크리스트 1~3)
- `PersonalityCatalog` = 경기 조립 때 생성, 경기와 함께 버림. 프로필은 영웅과 같은 수명.
- 새 이벤트·구독 없음. 씬 경계를 넘는 새 데이터 없음(성격 Id·인자 풀은 이미 `HeroInfo`·세이브·적 덱 스냅샷에 있다).
- UI는 `IGameDataProvider`에서 두 표를 직접 읽는다. `BundledJsonProvider`는 `PersonalityTierTable`을 필수 표로 읽는다.

### 12.7 머릿속 시뮬레이션 (체크리스트 4)
1. 랫치(비겁 궁수, 인자 2) 상세 → `비겁 (옅음)`, 속도 +8% · 공격 −8%, 잘 따름: 유격·보존 / 덜 따름: 전력 투구·결사 항전.
2. 편성에서 보존 선택 → 랫치 카드에 `운영 ◎`.
3. 경기 → 랫치는 HP 52%(40 + 12)에서 후퇴, 복귀 후 받는 피해 +13%.
4. 랫치끼리 교배한 손자(인자 8) → `아주 뚜렷함`, 58%에서 후퇴.
5. 브론(방어적) + 방진 → 2명 이상일 때 받는 피해 −10.4%(8 × 1.3), 이속 −19.5%.
6. **빈칸 확인**: 영웅 상세 능력치 = 경기 HP(같은 함수). 컬렉션 정렬이 능력치를 쓰는지는 구현 때 확인.

### 12.8 경계 사례 (체크리스트 6)
| 입력 | 처리 |
|---|---|
| `PersonalityId` 0·표에 없음, 카탈로그 `null` | 효과 없음 |
| 인자 개수 0 | 첫 단계 |
| 배율 `<= 0`·NaN (런타임) | 1로 대체 + Warn |
| 보존 문턱 + 이동 | 0~1로 자름 |
| 유격 정지 시간 < 0, 뒷걸음 > 1 | 0 / 1로 자름 |
| 배수 `1 + (f − 1) × m <= 0` | 그 영웅은 그 항목 1 + Warn |
| 라인업이 빈 칸 | 표시 없음 |

### 12.9 파일 · 테스트
| 파일 | 변경 |
|---|---|
| `Data/PersonalityDominanceTable.csv`·`PersonalityTierTable.csv`(새)·`RecruitTagTable.csv`·`RecruitPoolTable.csv` + JSON | 열·행 |
| `Scripts/Data/GeneticsTableData.cs`·`PersonalityRules.cs`(새) | DTO, 순수 함수 |
| `Scripts/Core/BundledJsonProvider.cs`, `Scripts/Editor/CsvToJsonImporter.cs`·`DataValidation/*` | 새 표·검증 |
| `Scripts/Combat/PersonalityCatalog.cs`(새), `CombatantFactory`·`HeroCombatant`·`CombatSimulation`·`Tactics/TeamTacticRules` | §12.3 |
| `Scripts/Match/MatchAssembler.cs` 등 팩토리 호출부 | 카탈로그 전달 |
| `Scripts/UI/Formation/*`·`HeroDetail/*`·`Acquisition/*` + UXML/USS | §12.4 |

- **테스트**: 전술 8종 × ◎/△ 적용값 · 단계 경계(개수 1·2·4·8) · m = 1과 카탈로그 `null` 비트 동일 · 상·하한 · 리더 증폭과의 순서 · 결정성(같은 시드 2회) · 검증기 오류 · 영입 태그 일치 · UI 판정 = sim 판정.
- **골든**: 카탈로그를 안 넘기는 기존 골든은 그대로여야 한다. 깨지면 버그다.

### 12.10 구현 단계 · 모델 제안
| 단계 | 내용 | 모델 |
|---|---|---|
| R5a | 데이터·DTO·검증기·`PersonalityRules` + 영입 태그 | Sonnet |
| R5b | sim 적용 + 테스트 | **Opus** (float 순서·비트 동일성) |
| R5c | 표시(Play Mode 확인은 사용자) | Sonnet |

- **R6 측정**: 가장 옅은 단계와 가장 진한 단계의 양 끝만 확인한다. 측정 도구가 카탈로그를 넘기는지 먼저 확인.

### 12.11 Open Questions (R5)
> **이 단계에서 막혀 있는 것: 없음.**

- ✅ 방향 = 능력치 + 팀 전술 따름, 거리·반응 조정 폐기 (사용자 2026-12-16).
- ✅ 인자 개수 3단계를 R5에 포함, CSV만으로 조정 (사용자 2026-12-16).
- ✅ 표시 = 전술 선택 + 영웅 상세·결과 화면. 경기 중 강조·전체 표는 뒤로.
- ⏸ **Q-R5-1 따름 표 배정** — §12.1.2. 3~4칸에 맞추려 신중의 전력 투구 △와 공격적의 유격 △를 뺐다. decide-by: spec 검토 또는 R6.
- ⏸ **Q-R5-2 배율 크기**(±8%, 1.3/1.5/1.7) — decide-by: R6 측정.
- ⏸ **Q-R5-3 공격 배율이 치유량에도 적용** — 추천: 그대로(꽝 허용, D7). decide-by: R6.

## v2 백로그 (이 spec)
- 아군 쪽 이동 스킬(⏸Q6), 방향 개념·기습 보너스(design 범위 외), 진짜 VFX(skills ⏸Q11).
- (R3) 적 AI가 지목(G3)·발묶기(G4) 같은 상대 리더 효과에 반응하는 행동 — 지금 AI는 리더 효과를 모른다. 리더 효과 집계의 통계 화면 표시는 deck-leader §16 그대로.
- (R5) 경기 중 ◎ 영웅 전술 아이콘 강조·후퇴 순간 표시, 도움말의 성격 × 전술 전체 표.
