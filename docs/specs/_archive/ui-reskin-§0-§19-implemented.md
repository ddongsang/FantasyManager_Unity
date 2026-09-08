> Archived from `docs/specs/ui-reskin.md` on 2026-09-01 — status: implemented.
> This is an immutable snapshot. The living spec may differ.

---

# UI 재스킨 구현 계획 (CommonUI Style 방식 ②A)

> 상태: **계획 (미착수)** · 2026-07-29
> 연관: [ui-style-guide.md](../design/02-systems/ui-style-guide.md) (비주얼 언어 SSOT) · [ui-color-palette.md](ui-color-palette.md) (컬러 토큰) · ADR 2026-07-27 2건
> 선행 완료: 컬러 팔레트(`UUIColorSettings`/`UUIColorLibrary`) 구현·빌드 green

## 0. 목적 · 방식 결정

지금 위젯들은 흰/회색 UMG 디폴트 룩이다. 이를 **Warm Beige(FM50/BA30/L20)** 로 재스킨한다.

**채택 방식 = ②A (CommonUI 네이티브)**:
- 상호작용 위젯을 **CommonUI 위젯으로 마이그레이션** (`UButton`→`UCommonButtonBase`, `UTextBlock`→`UCommonTextBlock`)
- 룩은 **CommonUI Style 데이터 에셋**(`UCommonButtonStyle`/`UCommonTextStyle`/`UCommonBorderStyle`)으로 지정 → 디자이너가 WYSIWYG 편집, 단일 출처
- Style 에셋의 브러시 = **`RoundedBox` 단색 채움 + 외곽선**(팔레트색). **텍스처 이미지 사용 안 함**
- **기존 아트 킷(`Content/UI/Sprites/`의 button/frame/popup 등) 미사용** — 임시 배치용이라 아트 컨셉 불통일. 통일 아트가 나오면 그때 style 에셋의 브러시만 교체(재배선 0 — ②A의 핵심 이점)

**범위 밖 (이번 재스킨 아님)**:
- 클래스 아이콘 PNG·캐릭터 초상화·배경 일러스트 = **그림 레이어**. 통일 아트 대기, 빈칸/플레이스홀더 유지(graceful)
- 동적 색(스탯 마스킹·희귀도·재화·팀·클래스 틴트)은 **Style 에셋이 못 함** → `UUIColorLibrary`로 코드에 유지 (§4)

## 1. 현황 실측 (2026-07-29)

| 항목 | 수치 |
|---|---|
| BindWidget 멤버(UButton/UTextBlock/UImage/UProgressBar/UBorder) | **93개 / 23 위젯 파일** |
| 버튼 `OnClicked.AddDynamic` 바인딩 | **35곳 / 14 파일** |
| 기존 CommonButton/CommonText/Style 에셋 사용 | **0 (그린필드)** |
| 스크린 컨테이너 | `UCommonActivatableWidget` (이미 CommonUI) |

## 2. Style 에셋 택소노미 + 팔레트 매핑

사용자가 에디터에서 생성할 에셋. 값은 팔레트 HEX 그대로 입력. **~13개**(버튼 3 + 텍스트 6 + 보더 4).

### 2.1 버튼 `UCommonButtonStyle` (브러시 = RoundedBox)

| 에셋 | Normal Base | Normal Hovered | Normal Pressed | Disabled | 외곽선 | Text Style | 용도 |
|---|---|---|---|---|---|---|---|
| `CBS_Primary` | Primary `B0813F` | `C89650` | `966E35` | InkFaint `A89A7C` | 없음(W0) | PrimaryInk `FFF8EA` | 주 CTA — 매치시작/뽑기/확인 |
| `CBS_Secondary` | Panel `FFFDF8` | PanelAlt `F4EDDD` | PanelSunken `ECE2CC` | PanelSunken | Border `DCCDAC` | Ink `403626` | 보조 — 닫기/뒤로/취소 |
| `CBS_Ghost` | 투명 | PanelAlt 40% | PanelSunken 60% | 투명 | Border | InkSoft `7A6C53` | 미묘 — 필터/▲▼/툴바 |

### 2.2 텍스트 `UCommonTextStyle`

| 에셋 | 폰트(§8 폰트 의존) | 크기 | 색 | 용도 |
|---|---|---|---|---|
| `CTS_Display` | Cinzel | ~30 | Ink `403626` | 화면 타이틀 |
| `CTS_Header` | Cinzel SemiBold | ~19 | Ink (스트립 위=PrimaryInk) | 섹션 헤더 |
| `CTS_Body` | Noto Sans KR | ~15 | Ink | 본문/라벨 |
| `CTS_BodySoft` | Noto Sans KR | ~13 | InkSoft `7A6C53` | 보조/캡션 |
| `CTS_Numeric` | Rajdhani | ~17 | Ink | 스탯/숫자/재화 수치 |
| `CTS_ButtonPrimary` | Noto Sans KR | ~15 | PrimaryInk `FFF8EA` | Primary 버튼 라벨(밝은 색). CommonButtonStyle이 텍스트 스타일을 **클래스로** 참조 → 색만 인라인 오버라이드 불가라 별도 스타일 필요 |

### 2.3 테두리/카드 `UCommonBorderStyle` (단일 Brush = RoundedBox)

| 에셋 | 채움 | 외곽선 | 용도 |
|---|---|---|---|
| `CBrS_Card` | Panel `FFFDF8` | Border `DCCDAC` | 데이터 카드 |
| `CBrS_Panel` | PanelAlt `F4EDDD` | Border | 패널/그룹 배경 |
| `CBrS_HeaderStrip` | Primary `B0813F` | (없음) | 헤더 스트립 |
| `CBrS_Sunken` | PanelSunken `ECE2CC` | BorderStrong `C9B88F` | 트랙/입력 음영 |

> 화면 최하단 배경 = Bg `F1E8D3` (루트 캔버스/Overlay에 CBrS 없이 단색).

## 3. CommonUI 위젯 마이그레이션

### 3.1 버튼 — `UButton` → `UCommonButtonBase`
- `UCommonButtonBase`는 **Abstract** → 구체 서브클래스 WBP 필요. **`WBP_FMButton`**(CommonButtonBase 상속, 내부 = CBrS 배경 + `CTS_*` 라벨 CommonTextBlock) 1종을 만들고, **배치 인스턴스마다 `Style`(CBS_Primary/Secondary/Ghost)을 디자이너에서 지정**
- C++ 멤버 타입 `TObjectPtr<UButton>` → `TObjectPtr<UCommonButtonBase>` (베이스 타입으로 두면 `WBP_FMButton` 서브클래스가 BindWidget에 정상 바인딩)
- **바인딩 35곳**: `Btn->OnClicked.AddDynamic(this,&Fn)` → CommonButton 클릭 델리게이트로 전환. 시그니처가 다름(버튼 포인터 전달형 포함) → 콜백 조정 필요(§8-2)

### 3.2 텍스트 — `UTextBlock` → `UCommonTextBlock`
- `UCommonTextBlock`은 **구체 클래스** → 별도 베이스 WBP 불필요. 멤버 타입 swap + WBP 위젯 swap + `Style`(CTS_*) 지정
- `SetText` 등 API 동일 → 코드 변경 최소

### 3.3 프로그레스/이미지/보더
- `UProgressBar`(HP/타이머): CommonUI 대체 없음 → 유지, Fill/Bg 색만 팔레트로(코드 또는 스타일)
- `UBorder`/`UImage` 배경: `UCommonBorder`(+CBrS) 또는 유지+틴트. 그림 슬롯(아이콘/초상화) `UImage`는 그대로(빈칸)

## 4. 동적 색 — C++ `UUIColorLibrary` 유지 (Style 에셋 아님)

값 기반이라 style 에셋으로 불가. 전부 코드에서 getter 소비:

| 위치 | 소비 getter |
|---|---|
| HeroHealthBar 팀A/B + 클래스색 (`SetupVisual`, 이미 코드) | 팀색 + csv ClassColor |
| Collection/Gacha/Detail 희귀도 칩·테두리 | `GetRarityN/R/SR/SSR` |
| CurrencyBar 아이콘·수치색 | `GetCurGold/Gem/Ticket/Essence` |
| HeroDetail 스탯 바/수치 강중약 | `StatMaskColor(ratio)` |
| MatchEnd 승/패 | `GetWin/GetLose` |
| Collection 카드 클래스 틴트 (이미 코드) | csv ClassColor |

## 5. 이미지 정책

- **기존 아트 킷 미사용.** RoundedBox 단색만
- 그림 슬롯(클래스 아이콘·초상화·배경)은 **빈칸/플레이스홀더** 유지. 통일 아트 입고 시 채움
- 통일 아트가 9-slice로 오면 → **Style 에셋 브러시만 RoundedBox→Image로 교체**, 위젯 재배선 없음

## 6. 단계 (Phase) — 각 단계 = 체크인 게이트

> **원칙: 위젯 하나의 C++ 멤버 타입 변경과 WBP 위젯 교체는 같은 단계에 함께 착지**(BindWidget 타입 불일치 시 런타임 바인딩 실패, §8-1).

| Phase | 대상 | 초점 |
|---|---|---|
| **0. 파운데이션 + 로비 파일럿** | ~13 Style 에셋 생성 + `WBP_FMButton` + 로비 3위젯(LobbyMenu/CurrencyBar/LobbyPlayerInfo) | 스타일 체계 확립 + 룩·입력·포커스 검증. **핵심 게이트** |
| **1. 공용 팝업** | ConfirmPopup | 재사용 최다, 조기 확산 |
| **2. 컬렉션/상세** | Collection(+Entry) / HeroDetailScreen | 동적색 최다(rarity/stat/class) |
| **3. 획득** | Gacha(+Banner/Result Entry) / Recruit(+Tag/Slot) | |
| **4. 브리딩** | Breeding Screen/Slot/Result | |
| **5. 매치 셋업** | FormationTacticSetup / HeroDetailPanel / TacticSlotRow / HeroListEntry | |
| **6. 매치 HUD** | MatchHUD(+Widget) / HeroHealthBar / MatchEnd / Lobby·Match HUD 레이아웃 | |

각 Phase 후 PIE 스모크(룩 + 클릭 동작 보존 + disabled 상태). Phase 0 통과 전 1~6 착수 금지.

## 7. 책임 분담

| 나 (C++, ue-cpp-implementer 위임) | 사용자 (에디터) |
|---|---|
| 멤버 타입 swap (UButton→UCommonButtonBase, UTextBlock→UCommonTextBlock) | ~13 Style 데이터 에셋 생성 (§2 값 입력) |
| 클릭 바인딩 35곳 조정 | `WBP_FMButton` 베이스 WBP 제작 |
| 동적 색 배선(§4) via UUIColorLibrary | 각 WBP에서 Btn_*/Txt_* 위젯을 CommonUI 클래스로 교체 + Style 지정 |
| (필요 시) 프로젝트 버튼/텍스트 C++ 베이스 | PIE 검증 |

> Style 에셋 생성·WBP 위젯 교체는 MCP 툴셋 제약으로 내가 못 함 → 사용자 에디터 작업. 나는 §2 값 표를 그대로 제공하므로 입력만.

## 8. 리스크 / Open Questions

1. **BindWidget 동반 착지 (필수)** — C++ 멤버 타입 ≠ WBP 위젯 클래스면 바인딩 실패. 위젯 단위로 C+++WBP를 같은 단계에 함께 변경. Phase가 이를 강제.
2. **CommonButton 콜백 시그니처** — ✅ **해결 (Phase 0, 2026-07-29)**: `UCommonButtonBase::OnClicked()`는 `DECLARE_EVENT` 기반 **네이티브 `TMulticastDelegate<void()>`(무-파라미터)** 라 기존 무-파라미터 `UFUNCTION` 콜백을 **그대로 사용**. 바인딩 = `Btn->OnClicked().AddUObject(this, &Fn)` + `NativeDestruct`에서 `Btn->OnClicked().RemoveAll(this)`(멱등, 인스턴스 재활용 안전 — RemoveDynamic-then-AddDynamic의 네이티브 대응). 헤더에 `FCommonButtonBaseClicked`(DYNAMIC OneParam, 버튼 포인터 전달형)도 있으나 `OnClicked()`가 반환하는 건 그게 **아님**. → Phase 1~6도 동일 패턴, 시그니처 변경 없음.
3. **폰트 의존 (A2 미완)** — `CTS_*`는 Cinzel/Noto Sans KR/Rajdhani 필요. 미임포트. **비차단**: 임시 엔진 폰트(Roboto)로 스타일 생성 → 폰트 임포트 후 스타일 에셋에서 폰트만 교체. 폰트 소싱은 병행 트랙.
4. **`UCommonButtonBase` = Abstract** — 바 채로 못 씀. `WBP_FMButton` 구체 서브클래스 필수. 멤버 타입은 베이스(`UCommonButtonBase*`)로 두어 서브클래스 바인딩 허용.
5. **Style 에셋 = 정적 색 단일 출처로 승격** — DeveloperSettings 팔레트는 (i) 동적 색의 런타임 출처(§4) + (ii) style 에셋에 입력할 **정식 기준값**으로 역할 유지. 두 출처 간 정적 색은 수동 미러(드리프트는 §4/정적 책임 분할로 최소).

## 9. 멘탈 시뮬레이션 — 로비 "매치 시작" 버튼 (Phase 0)

- (구) `Btn_MatchStart : UButton` → `OnClicked.AddDynamic(OnMatchStartClicked)` → `RequestMatchmaking`
- (신) `Btn_MatchStart : UCommonButtonBase`(WBP_FMButton, Style=CBS_Primary) → CommonButton 클릭 델리게이트 바인딩 → `OnMatchStartClicked` → `RequestMatchmaking`
- 룩: CBS_Primary(`B0813F` 채움, `FFF8EA` 라벨), hover 시 밝게. disabled(CanAfford 실패)=InkFaint
- 검증: **클릭 동작 보존** + 포커스/게임패드 내비(CommonUI 순이익) + disabled 상태 유지

## 10. 폰트 소싱 (A2, 병행 트랙)

3종 전부 **SIL Open Font License 1.1** — 게임 임베딩 허용(라이선스 파일 동봉 + Reserved Font Name 유지, 즉 리네임 금지). **구매 불필요.**

| 폰트 | 가중치 | 소비 스타일 | 성격 |
|---|---|---|---|
| Cinzel | Regular 400 · SemiBold 600 | CTS_Display · CTS_Header | Latin, 소용량 |
| Noto Sans KR | Regular 400 · Medium 500 · Bold 700 | CTS_Body · CTS_BodySoft | **CJK, 대용량(~5–6MB/weight)** |
| Rajdhani | Medium 500 · SemiBold 600 | CTS_Numeric | Latin, 소용량 |

- **출처**: `fonts.google.com/specimen/{Cinzel, Noto+Sans+KR, Rajdhani}` → "Download family"(정적 TTF zip). 대안: `github.com/google/fonts` (`ofl/…`)
- **타깃**: `Content/UI/Fonts/{Cinzel,NotoSansKR,Rajdhani}/`
- **UE 임포트**: `.ttf` 드롭 → Font 에셋. Latin(Cinzel/Rajdhani)=Offline 기본 OK. **Noto Sans KR(CJK 대용량)=Runtime 캐시 권장**(전체 글리프 사전 캐시 회피)
- **배선**: 각 `CTS_*`의 Font 슬롯에 지정
- **게이트**: 폰트 미입고여도 `CTS_*`는 임시 엔진 폰트(Roboto)로 먼저 생성 → 입고 후 폰트만 교체(**비차단**)

## 11. Phase 0 에디터 작업 가이드

> Style 에셋·`WBP_FMButton` 제작 상세. **필드명은 UE 5.8 CommonUI 기준 — 버전에 따라 약간 다를 수 있으나 성격은 동일.** 막히면 물어볼 것.

### 11.1 Style 에셋 = "Blueprint 클래스" (Data Asset 아님)
CommonUI 스타일은 위젯이 `TSubclassOf<>`로 참조 → **Blueprint 클래스**로 만든다(CDO가 값 보유):
- Content Browser 우클릭 → **Blueprint Class** → **All Classes** 검색:
  - 버튼 → `CommonButtonStyle` / 텍스트 → `CommonTextStyle` / 보더 → `CommonBorderStyle`
- 위치 `Content/UI/Styles/`. 이름 §2 표 그대로. 열어서 **Class Defaults**에 값 입력.

### 11.2 RoundedBox 단색 브러시 (텍스처 없이 — 반복 사용)
> **적용 대상 = 브러시(`FSlateBrush`)를 가진 스타일뿐** — **버튼**(§11.3의 `Normal Base`/`Normal Hovered`/`Normal Pressed`/`Disabled`) + **보더**(§11.5의 `Background`). **텍스트 스타일(§11.4)은 배경 브러시가 없음**(Font/Color/Shadow만) → 여기 해당 없음.

브러시(`FSlateBrush`) 필드에서:
- **Draw As = `Rounded Box`**
- **Tint** = 채움색(§2 HEX)
- **Outline Settings** (⚠️ **`Draw As`를 Rounded Box로 바꿔야 이 그룹이 나타남** — 엔진상 RoundedBox 전용 필드): `Corner Radii`=(6,6,6,6) / `Color`=외곽선색 / `Width`=1.0(Primary는 0) / `Rounding Type`=Fixed Radius
- 이미지 리소스는 비움

### 11.3 버튼 `UCommonButtonStyle` 값 (상태별 브러시 = 11.2 방식)
> **실제 Details 필드/카테고리 (UE 5.8 `CommonButtonBase.h` 확인)** — 상태 브러시는 **`Single Material` 체크 해제** 시에만 표시됨:
> - **Normal** 카테고리: `Normal Base` · `Normal Hovered` · `Normal Pressed`
> - **Disabled** 카테고리: `Disabled`
> - **Selected** 카테고리(Base/Hovered/Pressed): 토글용 → 우리 미사용(비움 또는 Normal 복사)
> - **Properties** 카테고리: `Normal Text Style` · `Disabled Text Style` (텍스트 스타일은 "Text"가 아니라 **Properties** 아래) + Padding/MinWidth 등
> - 외곽선은 **각 브러시의 `Outline Settings` 안**(별도 필드 아님)
>
> 아래 표 컬럼 = 위 필드들과 1:1.

| 에셋 | Normal Base | Normal Hovered | Normal Pressed | Disabled | Outline(각 브러시 내) | Normal Text Style |
|---|---|---|---|---|---|---|
| `CBS_Primary` | `B0813F` | `C89650` | `966E35` | `A89A7C` | 없음 (W0) | `CTS_ButtonPrimary` |
| `CBS_Secondary` | `FFFDF8` | `F4EDDD` | `ECE2CC` | `ECE2CC` | `DCCDAC` W1 | `CTS_Body` |
| `CBS_Ghost` | 투명(α0) | `F4EDDD` α40% | `ECE2CC` α60% | 투명 | `DCCDAC` W1 | `CTS_BodySoft` |

> **표기 해설**: 셀의 hex = Tint **RGB**. `αNN%`/`투명` = Tint의 **Alpha**(`투명`=0.0, `α40%`=0.4, `α60%`=0.6, 표기 없으면 1.0) — UE 컬러 피커에서 Hex는 RGB만, Alpha는 `A` 슬라이더로 별도. **`없음(W0)`** = Outline **Width 0**(외곽선 안 그림, Color 무관). Primary는 4개 브러시 모두 Width 0 / Corner Radii 6, Secondary·Ghost는 Outline `DCCDAC` Width 1.

- 필드: `Normal Base`/`Normal Hovered`/`Normal Pressed`/`Disabled`(각 FSlateBrush). `Selected*`는 Normal과 동일 채움 또는 비움(토글 아님).
- `Normal Text Style`/`Disabled Text Style` = TSubclassOf<CommonTextStyle>.
- ⚠️ Primary 라벨은 밝은 `FFF8EA` → 어두운 CTS_Body로는 안 보임. **`CTS_ButtonPrimary`(색 `FFF8EA`) 하나 더 필요** → 텍스트 스타일 총 6개.

### 11.4 텍스트 `UCommonTextStyle` 값
| 에셋 | Font(임시) | Size | Color | Shadow |
|---|---|---|---|---|
| CTS_Display | Roboto | 30 | `403626` | off |
| CTS_Header | Roboto | 19 | `403626` | off |
| CTS_Body | Roboto | 15 | `403626` | off |
| CTS_BodySoft | Roboto | 13 | `7A6C53` | off |
| CTS_Numeric | Roboto | 17 | `403626` | off |
| CTS_ButtonPrimary | Roboto | 15 | `FFF8EA` | off |

- 필드: `Font`(임시 Roboto, 폰트 입고 후 교체) / `Color` / `bUsesDropShadow`=false.

### 11.5 보더 `UCommonBorderStyle` 값
> 필드는 **`Background`**(FSlateBrush 1개, **Properties** 카테고리) 하나뿐. 이 브러시를 11.2 방식(Rounded Box)으로 채움. 아래 표 = `Background`의 Tint/Outline.

| 에셋 | Tint(채움) | Outline Color | Outline Width | CornerRadii |
|---|---|---|---|---|
| CBrS_Card | `FFFDF8` | `DCCDAC` | 1 | 8 |
| CBrS_Panel | `F4EDDD` | `DCCDAC` | 1 | 8 |
| CBrS_HeaderStrip | `B0813F` | (없음, Alpha 0) | 0 | 6 |
| CBrS_Sunken | `ECE2CC` | `C9B88F` | 1 | 6 |

### 11.6 `WBP_FMButton` 제작
1. 우클릭 → **Blueprint Class** → `CommonButtonBase` 검색 → 생성, 이름 `WBP_FMButton`, 위치 `Content/UI/Widgets/Common/`. (CommonButtonBase는 UserWidget 계열 → 디자이너 있는 Widget BP로 생성됨)
2. **Designer**: 배경은 Style(CBS_*) 브러시가 내부 버튼에 자동 렌더 → 별도 배경 불필요. **루트에 `Overlay`(또는 Size Box)를 놓고 그 안에 `Common Text Block`(`Txt_Label`)** 배치 → Overlay 슬롯 **HAlign=Center · VAlign=Center** + Justification=Center. `Txt_Label` Style = `CTS_Body`(디자이너 직접, §11.6-3). ⚠️ **`Txt_Label`을 루트로 직접 두면 정렬이 안 먹고 컴파일 시 stretch로 리셋됨**(루트는 부모 슬롯이 없음). **버튼 크기 = CBS 스타일의 `ButtonPadding`/`MinWidth`/`MinHeight`**(예 20/10/20/10 · 130(Primary 170) · 44), 배치 시 HBox 슬롯 **Size=Auto**(Fill 아님).
3. **라벨 텍스트 + 스타일** (⚠️ 2026-07-30 정정 — `GetCurrentTextStyleClass` 방식 폐기, PreConstruct에서 None 반환→기본 흰 글씨 안 보임 버그):
   - `Txt_Label`의 **`Style`을 디자이너에서 직접 `CTS_Body`** 지정 (Details 패널)
   - 변수 `ButtonText`(Text, **Instance Editable** + **Expose on Spawn**) 추가 → `Pre Construct`에서 **`Txt_Label → Set Text (ButtonText)` 만**
   - Primary 밝은 라벨용: 변수 `LabelStyle`(`TSubclassOf<CommonTextStyle>`, Instance Editable, 기본 `CTS_Body`) → PreConstruct `Txt_Label → Set Style (LabelStyle)`. MatchStart 인스턴스만 `LabelStyle=CTS_ButtonPrimary`
   - ⚠️ **`Set Style`은 반드시 Target=`Txt_Label`(CommonTextBlock)**. `Self`(CommonButtonBase)에 SetStyle하면 **버튼 스타일**을 덮어씀(다른 함수) — 라벨 안 바뀜
   - (시각 바인딩만 — WBP 로직 규칙 위반 아님)
4. **Class Defaults**: `Style`=`CBS_Secondary`(기본). Primary 필요한 버튼만 인스턴스에서 CBS_Primary 오버라이드.
5. 컴파일·저장.

> 클릭은 CommonButtonBase가 내부적으로 `OnClicked()`(네이티브) 발생 → C++가 이미 바인딩. **WBP_FMButton에 클릭 배선 불필요.**

### 11.7 Phase 0 로비 파일럿 최소 세트
로비 3위젯만 검증하려면 우선 이것만(나머지는 해당 Phase에서):
- 버튼: **CBS_Primary**(매치시작) · **CBS_Secondary**(나머지 5)
- 텍스트: **CTS_Body** · **CTS_Numeric** · **CTS_Header** · **CTS_ButtonPrimary**
- 보더: **CBrS_Card** · **CBrS_Panel**
→ 약 7개. 나머지(Ghost/Display/BodySoft/HeaderStrip/Sunken)는 Phase 1+.

## 12. 로비 레이아웃 가이드 (시안 01 · Home 기준)

> 목업 `mockups/ui-mockup-v1.html` 로비 화면 대조. 하이라키 + 핵심 슬롯 속성. **일부 합성(재화가 PlayerInfo냐 CurrencyBar냐)은 실제 WBP 구성에 맞춰 조정** — 여기선 시안 zone과 각 위젯의 실제 바운드 멤버로 매핑.

### 12.1 목업 zone 요약
- **상단 바**: 좌=플레이어 정체성(초상+이름+Lv/가문 랭크), 우=재화칩(골드/젬/티켓) + 시스템 아이콘(메일/공지/설정)
- **본문 중앙**: 대표 영웅 전신(뒤 글로우 원 + 바닥 그림자) — 아트 없으면 플레이스홀더/실루엣
- **우측 상단**: 라이브 태그(이벤트/출석/랭킹/친구/길드) — v1 스텁, 지금 생략 가능
- **우측 열**: 픽업 배너 + 상점 + 미션 — v1 스텁, 생략 가능
- **하단**: 메뉴 바 6버튼, **매치 시작 우측 강조**

### 12.2 핵심 모델 — Canvas(앵커) vs Box(자동배치)
- **합성 WBP**(`WBP_LobbyHUDLayout`) = **Canvas Panel** 루트 → 자식마다 **앵커**로 화면 대비 위치 고정(상단바/하단바/중앙 영웅)
- **컴포넌트 WBP**(LobbyMenu/CurrencyBar/PlayerInfo) 내부 = **Horizontal/Vertical Box** → **앵커 없음**, `Size=Fill/Auto` + `Padding` + `Alignment`로 자동 정렬
> 앵커는 Canvas 자식에만 있음. Box 안에 넣은 위젯엔 앵커 항목이 없고 Slot(Fill/Auto/Padding)만 나옴 — 이게 정상.

### 12.2b 실제 합성 = CommonUI 스택 아키텍처 (C2 코드 확정 — flat Canvas 아님)
> ⚠️ **정정(2026-07-30)**: 로비는 flat Canvas가 아니라 **CommonUI Activatable 스택**. `ALobbyHUD::ShowLobbyUI`가 `WBP_LobbyHUDLayout` 생성 → `PlayerInfoWidget`+`MainStack`(둘 다 BindWidget) 자동연결 → `WBP_LobbyMenu`를 `MainStack`에 **런타임 push**. **C++ 이미 완성 — 수정 불필요.** 앵커 개념은 §12.2 참조.

**A. `WBP_LobbyHUDLayout`** (지속 프레임, `ULobbyHUDLayoutWidget` 상속). 루트 = Canvas/Overlay:

| 자식 | 위젯 | 이름(BindWidget) | 앵커 | Position/Size |
|---|---|---|---|---|
| `Img_Bg` | Image (Bg `F1E8D3`) | — | **Fill** | Offset 0 — 지속 배경 |
| `MainStack` | **CommonActivatableWidgetStack** | **`MainStack`** (정확히) | **Fill** | 화면 push 영역 |
| `PlayerInfoWidget` | **WBP_LobbyPlayerInfo** | **`PlayerInfoWidget`** (정확히) | **top-left** | Pos (24,14), 340×52, Align (0,0) |

- ⚠️ 이름을 **정확히 `MainStack`/`PlayerInfoWidget`** — C++ BindWidget이 이 이름으로 연결
- ⚠️ **`WBP_LobbyMenu`·`CurrencyBar`를 여기 직접 넣지 말 것** — LobbyMenu는 C++가 MainStack에 push함

**B. `WBP_LobbyMenu`** (홈 화면, `MainStack`에 push되어 **스택을 채움**). 루트 = Canvas:

| 자식 | 위젯 | 앵커 | Position/Size | Alignment |
|---|---|---|---|---|
| `Img_HeroBackdrop` | Image (임시 빈칸) | **bottom-center** | (0,−64), 560×900 | (0.5, 1.0) |
| `WBP_CurrencyBar` | user widget | **top-right** | (−24, 14), Auto | (1, 0) |
| `Bd_Bar` (하단 바, §12.3) | Border→HBox | **bottom + 가로 stretch** | L0/R0/Bottom0, Size Y 64 | **Y=1.0** |

- LobbyMenu 자체는 스택을 **채움**(activatable) → HUDLayout에서 alignment 지정 안 함
- **재화 = LobbyMenu 안 CurrencyBar가 담당**(화면별 재화 HUD). PlayerInfo(정체성)는 HUDLayout에서 지속
- 하단 바: bottom-stretch면 슬롯에 Offset L/R + Position Y + Size Y + **Align Y** 노출 → L/R=0, Size Y=64, **Align Y=1.0**(바닥 밀착). Align X는 stretch라 무의미

### 12.3 `WBP_LobbyMenu` (하단 메뉴 바) — 홈 화면 안의 바 부분
> `WBP_LobbyMenu`는 홈 화면 전체(§12.2b-B: 영웅 백드롭 + CurrencyBar + 하단 바)를 담는 activatable. 아래는 그 중 **하단 바**(bottom-stretch 배치) 구조.
```
Border  (Root, 배경 바)
  · Brush: Panel FFFDF8 / 상단 테두리 1px BorderStrong C9B88F (또는 CBrS_Panel)
  · Padding: 9,9,9,9
  └ Horizontal Box
      Btn_Gacha       WBP_FMButton  Style=CBS_Secondary  ButtonText="가챠"     Slot: Size=Fill 1.0, HAlign/VAlign=Fill, Padding R 8
      Btn_Recruit     ″            CBS_Secondary         "영입"                Fill 1.0, Pad R 8
      Btn_Deck        ″            CBS_Secondary         "덱 편집"             Fill 1.0, Pad R 8
      Btn_Collection  ″            CBS_Secondary         "컬렉션"              Fill 1.0, Pad R 8
      Btn_Breeding    ″            CBS_Secondary         "브리딩"              Fill 1.0, Pad R 8
      Btn_MatchStart  ″            Style=CBS_Primary     "⚔ 매치 시작"         Fill 1.5, Pad R 0
```
- 좌→우 순서 = 시안대로. **MatchStart만 Primary + Fill 1.5(더 넓게), 맨 오른쪽**
- 6개 다 Slot Size=**Fill**, HAlign=Fill → 바 전체를 균등 분할

### 12.4 `WBP_CurrencyBar` (재화칩 그룹)
```
Horizontal Box  (Root)
  Box_Gold     (Border 또는 Horizontal Box = 칩 컨테이너)
    · Brush: PanelSunken ECE2CC 반투명, Rounded, Padding 3,6 (**권장** — 어느 배경서든 가독)
    ├ Img_  (재화 아이콘/색점, CurGold 색)  16x16
    └ Txt_Gold   CommonTextBlock  Style=CTS_Numeric   (색은 코드가 CurGold로 세팅)
  Box_Gem     → Img(CurGem) + Txt_Gem
  Box_Ticket  → Img(CurTicket) + Txt_Ticket
  Box_Essence → Img(CurEssence) + Txt_Essence   (로비에서 숨기면 `DisplayedCurrencies`로 컨테이너 단위 숨김)
  · Slot 간격: 각 Box Padding R 9
```
- `Box_*`는 `UWidget`(컨테이너) → **타입 그대로**, 마이그레이션 대상 아님
- `Txt_*`만 CommonTextBlock으로 교체. 색은 이미 C++가 `UUIColorLibrary` 재화색으로 세팅
- **통일성(방식 A)**: 루트 **배경 투명**(불투명 Border 금지) → 화면 배경 위에 얹힘. **로비 포함 모든 화면이 이 컴포넌트 재사용** → 재화칩 룩 어디서든 동일 (§12.6)

### 12.5 `WBP_LobbyPlayerInfo` (정체성 + 랭크) — **재화 제거(방식 A)**
> **결정 A (ADR 2026-07-30)**: 재화는 `CurrencyBar` 단일 컴포넌트가 소유. `LobbyPlayerInfo`의 재화 멤버(`Txt_Gold/Essence/Gem/Ticket`)는 **C++에서 제거** → 정체성+랭크만.

프리뷰 **Custom 340×52**. 바운드 = `Txt_RankPoint`(이름/레벨은 정적/후속).
```
Horizontal Box  "Hb_Root"
  ├ Img_Portrait   Image 40×40 (원형, 아트 전 사각/단색 placeholder)   Slot: VAlign Center, Pad R 8
  └ Vertical Box   "Vb_Text"   Slot: VAlign Center
      ├ Txt_Name       CommonTextBlock  CTS_Body      "테이하" (바운드 아님 → 정적/후속)
      └ Txt_RankPoint  CommonTextBlock  CTS_BodySoft  "Lv.72 · 가문 랭크 II"
```
- 재화칩 없음 → 상단 우측 `WBP_CurrencyBar`가 담당(§12.4). 두 위젯이 상단 바를 좌(정체성)/우(재화)로 분담

### 12.6 통일성 원칙 (방식 A · ADR 2026-07-30)
컴포넌트를 여러 화면에서 재사용해도 룩이 안 갈라지는 근거:
- **컴포넌트 = 내부 콘텐츠 + 소비 스타일만, 배경 투명.** 내부 룩이 단일 소스라 어디서든 동일
- **호스트 화면 = 배치(앵커) + 뒤 배경/프레임.** 단 프레임도 **공유 Style 에셋**(CBS/CTS/CBrS/팔레트)로 그림 → 프레임끼리 톤 일관
- **배치 컨벤션 고정**: 재화 HUD=우상단 / 뒤로=좌상단 등 → 화면 이동해도 친숙
- 캐비엇: v1 전 화면 라이트 베이지라 1벌로 충분. 다크 배경 화면 생기면 밝은-텍스트 변형 추가(현 '다크 HUD 보류'와 동선)

## 13. Phase 1 — `WBP_ConfirmPopup` 레이아웃 (공용 모달)

바운드 멤버(C++) = `Txt_Message`(UCommonTextBlock) · `Btn_Confirm`/`Btn_Cancel`(UCommonButtonBase). activatable → 스택을 채움. 루트 = **Overlay**(중앙정렬 간단).

```
Overlay (Root)
├─ Img_Dim     Image 스크림        Overlay 슬롯 HAlign/VAlign=Fill · Color (0,0,0, A 0.45)
└─ Sb_Card     Size Box            Overlay 슬롯 HAlign/VAlign=Center · Width Override 440 · Min Desired Height 140
     └─ Bd_Card   Common Border (CBrS_Card) · Padding 20
          └─ Vertical Box
               ├─ Txt_Message  CommonTextBlock CTS_Body   Slot Size=Fill 1.0, HAlign Fill, VAlign Center · Justification Center · Auto Wrap ✓
               └─ Hb_Buttons   Horizontal Box             Slot Size=Auto, HAlign Right, Pad Top 16
                    ├─ Btn_Cancel   WBP_FMButton CBS_Secondary "취소"   Slot Auto, VAlign Center, Pad R 8
                    └─ Btn_Confirm  WBP_FMButton CBS_Primary   "확인"   Slot Auto, VAlign Center
```
- 이름 정확히 `Txt_Message`/`Btn_Confirm`/`Btn_Cancel`(BindWidget). Dim/Card/HBox는 레이아웃용(바인딩 X)
- 버튼: 취소(좌)→확인(우, Primary). 크기는 CBS 스타일(§11.3 ButtonPadding/MinWidth/MinHeight), 슬롯 Auto
- Size Box는 **Min Desired Height**(Height Override 아님) — 긴 메시지에 카드가 늘어남
- Dim 스크림 = 모달 강조(권장). 재사용 라이프사이클(NativeOnActivated 재바인딩)은 C++가 이미 처리

## 14. Phase 2 — 컬렉션/상세 레이아웃

바운드(C++): CollectionEntry `Txt_Name`(+Gen/Grade/Reason opt)·`Img_ClassIcon`(opt) / HeroDetail `Txt_*` 9 + `Btn_Back` / BreedingResult 상속 + `Txt_BreedingHeader`/`Txt_ResultParent1`/`Txt_ResultParent2`. **등급 텍스트 색 = C++가 rarity로 자동 세팅(직접 지정 X).**

### 14.1 `WBP_CollectionEntry` (타일 카드, TileView 엔트리)
```
Size Box (Root)  W Override 150 · H Override 190
└─ Overlay
    ├─ Bd_Card  CommonBorder(CBrS_Card) · Pad 6
    │    └─ Vertical Box
    │         ├─ Overlay (초상화)          Slot Size=Fill
    │         │    ├─ Img_Portrait  Image  HAlign/VAlign Fill
    │         │    └─ Img_ClassIcon Image 20×20  HAlign Right, VAlign Top
    │         ├─ Txt_Name       CommonTextBlock CTS_Body     Auto·HAlign Center·Justify Center·Wrap✓
    │         ├─ Txt_Grade      CommonTextBlock CTS_Numeric  Auto·HAlign Center (색=코드 rarity)
    │         └─ Txt_Generation CommonTextBlock CTS_BodySoft Auto·HAlign Center (opt)
    └─ Txt_Reason  CommonTextBlock CTS_BodySoft · HAlign/VAlign Center · Wrap✓ · Visibility=Collapsed(기본)   ← SelectParent 불가 시 카드 위 표시("최종 세대"/"쿨다운 중")
```
- `Txt_Reason`은 브리딩 **부모 선택(SelectParent) 모드에서만** 노출 — C++가 회색 틴트(SetRenderOpacity)+표시, Browse 모드는 Collapsed. **Overlay로 카드 위에 얹음**(위 구조).

### 14.2 `WBP_HeroDetailScreen` (상세 · 스택 채움)
```
Overlay (Root)
├─ Img_Dim  Image · Overlay 슬롯 HAlign/VAlign Fill · (0,0,0, A 0.35) (opt)
└─ Sb_Panel Size Box · Overlay 슬롯 HAlign/VAlign Center · W Override 720 · Max Desired H 900
     └─ Bd_Panel CommonBorder(CBrS_Card) · Pad 20
          └─ Vertical Box
               ├─ [헤더] HBox: Btn_Back(WBP_FMButton CBS_Secondary "◂ 뒤로", HAlign L) · Spacer(Fill) · Txt_Grade(CTS_Numeric, rarity색)
               ├─ Txt_Name       CommonTextBlock CTS_Display(한글=Noto fallback) · Auto · Pad Top 8   (영웅 이름)
               ├─ Txt_ClassRole  CommonTextBlock CTS_Body · Auto   (클래스 + 역할 3축)
               ├─ Txt_Generation CommonTextBlock CTS_BodySoft · Auto   (N세대)
               ├─ [구분선] Image · Tint=Border색 DCCDAC · Height 1 · HAlign Fill · 위아래 Pad 8
               └─ Scroll Box (Size Fill · 내용 길면 스크롤, 자식 세로 stack)
                    ├─ Txt_Stats           CommonTextBlock CTS_Body     · Auto · Wrap✓   ("HP/Atk/Def/Spd" 단일 문자열)
                    ├─ Txt_PersonalityPool CommonTextBlock CTS_BodySoft · Auto · Wrap✓ · Pad Top 6   (성격 인자풀)
                    ├─ Txt_SkillPool       CommonTextBlock CTS_BodySoft · Auto · Wrap✓   (스킬 인자풀)
                    ├─ [라벨] 정적 "가계도"  CommonTextBlock CTS_Header · Auto · Pad Top 10   (섹션 제목, 바운드 아님)
                    ├─ Txt_Parent1         CommonTextBlock CTS_BodySoft · Auto · Wrap✓   (부모1: "이름 · N세대 · 인자풀 P/S")
                    └─ Txt_Parent2         CommonTextBlock CTS_BodySoft · Auto · Wrap✓   (부모2)
```

### 14.3 `WBP_BreedingResult` (부모클래스 = UBreedingResultWidget · HeroDetail 확장)
= §14.2 WBP_HeroDetailScreen **전 필드 그대로** + 교배 특화 3필드. (Phase 2에 속함 — HeroDetail 상속.)
```
Overlay (Root)
├─ Img_Dim   Image · Overlay 슬롯 HAlign/VAlign Fill · (0,0,0, A 0.4)
└─ Sb_Panel  Size Box · Overlay 슬롯 HAlign/VAlign Center · W 720 · Min Desired H 500
    └─ Bd_Panel  CommonBorder CBrS_Card · Pad 24
        └─ VBox
            ├─ Txt_BreedingHeader  CommonTextBlock CTS_Display(한글=Noto) "새로운 후계자 탄생!" · Auto · HAlign Center · Pad Btm 8   ← ① 추가(최상단)
            ├─ [헤더] HBox:  Btn_Back(WBP_FMButton CBS_Secondary "◂ 뒤로", HAlign L) · Spacer(Fill) · Txt_Grade(CTS_Numeric · rarity색)
            ├─ Txt_Name        CommonTextBlock CTS_Header(한글=Noto) · Auto · Pad Top 6   (자식 이름)
            ├─ Txt_ClassRole   CommonTextBlock CTS_Body · Auto   (클래스 + 역할 3축)
            ├─ Txt_Generation  CommonTextBlock CTS_BodySoft · Auto   (N세대)
            ├─ [구분선] Image · Tint=Border색 DCCDAC · Height 1 · HAlign Fill · 위아래 Pad 8
            ├─ [부모 강조] VBox · Pad Top 8   ← ② 추가 (교배 부모 2명)
            │    ├─ Txt_ResultParent1  CommonTextBlock CTS_BodySoft · Auto · Wrap✓   (부모1: 이름·N세대·인자풀)
            │    └─ Txt_ResultParent2  CommonTextBlock CTS_BodySoft · Auto · Wrap✓   (부모2)
            └─ Scroll Box (Size Fill · 세로 stack)
                 ├─ Txt_Stats           CommonTextBlock CTS_Body     · Auto · Wrap✓   ("HP/Atk/Def/Spd" 단일 문자열)
                 ├─ Txt_PersonalityPool CommonTextBlock CTS_BodySoft · Auto · Wrap✓ · Pad Top 6   (성격 인자풀)
                 ├─ Txt_SkillPool       CommonTextBlock CTS_BodySoft · Auto · Wrap✓   (스킬 인자풀)
                 └─ (Txt_Parent1 · Txt_Parent2 = 상속 가계도, Optional — ResultParent와 겹치면 생략)
```
- 상속 필드(Name/Grade/Stats/Pools/Btn_Back)는 §14.2와 동일. 추가 = `Txt_BreedingHeader`(타이틀) + `Txt_ResultParent1/2`(부모 강조).

### 14.4 `WBP_CollectionScreen` (위젯 교체 없음 — 스타일·배경만)
```
Canvas Panel (Root)   (activatable · MainStack 채움)
├─ Img_Bg   Image · Anchor Fill · Offset 0 · Bg F1E8D3                       ← 배경(뒤)
└─ Vertical Box · Anchor Fill · Offset L24/T24/R24/B24                        ← 제목·필터·그리드 세로 stack(겹침 방지)
    ├─ Txt_Title정적 "컬렉션"  CommonTextBlock CTS_Header(한글=Noto) · Auto · HAlign Center · Pad Btm 8
    ├─ Bd_Filter  CommonBorder CBrS_Panel · Auto(높이 ~44) · Pad 8   (필터 바)
    │   └─ HBox · HAlign Left:  Cmb_ClassFilter(UComboBoxString · Auto · Pad R8) · Cmb_GradeFilter(· Pad R8) · Cmb_Sort
    └─ HeroTileView  UTileView · Size Fill 1.0 · Pad Top 8 · Entry=WBP_CollectionEntry
                     · Entry Width 150 · Entry Height 190 (카드 일치) · Entry Spacing ~8
```
- **위젯 교체 없음** — `UTileView`/`UComboBoxString`은 CommonUI 대상 아님. **배경·필터바 스타일만**.
- ⚠️ **`Btn_Close` 멤버 없음**(Gacha/Recruit엔 있음) → 뒤로가기 = CommonUI **Back 입력(Esc/게임패드 B)**. 시각 back 버튼 원하면 C++에 `Btn_Close` 추가 필요(스코프 밖).
- `Cmb_*` = UComboBoxString(CommonUI 아님) → 폰트/색만, 깊은 커스텀 v2. **BindWidgetOptional**이라 없어도 동작(무필터+획득순).
- `HeroTileView` Entry Width/Height = 카드(150×190) 일치, Entry Spacing으로 간격.

## 15. Phase 3~6 위젯 교체·스타일 매핑

> 기존 WBP에서 아래 멤버만 CommonUI로 교체(**같은 이름 유지**) + Style 지정. 레이아웃은 기존 유지. 버튼=`WBP_FMButton`, 텍스트=`Common Text Block`. **등급/체력 텍스트 색은 C++가 자동**(직접 지정 X). Primary 라벨(밝은 색) 필요 버튼은 인스턴스 `LabelStyle=CTS_ButtonPrimary`.

### Phase 3 획득
| WBP | 버튼 → WBP_FMButton | 텍스트 → CommonTextBlock |
|---|---|---|
| GachaScreen | `Btn_Pull1`·`Btn_Pull10`=CBS_Primary / `Btn_Close`=CBS_Secondary | — |
| GachaBannerEntry | — | `Txt_BannerName`=CTS_Header / `Txt_RateUp`=CTS_BodySoft |
| GachaResult | `Btn_Confirm`=CBS_Primary | — |
| GachaResultEntry | — | `Txt_Name`=CTS_Body / `Txt_Grade`=CTS_Numeric(색 자동) |
| RecruitScreen | `Btn_Close`=CBS_Secondary | — |
| RecruitSlot | `Btn_Start`·`Btn_Claim`=CBS_Primary / `Btn_SpeedUp`=CBS_Secondary | `Txt_State`=CTS_BodySoft / `Txt_Timer`=CTS_Numeric |
| RecruitTagEntry | `Btn_Toggle`=CBS_Ghost | `Txt_DisplayName`=CTS_Body / `Txt_Category`=CTS_BodySoft |

### Phase 4 브리딩
| WBP | 버튼 | 텍스트 |
|---|---|---|
| BreedingScreen | `Btn_Parent1`·`Btn_Parent2`=CBS_Secondary / `Btn_Close`=CBS_Secondary | `Txt_Parent1`·`Txt_Parent2`=CTS_Body / `Txt_Status`=CTS_BodySoft |
| BreedingSlot | `Btn_Start`·`Btn_Claim`=CBS_Primary / `Btn_SpeedUp`=CBS_Secondary | `Txt_State`=CTS_BodySoft / `Txt_Timer`=CTS_Numeric |

### Phase 5 매치 셋업
| WBP | 버튼 | 텍스트 |
|---|---|---|
| FormationTacticSetup | `Btn_Ready`=CBS_Primary / `Btn_Close`=CBS_Secondary / `Btn_Preset0/1/2`=CBS_Secondary | `Txt_Ready`=CTS_Body |
| HeroDetailPanel | — | `Txt_Name`=CTS_Header / `Txt_Class`=CTS_Body / `Txt_Stats`=CTS_Body |
| TacticSlotRow | `Btn_Up`·`Btn_Down`=CBS_Ghost | — |
| HeroListEntry | — | `Txt_Name`=CTS_Body / `Txt_Class`=CTS_BodySoft |

### Phase 6 매치 HUD (다크 여부 미정 — 잠정 라이트)
| WBP | 버튼 | 텍스트 |
|---|---|---|
| MatchHUD | `Btn_Speed`=CBS_Ghost | `Txt_Round`·`Txt_Time`·`Txt_Speed`=CTS_Numeric |
| HeroHealthBar | — | `Txt_Name`=CTS_BodySoft(색 자동) |
| MatchEnd | `Btn_Confirm`=CBS_Primary | `Txt_Result`=CTS_Display / `Txt_Gold`·`Txt_Essence`·`Txt_RankPoint`=CTS_Numeric |

**교체하지 않음(그대로)**: 각 화면의 `UListView`/`UTileView`/`UComboBoxString`/`UProgressBar`(체력·팀바)/`UImage`/`UPanelWidget`/`CurrencyBar`.

## 16. Phase 3 획득 레이아웃

> 재스킨 목표 구조(기존 WBP에 맞춰 조정). 버튼=WBP_FMButton, 텍스트=CommonTextBlock, 등급색=C++ 자동. 정적 타이틀은 바운드 아님.

### 16.0 표준 수치 (Phase 3~6 공통 · 기준 1920×1080)
아래 트리들은 이 공통값을 따름(개별 표기 생략). 시작값 — PIE에서 미세조정.
- **화면 루트 선택**: 상/하단 바·앵커 고정 배치가 있으면 **`Canvas Panel`**(자식에 Anchor/Position/Size Y 지정 가능) — 대부분 화면. 단순 겹침만(모달=Dim+중앙 패널)이면 **`Overlay`**(자식은 **HAlign/VAlign·Padding만**, 앵커·Size Y 없음). `Img_Bg` = Canvas면 Anchor **Fill**·Offset 0 / Overlay면 HAlign·VAlign **Fill**.
- **상단 요소** = 풀폭 바 대신 **코너 앵커**: `Btn_Close`(top-left · Pos(24,14)) · `Txt_Title정적`(top-center · Pos(0,16)) · `WBP_CurrencyBar`(top-right · Pos(-24,14)). ⚠️ **풀폭 `Bar_Top`을 쓰면 우상단 CurrencyBar와 겹침** — 코너 배치로 회피. 상단 바 배경 원하면 `Img/Border`(top-stretch · Size Y 52)를 **뒤에** 깔고 요소는 그 위 코너.
- **하단 바(`Bd_Bar`)** = `CommonBorder`(CBrS_Panel) · Anchor 하단+가로stretch · Offset L0/R0/Bottom0 · Size Y 64 · Pad 9 · 안에 HBox로 버튼(풀폭이라 겹침 없음).
- **본문 영역**: Anchor Fill · Offset **L24 / T60 / R24 / B(하단바 有 76·無 24)**.
- **세로 stack 콘텐츠**(제목/필터/리스트 등 위→아래 나열)는 개별 Canvas 앵커+수동 오프셋 대신 **`Vertical Box` 하나로 묶어** 배치(Auto+Fill) — 오프셋 계산 실수로 인한 겹침 방지. Canvas 개별 앵커는 **상/하단 바·코너 고정**에만.
- **모달**: `Img_Dim` Anchor Fill·Offset0(검정, α는 WBP별) · `Sb_Panel` Anchor **center**·Align(0.5,0.5)·Pos(0,0) · Bd Content **Pad 20~24**.
- **버튼(WBP_FMButton)**: 슬롯 Size=**Auto** · 크기=CBS 스타일(ButtonPadding 20/10/20/10 · MinW **130**, Primary **170** · MinH **44**) · 버튼 간 **Pad R 8** · VAlign Center.
- **텍스트**: 슬롯 Auto · VAlign Center · (다중행 Auto Wrap✓).
- **카드/엔트리/슬롯**: Size Box 고유 W×H · Bd Content Pad — **각 트리에 인라인 표기**.
- **`WBP_CurrencyBar`(재화 HUD)**: **C++ 바운드 멤버 아님** — WBP에 직접 배치·자가갱신(서브시스템 델리게이트). 소비 화면(Gacha/Recruit/Breeding)에 **우상단**(Anchor 우상 · Pos(-24,14) · Align(1,0))으로 두고 `DisplayedCurrencies`만 화면별 지정. C++ 멤버 기준 트리엔 안 나오니 **기존 배치 유지**.
- **대괄호 `[...]`** = 제가 붙인 **구역/설명 라벨**(예 `[헤더]`·`[역할]`·`[부모]`·`[구분선]`·`[팀바]`) — **위젯 이름 아님**, 실제 위젯은 뒤 설명대로 배치. `[구분선]` = 가로 divider: **Image**(Tint=Border색 `DCCDAC` · Height 1~2 · HAlign Fill · 위아래 Pad 8) 또는 얇은 Border. 장식용(바운드 아님).
- **`정적` 표기**(예 `Txt_Title정적`·`Img_Preview정적`) = **정적 텍스트/이미지**(디자이너에서 값 직접 입력). **C++ BindWidget 멤버 아님** → 이름 자유(기본값 OK), C++와 연결 안 됨. `정적`은 이름이 아니라 **주석**. 반대로 `정적` 없는 `Txt_*`/`Btn_*`은 BindWidget이라 **이름 정확히** + C++가 값 세팅.
- ⚠️ **폰트-한글 커버리지**: **Cinzel(CTS_Display/Header)·Rajdhani(CTS_Numeric)는 라틴/숫자 전용 — 한글 글리프 없음**(임시 Roboto도 없음). 한글 텍스트가 Cinzel/Rajdhani 스타일이면 빈칸으로 나옴. **해결**: ① (권장) Cinzel/Rajdhani Font 에셋에 **Noto Sans KR을 Fallback Typeface(Composite)로 추가** → 라틴은 원폰트, 한글은 Noto 자동 대체(스타일 그대로 유지) / ② 한글 제목·이름은 **Noto 계열 스타일**(CTS_Header를 Noto로, 또는 CTS_Body) 사용. **한글 든 텍스트(제목·Hero 이름 등)엔 반드시 Noto 커버리지 필요.**

### 16.1 WBP_GachaScreen
```
Canvas Panel (Root)
├─ Img_Bg          Image · Anchor Fill · Offset 0 · Bg F1E8D3
├─ Btn_Close       WBP_FMButton CBS_Secondary "◂ 뒤로" · Anchor top-left(0,0) · Pos(24,14)
├─ Txt_Title정적 Common Text Block · "소환" · CTS_Header(한글=Noto) · Anchor top-center(0.5,0) · Pos(0,16) · Align(0.5,0)
├─ WBP_CurrencyBar  Anchor top-right(1,0) · Pos(-24,14) · Align(1,0) · Auto   (자가갱신·C++ 바운드 아님 · DisplayedCurrencies=Gem/Ticket)
├─ BannerListView  UListView(세로) · Anchor 좌+세로stretch(Min 0,0·Max 0,1) · Position X 24 · Offset Top 60·Bottom 76 · **Size X 340**(가로 점앵커라 폭=슬롯 Size X) · Entry=WBP_GachaBannerEntry
├─ Img_Preview정적  Image · Anchor Fill · Offset L380/T60/R24/B76   (선택 배너 대표영웅 쇼케이스 · 아트 대기 빈칸)
└─ Bd_Bar          CommonBorder(Style CBrS_Panel) · Anchor 하단+가로stretch · Offset L0/R0/Bottom0 · Size Y 64 · Pad 9
    └─ HBox  Horizontal Box:  Btn_Pull1(WBP_FMButton · CBS_Primary "1회 소환" · Fill 1.0 · Pad R 8)  ·  Btn_Pull10(WBP_FMButton · CBS_Primary "10회 소환" · Fill 1.0)
```
### 16.2 WBP_GachaBannerEntry
```
Size Box (Root)  W 320 · H 80   (좌측 배너 리스트에 맞춘 좁은 카드)
└─ Bd_Card  CommonBorder(Style CBrS_Card) · Pad 8
    └─ HBox  Horizontal Box:  Img_Banner(Image · 60×60 · Pad R8 · VAlign Center)  +  Vertical Box·Fill·VAlign Center[ Txt_BannerName(Common Text Block · CTS_Header) · Txt_RateUp(Common Text Block · CTS_BodySoft · Pad Top 2) ]
```
### 16.3 WBP_GachaResult
```
Overlay (Root)
├─ Img_Dim   Image · Overlay 슬롯 HAlign/VAlign Fill · Color(0,0,0, A 0.5)
└─ Sb_Panel  Size Box · Overlay 슬롯 HAlign/VAlign Center · W 820 · Min Desired H 520
    └─ Bd_Panel  CommonBorder(Style CBrS_Card) · Pad 20
        └─ VBox  Vertical Box:  Txt_Title정적(Common Text Block · "소환 결과" · CTS_Display · HAlign Center · Pad Btm 12)  ·  ResultListView(UListView · Fill · Entry=WBP_GachaResultEntry)  ·  Btn_Confirm(WBP_FMButton · CBS_Primary "확인" · Auto · HAlign Center · Pad Top 12)
```
### 16.4 WBP_GachaResultEntry
```
Size Box (Root)  W 120 · H 150
└─ Bd_Card  CommonBorder(Style CBrS_Card) · Pad 4
    └─ VBox  Vertical Box
        ├─ Overlay · Fill:  Img_Portrait(Image · Fill 유지) + NewBadge(HAlign Right·VAlign Top 유지)
        ├─ Txt_Name   Common Text Block · CTS_Body · HAlign Center · Pad Top 4 · Wrap✓
        └─ Txt_Grade  Common Text Block · CTS_Numeric · HAlign Center   (색 자동)
```
### 16.5 WBP_RecruitScreen
```
Canvas Panel (Root)
├─ Img_Bg   Image · Anchor Fill · Offset 0
├─ Btn_Close  WBP_FMButton CBS_Secondary "◂ 뒤로" · Anchor top-left(0,0) · Pos(24,14)
├─ Txt_Title정적 Common Text Block · "영입" · CTS_Header(한글=Noto) · Anchor top-center(0.5,0) · Pos(0,16) · Align(0.5,0)
├─ WBP_CurrencyBar  Anchor top-right(1,0) · Pos(-24,14) · Align(1,0) · Auto   (자가갱신 · DisplayedCurrencies=Gold/Gem)
└─ HBox  Horizontal Box · Anchor Fill · Offset L24/T60/R24/B24
    ├─ Bd_Tags  CommonBorder(Style CBrS_Panel) · Fill 0.4 · Pad 8 :  TagListView(UListView · Fill · Entry=WBP_RecruitTagEntry)
    └─ SlotContainer  Vertical Box(UPanelWidget) · Fill 0.6 · Pad L 12   (WBP_RecruitSlot 담김)
```
### 16.6 WBP_RecruitSlot
```
Size Box (Root)  W 360 · H 88
└─ Bd_Slot  CommonBorder(Style CBrS_Sunken) · Pad 8
    └─ HBox  Horizontal Box
        ├─ VBox  Vertical Box · Fill · VAlign Center:  Txt_State(Common Text Block · CTS_BodySoft) · Txt_Timer(Common Text Block · CTS_Numeric)
        └─ HBox  Horizontal Box · Auto · VAlign Center:  Btn_Start(WBP_FMButton · CBS_Primary "영입" · Pad R6) · Btn_Claim(WBP_FMButton · CBS_Primary "수령" · Pad R6) · Btn_SpeedUp(WBP_FMButton · CBS_Secondary "즉시")
```
(상태별 버튼 표시 토글은 C++)
### 16.7 WBP_RecruitTagEntry ⚠️ 오버레이 패턴
```
Size Box (Root)  W 150 · H 44
└─ Overlay
    ├─ Btn_Toggle  WBP_FMButton · CBS_Ghost · Fill        ← 클릭영역(라벨 비움)
    └─ VBox  Vertical Box · Fill · VAlign Center · Visibility=Not Hit-Testable :  Txt_DisplayName(Common Text Block · CTS_Body·Center) · Txt_Category(Common Text Block · CTS_BodySoft·Center)
```
⚠️ 태그명이 별도 바운드라 버튼 내부 라벨과 겹침 → 텍스트를 버튼 위에 얹고 **Not Hit-Testable**로 클릭 통과. 선택 금/흰색은 C++ `RefreshToggleVisual`가 처리.

## 17. Phase 4 브리딩 레이아웃
### 17.1 WBP_BreedingScreen
```
Canvas Panel (Root)
├─ Img_Bg      Image · Anchor Fill · Offset 0
├─ Btn_Close   WBP_FMButton CBS_Secondary "◂ 뒤로" · Anchor top-left(0,0) · Pos(24,14)
├─ Txt_Title정적 Common Text Block · "브리딩" · CTS_Header(한글=Noto) · Anchor top-center(0.5,0) · Pos(0,16) · Align(0.5,0)
├─ WBP_CurrencyBar  Anchor top-right(1,0) · Pos(-24,14) · Align(1,0) · Auto
├─ HBox  Horizontal Box · Anchor Fill · Offset L24/T60/R24/B48   ← 본문 (RecruitScreen 미러: 부모 선택 + 슬롯 컨테이너)
│   ├─ Bd_Parents  CommonBorder(Style CBrS_Panel) · Fill 0.4 · Pad 8   (좌: 부모 2슬롯 선택)
│   │   └─ VBox  Vertical Box
│   │       ├─ [부모1] Overlay ~220×240:  Btn_Parent1(WBP_FMButton · CBS_Secondary · Fill) + Vertical Box·Not-Hit[ Img_Parent1(Image · Fill) · Txt_Parent1(Common Text Block · CTS_Body·Center "부모 선택") ]
│   │       └─ [부모2] Overlay ~220×240 · Pad Top 12:  Btn_Parent2(WBP_FMButton · CBS_Secondary · Fill) + Vertical Box·Not-Hit[ Img_Parent2(Image · Fill) · Txt_Parent2(Common Text Block · CTS_Body·Center) ]
│   └─ SlotContainer  Vertical Box(UPanelWidget) · Fill 0.6 · Pad L 12   (우: WBP_BreedingSlot ×3 · C++ 동적 add · 각 슬롯이 캡슐 비주얼)
└─ Txt_Status  Common Text Block · CTS_BodySoft · Anchor 하단중앙 · Pos(0,-16) · HAlign Center
```
### 17.2 WBP_BreedingSlot  (WBP_RecruitSlot과 동일)
```
Size Box (Root)  W 360 · H 88
└─ Bd_Slot  CommonBorder(Style CBrS_Sunken) · Pad 8 :  Vertical Box[Txt_State(Common Text Block · CTS_BodySoft)·Txt_Timer(Common Text Block · CTS_Numeric)] + Horizontal Box[Btn_Start(WBP_FMButton · CBS_Primary)·Btn_Claim(WBP_FMButton · CBS_Primary)·Btn_SpeedUp(WBP_FMButton · CBS_Secondary)]
```

## 18. Phase 5 매치 셋업 레이아웃
> 필드(3D) 위 오버레이 — 루트 배경 **투명**.
### 18.1 WBP_FormationTacticSetup
```
Canvas Panel (Root) · 배경 투명   ← 화면 전체가 드롭 타겟(NativeOnDrop/NativeOnDragOver가 루트에서 수신) · 중앙 빈 영역으로 3D 전장 비침 · **별도 DropArea 위젯 없음**(match-ui §12: drop 타겟 = 위젯 루트 전체)
├─ Btn_Close  WBP_FMButton · CBS_Secondary "닫기" · Anchor top-left(0,0) · Pos(24,14)   (DeckEdit 전용 · Setup/TacticEdit은 C++가 Collapsed)
├─ Bar_TeamInstr  Horizontal Box · Anchor 상단+가로stretch · Offset L100/R24/Top12 · Size Y 44   (팀 지침 바 · v1 placeholder · 좌상단 Btn_Close 피해 L100)
│   ├─ Cmb_Stance    Combo Box (String) · Fill · Pad R8
│   ├─ Cmb_Line      Combo Box (String) · Fill · Pad R8
│   ├─ Cmb_Pressing  Combo Box (String) · Fill · Pad R8
│   └─ Cmb_Tempo     Combo Box (String) · Fill
├─ HBox_Preset  Horizontal Box · Anchor top-center(0.5,0) · Pos(0,64) · Align(0.5,0) · Auto   (Setup/DeckEdit 표시 · TacticEdit은 C++가 Collapsed)
│   └─ Btn_Preset0 · Btn_Preset1 · Btn_Preset2  (WBP_FMButton · CBS_Secondary "프리셋 1/2/3" · Pad R8)
├─ HeroDetailPanel  WBP_HeroDetailPanel(§18.2) · **Canvas Panel 직속 필수** · Anchor top-left(0,0) · Align(0,0) · **Size To Content(Auto Size) ON** · 초기 Pos 임의 · 초기 Visibility=Collapsed
│                    ↑ C++ `SetTargetPawn`이 `PositionNearPawn`으로 선택 pawn 화면 위치 옆에 **절대좌표 재배치**(앵커·정렬 0,0 전제 — Canvas 직속 아니면 위치 skip+경고, 표시만) · `ClearTarget`→Collapsed
│                    ↑ **Size To Content OFF면 슬롯 고정크기로 pinned → 작전 행 추가해도 패널이 안 커짐**(§18.2 체크리스트 참조)
├─ Bd_List  CommonBorder(Style CBrS_Panel) · Anchor 하단+가로stretch · Offset L24/R200/Bottom24 · Size Y 108 · Pad 8   (좌측 하단 보유영웅 바 · 우측 200은 Btn_Ready 여백 · 내부 세로형 카드 §18.4 담김)
│   └─ HeroListView  UListView · **Orientation=Horizontal** · Fill · Entry=WBP_HeroListEntry   (Setup 표시 · TacticEdit은 C++가 Collapsed · 항목 많으면 가로 스크롤)
└─ Btn_Ready  WBP_FMButton · CBS_Primary · Anchor 우하단(1,1) · Pos(-24,-24) · Align(1,1) · W160·H48   (라벨=Txt_Ready 바운드: "준비 완료" / DeckEdit "저장")
```
### 18.2 WBP_HeroDetailPanel
```
Size Box (Root)  **Width Override 360만** · Height Override 끔(높이=내용따라 자동)   ← 폭만 고정(flip이 GetDesiredSize 폭을 쓰므로) · 높이 override 켜면 행 추가해도 안 커짐
└─ Bd_Panel  CommonBorder(Style CBrS_Card) · Pad 12   (CommonBorder = 내용+Pad로 크기 자동)
    └─ Vertical Box
        ├─ Txt_Name   Common Text Block · CTS_Header(한글=Noto)
        ├─ Txt_Class  Common Text Block · CTS_Body
        ├─ Txt_Stats  Common Text Block · CTS_Body · Pad Top 4
        ├─ [역할] Horizontal Box · Pad Top 8:  Cmb_Position · Cmb_Target · Cmb_Reaction  (Combo Box (String) · 각 Fill)
        └─ SlotContainer  Vertical Box(UPanelWidget) · **Auto(Size=Content)** · Pad Top 8   (작전 8행: WBP_TacticSlotRow · C++ RebuildSlotRows 동적 add · Fill 아님 — Fill이면 고정높이 부모의 남는 공간 채우기라 동적 성장과 상충)
```
> **패널이 행 추가해도 안 커질 때 체크리스트**: (a) `WBP_FormationTacticSetup`의 **HeroDetailPanel Canvas 슬롯 `Size To Content`(Auto Size) ON** — Canvas 기본 고정크기라 `PositionNearPawn`이 위치만 바꿔선 안 커짐. (b) 루트 Size Box **Height Override 끔**. (c) SlotContainer **Auto**(위). 세 개 중 (a)가 가장 흔한 원인.
```
### 18.3 WBP_TacticSlotRow
```
Horizontal Box (Root)  H 40 · Pad 2
├─ Cmb_Condition  Combo Box (String) · Fill 1.0 · Pad R4
├─ Cmb_Action     Combo Box (String) · Fill 1.0 · Pad R4
└─ Vertical Box · Auto
    ├─ Btn_Up    WBP_FMButton · CBS_Ghost "▲" · 24×18
    └─ Btn_Down  WBP_FMButton · CBS_Ghost "▼" · 24×18
```
### 18.4 WBP_HeroListEntry (드래그 소스)
> 하단 **가로** 리스트(§18.1 Bd_List, 내부 높이 ~92)용 **세로형 카드** — 여러 영웅이 옆으로 늘어서고 카드 1개가 곧 드래그 핸들. (구 W220×H48 가로 행은 세로 리스트용이라 폐기.)
```
Size Box (Root)  W 104 · H 84   ← 가로 리스트에서 옆으로 배열되는 세로형 카드(위젯 전체가 드래그 소스)
└─ Overlay
    ├─ Bd_Row  CommonBorder(Style CBrS_Card) · Overlay 슬롯 HAlign/VAlign Fill · Pad 6
    │   └─ Vertical Box · VAlign Center
    │       ├─ Txt_Name   Common Text Block · CTS_Body · HAlign Center · Wrap✓
    │       └─ Txt_Class  Common Text Block · CTS_BodySoft · HAlign Center · Pad Top 2
    └─ DeployedIndicator  Image · Overlay 슬롯 HAlign/VAlign **Fill** · Brush Draw As=Rounded Box · Tint=Primary(B0813F) A 0.12 · Outline: Color=Primary(B0813F)·Width 3·Corner Radii (6,6,6,6)·Rounding Type=Fixed Radius   (라인업 배치 시 카드 전체 금색 강조 — 스타일 B · CBrS_Card와 동일 반경)
```
> **DeployedIndicator = 배치(deployed) 표시** — 이 영웅을 전장에 드래그해 올려두면 C++ `RefreshDeployedState`가 자동으로 켜고(HitTestInvisible = 클릭·드래그 통과), 빼면 끔(Collapsed). 위 트리는 **스타일 B(카드 전체 금색 프레임/틴트)**: 부모 `Overlay` 안에 `Image` 하나를 이름 `DeployedIndicator`로 추가 → 슬롯 HAlign/VAlign **Fill**(카드 전체 덮음) → Rounded Box 브러시로 저알파 금색 틴트 + 금색 아웃라인. 초기 Visibility=Collapsed(어차피 C++가 매번 덮어씀). **배선 코드 불필요 — 이름만 정확히 맞추면 됨.**

## 19. Phase 6 매치 HUD 레이아웃
> 필드 위 오버레이 — 배경 투명. (다크 HUD 여부 미정 → 잠정 라이트)
### 19.1 WBP_MatchHUD
```
Canvas Panel (Root) · 배경 투명
├─ HBox_RoundTime  Horizontal Box · Anchor top-center(0.5,0) · Pos(0,12) · Align(0.5,0)
│   └─ Txt_Round(Common Text Block · CTS_Numeric · Pad R12) · Txt_Time(Common Text Block · CTS_Numeric)
├─ ProgressBar_TeamA  UProgressBar · Anchor top-left(0,0) · Pos(24,12) · Size 400×14 · Fill=파랑 · Bar Fill Type=Left to Right · Style은 아래 표
├─ ProgressBar_TeamB  UProgressBar · Anchor top-right(1,0) · Pos(-24,12) · Align(1,0) · Size 400×14 · Fill=빨강 · Bar Fill Type=**Right to Left**(중앙으로 감소) · Style은 아래 표
└─ HBox_Speed  Horizontal Box · Anchor top-right(1,0) · Pos(-16,44) · Align(1,0)
    └─ Txt_Speed(Common Text Block · CTS_Numeric · VAlign Center · Pad R6) · Btn_Speed(WBP_FMButton · CBS_Ghost "▶▶" · 40×32)
```

**ProgressBar_TeamA / TeamB 상세** — C++는 `SetPercent`만 호출(색 미배선) → **팀색은 WBP에서 확정**:

| 항목 | 위치 | 값 |
|---|---|---|
| **크기 400×14** | **Canvas Panel 슬롯 Size** | Canvas 슬롯은 Size X/Y 직접 지정(§19.2처럼 Size Box 불필요) · "Size To Content" OFF |
| **배경(트랙)** | `Style > Background Image` | Draw As=Rounded Box · Tint=PanelSunken `ECE2CC` · Outline: Color BorderStrong `C9B88F`·Width 1 · Corner Radii (5,5,5,5) |
| **채움(Fill) 형태** | `Style > Fill Image` | Draw As=Rounded Box · Tint=**흰색 `FFFFFF`** · Corner Radii (5,5,5,5) |
| **팀색(A=파랑)** | 위젯 `Fill Color and Opacity` | `FLinearColor(0.2, 0.45, 0.9, 1.0)` = Hex sRGB **`7CB3F4`** (HeroPawn.cpp TeamA와 동일) |
| **팀색(B=빨강)** | 위젯 `Fill Color and Opacity` | `FLinearColor(0.9, 0.25, 0.2, 1.0)` = Hex sRGB **`F4897C`** (HeroPawn.cpp TeamB와 동일) |
| **채움 방향** | 위젯 `Bar Fill Type` | A=Left to Right / B=**Right to Left**(양쪽이 중앙으로 감소 — 대전 UI 관례) |
| **Bar Fill Style** | 위젯 | **Scale**(단색 Rounded Box엔 Scale이 안정 · Mask 지양) |
| **Border Padding** | 위젯 | **(0, 0)** ⚠️ 얇은 바(H14)에서 기본값(6,7 등)이면 세로 7+7=14로 채움높이가 0이 돼 **색이 아예 안 참** |
| **Percent** | 위젯 `Percent` | 초기 1.0 — C++ `UpdateTeamAHP`/`UpdateTeamBHP`가 갱신 |

> **색 넣는 곳 = 위젯 `Fill Color and Opacity`** (Fill Image tint는 흰색 유지 — §19.2 HeroHealthBar와 동일 관례). MatchHUD는 C++가 이 필드를 안 건드리니 WBP 값이 그대로 최종색. **팔레트가 아니라 팀 구분색**(파랑/빨강)을 쓰는 이유: pawn 머리 위 바(HeroPawn.cpp)와 색을 맞춰 "내 팀=파랑 / 적=빨강"을 화면 전체에서 일관되게. `FLinearColor` 값을 정확히 맞추려면 컬러 피커의 **Hex sRGB 칸에 위 hex**를 넣으면 됨(피커가 자동으로 위 선형값으로 변환).
### 19.2 WBP_HeroHealthBar (머리 위)
```
Size Box (Root)  W 120 · H 40
└─ Vertical Box
    ├─ HBox_NameRow  Horizontal Box · HAlign Center · VAlign Center
    │   ├─ Img_ClassIcon  Image · 슬롯 VAlign Center·Pad R4 · **Brush Image Size (16,16)** · Tint 흰색 · 초기 Visibility=Collapsed
    │   │                  ↑ 표시 크기 16×16 = Brush Image Size로 확정(C++ SetBrushFromTexture는 bMatchSize=false라 크기 안 건드림) · 자산 로드되면 C++가 HitTestInvisible로 켬 · 자산 없으면 Collapsed 유지
    │   └─ Txt_Name       Common Text Block · CTS_BodySoft · 슬롯 VAlign Center · 색 자동(클래스색)
    └─ Sb_HP  Size Box · **Height Override 8** · 슬롯 Pad Top 2 · HAlign Fill   ← UProgressBar엔 높이 필드가 없어 Size Box로 높이 확정(가로는 VBox HAlign Fill로 120 꽉 참)
        └─ ProgressBar_HP  UProgressBar · Percent 1.0(초기) · Style은 아래 표 · Fill Color 흰색(C++가 팀색으로 덮음)
```

**ProgressBar_HP 상세** — 크기/배경/채움은 위젯 필드가 아니라 **Style(FProgressBarStyle)** + 감싼 Size Box에 있음:

| 항목 | 위치 | 값 |
|---|---|---|
| **높이 8** | 위젯 아님 → **Sb_HP `Height Override = 8`** | UProgressBar 자체엔 높이 없음. VBox 슬롯도 높이 필드 없음(Fill/Auto뿐) → Size Box로만 확정 |
| **가로폭** | VBox 슬롯 `HAlign = Fill` | 헤드바 W120에 꽉 |
| **배경(트랙)** | `Style > Background Image` | Draw As=Rounded Box · Tint=PanelSunken `ECE2CC` · Outline: Color BorderStrong `C9B88F`·Width 1 · Corner Radii (4,4,4,4) |
| **채움(Fill)** | `Style > Fill Image` | Draw As=Rounded Box · Tint=**흰색 `FFFFFF`** · Corner Radii (4,4,4,4) |
| **채움 색(팀색)** | 위젯 `Fill Color and Opacity` | 기본 흰색 — C++ `SetupVisual`이 `SetFillColorAndOpacity(TeamColor)`로 덮음 |
| **채움 방향** | 위젯 `Bar Fill Type` | Left to Right |
| **Bar Fill Style** | 위젯 | **Scale**(Mask 지양) |
| **Border Padding** | 위젯 | **(0, 0)** ⚠️ H8 바에서 세로 여백 있으면 채움높이 0 → 색 안 참 |
| **Percent** | 위젯 `Percent` | 초기 1.0 — C++ `UpdateHealth`가 매 프레임 갱신 |

> ⚠️ **Fill Image의 Tint는 반드시 흰색**이어야 합니다. C++가 `SetFillColorAndOpacity(팀색)`으로 Fill을 **곱셈** 틴트하기 때문 — Fill Image에 이미 색을 넣으면 팀색이 왜곡됩니다. 배경(Background Image)은 C++가 안 건드리니 트랙 색을 여기서 확정.
### 19.3 WBP_MatchEnd
```
Overlay (Root)
├─ Img_Dim   Image · Overlay 슬롯 HAlign/VAlign Fill · Color(0,0,0, A 0.55)
└─ Sb_Panel  Size Box · Overlay 슬롯 HAlign/VAlign Center · W 520 · Min Desired H 320
    └─ Bd_Panel  CommonBorder CBrS_Card · Pad 24
        └─ Vertical Box
            ├─ Txt_Result  Common Text Block · CTS_Display "승리!"/"패배" · HAlign Center
            ├─ Vertical Box · Pad Top 12   (보상)
            │   ├─ Txt_Gold      Common Text Block · CTS_Numeric · HAlign Center
            │   ├─ Txt_Essence   Common Text Block · CTS_Numeric · HAlign Center
            │   └─ Txt_RankPoint Common Text Block · CTS_Numeric · HAlign Center
            └─ Btn_Confirm  WBP_FMButton · CBS_Primary "로비로" · HAlign Center · Pad Top 16
```

---

## 착수 게이트

이 문서 승인 후 **Phase 0만** 먼저: 내가 (a) 로비 3위젯 C++ 마이그레이션 + 동적색 배선을 `ue-cpp-implementer`에 위임, 병행해 (b) §2 Style 에셋 값 표를 당신이 에디터에서 생성. 둘 착지 후 PIE 검증 → 통과 시 Phase 1 진행. **지금은 계획 검토 단계 — GO 전까지 구현 없음.**
