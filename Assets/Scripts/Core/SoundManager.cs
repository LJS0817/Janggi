using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Janggi.AI;

namespace Janggi.Core
{
    /// <summary>
    /// 인게임 BGM (Resources/Audio/BGM 전곡 셔플 플레이리스트 순차 반복) 및 장기말 나무 '탁!' 효과음을 관리하는 싱글톤 오디오 매니저.
    /// 별도 씬 배치 없이 최초 접근 시 자동 생성됩니다.
    /// </summary>
    public class SoundManager : MonoBehaviour
    {
        private static SoundManager _instance;
        public static bool HasInstance => _instance != null;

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

        private const string SoundPrefKey = "Janggi_SoundEnabled";
        private const string BgmFolderResourcePath = "Audio/BGM";

        public bool IsSoundEnabled { get; private set; } = true;
        public event System.Action<bool> OnSoundSettingChanged;

        private AudioSource _bgmSource;
        private AudioSource _sfxSource;
        private readonly Dictionary<string, AudioClip> _clipCache = new Dictionary<string, AudioClip>();
        private readonly List<AudioClip> _playlist = new List<AudioClip>();
        private int _currentTrackIndex = 0;
        private bool _playlistInitialized = false;
        private bool _isAppPaused = false;
        private Coroutine _fadeCoroutine;

        private const float DefaultBgmVolume = 0.05f;
        private const float DefaultSfxVolume = 0.85f;

        private const string SfxPieceWoodPath        = "Audio/SFX/sfx_piece_wood";
        private const string SfxPieceCaptureWoodPath = "Audio/SFX/sfx_piece_capture_wood";
        private const string SfxUiClickPath          = "Audio/SFX/sfx_ui_click";

        public IReadOnlyList<AudioClip> Playlist => _playlist;
        public int CurrentTrackIndex => _currentTrackIndex;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            DontDestroyOnLoad(gameObject);

            IsSoundEnabled = PlayerPrefs.GetInt(SoundPrefKey, 1) == 1;

            _bgmSource = gameObject.AddComponent<AudioSource>();
            _bgmSource.loop = false; // 플레이리스트 순차 진행 후 처음으로 반복
            _bgmSource.playOnAwake = false;
            _bgmSource.volume = DefaultBgmVolume;
            _bgmSource.mute = !IsSoundEnabled;

            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.loop = false;
            _sfxSource.playOnAwake = false;
            _sfxSource.volume = DefaultSfxVolume;
            _sfxSource.mute = !IsSoundEnabled;

            InitializeShuffledPlaylist();
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            _isAppPaused = pauseStatus;
        }

        private void Update()
        {
            if (!_playlistInitialized || _playlist.Count == 0) return;
            if (!IsSoundEnabled || _isAppPaused || _bgmSource == null || _fadeCoroutine != null) return;

            // 현재 곡 재생이 끝났으면 플레이리스트 다음 곡으로 이동 (마지막 곡 다음엔 0번으로 순환)
            if (!_bgmSource.isPlaying && _bgmSource.clip != null)
            {
                _currentTrackIndex = (_currentTrackIndex + 1) % _playlist.Count;
                PlayCurrentPlaylistTrack(fadeSeconds: 0.4f);
            }
        }

        private void InitializeShuffledPlaylist()
        {
            if (_playlistInitialized) return;
            _playlistInitialized = true;

            _playlist.Clear();
            var clips = Resources.LoadAll<AudioClip>(BgmFolderResourcePath);
            if (clips == null || clips.Length == 0)
            {
                Debug.LogWarning($"[SoundManager] '{BgmFolderResourcePath}' 폴더에서 BGM 클립을 찾지 못했습니다.");
                return;
            }

            _playlist.AddRange(clips);

            // Fisher-Yates 셔플로 앱 시작 시 1회 랜덤 재생목록 생성
            for (int i = _playlist.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (_playlist[i], _playlist[j]) = (_playlist[j], _playlist[i]);
            }

            _currentTrackIndex = 0;
            if (_bgmSource != null)
            {
                _bgmSource.clip = _playlist[0];
                _bgmSource.time = 0f;
            }
        }

        /// <summary>
        /// 플레이리스트가 아직 재생 중이 아니면 시작합니다.
        /// 이미 재생 중이면 로비/난이도 전환 시에도 현재 곡을 끊지 않고 그대로 유지합니다.
        /// </summary>
        public void EnsurePlaylistStarted()
        {
            if (!_playlistInitialized)
                InitializeShuffledPlaylist();

            if (_playlist.Count == 0 || _bgmSource == null) return;
            if (!IsSoundEnabled) return;
            if (_bgmSource.isPlaying || _fadeCoroutine != null) return;

            PlayCurrentPlaylistTrack(fadeSeconds: 0.5f);
        }

        public void PlayLobbyBgm()
        {
            EnsurePlaylistStarted();
        }

        public void PlayGameBgm(AIDifficulty difficulty)
        {
            EnsurePlaylistStarted();
        }

        public void ToggleSound()
        {
            SetSoundEnabled(!IsSoundEnabled);
        }

        public void SetSoundEnabled(bool enabled)
        {
            if (IsSoundEnabled == enabled) return;

            IsSoundEnabled = enabled;
            PlayerPrefs.SetInt(SoundPrefKey, enabled ? 1 : 0);
            PlayerPrefs.Save();

            if (_bgmSource != null) _bgmSource.mute = !enabled;
            if (_sfxSource != null) _sfxSource.mute = !enabled;

            if (!enabled)
            {
                if (_fadeCoroutine != null)
                {
                    StopCoroutine(_fadeCoroutine);
                    _fadeCoroutine = null;
                }
                if (_bgmSource != null)
                {
                    _bgmSource.Stop();
                    _bgmSource.time = 0f;
                }
            }
            else
            {
                PlayUiClick();
                if (!_playlistInitialized)
                    InitializeShuffledPlaylist();

                if (_playlist.Count > 0 && _bgmSource != null)
                {
                    // 다시 켜면 현재 곡을 처음(0초)부터 재생
                    PlayCurrentPlaylistTrack(fadeSeconds: 0.4f);
                }
            }

            OnSoundSettingChanged?.Invoke(enabled);
        }

        private void PlayCurrentPlaylistTrack(float fadeSeconds)
        {
            if (_playlist.Count == 0 || _bgmSource == null) return;

            var clip = _playlist[_currentTrackIndex];
            if (clip == null) return;

            if (_fadeCoroutine != null)
            {
                StopCoroutine(_fadeCoroutine);
                _fadeCoroutine = null;
            }

            _bgmSource.Stop();
            _bgmSource.clip = clip;
            _bgmSource.time = 0f;

            if (!IsSoundEnabled) return;

            _fadeCoroutine = StartCoroutine(FadeInTrackCoroutine(fadeSeconds));
        }

        private IEnumerator FadeInTrackCoroutine(float duration)
        {
            float d = Mathf.Max(0.05f, duration);
            _bgmSource.volume = 0f;
            _bgmSource.Play();

            for (float t = 0f; t < d; t += Time.unscaledDeltaTime)
            {
                _bgmSource.volume = Mathf.Lerp(0f, DefaultBgmVolume, t / d);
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
            PlaySfxWithJitter(SfxPieceWoodPath, 0.96f, 1.04f, 0.90f);
        }

        /// <summary>
        /// 장기말 이동 시 나무 '탁!' 소리 재생
        /// </summary>
        public void PlayPieceMove()
        {
            PlaySfxWithJitter(SfxPieceWoodPath, 0.93f, 1.03f, 0.95f);
        }

        /// <summary>
        /// 상대 장기말 포획 시 더 묵직한 나무 '딱-탁!' 소리 재생
        /// </summary>
        public void PlayPieceCapture()
        {
            PlaySfxWithJitter(SfxPieceCaptureWoodPath, 0.96f, 1.03f, 1.0f);
        }

        /// <summary>
        /// UI 버튼 클릭 시 가벼운 클릭음 재생
        /// </summary>
        public void PlayUiClick()
        {
            PlaySfxWithJitter(SfxUiClickPath, 0.97f, 1.03f, 0.65f);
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
