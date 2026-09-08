# 클래스 아이콘 — 에셋화 가이드

> 5클래스 전용 아이콘(판타지 무기 톤). 벡터 소스(SVG) → PNG 래스터 → UE Texture2D 임포트 → csv 배선 완료.
> 방향/근거: `docs/design/02-systems/ui-style-guide.md` §12 · 시안 아티팩트 `code/artifact/c9385f85`.

## 1. 벡터 소스 (이 폴더)
| 클래스 | 파일 | 상징 |
|--------|------|------|
| Warrior | `class-warrior.svg` | 대검(광폭 블레이드 + 십자 가드 + 적 보석 폼멜) |
| Rogue | `class-rogue.svg` | 곡검(기울임) + 자수정 폼멜 |
| Archer | `class-archer.svg` | 전투 활(칼날 림 팁) + 미늘촉 + 녹색 글로우 |
| Mage | `class-mage.svg` | 전투 지팡이(각진 크리스탈 + 번개 + 하단 스파이크) |
| Healer | `class-healer.svg` | 성배(빛나는 성수 + 금 십자) |

- viewBox `0 0 48 48`, 배경 투명. 소스가 진리(수정은 SVG에서 → 재래스터).

## 2. PNG 래스터화 (사용자 작업 — 이 환경엔 변환 도구 없음)
각 SVG를 **투명 배경 PNG**로, 4해상도 뽑기: **512 / 256 / 128 / 64 px** (정사각).

권장 방법 중 택1:
- **Inkscape**: `inkscape class-warrior.svg -w 512 -h 512 -o class-warrior_512.png` (48→512 등 사이즈별)
- **온라인**: svg→png 변환 사이트에 업로드(배경 transparent)
- **Figma/Photoshop/GIMP**: SVG 열고 512px export
- **CLI(node)**: `npx svgexport class-warrior.svg class-warrior.png 512:512` (패키지 다운로드 동의 필요)

> v1은 **512px 단일**만 있어도 됨(UE가 UI 표시 시 다운스케일). 멀티해상도는 선명도 최적화용.

## 3. UE Texture2D 임포트 (사용자 작업)
1. Content Browser에서 폴더 생성: **`/Game/UI/Sprites/ClassIcons/`**
2. PNG 5개 드래그 임포트. **에셋 이름을 정확히**:
   - `class-warrior` / `class-rogue` / `class-archer` / `class-mage` / `class-healer`
3. 각 텍스처 설정(UI용):
   - **Texture Group = UI**
   - **Compression Settings = UserInterface2D (RGBA)**
   - **sRGB = ✓**, **Mip Gen Settings = NoMipmaps**
4. 저장.

> ⚠️ **경로/이름이 csv와 정확히 일치해야 함** (§4). 이름 다르면 아이콘 안 뜸.

## 4. csv 배선 (✅ 완료)
`Content/Data/HeroClassTable.csv`의 `ClassIcon` 컬럼을 아래로 교체 완료:
```
Warrior → /Game/UI/Sprites/ClassIcons/class-warrior.class-warrior
Rogue   → /Game/UI/Sprites/ClassIcons/class-rogue.class-rogue
Archer  → /Game/UI/Sprites/ClassIcons/class-archer.class-archer
Mage    → /Game/UI/Sprites/ClassIcons/class-mage.class-mage
Healer  → /Game/UI/Sprites/ClassIcons/class-healer.class-healer
```
(이전 placeholder = sword/key/star/papyrus/heart-icon)

## 5. 검증
- 임포트 후 PIE → head HP 바·수집 카드 코너에 새 아이콘 표시 확인.
- 안 뜨면: (a) 에셋 이름/경로 오타 (b) 텍스처 임포트 실패 (c) csv 리임포트 필요.

## 참고 — 톤/변형
- 큰 슬롯에 리치하게 보이도록 디자인. **초소형 코너(≈22px)** 에서 뭉개지면, 시안의 **플랫 클래스색 변형**을 별도 텍스처로 뽑아 소형 슬롯 전용으로 쓸 수 있음(그 경우 코드가 아이콘 2종을 상황별로 선택하도록 확장 필요 — v2 후보).
