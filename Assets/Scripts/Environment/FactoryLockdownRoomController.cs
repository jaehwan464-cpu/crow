using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using CROW.Combat;
using CROW.CameraSystem;
using CROW.Enemy;
using CROW.UI;

namespace CROW.Environment
{
    /// <summary>
    /// 공장 상층 함정 매복 밀실 (Ambush Lockdown Room):
    /// - 플레이어가 밀실 중앙에 진입하면 양쪽 유압 방폭 격벽(leftBlastDoor, rightBlastDoor)이 닫혀 밀실이 됩니다.
    /// - 동시에 경보등이 붉게 점멸하며 이 밀실 전용으로 추가 배치된 매복 적(lockdownEnemies)들이 스폰·추격합니다.
    /// - 밀실 내부 적을 모두 처치하면 경보등이 녹색으로 바뀌며, 내부 제어 콘솔에서 [E] 키를 눌러 방폭 격벽을 열 수 있습니다.
    /// </summary>
    public class FactoryLockdownRoomController : MonoBehaviour, ISlumSectorResettable
    {
        private enum LockdownState
        {
            Idle = 0,
            LockedCombat = 1,
            AwaitingConsoleUnlock = 2,
            UnlockedCleared = 3
        }

        [SerializeField] private int ownerSectorIndex = 1;
        [SerializeField] private Vector2 roomMin;
        [SerializeField] private Vector2 roomMax;
        [SerializeField] private Transform leftDoorTransform;
        [SerializeField] private BoxCollider2D leftDoorCollider;
        [SerializeField] private Transform rightDoorTransform;
        [SerializeField] private BoxCollider2D rightDoorCollider;
        [SerializeField] private BoxCollider2D floorSealCollider;
        [SerializeField] private BoxCollider2D ceilingSealCollider;
        [SerializeField] private Transform consoleTransform;
        [SerializeField] private SpriteRenderer consoleRenderer;
        [SerializeField] private Sprite lockedConsoleSprite;
        [SerializeField] private Sprite unlockedConsoleSprite;
        [SerializeField] private SpriteRenderer[] alarmLampRenderers;
        [SerializeField] private float openSlideHeight = 2.85f;
        [SerializeField] private float doorSlideSpeed = 16.0f;
        [SerializeField] private float consoleInteractRadius = 4.2f;
        [SerializeField] private List<EnemyBase> lockdownEnemies = new List<EnemyBase>();

        private LockdownState state = LockdownState.Idle;
        private Vector3 leftClosedLocalPos;
        private Vector3 rightClosedLocalPos;
        private bool initialPosCached;
        private float doorOpenRatio = 1.0f; // 1 = open, 0 = closed
        private Transform playerTransform;
        private Rigidbody2D playerRb;
        private GUIStyle cachedPromptStyle;
        private int cachedPromptFontSize = -1;

        public static FactoryLockdownRoomController ActiveLockedRoom { get; private set; }

        private static readonly Color IdleLampColor = new Color(1.0f, 0.65f, 0.20f, 0.85f);
        private static readonly Color LockedLampColor = new Color(1.0f, 0.16f, 0.16f, 1.0f);
        private static readonly Color ClearedLampColor = new Color(0.20f, 1.0f, 0.48f, 1.0f);

        public int OwnerSectorIndex => ownerSectorIndex;
        public bool IsLockedInCombat => state == LockdownState.LockedCombat;
        public bool IsAwaitingConsole => state == LockdownState.AwaitingConsoleUnlock;
        public bool IsRoomSealed => state == LockdownState.LockedCombat || state == LockdownState.AwaitingConsoleUnlock;
        public bool IsClearedAndOpened => state == LockdownState.UnlockedCleared;

        public void Configure(
            int sectorIdx,
            Vector2 min,
            Vector2 max,
            Transform leftDoorTr,
            BoxCollider2D leftCol,
            Transform rightDoorTr,
            BoxCollider2D rightCol,
            Transform consoleTr,
            SpriteRenderer consoleSr,
            Sprite lockedSp,
            Sprite unlockedSp,
            SpriteRenderer[] lamps,
            List<EnemyBase> extraEnemies,
            BoxCollider2D floorCol = null,
            BoxCollider2D ceilingCol = null)
        {
            ownerSectorIndex = sectorIdx;
            roomMin = min;
            roomMax = max;
            leftDoorTransform = leftDoorTr;
            leftDoorCollider = leftCol;
            rightDoorTransform = rightDoorTr;
            rightDoorCollider = rightCol;
            floorSealCollider = floorCol;
            ceilingSealCollider = ceilingCol;
            consoleTransform = consoleTr;
            consoleRenderer = consoleSr;
            lockedConsoleSprite = lockedSp;
            unlockedConsoleSprite = unlockedSp;
            alarmLampRenderers = lamps;
            lockdownEnemies = extraEnemies ?? new List<EnemyBase>();
            CacheDoorPositions();
        }

        private void CacheDoorPositions()
        {
            if (initialPosCached) return;
            if (leftDoorTransform != null) leftClosedLocalPos = leftDoorTransform.localPosition;
            if (rightDoorTransform != null) rightClosedLocalPos = rightDoorTransform.localPosition;
            initialPosCached = true;
        }

        private void Awake()
        {
            CacheDoorPositions();
        }

        private void Start()
        {
            SetInitialOpenState();
        }

        private void SetInitialOpenState()
        {
            if (ActiveLockedRoom == this) ActiveLockedRoom = null;
            state = LockdownState.Idle;
            doorOpenRatio = 1.0f;
            ApplyDoorVisuals(1.0f);
            if (leftDoorCollider != null) leftDoorCollider.enabled = false;
            if (rightDoorCollider != null) rightDoorCollider.enabled = false;
            if (floorSealCollider != null) floorSealCollider.enabled = true;
            if (ceilingSealCollider != null) ceilingSealCollider.enabled = true;
            if (consoleRenderer != null && lockedConsoleSprite != null) consoleRenderer.sprite = lockedConsoleSprite;
            ApplyLampColors(IdleLampColor);

            if (lockdownEnemies != null)
            {
                for (int i = 0; i < lockdownEnemies.Count; i++)
                {
                    var e = lockdownEnemies[i];
                    if (e == null) continue;
                    var marker = e.GetComponent<SlumOptionalEnemyMarker>();
                    if (marker != null) marker.hasBecomeRequired = false;
                    e.gameObject.SetActive(false);
                }
            }
        }

        private void Update()
        {
            if (playerTransform == null)
            {
                GameObject pl = GameObject.Find("Player_CROW");
                if (pl != null) playerTransform = pl.transform;
                if (playerTransform == null) return;
            }

            Vector3 p = playerTransform.position;

            if (state == LockdownState.Idle)
            {
                // Trigger when player steps inside the inner trap zone
                if (p.x >= roomMin.x + 2.2f && p.x <= roomMax.x - 2.2f &&
                    p.y >= roomMin.y - 0.3f && p.y <= roomMax.y + 0.5f)
                {
                    TriggerLockdownTrap();
                }
            }
            else if (state == LockdownState.LockedCombat)
            {
                doorOpenRatio = Mathf.MoveTowards(doorOpenRatio, 0f, doorSlideSpeed * Time.deltaTime);
                ApplyDoorVisuals(doorOpenRatio);

                float pulse = 0.55f + 0.45f * Mathf.Sin(Time.time * 10.0f);
                ApplyLampColors(Color.Lerp(new Color(0.45f, 0.05f, 0.05f, 1f), LockedLampColor, pulse));

                bool allDead = true;
                if (lockdownEnemies != null)
                {
                    for (int i = 0; i < lockdownEnemies.Count; i++)
                    {
                        var e = lockdownEnemies[i];
                        if (e != null && e.gameObject.activeInHierarchy && !e.IsDead)
                        {
                            allDead = false;
                            break;
                        }
                    }
                }

                if (allDead)
                {
                    EnterAwaitingConsoleUnlock();
                }
            }
            else if (state == LockdownState.AwaitingConsoleUnlock)
            {
                doorOpenRatio = Mathf.MoveTowards(doorOpenRatio, 0f, doorSlideSpeed * Time.deltaTime);
                ApplyDoorVisuals(doorOpenRatio);

                bool inRange = IsPlayerInConsoleRange();
                if (inRange && Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
                {
                    UnlockAndOpenBlastDoors();
                }
            }
            else if (state == LockdownState.UnlockedCleared)
            {
                if (doorOpenRatio < 1.0f)
                {
                    doorOpenRatio = Mathf.MoveTowards(doorOpenRatio, 1.0f, doorSlideSpeed * Time.deltaTime);
                    ApplyDoorVisuals(doorOpenRatio);
                }
            }
        }

        public bool IsPlayerInConsoleRange()
        {
            if (playerTransform == null) return false;
            Vector3 refPos = consoleTransform != null ? consoleTransform.position : transform.position;
            if (Vector2.Distance(playerTransform.position, refPos) <= consoleInteractRadius) return true;
            // Also allow pressing E anywhere inside the room once enemies are cleared
            Vector3 p = playerTransform.position;
            return p.x >= roomMin.x - 1.0f && p.x <= roomMax.x + 1.0f &&
                   p.y >= roomMin.y - 0.5f && p.y <= roomMax.y + 1.0f;
        }

        public void TriggerLockdownTrap()
        {
            if (state != LockdownState.Idle) return;
            state = LockdownState.LockedCombat;
            ActiveLockedRoom = this;
            doorOpenRatio = 0f;
            ApplyDoorVisuals(0f);

            if (leftDoorCollider != null) leftDoorCollider.enabled = true;
            if (rightDoorCollider != null) rightDoorCollider.enabled = true;
            if (floorSealCollider != null) floorSealCollider.enabled = true;
            if (ceilingSealCollider != null) ceilingSealCollider.enabled = true;

            EnforceRoomContainment(isFixedStep: false);

            if (lockdownEnemies != null)
            {
                for (int i = 0; i < lockdownEnemies.Count; i++)
                {
                    var e = lockdownEnemies[i];
                    if (e == null) continue;
                    e.gameObject.SetActive(true);
                    e.ResetEnemy();
                    var marker = e.GetComponent<SlumOptionalEnemyMarker>();
                    if (marker != null) marker.hasBecomeRequired = true;
                    e.ForceAlertPlayer(30f, persistent: true);
                    if (Application.isPlaying)
                    {
                        Hitbox.SpawnSparkEffect((Vector2)e.transform.position + new Vector2(0f, 0.8f), new Color(1.0f, 0.35f, 0.25f, 1f), 0.55f, 0.16f);
                    }
                }
            }

            if (Application.isPlaying && CameraFollow.Instance != null)
            {
                CameraFollow.Instance.Shake(0.18f, 0.18f);
            }
            if (Application.isPlaying)
            {
                CROW.Audio.SfxManager.PlayAtWorldPos(CROW.Audio.SfxId.GateLockdown, transform.position, 32f, 0.98f, 0.92f, 1.00f, 0.1f, respectSlowMoPitch: true);
            }
        }

        private void EnterAwaitingConsoleUnlock()
        {
            state = LockdownState.AwaitingConsoleUnlock;
            ApplyLampColors(ClearedLampColor);
            if (consoleRenderer != null && unlockedConsoleSprite != null)
            {
                consoleRenderer.sprite = unlockedConsoleSprite;
            }
        }

        public void UnlockAndOpenBlastDoors()
        {
            if (state != LockdownState.AwaitingConsoleUnlock && state != LockdownState.LockedCombat) return;
            state = LockdownState.UnlockedCleared;
            CROW.Audio.SfxManager.PlayAtWorldPos(CROW.Audio.SfxId.GateLockdown, transform.position, 32f, 0.96f, 0.96f, 1.05f, 0.1f, respectSlowMoPitch: true);
            if (ActiveLockedRoom == this) ActiveLockedRoom = null;
            if (leftDoorCollider != null) leftDoorCollider.enabled = false;
            if (rightDoorCollider != null) rightDoorCollider.enabled = false;
            if (floorSealCollider != null) floorSealCollider.enabled = true;
            if (ceilingSealCollider != null) ceilingSealCollider.enabled = true;
            ApplyLampColors(ClearedLampColor);
            if (consoleRenderer != null && unlockedConsoleSprite != null)
            {
                consoleRenderer.sprite = unlockedConsoleSprite;
            }
            if (Application.isPlaying && CameraFollow.Instance != null)
            {
                CameraFollow.Instance.Shake(0.14f, 0.14f);
            }
        }

        private void ApplyDoorVisuals(float openRatio)
        {
            CacheDoorPositions();
            Vector3 offset = new Vector3(0f, openSlideHeight * Mathf.Clamp01(openRatio), 0f);
            if (leftDoorTransform != null) leftDoorTransform.localPosition = leftClosedLocalPos + offset;
            if (rightDoorTransform != null) rightDoorTransform.localPosition = rightClosedLocalPos + offset;
        }

        private void ApplyLampColors(Color c)
        {
            if (alarmLampRenderers == null) return;
            for (int i = 0; i < alarmLampRenderers.Length; i++)
            {
                if (alarmLampRenderers[i] != null) alarmLampRenderers[i].color = c;
            }
        }

        public Vector2 ClampPositionInsideSealedRoom(Vector2 desiredPos)
        {
            if (!IsRoomSealed) return desiredPos;
            float minX = roomMin.x + 0.85f;
            float maxX = roomMax.x - 0.85f;
            float minY = roomMin.y;
            float maxY = roomMin.y + 1.55f;
            return new Vector2(
                Mathf.Clamp(desiredPos.x, minX, maxX),
                Mathf.Clamp(desiredPos.y, minY, maxY));
        }

        private void FixedUpdate()
        {
            if (IsRoomSealed)
            {
                EnforceRoomContainment(isFixedStep: true);
            }
        }

        private void LateUpdate()
        {
            if (IsRoomSealed)
            {
                EnforceRoomContainment(isFixedStep: false);
            }
        }

        private void EnforceRoomContainment(bool isFixedStep)
        {
            if (!IsRoomSealed) return;
            if (playerTransform == null)
            {
                GameObject pl = GameObject.Find("Player_CROW");
                if (pl != null)
                {
                    playerTransform = pl.transform;
                    playerRb = pl.GetComponent<Rigidbody2D>();
                }
            }
            if (playerTransform == null) return;
            if (playerRb == null) playerRb = playerTransform.GetComponent<Rigidbody2D>();

            var pm = playerTransform.GetComponent<CROW.Player.PlayerMovement>();
            if (pm != null)
            {
                if (pm.IsClimbingStairs) pm.DismountStair();
                pm.CancelPendingDropThrough();
            }

            float minX = roomMin.x + 0.85f;
            float maxX = roomMax.x - 0.85f;
            float minY = roomMin.y;
            float maxY = roomMin.y + 1.55f;

            Vector3 pos = (isFixedStep && playerRb != null)
                ? new Vector3(playerRb.position.x, playerRb.position.y, playerTransform.position.z)
                : playerTransform.position;
            Vector2 vel = playerRb != null ? playerRb.linearVelocity : Vector2.zero;
            float dt = isFixedStep ? Time.fixedDeltaTime : 0f;

            float predX = pos.x + vel.x * dt;
            float predY = pos.y + vel.y * dt;
            bool clamped = false;

            if (pos.x < minX || pos.x > maxX || predX < minX || predX > maxX)
            {
                float cx = Mathf.Clamp(pos.x, minX, maxX);
                if (!Mathf.Approximately(cx, pos.x)) { pos.x = cx; clamped = true; }
                if (playerRb != null && ((predX < minX && vel.x < 0f) || (predX > maxX && vel.x > 0f)))
                {
                    vel.x = 0f;
                    playerRb.linearVelocity = vel;
                }
            }

            if (pos.y < minY || pos.y > maxY || predY < minY || predY > maxY)
            {
                float cy = Mathf.Clamp(pos.y, minY, maxY);
                if (!Mathf.Approximately(cy, pos.y)) { pos.y = cy; clamped = true; }
                if (playerRb != null && ((predY < minY && vel.y < 0f) || (predY > maxY && vel.y > 0f)))
                {
                    vel.y = 0f;
                    playerRb.linearVelocity = vel;
                }
            }

            if (clamped)
            {
                playerTransform.position = pos;
                if (playerRb != null) playerRb.position = new Vector2(pos.x, pos.y);
            }

            if (lockdownEnemies != null)
            {
                for (int i = 0; i < lockdownEnemies.Count; i++)
                {
                    var e = lockdownEnemies[i];
                    if (e == null || !e.gameObject.activeInHierarchy || e.IsDead) continue;
                    Vector3 ep = e.transform.position;
                    if (ep.x < minX || ep.x > maxX || ep.y < minY - 0.1f || ep.y > maxY)
                    {
                        ep.x = Mathf.Clamp(ep.x, minX, maxX);
                        ep.y = Mathf.Clamp(ep.y, minY + 0.04f, maxY);
                        e.transform.position = ep;
                        var erb = e.GetComponent<Rigidbody2D>();
                        if (erb != null) erb.position = new Vector2(ep.x, ep.y);
                    }
                }
            }
        }

        public void ResetForSectorRetry(bool hasEnteredLowerZone)
        {
            SetInitialOpenState();
        }

        private void OnGUI()
        {
            if (state != LockdownState.AwaitingConsoleUnlock && state != LockdownState.LockedCombat) return;
            if (playerTransform == null) return;

            Vector3 p = playerTransform.position;
            if (p.x < roomMin.x - 4.0f || p.x > roomMax.x + 4.0f || p.y < roomMin.y - 2.0f || p.y > roomMax.y + 3.0f) return;

            float s = Mathf.Clamp(Screen.height / 1080f, 0.72f, 1.35f);
            int fSize = Mathf.Max(11, Mathf.RoundToInt(15f * s));
            if (cachedPromptStyle == null || cachedPromptFontSize != fSize)
            {
                cachedPromptFontSize = fSize;
                cachedPromptStyle = new GUIStyle(GUI.skin.label)
                {
                    font = CrowHudFontsAndArt.GetDisplayFont(),
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = fSize,
                    fontStyle = FontStyle.Bold
                };
            }

            string msg = state == LockdownState.LockedCombat
                ? "🚨 [경보 락다운 밀실 봉쇄!] 내부 매복 적을 모두 처치하세요!"
                : "★ [밀실 적 전멸!] 제어 콘솔에서 [E] 키를 눌러 유압 방폭 격벽을 여세요 ★";

            float w = Mathf.Min(Screen.width - 32f * s, Mathf.Round(580f * s));
            float h = Mathf.Round(38f * s);
            Rect r = new Rect(Mathf.Round((Screen.width - w) * 0.5f), Mathf.Round(112f * s), w, h);
            Color prev = GUI.color;
            GUI.color = new Color(0.05f, 0.08f, 0.12f, 0.88f);
            GUI.DrawTexture(r, CrowHudFontsAndArt.WhiteTex);
            cachedPromptStyle.normal.textColor = state == LockdownState.LockedCombat
                ? new Color(1.0f, 0.35f, 0.35f, 1.0f)
                : new Color(0.35f, 1.0f, 0.62f, 1.0f);
            GUI.color = prev;
            GUI.Label(r, msg, cachedPromptStyle);
        }
    }
}
