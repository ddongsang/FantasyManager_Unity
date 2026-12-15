# 진행 상황

> 매 작업 세션 종료 시 업데이트.
> 매 세션 시작 시 이 문서 읽기.

## 현재 집중 작업
**영웅 풀 확장 R4a 새 영웅 12명 데이터 완료** (2026-12-15) — spec `hero-roster.md` §11. `CharacterTable` 9~20, 기본 배너 등급 비율(2/42/56) 유지 균등 분배, **신규 영웅 배너(배너 2, 확률 업 = 실바)**, 영입 가중(SSR 2·SR 6·R 11), 시작 영웅 그대로. 코드 변경 없음. 데이터 테스트 7개, EditMode 1991/1953 통과. **다음 = R4b Play Mode 확인(사용자 수작업, 아래 메모) → R5 성격 spec.**

**(이전)** **영웅 풀 확장 R3 리더 효과 12종 완료** (2026-12-15) — spec `hero-roster.md` §10. 리더 효과 9~20(F1·H1·G3·B4·G4·L4·A2·M1·L2·M2·J2·H2), 스킬 태그(`SkillTable` `Tag1`·`Tag2`, M2용), 전투 12종, 표시(아이콘·회복 숫자·설명 `{0}` 태그 치환·영웅 상세 태그), 측정 도구 20종 확장. 새 영웅 데이터는 R4a에서 들어옴.










## 상태: v2 진행 (v1 종료 2026-11-26)
> 아래는 UE 시절 체크리스트(기록용). Unity 재구현 진행은 "다음 할 일" 참고.
- [x] 프로젝트 스캐폴딩 (CLAUDE.md, docs/, agents/, skills/, .gitignore)
- [x] 게임 개요 `docs/design/00-overview.md` — 2026-05-14
- [x] 유전 시스템 디자인 `docs/design/02-systems/genetics.md` — 2026-05-15
- [x] 영웅 데이터 모델 도출 + 데이터 표현 규약 ADR — 2026-05-19
- [x] 장비 시스템 자리잡기 `docs/design/02-systems/equipment.md` — 2026-05-15
- [x] ADR 정리 `docs/decisions.md` — 28건
- [x] 기술 아키텍처 업데이트 `docs/architecture.md`
- [x] Epic Launcher에서 UE 프로젝트 첫 생성 + Git 첫 커밋
- [x] 영웅 데이터 모델 명세 §1 + C++ 구현 — 2026-05-19
- [x] 명세 §2~§4 + C++ 구현 — 2026-05-20~21
- [x] 명세 §5 + C++ 구현 — 2026-05-22
- [x] **자동전투/매치 시스템 디자인 `docs/design/02-systems/combat.md`** — 2026-05-26
- [x] **자동전투/매치 시스템 구현 명세 `docs/specs/combat.md`** — §1~§9 작성 + C++ 구현 + PIE 검증 완료 (2026-06-18)
- [x] ~~매치 시스템 본격 C++ 구현 (PlayerController 정식 구현 포함)~~ — Unity 5단계 매치 흐름으로 대체
- [x] 가챠 / 영입 시장 시스템 명세 + 구현 — Unity 9단계 획득(2026-10-13)
- [x] 덱 빌딩 + 밴픽 시스템 — 덱 편집 완료(8단계), 밴픽 = `[v2]`
- [x] 첫 플레이어블 프로토타입 — `first-playable.md` 완료, v1 종료(2026-11-26)

## 최근 완료
- 2026-12-09: **맵 M6d 적 덱 측정** — design Q11 판정 기준 변경("카운터가 있는가"), spec §10.5 측정 방법·2~5차 결과·결론, §16.6 QM4 닫음, `MapTerrainExperiment`에 `M6_EnemyDecks`·`M6_Compositions`·`M6_BackLine`·`M6_RangedCorner`(공통 `RunComps`). 적 덱·맵·sim 코드는 그대로.
- 2026-12-10: **영웅 풀 R1 에셋** — KayKit Skeletons·Fantasy Weapons 반입(모델 4·소품 15·라이선스 2), Editor `HeroVisualCatalogBuilder` + `HeroVisualCatalogBuilderTests`(6), 카탈로그 9~20번 칸, 새 에셋 Addressables 등록. EditMode 통과.
- 2026-12-11: **영웅 풀 R2 스킬** — SkillTable·BasicDominance CSV/JSON(+18행·+9행), `SkillEffectType.LifeSteal`, `SkillExecutor` 시전당 `stolen` 누적, `SkillDef.HasHeal`(S4), `SkillDataValidator` LifeSteal 검사·Range 0 Warn 제거, `SkillVisualCatalog(+Builder)` 9행, 영웅 상세 "변이" 칩(`HeroDetail.uxml`·`Components.uss`·`HeroDetailScreen`·`BreedingUiRules.MutationText`), `HeroRosterSkillTests`. EditMode 1810/1774 통과.
- 2026-12-11: **영웅 풀 R2b 스킬 이동** — `SkillMove`·`SkillMoveKind`, `SkillTable` 열 3개·행 6개(8·10·13 + 강화판), `HeroCombatant` 비행 상태·`CombatSimulation.AirborneTurn`, `SkillTargeting` 새 규칙 2개, `ISkillObserver.OnSkillMoved`, `SkillDataValidator` 이동 규칙 12개, `CombatTuning` 오프셋, `HeroView` 비행 포물선·Blink 자리 표시, `HeroRosterMoveTests`. EditMode 1842/1806 통과.
- 2026-12-15: **영웅 풀 R3 리더 효과 12종** — spec §10(Q7~Q23 확정). R3a: `LeaderTraitTable` 9~20행·`LeaderEffectType` 12개·`Resolve` 범위·`DataValidator`, `SkillTable` `Tag1`·`Tag2`·`SkillTag`·`SharesTagWith`·태그 검증 5종(Error). R3b: `LeaderRules`·`TeamTacticRules`·`CombatSimulation`에 12종 sim(피해 곱 확장, 틱 시작 갱신 B4·M1·G4, 사망 훅 G3·H2, 시전·치유 훅 M2·J2, F1 보존 문턱·`OnLeaderProc` 횟수), `PersonalityId`. R3c: `StatusIconRules`(+M2 `SkillCooldownDown`)·`FloatingTextRules`·`HeroView`·영웅 상세 스킬 태그·설명 `{0}` 치환(`HeroDetailSections.LeaderDescriptionText`). R3d: `LeaderTraitExperiment` 20종·6대전(`RunLeaderTraitSanityR3`·`RunLeaderTraitEffectsR3`) — 12종 모두 발동, 승률 10종이 ±8%p 초과. EditMode 1982/1946 통과.

- 2026-12-15: **영웅 풀 R4a 새 영웅 12명** — spec §11, `CharacterTable` 9~20행, 기본 배너 등급 비율 유지 분배·신규 영웅 배너(배너 2, 확률 업 = 실바), 영입 가중, `HeroRosterR4DataTests`(7). 코드 변경 없음. EditMode 1991/1953 통과.

## 다음 할 일 (순서대로)
> **유니티 재구현 순서** = `docs/migration/unreal-to-unity.md` §7. 진행 상황:
> - [x] **1단계 프로젝트 기반** (2026-09-14 완료·검증, 커밋 7ddfa38) — asmdef 8 + GameBootstrap/GameServices + CombatRng + IGameDataProvider 골격 + SaveService + Log. spec `project-foundation.md`.
> - [x] **2단계 정적 데이터 파이프라인** (2026-09-15 완료·검증, 커밋 7e76cd3) — csv 17종 → Editor 변환기 → StreamingAssets JSON 17 → DTO 17 + `BundledJsonProvider`(Core, 리치 getter 19). EditMode 23 + Play Mode 스모크 통과. spec `static-data-pipeline.md`.
> - [x] **3단계 영웅 데이터 모델** (2026-09-16 완료·검증·커밋) — 모델 POCO 5종 + `IHeroCollection`(Data) + `HeroCollection`/`HeroFactory`(Hero asmdef) + `SaveData.Heroes`/`UserId` + App 컴포지션 루트(GameBootstrap 이동). EditMode 35 통과. spec `hero-data-model.md`.
> - [x] **4~7단계** 전투 시뮬 코어 / 매치 흐름 / 3계층 AI / 유전 — 완료·커밋 (상세 = `progress-archive.md`)
> - [x] **8단계 메타 UI** (2026-10-12 완료) — spec `meta-ui.md` §14 슬라이스 6개. [x] S1 데이터·흐름 → [x] S2 UITK 기반 + 로비 → [x] S3 컬렉션/상세 → [x] S4-0 데이터 조회 일반화 → [x] S4 편성 필드 + 덱 편집 → [x] S5 전투 준비 + 핸드오프 → [x] S6 TacticEdit + HUD
> - [x] **9단계 획득** (2026-10-13 완료) — spec `acquisition.md` §17. [x] A1 기반 → [x] A2 가챠 → [x] A3 영입(+A3.1·A3.2) → [x] A4 브리딩
> - [x] **10단계 보상/시즌** (2026-10-15 완료) — spec `rewards-season.md` §16. [x] R1 정산 코어(Opus 구현·리뷰 → CLI·스모크 통과) → [x] R2 결과 화면·통계·로비(Sonnet 구현·리뷰 → CLI·스모크 통과)
> - [x] **첫 플레이어블 프로토타입 통합 검증** (v1 종료 2026-11-26) — spec `first-playable.md`. [x] 체크리스트 → [x] P0 → [x] 스모크 S1~S9 → [x] P-Visual(플랫 스포티: 방향안 → 스타일가이드 개정 → 전 화면 적용 + 영입 결과 리빌, 2026-10-20) → [x] 폴리시 범위 결정(Q3 종결, 2026-10-20) → `[v2]` 캐릭터·배경 아트 확보(3D 캐릭터 = 아래 영웅 3D 비주얼 트랙, 배경·2D 카드 아트는 미착수 — v1 종료 때 이월)
> - [x] **영웅 3D 비주얼** — spec `hero-visuals.md` §15. [x] V0 Addressables → [x] V1 매치 모델+애니 → [x] V2 편성 무대 모델(2026-10-23, + 방향·링 깜빡임·구역 표시 자동 배치) → [x] P1 sim 투사체(2026-10-27) → [x] V3 투사체 뷰(2026-10-27)
> - [x] **스킬 시스템** — spec `skills.md` §16. [x] K1 sim 코어(2026-10-29) → [x] K2 데이터·UI·신규 영웅·돌연변이(2026-11-02) → [x] K3 애니·떠다니는 글자·자리 표시 VFX(2026-11-02)
> - [x] **팀 전술 재설계** (v1 완료 2026-11-21) — [x] 측정 도구 + 진영 편향 수정(2026-11-09) → [x] design 원칙 + 합격 기준 + 레버 후보(T1~T17) → [x] 기준선 재조정 `combat-baseline.md`(2026-11-10) → [x] Q7 레버 구조(안 B, 칸 2개) → [x] 기동 칸 측정(2026-11-11) → [x] 두 번째 칸 + 2칸 조합 측정, v1 목록 확정(2026-11-13) → [x] spec 전 결정(Q15·Q5·Q6) → [x] spec(2026-11-13) → [x] 구현(1단계 시뮬·데이터·조립 ✅ / 2단계 UI ✅, 2026-11-16) → [x] Play Mode 확인(A7) → [x] §12 재측정(K=1, 보존 대가 +10%, 2026-11-17) → [x] 상태 아이콘 줄(2026-11-18) → [⏸] 결사 보강(2026-11-18 보류) → [x] 근접 미러 원인 측정 + 진영 공정성(2026-11-20) → [x] 근접 미러 보강(강행군 상한 ×1.25, 2026-11-20) → [x] 방진 재측정(2/8, 2026-11-21) → [x] 일점사 재측정(+10, 2026-11-21) → [x] v1 수치 측정 종료(남은 약점 = Q-K ⏸ 플레이테스트)
> - [x] **덱 리더** (v1 마지막 과제, 2026-11-26 완료) — spec `deck-leader.md` §13. [x] design → [x] spec → [x] L1 데이터·유전·세이브 → [x] L2 sim(Opus) → [x] L3 표시 → [x] L4 측정(§10.1·§10.2·§10.3) → [x] L5·L5b Play Mode 피드백(자유 교체·드롭다운·두 줄 바)
> - [x] **맵 지형·이동 지정** (2026-12-09 완료) — spec `map-terrain.md` §0.1. [x] design → [x] spec → [x] M1 sim 격자 A* (2026-11-27) → [x] M2 저작 도구·검증 (2026-11-30) → [x] M3 측정·배치 확정 (2026-11-30) → [x] M4 경유 지점 (2026-11-30) → [x] M5a 맵 로드 (2026-12-01) → [x] M5b 꾸미기 (2026-12-04) → [x] M6a·M6b 적 덱 스냅샷 (2026-12-08) → [x] M6c 초안 10개 (2026-12-08) → [x] M6d §10.5 측정 (2026-12-09)
> - [ ] **영웅 풀 확장 + 성격 전투 연결** (2026-12-09 시작) — design `hero-roster.md`. [x] design (2026-12-09 확정) → [~] spec (R1·R2·R2b 확정 2026-12-09, R3 확정 2026-12-14, R4 확정 2026-12-15, R5는 앞 단계 뒤) → [x] R1 에셋 (2026-12-10) → [x] R2 스킬 (2026-12-11) → [x] R2b 이동 (2026-12-11) → [x] R3 리더 (2026-12-15) → [~] R4 영웅 (R4a 데이터 2026-12-15 ✅ / R4b Play Mode 대기) → [ ] R5 성격 → [ ] R6 측정

## 막힘 / 미해결 질문
- `⏸` **R3 수치 12개 잠정** (2026-12-15, spec `hero-roster.md` §10.13 Q18) — R3d 측정(6대전, 칸당 300판)에서 새 효과 10종이 대조 대비 ±8%p 초과(후열 엄호 +29~31, 바람 가르기 +19~23, 불굴의 기수 최대 +30, 한마음 최대 +29, 희생의 깃발 +11~23 등. 통과 = 명령 전달·생명 순환). 새 영웅이 있어야 M1·M2·J2를 실제 조합으로 잴 수 있음. 다시 볼 시점 = R6.
- `⏸` **R3 Play Mode 확인 목록** (2026-12-15, spec Q19) — 지목 아이콘·J2·H2 `+N`·"스킬 쿨↓" 아이콘·설명 `{0}` 태그·이동 스킬 도약 연출. **먼저 Editor 작업**: 메뉴 `FantasyManager/Art/Generate Status Icon Placeholders` 실행 → `Match.unity` `MatchSystem`의 `MatchLauncher` `Status Icon Sprites` 10칸으로 늘려 Element 9에 `icon_status_skill_cooldown_down` 연결 → 저장. 다시 볼 시점 = R4b.
- `⏸` **F1 보존 횟수의 통계 표시** (2026-12-15) — 지금은 `OnLeaderProc` 횟수만 있고 결과 화면 합계에는 안 섞음(피해량과 단위가 달라서). 통계 화면에 보일 때 방식을 정함.
- `[v2]` **영웅 겹침** (2026-12-11, 사용자 "따로 해보자") — 영웅끼리 밀어내는 코드가 없어 전투 때 겹침(밀어내기는 장애물에만 있음, `ObstaclePush`). 별도 spec부터: sim 몸 반지름 밀어내기 vs 뷰 보정만. sim 변경은 골든·측정·방진 등 거리 판정·서버 재시뮬 결정성에 영향.
- `[v2]` **경직·CC 면역 시스템(광분류)** (2026-12-11) — "피해는 받되 경직·CC에 안 걸림" 같은 공통 상태. 막는 범위(경직만/기절·도발·둔화까지)·지속·아이콘·`StatMod`와의 관계를 정하는 별도 설계. 비행(경직돼도 멈추지 않음)과 같은 성질. 다시 볼 시점 = R5 성격 때.
- `⏸` **비행 높이 H·모션 속도** (hero-roster Q4, 2026-12-11) — 뷰 `_airborneArcHeight` 1.5m·팀 링·HP바 높이 추종은 Play Mode 확인 필요. decide-by R4b Play Mode(스킬 8·10·13을 가진 영웅 = 두르크·크릭·랫치).
- `⏸` **강화판 반올림 규칙 잠정** (2026-12-11, spec `skills.md` §12.2 TODO) — 소수 2자리 half-up 반올림과 조건부 위력(`E*_BonusPower`) ×1.3(112: 2.6→3.38)을 사용자 확정 없이 넣음. 다시 볼 시점 = R6 측정 때.
- `⏸` **새 스킬 9종 Play Mode 스모크** (2026-12-11) — 새 영웅이 들어왔으니 R4b에서 확인(신규 영웅 배너로 얻기).
- `⏸` **R4 열린 질문 4개** (2026-12-15, spec `hero-roster.md` §11.9) — Q-R4-1 기존 영웅 확률이 크게 줄어듦(시인·엘렌 28%→9.3%, decide-by R4b), Q-R4-2 영입 성격 태그 5개≠성격 7개(R5에서 정리), Q-R4-3 신규 영웅 배너를 남길지(R4b 뒤), Q-R4-4 영입 가중 정수 오차 0.3%p(R6).
- `[v2]` **적 덱 측정에서 나온 밸런스 과제** (2026-12-09, map-terrain §10.5 2~5차 — 다시 볼 시점 = v2 밸런스 패스) — ① 도적 둘 + 공격 전술(강행군·일점사·전력, 체력 낮은 적 노리기) 덱(3·7·10)에 원거리·힐러 위주 구성은 3~68%, 근접 위주 구성만 이김 — 의도한 상성인지 정할 것. 근접 5인은 같은 캐릭터 중복(그라르 2명)을 가정했고, 중복 없는 근접 4+힐러는 두 칸이 50% 미만 → 중복 영웅 허용 여부도 함께. ② 대응 전술의 폭발 쏠림 — 가장 좋은 대응 24칸 중 19칸이 폭발 조합이고, 구성·배치를 바꿔도 그대로. ③ 원거리 전용 구성의 생존 수단 부족 — 후열·구석 배치가 모두 손해(추정 원인: 앞줄과 갈라짐, 구석에서 후퇴할 곳 없음, 첫 교전 시각은 재지 않음). 보존·결사 약함(team-tactics Q-K)과 함께 본다. 2번 덱은 Forest에서만 약함(24% vs Fortress 78%) — 시작 칸 옮김(E2_1) 영향인지 미확인.
- `[v2]` **스킬 VFX 에셋 보류** (2026-10-29) — Buff Collection은 사용 가능, Fire Ball 02는 VFX Graph 패키지 필요, Fab 2종은 Niagara 전용이라 불가. **K3는 자리 표시 VFX로 완료**, 맞는 팩을 찾으면 카탈로그 칸만 채운다(spec ⏸Q9).
- `[v2]` **캐릭터·배경 아트 없음** (2026-10-20) — 로비·가챠 배경, 컬렉션 카드, 리빌 화면 모두 클래스색 + 실루엣 자리 표시. 게임처럼 보이는 데 가장 큰 영향(스타일가이드 §1·§12)
- `[v2]` **가챠 배너 썸네일·`PICK UP` 캡션** (2026-10-20) — 배너 버튼이 이름만 가짐 → 배너 데이터 + C# 필요
- `[v2]` **HUD 사선 모양** (2026-10-20) — uGUI는 SVG 불가라 직사각형. v2에서 Vector Graphics 패키지 또는 PNG 검토
- `[v2]` **공격 보호 비율 모션별 조정** (⏸ combat-baseline §13 Q8) — 공통 0.45. 어색한 모션이 보이면.
- `[v2]` **기준선 잠정 수치** (⏸ combat-baseline Q3) — Play Mode 어색함 없음(2026-11-24). 다시 볼 시점 = 박진감 과제에서 전투 속도를 손볼 때.
- `[v2]` **3라운드까지 가는 판이 없음** (2026-11-18, Play Mode 2026-11-24) — 플레이한 판은 모두 2라운드에 끝났고 1라운드 종료가 1회 있었다. 11-09 경기 길이 목표("대등하면 2~3라운드, 압도하면 1라운드도 가능", HP ×5)대로 나온 결과다. ⏸ (❗에서 바꿈, v1 종료 2026-11-26) 결정할 것: 3라운드가 실제로 나와야 하는가 — 나와야 한다면 HP 배율이나 이월 규칙을 바꾸는데, 그러면 라운드가 길어져 박진감 과제와 부딪힌다. ~~다시 볼 시점 = 맵 M3 측정 때~~ → M3(2026-11-30)에서 맵이 라운드 길이를 바꾸지 않음을 확인(세 맵 모두 2R 전멸 93~98%). **다시 볼 시점 = 박진감 과제 또는 v2 밸런스 패스.**
- `[v2]` **결사 항전 약함 (A2 ❌)** (⏸ 2026-11-18 보류 — 사용자: 중요도 낮음. 다시 볼 시점 = 영웅 풀이 늘어 "튼튼한 캐리" 조합이 생길 때 또는 v2 밸런스 패스) (2026-11-17) — A1 3건 모두 "결사 < 보존". 가설: 결사에 맞는 캐릭터가 없음 → 조합 기준 측정(튼튼한 캐리 + 약한 지원 4) 먼저. → team-tactics Q-K(남은 약점 묶음, 플레이테스트)로 합침.
- `[v2]` **상태 아이콘이 합친 결과만 보임** (⏸ 2026-11-21 Play Mode) — 방진·일점사에서 리더는 −8% + 20% = +12%라 "받는 피해 증가"만 떠서 "리더는 방진이 안 걸렸다"로 읽힐 수 있다. 규칙(§9.2)대로이고, 원인 설명은 v2 백로그(길게 누르기)에 있다.
- `[v2]` **상태 아이콘 겹침** (⏸ Play Mode 2026-11-18, 2026-11-24 다시 확인됨) — 영웅이 몰리면 아이콘 줄이 겹침. 크기(칸 22, 배율 0.015)는 TODO 잠정. → 전술 체감 과제 B(전술 표시)와 함께 다룬다.
- `[v2]` **전투 박진감 / 전술 체감 부족** (Play Mode 2026-11-24, 사용자) — SD 캐릭터에 전반적인 움직임이 느려 스타일리시하게 느껴지지 않고, 전술이 적용되고 있다는 느낌이 잘 안 든다. 두 갈래: A 박진감(이동·공격·애니 속도, 히트스톱·흔들림·밀림·타격 VFX, 카메라, SD 에셋 한계 — 속도를 바꾸면 측정해 둔 밸런스가 흔들림) / B 전술 가시성(라운드 시작 전술 배너, 발동 순간 표시, 결과 화면 전술 기여, 아이콘 겹침). 구현 전에 design 문서에서 방향부터 정한다. → A 박진감 = **급하지 않아 보류**(사용자 2026-11-25). B 일부는 덱 리더 표시(주황 `+N` = 일점사 보너스)로 들어감.
- `[v2]` **캐릭터 풀 확장** (2026-11-25) — 덱 리더 뒤 별도 과제(v2 후보). 병목 = 3D 모델(지금 8명이 모델 5개 공유, 외형 = 전략 신호 규칙과 충돌). 리더 효과는 카탈로그(`deck-leader.md` §4.2)에서 고른다.
- `[v2]` **기존 sim float 계산 미고정** (⏸ 2026-11-25) — 방진 반경·이동 속도·전력 투구 HP 등 기존 계산은 `(float)` 고정이 없다. 같은 런타임에서는 결정적이지만 고정하면 기존 골든 값이 바뀔 수 있다. 다시 볼 시점 = v2 서버 재시뮬 결정성 하드닝.
- `[v2]` **데이터 검증기 보류 항목** (⏸ spec `data-validator.md` §13 Q3~Q8, 2026-11-27) — Sourcetree 직접 커밋·`commit -a`는 훅이 못 봄, ConstantTable 키 레지스트리, CSV 저장 시 자동 변환, JSON 원자적 교체, JSON만 바뀐 커밋. 다시 볼 시점은 항목마다 spec에. (프리셋 좌표 범위는 `map-terrain.md` §8.2 적 덱 검사로 넘어감, 2026-11-27)
- `[v2]` **발 근처 가림 판정** (⏸ map-terrain Q14, 2026-12-01) — 지금은 머리 높이 1점이라 낮은 장애물·성문 틈은 반투명 안 됨. 다시 볼 시점 = 맵 손 꾸미기 뒤 다리 가림이 거슬릴 때 또는 맵 3개째.
- `[v1 잔여]` **테스트 동률 흔적 정리** (2026-11-20) — `FakeCombatContext` 동률 기준을 §6.8로, `NearestTie_BreaksByHeroIdAscending` 이름, HeroId 주석 6곳(HitStunTests, CombatProjectileTests:235, MatchStatsCollectorTests:282, MeleeGoldenTests:18/106, SkillSimTests:668). 다음에 해당 파일 손댈 때.
- `[v1 잔여]` **`HeroGrades.Of` 이관** (A1 리뷰 LOW, 2026-10-13 — 2026-11-19 메모에서 옮김) — 컬렉션·결과 화면이 등급 문자열을 직접 읽음(`CollectionCardBinder`, `RecruitResultScreen`, `BreedingResultScreen`의 `character?.Grade`). 다음에 해당 파일을 손댈 때 `HeroGrades.Of`로 이관.
- `[v1 잔여]` **스펙 동기화 점검** (⏸ 2026-10-13 메모에서 옮김, 다시 볼 시점 = 다음 스펙 정리 때) — genetics-breeding / hero-data-model / meta-ui / match-flow / migration §7 반영 여부 + UE 시절 스펙의 SUPERSEDED 표기(현재 2곳뿐).
- `[v2]` **터치 제스처 재검증** (⏸ 2026-10-07 메모에서 옮김, 다시 볼 시점 = 모바일 단계) — 편성 화면 하단 리스트의 스크롤 vs 드래그 구분.
- `[v3+]` 인자 강도 공식 (α값 / 곡선 형태) — 전술 시스템 v2 utility 통합 시점
- `[v2]` 돌연변이 v1 강화 효과 구체 매핑 — EnhancedSkillTable 도입 시점
- `[v2]` MutationRate (잠정 0.4) 최종값 — 플레이테스트 튜닝
- `[v2]` 시뮬 틱 레이트 (잠정 20Hz) — 모바일 부하 검증 후
- `[v2]` 도트 데미지 간격 (잠정 0.5s) — 스킬별 다른 간격 필요 시 확장
- `[v2]` 배치 구역 형태 / 크기 — 잠정 직사각형 1/3, 검증 후
- `[v3+]` 클래스 승급 시스템 디테일 — v3+ (TierLevel 자리잡기만)
- `[v2]`·`[v3+]` 사망 영웅 부활 / 공격 미스·크리티컬 / 버프·디버프 — 명세 단계 (부활 = v2, 미스·크리티컬 = v3+ 명중+회피 공식)
- `[v2]` 밴픽 디테일 (동기 PvP) — 별도 명세
- `[v2]` 방어자 setup 노출 범위 (비동기) — 잠정 전체 노출
- `[v3+]` 방어 측 지형 요소 (v3+ 지형 다양화)
- `[v2]` **v2 출시 전 publisher 메일 확정 필요** — SURIYUN (Mega Monsters) + Batata Studio (POLY STYLE) UE 재사용 권리 서면 확인. 답변 못 받으면 자산 교체. ADR 2026-06-18 액션 아이템

## 활성 명세
- `docs/specs/hero-roster.md` · `docs/design/02-systems/hero-roster.md` — 영웅 풀 확장(영웅 12명·스킬·리더·성격). R1·R2·R2b·R3 완료, R4a 데이터 완료(2026-12-15, R4b Play Mode 대기), R5 성격·R6 측정 남음
- `docs/specs/map-terrain.md` · `docs/design/02-systems/map-terrain.md` — 맵 지형·경로 찾기·경유 지점·적 덱 스냅샷. M1(2026-11-27)·M2·M3·M4(2026-11-30)·M5a(2026-12-01)·M5b(2026-12-04)·M6a·M6b·M6c(2026-12-08)·M6d(2026-12-09) 완료 — 트랙 끝
- `docs/specs/data-validator.md` — 데이터 검증기(전체 차단·결과 파일·커밋 훅). 구현·검증 완료(2026-11-27)
- `docs/specs/enemy-preset.md` — SUPERSEDED(2026-12-08, → `map-terrain.md` §10, 미러 대체만 유효)
- `docs/specs/hero-visuals.md` — 영웅 3D 비주얼(모델·애니·투사체 뷰). V0·V1 완료(2026-10-23)
- `docs/specs/combat-projectile.md` — sim 투사체(도착 틱 데미지). P1 구현 완료(2026-10-27)
- `docs/design/02-systems/skills.md` — 스킬 design (2026-10-29)
- `docs/specs/skills.md` — 스킬 spec. K1 완료(2026-10-29), K2·K3 완료(2026-11-02)
- `docs/design/02-systems/team-tactics.md` — 팀 전술 원칙·합격 기준·레버 후보·원인 측정 기록(2026-11-09~10)
- `docs/specs/combat-baseline.md` — 전투 기준선 재조정 §1~§13 구현·검증 완료(2026-11-10)
- `docs/specs/team-tactics.md` — 팀 전술 2칸 spec. 1·2단계 + §12 재측정 + 상태 아이콘 완료(2026-11-18), 강행군 상한(2026-11-20), 방진 2/8(2026-11-21). 일점사 +10(2026-11-21)으로 v1 수치 측정 종료. 남은 약점 Q-K ⏸

## 미래의 나에게 메모
- **다음 세션 시작점 (2026-12-15, 영웅 풀 R4a 끝)**: ➡️ R4b Play Mode 확인(사용자 수작업, spec §11.7). 순서: ① Editor 메뉴 `FantasyManager/Art/Generate Status Icon Placeholders` 실행 → `Match.unity` `MatchSystem`의 `MatchLauncher` `Status Icon Sprites` 10칸으로 늘려 Element 9에 `icon_status_skill_cooldown_down` 연결 → 저장 ② 새 세이브로 시작 → 뽑기 탭 2개 → **신규 영웅 배너**로 새 영웅 획득 ③ 영웅 상세(스킬 태그·리더·변이 칩), 컬렉션 20명 스크롤 ④ 두르크(10)·랫치(13)·크릭(11)로 이동 스킬 연출·비행 높이, 이그니스(17)·네크라(16)·오린(18)·미라(20) 리더로 R3 확인 목록 ⑤ 석궁(13)·방패(19) 손 배치·틴트(R1 TODO). 값 조정은 CSV만. 확인 뒤 R5 성격 spec(`hero-roster.md` §9 R5 자리, 영입 성격 태그 정리 Q-R4-2 포함).
- **다음 세션 시작점 (2026-12-15, 영웅 풀 R3 끝 — 참고)**: 측정 보고서는 `Logs/cli/leader-sanity-r3.md`·`leader-effects-r3.md`(git 제외라 다시 돌려야 보임: `RunLeaderTraitSanityR3`·`RunLeaderTraitEffectsR3`, 약 3분).
- **빌드 부수 변경 미커밋 (2026-12-06)**: v0.1.0 빌드 때 Unity가 바꾼 `AddressableAssetSettings`·`PC_RPAsset`·URP GlobalSettings·`NotoSansKR-Black TMP SDF`·`UnityConnectSettings`와 새 `AddressableAssetsData/`(ProfileDataSourceSettings·link.xml·Windows.meta)는 커밋하지 않음. 다시 빌드하면 또 생기므로 커밋할지(또는 되돌릴지) 다음에 판단. 빌드 = 메뉴 `FantasyManager/Build/Windows Player` 또는 `-executeMethod FantasyManager.Editor.BuildTool.BuildWindows`.
- **커밋 전 마무리 훅의 한계 (2026-11-24)**: 기준 시각이 "이 세션의 마지막 end-of-day(없으면 세션 시작)"라 이전 세션에서 고쳐 둔 미커밋 변경은 통과. 또 스테이징 여부와 무관하게 작업 트리 변경 전체를 보므로, 일부러 남겨둔 Unity 자동 수정 파일을 세션 중 Editor가 다시 건드리면 커밋이 막힐 수 있음 → 그때 개선안: 검사 대상을 `git diff --cached`로(먼저), 그다음 기준을 모든 세션의 마지막 end-of-day로. 훅 등록은 `settings.local.json`(이 PC 전용).
