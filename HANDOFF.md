# Project CROW — Sprite & Animation Handoff

최종 갱신: 2026-11-17 (실제 저장소 파일 및 `.meta` / `.anim` / `.controller` 기준 정리)

---

## 1. 주요 폴더 및 도구 위치

- **원본 / 분할 파츠 PNG**: `Assets/Sprites/CROW/*.png`
- **최종 스프라이트 시트 PNG**: `Assets/Sprites/CROW/Sheets/*.png`
- **애니메이션 클립 & 컨트롤러**: `Assets/Animations/CROW/` (`*.anim`, `CROW_Animator.controller`)
- **플레이어 머티리얼**: `Assets/Materials/Player/M_PlayerCrow_SpriteVisor.mat`
- **Unity 에디터 자동화 스크립트**:
  - `Assets/Editor/CrowImportSetup.cs` — `Assets/Sprites/CROW` 루트 PNG 임포트 규격 자동 보정 (`[InitializeOnLoad]`, 메뉴 `Tools/CROW/Apply CROW Sprite Import Settings`)
  - `Assets/Editor/CrowRigAndMotionBaker.cs` — 파츠 피벗 측정/적용, 시트 슬라이싱, `.anim` / `CROW_Animator.controller` 생성 메뉴 제공
- **Python 시트/파츠 생성 스크립트 (`Tools/`)**:
  - `preprocess_crow.py`, `split_two_stage_limbs.py`, `patch_parts_and_vfx.py`
  - `generate_idle_sheet.py`, `generate_natural_run.py`, `refine_run_legs_and_preview.py`
  - `generate_crow_air.py`, `generate_slash_1.py`, `generate_all_slashes_and_vfx.py`
  - `generate_dash_slash.py`, `generate_death.py`, `generate_combat_parts.py`, `generate_combat_run.py`
  - `generate_roll_and_katana_v3.py`, `generate_air_preview.py`, `make_all_motions_preview.py`

---

## 2. 확정된 스프라이트 규격 (Import & Slicing)

### A. 단일 파츠 PNG (`Assets/Sprites/CROW/*.png`)
- **Texture Type**: `Sprite (2D and UI)` (`textureType: 8`)
- **Sprite Mode**: `Single` (`spriteMode: 1`)
- **Pixels Per Unit (`spritePixelsToUnits`)**: **`64`**
- **Filter Mode**: `Point (no filter)` (`filterMode: 0`)
- **Compression**: `None / Uncompressed`
- **Alignment**: `Custom` (`alignment: 9`) — `CrowRigAndMotionBaker.ComputeAndApplyPartPivots()`가 측정해 `.meta`에 기록

### B. 최종 게임용 시트 PNG (`Assets/Sprites/CROW/Sheets/*.png`)
- **Texture Type**: `Sprite (2D and UI)` (`textureType: 8`)
- **Sprite Mode**: `Multiple` (`spriteMode: 2`)
- **Pixels Per Unit (`spritePixelsToUnits`)**: **`32`** (`SheetPixelsPerUnit = 32f`, 캐릭터 실물 높이 약 `1.84m ~ 1.94m`)
- **Filter Mode**: `Point (no filter)` (`filterMode: 0`)
- **Compression**: `None / Uncompressed`
- **MipMaps**: Off (`enableMipMap: 0`), `sRGB: 1`, `alphaIsTransparency: 1`
- **셀 크기 & 피벗 규칙**:
  - **기본 64×64 로코모션 시트** (`CROW_Idle`, `CROW_Run`, `CROW_Air`):
    - **Custom Pivot**: `(0.5, 0.03125)` = 픽셀 `(32, 2.0)` (`2.0f / 64f`)
    - 64×64 이미지 상단 기준 **`y_img = 62` 바닥 픽셀선**이 `transform.position.y`에 밀착되도록 정렬
  - **확장 96×64 전투/사망 시트** (`CROW_Slash_1`, `CROW_Slash_Up`, `CROW_Slash_Down`, `CROW_DashSlash`, `CROW_Death`):
    - **Custom Pivot**: `(0.3333333, 0.03125)` = 픽셀 `(32, 2.0)` (`32 / 96`로 전방 검격/쓰러짐 여백 확보, 바닥 높이는 동일하게 `y = 2.0px` 유지)
  - **참격 이펙트 시트** (`CROW_Slash_VFX`):
    - 셀 크기 `128×96`, **Custom Pivot**: `(0.25, 0.5)`

---

## 3. 파츠 이름 및 피벗 설정 (`Assets/Sprites/CROW/`)

모든 파츠 파일 크기는 **`64×64`** (원본 `crow_base.png`만 `2048×2048`), `PPU = 64`, `Filter = Point`입니다.

| 파일명 | 역할 | 픽셀 Opaque BBox (상단 기준) | `.meta` `spritePivot` (정규화 XY) | 비고 |
|---|---|---|---|---|
| `crow_base.png` | 원본 고해상도 레퍼런스 | `2048×2048` 전체 | `(0.5, 0.5)` | `alignment: 0` |
| `crow_clean_64.png` | 64×64 기준 원형 캐릭터 | `x[10..50] y[2..60]` | `(0.5, 0.5)` | 팔레트/관절 기준 |
| `Torso_Katana.png` | 납도 검 포함 상체 | `x[10..50] y[12..41]` | `(0.4579133, 0.4140625)` | 골반 중심 피벗 |
| `Torso_EmptyScabbard.png` | 빈 칼집 상체 (전투용) | `x[10..37] y[12..41]` | `(0.4579133, 0.4140625)` | 골반 중심 피벗 |
| `Head.png` | 머리 / 네온 바이저 | `x[24..36] y[2..12]` | `(0.47415864, 0.8046875)` | 목 하단 피벗 |
| `RightArm.png` | 오른팔 통짜 파츠 | `x[17..23] y[14..37]` | `(0.3515625, 0.7421875)` | `Shoulder_XY=(22.5, 16.5)` |
| `RightUpperArm.png` | 오른 상박 | `x[17..26] y[13..27]` | `(0.3515625, 0.7421875)` | `Shoulder_XY=(22.5, 16.5)` |
| `RightForearm.png` | 오른 전완+장갑 | `x[17..23] y[23..37]` | `(0.3046875, 0.609375)` | `Elbow_XY=(19.5, 25.0)` |
| `LeftArm_Combat.png` | 왼팔(전투용) 통짜 | `x[35..44] y[21..34]` | `(0.5546875, 0.6796875)` | `LeftShoulder_XY=(35.5, 20.5)` |
| `LeftUpperArm_Combat.png` | 왼 상박(전투용) | `x[33..41] y[17..29]` | `(0.5546875, 0.6796875)` | `LeftShoulder_XY=(35.5, 20.5)` |
| `LeftForearm_Combat.png` | 왼 전완(전투용) | `x[36..44] y[24..35]` | `(0.59375, 0.5859375)` | `LeftElbow_XY=(38.0, 26.5)` |
| `RightLeg.png` | 오른다리 통짜 파츠 | `x[19..29] y[35..60]` | `(0.40862772, 0.390625)` | 고관절 피벗 |
| `RightThigh.png` | 오른 허벅지 | `x[19..29] y[35..50]` | `(0.40862772, 0.390625)` | 고관절 피벗 |
| `RightCalf.png` | 오른 종아리+구두 | `x[19..27] y[44..60]` | `(0.34921876, 0.25)` | 무릎 피벗 |
| `LeftLeg.png` | 왼다리 통짜 파츠 | `x[29..41] y[35..59]` | `(0.5101563, 0.390625)` | 고관절 피벗 |
| `LeftThigh.png` | 왼 허벅지 | `x[29..35] y[35..50]` | `(0.5101563, 0.390625)` | 고관절 피벗 |
| `LeftCalf.png` | 왼 종아리+구두 | `x[30..41] y[44..60]` | `(0.5078125, 0.25)` | 무릎 피벗 |
| `Katana_Drawn.png` | 발도 카타나 | `x[13..45] y[28..34]` | `(0.3046875, 0.5)` | 코등이(Tsuba) 뒤 손잡이 중심 |

---

## 4. 완료된 스프라이트 시트 & 애니메이션 목록

### A. 시트 (`Assets/Sprites/CROW/Sheets/`) & `.anim` (`Assets/Animations/CROW/`)

| 모션명 | 시트 크기 | 프레임(셀) | FPS | Loop | 클립 길이 | 슬라이스 피벗 | 상태 / 용도 |
|---|---|---|---|---|---|---|---|
| `CROW_Idle` | `128×64` | 2 (`64×64`) | 2 | `true` | `1.000s` | `(0.5, 0.03125)` | 대기 (`CROW_Animator` 기본 상태) |
| `CROW_Run` | `512×64` | 8 (`64×64`) | 16 | `true` | `0.500s` | `(0.5, 0.03125)` | 고속 질주(8프레임 사이클, `Speed > 0.1`) |
| `CROW_Air` | `64×64` | 1 (`64×64`) | 12 | `false` | `0.083s` | `(0.5, 0.03125)` | 체공 포즈 (`!IsGrounded`) |
| `CROW_Slash_1` | `480×64` | 5 (`96×64`) | 16 | `false` | `0.313s` | `(0.3333333, 0.03125)` | 수평 기본 베기 (`AttackDir == 0`) |
| `CROW_Slash_Up` | `480×64` | 5 (`96×64`) | 16 | `false` | `0.313s` | `(0.3333333, 0.03125)` | 상향 베기 (`AttackDir == 1`) |
| `CROW_Slash_Down` | `480×64` | 5 (`96×64`) | 16 | `false` | `0.313s` | `(0.3333333, 0.03125)` | 하향 베기 (`AttackDir == 2`) |
| `CROW_DashSlash` | `384×64` | 4 (`96×64`) | 16 | `false` | `0.250s` | `(0.3333333, 0.03125)` | 돌진 베기 (`AttackDir == 3`) |
| `CROW_Death` | `480×64` | 5 (`96×64`) | 14 | `false` | `0.357s` | `(0.3333333, 0.03125)` | 사망 (`Die` 트리거 / `IsDead`) |
| `CROW_Slash_VFX` | `640×96` | 5 (`128×96`) | - | - | - | `(0.25, 0.5)` | 시트/슬라이스 완료 (`PlayerAttack` 참격 VFX용) |

### B. `CROW_Animator.controller` 구성 (`Assets/Animations/CROW/CROW_Animator.controller`)
- **Parameters (8개)**:
  - `Speed` (`Float`), `IsGrounded` (`Bool`), `MoveInput` (`Bool`)
  - `Attack` (`Trigger`), `CancelAttack` (`Trigger`), `AttackDir` (`Int`)
  - `IsDead` (`Bool`), `Die` (`Trigger`)
- **States (8개)**: `CROW_Idle`, `CROW_Run`, `CROW_Air`, `CROW_Slash_1`, `CROW_Slash_Up`, `CROW_Slash_Down`, `CROW_DashSlash`, `CROW_Death`
- **전이 구조**:
  - 지상/공중 이동: `CROW_Idle` ↔ `CROW_Run` ↔ `CROW_Air` (`IsGrounded`, `Speed`)
  - 공격 진입: `AnyState` → 각 Slash 상태 (`Attack` + `AttackDir` = `0/1/2/3` + `!IsDead`)
  - 공격 조기 캔슬/복귀: `CancelAttack` → `CROW_Idle`, 혹은 `exitTime = 0.58` 조기 이동 복귀(`CROW_Slash_1`은 공중 이탈도 허용) / `exitTime = 1.0` 종료 복귀
  - 사망/리스폰: `AnyState` → `CROW_Death` (`Die`), `!IsDead` 시 `CROW_Idle` 복귀

---

## 5. 현재 진행 상황 및 다음 작업

### 완료된 항목
1. **플레이어(`Player_CROW`) 스프라이트 & 애니메이터 실전 연결 완료**
   - `VisualRoot` 하위 구형 도형 파츠(`Body`, `CrowScarf`, `EyeVisor`, `Weapon_Katana`) 비활성화 및 루트 `SpriteRenderer` + `Animator(CROW_Animator)` 연결 (`M_PlayerCrow_SpriteVisor.mat`).
   - `PlayerMovement.cs`가 `Speed`, `IsGrounded`, `MoveInput`, `Attack`/`CancelAttack`/`AttackDir`, `Die`/`IsDead` 및 공격·사망 중 좌우 반전(`flipX`) 잠금을 제어.
   - `PlayerAttack.cs`(일반·상향·하향 베기 + `CROW_Slash_VFX`), `PlayerSkill_DashSlash.cs`(`AttackDir = 3` + 씬 비활성화/인디케이터 중복 복구 완료), `PlayerHealth.cs`(`TriggerDeathAnimation` / `ResetDeathAnimation`) 연동 완료.
   - `PlayerHealthUI.cs` (`PlayerHealth_FeatherUI`) `offsetY = 2.28f`로 상향하여 캐릭터 머리 위 여백 확보 (`Player_CROW.prefab` 및 씬 동기화 완료).
2. **전투/AI 밸런스 및 맵 동선 보완 완료** (스프라이트 작업 전후)
   - 돌진베기 킬 성공 시 무딜레이·방패 가드 브레이크(1.5초) 복구, 보스 Phase 2 속도 상향 및 HP 1 발악 패턴(SMG 사선 확보 이동 사격 / 진압봉 3단 대각 돌진·전진 휘두르기·투척) 개편.
   - 탄환의 계단·1-way 발판 통과 및 적 사선/조준 레이저 동기화(고체 층 바닥에는 오발 금지).
   - 적 초기/리셋 공격 대기시간 제거 및 공격속도 상향, 포탈형 계단문(`EnemyStairDoor`) 쿨타임/밀어내기 끼임 및 1층 시작 통로 X좌표 클램프(`14.2f` → `-1.2f`) 수정.

### 미완료 / 다음 단계 후보
1. **미연결 플레이어 모션 정리 (`CrowRigAndMotionBaker.cs`에 스펙만 있거나 미생성)**:
   - `CROW_Roll` (회피 구르기: 현재 `PlayerDodge.cs`는 스프라이트 애니메이션 트리거 없이 물리 회피만 수행)
   - `CROW_Parry` (탄환 튕겨내기/패링 전용 포즈)
   - `CROW_Jump` / `CROW_Fall` 세분화 (현재는 `CROW_Air` 1프레임으로 통합 운용 중)
   - `CROW_Run_Combat` (발도 상태 달리기: 필요 시 채택 여부 결정)
2. **적 5종 & 보스 스프라이트 제작/교체**:
   - `Enemy_Knife`, `Enemy_Baton`, `Enemy_Shield`, `Enemy_Pistol`, `Enemy_SMG`는 아직 `MeshRenderer` 단색 도형 파츠(`Body`, `EyeVisor`, `Weapon_*`) 상태.
   - `Boss_SecurityRobot` 역시 `BossBodySprite` + `WhiteSquare16` 조합 상태.
3. **게임 루프 UI · 사운드 · 체크포인트**:
   - 보스전 HP/다운 상태 HUD, 타이틀/일시정지/클리어(`Door_BossExit` 이후) 화면, 중간 체크포인트, SFX/BGM 시스템은 아직 미구현.
