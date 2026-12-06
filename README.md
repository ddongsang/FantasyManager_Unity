# FantasyManager (가제: Pedigree Tactics)

유전 시스템으로 키운 영웅 덱을 편성하고, 자동전투 라운드 사이에 전술을 바꿔 승부하는 판타지 매니저 게임입니다.
Claude Code를 활용해 혼자 개발하고 있습니다. Unreal Engine에서 시작해 2026년 9월 Unity로 전환했습니다.

<!-- 스크린샷/GIF: 덱 편집, 자동전투, 전술 수정 창, 브리딩 -->

## 현재 상태

- **v1(MVP) 완료 (2026-11-26)**: 로비 → 덱 편성 → 매치(라운드 자동전투 + 전술 수정) → 보상·시즌 → 영입·가챠·교배. 한 PC에서 동작합니다.
- **v2 진행 중**: 데이터 검증기, 맵 지형과 경로 탐색(A*) 등
- **미구현**: 서버, 온라인 대전

## 핵심 기술

- **결정론적 전투 시뮬레이션**: 전투 난수는 시드를 고정한 `CombatRng`만 사용합니다. 서버 재시뮬레이션 검증을 염두에 둔 구조입니다.
- **계층형 유틸리티 AI**: 전술 슬롯, 영웅 역할, 팀 지시의 점수를 합산합니다.
- **데이터 파이프라인**: CSV → 에디터 변환기(검증) → JSON → `IGameDataProvider`
- **어셈블리 분리**: 도메인별 asmdef로 컴파일 범위와 의존 방향을 관리합니다.
- UI Toolkit과 uGUI, Addressables, Cinemachine

## AI 개발 방식

1. 설계와 명세(`docs/specs`)를 먼저 쓰고, 읽고 승인한 뒤 구현합니다.
2. 큰 구현은 구현 에이전트에 맡기고, **읽기 전용 리뷰 에이전트**가 명세와 규칙 위반을 확인합니다.
3. 배치 모드 컴파일·EditMode 테스트를 통과한 뒤 직접 Play Mode로 확인합니다.
4. 커밋 훅으로 CSV 데이터 검증 결과와 작업 마무리 여부를 확인합니다. (훅 등록은 개인 설정 파일에 있어 저장소에는 스크립트만 포함됩니다.)
5. 중요한 결정은 `docs/decisions.md`에 이유와 함께 남깁니다.

자세한 규칙: [CLAUDE.md](CLAUDE.md), [.claude/agents](.claude/agents), [.claude/hooks](.claude/hooks)

## 실행 방법

1. [Git LFS](https://git-lfs.com)를 설치한 뒤 저장소를 클론합니다. (바이너리 에셋을 LFS로 관리합니다.)
2. Unity `6000.3.23f1`로 프로젝트를 엽니다.
3. `Assets/_Project/Scenes/Lobby.unity`를 열고 Play를 누릅니다.

## 테스트

EditMode 테스트 1,539개 통과 (2026-11-27 기록). Unity Test Runner 또는 배치 모드로 실행합니다.

```powershell
& $env:UNITY_PATH -batchmode -nographics -runTests -projectPath . -testPlatform EditMode `
  -testResults "$PWD/Logs/cli/editmode-results.xml" -logFile Logs/cli/editmode-run.log
```

## 폴더 구조

```
Assets/_Project/Scripts   게임 코드 (도메인별 asmdef)
Assets/_Project/Tests     테스트
Assets/_Project/Data      CSV 원본 데이터
Assets/_Project/UI        UI 화면, 스타일, 폰트
docs                      기획, 명세, 결정 기록, 진행 상황
.claude                   에이전트, 훅, 규칙, 스킬
```

## 외부 에셋

| 에셋 | 제작 | 라이선스 |
|---|---|---|
| KayKit Adventurers, Character Animations, Forest Nature, Medieval Hexagon | Kay Lousberg (www.kaylousberg.com) | CC0 |
| Noto Sans KR, Barlow Condensed | 각 폰트 제작자 | SIL Open Font License 1.1 |

UI 아이콘(`Assets/_Project/UI/Sprites`)은 AI로 생성했습니다.

## 라이선스

포트폴리오 열람용으로 공개합니다. 코드와 문서의 복제·수정·재배포는 허용하지 않습니다. 자세한 내용은 [LICENSE](LICENSE)를 참고하세요. 외부 에셋은 위 표의 각 라이선스를 따릅니다.
