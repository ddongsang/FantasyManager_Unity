# 팀 전술 2칸 (Team Tactics) — 구현 명세 [Unity]

> **상태**: 확정 (2026-11-13, 결정 Q-A~Q-D 반영). 1·2단계 구현됨 — 맨 아래 "구현 상태" 참고.
> **근거**: `docs/design/02-systems/team-tactics.md` §6.9(v1 확정 전술 8종), ✅ Q7·Q9·Q10·Q12·Q13·Q14·Q15·Q5·Q6. 수치는 2칸 조합 측정 5회차(`Logs/cli/team-combo-pass5.md`, 보존 회복 0%)에서 정했다. 실험 코드 = `Assets/_Project/Tests/EditMode/TeamComboExperiment.cs`(Explicit, 틱 사이 흉내).
> **단계**: MVP (v1).
> **막는 항목**: 없음 (§14.5 Q-A~Q-D 확정 2026-11-13).

---

## 0. 범위

### 0.1 왜 하나
- 지금 팀 레버는 전투 자세(`CombatStance`) 하나다. 측정상 어디서나 "방어 ≥ 균형 > 공격"이라 고를 이유가 없는 선택이었다(설계 §1).
- 설계 단계에서 칸 2개 × 전술 8종을 측정으로 확정했다. 이 spec은 그것을 실제 시뮬·조립·편성 화면·전투 화면에 넣고, 자세를 없앤다.

### 0.2 ✅ 포함
- 전술 8종의 시뮬 규칙 (§3~§5). 결정성 유지, 새 난수 없음.
- 자세 제거와 교전 거리 배율 0.85 고정 (§6, ✅ Q15).
- 조립(플레이어 덱 / 적 프리셋)과 라운드 사이 30초 적용 (§7).
- 편성 화면 세 모드의 2칸 선택 UI (§8, ✅ Q5).
- 전투 화면 효과 표시 — 상대 전술 이름은 숨기고 효과만 보인다 (§9, ✅ Q6).
- 저장 데이터 이전 (§10), 테스트 (§11), 실제 코드로 다시 재기 (§12).

### 0.3 ❌ 범위 밖
- 덱 리더 기능 (⏸ Q13, 별도 과제). v1 일점사 리더 = 팀의 첫 번째 영웅.
- 전술 추가·수치 재조정 (v2 백로그, 설계 문서).
- 전술 이름/아이콘 아트. v1은 placeholder VFX와 텍스트.

---

## 1. 아키텍처 & 파일

전술은 **팀 단위 조립 데이터**다. 조립 때 한 번 해석되고, 라운드마다 새로 만드는 `CombatSimulation`에 전달된다. 영웅 역할·작전 슬롯과 같은 흐름(`MatchSetup` → 라운드 sim)을 따른다.

| 파일 | 변경 |
|---|---|
| `Combat/AI/AiEnums.cs` | `CombatStance` 삭제. `MoveTactic { None, ForcedMarch, Skirmish, Phalanx }`, `OpTactic { None, FocusFire, OpeningBurst, Preserve, AllIn, LastStand }` 추가. `None`은 테스트·실험용 "효과 없음"이며 게임 데이터에서는 고를 수 없다(Q10). |
| `Combat/Tactics/TeamTactics.cs` (신규) | `readonly struct TeamTactics { MoveTactic Move; OpTactic Op; string LeaderHeroId; }` + `TeamTactics.None`. |
| `Combat/Tactics/TeamTacticTuning.cs` (신규) | 전술 수치 묶음(§2.3). `CombatTuning`과 같은 방식: `Default` + `Resolve(IGameDataProvider)`. 조립 때 한 번만 읽는다. |
| `Combat/Tactics/TeamTacticRules.cs` (신규) | 순수 정적 규칙: 피해 배율(§4), 이속·공격 간격·스킬 쿨 배율(§3), 일점사 조건. 시뮬과 테스트가 같은 함수를 쓴다. |
| `Combat/CombatSimulation.cs` | 새 생성자 오버로드(전술 2팀 + 전술 수치). 라운드 시작 처리, 보존 후퇴, 피해 적용 3곳에 배율, 표적 제외. 기존 생성자 = `TeamTactics.None` → 지금과 비트 단위로 같다. |
| `Combat/HeroCombatant.cs` | 전술 런타임 필드(§3.0), `IsTargetable`. `EffectiveMoveSpeed`/`EffectiveAttackCooldown`에 전술 배율. |
| `Combat/Skills/SkillExecutor.cs`, `SkillTargeting.cs`, `AI/HeroRoleEvaluator.cs`, `AI/BehaviorEvaluator.cs` | 적 쪽 표적 고르기에서 후퇴 중 영웅 제외(§5.2). 스킬 쿨 배율(§3.1). 스킬·DoT 피해에 배율(§4). |
| `Combat/AI/TeamStanceEvaluator.cs` | **삭제**(파일과 `.meta`를 함께, §6). |
| `Combat/AI/CombatTuning.cs` | `EngageHoldMul` 추가(`Combat_EngageHoldMul`, 기본 0.85). |
| `Data/DeckPresetData.cs` | `TeamStance` 삭제 → `MoveTactic`, `OpTactic`(enum 이름 문자열 — Data는 Combat을 참조하지 않는다). |
| `Data/CombatTableData.cs` | `TeamInstructionData`를 전술 행으로 바꿈(§2.2). `EnemyPresetData.EnemyStance` → `EnemyMoveTactic`, `EnemyOpTactic`. |
| `Editor/CsvToJsonImporter.cs` | 위 두 테이블의 열 변경. |
| `Data/TeamInstructionTable.csv`, `Data/EnemyPresetTable.csv`, `Data/ConstantTable.csv` | §2. |
| `Match/MatchSetup.cs` | `Team0HoldMul`/`Team1HoldMul` 삭제 → `Team0Tactics`, `Team1Tactics`, `TacticTuning`. |
| `Match/MatchAssembler.cs` | `CombatStance` 인자 → 덱 프리셋의 전술. `ParseStance` → `ParseTactics`. 리더 결정. `ApplyTactics`가 팀 전술도 다시 해석. |
| `Match/MatchController.cs`, `Match/MatchLauncher.cs` | sim 생성 인자, 로그 문구. |
| `UI/Formation/FormationDraft.cs`, `FormationScreen.cs`, `UI/Screens/Formation.uxml`, `UI/Theme/Components.uss` | §8. |
| `Match/HeroView.cs` + `Match/Visuals/TacticVfxView.cs` (신규) | §9. |

새 asmdef 없음. 새 폴더 `Combat/Tactics/`는 기존 Combat asmdef 안이다.

---

## 2. 데이터

### 2.1 전술 목록 (설계 §6.9)

| 칸 | enum | 이름 | 효과 | 대가 |
|---|---|---|---|---|
| 기동 | `ForcedMarch` | 강행군 | 팀 전원 이속 = 팀 최고 이속 | 빨라진 비율만큼 스킬 쿨타임 증가 |
| 기동 | `Skirmish` | 유격 | 원거리: 공격 후 정지 0.4초, 뒷걸음질 ×0.9 | 원거리 공격 간격 ×1.1 |
| 기동 | `Phalanx` | 방진 | 반경 300 안 아군 1명 −4%, 2명 이상 −12% 받는 피해 | 혼자면 받는 피해 +7%, 이속 ×0.85 |
| 두 번째 | `FocusFire` | 일점사 | 리더가 아닌 영웅이 리더의 표적을 때리면 +20% | 리더 받는 피해 +20%. 리더가 쓰러지면 효과 끝 |
| 두 번째 | `OpeningBurst` | 초반 폭발 | 0~15초 공격 간격 ×0.8, 이속 ×1.2 | 15~30초 공격 간격 ×1.15, 이속 ×0.9 |
| 두 번째 | `Preserve` | 보존 | HP 40% 이하면 6초 후퇴, 그동안 적 표적에서 빠짐. 라운드당 영웅별 1회 | 후퇴 중 공격·스킬 불가. 회복 없음 |
| 두 번째 | `AllIn` | 전력 투구 | 주는 피해 +15% | 매 라운드 시작 때 최대 HP 10% 지불 |
| 두 번째 | `LastStand` | 결사 항전 | 쓰러진 아군 1명당 주는 피해 +7%(최대 4명) | 받는 피해 +8% |

### 2.2 `TeamInstructionTable.csv` — 전술 표시 데이터 (✅ Q-D)

기존 파일을 다시 쓴다(새 파일·`.meta`를 만들지 않음). 자세 3행과 `HoldMul` 열은 없앤다. 수치는 여기 두지 않는다(§2.3) — 이 표는 **화면에 보일 이름과 설명**만 갖는다.

```
---,Category,Value,DisplayName,Effect,Cost
1,Move,ForcedMarch,강행군,팀 전원이 가장 빠른 영웅의 속도로 이동,빨라진 만큼 스킬 쿨타임 증가
2,Move,Skirmish,유격,원거리 영웅이 쏘고 바로 물러남,원거리 공격 간격 10% 증가
3,Move,Phalanx,방진,붙어 있으면 받는 피해 감소(최대 12%),혼자면 받는 피해 7% 증가 · 이속 15% 감소
4,Op,FocusFire,일점사,리더의 표적을 함께 때리면 피해 20% 증가,리더가 받는 피해 20% 증가
5,Op,OpeningBurst,초반 폭발,첫 15초 공격·이동 속도 증가,15~30초 공격·이동 속도 감소
6,Op,Preserve,보존,HP 40% 이하 영웅이 6초 동안 뒤로 빠짐(적이 노리지 않음),빠져 있는 동안 공격·스킬 불가
7,Op,AllIn,전력 투구,주는 피해 15% 증가,매 라운드 시작 때 최대 HP 10% 소모
8,Op,LastStand,결사 항전,아군이 쓰러질 때마다 주는 피해 7% 증가(최대 4명),받는 피해 8% 증가
```

- `TeamInstructionData` 필드: `Id, Category, Value, DisplayName, Effect, Cost`(`HoldMul` 삭제). 문구는 TODO(Play Mode에서 다듬음).
- 행이 없거나 import 전이면 UI는 enum 이름을 그대로 쓴다(지금 자세 드롭다운과 같은 대체 경로).

### 2.3 `ConstantTable.csv` 키 (`TeamTacticTuning`)

모든 키는 코드 기본값으로 대체된다(`CombatTuning.Resolve`와 같은 규칙). 값 = §6.9 확정값, 전부 `TODO` 잠정.

| 키 | 값 | 쓰는 곳 |
|---|---|---|
| `Combat_EngageHoldMul` | 0.85 | 교전 거리 배율, 양 팀 공통 (§6) |
| `Tactic_Skirmish_MoveLock_Seconds` | 0.4 | 유격 원거리 정지 시간 |
| `Tactic_Skirmish_Backpedal_SpeedMul` | 0.9 | 유격 뒷걸음질 속도 |
| `Tactic_Skirmish_AttackCooldownMul` | 1.1 | 유격 대가 |
| `Tactic_Phalanx_Radius` | 300 | 방진 반경 |
| `Tactic_Phalanx_Reduce_One` | 0.04 | 아군 1명 |
| `Tactic_Phalanx_Reduce_Two` | 0.12 | 아군 2명 이상 |
| `Tactic_Phalanx_Isolated_Penalty` | 0.07 | 혼자 |
| `Tactic_Phalanx_MoveSpeedMul` | 0.85 | 방진 이속 |
| `Tactic_FocusFire_Bonus` | 0.2 | 일점사 효과 |
| `Tactic_FocusFire_LeaderTaken` | 0.2 | 일점사 대가 |
| `Tactic_Burst_Seconds` | 15 | 폭발 구간 |
| `Tactic_Burst_AttackCooldownMul` / `_MoveSpeedMul` | 0.8 / 1.2 | 폭발 |
| `Tactic_Tired_Seconds` | 15 | 탈진 구간(폭발 직후) |
| `Tactic_Tired_AttackCooldownMul` / `_MoveSpeedMul` | 1.15 / 0.9 | 탈진 |
| `Tactic_Preserve_HpFrac` | 0.4 | 후퇴 시작 |
| `Tactic_Preserve_ReturnHpFrac` | 0.7 | 회복받아 이 이상이면 일찍 복귀(§5.1) |
| `Tactic_Preserve_Seconds` | 6 | 후퇴 길이 |
| `Tactic_Preserve_MinEngaged` | 1 (IntValue) | 동시 후퇴 상한: 후퇴하지 않은 영웅이 늘 이 수 이상 남음(§5.1). §12에서 1·2 비교 |
| `Tactic_AllIn_DamageBonus` | 0.15 | 전력 투구 효과 |
| `Tactic_AllIn_Upfront_HpFrac` | 0.1 | 전력 투구 대가 |
| `Tactic_LastStand_PerDeath` | 0.07 | 결사 효과 |
| `Tactic_LastStand_MaxStacks` | 4 (IntValue) | 결사 상한 |
| `Tactic_LastStand_Taken` | 0.08 | 결사 대가 |

### 2.4 `EnemyPresetTable.csv`
마지막 열 `EnemyStance`를 지우고 `EnemyMoveTactic`, `EnemyOpTactic`을 마지막에 붙인다. 값(✅ Q-C): 프리셋 1 = `ForcedMarch`, `AllIn` / 프리셋 2 = `Phalanx`, `Preserve`. 빈 값·모르는 이름 = 기본 전술(§10) + Warn.

---

## 3. 시뮬 규칙 — 전술별

### 3.0 런타임 필드 (`HeroCombatant`)
| 필드 | 수명 | 뜻 |
|---|---|---|
| `TacticMoveMul`, `TacticAttackCdMul` | 라운드 (sim 생성자가 다시 계산) | 기동 칸의 고정 배율. `EffectiveMoveSpeed`/`EffectiveAttackCooldown`에서 StatMod 뒤에 곱한다 |
| `TacticSkillCdMul` | 라운드 | 강행군 스킬 쿨 배율 |
| `TacticPhaseMoveMul`, `TacticPhaseAttackCdMul` | 라운드, 구간마다 갱신 | 초반 폭발 |
| `TacticMoveLockSeconds` | 라운드 | 공격·시전 후 정지 시간. 음수(−1) = "조정값 `Tuning.ActionMoveLockSeconds` 사용"(구현 2026-11-13 — sim 없이 움직이는 이동 테스트에서도 기본값이 맞도록) |
| `TacticBackpedalMul` | 라운드 | 뒷걸음질 속도. 음수(−1) = `Tuning.BackpedalSpeedMul` 사용 |
| `RetreatRemaining`, `RetreatUsed` | 라운드 | 보존 (§5) |
| `IsTacticLeader` | 경기 (조립) | 일점사 리더 (view도 읽음) |

- 배율이 모두 1이면 곱셈을 건너뛴다(지금 `ApplyStatMods`와 같은 방식). `TeamTactics.None`이면 기존 결과와 비트 단위로 같다.
- **처리 순서는 바뀌지 않는다.** 처리 순서는 지금처럼 `Stats.MoveSpeed`(기본값)로 정렬한다. 실험은 `Stats`를 직접 바꿔 강행군이 처리 순서를 섞었다 — 의도한 효과가 아니므로 따라가지 않는다(§12 재측정 대상).
- 공격 간격·이속 배율은 지금 StatMod처럼 **값을 정하는 순간에만** 읽는다(공격 후 쿨 설정, 매 틱 이동). 지난 값을 소급하지 않는다.

### 3.1 T1 강행군
- 라운드 시작(sim 생성자): 목표 이속 = **그 라운드 시작 때 살아 있는** 같은 팀 영웅의 `Stats.MoveSpeed` 최댓값.
- 영웅마다 `ratio = 목표 / Stats.MoveSpeed`(이속 0이면 1). ratio > 1이면 `TacticMoveMul = ratio`, `TacticSkillCdMul = ratio`.
- 스킬 쿨 배율은 쿨을 **설정하는 두 곳**에 곱한다: 시전(`SkillExecutor.Cast` — `Def.Cooldown × mul`)과 라운드 시작 초기 쿨(`ResetRoundSkillState` — `Def.Cooldown × ratio × mul`). 실험도 초기 쿨에 적용됐다.
- 실험과 다른 점: 실험은 경기 시작 때 전원(이후 죽은 영웅 포함) 기준이었다. 빠른 영웅이 1라운드에 쓰러지면 2라운드부터 팀이 느려진다 — 화면에서도 읽힌다.

### 3.2 T2 유격
- 대상 = 원거리 영웅(`Stats.ProjectileSpeed > 0` — 시뮬의 원거리 정의, 피격 경직과 같은 기준). 지금 데이터에서는 실험의 "전사·도적이 아닌 클래스"와 같은 영웅들이다.
- `TacticMoveLockSeconds = 0.4`, `TacticBackpedalMul = 0.9`, `TacticAttackCdMul = 1.1`.
- 근접 영웅은 아무 변화 없음(✅ Q9 — 원거리 1명 이하 조합에서는 효과가 거의 없다. UI가 알려 준다, §8.3).

### 3.3 T5 방진
- `TacticMoveMul = 0.85` (전원).
- 받는 피해 항(§4): 피해를 **적용하는 순간**, 맞는 영웅을 뺀 살아 있는 같은 팀 영웅 중 반경 300 안의 수 n.
  - n = 0 → +0.07 / n = 1 → −0.04 / n ≥ 2 → −0.12.
- 거리 비교는 제곱 거리. 후퇴 중인 아군도 센다(살아 있으면 셈 — 실험과 같음).

### 3.4 T8 일점사
- 리더 = 조립 때 정한 `TeamTactics.LeaderHeroId`의 영웅(§7.1). 경기 내내 바뀌지 않는다(후임 없음).
- **효과**: 공격자가 리더가 아니고, 리더가 살아 있고, 맞는 대상이 **그 순간 리더의 `CurrentTarget`**이면 주는 피해 +0.2. 기본 공격과 스킬 피해에 적용, DoT에는 적용하지 않는다(실험과 같음).
- **대가**: 리더가 받는 피해 +0.2 (리더가 살아 있는 동안 늘).
- 원거리 투사체는 **도착 순간**의 리더 표적으로 판정한다(피해 적용 순간 규칙, §4).

### 3.5 T11 초반 폭발
- 라운드 경과 시간(틱 시작 때, 이번 틱 증가 전의 `Elapsed`) 기준, 팀 전원:
  - [0, 15) 공격 간격 ×0.8, 이속 ×1.2
  - [15, 30) 공격 간격 ×1.15, 이속 ×0.9
  - 30초 이후 1, 1
- 매 라운드 다시 0초부터. 구간 경계는 틱 시작 때 판정한다(그 틱의 모든 영웅이 같은 구간).

### 3.6 T13 보존 → §5

### 3.7 T14 전력 투구
- **대가**: sim 생성자(라운드 시작)에서 살아 있는 팀 영웅마다 `CurrentHp = max(min(1, CurrentHp), CurrentHp − MaxHp × 0.1)` (HP가 이미 1 미만인 영웅을 1로 올리지 않음 — 구현 2026-11-13). 1라운드 포함, 매 라운드. 이 HP 감소로는 쓰러지지 않는다. 피해가 아니므로 이벤트·경직·반응 기록 없음.
- **효과**: 주는 피해 +0.15 (기본 공격·스킬·DoT).
- 라운드 사이에 전력 투구를 새로 고르면 다음 라운드 시작부터 대가를 낸다.

### 3.8 T16 결사 항전
- **효과**: 주는 피해 + 0.07 × min(4, 공격자 팀의 쓰러진 영웅 수). 쓰러진 수는 경기 전체 누적(HP 이월로 죽은 영웅은 다음 라운드에도 죽어 있다). 기본 공격·스킬·DoT.
- **대가**: 받는 피해 +0.08 (늘).

---

## 4. 피해 배율 — 한 곳에서 합산

`TeamTacticRules.DamageMul(attacker, target, kind, ctx)` → `max(0, 1 + 주는 항 + 받는 항)`.

| 항 | 쪽 | 값 | 기본 공격 | 스킬 피해 | DoT |
|---|---|---|---|---|---|
| 전력 투구 | 공격자 팀 | +0.15 | ✅ | ✅ | ✅ |
| 결사 항전 효과 | 공격자 팀 | +0.07 × 쓰러진 수(≤4) | ✅ | ✅ | ✅ |
| 일점사 효과 | 공격자 팀 | +0.2 (조건 §3.4) | ✅ | ✅ | ❌ |
| 결사 항전 대가 | 대상 팀 | +0.08 | ✅ | ✅ | ✅ |
| 일점사 대가 | 대상 = 리더 | +0.2 | ✅ | ✅ | ✅ |
| 방진 | 대상 팀 | +0.07 / −0.04 / −0.12 | ✅ | ✅ | ✅ |

- **덧셈 합산**이다(실험과 같은 방식: 같은 피해량에 각 항을 더해 적용). 곱하지 않는다.
- **적용 위치 (3곳)**: 피해 굴림 **뒤**, `ApplyDamage` **앞**. 굴림(회피·치명·편차)은 손대지 않으므로 난수 소비 순서가 그대로다.
  1. `CombatSimulation.ApplyHit` (근접 즉시 + 투사체 도착)
  2. `SkillExecutor` 스킬 피해 부분
  3. `SkillExecutor` DoT 틱
- 배율을 곱한 값을 `AttackResult.Damage`에 다시 넣어 넘긴다 → 관찰자(`OnAttackResolved`, `OnSkillHit`)와 피해 숫자 표시는 **최종 피해**를 본다.
- 실험과 다른 점: 실험은 보호막을 거친 뒤의 HP 손실에 사후 적용했다. 여기서는 보호막 앞 피해에 곱한다(보호막도 같은 비율로 깎인다). 차이는 작고 §12에서 확인한다.
- 치유·보호막 부여에는 적용하지 않는다.

---

## 5. T13 보존 — 후퇴

### 5.1 규칙
- **시작**: 영웅 처리 순서에서 그 영웅의 차례 시작(`TickTimers` 뒤, 살아 있음 확인 뒤)에 `!RetreatUsed && RetreatRemaining <= 0 && CurrentHp <= MaxHp × 0.4` **이고 동시 후퇴 상한 안**이면 `RetreatRemaining = 6`, `RetreatUsed = true`.
- **동시 후퇴 상한** (사용자 결정 2026-11-13): 같은 팀에서 **지금 후퇴 중인 수 + 1 ≤ 살아 있는 팀원 수 − K**일 때만 시작한다. 그래서 적이 노릴 수 있는 영웅이 늘 K명 이상 남는다(모두 후퇴해 공격자가 멈추는 일이 없다). K = `Tactic_Preserve_MinEngaged`(§2.3).
  - 상한에 걸리면 **기회를 잃지 않는다**(`RetreatUsed` 그대로 false). 동료가 복귀해 자리가 나면 다음 차례에 다시 확인한다.
  - 살아 있는 수가 K 이하면 그 팀은 후퇴하지 않는다(막판엔 싸운다).
  - K는 §12에서 1과 2를 비교 측정해 정한다. 그 전 기본값 = 1(`TODO`).
- **후퇴 중(그 영웅의 차례)**: 표적 결정·스킬·기본 공격을 모두 건너뛴다. 이동은 역할 이동 대신 "가장 가까운 살아 있는 적에게서 정반대로 `EffectiveMoveSpeed`만큼". 남은 동작 정지(공격·시전 직후) 또는 피격 경직 중에는 움직이지 않는다(평소 이동과 같은 기준선 규칙 — 실험은 무시했다). 맵 경계 적용.
- **끝**: 후퇴 차례의 **끝**에 `RetreatRemaining -= dt`, 0 미만이 되면 복귀. 또는 아군 치유로 `CurrentHp >= MaxHp × 0.7`이면 복귀(실험과 같은 규칙, 회복 없는 보존에서는 힐러가 있을 때만 일어난다). 어느 쪽이든 **다음 차례부터** 평소대로.
- **사망**: 후퇴 중 쓰러지면 `RetreatRemaining = 0`(`ClearStatusesOnDeath`, 시체에 후퇴 표시가 남지 않게).
- **복귀 후**: 다음 차례부터 평소대로. 같은 라운드에 다시 후퇴하지 않는다.
- **라운드 수명**: `ResetRoundAiState`가 `RetreatRemaining = 0`, `RetreatUsed = false`로 되돌린다. 라운드 끝에 후퇴 중이었어도 남은 HP는 판정에 그대로 들어간다.

### 5.2 적 표적에서 제외
`HeroCombatant.IsTargetable => IsAlive && RetreatRemaining <= 0f`. **적 쪽에서 고르는 모든 곳**이 `IsAlive` 대신 이것을 쓴다.

| 위치 | 바뀌는 판정 |
|---|---|
| `CombatSimulation.NearestEnemy`, `SelectEnemyByHp` | 후보에서 제외 |
| `CombatSimulation.Tick` 결정 단계 | 확정 표적(`CurrentTarget`)이 표적 불가면 "죽은 표적"처럼 다시 고른다. `engaged`도 같은 판정 |
| `HeroRoleEvaluator` (Protector의 공격자, Assistant의 아군 표적, Avenger의 처치자, HighestThreat 등 적 후보) | 표적 불가인 적은 고르지 않는다. 반응 고정 표적(`ReactionLockedTarget`)이 후퇴 중이면 **풀지 않고 건너뛴다** — 복귀하면 다시 유효 |
| 도발 | 도발한 영웅이 후퇴 중이면 `IsTaunted` = false (도발 효과가 멈춤) |
| `SkillTargeting` 적 쪽 단일 표적 | 후보에서 제외 |
| 아군 쪽 고르기(치유·보호막) | **바뀌지 않음** — 아군은 후퇴한 영웅을 치료할 수 있다 |
| 일부러 `IsAlive` 유지 | `SkillTargeting.CountEnemiesInRadius`(범위 시전 조건 — 범위 피해는 후퇴자도 맞음), `SkillExecutor.CollectTargets`(범위 대상 수집), `HeroAi` HoldLine 가로막기(표적이 아니라 위치 잡기) |

- 이미 날아가는 투사체는 그대로 맞는다(발사 때 정해진 표적). 범위 피해도 맞는다(설계 §6.9).
- 실험과 다른 점: 실험은 틱이 끝난 뒤 표적을 바꿨기 때문에, 다음 틱에 다시 그 영웅을 고를 수 있었다(새는 구멍). 실제 구현은 완전히 제외한다 → 보존이 조금 강해질 수 있다(§12).

---

## 6. 자세 제거와 교전 거리 고정 (✅ Q15)

- `CombatStance` enum, `TeamStanceEvaluator`(파일+`.meta`), `MatchAssembler.ParseStance`, 자세 드롭다운, `DeckPresetData.TeamStance`, `EnemyPresetData.EnemyStance`, 자세 CSV 행을 없앤다.
- 교전 거리 배율(사거리 × 배율 = 멈춰 서는 거리)은 `CombatTuning.EngageHoldMul`(0.85)로 **양 팀 공통 상수**가 된다. 측정 기준값이라 확정 수치가 그대로 유효하다.
- `CombatSimulation`의 팀별 배율 생성자 인자(`team0HoldMul`, `team1HoldMul`)와 `ICombatContext.HoldMulOf`는 **그대로 둔다** — 기존 골든 테스트(0.8/0.9)와 이동 테스트가 쓰는 시험용 입구다. 게임 경로(`MatchController`)는 두 값에 모두 `Tuning.EngageHoldMul`을 넘긴다.
- 실험 파일: `TeamStanceEvaluator.ResolveHoldMul(data, Balanced)` 호출을 `CombatTuning.Resolve(data).EngageHoldMul`로 바꾼다. `StanceImpactExperiment`는 자세 비교라 의미가 없어져 **삭제**한다. `SideBiasExperiment`의 자세 반복은 단일 배율로 줄인다.

---

## 7. 조립과 라운드 사이 적용

### 7.1 조립 (`MatchAssembler.Build`)
- 시그니처: `CombatStance playerStance` 인자를 지우고 덱 프리셋의 전술 문자열 두 개를 받는다(`MatchLauncher`가 `draft.MoveTactic`, `draft.OpTactic`을 넘김). 컬렉션 경로(`Build(data, heroes, seed, cfg)`)는 기본 전술(§10).
- `ParseTactics(move, op)`: enum 이름 → 값. 빈 값 = 기본 전술(조용히 — 플레이어 초안만; 적 프리셋의 빈 칸은 §2.4대로 Warn), 모르는 이름·숫자·쉼표 조합(플래그 파싱 방지) 또는 `None` = 기본 전술 + Warn.
- **리더**: 팀 목록의 첫 번째 영웅의 `HeroId`.
  - 플레이어 = 라인업 순서에서 실제로 조립된 첫 영웅(삭제된 영웅·중복은 건너뛴 뒤).
  - 적 = 프리셋 슬롯 순서에서 첫 번째로 비어 있지 않은 슬롯.
  - 일점사가 아닌 팀도 리더 ID는 채운다(라운드 사이에 일점사로 바꿀 수 있다). `IsTacticLeader`는 일점사 팀의 리더에만 켠다.
- 결과: `MatchSetup.Team0Tactics`, `Team1Tactics`, `TacticTuning = TeamTacticTuning.Resolve(data)`.

### 7.2 라운드 사이 (`MatchAssembler.ApplyTactics`)
- 지금처럼 영웅별 역할·작전 슬롯을 다시 해석한 뒤, `setup.Team0Tactics`를 초안의 두 칸으로 바꾼다(리더 ID는 유지). `IsTacticLeader`를 다시 계산한다.
- 적 팀 전술은 바뀌지 않는다(v1 적은 고정 프리셋).
- 다음 라운드의 `CombatSimulation` 생성자가 새 전술로 라운드 배율을 계산한다 — 라운드 안에서는 바뀌지 않는다.

### 7.3 라운드 시작 순서 (sim 생성자)
1. 기존: `ResetRoundAiState` → `ResetRoundSkillState` (보존 상태도 여기서 초기화).
2. 팀별 라운드 배율 계산: 기동 칸(§3.1~§3.3) → 초반 폭발 첫 구간(§3.5).
3. 강행군 스킬 쿨: 2의 `TacticSkillCdMul`을 초기 쿨에 곱한다(`ResetRoundSkillState`에 배율 인자 추가 또는 2 뒤에 다시 곱함 — 구현 선택, 결과 같음).
4. 전력 투구 HP 지불(§3.7).
5. 일점사 리더 확인: 리더가 죽어 있으면 그 팀은 이 라운드 일점사 효과·대가 없음.

난수를 쓰지 않으므로 순서는 결정성에 영향이 없지만, 3은 반드시 2 뒤여야 한다.

---

## 8. 편성 화면 (✅ Q5)

### 8.1 위치와 모드
- 아래 바(`formation-bar`)의 "팀 자세" 드롭다운과 비활성 "지침" 자리 3개를 지우고, 그 자리에 **드롭다운 2개 + 설명 영역**을 둔다.
- 세 모드(덱 편집 / 전투 준비 / 라운드 사이 30초) 모두 바꿀 수 있다. 저장 위치는 지금 자세와 같다: 덱 편집 = 프리셋 저장, 전투 준비 = 전투 초안, 30초 창 = `MatchController.ApplyPlayerTactics`(바꿀 때마다 즉시 적용).
- 별도 "팀 전술 프리셋"은 없다. 덱 프리셋 탭이 그 역할을 한다.

### 8.2 목업 (아래 바, 가로 한 줄)

```
┌────────────────────────────────────────────────────────────────────────────────────────┐
│ [기동 ▼ 강행군 ] [운영 ▼ 일점사 ]  강행군: 가장 빠른 영웅의 속도로 이동 / 대가: 스킬 쿨 증가  (상태)  [저장 »] │
│                                    일점사: 리더 표적 함께 때리면 +20% / 대가: 리더 받는 피해 +20%            │
└────────────────────────────────────────────────────────────────────────────────────────┘
```
- 드롭다운 라벨: `기동`, `운영`(✅ Q-B).
- 설명 영역(`tactic-desc`): 두 줄, 각 줄 = "이름: 효과 / 대가: 대가"(§2.2 문구). 선택이 바뀌면 바로 갱신. 좁은 화면에서는 말줄임(모바일 첫 대응은 Play Mode에서 확인 — TODO).
- 드롭다운 항목 순서 = §2.2 Id 순.
- **모양** (Play Mode 피드백 2026-11-16): `기동`·`운영` 글자와 드롭다운 값의 **세로 가운데를 맞춘다**. 펼쳐지는 목록(`.unity-base-dropdown`)은 Unity 기본 흰 목록 대신 게임 스타일로 — 어두운 잉크 바탕, 밝은 글자, 선택 항목 체크·호버는 금색 강조, 한글 폰트. **패널 테마(TSS)에서 바꾸므로 이 패널을 쓰는 모든 드롭다운(역할·작전 슬롯·정렬 등)이 함께 바뀐다**(사용자 확인 2026-11-16). 펼친 목록은 화면 문서(`UIDocument` 루트) 바깥 패널 최상위에 붙어 `Components.uss`가 닿지 않으므로(Play Mode 확인 2026-11-16), 목록 규칙은 전용 `UI/Theme/DropdownPopup.uss`에 두고 패널 테마 `Assets/UI Toolkit/UnityThemes/UnityDefaultRuntimeTheme.tss`에서 `@import`한다(사용자 결정 A). 색은 `Theme.uss` 변수를 같이 import해 쓴다. 목록은 닫힌 콤보 박스와 **같은 바탕·테두리·글자 크기**로, 콤보 박스에 붙어 보이게 한다.

### 8.3 조합에 맞지 않는 전술 표시 (✅ Q9)
- 라인업의 원거리 영웅이 1명 이하면 `유격` 항목 이름 뒤에 ` (효과 적음)`을 붙인다. 고를 수는 있다.
- 원거리 판정 = 클래스 데이터의 투사체 속도 > 0(§3.2와 같은 기준). 라인업이 바뀌면 다시 계산한다.
- **30초 창** (2026-11-13): **살아 있는 원거리 영웅만** 센다 — 쓰러진 영웅은 다음 라운드에 싸우지 않으므로 유격이 걸리지 않는다. 덱 편집·전투 준비는 전원 생존이라 라인업 전체를 센다.
- 표 데이터가 없거나 효과·대가 칸이 비면 설명 줄은 이름만 보인다(확정 2026-11-13).

### 8.4 리더 표시 (Q13 임시 규칙)
- ~~운영 = 일점사일 때만~~ → **전술과 관계없이 항상** 라인업의 첫 번째 영웅 이름표(`name-layer`)에 리더 칩을 붙인다(2026-11-16 — 리더는 덱 리더로 이어질 개념이라 전술을 바꿔도 사라지지 않는다, Q13).
- 칩 모양 = **금색 왕관 아이콘만**(글자 없음 — 전투 중 HP 바 옆 왕관과 같은 기호로 통일, 2026-11-16. 바탕 상자 없이 아이콘만) (v1 placeholder 아이콘 — §9.1).
- 첫 영웅이 빠지거나 순서가 바뀌면 다음 첫 영웅으로 옮겨진다(초안 순서 그대로).
- 세 모드 모두 이름표에 칩을 단다. **30초 창 이름표**: 30초 창에서도 **아군 생존 영웅**의 이름표를 표시한다. 위치는 **HP 바 위**(다른 모드와 같은 "머리 위" 자리로 통일, 사용자 2026-11-16). 겹침 방지는 월드 높이 추정이 아니라 **화면 픽셀 기준**으로 한다: HP 바 기준점(머리 위 HP 바 높이)을 화면에 투영한 뒤, HP 바의 화면상 위 가장자리보다 일정 간격(`TODO` 8px) 위에 이름표의 **아래 가장자리**를 맞춘다 → 카메라 거리와 상관없이 HP 바 글자·막대가 가려지지 않는다(2026-11-13의 2.45m 고정 높이는 겹쳤다 — Play Mode 피드백). HP 바를 화면에 투영할 수 없으면(뷰·HP 바가 없을 때) 덱 편집과 같은 높이로 대신 둔다(✅ G3, 2026-11-16). 적 영웅은 이름표 없이 HP 바만(Q6 비공개 방향). 쓰러진 영웅은 토큰이 없으므로 이름표도 없다 → 쓰러진 리더는 칩도 없다(리더가 쓰러지면 HP 바가 사라지는 것으로 읽힌다).

### 8.5 코드
- `FormationDraft`: `MoveTactic`, `OpTactic` 읽기, `SetMoveTactic(string)`, `SetOpTactic(string)` — 빈 값 거부, 바뀌면 dirty. `Load`가 빈 값을 기본 전술로 채운다(dirty 아님).
- `FormationScreen`: `_moveTactic`, `_opTactic` 드롭다운, `_tacticDesc` 라벨. 선택지는 `TeamInstructionData`의 `Category == "Move"/"Op"` 행에서 만든다(없으면 enum 이름, `None` 제외). 콜백 등록·해제는 지금 자세 드롭다운과 같은 짝(`RegisterCallback` 헬퍼 — 화면 수명과 같이 해제)을 따른다. 모든 변경은 `OnDraftChanged()`로 모인다.
- UXML 주석에 하이픈 두 개를 쓰지 않는다. USS에 지원 안 되는 선택자를 쓰지 않는다(CLAUDE.md).

---

## 9. 전투 화면 효과 표시 (✅ Q6)

상대 전술 **이름은 어디에도 보이지 않는다**. 효과가 발동할 때만 보인다. 양 팀 모두 같은 표시를 쓴다(내 팀 표시도 내 전술이 작동하는지 확인하는 단서다).

| 전술 | 표시 | 언제 |
|---|---|---|
| 일점사 | 리더의 현재 표적 **HP 바 위에 큰 ▼ 마커**(**노리는 쪽 = 리더 팀의 색**, 위아래로 살짝 흔들림 — 2026-11-16 개정, 이전 placeholder 고리는 안 보였다) | 리더가 살아 있고, 리더의 `CurrentTarget`이 **살아 있고 표적 가능(`IsTargetable`)**인 동안. 표적이 바뀌면 따라감. 죽은·후퇴 중인 대상에는 붙이지 않음. 리더 자신이 후퇴 중이어도 리더의 마지막 표적에 표식 유지 — 시뮬도 그 표적에 +20%를 계속 준다(2026-11-13) |
| 보존 | 후퇴 중인 영웅 **HP 바 위에 ◀◀ 후퇴 아이콘(이미지, 팀마다 방향 반대)**(2026-11-16 개정 — 글자 배지 대신, §9.1) + 모델 **어둡게**(투명 머티리얼이 없어 반투명 대신 어두운 색) | `RetreatRemaining > 0`인 동안 |
| 결사 항전 | **발밑 팀 원이 불붙은 색으로 바뀌고 맥동**(2026-11-16 개정 — 원래 팀 색 대신 주황→붉은색; 쓰러진 수 1~4에 따라 색이 진해지고 맥동이 빨라짐). 폭발 = 그 원이 **한 번 크게 번쩍이며 커졌다 돌아옴** | 오라 = **지금 운영이 결사 항전**이고 쓰러진 수 ≥ 1(30초 창에서 다른 전술로 바꾸면 다음 라운드에 꺼짐, 매 프레임 현재 값).  폭발 = **라운드 진행 중 쓰러진 수가 늘어난 프레임에만**. 표시를 처음 그릴 때(새 라운드 시작, 뷰 생성)는 이미 쓰러진 수로 오라만 켜고 폭발은 생략 |
| 강행군·유격·방진·초반 폭발·전력 투구 | 별도 표시 없음 | 움직임(속도·뭉침·뒷걸음질)과 HP 바(전력 투구 지불)로 드러난다 |

- 구현: `StatusVfxView`와 같은 **상태 읽기 방식**. `HeroView.LateUpdate`가 자기 영웅의 읽기 전용 상태(`RetreatRemaining`, 리더 여부, 팀의 쓰러진 수)를 읽어 `TacticVfxView.Reconcile`에 넘긴다. 관찰자 이벤트로 켜고 끄지 않는다(두 경로가 어긋나지 않게). 시뮬 상태를 절대 바꾸지 않는다.
- 일점사 표식은 표적 쪽 영웅에 그린다: 각 `HeroView`는 "어느 적 팀의 일점사 리더가 지금 나를 노리는가"를 리더 참조로 판정한다(조립 때 `MatchSetup`에서 각 팀 리더 참조를 받아 둠).
- ~~VFX는 기존 `PlaceholderVfxPool` 고리~~ (2026-11-13안, Play Mode에서 안 보여 폐기). **2026-11-16 개정**은 §9.1.
- 라운드 시작 때 모든 표시는 상태에서 다시 계산되므로 별도 초기화가 필요 없다.
- **표시 구간** (2026-11-13): 전술 표시는 **라운드 진행 중(`MatchState.RoundInProgress`)에만** 켠다. 30초 창·라운드 종료·결과 화면에서는 모두 끈다 — 라운드가 끝나도 `CurrentTarget` 등은 다음 라운드 생성자까지 남아 있어서, 그대로 두면 지난 라운드 표적에 표식이 30초 동안 떠 있게 된다. 다시 켤 때는 "처음 그리기" 규칙(결사 폭발 생략)을 따른다.
- **전술 값은 매 프레임 현재 값을 읽는다** (2026-11-13): 각 팀의 전술·리더는 `MatchSetup.Team0Tactics`/`Team1Tactics`(30초 창의 `ApplyTactics`가 바꾸는 바로 그 값)와 리더 참조에서 읽는다. 뷰가 경기 시작 값을 복사해 두지 않는다 → 30초 창에서 일점사로 바꾸면 다음 라운드부터 표식이 나온다.
- **v1 확정 세부** (2026-11-13, 리뷰 후 사용자 확인): (a) 한 프레임에 여러 명이 쓰러져도 남은 아군마다 결사 폭발은 1번. (b) 쓰러진 영웅 자신에게는 오라가 없다(살아 있는 아군만). (c) 시계(`MatchController`)가 없는 환경(테스트·디버그)에서는 전술 표시를 끈다. (d) 모델이 없어 대체 캡슐로 보일 때도 후퇴 중이면 어둡게. (e) ~~리더 칩 = 금색 "리더" 글자~~ → ~~왕관 아이콘 + "리더"~~ → 왕관 아이콘만(§8.4, 2026-11-16).

### 9.1 표시 방식 (2026-11-16 개정, Play Mode 피드백)
| 표시 | 어디에 | 만드는 방법 |
|---|---|---|
| 일점사 ▼ 마커 | 표적의 HP 바 **위** | HP 바(월드 공간 uGUI 캔버스)에 **런타임에 코드로** 자식 요소를 붙인다 — 프리팹 수정 없음. 글자 마커 "▼"(TMP, 크게, 리더 팀 색), 위아래 흔들림(시각 전용, 실시간 기준) |
| 보존 ◀◀ 아이콘 | 후퇴 영웅의 HP 바 **위** | 같은 방식(HP 바 캔버스 자식 `Image`). 이미지 = 겹친 왼쪽 화살표 두 개(흰 채움 + 어두운 테두리, 배경 상자 없음). **방향 = 그 팀의 시작 쪽**: 팀 0(월드 −X 쪽에서 시작)은 그대로 ◀◀, 팀 1은 좌우 반전 ▶▶(가로 크기 −1) — 사용자 2026-11-16. ▼ 마커와 동시에 뜨는 일은 없다(후퇴 중인 영웅은 표적에서 빠지므로, §5.2) |
| 결사 항전 원 | 발밑 **팀 원**(`_teamRing`) | 기존 팀 원의 색을 머티리얼 속성 블록으로 바꾸고 크기·밝기를 맥동. 꺼지면 원래 팀 색으로 복귀. 폭발 = 원이 짧게(`TODO` 0.35초) 밝게·크게(`TODO` ×1.5) 번쩍 |
| 리더 왕관 (전투 중) | **양 팀** 리더의 HP 바 **왼쪽** | 같은 방식(HP 바 캔버스 자식). 라운드 진행 중에만(다른 표시와 같은 표시 구간). 리더가 쓰러지면 HP 바와 함께 사라진다. 리더가 누구인지만 보여 주고 전술 이름은 드러내지 않으므로 Q6과 맞다 |
| 리더 왕관 (편성 화면) | 첫 영웅 이름표 칩 | 칩 = 왕관 아이콘만, 글자 없음 (§8.4) |

- **왕관 아이콘**: 프로젝트에 맞는 아이콘이 없어 **임시 PNG를 코드로 생성**해 `Assets/_Project/UI/Sprites/Common/icon_crown.png`(금색 단순 실루엣, 64px, 투명 배경)로 넣는다(사용자 2026-11-16). 아트가 생기면 같은 이름으로 교체. 글꼴 기호(♛)는 한글 폰트에 없을 가능성이 커서 쓰지 않는다. "▼"와 "후퇴"는 한글 폰트(동적 SDF)로 그린다 — 글리프가 없으면 질문으로 돌려준다.
- **후퇴 아이콘**: 같은 방식으로 임시 PNG `Assets/_Project/UI/Sprites/Common/icon_retreat.png`(◀◀, 64px, 투명 배경)를 코드로 생성해 넣는다. 아트가 생기면 같은 이름으로 교체.
- **아이콘 연결** (✅ G1, 2026-11-16): 전투 화면(uGUI)의 왕관·후퇴 아이콘은 `MatchLauncher`의 스프라이트 칸(`_leaderCrownSprite`, `_retreatSprite`)으로 받는다 — 사용자가 PNG를 Sprite (2D and UI)로 임포트하고 칸에 드래그. 칸이 비어 있으면 그 아이콘은 표시하지 않고 경고를 1회 남긴다. 편성 화면 칩은 USS가 같은 PNG를 직접 읽는다.
- **폰트** (✅ G4): "▼"는 떠다니는 숫자와 같은 한글 동적 폰트로 그린다. 폰트가 없으면 경고 후 기본 폰트(글자가 깨질 수 있음). Play Mode에서 깨지면 질문으로 돌린다.
- **시간 기준** (✅ G5): ▼ 흔들림·결사 원 맥동·번쩍임은 모두 실제 시간 기준(배속과 무관한 시각 효과, 시뮬에 영향 없음).
- **수치** (G2): 마커 크기·위치, 맥동 속도·밝기, 흔들림 폭은 코드 상수(`TODO` 잠정) — Play Mode에서 맞춘다.
- 전투 중 이름표는 여전히 없다(머리 위 = HP 바 + 마커 자리). 30초 창에서는 마커가 모두 꺼지므로 이름표와 겹치지 않는다(§8.4).
- 세 표시 모두 읽기 전용(시뮬 상태를 바꾸지 않음), 매 프레임 할당 없음, 라운드 진행 중에만 — §9 기존 규칙 그대로.

---

## 10. 저장 데이터 이전과 기본 전술

- `DeckPresetData`: `TeamStance` 필드 삭제, `MoveTactic`, `OpTactic` 추가(필드 초기값 = 기본 전술 이름).
- 옛 세이브: `JsonUtility`는 모르는 `TeamStance`를 무시하고, 없는 새 필드는 초기값을 쓴다. `FormationDraft.Load`와 `MatchAssembler.ParseTactics`가 빈 값·잘못된 값을 기본 전술로 한 번 더 막는다. **세이브 버전 올림 없음.**
- 옛 자세 값은 새 전술로 옮기지 않는다(대응 관계가 없다).
- **기본 전술**(새 프리셋, 옛 세이브, 컬렉션 경로, 잘못된 값): `ForcedMarch` + `FocusFire` (✅ Q-A).

---

## 11. 테스트 계획 (EditMode)

### 11.1 신규
- `TeamTacticRulesTests` — §4 표 그대로: 항별 값, 덧셈 합산, DoT에서 일점사 제외, 방진 n=0/1/2/3, 결사 상한 4, 리더가 죽으면 일점사 효과·대가 없음, 리더 자신의 공격은 효과 없음, 투사체 도착 순간의 리더 표적으로 판정.
- `TeamTacticSimTests`
  - 강행군: 라운드 시작 때 살아 있는 최고 이속으로 맞춰짐, 스킬 쿨(시전·초기) × ratio, **처리 순서 그대로**.
  - 유격: 원거리만 정지 0.4초·뒷걸음질 0.9·간격 ×1.1, 근접 변화 없음.
  - 초반 폭발: 14.9초 / 15초 / 29.9초 / 30초 경계의 배율, 다음 라운드 0초부터.
  - 전력 투구: 매 라운드 시작 HP 10% 지불, 최소 1, 죽은 영웅 무시, 이벤트 없음.
  - 보존: 40%에서 시작, 라운드당 1회, 동시 후퇴 상한(K=1·2 — 걸리면 기회 유지, 자리 나면 시작, 살아 있는 수 ≤ K면 없음), 6초 뒤 복귀, 치유로 70%면 일찍 복귀, 후퇴 중 공격·스킬 0회, 적의 `NearestEnemy`/`SelectEnemy`/반응/스킬 표적에서 제외, 반응 고정 표적은 복귀 후 다시 유효, 도발 멈춤, 날아가던 투사체·범위 피해는 맞음, 아군 치유는 가능, 라운드 시작 때 초기화.
- 결정성: 전술이 있는 같은 시드 두 번 = 같은 결과. `TeamTactics.None` = 기존 골든과 비트 단위로 같음(`MeleeGoldenTests`, `SkillGoldenTests` 수정 없이 통과).
- 조립: 초안 → `Team0Tactics`, 리더 = 첫 조립 영웅(삭제·중복 건너뛴 뒤), 적 프리셋 열, 빈 값/모르는 이름/`None` → 기본 + Warn. `ApplyTactics`가 `Team0Tactics`를 바꾸고 `Team1Tactics`는 그대로.
- 저장: 옛 JSON(`TeamStance`만 있음) → 기본 전술로 읽힘. 새 필드 왕복.
- `FormationDraft`: 설정·dirty·Load 기본값.
- import: `TeamInstructionTable` 새 열, `EnemyPresetTable` 새 열(마지막 두 열).

### 11.2 기존 테스트 정리
자세를 쓰는 테스트를 전술로 바꾸거나 지운다: `AiEnumsTests`(자세 파싱), `BehaviorEvaluatorTests`(자세 배율 해석 — 삭제, "배율은 표적 고르기에 영향 없음"은 숫자 배율로 유지), `HeroAiMovementTests`(숫자 배율이라 유지, 이름만 정리), `DeckPresetServiceTests`, `FormationDraftTests`, `MatchAssemblerLineupTests`, `MatchTacticEditTests`, `HeroVisualWiringTests`, `MatchControllerSettlementTests`, `MatchStatsCollectorTests`. `UxmlTemplateTests`가 `Formation.uxml`을 계속 검사한다.

---

## 12. 실제 코드로 다시 재기 (Explicit, CI 아님)

- `TeamTacticVerifyExperiment`(신규, Explicit): `TeamComboExperiment`의 대전 4종 × 15조합 행렬을 **실제 sim 전술**로 다시 돈다(틱 사이 흉내 없음). 판정 = 같은 A1(내 조합 기준)·A2(레버 단위)·미러 A3(반복 제거 후).
- 칸 수: 15 × 15 × 4 = 900칸, 300판/칸, 칸당 약 3.5초 → **약 53분**(실행 전에 다시 셈).
- 비교 기준: 5회차(`team-combo-pass5.md`, 원거리 미러 A3 평균 20%p, 근접 16%p, A2 ✅, A1 미달 3건).
- 실험과 다른 점(결과가 움직일 수 있는 곳): 처리 순서 유지(§3.0), 강행군 기준 = 살아 있는 영웅(§3.1), 보호막 앞 피해에 곱함(§4), 보존 표적 제외 완전(§5.2), 후퇴 중 동작 정지·경직 적용(§5.1).
- ~~지켜볼 것: 살아 있는 적이 모두 후퇴 중이면 공격자가 멈춤~~ → 동시 후퇴 상한(§5.1)으로 막음.
- **보존 상한 K 비교**: K = 1과 K = 2를 따로 돌린다. 보존이 들어간 조합(3)이 한쪽이라도 있는 칸만 다시 돌리면 되므로 추가분 = (15×15 − 12×12) × 4 = 324칸(약 19분). 기준: A1·A2·미러 A3 + 보존 평균 승률. 실행 전 칸 수를 다시 센다.
- 크게 벗어나면(A2 실패 또는 미러 A3 평균 ±5%p 넘게 이동) 수치 재조정을 별도 단계로 사용자와 정한다.

---

## 13. 기존 문서 정정 (✅ 2026-11-13 반영)

| 문서 | 정정 |
|---|---|
| `docs/design/02-systems/combat.md` §7.2·§7.4 | 맨 위에 대체/폐기 안내(본문은 이력으로 유지) |
| `docs/specs/combat-ai.md` 개요, §4.2, §4.3, §6.3, §10 | 자세 → 팀 전술 2칸 참조 + 교전 거리 상수 0.85. 적 프리셋 `EnemyStance` → 전술 두 열. §6.3은 대체 안내 + 이력 |
| `docs/specs/meta-ui.md` (덱 프리셋 DTO, 편성 바, §8.6~§8.8) | 자세 드롭다운 → 2칸 + 설명, `ParseStance` → `Build(…, move, op)`, `ApplyTactics`가 `Team0Tactics` 교체 |
| `docs/specs/enemy-preset.md`, `match-flow.md` | 해당 내용 없음(UE 시절 `TeamInstructionPresetId` 예약 필드만) — 정정 불필요 |
| `docs/specs/combat.md` (UE 시절 spec) | 손대지 않음 |
| `docs/design/02-systems/team-tactics.md` 구현 상태 | 명세 = 이 문서 |

---

## 14. Spec Writing Checklist

### 14.1 라이프사이클
```
[덱 편집/전투 준비]  DeckPresetData.MoveTactic/OpTactic (세이브 / 전투 초안)
        │ 전투 시작 (MatchLauncher.StartBattle)
        ▼
[조립] MatchAssembler.Build → MatchSetup.Team0Tactics/Team1Tactics(+리더 ID) + TacticTuning   ← 경기 수명
        │
        ▼ 라운드 r 시작 (MatchController.StartRound)
[sim 생성자] 라운드 배율 계산 · 전력 투구 지불 · 보존 초기화                                     ← 라운드 수명
        │ 틱 루프: 폭발 구간 · 보존 시작/끝 · 피해 배율 · 표적 제외
        ▼ 라운드 끝 → TacticEdit 30초
[ApplyPlayerTactics] → MatchAssembler.ApplyTactics → Team0Tactics 교체 (Team1 그대로)
        │ 다음 라운드 → 위 sim 생성자부터 반복
        ▼ 경기 끝
MatchSetup 폐기 (씬 이동). 세이브에는 덱 편집에서 저장한 값만 남는다(전투 중 변경은 저장하지 않음 — 지금 자세와 같음).
```
씬 경계: 전술은 `MatchLauncher`가 같은 씬(Match) 안에서 초안을 넘겨 조립한다. 새 씬 간 통신 없음.

### 14.2 이벤트 인벤토리
- **새 C# 이벤트·관찰자 메서드 없음.** 전술 효과는 시뮬 상태(필드)로만 드러나고, 화면은 `HeroView.LateUpdate`에서 상태를 읽는다(§9).
- 기존 관찰자 호출은 그대로이며, `Damage` 값만 최종 피해가 된다(§4). 피해 적용 3곳 모두 같은 함수(`DamageMul`)를 거친다 — 빠지는 경로가 없어야 한다(테스트로 3곳 확인).
- 전력 투구 HP 지불은 피해가 아니므로 `OnDamageTaken`·경직·`LastAttackedBy`를 건드리지 않는다.
- 편성 화면 드롭다운 콜백 2개: 등록 = 화면 생성 때 `RegisterCallback` 헬퍼, 해제 = 같은 헬퍼의 일괄 해제(기존 자세 콜백과 같은 짝). 모든 경로가 `OnDraftChanged()`로 모인다.

### 14.3 통신 패턴
| 무엇 | 누가 → 누구 | 방법 |
|---|---|---|
| 전술 선택 | 편성 화면 → `FormationDraft` → 세이브 / 전투 초안 | 직접 호출 (기존) |
| 초안 전술 | `MatchLauncher` → `MatchAssembler.Build` | 인자 |
| 해석된 전술·수치 | `MatchSetup` → `MatchController` → 라운드마다 `CombatSimulation` | 생성자 인자 (데이터 조회 없음, I5 규칙) |
| 30초 창 변경 | 편성 화면 → `MatchController.ApplyPlayerTactics` → `ApplyTactics` | 직접 호출 (기존) |
| 효과 표시 | `HeroCombatant` 상태 → `HeroView`/`TacticVfxView` | 매 프레임 읽기 (읽기 전용) |

### 14.4 Mental Simulation
1. 플레이어가 덱 편집에서 원거리 3 + 탱커 + 힐러 덱을 열고 `기동 = 유격`, `운영 = 보존`을 고른다 → 설명 두 줄이 바뀐다 → 저장 → 세이브에 `Skirmish`/`Preserve`.
2. 로비 → 전투 준비 → 같은 덱이 초안으로 열린다(전술 그대로) → 전투 시작 → `Build`가 `Team0Tactics = {Skirmish, Preserve, 리더 = 탱커}`, 적 프리셋 1의 열 → `Team1Tactics`.
3. 1라운드 sim 생성자: 원거리 3명 `TacticAttackCdMul 1.1`, 정지 0.4, 뒷걸음질 0.9. 적이 전력 투구면 적 전원 HP 10% 감소 → HP 바가 시작부터 조금 빠져 있다.
4. 24초쯤 궁수 HP 38% → 그 궁수 차례 시작에 후퇴 6초 → 아이콘이 뜨고 뒤로 빠진다 → 궁수를 노리던 적 전사는 다음 결정에서 가장 가까운 다른 영웅으로 바꾼다 → 범위 화염구에는 맞는다 → 30초에 복귀.
5. 1라운드 끝(시간 종료) → 30초 창 → 플레이어가 적이 뭉쳐 다니는 것을 보고(방진으로 추론) `운영 = 결사 항전`으로 바꾼다 → `ApplyPlayerTactics` → `Team0Tactics.Op = LastStand`.
6. 2라운드 sim 생성자: 보존 상태 초기화, 결사 대가 +8%가 늘 붙는다 → 아군 1명이 쓰러지면 남은 아군에 붉은 폭발 + 오라 1단계 → 이후 피해 +7%.
7. 경기 끝 → 결과 화면 → 로비. 세이브의 덱 프리셋은 1번의 `Preserve` 그대로(전투 중 변경은 저장하지 않음).

빈칸 점검: 4의 "다음 결정"은 `canAct`일 때만 다시 고른다 — 공격 쿨 중이면 그 틱은 `engaged` 판정(§5.2)이 표적 불가를 걸러 이동만 다른 적에게 한다. 메움.

### 14.5 Open Questions
> **막는 항목 없음.** Q-A~Q-D 추천안대로 확정(사용자 2026-11-13).

- ✅ **Q-A 기본 전술** — **강행군(`ForcedMarch`) + 일점사(`FocusFire`)**. 새 프리셋·옛 세이브·컬렉션 경로·잘못된 값에 쓴다. 이유: 어느 조합에서도 효과가 있고(유격은 원거리 전용, 방진은 원거리에서 혼자 벌칙), 측정상 가장 강한 선택(결사·방진)이 아니라 "기본 = 정답"이 되지 않으며, 일점사는 효과가 화면에 잘 보인다.
- ✅ **Q-B 칸 이름** — **`기동` / `운영`**. "작전"은 영웅 작전 슬롯과 겹친다.
- ✅ **Q-C 적 프리셋 전술** — 프리셋 1(옛 공격적) = **강행군 + 전력 투구**(`ForcedMarch`, `AllIn`), 프리셋 2(옛 방어적) = **방진 + 보존**(`Phalanx`, `Preserve`).
- ✅ **Q-D 표시 데이터 위치** — **`TeamInstructionTable.csv`를 다시 쓴다**(새 파일·`.meta` 없음, import 경로 유지, §2.2). 기각: 새 `TeamTacticTable.csv`(이름은 더 정확하지만 옛 파일을 Editor에서 지우는 수동 작업이 생김).
- ⏸ **Q-E 실험과 다른 다섯 곳의 영향** — §12 재측정에서 확인. 결정 시점: 구현·테스트 통과 후 재측정 결과를 보고.
- ⏸ **Q-F 설명 문구·모바일 폭** — §2.2 문구와 바 레이아웃. 결정 시점: Play Mode 확인(A7) 때.
- ✅ Q15 자세 완전 대체 / ✅ Q5 세 모드 모두 + 별도 프리셋 없음 / ✅ Q6 비공개 + 효과 표시 (설계 문서, 2026-11-13).

---

## 15. v2 backlog
- [v2] 덱 리더 기능이 생기면 일점사 리더를 덱 리더로 바꾸고 §12로 다시 잰다 (Q13).
- [v2] 적 프리셋이 라운드 사이에 전술을 바꾸는 AI(지금은 고정).
- [v2] 전술 아이콘·VFX 아트, 리더 표식 아트.
- [v2] 서버 재시뮬: 전술은 조립 입력(`MatchSetup`)의 일부라 같은 시드로 재현된다. 라운드 사이 변경 기록(라운드별 `Team0Tactics`)을 결과 검증 입력에 포함해야 한다.
- [v2] 근접 미러 보강, 원거리 교전 거리 전술 (설계 문서 v2 백로그).

---

## 구현 상태
- **명세**: 확정 (2026-11-13)
- **코드**: 1단계(§1~§7, §10, §11 시뮬·데이터·조립) 구현·리뷰 완료 (2026-11-13). 2단계(§8 편성 화면, §9 전투 화면 표시) 구현·리뷰·Play Mode 확인 완료 (2026-11-16). §12 재측정 남음.
