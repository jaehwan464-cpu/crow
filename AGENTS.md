# CROW Project AI Guidelines & Operating Rules

## 1. Safety & Permission Constraints (절대적 제약사항)
- **보호 대상 디렉터리 및 파일**: `Packages/`, `ProjectSettings/`, 기존 Scene(`.unity`) 파일, `.git/`, `.gitignore`를 사용자의 명시적 허가 없이 임의로 수정하거나 삭제하지 않는다.
- **사전 승인 필수**: 유니티 에디터의 씬(Scene) 오브젝트를 생성/수정/삭제하거나 신규 스크립트를 생성할 때는 작업 전 변경 사항(오브젝트명, 추가할 컴포넌트, 파일 경로)을 사용자에게 요약 보고하고 확인을 받는다.
- **보안 및 민감 정보**: API 키, 개인 토큰, 절대 시스템 경로를 커밋 대상 파일이나 스크립트에 절대 하드코딩하지 않는다.

## 2. Karpathy Engineering Protocol (작업 프로세스)
- **가정 금지 및 질문 우선**: 요구사항이나 세부 물리 수치(점프 높이, 가속도 등)가 모호할 경우, 자의적으로 추측하여 코드를 대량 생산하지 말고 질문을 통해 명확히 확인한다.
- **최소 단위 변경 (Atomic Diff)**: 한 번의 프롬프트 작업에서 오직 하나의 기능(예: 점프 버퍼링만, 대시 로직만)만 다루며, 관련 없는 코드나 시스템을 동시에 건드리지 않는다.
- **완료 검증 기준 (Definition of Done)**:
  1. 유니티 컴파일 오류가 전혀 없어야 함 (`0 Compile Errors`).
  2. Unity Console에 경고 및 에러 로그가 없어야 함.
  3. 요청된 기능이 Unity Editor 및 Play Mode에서 정상 작동함을 확인해야 함.

## 3. Ponytail Architecture & 2D Game Principles (구현 원칙)
- **오버엔지니어링 금지**: 거대한 싱글톤 매니저(GameManager, InputManager 등)나 과도한 제네릭/인터페이스 추상화를 임의로 남발하지 않는다.
- **엔진 기본 기능 최우선 활용**: Unity 2D 기본 물리 컴포넌트(`Rigidbody2D`, `BoxCollider2D`, `PhysicsMaterial2D`)와 공식 신규 패키지(`com.unity.inputsystem`)를 우선적으로 재사용한다.
- **모듈화 및 단일 책임**: 플레이어 기능은 거대한 단일 스크립트 대신 `PlayerMovement`, `PlayerJump`, `PlayerDash` 등 명확한 역할을 가진 컴포넌트로 분리(Decoupled)한다.
- **Zero-Slide 물리 제어**: 2D 정밀 조작 액션 게임에 맞춰 관성으로 인한 미끄러짐이 없는 즉각적인 키 반응을 기본으로 구현한다.

## 4. Unity MCP Tool Guidelines (도구 호출 규정)
- MCP 쓰기(Write) 도구를 호출하기 전, 항상 읽기(Read) 도구로 현재 씬의 계층 구조와 활성 컴포넌트 상태를 먼저 파악한다.
- 테스트용으로 생성한 임시 게임오브젝트나 콜라이더는 검증 완료 후 즉시 정리하거나 사용자에게 보고한다.
