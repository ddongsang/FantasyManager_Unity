# 문서 인덱스

## 어떤 작업할 때 무엇을 볼지
| 작업 | 먼저 읽을 문서 |
|---|---|
| 게임 방향성/비전 질문 | `design/00-overview.md` |
| 특정 시스템 (전투, 인벤토리 등) | `design/02-systems/{name}.md` |
| 스토리/캐릭터/세계관 | `design/03-narrative/` (생성 시) |
| 코드 구조 결정 | `architecture.md` |
| "왜 X로 결정했지?" | `decisions.md` |
| "지금 어디까지 했지?" | `progress.md` |
| 시스템 구현 직전 | `specs/{name}.md` (먼저 작성 후 위임) |

## 문서 소유권 및 업데이트 빈도
- **design/00-overview.md** — 게임의 헌법. 거의 안 바뀜. 변경은 중대한 결정.
- **design/02-systems/*.md** — 시스템 설계 시 작성, 설계 진화에 따라 수정
- **architecture.md** — 모듈/플러그인/주요 패턴 추가 시 업데이트
- **decisions.md** — 추가 전용 로그. 항목 삭제 금지.
- **progress.md** — 매 세션 종료 시 업데이트
- **specs/** — 구현 직전 작성, 머지 후 삭제/아카이브

## 워크플로우: 아이디어에서 머지된 코드까지
1. 메인 Claude 세션에서 토론
2. 결정사항은 해당 `design/` 문서에 추가
3. 구현 준비되면 → `specs/{name}.md` 작성
4. `unity-csharp-implementer` 서브에이전트에 위임
5. 메인 세션에서 코드 검토
6. `git-commit` 스킬로 커밋
7. `progress.md` 업데이트
