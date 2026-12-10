using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CROW.Editor
{
    /// <summary>
    /// Git 클론/압축 해제 직후(Library/LastSceneManagerSetup.txt 부재 시) 에디터가 빈 Untitled 씬으로 열리면
    /// 자동으로 시작 타이틀 씬(00_Title.unity)을 열어주는 초기화 유틸리티입니다.
    /// 이미 저장된 스테이지 씬이 열려 있거나 수정 중인 씬은 건드리지 않습니다.
    /// </summary>
    [InitializeOnLoad]
    public static class InitialTitleSceneLoader
    {
        private const string TitleScenePath = "Assets/Scenes/00_Title.unity";
        private const string SessionCheckedKey = "CROW_InitialTitleSceneChecked";

        static InitialTitleSceneLoader()
        {
            EditorApplication.delayCall += OnEditorStartupDelayCall;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        private static void OnEditorStartupDelayCall()
        {
            if (SessionState.GetBool(SessionCheckedKey, false))
            {
                return;
            }
            SessionState.SetBool(SessionCheckedKey, true);
            TryOpenTitleSceneIfUntitled();
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode || Application.isBatchMode)
            {
                return;
            }

            Scene active = SceneManager.GetActiveScene();
            if (string.IsNullOrEmpty(active.path) &&
                SceneManager.sceneCount == 1 &&
                active.rootCount <= 2 &&
                File.Exists(TitleScenePath))
            {
                SceneManager.LoadScene("00_Title");
            }
        }

        public static bool TryOpenTitleSceneIfUntitled()
        {
            if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return false;
            }

            if (!File.Exists(TitleScenePath))
            {
                return false;
            }

            Scene active = SceneManager.GetActiveScene();
            if (!string.IsNullOrEmpty(active.path) || active.isDirty || SceneManager.sceneCount != 1)
            {
                return false;
            }

            EditorSceneManager.OpenScene(TitleScenePath, OpenSceneMode.Single);
            return true;
        }
    }
}
