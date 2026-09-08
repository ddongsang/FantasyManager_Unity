# UI 스타일가이드 — 판타지 수집형 매니저

> 프로젝트 전역 UI 비주얼 시스템의 단일 출처. "무엇을 어떤 톤/색/타이포/컴포넌트로 그리는가".
> 개별 화면의 기능/흐름은 각 시스템 문서(`match-ui.md` / `meta-cycle.md` / `hero-acquisition.md` / `genetics.md`)가, 이 문서는 **시각 언어**를 담당.
> 작성: 2026-07-27. 방향 확정: **Warm Beige · Football Manager × 수집형 RPG**(다크 헤럴딕 안 기각).
> 시안(캐논): 화면 13종 + 결과 2종 + 공용 팝업 목업 — Claude 아티팩트 `code/artifact/3ac1c2de-22ca-47d6-9f18-93b8704506e4`(비공개). 로컬 스냅샷은 `docs/design/mockups/`에 보관 예정.

## 1. 방향 (결정 2026-07-27)

**한 줄**: 화이트/베이지 베이스 위에 촘촘한 데이터(Football Manager) + 수집형 RPG의 온기(등급 카드·가챠·캐릭터). 골드는 포인트로만.

- **비율**: 정보 밀도 **Football Manager 50%** / 여백·부드러움·캐릭터 **Blue Archive 30%** / 등급 장식·수집 카드 **Langrisser 20%**.
- **팔레트**: **Warm Beige 확정**. Manager Green 안은 **기각**(딥그린이 Archer 클래스색·Win 의미색과 충돌).
- **기각된 초기 방향**: "다크 헤럴딕(다크 슬레이트 + 금박)" — AI가 만든 두 시안(제네릭 다크 / 캐주얼 라이트)과 함께 기각. 이유: `00-overview.md`의 #1 레퍼런스가 Football Manager이고, 이 게임의 본질이 "매치 밖에서 머리 쓰는 매니저 게임"이라 라이트·데이터 지향이 정체성에 더 맞음.
- **왜 FM 정보 디자인이 핵심**: 색이 아니라 **정보 구조**가 매니저 감성을 만든다 — 직각 패널, 얇은 구분선, 헤더 스트립, 데이터 카드, 색 코딩된 능력치.

## 2. Pillar 정합
- **Pillar 1 (계층 전술)**: 전술 편집 UI(역할 3축 + 작전 8슬롯 + 팀 지침)가 FM "역할/선수지침" 패턴을 그대로 차용. §8.
- **Pillar 2 (라운드 적응)**: 30초 전술 편집(TacticEdit)이 같은 위젯의 한 모드. 상태(HP·라운드)가 한눈에.
- **Pillar 3 (내가 만든 영웅)**: 영웅 **데이터 카드**(세대·인자·가계도)와 **수집 카드 그리드**·**가계도**가 "내 덱은 세상에 하나뿐"을 시각화. 축구 메타포가 아니라 우리 유전 데이터로 채운 FM.

## 3. 컬러 시스템

크롬(중립·주색)은 Warm Beige, **기능색(클래스·등급·재화·의미·능력치)은 팔레트와 무관하게 고정** — 게임플레이 가독성이라 크롬과 별개 축.

### 3.1 중립 · 주색 (Warm Beige)
| 토큰 | HEX | 용도 |
|------|-----|------|
| bg | `#F1E8D3` | 화면 그라운드 |
| panel | `#FFFDF8` | 패널/카드 면 |
| panel-2 | `#F4EDDD` | 헤더 스트립 / 보조 면 |
| panel-3 | `#ECE2CC` | 트랙/음영 |
| border | `#DCCDAC` | 1px 라인 · 구분선 |
| border-2 | `#C9B88F` | 강한 테두리 |
| ink | `#403626` | 본문 텍스트 |
| ink-soft | `#7A6C53` | 보조 텍스트 |
| ink-faint | `#A89A7C` | 비활성/힌트 |
| primary | `#B0813F` | 주 액션(버튼)·강조 (골드브라운) |
| primary-ink | `#FFF8EA` | primary 위 텍스트 |
| accent | `#4E81C8` | 링크/보조 강조(블루) |
| gold | `#C39A44` | 장식 포인트 |

### 3.2 클래스 문장색 (고정 · 5종)
Warrior `#C4463B` · Rogue `#8C5BC7` · Archer `#4E9E5B` · Mage `#3E82C9` · Healer `#D98F27`.

### 3.3 등급 (고정 · N/R/SR/SSR)
N `#9AA0B0` · R `#4F86C6` · SR `#A968D8` · SSR = 골드→로즈→퍼플 그라디언트(`#E3A63C→#D9704F→#A968D8`) + 카드테 무지개.

### 3.4 재화 (고정)
Gold `#E0A92F` · Gem `#3FABD0` · Ticket `#D066A0` · Essence(혈통) `#8A6FCE`.

### 3.5 의미색 / 능력치 색 코딩 (고정)
- 의미: Win `#3E9E6E` / Lose `#C24B3E`.
- **능력치 강/중/약 색(FM식 마스킹)**: 강 `#3E9E6E` / 중 `#DCA43A` / 약 `#7F8CA0`. 스탯 바 채움색으로 사용. ⚠️ **색만 정의** — "어떤 스탯을 강/중/약으로 볼지"(성장 등급 데이터 vs 값 마스킹)는 미정, 스탯 등급 시스템 도입 여부는 별도 기획(spec `ui-color-palette.md §7`). 목업의 A/B/D 배지는 예시용.
- ⚠️ **충돌 주의**: 클래스 Archer 녹 ↔ Win 녹, Warrior 적 ↔ Lose 적. 해결 = **의미색은 텍스트/아이콘/테두리로만, 클래스색은 면(fill)/문장으로만** 사용해 축 분리.

## 4. 타이포그래피

3역할 분리. 타깃 서체(레퍼런스 공통) — 실제 UMG는 아래 서체를 Font 에셋으로 확보(§11).

| 역할 | 타깃 | 용도 | 규율 |
|------|------|------|------|
| Display | **Cinzel**(비문형 세리프) | 워드마크 · 영웅 이름 · 결과 타이틀 | flavor로만. 모든 헤더에 쓰지 말 것(FM 클린함과 충돌) |
| Body | **Noto Sans KR** | 본문 · 라벨 · 버튼 | 기본 |
| Numeric | **Rajdhani**(각진 숫자) | 스탯 · 전투력 · 타이머 · 재화 | `tabular-nums` 정렬 |

## 5. 컴포넌트 원칙

- **직각 지향**: 패널 radius 6px, 소형 4px, 배지/칩 4px, 파일(pill) 99px. **수집 카드만 10px**(BA/Langrisser 온기). 둥근 카드 남발 금지.
- **헤더 스트립**: 패널마다 얇은 제목 스트립(대문자 + 자간, `panel-2` 배경, 하단 1px). 화면이 섹션으로 촘촘히 나뉜다.
- **구분선**: 1px `border` 라인. 섹션 사이 여백보다 구분선을 자주.
- **데이터 카드**: 영웅 상세 = 일반 카드가 아니라 **능력치(색코딩)·역할·인자·혈통**이 담긴 데이터 카드(FM 선수 카드 밀도).
- **수집 카드**: 컬렉션/가챠는 **등급 프레임 카드 그리드**(SSR 골드 무지개테 + 샤인 · 클래스 아이콘 · 별 · 세대 · 레벨).
- **색 코딩**: 강/중/약을 색으로(§3.5). "한눈에 좋고 나쁨".
- **버튼**: Primary(골드브라운) / Secondary(패널+테두리) / Ghost(테두리만) / Danger(Lose). 
- **배지·태그**: 등급(rar) · 클래스(cls) · 상속 인자 태그(좌측 테두리 = 출처 색) · NEW/Leader 배지.
- **재화 칩**: 색 점 + `tabular-nums` 숫자.

## 6. 라이트 메타 / 다크 매치 분리

- **메타(로비·육성·획득)** = 라이트 FM.
- **실제 매치(쿼터뷰 3D 전장)** = 다크 3D. HUD 패널은 반투명으로 3D 위에서 읽히게.
- **전술 편집의 배틀필드**는 매니저 뷰라 **라이트 스키매틱(위에서 내려다본 격자)** 으로 표현 — 실제 다크 3D 매치와 구분. (FM: UI는 밝고 경기 뷰는 초록 피치인 것과 동형.)
- 두 세계는 같은 액센트/타이포/기능색으로 묶는다.

## 7. 로비 = 대표 영웅 중심 씬

- 좌측 네비 레일 없음. **대표 영웅이 화면 중앙에 크게**(전신 캐릭터 아트 — 현재 placeholder 실루엣), 홀 아치·바닥·스포트라이트.
- **상단 우측** = 라이브 기능(이벤트/출석/랭킹/친구/길드). **하단 바** = 메인 메뉴(가챠·영입·덱편집·컬렉션·브리딩 + **매치 시작 최우측 강조**). **우측** = 보조(픽업 배너·상점·미션). **상단 스트립** = 프로필 + 재화 + 우편/공지/설정.

## 8. 전술 편집 UI = 한 위젯, 3모드 재활용

`FormationTacticSetup` 위젯(코드 `EMatchSetupWidgetMode`) 하나를 컨텍스트로 요소를 켜고 끈다. 공유 레이아웃 = 배틀필드 + per-hero 패널(역할 3축 + 작전 8슬롯) + 보유 영웅 리스트 + 팀 지침 바.

| 요소 | 덱 편집(DeckEdit) | 전투 준비(Setup) | 30초 전술 편집(TacticEdit) |
|------|:---:|:---:|:---:|
| 영웅 리스트(라인업) | O | O | **X** |
| 배치 드래그 | O | O | **X** (잠금) |
| 프리셋 탭 | O | O(교체) | **X** |
| 적 편성 표시 | X | O | X(전투 중) |
| per-hero (역할 3축·작전 8슬롯) | O | O | O |
| 팀 지침(4) | O | O | O |
| 카운트다운(00:30) | X | X | **O** |
| 액션 | 프리셋 저장 | 전투 시작 | 준비 완료(조기종료) |

- **per-hero 패널** = 필드에서 영웅 선택 시 뜨는 패널(역할 3축 + 작전 8슬롯). 개인 전술은 영웅 상세에서도 편집 가능(§10).
- **팀 지침·액션 버튼**은 캐릭터 선택과 무관한 **매치레벨**이라 per-hero 패널이 아니라 하단 바에 상시.
- 근거: `match-ui.md §12~§14`, `meta-cycle.md §15`(DeckEdit 모드).

## 9. 공용 팝업 = 모달 레이어 + 헬퍼

확인/취소·삭제(위험)·알림·보상 획득·토스트·로딩은 **화면마다 만들지 않고** 한 공용 컴포넌트로. CommonUI 모달 레이어 + `ShowConfirm / ShowAlert / ShowReward` 헬퍼 → 각 화면은 **호출만**. 오버레이 레이어라 화면 위젯과 독립. (전술 편집의 "준비 완료" 확인도 이 컴포넌트를 부르는 것.) 기존 `UConfirmPopupWidget` = 이 계열(ADR 2026-07-24 바인딩 라이프사이클 주의).

## 10. 영웅 데이터 카드 (차별화 핵심)

FM 선수 카드의 밀도 위에 우리 유전을 얹는다:
- 헤더: 등급 · 이름 · 클래스 · 속성 · **세대(G1~G4)** · 전투력.
- 능력치(색코딩 A/B/D) + 컨디션/사기.
- **장비 1칸** 장착.
- **개인 전술 · 작전 8슬롯**(조건→행동) 편집 — 전술 편집 화면과 같은 슬롯. (역할 3축은 상세 화면엔 없음 — 매치 컨텍스트라 전술 편집에서만.)
- **인자(상속)** 태그 — 성격/기본스킬/패시브, 좌측 테두리 = 물려준 부모 색.
- **약식 가계도**(직계 부모 → 본인) + "가계도 전체 보기" → 4세대 전체 화면.
- **교배 결과**(`BreedingResultWidget`)는 이 상세를 **상속**해 재사용 + "새로운 후계자 탄생!" 헤더 + 부모 2명.

## 11. 화면 인벤토리 ↔ 구현 위젯 매핑

시안(목업) 화면과 실제 구현 위젯의 대응. ✅ = 구현+시안 · 🆕 = 시안만(설계 선행) — 없음(2026-07-27 대조 기준 구현된 UI는 시안에 전부 반영).

| 시안 | 구현 위젯 | 상태 |
|------|-----------|------|
| 01 로비 | LobbyMenuWidget / LobbyPlayerInfoWidget / LobbyHUDLayout | ✅ |
| 02 영웅 상세 | HeroDetailScreenWidget | ✅ |
| 03 컬렉션 | CollectionScreenWidget / CollectionEntryWidget | ✅ |
| 04 전투 준비 / 12 덱 편집 / 13 30초 전술 | FormationTacticSetupWidget(+HeroDetailPanel/TacticSlotRow/HeroListEntry) · DeckPresetSubsystem | ✅ |
| 05 가챠 / 05b 가챠 결과 | GachaScreenWidget / GachaBannerEntry · **GachaResultWidget/Entry** | ✅ |
| 06 브리딩 슬롯 / 07 교배 편성 / 07b 교배 결과 | BreedingScreenWidget / BreedingSlotWidget · **BreedingResultWidget** | ✅ |
| 08 매치 진행 HUD | MatchHUDWidget / HeroHealthBarWidget / MatchHUDLayout | ✅ |
| 09 매치 결과 | MatchEndWidget | ✅ |
| 10 영입 설정 / 11 영입 결과 | RecruitScreenWidget / RecruitSlotWidget / RecruitTagEntry (결과는 별도 위젯 없이 화면 내/팝업) | ✅ |
| 공용 팝업 | ConfirmPopupWidget(+헬퍼 예정) | 부분 |

## 12. Placeholder / 미확보 (제작 대상)
- **캐릭터 아트** — 로비/상세/가챠의 전신·초상은 전부 placeholder 실루엣. 실제 아트 = 출시 톤(영웅 기획 연동, 최대 비용).
- **클래스 아이콘 5종** — 현재 임시(sword/key/star/papyrus/heart 매핑). 전용 5종 제작 = 룩 차별화 P1.
- **폰트 3종** — Cinzel / Noto Sans KR / Rajdhani UMG Font 에셋 확보 = P1.
- **골드 프레임/등급테 킷** — 코드(토큰)로 대부분 처리, 형태 장식만 에셋.

## 13. Open Questions
- **팀 지침 카테고리 수** — 현재 설계 **4종**(전투 자세/진형 밀도/교전 거리/타겟 집중, `combat.md §7.2`), 잠정값. 3종으로 축소 여부 미정.
- **가계도 데이터 깊이** — 상세엔 직계 부모(스냅샷), 전체 화면은 4세대. 조부모 이상 표시 = 스냅샷 중첩/조상 참조 여부 spec 단계 결정(`genetics.md §10`).
- ~~**컬러 토큰의 UE 반영 형태**~~ **해소 (2026-07-27)** — **B UDeveloperSettings 팔레트**(`UUIColorSettings`) 확정. spec `docs/specs/ui-color-palette.md` · ADR 2026-07-27. 클래스색은 csv 유지.
- **라이트/다크 테마** — 이 방향은 라이트 단일 커밋(매치 3D만 다크). 다크 UI 테마 도입은 v2 후보.

## 관련 문서
- `docs/design/00-overview.md` — Macro Loop / 레퍼런스(FM=#1) / Pillars
- `docs/design/02-systems/meta-cycle.md` — 로비/덱빌딩/컬렉션/재화 HUD (§15 DeckEdit)
- `docs/design/02-systems/match-ui.md` — FormationTacticSetup / HUD / EMatchSetupWidgetMode
- `docs/design/02-systems/hero-acquisition.md` — 가챠/영입 화면·결과
- `docs/design/02-systems/genetics.md` — 브리딩/가계도/인자
- `docs/design/02-systems/combat.md` — 역할 3축 / 작전 슬롯 / 팀 지침(§7)
- `docs/specs/c2-input-ui.md` — CommonUI 인프라 자리잡기
- `docs/decisions.md` — ADR 2026-07-27(UI 아트 방향 확정), 2026-07-03(UI 로직 C++), 2026-07-24(바인딩 라이프사이클)
