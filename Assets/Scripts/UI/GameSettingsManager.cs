using System;
using UnityEngine;

namespace CROW.UI
{
    /// <summary>
    /// 전역 오디오, 디스플레이, 연출(스캔라인/화면 흔들림) 설정을 PlayerPrefs로 저장·적용하고
    /// 타이틀 화면 및 인게임 일시정지 메뉴에서 공유하는 Katana Zero 스타일 옵션 패널을 제공합니다.
    /// </summary>
    public static class GameSettingsManager
    {
        private const string PrefMasterVol = "CROW_OPT_MASTER_VOL";
        private const string PrefBgmVol = "CROW_OPT_BGM_VOL";
        private const string PrefSfxVol = "CROW_OPT_SFX_VOL";
        private const string PrefScreenMode = "CROW_OPT_SCREEN_MODE";
        private const string PrefResolutionIdx = "CROW_OPT_RES_IDX";
        private const string PrefScanlines = "CROW_OPT_SCANLINES";
        private const string PrefScreenShake = "CROW_OPT_SHAKE";

        private static readonly Vector2Int[] ResolutionPresets =
        {
            new Vector2Int(1280, 720),
            new Vector2Int(1600, 900),
            new Vector2Int(1920, 1080),
            new Vector2Int(2560, 1440)
        };

        private static readonly string[] ScreenModeLabels =
        {
            "전체화면 (FULLSCREEN)",
            "테두리 없음 (BORDERLESS)",
            "창 모드 (WINDOWED)"
        };

        private static bool initialized;
        private static float masterVolume = 0.85f;
        private static float bgmVolume = 0.75f;
        private static float sfxVolume = 0.90f;
        private static int screenModeIndex = 1; // Borderless default
        private static int resolutionIndex = 2; // 1920x1080 default
        private static bool scanlinesEnabled = true;
        private static float screenShakeScale = 1.0f; // 0.0, 0.5, 1.0

        private static int activeDragSlider = -1;
        private static int s_CachedScaleKey = -1;
        private static Texture2D s_SolidTex;
        private static GUIStyle s_HeaderStyle;
        private static GUIStyle s_LabelStyle;
        private static GUIStyle s_ValueStyle;
        private static GUIStyle s_ButtonStyle;

        public static float MasterVolume
        {
            get { EnsureInitialized(); return masterVolume; }
            set { EnsureInitialized(); masterVolume = Mathf.Clamp01(value); ApplyAudioSettings(); Save(); }
        }

        public static float BgmVolume
        {
            get { EnsureInitialized(); return bgmVolume; }
            set { EnsureInitialized(); bgmVolume = Mathf.Clamp01(value); Save(); }
        }

        public static float SfxVolume
        {
            get { EnsureInitialized(); return sfxVolume; }
            set { EnsureInitialized(); sfxVolume = Mathf.Clamp01(value); Save(); }
        }

        public static bool ScanlinesEnabled
        {
            get { EnsureInitialized(); return scanlinesEnabled; }
            set { EnsureInitialized(); scanlinesEnabled = value; Save(); }
        }

        public static float ScreenShakeScale
        {
            get { EnsureInitialized(); return screenShakeScale; }
            set { EnsureInitialized(); screenShakeScale = Mathf.Clamp01(value); Save(); }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void BootstrapSettings()
        {
            EnsureInitialized();
        }

        public static void EnsureInitialized()
        {
            if (initialized) return;
            initialized = true;

            masterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefMasterVol, 0.85f));
            bgmVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefBgmVol, 0.75f));
            sfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefSfxVol, 0.90f));
            screenModeIndex = Mathf.Clamp(PlayerPrefs.GetInt(PrefScreenMode, 1), 0, 2);
            resolutionIndex = Mathf.Clamp(PlayerPrefs.GetInt(PrefResolutionIdx, 2), 0, ResolutionPresets.Length - 1);
            scanlinesEnabled = PlayerPrefs.GetInt(PrefScanlines, 1) == 1;
            screenShakeScale = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefScreenShake, 1.0f));

            ApplyAudioSettings();
            ApplyDisplaySettings();
        }

        public static float EffectiveSfxGain => EnsureAndGet(sfxVolume);
        public static float EffectiveBgmGain => EnsureAndGet(bgmVolume);

        private static float EnsureAndGet(float val)
        {
            EnsureInitialized();
            return val;
        }

        public static void ResetToDefaults()
        {
            EnsureInitialized();
            masterVolume = 0.85f;
            bgmVolume = 0.75f;
            sfxVolume = 0.90f;
            screenModeIndex = 1;
            resolutionIndex = 2;
            scanlinesEnabled = true;
            screenShakeScale = 1.0f;
            ApplyAudioSettings();
            ApplyDisplaySettings();
            Save();
        }

        private static void ApplyAudioSettings()
        {
            AudioListener.volume = masterVolume;
        }

        private static void ApplyDisplaySettings()
        {
#if !UNITY_EDITOR
            FullScreenMode mode = screenModeIndex switch
            {
                0 => FullScreenMode.ExclusiveFullScreen,
                1 => FullScreenMode.FullScreenWindow,
                _ => FullScreenMode.Windowed
            };
            Vector2Int res = ResolutionPresets[resolutionIndex];
            Screen.SetResolution(res.x, res.y, mode);
#endif
        }

        public static void Save()
        {
            PlayerPrefs.SetFloat(PrefMasterVol, masterVolume);
            PlayerPrefs.SetFloat(PrefBgmVol, bgmVolume);
            PlayerPrefs.SetFloat(PrefSfxVol, sfxVolume);
            PlayerPrefs.SetInt(PrefScreenMode, screenModeIndex);
            PlayerPrefs.SetInt(PrefResolutionIdx, resolutionIndex);
            PlayerPrefs.SetInt(PrefScanlines, scanlinesEnabled ? 1 : 0);
            PlayerPrefs.SetFloat(PrefScreenShake, screenShakeScale);
            PlayerPrefs.Save();
        }

        /// <summary>
        /// 타이틀 및 인게임 일시정지 화면에서 공용으로 사용하는 고대비 사이버펑크 옵션 패널을 렌더링합니다.
        /// 닫기 버튼이 눌리면 true를 반환합니다.
        /// </summary>
        public static bool DrawOptionsPanel(Rect panelRect, float uiScale, Action onTickSfx, Action onConfirmSfx)
        {
            EnsureInitialized();
            EnsureGuiResources(uiScale);

            Color prev = GUI.color;
            Texture2D tex = s_SolidTex;

            // Background bevel plate with neon glow & top divider sweep
            CrowHudFontsAndArt.DrawSoftGlow(panelRect, new Color(0.18f, 0.92f, 1.0f, 0.16f), 8f * uiScale);
            CrowHudFontsAndArt.DrawTacticalBevelPlate(
                panelRect,
                Mathf.Round(10f * uiScale),
                new Color(0.030f, 0.042f, 0.080f, 0.95f),
                new Color(0.24f, 0.42f, 0.64f, 0.90f),
                new Color(0.18f, 0.96f, 1.00f, 0.96f),
                flushTopEdge: false);

            float pad = 20f * uiScale;
            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(panelRect.x + pad, panelRect.y + 10f * uiScale, panelRect.width - pad * 2f, 32f * uiScale),
                "SYSTEM OPTIONS  //  환경 설정", s_HeaderStyle, new Color(0.32f, 0.96f, 1.00f, 1f));

            Rect divRect = new Rect(panelRect.x + pad, panelRect.y + 44f * uiScale, panelRect.width - pad * 2f, 2f);
            GUI.color = new Color(0.18f, 0.96f, 1.0f, 0.34f);
            GUI.DrawTexture(divRect, tex);
            CrowHudFontsAndArt.DrawAnimatedSweep(divRect, new Color(0.65f, 0.98f, 1f, 0.70f), 0.65f, 0.18f);
            GUI.color = prev;

            float rowY = panelRect.y + 58f * uiScale;
            float rowH = 38f * uiScale;
            float rowGap = 8f * uiScale;
            float innerW = panelRect.width - pad * 2f;
            float labelW = innerW * 0.37f;
            float ctrlX = panelRect.x + pad + labelW + 8f * uiScale;
            float ctrlW = innerW - labelW - 8f * uiScale;

            Event ev = Event.current;
            if (ev != null && ev.rawType == EventType.MouseUp)
            {
                if (activeDragSlider >= 0) Save();
                activeDragSlider = -1;
            }

            // 1~3. Audio Sliders
            DrawVolumeSlider(0, "마스터 음량 (MASTER)", ref masterVolume, rowY, pad, panelRect.x, labelW, ctrlX, ctrlW, rowH, uiScale, tex, ev, () => ApplyAudioSettings());
            rowY += rowH + rowGap;
            DrawVolumeSlider(1, "배경음 (BGM)", ref bgmVolume, rowY, pad, panelRect.x, labelW, ctrlX, ctrlW, rowH, uiScale, tex, ev, null);
            rowY += rowH + rowGap;
            DrawVolumeSlider(2, "효과음 (SFX)", ref sfxVolume, rowY, pad, panelRect.x, labelW, ctrlX, ctrlW, rowH, uiScale, tex, ev, null);
            rowY += rowH + rowGap;

            // 4. Display Mode Cycle
            if (DrawCycleRow("화면 모드 (DISPLAY)", ScreenModeLabels[screenModeIndex],
                new Rect(panelRect.x + pad, rowY, labelW, rowH), new Rect(ctrlX, rowY, ctrlW, rowH), uiScale, tex))
            {
                screenModeIndex = (screenModeIndex + 1) % ScreenModeLabels.Length;
                ApplyDisplaySettings();
                Save();
                onConfirmSfx?.Invoke();
            }
            rowY += rowH + rowGap;

            // 5. Resolution Cycle
            Vector2Int curRes = ResolutionPresets[resolutionIndex];
            if (DrawCycleRow("해상도 (RESOLUTION)", $"{curRes.x} × {curRes.y}",
                new Rect(panelRect.x + pad, rowY, labelW, rowH), new Rect(ctrlX, rowY, ctrlW, rowH), uiScale, tex))
            {
                resolutionIndex = (resolutionIndex + 1) % ResolutionPresets.Length;
                ApplyDisplaySettings();
                Save();
                onConfirmSfx?.Invoke();
            }
            rowY += rowH + rowGap;

            // 6. CRT Scanline Toggle
            if (DrawCycleRow("VHS 스캔라인 (CRT)", scanlinesEnabled ? "ON  [활성]" : "OFF [끄기]",
                new Rect(panelRect.x + pad, rowY, labelW, rowH), new Rect(ctrlX, rowY, ctrlW, rowH), uiScale, tex,
                scanlinesEnabled ? new Color(0.18f, 0.96f, 1.0f, 1f) : new Color(0.65f, 0.70f, 0.78f, 1f)))
            {
                scanlinesEnabled = !scanlinesEnabled;
                Save();
                onConfirmSfx?.Invoke();
            }
            rowY += rowH + rowGap;

            // 7. Screen Shake Toggle
            string shakeLabel = screenShakeScale >= 0.9f ? "100% [강함]" : (screenShakeScale >= 0.4f ? "50% [약함]" : "OFF [끄기]");
            if (DrawCycleRow("타격 화면 흔들림", shakeLabel,
                new Rect(panelRect.x + pad, rowY, labelW, rowH), new Rect(ctrlX, rowY, ctrlW, rowH), uiScale, tex))
            {
                screenShakeScale = screenShakeScale >= 0.9f ? 0.5f : (screenShakeScale >= 0.4f ? 0f : 1f);
                Save();
                onTickSfx?.Invoke();
            }

            // Bottom Footer Buttons: Reset Defaults & Back
            float btnW = 148f * uiScale;
            float btnH = 36f * uiScale;
            float btnY = panelRect.yMax - btnH - 16f * uiScale;

            Rect resetRect = new Rect(panelRect.x + pad, btnY, btnW, btnH);
            if (DrawActionButton(resetRect, "초기화 (RESET)", new Color(0.92f, 0.34f, 0.46f, 0.90f), tex))
            {
                ResetToDefaults();
                onConfirmSfx?.Invoke();
            }

            Rect closeRect = new Rect(panelRect.xMax - pad - btnW, btnY, btnW, btnH);
            if (DrawActionButton(closeRect, "닫기 [ESC]", new Color(0.18f, 0.96f, 1.0f, 0.92f), tex))
            {
                Save();
                onConfirmSfx?.Invoke();
                return true;
            }

            GUI.color = prev;
            return false;
        }

        private static void DrawVolumeSlider(
            int sliderId, string label, ref float value,
            float rowY, float pad, float panelX, float labelW, float ctrlX, float ctrlW, float rowH,
            float uiScale, Texture2D tex, Event ev, Action onChanged)
        {
            GUI.Label(new Rect(panelX + pad, rowY, labelW, rowH), label, s_LabelStyle);

            float pctW = 54f * uiScale;
            float barW = ctrlW - pctW - 10f * uiScale;
            float barH = 12f * uiScale;
            Rect hitRect = new Rect(ctrlX, rowY + (rowH - 26f * uiScale) * 0.5f, barW, 26f * uiScale);
            Rect trackRect = new Rect(ctrlX, rowY + (rowH - barH) * 0.5f, barW, barH);

            if (ev != null && (ev.type == EventType.MouseDown || ev.type == EventType.MouseDrag) && ev.button == 0)
            {
                if ((ev.type == EventType.MouseDown && hitRect.Contains(ev.mousePosition)) || activeDragSlider == sliderId)
                {
                    activeDragSlider = sliderId;
                    float next = Mathf.Clamp01((ev.mousePosition.x - trackRect.x) / Mathf.Max(1f, trackRect.width));
                    if (Mathf.Abs(next - value) > 0.002f)
                    {
                        value = next;
                        onChanged?.Invoke();
                    }
                    ev.Use();
                }
            }

            Color prev = GUI.color;
            GUI.color = new Color(0.10f, 0.14f, 0.22f, 0.95f);
            GUI.DrawTexture(trackRect, tex);

            float fillW = trackRect.width * value;
            GUI.color = new Color(0.18f, 0.96f, 1.0f, 0.95f);
            GUI.DrawTexture(new Rect(trackRect.x, trackRect.y, fillW, trackRect.height), tex);

            float knobW = 6f * uiScale;
            GUI.color = new Color(0.95f, 0.20f, 0.52f, 1f);
            GUI.DrawTexture(new Rect(trackRect.x + fillW - knobW * 0.5f, trackRect.y - 4f * uiScale, knobW, trackRect.height + 8f * uiScale), tex);

            GUI.color = prev;
            GUI.Label(new Rect(ctrlX + barW + 8f * uiScale, rowY, pctW, rowH), $"{Mathf.RoundToInt(value * 100f)}%", s_ValueStyle);
        }

        private static bool DrawCycleRow(string label, string valueText, Rect labelRect, Rect valRect, float uiScale, Texture2D tex, Color? accent = null)
        {
            GUI.Label(labelRect, label, s_LabelStyle);

            Event ev = Event.current;
            bool hover = ev != null && valRect.Contains(ev.mousePosition);
            Color prev = GUI.color;
            GUI.color = hover ? new Color(0.10f, 0.26f, 0.34f, 0.95f) : new Color(0.07f, 0.10f, 0.16f, 0.90f);
            GUI.DrawTexture(valRect, tex);
            GUI.color = hover ? (accent ?? new Color(0.18f, 0.96f, 1.0f, 0.95f)) : new Color(0.24f, 0.34f, 0.44f, 0.65f);
            GUI.DrawTexture(new Rect(valRect.x, valRect.yMax - 2f, valRect.width, 2f), tex);
            GUI.color = prev;

            s_ValueStyle.normal.textColor = accent ?? (hover ? new Color(0.32f, 0.98f, 1f, 1f) : new Color(0.92f, 0.95f, 0.99f, 1f));
            GUI.Label(valRect, $"◄  {valueText}  ►", s_ValueStyle);
            s_ValueStyle.normal.textColor = new Color(0.92f, 0.95f, 0.99f, 1f);

            if (ev != null && ev.type == EventType.MouseDown && ev.button == 0 && hover)
            {
                ev.Use();
                return true;
            }
            return false;
        }

        private static bool DrawActionButton(Rect r, string text, Color accent, Texture2D tex)
        {
            Event ev = Event.current;
            bool hover = ev != null && r.Contains(ev.mousePosition);
            Color prev = GUI.color;
            GUI.color = hover ? new Color(accent.r * 0.35f, accent.g * 0.35f, accent.b * 0.35f, 0.96f) : new Color(0.06f, 0.08f, 0.14f, 0.92f);
            GUI.DrawTexture(r, tex);
            GUI.color = hover ? accent : new Color(accent.r, accent.g, accent.b, 0.55f);
            GUI.DrawTexture(new Rect(r.x, r.yMax - 2f, r.width, 2f), tex);
            GUI.color = prev;

            s_ButtonStyle.normal.textColor = hover ? Color.white : new Color(0.84f, 0.90f, 0.96f, 1f);
            GUI.Label(r, text, s_ButtonStyle);

            if (ev != null && ev.type == EventType.MouseDown && ev.button == 0 && hover)
            {
                ev.Use();
                return true;
            }
            return false;
        }

        private static void EnsureGuiResources(float s)
        {
            if (s_SolidTex == null)
            {
                s_SolidTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                s_SolidTex.SetPixel(0, 0, Color.white);
                s_SolidTex.Apply();
                s_SolidTex.hideFlags = HideFlags.HideAndDontSave;
            }

            int scaleKey = Mathf.RoundToInt(s * 100f);
            int baseFont = Mathf.Max(10, Mathf.RoundToInt(16f * s));
            if (s_LabelStyle == null || s_CachedScaleKey != scaleKey)
            {
                s_CachedScaleKey = scaleKey;
                s_HeaderStyle = new GUIStyle(GUI.skin.label)
                {
                    font = CrowHudFontsAndArt.GetDisplayFont(Mathf.RoundToInt(19f * s)),
                    fontSize = Mathf.RoundToInt(19f * s),
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleLeft
                };
                s_HeaderStyle.normal.textColor = new Color(0.28f, 0.96f, 1.0f, 1f);

                s_LabelStyle = new GUIStyle(GUI.skin.label)
                {
                    font = CrowHudFontsAndArt.GetDisplayFont(baseFont),
                    fontSize = baseFont,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleLeft
                };
                s_LabelStyle.normal.textColor = new Color(0.80f, 0.86f, 0.92f, 1f);

                s_ValueStyle = new GUIStyle(GUI.skin.label)
                {
                    font = CrowHudFontsAndArt.GetMonoFont(Mathf.RoundToInt(14f * s)),
                    fontSize = Mathf.RoundToInt(14f * s),
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
                s_ValueStyle.normal.textColor = new Color(0.92f, 0.95f, 0.99f, 1f);

                s_ButtonStyle = new GUIStyle(GUI.skin.label)
                {
                    font = CrowHudFontsAndArt.GetDisplayFont(Mathf.RoundToInt(15f * s)),
                    fontSize = Mathf.RoundToInt(15f * s),
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
                s_ButtonStyle.normal.textColor = Color.white;
            }
        }
    }
}
