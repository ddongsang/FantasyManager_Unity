# 데이터 검증기 — 구현 명세

> 상태: **확정** (2026-11-27, Q1·Q2 추천안 GO) · 단계 꼬리표: `[v1 잔여]` (v2 첫 과제 전에 끝냄, ADR 2026-11-26 "v1(MVP) 종료 선언")
> 관련: `static-data-pipeline.md` §4.4(이 문서가 §4.4의 크로스 참조 규칙과 Q11을 대체), `Data/*DataValidator.cs`(런타임 공유 검증기), `.claude/hooks/require-end-of-day.ps1`(훅 선례)
>
> **사용자 결정(2026-11-27)**: ① Error가 하나라도 있으면 **JSON 21개 모두 쓰지 않음**(전체 차단) ② 새 spec 파일 ③ 커밋 훅은 **CSV 해시 비교**로 "마지막 검증 결과가 지금 CSV에 대한 것인지" 판단.

---

## §1 목적 · 범위

**문제**: 지금 검증은 여러 곳에 흩어져 있고(임포터 안 인라인 3곳 + `CsvTableValidator` 경유 런타임 검증기 5종), 테이블 간 참조·enum 이름 오타 대부분이 **경고만 남기고 JSON을 쓴다**(Q11). 오타 하나(`ForceMarch`)가 런타임에서 조용히 기본값으로 바뀌어 "전술이 안 먹는다"로만 보인다. 또 CSV를 고친 뒤 변환을 안 돌리거나 오류를 무시하고 커밋할 수 있다.

**이번 범위(v1 잔여)**
1. 임포터 검증 규칙을 **한곳(`DataValidator`)** 에 모은다 — ID 참조 · 값 범위 · enum 이름.
2. Error가 하나라도 있으면 **JSON을 하나도 쓰지 않는다**(기존 JSON 유지).
3. 검증 결과를 파일로 남긴다(통과 여부 + CSV 해시).
4. 커밋 훅: 스테이징된 CSV가 있는데 마지막 검증 결과가 통과가 아니거나 지금 CSV와 해시가 다르면 커밋 차단. 훅은 결과 파일만 읽는다(Unity 실행 없음).

**범위 밖**: CSV 자동 변환(`AssetPostprocessor`, ⏸Q6), ConstantTable 키 레지스트리(⏸Q5), v2 서버 데이터 검증(§13 백로그).

---

## §2 결정 요약

| 항목 | 결정 | 근거 |
|---|---|---|
| 차단 단위 | **전체**: Phase 1(헤더·타입·중복) 실패 1건이든 Phase 2 Error 1건이든, 21개 테이블 모두 JSON 미기록 | 일부만 갱신되면 서로 안 맞는 JSON 묶음이 생김(예: 새 캐릭터 Id를 쓰는 프리셋만 갱신). Q11이 피하려던 "편집 중 일시적 깨짐"은 커밋 전에 고치면 되므로 대가가 작음 |
| Error / Warn 기준 | **Error = 작성자가 쓴 값과 다른 데이터로 게임이 돈다**(없는 참조, enum 오타 → 기본값, 범위 밖 → clamp, 행 무시). **Warn = 값은 유효하지만 의심스럽다**(확률 합 ≠ 100 등) | 런타임 폴백은 그대로 두되(방어), 임포트 시점에는 막는다 |
| 위치 | `Editor/DataValidation/DataValidator.cs`(Editor asmdef). 런타임 검증기(`Data/*DataValidator`)는 **수정하지 않고 호출만** | 런타임 검증기의 Error/Warn은 런타임 동작(배너 비활성 등)에도 쓰이므로 등급을 바꾸면 게임 동작이 바뀜. 임포트 등급 상향은 §4.3 표로 Editor 쪽에서만 |
| 검증 실행 경로 | `ConvertAll` **하나뿐**(메뉴·CLI 같은 경로). "검증만" 메뉴는 두지 않음 | 검증만 통과하고 JSON을 안 만든 채 커밋되는 경로를 없앰 |
| 결과 파일 | `Logs/data-validation/last-result.json` | `Logs/`는 git 무시 + Unity가 지우지 않음(CLAUDE.md "Logs/cli" 규칙과 같은 이유) |
| 훅 | `.claude/hooks/require-data-validation.ps1`, PreToolUse(Bash\|PowerShell), `settings.local.json` 등록 | `require-end-of-day.ps1` 선례. 커밋은 `git-commit` 스킬(Claude)로만 하므로 Claude 훅으로 충분 — Sourcetree 직접 커밋은 ⏸Q4 |

---

## §3 흐름 · 생명주기

```
[메뉴 FantasyManager/Data/Convert CSV → JSON]  ┐
[CLI -executeMethod ...CsvToJsonImporter.ConvertAll] ┘
          │
          ▼
 ConvertAll() → Convert(dataFolder, outputFolder, resultPath)      ← 테스트용 경로 주입(§7)
   Phase 1  21개 CSV 파싱 + 테이블 내부 검증(헤더·타입·중복)   — 지금과 같음, 실패 = Error
   Phase 2  DataValidator.Validate(tables) → List<DataIssue>    — Phase 1 실패 테이블은 null로 넘김(그 테이블 관련 규칙만 건너뜀)
   Phase 3  errors == 0 ?
              예  → 21개 JSON 모두 기록 → 결과 파일(passed=true)
              아니오 → JSON 하나도 기록 안 함 → 결과 파일(passed=false)
   Phase 4  로그 요약 + AssetDatabase.Refresh()(기록했을 때만)
            배치모드면 EditorApplication.Exit(passed ? 0 : 1)
          │
          ▼
 Logs/data-validation/last-result.json   ──(읽기만)──▶  require-data-validation.ps1 (git commit 직전)
```

- 서비스·씬·MonoBehaviour 없음. 모든 것이 static 함수 한 번 호출 안에서 끝난다.
- Phase 1 실패 테이블이 있어도 Phase 2는 **나머지 테이블로 계속** 돌린다(한 번 돌릴 때 오류를 최대한 많이 보여 주기 위해). 그래도 결과는 전체 차단.
- 결과 파일은 **매 실행마다 덮어쓴다**(통과·실패 모두). 결과 파일을 못 쓰면 `Log.Error` + 배치모드 종료 코드 1(JSON은 이미 기록됐을 수 있음 — 훅은 결과가 없으므로 막는다, §6.3).

### §3.1 기록 순서와 경계
- JSON 기록 중 IO 예외(디스크·권한)로 일부만 써졌을 때: `passed=false`, `writeFailed=true`로 결과 기록. 이 경우만 JSON 묶음이 섞일 수 있다(드묾, 로그에 표시). 임시 파일 후 교체는 하지 않는다(⏸Q7).
- 해시는 **Phase 1에서 읽은 바로 그 바이트**로 계산한다(검증 도중 파일이 바뀌어도 결과는 검증한 내용과 일치).

---

## §4 규칙

### §4.1 공통 형식
- 모든 규칙은 `DataIssue(isError, message)`(기존 타입)를 낸다. 메시지 형식: `{Table}: Id={id} {Column} '{value}' {사유}.`
- 참조 규칙의 "빈 값/0" 처리는 규칙마다 표에 적는다(빈 슬롯 · 조건 없음 등 의미 있는 0이 있다).
- enum 이름 비교는 **런타임 파서와 같은 대소문자 규칙**을 쓴다(아래 표 "대소문자"). 숫자 문자열(`"3"`)과 쉼표 조합(`"A, B"`)은 이름이 아니므로 Error(`LeaderTraitDef.Resolve`·`MatchAssembler` 선례).

### §4.2 새 규칙 (이번에 추가)

**참조 (Error)**

| 테이블.컬럼 | 대상 | 빈 값/0 |
|---|---|---|
| CharacterTable.InitialPersonalityId | PersonalityDominanceTable.Id | Error |
| CharacterTable.InitialBasicSkillId | SkillBasicDominanceTable.Id | Error |
| HeroClassTable.BaseClassId | HeroClassTable.ClassId | Error |
| DefaultTacticTable.ClassId · DefaultHeroRoleTable.ClassId | HeroClassTable.ClassId | Error |
| DefaultTacticTable.ConditionId | TacticConditionTable.Id | **0 = 조건 없음(통과)** (`ConditionEvaluator` 선례) |
| DefaultTacticTable.ActionId | TacticActionTable.Id | **0 = 빈 칸 — ConditionId도 0일 때만 통과**(`LineupDefaults.IsEmptySlot`), 아니면 Error |
| EnemyPresetTable.Slot{0~4}_CharId | CharacterTable.Id | **0 = 빈 슬롯(통과, 그 슬롯의 Position/Target/Reaction 검사 안 함)**. 0이 아닌 없는 Id = 참조 Error + 이름 검사는 그대로 |
| EnemyPresetTable.LeaderSlot | 그 슬롯의 CharId | 리더 슬롯이 빈 슬롯이면 Error. 0~4 밖이면 범위 Error만(빈 슬롯 검사 생략) |
| TeamInstructionTable.Value | Category=Move → `MoveTactic`, Op → `OpTactic` | Error |

**enum 이름 (Error)**

| 테이블.컬럼 | enum | 빈 값 | 대소문자 |
|---|---|---|---|
| CharacterTable.Grade | `HeroGrade`(`HeroGrades.TryParse`) | Error | 런타임과 같음 |
| PersonalityDominanceTable·SkillBasicDominanceTable·LeaderTraitTable.Dominance | `Dominant`/`Recessive` | Error | 무시 |
| LeaderTraitTable.EffectType | `LeaderEffectType`(None 제외) | Error | **구분** |
| DefaultTacticTable.ConditionTarget | `TacticTarget` | Error | 무시 |
| TacticConditionTable.Category / Comparator | `ConditionCategory` / `Comparator` (None 제외) | Error | 무시 |
| TacticActionTable.Category / TargetSelector | `ActionCategory` / `TargetSelector` (None 제외) | Error | 무시 |
| DefaultHeroRoleTable·EnemyPresetTable Position / Target / Reaction | `PositionBehavior` / `TargetPriority` / `ReactionPattern` | 빈 슬롯이면 검사 안 함, 아니면 Error | 무시 |
| EnemyPresetTable.EnemyMoveTactic / EnemyOpTactic | `MoveTactic` / `OpTactic` | 빈 값·`None` = 전술 없음(통과) | 무시 |
| TeamInstructionTable.Category | `Move`/`Op` | Error | 구분 |
| TeamInstructionTable.Value | Category에 따라 `MoveTactic` / `OpTactic` (None 제외) | Error | 무시 (`MatchAssembler` 선례) |
| MatchRewardTable.PvPMode | `SyncPvP`/`AsyncPvP` | Error | 구분 |

**값 범위** (`TODO` = 잠정 범위, 플레이테스트 때 다시 봄)

| 테이블.컬럼 | 범위 | 등급 |
|---|---|---|
| CharacterTable.BaseHP / BaseAttack / BaseSpeed | > 0 | Error |
| CharacterTable.BaseDefense | ≥ 0 | Error |
| HeroClassTable.BaseAttackRange | > 0 | Error |
| HeroClassTable.BaseEvadeChance / BaseCritChance | 0 ~ 100 (%) | Error |
| HeroClassTable.BaseCritMultiplier | ≥ 1 | Error |
| HeroClassTable.TierLevel | ≥ 1 | Error |
| DefaultTacticTable.SlotIndex | ≥ 0, (ClassId, SlotIndex) 중복 없음 | Error |
| DefaultTacticTable.UtilityScore | ≥ 0 | Error |
| DefaultHeroRoleTable.ClassId | 중복 없음 | Error |
| LeaderTraitTable.Param1 (SkillKillRefund·SkillCastRefund) · Param2 (SkillCastRefund) | 0 ~ 1 | Error (런타임 clamp는 유지) |
| SeasonRewardTable.GoldReward / EssenceReward / PremiumCurrencyReward | ≥ 0 | Error |
| EnemyPresetTable.Slot{N}_PosX / PosY | 검사 안 함 | — (⏸Q3) |

### §4.3 기존 규칙 — 등급 상향 (Warn → Error, 임포트 시점만)
런타임 검증기 코드는 그대로 두고, `DataValidator`가 아래 메시지를 **Error로 다시 분류**한다. 메시지 문자열 매칭이 아니라 **규칙 코드**로 구분한다 → `DataIssue`에 `string Code` 필드 추가(기본값 null, 기존 호출부 무수정 — §7 참고).

| 출처 | 규칙 | 지금 | 임포트 |
|---|---|---|---|
| 임포터 인라인 | CharacterTable.ClassId ∉ HeroClassTable | Warn | **Error** |
| 임포터 인라인 | CharacterTable.InitialLeaderTraitId ∉ LeaderTraitTable | Warn | **Error** |
| 임포터 인라인 | EnemyPresetTable.LeaderSlot ∉ 0~4 | Warn | **Error** |
| `GachaDataValidator` | CharacterTable.Grade 파싱 실패 | Warn | **Error** (§4.2와 하나로) |
| `RewardDataValidator` | MatchOutcome ∉ Win/Lose/Draw | Warn | **Error** |
| `RewardDataValidator` | PvPMode × MatchOutcome 중복(첫 행 사용) | Warn | **Error** |
| `RewardDataValidator` | EssenceKey ∉ EssenceTypeTable | Warn | **Error** |
| `SkillDataValidator` | unknown {column} '{value}'(enum 오타 → 기본값) | Warn | **Error** |
| `RecruitDataValidator` | RecruitTagTable.Category ∉ Class/Personality | Warn | **Error** |
| `RecruitDataValidator` | RecruitPoolTable 태그 ∉ RecruitTagTable | Warn | **Error** |
| `RecruitDataValidator` | RecruitTimeTable.Grade ∉ N/R/SR/SSR | Warn | **Error** |

**의도적으로 Warn 유지**: 어느 풀 행도 안 쓰는 TagToken, 배너 확률 합 ≠ 100, RateUp 캐릭 비-SSR, 브리딩 비용 음수(무료 처리), 랭크 보너스 음수, Skill `Delivery=Projectile`인데 Range ≤ 0, `BonusHpBelow`를 비-Damage 효과에 씀 — 값 자체는 유효하고 의도일 수 있다.

**기존 Error 중 주의**: `SanitizeProjectileSpeeds`(음수 → Error + 0으로 기록)는 지금 "JSON을 막지 않는 Error"다. 전체 차단 아래에서는 **막는다**(0 치환 코드는 런타임 방어로 남김).

---

## §5 결과 파일

`Logs/data-validation/last-result.json` (UTF-8, `JsonUtility` — `[Serializable]` DTO `DataValidationResult`, Editor asmdef)

```json
{
  "schema": 1,
  "finishedUtc": "2026-11-27T10:15:00Z",
  "passed": false,
  "writeFailed": false,
  "errorCount": 2,
  "warnCount": 1,
  "csv": [ { "file": "CharacterTable.csv", "sha256": "ab12…" }, … 21개 ],
  "errors": [ "EnemyPresetTable: Id=1 EnemyMoveTactic 'ForceMarch' is not a MoveTactic.", … 최대 50개 ],
  "warnings": [ … 최대 50개 ]
}
```

- `csv`는 `Assets/_Project/Data/*.csv` **전부**(이름 오름차순, 순서 기준 = `StringComparer.Ordinal`). 해시 = 파일 바이트 그대로(작업 트리 CRLF 포함) SHA-256 소문자 hex.
- CSV 파일이 없어 Phase 1에서 실패한 테이블은 `csv`에서 빠진다 → 훅에서 집합이 달라 차단.
- `errors`/`warnings` 잘림 표시: 50개 넘으면 앞 49개 + 마지막 항목 `"… N more"`(합 50개).

---

## §6 커밋 훅 `require-data-validation.ps1`

### §6.1 판정 순서
1. `git commit` 명령이 아니면 통과(`require-end-of-day.ps1`과 같은 정규식, `--dry-run` 통과).
2. `git diff --cached --name-only --diff-filter=ACMRD`에 `Assets/_Project/Data/*.csv`가 없으면 통과(삭제 포함).
3. 결과 파일 없음 → **차단**("CSV가 바뀌었는데 검증 결과가 없음 — ConvertAll 실행").
4. `passed != true` → **차단**(errors 앞 5개를 메시지에 포함).
5. 지금 `Assets/_Project/Data/*.csv` 전체의 SHA-256 집합 ≠ 결과의 `csv` 집합(파일 이름·해시 모두) → **차단**("마지막 검증 뒤 CSV가 바뀜: 파일 이름들").
6. 스테이징된 CSV 중 **스테이징 안 된 변경도 있는 파일**(`git diff --name-only -- <csv>` 비어 있지 않음) → **차단**("검증은 작업 트리 기준 — 그 파일을 전부 스테이징하거나 되돌림"). 이유: 검증한 내용 ≠ 커밋될 내용.
7. 통과.

### §6.2 메시지 · 종료 코드
- 차단 = stderr 한국어 메시지 + `exit 2`(Claude에게 전달) — `require-end-of-day.ps1`과 같음.
- Claude는 차단되면 **사용자에게 알리고** ConvertAll(CLI, Editor가 닫혀 있을 때) 또는 Editor 메뉴 실행을 제안한다. CSV를 스스로 고치지 않는다(데이터 값은 사용자 결정).

### §6.3 실패 처리 (fail open / fail closed)
| 상황 | 동작 |
|---|---|
| 훅 입력 JSON 읽기 실패, git 실행 실패 | 통과(fail open — 커밋 자체를 못 하게 되는 일 방지, 선례와 같음) |
| 결과 파일 없음 / JSON 파싱 실패 / `schema` ≠ 1 | **차단**(fail closed — 검증 안 된 것과 같음) |
| CSV 파일 읽기 실패 | 차단 |

### §6.4 등록
`settings.local.json` `PreToolUse` → 기존 `Bash|PowerShell` 항목의 `hooks` 배열에 명령 하나 추가(이 PC 전용, 기존 훅과 독립 — 둘 중 하나라도 막으면 막힘). *[`.claude/settings.local.json` 수정 — 구현 때 diff 보여 드림]*

---

## §7 코드 구조

| 파일 | 내용 |
|---|---|
| `Editor/CsvToJsonImporter.cs` (수정) | `ConvertAll()` → `Convert(dataFolder, outputFolder, resultPath)` 위임. Phase 2 인라인 규칙 3곳 삭제 → `DataValidator`로 이동. `WriteIfOk` → 전체 조건 기록. 배치모드 종료 코드 |
| `Editor/DataValidation/DataValidator.cs` (신규) | `static List<DataIssue> Validate(ImportedTables t)` — §4.2 새 규칙 + 기존 `CsvTableValidator` 호출 + §4.3 등급 상향. 순수 static |
| `Editor/DataValidation/ImportedTables.cs` (신규) | Phase 1 결과 21개 리스트 묶음(실패 테이블 = null) |
| `Editor/DataValidation/DataValidationResult.cs` (신규) | §5 DTO + `Write(path)` + `Sha256Hex(byte[])` |
| `Data/DataIssue.cs` (수정) | `string Code`(선택 인자, 기본 null) 추가. §4.3 대상 규칙의 런타임 검증기 호출부에만 코드 문자열 부여 — **런타임 동작 변화 없음** |
| `.claude/hooks/require-data-validation.ps1` (신규) | §6 |
| `Editor/FantasyManager.Editor.asmdef` (수정) | `FantasyManager.Combat`·`FantasyManager.Genetics` 참조 추가 (Q1 ✅) |

- `CsvTableValidator`(Editor)는 유지(얇은 어댑터). 새 규칙은 `DataValidator`에만.
- C# 이벤트·구독 없음(이벤트 인벤토리 = 해당 없음). 로그는 `Log.Error`/`Log.Warn`/`Log.Info` 그대로.

### §7.1 호출 경로별 동작 (전부 같은 `Convert`)
| 경로 | JSON | 결과 파일 | 종료 코드 |
|---|---|---|---|
| Editor 메뉴 | 통과 시만 | 항상 | — |
| CLI `-executeMethod ConvertAll` | 통과 시만 | 항상 | 0 / 1 |
| EditMode 테스트(`Convert`에 임시 폴더) | 임시 폴더에만 | 임시 경로 | — (`Exit` 호출 안 함: `isBatchMode`여도 테스트는 `Convert`를 직접 부르고 `Exit`는 `ConvertAll`만 함) |

---

## §8 테스트 (EditMode, `DataValidatorTests` · `CsvImportAtomicTests`)

| 테스트 | 확인 |
|---|---|
| 현재 실제 CSV 21개 → Error 0 | **도입 기준선**. 실패하면 CSV를 고치지 않고 사용자에게 보고(규칙이 틀렸을 수도) |
| §4.2 규칙마다 Error 1건 + 빈 값/0 통과 케이스 | 표의 "빈 값/0" 열 전부 |
| enum: 숫자 문자열 `"3"`, 쉼표 조합, 대소문자 다른 이름 | §4.1 |
| §4.3 상향 규칙이 Error로 나옴, "Warn 유지" 목록은 Warn | 등급 표 |
| `Convert`: Error 1건 → 출력 폴더에 JSON 0개(기존 파일 유지), 결과 `passed=false` | 전체 차단 |
| `Convert`: Phase 1 실패(헤더 오타) → 동일 | 전체 차단 |
| `Convert`: 통과 → JSON 21개 + `csv` 21개 해시 = 파일 SHA-256 | §5 |
| 훅 | PowerShell 테스트 프레임워크 없음 → 구현 뒤 수동 확인 4건(CSV 미스테이징 통과 / 결과 없음 차단 / 해시 불일치 차단 / 통과) — 명령을 내가 실제로 돌려 확인 |

---

## §9 시뮬레이션 (사용자 시나리오)

1. 사용자가 `EnemyPresetTable.csv`에서 `ForcedMarch`를 `ForceMarch`로 잘못 씀 → Editor 메뉴 Convert.
2. Phase 1 통과(문자열은 타입 오류 아님) → Phase 2 `EnemyPresetTable: Id=1 EnemyMoveTactic 'ForceMarch' is not a MoveTactic.` Error.
3. JSON 21개 모두 안 씀 → StreamingAssets는 이전 JSON 그대로 → Play Mode는 이전 데이터로 돈다(섞이지 않음). 콘솔 요약 `CsvToJsonImporter: validation failed — 1 error(s), 0 warning(s); no JSON written.` 결과 파일 `passed=false`.
4. 사용자가 그대로 "커밋해줘" → `git-commit` 스킬이 `git add` 후 `git commit` → 훅: CSV 스테이징됨 → `passed=false` → 차단, 메시지에 오류 1줄 → Claude가 사용자에게 알림.
5. 사용자가 고치고 다시 Convert → 통과, JSON 21개 기록, 결과 `passed=true` + 해시.
6. `git add`(CSV + JSON) → 커밋 → 훅: 해시 일치, 미스테이징 변경 없음 → 통과.
7. 변형: 5 뒤 CSV를 한 글자 더 고치고 Convert 없이 커밋 → 5단계에서 해시 불일치 차단.
8. 변형: CSV 일부 줄만 스테이징(`git add -p`) → 6단계 차단.

> 빈칸 확인: "JSON은 스테이징했는데 CSV는 안 바뀐 커밋"(JSON 손편집) → 훅 통과. JSON 손편집은 규칙상 하지 않으므로 v1은 막지 않음(⏸Q8).

---

## §10 경계 · 타이밍
- **Phase 1 실패 테이블과 Phase 2**: 실패 테이블이 null이면 그 테이블이 **참조하는 쪽**·**참조되는 쪽** 규칙 모두 건너뛴다(예: HeroClassTable 실패 → CharacterTable.ClassId 검사 생략). 오류가 가려지지만 어차피 전체 차단이고 다음 실행에서 드러난다.
- **빈 CSV(헤더만)**: Phase 1 통과(행 0개). 참조 규칙에서 "대상 테이블 비어 있음"은 각 참조가 Error로 드러남. 별도 "테이블 비어 있음" 규칙은 두지 않음(배너·영입은 기존 "no valid rows" Error가 있음).
- **새 CSV 추가(22번째)**: `Convert`가 모르는 CSV는 변환하지 않지만 결과 `csv` 해시에는 포함된다(폴더 전체 `*.csv`) → 훅 집합 비교가 일관됨.
- **결과 파일 시각**: 쓰지 않는다(판정은 해시만). `finishedUtc`는 사람이 읽기 위한 값.

---

## §11 구현 순서 · 확인
1. ✅ Q1·Q2 결정(2026-11-27) → spec 반영 완료.
2. `unity-csharp-implementer`(Sonnet — 규칙이 표로 고정된 기계적 작업. 결정성·아키텍처 위험 낮음) → `unity-csharp-reviewer`(Sonnet).
3. CLI EditMode(Editor 닫혀 있을 때 자동) + 실제 CSV로 `ConvertAll` 한 번(JSON diff 0이어야 함 — 내용이 바뀌면 안 됨).
4. 훅 등록(diff 보여 드림) + 수동 확인 4건.
5. Play Mode 확인 불필요(런타임 동작 변화 없음) — 단 3에서 JSON diff ≠ 0이면 사용자에게 보고.

---

## §13 Open Questions

**이번 단계 막힘: 없음** (Q1·Q2 ✅ 2026-11-27)

- ✅ **Q1 enum 이름을 어디서 가져오나 → A (사용자 2026-11-27)** — `Editor` asmdef는 `Data`·`Core`만 참조하는데, `MoveTactic`·`PositionBehavior`·`LeaderEffectType`·`TacticTarget` 등은 `Combat`에, `AlleleDominance`는 `Genetics`에 있다.
  - **(추천) A: `Editor` asmdef에 `FantasyManager.Combat`·`FantasyManager.Genetics` 참조 추가** → `Enum.IsDefined`로 진짜 enum과 비교. Editor는 그래프 맨 끝(Editor 플랫폼 전용)이라 순환 없음. enum에 값이 추가되면 검증기가 자동으로 따라감. *[asmdef 수정 — 승인 필요]*
  - B: Editor에 이름 목록을 복사 → asmdef 그대로지만 enum이 바뀔 때마다 두 곳 수정(드리프트 위험 — 검증기가 생기는 이유 자체와 충돌).
- ✅ **Q2 `RecruitDataValidator`의 Warn 4종 중 무엇을 Error로 → 추천안 (사용자 2026-11-27, §4.3 반영)** — 기준은 §2(작성자가 쓴 값과 다른 데이터로 돈다 → Error).
  | Warn | 추천 | 이유 |
  |---|---|---|
  | RecruitTagTable.Category가 `Class`/`Personality` 아님 | **Error** | enum 오타 |
  | RecruitPoolTable 태그가 RecruitTagTable에 없음(편향 안 됨) | **Error** | 없는 참조 |
  | RecruitTimeTable.Grade가 N/R/SR/SSR 아님(행 안 뽑힘) | **Error** | enum 오타 → 행 무시 |
  | 어느 풀 행도 안 쓰는 TagToken(골라도 효과 없음) | Warn 유지 | 값은 유효, 미래 캐릭터용으로 미리 둘 수 있음 |
- ⏸**Q3 프리셋 좌표 범위** — 배치 구역 크기가 잠정(progress "배치 구역 형태/크기")이라 범위를 정할 수 없음. 다시 볼 시점 = v2 맵·지형 design(맵 크기가 정해질 때).
- ⏸**Q4 Sourcetree 직접 커밋** — Claude 훅은 Claude가 실행한 `git commit`만 본다. 사용자가 Sourcetree로 직접 커밋하면 안 막힘. git `pre-commit` 훅(`.git/hooks`, 버전 관리 밖)을 같은 스크립트로 두면 해결. 같은 한계: 훅은 `git diff --cached`만 보므로 `git commit -a`·`git commit <경로>`로 스테이징 없이 커밋한 CSV는 못 본다(`git-commit` 스킬은 항상 `git add` 먼저 — 위험 낮음, 2026-11-27 리뷰). 다시 볼 시점 = 사용자가 Sourcetree로 CSV를 커밋하는 일이 생길 때.
- ⏸**Q5 ConstantTable 키 레지스트리** — 코드가 읽는 키가 CSV에 있는지(오타 키 → 런타임 기본값). 키가 코드 곳곳에 문자열로 흩어져 있어 레지스트리가 먼저 필요. 다시 볼 시점 = v2에서 상수 표가 커질 때 또는 서버 데이터(`ServerJsonProvider`) 도입 때.
- ⏸**Q6 CSV 저장 시 자동 변환**(`AssetPostprocessor`) — static-data-pipeline 백로그 그대로. 다시 볼 시점 = CSV 편집이 잦아질 때(v2 콘텐츠 확장).
- ⏸**Q7 JSON 원자적 교체**(임시 파일 → 교체) — IO 실패 중간 상태는 드묾. 다시 볼 시점 = 실제로 한 번 겪을 때.
- ⏸**Q8 JSON만 바뀐 커밋 차단** — 결과 파일에 JSON 해시도 기록해 비교하면 가능. 다시 볼 시점 = JSON 손편집 사고가 생길 때 또는 v2 서버 배포 파이프라인.
- ✅ 차단 단위 = 전체 / 새 spec 파일 / 훅 판정 = CSV 해시 (사용자 2026-11-27)

---

## §14 v2 백로그
- `[v2]` 서버(`ServerJsonProvider`)가 받은 JSON을 같은 규칙으로 검증 — 규칙을 `Data`로 옮기거나 서버 쪽 공유 어셈블리로(서버 asmdef 분리 때 결정).
- `[v2]` CI(원격)에서 검증 실행 — 원격 CI 도입 때.
- `[v2]` 리더 효과 종류별 Param 범위 전체(`deck-leader.md` §4.2 카탈로그 기준) — 리더 효과가 늘어날 때.
