using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Janggi.Editor
{
    /// <summary>
    /// Android 릴리스 빌드 용량(AAB/APK) 및 모바일 GPU·메모리 최적화를 일괄 적용하는 에디터 도구.
    /// - Tools/Apply Android Release Settings : Android IL2CPP/ASTC/URP 2D/GraphicsSettings 최적화
    /// - Tools/Optimize SumiTheme Textures    : Resources/UI/SumiTheme 텍스처 ASTC 6x6·알파·Default Texture2D 최적화
    /// </summary>
    public static class AndroidBuildOptimizer
    {
        private const string SumiThemeFolder = "Assets/Resources/UI/SumiTheme";
        private const string UrpAssetPath = "Assets/Settings/UniversalRP.asset";
        private const string Renderer2DAssetPath = "Assets/Settings/Renderer2D.asset";

        [MenuItem("Tools/Apply Android Release Settings")]
        public static void ApplyAndroidReleaseSettings()
        {
            var android = NamedBuildTarget.Android;

            // 1. 공통 코드·메시 스트리핑
            PlayerSettings.stripEngineCode = true;
            PlayerSettings.stripUnusedMeshComponents = true;

            // 2. Android 릴리스 빌드 설정 (ARM64 AAB + IL2CPP Master + OptimizeSize + R8 + ASTC)
            EditorUserBuildSettings.buildAppBundle = true;
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;

            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetManagedStrippingLevel(android, ManagedStrippingLevel.Medium);
            PlayerSettings.SetIl2CppCodeGeneration(android, Il2CppCodeGeneration.OptimizeSize);
            PlayerSettings.SetIl2CppCompilerConfiguration(android, Il2CppCompilerConfiguration.Master);
            PlayerSettings.Android.minifyRelease = true;
            PlayerSettings.Android.minifyWithR8 = true;
            PlayerSettings.Android.optimizedFramePacing = true;
            PlayerSettings.SetMobileMTRendering(android, true);

            // 3. GraphicsSettings 셰이더 스트리핑 (2D UI 게임에서 BRG 미사용)
            ApplyGraphicsStrippingSettings();

            // 4. URP 2D 모바일 GPU 최적화 (미사용 HDR·3D 그림자·추가 광원·렌즈플레어 비활성화 + NativeRenderPass)
            ApplyUrpMobileOptimizations();

            // 5. 디스크에 영구 저장
            AssetDatabase.SaveAssets();

            Debug.Log(
                "[AndroidBuildOptimizer] Android release settings applied and saved:\n"
                + $"  buildAppBundle = {EditorUserBuildSettings.buildAppBundle}\n"
                + $"  androidBuildSubtarget = {EditorUserBuildSettings.androidBuildSubtarget}\n"
                + $"  scriptingBackend = {PlayerSettings.GetScriptingBackend(android)}\n"
                + $"  targetArchitectures = {PlayerSettings.Android.targetArchitectures}\n"
                + $"  managedStrippingLevel = {PlayerSettings.GetManagedStrippingLevel(android)}\n"
                + $"  il2cppCodeGeneration = {PlayerSettings.GetIl2CppCodeGeneration(android)}\n"
                + $"  il2cppCompilerConfiguration = {PlayerSettings.GetIl2CppCompilerConfiguration(android)}\n"
                + $"  minifyRelease = {PlayerSettings.Android.minifyRelease}, R8 = {PlayerSettings.Android.minifyWithR8}\n"
                + $"  optimizedFramePacing = {PlayerSettings.Android.optimizedFramePacing}\n"
                + $"  stripEngineCode = {PlayerSettings.stripEngineCode}, stripUnusedMeshComponents = {PlayerSettings.stripUnusedMeshComponents}");
        }

        private static void ApplyGraphicsStrippingSettings()
        {
            var graphicsAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if (graphicsAssets == null || graphicsAssets.Length == 0) return;

            var so = new SerializedObject(graphicsAssets[0]);
            var brgProp = so.FindProperty("m_BrgStripping");
            if (brgProp != null) brgProp.intValue = 1; // StripAll
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void ApplyUrpMobileOptimizations()
        {
            var urpAsset = AssetDatabase.LoadMainAssetAtPath(UrpAssetPath);
            if (urpAsset != null)
            {
                var so = new SerializedObject(urpAsset);
                SetInt(so, "m_SupportsHDR", 0);
                SetInt(so, "m_SupportsTerrainHoles", 0);
                SetInt(so, "m_EnableLODCrossFade", 0);
                SetInt(so, "m_MainLightRenderingMode", 0);
                SetInt(so, "m_MainLightShadowsSupported", 0);
                SetInt(so, "m_AnyShadowsSupported", 0);
                SetInt(so, "m_AdditionalLightsRenderingMode", 0);
                SetInt(so, "m_AdditionalLightsPerObjectLimit", 0);
                SetInt(so, "m_AdditionalLightShadowsSupported", 0);
                SetInt(so, "m_MixedLightingSupported", 0);
                SetInt(so, "m_SupportsLightCookies", 0);
                SetInt(so, "m_ReflectionProbeAtlas", 0);
                SetInt(so, "m_SupportDataDrivenLensFlare", 0);
                SetInt(so, "m_SupportScreenSpaceLensFlare", 0);
                SetInt(so, "m_UseFastSRGBLinearConversion", 1);
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(urpAsset);
            }

            var renderer2D = AssetDatabase.LoadMainAssetAtPath(Renderer2DAssetPath);
            if (renderer2D != null)
            {
                var so = new SerializedObject(renderer2D);
                // Android 타일 기반 GPU(Adreno/Mali) 대역폭 절감
                SetInt(so, "m_UseNativeRenderPass", 1);
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(renderer2D);
            }
        }

        private static void SetInt(SerializedObject so, string propName, int value)
        {
            var prop = so.FindProperty(propName);
            if (prop != null)
            {
                if (prop.propertyType == SerializedPropertyType.Boolean)
                    prop.boolValue = value != 0;
                else
                    prop.intValue = value;
            }
        }

        [MenuItem("Tools/Optimize SumiTheme Textures")]
        public static void OptimizeSumiThemeTextures()
        {
            if (!Directory.Exists(SumiThemeFolder))
            {
                Debug.LogWarning($"[AndroidBuildOptimizer] Folder not found: {SumiThemeFolder}");
                return;
            }

            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { SumiThemeFolder });
            int processed = 0;
            int opaqueCount = 0;
            int alphaCount = 0;

            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (string guid in guids)
                {
                    string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                    if (string.IsNullOrEmpty(assetPath) || !assetPath.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase))
                        continue;

                    var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                    if (importer == null) continue;

                    bool hasAlpha = importer.DoesSourceTextureHaveAlpha();
                    if (hasAlpha) alphaCount++;
                    else opaqueCount++;

                    importer.GetSourceTextureWidthAndHeight(out int srcW, out int srcH);
                    int maxDim = Mathf.Max(srcW, srcH);
                    int maxTexSize = maxDim <= 256 ? 256
                        : maxDim <= 512 ? 512
                        : maxDim <= 1024 ? 1024
                        : 2048;

                    // UI Toolkit(Resources.Load<Texture2D>) 전용이므로 불필요한 Sprite 서브에셋·물리 메시 제거
                    importer.textureType = TextureImporterType.Default;
                    importer.mipmapEnabled = false;
                    importer.isReadable = false;
                    importer.npotScale = TextureImporterNPOTScale.None;
                    importer.alphaSource = hasAlpha
                        ? TextureImporterAlphaSource.FromInput
                        : TextureImporterAlphaSource.None;
                    importer.alphaIsTransparency = hasAlpha;
                    importer.maxTextureSize = maxTexSize;
                    importer.textureCompression = TextureImporterCompression.Compressed;
                    importer.crunchedCompression = true;
                    importer.compressionQuality = 75;

                    // Android: ASTC 6x6 (ARM64 Android 8.0+ 100% 하드웨어 지원, 고화질 + GPU 메모리 ~88% 절감)
                    SetPlatformOverride(
                        importer,
                        "Android",
                        maxTexSize,
                        TextureImporterFormat.ASTC_6x6,
                        crunched: false,
                        quality: 60);

                    // iOS: ASTC 6x6
                    SetPlatformOverride(
                        importer,
                        "iPhone",
                        maxTexSize,
                        TextureImporterFormat.ASTC_6x6,
                        crunched: false,
                        quality: 60);

                    // Standalone (Editor 미리보기용): DXT1/DXT5 Crunched
                    SetPlatformOverride(
                        importer,
                        "Standalone",
                        maxTexSize,
                        hasAlpha ? TextureImporterFormat.DXT5Crunched : TextureImporterFormat.DXT1Crunched,
                        crunched: true,
                        quality: 75);

                    importer.SaveAndReimport();
                    processed++;
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[AndroidBuildOptimizer] Optimized {processed} SumiTheme textures (Opaque={opaqueCount}, Alpha={alphaCount}).");
        }

        private static void SetPlatformOverride(
            TextureImporter importer,
            string platformName,
            int maxSize,
            TextureImporterFormat format,
            bool crunched,
            int quality)
        {
            var settings = importer.GetPlatformTextureSettings(platformName);
            settings.name = platformName;
            settings.overridden = true;
            settings.maxTextureSize = maxSize;
            settings.format = format;
            settings.textureCompression = TextureImporterCompression.Compressed;
            settings.crunchedCompression = crunched;
            settings.compressionQuality = quality;
            importer.SetPlatformTextureSettings(settings);
        }
    }
}
