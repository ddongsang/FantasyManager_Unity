# UI 컬러 팔레트 — 구현 명세 (UDeveloperSettings)

> UI 스타일가이드(`docs/design/02-systems/ui-style-guide.md` §3)의 컬러 토큰을 UE 단일 출처로 심는 구현.
> 방식 = **B (UDeveloperSettings 팔레트)** — ADR 2026-07-27 "컬러 토큰 UE 반영 = DeveloperSettings". 재빌드 없이 Project Settings/ini에서 튜닝, C++·BP 공용.
> 작성: 2026-07-27. 구현 = `ue-cpp-implementer` 위임 대상.

## 0. 목적 / 범위
- **범위**: 중립·주색(Warm Beige) + 등급 + 재화 + 의미색 + 능력치(A/B/D)를 **한 곳**에서 관리하고 C++/WBP가 소비.
- **범위 밖**: **클래스 5색**은 이미 `HeroClassTable.csv`의 `ClassColor` 컬럼에 데이터로 존재 → 그대로 유지(§4). 팔레트에 중복하지 않는다.
- **범위 밖**: 버튼/텍스트 상태별(hover/press) 스타일 = 필요 시 CommonUI Style 에셋(별도, 색은 이 팔레트를 미러). 이번 spec 아님.

## 1. UUIColorSettings (UDeveloperSettings)
- 헤더 `Public/UI/UIColorSettings.h` / `Private/UI/UIColorSettings.cpp` (신규).
- `UCLASS(config=Game, defaultconfig, meta=(DisplayName="UI Colors"))` → **Project Settings > Game > UI Colors**.
- `virtual FName GetCategoryName() const override { return TEXT("Game"); }`
- 전 프로퍼티: `UPROPERTY(config, EditAnywhere, BlueprintReadOnly, Category="…")` `FLinearColor`.
- 기본값 = 생성자에서 `FLinearColor(FColor::FromHex(TEXT("RRGGBB")))` (sRGB→linear 변환). 아래 HEX는 sRGB(디자이너 색 그대로).

### 1.1 프로퍼티 (Category / 이름 / 기본 HEX)
```
[Neutral]      Bg            #F1E8D3
               Panel         #FFFDF8
               PanelAlt      #F4EDDD   // panel-2 (헤더 스트립/보조)
               PanelSunken   #ECE2CC   // panel-3 (트랙/음영)
               Border        #DCCDAC
               BorderStrong  #C9B88F
               Ink           #403626
               InkSoft       #7A6C53
               InkFaint      #A89A7C
[Accent]       Primary       #B0813F
               PrimaryInk    #FFF8EA
               Accent        #4E81C8
               Gold          #C39A44
[Rarity]       RarityN       #9AA0B0
               RarityR       #4F86C6
               RaritySR      #A968D8
               RaritySSR     #E3A63C
[Currency]     CurGold       #E0A92F
               CurGem        #3FABD0
               CurTicket     #D066A0
               CurEssence    #8A6FCE
[Semantic]     Win           #3E9E6E
               Lose          #C24B3E
[Stat]         StatHigh      #3E9E6E   // 강
               StatMid       #DCA43A   // 중
               StatLow       #7F8CA0   // 약
```

## 2. UUIColorLibrary (UBlueprintFunctionLibrary)
- 헤더 `Public/UI/UIColorLibrary.h` / cpp (신규).
- 각 색마다 `UFUNCTION(BlueprintPure, Category="UI|Color")` static getter — 예:
  ```cpp
  static const UUIColorSettings* Colors() { return GetDefault<UUIColorSettings>(); }
  UFUNCTION(BlueprintPure, Category="UI|Color") static FLinearColor Primary()  { return Colors()->Primary; }
  UFUNCTION(BlueprintPure, Category="UI|Color") static FLinearColor Ink()      { return Colors()->Ink; }
  // … 전 프로퍼티 대응 getter …
  ```
- **능력치 강/중/약**: getter 3개 — `StatHigh()` / `StatMid()` / `StatLow()` + 색 매핑 헬퍼 `UFUNCTION(BlueprintPure) static FLinearColor StatMaskColor(float Ratio01)` → 정규화 값(0..1)을 밴드로 색 선택(잠정 `<0.4` Low / `<0.7` Mid / else High). ⚠️ **Ratio(스탯 값 ÷ 범위) 계산은 호출자 몫** — 스탯별 min/max 범위는 이 spec 밖(§7 튜닝). 색 라이브러리는 "정규화 값 → 색"만.
- C++ 직접 접근도 동일: `GetDefault<UUIColorSettings>()->Primary`.

## 3. 사용 패턴 (WBP)
- 위젯 C++ 베이스의 **`NativePreConstruct()`** 에서 팔레트 적용 → **디자이너에서도 프리뷰** + 런타임 반영. ("UI 로직 C++, WBP는 layout" ADR 2026-07-03 일치.)
  ```cpp
  void UMyWidget::NativePreConstruct() {
      Super::NativePreConstruct();
      const UUIColorSettings* C = GetDefault<UUIColorSettings>();
      if (Border_Bg)  Border_Bg->SetBrushColor(C->Panel);
      if (Txt_Title)  Txt_Title->SetColorAndOpacity(C->Ink);
  }
  ```
- WBP 디자이너에서 개별 바인딩이 필요하면 `UUIColorLibrary::Primary()` 등 BlueprintPure를 Color 바인딩에 연결.
- 기존 위젯 마이그레이션은 **opportunistic**(파일 다음 수정 시), 강제 일괄 아님(CLAUDE.md 룰).

## 4. 클래스색 (별개 · 유지)
- `HeroClassTable.csv` `ClassColor`(FLinearColor 문자열) 유지 → `FHeroClassData.ClassColor`. 접근은 기존 `UGameDataSubsystem`/`GetClassDataForId` 경로 그대로.
- 팔레트(§1)엔 클래스색 **없음**. 필요 시 `UUIColorLibrary::ClassColor(FName ClassId)`가 GameData를 조회하는 편의 getter 추가 가능(선택).

## 5. 라이프사이클 / 접근
- `UDeveloperSettings`는 CDO 기반 — 런타임 내내 유효, `GetDefault<>()`로 어디서든. 인스턴스/서브시스템 불필요.
- config=Game → 값은 `Config/DefaultGame.ini` `[/Script/FantasyManager.UIColorSettings]` 섹션에 저장. **에디터에서 편집 시 ini 갱신, 재빌드 불요.**

## 6. Mental Simulation
"영웅 상세 능력치 바 색" → 위젯 PreConstruct에서 각 바 채움색 = `StatHigh()/StatMid()/StatLow()` 중 위젯이 고른 값(강/중/약 **판정은 위젯 몫**, 색은 팔레트에서). 디자이너에서 즉시 보임. 색 튜닝 → Project Settings에서 StatMid 조정 → ini 저장 → 다음 PIE/디자이너 리프레시에 반영, 재빌드 없음.

## 7. 결정 / 유예 (v2)
- **스탯 강/중/약 판정 = (b) 값 마스킹** (결정 2026-07-27) — 성장 등급 저장(a) 대신 **스탯 값을 범위로 정규화(0..1) → 밴드로 색 선택**(FM식 계산, 저장 안 함). 색 매핑 = `StatMaskColor(Ratio)`(§2). **잔여(튜닝, 이 spec 밖)**: 스탯별 min/max 범위 소스 + 밴드 임계값(잠정 0.4/0.7) — ConstantTable 후보, 실제 스탯 밸런스 확정 후.
- **다크 매치 HUD 팔레트 = 보류** (결정 2026-07-27) — **실제 매치 화면이 어두울지 미정**이라 지금 `[MatchHud]` 카테고리 안 만듦. 매치 뷰 톤 확정 시 재검토(그때 다크면 그룹 추가, 아니면 라이트 팔레트 공유).
- **CommonUI Style 에셋 연동 = (a) 수동 미러** (결정 2026-07-27) — 도입 시 스타일 에셋 색을 팔레트 hex에 **수동 일치**(코드 구동/에디터 유틸은 안 씀). v1은 평범한 UMG+코드 색이라 해당 없음, 버튼 상태 폴리시 필요 시점에.
- **디자인 토큰 export = v2 유예** (결정 2026-07-27) — 지금 codegen 안 함. v1은 hex를 스타일가이드/spec에 문서화하고 **수동 동기**. 색 튜닝 빈도↑·드리프트 비용↑ 시점에 도입 검토.

## 관련
- `docs/design/02-systems/ui-style-guide.md` §3 (토큰 원본) · §13 Open Q(이 spec으로 해소)
- `docs/decisions.md` ADR 2026-07-27 (방식 B 결정) · 2026-07-03 (UI 로직 C++)
- `Content/Data/HeroClassTable.csv` (ClassColor — 별개 유지)
