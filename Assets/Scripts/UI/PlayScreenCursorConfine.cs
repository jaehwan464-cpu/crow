using UnityEngine;
using UnityEngine.InputSystem;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace CROW.UI
{
    /// <summary>
    /// 플레이 중 마우스 커서가 게임 화면 밖으로 나가지 않도록 Confined 상태로 유지하고,
    /// ESC 입력 시 커서 제한을 해제하며 게임 화면 내부 클릭 또는 ESC 재입력 시 다시 제한합니다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayScreenCursorConfine : MonoBehaviour
    {
        private static PlayScreenCursorConfine instance;

        [SerializeField] private bool confineOnStart = true;
        [SerializeField] private bool reconfineOnViewportClick = true;

        private bool releasedByEsc;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureInstance()
        {
            if (instance != null)
            {
                return;
            }

            PlayScreenCursorConfine existing = FindFirstObjectByType<PlayScreenCursorConfine>();
            if (existing != null)
            {
                instance = existing;
                DontDestroyOnLoad(existing.gameObject);
                return;
            }

            GameObject go = new GameObject("[PlayScreenCursorConfine]");
            instance = go.AddComponent<PlayScreenCursorConfine>();
            DontDestroyOnLoad(go);
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }

            instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private void Start()
        {
            releasedByEsc = !confineOnStart;
            SyncCursorLockState();
        }

        private void OnEnable()
        {
#if UNITY_EDITOR
            EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
#endif
            SyncCursorLockState();
        }

        private void OnDisable()
        {
#if UNITY_EDITOR
            EditorApplication.playModeStateChanged -= HandlePlayModeStateChanged;
#endif
            ReleaseCursorLock();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
            {
                ReleaseCursorLock();
                return;
            }

            SyncCursorLockState();
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus)
            {
                ReleaseCursorLock();
                return;
            }

            SyncCursorLockState();
        }

        private void OnApplicationQuit()
        {
            ReleaseCursorLock();
        }

        private void Update()
        {
            bool titleScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "00_Title";
            if (titleScene || KatanaGameLoopUI.IsBlockingGameplayInput)
            {
                if (!releasedByEsc)
                {
                    SetReleasedByEsc(true);
                }
                return;
            }

            if (releasedByEsc && reconfineOnViewportClick && WasClickInsideViewportThisFrame())
            {
                SetReleasedByEsc(false);
                return;
            }

            SyncCursorLockState();
        }

        /// <summary>
        /// ESC 해제 상태를 수동으로 전환합니다. (테스트 및 UI 연동용)
        /// </summary>
        public void SetReleasedByEsc(bool released)
        {
            releasedByEsc = released;
            if (releasedByEsc)
            {
                ReleaseCursorLock();
                Cursor.visible = true;
            }
            else
            {
                SyncCursorLockState();
            }
        }

        public static bool IsCursorReleased => instance != null && instance.releasedByEsc;

        public bool IsConfined => !releasedByEsc && Cursor.lockState == CursorLockMode.Confined;
        public bool IsReleasedByEsc => releasedByEsc;

        private void SyncCursorLockState()
        {
            if (releasedByEsc || !Application.isFocused)
            {
                if (Cursor.lockState != CursorLockMode.None)
                {
                    Cursor.lockState = CursorLockMode.None;
                }
                return;
            }

            if (Cursor.lockState != CursorLockMode.Confined)
            {
                Cursor.lockState = CursorLockMode.Confined;
            }
        }

        private static void ReleaseCursorLock()
        {
            if (Cursor.lockState != CursorLockMode.None)
            {
                Cursor.lockState = CursorLockMode.None;
            }
        }

        private static bool WasClickInsideViewportThisFrame()
        {
            if (!Application.isFocused || Mouse.current == null)
            {
                return false;
            }

            bool clicked = Mouse.current.leftButton.wasPressedThisFrame
                || Mouse.current.rightButton.wasPressedThisFrame;
            if (!clicked)
            {
                return false;
            }

            Vector2 pos = Mouse.current.position.ReadValue();
            return pos.x > 1f
                && pos.x < Screen.width - 1f
                && pos.y > 1f
                && pos.y < Screen.height - 1f;
        }

#if UNITY_EDITOR
        private static void HandlePlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingPlayMode || state == PlayModeStateChange.EnteredEditMode)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }
#endif
    }
}
