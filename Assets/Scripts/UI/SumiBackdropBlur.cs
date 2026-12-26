using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using Janggi.AI;

namespace Janggi.UI
{
    /// <summary>
    /// Unity 6.5 (6000.5) UI Toolkit에 CSS backdrop-filter 가 없어
    /// docs/design 인게임 장기판의 backdrop-blur-[3px] 프로스트 한지 효과를
    /// 커스텀 GPU Separable Gaussian Blur 로 1회 생성한 뒤 정적 Texture2D 로 캐시하는 유틸리티.
    ///
    /// - RenderTexture 를 UI Toolkit 에 직접 바인딩하면 DX12 등에서 매 프레임 GPU 프레젠테이션 대기가
    ///   발생하므로, GPU 블러 직후 정적 Texture2D(360x645)로 1회 복사하고 임시 RenderTexture 를 즉시 해제합니다.
    /// - 결과 Texture2D 는 Dynamic Atlas 에도 안전하게 패킹되며, WebGL/모바일 컨텍스트 손실에 면역입니다.
    /// - Linear 색공간에서도 GL.sRGBWrite 및 sRGB RenderTexture 를 정확히 일치시켜 밝기 왜곡을 방지합니다.
    /// </summary>
    public static class SumiBackdropBlur
    {
        private const string ShaderResourcePath = "Shaders/SumiGaussianBlur";
        private const int DownsampleFactor = 2;
        private const int BlurIterations = 2;
        private const float BlurSpread = 1.05f;
        private const float FallbackFilterSigma = 8f;

        private static readonly int s_BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int s_BgOpacityId = Shader.PropertyToID("_BgOpacity");
        private static readonly int s_BlurDirId = Shader.PropertyToID("_BlurDir");

        private sealed class BlurCacheEntry
        {
            public Texture2D Source;
            public Color BaseColor;
            public float BgOpacity;
            public Texture2D BlurredTexture;
            public StyleBackground StyleBg;
        }

        private static readonly Dictionary<AIDifficulty, BlurCacheEntry> s_Cache = new Dictionary<AIDifficulty, BlurCacheEntry>(4);
        private static Material s_BlurMaterial;
        private static bool s_ShaderLookupFailed;
        private static bool s_LifecycleHooked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            ReleaseAll();
            s_ShaderLookupFailed = false;
            s_LifecycleHooked = false;
        }

        private static void EnsureLifecycleHooks()
        {
            if (s_LifecycleHooked) return;
            s_LifecycleHooked = true;

            Application.quitting -= ReleaseAll;
            Application.quitting += ReleaseAll;

#if UNITY_EDITOR
            UnityEditor.EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            UnityEditor.EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= ReleaseAll;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += ReleaseAll;
#endif
        }

#if UNITY_EDITOR
        private static void OnPlayModeStateChanged(UnityEditor.PlayModeStateChange state)
        {
            if (state == UnityEditor.PlayModeStateChange.ExitingPlayMode ||
                state == UnityEditor.PlayModeStateChange.ExitingEditMode)
            {
                ReleaseAll();
            }
        }
#endif

        /// <summary>
        /// 지정된 난이도 테마의 배경 텍스처를 단색 화면 배경과 알파 안전 합성한 뒤
        /// GPU 가우시안 블러가 적용된 정적 Texture2D 기반 StyleBackground 를 반환합니다.
        /// </summary>
        public static bool TryGetBlurredBackground(
            AIDifficulty difficulty,
            Texture2D source,
            Color screenBgColor,
            float bgOpacity,
            out StyleBackground blurredBackground)
        {
            blurredBackground = default;
            if (source == null)
            {
                return false;
            }

            EnsureLifecycleHooks();

            if (s_Cache.TryGetValue(difficulty, out var existing) && existing != null)
            {
                bool sameInputs =
                    existing.Source == source &&
                    ColorsApproximatelyEqual(existing.BaseColor, screenBgColor) &&
                    Mathf.Approximately(existing.BgOpacity, bgOpacity);

                if (sameInputs && existing.BlurredTexture != null)
                {
                    blurredBackground = existing.StyleBg;
                    return true;
                }
            }

            var mat = GetOrCreateMaterial();
            if (mat == null)
            {
                return false;
            }

            int targetW = Mathf.Max(64, source.width / DownsampleFactor);
            int targetH = Mathf.Max(64, source.height / DownsampleFactor);

            Texture2D blurredTex = BakeBlurredTexture2D(source, screenBgColor, bgOpacity, targetW, targetH, $"SumiBoardBlur_{difficulty}");
            if (blurredTex == null)
            {
                return false;
            }

            if (existing != null && existing.BlurredTexture != null)
            {
                DestroyTexture(existing.BlurredTexture);
            }

            var styleBg = new StyleBackground(blurredTex);
            s_Cache[difficulty] = new BlurCacheEntry
            {
                Source = source,
                BaseColor = screenBgColor,
                BgOpacity = bgOpacity,
                BlurredTexture = blurredTex,
                StyleBg = styleBg
            };

            blurredBackground = styleBg;
            return true;
        }

        /// <summary>
        /// 커스텀 GPU 블러 셰이더를 사용할 수 없는 예외 환경에서
        /// Unity 6.5 UI Toolkit 내장 filter: blur() 로 안전하게 폴백합니다.
        /// </summary>
        public static void ApplyFallbackFilterBlur(VisualElement element, float sigma = FallbackFilterSigma)
        {
            if (element == null) return;
            var blurFn = new FilterFunction(FilterFunctionType.Blur);
            blurFn.AddParameter(new FilterParameter(sigma));
            element.style.filter = new StyleList<FilterFunction>(new List<FilterFunction> { blurFn });
        }

        public static void ClearFallbackFilter(VisualElement element)
        {
            if (element == null) return;
            element.style.filter = StyleKeyword.None;
        }

        public static void ReleaseExcept(AIDifficulty activeDifficulty)
        {
            if (s_Cache.Count <= 1) return;
            var toRemove = new List<AIDifficulty>(s_Cache.Count);
            foreach (var kvp in s_Cache)
            {
                if (kvp.Key != activeDifficulty)
                {
                    DestroyTexture(kvp.Value?.BlurredTexture);
                    toRemove.Add(kvp.Key);
                }
            }
            for (int i = 0; i < toRemove.Count; i++)
            {
                s_Cache.Remove(toRemove[i]);
            }
        }

        public static void ReleaseAll()
        {
            foreach (var kvp in s_Cache)
            {
                DestroyTexture(kvp.Value?.BlurredTexture);
            }
            s_Cache.Clear();

            if (s_BlurMaterial != null)
            {
                if (Application.isPlaying) Object.Destroy(s_BlurMaterial);
                else Object.DestroyImmediate(s_BlurMaterial);
                s_BlurMaterial = null;
            }
        }

        private static Material GetOrCreateMaterial()
        {
            if (s_BlurMaterial != null) return s_BlurMaterial;
            if (s_ShaderLookupFailed) return null;

            var shader = Resources.Load<Shader>(ShaderResourcePath);
            if (shader == null || !shader.isSupported)
            {
                s_ShaderLookupFailed = true;
                Debug.LogWarning($"[SumiBackdropBlur] '{ShaderResourcePath}' 셰이더를 로드할 수 없어 내장 filter 폴백을 사용합니다.");
                return null;
            }

            s_BlurMaterial = new Material(shader)
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            return s_BlurMaterial;
        }

        private static RenderTextureDescriptor BuildDescriptor(int width, int height)
        {
            return new RenderTextureDescriptor(width, height, RenderTextureFormat.ARGB32, 0)
            {
                sRGB = QualitySettings.activeColorSpace == ColorSpace.Linear,
                msaaSamples = 1,
                useMipMap = false,
                autoGenerateMips = false
            };
        }

        private static Texture2D BakeBlurredTexture2D(
            Texture2D source,
            Color baseColor,
            float bgOpacity,
            int width,
            int height,
            string texName)
        {
            var mat = GetOrCreateMaterial();
            if (mat == null || source == null) return null;

            var desc = BuildDescriptor(width, height);
            RenderTexture rtA = RenderTexture.GetTemporary(desc);
            RenderTexture rtB = RenderTexture.GetTemporary(desc);
            rtA.wrapMode = TextureWrapMode.Clamp;
            rtA.filterMode = FilterMode.Bilinear;
            rtB.wrapMode = TextureWrapMode.Clamp;
            rtB.filterMode = FilterMode.Bilinear;

            bool prevSRGBWrite = GL.sRGBWrite;
            RenderTexture prevActive = RenderTexture.active;

            try
            {
                GL.sRGBWrite = QualitySettings.activeColorSpace == ColorSpace.Linear;

                // Pass 0: 배경 텍스처를 화면 배경색과 알파 안전 합성 + 2x 다운샘플링
                mat.SetColor(s_BaseColorId, baseColor);
                mat.SetFloat(s_BgOpacityId, bgOpacity);
                Graphics.Blit(source, rtA, mat, 0);

                // Pass 1: 수평/수직 분리 가우시안 블러 반복
                float invW = BlurSpread / width;
                float invH = BlurSpread / height;

                for (int i = 0; i < BlurIterations; i++)
                {
                    mat.SetVector(s_BlurDirId, new Vector4(invW, 0f, 0f, 0f));
                    Graphics.Blit(rtA, rtB, mat, 1);

                    mat.SetVector(s_BlurDirId, new Vector4(0f, invH, 0f, 0f));
                    Graphics.Blit(rtB, rtA, mat, 1);
                }

                // 정적 Texture2D 로 1회 복사 (UI Toolkit 에 RenderTexture 바인딩 제거 -> GPU 동기화 대기 0)
                var tex = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false, linear: false)
                {
                    name = texName,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.HideAndDontSave
                };

                RenderTexture.active = rtA;
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0, recalculateMipMaps: false);
                tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
                return tex;
            }
            finally
            {
                RenderTexture.active = prevActive;
                GL.sRGBWrite = prevSRGBWrite;
                RenderTexture.ReleaseTemporary(rtA);
                RenderTexture.ReleaseTemporary(rtB);
            }
        }

        private static void DestroyTexture(Texture2D tex)
        {
            if (tex == null) return;
            if (Application.isPlaying) Object.Destroy(tex);
            else Object.DestroyImmediate(tex);
        }

        private static bool ColorsApproximatelyEqual(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) < 0.001f &&
                   Mathf.Abs(a.g - b.g) < 0.001f &&
                   Mathf.Abs(a.b - b.b) < 0.001f &&
                   Mathf.Abs(a.a - b.a) < 0.001f;
        }
    }
}
