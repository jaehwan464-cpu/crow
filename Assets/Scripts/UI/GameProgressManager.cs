using UnityEngine;

namespace CROW.UI
{
    /// <summary>
    /// 캠페인 진행도, 마지막 도달 스테이지(CONTINUE), 스테이지별 해금/클리어/최단 기록을 PlayerPrefs로 영구 저장합니다.
    /// (옵션 설정 키 CROW_OPT_* 와 분리되어 진행도 초기화 시에도 사용자 설정이 유지됩니다.)
    /// </summary>
    public static class GameProgressManager
    {
        private const string PrefUnlockedMax = "CROW_PROG_UNLOCKED_MAX";
        private const string PrefContinueScene = "CROW_PROG_CONTINUE_SCENE";
        private const string PrefCampaignClear = "CROW_PROG_CAMPAIGN_CLEAR";
        private const string PrefStageClearedPrefix = "CROW_PROG_STG_CLEARED_";
        private const string PrefStageBestTimePrefix = "CROW_PROG_STG_TIME_";
        private const string PrefStageBestDeathsPrefix = "CROW_PROG_STG_DEATHS_";
        private const string PrefRunStageTimePrefix = "CROW_PROG_RUN_TIME_";
        private const string PrefRunStageDeathsPrefix = "CROW_PROG_RUN_DEATHS_";

        public static readonly string[] CampaignScenes =
        {
            "00_Tutorial_Gate",
            "01_Slum_Early",
            "02_Slum_Late",
            "03_Factory_Lower",
            "04_Factory_Upper",
            "05_Boss_Prototype"
        };

        public static readonly string[] CampaignDisplayNames =
        {
            "PROLOGUE - 슬럼 검문소",
            "STAGE 1 - 슬럼 외곽",
            "STAGE 2 - 슬럼 후반",
            "STAGE 3 - 공장 하층",
            "STAGE 4 - 공장 상층",
            "STAGE 5 - 격납고 보스"
        };

        private static bool initialized;
        private static int unlockedMaxIndex;
        private static string continueScene = string.Empty;
        private static bool campaignCompleted;

        public static int StageCount => CampaignScenes.Length;
        public static int UnlockedMaxIndex { get { EnsureInitialized(); return unlockedMaxIndex; } }
        public static string ContinueScene { get { EnsureInitialized(); return continueScene; } }
        public static bool CampaignCompleted { get { EnsureInitialized(); return campaignCompleted; } }
        public static bool IsSpeedrunUnlocked => CampaignCompleted;
        public static bool HasSaveData
        {
            get
            {
                EnsureInitialized();
                return !string.IsNullOrEmpty(continueScene) && IndexOfScene(continueScene) >= 0;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            EnsureInitialized();
        }

        public static void EnsureInitialized()
        {
            if (initialized) return;
            initialized = true;

            unlockedMaxIndex = Mathf.Clamp(PlayerPrefs.GetInt(PrefUnlockedMax, 0), 0, CampaignScenes.Length - 1);
            continueScene = PlayerPrefs.GetString(PrefContinueScene, string.Empty);
            campaignCompleted = PlayerPrefs.GetInt(PrefCampaignClear, 0) == 1;

            if (!string.IsNullOrEmpty(continueScene) && IndexOfScene(continueScene) < 0)
            {
                continueScene = string.Empty;
            }
        }

        public static int IndexOfScene(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return -1;
            for (int i = 0; i < CampaignScenes.Length; i++)
            {
                if (string.Equals(CampaignScenes[i], sceneName, System.StringComparison.Ordinal))
                {
                    return i;
                }
            }
            return -1;
        }

        public static string GetDisplayName(string sceneName)
        {
            int idx = IndexOfScene(sceneName);
            if (idx >= 0 && idx < CampaignDisplayNames.Length)
            {
                return CampaignDisplayNames[idx];
            }
            return sceneName ?? string.Empty;
        }

        public static bool IsStageUnlocked(int index)
        {
            EnsureInitialized();
            if (index <= 0) return true;
            if (index >= CampaignScenes.Length) return false;
            return index <= unlockedMaxIndex;
        }

        public static bool IsStageUnlocked(string sceneName)
        {
            int idx = IndexOfScene(sceneName);
            if (idx < 0) return true;
            return IsStageUnlocked(idx);
        }

        public static bool IsStageCleared(int index)
        {
            EnsureInitialized();
            if (index < 0 || index >= CampaignScenes.Length) return false;
            return PlayerPrefs.GetInt(PrefStageClearedPrefix + index, 0) == 1;
        }

        public static float GetBestTimeSeconds(int index)
        {
            EnsureInitialized();
            if (index < 0 || index >= CampaignScenes.Length) return -1f;
            return PlayerPrefs.GetFloat(PrefStageBestTimePrefix + index, -1f);
        }

        public static int GetBestDeaths(int index)
        {
            EnsureInitialized();
            if (index < 0 || index >= CampaignScenes.Length) return -1;
            return PlayerPrefs.GetInt(PrefStageBestDeathsPrefix + index, -1);
        }

        public static int GetClearedCount()
        {
            EnsureInitialized();
            int count = 0;
            for (int i = 0; i < CampaignScenes.Length; i++)
            {
                if (IsStageCleared(i)) count++;
            }
            return count;
        }

        public static bool IsCampaignAdvanceTransition(string fromScene, string toScene)
        {
            int fromIdx = IndexOfScene(fromScene);
            int toIdx = IndexOfScene(toScene);
            return fromIdx >= 0 && toIdx == fromIdx + 1;
        }

        public static void RecordStageEntered(string sceneName)
        {
            EnsureInitialized();
            int idx = IndexOfScene(sceneName);
            if (idx < 0) return;

            continueScene = CampaignScenes[idx];
            if (idx > unlockedMaxIndex)
            {
                unlockedMaxIndex = idx;
            }

            PlayerPrefs.SetString(PrefContinueScene, continueScene);
            PlayerPrefs.SetInt(PrefUnlockedMax, unlockedMaxIndex);
            PlayerPrefs.Save();
        }

        public static void RecordStageCleared(string sceneName, float clearTimeSeconds, int deaths)
        {
            EnsureInitialized();
            int idx = IndexOfScene(sceneName);
            if (idx < 0) return;

            PlayerPrefs.SetInt(PrefStageClearedPrefix + idx, 1);

            float validTime = Mathf.Max(0.1f, clearTimeSeconds);
            float prevTime = PlayerPrefs.GetFloat(PrefStageBestTimePrefix + idx, -1f);
            if (prevTime < 0f || validTime < prevTime)
            {
                PlayerPrefs.SetFloat(PrefStageBestTimePrefix + idx, validTime);
            }

            int validDeaths = Mathf.Max(0, deaths);
            int prevDeaths = PlayerPrefs.GetInt(PrefStageBestDeathsPrefix + idx, -1);
            if (prevDeaths < 0 || validDeaths < prevDeaths)
            {
                PlayerPrefs.SetInt(PrefStageBestDeathsPrefix + idx, validDeaths);
            }

            PlayerPrefs.SetFloat(PrefRunStageTimePrefix + idx, validTime);
            PlayerPrefs.SetInt(PrefRunStageDeathsPrefix + idx, validDeaths);

            if (idx + 1 < CampaignScenes.Length)
            {
                if (idx + 1 > unlockedMaxIndex)
                {
                    unlockedMaxIndex = idx + 1;
                }
                continueScene = CampaignScenes[idx + 1];
            }
            else
            {
                campaignCompleted = true;
                PlayerPrefs.SetInt(PrefCampaignClear, 1);
            }

            PlayerPrefs.SetInt(PrefUnlockedMax, unlockedMaxIndex);
            if (!string.IsNullOrEmpty(continueScene))
            {
                PlayerPrefs.SetString(PrefContinueScene, continueScene);
            }
            PlayerPrefs.Save();
        }

        public static void ResetCurrentRunStats()
        {
            EnsureInitialized();
            for (int i = 0; i < CampaignScenes.Length; i++)
            {
                PlayerPrefs.DeleteKey(PrefRunStageTimePrefix + i);
                PlayerPrefs.DeleteKey(PrefRunStageDeathsPrefix + i);
            }
            PlayerPrefs.Save();
        }

        public static void GetCampaignSummary(out float totalTimeSeconds, out int totalDeaths, out int recordedStages, out bool isFullRun)
        {
            EnsureInitialized();
            totalTimeSeconds = 0f;
            totalDeaths = 0;
            recordedStages = 0;

            for (int i = 0; i < CampaignScenes.Length; i++)
            {
                float stageTime = PlayerPrefs.GetFloat(PrefRunStageTimePrefix + i, -1f);
                if (stageTime < 0f)
                {
                    stageTime = PlayerPrefs.GetFloat(PrefStageBestTimePrefix + i, -1f);
                }

                if (stageTime >= 0f)
                {
                    totalTimeSeconds += stageTime;
                    recordedStages++;

                    int stageDeaths = PlayerPrefs.GetInt(PrefRunStageDeathsPrefix + i, -1);
                    if (stageDeaths < 0)
                    {
                        stageDeaths = Mathf.Max(0, PlayerPrefs.GetInt(PrefStageBestDeathsPrefix + i, 0));
                    }
                    totalDeaths += stageDeaths;
                }
            }

            isFullRun = recordedStages == CampaignScenes.Length;
        }

        public static void ResetAllProgress()
        {
            initialized = true;
            unlockedMaxIndex = 0;
            continueScene = string.Empty;
            campaignCompleted = false;

            PlayerPrefs.DeleteKey(PrefUnlockedMax);
            PlayerPrefs.DeleteKey(PrefContinueScene);
            PlayerPrefs.DeleteKey(PrefCampaignClear);
            for (int i = 0; i < CampaignScenes.Length; i++)
            {
                PlayerPrefs.DeleteKey(PrefStageClearedPrefix + i);
                PlayerPrefs.DeleteKey(PrefStageBestTimePrefix + i);
                PlayerPrefs.DeleteKey(PrefStageBestDeathsPrefix + i);
                PlayerPrefs.DeleteKey(PrefRunStageTimePrefix + i);
                PlayerPrefs.DeleteKey(PrefRunStageDeathsPrefix + i);
            }
            PlayerPrefs.Save();
        }

        public static string FormatTime(float seconds)
        {
            if (seconds < 0f) return "--:--.-";
            int mins = Mathf.FloorToInt(seconds / 60f);
            float secs = seconds % 60f;
            return $"{mins:00}:{secs:00.0}";
        }
    }
}
