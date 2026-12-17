# 진행 기록 아카이브 (세션 시작 때 읽지 않는다)

> `docs/progress.md`에서 옮긴 오래된 항목. 문구는 옮길 때 그대로 둔다. 필요할 때만 grep으로 찾아 읽는다.

## 현재 집중 작업 (moved 2026-11-19)

**(이전)** **팀 전술 2단계 완료** (2026-11-16) — 편성 화면 기동·운영 2칸 드롭다운 + 설명 + 유격 "(효과 적음)"(30초 창은 생존 원거리만) + 리더 왕관(전술 무관, 첫 영웅). 전투 화면 `TacticVfxView`(일점사 ▼, 보존 ◀◀/▶▶ 아이콘, 결사 원 맥동·번쩍임, 양 팀 리더 왕관). 드롭다운 목록은 패널 TSS가 `DropdownPopup.uss`를 불러와 테마 통일(ADR 2026-11-16). Play Mode 피드백 2회 반영, EditMode 1146 통과·실패 0. **다음 = §12 실제 코드 재측정(K = 1·2 비교, 시작 전 칸 수 다시 세고 예상 시간 알림).**

**(이전)** **팀 전술 구현 1단계 완료** (2026-11-13) — spec `docs/specs/team-tactics.md`(✅ Q15·Q5·Q6, Q-A~D). 시뮬·데이터·조립 구현(Opus 구현·리뷰) → EditMode 1127개 중 1115개 통과·실패 0(12개는 실험 건너뜀). 자세 삭제, 교전 거리 0.85 상수, 보존 동시 후퇴 상한(K) 추가. 스펙 우선 규칙 보강(CLAUDE.md, 2026-11-13). **다음 = 2단계(§8 편성 화면 2칸 UI, §9 전투 화면 효과 표시, Sonnet) → §12 실제 코드 재측정(K = 1·2 비교, 약 53분 + 19분) → Play Mode 확인(A7).**

**(이전)** **팀 전술 전제 — 전투 기준선 재조정 완료** (2026-11-10) — 측정 7차 + 경기 길이·스킬 계수 측정으로 원인 확정. 근접 0% 원인은 반응 표적 전환, 접근 중 무방비 피해, 근접 화력 부족, 짧은 교전 시간(1라운드 약 20초 전멸)이었다. spec `combat-baseline.md` §1~§13 구현·검증 완료. 규칙: 공격·스킬 후 0.6초 정지, Retreat 뒷걸음질 ×0.6, 대칭 맵 경계, 복수는 죽을 때까지 고정, 피격 경직(원거리 0.1초 / 근접 0.25초, 갱신 + 모션 재재생), 공격 모션 꼬리는 걷기로 블렌드(C). 데이터: HP ×6, 근접 공격력 ×1.5, 이속 "도적 > 전사 = 궁수 > 탱커 > 마법사·힐러", 스킬 계수 ×1. 결과: 근접 vs 원거리 혼성 67%, vs 궁수만 5 41%, 대등 미러 2라운드 약 90%, 압도 1라운드 종료 94~100%. Opus·Sonnet 구현·리뷰, EditMode 1056 통과, 골든 재캡처. **다음 = Editor 작업(Ground 스케일, Build Hero Animators) + Play Mode 확인 → 팀 전술 ❗Q7(레버 구조 A/B/C) → T1/T2/T5 프로토타입.**

**(이전)** **팀 전술 재설계 착수 — 측정 도구 + 진영 편향 수정** (2026-11-09) — `StanceImpactExperiment`(자세 3×3 × 매치업 × HP 배율)·`SideBiasExperiment`(거울 공정성)로 측정. 결론: 자세는 어떤 HP 배율에서도 방어 ≥ 균형 > 공격 → 의미 있는 선택이 아님. 조합(원거리 >> 근접)이 지배. 라운드 구조는 HP 배율로 조절됨(×3 → 시간 종료 87%). 실험 중 Flank 우회 방향의 진영 편향 발견·수정(HP×3 거울 34% → 52%, 골든 4개 재캡처, EditMode 1013 통과). **다음 = 팀 전술 설계 재작성 — "원칙 + 합격 기준" 섹션부터.**

**(이전)** **스킬 시스템 K1~K3 완료** (2026-11-02) — K3 매치 연출: 스킬별 애니(런타임 AOC, 스킬 상태 2개), 떠다니는 글자(피해·치명·회복·MISS·흡수·스킬 이름, 이벤트 1건당 숫자 1개), 자리 표시 VFX, 상태 오라(상태 기반 동기화), `SkillVisualCatalog`(Addressable). 스모크 피드백으로 글자 약 30% 축소, 관전 카메라 접근 한계 + 줌 토글(기본 전체 보기). Sonnet 구현·리뷰 → EditMode 1010 통과 + 스모크 통과. **다음 = 방향 결정.**

**(이전)** **스킬 시스템 K2(콘텐츠·메뉴) 완료** (2026-11-02) — 영웅 상세 스킬 칸 2개(강화 금색), 브리딩 스킬 출처 base Id 비교 + "돌연변이" 칩, 신규 영웅 6/7/8(획득 경로·적 프리셋 1 도발 전사), `HeroVisualEntry.Tint`, 돌연변이 확률 0.4% 활성. Sonnet 구현·리뷰 → EditMode 933 통과 + 스모크 통과. **다음 = K3(Sonnet 제안)** — 스킬별 애니(런타임 AOC)·떠다니는 숫자·자리 표시 VFX.

**(이전)** **스킬 시스템 K1(데이터 + sim 스킬 코어) 완료** (2026-10-29) — design `skills.md` + spec `skills.md`. 영웅당 스킬 2칸(유전/클래스, 별도 쿨다운, 둘 다 가능하면 유전 우선) · 효과 부품 6종(피해·회복·DoT·보호막·상태·도발) · 투사체 스킬은 도착 시 항상 폭발 · 회피 = 그 스킬 효과 전부 무효 · 상태 개수 제한 없음 · 자동/작전 슬롯 발동(슬롯에 있으면 자동 끔) · 아군 대상은 사거리까지 접근. 관찰자 `ISkillObserver`(+ 실제 HP 감소 `OnDamageTaken`), 스킬·DoT 피해 매치 통계 포함. 데이터 `SkillTable` 19행 + `HeroClassTable.ClassSkillId` + 작전 행동 6행. 스킬 없는 매치 비트 동일(근접 골든 무수정 통과), 스킬 골든 지문 2개 캡처. Opus 구현·리뷰 → EditMode 910 통과 + 스모크 통과. **다음 = K2(Sonnet 제안)** — 영웅 상세 스킬 표시 · 신규 영웅 6/7/8 + 색 틴트 · 돌연변이 확률 0.4%.

**(이전)** **영웅 3D 비주얼 트랙 V0~V3 완료** (2026-10-27) — KayKit 모델·애니(V1), 편성 무대(V2), sim 투사체(P1, 근접 비트 동일 실증), 투사체 뷰(V3: 풀·진행률 이동·라운드 종료 정리·무기 손 발사·Raise 제외). EditMode 813 통과 + 스모크 통과. **다음 = 첫 플레이어블 아트 트랙의 남은 항목(배경·2D 카드 아트) 또는 다음 기능 단계 결정.**

**(이전)** **영웅 3D 비주얼 V0·V1·V2 완료** (2026-10-23) — spec `hero-visuals.md` + `combat-projectile.md`. KayKit(CC0) 캐릭터·애니 반입 → Addressables 2.9.1 도입(`IAssetService`, 부팅 프리로드·영구 보유) → 매치 `HeroView`가 3D 모델 + Generic Animator(공격 2종 교대·피격·회피·사망 시체 유지·배속 연동) + 팀 링 + 무기 부착. 카탈로그 `HeroVisualCatalog`(Addressable, 주소 `HeroVisualCatalog`). ADR 3건. 리뷰 H1(같은 틱 상호 공격 시 피격이 공격 끊음) 수정. EditMode 771 통과 + 스모크 통과. + **V2 편성 무대 모델**(로비·전투 준비·드래그 미리보기, 상대 진영 바라보기, 팀별 링 높이, 원형 링, 구역 표시 자동 배치 — 로비 표시가 배율 있는 Ground 아래라 어긋나 있던 S4 버그 해결). EditMode 778 통과 + 스모크 통과. + **P1 sim 투사체 완료(2026-10-27)** — 원거리 = `SimProjectile`(발사 시 판정 굴림·도착 틱 데미지·고정 비행 틱·사망 타겟 헛방·라운드 종료 소멸), 관찰자 `OnAttackStarted`/`OnAttackResolved` 분리, `HeroClassTable.ProjectileSpeed`. 근접 골든(HEAD 비트 지문) 일치 = 근접 비트 동일 실증. EditMode 803 통과 + 스모크 통과. **다음 = V3 투사체 뷰.**

**(이전)** **UI 비주얼 트랙 "플랫 스포티(FM)" 전 화면 적용 완료** (2026-10-20) — "웹 페이지 느낌" 탈피. 진단 = UI Toolkit 한계가 아니라 아트 부재. 시안 비교(광택 / 플랫 v1·v2) → **플랫 v1 채택**(ADR 2026-10-19, 07-27 아트 방향 일부 대체) → 로비 시험 → 공용 부품(`Theme.uss` 잉크 띠 토큰·모서리 0·글꼴 Noto Sans KR Black + Barlow Condensed) → 컬렉션(카드 180×240 + 등급 테)·상세(2열) → 가챠(세로 배너 목록 + 배경 그림) → 영입·브리딩(슬롯 카드·배양 탱크) → 편성·매치 결과·팝업 → 매치 HUD(uGUI 빌드 시트, 사용자 수작업). 에셋 = Claude가 쓴 SVG(Unity 6.3 내장 가져오기, 흰색 한 장 + USS 색 입히기). **영입 결과 = 1명 리빌 화면 `RecruitResultScreen`**(acquisition §10.4a A5, ADR 2026-10-20 — 가챠는 그리드 유지). 사고: USS `+` 선택자 하나로 `Components.uss` 전체 무효 → 수정 + 적용마다 Editor 로그 확인 규칙. 스타일가이드 §7a·§13 갱신. EditMode 통과. **Q3 종결(I-1은 결함 아님, 밸런스는 스킬·팀 전술 후). 다음 = 캐릭터·배경 아트 확보(게임 느낌에 가장 큰 영향).**

**(이전)** **11단계 "첫 플레이어블 통합 검증" 스모크 완료** (2026-10-19) — spec `first-playable.md`. S1~S9 전 시나리오 통과(로비→덱 편성→매치→TacticEdit→결과·정산→로비 / 한번 더 / 준비 취소 / 획득→재편성 / 세이브 유지 / 반복 누수 / 입력 엣지). 이슈 3건: I-1(1라운드 전멸 → `DebugMatch` End Round Now로 우회, 밸런스 ⏸) · I-2🔴(Match 씬 `FormationField`가 `StageVisuals`에 붙어 TacticEdit 클릭 불가 → 이동 + 배선 가드) · I-3(TacticEdit 중 배속 버튼 잠금). P0: 시작 영웅 5명 + Save Tools(백업/복원/초기화). **다음 = 폴리시 범위 결정(⏸Q3) — 핵심은 UI 비주얼 트랙("웹 페이지 느낌" 탈피).**

**(이전)** **Unity 재구현 10단계 "보상/시즌/랭크포인트" 완료** (2026-10-15) — R1 정산 코어(판정→승점→Gold/Essence→RP→저장 1회, 로비 경유 매치만) + R2 UITK 결과 화면(통계·보상·한번 더) + 로비 RP 칩(하루 1회 예약, 1일 미만 카운트다운). **migration §7 재구현 10단계 전부 완료.** **다음 = 첫 플레이어블 프로토타입 통합 검증**(로비→매치→결과→로비 루프 + 폴리시).

**(이전)** **Unity 재구현 10단계 "보상/시즌/랭크포인트" 진행 중** (2026-10-14) — spec `rewards-season.md` 검토 완료(UE 대조표 21항목, Q1~Q7 결정, 차단 없음). design 개정(`combat.md` §10.2 정규화 승점 · §10.3 EssenceKey · `match-ui.md` §5.2 목업 09) + ADR 3건. 슬라이스 **R1 정산 코어**(Opus 제안) → **R2 결과 화면·통계·로비 표시**(Sonnet 제안). **R1 정산 코어 완료**(2026-10-15) — `SeasonService`/`MatchSettlementService`/`RankPointFormula`/`RewardTuning`/`RewardDataValidator`, `MatchOutcome`→Data·`MatchVerdict`→Meta, 컨트롤러 내 1회 보장(Begin 상태 가드), 로비 경유만 정산(Q4), 디버그 RP ±10/Zero/리셋. **다음 = R2.**

**(이전)** **Unity 재구현 9단계 "획득" 완료** (2026-10-13) — A1 기반(지갑·시계·RNG·시간 슬롯·재화 바) / A2 가챠(천장·10연 보장·데이터 검증기) / A3 영입(슬롯 카드 + 모집 팝업, 영웅 NEW 배지) / A4 브리딩(편성 팝업·부모 선택 모드·가계도 결과 화면, 카드 동작 공용 + 화면별 템플릿 — ADR 2026-10-13). 획득 3경로 + 재화 4종(에센스 다종) + 데이터 검증기 3종(임포트·부팅·배포 게이트). **다음 = 10단계 "보상/시즌/랭크포인트"**(매치 정산으로 재화 지급 — `DebugStarterTeam` 제거 검토 ⏸Q6).

**(이전) Unity 재구현 9단계 "획득" 진행 중 — A1(기반)·A2(가챠)·A3(영입) 완료** (2026-10-13). **A3 영입**: `RecruitService` + `RecruitDataValidator` + 영입 화면(슬롯 카드 3장 + 빈 슬롯 모집 팝업) + 영웅 NEW 배지(상세 열면 해제·모두 확인·로비 개수). 스모크 피드백으로 UI 2회 개정(A3.1→A3.2, ADR 2026-10-13). 수령·뽑기 커밋 예외 안전. **다음 = A4 브리딩**(슬롯 카드 + 교배 편성 팝업 틀로 spec §10.7 개정 먼저). 아래는 A2·A1 기록. **A2 가챠**: `GachaService`(직접 확률·60/120 천장·10연 보장·NEW) + 소환·결과 화면(`AcquireResultScreen` 영입 공용) + `GachaDataValidator`(임포트·부팅·배포 데이터 게이트 테스트). 영웅 세이브 즉시 미러 수정(가챠·스타터 영웅 누락 해소). 천장 폴백 = 보장 소모 + 매번 Error(ADR 2026-10-13). Opus 구현·리뷰 → CLI·스모크 통과. **다음 = A3 영입**(Sonnet 제안). 아래는 A1 기록. spec `acquisition.md`(UE 대조표 22항목 → 사용자 결정 반영, 차단 없음). 결정: 슬라이스 = 기능 단위 4개(A1 기반 → A2 가챠 → A3 영입 → A4 브리딩) / 스킵 통일(`ceil(남은h)×시간당 젬` → 즉시 완료+바로 수령) / 등급 단일 출처 = `CharacterTable.Grade` / 시작 버튼 = 하단 단일 + 첫 빈 슬롯 자동 / 픽업 카운터 = 가챠 결과가 픽업 캐릭이면 리셋 / **에센스 다종 데이터 정의**(design 개정, ADR 2026-10-12). A1 산출물: `IPlayerWallet`/`PlayerWallet`(전부 성공 또는 전부 실패 지불, `Changed(CurrencyId)`, 초기 지급은 에센스 테이블 없으면 전체 보류) · `IClock`/`OffsetClock` · `MetaRng`/`WeightedPick`/`SlotTimer`/`AcquisitionTuning` · 세이브 섹션 4개 · `CurrencyBar` + 로비 칩 · `DebugAcquisition`(재화 지급 / 시계 +1h·+24h) · CSV(`EssenceTypeTable` 신설, 풀 Grade 열 제거, 상수 3개) · asmdef Meta += Hero·Genetics. Sonnet 구현·리뷰 → CLI 전건 통과 → Play Mode 스모크 통과. **다음 = A2 가챠**(Opus 구현·리뷰 제안).

**(이전) Unity 재구현 8단계 "메타 UI" 완료 — S1~S6 + S4-0** (2026-10-12). **S6(작전 시간 + HUD)**: 라운드 사이 30초 TacticEdit 실구현 — 관전 카메라 그대로·생존 아군만 클릭 선택·카운트다운 = `MatchHud` 시간 칸(UE 결정 계승). 편집 **즉시 반영**(`ApplyPlayerTactics` → 순수 `MatchAssembler.ApplyTactics`, 조립과 같은 해석) → 만료 시 유실 없음. `EndTacticEdit` 상태 가드(준비 완료·만료 겹쳐도 1회). MatchEnd = 정규화 HP % 판정(`MatchVerdict`) + "로비로". `MatchHud` → UI 이관(git mv, GUID 보존). HUD↔UITK = UITK 위(PanelSettings 10). TMP 한글 = Noto TMP SDF fallback. Opus 구현 / Sonnet 리뷰(결정성 테스트 포함). ADR 2026-10-12. Play Mode 스모크 통과. **다음 = 9단계 "획득"**(가챠/영입/브리딩 슬롯 + 획득 UI + 재화바) — 착수 전 spec + UE 대조표 + 9단계 범위 결정. 아래는 S1~S5 기록. **S5(전투 준비 + 로비→매치 핸드오프)**: `MatchState.Formation` + `MatchEntry`(UI) + `MatchLauncher`(요청 수신/디버그 합성·`BattleStartGate`·조립 먼저 시도) + 전투 준비 모드(Match 실제 맵, 적 미리보기 = 실제 적과 동일 시드·위치, 탭 transient, 0명 거부, Esc → 로비 확인) + 작전 슬롯 8행·▲▼(UE 복원) + 빈 슬롯 비활성·행동 선택 시 자동 켜짐 + 하단 리스트 직접 드래그 스크롤(마우스·터치) + 편성 중 HUD 숨김. UE 대조표 선행 → Opus 구현/리뷰(결정성 유지 — 2행 vs 8행 전투 결과 동일 테스트). ADR 2026-10-08. Play Mode 스모크 통과. **다음 = S6**(TacticEdit 30초 + `MatchHud` UI asmdef 이관 + 로비로 버튼 — 착수 전 UE §14 대조표). 아래는 S1~S4 기록. 신규 spec `meta-ui.md`(v2 — 3D 편성 필드). 사용자 결정: 8단계 한 사이클 + 획득 UI(가챠/영입/브리딩/재화바)는 9단계로 / UITK 단일 UIDocument+ScreenStack+`UiScreenCatalog`(SO) / **편성 = 3D: 덱 편집은 로비 임시 평지 무대(로딩 0), 전투 준비·TacticEdit는 Match 실제 맵, 배치는 2D 저장 + 높이 배치 시 보정(`IGroundHeightSampler`)** / 프리셋 탭 3개 / 획득순 = `AcquiredAtTicks` / 한국어+Noto Sans KR / 영웅 상세 표시 전용 (ADR 3건 2026-09-30). **S1(비 UI 데이터·흐름)**: DTO(`DeckPresetData`/`LineupEntryData`/`TacticSlotData`/`MatchRequest`) + `SaveData` 프리셋 필드 · `IDeckPresets`/`DeckPresetService`(깊은 복사) · `LineupDefaults`/`PlayerZone`(Meta) · `SceneFlow`(Core) · `HeroInfo.AcquiredAtTicks` + `HeroCollection` 결정적 순서(단조 스탬프) · `CombatantFactory.ResolveTacticSlots/ResolveRole`(LoadAiData 공유, (SlotIndex,Id) 정렬) · `MatchAssembler.Build(lineup)`+`PickEnemyPreset`(기존 Build = AutoFill 경유, 결과 동일) · `SimWorld.FromWorld`/높이 오버로드 + `FlatGround`. asmdef App/Match/Tests += Meta. implementer/reviewer **Opus**(리뷰 BLOCKER/HIGH 0, MED/LOW 반영) → **CLI 컴파일+EditMode 전건 통과(exit 0)**. 관련 spec 동기화(hero-data-model/match-flow/combat-ai). **S2(UITK 기반 + 로비)**: Theme/Components USS · `ScreenController`/`ScreenStack`/`ModalLayer`/`ConfirmPopup`/`UiScreenCatalog`(SO) · **`UiRoot` = sealed 독립 컴포넌트 + `LobbyEntry`(sealed) 분리**(상속안 기각 — Unity 메시지 이름 호출로 파생 선언 시 기반 정리 누락, ADR 보강) · `LobbyScreen`(매치 시작 = SceneFlow 동작, 덱/컬렉션 = 로그 자리). Sonnet implementer/reviewer → CLI 통과 → 사용자 빌드시트(Lobby 씬·PanelSettings·카탈로그·Noto Sans KR) → **Play Mode 스모크 통과**(로비 표시 + Lobby→Match). **S3(컬렉션 + 영웅 상세)**: 카드 그리드(행 단위 가상화 ListView, 폭 따라 열 수) + 클래스/등급 필터 + 획득순/등급/세대 정렬(`CollectionQuery`, 안정 정렬) + **상세 = 오버레이 팝업**(`ScreenStack.Push(overlay:true)` 신설, ✕/배경/Esc 닫기) + 능력치 단색 막대(전체 최고값 대비) + 클래스 보정 막대(클래스 최고값 대비). 사용자 결정: 역할 3축·우성 표기 상세에서 제외(역할 = 프리셋 소속 / 우열 = 교배 시에만 의미). Sonnet implementer/reviewer → 스모크 피드백 2회 반영 → Play Mode 스모크 통과. **S4-0(정적 데이터 조회 일반화, S4 착수 중 발견)**: S4 작전 드롭다운에 조건/행동 전체 목록이 필요 → `IGameDataProvider` 타입별 getter 16개를 제네릭 3종(`GetRows<T>`/`GetById<T>`/`GetByKey<T>`, DTO 마커 `ITableRow`/`IIntKeyedRow`/`IStringKeyedRow`)으로 일괄 대체(사용자 결정, ADR 2026-10-06). 호출부 34곳 이전, 테스트 가짜 6개 → `FakeGameData`, 중복 키 비치명화. Opus implementer/reviewer(결정성 유지 판정) → CLI 통과. **S4(3D 편성 필드 + 덱 편집)**: `FormationField`/`FormationPawn`/`FormationStage`(로비 무대 X=+100, CM 우선순위 전환) + `FormationScreen` DeckEdit(하단 가로 보유 리스트 → 위로 드래그 = 실제 폰 미리보기 → 놓은 자리 배치 / 폰 짧은 클릭 = 컨텍스트 팝업(역할·작전) / 프리셋 탭·미저장 확인·저장 검증 / 머리 위 이름 라벨). 규칙: 구역 밖·리스트 위 드롭 = 제외, 겹침 = 가장 가까운 빈 자리(`Formation_MinSpacing` CSV 신규), 구역 밖 표시, 재배치 Esc = 원위치(ADR 2026-10-07). 순수 로직: `FormationMath`/`PressTracker`/`ListDragGesture`/`PopupPlacement`/`FormationDraft`. Opus implementer + Sonnet reviewer 4회. **스모크 피드백으로 UE `match-ui` §12~§14 확정 결정 6곳 이탈 발견·복원** → CLAUDE.md "Design cross-check before UI specs" 규칙 추가. UXML 주석 `--` → 빈 템플릿 사고 → `UxmlTemplateTests` + CLAUDE.md 메모. Play Mode 스모크 통과. **다음 = S5**(전투 준비 + 로비→매치 핸드오프 — **착수 전 UE `match-ui` 대조표 먼저**). 유의: PowerShell `& Unity.exe`는 대기 안 함 → `Wait-Process`로 판정.

**(이전) Unity 재구현 7단계 "유전 시스템(교배/발현)" 완료** (2026-09-29). migration §7 7단계. 신규 spec `genetics-breeding.md`(§2~§6 교배/발현/세대상한, 사용자 결정=돌연변이 구조완비·v1비활성). 데이터 모델(`AllelePool.Merge`/`HeroInfo`/`HeroGeneticInfo`/dominance POCO+CSV)은 3단계에서 완비돼 **무변경 재사용**. 산출: **`Genetics/`** 신규 6파일(순수 .NET·UnityEngine-free — 서버 권한 로직, v2 백엔드 이전 대비): `GeneticsRng`(xorshift128 Genetics 소유 — `CombatRng` 미참조, ADR 2026-09-11 도메인 경계) / `GeneticsEnums`(AlleleDominance+파서) / `GeneticsTuning`(ConstantTable 5키 조립 해석 + 테스트 주입 ctor) / `AlleleExpression`(가중 추첨 dominant3/recessive1, **AlleleId 정렬 후 정수 누적** + 돌연변이 후처리 rate=0 비활성) / `BreedingService.BreedChild`(**순수 static** — 검증→CharacterId 50:50→풀 merge→발현→부모 스냅샷→자식; 부수효과 0, 자원/쿨다운/슬롯/저장은 9단계 호출자) / `AssemblyInfo`(InternalsVisibleTo 테스트). **App**: `DebugBreed`(#if UNITY_EDITOR, ContextMenu 2개 Seed/Breed — `HeroFactory` 자체 시딩, Match의 static `DebugStarterTeam` 미참조). **CSV**: `ConstantTable` +5 유전 키(가중치 3/1·돌연변이 임계8·rate0·cap2). EditMode 신규 2묶음(AlleleExpression 8 + BreedingService 8) → **재임포트+컴파일+전건 통과(exit 0)** + **Play Mode 스모크 통과**(DebugBreed 교배→2세대 생성). implementer/reviewer **Opus**(결정성·발현 추첨 판단밀도) — 리뷰 BLOCKER/HIGH/MED 0. ADR 3건(GeneticsRng 도메인 소유 / BreedChild 순수함수 / 돌연변이 구조완비·비활성). CLAUDE.md Spec Checklist §5 개선(열린항목 ❗/⏸/✅ 태그, `- [ ]` 금지). 헤드리스 CLI 환경 이슈 2건 처리(샌드박스 case-sensitive→sandbox-off / abort 잔여 stale UnityLockfile 정리, 사용자 승인). **미커밋.** **다음 = migration §7 8단계 "메타 UI"**(UI Toolkit 컬렉션/덱빌딩/가챠/재화바 + 매치 HUD uGUI, 목업·스타일가이드 이식) — **로비 씬 신규 생성** 포함. 브리딩 슬롯(시간진행)·자원(골드/에센스)·가챠/영입 orchestration은 9단계. 인자 강도(전술 가중치)·발현 형질 전투 반영·돌연변이 활성은 v2. (아래 UE 진행 기록은 참조용 히스토리 — Unity 재구현은 이 문단이 롤링 최신 상태.)

## 최근 완료 (moved 2026-11-19)

- 2026-05-14: 프로젝트 스캐폴딩
- 2026-05-14: UE 프로젝트 초기 파일 추가 + Git 첫 커밋 완료
- 2026-05-14: 게임 개요 `00-overview.md` 작성 (가제 **Pedigree Tactics**)
- 2026-05-14: 유전 시스템 핵심 결정 합의
- 2026-05-15: 유전 시스템 §3 발현 규칙 (A) 이분법 + 가중 추첨 확정
- 2026-05-15: ADR 13건 정리
- 2026-05-15: `architecture.md` 업데이트
- 2026-05-15: 영웅 데이터 모델 도출
- 2026-05-15: 장비 시스템 자리잡기 `equipment.md` 신규
- 2026-05-15: 유전 명세 직전 결정 — N=4, 자원, 쿨다운 8시간, 인자 강도 원칙
- 2026-05-18: 영웅 데이터 모델 명세 §1 초안 작성
- 2026-05-19: 데이터 표현 규약 ADR + FParentSnapshot 단순화 ADR
- 2026-05-19: 영웅 데이터 모델 §1 C++ 구현 완료
- 2026-05-20: 명세 §2 교배 로직 작성 + ADR 2건
- 2026-05-21: 명세 §3 발현 + §4 CSV/GameData 작성, §2~§4 C++ 구현 완료
- 2026-05-21: §1~§4 완료 시점 archive
- 2026-05-22: 명세 §5 작성 + ADR 3건 + CLAUDE.md 룰 3건 + §5 C++ 구현
- 2026-05-22: §1~§5 완료 시점 archive
- 2026-05-26: **`docs/design/02-systems/combat.md` 신규 작성** — 자동전투/매치 시스템 디자인 (매치 흐름, 5명/매치, HP 누적, 자유 배치, 영웅 작전, 팀 전술, AI 패러다임, 클래스+역할, 보상)
- 2026-05-26: ADR 4건 추가 (자동전투 매치 본체 룰 / 비대칭 PvP 정보 흐름 / AI 패러다임 진화 / 영웅 작전 시스템)
- 2026-05-26: **combat.md 1차 개정** — 사용자 피드백 12건 반영 (포메이션 자유 배치, 팀 전술 시스템, 거리 기반, 도트 0.5s, 클래스 변경 등)
- 2026-05-26: ADR 4건 추가 (팀 전술 시스템 / 포메이션 자유 배치 / 클래스 명명+승급 / 승점 차등+시즌 보상)
- 2026-05-26: **combat.md 2차 개정** — 명명 정리 (Hero Role 판타지 톤, 팀 지침 판타지 표현, 클래스 5종 무기/스타일 기반 Warrior/Rogue/Archer/Mage/Healer, 가중 추첨 명시)
- 2026-05-27: **`docs/specs/combat.md` §1 신규 작성** (§1.1~§1.14) — 영웅 매치 인스턴스 + GAS 자리잡기, Stamina 폐기, 비동기 메시 로딩, Cheat_EndMatchNow placeholder
- 2026-05-27: ADR 1건 추가 (GAS 도입), CLAUDE.md 룰 2건 추가 (신규 UE 기술 추천 시 장단점 먼저 / 비동기 자산 로딩 원칙)
- 2026-05-27: 메모리 추가 — `feedback_ue_tech_recommendations.md` (UE 신규 기술 평가 패턴)
- 2026-05-27: **§1 C++ 구현 완료** — `Combat/` 폴더 신규 (HeroAttributeSet, MatchContext, CombatRng, CombatGameplayTags), AHeroPawn 본격 확장 (ASC + AttributeSet + SkeletalMeshComponent + IAbilitySystemInterface), LogCombat/LogMatch 추가, FantasyManager 모듈 StartupModule에 InitGlobalData, Build.cs에 GameplayAbilities/Tags/Tasks, .uproject에 GameplayAbilities 플러그인 활성화, 빌드 + 에디터 실행 성공
- 2026-05-28: ADR 2건 (매치 프레임워크 구조 + PvP 모드 통합 NetMode 자동 분기)
- 2026-05-28: **`docs/specs/combat.md` §2 작성** (§2.1~§2.14) — UMatchSubsystem / AMatchGameMode / AMatchGameState / AMatchSpectatorPawn / UAssetPreloadSubsystem
- 2026-05-28: §2 명세 다회 갱신 — TacticEdit Tick 누적 (Timer → Replicated 변수), preload API 미니멀화 + 영구 보유 정책, v2 백로그 spec 마지막 단독 섹션 분리
- 2026-05-28: CLAUDE.md "Documentation Conventions" 룰 추가 (v2 백로그 패턴)
- 2026-06-01: **§2 C++ 구현 완료** — Match/ 폴더 13파일 (Enums/Types/GameMode/GameState/SpectatorPawn/Subsystem/AssetPreloadSubsystem) + Cheat_EndMatchNow 실연결
- 2026-06-01: §2 디버깅 4건 — BindDynamic on Dynamic delegate / EndMatch broadcast 누락 / BeginPlay 흐름 누락 (BootstrapTestMatch 임시 stub) / 단계별 전이
- 2026-06-01: **정적 검사 도구셋 도입** (ADR 2026-06-01) — `.claude/agents/ue-cpp-reviewer.md` + `.clang-format` + `.clang-tidy`
- 2026-06-01: CLAUDE.md 룰 추가 — Static Analysis Tools 섹션 / reviewer 워크플로 / **Spec Writing Checklist** / **PIE Smoke Test**
- 2026-06-01: PIE smoke test 성공 — 매칭 stub → OpenLevel(Match) → BootstrapTestMatch → 라운드 → ForceEnd → 로비 복귀 + 보상 정산
- 2026-06-04: **§2 정식 흐름 보강 명세** — UMatchSubsystem ↔ AMatchGameMode 통신 = GameInstance 보관 (옵션 A) / Self-play 매칭 stub / 영웅 Pawn spawn 흐름. §2.13 해결 두 항목 제거. §1.6 위치 책임을 호출자(SpawnTeamPawns)에 위임 (Self-play 위치 충돌 fix)
- 2026-06-04: **§2.15 Spec Writing Checklist 5항목 정착** — 라이프사이클 / 이벤트 인벤토리 / 통신 패턴 / Mental Simulation / Open Questions. §3~§9 spec도 같은 패턴 마무리
- 2026-06-04: **§2 보강 C++ 구현** — AMatchGameMode (BootstrapTestMatch 제거 + InitializeMatch + SpawnHeroPawns + SpawnTeamPawns + TransitionToState FormationTacticSetup case + EndMatch Pawn TearDown) / UMatchSubsystem (Self-play stub + GenerateDummyHeroes_FromCharacterTable) / AHeroPawn (위치 책임 제거)
- 2026-06-04: 디버깅 — UHeroInfo full include 추가 (forward decl 컴파일 에러) + 위치 충돌 fix (§1.6 책임 이전)
- 2026-06-04: PIE 검증 성공 — 정식 흐름 + 양 팀 좌표 분리 (-1000/+1000)
- 2026-06-05: **§3 시뮬레이션 명세 작성** (§3.1~§3.16) — 시뮬 틱 30Hz / 도트 누적기 0.5s / 영웅 행동 사이클 / 기본 AI (kiting) / GAS 어빌리티 + GameplayEffect 패턴 / 데미지·미스·크리·버프·디버프 / 사망·부활. Spec Writing Checklist 두 번째 적용
- 2026-06-05: 디자인 §5.2 시뮬 틱 20Hz → 30Hz 갱신 (모바일 30fps 1:1 동기). §4.3 한쪽 전멸 시 매치 즉시 종료 명시
- 2026-06-05: **§3 C++ 구현 완료** — UCombatSubsystem / BehaviorEvaluator stub / UGameplayAbility_BasicAttack / ComputeAttackResult + ComputeAttackResultRaw (테스트 친화 순수 함수) / UGE_Damage / UGE_Cooldown_BasicAttack / UGameplayAbility_Resurrect 자리잡기. AHeroPawn 확장 (CurrentTarget / BasicAttackHandle / GiveAbility). FCombatRng::RollFloat 추가
- 2026-06-05: §3 reviewer fix 5건 — MatchContext.CurrentRound 갱신 / AttackRange fallback 400 / Resurrect 자리잡기 / NextDotApplyTime 안전장치 / 결정성 단위 테스트 3건 (Deterministic / DefenseReducesDamage / Critical)
- 2026-06-05: 빌드 에러 fix 2건 — `UPROPERTY(Category=...)` 노출 키워드 추가 (CurrentTarget) / `EAutomationTestFlags::ApplicationContextMask` deprecated → `EditorContext|ClientContext` 교체
- 2026-06-05: 디자인 모호함 해소 — 한쪽 전멸 시 매치 즉시 종료 (사망 영웅 부활 X, 남은 라운드 의미 없음). EndRound에서 IsAnyTeamWiped 체크 + MatchEnd 직행
- 2026-06-05: Automation 테스트 3건 통과 + PIE smoke test 성공 — 자동전투 → 사망 처리 → 전멸 시 즉시 종료 → 보상 정산 (Gold +100, 누적 10200)
- 2026-06-05: **§7 클래스 시스템 명세 작성** (§7.1~§7.11) — FClassData USTRUCT (Description 제거 — 디자이너 메모는 디자인 문서로 일원화) / ClassTable.csv 5 클래스 잠정값 (Warrior 200/0/5/1.5 / Rogue 150/5/15/1.5 / Archer 700/5/10/1.5 / Mage 800/0/10/1.5 / Healer 500/0/5/2.0) / CharacterTable ClassId 마이그레이션 / 미스율→회피율 전환 (HitChance 공격자 → EvadeChance Target). Spec Writing Checklist 세 번째 적용
- 2026-06-05: **§7 C++ 구현 완료** — FClassData / FCharacterData.ClassId / UGameDataSubsystem ClassTable 등록 / GetClassTagForId(FName) 본격 (TMap 매핑) / InitializeForMatch ClassData 사용 (AttackRange) / UGameplayAbility_BasicAttack.GetClassDataForPawn + ComputeAttackResult Target.EvadeChance + Instigator.Crit* / FCombatRng::RollEvade 추가 (RollHit 유지) / 단위 테스트 4건 (EvadeBlocksHit 신규)
- 2026-06-05: 빌드 fix — GetRow → GetRowByName 2곳 (FName ClassId가 GetRow<T>(int32) 시그니처와 불일치)
- 2026-06-05: Content/Data/ClassTable.csv 신규 + CharacterTable.csv ClassId 마이그레이션 (Warrior/Archer/Mage)
- 2026-06-05: PIE 검증 성공 — Archer 회피 5% / Mage CritChance 10% / Healer CritMul 2.0 차별화 작동
- 2026-06-10: **§5 PIE 검증 중 2건 버그 fix**
  - **(A) 자기 공격 버그**: `GetEnemyPawnsOf` / `GetAllyPawnsOf` 시그니처 `const FGuid&` → `const AHeroPawn*` 변경. Pawn 포인터 단위 팀 식별 — Self-play 스텁에서 HeroId 공유 문제 해소. `BelongsToTeam` 헬퍼도 동일 변경. 호출처 4곳 갱신 (ConditionEvaluator, ActionExecutor, BehaviorEvaluator::FindNearestEnemy, ConditionEvaluator::FindNearestAliveAlly/Enemy)
  - **(D) 영웅 이동 안 함**: `EvaluateHeroAction`에 사거리 체크 추가 — Target까지 거리 > AttackRange면 `CurrentTarget` 설정 후 `ApplyDefaultBehavior` fallthrough. 기존에는 사거리 무관 즉시 `ExecuteAction` 호출 → BasicAttack `Out of range, ending` 무한 반복
- 2026-06-10: **§4 BehaviorEvaluator C++ 구현** — utility 합산 + 가중 추첨 framework
- 2026-06-10: **§4 명세** — 3계층 utility 합산 (작전 슬롯 + Role + TeamInstruction) + WeightedPick. State Tree v2 백로그 결정
- 2026-06-12: **§5 영웅 작전 평가 명세 + C++ 구현** — FConditionEvaluator / FActionExecutor / ConditionTable / ActionTable / DefaultTacticTable. csv 3종 + Content uasset
- 2026-06-12: **§6 영웅 역할 (3축 Position/Target/Reaction) 명세 1차 작성** — Football Manager 3축 패턴 도입. 클래스 vs 역할 별개, Reaction 우선 override
- 2026-06-12: **§6 디자인 다회 라운드 + 1차 구현 + PIE 디버깅** — HoldLine 의미 (팀 보호 + 서브 딜), Retreat 의미 (사거리 stable zone), Healer Assistant deadlock 1차 발견
- 2026-06-15: **§6 5 vs 5 PIE 검증 + 디자인 fix 2건**
  - Retreat stable zone 축소 (0.85~1.05 → 0.95~1.00) — mirror 대치 deadlock 회피 (ADR)
  - Reaction 로그 이벤트 기반화 — type/target 변경 시점만 1회 (ADR)
  - LogCombatReaction/Role/Move/Damage 카테고리 분리
  - CharacterTable 5 vs 5 확장 (Rogue + Healer), DefaultHeroRoleTable.csv 신규
  - 5 vs 5 PIE 통과 — 27초 매치 종료, Team A 285.8 vs Team B 0 (이전 무한 대치 해소)
  - 단위 테스트 11건 (HeroRoleEvaluatorTest)
- 2026-06-15: §1~§6 archive snapshot — `docs/specs/_archive/combat-§1-§6-implemented.md`
- 2026-06-17: §1~§8 archive snapshot — `docs/specs/_archive/combat-§1-§8-implemented.md` (§8 보상 완료 milestone)
- 2026-06-18: §1~§9 archive snapshot — `docs/specs/_archive/combat-§1-§9-implemented.md` (combat.md 전체 완결 milestone, 커밋 d786474)
- 2026-06-17: **§9 csv 라인업 명세 작성** — §9.1~§9.13 (13 섹션). 11개 csv 카탈로그 + RowName int32 정책 (ConstantTable FName 예외) + Hero/Tactic 접두 USTRUCT 가이드 + csv 컨벤션 + 다국어 v3+ Hybrid 결정 + Migration Plan
- 2026-06-17: **§9.11 Migration 실행** (ue-cpp-implementer + reviewer)
  - A: PascalCase 통일 — personality_dominance/skill_basic_dominance → PascalCaseTable
  - B: USTRUCT 3건 rename — FClassData/FActionData/FConditionData → FHeroClassData/FTacticActionData/FTacticConditionData
  - C: csv 5개 RowName int32 — HeroClassTable/DefaultHeroRoleTable/MatchRewardTable/SeasonRewardTable/DefaultTacticTable
  - D: Lookup 헬퍼 변경 — FindHeroClassByClassId/FindHeroRoleByClassId/FindMatchReward (MakeRowName 제거 → 컬럼 기반 linear scan)
  - E: SeasonRewardLookupTest in-memory RowName 갱신
- 2026-06-17: 빌드 fix — SeasonSubsystem.cpp SaveSlotName Unity build 충돌 (anonymous namespace로 해결)
- 2026-06-18: **§9 PIE 검증 통과** — 11개 테이블 로드 OK / lookup 정상 / 매치 보상 정산 정상 / RankPoint floor 작동 / dead 자산 5개 사용자 삭제
- 2026-06-18: decisions.md ADR 추가 — "csv 라인업 컨벤션 + RowName int32 정책" (ADR 2026-05-19 데이터 표현 규약 보강, ClassId FName 예외 명시)
- 2026-06-18: **C1 PlayerController/GameModeBase 자리잡기** — AFantasyManagerPlayerController (CheatClass = UGeneticsCheatManager) + AFantasyManagerGameModeBase (PlayerControllerClass 등록) 신설. DefaultEngine.ini GlobalDefaultGameMode 설정. AMatchGameMode 생성자에 PlayerControllerClass 통일
- 2026-06-18: **Unity build 심볼 충돌 근본 fix** — Save/SaveConstants.h 공유 namespace (FantasyManagerSave::SlotName / UserIndex) 도입. PlayerInfo/Season/BreedingSlot/HeroCollection 4개 subsystem의 도메인별 static const 일원화. 이전 anonymous namespace 임시 해결책 제거
- 2026-06-18: **C1 PIE 검증 통과** — Cheat_AddGold 콘솔 동작 확인 (CheatClass 활성)
- 2026-06-18: **player-controller-bootstrap.md spec 신규 (retroactive)** + ADR 2026-06-18 "PlayerController/GameModeBase 자리잡기" 추가 — 절차 보강 (작업 후 spec/ADR 둘 다 작성)
- 2026-06-18~24: **B (캐릭터 + 환경 자산 정비)** — Unity Asset Store Mega Monsters Pack 16종 + POLY STYLE Platformer import. 5종 매핑 (Dragon/Vegibi/Magictree/Snake/momo). 머터리얼 매핑. Match_Default 환경 배치 + 쿼터뷰 카메라
- 2026-06-18~24: ADR 3건 (2026-06-18 Unity 자산 v1 placeholder + publisher 확정 / 2026-06-19 자산-level 정상화 → 2026-06-23 csv MeshScale 컬럼 supersede)
- 2026-06-24: **시각화 보강** — AHeroPawn::OnDeath (사망 hide, v2 anim 자리) / FaceDirection (Yaw 회전 헬퍼) / UCombatSubsystem::MovePawnTowards (이동+회전 통합 헬퍼, 7곳 통합) / ExecuteAction Target Facing. combat.md §3.5 + §3.11 명세 보강, architecture.md AHeroPawn + UCombatSubsystem 항목 갱신
- 2026-06-24: **회전 lerp** — FaceDirection 시그니처에 DeltaTime 추가, ConstantTable `Hero_TurnSpeed_DegPerSec=720` 키 추가. MovePawnTowards + ExecuteAction Target Facing이 SimTickInterval 전달로 부드러운 회전
- 2026-06-24: **Reaction Target Lock** — 사거리 밖 Reaction trigger 매 시뮬 틱 재평가로 target 진동 (mirror 대치 시 33ms 간격 좌→우 회전 펄럭) 해소. AHeroPawn에 ReactionLockedTarget / UntilTime / Duration 멤버 + FHeroRoleEvaluator::GetReactionAction에 Lock 로직. ConstantTable `Reaction_Lock_Duration_Seconds=1.0` 키. combat.md §6.5.2 명세 보강
- 2026-06-24: **회전 lerp fine-tune** — FaceDirection DeltaTime 인자 + RInterpConstantTo. ConstantTable `Hero_TurnSpeed_DegPerSec=360` (720→1440→360 정착)
- 2026-06-24: **v1 시각 진동 한계 인정** — Retreat alternation의 본질 = 매 시뮬 틱 Direction 재계산 패턴 (게임 표준 명령 기반 이동 vs v1 구조 차이). v2 NavMesh + AAIController + State Tree 본격 도입 시 자연 해소. combat.md §3.5 v1 한계 + v2 fix 액션 박음
- 2026-06-25: **Meta_Default → Lobby_Default rename + "메타" 용어 통일** (ADR) — C2 작업 중 이름 모호함 지적 → 업계 패턴 (롤/디아블로/모바일 가챠) 따라 Lobby로 통일. Match_Default와 일관 `_Default` 접미. Source/Config 일괄 갱신 + 현재 docs 메타 용어 정리 (archive 4 파일은 불변 정책 보존). "메타 게임" / "메타 사이클"은 게임 디자인 용어로 유지
- 2026-06-25: **C2 Enhanced Input + Common UI 자리잡기 완료** — 신규 UI C++ 4종 (AFantasyManagerHUD/UHUDLayoutWidget/UPlayerInfoWidget/ULobbyMenuWidget). HUDLayout UUserWidget 패턴 (Lyra 일관). PlayerInfoSubsystem delegate (모든 변경 경로 Broadcast). IMC_Lobby/IMC_Match + IA_ToggleSpeed. BP child + WBP 자산. PIE 통과 (Cheat_AddGold delegate 갱신 + 매치 시작 button RequestMatchmaking 실 동작)
- 2026-06-26: **UE 5.7 → 5.8 마이그레이션 + Epic 공식 Unreal MCP 도입** (ADR) — Target.cs V6→V7 + Unreal5_7→Unreal5_8 (warning-as-error 우리 코드 다 통과). Common UI 호환 보강 (DefaultEngine.ini GameViewportClientClassName=CommonGameViewportClient). Unreal MCP 활성화 + `.mcp.json` 자동 생성 (localhost:8000/mcp). 빌드/PIE 통과. **현재 MCP toolset 매우 제한** (`AgentSkillToolset` 1개) — Blueprint/UMG/Material 생성 도구 없음. 본격 자동화는 Epic 추가 toolset 출시 또는 비공식 MCP 도입 시점 (별도 사이클)
- 2026-06-16: **§8 보상 시스템 명세 작성** — §8.1~§8.15 (15 섹션, Spec Writing Checklist 적용). 디자인 결정 7건: 점수 매치 종료 시 1회 / 선형 공식 + Wipe Bonus ±2 / MatchRewardTable PvPMode × Outcome / SeasonRewardTable csv first-match / 시즌 종료 보상 v2 서버 권한 / HandleMatchEnded hook / ConstantTable 키
- 2026-06-16: **§8 C++ 구현** (ue-cpp-implementer 위임) — USeasonSubsystem 신규 (GameInstanceSubsystem) / FMatchRewardData + FSeasonRewardData USTRUCT / UMatchSubsystem::ProcessMatchRewards 5단계 흐름 / AMatchGameMode::ComputeResult Wipe 플래그 + MaxPossibleScore / ConstantTable 4 키 / 단위 테스트 8건
- 2026-06-16: **§8 reviewer fix 4건** — MaxPossibleScore 정확한 정규화 분모 (이전 TeamAHP+TeamBHP 근사 10배 inflated 버그) / FMatchResult.RankPointDelta populate (Broadcast 누락) / OnRankPointChanged delegate stub 추가 / SeasonRewardLookupTest 시나리오 7 수정 (T10 매칭 누락)
- 2026-06-17: **RankPoint 영속화 + baseline + floor (C 옵션)** — SaveGame에 SeasonId/SeasonRankPoint 추가 (PlayerInfo 패턴 미러) / baseline 1000 (Match_RankPoint_StartingValue ConstantTable) / floor 0 (FMath::Max) / SeasonId mismatch 시 baseline 리셋 / AddRankPoint 끝에 자동 SaveToFile
- 2026-06-17: **§8 PIE 검증 통과** — Wipe Bonus +2/-2 정확 / 영속화 (994→Restore→+3=997→Restore=997) / baseline 1000 / floor 0 (cheat -995 → 5 → -3 → 2 → -3 → 0 clamped) / Cheat_AddRankPoint dead (CheatClass 미설정, 다른 cheat와 동일 패턴 유지)
- 2026-07-01: **매치 UI (A) 자리잡기 완결** — docs/specs/match-ui.md 신규 + design 개정 + 신규 C++ 위젯 (MatchHUDWidget/MatchHUDLayoutWidget/HeroHealthBarWidget/MatchEndWidget) + BP_HeroPawn_* 5종 + BP_MatchHUD/BP_LobbyHUD + AMatchHUD/ALobbyHUD 분리. GetWinningTeam 정규화 % + MaxRounds ConstantTable 연동 + reviewer BLOCKER fix 3건
- 2026-07-03: **Lobby/Match HUD 이름 컨벤션 정리** — UHUDLayoutWidget→ULobbyHUDLayoutWidget / UPlayerInfoWidget→ULobbyPlayerInfoWidget / AFantasyManagerHUD orphan 삭제 / MatchHUDLayoutWidget에 MatchHUDWidget BindWidget 붙박이 (Lobby PlayerInfoWidget 패턴 대응)
- 2026-07-03: **HealthBar 자리잡기 fine-tune** — Screen Space 전환 + SetUsingAbsoluteScale + InitializeForMatch에서 mesh scale로 나눈 auto position 계산 (world 300cm 통일)
- 2026-07-03: **결과 창 보상 표시 fix** — ProcessMatchRewards가 Result.GoldReward/EssenceReward 채움 + AMatchHUD가 UMatchSubsystem::OnMatchEnded 리슨 (완성된 Result 담김)
- 2026-07-03: **5개 WBP 로직 C++ 마이그레이션** — BindWidget + SetText/SetPercent + OnClicked 자동 바인딩. HeroHealthBar/MatchEnd/MatchHUD/LobbyPlayerInfo/LobbyMenu. ADR 2026-07-03 "UI 로직 C++, WBP는 layout만" 실제 적용
- 2026-07-03: **배속 시뮬 결정성 위반 발견** — 1x/4x 매치 결과 갈림 (1x Round 1에서 wipe → 매치 종료 / 4x wipe 못 만듦 → Round 2 진행). 원인: raw delta 방식 SimulateTick, tick당 이동 거리가 4배 커져서 range 경계 discretization. v2 최우선 백로그로 등록 (Fixed-timestep loop). ADR 2026-07-03
- 2026-07-03: **v1 매치 = AsyncPvP** — 로비 매치 시작 button을 SyncPvP → AsyncPvP로 전환. 배속 UX 개선. v2 실제 동기 PvP 도입 시 UI 분기 추가
- 2026-07-03: **match-ui §1~§8 archive snapshot** — `docs/specs/_archive/match-ui-§1-§8-implemented.md` ((A) 자리잡기 §1~§8 완결. §7 Screen Space 방향 전환 반영, §6 Death Anim 자산 재임포트 미완 마커 명시)
- 2026-07-06: **배속 결정성 gross fix** — 진짜 원인 재진단(GAS 쿨다운 GE 월드시계 감소, 이전 "이동 discretization"은 오진 — SimulateTick엔 이미 fixed sub-tick loop 존재). BasicAttack 쿨다운을 AHeroPawn sim-tick 구동으로 전환(`StartBasicAttackCooldown`/`TickCooldowns` + `State.OnCooldown` Loose 태그) + `Combat_BasicAttack_Cooldown_Seconds` ConstantTable 키. ue-cpp-reviewer 통과 + `ActivationBlockedTags=State.OnCooldown` 방어 보강 + 빌드 성공. PIE: 라운드 넘어감 해소 확인(bit-identical은 아님 — 프레임 단위 라운드종료 체크 + float 누적 잔여). ADR 신규(기존 2026-07-03 오진 ADR supersede) + 축약 주석 일괄 정리

- 2026-07-06: **5개 WBP Editor 정합성 마무리 확인** — WBP_HeroHealthBar / WBP_MatchEnd / WBP_MatchHUD / WBP_LobbyPlayerInfo / WBP_LobbyMenu 전부 컴파일 경고 없음 (BindWidget 이름 일치 + 구 Event Graph 노드 삭제 완료). 2026-07-03 UI 로직 C++ 마이그레이션 완결
- 2026-07-06: **매치 UI (B) 명세 §12 신규** — 옵션1 transient(pawn=저장소) / spawn-on-select / TeamB=클래스 Default / 라인업 ≥1명 Ready / 드래그 선택. ADR 신규(저장 모델). design/spec drift 정정((B)/(C) 라벨)
- 2026-07-06: **매치 UI (B) 슬라이스 1 완료** — FormationTacticSetup 상태 정지 + 라인업 드래그 선택 + Ready → RoundInProgress. 신규: AMatchGameMode 라인업 API(AddHeroToPlayerLineup/ConfirmFormationAndStart/bAutoReadyFallback) / AMatchHUD OnMatchStateChanged 리슨(+ race catch-up) / UFormationTacticSetupWidget + UHeroListEntryWidget. ue-cpp-implementer+reviewer, 수정 3건(race / 드래그 감지 NativeOnMouseButtonDown DetectDrag / Build.cs Slate·SlateCore). **UListView 전환**(엔트리 가상화, 대량 컬렉션 대응, IUserObjectListEntry). WBP 2종 + 드롭 hit-test 배경. PIE: 드롭→Ready 통과
- 2026-07-06: **Cheat_AddHero / Cheat_AddStarterTeam 신규** — 가챠/영입 stub이라 컬렉션에 첫 영웅 넣는 정식 경로 없었음(예전 PIE는 더미 fallback). InitializeFirstGen+AddHero+Save 위임. SaveGame 영속(Gold와 동일 슬롯)
- 2026-07-06: **환경 발견** — 이 UE 5.8은 UBT.exe 직접 실행이 .NET 10 요구(시스템 8/9만)라 실패 → genfiles는 번들 dotnet(`Engine\Binaries\ThirdParty\DotNet\10.0`)으로 UBT.dll 실행해야 함. 빌드는 Build.bat이 알아서 처리. 에디터 열려 있으면 DLL 잠금으로 링크 실패(닫고 빌드)
- 2026-07-06: **매치 UI (B) 슬라이스 2 완료** — Hero Detail Panel(역할 3축 dropdown + 작전 슬롯 Condition/Action dropdown + ▲▼ 순서) + TacticSlotRow. 편집값은 pawn TacticSlots/HeroRole 직접(옵션1). **필드 pawn 클릭 선택**(GetHitResultUnderCursorByChannel + AHeroPawn mesh 콜리전 QueryOnly/Visibility). **컨텍스트 팝업**: 선택 전 숨김 → 영웅 옆 팝업 + **flip/clamp**(오른쪽 짤림→왼쪽 반전, 상하 짤림→뷰포트 clamp). 드롭 자동선택 제거(클릭 시에만). ue-cpp-implementer+reviewer, 수정: bShowMouseCursor `#if PLATFORM_DESKTOP`(PC+모바일 분기) / C4458(Slot 명명) / 앵커(0,0) 강제. PIE: 팝업 위치 + 편집 확인
- 2026-07-06: **리스트 배치됨 표시 + 중복 방지** — `AMatchGameMode::IsHeroInLineup` + `DeployedIndicator`(BindWidgetOptional) + RegenerateAllEntries. 같은 영웅 중복 배치 거부
- 2026-07-06: **작전 슬롯 8개 패딩** — DefaultTacticTable csv가 클래스당 2행뿐 → `LoadDefaultTactics`가 빈 슬롯(FTacticSlot 기본)으로 8개까지 패딩. 빈 슬롯은 evaluator가 `!IsValidAction`으로 skip → 시뮬 무영향, UI만 8행
- 2026-07-09: **매치 UI (C) 완결** — spec §13 정식 승격 + ADR 2건(전장 드래그 배치 / head HP 시각). 전장 드래그 자유 배치(deproject → 지면 교차 → 배치구역 **검증-취소**, clamp-on-drop 폐기) + 재배치 드래그 + 고스트 프리뷰(raw-follow) + head HP 본격(팀색 A/B + 클래스색 + `ClassColor`/`ClassIcon` 컬럼 + 아이콘 async). MatchGameMode(`IsInPlayerZone`/`ResolveSpawnClass` 추출/배치구역 인디케이터) / FormationTacticSetupWidget / HeroHealthBarWidget(`SetupVisual`) / HeroPawn(`bIsTeamA`+이름 fallback). ue-cpp-implementer+reviewer 3사이클, 빌드 5회 green
- 2026-07-09: **§13.12 Open Q 5건 결정** — clamp=전체전장 2/5(X∈[−1000,−200]) / 아이콘 임시 스프라이트 매핑(sword/key/star/papyrus/heart) / 고스트 불투명 / TeamB 고정+데이터드리븐 preset 후속 / drag threshold PIE
- 2026-07-09: **PIE 피드백 반영 (spec §13.13)** — 이름 fallback(빈 DisplayName→CharData→HeroId) / 2D 드래그 비주얼 제거 / 고스트 raw-follow / 드롭 검증-취소 / 배치구역 반투명 plane 인디케이터. 2차: 커서-고스트 어긋남 `AbsoluteToViewport` 역투영 정정(`DeprojectMousePositionToWorld`는 드래그 중 슬레이트 캡처로 실패 회귀). 머티리얼 Substrate→Additive. 에디터 작업(WBP/머티리얼/csv/BP)+PIE 사용자 완료
- 2026-07-09: **CLAUDE.md "단계마다 확인" 룰 추가** — 플랜/질문 승인=접근 승인일 뿐, spec 작성 후 리뷰 대기 후 구현. 자동 빌드는 유일 예외 명시. 메모리 `feedback_check_in_each_phase` 저장 (실제 날짜 2026-07-10, 세션 표기 07-09 유지)
- 2026-07-10: **match-ui §1~§13 archive snapshot** — `docs/specs/_archive/match-ui-§1-§13-implemented.md` ((A)§1~§11 + (B)§12 + (C)§13/§13.13 완결 milestone. 직전 스냅샷은 §1~§8(A)뿐)
- 2026-07-13: **매치 UI §13.14 완결** — 고스트 폐기 → 신규·재배치 원본 pawn 드래그 통일(GameMode 드래그 상태 DraggingPawn/bDraggingIsNew + API 5종 BeginNewPlacementDrag/BeginRelocateDrag/UpdateDragPosition/CommitDrag/CancelDrag). ue-cpp-implementer+reviewer(use-after-destroy BLOCKER fix)+빌드+PIE. 후속: 재배치 배치불가 드롭/ESC = 라인업에서 빼고 삭제(신규 파괴와 일관, RelocateStartPos 폐기). ADR 2026-07-10(고스트 폐기)+재배치=삭제 트레이드오프
- 2026-07-13: **데이터 드리븐 TeamB preset (EnemyPresetTable) 완료** — mini-spec `enemy-preset.md` 신규 + ADR. 스키마 확정 다회 반복(N행→1행, 좌표 자동→preset 지정, 역할 3축 포함) 후 ue-cpp-implementer+reviewer(BLOCKER 0)+빌드 green+PIE 통과. 신규: `FEnemyPresetData`(flat 30필드, enum 역할) / `FHeroRoleAssignment` 헤더 추출(Combat/) / `LoadEnemyPreset(MatchSeed)` / `EnemyPresetTable.csv`(preset 2종). 수정: `FDefenderSetup` 3축 개정 / `ConfirmFormationAndStart` preset 로드+fallback / `SpawnTeamPawns` 좌표 분기 / GameDataSubsystem 등록. 사전 검증으로 `FHeroRole`→`FHeroRoleAssignment` 오타·`HeroRoleIds` 이중존재·역할 enum 자동변환 정정
- 2026-07-14: **match-ui §1~§13.14 archive snapshot** — `docs/specs/_archive/match-ui-§1-§13.14-implemented.md` (§13.14 배치/재배치 원본 pawn 통일 + 재배치=삭제 완결 milestone. 직전 스냅샷 §1~§13(2026-07-10)은 §13.14 미포함)
- 2026-07-15: **매치 UI §14 TacticEdit (Screen 3) 완결** — (B) 슬라이스 3. FormationTacticSetup에 모드 플래그(`EMatchSetupWidgetMode` Setup/TacticEdit) + `AddWidget` InitFunc 주입. TacticEdit 모드 = 배치/라인업/재배치 드래그 비활성 + 필드 클릭 즉시 선택 + Ready 조기종료(`EndTacticEdit`). 카운트다운 소스 = Option B 델리게이트(GameState `OnTacticEditElapsedChanged` 신설 + GameMode Tick broadcast, 라운드 타이머와 동형), 위치 = **MatchHUD `Txt_Time` 재활용**(FormationTacticSetup 얹으면 헤더 겹침 → PIE 후 정정). 더블 Ready/timeout 가드(`EndTacticEdit` 상태 가드 + Btn disable). ue-cpp-implementer×3 + reviewer×2, ADR 2026-07-15. **WBP 작업 0**(Txt_Time 기존). 구현+리뷰+빌드+PIE 통과, 커밋 완료(`b6a080e`/`a0655b9`)
- 2026-07-16: **영웅 획득(가챠/영입) design→spec→구현 완결** — 새 메타 시스템(design `hero-acquisition.md` + ADR 2건 + spec). 가챠=캐릭터 직접 확률(2단계 폐기)·별도 풀·배너(공유 천장 60 SSR/120 rate-up)·1·10뽑+SR보장·`UGachaSubsystem`. 영입=태그(클래스+성격) 편향 단일 추첨 + 등급 편향 랜덤 대기시간(`RecruitTimeTable`, "플레이어 시간선택=고등급"은 가짜선택이라 폐기 후 시간을 결과로 반전)·브리딩 슬롯 미러 `URecruitSlotSubsystem`·SpeedUp 즉시완료+자동획득. 화폐=`UPlayerInfoSubsystem`에 Gem/GachaTicket 확장(Gold 미러). 공용 `CreateFirstGenHero` 추출. 슬라이스 1~5 + rework + csv 5종. implementer/reviewer 반복, 리뷰 실버그 6건 + 빌드 에러 2건 수정, 빌드 green + PIE 통과. WBP 다수(사용자). **커밋 완료**(aae5606/188111f/27df022)
- 2026-07-21: **메타 사이클(로비) design 완결** — `meta-cycle.md` 신규(코드 없음, 문서만). 로비 = **flat 버튼 유지**(하단 탭바 검토 후 기각, 5+덱=6버튼) / 덱 = **스테이지 분리**(20 로스터·밴픽 = v2 동기 PvP 메뉴 소관, v1 = 프리셋) / **덱빌딩 = 라인업+배치+전술 통째 프리셋 3개**(⚠️ **배치 포함** — match-ui 2026-06-30 "배치 제외" supersede, "배치까지 해둬야 전략 완성") + **FormationTacticSetup DeckEdit 모드 재활용**(TacticEdit 모드 패턴 확장) + **배틀필드 편집 맵 open**(⚠️ match-ui "Lobby UI만" supersede, Match_Default 재사용 잠정) / 매치 진입 = **최근 프리셋 기본 + 교체 UI 상시**(강제 자동 아님) / **화면별 재화 HUD**(상시 전체 바 폐기). v1 스코프 = 컬렉션 뷰 + 덱빌딩 + 재화 HUD, 브리딩=버튼 stub, 상점=v2. 사용자 결정 2회 반영 개정. **match-ui.md §7 정합성 정정**(supersede 마커) + **decisions.md ADR 1건**(포괄) + progress 갱신
- 2026-07-21: **덱빌딩+컬렉션 spec 작성** — `docs/specs/meta-cycle.md` 신규(§1~§14 + Spec Writing Checklist 5항목 + 슬라이스 5개). 아키텍처 결정: **전용 경량 맵 + `ADeckEditGameMode : AMatchGameMode` 상속**(사용자 지적 — Match_Default 재사용은 분기 끼고 로딩 무거움) / 프리셋 3개 통째 / **등급 소스 = `CharacterTable.Grade` 단일**(가챠·영입 풀 테이블에 두는 건 부자연, 브리딩 영웅은 발현 외형 등급) / 획득순 = `Hero.AcquiredAt` 신규 / 미저장 전환 확인 팝업. 스펙레벨 ADR 1건
- 2026-07-22: **슬라이스 1~3 구현** — 데이터/영속(`FDeckPreset`/`FDeckHeroEntry`/`UDeckPresetSubsystem` + SaveGame 필드 + `FCharacterData.Grade` + `Hero.AcquiredAt` + round-trip 단위테스트 통과) / `ADeckEditGameMode`(상속, 매치 코드 분기 0) + `EMatchSetupWidgetMode::DeckEdit` + `LoadPresetIntoLineup`(부모 공유) + `SaveFormationAsPreset` + 로비 `Btn_Deck` / 매치 진입 최근 프리셋 자동로드 + 3슬롯 교체 + `UConfirmPopupWidget`(bDirty). 리뷰 fix 2건: zone 상수 공용 헬퍼(MED), **deck-edit 프리셋 로드 순서**(HIGH — 비어있지 않은 프리셋 재편집 시 UI stale). 빌드 fix: Unity 심볼충돌·C4458·`TArray<T*>::Sort` predicate·bare UPROPERTY Category
- 2026-07-23~24: **슬라이스 4~5 + PIE 피드백** — 컬렉션 뷰(필터 클래스+등급 / 정렬 획득·등급·세대 / 상세·가계도 / 클래스색 틴트 + 아이콘 async) / `UCurrencyBarWidget`(`DisplayedCurrencies` 지정 표시, **Essence 추가**, **컨테이너 단위 숨김**) / csv 2건(CharacterTable `Grade` 전부 N placeholder + ConstantTable `Deck_MaxPresets=3`). PIE fix: 덱빌딩 매치 HUD 헤더 숨김 + `Btn_Close`(저장 없이 종료) / 팝업 재활성화 시 상태 리셋 방지(`bEntryInitialized`) / CommonUI focus target + 입력 config(Menu+NoCapture)
- 2026-07-24: **위젯 delegate 라이프사이클 버그 규명 + 일괄 정리 (ADR)** — "두 번째 팝업부터 클릭 무반응(호버는 정상)"의 진짜 원인 = **`NativeOnInitialized`(1회) 바인딩 + `NativeDestruct`(매 제거) 언바인딩 + CommonUI 인스턴스 재활용**. ⚠️ **CLAUDE.md의 기존 UI 룰이 이 조합을 지시**하고 있어 6개 위젯에 전파돼 있었음 → **룰 자체 정정**(ADR 2026-07-03 문구 수정 + 신규 룰) + `ConfirmPopup`/`MatchEnd`/`CurrencyBar`/`LobbyMenu`/`LobbyPlayerInfo`/`MatchHUD` 일괄 전환(`NativeConstruct`↔`NativeDestruct`, Remove-then-Add 멱등). `MatchEndWidget`은 **두 번째 매치에서 로비복귀 버튼이 죽는 실버그**였을 가능성. 진단 중 CommonUI focus 로그 앵커링 오진 다수 — 경위를 ADR + 코드 주석에 기록
- 2026-07-24: **닫기 시 저장 확인 + 오진 수정분 유지 결정** — `Btn_Close`도 미저장이면 확인 팝업 경유(보류 액션 `SwitchSlot`/`Close` 일반화 + `TryShowConfirmPopup` 헬퍼 추출, 슬롯 전환 흐름·graceful fallback 보존). `bDirty` 거친 플래그는 **v1 의도적 유지** — 배치→취소로 원복돼도 팝업이 뜨지만, 내용 비교 방식은 로드 시 clamp/Z 보정으로 **round-trip이 어긋나 상시 dirty가 될 위험**이 커서 미채택(spec §4.3 알려진 한계 + §14 백로그에 개선 조건 기록). 오진 과정에서 유입된 수정 4건(포커스 대상 2건 / 입력 config / 팝업 중복 가드)은 **"의도적 유지 + 1순위 되돌리기 후보"**로 코드 주석 + ADR에 명시. **커밋 전**
- 2026-07-24: **meta-cycle §1~§14 archive snapshot** — `docs/specs/_archive/meta-cycle-§1-§14-implemented.md` (덱빌딩+컬렉션+재화HUD 완결 milestone 불변 스냅샷. 커밋 680f488/4df37db/6391766/d1b15e4 반영, §15 브리딩 UI 추가 직전 상태)
- 2026-07-24: **브리딩 UI (메타 사이클 slice 6) 완결** — design §5 v2→v1 승격 + spec §15 + ADR. 영입 화면(URecruitScreen/SlotWidget) 미러. 신규 `UBreedingScreenWidget`/`UBreedingSlotWidget`/`UBreedingResultWidget`(HeroDetail 상속). 부모 선택=컬렉션 셀렉터 모드(`ECollectionScreenMode`+`OnHeroPicked`+`ExcludeHeroId`, 회색+사유 "최종 세대"/"쿨다운 중") / SpeedUp 즉시완료+`Breeding_SpeedUp_Gem_Per_Hour` / 수령=자식 상세 화면(가챠 카드 폐기). 백엔드 최소변경(`GetPendingChild` getter + `RefreshDisplay` virtual화). reviewer BLOCKER 1(CommonUI 재활성화 시 부모선택 초기화 트랩)+LOW 2 fix. 빌드 Succeeded + PIE 통과. 커밋 완료 2026-07-27(eae5e5d/7967a7b/4d99a40)
- 2026-07-27: **브리딩 UI(§15) 커밋 완료** — docs/feat/content 3분할 (eae5e5d docs: spec/design 승격+ADR / 7967a7b feat: 위젯+컬렉션 셀렉터 모드 / 4d99a40 content: WBP 3종+배선+ConstantTable). 메타 사이클 slice 1~6 전부 커밋 완료
- 2026-07-27: **가챠 결과·매치 종료 팝업 전체화면 노출 fix** (f4692ab)
- 2026-07-27: **UI 아트 방향 확정 + 스타일가이드/시안 문서화** — 다크 헤럴딕(초기 컨셉) 기각 → **Warm Beige · FM×수집형**(비율 FM50/BA30/L20, Green 기각). 신규 `docs/design/02-systems/ui-style-guide.md`(팔레트 HEX·타이포 3역할·컴포넌트 원칙·라이트메타/다크매치·전술편집 3모드 매트릭스·공용팝업 헬퍼·화면↔구현위젯 매핑·Placeholder·Open Q) + 시안 목업 스냅샷 `docs/design/mockups/ui-mockup-v1.html`(화면 13종 + 가챠결과/교배결과 + 공용팝업) + ADR 2026-07-27. 구현 UI 대조로 누락 2종(GachaResultWidget·BreedingResultWidget) 시안 보강. **커밋 전**(design/docs만)
- 2026-07-27: **컬러 팔레트 구현·빌드 green** — `UUIColorSettings`(UDeveloperSettings, Project Settings>Game>UI Colors, 26색: Neutral9/Accent4/Rarity4/Currency4/Semantic2/Stat3) + `UUIColorLibrary`(BlueprintPure getter 26 + `StatMaskColor` 값마스킹). spec `ui-color-palette.md` + ADR 2026-07-27. ue-cpp-implementer+reviewer(BLOCKER 0), Build.cs `DeveloperSettings` 추가, 빌드 성공. 결정: 스탯 강중약=값마스킹(b)/다크HUD 팔레트 보류(매치 화면 다크 여부 미정)/CommonUI 연동=수동미러(a)/토큰 export=v2. 클래스색은 csv 유지
- 2026-07-27: **클래스 아이콘 5종(판타지 무기)** — 전사 대검/도적 곡검/궁수 전투활/법사 전투지팡이/힐러 성배. SVG 소스 `docs/design/assets/class-icons/*.svg` + `HeroClassTable.csv` ClassIcon 5경로 배선(placeholder sword/key/star/papyrus/heart 대체) + README(래스터/임포트 가이드). ⚠️ PNG 래스터+UE Texture 임포트=사용자 몫(그전 아이콘 빈칸, graceful)
- 2026-07-27: **unity 심볼 충돌 fix** — 색 파일 2개 추가로 unity 재그룹핑되며 드러난 기존 잠재 버그(내 색 파일 아님). `FallbackGoldCost`(BreedingSlotWidget/RecruitScreenWidget)·`DefaultSlotCount`(Breeding/RecruitSlotSubsystem) 도메인 접두사로 정리(기존 `SlotFallbackGoldCost` 관례), 값 불변
- 2026-07-27: **`docs/design/_refs/` gitignore 등록** — 타 게임 스크린샷/GPT 초안(저작권). `assets/`(SVG 소스)·`mockups/`는 커밋 대상 유지
- 2026-07-30: **이전 세션분 커밋** — docs/feat/content/fix 4분할 (3953a2e 아트방향+스타일가이드+시안 / 0158c22 컬러 팔레트 / 880b754 클래스 아이콘 배선 / bd7db3a unity ODR fix)
- 2026-07-30: **UI 재스킨 방식 = ②A CommonUI Style 에셋 결정** — ①C++ 팔레트 적용 vs ②Style 에셋 트레이드오프 검토 후 ②A(위젯 CommonUI 마이그레이션). 기존 임시 아트킷 미사용(RoundedBox 단색). **`docs/specs/ui-reskin.md` 신규**(§0~§12, 에디터 필드값 엔진소스 대조 포함)
- 2026-07-30: **Phase 0 로비 CommonUI 마이그레이션** — LobbyMenu(6 UButton→UCommonButtonBase)/CurrencyBar(4 UTextBlock→UCommonTextBlock+동적 재화색)/LobbyPlayerInfo. `UCommonButtonBase::OnClicked()`=네이티브 무파라미터 델리게이트 발견→콜백 시그니처 변경 0(`AddUObject`+`RemoveAll` 멱등). implementer+reviewer(BLOCKER 0)+빌드 green
- 2026-07-30: **방식 A — 재화 = CurrencyBar 단일 컴포넌트** (ADR 2026-07-30) — LobbyPlayerInfo 재화 멤버(Txt_Gold/Essence/Gem/Ticket) 제거 → 정체성+랭크만. 컴포넌트 통일성 원칙(컴포넌트=내부+투명 / 화면=배경+배치, 재료는 공유 Style). implementer+reviewer+빌드 green
- 2026-07-30: **로비 = CommonUI Activatable 스택 아키텍처 검증** — ALobbyHUD→WBP_LobbyHUDLayout(PlayerInfoWidget+MainStack BindWidget), LobbyMenu는 MainStack에 런타임 push. §12 레이아웃 가이드 이에 맞게 정정(C++ 수정 불필요)
- 2026-07-30: **에디터 WBP 작업(사용자) + PIE 로비 동작** — Style 에셋(CBS 3/CTS 6/CBrS 4)·WBP_FMButton(Overlay 루트+CTS_Body 라벨)·로비 WBP 4종. Rajdhani 폰트 다운로드. WBP_FMButton 함정 규명(Txt_Label 루트=정렬 리셋→패널 필요 / Self.SetStyle 오용 / CommonTextBlock vs TextBlock Style슬롯 / Fill→Auto+스타일 사이징)
- 2026-07-30: **Phase 1 공용 팝업(ConfirmPopup) 재스킨** — ConfirmPopupWidget CommonUI 마이그레이션(Txt/Btn→Common, NativeOnInitialized 중복바인딩 제거→단일 OnActivated↔Destruct). implementer+reviewer(BLOCKER 0, MED=ADR문구 정합 nit)+빌드 green(1회 OOM=외부앱 QtWebEngine 16GB 점유, 메모리 정리 후 통과). WBP_ConfirmPopup(Overlay+Dim+CBrS_Card 모달) + WBP_FMButton LabelStyle 추가(Primary 밝은 라벨=확인/매치시작). PIE 통과. spec §13. 미커밋
- 2026-09-01: **UI 재스킨 Phase 2~6 WBP 배치 지원 + spec §16~19 정밀화** — 에디터 WBP 배치(사용자)에 맞춰 전 노드 UMG 위젯타입+정확수치 박음. §16~17(Gacha/Recruit/Breeding) 타입 명시. **§18.1 FormationTacticSetup 4대 정정**(HeroListView 하단 가로 / HeroDetailPanel Canvas직속 컨텍스트팝업+Size To Content / DropArea 없음=루트가 드롭타겟 / Btn_Close·Ready 분리). §18.2 동적성장 체크리스트. §18.4 HeroListEntry 세로형 카드 + DeployedIndicator 스타일B(배치 시 카드 금색강조). §19.2 Img_ClassIcon 16×16 + ProgressBar_HP 전체(Style·Border Padding). §19.1 MatchHUD 팀색(7CB3F4/F4897C pawn 일치). **ProgressBar Border Padding=0 함정 규명**(얇은 바 채움 0높이→색 안 참, 사용자 확인). spec만 수정, C++ 무변경
- 2026-09-01: **UI 재스킨 Phase 2~6 커밋 완료** — docs/refactor/content 3분할 (caa6080 docs: spec §14~19 정밀화+progress / c202b28 refactor: CommonUI 마이그레이션 Source 38파일 / cf8b38f content: WBP 배치+Hud→Lobby·Match/Hud 폴더 재구성). decisions.md 951줄 손실(이전 세션 사고, 순수 부분집합) 발견 → discard로 복구 후 커밋 제외
- 2026-09-01: **ui-reskin §0~§19 archive snapshot** — `docs/specs/_archive/ui-reskin-§0-§19-implemented.md` (UI 재스킨 Phase 0~6 CommonUI ②A 마이그레이션 완결 milestone. 커밋 caa6080/c202b28/cf8b38f 반영)
- 2026-09-02: **전투 시각화 design→spec→구현** — `combat-visuals.md` 신규(코스메틱 불변식 P1/P2 + AnimBP Template, ADR 2026-09-02). 슬라이스 1(애니 코스메틱: `bIsMovingCosmetic`/`bIsDeadCosmetic` + `PlayAttackCosmetic` + `OnDeath` 마이그레이션) + 슬라이스 2(신규 `ACombatProjectile` + `ProjectileClass` + EndMatch 일괄정리). implementer+reviewer 각 통과(BLOCKER 0) + LOW 2 반영. VS 재생성 + 풀빌드 green
- 2026-09-03: **전투 시각화 에디터 배선 + PIE 검증** — FBX→AnimSequence 재임포트 25개(§A 가이드), `ABP_Hero_Template`(로코모션 SM + Die + DefaultSlot) + child ABP 5 + Attack 몽타주 5 + `BP_CombatProjectile` + Archer/Mage `ProjectileClass`. 디버깅: 재임포트 파일 오선택(메시→애니 FBX)/State Sequence Player→Output 미연결/MoMo·Magictree 스케일 인플레(컴포넌트 재조정)/Magictree 눕기(anim 축→Import Rotation 재임포트). SceneImport 컨테이너 정리. 미커밋
- 2026-09-08: **언리얼→유니티 전환 착수** — Unity 6(6000.3.23f1)/URP 17.3 재작업 결정, design 재활용/구현 재작성 방침. Git init(master) + Unity `.gitignore`/`.gitattributes`(LFS) + 베이스라인 커밋 df3edfb + GitHub 원격 push(SSH 키 SangHoonDesktop + Windows ssh-agent 세팅). 브랜치 main→master 전환
- 2026-09-08: **3대 기반 결정 + ADR 5건** — 전투=순수 C# 결정성(GAS 폐기) / UI=uGUI+UI Toolkit 하이브리드 / 정적 데이터=CSV→JSON→POCO+IGameDataProvider(v2 서버 전환 대비). decisions.md에 엔진전환 ADR + 3대 결정 ADR
- 2026-09-08: **`docs/migration/unreal-to-unity.md` 신규** — 재활용/재작성 판정표 + UE→Unity 개념 매핑(25+) + 아카이브 알고리즘 이식 목록 + Unity 재구현 순서 10단계
- 2026-09-08~10: **`CLAUDE.md` Unity판 전면 재작성** — C# 컨벤션 / UI 하이브리드 / Critical Don'ts(Unity) / Play Mode Smoke Test / asmdef / 빌드 커맨드 / 한국어 섹션 영어화. IDE=VS Community 2026. ue-cpp-* 폐기 → unity-csharp-* TODO
- 2026-09-10: **`docs/architecture.md` Unity판 전면 재작성** — 서비스/씬 매니저/순수 C# 전투 시뮬/IGameDataProvider/Animator 등 목표 아키텍처(코드 미구현, UE 대응 병기)
- 2026-09-10: **HP바 저작 방식 = 프리팹 전환 + 프리팹 빌드 시트 규약** — UI 하이브리드 ADR(2026-09-08)의 "HP바 코드 생성(사용자 작업 0)"을 프리팹 저작으로 변경(uGUI 정석 + "layout in layout layer" 규약 정합 + 확장성). `HpBarView`가 fill/위치/라이프사이클 구동, 프리팹 저작·인스펙터 배선=사용자. 신규 규약: Claude가 에디터 프리팹을 못 만드므로 **빌드 시트**(GameObject 계층 트리 + 노드별 컴포넌트 구체 수치)를 제공, 사용자가 재현(UE ui-reskin §12~18/§123 분업 계승). decisions.md ADR 2026-09-10 + CLAUDE.md(HP바 라인+빌드시트 규약) + 활성 문서 드리프트 3곳 정정(architecture.md ×1 / unreal-to-unity.md ×2). 미커밋
- 2026-09-11~14: **Unity 재구현 1단계 "프로젝트 기반" 구현·검증 완료** — spec `docs/specs/project-foundation.md` 신규(§0~§14, Spec Writing Checklist 적용) → `unity-csharp-implementer`/`unity-csharp-reviewer` 서브에이전트 신설(폐기 ue-cpp-* 대체) → **8 asmdef**(Data 최하위→Core→도메인, 승인 후 생성) + **Data**(`IGameDataProvider`/`SaveData`/`StubGameDataProvider`) + **Core**(`Log` 2계층/`GameServices` 정적 로케이터/`SaveService` 경로주입/`GameBootstrap` 단일 `BeforeSceneLoad`) + **Combat**(`CombatRng` xorshift128+SplitMix32, Rolls, ForRound) + **EditMode 테스트 10종**. reviewer BLOCKER 0(LOW 2 중 세이브 실패 로그 `Log.Warn` 반영). 컴파일 fix 2건(`Log.cs` `Debug` 모호 CS0104 → `using System.Diagnostics` 제거+정규화 / `CombatRng` 확장메서드 `ref this`→`this ref`). **EditMode 10종 통과 + Play Mode 스모크(`services ready`) 통과.** 미커밋
- 2026-09-11: **ADR 2건**(decisions.md) — ① 어셈블리 계층 **Data 최하위**(architecture.md "Core 최하위" 모순 정정) / ② **CombatRng=Combat 소유 + 클라·서버 로직 3분류** 원칙(클라 전용 / 공유 결정성 sim / 서버 권한). CLAUDE.md·architecture.md 정합 정정. + **로그 2계층 설계**(Info/Warn/Error 항상 + verbose 카테고리 `UNITY_EDITOR`||`DEVELOPMENT_BUILD` 자동, 텔레메트리 싱크 v2 백로그)
- 2026-09-14: **JSON 라이브러리 = `JsonUtility`(런타임) + Editor 변환기 결정** (ADR 2026-09-14, migration §8 오픈이슈 해소). 두 순간(에디터 변환/런타임 로드) 분리 + flat 원시행 데이터 + JSON 자가생성 → 무의존·AOT 안전(모바일). Newtonsoft(이미 transitive 3.2.2)는 v2 `ServerJsonProvider` 경계로 유보
- 2026-09-15: **Unity 재구현 2단계 "정적 데이터 파이프라인" 완료·검증** — spec `docs/specs/static-data-pipeline.md` 신규(§0~§14 + Spec Writing Checklist, Open Q **12건 전부 확정**) → `unity-csharp-implementer`/`unity-csharp-reviewer`(로직 결함 0) → **DTO 17종**(Data, `{rows:[]}` 래퍼, engine-agnostic) + `IGameDataProvider` 리치 getter **19종** 확장 + Stub 갱신 + **`BundledJsonProvider`**(**Core** — `Log` 의존이라 Data 불가, Q7 권장 정정) + Editor 변환기 4파일(`CsvParser` quote 인식 / `CsvFieldReshape` / `CsvTableValidator` / `CsvToJsonImporter`) + EditMode 13종. **UE 종속 4필드 reshape**: SpawnClass→프리팹키(`Dragon`) / ClassColor→hex(`#CC2626FF`) / ClassIcon→키(`class-warrior`) / AbilityTag→id(`BasicAttack`). GetConstant는 `typeof(T)` 분기(초안 `switch(default(T))`가 string에서 깨지는 버그 리뷰 발견·정정). batchmode 변환 **17/17 JSON** 생성 + reshape 검증 + **EditMode 23종 통과** + Play Mode 스모크(`all 17 tables loaded` / `IsLoaded=True` / `Deck_MaxPresets=3`) 통과. `Tests.EditMode.asmdef`에 `FantasyManager.Editor` 참조 추가(승인). 커밋 7e76cd3
- 2026-09-16: **Unity 3단계 "영웅 데이터 모델" 완결** — spec `hero-data-model.md` 신규(§0~§9, Open Q 7건 확정) + ADR 2건(꼭대기 컴포지션 루트/원시타입 직접 직렬화) → `unity-csharp-implementer`/`unity-csharp-reviewer`(스펙 커버리지 통과) → MED 1건(테스트가 실제 세이브 오염 → `InitializeServices` 테스트 seam) fix. 데이터 POCO 5종(`AllelePool`(맵→List)/`ParentSnapshot`/`HeroGeneticInfo`/`HeroInfo`/`EquipmentSlot`, 원시타입 직접 직렬화) + `IHeroCollection`(Data) + `HeroCollection`/`HeroFactory`(신설 **Hero** asmdef) + `SaveData.Heroes`/`UserId`. **구조 정비**: 신설 **App** asmdef(꼭대기 컴포지션 루트)로 GameBootstrap Core→App 이동, Core 인프라만, `InternalsVisibleTo`. CLAUDE.md 폴더구조 갱신. EditMode **35/35 통과** + Play Mode 스모크(`heroes loaded=0`) 통과. 미커밋
- 2026-09-29: **기본 모델 갱신** — 메인 세션 Opus 4.8→**Opus 5.5**(더 최신+더 저렴 $4/$20). 서브에이전트는 Sonnet 기본/Opus 승격 **구조 유지**, 승격 타깃 Opus를 5.5로 명시. CLAUDE.md 모델선택 규칙 갱신 + ADR 2026-09-29. (에이전트 정의는 `model: sonnet` 별칭이라 무수정)
- 2026-09-30: **8단계 메타 UI spec** `meta-ui.md` 작성(2D 스키매틱 초안 → 사용자 결정으로 **3D 편성 필드** 개정) + ADR 3건(8단계 범위 / UITK ScreenStack+카탈로그 / 편성 = 로비 임시 무대 + 실제 맵) + migration §7 8·9단계 문구 갱신
- 2026-10-01: **8단계 S1(비 UI 데이터·흐름) 구현** — 프리셋/SceneFlow/AcquiredAtTicks/Build(lineup)/높이 seam. Opus implementer+reviewer(BLOCKER/HIGH 0, MED·LOW 반영) → EditMode CLI 전건 통과. 관련 spec 3건 동기화. 미커밋
- 2026-10-02: **8단계 S2(UITK 기반 + 로비)** — 화면 스택/모달/카탈로그/테마 + 로비 화면. 리뷰 HIGH 반영으로 `UiRoot` sealed 컴포넌트 분리(ADR 2026-09-30 보강). CLI 통과 + 사용자 Editor 작업 + Play Mode 스모크 통과(로비→매치). 미커밋
- 2026-10-02: **8단계 S3(컬렉션 + 영웅 상세)** — 카드 그리드/필터/정렬 + 상세 오버레이 팝업(ScreenStack 오버레이 push). 스모크 피드백 반영(카드 hover, 팝업, 막대 기준, 역할·우성 제외). 사용자 Editor 작업(카탈로그 3슬롯) + Play Mode 스모크 통과. 미커밋
- 2026-10-06: **8단계 S4-0(정적 데이터 조회 일반화)** — 제네릭 조회 3종으로 통일 + 호출부 34곳 이전 + FakeGameData 통합 + 중복 키 비치명화. Opus 리뷰(결정성 유지) + CLI 통과. ADR + 스펙 8개 동기화. 미커밋
- 2026-10-07: **8단계 S4(3D 편성 필드 + 덱 편집)** — 로비 편성 무대 + 포메이션 화면 DeckEdit. 스모크 피드백으로 UE 확정 결정 복원(하단 리스트 드래그·실제 폰·구역 밖 제외·컨텍스트 팝업·자동 선택 없음·이름 라벨) + 겹침 방지·구역 밖 표시 + 재배치 Esc 원위치(ADR). UXML 빈 템플릿 가드 테스트. Play Mode 스모크 통과
- 2026-10-08: **8단계 S5(전투 준비 + 핸드오프)** — 로비 매치 시작 → Match 실제 맵 편성 → 전투 시작. 적 미리보기, 작전 8행·▲▼, 빈 슬롯 비활성, 리스트 드래그 스크롤(ADR 2026-10-08). Opus 리뷰 결정성 유지. Play Mode 스모크 통과
- 2026-10-12: **8단계 S6(작전 시간 + HUD)** — 30초 작전 편집(즉시 반영, 관전 카메라, HUD 카운트다운) + MatchEnd 판정·로비로 + `MatchHud` UI 이관 + TMP 한글 폰트(ADR 2026-10-12). Play Mode 스모크 통과. **8단계 완료**
- 2026-10-12: **9단계 획득 spec** `acquisition.md`(UE 대조표 22항목) + design 에센스 다종 개정 + ADR 2건
- 2026-10-13: **9단계 A1(기반)** — 지갑·시계·RNG·시간 슬롯·재화 바·로비 칩·디버그 하니스·CSV 정리. Sonnet 구현·리뷰(MED·LOW 반영) → CLI 통과 → Play Mode 스모크 통과
- 2026-10-13: **9단계 A2(가챠)** — 소환/결과 화면 + 천장·보장 + 데이터 검증기 + 영웅 저장 누락 근본 수정. Opus 구현·리뷰 → CLI·Play Mode 스모크 통과
- 2026-10-13: **9단계 A3(영입)** — 영입 서비스·검증기·화면 + NEW 배지. 스모크 피드백 2회 반영(A3.1/A3.2). Sonnet 구현·리뷰 → CLI·스모크 통과
- 2026-10-13: **9단계 A4(브리딩) — 9단계 완료** — 브리딩 서비스·검증기·화면·편성 팝업·부모 선택·가계도 결과. Sonnet 구현 / Opus 리뷰 → CLI·스모크 통과(피드백 USS 4건 반영)
- 2026-10-14: **외부 스킬 5종 검토 → `systematic-debugging` 프로젝트 스킬만 차용** — superpowers 디버깅 절차를 이 프로젝트의 함정 목록(생명주기·직렬화·UXML·결정론·세이브 미러 등)으로 각색. CLAUDE.md 무변경. superpowers·agentmemory 기각, claude-video·Understand-Anything은 필요 시 재검토(ADR 2026-10-14)
- 2026-10-14: **10단계 spec** `rewards-season.md`(UE 대조표 21항목, Q1~Q7) + design 개정(정규화 승점·EssenceKey·목업 09) + ADR 3건
- 2026-10-15: **10단계 R1(정산 코어) + R2(결과 화면·통계·로비 RP 칩) — 10단계 완료**. 정산 1회 보장(컨트롤러 내 가드)·로비 경유만 정산·RP 칩 하루 1회 예약 + 1일 미만 1초 tick(스모크 버그: 1회성 예약 자기 재예약 취소 수정)
- 2026-10-16~19: **11단계 통합 검증** — `first-playable.md` + P0(시작 영웅 5명·Save Tools) + `DebugMatch` 라운드 강제 종료 + I-2 씬 배선 수정(+가드) + I-3 배속 잠금. S1~S9 스모크 전부 통과, ADR 2건
- 2026-10-19~20: **UI 플랫 스포티 리스킨 + A5 영입 결과 리빌** — 스타일가이드 개정 + §7a, ADR 2건, acquisition §10.4a, HUD 빌드 시트. Sonnet 구현·리뷰(A5) → CLI·Play Mode 통과
- 2026-10-21~23: **영웅 3D 비주얼 V0·V1** — KayKit CC0 에셋 반입, spec 2개(`hero-visuals`, `combat-projectile`) + ADR 3건, Addressables 2.9.1 + `IAssetService`, 매치 모델·애니·팀 링·무기. Sonnet 구현·리뷰 → CLI 771 통과·스모크 통과. CLAUDE.md CLI 결과 경로 `Logs/cli/`
- 2026-10-23: **영웅 3D 비주얼 V2** — 편성 무대 모델 + 스모크 반영(방향, 링 z-fighting, 원형 링, `FormationStage` 구역 표시 자동 배치). Sonnet 구현·리뷰 → CLI 778 통과·스모크 통과
- 2026-10-27: **P1 sim 투사체** — `SimProjectile` + `ResolveImpacts`(틱 시작, Seq 순) + 관찰자 Started/Resolved 분리 + CSV `ProjectileSpeed` 재임포트. 마지막 틱 도착 적용·동시 전멸 무승부 명문화. `MeleeGoldenTests`(HEAD에서 stash로 기대값 추출). Opus 구현·리뷰 → CLI 803 통과·스모크 통과
- 2026-10-27: **V3 투사체 뷰** — `ProjectilePool`/`ProjectileView`/`ProjectileMotion` + 프리팹 3종(사용자) + 스모크 반영(`MuzzleHand` 무기 손 발사, 마법 교대 클립에서 Raise 제외). Sonnet 구현·리뷰 → CLI 813 통과·스모크 통과. SampleScene 제거
- 2026-10-29: **스킬 시스템 K1** — design·spec 신규(클래스 스킬 추가, 도적 조건부 위력, 투사체 항상 폭발, 회피 시 효과 전부 무효, 상태 제한 없음). Opus 구현 → Opus 리뷰(Medium 4건 수정) → 재임포트 + EditMode 910 통과 → 스모크 통과. VFX 에셋 보류.
- 2026-11-02: **스킬 시스템 K2** — 영웅 상세 스킬 표시, 브리딩 출처·돌연변이 칩, 신규 영웅 6/7/8 + 색 틴트, 돌연변이 0.4% 활성. Sonnet 구현·리뷰(High·Medium 없음) → 첫 CLI `using` 누락 실패 → 수정 후 재임포트 + EditMode 933 통과 → 스모크 통과.
- 2026-11-02: **스킬 시스템 K3** — 스킬별 애니, 떠다니는 글자, 자리 표시 VFX, 상태 오라. Sonnet 구현 → 리뷰(High 1, Medium 3 수정) → EditMode 1010 통과 → 스모크 통과. 스모크 반영: 글자 축소, 카메라 접근 한계 + 줌 토글. VFX 에셋은 계속 보류.
- 2026-11-09: **Flank 진영 편향 수정 + 팀 전술 측정 도구** — 자세 영향 실험(HP ×1/2/3) + 진영 편향 진단. 원인 = Flank 고정 우측 우회 × 좌우 거울 배치(처리 순서 무관). 위치 기반 우회 방향 + 라운드당 래치(spec §10.3, ADR). 이동 테스트 3개 추가, 골든 4개는 구 규칙 비트 재현 확인 후 재캡처. EditMode 1013 통과.
- 2026-11-11: **팀 전술 기동 칸 측정** (`TeamLeverExperiment` 1~12차) — T1 강행군 k1, T2 유격 k1, T5 방진 4/12 잠정 확정. Q9·Q10·Q12 판정 규칙 확정(Q12: 맞지 않는 레버를 고르는 것은 조합 오독으로 봄).

## 다음 할 일 (UE 시절 항목) (moved 2026-11-19)

> (이하 UE 시절 항목 — 참조용 히스토리, 전환으로 대부분 superseded)
1. ~~🔴 v2 최우선 — Fixed-timestep 시뮬 loop~~ **쿨다운 시계 불일치는 v1에서 해결 (2026-07-06, ADR)**. 잔여: 라운드종료/wipe 체크를 fixed-timestep 누적 루프로 편입해야 완전 bit-identical (v2 서버 재시뮬 전제). combat.md §3 v2 백로그에 신규 행 추가 예정
2. **매치 UI (B) 본격 FormationTacticSetup** — spec §12. ~~슬라이스 1(상태머신+라인업 드래그+Ready)~~ **완료** + ~~슬라이스 2(Hero Detail Panel + 작전/역할 편집)~~ **완료 2026-07-06** (팝업 위치 + 편집 PIE 확인). **(B) 사실상 완성.** 남은 폴리시: 빈 작전 슬롯 UX / 팀지침 실동작(v2). **드래그 배치(전장 위치 조정)는 (C)로 이동**
   - 부수: ~~**TacticEdit (Screen 3)**~~ **완료 2026-07-15** — 라운드 사이 30초 편집 화면. FormationTacticSetup 위젯 모드 재사용(배치/라인업 비활성 + Hero Detail 편집 + 클릭 선택) + Ready 조기종료 + 카운트다운(MatchHUD Txt_Time 재활용). spec §14 + ADR 2026-07-15
3. ~~**매치 UI (C) 완결**~~ **완료 (커밋+archive)** — 전장 드래그 자유 배치 + head HP 본격. spec §13/§13.13
   - 후속 §13.14 **완료 2026-07-13** — 고스트 폐기 + 신규·재배치 원본 pawn 통일 + 재배치 취소=삭제. 커밋 전
4. ~~**[신규] 데이터 드리븐 TeamB preset**~~ **완료 2026-07-13** — `EnemyPresetTable` csv + `LoadEnemyPreset(MatchSeed)` 랜덤 선택. self-play mirror 대체. spec `enemy-preset.md` + ADR. 코드+빌드+PIE 통과, 커밋 완료
5. ~~가챠 / 영입 시장 시스템 명세 + 구현~~ **완료 2026-07-16, 커밋 완료**(aae5606/188111f/27df022) — design `hero-acquisition.md` + spec + 슬라이스 1~5 + 화폐 확장. 빌드+PIE 통과. (영웅 기획/경제 밸런스/상점/돌파는 별도 후속)
6. ~~**덱빌딩 + 컬렉션 + 브리딩 (메타 사이클)**~~ **완료·커밋 2026-07-27** — 슬라이스 1~5(680f488/4df37db/6391766/d1b15e4, 07-24) + 슬라이스 6 브리딩 UI(§15, eae5e5d/7967a7b/4d99a40, 07-27) + 팝업 fix(f4692ab). **밴픽은 v2.**
7. **첫 플레이어블 프로토타입 (← 현재 다음 작업)** — 로비→덱 편성→매치 진입→전투→결과→로비 복귀 전체 루프 통합 검증 + UX 폴리시. 개별 시스템(자동전투 / 매치UI A·B·C / 가챠·영입 / 메타 사이클)은 다 자리잡음. 통합 시 드러나는 흐름 구멍·폴리시가 초점

## 막힘 / 미해결 질문 (해결됨 + UE 시절 항목) (moved 2026-11-19)

- ~~**보존 동시 후퇴 상한 K (1 vs 2)**~~ **K=1 확정 (2026-11-17)** (team-tactics §5.1).
- ~~**1라운드 전멸 빈도(I-1)**~~ **해결 (2026-11-10)** — HP ×6으로 대등 경기 1라운드 전멸 0%(combat-baseline §6.1). 이전 기록: 5대5에서도 1라운드에 끝나는 경우가 잦아 Pillar 2("라운드 사이 적응")가 약해질 우려. 밸런스 관찰 항목(⏸, first-playable §4). 원인 후보: 아군 우세 vs 라운드 60초가 김 → **2026-11-09 실험**: HP 배율로 조절됨(×2 → 시간 종료 14%, ×3 → 87%). 수치 결정은 팀 전술 설계 후.
- ~~**근접 vs 원거리 조합 불균형** (2026-11-09)~~ **해결 (2026-11-10)** — 근접 vs 원거리 혼성 67%, vs 궁수만 5 41%(combat-baseline). 이전 기록: 원거리 중심 조합이 근접 중심 조합을 자세·HP 배율 무관 100% 이김. 근접이 거리를 좁힐 수단이 없음. 팀 전술보다 먼저 또는 함께 다룰 것.
- **(UE 시절 — Unity에서는 SVG 5종으로 해결, 2026-10-20)** **클래스 아이콘 PNG 임포트 대기** — SVG 소스는 `docs/design/assets/class-icons/` + csv 배선 완료. **SVG→PNG 래스터(512px 등) 후 `/Game/UI/Sprites/ClassIcons/`에 `class-warrior`/`class-rogue`/`class-archer`/`class-mage`/`class-healer` 정확한 이름으로 임포트**해야 csv와 연결됨(README 참조). 안 하면 아이콘 빈칸(graceful). 이 환경엔 SVG 래스터 도구 없어 사용자 몫
- **UI 재스킨 Phase 2~6 커밋 대기** — C++ CommonUI 마이그레이션 + 에디터 WBP 배치 + **PIE 검증 완료**(2026-09-01, 미커밋). 남은 것: C++ + WBP 함께 커밋(type별 분할) → 아카이빙(§0~§19). spec §16~19에 배치 가이드·정확수치·함정 전부 박힘. 나머지 Style 에셋(Ghost/Display/BodySoft/HeaderStrip/Sunken)은 그 스타일 처음 쓰는 화면에서 생성. (리뷰 MED: ADR 2026-07-24 문구 vs §8-2 activate-bind/destruct-unbind 멱등 패턴 정합 — 기능 무관, 문서 조율 후속)
- **(UE 시절 — 폰트는 Unity에서 확보 완료 2026-10-19, 캐릭터 아트는 아래 새 항목)** **아트 레이어 대기** — 대표영웅 렌더/캐릭터 초상화 = 빈 흰박스 잠정(사용자 방치 결정, Alpha 0 미처리). 폰트 임포트(Cinzel/NotoSansKR/Rajdhani, CTS_* 임시 Roboto에서 교체) + 클래스 아이콘 PNG(위 참조)도 대기
- ~~AI 패러다임 v1 가중치 비율 (작전 슬롯 vs 영웅 역할 vs 팀 지침)~~ **해결 (§4 framework, 2026-06-10)** — utility 합산 + WeightedPick. 가중치 잠정값은 ConstantTable
- ~~영웅 역할 5종 / 팀 지침 카테고리 — 잠정값. csv로 자유 확장~~ **해결 (3축 직접 지정, 2026-06-12)** — Position/Target/Reaction 3축으로 변경. csv 자유 확장은 그대로
- **TearDownAfterMatch GAS warning spam** (사소 — Combat.State.* 태그 제거 시도지만 이미 없음). 동작 OK. v2 정리 백로그
- **Healer Assistant chase 본질적 mirror 문제** — Retreat zone 축소로 1차 해소. v2엔 ally Healer target 제외 룰 추가 검토
- **시각 진동 (Retreat alternation + 매 시뮬 틱 Direction 재계산)** — v1 한계, 시각 정밀도 일부 받아들임. 회전 lerp (TurnSpeed 360) + Reaction Lock 1초 stick으로 부분 완화. **v2 NavMesh + AAIController 본격 도입 시 자연 해소** (MoveToLocation 명령 기반 + Movement Component 자동 회전). combat.md §3.5 v1 한계 박힘
- ~~승점 차등 공식 / 시즌 길이~~ **해결 (§8, 2026-06-16~17)** — 선형 공식 + Wipe Bonus ±2 (ConstantTable 잠정값). 시즌 4주 v1 stub. 곡선 sigmoid 도입은 §8.14 백로그
- ~~**BP_PlayerController 미설정**~~ **해결 (2026-06-18 C1)** — AFantasyManagerPlayerController C++ 클래스로 CheatClass = UGeneticsCheatManager 등록. 11개 Cheat_* 모두 콘솔에서 호출 가능. PIE에서 Cheat_AddGold 확인 완료
- SaveGame 단일 슬롯 공유 패턴 — 향후 저장 매니저 단일화 권장
- ~~**Self-play UHeroInfo 인스턴스 공유 위험 (§2.15.5)**~~ **해결 (Pawn 단위 팀 식별, 2026-06-10)** — `GetEnemyPawnsOf` / `GetAllyPawnsOf` Pawn 포인터 기반으로 변경. HeroId 공유 자기 공격 버그 해소. mutable 필드 deep-copy는 v2 백로그 (UMatchSubsystem 본격화 시점)
- ~~**CharacterTable Mesh path / 메시 자산 미존재**~~ **진행중 (2026-06-18~23 B)** — Unity Asset Store 자산 (Mega Monsters Pack 16종 + POLY STYLE 환경) v1 placeholder로 사용. 5종 매핑: Dragon(Warrior) / Vegibi(Archer) / Magictree(Mage) / Snake(Rogue) / momo_n1(Healer). 머터리얼 텍스처 매핑 완료. **스케일 보정 방식 변경 (ADR 2026-06-23 supersedes 2026-06-19)** — 자산-level 정상화 시도 무산 (UE Reimport / Persona / Blender 모두 실패) → CharacterTable.csv `MeshScale` 컬럼으로 캐릭터별 스케일 조절. v2 정식 자산 정상화 후 컬럼 deprecate 예정. PIE 검증 + fine-tune 진행 중
- **v2 자산 정상화 후 MeshScale 컬럼 deprecate** — v2 출시용 정식 자산 들어오면 csv MeshScale 값 0으로 (또는 컬럼 자체 제거). FCharacterData 필드 + AHeroPawn 적용 코드도 같이 정리. ADR 2026-06-23 명시
- ~~**UE 5.8 업그레이드 + Epic 공식 MCP 도입**~~ **완료 (2026-06-26)** — Target.cs V7 + Unreal5_8 + Common UI GameViewportClient + Unreal MCP 활성화 + `.mcp.json` 생성. 빌드/PIE 통과. **현재 toolset 제한 발견** — `AgentSkillToolset` 1개만 활성. Blueprint/UMG/Material 생성 도구 없음 → 본격 자동화는 Epic 추가 toolset 출시 또는 비공식 MCP 도입 시점
- **본격 메타 사이클 design 문서 작성 필요 (2026-06-26 발견)** — 로비 메뉴 button 디자인 시 다음 결정 사항 미박힘: (a) 가챠 vs 영입 시장 차이 (랜덤 확률 vs 지정 구매 추정), (b) 덱 빌딩 button 위치, (c) 전술 프리셋 button 위치 (combat.md "FormationTacticSetup"은 매치 진입 시점만, 사전 편집 로비 필요), (d) 영웅 컬렉션 visualize. v1 C2 자리잡기는 5 button stub으로 진행하고, **본격 design 문서 (`docs/design/02-systems/meta-cycle.md` 등) 별도 사이클**. UE 5.8 + MCP 도입 시점과 같이 진행 가치 (자동화로 UI 작업 비용 ↓ 시점이 design 작업 적기)
- ~~**Death Anim 재임포트 필요**~~ **해결 (2026-09-03)** — 전투 시각화 트랙에서 5종×5애니(idle/move/atk/damage/die) 전부 순수 AnimSequence로 재임포트 완료(§A 가이드). SceneImport 컨테이너 정리. Death는 AnimBP Template Die 상태로 재생
- **Placeholder 애니 자산 축·스케일 불일치 (2026-09-03)** — Mega Monsters 애니가 캐릭터마다 스케일/축 제각각. MoMo/Magictree는 컴포넌트 스케일 + Import Rotation으로 v1 보정. v2 정식 자산에서 자연 해소
- **회전 보정은 anim 재임포트로만** — `MeshComponent`가 루트라 `FaceDirection`의 `SetActorRotation`(yaw-only)이 매 시뮬 틱 Pitch/Roll을 덮어씀 → BP 컴포넌트 회전으로 세워도 PIE에서 다시 누움. 축 보정은 Import Rotation 재임포트 필수
- ~~**WBP UMG 변수명 정렬 + Event Graph 노드 삭제 (Editor 작업 미완)**~~ **완료 (2026-07-06)** — 5개 WBP (WBP_HeroHealthBar / WBP_MatchEnd / WBP_MatchHUD / WBP_LobbyPlayerInfo / WBP_LobbyMenu) 전부 컴파일 경고 없음 확인 (BindWidget 이름 = C++ UPROPERTY 정확 일치, 구 Event Graph 노드 삭제 완료). 2026-07-03 UI 로직 C++ 마이그레이션 Editor 쪽 정합성 마무리됨

## 활성 명세 (UE 시절 명세·스냅샷) (moved 2026-11-19)

- `docs/specs/genetics.md` §1~§5 — 작성 + 구현 완료
- `docs/specs/_archive/genetics-§1-§5-implemented.md` — 불변 스냅샷
- `docs/design/02-systems/combat.md` — 디자인 1차 + 2차 개정 완료
- `docs/specs/combat.md` — §1~§9 작성 + C++ 구현 + PIE 검증 완료. 모든 섹션 완결
- `docs/specs/_archive/combat-§1-§6-implemented.md` — §6까지 milestone 불변 스냅샷 (2026-06-15)
- `docs/specs/_archive/combat-§1-§8-implemented.md` — §8까지 milestone 불변 스냅샷 (2026-06-17)
- `docs/specs/_archive/combat-§1-§9-implemented.md` — §1~§9 전체 완결 milestone 불변 스냅샷 (2026-06-18)
- `docs/specs/player-controller-bootstrap.md` — C1 자리잡기 retroactive spec (2026-06-18)
- `docs/design/02-systems/match-ui.md` — 매치 UI 디자인 (Screen 1~4 + Banpick v2)
- `docs/specs/match-ui.md` — 매치 UI (A)§1~§11 + (B)§12 + (C)§13 + §13.14 + **§14 TacticEdit(Screen 3)**(모드 재사용 + 카운트다운 MatchHUD 재활용, 완료 2026-07-15)
- `docs/specs/_archive/match-ui-§1-§8-implemented.md` — (A) 자리잡기 §1~§8 완결 milestone 불변 스냅샷 (2026-07-03)
- `docs/specs/_archive/match-ui-§1-§13-implemented.md` — (B)§12 + (C)§13 완결 milestone 불변 스냅샷 (2026-07-10)
- `docs/specs/_archive/match-ui-§1-§13.14-implemented.md` — (B)§12 + (C)§13 + §13.14 완결 milestone 불변 스냅샷 (2026-07-14)
- `docs/design/02-systems/hero-acquisition.md` — 영웅 획득 design (가챠/영입, 2026-07-16 완결). 영웅 기획/경제 밸런스/상점은 별도 후속 문서
- `docs/specs/hero-acquisition.md` — 영웅 획득 spec (슬라이스 1~5 + rework 구현 완료, 빌드+PIE 통과, 2026-07-16)
- `docs/design/02-systems/meta-cycle.md` — 메타 사이클(로비) design (flat 버튼 / 덱빌딩 프리셋 / 컬렉션 / 재화 HUD, 2026-07-21 완결)
- `docs/specs/meta-cycle.md` — 덱빌딩+컬렉션+재화HUD+**브리딩 UI** spec (§1~§15, 슬라이스 1~6 구현 완료·빌드 통과·PIE 통과, 2026-07-24). 슬라이스 6(§15 브리딩)만 커밋 전
- `docs/specs/_archive/meta-cycle-§1-§14-implemented.md` — 덱빌딩+컬렉션+재화HUD (§1~§14) 완결 milestone 불변 스냅샷 (2026-07-24)
- `docs/specs/ui-reskin.md` — UI 재스킨 spec (§0~§19, Phase 0~6 CommonUI ②A 마이그레이션 완료·PIE 통과·커밋 완료, 2026-09-01)
- `docs/specs/_archive/ui-reskin-§0-§19-implemented.md` — UI 재스킨 Phase 0~6 완결 milestone 불변 스냅샷 (2026-09-01)
- `docs/specs/combat-visuals.md` — 전투 시각화(애니 + 프로젝타일) spec. 슬라이스 1+2 구현·빌드·PIE 완료 (2026-09-03), 미커밋

## 미래의 나에게 메모 (moved 2026-11-19)

- **다음 세션 시작점 (2026-11-16)**: ➡️ team-tactics §12 재측정(`TeamTacticVerifyExperiment`, K = 1·2 비교) — 시작 전 칸 수를 다시 세고 예상 시간 알릴 것. 함정: (1) UI Toolkit `Label`에 자식을 붙이면 글자 크기 계산이 꺼진다 — 칩은 바깥 상자에 (2) 드롭다운 펼친 목록은 패널 루트에 붙으므로 스타일은 TSS 쪽 (3) 아이콘 아트는 임시(v2 백로그) (4) batchmode 후 `Temp/UnityLockfile` 안내.
- **다음 세션 시작점 (2026-11-13 저녁)**: ➡️ team-tactics 2단계(§8 편성 화면 2칸 UI + 설명 + 유격 "(효과 적음)" + 리더 칩, §9 전투 화면 표시 `TacticVfxView`) — Sonnet 구현·리뷰. 구현자 브리프에 "스펙 빈칸은 코드에서 정하지 말고 질문으로 돌려줘" 넣을 것(CLAUDE.md 2026-11-13). 함정: (1) batchmode가 남긴 `Temp/UnityLockfile` → Editor 첫 실행 때 "다른 인스턴스" 안내 (2) §12 재측정 전에 칸 수 다시 셀 것 (3) 리뷰 LOW 잔여: 초반 폭발 쿨다운·도발 일시정지의 틱 단위 테스트 없음 (4) 후퇴 영웅 표시는 `IsAlive`와 함께 볼 것(사망 시 `RetreatRemaining`은 0으로 지움).
- **다음 세션 시작점 (2026-11-13)**: ➡️ spec 전 결정 3개(team-tactics ❗ Q15 기존 자세 처리 · ❗ Q5 UI 위치 · ❗ Q6 상대 전술 공개) → `docs/specs/team-tactics.md` 작성(전술 목록 = design §6.9). 덱 리더(Q13)는 분리됨. 11-10 Editor 작업(Ground 스케일, Build Hero Animators)과 Play Mode 확인은 완료(사용자 확인). 함정: (1) 조합 측정 1회는 대전당 칸 수에 따라 1시간 20분~2시간 — 묶음 구성이 바뀌면 칸 수를 다시 세고 예상 시간을 먼저 알릴 것 (2) batchmode exit 198 = Hub 라이선스 만료, 결과를 읽기 전에 종료 코드부터 확인 (3) 측정은 레버를 틱 사이에 흉내 낸 것 — 실제 구현 후 원거리 미러 A3·A2를 실제 코드로 한 번 다시 확인할 것.
- **다음 세션 시작점 (2026-11-10)**: ➡️ Play Mode 확인(Ground 스케일 (2.4, 1, 1.6) + `FantasyManager/Art/Build Hero Animators` 적용 후) → 팀 전술 ❗Q7. 측정 도구 = `MeleeMovementExperiment`의 `RunBaselineCheck`(실제 구현 기준선, `Logs/cli/baseline-check.md`)·`RunMatchLength`·`RunSkillImpact`·`RunHitStun`·`RunMoveLockLength`. 함정: (1) `Run`·`RunHitStun`은 이제 실제 규칙 위에 흉내를 겹치므로 기준선 측정에 쓰지 말 것 (2) 골든 재캡처 = Placeholder로 바꾼 뒤 첫 실행 실패 메시지에서 붙여 넣기 (3) batchmode 전 Editor 열림 확인 (4) `AttackMotionSettings`는 정적 설정 — DebugMatch Inspector로 바꾼다.
- **다음 세션 시작점 (2026-11-09)**: ➡️ 팀 전술 설계 재작성(`design/02-systems/combat.md` §7 재설계) — 원칙 + 합격 기준부터, 그다음 레버 선정. 측정 = `-testFilter FantasyManager.Tests.EditMode.StanceImpactExperiment`(결과 `Logs/cli/stance-experiment.md`). 함정: Editor 실행 판정은 실행 파일 경로(`*\Editor\Unity.exe`)로 — MS Store판 Hub의 `unity.exe serve`가 `Get-Process Unity`에 잡힘. batchmode 라이선스 오류(exit 198)면 Hub 재로그인.
- **다음 세션 시작점 (2026-11-02 K3 완료)**: ➡️ 다음 방향 결정부터. 신규 영웅 값·틴트는 잠정(⏸Q7), 영웅 8 Tint는 아직 흰색. 함정: 카메라 한계는 Match 씬이 아니라 `SpectatorCameraRig`가 시작 시 덮어쓴다(`_wideDolly` -10, `_closeDolly` -4) · 값을 바꿔도 줌 버튼을 누르기 전에는 Play Mode에 반영되지 않는다 · Unity는 EditMode에서 `OnDestroy`를 호출하지 않으므로 해당 테스트는 리플렉션으로 호출한다 · `UI/Fonts/*.asset`은 계속 기능 커밋에서 뺀다.
- **다음 세션 시작점 (2026-11-02 K2 완료)**: ➡️ K3. 신규 영웅 값·틴트는 잠정(⏸Q7). 영웅 8 Tint는 아직 흰색이라 3번과 색이 같음(빌드 시트 값 또는 더 진한 값으로). 틴트는 곱하기라 어두워지기만 함. `UI/Fonts/*.asset`은 Play Mode 동적 글자 추가로 계속 바뀜 — 기능 커밋에서 빼고 chore로 따로 처리.
- **다음 세션 시작점 (2026-10-29 K1 완료)**: ➡️ K2. 함정: 결과 화면은 피해 합계만 보여 줘 스킬 피해를 따로 볼 수 없음(테스트로 검증됨) · 스킬 골든은 재캡처 금지(어긋나면 스킬 동작이 바뀐 것) · K2 사용자 작업 = 카탈로그 항목 3개 + Rogue.fbx Addressable 지정.
- **다음 세션 시작점 (2026-10-27 V3 완료)**: 영웅 3D 비주얼 트랙 종료. ➡️ 다음 방향 결정부터 — 후보: 배경·카드 2D 아트(first-playable 아트 항목 잔여) / 스킬·팀 전술(밸런스 판단 선행 조건) / hero-visuals §17 백로그(데미지 숫자 팝업 등). **함정**: 공격 클립은 동작 초반에 쏘는 것만(발사는 sim 틱 고정) / 투사체 프리팹은 루트 +Z = 진행 방향, `ProjectileView`는 풀이 자동 부착.
- **(이전) 다음 세션 시작점 (2026-10-27 P1 완료)**: ➡️ **V3 투사체 뷰**(`hero-visuals.md` §9, Sonnet 제안). `ShowAttack(target, flightSeconds)` 오버로드 → `ProjectilePool`/`ProjectileView`가 진행률로 이동, 라운드 종료 `ReleaseAll`, 프리팹 3종(Arrow/MagicOrb/LightOrb) + 카탈로그 투사체 칸 + Match 씬 `ProjectilePool` 배선(사용자). **골든 테스트 기대값은 절대 현재 코드로 재생성 금지** — 불일치 = 근접 동작 변경. 기대값 재추출이 필요하면 `git stash` → batchmode `-testFilter` → `stash pop`.
- **(이전) 다음 세션 시작점 (2026-10-23 V2 완료)**: ➡️ **P1 sim 투사체**(`combat-projectile.md`, **Opus 구현·리뷰, effort high**). 순서 = CSV `HeroClassTable.ProjectileSpeed` 열 → `CsvToJsonImporter` + DTO → batchmode 재임포트(`Logs/cli/import.log`) → sim(`SimProjectile`, 틱 시작 `ResolveImpacts`, `ApplyHit` 추출, 관찰자 `OnAttackStarted` 분리) → 테스트. **근접 전용 골든 테스트는 값이 그대로여야 함**, 원거리 포함 테스트 값 갱신은 원인 검토 필수. 그다음 V3(투사체 뷰는 `flightSeconds` 진행률로 이동, 라운드 종료 시 `ReleaseAll`). **추가 함정**: 프리팹을 Quad에서 Cylinder로 바꾸면 Rotation 90을 0으로 되돌려야 함 / 손으로 맞춘 씬 값은 부모 배율을 물려받음 → 가능하면 데이터에서 코드로 배치.
- **(이전) 다음 세션 시작점 (2026-10-23 V1 완료)**: ➡️ V2 편성 무대 모델. 이어서 P1. **함정**: Addressable 체크 시 주소 기본값 = 파일 경로 → 직접 고쳐야 함 / Inspector 배열을 늘리면 int·float이 0(`OnValidate`가 경고) / 테스트용 AnimatorOverrideController에는 기반 AnimatorController 필요(없으면 Error 로그 → 테스트 실패) / batchmode 결과는 `Logs/cli/`에(Temp는 실행마다 지워짐).
- **다음 세션 시작점 (2026-10-20 UI 비주얼 트랙 완료)**: 전 화면 플랫 스포티 적용. ➡️ 다음 = 캐릭터·배경 아트 확보(AI 배경 1장·임시 캐릭터부터). 밸런스(1라운드 전멸 빈도)는 스킬·팀 전술 구현 후. **USS 작업 후 반드시 Editor 로그의 `.uss … error` 확인**(선택자 하나로 시트 전체가 무효가 됨). 시안 아티팩트: 로비 `artifact/SQFPCtBfGS3M42yTPBdeGV`, 나머지 화면 `artifact/8XWC71n9o3MmiHQgCCiRox`. **커밋 제외 목록 해제(2026-10-20)**: probuilder `Settings.json`(기본값 기록)·`Mobile_RPAsset.asset`(URP 자동 버전업)·`NotoSansKR-Regular SDF.asset`(동적 아틀라스 글자 캐시)은 모두 Editor 자동 변경이라 정리 커밋함. 앞으로 동적 글꼴 SDF(`NotoSansKR-*`·`BarlowCondensed-*`)는 쓰는 글자가 늘 때마다 커지니 기능 커밋에 섞지 말고 가끔 몰아서 `chore:`로 커밋.
- **(이전) 다음 세션 시작점 (2026-10-19 11단계 스모크 완료)**: S1~S9 통과. ➡️ **다음 = ⏸Q3 폴리시 범위 결정 → P-Visual 트랙**: 사용자가 "웹 페이지 느낌" 화면을 `[Visual]` 태그로 모으면(스크린샷 + 한 줄) → 비주얼 방향안(장식 프레임·9-slice 패널, 버튼 눌림/전환 연출, 아이콘, 게임 폰트 — 대부분 아트 에셋 필요)을 트레이드오프와 함께 제안 → `ui-style-guide.md` 개정. **도구**: Save Tools(`FantasyManager > Save Tools`)로 세이브 백업/복원, Match 씬 `DebugMatch` 우클릭 End Round Now(전멸 전에). **교훈**: S6 스모크 "통과"가 실제 클릭 검증을 놓쳤음(I-2) → 스모크 체크 항목은 동작 단위로 적기. 커밋 제외 유지: probuilder `Settings.json`, `Mobile_RPAsset.asset`, `NotoSansKR-Regular SDF.asset`.
- **다음 세션 시작점 (2026-10-15 10단계 완료)**: migration §7 1~10단계 전부 완료. ➡️ **다음 = 첫 플레이어블 프로토타입 통합 검증·폴리시**. 남은 ⏸: rewards-season Q5 `DebugStarterTeam`(튜토리얼 5명 지급 시 대체) · Q6 별점(스테이지 도입 시) · HeroExp·시즌 티어·롤오버(v2) · acquisition Q8~Q10. **서브에이전트 파일 덮어쓰기 사고 전례**(R2: `Components.uss` → `PLACEHOLDER`, git 복구) → 구현 후 `git diff --stat`으로 의도치 않은 파일 확인. **CLI 전에 Editor 닫기.**
- **(이전) 다음 세션 시작점 (2026-10-13 9단계 완료)**: 9단계 완료(커밋 진행). ➡️ **다음 = 10단계 "보상/시즌/랭크포인트"**(migration §7) — 착수 전 UE 매치 정산·시즌 spec 대조표 + 목업 09(매치 결과 보상) **레이아웃 명시**. 남은 ⏸: Q6 `DebugStarterTeam` 제거 · Q8 배치 Add · Q9 에센스 종류별 색 · Q10 소실 캐릭터 슬롯 정책 · `GachaServiceTests` 고정 시드 리터럴화. **CLI 전에 Editor 닫기.**
- **다음 세션 시작점 (2026-10-13 A3 후)**: A3 완료(커밋 진행). ➡️ **다음 = A4 브리딩** — 먼저 spec §10.7을 A3.2 틀(슬롯 카드 + 교배 편성 팝업, 목업 06·07 **레이아웃 명시**)로 개정해 검토받고 GO. 정할 것: 진행 중 카드에 부모 이름 표시 여부, 부모 선택용 컬렉션(pick 모드), 교배 결과 = 상세 + 배너. ⏸Q10(영입 슬롯 저장 캐릭 소실) 정책은 브리딩 손상 슬롯과 함께 검토. `TimedSlotRowView`는 영입·브리딩 공용(빈 카드 행동 문구·보조 문구는 소유 화면이 지정).
- **다음 세션 시작점 (2026-10-13 A2 후)**: 9단계 A2 완료(커밋 진행). ➡️ **다음 = A3 영입**(spec §7·§10.5·§10.6, Sonnet 제안 → GO). A3 Editor 작업: 카탈로그 Recruit·TimedSlotRow 슬롯. 남은 할 일: 고정 시드 테스트(`GoldenSequence`)에 실제 결과 ID를 리터럴로 박기(지금은 RNG 소비 순서만 고정). **CLI 전에 Editor 닫기 필수**(열려 있으면 프로젝트 잠금).
- **다음 세션 시작점 (2026-10-13)**: 9단계 A1 완료(커밋 진행). ➡️ **다음 = A2 가챠**(spec §6·§10.3·§10.4, Opus 구현·리뷰 제안 → GO 필요). 구현 후 Editor 작업: `UiScreenCatalog`에 Gacha·AcquireResult 슬롯 연결. spec §19 동기화 남은 것: genetics-breeding / hero-data-model / meta-ui / match-flow / migration §7 / UE spec SUPERSEDED 표기 — 해당 슬라이스에서 처리. A1 리뷰 LOW(다음에 해당 파일 손댈 때): 컬렉션·상세 화면이 등급 문자열을 직접 읽음 → `HeroGrades.Of`로 이관. **CLI**: CSV를 바꿨으면 재임포트를 먼저 돌리기(안 하면 `EssenceTypeTable` 로드 실패로 테스트가 깨짐). 커밋 제외 유지: probuilder `Settings.json`, `Mobile_RPAsset.asset`.
- **다음 세션 시작점 (2026-10-12)**: 8단계 완료(커밋 진행). ➡️ **다음 = 9단계 "획득"**(migration §7). spec 작성 전 UE `hero-acquisition.md` · `meta-cycle.md`(브리딩 UI §15) 확정 결정 대조표 필수. **Editor 팁**: uGUI TMP 폰트 ≠ UITK 폰트 — TMP는 `Create > TextMeshPro > Font Asset > SDF` + `TMP Settings` Fallback 등록 / 빌드시트엔 위치값까지(이번에 겹칠 뻔) / HUD 이름 규칙 `Txt_*`/`Btn_*`. 남은 ⏸: TacticEdit HeroView 선택 링 · 팝업 상단 여백 120px 튜닝 · 결과 연출(10단계/v2). 커밋 제외 유지: probuilder `Settings.json`, `Mobile_RPAsset.asset`(URP 자동 버전업).
- **다음 세션 시작점 (2026-10-08)**: 8단계 S5 완료(커밋 진행). ➡️ **다음 = S6 "TacticEdit 30초 + HUD"**(spec §8.8·§8.10). **착수 전 필수**: UE `match-ui` §14 대조표(카메라 = 기존 관전 카메라 그대로, 카운트다운 = MatchHud 시간 칸 재활용, Ready = 조기 종료, TacticEdit 수정 즉시 반영, HUD↔UITK 겹침 순서 확인). S6 범위: `MatchController` TacticEdit 30초(stub 제거)·`ApplyPlayerTactics`·`EndTacticEdit` / `MatchEntry` TacticEdit push·pop / 화면 TacticEdit 모드(배치 잠금·사망자 흐리게·HeroView 토큰 클릭) / `MatchHud` UI asmdef 이관(git mv + .meta) + MatchEnd "로비로". combat-ai §11.4 "역할 라운드 간 불변" 정정 필요. **CLI 주의**: `Start-Process -Wait` 금지(자식 프로세스까지 기다려 멈춤) → `-PassThru` + `WaitForExit()`.
- **다음 세션 시작점 (2026-10-07)**: 8단계 S4 완료(커밋 진행). ➡️ **다음 = S5 "전투 준비 + 로비→매치 핸드오프"**(spec §8.6~§8.7, Match 씬에 `FormationStage`(무대 평면 없이 실제 맵) + `MatchEntry` + Setup 모드). **착수 전 필수**: UE `docs/specs/match-ui.md` §12~§14 확정 결정 ↔ meta-ui §8 대조표를 만들어 유지/변경을 사용자에게 확인(CLAUDE.md 규칙). S5 처리할 TODO: `RespawnPawns`의 `DespawnAll`이 적 미리보기 폰도 지움 / `DeckPresetData.TeamStance` 문자열→`CombatStance` 파싱. S6 메모: 전술 편집 카메라 = 관전 카메라 그대로, 카운트다운 = 매치 HUD 시간 칸(UE 결정). **교훈**: UXML 주석 `--` = 빈 템플릿(테스트로 가드) / 스펙 작성 시 UE 확정 결정 대조 필수 / 진단은 추측 대신 `[DIAG]` 로그로 실측(최신 컴파일 반영 여부부터 확인). 터치 제스처(하단 리스트 스크롤 vs 드래그)는 모바일 단계 재검증.
- **다음 세션 시작점 (2026-10-06)**: S4-0 완료(커밋 진행). ➡️ **S4 본작업 재개** — Opus 구현 에이전트에 S4 지시(meta-ui §7·§8 DeckEdit), 작전 드롭다운은 `GetRows<TacticConditionData/TacticActionData>()` 사용. **교훈**: 사용자 답이 질문 형태("~하는 게 낫지 않아?")면 범위가 큰 변경(결정성 경로·호출부 다수)은 착수 전에 한 번 더 확인하고, 스펙 문단을 먼저 쓴다(S4-0은 구현 후 사후 작성됨). **테스트 팁**: `LogAssert.NoUnexpectedReceived()`는 Info 포함 모든 로그에 걸림 — LoadAll처럼 정상 로그가 나오는 테스트에선 못 씀.
- **다음 세션 시작점 (2026-10-02 S3 후)**: S3 완료·커밋 진행. ➡️ **다음 = S4 "3D 편성 필드 + 덱 편집"**(spec §7·§8 — `FormationField`/`FormationPawn`/`FormationStage` + `FormationScreen` DeckEdit + 로비 편성 무대, Lobby 씬에 Cinemachine 카메라 2개 + 무대 빌드시트). 구현 모델은 GO 시 제안. **UITK 팁(이번 세션)**: 화면 루트는 `ScreenController`가 절대 위치로 꽉 채움(오버레이가 flex 공간을 나눠 쓰지 않음) / ListView 행 hover는 기본 테마가 칠함 → 리스트 범위로 투명 덮어쓰기 / 배경 클릭 닫기는 PointerDown과 Click이 둘 다 배경일 때만.
- **다음 세션 시작점 (2026-10-02)**: 8단계 S2 완료·스모크 통과(커밋 진행). ➡️ **다음 = S3 "컬렉션 + 영웅 상세"**(카탈로그에 Collection/HeroDetail/CollectionCard 슬롯 추가 → 사용자 드래그). 먼저 위 "S2 스모크 세부 미확인" 3건 확인. **Editor 작업 팁(이번 세션에서 확인)**: ① 빌드시트 트리의 하위 항목 = **같은 GameObject의 컴포넌트**(자식 오브젝트 아님) — 다음 빌드시트부터 "GameObject / 컴포넌트" 구분해서 표기 ② UITK 폰트 = TTF 우클릭 **Create > Text Core > Font Asset > SDF**(TMP Font Asset 아님, Atlas = Dynamic) ③ Unity 6 EventSystem은 생성 시 `InputSystemUIInputModule`이 이미 붙음(Replace 버튼 없음 = 정상).
- **다음 세션 시작점 (2026-10-01)**: 8단계 S1 완료·CLI 통과(커밋 진행). ➡️ **다음 = S2 "UITK 기반 + 로비"**(UI asmdef += Match/TextMeshPro/InputSystem 승인 필요, 모델 Sonnet 제안). 끝나면 빌드시트로 Lobby 씬·PanelSettings·카탈로그·폰트 사용자 작업 → 첫 Play Mode 스모크. **CLI 주의**: PowerShell `& Unity.exe`는 즉시 반환 → `Get-Process Unity` + `Wait-Process`로 끝까지 기다린 뒤 로그의 `Exiting with code` 확인. **세션 시작 읽기: 이 파일 → docs/specs/meta-ui.md → CLAUDE.md.**
- **다음 세션 시작점 (2026-09-15)**: **2단계 "정적 데이터 파이프라인" 완료·검증**(EditMode 23종 + Play Mode 스모크 통과, 커밋 진행). ➡️ **다음 = migration §7 3단계 "영웅 데이터 모델"** — `HeroInfo`/`HeroGeneticInfo`/`AllelePool`/`ParentSnapshot` POCO(Data) + 컬렉션 서비스(Meta/Core) + `SaveData` 섹션. 데이터 조회는 `GameServices.Data`(BundledJsonProvider)로 이미 가능(예: `GetCharacter(id)`로 초기 영웅 생성). 유전 모델·발현 규칙은 `docs/design/02-systems/genetics.md` + 아카이브 `genetics-*`에서 이식. **세션 시작 읽기: 이 파일 → migration/unreal-to-unity.md → architecture.md → CLAUDE.md.**
- **다음 세션 시작점 (2026-09-14)**: **1단계 "프로젝트 기반" 완료·검증**(EditMode 10종 + Play Mode 스모크 통과, 커밋 진행). ➡️ **다음 = migration §7 2단계 "정적 데이터 파이프라인"** — CSV 11종 → JSON 변환기(Editor asmdef) → POCO 로드 → `BundledJsonProvider`(`IGameDataProvider` 실구현: `GetConstant<T>` 타입 파싱 + 리치 테이블 getter 추가, 현 Stub 교체) + `GameData` 파사드. csv 스키마·잠정 수치는 아카이브 §9(`docs/specs/_archive/combat-*`)에서 이식. **위임 워크플로 정착**: spec → `unity-csharp-implementer` → `unity-csharp-reviewer` → 컴파일(Unity 자동) → EditMode 테스트 → Play Mode 스모크. **세션 시작 읽기: 이 파일 → migration/unreal-to-unity.md → architecture.md → CLAUDE.md.**
- **다음 세션 시작점 (2026-09-10)**: 언리얼→유니티 전환 문서 현행화 완료(ADR 5건 + migration 문서 + CLAUDE.md + architecture.md, 커밋 예정). Git master + GitHub push 완료. ➡️ **다음 = Unity 재구현 1단계 "프로젝트 기반"**(migration §7): asmdef 도메인 구조 + GameBootstrap/GameServices + CombatRng(xorshift 결정성) + IGameDataProvider(CSV→JSON→POCO) 골격 + SaveService(JSON). 그 시점에 `unity-csharp-implementer/reviewer` 에이전트 생성. UE 알고리즘/데이터/디자인은 `docs/specs/_archive/` + `docs/design/`에서 이식. **세션 시작 읽기 순서: 이 파일 → migration/unreal-to-unity.md → architecture.md → CLAUDE.md.**
- **⚠️ 유니티 전환 맥락 (2026-09-10)**: 아래 UE 시절 메모·막힘·활성명세는 대부분 참조용 히스토리. GAS/UMG/CommonUI/PIE/UBT/State Tree 관련 항목은 Unity에서 무효(각각 순수 C# 전투 / uGUI+UI Toolkit 하이브리드 / Play Mode / 자동컴파일 / 데이터 주도 AI 그래프로 대체). 알고리즘·수치·디자인 결정(유전 모델·3계층 AI·클래스값·보상 공식 등)은 유효 = 이식 대상.
- **다음 세션 시작점 (2026-09-03)**: 전투 시각화 슬라이스 1+2 완료·PIE 검증(미커밋). ➡️ **다음 = ① 커밋(C++ 5파일 + BP/자산 + 재임포트 anims + SceneImport 삭제, docs/feat/content 분할) → ② combat-visuals archive → ③ 첫 플레이어블 전체 루프 통합(다음 할 일 #7).** 프로젝타일 정식 자산·impact VFX·hit-react는 combat-visuals §10 백로그(v2).
- **⚠️ AnimBP Template 함정 (2026-09-03)**: State 안 Sequence Player를 **Output Animation Pose에 연결**해야 애니 나옴(안 하면 빈 포즈). 몽타주 슬롯 = 메인 AnimGraph에 **Slot 'DefaultSlot'** 필수(C++ Montage_Play 대상). placeholder 애니 스케일/축은 컴포넌트 스케일 + Import Rotation으로 보정.
- **다음 세션 시작점 (2026-09-01)**: UI 재스킨 Phase 2~6 = C++·WBP 배치·**PIE 검증까지 완료**(spec §16~19 정밀화 완료, 미커밋). ➡️ **다음 = ① C++ + WBP 함께 커밋(type별 분할) → ② 아카이빙(ui-reskin §0~§19, 커밋 해시 참조) → ③ 폰트(Cinzel/NotoSansKR/Rajdhani, 한글 fallback)·클래스아이콘 PNG 임포트.** 그 뒤 첫 플레이어블 전체 루프 통합 검증(다음 할 일 #7).
- **⚠️ 얇은 ProgressBar 채움 안 보임 = Border Padding (2026-09-01)**: UProgressBar `Border Padding`은 채움을 각 변에서 안쪽으로 미는 여백 → H14 바에 세로 7이면 채움높이 0이 돼 색이 아예 안 참. 얇은 바는 **Border Padding=(0,0)** + Bar Fill Style=Scale(Mask 지양). 색은 위젯 `Fill Color and Opacity`(Fill Image tint=흰색 유지, 곱셈). MatchHUD 팀색=pawn과 통일(7CB3F4/F4897C).
- **⚠️ Canvas 자식이 내용따라 안 커짐 = Size To Content OFF (2026-09-01)**: Canvas Panel 슬롯은 기본 고정크기. HeroDetailPanel처럼 내용(작전 8행)따라 자라야 하면 **Canvas 슬롯 Size To Content(Auto Size) ON** + 루트 Size Box는 Width Override만(Height Override 끔) + 컨테이너 슬롯 Auto. PositionNearPawn은 위치만 세팅(크기 미변경)이라 Size To Content 필수.
- **다음 세션 시작점 (2026-07-27)**: **메타 사이클 전체(slice 1~6) 구현+커밋 완료.** 브리딩 UI(§15) 3분할 커밋(eae5e5d/7967a7b/4d99a40) + 팝업 fix(f4692ab). ➡️ **다음 = 첫 플레이어블 프로토타입** — 로비→덱→매치→전투→결과→로비 전체 루프를 통째로 돌려보며 흐름 구멍/UX 폴리시 잡기. 개별 시스템(자동전투·매치UI A·B·C·가챠·영입·메타 사이클)은 다 완비. 통합 관점 첫 세션이라 "실제로 한 바퀴 돌려보기"(PIE 로비 시작→덱 프리셋→매치→결과→복귀)부터 권장.
- **⚠️ 위젯 delegate 라이프사이클 (2026-07-24 ADR, 재발 방지)**: 바인딩/언바인딩은 **짝이 맞는 쌍**(`NativeConstruct`↔`NativeDestruct` 또는 `NativeOnActivated`↔`NativeOnDeactivated`). `NativeOnInitialized`(1회)+`NativeDestruct`(매번) 조합 금지 — CommonUI가 위젯 인스턴스를 **재활용**해서 두 번째 사용부터 조용히 죽는다(렌더·호버는 정상, 클릭/갱신만 죽음 → 진단 매우 어려움). **진단 휴리스틱**: "호버 O / 클릭 X" + "N번째부터" = 바인딩 라이프사이클 1순위 의심.
- **UE 5.8 Substrate 켜짐 (`r.Substrate=True`, Config/DefaultEngine.ini)** — 머티리얼은 예전 Translucent 대신 transmittance/Additive 모드. **의도적 설정인지 + 모바일 타깃(PC+모바일) 영향 확인 필요** (다음 세션 git 로그로 언제 켜졌는지 확인).
- **세션 시작 시 읽을 순서**: 이 파일 → `docs/design/00-overview.md` → `docs/design/02-systems/genetics.md` → `docs/design/02-systems/combat.md` → `docs/specs/genetics.md` → `docs/decisions.md` (ADR 28건)
- **다음 작업 사이클 (C2 마무리 후) 시작 시점**: UE 5.7 → 5.8 업그레이드 + Unreal MCP 도입 ADR. 본격 UI (가챠/영입/덱빌딩) + 자산 자동화. 마이그레이션 비용 vs 가치 평가 후 진행 (2026-06-26 결정)
- **유전 시스템 = 게임 정체성**. 풀 누적 + 인자 강도 + Data/Info 명명 + IsValid 우선
- **자동전투/매치 시스템 = 게임의 진짜 본체**. 3계층 의사결정 (팀 지침 / 영웅 역할 / 영웅 작전) + 가중 추첨 + 거리 기반 전술
- **데이터 표현 규약 (ADR 2026-05-19)**: 정적 = Data, 동적 = Info, 기획 ID = int32, 인스턴스 ID = FGuid
- **Server-Authoritative**: 영웅 생성/유전/교배/매치 시뮬 모두 서버 권한. MVP는 클라 단일 머신 (마이그레이션 친화 설계)
- **로비 모드 데이터 (ADR 2026-05-22)**: UPlayerInfoSubsystem + UHeroCollectionSubsystem + UBreedingSlotSubsystem
- **Breeding Slot (ADR 2026-05-22)**: 3슬롯, 양친 세대 합산 시간, 시간 단축 BM
- **자동전투 핵심 결정 (ADR 2026-05-26)**: 5명/매치, HP 누적, 누적 HP 합 승부, 자유 배치, Football Manager 패턴 3계층, 동시 평가 utility 합산 + 가중 추첨, 클래스/역할 별개
- **클래스 5종**: Warrior / Rogue / Archer / Mage / Healer (Tanker/Support 제거)
- **영웅 역할 5종**: Guardian / Berserker / Stalker / Slayer / Sage (스포츠 용어 폐기)
- **팀 지침 4 카테고리**: 전투 자세 / 진형 밀도 / 교전 거리 / 타겟 집중도 (축구 용어 폐기)
- **가중 추첨 핵심**: 최고 utility 단일 선택 X — 자동전투 단조로움 방지
- **CLAUDE.md 룰**: IsValid() 우선 / 도메인별 enum 헤더 / Rule migration policy (opportunistic)
- **`combat.md` 명세 작성 시**: BehaviorEvaluator의 utility 합산 알고리즘, 가중치 잠정값, 거리 기반 시야/타게팅, 도트 0.5s 별도 처리, 시드 RNG 결정성
- **CharacterTable 마이그레이션 필요**: ClassId 컬럼 추가 (구현 시점)
- **신규 csv (구현 단계)**: ClassTable, HeroRoleTable, TeamInstructionTable, ConditionTable, ActionTable, SeasonRewardTable
- **PlayerController C++ 만들 때**: CheatClass = UGeneticsCheatManager + GameMode 설정
- **GAS 도입 (ADR 2026-05-27)**: 매치 중 전투 상태는 GAS (AbilitySystemComponent + UHeroAttributeSet + GameplayTags). 매치 외 상태(컬렉션/교배)는 GAS 미사용. 결정성 RNG는 `FCombatRng` 헬퍼로 명시 통제 — GAS 어디서도 `FMath::Rand*()` 직접 호출 금지
- **GAS 패턴 컨벤션**: ASC + AttributeSet은 AHeroPawn이 소유 (`CreateDefaultSubobject`). 매치 중에만 `InitializeForMatch` / `TearDownAfterMatch`로 부착·정리. 클래스/역할 태그는 Loose 태그 (영구), 상태 태그(Alive/Dead/Stunned 등)는 매치 단위. `UAbilitySystemGlobals::Get().InitGlobalData()`는 모듈 `StartupModule`에서 호출 (필수)
- **CombatGameplayTags**: Native C++ 태그 (UE_DECLARE/DEFINE_GAMEPLAY_TAG). v1은 native만, v2 이후 `.ini` 확장 가능
- **클래스 시스템 (§7, 2026-06-05)**: FClassData USTRUCT + ClassTable.csv 5 row (Warrior/Rogue/Archer/Mage/Healer). CharacterTable ClassId FName 컬럼. `GetClassTagForId(FName)` TMap 매핑 본격. `BaseClassId`/`TierLevel` 승급 시스템 자리잡기 (v1 모두 자기 자신/1, v2 디자인 §9.2)
- **미스율 → 회피율 전환 (2026-06-05)**: HitChance(공격자) 제거 → EvadeChance(방어자 Target 기준). Rogue/Archer만 회피 5%. v1엔 RollHit 유지 (v2 미스+회피 합산 가능성)
- **Healer 차별화**: CritMul 2.0 (다른 클래스 1.5). 드물지만 강력한 대박 힐. CritChance 5%
- **자산 preload 시스템**: `UAssetPreloadSubsystem` 신규 (§2.8). API 미니멀 — `RequestPreload(Paths, OnComplete)` + 도메인 헬퍼 `PreloadHeroes`. **영구 보유 정책** (v1 Release 거의 호출 안 함, FStreamableManager ref-counting + 중복 자동 처리). v2 확장 여지 (GroupTag / LRU / 메모리 임계) — spec 마지막 백로그 참조
- **매치 프레임워크 (ADR 2026-05-28)**: `AMatchGameMode` (서버 권한, Tick = 매치 시간 누적 + 배속 곱) + `AMatchGameState` (Replicated) + `UMatchSubsystem` (매치 외부 — 매칭/OpenLevel/보상 정산) + `ASpectatorPawn` (관전 카메라). State Tree 미사용 (§4 영웅 AI에서 본격 검토)
- **PvP 모드 통합 (ADR 2026-05-28)**: 동기/비동기 같은 로직 + NetMode 자동 분기 + stub 패턴. v1 매칭 서버 / 데디서버 / HTTP 백엔드 = stub. PIE 2-client + ListenServer로 동기 PvP 검증
- **정적 검사 도구셋 (ADR 2026-06-01)**: reviewer 에이전트 (Spec/ADR/UE 관용구) + clang-format (포맷팅) + clang-tidy (UE friendly 화이트리스트 룰). 영역 분담: lint=일반 C++ 함정 / reviewer=의미·의도 / UHT=매크로 검증
- **Spec Writing Checklist + PIE Smoke Test 의무 (CLAUDE.md)** — 명세 단계에 라이프사이클/이벤트/통신 패턴/mental simulation 명시. 구현 후 5분 PIE 검증. 2026-06-01 §2 BeginPlay 흐름 누락 사례에서 교훈
- **§2 정식 흐름 (2026-06-04 보강)** — BootstrapTestMatch 제거 + `InitializeMatch(Context)` + `SpawnHeroPawns` + `SpawnTeamPawns`. BeginPlay에서 UMatchSubsystem pull. TransitionToState FormationTacticSetup case → SpawnHeroPawns. EndMatch에 Pawn TearDown 루프
- **위치 책임 호출자 위임 (§1.6 갱신)** — AHeroPawn::InitializeForMatch가 SetActorLocation 호출 안 함. SpawnTeamPawns의 SpawnActor Pos가 곧 위치. Self-play 위치 충돌 fix
- **Self-play 패턴** — 사용자 덱 양쪽 복사 + CharacterTable 1~3번 fallback. mutable 필드 충돌 §3 deep-copy 재검토
- **§3 시뮬레이션 (2026-06-05)** — 시뮬 틱 30Hz (모바일 30fps 1:1 동기). 도트 0.5s 누적기 별도 (MatchElapsedTime 기반, 33ms jitter 허용). 영웅 행동 사이클 (사거리 밖 직선 이동 / 사거리 안 + 쿨다운 중 kiting 90%). UGameplayAbility_BasicAttack + UGE_Damage (SetByCaller IncomingDamage) + UGE_Cooldown_BasicAttack
- **데미지 공식 (§3.8)** — `max(Attack - Defense×0.5, 1) × Crit × Variance(±10%)`. v1 잠정: HitChance 95% / CritChance 5% / CritMul 1.5. 클래스별 차이는 §7 ClassTable
- **결정성 RNG 단위 테스트 (§3.13)** — ComputeAttackResultRaw 순수 함수 + Automation Test 3건. v2 서버 검증 회귀 방지
- **전멸 시 매치 즉시 종료 (디자인 §4.3 보강 2026-06-05)** — EndRound에서 IsAnyTeamWiped 체크 → MatchEnd. 사망 영웅 부활 X, 남은 라운드 의미 없음
- **`UPROPERTY(Category=...)` 노출 키워드 필수** — UHT `WarningsAsErrors` 모드. EditAnywhere/VisibleAnywhere/BlueprintReadOnly 등 명시 필요. reviewer 잠재 trap 패턴 후보
- **`EAutomationTestFlags`** — UE 5.7에서 `ApplicationContextMask` deprecated. `EditorContext|ClientContext` 명시 사용
- **UGameplayEffect API 마이그레이션 완료 (2026-06-09)** — `InheritableOwnedTagsContainer` → `UTargetTagsGameplayEffectComponent::SetAndApplyTargetTagChanges` / `InstancingPolicy::NonInstanced` → `InstancedPerActor`. UE 5.7 warning C4996 강제 트리거로 v3+ 백로그에서 즉시 처리. CLAUDE.md v3+ 항목 제거 완료
- **매치 맵 자산** — `Content/Maps/Match_Default.umap` (GameMode Override = `AMatchGameMode`) + `Content/Maps/Lobby_Default.umap` 생성됨. Project Settings → Game Default Map = Lobby_Default 설정 가능
- **Cheat Manager 활성 패턴** — v1엔 `UFUNCTION(Exec)` 함수 직접 콘솔 호출 (`ke * ForceEndMatchAtCurrentState`). CheatClass 정식 설정은 BP_PlayerController 만들고 World Settings에 지정
- **§4 BehaviorEvaluator (2026-06-10)** — utility 합산 framework (작전 슬롯 + Role + TeamInstruction). WeightedPick 가중 추첨. State Tree 미사용 (v2 후보)
- **§5 영웅 작전 평가 (2026-06-12)** — FConditionEvaluator / FActionExecutor / csv 3종 (ConditionTable / ActionTable / DefaultTacticTable). ConditionId=0 = always-true (designer intent warning)
- **§6 영웅 역할 3축 (2026-06-15)** — Position(HoldLine/Advance/Flank/Retreat/Roam) / Target(Nearest/LowestHP/HighestHP/HighestThreat) / Reaction(Independent/Protector/Assistant/Avenger/Opportunist). Football Manager 패턴 + Reaction 우선 override + 5초 timeout
- **HoldLine 의미 = 팀 보호 + 서브 딜** (탱커 정체성). 자기보다 앞에 공격받는 동료 + 200cm 앞 보호. 없으면 Roam
- **Retreat stable zone (2026-06-15 축소)** — `AttackRange × 0.95 ~ × 1.00`. 사거리 안쪽이라 stable에서도 BasicAttack 자연 발동. 이전 0.85~1.05는 mirror 대치 deadlock 유발
- **Reaction 로그 이벤트 기반 (2026-06-15)** — `LastLoggedReactionType` / `LastLoggedReactionTarget` cache. 매 sim tick polling 폭주 회피. 동일 패턴 `LastLoggedPosition` 등 Position 분기에도 적용
- **로그 카테고리 분리** — LogCombatReaction / LogCombatRole / LogCombatMove / LogCombatDamage. 검증 시 콘솔에서 카테고리별 verbosity 조정
- **Self-play mirror 한계** — v1 stub 양 팀 동일 영웅. mirror 대치 상황 자연 발생. Retreat zone 축소로 deadlock 회피. v2 백엔드 본격 시 다른 영웅 set 가능
- **§8 보상 시스템 (2026-06-16~17)** — UMatchSubsystem::HandleMatchEnded 본격 + USeasonSubsystem 신규 + MatchRewardTable + SeasonRewardTable
- **승점 공식**: `BaseDelta(linear) + WipeBonus(±2)`, final clamp 없음. Max 12 / Min -12 가능. Wipe 보너스는 IsAlive() 기준 (IsAnyTeamWiped와 일관)
- **MaxPossibleScore = Σ(MyTeam Hero MaxHP)** — 승점 정규화 분모. FMatchResult에 필드 추가. ComputeResult에서 TearDown 전 채움 (Pawn iteration 가능 시점)
- **RankPoint 영속화 (2026-06-17)** — baseline 1000 + floor 0. SaveGame에 SeasonId/SeasonRankPoint (PlayerInfo 패턴 미러). SeasonId mismatch 시 baseline 리셋 (v2 시즌 변경 자연 처리)
- **SeasonRewardTable csv first-match** — 디자이너가 csv 순서로 우선순위 표현. `RankAbsoluteMax` 활성 row가 위쪽 (T1~T50), `RankPercentTopMax` row 아래쪽 (Top10p~Participate). UE `GetRowNames()`가 csv 순서 보존 가정 (v2 검증 필요)
- **MatchRewardTable RowName 규약** — `{PvPMode}{Outcome}` (예: `SyncWin`, `AsyncLose`). `EMatchMode::SyncPvP` → "Sync", `AsyncPvP` → "Async" 매핑
- **HeroExp 분배 v2** — v1엔 NotImpl 마커 로그만. AddHeroExpForAll 함수 없음 (UPlayerInfoSubsystem에 없음). 매치당 분배 로직 v2 결정
- **ForcedEnd Outcome** — 보상 미지급 + RankPoint 변화 없음 (HandleMatchEnded early skip). 치트/연결 끊김 등
- **UGeneticsCheatManager Cheat_* 11개 모두 dead (v1)** — `UCLASS(Within=PlayerController)` + CheatClass 미설정 → 인스턴스 X. BP_PlayerController + CheatClass=UGeneticsCheatManager 설정이 일괄 활성화 트리거. v1엔 `ke *` 직접 도달 가능한 함수만 cheat 가능 (Actor::UFUNCTION(Exec) 또는 Subsystem::BlueprintCallable)
- **`ke * FuncName` 작동 조건** — UFUNCTION(Exec) on Actor (PlayerController/Pawn/HUD/GameMode/GameState/CheatManager 인스턴스) 또는 UFUNCTION(BlueprintCallable) on 도달 가능한 UObject (포함 GameInstanceSubsystem). UCLASS(Within=X) 클래스는 X 인스턴스 필요
- **§9 csv 라인업 (2026-06-17~18)** — 11개 csv 카탈로그 + 컨벤션 메타 가이드. ADR 2026-06-18 "csv 라인업 컨벤션" 참조
- **RowName 정책**: int32 디폴트 (자동 증가 / 카테고리 점프 OK 예: 1,2,3,10,11,100). ConstantTable만 FName 예외 (키 자체가 의미)
- **USTRUCT 이름 컨벤션**: Generic 이름(FClassData) 회피, 도메인 접두 (Hero/Tactic/Match/Season). UClass 같은 UE 핵심 타입 충돌 회피
- **Lookup 패턴 2가지**: (1) Row ID 직접 (CharacterTable: int → FName 변환) / (2) 컬럼 기반 linear scan (FindHeroClassByClassId 등, v1 row≤100 부담 X, v2 100+ 캐시 헬퍼)
- **csv 파일명**: 모두 PascalCase + Table 접미 (CharacterTable.csv / HeroClassTable.csv). 신규 csv도 동일 패턴
- **csv → DataTable .uasset 임포트** — 매뉴얼 (Content Browser → Reimport). v2+ Source Path 자동 / v3+ Python script 백로그
- **공유 SaveGame 슬롯 `FantasyManagerSlot0`** — PlayerInfo + Season + Heroes + BreedingSlots 모두 단일 슬롯 공유. 새 도메인은 자체 LoadFromFile/SaveToFile 헬퍼로 (PlayerInfoSubsystem 패턴)
- **다국어 v3+ Hybrid** — csv source of truth + Python script로 StringTable .uasset auto-gen + FText runtime culture swap. v1 한국어 hardcoded
- **Unity build 심볼 충돌 방지**: 여러 .cpp가 동일 `static const Foo` 정의하면 Unity build에서 redefinition 에러. **anonymous namespace로 감싸기** (`namespace { const FString X = ...; }`) — 컴파일 단위별 격리 + internal linkage
- **csv reimport 후 PIE 검증 체크**: `LogGameData: Loaded 'XXXTable' (N rows)` 로그로 모든 테이블 로드 확인. uasset 누락 시 LoadObject 실패 + lookup 전부 silent fail
- **매치 UI (A) 자리잡기 완결 상태 (2026-07-03)**: AMatchHUD/ALobbyHUD 분리. UMatchHUDLayoutWidget이 MatchHUDWidget BindWidget으로 붙박이 (Lobby PlayerInfoWidget 패턴 대응). UMatchSubsystem::OnMatchEnded가 완성된 Result 담아서 broadcast (GameMode::OnMatchEndedEvent는 미완성 Result — 리스너 방향 UMatchSubsystem 사용)
- **UI 컨벤션 (ADR 2026-07-03)**: state-driven WBP는 C++ base class에서 BindWidget + delegate. WBP Event Graph는 시각 표현(anim/hover)만. 5개 WBP 마이그레이션 완료 (2026-07-03). 신규 WBP는 처음부터 이 방식으로
- **v1 매치 모드 = AsyncPvP (2026-07-03)**: 배속 UX 위해 self-play도 Async로 통일. v2 실제 동기 PvP 도입 시 UI 분기 추가
- **HealthBar 자리잡기 (2026-07-03)**: Screen Space + AbsoluteScale. Location은 InitializeForMatch에서 mesh scale로 나눠 world 300cm 통일. BP override 무의미 (매번 덮어씀)
- **배속 결정성 (2026-07-06 gross fix)**: 진짜 원인은 GAS 쿨다운 GE 월드시계 감소였음(이동 discretization 오진, sub-tick loop은 이미 존재). BasicAttack 쿨다운을 AHeroPawn sim-tick 구동으로 전환해 라운드 넘어감 해소. **잔여 bit-identical 비결정**(프레임 단위 라운드종료 체크 + `DeltaSeconds×SpeedMultiplier` float 누적)은 v2 서버 재시뮬 시 라운드종료 체크를 fixed-timestep 루프에 넣어 해결. ADR 2026-07-06 참조

## 최근 완료 (moved 2026-11-19, 마무리)

- 2026-11-12: **두 번째 칸 1단계 측정** (`TeamSlot2Experiment`) — T8 일점사 나, T14 +15/10, T11 15초 폭발·15초 탈진 확정.

## 현재 집중 작업 (moved 2026-11-20)

**(이전)** **팀 전술 §12 재측정 + 보존 대가 + 상태 아이콘 줄 완료** (2026-11-18) — 재측정에서 보존이 지배 전략 → 대가 "복귀 후 받는 피해 +10%"(ADR 2026-11-17), 회복 조기 복귀 삭제, 후퇴 6초 고정, K=1 확정. 실험 중 `AffectsDamage` 게이트 누락 발견·수정 + 가드 테스트. 리뷰 M1(카운트다운이 정확히 0이면 대가 누락) → spec "0 이하" 정정 후 수정. 전투 화면 상태 아이콘 줄(효과 기준 8종, §9.2), HP 바 ×1.5, 전술 설명 2줄 줄바꿈(B안). Play Mode 8종 확인, EditMode 1169 통과·실패 0. **다음 = 결사 항전 보강(조합 기준 측정 먼저) → 근접 미러(강행군 과강), 별도 단계.**

## 최근 완료 (moved 2026-11-20)

- 2026-11-13: **2칸 조합 측정 6회차** (`TeamComboExperiment`) — 결사 12% → 7%. 보존: 회복과 그 변형(피해 감소·이속·부상·기준 30%)은 모두 지배 전략, 회복 0% + 표적 제외로 균형. v1 목록 확정(§6.9), 근접 미러 깊이 v1 허용(Q14), 보강은 v2 백로그, ADR 1건.

## 막힘 / 미해결 질문 (해결됨) (moved 2026-11-20)

- **처리 순서 진영 편향** — ✅ 해결 2026-11-20(combat-sim-core §6.8, ADR). 같은 조합 거울전 0팀 승률이 HeroId 순서에서 근접 42%·원거리 56%였고, 라운드별 교대 동전 + `TeamSlot` 동률로 49~53%. 진영 교환 거울 테스트(`ProcessOrderFairnessTests`) 정확히 일치. Flank `cross == 0` 거울 비대칭(혼자 남은 Flank)도 ✅ 2026-11-20 수정(combat-ai §10.3 H: 0팀 +1·1팀 −1, 거울 테스트 추가, EditMode 1189 통과). 남은 것: `FakeCombatContext` 동률 기준·오래된 HeroId 주석 정리 · 한 판 안의 선후 운 제거(⏸ v2 백로그, §6.8 끝).

## 미래의 나에게 메모 (moved 2026-11-20)

- **다음 세션 시작점 (2026-11-18)**: ➡️ 결사 항전 보강 — 먼저 조합 기준 측정으로 "맞는 캐릭터가 없다" 가설 확인 → 그다음 근접 미러(강행군 69%). 함정: (1) 새 실험 레버는 긴 측정 전에 모든 매치업에서 실제로 걸리는지 횟수부터 셀 것(`AffectsDamage` 같은 게이트) (2) 상태 아이콘 PNG는 `FantasyManager/Art/Generate Status Icon Placeholders`로 만든 임시 — 아트 교체 시 같은 이름 (3) batchmode 후 `Temp/UnityLockfile` 안내.

## 현재 집중 작업 (moved 2026-11-21)

**(이전)** **적 프리셋 2 확장 (3명 → 5명)** (2026-11-18) — 실제 프리셋 라운드 분포 측정(`PresetRoundExperiment`)에서 1라운드 전멸 97%의 원인이 3명 프리셋 2로 확인됨. 후보 3개 측정 후 C안(그라르 2·리나 + 칼·엘렌) 채택(ADR 2026-11-18): 1R 전멸 1%, 기본 전술 23%, 유격 ~50%. 기준선 Q3 잠정 수치는 재측정 결과 11-10과 동일. EditMode 1169 통과·실패 0, Play Mode 배치 확인. **다음 = 근접 미러(강행군 과강), 별도 단계.**

## 최근 완료 (moved 2026-11-21)

- 2026-11-13: **팀 전술 spec + 1단계 구현** — 전술 8종 시뮬 규칙(피해 배율 3곳, 보존 후퇴·표적 제외·동시 후퇴 상한), 자세 제거, CSV 3종, 조립·라운드 사이 적용, 신규 테스트 3파일. spec 3개 정정(design combat §7, combat-ai, meta-ui). 구현 중 스펙 이탈 9건을 사후 정정한 것을 계기로 "스펙 먼저" 규칙 보강.

## 막힘 / 미해결 질문 (해결됨) (moved 2026-11-21)

- **근접 미러 A3 = 0** (2026-11-17) — 강행군·폭발만 살아남음(강행군 69%). 원인(2026-11-20): 느린 힐러가 대열을 따라옴(`Logs/cli/melee-mirror-cause.md`, design team-tactics §6.10). → 해결: 강행군 상한 ×1.25(ADR 2026-11-20), A3 20%p.

## 미래의 나에게 메모 (moved 2026-11-21)

- **다음 세션 시작점 (2026-11-18 저녁)**: ➡️ 근접 미러 A3 = 0(강행군·폭발만 살아남음). 결사 보강은 보류됨. 프리셋 분포는 `PresetRoundExperiment.Run`으로 다시 잴 수 있음(약 71초).

## 현재 집중 작업 (moved 2026-11-21, 방진 마무리)
**(이전)** **근접 미러 원인 측정 + 진영 공정성 정리** (2026-11-20) — 원인: 강행군이 강한 핵심은 느린 힐러가 대열을 따라오는 것(힐러만 최고 이속 = 73%, 강행군 전체와 같음). 흉내와 실제 sim 차이는 처리 순서. 같은 속도 선후를 HeroId → 라운드별 교대 동전 + 팀 순번으로 바꿈(combat-sim-core §6.8, ADR): 거울전 0팀 승률 42/56% → 49~53%. 전술 매트릭스는 이전 값과 1~2%p 이내라 기존 측정 유효. Flank 축 위 동률도 팀별 방향으로 수정(combat-ai §10.3 H). 진영 교환 거울 테스트 7개, EditMode 1189 통과·실패 0. **다음 = 근접 미러 보강안(힐러 이속 따라잡기 쪽).**

## 최근 완료 (moved 2026-11-21, 방진 마무리)
- 2026-11-16: **팀 전술 2단계** — 편성 화면 2칸 UI, 전투 화면 전술 표시, 아이콘 2종(임시), 드롭다운 목록 테마, 이름표 구조 수정(Label에 자식을 붙이면 크기 계산이 꺼짐 → 바깥 상자 + 안쪽 글자).

## 막힘 / 미해결 질문 (해결됨) (moved 2026-11-21, 방진 마무리)
- **방진 우세** (⏸ spec team-tactics Q-I, 2026-11-20) — 근접 미러에서 방진·일점사를 56% 이상으로 이기는 작전이 없음. 원거리 미러는 남은 조합 4개가 모두 방진(A3 14%p). 방진 수치(4/12)는 흉내 실험에서만 정함. 후보: (a) 수치 낮추기 (b) 혼자 벌칙 올리기 (c) 3명 이상일 때만 효과. 유격에 방진 겨냥 장치는 기각(2026-11-12). → ✅ 2026-11-21 방진 2/8 채택(ADR).

## 미래의 나에게 메모 (moved 2026-11-21, 방진 마무리)
- **다음 세션 시작점 (2026-11-21)**: ➡️ 방진 재측정(Q-I). 기준 = `Logs/cli/forced-march-caps.md`의 ×1.25 열. `RunForcedMarchCaps` 구조를 쓰되 방진이 있는 칸만 다시 돌리면 변형당 약 15분. 볼 것: 근접 미러 방진·일점사의 천적, 원거리 미러 남은 조합 수·A3, A1·A2.
- **다음 세션 시작점 (2026-11-20)**: ➡️ 근접 미러 보강. 원인 표 = `Logs/cli/melee-mirror-cause.md` B·진단 표(힐러만 최고 이속 = 73%, 전사 2명만 = 43%). 보강안은 "강행군이 힐러 이속까지 끌어올리지 않게" 쪽부터. 거울 공정성은 `ProcessOrderFairnessTests`가 지킴.
## 현재 집중 작업 · 최근 완료 · 메모 (moved 2026-11-21, 일점사 마무리)
- **(이전)** **근접 미러 보강 — 강행군 상한 ×1.25** (2026-11-20~21) — 보강안 A·B·C 측정, A(이속 배율 상한)만 효과. 4개 대전에서 ×1.2/1.25/1.3 비교 → ×1.25 채택(ADR 2026-11-20): 근접 미러 남은 조합 1 → 9, A3 0 → 20%p, 강행군 평균 69 → 53%, 강행군·폭발에 천적 생김, 다른 대전은 거의 그대로. 구현 + EditMode 1189 통과·실패 0, Play Mode 문구 확인. **다음 = 방진 재측정(spec Q-I)** — 근접 미러 1위 방진·일점사(61%)를 이길 작전이 없고, 원거리 미러는 방진만 남음.
- 2026-11-17: **팀 전술 §12 재측정 + 보존 대가** — K=1 확정, 보존 대가 "복귀 후 받는 피해 +10%"(+5/+10/+15 비교: +10% = 미러 19%p · A1 3 · 평균 50%), 회복 조기 복귀 삭제, `AffectsDamage` 게이트 누락 수정 + 가드 테스트.
- **다음 세션 시작점 (2026-11-22, 일점사 이전)**: ➡️ 일점사 재측정(Q-J). 기준 = `Logs/cli/phalanx-variants.md`의 2/8 열. `RunPhalanxVariants`와 같은 구조로 일점사가 있는 칸만 다시 돌린다. 변형: 보너스 +20%·리더 받는 피해 +20%. 볼 것: 근접 미러에서 일점사 조합 둘에 천적이 생기는지, 원거리 미러 A3.

## 현재 집중 작업 · 최근 완료 · 막힘 · 메모 (moved 2026-11-23, 공용 토스트 마무리)
- **(이전)** **방진 재측정 → 2/8** (2026-11-21) — 실제 sim 4개 대전에서 5개 변형을 비교했다(2,900칸). 2/8 채택(ADR 2026-11-21): 원거리 미러 남은 조합 4(전부 방진) → 14, A1 3 → 0, 근접 미러 A3 22%p. 혼자 벌칙 강화·시작 조건 변경은 효과가 거의 없었다. 구현 + EditMode 1189 통과·실패 0, Play Mode 문구 확인. **다음 = 일점사 재측정(spec Q-J)**: 근접 미러에서 강행군·일점사와 방진·일점사를 이기는 작전이 없다.
- 2026-11-18: **상태 아이콘 줄** — 효과 기준 8종(`StatusIconRules`/`StatusIconRowView`, 임시 PNG 생성 메뉴), HP 바 ×1.5, 전술 설명 줄바꿈. Play Mode 8종 확인.
- (막힘, 해결 2026-11-23 → meta-ui §19 T1) **공용 토스트** (2026-11-21, UI — 별도 세션에서) — 편성 화면 `SetStatus` 문구 7종("저장했습니다." 등)이 아래 바 `status-label`에 떠서 전술 설명 레이아웃을 밀어낸다. `UI/Framework` `ModalLayer` 옆에 `ShowToast(text)`(화면 중앙, 몇 초 뒤 페이드아웃, 클릭 안 막음)를 두고 `status-label`은 없앤다. 스타일 가이드 "토스트는 공용 컴포넌트 하나"와 맞음. 스펙(meta-ui) 먼저. 정할 것: 표시 시간, 연달아 뜰 때 교체·대기, 실패 문구 색.
- **다음 세션 시작점 (2026-11-22)**: ➡️ 팀 전술 트랙 종료. 첫 플레이어블 통합 검증(`first-playable.md`)으로 복귀. 바로 할 후보: (1) 공용 토스트 — meta-ui 스펙부터, 정할 것: 표시 시간, 연달아 뜰 때, 실패 문구 색 (2) Play Mode로 전술 체감·3라운드 빈도 확인. 측정 실험은 더 하지 않는다(Q-K).

## 현재 집중 작업 · 최근 완료 · 막힘 · 메모 (moved 2026-11-24, Play Mode 전술 체감 확인)
- **(이전)** **일점사 재측정 → +10, v1 전술 수치 측정 종료** (2026-11-21) — 실제 sim 4개 대전에서 5개 변형을 비교했다(2,196칸). +10/리더+20 채택(ADR 2026-11-21): 근접 미러 일점사 평균 55 → 51%, 남은 조합 11 → 13, A1 0. 1위는 어느 변형이든 59%이고 레버만 옮겨 다녀서(강행군·일점사 → 강행군·전력) 고정 조합 측정은 여기서 끝낸다. 남은 약점(강행군 근접 55%, 결사 A2 ❌, 근접 보존 45%, 원거리 A3 16%p)은 플레이테스트로(Q-K ⏸). 구현 + EditMode 통과, Play Mode 문구 확인. **다음 = 팀 전술 트랙을 닫고 첫 플레이어블 통합 검증으로 복귀.**
- 2026-11-18: **적 프리셋 2 5명 확장** — 실제 프리셋 라운드 분포 측정 도구 + 후보 A/B/C 비교(각 4,500판), C 채택. spec `enemy-preset.md` §2.1, CSV·JSON 갱신.
- (막힘, 해결 2026-11-24 → combat-baseline Q6 ✅) **집중 사격 연속 움찔 체감** (⏸ combat-baseline §12 Q6) — 원거리 여럿에게 맞을 때 계속 움찔. Play Mode 확인 후 판단.
- (막힘, 갱신 2026-11-24 → Q3 다시 볼 시점 변경) **기준선 잠정 수치 재검토** (⏸ combat-baseline §11.5 Q3) — 이동 잠금 0.6초·뒷걸음질 ×0.6·근접 공격력 ×1.5·이속 표. 팀 전술 구현 후 Play Mode 확인 때. 2026-11-18 재측정: 11-10과 동일, 확정은 Play Mode 튜닝 때.
- (막힘, 갱신 2026-11-24) **3라운드까지 가는 판이 드묾** (2026-11-18) — 프리셋 1·2 모두 2라운드 종료 95~98%. 라운드 길이·HP 이월 쪽 관찰 항목(⏸, 다시 볼 시점 = 지금(전술 측정 종료) — Play Mode 체감으로).
- **다음 세션 시작점 (2026-11-24)**: ➡️ 공용 토스트 완료. 첫 플레이어블 통합 검증(`first-playable.md`) 계속. 바로 할 후보: Play Mode로 전술 체감·3라운드 빈도 확인. 측정 실험은 더 하지 않는다(Q-K). 토스트 잠정값(위치 `bottom: 300px`, 글자 22px)은 다른 화면에서 어색하면 조정.

## 최근 완료 (moved 2026-11-24, 커밋 전 마무리 훅)
- 2026-11-19: **progress 아카이빙 + 경로별 함정 규칙** — `progress-archive.md` 신설(140KB → 14KB, 문구 무수정·누락 대조 0), end-of-day "짧게 유지" 규칙, 함정 메모 24개 → `.claude/rules/`(ui-toolkit / tests / editor-authoring, 해당 경로 작업 때만 읽힘), 숨은 열린 일 3건 막힘으로 이관.

## 현재 집중 작업 · 최근 완료 · 막힘 (moved 2026-11-25, 덱 리더 L1)
- **(이전)** **공용 토스트 T1** (2026-11-23) — spec meta-ui §19. `ToastLayer`(UiRoot 세 번째 레이어, `UiRoot.Update` + `unscaledDeltaTime` 0.25초 상한, 대기열 상한 없음 + 같은 문구·종류는 한 번만) + `status-label` 6곳 전부 토스트로(시작 팝업 = 막히면 버튼 흐림 + 누르면 사유 토스트). Sonnet 구현·리뷰(HIGH 1: 스케줄러 재개 시 dt 폭주 → `Update` 방식으로 스펙 먼저 고침) → EditMode 1245 중 실패 0 → Play Mode 스모크 통과(모양은 피드백으로 기존 UI 계열 band 사각 판 + 종류색 왼쪽 띠로 개정). **다음 = Play Mode로 전술 체감·3라운드 빈도 확인.**
- 2026-11-20: **근접 미러 원인 측정 + 진영 공정성** — `MeleeMirrorCauseExperiment`·`ProcessOrderCauseExperiment`, combat-sim-core §6.8(동전 + `TeamSlot`), Flank 축 위 팀별 방향, `ProcessOrderFairnessTests`.
- (막힘, 해결 2026-11-25 → `deck-leader.md`) ~~**덱 리더 기능** (team-tactics ⏸ Q13, 2026-11-13 분리) — 덱 편성·저장·UI, 다른 전술·영웅 활용까지 걸린 독립 과제. 팀 전술은 막지 않음(v1 일점사 리더 = 라인업 슬롯 0). 디자인할 때 일점사를 덱 리더로 바꾸고 재측정.~~

## 현재 집중 작업 · 최근 완료 · 메모 (moved 2026-11-25, 덱 리더 L2)
- **(이전)** **Play Mode 전술 체감 확인** (2026-11-24) — 집중 사격 움찔 문제없음(combat-baseline Q6 ✅), 기준선 수치 어색함 없음(Q3 유지), 토스트 값 확정(meta-ui §19). 3라운드까지 간 판은 0회(모두 2라운드, 방진 + 일점사 + 뭉쳐 배치로 1라운드 1회). 새 과제: 전투 박진감과 전술 체감 부족(아래 막힘). **다음 = 그 과제의 방향을 design 문서에서 정하기.**
- 2026-11-20: **강행군 상한 ×1.25** — 보강안 측정 2단계(975 + 2,075칸, `RunForcedMarchVariants`·`RunForcedMarchCaps`), spec team-tactics §3.1·§12 Q-H, `ForcedMarchMaxRatio` 구현·테스트.
- **다음 세션 시작점 (2026-11-25)**: ➡️ Play Mode 전술 체감 확인 완료. 다음 = 박진감(A) / 전술 가시성(B) 과제의 방향을 design 문서에서 정하기 + 3라운드가 필요한지 결정. B는 지금 가진 걸로 손댈 수 있고, A는 밸런스에 영향이 있어 범위부터 정한다.

## 현재 집중 작업 · 최근 완료 · 메모 (moved 2026-11-26, 덱 리더 완료)
- **(이전)** **덱 리더 L1** (2026-11-25) — v1 종료 선언 전 마지막 과제(사용자). design `deck-leader.md` 확정(D1~D10, 리더 효과 카탈로그 13묶음 43종 — 유니콘 오버로드·에르피스 참고, v1 = 캐릭터 8명 배정 8종, 라운드 사이 효과 E 묶음 삭제) → spec 확정(Q-L1~L5, 효과 표시 + 주황 `+N`, 아래 바 리더 요약 136px) → ADR 1 + 연동 문서 7곳 정정 → L1(리더 자질 유전·데이터·세이브 초기화 schema 2·`DeckLeaderRules`) Sonnet 구현·리뷰(MED 2: 필수 표, 골든 값 → spec 먼저) → 변경 전 코드에서 골든 값 6개 추출 → EditMode 1,277 중 실패 0. **다음 = L2 sim(Opus 구현·리뷰).**
- 2026-11-21: **방진 2/8** — 방진 변형 측정(`RunPhalanxVariants`, 2,900칸), spec team-tactics §3.3·§12 Q-I ✅ / Q-J 추가, 상수·CSV·JSON·테스트.
- **다음 세션 시작점 (2026-11-26)**: ➡️ 덱 리더 L2(spec §6·§7·§8.3.2의 `BonusDamage`·§8.6 관찰자) — **Opus 구현·리뷰**(결정성). 브리프: spec 빈칸은 질문으로, 리더 없는 경로는 비트 동일(기존 골든 재사용), team-tactics "리더 = 첫 조립 영웅" 테스트 이름·내용 갱신(§11.2). 그다음 L3 표시 → Editor 작업 1건(`MatchLauncher._statusIconSprites` 8 → 9칸) → L4 측정(시작 전 칸 수·예상 시간 알림). 업데이트 후 첫 실행 = 세이브 초기화(`save.v1.bak` 백업).

## 현재 집중 작업 · 최근 완료 · 메모 (moved 2026-11-27, 데이터 검증기 완료)
**(이전)** **덱 리더 완료** (2026-11-26) — L3 표시 → 마력 순환(연쇄 마법 대체) → L4 측정·수치 확정 → Play Mode 피드백 2회: L5(30초 창 리더 자유 교체·쓰러진 리더 창 진입 때 자동 교체, `리더` 드롭다운, 설명 줄 앞 표시, 임시 리더·은색 왕관·결과 화면 기여 줄 삭제 — ADR) → L5b(아래 바 두 줄 180px, 펼친 목록 최소 380px, 스크롤바 게임 테마, 30초 창 쓰러진 영웅 회색·거부). EditMode 1,423 중 실패 0, Play Mode 확인(사용자). **다음 = 데이터 검증기 또는 v1 종료 선언(사용자 선택).**
- 2026-11-21: **일점사 +10 + 측정 종료** — 일점사 변형 측정(`RunFocusFireVariants`, 2,196칸), spec team-tactics §3.4·§12 Q-J ✅ / Q-K ⏸, 상수·CSV·JSON·테스트(Rules·Sim).
- 2026-11-23: **공용 토스트 T1** — spec meta-ui §19(+ acquisition §10·style-guide §9 동기화), `ToastLayer`·`UiRoot`·USS, 편성·가챠·영입·브리딩·시작 팝업 2곳 이전, `ToastLayerTests`·`AcquisitionToastTests`.
- **다음 세션 시작점 (2026-11-26, 덱 리더 끝)**: ➡️ 데이터 검증기(별도 과제, "다음 할 일") 또는 v1 종료 선언 — 순서는 사용자가 정함. → v1 종료 선언 완료(같은 날).
> - [ ] `[v1 잔여]` **데이터 검증기 (← 다음)** (사용자 2026-11-25, v2 첫 과제보다 먼저) — 임포터 검증 규칙을 한곳에 모아 ID 참조·값 범위·enum 이름을 확인, 오류면 JSON을 만들지 않음. 커밋 훅: CSV가 바뀌었는데 마지막 검증 결과가 통과가 아니면 커밋 차단(검증 결과 파일만 읽음, Unity 실행 없음). 덱 리더와 별도 과제.
> - [x] **v1 종료 선언** (2026-11-26) — ADR + progress 이월 꼬리표 `[v1 잔여]`/`[v2]`/`[v3+]` + `first-playable.md` 상태 + CLAUDE.md Release Stages "(current)" 이동

## 현재 집중 작업 (moved 2026-11-27)
**(이전)** **v1 종료 선언** (2026-11-26, ADR) — first-playable 완료 조건 충족 + v1 과제(3D 비주얼·스킬·팀 전술·덱 리더) 완료. CLAUDE.md Release Stages "(current)" = v2. 열린 항목에 꼬리표 `[v1 잔여]`(v2 기능 작업 전 또는 해당 파일 손댈 때) / `[v2]` / `[v3+]`. 캐릭터·배경 아트 → `[v2]`, "3라운드" ❗ → ⏸. **다음 = 데이터 검증기 `[v1 잔여]` → v2 첫 과제 선택(후보: 맵 지형·이동 지정).**

## 최근 완료 (moved 2026-11-27)
- 2026-11-24: **Play Mode 전술 체감 확인** — combat-baseline Q6 ✅ · Q3 다시 볼 시점 변경, meta-ui §19 토스트 값 확정, team-tactics Q-K 사례 1건, 새 과제(박진감·전술 체감) 등록.

## 막힘 / 미해결 질문 (moved 2026-11-27)
- `[v2]` **맵 지형·이동 지점 지정** (사용자 희망 2026-11-25) — 평지·직선 돌진이 단조롭다. v1 종료 뒤 v2 첫 과제 후보. 추천: 경로 찾기 = sim 안 격자 A*(Unity NavMesh는 결정성·테스트 때문에 sim 밖), 이동 지정 = 배치·30초 창에서만, 맵 1개 + 높이 없는 장애물. design부터.

## 미래의 나에게 메모 (moved 2026-11-27)
- **다음 세션 시작점 (2026-11-26, v1 종료 뒤)**: ➡️ 데이터 검증기 `[v1 잔여]`("다음 할 일" 설명대로 — spec부터) → 그다음 v2 첫 과제 선택(사용자). 꼬리표 뜻: `[v1 잔여]` = v2 기능 작업 전 또는 해당 파일 손댈 때, `[v2]`·`[v3+]` = CLAUDE.md Release Stages 단계. 덱 리더 v2 백로그 = spec `deck-leader.md` §16.

## 최근 완료 (moved 2026-11-30)
- 2026-11-24: **커밋 전 마무리 확인 훅** — `.claude/hooks/require-end-of-day.ps1`(PreToolUse, `git commit` 직전에 마지막 end-of-day 이후 바뀐 파일이 있으면 차단). 이 프로젝트용 ignore(`docs/`·`CLAUDE.md`·`.claude/rules/`·`.meta`), `/end-of-day` 직접 입력 인식, `settings.local.json` 쉼표 오류 수정(훅·권한 무효였음).

## 막힘 / 미해결 질문 (moved 2026-11-30)
- ~~**[공개 전] 커밋 이력 개인정보** (⏸ 2026-11-30) — 커밋 작성자·메시지에 Gmail·네이버 주소와 PC 이름이 남아 있음. 저장소 공개 전에 그대로 둘지, 이력을 다시 써서 지울지 결정(다시 쓰면 해시가 모두 바뀜). 다시 볼 시점 = 저장소를 공개하기 직전.~~ → ✅ 2026-11-30 해결: 124개 커밋 작성자·커미터를 `shnam` + GitHub noreply 주소로 재작성(날짜·내용 유지), force push, 전역 git·Sourcetree 설정 변경, GitHub "Block command line pushes that expose my email" 켬. 문서 속 옛 해시 6곳 갱신.

## 미래의 나에게 메모 (moved 2026-11-30)
- ~~**폰트 OFL 파일 원문 대조 (2026-11-30)**: Fonts 폴더의 OFL 2개는 저작권 문구만 폰트 파일에서 읽었고, 본문은 표준 SIL OFL 1.1 전문을 직접 적었다. 공개 전에 openfontlicense.org 원문과 한 번 대조할 것.~~ → ✅ 2026-11-30 대조 완료: 4조 "and"가 원문은 "or"인 오류 발견 → Google Fonts 공식 `OFL.txt` 원문 그대로 교체.

## 현재 집중 작업 (moved 2026-11-30)
**(이전)** **데이터 검증기 완료** (2026-11-27, ADR) — spec `data-validator.md`. Error 하나면 JSON 21개 모두 미기록(Q11 대체), 결과 파일 `Logs/data-validation/last-result.json`(통과 여부 + CSV SHA-256), 커밋 훅 `require-data-validation.ps1`(`settings.local.json` 등록, 6가지 경우 확인). EditMode 검증기 105 통과(전체 1,528 중 실패 4 → 테스트 수정), 실제 CSV Error 0·JSON diff 0. **다음 = v2 첫 과제 선택(후보: 맵 지형·이동 지정) — design부터.**

## 최근 완료 (moved 2026-11-30)
- 2026-11-25: **덱 리더 design·spec + L1** — design·spec `deck-leader.md`, ADR "덱 리더", genetics·team-tactics·hero-data-model·static-data-pipeline 정정, `LeaderTraitTable`·리더 자질 풀·세이브 schema 2·`DeckLeaderRules`, `LeaderTraitGeneticsTests`(골든 6)·`DeckLeaderRulesTests`·`SaveMigrationTests`.

## 미래의 나에게 메모 (moved 2026-11-30)
- **다음 세션 시작점 (2026-11-27, 데이터 검증기 끝)**: ➡️ v2 첫 과제 선택(사용자) → design부터. 후보 = 맵 지형·이동 지정(사용자 희망), 캐릭터 풀 확장, 박진감·전술 체감, 서버 인프라. CSV를 고치면 커밋 전에 `ConvertAll`(CLI 또는 메뉴)을 돌려야 커밋 훅을 통과한다.

## 현재 집중 작업 (moved 2026-11-30)
**(이전)** **맵 지형·경로 찾기 M1 완료** (2026-11-27, ADR 3건) — design·spec `map-terrain.md`(M1~M6). sim 안 격자 A*(`Combat/Map/` 8파일), 직선 먼저 → A* + 줄 당기기, 경계 clamp 뒤 밀어내기, 대칭 맵에서 팀 1만 좌우 뒤집어 처리해 두 진영 결과가 정확히 거울. 열린 맵 = v1 비트 동일(골든 그대로). EditMode 1539 통과. **다음 = M2 저작 도구(MapAuthoring·내보내기·MapValidator·검증 결과 파일·커밋 훅 — 훅 등록은 diff 먼저).**

## 최근 완료 (moved 2026-11-30)
- 2026-11-25: **덱 리더 L2 + 피해 공식 변경** — `Combat/Leader/`(규칙·카탈로그·관찰자), `CombatSimulation` 리더 훅·`ScaleDamage`, `TeamTacticRules` 합×곱 공식, `MatchAssembler`·`MatchController` 임시 리더, `MatchStatsCollector` 기여, ADR "피해 공식", `Leader*Tests`·`BonusDamageTests`·`InterimLeaderTests`.

## 미래의 나에게 메모 (moved 2026-11-30)
- **다음 세션 시작점 (2026-11-27, 맵 M1 끝)**: ➡️ M2 GO 받기(모델 제안: 저작 도구·검증은 Sonnet, 검증기 거울 짝 찾기는 M1의 `MapShape.FindMirrorPartners` 재사용). M2 할 일 중 잊기 쉬운 것: 내보내기는 오른쪽 짝 좌표를 왼쪽 짝의 정확한 X 반전값으로 쓴다(§8.1), 훅 `require-map-validation.ps1` 등록 전 `settings.json` diff 보여 주기, M5부터 잘못된 장애물 = 맵 로드 실패(`MapFactory.TryCreate`, `TODO(M5)`).

## 현재 집중 작업 (moved 2026-11-30)
**(이전)** **맵 지형 M2 저작 도구 완료** (2026-11-30) — spec `map-terrain.md` §5·§8.1(G1~G6, R1~R10). `MapAuthoring`/`MapObstacle`, 프리팹 저장 시 `MapTable.json` 자동 생성(거울 짝 정확히 맞추기), Scene 뷰 격자 표시, `MapValidator`(대칭·구역 빈 칸 70%·구역 빈 칸 전부 한 덩어리·Addressable 주소), 검증 결과 파일 + 커밋 훅 `require-map-validation.ps1` + 빌드 직전 검사, 회색 상자 맵 2개(Forest·Fortress, 코드 생성). EditMode 1609 통과, Editor 스모크 통과. **다음 = M3 측정(회색 상자 맵 2개 × 진영 공정성·라운드 길이 → 배치 확정).**

## 최근 완료 (moved 2026-11-30)
- 2026-11-26: **덱 리더 L3~L5b** — L3 표시(`LeaderBarRules`·축복 아이콘·`FloatingTextKind.LeaderProc`·주황 `+N`·상세·브리딩), 마력 순환(`SkillCastRefund`), L4 `LeaderTraitExperiment`·수치 확정(CSV·spec §3.1), L5 `MatchController.SetLeader`·`리더` 드롭다운·설명 표시(ADR "30초 창 자유 교체"), L5b 아래 바 두 줄·`Scrollbar.uss`·쓰러진 영웅 회색, `MatchLeaderTests`·`LeaderDisplayTests`.

## 미래의 나에게 메모 (moved 2026-11-30)
- **다음 세션 시작점 (2026-11-30, 맵 M2 끝)**: ➡️ M3 측정 — 회색 상자 맵 2개 × 기존 기준(진영 공정성·라운드 길이), 배치 좌표 확정(`GreyboxMapBuilder` 표 = spec §5.4 `TODO` 잠정). "3라운드까지 가는 판이 없음" ⏸도 이때 본다. 맵을 고치면 Prefab Mode 저장(자동 내보내기) 또는 `Validate Generated Data` 뒤에 커밋(훅). 잊기 쉬운 것: M5부터 잘못된 장애물 = 맵 로드 실패(`MapFactory.TryCreate`, `TODO(M5)`), `MapZoneRect` 기본값은 Meta `PlayerZone` 기본값과 손으로 맞춰 둬야 함(Editor가 Meta를 참조하지 않음).

## 현재 집중 작업 (moved 2026-12-01)
**(이전)** **맵 지형 M3 측정 완료 — 배치 확정** (2026-11-30) — spec `map-terrain.md` §16(QM1·QM2). `MapTerrainExperiment`(열린 맵·Forest·Fortress × 진영 공정·실제 판·상성·비용, 30,600판 7.8분). 진영 공정 46~54% ✅, 판도 차이 두 맵 모두 ✅, 비용 ×2.5·틱당 최대 A* 10 ✅(Q9 안 엶). 라운드 길이는 맵과 무관(2R 전멸 93~98%). Fortress × 프리셋 2(방진·보존) 플레이어 40% → 23% = ⏸QM4(M6에서). §5.4 배치 초안 그대로 확정. **다음 = M4 경유 지점.**

## 최근 완료 (moved 2026-12-01)
- 2026-11-26: **v1 종료 선언** — ADR "v1(MVP) 종료 선언", CLAUDE.md Release Stages "(current)" v1 → v2, `first-playable.md` 상태 완료, progress 이월 꼬리표 `[v1 잔여]`/`[v2]`/`[v3+]`.

## 미래의 나에게 메모 (moved 2026-12-01)
- **다음 세션 시작점 (2026-11-30, 맵 M3 끝)**: ➡️ M4 경유 지점 — 착수 전 확인: UI asmdef가 Combat을 참조하는지(§1, 없으면 `IRoutePreview`), ⏸Q10 선 모양은 M4 Play Mode에서. 측정 재실행 = `-testFilter FantasyManager.Tests.EditMode.MapTerrainExperiment`(약 8분). 잊기 쉬운 것: ⏸QM4 Fortress 수비 유리는 M6 적 덱 측정 때 다시 본다.

## 현재 집중 작업 (moved 2026-12-04)
**(이전)** **맵 지형 M4 경유 지점 완료** (2026-11-30) — spec `map-terrain.md` §4·§7(H1~H3·J1~J4·K1~K6·L1·L2·M1~M3b). sim: `WaypointRules`·`RoutePoints`·`HeroCombatant` 경로 상태(도착 해제·보존 후퇴 해제)·`MatchSetup.Map`(M4는 null). UI: 찍기 모드·표식 끌기·표식 옆 `×`·`field-hint` 안내·끄는 동안 선 갱신·전투 선(아군·40%). 편성 카메라 = 경기장 전체 고정 시점(`StageFraming`, UI 띠 제외, TacticEdit 포함) + 로비 바닥 경기장 크기. EditMode 1675 통과, Play Mode 확인. **다음 = M5 맵 로드·꾸미기.**

## 최근 완료 (moved 2026-12-04)
- 2026-11-27: **데이터 검증기** — spec `data-validator.md` + ADR, `DataValidator`(참조·enum 이름·값 범위, Error 하나면 JSON 전체 미기록), 결과 파일 + CSV 해시 커밋 훅 `require-data-validation.ps1`, `DataIssue.Code`(임포트 시 Warn→Error 상향), Editor asmdef → Combat·Genetics, `DataValidatorTests`·`CsvImportAtomicTests`.

## 미래의 나에게 메모 (moved 2026-12-04)
- **다음 세션 시작점 (2026-11-30, 맵 M4 끝)**: ➡️ M5 맵 로드·꾸미기 — `MatchSetup.Map`·`FormationScreenArgs.Map`(Setup은 지금 null) 자리에 `PickMap` 결과를 넣으면 선·스냅·카메라가 장애물 맵에서 동작. 착수 전 확인: ⏸Q6 반투명 방식(KayKit 머티리얼), ⏸Q7 그림자 거리(URP 에셋 — 물어보기). 잠정값: ⏸Q10 선 모양(`RouteStyle`), 카메라 각도 50°·여백 0.08(`FormationStage`). 잊기 쉬운 것: 편성 카메라는 Body/Aim 없는 원근 CinemachineCamera여야 함(코드가 위치를 정함), Match 씬 `FormationStage._ground`는 비워 둠.

## 최근 완료 (moved 2026-12-06)
- 2026-11-27: **맵 지형 design·spec + M1** — design·spec `map-terrain.md`, ADR(격자 A*·맵 데이터와 로드 실패·적 덱 스냅샷), `Combat/Map/`(NavGrid·GridPathfinder·PathSmoother·PathFollower·ObstaclePush·MapShape·SimMap·MapFactory), `MapTableData`, ConstantTable 키 3개, 검증기 규칙(칸 ≤ R×4/3·경기장 칸 배수·R > 0), `MapGridTests`·`MapSimTests`.

## 현재 집중 작업 (moved 2026-12-08)
**(이전)** **맵 지형 M5a 맵 로드 완료** (2026-12-01) — spec `map-terrain.md` §6. `MapLoader`(고르기 → `TryCreate` → 프리팹 로드 → MapId 확인), 실패·예외·깨진 `MapTable.json` = 버튼 하나 팝업 → 로비, `PlacementRules`·`NavGrid.NearestFreeInRect`로 막힌 칸 배치 옮기기(적 = 전투·미리보기 같은 함수, 플레이어 = 놓기·프리셋 불러오기), `MapLighting`, `_defaultGround` 끄기. EditMode 통과, Play Mode 확인. **다음 = M5b 꾸미기(Sonnet).**

## 최근 완료 (moved 2026-12-08)
- 2026-11-30: **포트폴리오 공개 전 정리** — README를 프로젝트 소개로 재작성, architecture 머리말·overview 엔진 표기(Unity 6) 갱신, overview·decisions IP 작품명 제거, UE 에이전트 2개 삭제, 폰트 OFL 라이선스 2개(Noto Sans KR·Barlow Condensed) 추가 → Google Fonts 공식 원문으로 교체. 커밋 이력 124개 작성자를 GitHub noreply 주소로 재작성(force push), 소개글을 루트 `README.md`로 이동.

## 미래의 나에게 메모 (moved 2026-12-08)
- **다음 세션 시작점 (2026-12-01, 맵 M5a 끝)**: ➡️ M5b 꾸미기 — spec §9(에셋 가져오기 승인 목록 → 사용자가 `SG_DitherFade` 제작 → `ObstaclePrefabBuilder`로 장애물 프리팹 7종 → `FadeOnOcclude`/`OcclusionFader` → 장식 손 배치·로비 배경). 모델 = Sonnet. 잊기 쉬운 것: 탭을 다시 불러올 때 막힌 칸 옮기기는 화면 테스트가 없어 Play Mode로만 확인함, `_debugMapId`는 에디터·개발 빌드에서만 적용.

## 현재 집중 작업 (moved 2026-12-09)
**(이전)** **맵 지형 M5b 꾸미기 완료** (2026-12-04) — spec `map-terrain.md` §9(P1~P4·Q13·Q15·Q16). KayKit 장애물 프리팹 7종 + 회색 상자 교체(`MapTable.json` 그대로 = M3 유효), 디더 가림(`FadeOnOcclude`·`OcclusionFader`, 그림 바운드 판정), 로비 편성 무대 = `StageBackdrop`(hex 풀 바닥·마을·`Sun`), 전투 맵 둘레·바닥 = 맵 프리팹 안 `Backdrop`(Q17), `VillageBackdrop` = 다른 프로젝트용 패키지. EditMode 1709 통과, Play Mode 확인. **다음 = M6 적 덱 스냅샷.**

## 최근 완료 (moved 2026-12-09)
- 2026-11-30: **맵 M2 저작 도구** — `Match/Map/`(MapAuthoring·MapObstacle), `Editor/Map/`(MapExporter·MapShapeExtractor·MapMirrorSnap·MapValidator·MapSourceCollector·MapGridGizmo·GreyboxMapBuilder·GeneratedDataCheck/Result), 훅 `require-map-validation.ps1` 등록, Editor asmdef → Match·Addressables, 회색 상자 `Forest`/`Fortress` 프리팹 + `MapTable.json`, `MapExportTests`·`MapValidatorTests`·`GeneratedDataCheckTests`.

## 미래의 나에게 메모 (moved 2026-12-09)
- **다음 세션 시작점 (2026-12-04, 맵 M5b 끝)**: ➡️ M6 적 덱 스냅샷 — spec §10(`EnemyDeckExporter`·`MatchAssembler` 조립·CSV `EnemyPresetTable` 삭제·초안 10개). 맵 배경은 `Build Backdrops`가 `Backdrop` 자식을 통째로 다시 만듦(손으로 다듬기 전 구도 확정). 선택 작업: `Obs_Fence`·`Obs_CrateStack` 그림 좁음(27%·68%), `Obs_TreeCluster` 낮음(0.88m). 잊기 쉬운 것: `BackdropBuilder`·`ObstaclePrefabBuilder` 재실행은 손으로 고친 프리팹을 덮어씀/건너뜀(빌더마다 다름), `Art/Maps/` 프리팹을 바꾸면 커밋 전 `Validate Generated Data`.

## 현재 집중 작업 (moved 2026-12-10)
**(이전)** **맵 지형 M6a·M6b·M6c 적 덱 스냅샷 완료** (2026-12-08) — spec `map-terrain.md` §2.4·§8.2·§10. `EnemyPresetTable.csv` 삭제 → `EnemyDeckTable.json`(플레이어 덱과 같은 형식, 기존 프리셋 1·2 옮김 — 골든 테스트로 동작 일치), 적 덱이 망가지면 매치 시작 대신 팝업 → 로비(`StartFailure`), `EnemyDeckValidator`(§8.2) + 에디터 창 `FantasyManager/Map/Export Enemy Deck`, 결과 파일은 항상 전체 검사. 초안 10개(돌진·방진·카이팅·좌/우 우회·협공·힐러 보존·일점사·리더 보호·혼성). EditMode 1741 통과, 내보내기 창·초안 Play Mode 확인. **다음 = §10.5 측정(design Q11 승률 범위·기준 덱부터 정함).**

## 최근 완료 (moved 2026-12-10)
- 2026-11-30: **맵 M3 측정** — spec `map-terrain.md` §16(계획·결과), `MapTerrainExperiment`, 보고서 `Logs/cli/map-m3.md`, 배치 초안 확정(`GreyboxMapBuilder` TODO 제거).

## 미래의 나에게 메모 (moved 2026-12-10)
- **다음 세션 시작점 (2026-12-08, 맵 M6c 끝)**: ➡️ §10.5 측정 — design Q11(승률 범위·기준 덱)을 먼저 정하고 적 덱 12개 × 맵 2개 측정. Fortress 수비 유리(QM4)도 이때 다시 본다. 초안은 개인 작전 칸이 비어 있음(클래스 기본), 경유 지점의 장애물 회피는 검사기가 안 봄(좌표를 손으로 맞춤). 잊기 쉬운 것: 내보내기 창은 저장 즉시 `EnemyDeckTable.json`에 행을 붙이고 검사 결과를 기록 — 시험 행을 지우면 검사를 다시 돌려야 커밋 훅 통과. 덱 1개 ≈ 380줄이라 `"Id": N` 검색은 영웅 안 Id가 먼저 걸림. Warn 1개(Forest E2_1 바위 칸 시작 → 매치가 옮김)는 정상.

## 현재 집중 작업 (moved 2026-12-11)
**(이전)** **맵 지형 M6d 적 덱 측정 완료 → 맵 지형 트랙 끝** (2026-12-09) — spec `map-terrain.md` §10.5. 판정 기준을 "기준 덱 승률 30~70%"에서 **"카운터가 있는가"**로 바꿈(design Q11, 적 덱 = 유저도 짤 수 있는 덱이라 덱을 깎지 않음). 측정 5회(`MapTerrainExperiment`의 `M6_EnemyDecks`·`M6_Compositions`·`M6_BackLine`·`M6_RangedCorner`, 보고서 `Logs/cli/map-m6*.md`): 12개 덱 모두 카운터 있음 — 2·3·7·10은 전술만으로는 못 이기고 근접 위주 구성으로 바꿔야 이김, 12는 경계. 원거리 후열·전원 원거리 구석 배치는 오히려 손해. 덱·맵은 그대로, QM4 닫음. 밸런스 신호 3개 → 막힘 `[v2]` **적 덱 측정에서 나온 밸런스 과제**. **다음 = 다음 트랙을 사용자와 정함.**

## 최근 완료 (moved 2026-12-11)
- 2026-11-30: **맵 M4 경유 지점** — Combat `WaypointRules`·`RoutePoints`, `HeroCombatant` 경로 상태, `MatchController`·`MatchAssembler` 지점 흐름, Match/Map 뷰(`RouteOverlay`·`RouteLineView`·`WaypointMarkerView`·`BattleRouteView`·`RoutePathPreview`·`RouteTrail`), `StageFraming`, `FormationScreen` 찍기 모드·`×`, `M_RouteLine.mat`, 저장 버튼 화살표 가운데 정렬(덱 리더 때 바 높이 변경의 부작용). `MapRouteTests`·`MatchWaypointFlowTests`·`WaypointEditTests`·`StageFramingTests`.

## 미래의 나에게 메모 (moved 2026-12-11)
- **다음 세션 시작점 (2026-12-09, 맵 M6d 끝 = 맵 지형 트랙 끝)**: ➡️ 다음 트랙을 사용자와 정한다(후보: 막힘의 `[v2]` 적 덱 밸런스 과제, 전투 박진감·전술 체감, 캐릭터 풀 확장 등). 잊기 쉬운 것: 측정 테스트는 모두 `[Explicit]`이라 이름으로만 돌고 오래 걸림(12덱 × 2맵 × 15조합 × 300 = 약 25분). 적 덱 시드는 `SeedBase`(1000 이상인 덱 수의 배수)로 맞춰야 원하는 덱이 뽑힘 — 덱 수가 바뀌면 기준도 바뀜.

## 현재 집중 작업 (moved 2026-12-11)
**(이전)** **영웅 풀 확장 R1 에셋 반입 완료** (2026-12-10) — spec `hero-roster.md` §2. 스켈레톤 모델 4·소품 15 반입, `HeroVisualCatalogBuilder`(메뉴 `FantasyManager/Visuals/Update Hero Visual Catalog (Roster)`)로 카탈로그 9~20번 칸 채움, 스켈레톤 리그 Play Mode 정상(⏸Q3 해소). 석궁·방패 손 배치·틴트는 잠정(R4 Play Mode에서 확인). **다음 = R2 스킬(새 유전 스킬 9종, §3).**

## 최근 완료 (moved 2026-12-11)
- 2026-12-01: **맵 M5a 맵 로드** — ADR 2건(디더 반투명·꾸민 맵 전환), `MapLoader`·`MapLighting`·`PlacementRules`·`IMapTableStatus`, `MatchAssembler.PickMap`/`RelocateEnemyPoint`, `ConfirmPopup` 버튼 하나 모드, `MatchEntry` 실패 팝업, `MapLoadTests`.

## 미래의 나에게 메모 (moved 2026-12-11)
- **다음 세션 시작점 (2026-12-10, 영웅 풀 R1 끝)**: ➡️ R2 스킬(spec `hero-roster.md` §3, 새 유전 스킬 9종 + `LifeSteal`, S4 필터 수정). 잊기 쉬운 것: 카탈로그 빌더는 다시 돌려도 안전(같은 Id는 덮어쓰기, 1~8번은 안 건드림). 석궁(13)·힐러 방패(19) 손 배치와 틴트는 TODO(smoke) — R4 Play Mode에서. 빌더가 새 에셋을 Addressable로 올리면 `Default Local Group.asset`이 바뀌니 같은 커밋에 넣을 것.

## 최근 완료 (moved 2026-12-15)
- 2026-12-04: **맵 M5b 꾸미기** — KayKit Forest·Hexagon 반입(폴더마다 아틀라스), `SG_DitherFade`·디더 머티리얼 2개, `ObstaclePrefabBuilder`(장애물 7종·회색 상자 교체, 성벽 2.0m), `FadeOnOcclude`·`OcclusionFader`(렌더러 바운드 판정), `BackdropBuilder`(`StageBackdrop`·`VillageBackdrop` + 패키지 내보내기), `FormationStage._ground` 제거, `FadeOnOccludeTests`, 맵 `Backdrop`(Forest 숲 둘레·Fortress 성채 둘레 + 경기장 안팎 hex 바닥, Q17 — `BackdropBuilder`가 맵 프리팹 안 `Backdrop` 자식을 관리).

## 현재 집중 작업 (moved 2026-12-15)
**(이전)** **영웅 풀 확장 R2 스킬 완료** (2026-12-11) — spec `hero-roster.md` §3. 새 유전 스킬 9종(Id 9·11·12·14~19)과 강화판 9종(+100), `LifeSteal` 효과(흡혈 치유에 `HealReceivedUp` 적용, S10), S4 `HasHeal` 필터 수정, 투사체 Range 0 허용(S9). 영웅 상세 "변이" 칩, 브리딩 결과 칩 문구 "돌연변이"→"변이". 스킬 8·10·13(이동)은 R2b. **다음 = R2b 이동 스킬(§4).**

## 미래의 나에게 메모 (moved 2026-12-15)
- **다음 세션 시작점 (2026-12-11, 영웅 풀 R2 끝)**: ➡️ R2b 스킬 이동(spec `hero-roster.md` §4: Leap·Blink·Vault, 스킬 8·10·13, `MoveKind`·`MoveDistance`·`MoveSeconds` 열, `TargetBeyond`·`EnemyWithin` 자동 규칙, sim 비행 상태). 먼저 Editor에서 메뉴 `FantasyManager/Art/Build Skill Visual Catalog`를 한 번 돌려 새 스킬 9칸을 채울 것. 14~17번 스킬의 Range 0은 의도(기본 공격 사거리).

## 최근 완료 (moved 2026-12-15, 크기 상한)
- 2026-12-06: **보기 전용 LICENSE** — 루트 `LICENSE`(All rights reserved, shnam), README 외부 에셋 표에 KayKit Forest Nature·Medieval Hexagon 추가, UI 아이콘 AI 생성 표기, 라이선스 절. **v0.1.0 Windows 릴리즈 준비** — `Editor/BuildTool`(메뉴·배치 모드, 출력은 저장소 밖 `../FantasyManager_Builds/v{버전}/`), 회사·제품명 shnam / FantasyManager(세이브 경로 변경), 초기 재화 체험용 상향(골드 1000000·젬 100000·티켓 1000·정수 1000, spec `acquisition.md` §3.4), 저장소 공개 전환·GitHub 보안 설정(Wiki 끔, 룰셋, Actions 제한). GitHub Release `v0.1.0` 게시(pre-release, Windows zip 51.9MB — 배포 폴더 `C:/Project/FantasyManager_Builds/`).
- 2026-12-08: **맵 M6a·M6b 적 덱 스냅샷** — Data `EnemyDeckTableData`·`IEnemyDeckTableStatus`, `MatchAssembler` 적 덱 조립(`PickEnemyDeck`·`SelectLineup`), `MatchLauncher.StartFailure`·`MatchEntry` 실패 팝업, 편성 미리보기, Editor `EnemyDeckValidator`·`EnemyDeckExporter`·`EnemyDeckExportWindow`, `GeneratedDataCheck` 전체 검사·`MapValidator` 적 시작 칸 Warn, Editor asmdef → Meta, Match `InternalsVisibleTo(Editor)`, `EnemyDeck*Tests` 4개, 옛 CSV/JSON 삭제, `enemy-preset.md` SUPERSEDED. + M6c 초안 10개(Id 3~12, 1세대 기본 영웅, 좌측 = +Y).

## 현재 집중 작업 (moved 2026-12-15)
**(이전)** **영웅 풀 확장 R2b 스킬 이동 완료** (2026-12-11) — spec `hero-roster.md` §4. 스킬 8·10·13과 강화판 108·110·113, `MoveKind`/`MoveDistance`/`MoveSeconds` 열, 도착 지점 `SkillMove`, 자동 규칙 `TargetBeyond`·`EnemyWithin`, sim 비행 상태(`AirborneTurn`), Match 뷰 포물선·순간이동 자리 표시. 비행 중 라운드 종료 = 목표 지점으로 마침.

## 미래의 나에게 메모 (moved 2026-12-15)
- **다음 세션 시작점 (2026-12-11, 영웅 풀 R2b 끝)**: ➡️ R3 리더 효과 12종 — spec부터(`hero-roster.md` §9, `deck-leader.md` §4.2 효과별 sim 지점·`LeaderTraitTable` 행·`EffectType`·리더 바·아이콘 표시). 새 영웅이 가챠에 안 나오는 건 정상: `CharacterTable`·`GachaBannerCharTable`·`RecruitPoolTable`은 R4에서 12행씩 늘림(R3 리더 효과 행이 먼저 있어야 검증기가 통과, ⏸Q7 확률·⏸Q10 시작 영웅도 R4 spec에서). 이동 스킬 Play Mode 스모크도 R4. 영웅 겹침·면역 시스템은 막힘의 `[v2]` 항목.

## 막힘 / 미해결 질문 (moved 2026-12-16, R4 Play Mode 확인 완료)
- `⏸` **R3 Play Mode 확인 목록** (2026-12-15, spec Q19) — 지목 아이콘·J2·H2 `+N`·"스킬 쿨↓" 아이콘·설명 `{0}` 태그·이동 스킬 도약 연출. **먼저 Editor 작업**: 메뉴 `FantasyManager/Art/Generate Status Icon Placeholders` 실행 → `Match.unity` `MatchSystem`의 `MatchLauncher` `Status Icon Sprites` 10칸으로 늘려 Element 9에 `icon_status_skill_cooldown_down` 연결 → 저장. 다시 볼 시점 = R4b.
- `⏸` **비행 높이 H·모션 속도** (hero-roster Q4, 2026-12-11) — 뷰 `_airborneArcHeight` 1.5m·팀 링·HP바 높이 추종은 Play Mode 확인 필요. decide-by R4b Play Mode(스킬 8·10·13을 가진 영웅 = 두르크·크릭·랫치).
- `⏸` **새 스킬 9종 Play Mode 스모크** (2026-12-11) — 새 영웅이 들어왔으니 R4b에서 확인(신규 영웅 배너로 얻기).

## 미래의 나에게 메모 (moved 2026-12-16)
- **다음 세션 시작점 (2026-12-15, 영웅 풀 R4a 끝)**: ➡️ R4b Play Mode 확인(사용자 수작업, spec §11.7). 순서: ① Editor 메뉴 `FantasyManager/Art/Generate Status Icon Placeholders` 실행 → `Match.unity` `MatchSystem`의 `MatchLauncher` `Status Icon Sprites` 10칸으로 늘려 Element 9에 `icon_status_skill_cooldown_down` 연결 → 저장 ② 새 세이브로 시작 → 뽑기 탭 2개 → **신규 영웅 배너**로 새 영웅 획득 ③ 영웅 상세(스킬 태그·리더·변이 칩), 컬렉션 20명 스크롤 ④ 두르크(10)·랫치(13)·크릭(11)로 이동 스킬 연출·비행 높이, 이그니스(17)·네크라(16)·오린(18)·미라(20) 리더로 R3 확인 목록 ⑤ 석궁(13)·방패(19) 손 배치·틴트(R1 TODO). 값 조정은 CSV만. 확인 뒤 R5 성격 spec(`hero-roster.md` §9 R5 자리, 영입 성격 태그 정리 Q-R4-2 포함).


## 현재 집중 작업 (moved 2026-12-17)
**(이전)** **영웅 풀 확장 R3 리더 효과 12종 완료** (2026-12-15) — spec `hero-roster.md` §10. 리더 효과 9~20(F1·H1·G3·B4·G4·L4·A2·M1·L2·M2·J2·H2), 스킬 태그(`SkillTable` `Tag1`·`Tag2`, M2용), 전투 12종, 표시(아이콘·회복 숫자·설명 `{0}` 태그 치환·영웅 상세 태그), 측정 도구 20종 확장. 새 영웅 데이터는 R4a에서 들어옴.

## 미래의 나에게 메모 (moved 2026-12-17)
- **다음 세션 시작점 (2026-12-15, 영웅 풀 R3 끝 — 참고)**: 측정 보고서는 `Logs/cli/leader-sanity-r3.md`·`leader-effects-r3.md`(git 제외라 다시 돌려야 보임: `RunLeaderTraitSanityR3`·`RunLeaderTraitEffectsR3`, 약 3분).
