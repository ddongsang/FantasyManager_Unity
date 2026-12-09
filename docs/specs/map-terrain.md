# 맵 지형 · 경로 찾기 · 경유 지점 · 적 프리셋 확장 — 구현 명세 [Unity, v2]

> design: `docs/design/02-systems/map-terrain.md` (확정 2026-11-27).
> 상태: **확정 — M1·M2·M3·M4 완료(M3 = §16), M5 착수 결정 N1~N8 반영** (2026-12-01). QA~QE + M1 리뷰 S1~S6 + M2 착수 G1~G6 + M4 H1~H3·J1~J4·K1~K6·L1·L2·M1~M3b + M5 N1~N8 + M6 착수 대조 D1~D6·M6a 공백 G1~G7·A(2026-12-07) 결정 반영. 막는 항목 없음(§13).
> UE 대응 spec 없음(UE 시절 맵·이동 지정 결정 없음) → "Design cross-check" 대조표 해당 없음.

## §0 범위

### §0.1 포함 (M1~M6)
| 단계 | 내용 |
|---|---|
| **M1 sim 코어** | 맵 POCO `SimMap`, 장애물 모양(볼록 다각형·원), 격자 생성, A\*, 경로 다듬기, 경로 따라가기, 장애물 밀어내기. 맵 없음/장애물 0 = v1과 비트 동일 |
| **M2 저작 도구** | `MapAuthoring`·`MapObstacle` 컴포넌트, 프리팹 저장 때 `MapTable.json` 자동 생성, Scene 뷰 격자 표시, 맵 검사(§8.1), 검증 결과 파일·커밋 훅·빌드 직전 검사(§5.5), 회색 상자 맵 2개 |
| **M3 측정** | 회색 상자 맵 2개 × 기존 기준 측정(진영 공정성·라운드 길이). 배치 확정 |
| **M4 경유 지점** | sim 경로 상태·규칙, `LineupEntryData` 경유 지점 필드, DeckEdit·Setup·TacticEdit 편집(①·② 드래그), 경로 선(편집·전투). 맵은 받을 자리만(§4.5, ✅H1) — Play Mode는 열린 맵 |
| **M5 꾸미기** | **M5a** 맵 고르기·로드·실패 처리·막힌 칸 배치·조명 적용(§6) → **M5b** KayKit 반입(Forest·Hexagon), 장애물 프리팹 코드 생성·회색 상자 교체, 맵 2개 손 꾸미기, 가림 반투명(디더), 로비 배경(§9). 분할 = §9.6 |
| **M6 적 프리셋 확장** | 적 덱 스냅샷 표 `EnemyDeckTable.json`(✅QC — `EnemyPresetTable.csv` 대체·폐지), 적 팀을 플레이어 팀과 같은 길로 조립, 덱 → 스냅샷 내보내기(에디터 전용), 기존 프리셋 2개 옮기기, 성격별 초안 10개 안팎, 맵 2개 측정 |

### §0.2 범위 밖
높이·경사, 시야·사격 차단, 동적 장애물, 영웅끼리 충돌, 맵 3개 이상, 전투 중 이동 명령(design §12). NavMesh(`com.unity.ai.navigation`)는 쓰지 않는다(design D1).

## §1 아키텍처 · 파일

| asmdef | 새 파일 / 바뀌는 파일 | 내용 |
|---|---|---|
| **Data** | `MapTableData.cs`(신규) | `MapData`(행, `IStringKeyedRow` = `MapId`) · `MapObstacleData` · `MapTable`(rows). `LineupEntryData.Waypoints`(신규 필드) · `WaypointData` |
| **Data** | `EnemyDeckTableData.cs`(신규, M6) · `CombatTableData.cs` | `EnemyDeckData`(행, `IIntKeyedRow` = `Id`) · `EnemyDeckTable`(rows). **`EnemyPresetData` 삭제**(§10) |
| **Core** | `BundledJsonProvider` | `MapTable`·`EnemyDeckTable` 등록(다른 테이블과 같은 경로 `StreamingAssets/GameData/`), `EnemyPresetTable` 등록 삭제. 적 덱 표 상태 `IEnemyDeckTableStatus`(없음·읽기 실패·`Id` 중복, `IMapTableStatus`와 같은 방식, ✅M6-G) |
| **Combat** | `Map/`(신규 폴더): `SimMap` · `MapShape` · `NavGrid` · `GridPathfinder` · `PathSmoother` · `PathFollower` · `ObstaclePush` · `MapFactory`(DTO → `SimMap`) | 순수 C#, `UnityEngine` 참조 없음 |
| **Combat** | `CombatSimulation`(전체 ctor에 `SimMap map = null` 추가) · `HeroAi`(목표점 이동 → `PathFollower`) · `HeroCombatant`(경로 상태) · `CombatTuning`(새 키) | §3·§4 |
| **Match** | `MatchAssembler` | 맵 고르기(`PickMap`), 장애물 안 좌표 옮기기, 적 팀 = 스냅샷을 플레이어 팀과 같은 길로 조립 + X 반전(§10.2) |
| **Match** | `Map/`(신규): `MapLoader`(Addressable 프리팹 로드·조명 적용) · `MapLighting`(프리팹 root 컴포넌트) · `OcclusionFader` · `FadeOnOcclude`(M5b) · `WaypointMarkerView` · `RouteLineView` · `MapAuthoring` · `MapObstacle` | 뷰·씬. `MapAuthoring`/`MapObstacle`은 런타임 asmdef에 두되 데이터만 가짐(에디터 내보내기가 읽음) |
| **Match** | `MatchLauncher` · `MatchController` · `FormationField` · `FormationStage` · `PawnRoster` | 맵 로드 순서·실패 처리(§6.2), 경유 지점 → 라운드 적용(§4.4), 배치 막힌 칸 처리, 적 미리보기 = `EnemyDeckData`(§10.2) |
| **UI** | `FormationScreen` · `ConfirmPopup` | 경로 편집(§7) · 버튼 하나 모드(`cancelLabel == null` → 취소 버튼 숨김, §6.2) |
| **Editor** | `Map/ObstaclePrefabBuilder`(M5b, §9.1) · `Map/MapExporter`(프리팹 저장 훅 + 메뉴) · `Map/MapGridGizmo` · `Map/MapValidator` · `Map/GeneratedDataCheck`(검증 결과 파일 + 빌드 직전 검사) · `Map/EnemyDeckExporter`(변환·저장) · `Map/EnemyDeckExportWindow`(에디터 창, ✅M6-D2) · `CsvToJsonImporter`(`EnemyPresetTable` 변환 삭제) · `DataValidator`(`EnemyPreset` 규칙 → §8.2) | §5·§8·§10 |
| **Hook** | `.claude/hooks/require-map-validation.ps1`(신규) + `.claude/settings.local.json` 등록(기존 데이터 검증 훅과 같은 파일, ✅G2) | §5.5 |
| **Tests** | `Map*Tests`(§11) | EditMode |

- 레이어링: Data ← Core ← Combat/Meta ← Match/UI ← App, Editor는 위 전부 참조. **새 asmdef 없음.** M6b에 Editor asmdef에 `FantasyManager.Meta` 참조 추가(✅M6-G 보충, `DeckLeaderRules`). M2 착수 때 확인 결과 `FantasyManager.Editor`에 Match·Addressables 참조가 없어 **`FantasyManager.Match`·`Unity.Addressables`·`Unity.Addressables.Editor` 3개를 추가**한다(✅G1, 2026-11-30 사용자 승인) — `MapAuthoring`/`MapObstacle` 읽기, Addressable 등록·주소 검사, `BuildAddressablesWithPlayerBuild` 확인용.
- 어셈블리 경계: `FormationScreen`(UI)이 경로 미리보기를 위해 `GridPathfinder`·`PathSmoother`(Combat)를 직접 부른다 — M4 착수 때 확인 결과 UI asmdef가 이미 `FantasyManager.Combat`을 참조한다(2026-11-30). `IRoutePreview` 인터페이스는 만들지 않는다.

## §2 데이터

### §2.1 `MapTable.json` (에디터가 생성, 사람이 쓰지 않음)
```
MapTable { rows: [ MapData ] }
MapData {
  MapId: string            // "Forest", "Fortress" — MapAuthoring.MapId
  DisplayName: string      // "숲속 공터"
  PrefabAddress: string    // Addressables 주소 "Maps/Forest"
  Obstacles: [ MapObstacleData ]
}
MapObstacleData {
  Shape: string            // "Polygon" | "Circle"
  Points: [ float ]        // Polygon: x0,y0,x1,y1,... (sim 좌표, 볼록, 반시계, 3~8점) / Circle: 빈 목록
  CX, CY, Radius: float    // Circle만
}
```
- 회전 사각형은 내보낼 때 **꼭짓점 4개 다각형**으로 바꾼다 → sim은 삼각함수를 쓰지 않는다(§3.6 결정성).
- 경기장 크기는 맵에 넣지 않는다(지금처럼 `Combat_Arena_HalfX/HalfY` 하나, design §3.1).
- 이 테이블은 CSV가 없다(CSV → JSON 파이프라인의 예외, ADR 2026-11-27). `ConvertAll`은 이 파일을 건드리지 않는다(쓰지도 지우지도 않음).

### §2.2 ConstantTable 새 키
| 키 | 값 | 뜻 |
|---|---|---|
| `Combat_Nav_CellSize` | 50 `TODO` 잠정 | 격자 칸 크기(sim 단위). 44×28칸 |
| `Combat_Hero_Radius` | 40 `TODO` 잠정 | 영웅 반지름(공통, ✅design Q10). 장애물 부풀리기·밀어내기 |
| `Combat_Route_ArriveRadius` | 10 `TODO` 잠정 | 경유 지점 도착 판정 거리 |
- 칸 크기가 0 이하·영웅 반지름이 음수·**도착 반경이 0 이하 또는 NaN**이면 기본값으로(`ArenaHalfX`와 같은 방어, combat-baseline §4, 도착 반경 ✅J2). 검증기 범위 규칙 추가(§8).
- **칸 크기 ≤ 영웅 반지름 × 4/3**(지금 50 ≤ 53.3)이어야 한다(✅S1). 직선 검사가 출발·도착 칸을 빼므로(§3.5), 이 조건이 깨지면 얇은 벽(부풀린 두께 2R)을 칸 하나로만 덮게 되어 검사가 벽을 놓치고 벽을 뚫을 수 있다. 데이터 검증기 Error(§8.1). 반지름 0은 이 규칙으로 항상 Error(부풀리지 않으면 몸이 바위에 박힘).
  - **보장 범위 = 한쪽 끝만 벽에 붙은 선분.** 얇은 벽 양쪽에 출발점과 도착점이 둘 다 붙어 있으면(거리 ≈ 2R + 벽 두께) 뺀 두 칸이 이웃해 벽을 놓칠 수 있다 — **알려진 한계**(✅S1 보충). 그 거리는 모든 공격 사거리 안이라 실제로는 벽 너머로 공격하고 끝난다. 최악은 근접 Advance가 벽에 대고 떠는 것.
- **경기장 폭·높이(2·HalfX, 2·HalfY)는 칸 크기의 배수**여야 한다(지금 2200·1400 / 50). 아니면 격자가 좌우 비대칭. 데이터 검증기 Error(§8.1, ✅S2 보충).

### §2.3 경유 지점 저장
```
WaypointData { X: float, Y: float }      // sim 좌표
LineupEntryData.Waypoints: List<WaypointData>  // 0~2개, 순서 = ①, ②
```
- **세이브 schema는 2 그대로**(필드 추가만 — 옛 세이브는 `Waypoints`가 빈 목록 또는 null로 읽힘, 초기화 없음. 읽는 쪽은 null을 빈 목록으로 본다). design §5.4 정정 완료(✅QE).
- 3개 이상이면 앞 2개만 쓰고 Warn. NaN·무한대 좌표는 그 점을 버리고 Warn.

### §2.4 `EnemyDeckTable.json` (M6, 에디터가 생성, ✅QC)
```
EnemyDeckTable { rows: [ EnemyDeckData ] }
EnemyDeckData {
  Id: int                  // 1부터, 고르기 정렬 키
  Name: string             // 성격 이름 "좌측 우회" (디버그·로그용, 화면에 안 나옴)
  Heroes: [ HeroInfo ]     // 1~5명, 세이브와 같은 형식 그대로(유전 발현·풀·리더 자질·이름·레벨)
  Deck: DeckPresetData     // 라인업(HeroId → Heroes, 배치·역할 3축·작전 8행·경유 지점) + MoveTactic·OpTactic·LeaderHeroId
}
```
- **좌표는 플레이어 쪽(왼쪽) 그대로 저장**한다(덱을 만든 사람이 본 그대로). 적으로 쓸 때 조립 단계에서 X를 뒤집는다(§10.2) — v2 방어 덱도 같은 규칙.
- 영웅 `HeroId`는 내보낼 때 `E{Id}_{k}`(k = 라인업 순번)로 바꾸고 `LeaderHeroId`도 같이 바꾼다 — 플레이어가 자기 덱을 내보내면 같은 매치에 같은 `HeroId`가 두 번 나오므로. 지금 적 전투원 Id 형식(`E{preset}_{slot}`)과 같다.
- 싸움에 쓰이지 않는 개인 필드는 내보낼 때 지운다: `OwnerPlayerId = "enemy"`, `BreedCooldownEndsAtTicks`·`AcquiredAtTicks`·`Badges`·`Experience` = 0, `Equipment` 빈 목록(v1에서 슬롯 구조만 — 장비가 싸움에 쓰이게 되면 그때 남긴다, §15).
- 이 표도 CSV가 없다(`MapTable`과 같은 예외). Claude가 초안을 직접 쓸 수 있지만 §5.5 검증을 통과해야 커밋된다.
- **형식은 플레이어 쪽 그대로**(✅M6-A): 싸움에 안 쓰는 칸(`DeckPresetData.InUse`, 위 개인 필드)도 형식에 남는다 — 개인 필드는 비우고, `InUse`는 내보내기가 `true`로 쓰며 적 덱에서는 아무도 읽지 않는다(검사하지 않음). 적 전용 형식(필요한 칸만)은 형식 둘·변환 코드·"플레이어에 새 싸움 칸이 생겼는데 적 형식에서 빠짐" 위험 때문에 기각. v1 크기 영향은 덱 수십 개 × 수백 바이트로 무시. v2 방어 덱의 저장·전송 크기는 §15.
- **데이터는 검사로 미리 막는다**(✅M6-G): 올바르지 않은 적 덱은 저장(내보내기 창)·커밋(훅)·빌드(빌드 직전 검사)·EditMode(`EnemyDeckTable_Valid`)에서 §8.2로 막는다. 게임은 검사된 데이터를 믿고, 그래도 망가진 데이터를 만나면 고쳐서 진행하지 않고 매치를 시작하지 않는다(§10.2).

## §3 sim — 맵 · 격자 · 경로 (M1)

### §3.1 `SimMap` 수명
```
매치 시작(MatchAssembler.Build) → MapFactory.Create(MapData, tuning) → SimMap(불변)
   → MatchSetup.Map 에 담김 → 라운드마다 new CombatSimulation(..., map) 에 같은 인스턴스 전달
매치 끝 → MatchSetup과 함께 버려짐
```
- `SimMap`은 불변(장애물·격자가 매치 중 안 바뀜) → 라운드 사이 공유해도 결정성 문제 없음.
- `map == null` 또는 장애물 0개 = **열린 맵**: 경로 코드 전체를 건너뛴다 → v1과 비트 동일(§11 골든 테스트).
- `CombatSimulation` ctor는 `SimMap` 격자 범위(HalfX·HalfY)가 sim 튜닝의 경기장 범위와 같은지 확인한다. 다르면 `ArgumentException`(코드 실수 — 같은 튜닝으로 만들지 않은 맵).
- **잘못된 장애물**(볼록 아님·점 수 범위 밖·NaN/무한 좌표·반지름 ≤ 0 — `MapShape.TryCreate*`가 거절)(✅S5):
  - M1: 그 모양만 빼고 `Log.Warn`(맵 로드 흐름이 아직 없음).
  - **M5부터**: 하나라도 있으면 `MapFactory`가 실패를 돌려주고 **맵 로드 실패**로 처리(§6.2 팝업 → 로비). 빼고 진행하면 화면엔 바위가 있는데 sim엔 없어 영웅이 통과하고 서버 재시뮬과 어긋난다(QD와 같은 이유).
  - M2 `MapValidator`는 같은 `MapShape.TryCreate*`를 써서 "내보낼 땐 통과, 실행 땐 거절"이 없게 한다.

### §3.2 모양과 부풀리기
- 모양: 볼록 다각형(3~8점) · 원. 판정은 모두 **"부풀린 모양"**(원래 모양 + 영웅 반지름 `R`) 기준.
  - 원: `dist² ≤ (r + R)²`.
  - 다각형: 점이 다각형 안 **또는** 어느 변까지의 거리² ≤ `R²`.
- 곱셈·덧셈·나눗셈·비교만 쓴다(§3.6).

### §3.3 격자 `NavGrid`
- 범위 = 경기장(−HalfX..+HalfX, −HalfY..+HalfY). 칸 수 = `ceil(2·Half / CellSize)`. 칸 (i, j) 중심 = (−HalfX + (i+0.5)·Cell, −HalfY + (j+0.5)·Cell).
- 칸 중심이 어느 부풀린 모양 안이면 **막힌 칸**. 매치 시작에 한 번 계산(`bool[]`).
- `CellOf(p, team)` = 내림 나눗셈 후 범위로 clamp. 칸 경계에 정확히 걸린 점은 팀 0 = 오른쪽·위 칸, **팀 1 = X만 거울 내림(왼쪽 칸)**, Y는 두 팀 모두 위 칸(✅S2 보충 — x=0 중앙선 같은 경계 점에서도 거울 유지). 팀이 없는 호출은 팀 0.
- **진영 거울 순서**(✅S2): 동률을 고정 순서로 깰 때 팀 0(왼쪽)은 동·서·북·남·북동·북서·남동·남서, 팀 1(오른쪽)은 동서를 뒤집은 서·동·북·남·북서·북동·남서·남동. 대칭 맵에서 두 팀이 서로 거울처럼 같은 선택을 하게 한다. 팀이 없는 호출(맵 검사 등)은 팀 0 순서.
- `NearestFree(p, team)` / `SnapToFree(p, team)`: p의 칸이 막혔으면 BFS로 **가장 얕은 깊이의 빈 칸들**을 모은 뒤, 그중 **칸 중심이 원래 점 p에 가장 가까운 칸**(거리² 비교)을 고른다. 거리²까지 같으면 위 진영 거울 순서(BFS 방문 순서)에서 먼저인 칸. 빈 칸이 하나도 없으면 원래 칸(맵 검사가 막음, §8).

### §3.4 A\* `GridPathfinder`
- 8방향, 비용 직선 10 · 대각 14(정수). 휴리스틱 = 옥타일(정수). 대각선은 양옆 두 칸이 모두 열렸을 때만(모서리 긁기 금지).
- 동률: f 작은 순 → h 작은 순 → 칸 번호 작은 순. 칸 번호는 **팀 0 = j·W + i, 팀 1 = j·W + (W−1−i)**(좌우 뒤집은 번호, ✅S2). 이웃 순서도 진영 거울 순서(§3.3). → 같은 입력이면 항상 같은 경로, 대칭 맵의 거울 입력이면 거울 경로.
- 시작·목표 칸이 막혔으면 `NearestFree(점, team)`로 바꿔서 찾는다.
- 길이 없으면(분리된 영역) **실패** → 호출자는 직선 이동 + 밀어내기(§3.7)로 대체. 맵 검사가 분리를 막으므로 정상 데이터에서는 일어나지 않는다.
- 할당: 열린 목록·닫힌 표시·부모 배열은 `NavGrid`당 한 번 만들어 재사용(틱 중 할당 0).

### §3.5 경로 다듬기 · 따라가기
- **목표점 경기장 안으로**(✅S4, 장애물 맵만): `PathFollower.Step` 진입 때 목표점을 먼저 `ClampToArena`와 같은 범위로 끌어온 뒤, 그 점으로 검사하고 그 점을 향해 걷는다(측면 지점이 경기장 밖에 찍혀도 검사한 선 = 걷는 선). 열린 맵은 이 단계도 건너뛰어 v1 그대로(경계에 눌리며 미끄러짐).
- **직선 먼저**: 현재 위치 → 목표점 선분이 막힌 칸을 지나지 않으면(격자 선분 검사, 칸 단위 슈퍼커버) **A\* 없이 직선** `MoveTowards`. → 장애물이 없는 곳에서는 v1과 같은 움직임.
  - 선분 검사는 **출발 칸과 도착 칸을 빼고** 본다(✅S1): 바위에 밀려 붙어 선 영웅은 칸 중심이 바위 쪽이라 자기 칸이 막힌 칸인 경우가 많고, 그걸 세면 바위에서 멀어지는 이동까지 막혀 쓸데없는 A\*를 탄다. 벽을 놓치지 않는 조건 = 칸 크기 ≤ R × 4/3(§2.2).
- 막히면 A\* → 칸 중심 목록 → **줄 당기기**(앞에서부터 직선으로 보이는 가장 먼 점만 남김, 같은 격자 선분 검사) → 코너 목록. 마지막 점 = 실제 목표점(칸 중심이 아님).
- `PathFollower`(영웅마다 하나): 코너 목록·현재 인덱스·캐시한 목표 칸.
  - **다시 찾는 때**: ① 목표 칸이 캐시와 다를 때 ② 이번 라운드 첫 이동 ③ 경로가 아닌 이동(뒷걸음·후퇴·밀어내기로 칸이 바뀜)이 있었을 때(`Dirty`). ④ 직선으로 걸은 틱이 있었을 때(그 틱에 저장된 코너 목록을 버림 — 옛 코너는 이미 영웅 위치에서 시작하지 않음. 다음에 직선이 막히면 새로 찾는다, ✅재리뷰).
  - 이동: 남은 step으로 현재 코너를 향해 `MoveTowards`, 코너에 닿으면 남은 거리를 다음 코너로 이어서 쓴다(한 틱에 여러 코너 가능, 최대 코너 수만큼).
- 틱당 A\* 횟수 상한 없음(영웅 10명 × 1,232칸 — 측정에서 문제되면 ⏸Q9).

### §3.6 결정성
- 격자·A\*·줄 당기기 = 정수 또는 곱셈·덧셈·나눗셈·비교만. **`Math.Sin/Cos/Atan2` 금지**(플랫폼마다 결과가 다를 수 있음). `Math.Sqrt`는 IEEE 정확 반올림이라 이동 최종 계산에만 허용(지금 규칙 그대로, `SimVec2` 주석).
- 난수 없음(`CombatRng` 소비 0) → 맵이 있어도 RNG 흐름은 그대로.
- float 계산 고정(`(float)` 캐스트) 하드닝은 기존 ⏸ "sim float 계산 미고정"과 함께(v2 서버 재시뮬).

### §3.7 장애물 밀어내기 `ObstaclePush`
- 지금 `ClampToArena`를 부르는 **모든 자리**(일반 이동 뒤, 표적 없음 분기, 후퇴 `RetreatTurn`)에서 `ClampToArena` **다음에** `PushOutOfObstacles(c)` 실행. 살아 있는 모든 영웅, 매 틱, 움직였든 안 움직였든.
- 부풀린 모양 안이면 가장 가까운 바깥 점으로 옮긴다(원: 중심에서 방사 방향 / 다각형: 가장 가까운 변의 바깥 법선 방향으로 `R`만큼). 여러 모양이 겹치면 순서대로 1회씩(최대 2바퀴), 그 뒤 다시 경계 clamp. **순서**: 팀 0 = 목록 순서, 팀 1 = 팀 0 순서의 각 모양을 그 **거울 짝**으로 바꾼 순서(X=0에 걸친 모양은 자기 자신이 짝, ✅재리뷰). `SimMap`이 만들 때 짝을 찾아 둔다(§8.1 대칭 검사와 같은 짝 찾기·오차 ≤ 1). 짝이 없는 모양은 자기 자신(대칭 검사가 실제 맵에서는 막음).
  - 원 중심에 정확히 있으면(방향 없음) **+Y**로 민다(✅S6). +Y는 X 거울에 변하지 않아 대칭이 유지된다.
  - 다각형 안에서 두 변까지 거리가 같으면(✅S3): ① 바깥 법선의 |Y|가 큰 변(위·아래 면) 먼저 → ② 그래도 같으면 법선이 **그 영웅의 진영 쪽**을 향하는 변(팀 0 = −X, 팀 1 = +X). → ③ 그래도 같으면(같은 nx·반대 ny — 예: 정사각 바위 정확히 한가운데) **+Y 법선**(✅S3 보충, S6과 같은 방향). 변 번호는 쓰지 않는다(번호 순서는 거울 대칭이 아님).
- 칸이 바뀌면 `PathFollower.Dirty = true`.
- 투사체는 밀지 않는다(장애물을 넘어감, design D5).

### §3.8 기존 이동 → 경로 (design §4.4의 코드 자리)
| 자리 | 지금 | 바뀐 뒤 (맵에 장애물이 있을 때) |
|---|---|---|
| `HeroAi` Advance | `MoveTowards(engaged.Position)` | `PathFollower.Step(c, engaged.Position, step)` |
| `HeroAi.HoldAtDistance` 접근 | `MoveTowards(targetPos)` | `PathFollower.Step` |
| `HeroAi.HoldAtDistance` 뒷걸음 | `MoveAwayFrom` | 그대로 + 밀어내기(벽에 닿으면 미끄러짐 = 밀어내기 결과), `Dirty` |
| `HeroAi.FlankMove` | `MoveTowards(flankPos)` | 측면 지점을 경기장 안으로 끌어온 뒤(§3.5) 막힌 칸이면 `SnapToFree(점, team)`으로 바꾸고 `PathFollower.Step` |
| `HeroAi.HoldLineMove` 보호 | `MoveTowards(protectPos)` | 측면과 같은 처리 |
| 아군 스킬 접근(`CombatSimulation` 6단계) | `MoveTowards(SkillApproachTarget)` | `PathFollower.Step` |
| `RetreatTurn` | `MoveAwayFrom` | 그대로 + 밀어내기, `Dirty` |
- 거리 판정(사거리·유지 거리·가장 가까운 적)은 **직선 거리 그대로**(design D5). 장애물 건너편 적이 사거리 안이면 공격한다.
- 유지 거리 판정(`sqrDist > holdSqr`)도 직선 거리라, 장애물 건너편 적에게 "가까우니 멈춤"이 될 수 있다 — 원거리는 쏠 수 있으니 문제없고, 근접은 사거리(150~200) 안이면 때린다. 의도된 v2 한계(시야·사격 차단 = v3+).

## §4 sim — 경유 지점 (M4)

### §4.1 `HeroCombatant` 경로 상태
| 필드 | 수명 | 뜻 |
|---|---|---|
| `PendingWaypoints` (`SimVec2[2]` + 개수) | 컨트롤러가 라운드 시작 전에 채움 | 이번 라운드 경유 지점 |
| `RouteActive` (bool) | 라운드 | 경로 이동 중 |
| `RouteIndex` (int) | 라운드 | 지금 향하는 지점(0 = ①) |
- sim ctor 라운드 시작 처리(team-tactics §7.3 순서의 **1단계 `ResetRoundAiState` 직후**): `RouteActive = 개수 > 0`, `RouteIndex = 0`, 지점을 경로 상태로 복사하고 **`PendingWaypoints` 비움**. → 다음 라운드에 컨트롤러가 다시 채우지 않으면 경로 없음(✅design Q2).

### §4.2 틱 규칙 (`CombatSimulation` 영웅 처리 6단계)
```
(1)~(5) 표적·스킬·공격 — 그대로 (경로 중에도 평소대로, ✅design Q1)
(6) 이동:
    moveLocked = MoveLockRemaining > 0 || HitStunRemaining > 0       // 그대로
    if !moveLocked:
        if c.RouteActive:  RouteStep(c)                               // 역할 이동·스킬 접근보다 우선
        elif c.SkillApproachTarget != null: (지금 그대로)
        else: HeroAi.ApplyMovement(...)
    ClampToArena(c); PushOutOfObstacles(c)
    TickHitStun
RouteStep(c):
    goal = route[RouteIndex]
    PathFollower.Step(c, goal, EffectiveMoveSpeed * dt)
    if SqrDistance(c.Position, goal) <= ArriveRadius²:
        RouteIndex++
        if RouteIndex == count: RouteActive = false   // 다음 틱부터 평소 AI (✅design Q6 — 대기 없음)
```
- **해제 = 마지막 지점 도착**(✅design Q1). 피격·적 접근으로 해제되지 않는다.
- **예외 = 강제 행동 시작**(✅QB): 강제 행동이 시작되는 자리에서 `CancelRoute(c)`(`RouteActive = false`, 남은 지점 버림)를 부른다. 한 번 해제되면 그 라운드에 경로로 돌아가지 않는다(강제 행동이 끝나면 평소 AI).
  | 강제 행동 | 부르는 자리 | 지금 |
  |---|---|---|
  | 보존 후퇴 | `CombatSimulation` 틱에서 `RetreatRemaining = PreserveSeconds` 대입 직후(후퇴 시작 틱, `RetreatTurn`보다 앞) | 있음 |
  | 도발 등 이동을 강제로 정하는 효과 | 그 효과가 걸리는 자리 | 없음 — ⏸Q11(그 효과를 만들 때 이 표에 추가) |
- 이동 잠금·경직은 경로도 멈춘다(그 틱 이동 단계 전체를 건너뛰는 지금 규칙 그대로).
- 도착 틱에 남은 step은 버린다(다음 틱부터 다음 지점 또는 평소 AI).
- **표적이 없는 분기**(`engaged == null` → `continue`)에서는 경로도 움직이지 않는다 — 적이 없으면 그 틱에 라운드가 끝나므로 영향 없음.
- 도착 판정 경계: `<=`(정확히 반경이면 도착). 부풀린 모양 안의 지점은 모두 빈 칸 중심(= 모양 밖)으로 옮겨져 있어(§4.3 3단계, ✅J1) 밀어내기 때문에 영영 못 닿는 경우는 없다. (J1 전에는 "막힌 칸만" 옮겨서, 열린 칸이지만 부풀린 가장자리 안(최대 약 35)인 점에 도착하지 못하고 라운드 내내 떨 수 있었다.)

### §4.3 지점 정리 (같은 규칙을 세 곳에서)
`WaypointRules.Normalize(points, map, team)` — 순수 함수, **Combat**(`Combat/Map/WaypointRules.cs`, ✅H2 — 3단계가 `SimMap.SnapToFree`를 쓰는데 Meta는 Combat을 참조하지 않는다). `map == null` = 열린 맵.
1. NaN·무한대 버림 → 앞 2개만. "3개 이상 Warn"은 **버린 뒤 남은 유효한 점 수**로 센다(✅J3 — [NaN, a, b]는 NaN Warn만, a·b 사용).
2. 경기장 경계로 clamp.
3. 점이 **어느 부풀린 모양 안이면**(칸이 막혔든 열렸든, ✅J1) 빈 칸 중심으로 옮김: 그 점의 칸(`CellOf(점, team)`)이 열려 있으면 그 칸 중심, 막혀 있으면 `NearestFree(점, team)` 칸 중심(§3.3, 진영 거울 순서). 열린 칸의 중심은 정의상 모든 부풀린 모양 밖이라 도착이 보장된다(§4.2). 판정 = `ObstaclePush.PushOut`(§3.7)을 점 사본에 돌려 움직이면 "안". 모양 밖 점은 그대로(칸 중심으로 끌지 않음).
| 부르는 곳 | 언제 |
|---|---|
| `MatchAssembler`(플레이어 draft·적 덱 — 적은 X 반전 뒤) | 매치 시작 조립 |
| `MatchController.ApplyPlayerTactics` | 30초 창 편집 반영 |
| `FormationScreen`(지점을 놓을 때) | 화면에 옮겨진 자리를 바로 보여 줌 |
- 열린 맵(로비 무대 포함)에서는 1·2만.

### §4.4 라운드별 흐름
```
Setup: draft.Heroes[k].Waypoints (프리셋에서 불러온 값, 화면에서 수정) ─전투 시작→ Build
  → 플레이어 영웅 PendingWaypoints = Normalize(draft 값)
  → 적 영웅 PendingWaypoints = Normalize(X 반전한 적 덱 Waypoints)
라운드 1 sim ctor: Pending → 경로, Pending 비움
라운드 1 끝 → TacticEdit 열림: 컨트롤러가 보관한 draft의 Waypoints를 모두 비움 (화면에 지점 없음)
  플레이어가 찍음 → ApplyPlayerTactics(draft) → 생존 플레이어 영웅 Pending = Normalize(draft 값)
  적: 채우지 않음 (2라운드부터 평소 AI, design §5.5)
라운드 2 sim ctor: Pending → 경로 ...
```
- draft는 `Begin`에서 받은 **깊은 복사**라 프리셋은 바뀌지 않는다(지금 규칙, design §5.4).
- TacticEdit 30초가 끝날 때(만료·준비 완료) 이미 반영돼 있으므로 유실 없음(지금 즉시 반영 규칙).

### §4.5 M4의 맵 자리 (✅H1)
맵 고르기·로드·`MatchAssembler`의 맵 조립은 M5(§6). M4는 **맵을 받을 자리만** 깔고 전부 `null`(= 열린 맵)로 돌린다.
| 자리 | M4 | M5 |
|---|---|---|
| `MatchSetup.Map` (`SimMap`, 신규 필드) | 항상 `null` | `Build`가 고른 맵 |
| `MatchController` 라운드 sim ctor | `map: _setup.Map` 전달(=`null`) | 같음 |
| `MatchAssembler`·`ApplyPlayerTactics`의 `Normalize` | `_setup.Map`(=`null`) | 같음 |
| `FormationScreen` 경로 선·지점 정리 | 화면이 받은 `SimMap`(Setup·TacticEdit = `MatchSetup.Map`, 로비 DeckEdit = 항상 `null`) | 같음 |
- 열린 맵이라 M4 Play Mode에서는 경로 선이 직선이고 막힌 칸 스냅이 일어나지 않는다. 장애물 우회·스냅은 EditMode 테스트(§11 `Route_*`·`Waypoint_Normalize`)로 확인하고, 화면 확인은 M5 맵 로드 뒤 Play Mode.
- `_debugMapId`를 M4로 당기지 않는다 — 프리팹 없이 sim에만 맵을 넣으면 화면엔 장애물이 없는데 선이 꺾여 헷갈린다.
- §12 시나리오 2단계(바위 옆으로 옮겨짐·선이 바위를 돌아감)는 M5부터 성립.

## §5 저작 도구 (M2)

### §5.1 컴포넌트
- `MapAuthoring`(맵 프리팹 root): `MapId`, `DisplayName`. 주소는 `Maps/{MapId}` 규칙(Addressables 주소를 그 이름으로 바꿀 것 — `editor-authoring.md` 함정).
- `MapObstacle`(장애물 프리팹 root): 데이터 없음(표시용 마커). 같은 GameObject 또는 자식의 **콜라이더 1개**에서 모양을 뽑는다.
  | 콜라이더 | 내보내기 |
  |---|---|
  | `BoxCollider` | 월드 바닥 투영 꼭짓점 4개 → 다각형(Y축 외 회전은 무시하고 Warn) |
  | `SphereCollider`·`CapsuleCollider`(세로 = `direction` Y축) | 원(반지름 = x·z 축척 큰 쪽) |
  | 눕힌 `CapsuleCollider`(`direction` X·Z축) | **내보내기 Error**(✅G5 — 바닥 투영이 원이 아님) |
  | 그 밖(Mesh 등) | **내보내기 Error**(그 맵 JSON을 쓰지 않음) |
  - 세는 콜라이더(✅R2) = 그 `MapObstacle` 아래의 **켜진**(`enabled`, 활성 GameObject) 콜라이더 중, 더 안쪽 자식 `MapObstacle`에 속한 것은 뺀다. 0개 또는 2개 이상 = Error.
  - 세운 캡슐인데 Transform이 Y축 밖으로 기울어 있으면 Warn 후 세운 원으로 처리(✅R3, Box와 같은 규칙).
- 좌표 변환 = `SimWorld.FromWorld(w, scale)`(지금 함수, 높이 버림). scale = Match 씬과 같은 `SimToWorldScale`(0.01).

### §5.2 내보내기 시점
- **프리팹 저장 훅**(`PrefabStage.prefabSaved`): 저장한 프리팹이 **`Assets/_Project/Art/Maps/` 아래에 있으면**(맵 프리팹이든 `Obstacles/`의 장애물 프리팹이든, ✅G6 — 장애물 발자국만 바꿔도 맵 JSON이 낡으므로) 그 아래 모든 맵 프리팹(root에 `MapAuthoring`)을 다시 읽어 `MapTable.json` 전체를 다시 쓴다(행 = `MapId` 순). Prefab Mode 밖에서 고친 경우(훅이 안 걸림)는 커밋 훅·`MapTable_UpToDate`가 잡는다.
- **거울 짝 정확히 맞추기**(§8.1 대칭, ✅G5): 맵 하나의 모양 목록에서 `MapShape.FindMirrorPartners`(오차 ≤ 1)로 짝을 찾은 뒤
  - 두 모양 짝: 중심 X가 음수인 쪽(왼쪽)을 기준으로, 오른쪽 짝 = 왼쪽의 정확한 X 반전값(꼭짓점 (−x, y), 원 (−CX, CY, 같은 Radius))으로 덮어쓴다.
  - 자기 자신이 짝(X=0에 걸친 모양): 원은 `CX = 0`. 다각형은 거울 꼭짓점 쌍마다 `|x|`를 두 값의 평균으로, `y`도 평균으로 맞추고, X≈0 꼭짓점은 `x = 0`.
  - 반전하면 꼭짓점 순서가 시계 방향이 되므로 **반시계로 다시 정렬**하고, 시작 꼭짓점 = y가 가장 작은 점(같으면 x가 작은 점)으로 고정 → 같은 입력이면 항상 같은 JSON(diff 안정).
  - 짝이 없는 모양은 그대로 두고 대칭 검사(§8.1)가 Error로 막는다.
  - 모양 목록 순서 = 계층 순회 순서(`GetComponentsInChildren<MapObstacle>(true)`), 비활성 GameObject는 제외.
- 메뉴 `FantasyManager/Map/Export All Maps`(같은 동작).
- 쓰기 전에 맵 검사(§8.1). Error가 하나라도 있으면 **파일을 쓰지 않고** Console Error + 다이얼로그 없음(저장 자체는 막지 않음). 통과·실패 모두 검증 결과 파일을 남긴다(§5.5).
- 결과가 기존 파일과 같으면 쓰지 않는다(불필요한 diff·LFS 없음, JSON은 텍스트라 LFS 아님). 비교는 줄바꿈(CRLF/LF)을 맞춘 뒤.
- 좌표는 콜라이더에서 뽑을 때 **소수점 3자리로 반올림**(−0은 0)한 뒤 거울 맞추기를 한다(✅R8) — 기기마다 같은 JSON, 거울 정확성 유지. 자기 짝 대칭화의 평균값은 3자리가 아닐 수 있다(무해).
- 맵 프리팹이 0개: 파일이 없으면 쓰지 않고, 있으면 빈 표 `{"rows":[]}`로 다시 쓴다(✅R4 — 빌드 직전 검사의 "행 1개 이상"이 막는다).

### §5.3 Scene 뷰 격자 표시
- 맵 프리팹을 열었을 때 `MapGridGizmo`가 경기장 사각형·배치 구역·막힌 칸(반투명 빨강)·부풀린 외곽선을 그린다. 계산은 sim의 `NavGrid` 그대로(에디터에서 Combat 코드 호출).
- 토글: 메뉴 `FantasyManager/Map/Show Nav Grid`.

### §5.4 회색 상자 → 꾸미기
- 회색 상자: 기본 Cube·Cylinder + `MapObstacle`(BlockBits는 M5 에셋 반입 때). 꾸미기: 같은 발자국 콜라이더를 가진 KayKit 장애물 프리팹으로 교체. 발자국이 같으면 JSON 동일 = sim 결과 동일(§11 테스트로 확인 가능).
- **회색 상자 생성 메뉴**(✅G3) `FantasyManager/Map/Create Grey-box Maps` — 사용자 Editor 작업 없이 코드로 만든다(batchmode `-executeMethod FantasyManager.Editor.Map.GreyboxMapBuilder.CreateAll`로도 실행).
  - 만드는 것: `Assets/_Project/Art/Maps/{MapId}.prefab` 2개. root = `MapAuthoring`(MapId·DisplayName) + 바닥 판(Plane, 콜라이더 없음 — 경기장 크기 표시용), 장애물 = 자식 GameObject(Cube → `BoxCollider`, Cylinder → `CapsuleCollider` 세로로 교체) + `MapObstacle`. 중첩 프리팹 없음(장애물 프리팹 묶음은 M5).
  - Addressable 등록: `Default Local Group`, 주소 `Maps/{MapId}`.
  - 프리팹이 이미 있으면 **덮어쓰지 않고** 건너뛴다(Log, 사람이 고친 배치를 보호). 다시 만들려면 프리팹을 지우고 실행. 단 건너뛴 프리팹이라도 Addressable 등록이 빠져 있거나 주소가 다르면 등록·주소만 고친다(✅R9 — 첫 실행이 등록 전에 실패해도 다시 실행으로 복구).
  - 끝에 `Export All Maps`(§5.2)를 부른다 → `MapTable.json` + 검증 결과 파일.
  - 좌표는 아래 표(sim 단위, 축척 0.01로 월드 변환). **M3 측정으로 확정**(2026-11-30, §16.7). 오른쪽(+X) 짝은 표의 왼쪽 값을 X 반전해 만든다.

  | 맵 | 모양 (왼쪽 / X=0) | 의도 |
  |---|---|---|
  | **Forest** "숲속 공터" | 원 (0, +130) r110 · 원 (0, −130) r110 — 중앙 큰 바위 2개(자기 짝) | 중앙을 막아 위·아래 두 갈래 |
  | | 원 (−450, ±380) r70 — 바위 무리 2개 | 갈래 길 엄폐 |
  | | 원 (−750, +150) r60 — 나무 무리 | 배치 구역 안 엄폐("원딜을 바위 뒤에") |
  | | 사각 중심 (−650, −250) 160×80, Y축 30° 회전 — 쓰러진 통나무 | 회전 사각 → 다각형 내보내기 경로 |
  | **Fortress** "성채 앞 들판" | 사각 중심 (0, ±350) 60×400 — 성벽 2개(자기 짝, y 150~550) | 가운데 성문 틈(빈 칸 4줄) + 위·아래 가장자리 먼 우회로(빈 칸 2줄) |
  | | 사각 중심 (−450, 0) 100×100 — 상자 더미 | 성문 앞 엄폐 |
  | | 사각 중심 (−700, ±350) 250×40 — 울타리 2개 | 배치 구역 안 방진 자리 |

### §5.5 미리 막기 — 검증 결과 파일 · 커밋 훅 · 빌드 직전 검사 (✅QD)
맵 로드 실패 원인 중 개발 실수 두 가지를 실행 전에 막는다. 데이터 검증기(data-validator §6)와 같은 방식.
| 실수 | 막는 곳 |
|---|---|
| ① 맵 표에는 있는데 프리팹이 없음 / Addressable 등록 누락 / 주소·`MapId` 불일치 / 프리팹을 고쳤는데 JSON이 옛것 | 내보내기 검사(§8.1) + 커밋 훅 + 빌드 직전 검사 + EditMode `MapTable_UpToDate` |
| ② Player 빌드에 Addressables 빌드 누락 | 이미 막혀 있음: `AddressableAssetSettings.asset`의 `BuildAddressablesWithPlayerBuild = 1`. 빌드 직전 검사가 이 값이 꺼져 있으면 빌드 중단 |
- **검증 결과 파일** `Logs/generated-data-validation/last-result.json`(`Logs/`라 git 밖, Unity가 지우지 않음): `{ schema: 1, passed, errorCount, errors[], files: [{file, sha256}] }`. `files` = 아래 "지키는 파일" 전부의 해시. `MapExporter`·`EnemyDeckExporter`·메뉴 `FantasyManager/Map/Validate Generated Data`가 매번 덮어쓴다(통과·실패 모두). **어느 경로든 전체 검사**(§8.1 + §8.2 + `MapTable_UpToDate` 비교)로 쓴다 — 한쪽 검사만으로 쓰면 다른 쪽 파일의 해시가 "통과"로 기록돼 훅을 지나간다(M6b 리뷰).
- **지키는 파일**: `Assets/_Project/Art/Maps/**/*.prefab`(맵·장애물 프리팹), `Assets/AddressableAssetsData/AssetGroups/*.asset`(등록 누락), `Assets/StreamingAssets/GameData/MapTable.json`, `Assets/StreamingAssets/GameData/EnemyDeckTable.json`.
  - **없는 파일**(✅G4 — 예: M6 전의 `EnemyDeckTable.json`, 맵을 만들기 전의 `MapTable.json`): 고정 경로 두 JSON은 없어도 `files`에 넣고 `sha256: ""`로 적는다. 훅도 없는 파일을 빈 해시로 계산한다 → "없음 → 없음"은 같음, "없음 → 생김"은 다름(다시 검증해야 커밋). 글롭(`*.prefab`·`*.asset`)은 있는 파일만.
  - 경로 표기 = 프로젝트 루트 기준 `/` 구분, 정렬 = 서수(ordinal) 순 — 검증기(C#)와 훅(PowerShell)이 같은 문자열을 만든다. 해시 = 파일 바이트 SHA-256 소문자 hex.
  - `EnemyDeckTable.json`이 없으면 §8.2 적 덱 검사는 건너뛴다(M6 전까지). **M6b부터** 파일이 없으면 검사 실패(Error) — 실행 중에도 없으면 매치 시작 실패이므로(§10.2, ✅M6-G).
- **커밋 훅** `require-map-validation.ps1`(PreToolUse, `require-data-validation.ps1`과 같은 판정 순서): `git commit`이고 스테이징된 변경에 지키는 파일이 있으면 → 결과 파일 없음·파싱 실패·schema ≠ 1·`passed != true`·지금 해시 집합 ≠ 결과의 해시 집합·스테이징 안 된 변경이 남은 지키는 파일 = 차단. 훅 입력·git 읽기 실패 = 통과(fail open), 결과 파일 문제 = 차단(fail closed). 안내문: "Editor에서 `FantasyManager/Map/Validate Generated Data` 실행(닫혀 있으면 CLI `-executeMethod FantasyManager.Editor.GeneratedDataCheck.ValidateAll`)".
- **빌드 직전 검사** `GeneratedDataCheck : IPreprocessBuildWithReport`: §8.1 맵 검사 + §8.2 적 덱 검사 + `MapTable_UpToDate`와 같은 비교 + 맵 표 행 1개 이상 + `BuildAddressablesWithPlayerBuild` 확인 → 하나라도 실패면 `BuildFailedException`(빌드 중단, 이유를 Console에). `BuildAddressablesWithPlayerBuild`는 `BuildWithPlayer`만 켜짐으로 본다 — `PreferencesValue`(환경설정 따름)도 중단(✅R5, 기기마다 달라질 수 있으므로).
- `.claude/settings.local.json`에 훅 등록(기존 `require-data-validation.ps1`이 등록된 파일, 그 옆 — ✅G2) — 적용 전에 diff를 보여 준다.

## §6 맵 선택 · 로드 (M5, 일부 M2)

### §6.1 고르기
```
PickMap(maps sorted by MapId, matchSeed):
    h = SplitMix32((uint)matchSeed ^ 0x4D415053u)   // "MAPS"
    return maps[h % count]
```
- 적 덱 고르기(`PickEnemyDeck`, 지금 `PickEnemyPreset`)는 `seed % count`라 맵을 같은 식으로 고르면 프리셋과 맵이 묶인다(짝수 개일 때) → **다른 해시**를 쓴다.
- `CombatRng`를 쓰지 않는다(메타 쪽 선택). 디버그: `MatchLauncher`에 `_debugMapId`(비우면 무작위).
- 맵이 0개 = 열린 맵(경고 없음 — 맵 없는 EditMode 테스트·기존 측정 경로). 맵 표가 비면 빌드 직전 검사(§5.5)가 Player 빌드를 막으므로 실제 게임에서는 이 길로 오지 않는다. 맵 표에 행이 있는데 로드에 실패하는 경우는 §6.2(열린 맵으로 대신하지 않음).

### §6.2 로드 순서 (`MatchLauncher.Start`)
```
요청 받기 → seed → MapData = PickMap → IAssetService.Load<GameObject>(PrefabAddress)
   ├ 성공: Instantiate(MapRoot 아래) → MapLighting.Apply() → EnterFormation() → stage.Activate()
   └ 실패: Log.Error(MapId·주소·원인) → ConfirmPopup 버튼 하나 "맵을 불러오지 못했습니다" [로비로]
           → SceneFlow.LoadLobby()   (EnterFormation 하지 않음 — 매치는 시작되지 않은 것)
Setup 화면은 State == Formation이 된 뒤에 뜨므로 맵이 보이기 전에 열리지 않는다.
```
- **실패하면 열린 맵으로 대신하지 않는다**(✅QD): 맵 파일을 일부러 망가뜨려 장애물 없는 맵에서 싸우는 어뷰징 통로가 되고, v2 서버 재시뮬(서버가 정한 맵)과 결과가 어긋난다.
- **아무것도 남기지 않는다**: 보상·시즌 결과는 결과 화면(`MatchResultScreen`)에서만 적용되고 매치 시작에서 소모하는 것은 없다(2026-11-27 코드 확인). 실패는 전투 전이라 기록·보상·소모 0. 앞으로 매치 시작에 소모(입장권 등)가 생기면 그 spec이 이 경로의 되돌림을 정한다.
- 실패 = 로드 결과가 실패이거나, 성공했는데 root에 `MapAuthoring`이 없거나 `MapId`가 고른 행과 다름, 또는 고른 행에 잘못된 장애물이 있어 `MapFactory`가 실패(§3.1, ✅S5). 시간 제한은 두지 않는다(로컬 로드, v2 다운로드는 타이틀에서 — §15).
- 팝업: 기존 공용 `ConfirmPopup`(`ModalLayer.ShowConfirm`)에 "취소 버튼 숨김" 모드 추가(`cancelLabel == null`) — 버튼 둘/하나를 같은 팝업으로. 문구(✅M5a-Q2): 제목 "맵 로드 실패", 본문 "맵을 불러오지 못했습니다", 버튼 "로비로". 뒤로 가기 = [로비로]와 같음. 직접 Play(로비 요청 없음, 디버그)도 같은 처리(`LoadLobby`는 로비 씬이 빌드 목록에 있어 동작).
- 맵 프리팹은 Match 씬과 함께 사라진다(씬 로드로 파괴). `IAssetService`는 캐시를 유지(지금 정책).
- `MatchAssembler.Build`에 고른 `MapData`(맵 0개면 null)를 넘긴다 → `MatchSetup.Map`.
  - 보충(✅N7): `TryCreate`로 만든 `SimMap`은 `MatchLauncher.Map`(읽기 전용 속성, 맵 0개면 null)에 한 번 보관하고, Setup 화면(`FormationScreenArgs.Map`)·`Build`가 **같은 인스턴스**를 받는다(`Build`에는 `SimMap`을 넘김 — 두 번 만들지 않음). `SimMap`은 불변이라 공유해도 안전. 막힌 칸 배치 옮기기(§6.4)도 이 맵으로.
- `_debugAutoStart`도 같은 순서(맵 로드 콜백 안에서 `StartBattle`, 실패면 같은 팝업). **의도된 예외**(✅M5a 리뷰): Setup 화면을 건너뛰므로 플레이어 폰의 막힌 칸 옮기기(§6.4 규칙 3)를 하지 않는다 — 바위 안의 폰은 sim의 밀어내기가 처리. 디버그 전용(적 옮기기는 `Build`라 그대로 적용).
- **예외도 로드 실패**(✅M5a 리뷰): 로드 순서(`Start`의 고르기·`TryCreate`, 로드 콜백 안의 확인·Instantiate·`_defaultGround`·`MapLighting.Apply`) 어디서든 예외가 나면 잡아서 Error 로그 + `MapLoadFailed = true`(같은 팝업 → 로비). 잡지 않으면 Booting에 멈춘 빈 화면이 된다.
- **기본 바닥 끄기**(✅N6): Match 씬의 기존 `Ground`는 맵 0개(열린 맵) 때의 바닥이다. 맵 로드가 성공하면 `MatchLauncher`(`[SerializeField] GameObject _defaultGround`, 사용자가 끌어놓기)가 끄고 맵 프리팹의 바닥이 대신한다(두 바닥이 겹쳐 깜빡이지 않게). 슬롯이 비면 Warn만. 편성 필드의 땅 찍기는 평면 수학(`FormationMath.TryIntersectPlane`)이라 바닥 오브젝트·콜라이더와 무관.
- **적 덱 확인이 맨 앞**(✅M6-G, §10.2): `Start`는 맵 고르기 전에 적 덱 표 상태(`IEnemyDeckTableStatus`)와 고른 덱의 영웅 수를 확인한다. 실패면 맵을 고르지도 로드하지도 않고 같은 실패 경로(팝업 → 로비). 실패 이유는 `MatchLauncher.StartFailure`(`None`·`Map`·`EnemyDeck`, 한 번 정해지면 그대로)로 남기고, 기존 `MapLoadFailed`는 `StartFailure != None`과 같은 뜻으로 유지(읽는 쪽 호환). 예외 처리(위 "예외도 로드 실패")는 적 덱 확인에도 적용(이유 = `EnemyDeck`).
- 순서 요약(성공): 적 덱 확인 → 고르기 → `MapFactory.TryCreate`(sim 맵, 실패면 로드도 하지 않고 바로 팝업) → 프리팹 로드 → `MapAuthoring.MapId` 확인 → Instantiate → `_defaultGround` 끄기 → `MapLighting.Apply` → (M5b) `OcclusionFader` 붙이기 → `EnterFormation`. sim 맵 검사를 로드보다 앞에 두는 이유: 실패 원인이 데이터면 프리팹을 내려받을 필요가 없다.

### §6.3 조명 `MapLighting` (✅design Q4)
- 맵 프리팹 root 컴포넌트, 값만: 주광 색·세기·회전, 환경광(단색 또는 3색), 안개 켬/색/거리, 카메라 배경색.
- `Apply(Light mainLight)`: 넘겨받은 주광과 `RenderSettings`에 덮어쓴다. 굽기 없음. Match = `MatchLauncher`의 `[SerializeField] Light _mainLight`(사용자가 씬의 `Directional Light`를 끌어놓기)를 넘김. 주광이 null이면 주광만 건너뛰고 Warn.
- 로비(§9.3)용: `[SerializeField] bool _applyOnStart` + `[SerializeField] Light _mainLight` — 켜져 있으면 자기 `Start`에서 `Apply(_mainLight)`. 맵 프리팹에서는 꺼 둔다(로드 순서는 `MatchLauncher`가 정함).
- 값이 없는 맵(회색 상자 = `MapLighting` 없음): 씬 조명 그대로, 경고 없음(M5a는 회색 상자로 동작해야 함).
- 주광 그림자 거리(✅Q7): **바꾸지 않는다** — `PC_RPAsset`·`Mobile_RPAsset` 모두 50m(PC 4단·모바일 1단)로 22×14m 경기장과 카메라 거리를 덮는다. 그림자가 흐리거나 끊기면 다시 본다(다시 볼 시점 = 모바일 검증).

### §6.4 배치와 막힌 칸
- Setup·DeckEdit 배치는 지금 규칙(구역 안·`Formation_MinSpacing`) **+ 막힌 칸이면 가장 가까운 빈 자리**(겹침 처리 `FormationMath`의 "가장 가까운 빈 자리"에 막힌 칸 조건 추가). 로비 무대(열린 맵)는 변화 없음.
- 프리셋에서 불러온 배치 좌표가 막힌 칸이면 같은 규칙으로 옮겨 보여 준다(Setup 시작 때).
- **배치 구역 안에도 장애물을 둘 수 있다**(✅QA, design §3.1 정정 완료). 맵 검사가 구역 빈 칸 비율과 두 구역 연결을 지킨다(§8.1). 옮긴 자리도 구역 밖이면 안 된다: "가장 가까운 빈 자리" 후보는 **구역 안의 빈 칸**만(구역 안에 빈 칸이 하나도 없는 맵은 검사에서 막힘).
- 적 배치(적 덱, X 반전 뒤)도 같은 규칙으로 옮긴다(`MatchAssembler`, 매치 시작 때 한 번).
- **계산 규칙**(✅N8, M5a 착수 보충):
  1. 막힌 칸 판정 = `NavGrid`의 그 진영 칸(`CellOf(p, team)`)이 막힘. 막히지 않았으면 좌표 그대로(칸 중심으로 붙이지 않음).
  2. 막혔으면 새 `NavGrid.NearestFreeInRect(p, team, xMin, xMax, yMin, yMax)` — `NearestFree`와 같은 BFS·동률 규칙(§3.3 ✅S2)이되 **후보 = 칸 중심이 사각형 안인 빈 칸**만. 결과 = 그 칸 중심. 거리는 출발 칸에서 BFS로 잰다 — **후보가 아닌 칸(막힌 칸·사각형 밖의 빈 칸)도 지나간다**(후보 여부는 도착 칸에만 적용, ✅M5a-Q3). 그래서 결과는 "막힌 덩어리를 돌아가는 거리"가 아니라 칸 단위 곧은 거리로 가장 가까운 후보다. 후보가 없으면 원래 좌표(맵 검사가 막는 경우라 Warn). 사각형 = 그 팀 배치 구역(플레이어 = `PlayerZone`, 적 = X 반전).
  3. 플레이어(Setup·DeckEdit 놓기): 2의 결과에 지금 겹침 처리(`ResolveNonOverlapping`)를 적용하되, 그 후보에도 "막힌 칸이 아님" 조건을 더한다. 적(`MatchAssembler`): 2만(지금도 적 배치는 겹침 처리를 하지 않음).
  4. 결정성: 적 옮기기는 sim 입력이라 같은 맵·같은 덱이면 항상 같은 좌표(위 BFS가 할당·난수 없음). 플레이어 옮기기는 화면에서 끝나 draft에 들어가므로 sim은 옮겨진 값만 본다.
- 로비 DeckEdit(열린 맵, `SimMap` null) = 1~3 모두 건너뜀(지금 동작).
- M5a 구현 보충(2026-12-01 사용자):
  - ✅M5a-Q1: Setup **적 미리보기 폰도 같은 옮기기**(`MatchAssembler.RelocateEnemyPoint` 공유) — 미리보기 = 실제 전투 위치.
  - ✅M5a-Q5: 막힌 프리셋 좌표 옮기기는 Setup 시작뿐 아니라 **프리셋 탭을 불러올 때마다**.
  - ✅M5a-Q6: 적 덱이 없을 때의 거울 대체 적(`BuildMirrorFallback`)도 같은 규칙으로 옮긴다.
  - ✅M5a-Q4(§6.1 보충): `MapTable.json` 파일 자체가 없으면 Warn 후 맵 0개(열린 맵). 빈 표는 경고 없음. Player 빌드는 빌드 직전 검사가 막음.
  - ✅M5a 리뷰(b)1: `MapTable.json`이 **있는데 읽을 수 없으면**(JSON 파싱 실패) 열린 맵으로 대신하지 않고 **맵 로드 실패**(§6.2 팝업 → 로비, Error 로그). 파일을 망가뜨려 장애물 없는 맵에서 싸우는 길을 막는다(QD와 같은 이유). 열린 맵은 "파일 없음·빈 표"일 때만.
  - ✅M5a 리뷰(a)4: 플레이어 프리셋 좌표 옮기기 순서 = 구역 안으로 끌어오기(`ClampToZone`) → 막힌 칸 판정(규칙 1~3). 끌어온 자리가 바위일 수 있으므로 판정은 끌어온 뒤 좌표로. 끌어온 자리가 빈 칸이면 **원래 좌표를 그대로 둔다**(구역 밖 빈 좌표는 M5 전에도 옮기지 않았음 — 지금 동작 유지, 끌어오기는 판정용).

### §6.5 이벤트 · 전달 목록
| 무엇 | 누가 → 누구 | 방식 |
|---|---|---|
| 맵 데이터 | `IGameDataProvider` → `MatchAssembler` → `MatchSetup.Map` → 라운드마다 sim ctor | 값 전달(불변 객체) |
| 맵 프리팹 로드 완료·실패 | `IAssetService` 콜백 → `MatchLauncher` | 콜백 1회. 씬이 먼저 내려가면(로비 복귀) 콜백에서 `this == null` 확인 후 무시. 실패 → 팝업 → `SceneFlow.LoadLobby()` |
| 맵 로드 실패 → 팝업 | `MatchLauncher` → `MatchEntry`(UI) | Match asmdef는 UI를 참조하지 못하므로 **상태 읽기**: `MatchLauncher.MapLoadFailed`(bool, 한 번 true가 되면 그대로)를 `MatchEntry`가 지금 State를 읽는 자리에서 함께 읽고, 처음 true를 본 프레임에 `ModalLayer.ShowConfirm`(버튼 하나, §6.2) → [로비로]·뒤로 가기 = `SceneFlow.LoadLobby()`. 문구는 `StartFailure`로 고름(`Map` = "맵 로드 실패 / 맵을 불러오지 못했습니다", `EnemyDeck` = "매치 준비 실패 / 적 덱을 불러오지 못했습니다", ✅M6-G). 새 이벤트 없음. 로드가 끝나기 전(`Map` 미정·`EnterFormation` 전)에는 State가 Formation이 아니라 Setup 화면이 뜨지 않음 |
| 경유 지점(플레이어) | `FormationScreen` draft → `StartBattle`/`ApplyPlayerTactics` → `HeroCombatant.PendingWaypoints` | 지금 draft 경로 그대로(새 이벤트 없음) |
| 경로 상태 → 화면 | `HeroCombatant.RouteActive/RouteIndex` → `RouteLineView` | 매 프레임 읽기(이벤트 없음 → 구독 해제 문제 없음) |
| 지점 드래그 | `FormationField` 입력 → `FormationScreen` | 기존 드래그 콜백에 "표식" 대상 추가, 구독은 기존 `OnEnable`↔`OnDisable` 쌍 |
| 적 덱 내보내기 | 세이브 파일 → `EnemyDeckExportWindow` → `EnemyDeckTable.json` | 파일 읽기·쓰기(에디터 창, 게임 코드와 연결 없음 — ✅M6-D2) |
- 새 C# 이벤트·`UnityEvent` 없음. sim 관찰자(`ISimObserver`)에도 새 콜백 없음(경로 도착은 화면이 상태를 읽어서 처리).

## §7 화면 — 경유 지점 편집 · 경로 선 (M4)

### §7.1 목업 (3D 편성 필드 위 표시, 새 패널 없음)
```
┌ 편성 필드 (쿼터뷰) ───────────────────────────────────┐
│   [폰 A]──────①⚑────────②⚑        ← 선택된 영웅: 굵은 실선 (클래스색)│
│   [폰 B]·····①⚑                   ← 다른 아군: 가는 실선            │
│   [폰 C]                          ← 경로 없음: 표시 없음            │
│        ▓▓ 장애물 ▓▓   (선은 장애물을 돌아감)                     │
└──────────────────────────────────────────────────────┘
 폰 짧은 클릭 → 기존 컨텍스트 팝업(역할·작전) + 맨 아래 새 줄:
   ┌ 경로  [경로 찍기]  [지우기] ┐
 표식 짧은 클릭 → 그 표식 선택, 표식 옆에 작은 [×] (✅M3b):   ①⚑ [×]
```
- 표식 ⚑ = 바닥에 세운 작은 깃발 + 번호(①/②), 3D 월드 오브젝트(`WaypointMarkerView`, 풀링). 선 = 바닥 `LineRenderer`(`RouteLineView`).
- **그림 자원**(✅K1): 표식은 코드가 기본 도형으로 만든다(깃대 원기둥·깃발 판·TMP 숫자, 프리팹·빌드 시트 없음 — 꾸미기는 M5). 선·표식 머티리얼 = 새 `Art/Materials/M_RouteLine.mat`(Claude가 텍스트로 작성, `M_ZoneIndicator`와 같은 URP Unlit 반투명 셰이더, 색은 코드가 `MaterialPropertyBlock`으로 클래스색). `FormationStage`(Lobby·Match 씬)와 전투 뷰 소유자(`MatchLauncher`)에 `[SerializeField] Material _routeMaterial` — **사용자가 슬롯 3개(Lobby `FormationStage` · Match `FormationStage` · Match `MatchLauncher`)에 끌어다 놓음**(`Shader.Find`는 빌드에서 셰이더가 빠질 수 있어 쓰지 않음). 슬롯이 비면 Warn 후 선·표식을 그리지 않는다(편집은 동작). 뷰 컴포넌트는 소유자가 실행 중에 붙인다(씬 배치 없음).
- 아래 바·위 띠는 바뀌지 않는다.
- **편성 카메라 = 경기장 전체 고정 시점 하나**(✅M1, 2026-11-30 Play Mode 피드백 — 아군 구역만 보여 적 진영에 경유 지점을 찍을 수 없었음). DeckEdit·Setup의 `_stageCam` 위치·회전·시야를 **코드가 경기장 크기(`Combat_Arena_HalfX/HalfY`, 지금 22m×14m)로 계산**해 두 진영이 모두 화면에 들어오게 한다. 각도는 전투 원경과 비슷하게(`TODO` 잠정, Play Mode에서 조정). 씬에 손으로 맞춘 카메라 값은 쓰지 않는다(두 씬이 자동으로 같음, 맵이 바뀌어도 맞음).
  - TacticEdit도 진입 때 같은 고정 시점으로 바꾸고(무대 바닥·폰은 켜지 않음 — 토큰은 지금처럼 HeroView), 다음 라운드 시작 때 전투 카메라로 돌아간다.
  - 로비 무대 바닥 = `StageBackdrop`의 `hex_grass` 바닥(§9.3, 경기장보다 넓게 깔림). 코드로 바닥 크기를 맞추던 `FormationStage._ground`·`ApplyGroundSize`는 없앰(✅Q16 — 두 씬 모두 슬롯이 비어 실행되지 않던 코드). 배치 구역 표시는 그대로.
  - 전환 버튼·외곽선은 두지 않는다(대안 "찍기 모드 때 전체 보기 전환"은 기각 — 통일이 더 단순하고 편성 그림 = 전투 시작 그림). 폰이 작아져 배치·클릭이 불편하면 각도·거리를 먼저 조정하고, 그래도 안 되면 전환안을 다시 연다.

### §7.2 조작 (DeckEdit · Setup · TacticEdit 공통)
| 동작 | 결과 |
|---|---|
| 팝업 `경로 찍기` | 팝업 닫힘 → **찍기 모드**. 안내는 **`field-hint` 줄**(필드 아래 상시 안내 줄)의 문구를 "땅을 눌러 경유 지점 ①을 찍으세요 · Esc/우클릭 = 끝내기"로 바꿔 모드 동안 유지하고, 모드가 끝나면 원래 문구로 되돌린다(✅L2 — 토스트는 1.8초 뒤 사라져 쓰지 않음). 땅을 누를 때마다 지점 추가, 2개가 되면 자동 종료. Esc·우클릭·빈 땅 대신 다른 폰 클릭 = 종료 |
| 찍기 모드에서 이미 2개 | 버튼 대신 "지우고 다시 찍기"(기존 2개 삭제 후 ①부터) |
| 표식 끌기 | 지점 이동(놓는 순간 §4.3 정리 → 옮겨진 자리로 스냅). **언제든 가능**(찍기 모드 아님도). 끄는 동안 선이 따라온다(§7.3, ✅M2) |
| 표식 짧은 클릭 | **그 표식을 선택** → 표식 옆에 작은 `×` 버튼(✅M3b — 팝업을 거치지 않고 지울 대상 옆에서 바로). 영웅 팝업은 열지 않는다(열려 있던 팝업은 닫힘). 다른 표식을 누르면 선택이 옮겨감, 같은 표식을 다시 누르면 선택 유지 |
| 표식 옆 `×` | 그 지점 삭제(①을 지우면 ②가 ①이 됨), 선택 해제 |
| 표식 선택 해제 | 빈 땅·폰 클릭·폰 끌기 시작, Esc(Esc 순서에서 찍기 모드 종료 다음·드래그 취소보다 앞), 그 표식 끌기 시작, 화면 숨김·탭 전환·영웅 제외, `경로 찍기`·`지우기`. 선택 중에도 표식 끌기는 그대로 동작 |
| 팝업 `지우기` | 그 영웅 지점 모두 삭제 |
| 지점 1개에서 `경로 찍기` | ②부터 이어서 찍음(✅K3). 버튼이 "지우고 다시 찍기"가 되는 것은 2개일 때만. 안내 줄은 다음 번호를 따름("…①을 찍으세요" → "…②를 찍으세요") |
| 찍기 모드 중 다른 폰 클릭 | 모드 종료 + **그 폰을 평소처럼 선택**(팝업 열림, ✅K2) |
| 찍기 모드 중 표식 클릭 | 모드 종료 + 그 표식 선택(`×` 표시, ✅M3b — K2의 "삭제·모드 유지"와 M3의 "팝업 열기"를 대체) |
| 찍기 모드 중 다른 영웅의 폰 끌기 시작 | 모드 종료(✅L1, 다른 폰 클릭과 같은 규칙). 찍고 있는 영웅 자신의 폰을 끌면 모드 유지 |
| 찍기 모드 중 Esc·우클릭 | 모드 종료가 **Esc 순서의 맨 앞**(목록 드래그 → 재배치 드래그 → 팝업 닫기보다 먼저, ✅K4). 우클릭은 `FormationField`에 새로 받는다 |
- 누르기 우선순위: 표식 > 폰 > 땅(표식 집기 반경은 폰보다 작게, `FormationMath.PickNearest` 재사용).
- TacticEdit: 폰은 끌 수 없지만(배치 잠금, 지금 규칙) **표식은 끌 수 있다**. 쓰러진 영웅은 선택·표식 없음.
- 모바일: 같은 동작(짧은 탭·끌기). 우클릭 없음 → 2개 자동 종료 + 다른 폰·표식 탭 = 종료(안내 줄은 모바일에서 "Esc/우클릭" 대신 "다른 영웅 탭 = 끝내기" — `TODO` 문구 잠정).
- 편집할 때마다 draft 변경(DeckEdit = 미저장 표시, TacticEdit = `OnDraftChanged` → 즉시 반영, 지금 규칙).

### §7.3 경로 선 계산
- 영웅 위치 → ① → ②를 **sim과 같은 `GridPathfinder` + `PathSmoother`**로 계산(실제 맵). 로비 무대 = 직선.
- 다시 계산하는 때: 지점·폰이 바뀔 때만(매 프레임 아님). **끄는 중에도**(표식·폰) 끌기 위치가 바뀔 때마다 그 영웅의 선만 다시 그린다(✅M2) — 끄는 동안은 커서 지점 그대로(정리 안 함), 놓을 때 §4.3 정리 후 한 번 더. 같은 프레임에 여러 번 바뀌면 한 번만.

### §7.4 전투 중 (✅design Q5)
- **아군만**(살아 있는 영웅만 — `IsAlive`, ✅J4), 선 투명도 40%(`TODO` 잠정), 영웅의 **지금 위치 → 남은 지점**. 지나간 지점의 표식은 사라짐. `RouteActive == false`가 되면 선·표식 모두 사라짐.
- 뷰가 매 프레임 `HeroCombatant.RouteActive/RouteIndex`를 읽는다(읽기 전용, 이벤트 없음). 선 모양은 지점이 지나갈 때만 다시 계산.
- 선의 첫 점은 매 프레임 영웅의 지금 위치로 갱신하고, 이미 지난 경로 모서리는 뺀다(✅K5, 표시 전용 — sim 무관).
- 라운드 끝·TacticEdit 진입 때 전투용 선 모두 제거(편집용 표시로 교체).

## §8 검사

### §8.1 맵 검사 (`MapValidator`, 내보내기 때 + 빌드 직전 + EditMode 테스트)
| 규칙 | 등급 |
|---|---|
| `MapId` 비어 있음·중복 | Error |
| 프리팹이 Addressables에 등록돼 있지 않음 / 주소 ≠ `Maps/{MapId}` (✅QD ①) | Error |
| 맵 표 행의 `PrefabAddress`가 가리키는 프리팹이 없음, 또는 그 프리팹의 `MapAuthoring.MapId` ≠ 행 `MapId` | Error |
| 콜라이더 없음·지원 안 하는 콜라이더 | Error |
| 다각형이 볼록이 아님·점 3개 미만·9개 이상·NaN/무한 좌표·원 반지름 ≤ 0 (실행 때와 같은 `MapShape.TryCreate*`, ✅S5) | Error |
| Addressables 설정 자체가 없음(맵 0개여도, ✅R10) | Error |
| 모양이 경기장 밖으로 완전히 나감 — 부풀리지 않은 모양의 감싸는 사각형이 경기장 범위와 겹치지 않음(✅R6) | Error |
| **좌우 대칭**: 모든 모양에 X 거울 짝이 있다(꼭짓점·중심·반지름 오차 ≤ 1 sim 단위, X=0에 걸친 모양은 자기 자신이 짝) — M2 내보내기는 오른쪽 짝의 좌표를 왼쪽 짝의 **정확한 X 반전값**으로 맞춰 쓴다(오차 0, sim 거울 결과가 비트 단위로 같게, ✅재리뷰). | Error |
| **연결**: 두 배치 구역의 **모든** 빈 칸이 한 덩어리로 이어져 있다(BFS, A\*와 같은 이동 규칙 — 8방향·모서리 긁기 금지). 구역 안에 갇힌 빈 칸이 하나라도 있으면 Error(✅R1 — 그 칸에 놓인 영웅이 못 나옴) | Error |
| 배치 구역마다 빈 칸 비율 < 70% `TODO` 잠정(✅QA). 정확히 70%는 통과. 비율이 실패한 구역이 있으면 연결 검사는 건너뜀(메시지 하나) | Error |
| 적 덱 배치 좌표(X 반전 뒤)가 막힌 칸 | Warn(실행 때 옮겨짐) |
- **배치 구역 출처**(✅R7): ConstantTable `Match_PlayerZone_XMin/XMax/YMin/YMax`(생성된 `ConstantTable.json`에서 읽음), 적 구역 = X 반전. 칸이 구역 안인지 = 칸 중심 기준. 표를 읽지 못하면 기본값(−1000/−200/−700/700, `PlayerZone` 기본값과 같게 유지)으로 검사하고 Warn. 장애물 0개 맵은 유효.
- 데이터 검증기(`DataValidator`) 쪽: 새 ConstantTable 키 범위(칸 크기 > 0, 반지름 > 0, 도착 반경 > 0) + **칸 크기 ≤ 반지름 × 4/3** Error + **경기장 폭·높이 = 칸 크기의 배수** Error(§2.2, ✅S1·S2 보충). `EnemyPreset` 규칙은 삭제(표가 없어짐, §8.2로 옮김).

### §8.2 적 덱 검사 (`EnemyDeckExporter` 저장 때 + 빌드 직전 + EditMode 테스트, M6)
| 규칙 | 등급 |
|---|---|
| `Id` 중복·0 이하, 행 0개 | Error |
| 영웅 0명·6명 이상, 라인업 `HeroId`가 `Heroes`에 없음·중복 | Error |
| `HeroInfo.IsValid()` 실패, `CharacterId`·발현 성격·기본 스킬·리더 자질 Id가 해당 표에 없음 | Error |
| 역할 3축·작전 8행·팀 전술 enum 이름이 알 수 없음 | Error(작성자가 쓴 값과 다르게 도는 경우 — data-validator 기준) |
| 작전 칸 9개 이상 / 칸의 `ConditionId`·`ActionId`가 조건·행동 표에 없음 — **둘 다 0은 통과**(0 = 항상·없음, 화면의 "없음" 칸·빈 칸 채우기, ✅M6-G9a) (✅M6-G9 — 게임은 조용히 "없음"으로 돌려 쓴 사람 의도와 다름) | Error |
| `LeaderHeroId`가 라인업에 없음. **빈칸은 통과**(게임에서 "첫 영웅", 결과가 어긋나지 않음 — 내보내기는 항상 실제 Id를 씀, ✅M6-G8) | Error |
| 배치 좌표가 플레이어 배치 구역 밖 / 경유 지점 3개 이상·NaN·경기장 밖 | Error |
- "영웅 0명·6명 이상"은 `Heroes` 목록과 라인업(`Deck.Heroes`) **둘 다** 1~5명으로 검사한다(✅M6-G11).
- `Heroes` 목록 안의 `HeroId` 중복 = Error(✅M6-G13 — 게임은 첫 번째만 써서 두 번째 영웅이 조용히 무시됨).
- 표 밖 Error(✅M6-G14): 참조 표(캐릭터·성격·기본 스킬·리더 자질·작전 조건·작전 행동) 읽기 실패 · 빈 행·빈 영웅·빈 라인업 줄·빈 경유 지점·`Deck` 없음·`Genetic` 없음. 빈 줄은 게임이 건너뛰는 것보다 엄격하지만 손으로 쓴 실수를 잡는다. `ConstantTable` 읽기 실패는 Warn + 기본 배치 구역(§8.1 R7과 같음).
- 작전 칸 번호(`SlotIndex`) 순서는 검사하지 않는다(게임이 번호로 정렬, 내보내기는 플레이어 데이터를 그대로 복사).
- 내보내기 때 `EnemyDeckTable.json`이 없으면 내보내기 실패, 새 파일을 만들지 않는다(✅M6-G10 — 표가 없으면 다른 곳에서도 모두 Error).
- `InUse`는 검사하지 않는다(✅M6-G5).
- 조건이 있고 행동이 "없음"(`ConditionId ≠ 0`, `ActionId = 0`)인 칸은 **통과**(✅M6-G9b): 게임은 쓴 그대로 아무것도 하지 않고, 덱 편집 화면에서 정상적으로 만들 수 있다. 데이터 검증기의 클래스 기본 작전 표 규칙(같은 경우 Error — 손으로 쓰는 표의 실수 방지)과 **의도적으로 다르다**.
- data-validator ⏸Q3(프리셋 좌표 범위)는 이 표의 "배치 구역 밖 = Error"로 닫는다.

## §9 꾸미기 · 가림 · 로비 (M5b)

### §9.1 에셋 반입 · 장애물 프리팹 (✅N1·N2)
- **팩 = Forest Nature + Medieval Hexagon 두 개만**(✅N1). Dungeon·BlockBits는 가져오지 않는다(스타일 섞임·아틀라스 수). `D:\Download\KayKit_*.zip`의 `fbx(unity)`에서 **쓰는 FBX만** → `Assets/_Project/Art/Environment/KayKit/Forest/`·`.../Hexagon/` + 각 팩 아틀라스(`forest_texture.png`, `hexagons_medieval.png`). Hexagon은 하위 폴더 `Props/`·`Nature/`·`Tiles/`·`Buildings/`로 나누고, FBX 가져오기 머티리얼이 **같은 폴더의 텍스처만** 찾으므로 아틀라스를 각 하위 폴더에 1장씩 + `Hexagon/` 바로 아래 기준 1장(디더 머티리얼이 참조)을 둔다(✅P4, 캐릭터 `Characters/KayKit/*`와 같은 방식, 15KB). `.fbx`·`.png`는 이미 LFS(`.gitattributes` 변경 없음). 반입 목록은 M5b 착수 때 표로 보여 주고 승인 후 복사.
- 머티리얼: KayKit FBX 가져오기 머티리얼(URP Lit 불투명, 캐릭터 모델과 같은 가져오기 설정)을 그대로 쓴다. 평소 그림은 손대지 않음.
- 장애물 프리팹 → `Assets/_Project/Art/Maps/Obstacles/`, 맵 프리팹 → `Assets/_Project/Art/Maps/`(Addressable, 주소 `Maps/{MapId}`, 지금 그대로).
- **장애물 프리팹 = 코드 생성**(✅N2) — 메뉴 `FantasyManager/Map/Build Obstacle Prefabs`(batchmode `-executeMethod FantasyManager.Editor.Map.ObstaclePrefabBuilder.BuildAll`). M3에서 확정한 발자국을 손으로 옮겨 적다 틀리면 측정 결과가 깨지므로 **이번 회색 상자 → 꾸민 맵 전환 1회용**이다. 앞으로의 새 맵은 디자이너가 이 프리팹들을 부품으로 끌어다 처음부터 만든다(§9.5).
  1. `Art/Maps/Obstacles/{이름}.prefab` 생성: root = `MapObstacle` + `FadeOnOcclude`(§9.2) + 발자국 콜라이더 1개(회색 상자와 **같은 종류·같은 XZ 크기**, 높이 = 메시 높이). 자식 `Visual` = KayKit 메시 인스턴스(콜라이더 없음).
  2. 메시 맞추기: 메시의 XZ 감싸는 상자가 발자국 안에 들어가는 **균일 축척**(작은 쪽 비율). 긴 발자국(성벽·울타리)은 같은 메시를 길이 방향으로 이어 붙여 채운다(조각 수 = 반올림(발자국 길이 / 조각 길이), 각 조각 축척 동일). 그림이 발자국보다 조금 작은 것은 허용 — 어느 축이든 90% 미만이면 Warn(영웅이 보이지 않는 벽에 멈춘 것처럼 보임 → 사용자가 자식 메시를 고침).
     - **원 발자국**(✅P1): 감싸는 상자의 긴 변을 지름(2r)에 맞춘다(상자 모서리가 원 밖으로 조금 나가는 것 허용 — sim은 콜라이더만 읽음). 90% 판정도 긴 변 / 지름.
     - **방향**(✅P2): 메시의 XZ 긴 축이 발자국 긴 축과 다르면 `Visual`을 Y축 90° 돌린 뒤 맞추고 이어 붙인다. 메시 여러 개로 된 그림(나무 무리, 상자 더미)은 묶음 전체의 감싸는 상자를 한 덩어리로 보고 같은 규칙.
  3. 맵 프리팹 교체: 회색 상자 장애물(Cube·Cylinder + `MapObstacle`)마다 같은 위치·회전의 장애물 프리팹 **중첩 인스턴스**로 바꾼다. 발자국 크기는 프리팹 안에 들어 있으므로 인스턴스 축척 = 1(회색 상자는 축척이 곧 발자국이었음).
  4. 끝에 `Export All Maps` → **`MapTable.json`이 바뀌면 실패로 보고**(Console Error + 바뀐 행). 바뀌지 않음 = M3 측정이 그대로 유효하다는 증거.
  5. 이미 있는 장애물 프리팹은 덮어쓰지 않는다(Log). 맵 프리팹에 회색 상자가 남아 있지 않으면 3은 건너뜀 → 다시 실행해도 사람이 고친 것을 지우지 않음.
- 장애물 목록(그림 메시는 `TODO` 잠정 — 구현 때 실제 모양을 보고 고르고, 사용자가 나중에 자식 메시를 바꿀 수 있음):

  | 프리팹 | 발자국(회색 상자, §5.4) | 그림(팩) |
  |---|---|---|
  | `Obs_BoulderLarge` | 원 r110 | 큰 바위 `Rock_1_*`(Forest) |
  | `Obs_RockCluster` | 원 r70 | 바위 묶음 `Rock_2_*`·`Rock_3_*`(Forest) |
  | `Obs_TreeCluster` | 원 r60 | 나무 2~3그루 `Tree_*`(Forest) |
  | `Obs_LogPile` | 사각 160×80 | 통나무 더미 `resource_lumber`(Hexagon) |
  | `Obs_WallSegment` | 사각 60×400 | 성벽 `wall_straight`(Hexagon) 이어 붙임 |
  | `Obs_CrateStack` | 사각 100×100 | 상자 `crate_A_big`·`crate_B_small`(Hexagon) |
  | `Obs_Fence` | 사각 250×40 | 울타리 `fence_wood_straight`(Hexagon) 이어 붙임 |

  같은 발자국을 쓰는 장애물(거울 짝 등)은 같은 프리팹을 쓴다. 회전은 인스턴스가 가진다(통나무 30°, 오른쪽 짝은 반전 회전).
- **손 꾸미기**(사용자, Prefab Mode): 맵 프리팹에 바닥(풀 재질 판 또는 Hexagon `hex_grass` 타일)·풀·덤불·자갈·경기장 바깥 나무·언덕 같은 **`MapObstacle` 없는 장식**을 자유롭게 추가 — JSON·sim에 영향 없음. 장애물을 옮기거나 크기를 바꾸면 JSON이 바뀐다(밸런스 변경 — 저장 때 자동 내보내기·검사, 커밋 훅). 장식에 콜라이더를 달아도 `MapObstacle` 계층 밖이면 내보내기와 무관(§5.1 세는 콜라이더 규칙).
- 회색 상자 바닥 판(Plane)은 남겨 둔다 — 사용자가 꾸민 바닥으로 바꿀 때 지운다.
- **맵 배경 = 코드 초안**(✅Q17, 2026-12-04): 바닥도 배경이다(sim은 장애물만 읽음). `BackdropBuilder`(메뉴 `Build Backdrops`)가 맵 프리팹마다 자식 **`Backdrop`** 하나를 만든다 — 경기장 안팎 전체 `hex_grass` 바닥(x ±30·z −16~30) + 둘레 장식. 맵 프리팹의 다른 것(장애물·`MapLighting`·사용자 장식)은 건드리지 않고, 다시 실행하면 `Backdrop`과 옛 바닥 `Floor`(회색 상자 판 또는 사용자가 손으로 깐 타일 묶음)만 지우고 새로 만든다. 끝에 `Export All Maps` → `MapTable.json`이 바뀌면 실패로 보고(장애물 빌더와 같은 확인).
  | 맵 | 뒤(+Z, z ≥ 9.5) | 양옆(\|x\| ≥ 13.5) | 카메라 쪽(−Z, z ≤ −9) |
  |---|---|---|---|
  | Forest "숲속 공터" | 빽빽한 나무 띠 + 먼 언덕 | 나무·바위 무리 | 덤불·풀·자갈만 |
  | Fortress "성채 앞 들판" | 성 + 탑 + 성벽 줄 | 천막·깃발·무기대·과녁·나무 | 덤불·풀만 |
  - 배치 = 코드 표 + 고정 시드 흩뿌리기(에디터 전용, sim 무관), 경기장 안(±11·±7 + 1m)에는 바닥만. 값은 모두 `TODO` 잠정.

### §9.2 가림 반투명 — 디더 (✅design Q8, ✅Q6)
- **방식 = 가릴 때만 디더 머티리얼로 교체**(✅Q6). 평소에는 KayKit 기본 Lit(불투명), 가리는 동안만 같은 아틀라스를 쓰는 디더 머티리얼로 렌더러의 머티리얼 칸을 바꾼다. 이유: 투명 머티리얼은 나무처럼 겹친 메시의 뒷면이 비쳐 보이고, URP 투명 표면은 그림자를 드리우지 않아 가리는 순간 그림자가 사라진다. 디더는 불투명이라 깊이·그림자가 유지된다. 대가 = 점 무늬가 보임, 알파 클립 비용(가린 물체에만).
- **셰이더 = Shader Graph `SG_DitherFade`** — `.shadergraph`는 텍스트로 안전하게 쓰기 어려워 **사용자가 빌드 시트대로 만든다**(약 10분):
  ```
  Assets/_Project/Art/Shaders/SG_DitherFade.shadergraph   (Create > Shader Graph > URP > Lit Shader Graph)
  Graph Settings: Surface = Opaque, Alpha Clipping = ON, Cast Shadows = ON
  Blackboard:
    _BaseMap  (Texture2D, Reference "_BaseMap")
    _Fade     (Float, Slider 0..1, Default 0.4, Reference "_Fade")   ← 1 = 완전 불투명
  Nodes:
    Sample Texture 2D (Texture = _BaseMap) ── RGBA ──▶ Fragment.Base Color
    Dither (In = _Fade, Screen Position = 기본) ── Out ──▶ Fragment.Alpha
    Fragment.Alpha Clip Threshold = 0
    Fragment.Smoothness = 0, Metallic = 0   (KayKit 기본 Lit과 비슷하게, TODO Play Mode 비교)
  ```
  만든 뒤 알려 주면 디더 머티리얼 2개(`Art/Materials/M_DitherFade_Forest.mat`·`M_DitherFade_Hexagon.mat`, `_BaseMap` = 각 아틀라스, `_Fade` 0.4 `TODO` 잠정)를 Claude가 텍스트로 쓴다(그래프 `.meta`의 GUID 참조).
- **`FadeOnOcclude`**(장애물 프리팹 root, 장식에도 붙일 수 있음): `[SerializeField] Material _fadeMaterial`(빌더가 팩에 맞춰 채움). `Awake`에서 자식 렌더러와 원래 `sharedMaterials`를 캐시. `SetFaded(bool)` = 모든 머티리얼 칸을 `_fadeMaterial`로 / 원래대로(이미 그 상태면 아무것도 안 함). `_fadeMaterial`이 비면 Warn 1회 후 아무것도 안 함. 가림 판정은 **캐시한 렌더러의 월드 바운드**(`Renderer.bounds`, 꺼진 렌더러·비활성 GameObject 제외)로 한다(✅Q13) — 콜라이더 불필요, 장식은 `FadeOnOcclude`만 달면 됨. 발자국 콜라이더는 sim용이라 그림보다 작거나(원 = 공 모양 캡슐) 낮아 가림을 놓치므로 쓰지 않는다.
- **`OcclusionFader`**(Match 씬, 맵 로드 성공 때 `MatchLauncher`가 붙임 — 씬 배치 없음, 맵 0개면 붙이지 않음):
  - 시작 때 맵 인스턴스 아래 `FadeOnOcclude`를 목록으로 모은다(이후 `GetComponent` 없음).
  - **10Hz**(0.1초 누적, 매 프레임 아님): 카메라 = `Camera.main`(편성·전투 카메라 모두 같은 Main Camera + Cinemachine Brain). 대상점마다 카메라 → 대상점 직선(`Ray`, 길이 = 거리)을 각 `FadeOnOcclude`의 렌더러 바운드에 `Bounds.IntersectRay`로 검사(물리 레이캐스트 없음) → 하나라도 거리 안에서 만나면 그 `FadeOnOcclude`의 "마지막으로 가린 시각" 갱신·페이드. 바운드는 매 검사 때 렌더러에서 읽는다(할당 없음, ✅Q13).
  - 되돌림: 마지막으로 가린 뒤 **0.3초**(`TODO` 잠정) 지나면 `SetFaded(false)`.
  - **대상점**: 전투·TacticEdit = 살아 있는 영웅 `HeroView` 위치 + 위로 1.2m(`TODO` 잠정, 머리 높이); 편성(Formation) = 편성 무대 폰 위치 + 1.2m. `MatchLauncher`가 `CollectTargets(List<Vector3>)` 콜백으로 넘긴다(상태로 고름, 새 `FormationStage.CollectPawnPositions(List<Vector3>)` 사용). 버퍼 재사용, 할당 없음.
  - 대상 0개·카메라 null = 그 틱 건너뜀(가려진 것은 0.3초 뒤 되돌아감).
  - 표시 전용(sim 무관). 이벤트 구독 없음(상태 읽기) → 구독 해제 문제 없음. 씬과 함께 사라짐 — 공유 머티리얼 자체를 바꾸지 않고 렌더러의 칸만 바꾸므로 정리할 것 없음.
- 로비에는 붙이지 않는다(배경이 카메라와 무대 사이에 오지 않는 배치, §9.3).
- 서서히 사라짐·나타남 연출은 하지 않는다(즉시 교체) — ⏸Q12.

### §9.3 로비 배경 (✅N3 → ✅Q15)
- **코드로 초안 생성 → 사용자가 손으로 다듬기**(✅Q15, 2026-12-04). 메뉴 `FantasyManager/Map/Build Backdrops`(batchmode `-executeMethod FantasyManager.Editor.Map.BackdropBuilder.BuildAll`)이 Hexagon·Forest 에셋으로 두 프리팹을 만든다. 로비에서 항상 보이므로 Addressables 불필요, 씬 참조.
  | 프리팹 | 놓는 곳 | 비우는 곳 | 배치 |
  |---|---|---|---|
  | `Art/Maps/StageBackdrop.prefab` | Lobby 씬 편성 무대 `FormationStage` 위치(로컬 원점 = 경기장 중심) | 경기장 22×14m + 1m 안은 바닥만, 카메라 쪽(−Z) 높은 것 금지 | **경기장 안까지 `hex_grass` 바닥**(사용자가 `Ground` 아래 손으로 깐 `Floor0~4`를 대신함. 씬 배치 = `FormationStage/StageVisuals` 자식, 로컬 원점·회전 0 — 무대를 따라감. `ZoneIndicator`를 `StageVisuals`로 옮긴 뒤 `Ground`는 삭제: Lobby의 `FormationStage._ground`가 이미 비어 있어 §7.1 바닥 크기 맞추기는 건너뜀), 뒤(+Z) 건물·나무, 양옆 나무·언덕, 앞(−Z)은 덤불·풀만 |
  | `Art/Maps/VillageBackdrop.prefab` | **Lobby 씬에 놓지 않음** — 로비 메인 화면은 UI의 불투명 2D 배경(`lobby-bg`)이 3D를 가림. 다른 프로젝트용 마을 풍경(메뉴 `Export Village Backdrop Package` → `Logs/cli/VillageBackdrop.unitypackage`, `MapLighting` 등 스크립트 제외) | x ±6·z −8~12, 중앙 x ±13·z −8~16 바닥 없음 | 뒤(z 16~24) 마을 건물 줄 + 더 뒤 언덕, 양옆 나무·탑·소품, `hex_grass` 둘레 |
  - 배치 = 코드 표(위치·회전·축척, `TODO` 잠정) + 고정 시드 흩뜨리기(에디터 전용 `System.Random`, sim 무관). 건물 축척은 영웅 키(약 1.6m)에 맞춘 잠정값.
  - 같은 이름 프리팹이 있으면 **덮어쓴다**(초안 도구 — 사용자가 손으로 다듬은 뒤에는 다시 실행하지 않음. 실행 전 다이얼로그 없음, Log로 알림). 씬은 건드리지 않는다.
- 로비 조명 = `StageBackdrop` root의 `MapLighting`(`_applyOnStart` 켬, §6.3). Lobby 씬에는 Directional Light가 없으므로 **빌더가 `StageBackdrop` 안에 `Sun`(Directional Light, 부드러운 그림자)을 만들어 `_mainLight`에 연결**한다(✅Q16) — 씬 작업 없음, 로비 메인 화면도 같은 빛을 받음. `VillageBackdrop`에는 `MapLighting`·빛 없음.
- 사용자 작업: `StageBackdrop`을 `StageVisuals` 아래 로컬 (0,0,0)에 놓기 + `ZoneIndicator`를 `StageVisuals`로 옮기고 `Ground`(+`Floor0~4`) 삭제 + 손 다듬기.

### §9.4 사용자 Editor 작업 목록 (M5)
| 단계 | 작업 |
|---|---|
| M5a | Match 씬 `MatchLauncher`에 `_mainLight`(Directional Light)·`_defaultGround`(Ground) 끌어놓기 |
| M5b | ① 반입 목록 승인 ② `SG_DitherFade` 빌드 시트대로 만들기 ③ `Build Obstacle Prefabs` 실행(또는 Claude가 batchmode로) 뒤 맵 2개 손 꾸미기 + `MapLighting` 값 조정 ④ 로비 배경 꾸미기 ⑤ Play Mode 확인 |

### §9.5 앞으로 새 맵 만들기 (디자이너 흐름, ✅N5)
- 장애물 부품(`Art/Maps/Obstacles/`)을 끌어다 새 맵 프리팹(root `MapAuthoring` + `MapLighting`)에 자유롭게 배치 → Scene 뷰 격자(§5.3)로 막힌 칸 확인 → 저장 = 자동 내보내기·검사(§5.2·§8.1). 새 부품 = KayKit 메시 + 콜라이더 1개 + `MapObstacle` + `FadeOnOcclude`.
- 손이 많이 가는 두 곳(좌우 대칭을 손으로 맞추기, 새 맵 root·Addressable 주소 설정)은 편의 도구로 줄일 수 있다 → §15 백로그(맵 3개째 착수 전).

### §9.6 구현 분할 (✅N4)
- **M5a 맵 로드**(§6 전체 + §6.3 로비 필드): `PickMap`·`BundledJsonProvider`에 `MapTable` 등록·`MapFactory.TryCreate`(지금 `TODO(M5)`)·로드 순서·버튼 하나 팝업·`_defaultGround`·`MatchLauncher.Map` → Setup·`Build`·막힌 칸 배치(`NavGrid.NearestFreeInRect`, §6.4)·`MapLighting`·테스트. **회색 상자 맵으로 Play Mode 확인**(장애물 우회 선·스냅 — §4.5에서 미룬 화면 확인). 모델: **Opus**(적 배치 옮기기·맵 고르기가 sim 입력 = 결정성).
- **M5b 꾸미기**(§9.1~§9.3): 반입·`ObstaclePrefabBuilder`·`FadeOnOcclude`·`OcclusionFader`·디더 머티리얼·테스트. 모델: Sonnet(잘 정해진 에디터·뷰 작업). 빌더의 "JSON 동일"은 반드시 실행 결과로 보고.

## §10 적 프리셋 확장 — 적 덱 스냅샷 (M6, ✅QC)

### §10.1 내보내기 도구 (에디터 전용, ✅M6-D2)
- **에디터 창** 메뉴 `FantasyManager/Map/Export Enemy Deck`(`EnemyDeckExportWindow`, Editor asmdef) — `FantasyManager/Save Tools`(`SaveToolsWindow`)와 같은 방식. 게임 UI(DeckEdit 화면·UXML)는 바꾸지 않고, 게임 코드와의 연결 칸(`DevHooks`)도 두지 않는다.
- 입력 = **세이브 파일**(`SaveBackupStore.ForCurrentProject().SavePath`, 게임과 같은 `JsonUtility` 읽기). 세이브에 덱 프리셋(라인업·배치·작전·경유 지점)과 영웅(`HeroInfo`, 유전 포함)이 둘 다 있으므로 창 혼자 스냅샷을 만든다. Edit 상태·Play 중 모두 동작(게임이 바뀔 때마다 저장하므로 파일이 최신). 세이브 없음·읽기 실패 = 창에 안내, 버튼 끔.
- 창 구성: 세이브 경로(읽기 전용) · 덱 프리셋 드롭다운(`InUse` 슬롯만, "N번 — 영웅 이름들(명 수)") · 이름 입력 칸 · `[내보내기]` · 결과 줄(성공 "적 덱 N 추가" / 실패 이유).
  ```
  ┌ Export Enemy Deck ─────────────────────┐
  │ 세이브: C:/…/save.json                   │
  │ 덱 프리셋: [▼ 2번 — 리나·그라르·…(5명)]   │
  │ 이름: [좌측 우회        ]                │
  │                         [내보내기]       │
  │ ✔ 적 덱 13 추가 (EnemyDeckTable.json)    │
  └──────────────────────────────────────────┘
  ```
- 라인업 고르기 = **매치 조립과 같은 함수**(`MatchAssembler.SelectLineup` 규칙, ✅M6-G12): 세이브 영웅 목록에 없는 `HeroId`·같은 영웅 두 번째 줄은 빼고, 앞 5명까지만 — 적 덱 = 플레이어가 실제로 싸운 그대로. 뺀 내용은 결과 줄에 적는다. 남은 영웅이 0명이면 실패.
- 창은 내보내기 직전 세이브를 다시 읽는다. 고른 프리셋이 그사이 없어졌거나 비었으면 다른 프리셋으로 바꾸지 않고 "다시 고르세요"로 멈춘다.
- 변환(`EnemyDeckExporter`, 창과 분리된 정적 클래스 — 테스트 대상) = **통째 복사, 버리는 것 없음**(§2.4):
  | 덱 | 스냅샷 |
  |---|---|
  | 라인업 영웅들의 `HeroInfo` | `Heroes`에 깊은 복사(유전 발현·풀·리더 자질·이름·레벨), `HeroId` → `E{Id}_{k}`, 개인 필드 지움 |
  | 라인업(배치·역할 3축·작전 8행·경유 지점) | `Deck.Heroes`에 깊은 복사, `HeroId`만 바꿈. **좌표는 그대로**(뒤집지 않음) |
  | 기동·운영·리더 | `Deck.MoveTactic/OpTactic`, `Deck.LeaderHeroId`(바꾼 Id) |
- **리더 정하기**(✅M6-D3): 덱의 `LeaderHeroId`가 빈칸(= 첫 영웅)이거나 라인업에 없으면, 내보낼 때 `DeckLeaderRules.Resolve(남은 라인업 Id 순서, LeaderHeroId)`로 실제 영웅을 정해 바꾼 Id로 적는다. 그래서 §8.2 "`LeaderHeroId`가 라인업에 없음 = Error"는 그대로 둔다(손으로 쓴 행만 걸림).
- 새 `Id` = 기존 최대 + 1. `Name` = 내보낼 때 입력 칸(빈칸이면 `"Deck {Id}"`).
- 저장 순서: 표 읽기 → 행 추가 → §8.2 검사 → 통과면 `EnemyDeckTable.json` 전체 다시 쓰기(행 = `Id` 순) + 검증 결과 파일(§5.5) → 창 결과 줄 "적 덱 N 추가". 실패면 **파일을 쓰지 않고** 결과 줄에 실패 이유(Console에도 같은 내용).
- 5명 미만 덱도 그대로(빈 슬롯 없음, 라인업 길이 = 영웅 수).

### §10.2 적 팀 조립 (`MatchAssembler`)
- `PickEnemyDeck(data, matchSeed)` = 지금 `PickEnemyPreset` 규칙 그대로(`Id` 순 정렬, `seed % count`) — 맵 고르기와 독립(§6.1).
- 조립 = **플레이어 팀과 같은 길**: `BuildPlayerTeam`의 영웅 한 명 조립(`HeroInfo` + `LineupEntryData` → 전투원, 역할·작전 8행·리더 자질)을 공용 함수로 떼어 내고, 적은 그 함수를 스냅샷의 `Heroes`(영웅 찾기)·`Deck.Heroes`(라인업)로 부른다. 위치 순서(✅M6-D4) = **구역 안으로 끌어오기**(플레이어와 같은 `PlayerZone` clamp, 왼쪽 좌표 기준) → **X 반전**: 위치 (−X, Y), 경유 지점 각 (−X, Y) → 막힌 칸 옮기기(§6.4) → `WaypointRules.Normalize(…, team 1, …)`(§4.3). 검사(§8.2)가 구역 밖 좌표를 막으므로 끌어오기는 실행 중 안전망.
  - 역할 빈 축 = **클래스 기본 역할**(플레이어와 같음). 지금 CSV 적의 고정 대체값(`FallbackRole` = HoldLine/Nearest/Independent)은 쓰지 않는다(✅M6-D6 — 의도된 변경, 기존 프리셋 1·2는 세 축이 다 차 있어 영향 없음).
  - 영웅 이름 = `HeroInfo.DisplayName`(빈칸이면 캐릭터 이름 — 플레이어와 같은 대체 순서).
- 리더 = `DeckLeaderRules.Resolve(조립된 적 Id, Deck.LeaderHeroId)`(플레이어와 같은 규칙; 지금의 "LeaderSlot 범위 밖 = Warn + 첫 영웅"은 Resolve의 "없으면 첫 영웅"으로 바뀜 — 검사 §8.2가 미리 막으므로 실행 중에는 안전망).
- 팀 전술 = `ParseTactics(Deck.MoveTactic, Deck.OpTactic)`(지금 적 프리셋과 같은 규칙: 빈칸도 Warn).
- **망가진 적 덱 = 매치 시작 실패**(✅M6-G1·G2·G3, 이유: 검사를 통과한 뒤 파일이 바뀐 것 = 변조 의심, 맵 QD와 같은 논리 — 망가진 데이터로 매치가 돌면 안 되고 v2 서버 재시뮬과도 어긋남):
  | 경우 | 판정 위치 |
  |---|---|
  | `EnemyDeckTable.json` 없음 / 읽기 실패(파싱 실패·null) / `Id` 중복 | `BundledJsonProvider` 로드 때 — Error 로그 + `IEnemyDeckTableStatus.EnemyDeckTableBroken = true`(맵의 `IMapTableStatus`와 같은 방식, 게임 데이터 `IsLoaded`는 막지 않음) |
  | 고른 덱(`PickEnemyDeck`)의 라인업에서 찾을 수 있는 영웅이 0명(`Deck` 없음·라인업 빔·Id가 모두 `Heroes`에 없음) | `MatchLauncher.Start`에서 맵 고르기 **앞**(시드로 덱이 정해지므로 미리 확인 가능, 조립과 같은 라인업 고르기 함수) |
  - 둘 다 §6.2 맵 로드 실패와 **같은 팝업 경로**(→ 로비, 아무것도 소모 안 함, 맵 로드하지 않음), 문구만 다름: 제목 "매치 준비 실패", 본문 "적 덱을 불러오지 못했습니다", 버튼 "로비로". Error 로그에 덱 Id·이유.
  - 거울 대체(`BuildMirrorFallback`)는 **표가 정상인데 행이 0개**일 때만(실제 데이터는 §8.2 "행 0개 = Error"가 막으므로 가짜 데이터를 쓰는 EditMode 테스트용 안전망). `Build` 안의 "조립 결과 0명 → 거울" 분기도 안전망으로 남긴다(정상 흐름에서는 위 확인이 먼저 막음).
- **검사가 막는 세부는 실행 중 안전망만**(✅M6-G4·G6·G7): 라인업 영웅 일부만 못 찾음 = 그 영웅 건너뛰기 + Warn(플레이어와 같음) · 6명 이상 = 앞 5명 + Warn · 좌표 NaN = 플레이어와 같이 clamp에 맡김. 모두 §8.2 Error라 정상 데이터에서는 일어나지 않는다. Setup 미리보기는 못 찾은 영웅을 조용히 건너뛴다(Warn은 조립이 한 번).
- `DeckPresetData.InUse`는 적 덱에서 무시(✅M6-G5, §2.4).
- Setup 적 미리보기(`FormationStage.SpawnEnemyPreviews`·`PawnRoster.Collect`)도 `EnemyDeckData`를 받는다(캐릭터 = `HeroInfo.Genetic.CharacterId`, Id = 조립과 같은 `E{Id}_{k}`). 위치는 **조립과 같은 함수**로 끌어오기 → X 반전 → 막힌 칸 옮기기(✅M6-D4, 미리보기 = 실제 — M5a-Q1). 영웅 찾기에 실패한 라인업 줄은 조립처럼 건너뛴다.
- v2 방어 덱: 서버가 이 `EnemyDeckData`와 같은 형식으로 저장하고 내려주면 같은 조립 함수로 쓴다(§15).

### §10.3 기존 CSV 표 없애기
- `EnemyPresetTable.csv`·`EnemyPresetTable.json`·`EnemyPresetData`·`CsvToJsonImporter`의 변환·`DataValidator`의 `EnemyPreset` 규칙·`BundledJsonProvider` 등록을 지운다(M6). CSV를 지우면 데이터 검증 훅의 CSV 해시 집합이 바뀌므로 `ConvertAll`을 한 번 다시 돌린다.
- **기존 프리셋 1·2 옮기기**: 같은 `Id`로 스냅샷 행을 만든다. 영웅 = 그 캐릭터의 1세대 기본 영웅(지금 `AddEnemySlot`이 쓰는 값과 같은 발현), 라인업 = 지금 좌표를 **X 반전해 왼쪽 좌표로** 저장(조립 때 다시 뒤집혀 지금과 같은 자리), 역할 3축 = 지금 칸, 작전 8행 = 빈 목록(= 클래스 기본, 지금과 같음), 리더 = `LeaderSlot`의 영웅.
- **의도된 예외 — 구역 밖 좌표 3개**(✅M6-D1): 프리셋 1 슬롯 2(X 1100)·프리셋 2 슬롯 3·4(X 1100)는 배치 구역(|X| 200~1000) 밖이다. 옮길 때 **X = 1000**(왼쪽 좌표 −1000)으로 저장한다 — 플레이어 길의 끌어오기가 어차피 그렇게 하고, §8.2 "구역 밖 = Error"도 통과한다. 이 3명은 지금보다 100 앞에서 시작한다. 대안(적만 구역 검사 해제)은 "플레이어와 같은 길"·v2 방어 덱 형식과 어긋나 기각.
- 동작이 같은지 테스트로 확인: 옮기기 전 커밋의 조립 결과(전투원 능력치·스킬·역할·위치·리더·팀 전술)와 옮긴 뒤가 같다(`EnemyDeck_ConvertedMatchesOldPresets`, 기대값은 **CSV를 지우기 전에** 지금 코드로 뽑아 고정). 단 위 3명의 X 기대값은 1000(예외를 테스트 안에 주석으로 적음).
- 이름이 `EnemyPreset`인 다른 spec 문단(enemy-preset · data-validator · static-data-pipeline · team-tactics · deck-leader 등)은 M6에서 enemy-preset spec 맨 위에 "§10으로 대체" 안내를 달고, 나머지는 다음에 그 파일을 고칠 때 맞춘다(CLAUDE.md 규칙 이전 방침).

### §10.4 초안 10개
- 성격(역할·전술·경유 지점·캐릭터 조합으로 가름): 돌진 강행군 / 방진 거북이 / 원딜 카이팅 / 좌측 우회 / 우측 우회 / 양 갈래 협공 / 힐러 보존 / 일점사 저격 / 리더 집중 보호 / 혼성 균형.
- Claude가 `EnemyDeckTable.json`에 초안 행을 직접 쓴다(영웅 = 1세대 기본 영웅, Id 3~12). 메뉴 `Validate Generated Data`를 통과해야 커밋된다(§5.5).
- 사용자는 실제 영웅(유전 발현 포함)으로 비슷한 덱을 만들어 내보내기로 새 행을 추가하고, 마음에 드는 쪽을 남긴다(지우기 = 행 삭제 후 검증 메뉴).

### §10.5 측정 (M6d)
> **이 단계에서 막는 것: 없음.** (design Q11 2026-12-09 사용자 "기준 변경")

- **목적**: 적 덱은 유저도 똑같이 짤 수 있는 덱이다. 그래서 덱의 세기를 깎아 맞추지 않고, **플레이어가 이길 방법(카운터)이 있는지**를 본다(✅design Q11). 카운터가 없는 덱은 덱이 아니라 게임 밸런스(전술·캐릭터 수치) 문제다. M3에서 미룬 ⏸QM4(Fortress 수비 유리)가 맵 문제인지도 함께 본다.
- **플레이어 쪽**: 시작 팀 = `CharacterTable` 앞 5명(그라르·리나·칼·시인·엘렌 — 클래스 하나씩) 1세대 기본 영웅, 배치 = `LineupDefaults.AutoFill`, 역할·작전 칸 = 클래스 기본. 팀 전술 = **15조합 전부**(기동 3 × 운영 5, M3-2와 같음). 구성(캐릭터·배치)은 바꾸지 않는다 — 구성까지 바꿔 보는 것은 전술만으로 카운터가 없는 덱이 나올 때 사용자와 정한다(2026-12-09 정함: 카운터 없던 덱만 구성 4개로 다시 잼 = 3차, 구성까지 바꿔 이기면 "카운터 있음(구성 변경 필요)").
- **도구**: `MapTerrainExperiment`의 `[Explicit]` 테스트 `M6_EnemyDecks`(회귀 테스트 아님) — M3-2와 같은 길(`MatchAssembler.Build`에 맵도 넘김 = 막힌 칸 시작을 실제 매치처럼 옮김, 커밋된 `MapTable.json`·`EnemyDeckTable.json`, 실제 매치 구조 `MaxRounds` 3 × 60초). 적 덱은 실제 `PickEnemyDeck`으로 그 덱이 뽑히는 시드만 쓴다(`seed = 기준 + k × 덱 수 + 덱 순번`, 기준 = 1000 이상인 덱 수의 가장 작은 배수 — 덱 12개면 1008. M3-2의 `1000`은 덱 2개라 맞았지만 12개에서는 다른 덱이 뽑힘. 측정이 첫 시드마다 뽑힌 덱을 확인한다). 보고서 `Logs/cli/map-m6.md`. sim·데이터 코드는 바꾸지 않는다.
- **칸 수**: 적 덱 12 × 맵 2(`Forest`·`Fortress`) × 전술 15 × 시드 300 = **108,000판**, 판당 약 13ms(1차 측정) → 약 **25분**(batchmode 백그라운드). 열린 맵은 이번에 돌리지 않는다(1차 측정에 참고값이 있음). 실행 전에 덱 수를 다시 세서 알린다.
- **보고 항목**(덱 × 맵마다): **가장 좋은 대응**(전술 조합·승률) · 기본 전술(`ForcedMarch`·`FocusFire`) 승률 = 이 덱이 얼마나 센지 참고값 · 가장 나쁜 대응 · 15조합 평균 · 2R 전멸 비율·평균 길이. 부록 = 덱 × 전술 15 전체 표(맵별).
- **판정**(✅design Q11):
  | 결과 | 판정 |
  |---|---|
  | `Forest`·`Fortress` 둘 다 가장 좋은 대응 ≥ 50% | ✅ 카운터 있음 |
  | 한 맵이라도 가장 좋은 대응 < 50% | ❗ **카운터 없음** → 밸런스 과제로 기록 |
  | 두 맵 모두 15조합 전부 ≥ 70% | ⚠ **너무 약함**(어떤 전술로도 쉽게 이김 → 그 덱의 전술·구성은 쓸 이유가 없음) → 밸런스 과제로 기록 |
  - 15조합 중 최댓값은 잡음 때문에 실제보다 몇 %p 높게 나오기 쉽다(시드 300 잡음 ±6%p). 그래서 가장 좋은 대응이 50~56%면 "경계"로 따로 표시한다(판정은 위 표 그대로).
- **불합격이면**: 덱은 고치지 않는다(초안 = 다양한 상대 샘플). 결과를 progress "막힘 / 미해결"에 `[v2]` 밸런스 과제로 남기고(어느 덱·어느 맵·무엇이 지나친지), 원인 측정·수치 조정은 v2 밸런스 패스에서 한다. 같은 맵에서만 여러 덱이 한쪽으로 쏠리면 맵 조정(성문 폭·울타리 위치, ⏸QM4)을 연다.
- **1차 측정 기록**(2026-12-08, 판정 기준을 바꾸기 전 — 기준 덱 기본 전술 하나 × 맵 3 × 시드 300, 10,800판 2.1분): 기본 전술 승률 30~70% 안 = 1·4·5·6·8번. 너무 셈 = 10 일점사 저격(Forest 0% · Fortress 0%)·3 돌진 강행군(14·2)·7 우측 우회(6·12)·12 혼성 균형(29·34)·2 기존 프리셋 2(13·38), 너무 약함 = 9 힐러 보존(95·94)·11 리더 집중 보호(88·82). 같은 맵에서만 쏠림 없음(Fortress 방진 계열 2·4·9·11 = 38·63·94·82%) → QM4는 맵 조정 불필요. 비용: 판당 열린 6.0 · Forest 13.7 · Fortress 13.1ms, 틱당 A* 최대 10.
- **2차 측정 — 전술만 바꿈**(2026-12-09, `M6_EnemyDecks`, 108,000판 26.2분, `Logs/cli/map-m6.md`. 칸 = 가장 좋은 대응 Forest · Fortress): ✅ 1(61·70) · 4(67·73) · 5(86·83) · 6(77·76) · 8(89·77) · 9(100·97) · 11(99·99), ✅경계 12(50·67). ❗카운터 없음 = **10 일점사 저격(9·4)** · **3 돌진 강행군(48·18)** · **7 우측 우회(27·39)** · **2 기존 프리셋 2(24·78, Forest만)**. ⚠너무 약함 = 없음(9·11은 평균 79~95%지만 Fortress 방진·보존 대응에서 지는 칸이 있어 조건에 안 걸림). 가장 좋은 대응은 24칸 중 19칸이 폭발 조합. 비용: 판당 Forest 13.9 · Fortress 13.5ms, 틱당 A* 최대 10.
- **3차 측정 — 구성도 바꿈**(2026-12-09, `M6_Compositions`, 카운터 없던 2·3·7·10 × 구성 5개(시작 팀 = 대조군, 2차와 같은 값 확인), 180,000판 40.1분, `Logs/cli/map-m6-comp.md`): 넷 다 **카운터 있음(구성 변경 필요)** — 근접 위주 구성이 답. 근접 5인(그라르·브론·시인·세라·그라르, 같은 캐릭터 중복) = 10(64·80) · 3(91·58) · 7(98·93), 2는 Forest 근접 5인 80 · Fortress 시작 팀 78(한 구성으로 두 맵 = 근접 4+힐러 78·68). 중복 없는 근접 4+힐러만 보면 10 Forest 41 · 3 Fortress 47로 두 칸이 50% 미만 → 같은 캐릭터 중복을 허용하는지에 따라 판정이 갈린다. 원거리·힐러 위주 구성(전사2+힐러2+궁수, 도적2+원딜2+힐러)은 이 덱들에 3~68%.
- **4차 측정 — 원거리·힐러 후열 배치**(2026-12-09, `M6_BackLine`, 궁수·마법사·힐러만 X −1000, 180,000판 약 46분, `Logs/cli/map-m6-back.md`): 시작 팀 후열 × 12덱 = 카운터 있는 덱 8개 → 3개(5·8·9)로 줄어 앞줄 배치보다 크게 나쁨(예: 6번 77·76 → 14·25). 방진·일점사도 함께 떨어짐(1번 45·43 → 13·17). 추정(미확인): 앞줄과 후열이 800 벌어져 근접이 먼저 혼자 부딪힘.
- **5차 측정 — 전원 원거리 구석 배치**(2026-12-09, `M6_RangedCorner`, 폭발 쓰는 적 덱 6·12만, 구성 2개(딜러4+힐러 = 리나·리나·칼·칼·엘렌, 궁2마1힐2 = 리나·칼·엘렌·이네스·리나) × 앞줄 / ±Y 구석(X −1000, Y ±700 모서리에 130 간격), 108,000판 26.0분, `Logs/cli/map-m6-corner.md`): 전부 50% 미만, 최고 = 딜러4+힐러 −Y 구석 6번 Forest 46%. 방진·일점사 최고 27%. 사용자 가설("구석이면 적 폭발 15초 동안 맞는 일이 적다")은 이번 측정에서 확인 안 됨 — 지는 원인은 폭발 창보다 앞줄 부재로 보임(추정: 근접이 닿으면 못 버팀, 구석에서 후퇴 역할이 카이팅할 곳이 없음; 첫 교전 시각은 재지 않음).
- **결론**: 12개 덱 모두 카운터 있음(2·3·7·10은 구성 변경 필요, 12는 경계) → 덱은 그대로 둔다. 맵 조정 불필요(⏸QM4 → ✅ 닫음, §16.6). 밸런스 신호 3개(도적 + 공격 전술 덱 상대로 원거리 구성 무력 · 대응 전술의 폭발 쏠림 · 원거리 전용 구성의 생존 수단 부족)는 progress "막힘 / 미해결"의 `[v2]` 밸런스 과제로 넘긴다.
- ⏸ **QM3 전술 효과 지표**(team-tactics A1~A5를 맵마다)는 이번에도 돌리지 않는다. 다시 볼 시점 = v2 밸런스 패스.

## §11 테스트 (EditMode)
| 테스트 | 확인 |
|---|---|
| `OpenMap_BitIdentical` | `map == null`·장애물 0인 맵으로 기존 골든 매치(`MeleeGoldenTests` 등) 결과가 그대로 |
| `NavGrid_BlockedCells` | 원·다각형·부풀리기 경계(정확히 `R`이면 막힘, `<=`) |
| `NavGrid_NearestFree_FixedOrder` | 원래 점에 가장 가까운 칸 우선, 거리 동률이면 고정 순서 |
| `NavGrid_NearestFree_Mirrored` | 대칭 맵에서 팀 0의 점 p와 팀 1의 거울 점 → 서로 거울인 칸(S2) |
| `Pathfinder_MirroredTie` | 길이가 같은 두 길 → 팀 0과 팀 1이 거울 경로(S2) |
| `Push_TieMirrored` | 사각 안 위·옆 동률 → 위·아래 면 우선, 거울 위치 두 영웅이 거울 결과 / 원 중심 = +Y(S3·S6) |
| `Path_GoalClampedOnObstacleMap` | 경기장 밖 측면 목표 → 끌어온 점으로 검사·이동, 열린 맵은 v1 그대로(S4) |
| `Segment_ExcludesEndpointCells` | 바위에 붙은 영웅이 멀어지는 직선 = 열림(A\* 0회), 얇은 벽 건너 직선 = 막힘(S1) |
| `DataValidator_CellSizeBound` | 칸 크기 > R × 4/3 → Error(S1) |
| `SimMap_SharedAcrossRounds` | 같은 `SimMap`으로 sim 두 개를 차례로 돌려도 각각 단독 실행과 같은 결과 |
| `PathFollower_RepathTriggers` | 목표 칸 변경·라운드 첫 이동·`Dirty`(밀어내기·뒷걸음) 각각에서 다시 찾기, 한 틱 여러 코너 |
| `Pathfinder_GoesAround` | 벽 하나 → 우회 경로, 모서리 긁기 없음 |
| `Pathfinder_Deterministic` | 같은 입력 100회 같은 경로 |
| `Pathfinder_Unreachable_FallsBack` | 분리된 목표 → 실패 → 직선 + 밀어내기 |
| `Smoother_StraightWhenClear` | 직선이 열려 있으면 A\* 호출 0회(카운터) |
| `Push_OutOfObstacle` | 안으로 들어간 영웅이 바깥으로, 겹친 모양 |
| `Route_ArrivesThenNormalAi` | ① → ② → 해제, 도착 틱 다음부터 역할 이동 |
| `Route_NotCancelledByHit` | 맞아도 해제 안 됨 |
| `Route_AttacksWhileMoving` | 경로 중 사거리 안 적 공격 |
| `Route_MoveLockPauses` | 공격 직후 잠금 동안 경로 멈춤 |
| `Route_ClearedNextRound` | Pending을 다시 안 채우면 2라운드 경로 없음 |
| `Waypoint_Normalize` | NaN·3개·경계 밖·막힌 칸 |
| `Waypoint_InflatedRimSnapsToCellCentre` | 열린 칸이지만 부풀린 가장자리 안인 지점 → 그 칸 중심, 경로로 실제 도착(J1) |
| `MatchController_WaypointFlow` | TacticEdit 진입 때 draft 지점 비움 · 쓰러진 영웅 Pending 비움 · 프리셋 불변(J4) |
| `PickMap_IndependentOfPreset` | 시드 0~999에서 맵 × 적 덱 조합이 모두 나옴 |
| `MapExport_RoundTrip` | 회색 상자 프리팹 → JSON → `SimMap` → 같은 막힌 칸 |
| `MapValidator_Rules` | §8.1 각 규칙(Addressable 미등록·`MapId` 불일치 포함) |
| `MapTable_UpToDate` | 맵 프리팹을 다시 내보낸 결과 = 커밋된 `MapTable.json` |
| `EnemyDeck_MirroredAtAssembly` | 왼쪽 좌표 스냅샷 → 적 위치·경유 지점 X 반전, 막힌 칸 옮김 |
| `EnemyDeck_SameBuildAsPlayer` | 같은 `HeroInfo`+라인업을 플레이어로/적으로 조립 → 위치 부호만 다르고 능력치·스킬·작전 8행·리더 자질 같음 |
| `EnemyDeck_ConvertedMatchesOldPresets` | 옮긴 프리셋 1·2 = 옮기기 전 조립 결과(§10.3) |
| `EnemyDeckValidator_Rules` | §8.2 각 규칙 |
| `MapLoadFailure_ReturnsToLobby` | 로드 실패·`MapId` 불일치 → `EnterFormation` 안 부름, 로비 요청 1회(`SceneFlow` 대역) |
| `Route_CancelledByRetreat` | 경로 중 보존 후퇴 시작 틱에 해제, 후퇴 끝난 뒤 평소 AI |
| `EnemyDeckExport_CopiesAll` | 내보내기 변환(§10.1 표): 유전·작전 8행·경유 지점 보존, Id 바꿈, 좌표 그대로 |
| `EnemyDeckExport_ResolvesLeader` | 리더 빈칸·라인업에 없는 리더 → `Resolve` 결과의 바꾼 Id로 저장(✅M6-D3) · 세이브에 없는 영웅은 빠지고 결과에 적힘 · 남은 영웅 0명 = 실패, 파일 안 씀 |
| `EnemyDeckLoadFailure_ReturnsToLobby` | (M6a, ✅M6-G) 표 없음·읽기 실패·`Id` 중복·고른 덱 영웅 0명 → `StartFailure = EnemyDeck`, 맵 고르기·`EnterFormation` 안 부름, 로비 요청 1회 · 표 정상 + 행 0개 = 거울 대체(실패 아님) |
| `EnemyDeckTable_Valid` | (M6b, ✅M6-G) 커밋된 실제 `EnemyDeckTable.json`이 §8.2 검사를 통과(맵의 `MapTable_UpToDate`와 같은 역할) |
| `EnemyDeck_PreviewMatchesAssembly` | Setup 미리보기 위치·Id = 조립 결과(끌어오기 → X 반전 → 막힌 칸, ✅M6-D4) |
| `Route_Symmetric` | 거울 배치 + 거울 경유 지점 + 대칭 맵 → 두 팀 결과 대칭 |
| `FadeOnOcclude_SwapAndRestore` | (M5b, ✅P3) `SetFaded(true)` = 모든 렌더러의 모든 칸이 디더 머티리얼, `false` = 원래 `sharedMaterials` 그대로, 같은 상태로 다시 불러도 변화 없음, `_fadeMaterial` 비면 Warn 1회·무변화. `IntersectsRay` = 렌더러 바운드 기준, 길이 안에서만, 꺼진 렌더러 제외(✅Q13) |
- M5b `OcclusionFader`(레이캐스트·카메라)는 Play Mode 확인. 빌더의 "JSON 그대로"는 실행 로그로 보고하고 이후 `MapTable_UpToDate`가 지킨다(✅P3).

## §12 시뮬레이션 (사용자 시나리오)
1. **로비 덱 편집**: 궁수 리나를 누름 → 팝업 `경로 찍기` → 무대 왼쪽 위 땅을 누름(① 생김, 직선) → 앞쪽을 누름(② 생김, 자동 종료) → 저장. 세이브 `LineupEntryData.Waypoints` 2개.
2. **매치 시작**: `MatchLauncher.Start` → seed → `PickMap` = 숲 → 프리팹 로드 → 조명 적용 → Formation → Setup 화면. 리나의 ②가 큰 바위 안 → `Normalize`로 바위 옆으로 옮겨져 보임, 선은 바위를 돌아감. ②를 끌어 바위 뒤로 옮김(draft만 바뀜, 프리셋 그대로).
3. **전투 시작**: `Build`(map = 숲) → 리나 `PendingWaypoints` = ①② → 라운드 1 sim ctor → `RouteActive`. 적(적 덱 6 "좌측 우회", 왼쪽 좌표로 저장된 것을 X 반전)도 경로 2개.
4. **라운드 1**: 리나가 ①로 걸어가며 사거리 안 적을 쏜다(경로 유지). 맞아도 계속 간다. ② 도착 → 다음 틱부터 Retreat 역할대로 카이팅. 아군 선이 흐리게 보이다 도착과 함께 사라짐. 적 좌측 우회조는 바위 왼쪽으로 돌아온다.
5. **라운드 1 끝 → TacticEdit**: draft 경유 지점 비워짐 → 화면에 지점 없음. 상대가 왼쪽으로 온 걸 보고 전사 그라르의 ①을 왼쪽 길목에 찍음 → `ApplyPlayerTactics` → 그라르 `Pending` = ①.
6. **라운드 2**: 그라르만 경로, 적은 평소 AI. → 매치 끝 → 결과 → 로비. 로비 프리셋의 리나 경유 지점은 1단계 값 그대로.
- 빈칸 점검: (2)에서 프리셋 배치 좌표 자체가 바위 안이면? → §6.4. (3)에서 맵 로드 실패면? → §6.2 팝업 → 로비(아무것도 소모 안 함). (4)에서 리나가 보존 후퇴에 들어가면? → §4.2 그 틱에 경로 해제, 복귀 뒤 평소 AI. (5)에서 쓰러진 영웅의 지점은? → 선택 불가(§7.2), Pending 안 채움.

## §13 Open Questions
> **이 단계에서 막는 것: 없음.** (QA~QE 2026-11-27 사용자 결정)

- ✅ **QA 배치 구역 안 장애물** — 허용. 막힌 칸이면 구역 안 가장 가까운 빈 자리(§6.4), 맵 검사로 구역 빈 칸 70% 이상 + 두 구역 연결(§8.1). design §3.1 정정.
- ✅ **QB 강제 행동과 경로** — 보존 후퇴가 시작되면 경로 해제, 복귀 뒤 평소 AI(§4.2). 앞으로 도발처럼 이동을 강제하는 효과도 같은 규칙(사용자).
- ✅ **QC 적 프리셋 = 덱 통째 스냅샷** — 유전·이름·작전 8행·경유 지점까지 다 기록(`EnemyDeckTable.json`, §2.4·§10). v2 방어 덱과 같은 형식. CSV `EnemyPresetTable`은 없애고 기존 2개는 같은 동작으로 옮김(사용자: "다 기록하는 게 맞다").
- ✅ **QD 맵 로드 실패** — 열린 맵으로 대신하지 않고 팝업 → 로비, 아무것도 소모 안 함(§6.2). 개발 실수는 검증 결과 파일·커밋 훅·빌드 직전 검사로 미리 막음(§5.5). 다운로드 실패는 타이틀에서 막을 일(§15). 이유: 열린 맵 대체는 어뷰징 통로 + 서버 재시뮬과 어긋남(사용자).
- ✅ **QE 세이브 schema** — 2 그대로(필드 추가뿐). design §5.4 정정.
- ✅ **M1 리뷰 S1~S6** (2026-11-27 사용자 "추천안대로"):
  - S1: 직선 검사에서 출발·도착 칸 제외 + 칸 크기 ≤ R×4/3 검증기 Error(§2.2·§3.5·§8.1).
  - S2: 빈 칸 고르기 = 원래 점에 가장 가까운 칸 → 진영 거울 순서. A\* 칸 번호 동률도 팀 1은 좌우 뒤집음(§3.3·§3.4).
  - S3: 다각형 안 밀어내기 동률 = 위·아래 면 → 자기 진영 쪽 → +Y(§3.7).
  - 보충(같은 날 사용자 결정): 벽 양쪽 두 끝이 모두 붙은 경우 = 알려진 한계 / 칸 경계 점은 팀 1 X 거울 내림 + 경기장 크기 배수 검사 / 반지름 0 = Error.
  - S4: 장애물 맵에서 목표점을 먼저 경기장 안으로 끌어옴(§3.5).
  - S5: 잘못된 장애물 = M1 경고, M5부터 맵 로드 실패. 맵 검사와 같은 검사 함수(§3.1·§6.2·§8.1).
  - S6: 원 중심 = +Y로 밀기(§3.7).
- ✅ **M2 착수 결정 G1~G6** (2026-11-30 사용자 "추천대로"):
  - G1: Editor asmdef에 `FantasyManager.Match`·`Unity.Addressables`·`Unity.Addressables.Editor` 참조 추가(§1).
  - G2: 훅 등록 = `.claude/settings.local.json`(기존 데이터 검증 훅과 같은 파일, §5.5).
  - G3: 회색 상자 맵 2개 = 코드 생성 메뉴(사용자 Editor 작업 없음), 배치 초안 좌표 §5.4(M3에서 확정).
  - G4: 없는 지키는 파일 = `sha256: ""`로 기록, 훅도 같은 규칙. 적 덱 파일이 없으면 §8.2 건너뜀(§5.5).
  - G5: 내보내기 거울 맞추기 = 왼쪽 기준 X 반전 + 자기 짝 대칭화 + 반시계·고정 시작점 정렬, 눕힌 캡슐 = Error(§5.1·§5.2).
  - G6: 프리팹 저장 훅 = `Art/Maps/` 아래 프리팹 저장이면 모두 내보내기(§5.2).
- ✅ **M2 구현·리뷰 공백 R1~R10** (2026-11-30 사용자 "추천안대로"): R1 구역 빈 칸 전부 한 덩어리(§8.1) · R2 켜진 콜라이더만 세고 안쪽 `MapObstacle` 것은 뺌(§5.1) · R3 기운 세운 캡슐 = Warn(§5.1) · R4 맵 0개 = 빈 표(§5.2) · R5 `PreferencesValue` = 꺼짐(§5.5) · R6 "완전히 나감" = 감싸는 사각형(§8.1) · R7 배치 구역 출처(§8.1) · R8 좌표 3자리 반올림(§5.2) · R9 회색 상자 재실행이 빠진 등록을 고침(§5.4) · R10 Addressables 설정 없음 = Error(§8.1).
- ✅ **M4 착수 결정 H1~H3** (2026-11-30 사용자 "추천안대로"):
  - H1: M5 전 맵 없음 → M4는 맵 받을 자리만(`MatchSetup.Map` 등, 지금 `null`), Play Mode는 열린 맵, 장애물 관련은 EditMode 테스트(§4.5). `_debugMapId` 당기기는 기각.
  - H2: `WaypointRules`는 Combat(§4.3). `IRoutePreview` 불필요 — UI가 이미 Combat 참조(§1).
  - H3: 구현 분할 = **M4a** 데이터 필드·sim 경로 상태·규칙·`Normalize`·라운드 흐름(§2.3·§4)·테스트(Opus, 결정성) → 리뷰·CLI 테스트 후 확인 → **M4b** 편집 UI·표식·경로 선(§7, Sonnet).
- ✅ **M4a 구현·리뷰 결정 J1~J4** (2026-11-30 사용자 "추천안대로"):
  - J1: 부풀린 모양 안 경유 지점 = 칸이 열렸어도 빈 칸 중심으로 옮김(§4.3 3단계·§4.2 도착 보장 문장 정정). 회귀 테스트 `Waypoint_InflatedRimSnapsToCellCentre`.
  - J2: 도착 반경 ≤ 0·NaN = 기본값(§2.2). 검증기 Error는 그대로.
  - J3: "3개 이상 Warn"은 NaN 버린 뒤 개수(§4.3 1단계).
  - J4: `MatchController` 흐름 테스트 추가(TacticEdit 진입 지점 비움·쓰러진 영웅 Pending 비움·프리셋 불변). M4b 경로 선은 `IsAlive`만(§7.4). 같은 창에서 영웅을 뺀 draft 재전송 시 옛 Pending 잔류는 화면이 늘 전체 라인업을 보내므로 그대로 둠.
- ✅ **M4b 착수 결정 K1~K6** (2026-11-30 사용자 "추천안대로"):
  - K1: 표식 = 코드 기본 도형, 선·표식 머티리얼 = `M_RouteLine.mat` + 두 씬 `[SerializeField]` 슬롯(사용자 끌어놓기 2번), 뷰는 실행 중 부착(§7.1). 대안(구역 표시 머티리얼 복사)은 숨은 결합이라 기각.
  - K2: 찍기 모드 중 다른 폰 = 종료 + 그 폰 선택, 표식 = 삭제(§7.2).
  - K3: 지점 1개면 ②부터 이어 찍기, 토스트 번호 따라감(§7.2).
  - K4: 찍기 모드 종료가 Esc 순서 맨 앞, 우클릭 새로 받음(§7.2).
  - K5: 전투 선 첫 점 = 매 프레임 영웅 위치, 지난 모서리 제거(§7.4).
  - K6: ✅ Play Mode에서 적 진영이 안 보임 확인 → M1로 해결.
- ✅ **M4b 리뷰·Play Mode 피드백 L1·L2·M1~M3** (2026-11-30 사용자):
  - L1: 찍기 모드 중 다른 영웅 폰 끌기 시작 = 모드 종료(§7.2).
  - L2: 찍기 안내 = `field-hint` 줄 문구 교체·유지(토스트 아님, §7.2).
  - M1: 편성 카메라를 경기장 전체 고정 시점 하나로 통일, 코드 계산, TacticEdit 포함, 로비 바닥 확장(§7.1). 전환 버튼안 기각("통일안으로").
  - M2: 끄는 동안 선 실시간 갱신(§7.3).
  - M3: 표식 클릭 = 팝업 열기, 삭제는 팝업 지점 칩(§7.1·§7.2). K2의 "찍기 중 표식 클릭 = 삭제"를 대체. → **M3b로 대체**.
  - M3b (2026-11-30 사용자 "× 버튼안으로"): 표식 클릭 = 표식 선택 + 표식 옆 `×`(화면 UI 버튼, 표식의 화면 위치를 따라감 — 팝업 위치 잡기와 같은 방식), `×` = 그 지점 삭제. 팝업 지점 칩은 없앰(경로 줄 = `[경로 찍기] [지우기]`). 이유: 지울 대상 옆에서 한 번에, 팝업 경유가 번거로움(§7.1·§7.2).
  - M1 보충(Play Mode): 편성 카메라는 경기장을 화면 전체가 아니라 **UI 띠가 가리지 않는 영역**(`field-area`)에 맞춘다 — 아래 영웅 띠·전술 바에 경기장 앞쪽이 가렸음. 화면이 레이아웃에서 비율을 재 `FormationStage.SetViewportInsets`로 넘김, TacticEdit는 HUD 머리띠 높이도 뺀다. 각도는 그대로.
- ✅ **Q6 반투명 방식 = 디더링, 가릴 때만 교체** (2026-12-01 사용자) — KayKit = URP Lit 불투명·팩당 아틀라스 1장 확인. 투명 교체는 겹친 메시(나무) 뒷면 비침·그림자 사라짐 때문에 기각. Shader Graph는 사용자가 빌드 시트로(§9.2). 학습 가치(Shader Graph 입문)도 고려.
- ✅ **Q7 주광 그림자 거리** — 바꾸지 않음(PC·모바일 50m, §6.3). 다시 볼 시점 = 모바일 검증.
- ✅ **M5 착수 결정 N1~N8** (2026-12-01 사용자 "그대로 진행"):
  - N1: KayKit 팩 = Forest + Hexagon만(Dungeon·BlockBits 제외, §9.1).
  - N2: 장애물 프리팹·회색 상자 교체 = 코드 메뉴(이번 전환 1회용), 장식은 사용자 손(§9.1). 대안(빌드 시트로 전부 손)은 발자국 오기 → M3 측정 무효 위험으로 기각.
  - N3: 로비 배경 = 사용자 손, `MapLighting._applyOnStart`(§9.3).
  - N4: 분할 = M5a 맵 로드(Opus) → M5b 꾸미기(Sonnet)(§9.6).
  - N5: 앞으로 새 맵 = 디자이너가 부품으로 처음부터, 편의 도구 2개는 백로그(§9.5·§15).
  - N6: 맵 로드 성공 시 Match 씬 기본 바닥 끔(`_defaultGround`, §6.2). *(spec 보충 — 검토 대상)*
  - N7: `SimMap` 한 번 만들어 `MatchLauncher.Map`으로 공유, `TryCreate`를 프리팹 로드보다 먼저(§6.2). *(spec 보충 — 검토 대상)*
  - N8: 막힌 칸 배치 = `NavGrid.NearestFreeInRect`(구역 안 빈 칸, 칸 중심) → 플레이어만 겹침 처리(§6.4). *(spec 보충 — 검토 대상)*
- ✅ **M5b 착수 결정 P1~P4** (2026-12-01 사용자 "추천안대로"): P1 원 발자국 = 감싸는 상자 긴 변을 지름에 · P2 긴 축 다르면 `Visual` 90° 회전, 여러 메시 = 묶음 상자 하나(§9.1) · P3 EditMode 테스트 = `FadeOnOcclude`만, `OcclusionFader`는 Play Mode(§11) · P4 Hexagon 아틀라스 = 하위 폴더마다 1장 + 기준 1장(§9.1).
- ✅ **Q13 가림 판정 = 그림 바운드** (2026-12-01 사용자 "그림 바운드로 변경", M5b Play Mode) — 발자국 콜라이더 레이캐스트는 전투에서 거의 걸리지 않음(큰 바위 캡슐 = 반지름 1.1m 공, 밀려난 영웅 중심 ≥ 1.5m → 카메라 50°에서 1.2m 점의 직선이 공 위로 지나감). 렌더러 바운드 `IntersectRay`로 교체(§9.2). 대안(판정 높이만 낮춤)은 모양 어긋남이 남아 기각.
- ✅ **Q15 로비 배경 = 코드 초안 + 손 다듬기** (2026-12-04 사용자 "진행해줘", "둘 다") — N3(전부 손)을 바꿈. PNG 미리보기는 하지 않음(사용자 스크린샷으로 대신). 보충(같은 날): 로비 메인 화면은 2D UI 배경이 3D를 가려 `VillageBackdrop`(처음 이름 `LobbyBackdrop`, 같은 날 이름 변경 — 빌더 `LobbyBackdropBuilder` → `BackdropBuilder`)은 씬에 두지 않고 다른 프로젝트용 패키지로만 씀, 편성 무대 바닥은 `StageBackdrop`이 경기장 안까지 깔고 조명도 맡음(§9.3).
- ✅ **Q16 로비 주광·바닥 코드** (2026-12-04 사용자 "둘 다 진행") — Lobby 씬에 Directional Light 없음 → `StageBackdrop`이 `Sun`을 포함하고 `MapLighting._mainLight`에 자동 연결(대안 = 씬에 직접 추가, 작업이 더 많아 기각). `FormationStage._ground`·`ApplyGroundSize` 삭제(Lobby·Match 모두 슬롯 비어 있음, 무대 바닥 = `StageBackdrop`)(§7.1·§9.3).
- ✅ **Q17 맵 배경(바닥 포함) = 코드 초안** (2026-12-04 사용자 "바닥도 배경에 포함시켜줘", Play Mode: 로비를 꾸민 뒤 전투 맵이 섬처럼 횡해 보임) — 맵 프리팹 안 `Backdrop` 자식을 빌더가 관리(별도 프리팹 + 사용자 끌어놓기 안은 기각 — 맵 안에 두는 쪽이 작업이 적고, 빌더는 `Backdrop`·옛 `Floor`만 바꿈)(§9.1).
- ⏸ **Q14 발 근처 가림 판정** (2026-12-01 사용자 "일단 그대로, 기록만") — 지금은 머리 높이 1점(1.2m)만 검사해 **상체가 가려질 때만** 반투명. Play Mode 관찰: 성채 성벽(2.0m)은 카메라 방향으로 길게 놓여 성문 틈 영웅의 다리만 가림(성벽 끝 1.5m 거리, 50° 카메라 → 머리 직선이 높이 약 3.0m로 넘어감), 낮은 장애물(울타리 0.6m·상자 0.63m·통나무 0.49m)은 판정상 절대 안 가림. 대안 = 대상점 2개(1.2m + 발 근처 0.3m `TODO`), 하나라도 가리면 반투명 — 대가: 바위·나무가 다리만 가려도 반투명이 되어 더 자주 바뀜, 검사 2배(무시할 수준). 다시 볼 시점 = 맵 손 꾸미기 후 Play Mode에서 다리 가림이 거슬릴 때 또는 맵 3개째. 바꾸면 §9.2 대상점 문장 수정.
- ⏸ **Q12 가림 페이드 연출** — 지금은 즉시 교체. 다시 볼 시점 = M5b Play Mode에서 깜빡임이 거슬릴 때(`_Fade`를 `MaterialPropertyBlock`으로 0.15초 보간).
- ⏸ **Q9 A\* 횟수 상한** — M3 측정(§16.7)에서 문제없음(판당 ×2.5, 틱당 최대 10). 다시 볼 시점 = 모바일 부하 측정 또는 맵 3개 이상.
- ⏸ **Q10 경로 선 투명도·두께·색** — `TODO` 잠정값, M4 Play Mode에서.
- ⏸ **Q11 도발 등 강제 이동 효과** — 그런 효과를 만들 때 §4.2 표에 `CancelRoute` 자리를 추가. 다시 볼 시점 = 도발 스킬 도입.
- ✅ **M6 착수 대조 D1~D6** (2026-12-07 사용자 "추천대로 반영", 코드 대조에서 나온 공백):
  - D1: 기존 프리셋의 구역 밖 좌표 3개(X 1100) → 옮길 때 1000으로, 동작 비교 테스트의 의도된 예외(§10.3). 적만 구역 검사 해제는 기각.
  - D2: 내보내기 = 게임 UI 버튼 + `DevHooks` 대신 **에디터 창**(세이브 파일에서 프리셋 고르기, `Save Tools`와 같은 방식, §10.1). 이유: `Action<DeckPresetData>` 연결 칸으로는 이름·영웅 정보·결과를 주고받지 못하고, 게임 코드에 디버그 버튼이 섞인다. 대가: 덱 편집 화면에서 한 번에 끝나지 않음(창을 띄워 둔 채 사용).
  - D3: 리더 빈칸·없는 리더 = 내보낼 때 `DeckLeaderRules.Resolve`로 정해 저장, 검사 규칙은 그대로(§10.1).
  - D4: 적 위치 순서 = 끌어오기 → X 반전 → 막힌 칸 → `Normalize`, Setup 미리보기도 같은 함수(§10.2).
  - D5: 거울 대체 적 미리보기 없음 = §15 백로그 그대로(M6에서 안 건드림).
  - D6: 적 역할 빈 축 = 클래스 기본(지금 CSV 적의 고정 대체값 대신) — 의도된 변경, 기존 프리셋 영향 없음(§10.2).
- ✅ **M6a 구현·리뷰 공백 G1~G7 + A** (2026-12-07 사용자 "반영해줘"):
  - 원칙(G): 올바르지 않은 적 덱은 저장·커밋·빌드·EditMode에서 §8.2로 미리 막는다(사용자: "기존 검증 툴처럼 항상 검증을 통해 올바른 데이터가 저장되고 커밋"). 게임은 검사된 데이터를 믿는다(§2.4).
  - G1·G2·G3: 표 없음·읽기 실패·`Id` 중복·고른 덱 영웅 0명 = 매치 시작 실패(맵 로드 실패와 같은 팝업, 문구만 다름)(§10.2·§6.2). 구현자의 처음 안(Warn + 거울 대체)은 변조 데이터로 매치가 도는 길이라 기각(사용자: "해킹 의심이면 진행이 안 돼야").
  - G4·G6·G7: §8.2가 막는 세부(일부 영웅 누락·6명 이상·NaN)는 실행 중 안전망만(플레이어와 같은 처리)(§10.2·§14).
  - G5·A: `InUse` 등 싸움에 안 쓰는 칸은 형식에 남기고 무시 — 적 전용 형식은 기각(§2.4). v2 방어 덱 저장·전송 크기는 §15 백로그(사용자: 적 덱이 많아지면 낭비 아닌가 → 서버 설계 때 결정).
  - 진행: M6a는 따로 커밋하지 않고 M6b(§8.2 검사)까지 끝낸 뒤 함께 커밋(M6a의 `EnemyDeckTable.json`이 아직 §8.2를 거치지 않았으므로).
- ✅ **M6b 구현 공백 G8~G11 + asmdef** (2026-12-07 사용자 "추천대로 진행"): G8 리더 빈칸 = 통과 · G9 작전 칸 조건·행동 Id 누락·9개 이상 = Error(G9a: 둘 다 0은 통과 — 처음 문구 "ActionId는 표에 없으면 Error"는 빈 칸을 막아 플레이어 덱 내보내기가 실패하므로 정정 / G9b: 조건 있고 행동 없음 = 통과) · G10 표 없음 = 내보내기 실패 · G11 영웅 수 = `Heroes`·라인업 둘 다 1~5(§8.2). G9a·G9b(§8.2) · **M6b 리뷰 G12~G14**(같은 날 사용자 "추천대로 반영"): G12 내보내기 라인업 = 매치 조립과 같은 고르기(중복 빼기·5명까지, §10.1) · G13 `Heroes` 안 `HeroId` 중복 = Error · G14 참조 표 읽기 실패·빈 행/영웅/덱/유전 = Error를 §8.2에 명시 · 리뷰 수정(맵 내보내기도 전체 검사로 결과 파일을 씀 — §5.5 "모든 경로가 전체 검사", 창이 프리셋을 조용히 바꾸지 않음). Editor asmdef에 `FantasyManager.Meta` 참조 추가(내보내기가 `DeckLeaderRules.Resolve`를 씀 — 규칙 복사안은 둘로 갈라질 위험이라 기각, Meta는 Data·Core·Hero·Genetics만 참조해 순환 없음).
- ✅ **design Q11 적 덱 승률 범위·기준 덱** (2026-12-08 사용자 "추천대로") — 기준 덱 = 시작 팀(클래스 하나씩, 자동 배치·기본 설정), 합격 = 맵마다 기준 덱 승률 30~70%. 대안: 기준 덱 = 초안 12번 "혼성 균형"(적 덱 목록 안의 덱이라 자기 자신과도 싸우게 됨 — 기각), 범위 40~60%(시드 300 잡음 ±6%p에 비해 너무 좁음 — 기각). 측정 = §10.5. → **2026-12-09 기준 변경**(사용자 "기준 변경"): 1차 측정 뒤 사용자 — "유저가 저 덱처럼 할 수도 있는데, 그걸 극복해야 하는 거 아냐?". 기본 덱 상대 승률 범위로 덱을 깎으면 유저가 같은 덱을 만들 때의 문제를 숨길 뿐이므로, 판정을 **"카운터가 있는가"**(시작 팀 × 전술 15조합 중 가장 좋은 대응 ≥ 50%, 맵마다)로 바꾸고 불합격은 덱 조정이 아닌 밸런스 과제로 기록한다(§10.5). 대안: 덱 조정 반복(기각 — 위 이유), 구성까지 바꿔 보기(미룸 — 전술만으로 카운터가 없는 덱이 나올 때).
- ✅ design Q1~Q10·Q7b — design 문서 그대로.

## §14 경계 · 타이밍
| 상태 | 시작 | 판정 | 끝 | 정상 동작 재개 |
|---|---|---|---|---|
| 경로 이동 | 라운드 sim ctor(1단계 직후) | 매 틱 6단계, 이동 뒤 `SqrDistance <= ArriveRadius²` | 마지막 지점 도착 틱 | **다음 틱** 6단계부터 평소 AI |
| 경로 해제(강제 행동) | — | 보존 후퇴 시작 틱, `RetreatRemaining` 대입 직후 | 같은 틱(그 틱은 `RetreatTurn`) | 후퇴가 끝난 다음 틱부터 평소 AI(경로로 안 돌아감) |
| 경로 일시 정지 | 이동 잠금·경직 > 0 | 6단계 진입 때 | 잠금·경직 0 | 같은 틱 |
| 다시 찾기 | 목표 칸 변경·`Dirty`·라운드 첫 이동 | `PathFollower.Step` 진입 때 | — | 같은 틱 |
| 밀어내기 | — | 매 틱, 경계 clamp 직후 | — | — |
| 경유 지점 비움 | — | — | TacticEdit 진입(draft) / sim ctor(Pending) | 다음 라운드 |
- 값 경계: 부풀린 원 `dist² ≤ (r+R)²`, 도착 `<=`, 칸 경계 위 점 = 내림 나눗셈(팀 0 오른쪽·위 칸, 팀 1은 X만 왼쪽 칸 — §3.3), 경기장 경계 밖 점 = clamp 후 판정(장애물 맵의 이동 목표점도 clamp 후 검사·이동, §3.5). 부풀린 경계 위(`==`)의 점은 막힘으로 보고 밀어낸다 — 밀어낸 점이 float 반올림으로 경계 안쪽 ulp에 걸려 다음 틱 다시 밀리는 미세 떨림은 허용(이동량 < 1 sim 단위, 결정성 영향 없음).
- 입력: 경유 지점 0개 = 경로 없음 / NaN = 그 점 버림 / 3개 이상 = 앞 2개 / 막힌 칸 = 옮김. 적 덱 경유 지점 3개 이상·NaN·경기장 밖 = 적 덱 검사 Error(파일 미기록, §8.2). 옛 세이브 `Waypoints` null = 빈 목록. 적 덱 배치 좌표 NaN·구역 밖·영웅 6명 이상·라인업 Id 누락도 §8.2 Error — 실행 중에는 플레이어와 같은 안전망만, 표 없음·읽기 실패·`Id` 중복·영웅 0명 = 매치 시작 실패(§10.2, ✅M6-G).
- **의도된 예외**: 거리 판정(사거리·유지 거리·가장 가까운 적·오라 반경)은 장애물을 무시한 직선 거리 그대로(D5).

## §15 v2·v3+ 백로그
- `[v2]` 맵·콘텐츠 다운로드와 검증은 타이틀 화면에서(로비 진입 전 — 매치 중 다운로드 실패가 없게, ✅QD) · 서버 재시뮬은 서버가 정한 맵으로 · 방어 덱 = `EnemyDeckData` 형식(§10.2) — **저장·전송 크기**(✅M6-A, 서버 설계 때 결정): 플레이어마다 스냅샷을 통째로 저장하면 싸움에 안 쓰는 칸(§2.4)이 플레이어 수만큼 쌓인다 → 서버는 "덱 배치 + 영웅 Id"만 저장하고 매치에 쓸 때 서버가 가진 영웅으로 스냅샷을 만들어 보내기, 전송 압축(또는 바이너리 형식), 안 쓰는 칸은 빼고 보내고 받는 쪽이 빈 값으로 채우기(같은 조립 함수 유지)를 검토. 서비스 때 쓸모가 생기는 칸(`OwnerPlayerId` = 상대 표시·리플레이, 장비)은 그때 남긴다 · 장비가 싸움에 쓰이게 되면 스냅샷에 장비 남기기(§2.4) · 맵 선택 확장(시즌 순환·방어자 선택, design Q9b) · 적 AI 30초 창 경유 지점 · A\* 상한 · 적 덱이 없을 때의 거울 대체 적(`BuildMirrorFallback`) Setup 미리보기(지금은 원래부터 미리보기 없음, 전투 위치 옮기기만 적용 — ✅M5a 리뷰(b)3).
- `[v3+, 맵 3개째 착수 전]` 맵 저작 편의 도구(§9.5, ✅N5): **`Mirror Left → Right`** 메뉴(왼쪽 절반의 `MapObstacle`·장식을 X 반전 복제·갱신, 오른쪽 손 배치 불필요) · **`New Map`** 메뉴(이름 입력 → root `MapAuthoring`·`MapLighting` + 바닥 판 + Addressable 주소 `Maps/{MapId}` 등록).
- `[v3+]` 높이·경사(그때 NavMesh 재평가) · 시야·사격 차단 · 동적 장애물 · 영웅끼리 충돌 · 맵 3개 이상 · 구운 조명(design Q4b).

## §16 M3 측정 (완료 2026-11-30)
> **이 단계에서 막는 것: 없음.** (QM1·QM2 2026-11-30 사용자 "추천안대로")

### §16.1 목적
1. 대칭 맵에서도 **진영 공정성**이 유지되는가(team-tactics A6: 거울 50 ± 6%p).
2. 맵이 **판도**를 바꾸는가 — 열린 맵 대비 조합 상성·전술 승률이 움직이는가(design §10 "판도 차이 확인").
3. 맵이 **라운드 길이**를 바꾸는가 — progress ⏸ "3라운드까지 가는 판이 없음"을 여기서 다시 본다.
4. **A\* 비용** — 틱당 탐색 횟수·판당 시간(⏸Q9를 열지 정함).
5. 위 결과로 §5.4 배치 초안 좌표를 **확정**(`TODO` 제거) 또는 고쳐서 다시 측정.

### §16.2 도구
- `MapTerrainExperiment`(EditMode, `[Explicit]`, 회귀 테스트 아님) — 기존 `SideBiasExperiment`·`PresetRoundExperiment`와 같은 형식. 보고서 `Logs/cli/map-m3.md`.
- 맵 3종: **열린 맵**(`map = null`, 기준) · `Forest` · `Fortress`. 커밋된 `MapTable.json`을 직접 읽어(`JsonUtility` — `BundledJsonProvider` 등록은 M5) `MapFactory.Create(row, tuning)` → 모든 라운드에 같은 `SimMap`을 `CombatSimulation` 전체 ctor에 넘긴다(§3.1).
- `MatchAssembler`는 M5 전까지 맵을 받지 않으므로 **조립은 지금 그대로, 맵만 sim에 직접 넣는다.** 경기 구조 = 실제 매치(`MaxRounds` 3 × 60초, HP·위치 이월, 전멸 종료, `tieFirstTeam = CombatRng.TieFirstTeam(seed, round)`).
- 실험은 sim·데이터 코드를 바꾸지 않는다(실험 전용 손잡이 없음).

### §16.3 측정 항목
| # | 내용 | 칸 수 |
|---|---|---|
| **M3-1 진영 공정** | 거울 매치업 3조합(혼성 · 근접 중심 · 원거리 혼성, `SideBiasExperiment`의 배치 표 그대로 — x ±900~1100, y −400~400) × 맵 3 × 기본 전술 × 시드 300 | 2,700판 |
| **M3-2 실제 판** | 시작 팀(자동 배치) vs 적 프리셋 1·2 × 플레이어 전술 15조합 × 300 × 맵 3 (`PresetRoundExperiment`와 같은 길) — 지표: 1R/2R/3R 전멸, 시간 종료, 플레이어 승률, 평균 길이 | 27,000판 |
| **M3-3 상성** | 근접 중심 vs 원거리 혼성(진영 바꿔 양쪽 × 150시드 = 300) × 맵 3 | 900판 |
| **M3-4 비용** | 위 모든 판에서 맵별 판당 평균 sim 시간(ms)·틱당 평균/최대 `GridPathfinder.SearchCount` 증가량 | (위에 포함) |
- 예상 시간: 열린 맵 9,000판 = 71초(2026-11-18 `preset-rounds.md`) 기준, 맵 판은 A\* 때문에 2~5배로 잡아 **총 약 5~10분**(batchmode 백그라운드). 실행 전에 칸 수를 다시 세서 알린다.
- 시작 배치가 장애물 안인 영웅 수를 맵별로 함께 적는다(현재 초안 기준 알려진 1건: 프리셋 2 그라르 (800, 150) ↔ Forest 나무 무리 거울 (750, 150) r60 + R40 — 거리 50 < 100). 처리 = sim 밀어내기에 맡긴다(첫 틱에 바깥으로, ✅QM2) — 실험은 옮기지 않고 수만 보고.

### §16.4 판단 기준
| 항목 | 합격 | 실패하면 |
|---|---|---|
| M3-1 진영 공정 | 모든 맵 × 모든 조합 50 ± 6%p | **버그로 본다** — 원인(거울 순서·밀어내기·경로)을 찾기 전에 다른 판단 안 함 |
| 판도 차이 | 열린 맵 대비 M3-3 상성 승률 또는 M3-2 어떤 전술 조합의 승률이 6%p 넘게 움직이는 맵이 **2개 모두**(✅QM1) | 장애물이 너무 작거나 동선 밖 → 배치 키우기·옮기기 후 재측정 |
| 라운드 길이 | 합격선 없음 — 보고만. ⏸ "3라운드 판 없음"은 결과를 보고 사용자와 결정 | — |
| 비용 | 판당 시간 ≤ 열린 맵 × 3 이고 틱당 최대 탐색 ≤ 10(영웅 수) | ⏸Q9(A\* 상한)를 연다 |
- 두 맵이 **서로 다른** 판도를 만드는지도 본다(같으면 맵 2개의 의미가 약함 — 보고, 배치 조정 여부는 사용자 결정).

### §16.5 배치 확정 · 재측정 흐름
```
측정 → 보고서 → 사용자와 판단
  ├ 통과: GreyboxMapBuilder 좌표 표·§5.4 표의 TODO 제거 → 확정 (프리팹·JSON 그대로)
  └ 조정: GreyboxMapBuilder 표 수정 → 기존 프리팹 삭제(덮어쓰기 안 함, §5.4) → CreateAll(batchmode) → MapTable.json·검증 결과 갱신 → 재측정
```
- 프리팹 삭제는 사용자 확인 뒤(되돌릴 수 없는 파일 삭제, `.meta` 포함 — Unity가 정리하도록 `AssetDatabase.DeleteAsset` 경로로).

### §16.6 Open Questions (M3)
- ✅ **QM1 판도 차이 합격선** — 결정(사용자 2026-11-30): "열린 맵 대비 M3-3 상성 승률 **또는** M3-2 어떤 전술 조합의 승률이 6%p(시드 300 잡음) 넘게 움직이는 맵이 2개 모두". 대안: 수치 기준 없이 보고서만 보고 판단.
- ✅ **QM2 장애물 안 시작 배치(실험 안 처리)** — 결정(사용자 2026-11-30): **sim 밀어내기에 맡기고**(첫 틱에 바깥으로 밀림, 지금 sim 규칙 그대로) 해당 영웅 수만 보고. 대안: 실험이 M5 규칙(§6.4 구역 안 가장 가까운 빈 칸)을 흉내 내 미리 옮김 — M5 코드와 어긋날 위험.
- ⏸ **QM3 전술 효과 지표** — team-tactics A1~A5를 맵마다 다시 돌릴지. M3 보고서에서 전술 순위는 대체로 유지(폭발·전력 상위, 보존·방진 하위) → 지금은 안 돌림. 다시 볼 시점 = M6 적 덱 측정.
- ✅ **QM4 Fortress의 수비 유리** — 2026-12-09 M6 측정으로 닫음: 맵 조정 불필요(같은 맵에서만 여러 덱이 쏠리는 일 없음, Fortress 방진 계열 덱 2·4·9·11 모두 카운터 있음, §10.5). 원래 내용: — 프리셋 2(방진·보존, 성벽·울타리 뒤) 상대 플레이어 승률 40% → 23%(기본 전술 43% → 17%). 진영 공정 문제는 아님(프리셋 배치가 거울이 아님). 다시 볼 시점 = M6 적 덱 × 맵 2개 측정(design Q11 승률 범위) — 그때도 한쪽 성격이 지나치면 성문 폭·울타리 위치 조정(사용자 2026-11-30 "초안대로 확정").

### §16.7 결과 (2026-11-30, 보고서 `Logs/cli/map-m3.md`, 30,600판 7.8분)
| 항목 | 결과 | 판정 |
|---|---|---|
| M3-1 진영 공정 | 3맵 × 3조합 모두 46~54% | ✅ |
| 판도 차이 | 두 맵 모두 6%p 초과 전술 칸 다수. M3-3 근접 승률 열린 82% → Forest 75%(−7) · Fortress 78%(−4) | ✅ |
| M3-2 실제 판 | 프리셋 1(강행군·전력): 플레이어 37% → Forest 46% · Fortress 48%. 프리셋 2(방진·보존): 40% → Forest 41% · Fortress 23%(⏸QM4) | 보고 |
| 라운드 길이 | 세 맵 모두 2라운드 전멸 93~98%, 평균 길이 차 ≤ 3초 — 맵이 라운드 길이를 바꾸지 않음 | 보고 |
| M3-4 비용 | 판당 7.6ms → Forest 18.8ms(×2.5) · Fortress 16.6ms(×2.2), 틱당 평균 A\* 0.10~0.12, 최대 10 | ✅ |
| 장애물 안 시작 | 프리셋 2 그라르 × Forest 1명(예상대로), 밀어내기로 처리 | — |
- **결정**: §5.4 배치 초안 그대로 확정(사용자 2026-11-30). 프리팹·`MapTable.json` 변경 없음.
- progress ⏸ "3라운드까지 가는 판이 없음"은 맵과 무관함이 확인됨 → 다시 볼 시점을 박진감 과제 / v2 밸런스 패스로 옮김.
