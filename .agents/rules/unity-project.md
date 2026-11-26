---
trigger: always_on
---

# Unity Project Rules
@/AGENTS.md

- Antigravity 에이전트는 세션 내 모든 코드 생성 및 유니티 MCP 도구 호출 시 루트의 `@/AGENTS.md` 규칙을 최우선으로 준수해야 합니다.
- 유니티 씬이나 스크립트 수정 시 변경 범위를 사전에 명시하고, 컴파일 및 콘솔 로그 확인 절차를 건너뛰지 마세요.
- **반복 오브젝트 프리팹 필수**: 씬에 2회 이상 배치되는 프롭·기믹·지형·문·계단·발판·적은 반드시 `Assets/Prefabs/`에 `.prefab`으로 제작한 뒤 `PrefabUtility.InstantiatePrefab`으로 배치해야 합니다(일반 `GameObject` 반복 생성 금지).
