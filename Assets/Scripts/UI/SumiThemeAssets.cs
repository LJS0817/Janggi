using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using Janggi.AI;
using Janggi.Core;

namespace Janggi.UI
{
    /// <summary>
    /// 수묵 사계절 화첩 UI 테마의 이미지 리소스(Resources/UI/SumiTheme)와
    /// 난이도별 색상·인장·다국어 메타데이터를 관리하는 중앙 로더.
    /// </summary>
    public static class SumiThemeAssets
    {
        private const string ResourceRoot = "UI/SumiTheme/";
        private static readonly Dictionary<string, Texture2D> s_Cache = new Dictionary<string, Texture2D>(64);
        private static readonly Dictionary<string, StyleBackground> s_BgCache = new Dictionary<string, StyleBackground>(64);
        private static readonly Dictionary<(AIDifficulty, string), string> s_ThemeKeyCache = new Dictionary<(AIDifficulty, string), string>(96);
        private static readonly List<string> s_UnloadBuffer = new List<string>(64);
        public static readonly Color DisabledPieceGlyphColor = Hex("#42474D");

        private static readonly string[] s_ThemePrefixes = { "easy_", "normal_", "hard_", "hell_" };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            s_Cache.Clear();
            s_BgCache.Clear();
            s_ThemeKeyCache.Clear();
            s_UnloadBuffer.Clear();
        }

        /// <summary>
        /// 활성 난이도 이외의 테마 대형 텍스처를 GPU 메모리에서 해제하여 WebGL/모바일 메모리 피크를 줄입니다.
        /// 메인 메뉴 난이도 목록에 쓰이는 경량 아이콘(piece_cho / piece_king_cho)은 캐시에 유지합니다.
        /// </summary>
        public static void UnloadInactiveThemes(AIDifficulty activeDifficulty)
        {
            string activePrefix = GetThemeKey(activeDifficulty) + "_";
            s_UnloadBuffer.Clear();

            foreach (var kvp in s_Cache)
            {
                string key = kvp.Key;
                if (key.StartsWith(activePrefix)) continue;

                bool isOtherTheme = false;
                for (int i = 0; i < s_ThemePrefixes.Length; i++)
                {
                    if (key.StartsWith(s_ThemePrefixes[i]))
                    {
                        isOtherTheme = true;
                        break;
                    }
                }
                if (!isOtherTheme) continue;

                // 메인 메뉴 난이도 목록 아이콘은 유지
                if (key.EndsWith("_piece_cho") || key.EndsWith("_piece_king_cho")) continue;

                s_UnloadBuffer.Add(key);
            }

            for (int i = 0; i < s_UnloadBuffer.Count; i++)
            {
                string key = s_UnloadBuffer[i];
                if (s_Cache.TryGetValue(key, out var tex) && tex != null)
                {
                    Resources.UnloadAsset(tex);
                }
                s_Cache.Remove(key);
                s_BgCache.Remove(key);
            }
            s_UnloadBuffer.Clear();
        }

        public readonly struct ThemeMeta
        {
            public readonly string Key;
            public readonly string CssClass;
            public readonly string HeaderSeal;
            public readonly string SeasonHanja;
            public readonly string AdSpinnerHanja;
            public readonly string DiffPieceHanja;
            public readonly Color GridStrokeColor;
            public readonly Color ScreenBgColor;
            public readonly Color AccentColor;
            public readonly Color SealBgColor;
            public readonly Color ChoPieceTextColor;
            public readonly Color HanPieceTextColor;
            public readonly Color KingPieceTextColor;
            public readonly Color BoardBorderWinColor;
            public readonly Color BoardBorderLoseColor;

            public ThemeMeta(
                string key,
                string cssClass,
                string headerSeal,
                string seasonHanja,
                string adSpinnerHanja,
                string diffPieceHanja,
                Color gridStrokeColor,
                Color screenBgColor,
                Color accentColor,
                Color sealBgColor,
                Color choPieceTextColor,
                Color boardBorderWinColor)
            {
                Key = key;
                CssClass = cssClass;
                HeaderSeal = headerSeal;
                SeasonHanja = seasonHanja;
                AdSpinnerHanja = adSpinnerHanja;
                DiffPieceHanja = diffPieceHanja;
                GridStrokeColor = gridStrokeColor;
                ScreenBgColor = screenBgColor;
                AccentColor = accentColor;
                SealBgColor = sealBgColor;
                ChoPieceTextColor = choPieceTextColor;
                HanPieceTextColor = Hex("#5C181A");
                KingPieceTextColor = Hex("#FFE6B8");
                BoardBorderWinColor = boardBorderWinColor;
                BoardBorderLoseColor = Hex("#8B1E1E");
            }
        }

        private static Color Hex(string hex, float alpha = 1f)
        {
            if (ColorUtility.TryParseHtmlString(hex, out var c))
            {
                c.a = alpha;
                return c;
            }
            return new Color(0.1f, 0.2f, 0.3f, alpha);
        }

        public static ThemeMeta GetMeta(AIDifficulty diff)
        {
            switch (diff)
            {
                case AIDifficulty.Easy:
                    return new ThemeMeta(
                        key: "easy",
                        cssClass: "theme-diff-easy",
                        headerSeal: "靑山",
                        seasonHanja: "春",
                        adSpinnerHanja: "春",
                        diffPieceHanja: "下",
                        gridStrokeColor: Hex("#1F4E46", 0.68f),
                        screenBgColor: Hex("#F2F7F3"),
                        accentColor: Hex("#1F4E46"),
                        sealBgColor: Hex("#1F4E46"),
                        choPieceTextColor: Hex("#1F4E46"),
                        boardBorderWinColor: Hex("#1F4E46"));

                case AIDifficulty.Hard:
                    return new ThemeMeta(
                        key: "hard",
                        cssClass: "theme-diff-hard",
                        headerSeal: "秋風",
                        seasonHanja: "秋",
                        adSpinnerHanja: "秋",
                        diffPieceHanja: "上",
                        gridStrokeColor: Hex("#5C3412", 0.68f),
                        screenBgColor: Hex("#FBF1E4"),
                        accentColor: Hex("#7F570B"),
                        sealBgColor: Hex("#7F570B"),
                        choPieceTextColor: Hex("#13334B"),
                        boardBorderWinColor: Hex("#7F570B"));

                case AIDifficulty.Hell:
                    return new ThemeMeta(
                        key: "hell",
                        cssClass: "theme-diff-hell",
                        headerSeal: "血墨",
                        seasonHanja: "冬",
                        adSpinnerHanja: "血",
                        diffPieceHanja: "極",
                        gridStrokeColor: Hex("#27415C", 0.68f),
                        screenBgColor: Hex("#EFF4F9"),
                        accentColor: Hex("#27415C"),
                        sealBgColor: Hex("#8B1E1E"),
                        choPieceTextColor: Hex("#13334B"),
                        boardBorderWinColor: Hex("#27415C"));

                case AIDifficulty.Normal:
                default:
                    return new ThemeMeta(
                        key: "normal",
                        cssClass: "theme-diff-normal",
                        headerSeal: "水墨",
                        seasonHanja: "墨",
                        adSpinnerHanja: "墨",
                        diffPieceHanja: "中",
                        gridStrokeColor: Hex("#13334B", 0.68f),
                        screenBgColor: Hex("#F7F2E8"),
                        accentColor: Hex("#13334B"),
                        sealBgColor: Hex("#13334B"),
                        choPieceTextColor: Hex("#13334B"),
                        boardBorderWinColor: Hex("#13334B"));
            }
        }

        public static string GetThemeKey(AIDifficulty diff) => GetMeta(diff).Key;

        public static Texture2D Load(string fileNameWithoutExt)
        {
            if (string.IsNullOrEmpty(fileNameWithoutExt)) return null;

            if (s_Cache.TryGetValue(fileNameWithoutExt, out var cached) && cached != null)
            {
                return cached;
            }

            var tex = Resources.Load<Texture2D>(ResourceRoot + fileNameWithoutExt);
            if (tex != null)
            {
                s_Cache[fileNameWithoutExt] = tex;
                s_BgCache[fileNameWithoutExt] = new StyleBackground(tex);
            }
            return tex;
        }

        public static StyleBackground GetBg(string fileNameWithoutExt)
        {
            if (string.IsNullOrEmpty(fileNameWithoutExt)) return default;

            if (s_BgCache.TryGetValue(fileNameWithoutExt, out var cachedBg) && cachedBg.value.texture != null)
            {
                return cachedBg;
            }

            var tex = Load(fileNameWithoutExt);
            return tex != null ? s_BgCache[fileNameWithoutExt] : default;
        }

        private static string GetCombinedThemeKey(AIDifficulty diff, string suffix)
        {
            var pair = (diff, suffix);
            if (!s_ThemeKeyCache.TryGetValue(pair, out string key))
            {
                key = $"{GetThemeKey(diff)}_{suffix}";
                s_ThemeKeyCache[pair] = key;
            }
            return key;
        }

        public static Texture2D GetThemeTex(AIDifficulty diff, string suffix)
        {
            return Load(GetCombinedThemeKey(diff, suffix));
        }

        public static StyleBackground GetThemeBg(AIDifficulty diff, string suffix)
        {
            return GetBg(GetCombinedThemeKey(diff, suffix));
        }

        public static Texture2D GetUiTex(string name, AIDifficulty diff)
        {
            if (diff == AIDifficulty.Hell)
            {
                var hellTex = Load($"{name}_hell");
                if (hellTex != null) return hellTex;
            }
            return Load(name);
        }

        public static StyleBackground GetUiBg(string name, AIDifficulty diff)
        {
            if (diff == AIDifficulty.Hell)
            {
                string hellKey = $"{name}_hell";
                if (s_BgCache.TryGetValue(hellKey, out var hellBg) && hellBg.value.texture != null)
                {
                    return hellBg;
                }
                var hellTex = Load(hellKey);
                if (hellTex != null) return s_BgCache[hellKey];
            }
            return GetBg(name);
        }

        public static string GetPieceGlyphKey(PieceType type, PlayerSide side)
        {
            switch (type)
            {
                case PieceType.King:     return side == PlayerSide.Cho ? "piece_glyph_king_cho" : "piece_glyph_king_han";
                case PieceType.Advisor:  return "piece_glyph_advisor";
                case PieceType.Elephant: return "piece_glyph_elephant";
                case PieceType.Horse:    return "piece_glyph_horse";
                case PieceType.Chariot:  return "piece_glyph_chariot";
                case PieceType.Cannon:   return "piece_glyph_cannon";
                case PieceType.Pawn:     return side == PlayerSide.Cho ? "piece_glyph_pawn_cho" : "piece_glyph_pawn_han";
                default:                 return null;
            }
        }

        public static StyleBackground GetPieceGlyphBg(PieceType type, PlayerSide side)
        {
            return GetBg(GetPieceGlyphKey(type, side));
        }

        public static Color GetPieceGlyphTint(PieceType type, PlayerSide side, AIDifficulty diff, bool isDisabled = false)
        {
            if (isDisabled) return DisabledPieceGlyphColor;
            var meta = GetMeta(diff);
            if (type == PieceType.King) return meta.KingPieceTextColor;
            return side == PlayerSide.Cho ? meta.ChoPieceTextColor : meta.HanPieceTextColor;
        }

        public static void ApplyBackground(VisualElement el, Texture2D tex)
        {
            if (el == null) return;
            if (tex != null)
            {
                el.style.backgroundImage = new StyleBackground(tex);
            }
            else
            {
                el.style.backgroundImage = StyleKeyword.None;
            }
        }

        public static void ApplyBackground(VisualElement el, StyleBackground bg)
        {
            if (el == null) return;
            if (bg.value.texture != null || bg.value.sprite != null || bg.value.renderTexture != null || bg.value.vectorImage != null)
            {
                el.style.backgroundImage = bg;
            }
            else
            {
                el.style.backgroundImage = StyleKeyword.None;
            }
        }

        // ──────────────────────────────────────────────
        // 테마별 다국어 텍스트 헬퍼 (KO / EN)
        // ──────────────────────────────────────────────

        public static string GetHeaderTitle(AIDifficulty diff, bool isKo) => diff switch
        {
            AIDifficulty.Easy   => isKo ? "청산초입 · 하" : "Jade Hills · Easy",
            AIDifficulty.Normal => isKo ? "수묵정석 · 중" : "Ink Wash · Normal",
            AIDifficulty.Hard   => isKo ? "추풍낙엽 · 상" : "Autumn Wind · Hard",
            AIDifficulty.Hell   => isKo ? "혈묵수라 · 극악" : "Blood Ink · Master",
            _ => isKo ? "수묵정석 · 중" : "Ink Wash · Normal"
        };

        public static string GetHeroSeasonLabel(AIDifficulty diff, bool isKo) => diff switch
        {
            AIDifficulty.Easy   => isKo ? "청산초입 · 봄" : "Jade Hills · Spring",
            AIDifficulty.Normal => isKo ? "수묵정석 · 기본" : "Ink Wash · Classic",
            AIDifficulty.Hard   => isKo ? "추풍낙엽 · 가을" : "Autumn Wind · Fall",
            AIDifficulty.Hell   => isKo ? "혈묵수라 · 겨울" : "Blood Ink · Winter",
            _ => isKo ? "수묵정석 · 기본" : "Ink Wash · Classic"
        };

        public static string GetHeroBadgeText(AIDifficulty diff, bool isKo) => diff switch
        {
            AIDifficulty.Easy   => isKo ? "청산" : "春",
            AIDifficulty.Normal => isKo ? "수묵" : "墨",
            AIDifficulty.Hard   => isKo ? "추풍" : "秋",
            AIDifficulty.Hell   => isKo ? "혈묵" : "冬",
            _ => isKo ? "수묵" : "墨"
        };

        public static string GetDiffRowTitle(AIDifficulty diff, bool isKo) => diff switch
        {
            AIDifficulty.Easy   => isKo ? "하 · 청산초입" : "Easy · Jade Hills",
            AIDifficulty.Normal => isKo ? "중 · 수묵정석" : "Normal · Ink Wash",
            AIDifficulty.Hard   => isKo ? "상 · 추풍낙엽" : "Hard · Autumn Wind",
            AIDifficulty.Hell   => isKo ? "극악 · 혈묵수라" : "Master · Blood Ink",
            _ => isKo ? "중 · 수묵정석" : "Normal · Ink Wash"
        };

        public static string GetDiffRowTag(AIDifficulty diff, bool isKo) => diff switch
        {
            AIDifficulty.Easy   => isKo ? "봄 · 입문" : "Spring · Novice",
            AIDifficulty.Normal => isKo ? "기본 · 보통" : "Classic · Standard",
            AIDifficulty.Hard   => isKo ? "가을 · 숙련" : "Fall · Skilled",
            AIDifficulty.Hell   => isKo ? "겨울 · 신" : "Winter · God",
            _ => isKo ? "기본 · 보통" : "Classic · Standard"
        };

        public static string GetDiffRowDesc(AIDifficulty diff, bool isKo) => diff switch
        {
            AIDifficulty.Easy   => isKo ? "무작위 소환 · 초보자 추천" : "Random summon · Beginner friendly",
            AIDifficulty.Normal => isKo ? "자원 비축 · 표준 전략 밸런스" : "Resource hoarding · Balanced AI",
            AIDifficulty.Hard   => isKo ? "연계 포진 · 스폰 경로 차단" : "Combo strikes · Spawn blocking",
            AIDifficulty.Hell   => isKo ? "외통수 압박 · 빈틈없는 수비" : "Checkmate pressure · Flawless defense",
            _ => isKo ? "자원 비축 · 표준 전략 밸런스" : "Resource hoarding · Balanced AI"
        };

        public static string GetSelectedSummary(AIDifficulty diff, bool isKo) => diff switch
        {
            AIDifficulty.Easy   => isKo ? "하 (입문) · 청산초입" : "Easy · Jade Hills",
            AIDifficulty.Normal => isKo ? "중 (보통) · 수묵정석" : "Normal · Ink Wash",
            AIDifficulty.Hard   => isKo ? "상 (숙련) · 추풍낙엽" : "Hard · Autumn Wind",
            AIDifficulty.Hell   => isKo ? "극악 (신) · 혈묵수라" : "Master · Blood Ink",
            _ => isKo ? "중 (보통) · 수묵정석" : "Normal · Ink Wash"
        };

        public static string GetSpecThemeName(AIDifficulty diff, bool isKo) => diff switch
        {
            AIDifficulty.Easy   => isKo ? "청산초입 (봄)" : "Jade Hills (Spring)",
            AIDifficulty.Normal => isKo ? "수묵정석 (기본)" : "Ink Wash (Classic)",
            AIDifficulty.Hard   => isKo ? "추풍낙엽 (가을)" : "Autumn Wind (Fall)",
            AIDifficulty.Hell   => isKo ? "혈묵수라 (겨울)" : "Blood Ink (Winter)",
            _ => isKo ? "수묵정석 (기본)" : "Ink Wash (Classic)"
        };

        public static string GetSpecAiStyle(AIDifficulty diff, bool isKo) => diff switch
        {
            AIDifficulty.Easy   => isKo ? "무작위 소환" : "Random Summon",
            AIDifficulty.Normal => isKo ? "균형 포진" : "Balanced",
            AIDifficulty.Hard   => isKo ? "연계 · 차단" : "Combo & Block",
            AIDifficulty.Hell   => isKo ? "외통수 압박" : "Checkmate Rush",
            _ => isKo ? "균형 포진" : "Balanced"
        };

        public static string GetAdLoadingSub(AIDifficulty diff, bool isKo) => diff switch
        {
            AIDifficulty.Easy   => isKo ? "청산초입 찬스 · 잠시 기다려 주세요" : "Jade Hills Chance · Loading...",
            AIDifficulty.Normal => isKo ? "수묵정석 찬스 · 잠시 기다려 주세요" : "Ink Wash Chance · Loading...",
            AIDifficulty.Hard   => isKo ? "추풍낙엽 찬스 · 잠시 기다려 주세요" : "Autumn Wind Chance · Loading...",
            AIDifficulty.Hell   => isKo ? "혈묵수라 찬스 · 잠시 기다려 주세요" : "Blood Ink Chance · Loading...",
            _ => isKo ? "수묵정석 찬스 · 잠시 기다려 주세요" : "Ink Wash Chance · Loading..."
        };

        public static string GetMainHeroDesc(bool isKo)
            => isKo ? "한 수의 포진으로 전장을 지키는 1인 전략 수비전" : "A tactical 1-player defense built on classic Janggi formations";

        public static string GetShortSideText(bool isHan, bool isKo)
        {
            if (isHan) return isKo ? "적 AI" : "Enemy AI";
            return isKo ? "플레이어" : "Player";
        }

        public static string GetDefaultTurnStatus(PlayerSide turn, bool isKo)
        {
            if (turn == PlayerSide.Han)
                return isKo ? "적 AI 차례 · 상대의 수를 기다리는 중..." : "Enemy AI Turn · Waiting for opponent...";
            return isKo ? "플레이어 차례 · 기물을 소환하거나 이동하세요" : "Your Turn · Summon or move a piece";
        }
    }
}
