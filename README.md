# CROW

**Team CROW** | 2D 사이버-느와르 카타나 액션 게임 (Unity `6000.3.11f1` / URP 2D)

---

## 1. 실행 방법

### A. 독립 실행 빌드 (Windows)
1. 배포된 빌드 압축 파일(`.zip`)의 압축을 **완전히 해제**합니다.
2. 압축 해제 폴더 안의 `CROW.exe`를 실행합니다. *(실행 파일과 같은 폴더에 있는 `CROW_Data/`, `UnityPlayer.dll` 등을 이동·삭제하지 마세요.)*

### B. Unity 에디터에서 실행
1. **Unity `6000.3.11f1`** 버전으로 본 프로젝트 폴더를 엽니다.
2. Project 창에서 **`Assets/Scenes/00_Title.unity`**를 연 뒤 상단 **Play(`▶`)** 버튼을 눌러 시작합니다.
   - 별도로 수동 설치해야 하는 외부 유료 에셋은 없으며, `Packages/manifest.json` 패키지는 프로젝트를 열 때 자동으로 내려받습니다.

---

## 2. 조작 방법

| 키 | 동작 |
|---|---|
| `A` / `D` | 좌우 이동 |
| `W` / `Space` | 점프 · 벽 연속 점프 |
| `S + A/D` | 회피 대시 |
| `S` (단독 입력) | 웅크리기 · 원웨이 발판 하강 |
| `좌클릭` | 근접 베기 · 적 탄환 반사(패링) · 파괴 기믹 타격 |
| `우클릭` | 일섬 (조준 슬로우 모션 후 돌진 베기) |
| `Shift` | 오버로드 발동 *(적 타격·패링 시 게이지 충전 / 100% 완충 시 무소모, 미완충 시 HP·회복 지연 페널티 / 가드 관통 & 보스 2칸 피해 / 2연속 사용 후 과열 쿨다운 16초)* |
| `E` | 제어 패널 등 기믹 상호작용 |
| `R` | 현재 구역 체크포인트 빠른 재시작 |
| `ESC` | 일시정지 / 환경 설정 메뉴 |

---

## 3. 스테이지 구성 (`EditorBuildSettings` 순서)

1. `Assets/Scenes/00_Title.unity` — 타이틀 화면, 작전 브리핑(Dossier), 스테이지 선택, 조작 안내, 설정
2. `Assets/Scenes/00_Tutorial_Gate.unity` — 튜토리얼 (이동, 패링, 돌진 베기, 오버로드 학습)
3. `Assets/Scenes/01_Slum_Early.unity` — 챕터 1: 슬럼가 초반 (크레인 발판, 부서지는 바닥, 무너지는 고가도로, 벽점프 탈출)
4. `Assets/Scenes/02_Slum_Late.unity` — 챕터 1: 슬럼가 후반 (무너지는 다리, 하부 구덩이 전투 & 복귀 통로, 공장 정문)
5. `Assets/Scenes/03_Factory_Lower.unity` — 챕터 2: 공장 하층 (복층 아레나, 유압 프레스 함정, 조립 컨베이어 구간)
6. `Assets/Scenes/04_Factory_Upper.unity` — 챕터 2: 공장 상층 (포탑 차량 발판, 락다운 룸, 중장갑 병력)
7. `Assets/Scenes/05_Boss_Prototype.unity` — 보스전(`BossSecurityRobot`) 및 엔딩 컷신·캠페인 결과 요약

---

## 4. 주요 구현 내용 (`Assets/Scripts/`)

- **플레이어 액션 (`Player/`)**: `PlayerMovement`, `PlayerAttack`, `PlayerDodge`, `PlayerSkill_DashSlash`, `PlayerSkill_Overload`, `PlayerHealth`
  - 회피 중 공격 캔슬, 히트스톱/슬로우 모션 연동, 체크포인트·스테이지 간 오버로드 게이지 계승 구현
- **전투 판정 (`Combat/`)**: `Hitbox`, `Hurtbox`, `Projectile`, `TimeController`, `CombatImpactFeedback`, `SandboxResetController`
  - 근접 무기 충돌 상쇄(Clash), 적 탄환 반사(Deflect), 과부하 가드 관통 및 타격 피드백 처리
- **적 AI & 2D 내비게이션 (`Enemy/`)**: `EnemyBase`, `DummyMeleeEnemy`, `DummyBatonEnemy`, `DummyShooterEnemy`, `EnemyShield`, `EnemySMG`
  - 씬 지형 콜라이더 기반 2D 그래프(`NavSurfaceNode` / `NavLink`)를 자동 구축해 계단·원웨이 발판 점프/하강·계단문 이동 및 낭떠러지 낙하 방지 처리
- **보스 & 엔딩 (`Boss/`)**: `BossSecurityRobot`, `BossRoomEncounterController`, `FactoryOwnerEndingController`
  - 근접/원거리 태세 전환, 정면 방패 가드(근접 및 반사탄 차단 / 과부하 관통), 체력 구간별 방패 파괴·광폭화·처형 시퀀스 및 엔딩 연출
- **스테이지 기믹 & UI/오디오 (`Environment/`, `UI/`, `Audio/`)**:
  - 구역 진행 및 체크포인트(`StageSectorManager`), 하부 구역 잠금(`SlumLowerZoneController`), 붕괴 다리/파괴 바닥/유압 프레스/락다운 룸, `TitleScreenController`, `KatanaGameLoopUI`, `KatanaInGameHud`, `BgmManager`, `SfxManager`

---

## 5. 외부 패키지 · 에셋 · 도구 활용 구분

- **폰트**: `Galmuri` (`Galmuri9`, `Galmuri11`, `Galmuri11-Bold`, `GalmuriMono11`) — Lee Minseo, `SIL Open Font License 1.1` (`Assets/Resources/Fonts/LICENSE.txt`)
- **패키지 (`Packages/manifest.json`)**: `Unity URP 2D`, `Unity Input System`, `Unity Timeline`, `2D Sprite / Animation / Tilemap / Aseprite / PSD Importer`, `LDtkToUnity` (`com.cammin.ldtkunity`)
- **사운드·아트·개발 보조**: 프로젝트 전용 스프라이트 시트/파츠 패킹 스크립트(`Tools/*.py`), 절차적 오디오 합성/후처리 및 AI 보조 도구를 제작 보조에 활용하였으며, 전체 게임플레이 로직·적/보스 패턴·전투 판정·씬 구성·디버깅 및 밸런스 조정은 프로젝트 요구사항에 맞춰 직접 설계·구현·검증했습니다.
