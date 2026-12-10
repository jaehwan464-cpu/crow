using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using CROW.Boss;
using CROW.Combat;
using CROW.Environment;
using CROW.UI;

namespace CROW.Audio
{
    public enum BgmTrackId
    {
        None = 0,
        Title = 1,
        Suspense = 2,
        Slum = 3,
        Factory = 4,
        Boss = 5
    }

    /// <summary>
    /// 전역 BGM 재생·인트로→루프 스케줄링·크로스페이드·일시정지 로우패스·슬로모션 피치·무전 덕킹을 관리합니다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BgmManager : MonoBehaviour
    {
        private const string ResourcesBgmRoot = "Audio/BGM/";

        private sealed class Deck
        {
            public GameObject root;
            public AudioSource introSource;
            public AudioSource loopSource;
            public AudioLowPassFilter introFilter;
            public AudioLowPassFilter loopFilter;
            public float mixWeight;
            public BgmTrackId trackId;
        }

        private sealed class TrackClips
        {
            public AudioClip intro;
            public AudioClip loop;
        }

        public static BgmManager Instance { get; private set; }

        private readonly Dictionary<BgmTrackId, TrackClips> clipCache = new Dictionary<BgmTrackId, TrackClips>(8);
        private readonly Deck[] decks = new Deck[2];
        private int activeDeckIndex = 0;

        private BgmTrackId currentTrack = BgmTrackId.None;
        private float currentFadeSpeed = 2.5f;
        private float currentCutoffHz = 22000f;
        private float currentPitch = 1f;
        private float currentDuckGain = 1f;

        private float cachedIntroLength = 0f;
        private double scheduledLoopDspStart = -1d;

        public BgmTrackId CurrentTrack => currentTrack;
        public bool IsPlayingAny =>
            (decks[0] != null && ((decks[0].introSource != null && decks[0].introSource.isPlaying) || (decks[0].loopSource != null && decks[0].loopSource.isPlaying))) ||
            (decks[1] != null && ((decks[1].introSource != null && decks[1].introSource.isPlaying) || (decks[1].loopSource != null && decks[1].loopSource.isPlaying)));

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureBootstrapped()
        {
            if (Instance != null) return;
            BgmManager existing = FindFirstObjectByType<BgmManager>();
            if (existing != null)
            {
                Instance = existing;
                DontDestroyOnLoad(existing.gameObject);
                return;
            }

            GameObject go = new GameObject("[BgmManager]");
            Instance = go.AddComponent<BgmManager>();
            DontDestroyOnLoad(go);
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
            EnsureDecks();
            PreloadTrackTable();
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void EnsureDecks()
        {
            for (int i = 0; i < decks.Length; i++)
            {
                if (decks[i] != null && decks[i].root != null) continue;

                GameObject deckRoot = new GameObject($"BgmDeck_{i}");
                deckRoot.transform.SetParent(transform, false);

                GameObject introGo = new GameObject("Intro");
                introGo.transform.SetParent(deckRoot.transform, false);
                AudioSource introSrc = CreateBgmAudioSource(introGo, loop: false);
                AudioLowPassFilter introLp = CreateLowPass(introGo);

                GameObject loopGo = new GameObject("Loop");
                loopGo.transform.SetParent(deckRoot.transform, false);
                AudioSource loopSrc = CreateBgmAudioSource(loopGo, loop: true);
                AudioLowPassFilter loopLp = CreateLowPass(loopGo);

                decks[i] = new Deck
                {
                    root = deckRoot,
                    introSource = introSrc,
                    loopSource = loopSrc,
                    introFilter = introLp,
                    loopFilter = loopLp,
                    mixWeight = 0f,
                    trackId = BgmTrackId.None
                };
            }
        }

        private static AudioSource CreateBgmAudioSource(GameObject target, bool loop)
        {
            AudioSource src = target.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = 0f;
            src.dopplerLevel = 0f;
            src.ignoreListenerPause = true;
            src.priority = 32;
            src.volume = 0f;
            src.outputAudioMixerGroup = SfxManager.GetMixerGroup("BGM");
            return src;
        }

        private static AudioLowPassFilter CreateLowPass(GameObject target)
        {
            AudioLowPassFilter lp = target.AddComponent<AudioLowPassFilter>();
            lp.cutoffFrequency = 22000f;
            lp.lowpassResonanceQ = 1.0f;
            lp.enabled = false;
            return lp;
        }

        private void PreloadTrackTable()
        {
            RegisterTrack(BgmTrackId.Title, null, "BGM_Title_Dossier");
            RegisterTrack(BgmTrackId.Suspense, null, "BGM_Suspense_Radio");
            RegisterTrack(BgmTrackId.Slum, "BGM_Slum_Intro", "BGM_Slum_Loop");
            RegisterTrack(BgmTrackId.Factory, "BGM_Factory_Intro", "BGM_Factory_Loop");
            RegisterTrack(BgmTrackId.Boss, "BGM_Boss_Intro", "BGM_Boss_Loop");
        }

        private void RegisterTrack(BgmTrackId id, string introResourceName, string loopResourceName)
        {
            AudioClip introClip = string.IsNullOrEmpty(introResourceName)
                ? null
                : Resources.Load<AudioClip>(ResourcesBgmRoot + introResourceName);
            AudioClip loopClip = string.IsNullOrEmpty(loopResourceName)
                ? null
                : Resources.Load<AudioClip>(ResourcesBgmRoot + loopResourceName);

            clipCache[id] = new TrackClips
            {
                intro = introClip,
                loop = loopClip
            };
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            EvaluateAndApplyTrack(immediate: false);
        }

        private void Update()
        {
            EvaluateAndApplyTrack(immediate: false);
            UpdateModulationAndCrossfade(Time.unscaledDeltaTime);
        }

        private void EvaluateAndApplyTrack(bool immediate)
        {
            ResolveDesiredTrack(out BgmTrackId desired, out bool skipIntro, out float fadeSpeed, out bool hardCut);

            if (desired == currentTrack) return;

            if (desired == BgmTrackId.None)
            {
                StopAll(hardCut ? 14f : fadeSpeed);
                return;
            }

            PlayTrack(desired, skipIntro, immediate ? 20f : fadeSpeed);
        }

        private static void ResolveDesiredTrack(out BgmTrackId desired, out bool skipIntro, out float fadeSpeed, out bool hardCut)
        {
            skipIntro = false;
            fadeSpeed = 2.4f;
            hardCut = false;

            string sceneName = SceneManager.GetActiveScene().name;
            if (sceneName == "00_Title")
            {
                var titleCtrl = FindFirstObjectByType<TitleScreenController>();
                if (titleCtrl != null && titleCtrl.CurrentState == TitleScreenController.ScreenState.LoadingStage)
                {
                    desired = BgmTrackId.None;
                    fadeSpeed = 2.8f;
                    return;
                }

                desired = BgmTrackId.Title;
                fadeSpeed = 2.0f;
                return;
            }

            if (sceneName == "00_Tutorial_Gate")
            {
                // 튜토리얼 구역은 BGM 없이 효과음과 대사 사운드만 재생
                desired = BgmTrackId.None;
                fadeSpeed = 2.8f;
                return;
            }

            if (sceneName == "01_Slum_Early" || sceneName == "02_Slum_Late")
            {
                desired = BgmTrackId.Slum;
                // 02_Slum_Late에 캠페인 이어서 진입 시 이미 슬럼 트랙이면 자연 유지, 직접 진입 시 루프 바로 재생 가능
                if (sceneName == "02_Slum_Late")
                {
                    skipIntro = true;
                }
                fadeSpeed = 2.4f;
                return;
            }

            if (sceneName == "03_Factory_Lower" || sceneName == "04_Factory_Upper")
            {
                desired = BgmTrackId.Factory;
                if (sceneName == "04_Factory_Upper")
                {
                    skipIntro = true;
                }
                fadeSpeed = 2.2f;
                return;
            }

            if (sceneName == "05_Boss_Prototype")
            {
                var ending = FactoryOwnerEndingController.Instance;
                if (ending != null && ending.IsOwnerExecuted)
                {
                    // 엔딩곡 제외 요청에 따라 공장주 처단 직후 정적(무음) 전환
                    desired = BgmTrackId.None;
                    hardCut = true;
                    fadeSpeed = 16.0f;
                    return;
                }

                if (ending != null && ending.IsDialogueActive)
                {
                    desired = BgmTrackId.Suspense;
                    fadeSpeed = 1.6f;
                    return;
                }

                var enc = BossRoomEncounterController.Instance;
                if (enc != null)
                {
                    if (enc.EncounterCompleted)
                    {
                        // 보스 격파 직후 격납고 블랙아웃 정적 연출
                        desired = BgmTrackId.None;
                        hardCut = true;
                        fadeSpeed = 14.0f;
                        return;
                    }

                    if (enc.EncounterStarted)
                    {
                        desired = BgmTrackId.Boss;
                        skipIntro = true; // 교전 개시 즉시 드롭으로 돌입
                        fadeSpeed = 5.5f;
                        return;
                    }
                }

                desired = BgmTrackId.Suspense;
                fadeSpeed = 2.0f;
                return;
            }

            desired = BgmTrackId.None;
        }

        public void PlayTrack(BgmTrackId trackId, bool skipIntro = false, float fadeSpeed = 2.4f)
        {
            EnsureDecks();
            if (!clipCache.TryGetValue(trackId, out TrackClips clips) || clips == null || clips.loop == null)
            {
                currentTrack = BgmTrackId.None;
                return;
            }

            currentTrack = trackId;
            currentFadeSpeed = Mathf.Max(0.4f, fadeSpeed);

            activeDeckIndex = 1 - activeDeckIndex;
            Deck next = decks[activeDeckIndex];
            StopDeckSources(next);
            next.trackId = trackId;
            next.mixWeight = 0f;

            AudioClip introClip = (!skipIntro && clips.intro != null) ? clips.intro : null;
            AudioClip loopClip = clips.loop;

            if (introClip != null)
            {
                double startDsp = AudioSettings.dspTime + 0.04d;
                double loopStartDsp = startDsp + introClip.length;

                next.introSource.clip = introClip;
                next.loopSource.clip = loopClip;
                next.introSource.PlayScheduled(startDsp);
                next.introSource.SetScheduledEndTime(loopStartDsp);
                next.loopSource.PlayScheduled(loopStartDsp);

                cachedIntroLength = introClip.length;
                scheduledLoopDspStart = loopStartDsp;
            }
            else
            {
                next.introSource.clip = null;
                next.loopSource.clip = loopClip;
                next.loopSource.Play();

                cachedIntroLength = 0f;
                scheduledLoopDspStart = -1d;
            }
        }

        public void StopAll(float fadeSpeed = 3.0f)
        {
            currentTrack = BgmTrackId.None;
            currentFadeSpeed = Mathf.Max(0.4f, fadeSpeed);
        }

        private static void StopDeckSources(Deck deck)
        {
            if (deck == null) return;
            if (deck.introSource != null)
            {
                deck.introSource.Stop();
                deck.introSource.clip = null;
            }
            if (deck.loopSource != null)
            {
                deck.loopSource.Stop();
                deck.loopSource.clip = null;
            }
            deck.trackId = BgmTrackId.None;
        }

        private void UpdateModulationAndCrossfade(float udt)
        {
            if (udt <= 0f) return;

            bool paused = KatanaGameLoopUI.IsPaused;
            bool deathRewind = KatanaGameLoopUI.IsDeathRewindActive;
            bool slowMo = !paused && ((TimeController.Instance != null && TimeController.Instance.IsSlowMotionActive) ||
                                      TutorialGateController.IsBulletFreezeWaiting);

            bool commsDuck = StageEntryCommsController.IsAnyCommsActive ||
                             BossRoomEncounterController.IsPreBossRadioCutscene ||
                             (FactoryOwnerEndingController.Instance != null && FactoryOwnerEndingController.Instance.IsDialogueActive);

            float targetCutoff = paused ? 820f : (slowMo ? 2600f : 22000f);
            float targetPitch = paused ? 1.0f : (slowMo ? 0.72f : (deathRewind ? 0.86f : 1.0f));
            float targetDuck = paused ? 0.45f : (deathRewind ? 0.58f : (commsDuck ? 0.66f : 1.0f));

            currentCutoffHz = Mathf.Lerp(currentCutoffHz, targetCutoff, Mathf.Clamp01(udt * 10f));
            currentPitch = Mathf.Lerp(currentPitch, targetPitch, Mathf.Clamp01(udt * 12f));
            currentDuckGain = Mathf.Lerp(currentDuckGain, targetDuck, Mathf.Clamp01(udt * 7f));

            float bgmGain = GameSettingsManager.EffectiveBgmGain * currentDuckGain;

            for (int i = 0; i < decks.Length; i++)
            {
                Deck deck = decks[i];
                if (deck == null) continue;

                bool isActive = (i == activeDeckIndex) && (currentTrack != BgmTrackId.None);
                float targetWeight = isActive ? 1f : 0f;
                deck.mixWeight = Mathf.MoveTowards(deck.mixWeight, targetWeight, udt * currentFadeSpeed);

                float vol = deck.mixWeight * bgmGain;
                ApplyDeckAudioParams(deck, vol, currentPitch, currentCutoffHz);

                if (!isActive && deck.mixWeight <= 0.001f && deck.trackId != BgmTrackId.None)
                {
                    StopDeckSources(deck);
                }
            }

            // Intro 중 슬로모션으로 pitch 변경 시 예약된 Loop 시작 시각을 안전하게 동기화할 필요는 없으나
            // Intro가 이미 끝난 뒤에는 introSource.Stop()으로 불필요한 재생 상태 정리
            Deck activeDeck = decks[activeDeckIndex];
            if (activeDeck != null && scheduledLoopDspStart > 0d && cachedIntroLength > 0f &&
                AudioSettings.dspTime > scheduledLoopDspStart + 0.15d)
            {
                if (activeDeck.introSource != null && activeDeck.introSource.isPlaying)
                {
                    activeDeck.introSource.Stop();
                }
                scheduledLoopDspStart = -1d;
            }
        }

        private static void ApplyDeckAudioParams(Deck deck, float volume, float pitch, float cutoffHz)
        {
            if (deck.introSource != null)
            {
                deck.introSource.volume = volume;
                deck.introSource.pitch = pitch;
            }
            if (deck.loopSource != null)
            {
                deck.loopSource.volume = volume;
                deck.loopSource.pitch = pitch;
            }

            bool filterActive = cutoffHz < 19500f;
            if (deck.introFilter != null)
            {
                deck.introFilter.enabled = filterActive;
                if (filterActive)
                {
                    deck.introFilter.cutoffFrequency = cutoffHz;
                }
            }
            if (deck.loopFilter != null)
            {
                deck.loopFilter.enabled = filterActive;
                if (filterActive)
                {
                    deck.loopFilter.cutoffFrequency = cutoffHz;
                }
            }
        }
    }
}
