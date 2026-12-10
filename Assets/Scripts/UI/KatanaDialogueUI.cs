using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using CROW.CameraSystem;

namespace CROW.UI
{
    /// <summary>
    /// 실제 Katana ZERO 대화 UI 규격에 맞춘 인터랙티브 말풍선·선택지 시스템:
    /// - 대사 길이에 맞게 타이트하게 감싸는 순흑(#08080D) 둥근 픽셀 말풍선 + 얇은 2px 흰색 테두리 + 날카로운 삼각형 픽셀 꼬리
    /// - 화자 이름표/바코드 제거, 대사 자체의 리드믹 타이핑 + 감정 키워드(크림슨 진동 / 앰버 웨이브) 중심
    /// - 하단 중앙 어두운 무광 선택지 패널 + 상단 양끝→중앙 수축 선형 타이머 바 (빨강: 말 끊기 / 흰색: 일반 대기)
    /// </summary>
    public sealed class KatanaDialogueSession
    {
        public struct ChoiceSpec
        {
            public string Label;
            public string PlayerReply;
            public float ReplyDuration;
            public int NextNodeIndex;
            public bool IsInterrupt;
        }

        public struct NodeSpec
        {
            public Transform SpeakerTransform;
            public Vector3 SpeakerOffset;
            public string SpeakerTag;
            public bool IsRadioComms;
            public bool IsEnemyRadioComms;
            public string Line;
            public float InterruptEndTime;
            public float Duration;
            public bool HasInterruptChoice;
            public ChoiceSpec InterruptChoice;
            public ChoiceSpec[] PatienceChoices;
            public string TimeoutPlayerReply;
            public float TimeoutReplyDuration;
            public int TimeoutNextNodeIndex;
            public Color BorderColor;
        }

        public struct LaidOutGlyph
        {
            public string ch;
            public float x;
            public float y;
            public float w;
            public int sourceIndex;
        }

        private struct CutSpark
        {
            public Vector2 pos;
            public Vector2 vel;
            public Vector2 size;
            public float angle;
            public float angularVel;
            public Color color;
            public float life;
            public float maxLife;
        }

        private struct CachedGlyphInfo
        {
            public string ch;
            public float x;
            public float y;
            public float w;
            public float h;
            public int fontSize;
            public Color color;
            public int sourceIndex;
        }

        private struct GlyphShard
        {
            public string ch;
            public Vector2 center;
            public Vector2 vel;
            public float w;
            public float h;
            public int fontSize;
            public float angle;
            public float angularVel;
            public Color color;
            public float life;
            public float maxLife;
        }

        private static readonly string[] CrimsonKeywords =
        {
            "카르텔", "죽여", "쏴", "처리", "끝난다", "암살자", "괴물", "병기", "비밀리에", "제압", "살인", "부숴버린다", "끊어", "미친놈", "파괴", "처단", "보스", "경보", "침입자", "봉쇄", "두절", "비상 채널"
        };

        private static readonly string[] YellowKeywords =
        {
            "크로우", "CROW", "슬럼", "검문소", "표적", "푸른 바이저", "통행 허가", "허가증", "명령", "권총", "사수", "탄환", "진압봉", "군용", "시제품", "군수", "중장갑", "조립", "격납고", "감청"
        };

        private NodeSpec[] nodes = Array.Empty<NodeSpec>();
        private bool isActive;
        private int currentNodeIndex;
        private float nodeTimer;
        private int visibleCharCount;
        private int prevBlipCharCount;
        private bool enteredPatiencePhase;
        private int selectedChoiceIndex;
        private int hoveredChoiceIndex = -1;
        private int activeChoiceCount;
        private bool inPlayerReplyBeat;
        private float playerReplyTimer;
        private float playerReplyDuration;
        private string activePlayerLine = string.Empty;
        private int pendingNextNodeIndex = -1;
        private string frozenCutLine = string.Empty;
        private bool nonBlockingMode;
        private bool passiveCutPending;
        private float passiveCutTimer;
        private float interruptGlitchTimer;
        private float interruptSlashTimer;
        private Vector2 interruptSlashOrigin;
        private Transform playerTransform;

        private readonly Rect[] cachedChoiceRects = new Rect[4];
        private readonly ChoiceSpec[] phaseChoiceScratch = new ChoiceSpec[4];
        private readonly string[] choiceLabelScratch = new string[4];
        private readonly List<LaidOutGlyph> layoutScratch = new List<LaidOutGlyph>(96);
        private readonly List<CachedGlyphInfo> lastRenderedGlyphs = new List<CachedGlyphInfo>(96);
        private readonly List<GlyphShard> glyphShards = new List<GlyphShard>(64);
        private readonly List<CutSpark> sparks = new List<CutSpark>(96);

        private Rect lastBubbleRect;
        private AudioSource audioSource;
        private AudioClip clipNpcBlip;
        private AudioClip clipRadioBlip;
        private AudioClip clipEnemyRadioBlip;
        private AudioClip clipPlayerBlip;
        private AudioClip clipChoiceTick;
        private AudioClip clipInterruptZap;

        private static Texture2D s_TriangleTailWhiteTex;
        private static Texture2D s_TriangleTailDarkTex;
        private static Texture2D s_RadioIconTex;

        private GUIStyle cachedBubbleTextStyle;
        private int cachedBubbleFontSize = -1;
        private GUIStyle cachedCompactTextStyle;
        private int cachedCompactFontSize = -1;

        public bool IsActive => isActive;
        public bool IsPassiveCutPending => passiveCutPending;
        public int CurrentNodeIndex => currentNodeIndex;
        public bool CurrentNodeIsEnemyRadio => isActive && nodes != null && currentNodeIndex >= 0 && currentNodeIndex < nodes.Length && nodes[currentNodeIndex].IsEnemyRadioComms;
        public Action OnCompleted;

        public void InitializeAudio(AudioSource source)
        {
            audioSource = source;
            if (audioSource != null && audioSource.outputAudioMixerGroup == null)
            {
                audioSource.outputAudioMixerGroup = CROW.Audio.SfxManager.GetMixerGroup("SFX_UI");
            }
            if (clipNpcBlip == null)
            {
                clipNpcBlip = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.DlgBlipNpc) ?? BuildToneBlip(310f, 240f, 0.036f, 0.28f);
                clipRadioBlip = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.DlgBlipRadio) ?? BuildToneBlip(1320f, 1540f, 0.030f, 0.24f);
                clipEnemyRadioBlip = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.DlgBlipEnemyRadio) ?? BuildToneBlip(520f, 380f, 0.032f, 0.26f);
                clipPlayerBlip = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.DlgBlipPlayer) ?? BuildToneBlip(520f, 440f, 0.034f, 0.25f);
                clipChoiceTick = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.DlgChoiceTick) ?? BuildToneBlip(940f, 1180f, 0.042f, 0.30f);
                clipInterruptZap = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.DlgInterrupt) ?? BuildZapClip();
            }
        }

        public void StartDialogue(NodeSpec[] nodeSpecs, Transform player, Action onCompleted = null, bool nonBlocking = false)
        {
            nodes = nodeSpecs ?? Array.Empty<NodeSpec>();
            playerTransform = player;
            OnCompleted = onCompleted;
            nonBlockingMode = nonBlocking;

            if (nodes.Length == 0)
            {
                isActive = false;
                OnCompleted?.Invoke();
                return;
            }

            isActive = true;
            sparks.Clear();
            ResetNodeState(0);
        }

        public void StopDialogue()
        {
            isActive = false;
            nonBlockingMode = false;
            passiveCutPending = false;
            sparks.Clear();
            glyphShards.Clear();
            lastRenderedGlyphs.Clear();
            activeChoiceCount = 0;
        }

        private void ResetNodeState(int index)
        {
            currentNodeIndex = Mathf.Clamp(index, 0, nodes.Length - 1);
            nodeTimer = 0f;
            visibleCharCount = 1;
            prevBlipCharCount = 0;
            enteredPatiencePhase = !nodes[currentNodeIndex].HasInterruptChoice || nodes[currentNodeIndex].InterruptEndTime <= 0f;
            selectedChoiceIndex = 0;
            hoveredChoiceIndex = -1;
            activeChoiceCount = 0;
            inPlayerReplyBeat = false;
            passiveCutPending = false;
            passiveCutTimer = 0f;
            frozenCutLine = string.Empty;
            if (nodes[currentNodeIndex].IsRadioComms || nodes[currentNodeIndex].IsEnemyRadioComms)
            {
                CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.RadioComms, 0.78f, 0.95f, 1.06f, 0.15f, respectSlowMoPitch: false);
            }
        }

        public void TriggerPassiveInterrupt()
        {
            if (!isActive || nodes.Length == 0 || passiveCutPending) return;
            NodeSpec node = nodes[currentNodeIndex];
            int currentShown = Mathf.Clamp(visibleCharCount, 2, node.Line.Length);
            int cutKeepLen = Mathf.Max(2, Mathf.RoundToInt(currentShown * 0.45f));
            frozenCutLine = node.Line.Substring(0, cutKeepLen).TrimEnd('—', '…', ' ') + "—";
            interruptGlitchTimer = 0.28f;
            passiveCutPending = true;
            passiveCutTimer = 0f;
            activeChoiceCount = 0;
            SpawnInterruptShatter(cutKeepLen);
            if (CameraFollow.Instance != null)
            {
                CameraFollow.Instance.Shake(0.14f, 0.12f);
            }
            PlayUiSound(clipInterruptZap, 1.05f);
        }

        public void ForceAdvanceToNextOrComplete()
        {
            if (!isActive || nodes.Length == 0) return;
            if (inPlayerReplyBeat)
            {
                AdvanceToNode(pendingNextNodeIndex);
                return;
            }
            NodeSpec node = nodes[currentNodeIndex];
            AdvanceToNode(node.TimeoutNextNodeIndex);
        }

        public void UpdateSession(float udt)
        {
            UpdateSparks(udt);
            UpdateGlyphShards(udt);
            if (interruptGlitchTimer > 0f) interruptGlitchTimer -= udt;
            if (interruptSlashTimer > 0f) interruptSlashTimer -= udt;
            if (!isActive || nodes.Length == 0) return;

            NodeSpec node = nodes[currentNodeIndex];

            if (passiveCutPending)
            {
                passiveCutTimer += udt;
                if (passiveCutTimer >= 0.34f)
                {
                    passiveCutPending = false;
                    isActive = false;
                    activeChoiceCount = 0;
                    OnCompleted?.Invoke();
                }
                return;
            }

            if (inPlayerReplyBeat)
            {
                playerReplyTimer += udt;
                if (playerReplyTimer >= playerReplyDuration || WasQuickSkipPressed())
                {
                    AdvanceToNode(pendingNextNodeIndex);
                }
                return;
            }

            nodeTimer += udt;
            visibleCharCount = ComputeRhythmicVisibleChars(node.Line, nodeTimer);

            if (!enteredPatiencePhase && nodeTimer >= node.InterruptEndTime)
            {
                enteredPatiencePhase = true;
                selectedChoiceIndex = 0;
                hoveredChoiceIndex = -1;
            }

            if (visibleCharCount > prevBlipCharCount && visibleCharCount < node.Line.Length)
            {
                if (visibleCharCount % 2 == 1)
                {
                    AudioClip blip = node.IsEnemyRadioComms
                        ? clipEnemyRadioBlip
                        : (node.IsRadioComms ? clipRadioBlip : clipNpcBlip);
                    PlayUiSound(blip, UnityEngine.Random.Range(0.92f, 1.08f));
                }
                prevBlipCharCount = visibleCharCount;
            }

            if (!nonBlockingMode)
            {
                HandleInput(node);
            }

            if (nodeTimer >= node.Duration)
            {
                if (!string.IsNullOrEmpty(node.TimeoutPlayerReply))
                {
                    inPlayerReplyBeat = true;
                    playerReplyTimer = 0f;
                    playerReplyDuration = Mathf.Max(0.65f, node.TimeoutReplyDuration > 0f ? node.TimeoutReplyDuration : 0.85f);
                    activePlayerLine = node.TimeoutPlayerReply;
                    pendingNextNodeIndex = node.TimeoutNextNodeIndex;
                    frozenCutLine = string.Empty;
                    activeChoiceCount = 0;
                    PlayUiSound(clipPlayerBlip, 0.95f);
                }
                else
                {
                    AdvanceToNode(node.TimeoutNextNodeIndex);
                }
            }
        }

        private void AdvanceToNode(int nextIndex)
        {
            if (nextIndex < 0 || nextIndex >= nodes.Length)
            {
                isActive = false;
                activeChoiceCount = 0;
                OnCompleted?.Invoke();
                return;
            }
            ResetNodeState(nextIndex);
        }

        private int GetCurrentPhaseChoices(NodeSpec node, out bool isRedInterruptPhase)
        {
            if (node.HasInterruptChoice && nodeTimer < node.InterruptEndTime)
            {
                isRedInterruptPhase = true;
                phaseChoiceScratch[0] = node.InterruptChoice;
                return 1;
            }

            isRedInterruptPhase = false;
            if (node.PatienceChoices != null && node.PatienceChoices.Length > 0)
            {
                int n = Mathf.Min(node.PatienceChoices.Length, phaseChoiceScratch.Length);
                for (int i = 0; i < n; i++) phaseChoiceScratch[i] = node.PatienceChoices[i];
                return n;
            }
            return 0;
        }

        private void HandleInput(NodeSpec node)
        {
            int count = GetCurrentPhaseChoices(node, out _);
            if (count <= 0)
            {
                if (WasQuickSkipPressed())
                {
                    if (visibleCharCount < node.Line.Length)
                    {
                        nodeTimer = Mathf.Max(nodeTimer, ComputeMinTimeForFullLine(node.Line));
                        visibleCharCount = node.Line.Length;
                    }
                    else
                    {
                        AdvanceToNode(node.TimeoutNextNodeIndex);
                    }
                }
                return;
            }

            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame) { SelectChoice(0); return; }
                if (count >= 2 && (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame)) { SelectChoice(1); return; }
                if (count >= 3 && (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame)) { SelectChoice(2); return; }

                if (kb.upArrowKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame)
                {
                    selectedChoiceIndex = (selectedChoiceIndex - 1 + count) % count;
                    PlayUiSound(clipChoiceTick, 1f);
                }
                else if (kb.downArrowKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame)
                {
                    selectedChoiceIndex = (selectedChoiceIndex + 1) % count;
                    PlayUiSound(clipChoiceTick, 1f);
                }

                if (kb.eKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)
                {
                    SelectChoice(Mathf.Clamp(selectedChoiceIndex, 0, count - 1));
                    return;
                }
            }

            Vector2 mp = Mouse.current != null ? Mouse.current.position.ReadValue() : (Vector2)Input.mousePosition;
            Vector2 guiPos = new Vector2(mp.x, Screen.height - mp.y);

            int newHover = -1;
            for (int i = 0; i < activeChoiceCount; i++)
            {
                if (cachedChoiceRects[i].Contains(guiPos))
                {
                    newHover = i;
                    break;
                }
            }
            if (newHover != -1 && newHover != hoveredChoiceIndex)
            {
                selectedChoiceIndex = newHover;
                PlayUiSound(clipChoiceTick, 1.05f);
            }
            hoveredChoiceIndex = newHover;

            bool leftClicked = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
            if (leftClicked && newHover != -1)
            {
                SelectChoice(newHover);
            }
        }

        private static bool WasQuickSkipPressed()
        {
            bool click = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
            bool key = Keyboard.current != null &&
                (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.eKey.wasPressedThisFrame);
            return click || key;
        }

        public void SelectChoice(int choiceIdx)
        {
            if (!isActive || nodes.Length == 0) return;
            NodeSpec node = nodes[currentNodeIndex];
            int count = GetCurrentPhaseChoices(node, out _);
            if (choiceIdx < 0 || choiceIdx >= count) return;

            ChoiceSpec choice = phaseChoiceScratch[choiceIdx];

            if (choice.IsInterrupt)
            {
                int currentShown = Mathf.Clamp(visibleCharCount, 2, node.Line.Length);
                int cutKeepLen = Mathf.Max(2, Mathf.RoundToInt(currentShown * 0.48f));
                frozenCutLine = node.Line.Substring(0, cutKeepLen).TrimEnd('—', '…', ' ') + "—";
                interruptGlitchTimer = 0.30f;
                SpawnInterruptShatter(cutKeepLen);
                if (CameraFollow.Instance != null)
                {
                    CameraFollow.Instance.Shake(0.18f, 0.16f);
                }
                PlayUiSound(clipInterruptZap, 1f);
            }
            else
            {
                frozenCutLine = string.Empty;
                PlayUiSound(clipPlayerBlip, 1.05f);
            }

            if (string.IsNullOrEmpty(choice.PlayerReply))
            {
                AdvanceToNode(choice.NextNodeIndex);
                return;
            }

            inPlayerReplyBeat = true;
            playerReplyTimer = 0f;
            playerReplyDuration = Mathf.Max(0.60f, choice.ReplyDuration > 0f ? choice.ReplyDuration : 0.90f);
            activePlayerLine = choice.PlayerReply;
            pendingNextNodeIndex = choice.NextNodeIndex;
            activeChoiceCount = 0;
        }

        private void SpawnInterruptShatter(int cutKeepLen)
        {
            Vector2 fallbackOrigin = lastBubbleRect.width > 1f
                ? new Vector2(lastBubbleRect.center.x + lastBubbleRect.width * 0.12f, lastBubbleRect.center.y)
                : new Vector2(Screen.width * 0.56f, Screen.height * 0.36f);

            int shatteredCount = 0;
            Vector2 avgCutPos = Vector2.zero;

            for (int i = 0; i < lastRenderedGlyphs.Count; i++)
            {
                CachedGlyphInfo g = lastRenderedGlyphs[i];
                if (g.sourceIndex < cutKeepLen) continue;

                Vector2 center = new Vector2(g.x + g.w * 0.5f, g.y + g.h * 0.5f);
                avgCutPos += center;
                shatteredCount++;

                // Slight diagonal katana cleave direction + outward burst per broken character
                float orderBoost = 1f + (i - cutKeepLen) * 0.08f;
                float vx = UnityEngine.Random.Range(45f, 260f) * orderBoost * (UnityEngine.Random.value < 0.28f ? -0.65f : 1f);
                float vy = UnityEngine.Random.Range(-280f, -90f);
                float life = UnityEngine.Random.Range(0.45f, 0.72f);

                glyphShards.Add(new GlyphShard
                {
                    ch = g.ch,
                    center = center,
                    vel = new Vector2(vx, vy),
                    w = g.w,
                    h = g.h,
                    fontSize = g.fontSize,
                    angle = UnityEngine.Random.Range(-14f, 14f),
                    angularVel = UnityEngine.Random.Range(-340f, 340f),
                    color = g.color,
                    life = life,
                    maxLife = life
                });

                // Pixel splinters flying off each shattered glyph
                for (int k = 0; k < 3; k++)
                {
                    float ang = UnityEngine.Random.Range(-145f, 145f) * Mathf.Deg2Rad;
                    float spd = UnityEngine.Random.Range(140f, 420f);
                    float sLife = UnityEngine.Random.Range(0.24f, 0.46f);
                    sparks.Add(new CutSpark
                    {
                        pos = center + new Vector2(UnityEngine.Random.Range(-6f, 6f), UnityEngine.Random.Range(-8f, 8f)),
                        vel = new Vector2(Mathf.Cos(ang) * spd, Mathf.Sin(ang) * spd - 110f),
                        size = new Vector2(UnityEngine.Random.Range(4f, 10f), UnityEngine.Random.Range(3f, 6f)),
                        angle = ang * Mathf.Rad2Deg,
                        angularVel = UnityEngine.Random.Range(-360f, 360f),
                        color = k == 0 ? new Color(1.0f, 0.18f, 0.28f, 1f) : g.color,
                        life = sLife,
                        maxLife = sLife
                    });
                }
            }

            interruptSlashOrigin = shatteredCount > 0 ? (avgCutPos / shatteredCount) : fallbackOrigin;
            interruptSlashTimer = 0.18f;

            // Extra directional sparks along the slash line
            for (int i = 0; i < 12; i++)
            {
                float ang = UnityEngine.Random.Range(-55f, 55f) * Mathf.Deg2Rad;
                float spd = UnityEngine.Random.Range(220f, 520f);
                float life = UnityEngine.Random.Range(0.18f, 0.36f);
                sparks.Add(new CutSpark
                {
                    pos = interruptSlashOrigin,
                    vel = new Vector2(Mathf.Cos(ang) * spd, Mathf.Sin(ang) * spd - 60f),
                    size = new Vector2(UnityEngine.Random.Range(7f, 14f), UnityEngine.Random.Range(2.5f, 4f)),
                    angle = ang * Mathf.Rad2Deg,
                    angularVel = UnityEngine.Random.Range(-220f, 220f),
                    color = i % 2 == 0 ? new Color(1.0f, 0.20f, 0.30f, 1f) : new Color(0.96f, 0.96f, 1.0f, 1f),
                    life = life,
                    maxLife = life
                });
            }
        }

        private void UpdateGlyphShards(float udt)
        {
            for (int i = glyphShards.Count - 1; i >= 0; i--)
            {
                GlyphShard gs = glyphShards[i];
                gs.life -= udt;
                if (gs.life <= 0f)
                {
                    glyphShards.RemoveAt(i);
                    continue;
                }
                gs.vel.y += 960f * udt;
                gs.vel.x *= (1f - 1.2f * udt);
                gs.center += gs.vel * udt;
                gs.angle += gs.angularVel * udt;
                glyphShards[i] = gs;
            }
        }

        private void UpdateSparks(float udt)
        {
            for (int i = sparks.Count - 1; i >= 0; i--)
            {
                CutSpark s = sparks[i];
                s.life -= udt;
                if (s.life <= 0f)
                {
                    sparks.RemoveAt(i);
                    continue;
                }
                s.vel.y += 880f * udt;
                s.vel.x *= (1f - 1.1f * udt);
                s.pos += s.vel * udt;
                s.angle += s.angularVel * udt;
                sparks[i] = s;
            }
        }

        public void DrawGUI(float s)
        {
            if (isActive && nodes.Length > 0)
            {
                NodeSpec node = nodes[currentNodeIndex];
                DrawSpeakerBubble(node, s);
                if (inPlayerReplyBeat)
                {
                    DrawPlayerReplyBubble(s);
                }
                else if (!nonBlockingMode)
                {
                    DrawKatanaZeroChoicePanel(node, s);
                }
            }

            if (glyphShards.Count > 0) DrawGlyphShards(s);
            if (sparks.Count > 0) DrawSparks();
            if (interruptSlashTimer > 0f) DrawInterruptSlashFlash(s);
        }

        private void DrawGlyphShards(float s)
        {
            Matrix4x4 baseMat = GUI.matrix;
            for (int i = 0; i < glyphShards.Count; i++)
            {
                GlyphShard gs = glyphShards[i];
                float tNorm = Mathf.Clamp01(gs.life / Mathf.Max(0.1f, gs.maxLife));
                float elapsed = gs.maxLife - gs.life;
                Color col = elapsed < 0.08f
                    ? new Color(1.0f, 0.22f, 0.30f, 1f)
                    : new Color(gs.color.r, gs.color.g, gs.color.b, tNorm);

                GUIStyle style = CreateBubbleTextStyle(gs.fontSize);
                GUI.matrix = baseMat;
                GUIUtility.RotateAroundPivot(gs.angle, gs.center);
                Rect gr = new Rect(gs.center.x - gs.w * 0.5f, gs.center.y - gs.h * 0.5f, gs.w + 14f * s, gs.h);
                DrawOutlinedArcadeGlyph(gr, gs.ch, style, col);
            }
            GUI.matrix = baseMat;
            GUI.color = Color.white;
        }

        private void DrawInterruptSlashFlash(float s)
        {
            float p = Mathf.Clamp01(interruptSlashTimer / 0.18f);
            Texture2D tex = CrowHudFontsAndArt.WhiteTex;
            Matrix4x4 baseMat = GUI.matrix;

            GUIUtility.RotateAroundPivot(-28f, interruptSlashOrigin);
            float len = Mathf.Lerp(260f * s, 90f * s, 1f - p);
            float thickness = Mathf.Max(2f, 6f * s * p);

            GUI.color = new Color(1.0f, 0.18f, 0.28f, 0.85f * p);
            GUI.DrawTexture(new Rect(interruptSlashOrigin.x - len * 0.5f, interruptSlashOrigin.y - thickness, len, thickness * 2f), tex);

            GUI.color = new Color(1f, 1f, 1f, 0.95f * p);
            GUI.DrawTexture(new Rect(interruptSlashOrigin.x - len * 0.45f, interruptSlashOrigin.y - thickness * 0.35f, len * 0.9f, thickness * 0.7f), tex);

            GUI.matrix = baseMat;
            GUI.color = Color.white;
        }

        private void DrawSparks()
        {
            Texture2D tex = CrowHudFontsAndArt.WhiteTex;
            Matrix4x4 baseMat = GUI.matrix;
            for (int i = 0; i < sparks.Count; i++)
            {
                CutSpark sp = sparks[i];
                float alpha = Mathf.Clamp01(sp.life / Mathf.Max(0.1f, sp.maxLife));
                GUI.matrix = baseMat;
                GUIUtility.RotateAroundPivot(sp.angle, sp.pos);
                GUI.color = new Color(sp.color.r, sp.color.g, sp.color.b, alpha);
                GUI.DrawTexture(new Rect(sp.pos.x - sp.size.x * 0.5f, sp.pos.y - sp.size.y * 0.5f, sp.size.x, sp.size.y), tex);
            }
            GUI.matrix = baseMat;
            GUI.color = Color.white;
        }

        private void DrawSpeakerBubble(NodeSpec node, float s)
        {
            bool isFrozenCut = !string.IsNullOrEmpty(frozenCutLine);
            string fullLine = isFrozenCut ? frozenCutLine : node.Line;
            int count = isFrozenCut ? fullLine.Length : Mathf.Clamp(visibleCharCount, 1, fullLine.Length);

            Transform anchorTf = node.SpeakerTransform != null ? node.SpeakerTransform : playerTransform;
            Vector3 offset = node.SpeakerOffset == Vector3.zero
                ? (node.IsRadioComms ? new Vector3(0.05f, 2.02f, 0f) : new Vector3(0f, 1.88f, 0f))
                : node.SpeakerOffset;

            Vector3 anchorWorld = anchorTf != null ? anchorTf.position + offset : offset;
            int textPx = Mathf.Max(24, Mathf.RoundToInt(34f * s));
            float fs = textPx / 34f;
            GUIStyle charStyle = CreateBubbleTextStyle(textPx);

            bool hasRadioIcon = node.IsRadioComms || node.IsEnemyRadioComms;
            float radioLeadW = hasRadioIcon ? Mathf.Round(48f * fs) : 0f;
            float minTopY = nonBlockingMode ? 76f * s : 24f * s;
            float maxBottomLimit = nonBlockingMode ? 36f * s : 230f * s;
            Rect br = ComputeKatanaBubbleLayout(
                fullLine,
                anchorWorld,
                s,
                fs,
                760f,
                220f,
                radioLeadW,
                minTopY,
                maxBottomLimit,
                0.56f,
                charStyle,
                layoutScratch,
                out Vector2 tailTipScreen,
                out float padX,
                out float padY,
                out float lineH,
                out float maxTextWidth);

            if (interruptGlitchTimer > 0f)
            {
                br.x += Mathf.Sin(Time.unscaledTime * 95f) * (interruptGlitchTimer * 22f * s);
            }

            // Authentic Katana ZERO aesthetic: solid near-black box + crisp pixel border
            Color borderCol = interruptGlitchTimer > 0f
                ? new Color(1.00f, 0.22f, 0.30f, 0.98f)
                : (isFrozenCut
                    ? new Color(0.58f, 0.60f, 0.66f, 0.88f)
                    : (node.IsEnemyRadioComms
                        ? new Color(1.00f, 0.26f, 0.34f, 0.98f)
                        : (node.IsRadioComms ? new Color(0.76f, 0.96f, 1.00f, 0.96f) : new Color(0.92f, 0.94f, 0.97f, 0.96f))));

            DrawKatanaZeroPixelBubble(br, borderCol, tailTipScreen, fs);
            lastBubbleRect = br;

            if (hasRadioIcon)
            {
                GUI.color = node.IsEnemyRadioComms
                    ? new Color(1.00f, 0.28f, 0.36f, 0.98f)
                    : new Color(0.32f, 0.96f, 1.00f, 0.95f);
                float iconSize = Mathf.Round(32f * fs);
                GUI.DrawTexture(new Rect(br.x + 20f * fs, br.y + (br.height - iconSize) * 0.5f, iconSize, iconSize), GetRadioIconTex(), ScaleMode.ScaleToFit);
                GUI.color = Color.white;
            }

            // Use the exact same width as measurement so line wraps never shift between measure & draw
            Rect textArea = new Rect(br.x + padX + radioLeadW, br.y + padY, maxTextWidth, br.height - padY * 2f);
            LayoutDialogueGlyphs(fullLine, count, textArea, charStyle, fs, lineH, layoutScratch, out _, out _);

            float t = Time.unscaledTime;
            Color baseNormalCol = isFrozenCut ? new Color(0.68f, 0.70f, 0.76f, 0.92f) : new Color(0.96f, 0.97f, 0.99f, 1f);
            if (!isFrozenCut) lastRenderedGlyphs.Clear();

            for (int i = 0; i < layoutScratch.Count; i++)
            {
                LaidOutGlyph lg = layoutScratch[i];
                int kwType = GetCharKeywordType(fullLine, lg.sourceIndex);

                float dx = 0f;
                float dy = 0f;
                if (kwType == 2)
                {
                    dx = Mathf.Sin(t * 56f + lg.sourceIndex * 1.9f) * 1.6f * fs;
                    dy = Mathf.Cos(t * 48f + lg.sourceIndex * 2.3f) * 1.6f * fs;
                }
                else if (kwType == 1)
                {
                    dy = Mathf.Sin(t * 9.5f + lg.sourceIndex * 0.72f) * 2.2f * fs;
                }

                float popY = (!isFrozenCut && i == layoutScratch.Count - 1 && (t * 30f % 1f) < 0.45f) ? -2.0f * fs : 0f;

                Color fill = kwType == 2
                    ? new Color(1.00f, 0.20f, 0.28f, 1f)
                    : (kwType == 1 ? new Color(1.00f, 0.88f, 0.28f, 1f) : baseNormalCol);

                Rect gr = new Rect(lg.x + dx, lg.y + dy + popY, lg.w + 14f * fs, lineH);
                DrawOutlinedArcadeGlyph(gr, lg.ch, charStyle, fill);

                if (!isFrozenCut)
                {
                    lastRenderedGlyphs.Add(new CachedGlyphInfo
                    {
                        ch = lg.ch,
                        x = lg.x + dx,
                        y = lg.y + dy + popY,
                        w = lg.w,
                        h = lineH,
                        fontSize = textPx,
                        color = fill,
                        sourceIndex = lg.sourceIndex
                    });
                }
            }

            GUI.color = Color.white;
        }

        private void DrawPlayerReplyBubble(float s)
        {
            if (string.IsNullOrEmpty(activePlayerLine) || playerTransform == null) return;

            int textPx = Mathf.Max(24, Mathf.RoundToInt(34f * s));
            float fs = textPx / 34f;
            GUIStyle style = CreateBubbleTextStyle(textPx);
            float minTopY = nonBlockingMode ? 76f * s : 24f * s;
            Rect br = ComputeKatanaBubbleLayout(
                activePlayerLine,
                playerTransform.position + new Vector3(0.05f, 1.98f, 0f),
                s,
                fs,
                640f,
                200f,
                0f,
                minTopY,
                220f * s,
                0.58f,
                style,
                layoutScratch,
                out Vector2 tailTip,
                out float padX,
                out float padY,
                out float lineH,
                out float maxTextWidth);

            // In Katana ZERO, protagonist reply bubble keeps crisp off-white/cyan border on black background
            DrawKatanaZeroPixelBubble(br, new Color(0.70f, 0.95f, 1.00f, 0.96f), tailTip, fs);

            int chars = Mathf.Clamp(Mathf.CeilToInt((playerReplyTimer / Mathf.Max(0.2f, playerReplyDuration)) * activePlayerLine.Length * 3.2f), 1, activePlayerLine.Length);
            Rect textArea = new Rect(br.x + padX, br.y + padY, maxTextWidth, br.height - padY * 2f);
            LayoutDialogueGlyphs(activePlayerLine, chars, textArea, style, fs, lineH, layoutScratch, out _, out _);

            for (int i = 0; i < layoutScratch.Count; i++)
            {
                LaidOutGlyph lg = layoutScratch[i];
                DrawOutlinedArcadeGlyph(new Rect(lg.x, lg.y, lg.w + 14f * fs, lineH), lg.ch, style, new Color(0.88f, 0.98f, 1.00f, 1f));
            }

            GUI.color = Color.white;
        }

        /// <summary>
        /// 실제 Katana ZERO 하단 선택지 UI:
        /// - 어두운 무광 검정 패널 + 상단 가장자리 중앙 수축형 빨강/흰색 직선 타이머 바
        /// - 버튼 박스 대신 세로로 정렬된 깔끔한 텍스트 선택지 목록 (말 끊기 구간: 붉은 글씨, 일반 구간: 흰색/회색 글씨)
        /// </summary>
        private void DrawKatanaZeroChoicePanel(NodeSpec node, float s)
        {
            if (inPlayerReplyBeat) return;

            int count = GetCurrentPhaseChoices(node, out bool isRedInterruptPhase);
            if (count <= 0)
            {
                activeChoiceCount = 0;
                return;
            }

            activeChoiceCount = Mathf.Min(count, cachedChoiceRects.Length);
            selectedChoiceIndex = Mathf.Clamp(selectedChoiceIndex, 0, activeChoiceCount - 1);
            for (int i = 0; i < activeChoiceCount; i++)
            {
                choiceLabelScratch[i] = phaseChoiceScratch[i].Label;
            }

            float phaseRemain = isRedInterruptPhase
                ? 1f - Mathf.Clamp01(nodeTimer / Mathf.Max(0.1f, node.InterruptEndTime))
                : 1f - Mathf.Clamp01((nodeTimer - node.InterruptEndTime) / Mathf.Max(0.1f, node.Duration - node.InterruptEndTime));

            GUIStyle choiceStyle = CreateBubbleTextStyle(Mathf.Max(22, Mathf.RoundToInt(28f * s)));
            GUIStyle footerStyle = CreateCompactStyle(Mathf.Max(14, Mathf.RoundToInt(17f * s)));
            DrawKatanaZeroChoiceBox(
                activeChoiceCount,
                selectedChoiceIndex,
                isRedInterruptPhase,
                phaseRemain,
                s,
                choiceStyle,
                footerStyle,
                cachedChoiceRects,
                choiceLabelScratch);
        }

        public static void DrawKatanaZeroChoiceBox(
            int activeChoiceCount,
            int selectedChoiceIndex,
            bool isRedInterruptPhase,
            float phaseRemain,
            float s,
            GUIStyle choiceStyle,
            GUIStyle footerStyle,
            Rect[] cachedChoiceRects,
            string[] choiceLabels,
            bool showTimerBar = true)
        {
            if (activeChoiceCount <= 0) return;

            Texture2D solid = CrowHudFontsAndArt.WhiteTex;

            float rowH = Mathf.Round(50f * s);
            float topPad = showTimerBar ? Mathf.Round(20f * s) : Mathf.Round(14f * s);
            float botPad = Mathf.Round(14f * s);
            float panelW = Mathf.Min(Screen.width - 36f * s, Mathf.Round(760f * s));
            float panelH = topPad + activeChoiceCount * rowH + botPad;
            float panelX = Mathf.Round((Screen.width - panelW) * 0.5f);
            float panelY = Mathf.Round(Screen.height - panelH - 52f * s);

            // Solid dark matte choice box matching Katana ZERO
            GUI.color = new Color(0.025f, 0.025f, 0.04f, 0.92f);
            GUI.DrawTexture(new Rect(panelX, panelY, panelW, panelH), solid);
            GUI.color = new Color(0.14f, 0.16f, 0.21f, 0.72f);
            DrawRectOutline(new Rect(panelX, panelY, panelW, panelH), 1.5f);

            // Authentic Katana ZERO center-inward shrinking horizontal timer bar along TOP of choice box
            if (showTimerBar)
            {
                float barH = Mathf.Round(6f * s);
                Rect trackRect = new Rect(panelX + 8f * s, panelY + 7f * s, panelW - 16f * s, barH);
                GUI.color = new Color(0.08f, 0.07f, 0.09f, 0.95f);
                GUI.DrawTexture(trackRect, solid);

                float fillW = Mathf.Round(trackRect.width * Mathf.Clamp01(phaseRemain));
                GUI.color = isRedInterruptPhase
                    ? new Color(0.95f, 0.14f, 0.24f, 1f)
                    : new Color(0.93f, 0.95f, 0.98f, 0.98f);
                GUI.DrawTexture(new Rect(trackRect.center.x - fillW * 0.5f, trackRect.y, fillW, barH), solid);
            }

            TextAnchor prevChoiceAlign = choiceStyle.alignment;
            choiceStyle.alignment = TextAnchor.MiddleCenter;

            for (int i = 0; i < activeChoiceCount; i++)
            {
                string label = choiceLabels[i] ?? string.Empty;
                bool selected = (i == selectedChoiceIndex);
                Rect cr = new Rect(panelX + 12f * s, panelY + topPad + i * rowH, panelW - 24f * s, rowH);
                if (cachedChoiceRects != null && i < cachedChoiceRects.Length)
                {
                    cachedChoiceRects[i] = cr;
                }

                if (selected)
                {
                    GUI.color = isRedInterruptPhase
                        ? new Color(0.95f, 0.14f, 0.24f, 0.16f)
                        : new Color(1f, 1f, 1f, 0.07f);
                    GUI.DrawTexture(cr, solid);
                }

                Color textCol;
                if (isRedInterruptPhase)
                {
                    textCol = selected ? new Color(1.00f, 0.22f, 0.30f, 1f) : new Color(0.78f, 0.20f, 0.26f, 0.92f);
                }
                else
                {
                    textCol = selected ? new Color(1.00f, 1.00f, 1.00f, 1f) : new Color(0.62f, 0.66f, 0.74f, 0.92f);
                }

                GUI.color = Color.white;
                string lineTxt = selected ? $"▸  {label}  ◂" : label;
                DrawOutlinedArcadeGlyph(cr, lineTxt, choiceStyle, textCol);
            }

            choiceStyle.alignment = prevChoiceAlign;

            GUI.color = Color.white;
            TextAnchor prevFooterAlign = footerStyle.alignment;
            Color prevFooterCol = footerStyle.normal.textColor;
            footerStyle.alignment = TextAnchor.MiddleCenter;
            footerStyle.normal.textColor = new Color(0.72f, 0.76f, 0.84f, 0.90f);
            GUI.Label(new Rect(panelX, panelY + panelH + 6f * s, panelW, 24f * s),
                isRedInterruptPhase
                    ? "[ 클릭 / E / 1 ]  말 끊기"
                    : (activeChoiceCount == 1 ? "[ 클릭 / E / 1 / SPACE ]  선택" : "[ 클릭 / 1·2 / SPACE ]  선택"),
                footerStyle);
            footerStyle.alignment = prevFooterAlign;
            footerStyle.normal.textColor = prevFooterCol;

            GUI.color = Color.white;
        }

        public static Rect ComputeKatanaBubbleLayout(
            string fullLine,
            Vector3 anchorWorld,
            float s,
            float fs,
            float maxTextWidthCap,
            float minBoxWidth,
            float radioLeadW,
            float minTopY,
            float maxBottomMargin,
            float maxScreenRatio,
            GUIStyle charStyle,
            List<LaidOutGlyph> scratch,
            out Vector2 tailTipScreen,
            out float padX,
            out float padY,
            out float lineH,
            out float maxTextWidth)
        {
            padX = Mathf.Round(34f * fs);
            padY = Mathf.Round(24f * fs);
            lineH = Mathf.Round(48f * fs);
            maxTextWidth = Mathf.Max(180f, Mathf.Min(Mathf.Round(maxTextWidthCap * fs), Screen.width - padX * 2f - radioLeadW - 56f * s));

            Rect measureRect = new Rect(0f, 0f, maxTextWidth, 420f * fs);
            LayoutDialogueGlyphs(fullLine, fullLine.Length, measureRect, charStyle, fs, lineH, scratch, out float usedW, out int lineCount);

            float contentW = Mathf.Ceil(usedW + 4f * fs);
            float boxW = Mathf.Max(Mathf.Round(minBoxWidth * fs), contentW + padX * 2f + radioLeadW);
            float boxH = Mathf.Round(padY * 2f + Mathf.Max(1, lineCount) * lineH);

            tailTipScreen = WorldToGuiPos(anchorWorld);
            float maxTopY = Mathf.Max(minTopY, Mathf.Min(Screen.height * maxScreenRatio, Screen.height - boxH - maxBottomMargin));
            float bx = Mathf.Clamp(Mathf.Round(tailTipScreen.x - boxW * 0.5f), 20f * s, Mathf.Max(20f * s, Screen.width - boxW - 20f * s));
            float by = Mathf.Clamp(Mathf.Round(tailTipScreen.y - boxH - 36f * fs), minTopY, maxTopY);
            return new Rect(bx, by, boxW, boxH);
        }

        public static Vector2 WorldToGuiPos(Vector3 worldAnchor)
        {
            UnityEngine.Camera cam = UnityEngine.Camera.main;
            if (cam != null)
            {
                Vector3 sp = cam.WorldToScreenPoint(worldAnchor);
                if (sp.z > 0f)
                {
                    return new Vector2(sp.x, Screen.height - sp.y);
                }
            }
            return new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        }

        private static int ComputeRhythmicVisibleChars(string line, float elapsed)
        {
            float t = 0f;
            for (int i = 0; i < line.Length; i++)
            {
                char ch = line[i];
                float step = ch == '…' ? 0.16f : (ch == ',' || ch == '!' || ch == '?' || ch == '—' ? 0.09f : 0.024f);
                t += step;
                if (elapsed < t)
                {
                    return Mathf.Max(1, i);
                }
            }
            return line.Length;
        }

        private static float ComputeMinTimeForFullLine(string line)
        {
            float t = 0f;
            for (int i = 0; i < line.Length; i++)
            {
                char ch = line[i];
                t += ch == '…' ? 0.16f : (ch == ',' || ch == '!' || ch == '?' || ch == '—' ? 0.09f : 0.024f);
            }
            return t;
        }

        private static float MeasureCharAdvance(char ch, GUIStyle charStyle, float fs, GUIContent measure)
        {
            if (ch == ' ') return 11f * fs;
            if (ch == '\n' || ch == '\r') return 0f;
            measure.text = ch.ToString();
            return Mathf.Max(8f * fs, charStyle.CalcSize(measure).x - 0.5f);
        }

        public static void LayoutDialogueGlyphs(
            string line,
            int maxVisibleCount,
            Rect textArea,
            GUIStyle charStyle,
            float fs,
            float lineHeight,
            List<LaidOutGlyph> output,
            out float maxUsedWidth,
            out int totalLines)
        {
            output.Clear();
            maxUsedWidth = 0f;
            totalLines = 1;
            int count = Mathf.Clamp(maxVisibleCount, 0, line.Length);
            if (count <= 0) return;

            float cursorX = textArea.x;
            float cursorY = textArea.y;
            float maxX = textArea.xMax;
            GUIContent measure = new GUIContent();

            // Simulate full line using exact same advance function so measure & render never diverge
            var breakBefore = new HashSet<int>();
            float simX = textArea.x;
            int idx = 0;
            while (idx < line.Length)
            {
                if (line[idx] == '\r')
                {
                    idx++;
                    continue;
                }
                if (line[idx] == '\n')
                {
                    if (idx + 1 < line.Length) breakBefore.Add(idx + 1);
                    simX = textArea.x;
                    idx++;
                    continue;
                }
                if (line[idx] == ' ')
                {
                    simX += MeasureCharAdvance(' ', charStyle, fs, measure);
                    idx++;
                    continue;
                }

                int wordStart = idx;
                float wordWidth = 0f;
                while (idx < line.Length && line[idx] != ' ' && line[idx] != '\n' && line[idx] != '\r')
                {
                    wordWidth += MeasureCharAdvance(line[idx], charStyle, fs, measure);
                    idx++;
                }

                if (simX > textArea.x + 1f && simX + wordWidth > maxX)
                {
                    breakBefore.Add(wordStart);
                    simX = textArea.x;
                }
                simX += wordWidth;
            }

            for (int i = 0; i < count; i++)
            {
                char ch = line[i];
                if (ch == '\r' || ch == '\n') continue;

                if (breakBefore.Contains(i))
                {
                    cursorX = textArea.x;
                    cursorY += lineHeight;
                    totalLines++;
                }

                float cw = MeasureCharAdvance(ch, charStyle, fs, measure);

                // Safety character wrap if a single long unspaced token ever exceeds maxX
                if (ch != ' ' && cursorX > textArea.x + 1f && cursorX + cw > maxX)
                {
                    cursorX = textArea.x;
                    cursorY += lineHeight;
                    totalLines++;
                }

                if (ch != ' ')
                {
                    output.Add(new LaidOutGlyph
                    {
                        ch = ch.ToString(),
                        x = cursorX,
                        y = cursorY,
                        w = cw,
                        sourceIndex = i
                    });
                }

                cursorX += cw;
                float lineWidth = cursorX - textArea.x;
                if (lineWidth > maxUsedWidth) maxUsedWidth = lineWidth;
            }
        }

        private static int GetCharKeywordType(string line, int charIdx)
        {
            for (int k = 0; k < CrimsonKeywords.Length; k++)
            {
                string kw = CrimsonKeywords[k];
                int idx = line.IndexOf(kw, StringComparison.Ordinal);
                while (idx != -1)
                {
                    if (charIdx >= idx && charIdx < idx + kw.Length) return 2;
                    idx = line.IndexOf(kw, idx + 1, StringComparison.Ordinal);
                }
            }
            for (int k = 0; k < YellowKeywords.Length; k++)
            {
                string kw = YellowKeywords[k];
                int idx = line.IndexOf(kw, StringComparison.Ordinal);
                while (idx != -1)
                {
                    if (charIdx >= idx && charIdx < idx + kw.Length) return 1;
                    idx = line.IndexOf(kw, idx + 1, StringComparison.Ordinal);
                }
            }
            return 0;
        }

        /// <summary>
        /// Katana ZERO 고유 말풍선 외형:
        /// - 1px 둥근 모서리의 순흑(#08080D) 박스 + 얇은 2px 테두리
        /// - 박스 하단에서 화자 머리 쪽으로 날카롭게 뻗는 삼각형 픽셀 꼬리
        /// </summary>
        public static void DrawKatanaZeroPixelBubble(Rect br, Color borderCol, Vector2 tailTipScreen, float s)
        {
            float p = Mathf.Round(Mathf.Clamp(4f * s, 3f, 6f));
            float corner = p * 2f;
            Texture2D solid = CrowHudFontsAndArt.WhiteTex;
            Color bgFill = new Color(0.035f, 0.035f, 0.055f, 0.94f);

            // Subtle drop shadow
            GUI.color = new Color(0f, 0f, 0f, 0.50f);
            GUI.DrawTexture(new Rect(br.x + corner + 2f, br.y + 3f, br.width - corner * 2f, br.height + 2f), solid);
            GUI.DrawTexture(new Rect(br.x + 2f, br.y + corner + 2f, br.width, br.height - corner * 2f), solid);

            // 1. Crisp 2px rounded border silhouette
            GUI.color = borderCol;
            GUI.DrawTexture(new Rect(br.x + corner, br.y, br.width - corner * 2f, br.height), solid);
            GUI.DrawTexture(new Rect(br.x + p, br.y + p, br.width - p * 2f, br.height - p * 2f), solid);
            GUI.DrawTexture(new Rect(br.x, br.y + corner, br.width, br.height - corner * 2f), solid);

            // 2. Solid dark interior fill
            GUI.color = bgFill;
            GUI.DrawTexture(new Rect(br.x + corner, br.y + p, br.width - corner * 2f, br.height - p * 2f), solid);
            GUI.DrawTexture(new Rect(br.x + p, br.y + corner, br.width - p * 2f, br.height - corner * 2f), solid);

            // 3. Sharp triangular pointer tail seamlessly bridging bottom border -> speaker
            float tailW = Mathf.Round(34f * s);
            float tailH = Mathf.Round(24f * s);
            float tailX = Mathf.Clamp(Mathf.Round(tailTipScreen.x - tailW * 0.5f), br.x + 24f * s, br.xMax - tailW - 24f * s);
            float tailY = br.yMax - p;

            EnsureTailTextures();
            GUI.color = borderCol;
            GUI.DrawTexture(new Rect(tailX, tailY, tailW, tailH), s_TriangleTailWhiteTex);
            GUI.color = bgFill;
            GUI.DrawTexture(new Rect(tailX, tailY, tailW, tailH), s_TriangleTailDarkTex);
            // Solid dark neck patch bridging the bottom border seamlessly into the tail interior
            float neckInset = Mathf.Round(tailW * 0.18f);
            GUI.DrawTexture(new Rect(tailX + neckInset, br.yMax - p - 1f, tailW - neckInset * 2f, p + 2f), solid);

            GUI.color = Color.white;
        }

        private static void EnsureTailTextures()
        {
            if (s_TriangleTailWhiteTex != null && s_TriangleTailDarkTex != null) return;

            const int w = 16;
            const int h = 11;
            s_TriangleTailWhiteTex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            s_TriangleTailDarkTex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            Color[] wPixels = new Color[w * h];
            Color[] dPixels = new Color[w * h];

            // y=0 in Texture2D is bottom row (tip at x=8), y=h-1 is top edge joined to bubble
            for (int y = 0; y < h; y++)
            {
                int rowFromTop = h - 1 - y;
                // Slightly asymmetric sharp comic triangle pointing straight down at center
                int halfSpan = Mathf.Max(0, Mathf.RoundToInt((w * 0.42f) * (1f - rowFromTop / (float)(h - 1))));
                int leftEdge = 7 - halfSpan;
                int rightEdge = 8 + halfSpan;

                for (int x = 0; x < w; x++)
                {
                    if (x < leftEdge || x > rightEdge) continue;
                    bool isBorder = (rowFromTop == h - 1) || (x <= leftEdge + 1) || (x >= rightEdge - 1);
                    if (isBorder)
                    {
                        wPixels[y * w + x] = Color.white;
                    }
                    else
                    {
                        dPixels[y * w + x] = Color.white;
                    }
                }
            }

            s_TriangleTailWhiteTex.SetPixels(wPixels);
            s_TriangleTailWhiteTex.Apply();
            s_TriangleTailDarkTex.SetPixels(dPixels);
            s_TriangleTailDarkTex.Apply();
        }

        private static Texture2D GetRadioIconTex()
        {
            if (s_RadioIconTex != null) return s_RadioIconTex;
            string[] rows =
            {
                "..........##....",
                ".........#CC#...",
                "..........##....",
                "..........##....",
                "...#######WW#...",
                "..#GGGGGGGGGG#..",
                "..#GWWWWWWWWG#..",
                "..#GWCCWWCCWG#..",
                "..#GWWWWWWWWG#..",
                "..#GGGGGGGGGG#..",
                "..#GDDGDDGDDG#..",
                "..#GGGGGGGGGG#..",
                "..#GDDGDDGDDG#..",
                "...##########..."
            };
            int h = rows.Length;
            int w = rows[0].Length;
            s_RadioIconTex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            for (int y = 0; y < h; y++)
            {
                string row = rows[h - 1 - y];
                for (int x = 0; x < w; x++)
                {
                    char ch = row[x];
                    Color c = Color.clear;
                    if (ch == '#') c = new Color(0.03f, 0.05f, 0.08f, 1f);
                    else if (ch == 'W') c = Color.white;
                    else if (ch == 'C') c = new Color(0.32f, 0.96f, 1f, 1f);
                    else if (ch == 'G') c = new Color(0.58f, 0.68f, 0.78f, 1f);
                    else if (ch == 'D') c = new Color(0.20f, 0.26f, 0.34f, 1f);
                    s_RadioIconTex.SetPixel(x, y, c);
                }
            }
            s_RadioIconTex.Apply();
            return s_RadioIconTex;
        }

        public static void DrawRectOutline(Rect r, float t)
        {
            Texture2D tex = CrowHudFontsAndArt.WhiteTex;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, t), tex);
            GUI.DrawTexture(new Rect(r.x, r.yMax - t, r.width, t), tex);
            GUI.DrawTexture(new Rect(r.x, r.y, t, r.height), tex);
            GUI.DrawTexture(new Rect(r.xMax - t, r.y, t, r.height), tex);
        }

        public static void DrawOutlinedArcadeGlyph(Rect r, string ch, GUIStyle style, Color fillCol)
        {
            Color prevGuiColor = GUI.color;
            GUI.color = Color.white;

            style.normal.textColor = new Color(0.01f, 0.01f, 0.02f, 0.98f);
            GUI.Label(new Rect(r.x - 2f, r.y, r.width, r.height), ch, style);
            GUI.Label(new Rect(r.x + 2f, r.y, r.width, r.height), ch, style);
            GUI.Label(new Rect(r.x, r.y - 2f, r.width, r.height), ch, style);
            GUI.Label(new Rect(r.x, r.y + 2f, r.width, r.height), ch, style);

            style.normal.textColor = fillCol;
            GUI.Label(r, ch, style);
            GUI.color = prevGuiColor;
        }

        public static GUIStyle CreateOrGetBubbleTextStyle(int fontSize, ref GUIStyle cachedStyle, ref int cachedFontSize)
        {
            if (cachedStyle == null || cachedFontSize != fontSize)
            {
                cachedFontSize = fontSize;
                cachedStyle = new GUIStyle(GUI.skin.label)
                {
                    font = CrowHudFontsAndArt.GetDisplayFont(),
                    alignment = TextAnchor.UpperLeft,
                    fontSize = fontSize,
                    fontStyle = FontStyle.Normal,
                    wordWrap = false,
                    padding = new RectOffset(0, 0, 0, 0),
                    margin = new RectOffset(0, 0, 0, 0)
                };
            }
            cachedStyle.alignment = TextAnchor.UpperLeft;
            return cachedStyle;
        }

        public static GUIStyle CreateOrGetCompactStyle(int fontSize, ref GUIStyle cachedStyle, ref int cachedFontSize)
        {
            if (cachedStyle == null || cachedFontSize != fontSize)
            {
                cachedFontSize = fontSize;
                cachedStyle = new GUIStyle(GUI.skin.label)
                {
                    font = CrowHudFontsAndArt.GetCompactFont(),
                    alignment = TextAnchor.MiddleLeft,
                    fontSize = fontSize,
                    fontStyle = FontStyle.Normal,
                    wordWrap = false,
                    padding = new RectOffset(0, 0, 0, 0),
                    margin = new RectOffset(0, 0, 0, 0)
                };
            }
            cachedStyle.alignment = TextAnchor.MiddleLeft;
            return cachedStyle;
        }

        private GUIStyle CreateBubbleTextStyle(int fontSize)
        {
            return CreateOrGetBubbleTextStyle(fontSize, ref cachedBubbleTextStyle, ref cachedBubbleFontSize);
        }

        private GUIStyle CreateCompactStyle(int fontSize)
        {
            return CreateOrGetCompactStyle(fontSize, ref cachedCompactTextStyle, ref cachedCompactFontSize);
        }

        private void PlayUiSound(AudioClip clip, float pitch = 1f)
        {
            if (audioSource == null || clip == null) return;
            float prevPitch = audioSource.pitch;
            audioSource.pitch = pitch;
            float baseGain = (clip == clipInterruptZap) ? 0.90f : 0.48f;
            audioSource.PlayOneShot(clip, baseGain * GameSettingsManager.EffectiveSfxGain);
            audioSource.pitch = prevPitch;
        }

        private static AudioClip BuildToneBlip(float fStart, float fEnd, float duration, float amp)
        {
            const int sr = 22050;
            int samples = Mathf.Max(64, Mathf.RoundToInt(sr * duration));
            float[] data = new float[samples];
            float phase = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / samples;
                phase += (2f * Mathf.PI * Mathf.Lerp(fStart, fEnd, t)) / sr;
                float env = (1f - t) * (1f - t);
                data[i] = Mathf.Sign(Mathf.Sin(phase)) * amp * env * 0.55f;
            }
            AudioClip clip = AudioClip.Create("KZDlgBlip", samples, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildZapClip()
        {
            const int sr = 22050;
            const float dur = 0.14f;
            int samples = Mathf.RoundToInt(sr * dur);
            float[] data = new float[samples];
            float phase = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / samples;
                phase += (2f * Mathf.PI * Mathf.Lerp(1180f, 180f, t)) / sr;
                float env = (1f - t);
                data[i] = Mathf.Sin(phase) * env * 0.55f;
            }
            AudioClip clip = AudioClip.Create("KZDlgZap", samples, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
