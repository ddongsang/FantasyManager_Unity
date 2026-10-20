# 매치 HUD 빌드 시트 — 플랫 스포티 (2026-10-19)

> uGUI 프리팹·씬 수정은 Editor 작업이라 사용자가 직접 한다(CLAUDE.md UI Conventions: build sheet).
> 대상: `Assets/_Project/Scenes/Match.unity`의 `Hud` 캔버스 + `Assets/_Project/Prefabs/HpBar.prefab`.
> 시각 기준: 스타일가이드 §3.1 잉크 띠 계열 · §4 글꼴 · 시안 아티팩트 `artifact/8XWC71n9o3MmiHQgCCiRox` L절.
> **C# 변경 없음.** `MatchHud`·`HpBarView`의 `[SerializeField]` 연결만 다시 확인한다(같은 GameObject를 옮기면 연결은 유지된다).

## 0. 준비: TextMeshPro 글꼴 에셋 2개

UI Toolkit용 Font Asset(이미 만든 `… SDF`)과 TMP용 글꼴 에셋은 **다른 타입**이다. TMP용을 따로 만든다.

| 원본 TTF (이미 `UI/Fonts/`에 있음) | 만들 에셋 이름 | 방법 |
|---|---|---|
| `BarlowCondensed-Bold.ttf` | `BarlowCondensed-Bold TMP SDF` | TTF 우클릭 → Create → TextMeshPro → Font Asset → SDF |
| `NotoSansKR-Black.ttf` | `NotoSansKR-Black TMP SDF` | 같은 방법 (Atlas Population Mode = Dynamic 유지 — 한글) |

## 1. `Hud` 캔버스 (Match.unity)

**Canvas Scaler**: UI Scale Mode `Constant Pixel Size` → **`Scale With Screen Size`**, Reference Resolution **1920 × 1080**, Match **0.5** (메뉴 UI의 PanelSettings와 같은 기준).

### 1.1 목표 계층 (★ = 코드가 참조하는 기존 노드 — 이름·컴포넌트 유지, 부모만 옮김)

```
Hud (Canvas)
├─ TopCluster                      (새 빈 RectTransform)
│  ├─ RoundPlate                   (새 Image)
│  │  ├─ Lbl_Round                 (새 TMP, 고정 글자 "ROUND")
│  │  └─ Txt_Round ★               (MatchHud._roundText — "2 / 3")
│  └─ TimerPlate                   (새 Image)
│     ├─ Txt_Timer ★               (MatchHud._timerText — "01:23")
│     └─ Txt_State ★               (MatchHud._stateText — "Battle" / "작전 시간")
├─ Btn_Speed ★                     (MatchHud._speedButton, Button → CycleSpeed)
│  ├─ Lbl_Speed                    (새 TMP, 고정 글자 "SPEED")
│  └─ Txt_Speed ★                  (MatchHud._speedButtonLabel — "2x")
├─ HpBars                          (변경 없음)
└─ ZoneIndicator                   (변경 없음)
```

### 1.2 노드별 값

| 노드 | RectTransform | 컴포넌트 값 |
|---|---|---|
| **TopCluster** | Anchor top-center (0.5, 1) · Pivot (0.5, 1) · Pos **(0, 0)** · Size **460 × 84** (2026-10-20 정정: 작전 시간에 편성 화면 위 띠(높이 84)와 겹쳐 아래로 삐져나오던 것 → 띠 안에 딱 맞춤) | 없음 (그룹용) |
| **RoundPlate** | Anchor middle-left (0, 0.5) · Pivot (0, 0.5) · Pos (0, 0) · Size 210 × 64 | Image: Sprite 없음(None) · Color `#231C13` · Raycast Target 끔 |
| Lbl_Round | Anchor stretch · Left 20 · Right 0 · Top 0 · Bottom 0 | TMP: Font `BarlowCondensed-Bold TMP SDF` · Size 22 · Color `#C9B88F` · Character Spacing 14 · Align Left + Middle · Raycast 끔 |
| Txt_Round ★ | Anchor stretch · Left 0 · Right 20 · Top 0 · Bottom 0 | TMP: Font `BarlowCondensed-Bold TMP SDF` · Size 34 · Color `#FFFDF8` · Align Right + Middle |
| **TimerPlate** | Anchor middle-right (1, 0.5) · Pivot (1, 0.5) · Pos (0, 0) · Size 240 × **84** | Image: Color `#FFFDF8` · Raycast 끔. **Outline**(선택): 아래쪽 금색 선 대신 자식 Image `TimerRule` (Anchor bottom-stretch, Height 6, Color `#C39A44`) |
| Txt_Timer ★ | Anchor stretch · Left 0 · Right 0 · Top **2** · Bottom **24** | TMP: Font `BarlowCondensed-Bold TMP SDF` · Size 56 · Color `#231C13` · Align Center + Middle |
| Txt_State ★ | Anchor bottom-stretch · Left 0 · Right 0 · Pos Y 6 · Height 24 | TMP: Font `NotoSansKR-Black TMP SDF` · Size 15 · Color `#7A6C53` · Align Center + Middle |
| **Btn_Speed** ★ | Anchor top-right (1, 1) · Pivot (1, 1) · Pos (−40, **−10**) (띠 안에 맞춤, 2026-10-20) · Size 200 × 64 | Image: Color `#C39A44` · Button Transition = Color Tint: Normal `#FFFFFF`, Highlighted `#F2E1B8`, Pressed `#E3CB8E`, Selected `#FFFFFF`, Disabled `#FFFFFF`(잠금은 코드의 CanvasGroup 알파가 처리) |
| Lbl_Speed | Anchor stretch · Left 22 · Right 0 · Top 0 · Bottom 0 | TMP: Font `BarlowCondensed-Bold TMP SDF` · Size 18 · Color `#231C13` · Character Spacing 20 · Align Left + Middle · Raycast 끔 |
| Txt_Speed ★ | Anchor stretch · Left 0 · Right 22 · Top 0 · Bottom 0 | TMP: Font `BarlowCondensed-Bold TMP SDF` · Size 36 · Style **Italic** · Color `#231C13` · Align Right + Middle · Raycast 끔 |

- 시안의 **사선(평행사변형)** 은 uGUI Image에 SVG를 바로 못 쓰므로(내장 SVG 모듈은 UI Toolkit·Texture2D 전용, uGUI Sprite는 별도 Vector Graphics 패키지 필요) 이번에는 **직사각형**으로 둔다. 사선이 필요하면 v2 백로그(스타일가이드 §13 ⏸).
- 작업 후 `MatchHud` 인스펙터에서 `_roundText`·`_timerText`·`_stateText`·`_speedButtonLabel`·`_speedButton` 연결이 그대로인지 확인.

## 2. `HpBar.prefab` (월드 공간 체력바)

목표: **잉크 트랙 + 왼쪽 클래스색 칸 + 팀색 채움**(아군 파랑 / 적 빨강). 코드(`HpBarView.SetTeamColor`)는 `_teamTint` Image의 색을 바꾸므로, **`_teamTint`를 Fill에 연결**하면 C# 변경 없이 채움이 팀색이 된다.

### 2.1 목표 계층

```
HpBar (HpBarView)
├─ Track          (기존 TeamTint — 이름 변경 권장)
├─ Fill ★         (HpBarView._fill + _teamTint)
└─ ClassTint ★    (HpBarView._classTint)
```

### 2.2 노드별 값

| 노드 | RectTransform | 컴포넌트 값 |
|---|---|---|
| **HpBar** (root) | Size 100 × 12 → **120 × 18** (Scale은 그대로) | HpBarView: `_fill` = Fill · **`_teamTint` = Fill**(기존 TeamTint에서 변경) · `_classTint` = ClassTint |
| **Track** (구 TeamTint) | Anchor stretch · 모든 Offset 0 | Image: Color **`#231C13`** (이제 코드가 바꾸지 않음) |
| **Fill** ★ | Anchor stretch · Left **16** · Right **2** · Top **2** · Bottom **2** | Image: Type Filled · Fill Method Horizontal · Origin Left · Color **`#FFFFFF`** (런타임에 팀색으로 칠해짐) |
| **ClassTint** ★ | Anchor left-stretch: Min (0, 0) · Max (0, 1) · Pivot (0, 0.5) · Pos X **2** · Width **12** · Top **2** · Bottom **2** | Image: Color 아무거나(런타임에 클래스색) |

- 팀색 값은 `MatchLauncher`의 상수(파랑 0.25/0.55/1, 빨강 1/0.3/0.3)를 그대로 쓴다. 팔레트(`accent #4E81C8` / `lose #C24B3E`)로 맞추려면 상수 2줄 변경 — 원하면 별도 요청.

## 3. 확인 (Play Mode)
1. 매치 시작 → 위 가운데 라운드 판 + 흰 타이머 판, 오른쪽 위 금색 SPEED 버튼.
2. 속도 버튼: 1x → 2x → 4x 순환, 작전 시간(TacticEdit)에는 흐려지고 눌리지 않음.
3. 작전 시간에 타이머 판이 남은 시간 + "작전 시간"을 보여 줌.
4. 체력바: 아군 파랑 / 적 빨강 채움, 왼쪽 칸 클래스색, 피해를 받으면 줄어듦.
5. Formation·MatchEnd 상태에서는 HUD가 숨겨짐(기존 동작).
