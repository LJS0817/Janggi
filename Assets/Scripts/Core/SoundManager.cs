using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Janggi.AI;

namespace Janggi.Core
{
    /// <summary>
    /// 인게임 BGM (5곡 3분 심리스 루프) 및 장기말 나무 '탁!' 효과음을 관리하는 싱글톤 오디오 매니저.
    /// 별도 씬 배치 없이 최초 접근 시 자동 생성됩니다.
    /// </summary>
    public class SoundManager : MonoBehaviour
    {
        private static SoundManager _instance;
        public static SoundManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    var go = new GameObject("SoundManager");
                    _instance = go.AddComponent<SoundManager>();
                    DontDestroyOnLoad(go);
                }
                return _instance;
            }
        }

        private AudioSource _bgmSource;
        private AudioSource _sfxSource;
        private readonly Dictionary<string, AudioClip> _clipCache = new Dictionary<string, AudioClip>();
        private string _currentBgmPath;
        private Coroutine _fadeCoroutine;

        private const float DefaultBgmVolume = 0.25f;
        private const float DefaultSfxVolume = 0.85f;

        private const string BgmLobbyPath  = "Audio/BGM/bgm_01_hanji_dawn";
        private const string BgmEasyPath   = "Audio/BGM/bgm_02_bamboo_breeze";
        private const string BgmNormalPath = "Audio/BGM/bgm_03_ink_mountain";
        private const string BgmHardPath   = "Audio/BGM/bgm_04_moonlit_palace";
        private const string BgmHellPath   = "Audio/BGM/bgm_05_crimson_calm";

        private const string SfxPieceWoodPath        = "Audio/SFX/sfx_piece_wood";
        private const string SfxPieceCaptureWoodPath = "Audio/SFX/sfx_piece_capture_wood";
        private const string SfxUiClickPath          = "Audio/SFX/sfx_ui_click";

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            DontDestroyOnLoad(gameObject);

            _bgmSource = gameObject.AddComponent<AudioSource>();
            _bgmSource.loop = true;
            _bgmSource.playOnAwake = false;
            _bgmSource.volume = DefaultBgmVolume;

            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.loop = false;
            _sfxSource.playOnAwake = false;
            _sfxSource.volume = DefaultSfxVolume;
        }

        public void PlayLobbyBgm()
        {
            PlayBgm(BgmLobbyPath);
        }

        public void PlayGameBgm(AIDifficulty difficulty)
        {
            string path = difficulty switch
            {
                AIDifficulty.Easy   => BgmEasyPath,
                AIDifficulty.Normal => BgmNormalPath,
                AIDifficulty.Hard   => BgmHardPath,
                AIDifficulty.Hell   => BgmHellPath,
                _                   => BgmNormalPath
            };
            PlayBgm(path);
        }

        public void PlayBgm(string resourcePath, float fadeSeconds = 0.6f)
        {
            if (_currentBgmPath == resourcePath && _bgmSource != null && _bgmSource.isPlaying)
                return;

            var clip = LoadClip(resourcePath);
            if (clip == null) return;

            _currentBgmPath = resourcePath;
            if (_fadeCoroutine != null) StopCoroutine(_fadeCoroutine);
            _fadeCoroutine = StartCoroutine(CrossfadeBgmCoroutine(clip, fadeSeconds));
        }

        private IEnumerator CrossfadeBgmCoroutine(AudioClip nextClip, float duration)
        {
            float half = Mathf.Max(0.05f, duration * 0.5f);
            if (_bgmSource.isPlaying)
            {
                float startVol = _bgmSource.volume;
                for (float t = 0f; t < half; t += Time.unscaledDeltaTime)
                {
                    _bgmSource.volume = Mathf.Lerp(startVol, 0f, t / half);
                    yield return null;
                }
            }

            _bgmSource.clip = nextClip;
            _bgmSource.volume = 0f;
            _bgmSource.Play();

            for (float t = 0f; t < half; t += Time.unscaledDeltaTime)
            {
                _bgmSource.volume = Mathf.Lerp(0f, DefaultBgmVolume, t / half);
                yield return null;
            }
            _bgmSource.volume = DefaultBgmVolume;
            _fadeCoroutine = null;
        }

        /// <summary>
        /// 장기말 소환 시 나무 '탁!' 소리 재생
        /// </summary>
        public void PlayPieceSummon()
        {
            PlaySfxWithJitter(SfxPieceWoodPath, 0.96f, 1.04f, 0.78f);
        }

        /// <summary>
        /// 장기말 이동 시 나무 '탁!' 소리 재생
        /// </summary>
        public void PlayPieceMove()
        {
            PlaySfxWithJitter(SfxPieceWoodPath, 0.94f, 1.05f, 0.85f);
        }

        /// <summary>
        /// 상대 장기말 포획 시 묵직한 나무 '딱-탁!' 소리 재생
        /// </summary>
        public void PlayPieceCapture()
        {
            var clip = LoadClip(SfxPieceCaptureWoodPath) ?? LoadClip(SfxPieceWoodPath);
            if (clip == null || _sfxSource == null) return;
            _sfxSource.pitch = Random.Range(0.95f, 1.02f);
            _sfxSource.PlayOneShot(clip, DefaultSfxVolume * 1.0f);
        }

        /// <summary>
        /// UI 선택 클릭 소리 재생
        /// </summary>
        public void PlayUiClick()
        {
            PlaySfxWithJitter(SfxUiClickPath, 0.97f, 1.03f, 0.55f);
        }

        private void PlaySfxWithJitter(string resourcePath, float minPitch, float maxPitch, float volumeScale)
        {
            var clip = LoadClip(resourcePath);
            if (clip == null || _sfxSource == null) return;
            _sfxSource.pitch = Random.Range(minPitch, maxPitch);
            _sfxSource.PlayOneShot(clip, DefaultSfxVolume * volumeScale);
        }

        private AudioClip LoadClip(string resourcePath)
        {
            if (_clipCache.TryGetValue(resourcePath, out var cached) && cached != null)
                return cached;

            var clip = Resources.Load<AudioClip>(resourcePath);
            if (clip != null)
                _clipCache[resourcePath] = clip;
            return clip;
        }
    }
}
