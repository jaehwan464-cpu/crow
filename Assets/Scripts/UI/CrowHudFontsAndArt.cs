using UnityEngine;

namespace CROW.UI
{
    /// <summary>
    /// 인게임 HUD 및 시스템 UI 전반에서 공용으로 사용하는 Galmuri 픽셀 TrueType 폰트,
    /// 하드-섀도우 픽셀 텍스트 헬퍼, 16비트 사이버네틱 HUD 아트 리소스를 제공합니다.
    /// </summary>
    public static class CrowHudFontsAndArt
    {
        private static Font s_DisplayBoldFont;
        private static Font s_DisplayRegularFont;
        private static Font s_CompactPixelFont;
        private static Font s_MonoPixelFont;

        private static Texture2D s_WhiteTex;
        private static Texture2D s_SoftGlowTex;
        private static Texture2D s_ScanlineTex;
        private static Texture2D s_HazardStripeTex;
        private static Texture2D s_FeatherFullTex;
        private static Texture2D s_FeatherBrokenTex;
        private static Texture2D s_SlashIconTex;
        private static Texture2D s_SlashCellFullTex;
        private static Texture2D s_SlashCellEmptyTex;
        private static Texture2D s_OverloadIconTex;
        private static Texture2D s_TargetPipFullTex;
        private static Texture2D s_TargetPipEmptyTex;
        private static Texture2D s_ClockIconTex;
        private static Texture2D s_MouseLmbIdleTex;
        private static Texture2D s_MouseLmbPressedTex;
        private static Texture2D s_CrowPortraitTex;
        private static Texture2D s_HqPortraitTex;
        private static Texture2D s_CartelPortraitTex;

        public static Font GetDisplayFont(int size = 16)
        {
            if (s_DisplayBoldFont == null)
            {
                s_DisplayBoldFont = Resources.Load<Font>("Fonts/Galmuri11-Bold");
                if (s_DisplayBoldFont == null)
                {
                    s_DisplayBoldFont = Resources.Load<Font>("Fonts/Galmuri11");
                }
            }
            if (s_DisplayBoldFont != null)
            {
                return s_DisplayBoldFont;
            }
            return GetBuiltinFallbackFont();
        }

        public static Font GetRegularDisplayFont()
        {
            if (s_DisplayRegularFont == null)
            {
                s_DisplayRegularFont = Resources.Load<Font>("Fonts/Galmuri11");
            }
            return s_DisplayRegularFont != null ? s_DisplayRegularFont : GetDisplayFont();
        }

        public static Font GetCompactFont()
        {
            if (s_CompactPixelFont == null)
            {
                s_CompactPixelFont = Resources.Load<Font>("Fonts/Galmuri9");
            }
            return s_CompactPixelFont != null ? s_CompactPixelFont : GetDisplayFont();
        }

        public static Font GetMonoFont(int size = 16)
        {
            if (s_MonoPixelFont == null)
            {
                s_MonoPixelFont = Resources.Load<Font>("Fonts/GalmuriMono11");
            }
            if (s_MonoPixelFont != null)
            {
                return s_MonoPixelFont;
            }
            return GetDisplayFont(size);
        }

        private static Font GetBuiltinFallbackFont()
        {
            Font legacy = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (legacy != null) return legacy;
            return Resources.GetBuiltinResource<Font>("Arial.ttf");
        }

        public static Texture2D WhiteTex
        {
            get
            {
                if (s_WhiteTex == null)
                {
                    s_WhiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                    s_WhiteTex.SetPixel(0, 0, Color.white);
                    s_WhiteTex.Apply();
                    s_WhiteTex.hideFlags = HideFlags.HideAndDontSave;
                }
                return s_WhiteTex;
            }
        }

        public static Texture2D SoftGlowTex => s_SoftGlowTex != null ? s_SoftGlowTex : (s_SoftGlowTex = BuildSoftGlowTex());
        public static Texture2D ScanlineTex => s_ScanlineTex != null ? s_ScanlineTex : (s_ScanlineTex = BuildScanlineTex());
        public static Texture2D HazardStripeTex => s_HazardStripeTex != null ? s_HazardStripeTex : (s_HazardStripeTex = BuildHazardStripeTex());

        public static Texture2D FeatherFullTex
        {
            get
            {
                if (s_FeatherFullTex == null)
                {
                    s_FeatherFullTex = Resources.Load<Texture2D>("UI/HUD/Feather_Full");
                    if (s_FeatherFullTex != null) s_FeatherFullTex.filterMode = FilterMode.Point;
                    else s_FeatherFullTex = BuildFallbackFeatherTex(true);
                }
                return s_FeatherFullTex;
            }
        }

        public static Texture2D FeatherEmptyTex
        {
            get
            {
                if (s_FeatherBrokenTex == null)
                {
                    s_FeatherBrokenTex = Resources.Load<Texture2D>("UI/HUD/Feather_Broken");
                    if (s_FeatherBrokenTex != null) s_FeatherBrokenTex.filterMode = FilterMode.Point;
                    else s_FeatherBrokenTex = BuildFallbackFeatherTex(false);
                }
                return s_FeatherBrokenTex;
            }
        }

        public static Texture2D SlashIconTex => s_SlashIconTex != null ? s_SlashIconTex : (s_SlashIconTex = BuildSlashIconTex());
        public static Texture2D ChevronFullTex => s_SlashCellFullTex != null ? s_SlashCellFullTex : (s_SlashCellFullTex = BuildSlashCellTex(true));
        public static Texture2D ChevronEmptyTex => s_SlashCellEmptyTex != null ? s_SlashCellEmptyTex : (s_SlashCellEmptyTex = BuildSlashCellTex(false));
        public static Texture2D OverloadIconTex => s_OverloadIconTex != null ? s_OverloadIconTex : (s_OverloadIconTex = BuildOverloadIconTex());
        public static Texture2D DiamondFullTex => s_TargetPipFullTex != null ? s_TargetPipFullTex : (s_TargetPipFullTex = BuildTargetPipTex(true));
        public static Texture2D DiamondEmptyTex => s_TargetPipEmptyTex != null ? s_TargetPipEmptyTex : (s_TargetPipEmptyTex = BuildTargetPipTex(false));
        public static Texture2D ClockIconTex => s_ClockIconTex != null ? s_ClockIconTex : (s_ClockIconTex = BuildClockIconTex());
        public static Texture2D MouseLmbIdleTex => s_MouseLmbIdleTex != null ? s_MouseLmbIdleTex : (s_MouseLmbIdleTex = BuildMouseLmbTex(false));
        public static Texture2D MouseLmbPressedTex => s_MouseLmbPressedTex != null ? s_MouseLmbPressedTex : (s_MouseLmbPressedTex = BuildMouseLmbTex(true));
        public static Texture2D CrowPortraitTex => s_CrowPortraitTex != null ? s_CrowPortraitTex : (s_CrowPortraitTex = BuildCrowPortraitTex());
        public static Texture2D HqPortraitTex => s_HqPortraitTex != null ? s_HqPortraitTex : (s_HqPortraitTex = Resources.Load<Texture2D>("UI/Tutorial/Portrait_HQ_Control"));
        public static Texture2D CartelPortraitTex => s_CartelPortraitTex != null ? s_CartelPortraitTex : (s_CartelPortraitTex = Resources.Load<Texture2D>("UI/Tutorial/Portrait_Cartel_Guard"));

        /// <summary>
        /// 픽셀 폰트 선명도를 해치지 않는 정수 오프셋 하드 드롭 섀도우 렌더링.
        /// </summary>
        public static void DrawShadowedText(Rect r, string text, GUIStyle style, Color fg, float shadowAlpha = 0.96f)
        {
            Rect snapped = new Rect(Mathf.Round(r.x), Mathf.Round(r.y), Mathf.Round(r.width), Mathf.Round(r.height));
            Color prevText = style.normal.textColor;

            style.normal.textColor = new Color(0.01f, 0.02f, 0.04f, shadowAlpha * fg.a);
            GUI.Label(new Rect(snapped.x + 1f, snapped.y + 1f, snapped.width, snapped.height), text, style);
            GUI.Label(new Rect(snapped.x + 2f, snapped.y + 2f, snapped.width, snapped.height), text, style);

            style.normal.textColor = fg;
            GUI.Label(snapped, text, style);
            style.normal.textColor = prevText;
        }

        /// <summary>
        /// 16비트 픽셀 베벨 + 메탈 림 하이라이트가 적용된 스컬프팅 HUD 플레이트(옵션: 상단 화면 고정용 또는 4코너 챔퍼).
        /// </summary>
        public static void DrawTacticalBevelPlate(
            Rect r,
            float cut,
            Color fillDark,
            Color bevelLight,
            Color glowEdge,
            bool flushTopEdge)
        {
            float x = Mathf.Round(r.x);
            float y = Mathf.Round(r.y);
            float w = Mathf.Round(r.width);
            float h = Mathf.Round(r.height);
            float c = Mathf.Round(Mathf.Clamp(cut, 2f, 16f));

            Color prev = GUI.color;
            Texture2D tex = WhiteTex;

            // Drop shadow below plate
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(x + (flushTopEdge ? 2f : c), y + 3f, w - (flushTopEdge ? 4f : c), h), tex);

            // Outer dark pixel outline + main body stepped corners
            int steps = Mathf.Clamp(Mathf.RoundToInt(c / 2f), 2, 8);
            float stepH = c / steps;

            if (flushTopEdge)
            {
                // Top full width down to bottom cut
                GUI.color = fillDark;
                GUI.DrawTexture(new Rect(x, y, w, h - c), tex);

                for (int i = 0; i < steps; i++)
                {
                    float inset = (i + 1) * stepH;
                    float rowY = Mathf.Round(y + h - c + i * stepH);
                    float rowH = Mathf.Max(2f, Mathf.Round(stepH + 1f));
                    GUI.color = fillDark;
                    GUI.DrawTexture(new Rect(x + inset, rowY, w - inset * 2f, rowH), tex);
                }

                // Tiled visor scanlines + upper metallic gradient sheen + lower neon bloom
                GUI.color = new Color(0.55f, 0.85f, 1f, 0.08f);
                GUI.DrawTextureWithTexCoords(
                    new Rect(x + 2f, y + 2f, Mathf.Max(4f, w - 4f), Mathf.Max(4f, h - c - 2f)),
                    ScanlineTex,
                    new Rect(0f, 0f, Mathf.Max(1f, w / 4f), Mathf.Max(1f, (h - c) / 4f)));

                GUI.color = new Color(bevelLight.r, bevelLight.g, bevelLight.b, 0.22f);
                GUI.DrawTexture(new Rect(x + 2f, y + 2f, w - 4f, 6f), tex);
                GUI.color = new Color(bevelLight.r, bevelLight.g, bevelLight.b, 0.08f);
                GUI.DrawTexture(new Rect(x + 2f, y + 8f, w - 4f, 8f), tex);

                // Inner hairline cyber frame & top corner bracket ticks
                GUI.color = new Color(bevelLight.r, bevelLight.g, bevelLight.b, 0.26f);
                GUI.DrawTexture(new Rect(x + 5f, y + 5f, Mathf.Min(18f, w * 0.14f), 1.5f), tex);
                GUI.DrawTexture(new Rect(x + w - 5f - Mathf.Min(18f, w * 0.14f), y + 5f, Mathf.Min(18f, w * 0.14f), 1.5f), tex);

                // Side metallic rim strokes + upper bright edge caps
                GUI.color = bevelLight;
                GUI.DrawTexture(new Rect(x, y, 2f, h - c), tex);
                GUI.DrawTexture(new Rect(x + w - 2f, y, 2f, h - c), tex);
                GUI.color = glowEdge;
                GUI.DrawTexture(new Rect(x, y, 3f, Mathf.Min(12f, (h - c) * 0.35f)), tex);
                GUI.DrawTexture(new Rect(x + w - 3f, y, 3f, Mathf.Min(12f, (h - c) * 0.35f)), tex);

                // Bottom neon edge rail + inner upward bloom
                GUI.color = new Color(glowEdge.r, glowEdge.g, glowEdge.b, 0.14f);
                GUI.DrawTexture(new Rect(x + c, y + h - 8f, Mathf.Max(4f, w - c * 2f), 5f), tex);
                GUI.color = new Color(glowEdge.r, glowEdge.g, glowEdge.b, 0.36f);
                GUI.DrawTexture(new Rect(x + c - 2f, y + h - 4f, w - (c - 2f) * 2f, 2f), tex);
                GUI.color = glowEdge;
                GUI.DrawTexture(new Rect(x + c, y + h - 2f, w - c * 2f, 2f), tex);

                // Corner bevel caps + bright end-nodes
                for (int i = 0; i < steps; i++)
                {
                    float inset = i * stepH;
                    float rowY = Mathf.Round(y + h - c + i * stepH);
                    GUI.color = i >= steps - 2 ? glowEdge : bevelLight;
                    GUI.DrawTexture(new Rect(x + inset, rowY, 2f, Mathf.Max(2f, stepH)), tex);
                    GUI.DrawTexture(new Rect(x + w - inset - 2f, rowY, 2f, Mathf.Max(2f, stepH)), tex);
                }
            }
            else
            {
                // Standard 45-degree chamfered panel (top-left & bottom-right cut)
                for (int i = 0; i < steps; i++)
                {
                    float insetLeft = c - (i + 1) * stepH;
                    GUI.color = fillDark;
                    GUI.DrawTexture(new Rect(x + insetLeft, y + i * stepH, w - insetLeft, stepH + 1f), tex);
                }
                float midH = Mathf.Max(0f, h - c * 2f);
                if (midH > 0f)
                {
                    GUI.color = fillDark;
                    GUI.DrawTexture(new Rect(x, y + c, w, midH + 1f), tex);
                }
                for (int i = 0; i < steps; i++)
                {
                    float insetRight = (i + 1) * stepH;
                    GUI.color = fillDark;
                    GUI.DrawTexture(new Rect(x, y + h - c + i * stepH, w - insetRight, stepH + 1f), tex);
                }

                GUI.color = new Color(0.55f, 0.85f, 1f, 0.08f);
                GUI.DrawTextureWithTexCoords(
                    new Rect(x + c, y + 2f, Mathf.Max(4f, w - c * 2f), Mathf.Max(4f, h - 4f)),
                    ScanlineTex,
                    new Rect(0f, 0f, Mathf.Max(1f, w / 4f), Mathf.Max(1f, h / 4f)));

                GUI.color = bevelLight;
                GUI.DrawTexture(new Rect(x + c, y, w - c, 2f), tex);
                GUI.DrawTexture(new Rect(x + w - 2f, y, 2f, Mathf.Max(4f, h - c)), tex);
                GUI.color = new Color(glowEdge.r, glowEdge.g, glowEdge.b, 0.34f);
                GUI.DrawTexture(new Rect(x + 2f, y + h - 4f, Mathf.Max(4f, w - c - 2f), 2f), tex);
                GUI.color = glowEdge;
                GUI.DrawTexture(new Rect(x, y + h - 2f, w - c, 2f), tex);
                GUI.DrawTexture(new Rect(x, y + c, 2.5f, Mathf.Max(4f, h - c)), tex);
            }

            GUI.color = prev;
        }

        public static void DrawSoftGlow(Rect r, Color glowColor, float expand = 4f)
        {
            Color prev = GUI.color;
            GUI.color = glowColor;
            GUI.DrawTexture(new Rect(r.x - expand, r.y - expand, r.width + expand * 2f, r.height + expand * 2f), SoftGlowTex);
            GUI.color = prev;
        }

        public static void DrawAnimatedSweep(Rect r, Color sweepColor, float speed, float widthRatio = 0.24f)
        {
            if (r.width <= 4f || r.height <= 2f) return;
            float phase = Mathf.Repeat(Time.unscaledTime * speed, 1.45f) - 0.22f;
            float sw = Mathf.Max(6f, r.width * widthRatio);
            float sx = r.x + r.width * phase;
            float x0 = Mathf.Max(r.x, sx);
            float x1 = Mathf.Min(r.xMax, sx + sw);
            if (x1 <= x0) return;

            Color prev = GUI.color;
            GUI.color = sweepColor;
            GUI.DrawTexture(new Rect(x0, r.y, x1 - x0, r.height), WhiteTex);
            float coreW = (x1 - x0) * 0.4f;
            GUI.color = new Color(1f, 1f, 1f, sweepColor.a * 0.85f);
            GUI.DrawTexture(new Rect(x0 + ((x1 - x0) - coreW) * 0.5f, r.y, coreW, r.height), WhiteTex);
            GUI.color = prev;
        }

        // Legacy signature preserved for compatibility with banners / older callers
        public static void DrawChamferedPanel(Rect r, float cut, Color bg, Color borderTop, Color borderAccent)
        {
            DrawTacticalBevelPlate(r, cut, bg, borderTop, borderAccent, flushTopEdge: false);
        }

        /// <summary>
        /// 카타나 일섬 아이콘 (16x16 픽셀 아트): 어두운 외곽선 + 시안빛 참격 궤적
        /// </summary>
        private static Texture2D BuildSlashIconTex()
        {
            string[] rows =
            {
                "............#...",
                "...........#W#..",
                "..........#CCW#.",
                ".........#CCC#..",
                "........#CCC#...",
                ".......#CCC#....",
                "......#CCC#.....",
                ".....#CCW#......",
                "....#CWW#.......",
                "..##CWW#........",
                ".#GGGG#.........",
                "..#GGG#.........",
                "..#G#.#.........",
                ".#G#............",
                "#G#.............",
                "##.............."
            };
            return RasterizePattern(rows);
        }

        /// <summary>
        /// 대시 일섬 에너지 셀 (12x18 픽셀 아트): Katana Zero 스타일의 각진 백금/시안 플라즈마 셀
        /// </summary>
        private static Texture2D BuildSlashCellTex(bool filled)
        {
            string[] fullRows =
            {
                ".....######.",
                "....#WWWWWC#",
                "...#WWCCCCC#",
                "...#WCCCCCB#",
                "..#WWCCCCB#.",
                "..#WCCCCCB#.",
                ".#WWCCCCB#..",
                ".#WCCCCCB#..",
                ".#CCCCCCB#..",
                "#WWCCCCB#...",
                "#WCCCCCB#...",
                "#CCCCCCB#...",
                "#CCCCBB#....",
                "#CBBBB#.....",
                "######......"
            };
            string[] emptyRows =
            {
                ".....######.",
                "....#DDDDDD#",
                "...#DDDDDDD#",
                "...#DDDDDDD#",
                "..#DDDDDDD#.",
                "..#DDDDDDD#.",
                ".#DDDDDDD#..",
                ".#DDDDDDD#..",
                ".#DDDDDDD#..",
                "#DDDDDDD#...",
                "#DDDDDDD#...",
                "#DDDDDDD#...",
                "#DDDDDD#....",
                "#DDDDD#.....",
                "######......"
            };
            return RasterizePattern(filled ? fullRows : emptyRows);
        }

        /// <summary>
        /// 오버로드 [SHIFT] 코어 번개/바이저 아이콘 (14x16 픽셀 아트)
        /// </summary>
        private static Texture2D BuildOverloadIconTex()
        {
            string[] rows =
            {
                "......#####...",
                ".....#WWWW#...",
                "....#WCCC#....",
                "...#WCCC#.....",
                "..#WCCC#####..",
                ".#WCCCCCCCC#..",
                ".#####CCCC#...",
                ".....#CCC#....",
                "....#WCC#.....",
                "...#WCC#......",
                "..#WCC#.......",
                ".#WCC#........",
                ".#WC#.........",
                "..##.........."
            };
            return RasterizePattern(rows);
        }

        /// <summary>
        /// 크림슨 타겟 리티클 다이아몬드 (14x14 픽셀 아트)
        /// </summary>
        private static Texture2D BuildTargetPipTex(bool filled)
        {
            string[] fullRows =
            {
                "......##......",
                ".....#RR#.....",
                "....#RRRR#....",
                "...#RRWWRR#...",
                "..#RRWWWWWR#..",
                ".#RRWWWWWWRR#.",
                "#RRWWWWWWWWRR#",
                "#RRWWWWWWWWRR#",
                ".#RRWWWWWWRR#.",
                "..#RRWWWWWR#..",
                "...#RRWWRR#...",
                "....#RRRR#....",
                ".....#RR#.....",
                "......##......"
            };
            string[] emptyRows =
            {
                "......##......",
                ".....#DD#.....",
                "....#D..D#....",
                "...#D....D#...",
                "..#D......D#..",
                ".#D...##...D#.",
                "#D...#..#...D#",
                "#D...#..#...D#",
                ".#D...##...D#.",
                "..#D......D#..",
                "...#D....D#...",
                "....#D..D#....",
                ".....#DD#.....",
                "......##......"
            };
            return RasterizePattern(filled ? fullRows : emptyRows);
        }

        /// <summary>
        /// 타이머 크로노 시계 아이콘 (14x14 픽셀 아트)
        /// </summary>
        private static Texture2D BuildClockIconTex()
        {
            string[] rows =
            {
                "....######....",
                "..##GGGGGG##..",
                ".#GGDDDDDDGG#.",
                ".#GDDDWWDDDG#.",
                "#GDDDDWWDDDDG#",
                "#GDDDDWWDDDDG#",
                "#GDDDDWWWDDDG#",
                "#GDDDDDWWWDDG#",
                "#GDDDDDDDDDDG#",
                ".#GDDDDDDDDG#.",
                ".#GGDDDDDDGG#.",
                "..##GGGGGG##..",
                "....######...."
            };
            return RasterizePattern(rows);
        }

        private static Texture2D BuildMouseLmbTex(bool highlightBright)
        {
            string l = highlightBright ? "W" : "C";
            string s = highlightBright ? "C" : "B";
            string[] rows =
            {
                ".......##.......",
                "......#GG#......",
                "....###GG###....",
                "..##" + l + l + l + "GGDDDD##..",
                ".#" + l + l + l + l + "GGGDDDDD#.",
                ".#" + l + s + l + l + "GGDDDDDD#.",
                ".#" + l + l + l + l + "GGDDDDDD#.",
                ".#" + l + l + s + l + "GGDDDDDD#.",
                ".#" + s + s + s + s + "GGDDDDDD#.",
                ".#GGGGGGGGGGGG#.",
                ".#GDDDDDDDDDDG#.",
                ".#GDDDDDDDDDDG#.",
                ".#GDDDDDDDDDDG#.",
                ".#GDDDDDDDDDDG#.",
                ".#GDDDDDDDDDDG#.",
                ".#GDDDDDDDDDDG#.",
                "..#DDDDDDDDDD#..",
                "..#DDDDDDDDDD#..",
                "...#GGGGGGGG#...",
                "....########...."
            };
            return RasterizePattern(rows);
        }

        private static Texture2D BuildCrowPortraitTex()
        {
            string[] rows =
            {
                "......................",
                ".......########.......",
                ".....##GGGGGGGG##.....",
                "....#GGDDDDDDDDGG#....",
                "...#GDDDDDDDDDDDDG#...",
                "...#DDDD##DDDDDD##D#..",
                "..#DDDD#CCWWCCCCWW#...",
                "..#DDDD#WWWWWWWWWW#...",
                "..#DDDDD##CCCCCC##D#..",
                "...#DDDDDDDDDDDDDD#...",
                "...#DDDDGGGGGGDDDD#...",
                "....#DDDDDDDDDDDD#....",
                "....##DDDDDDDDDD##....",
                "...#GG##DDDDDD##GG#...",
                "..#GGG#B######B#GGG#..",
                ".#GGG#DBBWWWWBBD#GGG#.",
                ".#GG#DDBBBBBBBBDD#GG#.",
                "#GGG#DDDD#BB#DDDD#GGG#",
                "#GG#DDDDD#WW#DDDDD#GG#",
                "#G#DDDDDD#BB#DDDDDD#G#",
                "######################"
            };
            return RasterizePattern(rows);
        }

        private static Texture2D BuildFallbackFeatherTex(bool filled)
        {
            string[] rows =
            {
                "........###.",
                ".......#WWC#",
                "......#WCCC#",
                ".....#WCCC#.",
                "....#WCCC#..",
                "...#WCCC#...",
                "..#WCCC#....",
                ".#WCCC#.....",
                ".#WC##......",
                "..##........"
            };
            return RasterizePattern(rows, filled ? 1f : 0.35f);
        }

        private static Texture2D RasterizePattern(string[] rows, float alphaMult = 1f)
        {
            int h = rows.Length;
            int w = rows[0].Length;
            Texture2D tex = CreatePixelTex(w, h);
            for (int y = 0; y < h; y++)
            {
                string row = rows[h - 1 - y];
                for (int x = 0; x < w; x++)
                {
                    char ch = row[x];
                    Color c = Color.clear;
                    switch (ch)
                    {
                        case '#': c = new Color(0.03f, 0.05f, 0.09f, 0.98f); break;
                        case 'W': c = new Color(0.96f, 0.99f, 1.00f, 1.00f); break;
                        case 'C': c = new Color(0.24f, 0.95f, 1.00f, 1.00f); break;
                        case 'B': c = new Color(0.08f, 0.62f, 0.84f, 0.98f); break;
                        case 'G': c = new Color(0.46f, 0.60f, 0.76f, 0.95f); break;
                        case 'D': c = new Color(0.14f, 0.19f, 0.27f, 0.82f); break;
                        case 'R': c = new Color(1.00f, 0.22f, 0.38f, 1.00f); break;
                    }
                    if (c.a > 0f)
                    {
                        c.a *= alphaMult;
                        tex.SetPixel(x, y, c);
                    }
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D CreatePixelTex(int w, int h)
        {
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            tex.SetPixels(new Color[w * h]);
            return tex;
        }

        private static Texture2D BuildSoftGlowTex()
        {
            const int sz = 32;
            Texture2D tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            float half = (sz - 1) * 0.5f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float d = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                    float a = Mathf.Pow(1f - d, 2.2f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D BuildScanlineTex()
        {
            Texture2D tex = new Texture2D(4, 4, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat,
                hideFlags = HideFlags.HideAndDontSave
            };
            for (int y = 0; y < 4; y++)
            {
                float a = (y % 2 == 0) ? 0.55f : 0f;
                for (int x = 0; x < 4; x++)
                {
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D BuildHazardStripeTex()
        {
            const int sz = 16;
            Texture2D tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat,
                hideFlags = HideFlags.HideAndDontSave
            };
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    int diag = (x + y) % 8;
                    float a = diag < 4 ? 0.38f : 0.04f;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return tex;
        }
    }
}
