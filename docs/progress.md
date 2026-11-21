# 진행 상황

> 매 작업 세션 종료 시 업데이트.
> 매 세션 시작 시 이 문서 읽기.

## 현재 집중 작업
**일점사 재측정 → +10, v1 전술 수치 측정 종료** (2026-11-21) — 실제 sim 4개 대전에서 5개 변형을 비교했다(2,196칸). +10/리더+20 채택(ADR 2026-11-21): 근접 미러 일점사 평균 55 → 51%, 남은 조합 11 → 13, A1 0. 1위는 어느 변형이든 59%이고 레버만 옮겨 다녀서(강행군·일점사 → 강행군·전력) 고정 조합 측정은 여기서 끝낸다. 남은 약점(강행군 근접 55%, 결사 A2 ❌, 근접 보존 45%, 원거리 A3 16%p)은 플레이테스트로(Q-K ⏸). 구현 + EditMode 통과, Play Mode 문구 확인. **다음 = 팀 전술 트랙을 닫고 첫 플레이어블 통합 검증으로 복귀.**

**(이전)** **방진 재측정 → 2/8** (2026-11-21) — 실제 sim 4개 대전에서 5개 변형을 비교했다(2,900칸). 2/8 채택(ADR 2026-11-21): 원거리 미러 남은 조합 4(전부 방진) → 14, A1 3 → 0, 근접 미러 A3 22%p. 혼자 벌칙 강화·시작 조건 변경은 효과가 거의 없었다. 구현 + EditMode 1189 통과·실패 0, Play Mode 문구 확인. **다음 = 일점사 재측정(spec Q-J)**: 근접 미러에서 강행군·일점사와 방진·일점사를 이기는 작전이 없다.



## 상태: 사전 제작 (Pre-production)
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
- [ ] 매치 시스템 본격 C++ 구현 (PlayerController 정식 구현 포함)
- [ ] 가챠 / 영입 시장 시스템 명세 + 구현
- [ ] 덱 빌딩 + 밴픽 시스템
- [ ] 첫 플레이어블 프로토타입

## 최근 완료
- 2026-11-18: **상태 아이콘 줄** — 효과 기준 8종(`StatusIconRules`/`StatusIconRowView`, 임시 PNG 생성 메뉴), HP 바 ×1.5, 전술 설명 줄바꿈. Play Mode 8종 확인.
- 2026-11-18: **적 프리셋 2 5명 확장** — 실제 프리셋 라운드 분포 측정 도구 + 후보 A/B/C 비교(각 4,500판), C 채택. spec `enemy-preset.md` §2.1, CSV·JSON 갱신.
- 2026-11-19: **progress 아카이빙 + 경로별 함정 규칙** — `progress-archive.md` 신설(140KB → 14KB, 문구 무수정·누락 대조 0), end-of-day "짧게 유지" 규칙, 함정 메모 24개 → `.claude/rules/`(ui-toolkit / tests / editor-authoring, 해당 경로 작업 때만 읽힘), 숨은 열린 일 3건 막힘으로 이관.
- 2026-11-20: **근접 미러 원인 측정 + 진영 공정성** — `MeleeMirrorCauseExperiment`·`ProcessOrderCauseExperiment`, combat-sim-core §6.8(동전 + `TeamSlot`), Flank 축 위 팀별 방향, `ProcessOrderFairnessTests`.
- 2026-11-20: **강행군 상한 ×1.25** — 보강안 측정 2단계(975 + 2,075칸, `RunForcedMarchVariants`·`RunForcedMarchCaps`), spec team-tactics §3.1·§12 Q-H, `ForcedMarchMaxRatio` 구현·테스트.
- 2026-11-21: **방진 2/8** — 방진 변형 측정(`RunPhalanxVariants`, 2,900칸), spec team-tactics §3.3·§12 Q-I ✅ / Q-J 추가, 상수·CSV·JSON·테스트.
- 2026-11-21: **일점사 +10 + 측정 종료** — 일점사 변형 측정(`RunFocusFireVariants`, 2,196칸), spec team-tactics §3.4·§12 Q-J ✅ / Q-K ⏸, 상수·CSV·JSON·테스트(Rules·Sim).

## 다음 할 일 (순서대로)
> **유니티 재구현 순서** = `docs/migration/unreal-to-unity.md` §7. 진행 상황:
> - [x] **1단계 프로젝트 기반** (2026-09-14 완료·검증, 커밋 ba47622) — asmdef 8 + GameBootstrap/GameServices + CombatRng + IGameDataProvider 골격 + SaveService + Log. spec `project-foundation.md`.
> - [x] **2단계 정적 데이터 파이프라인** (2026-09-15 완료·검증, 커밋 522c323) — csv 17종 → Editor 변환기 → StreamingAssets JSON 17 → DTO 17 + `BundledJsonProvider`(Core, 리치 getter 19). EditMode 23 + Play Mode 스모크 통과. spec `static-data-pipeline.md`.
> - [x] **3단계 영웅 데이터 모델** (2026-09-16 완료·검증·커밋) — 모델 POCO 5종 + `IHeroCollection`(Data) + `HeroCollection`/`HeroFactory`(Hero asmdef) + `SaveData.Heroes`/`UserId` + App 컴포지션 루트(GameBootstrap 이동). EditMode 35 통과. spec `hero-data-model.md`.
> - [x] **4~7단계** 전투 시뮬 코어 / 매치 흐름 / 3계층 AI / 유전 — 완료·커밋 (상세 = `progress-archive.md`)
> - [x] **8단계 메타 UI** (2026-10-12 완료) — spec `meta-ui.md` §14 슬라이스 6개. [x] S1 데이터·흐름 → [x] S2 UITK 기반 + 로비 → [x] S3 컬렉션/상세 → [x] S4-0 데이터 조회 일반화 → [x] S4 편성 필드 + 덱 편집 → [x] S5 전투 준비 + 핸드오프 → [x] S6 TacticEdit + HUD
> - [x] **9단계 획득** (2026-10-13 완료) — spec `acquisition.md` §17. [x] A1 기반 → [x] A2 가챠 → [x] A3 영입(+A3.1·A3.2) → [x] A4 브리딩
> - [x] **10단계 보상/시즌** (2026-10-15 완료) — spec `rewards-season.md` §16. [x] R1 정산 코어(Opus 구현·리뷰 → CLI·스모크 통과) → [x] R2 결과 화면·통계·로비(Sonnet 구현·리뷰 → CLI·스모크 통과)
> - [~] **첫 플레이어블 프로토타입 통합 검증 (← 현재)** — spec `first-playable.md`. [x] 체크리스트 → [x] P0 → [x] 스모크 S1~S9 → [x] P-Visual(플랫 스포티: 방향안 → 스타일가이드 개정 → 전 화면 적용 + 영입 결과 리빌, 2026-10-20) → [x] 폴리시 범위 결정(Q3 종결, 2026-10-20) → [~] 캐릭터·배경 아트 확보(3D 캐릭터 = 아래 영웅 3D 비주얼 트랙, 배경·2D 카드 아트는 미착수)
> - [x] **영웅 3D 비주얼** — spec `hero-visuals.md` §15. [x] V0 Addressables → [x] V1 매치 모델+애니 → [x] V2 편성 무대 모델(2026-10-23, + 방향·링 깜빡임·구역 표시 자동 배치) → [x] P1 sim 투사체(2026-10-27) → [x] V3 투사체 뷰(2026-10-27)
> - [x] **스킬 시스템** — spec `skills.md` §16. [x] K1 sim 코어(2026-10-29) → [x] K2 데이터·UI·신규 영웅·돌연변이(2026-11-02) → [x] K3 애니·떠다니는 글자·자리 표시 VFX(2026-11-02)
> - [x] **팀 전술 재설계** (v1 완료 2026-11-21) — [x] 측정 도구 + 진영 편향 수정(2026-11-09) → [x] design 원칙 + 합격 기준 + 레버 후보(T1~T17) → [x] 기준선 재조정 `combat-baseline.md`(2026-11-10) → [x] Q7 레버 구조(안 B, 칸 2개) → [x] 기동 칸 측정(2026-11-11) → [x] 두 번째 칸 + 2칸 조합 측정, v1 목록 확정(2026-11-13) → [x] spec 전 결정(Q15·Q5·Q6) → [x] spec(2026-11-13) → [x] 구현(1단계 시뮬·데이터·조립 ✅ / 2단계 UI ✅, 2026-11-16) → [x] Play Mode 확인(A7) → [x] §12 재측정(K=1, 보존 대가 +10%, 2026-11-17) → [x] 상태 아이콘 줄(2026-11-18) → [⏸] 결사 보강(2026-11-18 보류) → [x] 근접 미러 원인 측정 + 진영 공정성(2026-11-20) → [x] 근접 미러 보강(강행군 상한 ×1.25, 2026-11-20) → [x] 방진 재측정(2/8, 2026-11-21) → [x] 일점사 재측정(+10, 2026-11-21) → [x] v1 수치 측정 종료(남은 약점 = Q-K ⏸ 플레이테스트)

## 막힘 / 미해결 질문
- **스킬 VFX 에셋 보류** (2026-10-29) — Buff Collection은 사용 가능, Fire Ball 02는 VFX Graph 패키지 필요, Fab 2종은 Niagara 전용이라 불가. **K3는 자리 표시 VFX로 완료**, 맞는 팩을 찾으면 카탈로그 칸만 채운다(spec ⏸Q9).
- **캐릭터·배경 아트 없음** (2026-10-20) — 로비·가챠 배경, 컬렉션 카드, 리빌 화면 모두 클래스색 + 실루엣 자리 표시. 게임처럼 보이는 데 가장 큰 영향(스타일가이드 §1·§12)
- **가챠 배너 썸네일·`PICK UP` 캡션** (2026-10-20) — 배너 버튼이 이름만 가짐 → 배너 데이터 + C# 필요
- **HUD 사선 모양** (2026-10-20) — uGUI는 SVG 불가라 직사각형. v2에서 Vector Graphics 패키지 또는 PNG 검토
- **집중 사격 연속 움찔 체감** (⏸ combat-baseline §12 Q6) — 원거리 여럿에게 맞을 때 계속 움찔. Play Mode 확인 후 판단.
- **공격 보호 비율 모션별 조정** (⏸ combat-baseline §13 Q8) — 공통 0.45. 어색한 모션이 보이면.
- **기준선 잠정 수치 재검토** (⏸ combat-baseline §11.5 Q3) — 이동 잠금 0.6초·뒷걸음질 ×0.6·근접 공격력 ×1.5·이속 표. 팀 전술 구현 후 Play Mode 확인 때. 2026-11-18 재측정: 11-10과 동일, 확정은 Play Mode 튜닝 때.
- **3라운드까지 가는 판이 드묾** (2026-11-18) — 프리셋 1·2 모두 2라운드 종료 95~98%. 라운드 길이·HP 이월 쪽 관찰 항목(⏸, 다시 볼 시점 = 지금(전술 측정 종료) — Play Mode 체감으로).
- **덱 리더 기능** (team-tactics ⏸ Q13, 2026-11-13 분리) — 덱 편성·저장·UI, 다른 전술·영웅 활용까지 걸린 독립 과제. 팀 전술은 막지 않음(v1 일점사 리더 = 라인업 슬롯 0). 디자인할 때 일점사를 덱 리더로 바꾸고 재측정.
- **결사 항전 약함 (A2 ❌)** (⏸ 2026-11-18 보류 — 사용자: 중요도 낮음. 다시 볼 시점 = 영웅 풀이 늘어 "튼튼한 캐리" 조합이 생길 때 또는 v2 밸런스 패스) (2026-11-17) — A1 3건 모두 "결사 < 보존". 가설: 결사에 맞는 캐릭터가 없음 → 조합 기준 측정(튼튼한 캐리 + 약한 지원 4) 먼저. → team-tactics Q-K(남은 약점 묶음, 플레이테스트)로 합침.
- **공용 토스트** (2026-11-21, UI — 별도 세션에서) — 편성 화면 `SetStatus` 문구 7종("저장했습니다." 등)이 아래 바 `status-label`에 떠서 전술 설명 레이아웃을 밀어낸다. `UI/Framework` `ModalLayer` 옆에 `ShowToast(text)`(화면 중앙, 몇 초 뒤 페이드아웃, 클릭 안 막음)를 두고 `status-label`은 없앤다. 스타일 가이드 "토스트는 공용 컴포넌트 하나"와 맞음. 스펙(meta-ui) 먼저. 정할 것: 표시 시간, 연달아 뜰 때 교체·대기, 실패 문구 색.
- **상태 아이콘이 합친 결과만 보임** (⏸ 2026-11-21 Play Mode) — 방진·일점사에서 리더는 −8% + 20% = +12%라 "받는 피해 증가"만 떠서 "리더는 방진이 안 걸렸다"로 읽힐 수 있다. 규칙(§9.2)대로이고, 원인 설명은 v2 백로그(길게 누르기)에 있다.
- **상태 아이콘 겹침** (⏸ Play Mode 2026-11-18) — 영웅이 몰리면 아이콘 줄이 겹침. 크기(칸 22, 배율 0.015)는 TODO 잠정.
- **테스트 동률 흔적 정리** (2026-11-20) — `FakeCombatContext` 동률 기준을 §6.8로, `NearestTie_BreaksByHeroIdAscending` 이름, HeroId 주석 6곳(HitStunTests, CombatProjectileTests:235, MatchStatsCollectorTests:282, MeleeGoldenTests:18/106, SkillSimTests:668). 다음에 해당 파일 손댈 때.
- **`HeroGrades.Of` 이관** (A1 리뷰 LOW, 2026-10-13 — 2026-11-19 메모에서 옮김) — 컬렉션·결과 화면이 등급 문자열을 직접 읽음(`CollectionCardBinder`, `RecruitResultScreen`, `BreedingResultScreen`의 `character?.Grade`). 다음에 해당 파일을 손댈 때 `HeroGrades.Of`로 이관.
- **스펙 동기화 점검** (⏸ 2026-10-13 메모에서 옮김, 다시 볼 시점 = 다음 스펙 정리 때) — genetics-breeding / hero-data-model / meta-ui / match-flow / migration §7 반영 여부 + UE 시절 스펙의 SUPERSEDED 표기(현재 2곳뿐).
- **터치 제스처 재검증** (⏸ 2026-10-07 메모에서 옮김, 다시 볼 시점 = 모바일 단계) — 편성 화면 하단 리스트의 스크롤 vs 드래그 구분.
- 인자 강도 공식 (α값 / 곡선 형태) — 전술 시스템 v2 utility 통합 시점
- 돌연변이 v1 강화 효과 구체 매핑 — EnhancedSkillTable 도입 시점
- MutationRate (잠정 0.4) 최종값 — 플레이테스트 튜닝
- 시뮬 틱 레이트 (잠정 20Hz) — 모바일 부하 검증 후
- 도트 데미지 간격 (잠정 0.5s) — 스킬별 다른 간격 필요 시 확장
- 배치 구역 형태 / 크기 — 잠정 직사각형 1/3, 검증 후
- 클래스 승급 시스템 디테일 — v2 후보 (TierLevel 자리잡기만)
- 사망 영웅 부활 / 공격 미스·크리티컬 / 버프·디버프 — 명세 단계
- 밴픽 디테일 (동기 PvP) — 별도 명세
- 방어자 setup 노출 범위 (비동기) — 잠정 전체 노출
- 방어 측 지형 요소 (v2 후보)
- **v2 출시 전 publisher 메일 확정 필요** — SURIYUN (Mega Monsters) + Batata Studio (POLY STYLE) UE 재사용 권리 서면 확인. 답변 못 받으면 자산 교체. ADR 2026-06-18 액션 아이템

## 활성 명세
- `docs/specs/enemy-preset.md` — 데이터 드리븐 TeamB preset mini-spec (2026-07-13 완료)
- `docs/specs/hero-visuals.md` — 영웅 3D 비주얼(모델·애니·투사체 뷰). V0·V1 완료(2026-10-23)
- `docs/specs/combat-projectile.md` — sim 투사체(도착 틱 데미지). P1 구현 완료(2026-10-27)
- `docs/design/02-systems/skills.md` — 스킬 design (2026-10-29)
- `docs/specs/skills.md` — 스킬 spec. K1 완료(2026-10-29), K2·K3 완료(2026-11-02)
- `docs/design/02-systems/team-tactics.md` — 팀 전술 원칙·합격 기준·레버 후보·원인 측정 기록(2026-11-09~10)
- `docs/specs/combat-baseline.md` — 전투 기준선 재조정 §1~§13 구현·검증 완료(2026-11-10)
- `docs/specs/team-tactics.md` — 팀 전술 2칸 spec. 1·2단계 + §12 재측정 + 상태 아이콘 완료(2026-11-18), 강행군 상한(2026-11-20), 방진 2/8(2026-11-21). 일점사 +10(2026-11-21)으로 v1 수치 측정 종료. 남은 약점 Q-K ⏸

## 미래의 나에게 메모
- **다음 세션 시작점 (2026-11-22)**: ➡️ 팀 전술 트랙 종료. 첫 플레이어블 통합 검증(`first-playable.md`)으로 복귀. 바로 할 후보: (1) 공용 토스트 — meta-ui 스펙부터, 정할 것: 표시 시간, 연달아 뜰 때, 실패 문구 색 (2) Play Mode로 전술 체감·3라운드 빈도 확인. 측정 실험은 더 하지 않는다(Q-K).
