using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using Janggi.Core;
using Janggi.AI;

namespace Janggi.UI
{
    public enum CalloutType
    {
        Check,  // 장군 (將軍)
        Escape  // 멍군 (應將)
    }

    /// <summary>
    /// UI Toolkit 기반 장기판 UI 컨트롤러 (수묵 사계절 화첩 테마).
    /// 기존 게임 시스템(GameManager / Board / PlayerState / AI)을 100% 유지하면서
    /// docs/design 확정 이미지 디자인 및 4계절 난이도 테마를 렌더링합니다.
    /// </summary>
    public class BoardUIController
    {
        private const float BoardAspectRatio = 9f / 10f;
        private const float PieceFontRatio = 0.044f;
        private const float GameBgFullOpacity = 0.62f;

        private readonly VisualElement _root;
        private readonly VisualElement _mainMenuScreen;
        private readonly VisualElement _gamePlayScreen;

        // ── 메인 메뉴 요소 (_17) ──
        private readonly VisualElement _menuHeaderBg;
        private readonly Label _menuSubtitle;
        private readonly Button _btnSoundToggle;
        private readonly VisualElement _btnSoundBg;
        private readonly Label _btnSoundLabel;
        private readonly Button _btnHapticToggle;
        private readonly VisualElement _btnHapticBg;
        private readonly Label _btnHapticLabel;
        private readonly Button _btnLanguageToggle;
        private readonly VisualElement _btnLanguageBg;
        private readonly Label _btnLanguageLabel;

        private readonly VisualElement _heroArtworkImg;
        private readonly Label _heroSeasonHanja;
        private readonly Label _heroSeasonLabel;
        private readonly VisualElement _heroStripBg;
        private readonly Label _menuTitleSub;
        private readonly Label _heroDesc;
        private readonly VisualElement _heroBadgePiece;
        private readonly Label _heroBadgeText;

        private readonly Label _menuDiffSectionTitle;
        private readonly Label _selectedDiffSummary;
        private readonly VisualElement _diffPanelBg;
        private readonly Dictionary<AIDifficulty, DiffRowRefs> _diffRows = new Dictionary<AIDifficulty, DiffRowRefs>();

        private readonly Label _specLabelTheme;
        private readonly Label _specThemeName;
        private readonly Label _specLabelAi;
        private readonly Label _specAiStyle;
        private readonly Label _specLabelPower;

        private readonly Button _btnOpenRules;
        private readonly VisualElement _btnRulesBg;
        private readonly Label _btnOpenRulesLabel;
        private readonly Button _btnStartGame;
        private readonly VisualElement _btnStartBg;
        private readonly Label _btnStartGameLabel;

        // ── 인게임 배경 / 헤더 / 패널 요소 (_1 ~ _12, _22 ~ _25) ──
        private readonly VisualElement _gameBgFull;
        private readonly VisualElement _headerBg;
        private readonly Label _headerSeal;
        private readonly Label _gameTitle;
        private readonly Button _btnPause;
        private readonly VisualElement _btnPauseBg;
        private readonly Label _btnPauseLabel;

        private readonly VisualElement _hanPanelBg;
        private readonly VisualElement _hanAvatar;
        private readonly Label _hanSideLabel;
        private readonly VisualElement _hanCostBg;
        private readonly Label _hanCostLabel;
        private readonly VisualElement _hanFieldBg;
        private readonly Label _hanFieldCostLabel;
        private readonly VisualElement _hanHandContainer;

        private readonly VisualElement _choPanelBg;
        private readonly Label _choSideLabel;
        private readonly VisualElement _choCostBg;
        private readonly Label _choCostLabel;
        private readonly VisualElement _choFieldBg;
        private readonly Label _choFieldCostLabel;
        private readonly VisualElement _choHandContainer;

        private readonly Button _btnAdChance;
        private readonly VisualElement _btnAdBg;
        private readonly Label _btnAdLabel;
        private readonly Button _btnDiscardMode;
        private readonly VisualElement _btnDiscardBg;
        private readonly Label _btnDiscardLabel;
        private readonly Button _btnPassTurn;
        private readonly VisualElement _btnPassBg;
        private readonly Label _btnPassLabel;

        // ── 보드 & 기물 & 배너 ──
        private readonly VisualElement _boardArea;
        private readonly VisualElement _boardContainer;
        private readonly VisualElement _boardBackdropClip;
        private readonly VisualElement _boardBackdropImg;
        private readonly VisualElement _gridBackground;
        private readonly VisualElement _intersectionsGrid;
        private readonly VisualElement _pieceLayer;
        private readonly VisualElement _hintOverlayLayer;
        private readonly VisualElement _dangerVignette;
        private JanggiGridElement _gridRenderer;

        private readonly VisualElement _calloutBanner;
        private readonly VisualElement _calloutBg;
        private readonly Label _calloutHanja;
        private readonly Label _calloutSubtitle;
        private IVisualElementScheduledItem _hideCalloutSchedule;

        // ── 토스트 (docs/notice 난이도별 4종 × 초/한 이미지 배너) ──
        private readonly VisualElement _statusToast;
        private readonly VisualElement _statusToastBg;
        private readonly Label _statusToastBadge;
        private readonly Label _statusToastLabel;
        private IVisualElementScheduledItem _hideToastSchedule;
        private PlayerSide _lastToastSide = PlayerSide.Cho;
        private bool _hasAppliedToastTheme = false;
        private static readonly string[] s_BracketCornerClasses = { "bracket-tl", "bracket-tr", "bracket-bl", "bracket-br" };

        private AIDifficulty _appliedToastDifficulty;
        private PlayerSide _appliedToastSide;
        private bool _isShowingTemporaryStatus = false;

        // ── 게임 오버 인라인 결과창 (_13 ~ _16) ──
        private readonly VisualElement _gameOverInlineArea;
        private readonly VisualElement _resultCardBg;
        private readonly Label _inlineModalTitle;
        private readonly Label _inlineModalBadge;
        private readonly VisualElement _inlineReviewSection;
        private readonly Label _inlineReviewDesc;
        private readonly Label _statLabelDifficulty;
        private readonly Label _statDifficulty;
        private readonly Label _statLabelTurns;
        private readonly Label _statTurns;
        private readonly Label _statLabelCaptures;
        private readonly Label _statCaptures;
        private readonly Label _statLabelSummons;
        private readonly Label _statSummons;
        private readonly Button _btnModalRestart;
        private readonly VisualElement _btnModalRestartBg;
        private readonly Label _btnModalRestartLabel;
        private readonly Button _btnModalMenu;

        // ── 모달 (규칙 / 일시정지 / 광고 로딩) ──
        private readonly VisualElement _ruleGuideModal;
        private readonly VisualElement _ruleHeaderBg;
        private readonly VisualElement _ruleBodyBg;
        private readonly Label _ruleModalTitle;
        private readonly Label _rule1Title;
        private readonly Label _rule1Desc;
        private readonly Label _rule2Title;
        private readonly Label _rule2Desc;
        private readonly Label _rule3Title;
        private readonly Label _rule3Desc;
        private readonly Label _rule4Title;
        private readonly Label _rule4Desc;
        private readonly Label _rule5Title;
        private readonly Label _rule5Desc;
        private readonly Button _btnCloseRules;
        private readonly VisualElement _btnCloseRulesBg;
        private readonly Label _btnCloseRulesLabel;

        private readonly VisualElement _pauseModal;
        private readonly VisualElement _pauseHeaderBg;
        private readonly VisualElement _pauseBodyBg;
        private readonly Label _pauseModalTitle;
        private readonly Button _btnContinue;
        private readonly VisualElement _btnContinueBg;
        private readonly Label _btnContinueLabel;
        private readonly Button _btnDifficulty;
        private readonly Button _btnHeaderSound;
        private readonly Button _btnHeaderHaptic;
        private readonly Button _btnHeaderLanguage;
        private readonly Button _btnNewGame;
        private readonly Button _btnGotoMenu;

        private readonly VisualElement _adLoadingOverlay;
        private readonly VisualElement _adLoadingBg;
        private readonly VisualElement _adSpinnerArc;
        private readonly Label _adSpinnerHanja;
        private readonly Label _adLoadingText;
        private readonly Label _adLoadingSub;
        private IVisualElementScheduledItem _adSpinnerSchedule;
        private float _adSpinnerAngle = 0f;

        // ── 런타임 보드 요소 및 상태 ──
        private readonly VisualElement[,] _intersectionElements;
        private readonly Dictionary<Piece, VisualElement> _pieceElements = new Dictionary<Piece, VisualElement>();
        private readonly Dictionary<Piece, BoardPosition> _pieceLastPositions = new Dictionary<Piece, BoardPosition>();
        private readonly List<HandCardSlotRefs> _choHandSlots = new List<HandCardSlotRefs>(4);
        private readonly List<HandCardSlotRefs> _hanHandSlots = new List<HandCardSlotRefs>(4);

        private Board _board;
        private PlayerState _choState;
        private PlayerState _hanState;
        private PlayerSide _currentTurn;
        private bool _isInteractive = true;
        private AIDifficulty _selectedDifficulty = AIDifficulty.Normal;

        // 마지막 게임 오버 상태 (언어 전환 시 즉시 갱신)
        private bool _isModalShown = false;
        private bool _lastModalIsWin;
        private bool _lastModalIsDraw;
        private AIDifficulty _lastModalDiff;
        private int _lastModalTurns;
        private int _lastModalCaptures;
        private int _lastModalSummons;
        private BoardReviewData _lastReviewData;

        // 선택 및 하이라이트 상태
        private Piece _selectedPiece;
        private List<BoardPosition> _highlightedMoves;
        private BoardPosition? _lastMoveFrom;
        private BoardPosition? _lastMoveTo;

        private int _selectedHandCardIndex = -1;
        private List<BoardPosition> _highlightedSpawnPositions;
        private bool _isDiscardMode = false;
        private bool _isEliminateMode = false;
        private List<BoardPosition> _eliminateTargets;
        private bool _hasUsedAdChance = false;
        private float _cachedBoardWidth = 0f;
        private bool _hasAppliedTheme = false;
        private AIDifficulty _appliedThemeDifficulty;
        private bool _ingameThemeDirty = true;
        private Vector4 _lastSafeAreaPadding = new Vector4(-1f, -1f, -1f, -1f);
        private Vector4 _lastBackdropRect = new Vector4(float.NaN, float.NaN, float.NaN, float.NaN);

        // 이벤트 콜백 (GameManager.cs 계약 100% 유지)
        public System.Action<Piece> OnPieceSelected;
        public System.Action<Piece, BoardPosition> OnMoveRequested;
        public System.Action<int, BoardPosition> OnSpawnRequested;
        public System.Action<int> OnDiscardRequested;
        public System.Action OnDifficultyToggled;
        public System.Action OnRestartRequested;
        public System.Action<AIDifficulty> OnStartGameRequested;
        public System.Action OnReturnToMenuRequested;
        public System.Action OnPassRequested;
        public System.Action OnAdChanceRequested;
        public System.Action<Piece> OnEliminateTargetSelected;

        private class DiffRowRefs
        {
            public VisualElement Row;
            public VisualElement PieceIcon;
            public Label Kanji;
            public Label Title;
            public Label Tag;
            public Label Desc;
        }

        private sealed class HandCardSlotRefs
        {
            public VisualElement Wrapper;
            public VisualElement Card;
            public VisualElement CardBg;
            public Label CostNum;
            public VisualElement MiniPiece;
            public VisualElement HanjaGlyph;
            public Label NameLabel;
        }

        public BoardUIController(VisualElement root)
        {
            _root = root;

            // 1. 화면 컨테이너
            _mainMenuScreen = root.Q<VisualElement>("main-menu-screen");
            _gamePlayScreen = root.Q<VisualElement>("game-play-screen");

            // 2. 메인 메뉴 바인딩
            _menuHeaderBg = root.Q<VisualElement>("menu-header-bg");
            _menuSubtitle = root.Q<Label>("menu-subtitle");
            _btnSoundToggle = root.Q<Button>("btn-sound-toggle");
            _btnSoundBg = root.Q<VisualElement>("btn-sound-bg");
            _btnSoundLabel = root.Q<Label>("btn-sound-label");
            _btnHapticToggle = root.Q<Button>("btn-haptic-toggle");
            _btnHapticBg = root.Q<VisualElement>("btn-haptic-bg");
            _btnHapticLabel = root.Q<Label>("btn-haptic-label");
            _btnLanguageToggle = root.Q<Button>("btn-language-toggle");
            _btnLanguageBg = root.Q<VisualElement>("btn-language-bg");
            _btnLanguageLabel = root.Q<Label>("btn-language-label");

            _heroArtworkImg = root.Q<VisualElement>("hero-artwork-img");
            _heroSeasonHanja = root.Q<Label>("hero-season-hanja");
            _heroSeasonLabel = root.Q<Label>("hero-season-label");
            _heroStripBg = root.Q<VisualElement>("hero-strip-bg");
            _menuTitleSub = root.Q<Label>("menu-title-sub");
            _heroDesc = root.Q<Label>("hero-desc");
            _heroBadgePiece = root.Q<VisualElement>("hero-badge-piece");
            _heroBadgeText = root.Q<Label>("hero-badge-text");

            _menuDiffSectionTitle = root.Q<Label>("menu-diff-section-title");
            _selectedDiffSummary = root.Q<Label>("selected-difficulty-summary");
            _diffPanelBg = root.Q<VisualElement>("diff-panel-bg");

            BindDiffRow(AIDifficulty.Easy, "easy");
            BindDiffRow(AIDifficulty.Normal, "normal");
            BindDiffRow(AIDifficulty.Hard, "hard");
            BindDiffRow(AIDifficulty.Hell, "hell");

            _specLabelTheme = root.Q<Label>("spec-label-theme");
            _specThemeName = root.Q<Label>("spec-theme-name");
            _specLabelAi = root.Q<Label>("spec-label-ai");
            _specAiStyle = root.Q<Label>("spec-ai-style");
            _specLabelPower = root.Q<Label>("spec-label-power");

            _btnOpenRules = root.Q<Button>("btn-open-rules");
            _btnRulesBg = root.Q<VisualElement>("btn-rules-bg");
            _btnOpenRulesLabel = root.Q<Label>("btn-open-rules-label");
            _btnStartGame = root.Q<Button>("btn-start-game");
            _btnStartBg = root.Q<VisualElement>("btn-start-bg");
            _btnStartGameLabel = root.Q<Label>("btn-start-game-label");

            // 3. 인게임 바인딩
            _gameBgFull = root.Q<VisualElement>("game-bg-full");
            _headerBg = root.Q<VisualElement>("header-bg");
            _headerSeal = root.Q<Label>("header-seal");
            _gameTitle = root.Q<Label>("game-title");
            _btnPause = root.Q<Button>("btn-pause");
            _btnPauseBg = root.Q<VisualElement>("btn-pause-bg");
            _btnPauseLabel = root.Q<Label>("btn-pause-label");

            _hanPanelBg = root.Q<VisualElement>("han-panel-bg");
            _hanAvatar = root.Q<VisualElement>("han-avatar");
            _hanSideLabel = root.Q<Label>("han-side-label");
            _hanCostBg = root.Q<VisualElement>("han-cost-bg");
            _hanCostLabel = root.Q<Label>("han-cost-label");
            _hanFieldBg = root.Q<VisualElement>("han-field-bg");
            _hanFieldCostLabel = root.Q<Label>("han-field-cost-label");
            _hanHandContainer = root.Q<VisualElement>("han-hand-container");

            _choPanelBg = root.Q<VisualElement>("cho-panel-bg");
            _choSideLabel = root.Q<Label>("cho-side-label");
            _choCostBg = root.Q<VisualElement>("cho-cost-bg");
            _choCostLabel = root.Q<Label>("cho-cost-label");
            _choFieldBg = root.Q<VisualElement>("cho-field-bg");
            _choFieldCostLabel = root.Q<Label>("cho-field-cost-label");
            _choHandContainer = root.Q<VisualElement>("cho-hand-container");

            _btnAdChance = root.Q<Button>("btn-ad-chance");
            _btnAdBg = root.Q<VisualElement>("btn-ad-bg");
            _btnAdLabel = root.Q<Label>("btn-ad-label");
            _btnDiscardMode = root.Q<Button>("btn-discard-mode");
            _btnDiscardBg = root.Q<VisualElement>("btn-discard-bg");
            _btnDiscardLabel = root.Q<Label>("btn-discard-label");
            _btnPassTurn = root.Q<Button>("btn-pass-turn");
            _btnPassBg = root.Q<VisualElement>("btn-pass-bg");
            _btnPassLabel = root.Q<Label>("btn-pass-label");

            _boardArea = root.Q<VisualElement>("board-area");
            _boardContainer = root.Q<VisualElement>("board-container");
            _boardBackdropClip = root.Q<VisualElement>("board-backdrop-clip");
            _boardBackdropImg = root.Q<VisualElement>("board-backdrop-img");
            _gridBackground = root.Q<VisualElement>("grid-background");
            _intersectionsGrid = root.Q<VisualElement>("intersections-grid");
            _pieceLayer = root.Q<VisualElement>("piece-layer");
            if (_pieceLayer != null) _pieceLayer.pickingMode = PickingMode.Ignore;
            _hintOverlayLayer = root.Q<VisualElement>("hint-overlay-layer");
            if (_hintOverlayLayer != null) _hintOverlayLayer.pickingMode = PickingMode.Ignore;
            _dangerVignette = root.Q<VisualElement>("danger-vignette");
            if (_dangerVignette != null) _dangerVignette.pickingMode = PickingMode.Ignore;

            _calloutBanner = root.Q<VisualElement>("callout-banner");
            _calloutBg = root.Q<VisualElement>("callout-bg");
            _calloutHanja = root.Q<Label>("callout-hanja");
            _calloutSubtitle = root.Q<Label>("callout-subtitle");

            _statusToast = root.Q<VisualElement>("status-toast");
            _statusToastBg = root.Q<VisualElement>("status-toast-bg");
            _statusToastBadge = root.Q<Label>("status-toast-badge");
            _statusToastLabel = root.Q<Label>("status-toast-label");

            // 4. 게임 오버 인라인 결과창
            _gameOverInlineArea = root.Q<VisualElement>("game-over-inline-area");
            _resultCardBg = root.Q<VisualElement>("result-card-bg");
            _inlineModalTitle = root.Q<Label>("inline-modal-title");
            _inlineModalBadge = root.Q<Label>("inline-modal-badge");
            _inlineReviewSection = root.Q<VisualElement>("inline-review-section");
            _inlineReviewDesc = root.Q<Label>("inline-review-desc");
            _statLabelDifficulty = root.Q<Label>("stat-label-difficulty");
            _statDifficulty = root.Q<Label>("stat-difficulty");
            _statLabelTurns = root.Q<Label>("stat-label-turns");
            _statTurns = root.Q<Label>("stat-turns");
            _statLabelCaptures = root.Q<Label>("stat-label-captures");
            _statCaptures = root.Q<Label>("stat-captures");
            _statLabelSummons = root.Q<Label>("stat-label-summons");
            _statSummons = root.Q<Label>("stat-summons");
            _btnModalRestart = root.Q<Button>("btn-modal-restart");
            _btnModalRestartBg = root.Q<VisualElement>("btn-modal-restart-bg");
            _btnModalRestartLabel = root.Q<Label>("btn-modal-restart-label");
            _btnModalMenu = root.Q<Button>("btn-modal-menu");

            // 5. 모달 바인딩
            _ruleGuideModal = root.Q<VisualElement>("rule-guide-modal");
            _ruleHeaderBg = root.Q<VisualElement>("rule-header-bg");
            _ruleBodyBg = root.Q<VisualElement>("rule-body-bg");
            _ruleModalTitle = root.Q<Label>("rule-modal-title");
            _rule1Title = root.Q<Label>("rule-1-title");
            _rule1Desc = root.Q<Label>("rule-1-desc");
            _rule2Title = root.Q<Label>("rule-2-title");
            _rule2Desc = root.Q<Label>("rule-2-desc");
            _rule3Title = root.Q<Label>("rule-3-title");
            _rule3Desc = root.Q<Label>("rule-3-desc");
            _rule4Title = root.Q<Label>("rule-4-title");
            _rule4Desc = root.Q<Label>("rule-4-desc");
            _rule5Title = root.Q<Label>("rule-5-title");
            _rule5Desc = root.Q<Label>("rule-5-desc");
            _btnCloseRules = root.Q<Button>("btn-close-rules");
            _btnCloseRulesBg = root.Q<VisualElement>("btn-close-rules-bg");
            _btnCloseRulesLabel = root.Q<Label>("btn-close-rules-label");

            _pauseModal = root.Q<VisualElement>("pause-modal");
            _pauseHeaderBg = root.Q<VisualElement>("pause-header-bg");
            _pauseBodyBg = root.Q<VisualElement>("pause-body-bg");
            _pauseModalTitle = root.Q<Label>("pause-modal-title");
            _btnContinue = root.Q<Button>("btn-continue");
            _btnContinueBg = root.Q<VisualElement>("btn-continue-bg");
            _btnContinueLabel = root.Q<Label>("btn-continue-label");
            _btnDifficulty = root.Q<Button>("btn-difficulty");
            _btnHeaderSound = root.Q<Button>("btn-header-sound");
            _btnHeaderHaptic = root.Q<Button>("btn-header-haptic");
            _btnHeaderLanguage = root.Q<Button>("btn-header-language");
            _btnNewGame = root.Q<Button>("btn-new-game");
            _btnGotoMenu = root.Q<Button>("btn-goto-menu");

            _adLoadingOverlay = root.Q<VisualElement>("ad-loading-overlay");
            _adLoadingBg = root.Q<VisualElement>("ad-loading-bg");
            _adSpinnerArc = root.Q<VisualElement>("ad-spinner-arc");
            _adSpinnerHanja = root.Q<Label>("ad-spinner-hanja");
            _adLoadingText = root.Q<Label>("ad-loading-text");
            _adLoadingSub = root.Q<Label>("ad-loading-sub");

            _intersectionElements = new VisualElement[BoardPosition.MaxCol, BoardPosition.MaxRow];
            _highlightedMoves = new List<BoardPosition>();
            _highlightedSpawnPositions = new List<BoardPosition>();
            _eliminateTargets = new List<BoardPosition>();

            BuildGridLines();
            BuildGrid();
            SetupButtons();
            SetupMainMenu();

            // 테마와 무관한 고정 UI 텍스처는 초기화 시 1회만 바인딩
            SumiThemeAssets.ApplyBackground(_btnRulesBg, SumiThemeAssets.GetBg("ui_btn_rules_brush"));
            SumiThemeAssets.ApplyBackground(_btnSoundBg, SumiThemeAssets.GetBg("ui_btn_pause"));
            SumiThemeAssets.ApplyBackground(_btnHapticBg, SumiThemeAssets.GetBg("ui_btn_pause"));
            SumiThemeAssets.ApplyBackground(_btnLanguageBg, SumiThemeAssets.GetBg("ui_pill_metric"));

            ApplyLocalization();
            LocalizationManager.OnLanguageChanged += ApplyLocalization;
            MobileHapticManager.Instance.OnHapticSettingChanged += OnHapticSettingChanged;
            SoundManager.Instance.OnSoundSettingChanged += OnSoundSettingChanged;
            ApplyDifficultyTheme(_selectedDifficulty);

            if (_boardArea != null)
            {
                _boardArea.RegisterCallback<GeometryChangedEvent>(OnBoardAreaGeometryChanged);
            }
            if (_gameBgFull != null)
            {
                _gameBgFull.RegisterCallback<GeometryChangedEvent>(OnBackdropGeometryChanged);
            }
            if (_boardBackdropClip != null)
            {
                _boardBackdropClip.RegisterCallback<GeometryChangedEvent>(OnBackdropGeometryChanged);
            }

            ApplySafeArea();
            _root.RegisterCallback<GeometryChangedEvent>(OnRootGeometryChanged);
            _root.RegisterCallback<ClickEvent>(OnGlobalUiClick, TrickleDown.TrickleDown);
        }

        private void OnGlobalUiClick(ClickEvent evt)
        {
            var el = evt.target as VisualElement;
            while (el != null && el != _root)
            {
                if (el is Button btn)
                {
                    if (!btn.enabledInHierarchy) return;
                    if (btn.name == "btn-sound-toggle" || btn.name == "btn-header-sound") return;
                    SoundManager.Instance.PlayUiClick();
                    return;
                }

                if (el.ClassListContains("diff-row") || el.ClassListContains("hand-card"))
                {
                    if (!el.enabledInHierarchy || el.ClassListContains("hand-card--disabled")) return;
                    SoundManager.Instance.PlayUiClick();
                    return;
                }

                el = el.parent;
            }
        }

        private void BindDiffRow(AIDifficulty diff, string key)
        {
            var refs = new DiffRowRefs
            {
                Row = _root.Q<VisualElement>($"diff-card-{key}"),
                PieceIcon = _root.Q<VisualElement>($"diff-{key}-piece"),
                Kanji = _root.Q<Label>($"diff-{key}-kanji"),
                Title = _root.Q<Label>($"diff-{key}-title"),
                Tag = _root.Q<Label>($"diff-{key}-tag"),
                Desc = _root.Q<Label>($"diff-{key}-desc")
            };
            _diffRows[diff] = refs;
        }

        private void OnRootGeometryChanged(GeometryChangedEvent evt)
        {
            ApplySafeArea();
        }

        private void BuildGridLines()
        {
            if (_gridBackground == null) return;
            _gridBackground.Clear();
            _gridRenderer = new JanggiGridElement();
            _gridRenderer.SetGridColor(SumiThemeAssets.GetMeta(_selectedDifficulty).GridStrokeColor);
            _gridBackground.Add(_gridRenderer);
        }

        private void SetupButtons()
        {
            if (_btnDiscardMode != null)
            {
                _btnDiscardMode.clicked += ToggleDiscardMode;
            }

            if (_btnPassTurn != null)
            {
                _btnPassTurn.clicked += () => OnPassRequested?.Invoke();
            }

            if (_btnAdChance != null)
            {
                _btnAdChance.RegisterCallback<PointerDownEvent>(evt =>
                {
                    if (_btnAdChance.enabledSelf)
                    {
                        OnAdChanceRequested?.Invoke();
                        evt.StopPropagation();
                    }
                }, TrickleDown.TrickleDown);
            }

            if (_btnDifficulty != null)
            {
                _btnDifficulty.clicked += () => OnDifficultyToggled?.Invoke();
            }

            if (_btnHeaderSound != null)
            {
                _btnHeaderSound.clicked += () =>
                {
                    SoundManager.Instance.ToggleSound();
                    UpdateSoundButtonUI();
                };
            }

            if (_btnHeaderHaptic != null)
            {
                _btnHeaderHaptic.clicked += () =>
                {
                    MobileHapticManager.Instance.ToggleHaptic();
                    UpdateHapticButtonUI();
                };
            }

            if (_btnHeaderLanguage != null)
            {
                _btnHeaderLanguage.clicked += () => LocalizationManager.ToggleLanguage();
            }

            if (_btnNewGame != null)
            {
                _btnNewGame.clicked += () =>
                {
                    if (_pauseModal != null) _pauseModal.style.display = DisplayStyle.None;
                    OnRestartRequested?.Invoke();
                };
            }

            if (_btnGotoMenu != null)
            {
                _btnGotoMenu.clicked += () =>
                {
                    if (_pauseModal != null) _pauseModal.style.display = DisplayStyle.None;
                    OnReturnToMenuRequested?.Invoke();
                };
            }

            if (_btnModalRestart != null)
            {
                _btnModalRestart.clicked += () =>
                {
                    HideGameOverModal();
                    OnRestartRequested?.Invoke();
                };
            }

            if (_btnModalMenu != null)
            {
                _btnModalMenu.clicked += () =>
                {
                    HideGameOverModal();
                    OnReturnToMenuRequested?.Invoke();
                };
            }

            if (_btnPause != null)
            {
                _btnPause.clicked += () =>
                {
                    if (_pauseModal != null) _pauseModal.style.display = DisplayStyle.Flex;
                };
            }

            if (_btnContinue != null)
            {
                _btnContinue.clicked += () =>
                {
                    if (_pauseModal != null) _pauseModal.style.display = DisplayStyle.None;
                };
            }

            // 모달 바깥 어두운 영역 클릭 시 닫기
            if (_pauseModal != null)
            {
                _pauseModal.RegisterCallback<ClickEvent>(evt =>
                {
                    if (evt.target == _pauseModal)
                    {
                        _pauseModal.style.display = DisplayStyle.None;
                    }
                });
            }

            if (_ruleGuideModal != null)
            {
                _ruleGuideModal.RegisterCallback<ClickEvent>(evt =>
                {
                    if (evt.target == _ruleGuideModal)
                    {
                        _ruleGuideModal.style.display = DisplayStyle.None;
                    }
                });
            }
        }

        private void SetupMainMenu()
        {
            foreach (var kvp in _diffRows)
            {
                AIDifficulty diff = kvp.Key;
                kvp.Value.Row?.RegisterCallback<ClickEvent>(evt => SelectDifficulty(diff));
            }

            if (_btnStartGame != null)
            {
                _btnStartGame.clicked += () => OnStartGameRequested?.Invoke(_selectedDifficulty);
            }

            if (_btnOpenRules != null)
            {
                _btnOpenRules.clicked += () =>
                {
                    if (_ruleGuideModal != null) _ruleGuideModal.style.display = DisplayStyle.Flex;
                };
            }

            if (_btnLanguageToggle != null)
            {
                _btnLanguageToggle.clicked += () => LocalizationManager.ToggleLanguage();
            }

            if (_btnSoundToggle != null)
            {
                _btnSoundToggle.clicked += () =>
                {
                    SoundManager.Instance.ToggleSound();
                    UpdateSoundButtonUI();
                };
            }

            if (_btnHapticToggle != null)
            {
                _btnHapticToggle.clicked += () =>
                {
                    MobileHapticManager.Instance.ToggleHaptic();
                    UpdateHapticButtonUI();
                };
            }

            if (_btnCloseRules != null)
            {
                _btnCloseRules.clicked += () =>
                {
                    if (_ruleGuideModal != null) _ruleGuideModal.style.display = DisplayStyle.None;
                };
            }

            SelectDifficulty(_selectedDifficulty);
        }

        private void OnHapticSettingChanged(bool _)
        {
            UpdateHapticButtonUI();
        }

        private void OnSoundSettingChanged(bool _)
        {
            UpdateSoundButtonUI();
        }

        public void UpdateSoundButtonUI()
        {
            bool isEnabled = SoundManager.HasInstance
                ? SoundManager.Instance.IsSoundEnabled
                : (SoundManager.Instance?.IsSoundEnabled ?? true);
            string key = isEnabled ? "Btn_Sound_On" : "Btn_Sound_Off";
            string soundText = LocalizationManager.Get(key);
            if (string.IsNullOrEmpty(soundText) || soundText == key)
            {
                bool isKo = LocalizationManager.CurrentLanguage == Language.Korean;
                soundText = isEnabled
                    ? (isKo ? "소리: 켜짐" : "Sound: ON")
                    : (isKo ? "소리: 꺼짐" : "Sound: OFF");
            }
            SetButtonLabel(_btnSoundToggle, _btnSoundLabel, soundText);
            if (_btnHeaderSound != null && _btnHeaderSound.panel != null)
            {
                _btnHeaderSound.text = soundText;
            }
        }

        public void UpdateHapticButtonUI()
        {
            bool isEnabled = MobileHapticManager.HasInstance
                ? MobileHapticManager.Instance.IsHapticEnabled
                : (MobileHapticManager.Instance?.IsHapticEnabled ?? true);
            string hapticText = isEnabled ? LocalizationManager.Get("Btn_Haptic_On") : LocalizationManager.Get("Btn_Haptic_Off");
            SetButtonLabel(_btnHapticToggle, _btnHapticLabel, hapticText);
            if (_btnHeaderHaptic != null && _btnHeaderHaptic.panel != null)
            {
                _btnHeaderHaptic.text = hapticText;
            }
        }

        public void Dispose()
        {
            LocalizationManager.OnLanguageChanged -= ApplyLocalization;
            if (MobileHapticManager.HasInstance)
            {
                MobileHapticManager.Instance.OnHapticSettingChanged -= OnHapticSettingChanged;
            }
            if (SoundManager.HasInstance)
            {
                SoundManager.Instance.OnSoundSettingChanged -= OnSoundSettingChanged;
            }

            _hideCalloutSchedule?.Pause();
            _hideToastSchedule?.Pause();
            _adSpinnerSchedule?.Pause();

            if (_root != null)
            {
                _root.UnregisterCallback<ClickEvent>(OnGlobalUiClick, TrickleDown.TrickleDown);
            }
            if (_boardArea != null)
            {
                _boardArea.UnregisterCallback<GeometryChangedEvent>(OnBoardAreaGeometryChanged);
            }
            if (_gameBgFull != null)
            {
                _gameBgFull.UnregisterCallback<GeometryChangedEvent>(OnBackdropGeometryChanged);
            }
            if (_boardBackdropClip != null)
            {
                _boardBackdropClip.UnregisterCallback<GeometryChangedEvent>(OnBackdropGeometryChanged);
            }
            if (_root != null)
            {
                _root.UnregisterCallback<GeometryChangedEvent>(OnRootGeometryChanged);
            }
        }

        // ──────────────────────────────────────────────
        // 다국어 & 4계절 테마 동기화
        // ──────────────────────────────────────────────

        public void ApplyLocalization()
        {
            try
            {
                bool isKo = LocalizationManager.CurrentLanguage == Language.Korean;

                // 1. 메인 메뉴 정적/테마 텍스트
                if (_menuTitleSub != null) _menuTitleSub.text = LocalizationManager.Get("Menu_Title_Sub");
                if (_menuSubtitle != null) _menuSubtitle.text = LocalizationManager.Get("Menu_Subtitle");
                if (_heroDesc != null) _heroDesc.text = SumiThemeAssets.GetMainHeroDesc(isKo);
                if (_menuDiffSectionTitle != null) _menuDiffSectionTitle.text = LocalizationManager.Get("Menu_Diff_Section");

                foreach (var kvp in _diffRows)
                {
                    var d = kvp.Key;
                    var r = kvp.Value;
                    if (r.Title != null) r.Title.text = SumiThemeAssets.GetDiffRowTitle(d, isKo);
                    if (r.Tag != null) r.Tag.text = SumiThemeAssets.GetDiffRowTag(d, isKo);
                    if (r.Desc != null) r.Desc.text = SumiThemeAssets.GetDiffRowDesc(d, isKo);
                }

                if (_specLabelTheme != null) _specLabelTheme.text = isKo ? "전장 테마" : "Theme";
                if (_specLabelAi != null) _specLabelAi.text = isKo ? "AI 성향" : "AI Style";
                if (_specLabelPower != null) _specLabelPower.text = isKo ? "전력" : "Power";

                SetButtonLabel(_btnStartGame, _btnStartGameLabel, LocalizationManager.Get("Btn_Start_Game"));
                SetButtonLabel(_btnOpenRules, _btnOpenRulesLabel, isKo ? "게임 규칙 보기" : LocalizationManager.Get("Btn_Open_Rules"));
                SetButtonLabel(_btnLanguageToggle, _btnLanguageLabel, isKo ? "한국어 (KO)" : "English (EN)");
                SetButtonLabel(_btnCloseRules, _btnCloseRulesLabel, LocalizationManager.Get("Btn_Close_Rules"));

                // 2. 규칙 모달
                if (_ruleModalTitle != null) _ruleModalTitle.text = LocalizationManager.Get("Rule_Modal_Title");
                if (_rule1Title != null) _rule1Title.text = LocalizationManager.Get("Rule_1_Title");
                if (_rule1Desc != null) _rule1Desc.text = LocalizationManager.Get("Rule_1_Desc");
                if (_rule2Title != null) _rule2Title.text = LocalizationManager.Get("Rule_2_Title");
                if (_rule2Desc != null) _rule2Desc.text = LocalizationManager.Get("Rule_2_Desc");
                if (_rule3Title != null) _rule3Title.text = LocalizationManager.Get("Rule_3_Title");
                if (_rule3Desc != null) _rule3Desc.text = LocalizationManager.Get("Rule_3_Desc");
                if (_rule4Title != null) _rule4Title.text = LocalizationManager.Get("Rule_4_Title");
                if (_rule4Desc != null) _rule4Desc.text = LocalizationManager.Get("Rule_4_Desc");
                if (_rule5Title != null) _rule5Title.text = LocalizationManager.Get("Rule_5_Title");
                if (_rule5Desc != null) _rule5Desc.text = LocalizationManager.Get("Rule_5_Desc");

                // 3. 인게임 헤더 / 패널 / 일시정지 모달
                SetButtonLabel(_btnPause, _btnPauseLabel, LocalizationManager.Get("Btn_Pause"));
                SetButtonLabel(_btnPassTurn, _btnPassLabel, LocalizationManager.Get("Btn_Pass"));
                SetButtonLabel(_btnContinue, _btnContinueLabel, LocalizationManager.Get("Btn_Continue"));

                if (_pauseModalTitle != null) _pauseModalTitle.text = LocalizationManager.Get("Modal_Pause_Title");
                if (_btnHeaderLanguage != null) _btnHeaderLanguage.text = LocalizationManager.GetHeaderLanguageToggleLabel();
                if (_btnNewGame != null) _btnNewGame.text = LocalizationManager.Get("Btn_Restart");
                if (_btnGotoMenu != null) _btnGotoMenu.text = LocalizationManager.Get("Btn_Menu");

                if (_hanSideLabel != null) _hanSideLabel.text = SumiThemeAssets.GetShortSideText(isHan: true, isKo: isKo);
                if (_choSideLabel != null) _choSideLabel.text = SumiThemeAssets.GetShortSideText(isHan: false, isKo: isKo);

                UpdateDifficultyDisplay(_selectedDifficulty);
                UpdateDiscardButtonUI();
                UpdateSoundButtonUI();
                UpdateHapticButtonUI();
                SetAdChanceButtonState(_hasUsedAdChance, true);

                // 4. 게임 오버 결과창 & 광고 로딩
                if (_statLabelDifficulty != null) _statLabelDifficulty.text = LocalizationManager.Get("Stat_Difficulty");
                if (_statLabelTurns != null) _statLabelTurns.text = LocalizationManager.Get("Stat_Turns");
                if (_statLabelCaptures != null) _statLabelCaptures.text = LocalizationManager.Get("Stat_Captures");
                if (_statLabelSummons != null) _statLabelSummons.text = LocalizationManager.Get("Stat_Summons");

                SetButtonLabel(_btnModalRestart, _btnModalRestartLabel, LocalizationManager.Get("Btn_Modal_Restart"));
                if (_btnModalMenu != null) _btnModalMenu.text = LocalizationManager.Get("Btn_Modal_Menu");

                if (_adLoadingText != null) _adLoadingText.text = LocalizationManager.Get("Msg_Ad_Loading");
                if (_adLoadingSub != null) _adLoadingSub.text = SumiThemeAssets.GetAdLoadingSub(_selectedDifficulty, isKo);

                if (_isModalShown)
                {
                    ShowGameOverModal(_lastModalIsWin, _lastModalIsDraw, _lastModalDiff, _lastModalTurns, _lastModalCaptures, _lastModalSummons, _lastReviewData);
                }

                if (!_isShowingTemporaryStatus)
                {
                    ShowDefaultTurnStatus();
                }

                RefreshAll();
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[BoardUIController] ApplyLocalization 중 예외 무시: {ex.Message}");
            }
        }

        public void SelectDifficulty(AIDifficulty difficulty)
        {
            _selectedDifficulty = difficulty;
            UpdateDifficultyDisplay(difficulty);
        }

        public void UpdateDifficultyDisplay(AIDifficulty difficulty)
        {
            _selectedDifficulty = difficulty;
            bool isKo = LocalizationManager.CurrentLanguage == Language.Korean;
            string summary = SumiThemeAssets.GetSelectedSummary(difficulty, isKo);

            if (_btnDifficulty != null)
            {
                _btnDifficulty.text = $"{LocalizationManager.Get("Header_Diff_Prefix")}{summary}";
            }

            if (_selectedDiffSummary != null) _selectedDiffSummary.text = summary;
            if (_headerSeal != null) _headerSeal.text = SumiThemeAssets.GetMeta(difficulty).HeaderSeal;
            if (_gameTitle != null) _gameTitle.text = SumiThemeAssets.GetHeaderTitle(difficulty, isKo);
            if (_heroSeasonHanja != null) _heroSeasonHanja.text = SumiThemeAssets.GetMeta(difficulty).SeasonHanja;
            if (_heroSeasonLabel != null) _heroSeasonLabel.text = SumiThemeAssets.GetHeroSeasonLabel(difficulty, isKo);
            if (_heroBadgeText != null) _heroBadgeText.text = SumiThemeAssets.GetHeroBadgeText(difficulty, isKo);
            if (_specThemeName != null) _specThemeName.text = SumiThemeAssets.GetSpecThemeName(difficulty, isKo);
            if (_specAiStyle != null) _specAiStyle.text = SumiThemeAssets.GetSpecAiStyle(difficulty, isKo);
            if (_adSpinnerHanja != null) _adSpinnerHanja.text = SumiThemeAssets.GetMeta(difficulty).AdSpinnerHanja;
            if (_adLoadingSub != null) _adLoadingSub.text = SumiThemeAssets.GetAdLoadingSub(difficulty, isKo);

            ApplyDifficultyTheme(difficulty);
        }

        public void ApplyDifficultyTheme(AIDifficulty difficulty)
        {
            if (_root == null) return;
            if (_hasAppliedTheme && _appliedThemeDifficulty == difficulty) return;

            _hasAppliedTheme = true;
            _appliedThemeDifficulty = difficulty;

            _root.RemoveFromClassList("theme-diff-easy");
            _root.RemoveFromClassList("theme-diff-normal");
            _root.RemoveFromClassList("theme-diff-hard");
            _root.RemoveFromClassList("theme-diff-hell");

            var meta = SumiThemeAssets.GetMeta(difficulty);
            _root.AddToClassList(meta.CssClass);

            // 1. 메인 메뉴 난이도 목록 선택 상태 및 팔각 아이콘 교체 (사전 캐시된 StyleBackground 사용)
            foreach (var kvp in _diffRows)
            {
                var d = kvp.Key;
                var rowRefs = kvp.Value;
                bool active = d == difficulty;

                if (rowRefs.Row != null)
                {
                    rowRefs.Row.EnableInClassList("diff-row--selected", active);
                }
                if (rowRefs.PieceIcon != null)
                {
                    SumiThemeAssets.ApplyBackground(rowRefs.PieceIcon, SumiThemeAssets.GetThemeBg(d, active ? "piece_king_cho" : "piece_cho"));
                }
                if (rowRefs.Kanji != null)
                {
                    var rowMeta = SumiThemeAssets.GetMeta(d);
                    rowRefs.Kanji.style.color = active ? rowMeta.KingPieceTextColor : rowMeta.ChoPieceTextColor;
                }
            }

            // 2. 메인 메뉴 테마 이미지 바인딩 (docs/design/main/_1 ~ _4 기준)
            SumiThemeAssets.ApplyBackground(_menuHeaderBg, SumiThemeAssets.GetThemeBg(difficulty, "header_bg"));
            SumiThemeAssets.ApplyBackground(_heroArtworkImg, SumiThemeAssets.GetThemeBg(difficulty, "hero_artwork"));
            if (difficulty == AIDifficulty.Easy)
            {
                // main/_4 (청산초입): 타이틀 스트립=매화(panel_player_bg), 난이도 목록=대나무(panel_enemy_bg)
                SumiThemeAssets.ApplyBackground(_heroStripBg, SumiThemeAssets.GetThemeBg(difficulty, "panel_player_bg"));
                SumiThemeAssets.ApplyBackground(_diffPanelBg, SumiThemeAssets.GetThemeBg(difficulty, "panel_enemy_bg"));
            }
            else
            {
                SumiThemeAssets.ApplyBackground(_heroStripBg, SumiThemeAssets.GetThemeBg(difficulty, "panel_enemy_bg"));
                SumiThemeAssets.ApplyBackground(_diffPanelBg, SumiThemeAssets.GetThemeBg(difficulty, "panel_player_bg"));
            }
            SumiThemeAssets.ApplyBackground(_heroBadgePiece, SumiThemeAssets.GetThemeBg(difficulty, "piece_king_cho"));
            SumiThemeAssets.ApplyBackground(_btnStartBg, SumiThemeAssets.GetThemeBg(difficulty, "btn_start_bg"));

            // 3. 인게임 테마 이미지 바인딩
            SumiThemeAssets.ApplyBackground(_gameBgFull, SumiThemeAssets.GetThemeBg(difficulty, "bg_full"));
            SumiThemeAssets.ApplyBackground(_headerBg, SumiThemeAssets.GetThemeBg(difficulty, "header_bg"));
            SumiThemeAssets.ApplyBackground(_btnPauseBg, SumiThemeAssets.GetUiBg("ui_btn_pause", difficulty));

            SumiThemeAssets.ApplyBackground(_hanPanelBg, SumiThemeAssets.GetThemeBg(difficulty, "panel_enemy_bg"));
            SumiThemeAssets.ApplyBackground(_hanAvatar, SumiThemeAssets.GetThemeBg(difficulty, "ai_avatar"));
            SumiThemeAssets.ApplyBackground(_choPanelBg, SumiThemeAssets.GetThemeBg(difficulty, "panel_player_bg"));

            var pillBg = SumiThemeAssets.GetBg("ui_pill_metric");
            SumiThemeAssets.ApplyBackground(_hanCostBg, pillBg);
            SumiThemeAssets.ApplyBackground(_hanFieldBg, pillBg);
            SumiThemeAssets.ApplyBackground(_choCostBg, pillBg);
            SumiThemeAssets.ApplyBackground(_choFieldBg, pillBg);

            SumiThemeAssets.ApplyBackground(_btnAdBg, SumiThemeAssets.GetBg("ui_btn_ad_brush"));
            SumiThemeAssets.ApplyBackground(_btnDiscardBg, SumiThemeAssets.GetBg("ui_btn_discard_brush"));
            SumiThemeAssets.ApplyBackground(_btnPassBg, SumiThemeAssets.GetBg("ui_btn_pass_brush"));

            // 4. 배너 / 결과 / 모달 이미지 바인딩
            var primaryBrushBg = SumiThemeAssets.GetThemeBg(difficulty, "btn_primary_brush");
            var gameOverBtnBg = SumiThemeAssets.GetThemeBg(difficulty, "btn_gameover_bg");
            var headerBg = SumiThemeAssets.GetThemeBg(difficulty, "header_bg");
            var playerBg = SumiThemeAssets.GetThemeBg(difficulty, "panel_player_bg");

            SumiThemeAssets.ApplyBackground(_calloutBg, SumiThemeAssets.GetThemeBg(difficulty, "callout_bg"));
            SumiThemeAssets.ApplyBackground(_resultCardBg, SumiThemeAssets.GetThemeBg(difficulty, "result_bg"));
            SumiThemeAssets.ApplyBackground(_btnModalRestartBg, gameOverBtnBg);

            SumiThemeAssets.ApplyBackground(_ruleHeaderBg, headerBg);
            SumiThemeAssets.ApplyBackground(_ruleBodyBg, playerBg);
            SumiThemeAssets.ApplyBackground(_btnCloseRulesBg, primaryBrushBg);

            SumiThemeAssets.ApplyBackground(_pauseHeaderBg, headerBg);
            SumiThemeAssets.ApplyBackground(_pauseBodyBg, playerBg);
            SumiThemeAssets.ApplyBackground(_btnContinueBg, gameOverBtnBg);

            SumiThemeAssets.ApplyBackground(_adLoadingBg, SumiThemeAssets.GetThemeBg(difficulty, "ad_loading_bg"));
            ApplyStatusToastTheme(difficulty, _lastToastSide);

            // 5. 보드 격자선 색상 갱신 (메인 화면에 있을 때는 숨겨진 보드/손패 DOM 재구축 생략)
            _gridRenderer?.SetGridColor(meta.GridStrokeColor);

            bool isInGameVisible = _gamePlayScreen != null && _gamePlayScreen.style.display != DisplayStyle.None;
            if (isInGameVisible)
            {
                _ingameThemeDirty = false;
                ApplyBoardBackdropBlur(difficulty);
                RefreshExistingPieceThemeSprites();
                RefreshPlayerPanels();
            }
            else
            {
                _ingameThemeDirty = true;
            }

            // 이전 난이도의 비활성 대형 텍스처 및 블러 캐시 해제 (WebGL/모바일 GPU 메모리 피크 절감)
            SumiBackdropBlur.ReleaseExcept(difficulty);
            SumiThemeAssets.UnloadInactiveThemes(difficulty);
        }

        private void ApplyBoardBackdropBlur(AIDifficulty difficulty)
        {
            if (_boardBackdropImg == null) return;

            var meta = SumiThemeAssets.GetMeta(difficulty);
            var bgFullTex = SumiThemeAssets.GetThemeTex(difficulty, "bg_full");

            if (SumiBackdropBlur.TryGetBlurredBackground(difficulty, bgFullTex, meta.ScreenBgColor, GameBgFullOpacity, out var blurredBg))
            {
                _boardBackdropImg.RemoveFromClassList("board-backdrop-img--fallback");
                SumiBackdropBlur.ClearFallbackFilter(_boardBackdropImg);
                SumiThemeAssets.ApplyBackground(_boardBackdropImg, blurredBg);
            }
            else
            {
                _boardBackdropImg.AddToClassList("board-backdrop-img--fallback");
                SumiThemeAssets.ApplyBackground(_boardBackdropImg, SumiThemeAssets.GetThemeBg(difficulty, "bg_full"));
                SumiBackdropBlur.ApplyFallbackFilterBlur(_boardBackdropImg);
            }

            SyncBoardBackdropTransform();
        }

        private void OnBackdropGeometryChanged(GeometryChangedEvent evt)
        {
            SyncBoardBackdropTransform();
        }

        private void SyncBoardBackdropTransform()
        {
            if (_gameBgFull == null || _boardBackdropClip == null || _boardBackdropImg == null) return;
            if (_gamePlayScreen != null && _gamePlayScreen.style.display == DisplayStyle.None) return;
            if (_boardContainer != null && _boardContainer.ClassListContains("board-shake")) return;

            Rect bgRect = _gameBgFull.layout;
            Rect clipRect = _boardBackdropClip.layout;
            if (float.IsNaN(bgRect.width) || bgRect.width <= 1f || bgRect.height <= 1f) return;
            if (float.IsNaN(clipRect.width) || clipRect.width <= 1f || clipRect.height <= 1f) return;

            Vector2 topLeft = _gameBgFull.ChangeCoordinatesTo(_boardBackdropClip, Vector2.zero);
            Vector2 bottomRight = _gameBgFull.ChangeCoordinatesTo(_boardBackdropClip, new Vector2(bgRect.width, bgRect.height));

            float width = bottomRight.x - topLeft.x;
            float height = bottomRight.y - topLeft.y;
            if (width <= 1f || height <= 1f) return;

            var nextRect = new Vector4(topLeft.x, topLeft.y, width, height);
            if (!float.IsNaN(_lastBackdropRect.x) && (nextRect - _lastBackdropRect).sqrMagnitude < 0.01f) return;
            _lastBackdropRect = nextRect;

            _boardBackdropImg.style.left = topLeft.x;
            _boardBackdropImg.style.top = topLeft.y;
            _boardBackdropImg.style.width = width;
            _boardBackdropImg.style.height = height;
        }

        private void RefreshExistingPieceThemeSprites()
        {
            foreach (var kvp in _pieceElements)
            {
                var piece = kvp.Key;
                var pieceEl = kvp.Value;
                var sprite = pieceEl.Q<VisualElement>("piece-sprite");
                var glyph = pieceEl.Q<VisualElement>("piece-glyph");
                ApplyPieceSpriteAndColor(sprite, glyph, piece);
            }
        }

        private void ApplyPieceSpriteAndColor(VisualElement sprite, VisualElement glyph, Piece piece)
        {
            if (sprite != null)
            {
                string suffix = piece.Type == PieceType.King
                    ? (piece.Side == PlayerSide.Cho ? "piece_king_cho" : "piece_king_han")
                    : (piece.Side == PlayerSide.Cho ? "piece_cho" : "piece_han");
                SumiThemeAssets.ApplyBackground(sprite, SumiThemeAssets.GetThemeBg(_selectedDifficulty, suffix));
            }

            if (glyph != null)
            {
                SumiThemeAssets.ApplyBackground(glyph, SumiThemeAssets.GetPieceGlyphBg(piece.Type, piece.Side));
                glyph.style.unityBackgroundImageTintColor = SumiThemeAssets.GetPieceGlyphTint(piece.Type, piece.Side, _selectedDifficulty);
            }
        }

        // ──────────────────────────────────────────────
        // 화면 전환 & 게임 오버 인라인 결과창
        // ──────────────────────────────────────────────

        public void ShowMainMenu()
        {
            if (_mainMenuScreen != null) _mainMenuScreen.style.display = DisplayStyle.Flex;
            if (_gamePlayScreen != null) _gamePlayScreen.style.display = DisplayStyle.None;
            if (_gameBgFull != null) _gameBgFull.style.display = DisplayStyle.None;
            if (_ruleGuideModal != null) _ruleGuideModal.style.display = DisplayStyle.None;
            if (_pauseModal != null) _pauseModal.style.display = DisplayStyle.None;
            _hideToastSchedule?.Pause();
            _isShowingTemporaryStatus = false;
            _statusToast?.RemoveFromClassList("status-toast--visible");
            _statusToast?.RemoveFromClassList("status-toast--idle");
            HideGameOverModal();
        }

        public void ShowGamePlay()
        {
            if (_mainMenuScreen != null) _mainMenuScreen.style.display = DisplayStyle.None;
            if (_gameBgFull != null) _gameBgFull.style.display = DisplayStyle.Flex;
            if (_gamePlayScreen != null) _gamePlayScreen.style.display = DisplayStyle.Flex;

            ApplyBoardBackdropBlur(_selectedDifficulty);
            SumiBackdropBlur.ReleaseExcept(_selectedDifficulty);
            SumiThemeAssets.UnloadInactiveThemes(_selectedDifficulty);
            _boardBackdropClip?.schedule.Execute(SyncBoardBackdropTransform);

            if (_ingameThemeDirty)
            {
                _ingameThemeDirty = false;
                RefreshExistingPieceThemeSprites();
                RefreshPlayerPanels();
            }

            if (!_isShowingTemporaryStatus)
            {
                ShowDefaultTurnStatus();
            }
        }

        public void ShowGameOverModal(bool isWin, bool isDraw, AIDifficulty difficulty, int turnCount, int captures, int summons, BoardReviewData reviewData = null)
        {
            _isModalShown = true;
            _lastModalIsWin = isWin;
            _lastModalIsDraw = isDraw;
            _lastModalDiff = difficulty;
            _lastModalTurns = turnCount;
            _lastModalCaptures = captures;
            _lastModalSummons = summons;
            _lastReviewData = reviewData;

            _gamePlayScreen?.AddToClassList("state--game-over");
            if (_gameOverInlineArea != null)
            {
                _gameOverInlineArea.style.display = DisplayStyle.Flex;
            }

            // 보드 테두리 승/패 강조
            if (_boardContainer != null)
            {
                _boardContainer.RemoveFromClassList("board-container--win");
                _boardContainer.RemoveFromClassList("board-container--lose");
                _boardContainer.RemoveFromClassList("board-container--check");
                if (!isDraw)
                {
                    _boardContainer.AddToClassList(isWin ? "board-container--win" : "board-container--lose");
                }
            }

            if (_inlineModalTitle != null)
            {
                _inlineModalTitle.RemoveFromClassList("inline-modal-title--win");
                _inlineModalTitle.RemoveFromClassList("inline-modal-title--lose");
                _inlineModalTitle.RemoveFromClassList("inline-modal-title--draw");

                _inlineModalBadge?.RemoveFromClassList("inline-modal-badge--lose");
                _inlineModalBadge?.RemoveFromClassList("inline-modal-badge--draw");

                if (isDraw)
                {
                    _inlineModalTitle.text = LocalizationManager.Get("Modal_Title_Draw");
                    _inlineModalTitle.AddToClassList("inline-modal-title--draw");
                    if (_inlineModalBadge != null)
                    {
                        _inlineModalBadge.text = LocalizationManager.Get("Badge_Stalemate");
                        _inlineModalBadge.AddToClassList("inline-modal-badge--draw");
                    }
                }
                else if (isWin)
                {
                    _inlineModalTitle.text = LocalizationManager.Get("Modal_Title_Win");
                    _inlineModalTitle.AddToClassList("inline-modal-title--win");
                    if (_inlineModalBadge != null)
                    {
                        _inlineModalBadge.text = LocalizationManager.Get("Badge_Checkmate_Win");
                    }
                }
                else
                {
                    _inlineModalTitle.text = LocalizationManager.Get("Modal_Title_Lose");
                    _inlineModalTitle.AddToClassList("inline-modal-title--lose");
                    if (_inlineModalBadge != null)
                    {
                        _inlineModalBadge.text = LocalizationManager.Get("Badge_Checkmate_Lose");
                        _inlineModalBadge.AddToClassList("inline-modal-badge--lose");
                    }
                }
            }

            if (reviewData != null)
            {
                reviewData.RebuildExplanation();
                if (_inlineReviewSection != null) _inlineReviewSection.style.display = DisplayStyle.Flex;
                if (_inlineReviewDesc != null) _inlineReviewDesc.text = reviewData.Explanation;
                RenderReviewHighlights(reviewData);
            }
            else if (_inlineReviewSection != null)
            {
                _inlineReviewSection.style.display = DisplayStyle.None;
            }

            if (_statDifficulty != null) _statDifficulty.text = difficulty.GetDisplayName();
            if (_statTurns != null) _statTurns.text = LocalizationManager.Get("Stat_Turns_Value", turnCount);
            if (_statCaptures != null) _statCaptures.text = LocalizationManager.Get("Stat_Captures_Value", captures);
            if (_statSummons != null) _statSummons.text = LocalizationManager.Get("Stat_Summons_Value", summons);

            _boardBackdropClip?.schedule.Execute(SyncBoardBackdropTransform);
        }

        public void HideGameOverModal()
        {
            _isModalShown = false;
            _gamePlayScreen?.RemoveFromClassList("state--game-over");
            if (_boardContainer != null)
            {
                _boardContainer.RemoveFromClassList("board-container--win");
                _boardContainer.RemoveFromClassList("board-container--lose");
            }
            if (_gameOverInlineArea != null)
            {
                _gameOverInlineArea.style.display = DisplayStyle.None;
            }
            ClearReviewHighlights();
            _boardBackdropClip?.schedule.Execute(SyncBoardBackdropTransform);
        }

        private void RenderReviewHighlights(BoardReviewData data)
        {
            ClearReviewHighlights();

            foreach (var atk in data.DirectAttackers)
            {
                if (atk.Position.IsValid())
                    _intersectionElements[atk.Position.Col, atk.Position.Row]?.AddToClassList("intersection--review-attacker");
            }

            foreach (var ctrl in data.PathControllers)
            {
                if (ctrl.Position.IsValid())
                    _intersectionElements[ctrl.Position.Col, ctrl.Position.Row]?.AddToClassList("intersection--review-controller");
            }

            foreach (var pos in data.BlockedEscapePositions)
            {
                if (pos.IsValid())
                    _intersectionElements[pos.Col, pos.Row]?.AddToClassList("intersection--review-blocked-pos");
            }

            if (data.KingPiece != null && data.KingPiece.Position.IsValid())
            {
                _intersectionElements[data.KingPiece.Position.Col, data.KingPiece.Position.Row]?.AddToClassList("intersection--review-target-king");
            }
        }

        private void ClearReviewHighlights()
        {
            for (int col = 0; col < BoardPosition.MaxCol; col++)
            {
                for (int row = 0; row < BoardPosition.MaxRow; row++)
                {
                    var elem = _intersectionElements[col, row];
                    if (elem == null) continue;
                    elem.RemoveFromClassList("intersection--review-attacker");
                    elem.RemoveFromClassList("intersection--review-controller");
                    elem.RemoveFromClassList("intersection--review-target-king");
                    elem.RemoveFromClassList("intersection--review-blocked-pos");
                }
            }
        }

        // ──────────────────────────────────────────────
        // Safe Area & 반응형 보드 크기 계산
        // ──────────────────────────────────────────────

        public void ApplySafeArea()
        {
            if (_root == null) return;
            var rootContainer = _root.Q<VisualElement>("root-container") ?? _root;
            if (rootContainer == null) return;

            Rect safeArea = Screen.safeArea;
            float screenWidth = Screen.width;
            float screenHeight = Screen.height;
            if (screenWidth <= 0 || screenHeight <= 0) return;

            float topInsetPx = screenHeight - (safeArea.y + safeArea.height);
            float bottomInsetPx = safeArea.y;
            float leftInsetPx = safeArea.x;
            float rightInsetPx = screenWidth - (safeArea.x + safeArea.width);

            float padTop = 18f;
            float padBottom = 18f;
            float padLeft = 20f;
            float padRight = 20f;

            if (rootContainer.panel != null)
            {
                Vector2 panelTopLeft = RuntimePanelUtils.ScreenToPanel(rootContainer.panel, new Vector2(leftInsetPx, topInsetPx));
                Vector2 panelBottomRight = RuntimePanelUtils.ScreenToPanel(rootContainer.panel, new Vector2(rightInsetPx, bottomInsetPx));

                padTop = Mathf.Max(18f, panelTopLeft.y);
                padBottom = Mathf.Max(18f, panelBottomRight.y);
                padLeft = Mathf.Max(20f, panelTopLeft.x);
                padRight = Mathf.Max(20f, panelBottomRight.x);
            }
            else
            {
                float scale = rootContainer.resolvedStyle.height > 0 ? (rootContainer.resolvedStyle.height / screenHeight) : 1f;
                padTop = Mathf.Max(18f, topInsetPx * scale);
                padBottom = Mathf.Max(18f, bottomInsetPx * scale);
                padLeft = Mathf.Max(20f, leftInsetPx * scale);
                padRight = Mathf.Max(20f, rightInsetPx * scale);
            }

            var nextPad = new Vector4(padTop, padBottom, padLeft, padRight);
            if ((nextPad - _lastSafeAreaPadding).sqrMagnitude < 0.01f) return;
            _lastSafeAreaPadding = nextPad;

            rootContainer.style.paddingTop = padTop;
            rootContainer.style.paddingBottom = padBottom;
            rootContainer.style.paddingLeft = padLeft;
            rootContainer.style.paddingRight = padRight;

            _boardBackdropClip?.schedule.Execute(SyncBoardBackdropTransform);
        }

        private void OnBoardAreaGeometryChanged(GeometryChangedEvent evt)
        {
            var areaRect = _boardArea.contentRect;
            if (areaRect.width <= 0 || areaRect.height <= 0) return;

            float availableWidth = areaRect.width;
            float availableHeight = areaRect.height;

            float boardWidth, boardHeight;
            if (availableWidth / availableHeight < BoardAspectRatio)
            {
                boardWidth = availableWidth;
                boardHeight = boardWidth / BoardAspectRatio;
            }
            else
            {
                boardHeight = availableHeight;
                boardWidth = boardHeight * BoardAspectRatio;
            }

            _cachedBoardWidth = boardWidth;
            _boardContainer.style.width = boardWidth;
            _boardContainer.style.height = boardHeight;
            _boardContainer.style.flexGrow = 0;
            _boardContainer.style.flexShrink = 0;

            UpdatePieceFontSizes(boardWidth);
            _gridRenderer?.MarkDirtyRepaint();
            _boardBackdropClip?.schedule.Execute(SyncBoardBackdropTransform);
        }

        private void UpdatePieceFontSizes(float boardWidth)
        {
            if (boardWidth <= 0) return;
            _cachedBoardWidth = boardWidth;
        }

        // ──────────────────────────────────────────────
        // 그리드 구축
        // ──────────────────────────────────────────────

        private void BuildGrid()
        {
            if (_intersectionsGrid == null) return;
            _intersectionsGrid.Clear();

            for (int row = BoardPosition.MaxRow - 1; row >= 0; row--)
            {
                var rowContainer = new VisualElement();
                rowContainer.AddToClassList("board-row");

                for (int col = 0; col < BoardPosition.MaxCol; col++)
                {
                    var intersection = CreateIntersection(col, row);
                    rowContainer.Add(intersection);
                    _intersectionElements[col, row] = intersection;
                }

                _intersectionsGrid.Add(rowContainer);
            }
        }

        private VisualElement CreateIntersection(int col, int row)
        {
            var element = new VisualElement();
            element.AddToClassList("intersection");
            element.name = $"cell-{col}-{row}";

            var pos = new BoardPosition(col, row);
            if (pos.IsInsideAnyPalace())
            {
                element.AddToClassList("intersection--palace");
            }

            element.RegisterCallback<ClickEvent>(evt => OnIntersectionClicked(col, row));
            return element;
        }

        // ──────────────────────────────────────────────
        // 게임 상태 & 보드 기물 갱신
        // ──────────────────────────────────────────────

        public void SetInteractive(bool active)
        {
            _isInteractive = active;
        }

        private void ToggleDiscardMode()
        {
            _isDiscardMode = !_isDiscardMode;
            UpdateDiscardButtonUI();
            ClearSelection();
            RefreshPlayerPanels();
        }

        public void SetDiscardMode(bool active)
        {
            _isDiscardMode = active;
            UpdateDiscardButtonUI();
            RefreshPlayerPanels();
        }

        private void UpdateDiscardButtonUI()
        {
            if (_btnDiscardMode == null) return;
            if (_isDiscardMode)
            {
                _btnDiscardMode.AddToClassList("discard-btn--active");
                SetButtonLabel(_btnDiscardMode, _btnDiscardLabel, LocalizationManager.Get("Btn_Discard_Active"));
            }
            else
            {
                _btnDiscardMode.RemoveFromClassList("discard-btn--active");
                SetButtonLabel(_btnDiscardMode, _btnDiscardLabel, LocalizationManager.Get("Btn_Discard_Default"));
            }
        }

        public void SetGameState(Board board, PlayerState choState, PlayerState hanState, PlayerSide currentTurn)
        {
            _board = board;
            _choState = choState;
            _hanState = hanState;
            _currentTurn = currentTurn;
            RefreshAll();
        }

        public void RefreshAll()
        {
            RefreshBoardPieces();
            RefreshPlayerPanels();
            UpdateTurnDisplay(_currentTurn);
            ShowCheckWarning();
        }

        public void RefreshBoardPieces()
        {
            if (_board == null || _pieceLayer == null) return;

            var alivePieces = _board.GetAllPieces();
            var alivePieceSet = new HashSet<Piece>(alivePieces);

            var piecesToRemove = new List<Piece>();
            bool hasCapture = false;
            foreach (var kvp in _pieceElements)
            {
                var piece = kvp.Key;
                var pieceEl = kvp.Value;

                if (!alivePieceSet.Contains(piece) || !piece.IsAlive)
                {
                    piecesToRemove.Add(piece);
                    pieceEl.AddToClassList("piece-container--exit");

                    var elToRemove = pieceEl;
                    elToRemove.schedule.Execute(() =>
                    {
                        if (elToRemove.parent != null)
                            elToRemove.parent.Remove(elToRemove);
                    }).StartingIn(250);

                    var attacker = _board.GetPieceAt(piece.Position);
                    PlayerSide effectSide = attacker != null ? attacker.Side : piece.Side;
                    PlayCaptureEffect(piece.Position, effectSide);
                    hasCapture = true;
                }
            }

            if (hasCapture)
            {
                PlayBoardShake();
            }

            foreach (var p in piecesToRemove)
            {
                _pieceElements.Remove(p);
                _pieceLastPositions.Remove(p);
            }

            foreach (var piece in alivePieces)
            {
                bool isNew = !_pieceElements.TryGetValue(piece, out var pieceEl);
                if (isNew)
                {
                    pieceEl = CreatePieceElement(piece);
                    _pieceLayer.Add(pieceEl);
                    _pieceElements[piece] = pieceEl;
                    _pieceLastPositions[piece] = piece.Position;

                    pieceEl.AddToClassList("piece-container--enter");
                    var elToAnimate = pieceEl;
                    elToAnimate.schedule.Execute(() =>
                    {
                        elToAnimate.RemoveFromClassList("piece-container--enter");
                    }).StartingIn(10);

                    PlaySpawnEffect(piece.Position, piece.Side, 80);
                }
                else
                {
                    if (_pieceLastPositions.TryGetValue(piece, out var lastPos) && !lastPos.Equals(piece.Position))
                    {
                        var fromPos = lastPos;
                        var toPos = piece.Position;
                        _pieceLastPositions[piece] = toPos;
                        PlayMoveEffect(fromPos, toPos, piece.Side, pieceEl);
                    }
                }

                UpdatePieceElementPosition(pieceEl, piece.Position);
            }

            // 교차점 하이라이트 정리 후 직전 수 마름모 복원
            for (int col = 0; col < BoardPosition.MaxCol; col++)
            {
                for (int row = 0; row < BoardPosition.MaxRow; row++)
                {
                    ClearIntersection(_intersectionElements[col, row]);
                }
            }
            UpdateLastMoveHighlight();

            float currentWidth = _cachedBoardWidth > 0 ? _cachedBoardWidth : (_boardContainer != null ? _boardContainer.resolvedStyle.width : 0f);
            if (currentWidth <= 0 && _boardArea != null)
            {
                currentWidth = _boardArea.resolvedStyle.width;
            }

            if (currentWidth > 0)
            {
                UpdatePieceFontSizes(currentWidth);
            }
            else if (_boardContainer != null)
            {
                _boardContainer.RegisterCallbackOnce<GeometryChangedEvent>(evt =>
                {
                    UpdatePieceFontSizes(evt.newRect.width);
                });
            }
        }

        private VisualElement CreatePieceElement(Piece piece)
        {
            var container = new VisualElement();
            container.AddToClassList("piece-container");
            container.pickingMode = PickingMode.Ignore;

            float sizeRatio = 0.86f;
            switch (piece.Type)
            {
                case PieceType.King:
                    sizeRatio = 0.96f;
                    break;
                case PieceType.Advisor:
                    sizeRatio = 0.78f;
                    break;
                case PieceType.Pawn:
                    sizeRatio = 0.72f;
                    break;
            }
            Length sizeLength = Length.Percent(sizeRatio * 100f);

            var dropShadow = new VisualElement();
            dropShadow.AddToClassList("piece-drop-shadow");
            dropShadow.style.width = Length.Percent(sizeRatio * 90f);
            dropShadow.style.height = Length.Percent(sizeRatio * 90f);
            dropShadow.pickingMode = PickingMode.Ignore;
            container.Add(dropShadow);

            var sprite = new VisualElement();
            sprite.name = "piece-sprite";
            sprite.AddToClassList("piece-sprite");
            sprite.style.width = sizeLength;
            sprite.style.height = sizeLength;
            sprite.pickingMode = PickingMode.Ignore;

            var pieceGlyph = new VisualElement();
            pieceGlyph.name = "piece-glyph";
            pieceGlyph.AddToClassList("piece-glyph");
            if (piece.Type == PieceType.King)
                pieceGlyph.AddToClassList("piece-glyph--king");
            pieceGlyph.pickingMode = PickingMode.Ignore;

            ApplyPieceSpriteAndColor(sprite, pieceGlyph, piece);

            sprite.Add(pieceGlyph);
            container.Add(sprite);
            return container;
        }

        private void UpdatePieceElementPosition(VisualElement pieceEl, BoardPosition pos)
        {
            float colWidth = 100f / BoardPosition.MaxCol;
            float leftPercent = pos.Col * colWidth;

            float rowHeight = 100f / BoardPosition.MaxRow;
            float topPercent = (BoardPosition.MaxRow - 1 - pos.Row) * rowHeight;

            pieceEl.style.left = Length.Percent(leftPercent);
            pieceEl.style.top = Length.Percent(topPercent);
        }

        // ──────────────────────────────────────────────
        // 보드 이펙트 (이동 / 포획 / 소환 / 흔들림)
        // ──────────────────────────────────────────────

        private void PlayMoveEffect(BoardPosition fromPos, BoardPosition toPos, PlayerSide side, VisualElement pieceEl)
        {
            if (_pieceLayer == null) return;

            PlayDepartureEffect(fromPos, side);

            if (pieceEl != null)
            {
                pieceEl.AddToClassList("piece-container--moving");
                pieceEl.schedule.Execute(() =>
                {
                    pieceEl.RemoveFromClassList("piece-container--moving");
                    pieceEl.AddToClassList("piece-container--slam");
                    pieceEl.schedule.Execute(() =>
                    {
                        pieceEl.RemoveFromClassList("piece-container--slam");
                    }).StartingIn(120);
                }).StartingIn(200);
            }

            PlayLandingEffect(toPos, side, 200);
        }

        private void PlayDepartureEffect(BoardPosition pos, PlayerSide side)
        {
            if (_pieceLayer == null) return;

            var ring = new VisualElement();
            ring.AddToClassList("move-departure-ring");
            ring.AddToClassList($"effect-side-{side.ToString().ToLower()}");
            PositionOverlayOnCell(ring, pos);
            _pieceLayer.Add(ring);

            ring.schedule.Execute(() => ring.AddToClassList("move-departure-ring--play")).StartingIn(10);
            ring.schedule.Execute(() => ring.RemoveFromHierarchy()).StartingIn(320);
        }

        private void PlayLandingEffect(BoardPosition pos, PlayerSide side, int delayMs)
        {
            if (_pieceLayer == null) return;

            var shockwave = new VisualElement();
            shockwave.AddToClassList("move-landing-shockwave");
            shockwave.AddToClassList($"effect-side-{side.ToString().ToLower()}");

            var core = new VisualElement();
            core.AddToClassList("move-landing-core");
            shockwave.Add(core);

            PositionOverlayOnCell(shockwave, pos);
            _pieceLayer.Add(shockwave);

            shockwave.schedule.Execute(() => shockwave.AddToClassList("move-landing-shockwave--play")).StartingIn(delayMs);
            shockwave.schedule.Execute(() => shockwave.RemoveFromHierarchy()).StartingIn(delayMs + 350);
        }

        private void PlayCaptureEffect(BoardPosition pos, PlayerSide side)
        {
            if (_pieceLayer == null) return;

            var slash = new VisualElement();
            slash.AddToClassList("capture-slash");
            slash.AddToClassList($"effect-side-{side.ToString().ToLower()}");
            PositionOverlayOnCell(slash, pos);
            _pieceLayer.Add(slash);

            slash.schedule.Execute(() => slash.AddToClassList("capture-slash--play")).StartingIn(10);
            slash.schedule.Execute(() => slash.RemoveFromHierarchy()).StartingIn(420);
        }

        private void PlaySpawnEffect(BoardPosition pos, PlayerSide side, int delayMs)
        {
            if (_pieceLayer == null) return;

            var glow = new VisualElement();
            glow.AddToClassList("spawn-glow");
            glow.AddToClassList($"effect-side-{side.ToString().ToLower()}");

            var glowInner = new VisualElement();
            glowInner.AddToClassList("spawn-glow-inner");
            glow.Add(glowInner);

            PositionOverlayOnCell(glow, pos);
            _pieceLayer.Add(glow);

            glow.schedule.Execute(() => glow.AddToClassList("spawn-glow--play")).StartingIn(delayMs);
            glow.schedule.Execute(() => glow.RemoveFromHierarchy()).StartingIn(delayMs + 600);
        }

        private void PlayBoardShake()
        {
            if (_boardContainer == null) return;
            _boardContainer.AddToClassList("board-shake");
            _boardContainer.schedule.Execute(() =>
            {
                _boardContainer.RemoveFromClassList("board-shake");
                SyncBoardBackdropTransform();
            }).StartingIn(65);
        }

        private static void PositionOverlayOnCell(VisualElement el, BoardPosition pos)
        {
            float colWidth = 100f / BoardPosition.MaxCol;
            float rowHeight = 100f / BoardPosition.MaxRow;
            el.style.left = Length.Percent(pos.Col * colWidth);
            el.style.top = Length.Percent((BoardPosition.MaxRow - 1 - pos.Row) * rowHeight);
        }

        // ──────────────────────────────────────────────
        // 손패 & 코스트/전력 패널 렌더링
        // ──────────────────────────────────────────────

        public void RefreshPlayerPanels()
        {
            bool isKo = LocalizationManager.CurrentLanguage == Language.Korean;

            if (_choState != null)
            {
                int choPower = _board?.GetTotalPieceCost(PlayerSide.Cho) ?? 0;
                if (_choCostLabel != null)
                    _choCostLabel.text = isKo ? $"코스트 {_choState.CurrentCost}/{PlayerState.MaxCost}" : $"Cost {_choState.CurrentCost}/{PlayerState.MaxCost}";
                if (_choFieldCostLabel != null)
                    _choFieldCostLabel.text = isKo ? $"전력 {choPower}/{PlayerState.MaxFieldCost}" : $"Power {choPower}/{PlayerState.MaxFieldCost}";
                RenderHand(_choHandContainer, _choState, PlayerSide.Cho, isInteractive: _currentTurn == PlayerSide.Cho);
            }

            if (_hanState != null)
            {
                int hanPower = _board?.GetTotalPieceCost(PlayerSide.Han) ?? 0;
                if (_hanCostLabel != null)
                    _hanCostLabel.text = isKo ? $"코스트 {_hanState.CurrentCost}/{PlayerState.MaxCost}" : $"Cost {_hanState.CurrentCost}/{PlayerState.MaxCost}";
                if (_hanFieldCostLabel != null)
                    _hanFieldCostLabel.text = isKo ? $"전력 {hanPower}/{PlayerState.MaxFieldCost}" : $"Power {hanPower}/{PlayerState.MaxFieldCost}";
                RenderHand(_hanHandContainer, _hanState, PlayerSide.Han, isInteractive: false);
            }
        }

        private void RenderHand(VisualElement container, PlayerState state, PlayerSide side, bool isInteractive)
        {
            if (container == null || state == null) return;

            var slots = side == PlayerSide.Cho ? _choHandSlots : _hanHandSlots;
            int count = state.Hand.Count;

            // 고정 슬롯이 아직 없거나 카드 수가 달라진 경우에만 DOM 생성 (매 클릭/턴 Clear 재생성 제거)
            if (slots.Count != count || container.childCount != count)
            {
                container.Clear();
                slots.Clear();

                for (int i = 0; i < count; i++)
                {
                    int slotIndex = i;
                    var cardWrapper = new VisualElement();
                    cardWrapper.AddToClassList("hand-card-wrapper");
                    if (i == 0) cardWrapper.AddToClassList("hand-card-wrapper--first");
                    if (i == count - 1) cardWrapper.AddToClassList("hand-card-wrapper--last");

                    var card = new VisualElement();
                    card.AddToClassList("hand-card");
                    if (side == PlayerSide.Han) card.AddToClassList("hand-card--han");

                    var cardBg = new VisualElement();
                    cardBg.AddToClassList("hand-card-bg");
                    cardBg.pickingMode = PickingMode.Ignore;
                    card.Add(cardBg);

                    var costNum = new Label();
                    costNum.AddToClassList("card-cost-num");
                    if (side == PlayerSide.Han) costNum.AddToClassList("card-cost-num--han");
                    costNum.pickingMode = PickingMode.Ignore;
                    card.Add(costNum);

                    var rightCol = new VisualElement();
                    rightCol.AddToClassList("card-right-col");
                    rightCol.pickingMode = PickingMode.Ignore;

                    var miniPiece = new VisualElement();
                    miniPiece.AddToClassList("card-mini-piece");
                    miniPiece.pickingMode = PickingMode.Ignore;

                    var hanjaGlyph = new VisualElement();
                    hanjaGlyph.AddToClassList("card-mini-glyph");
                    hanjaGlyph.pickingMode = PickingMode.Ignore;
                    miniPiece.Add(hanjaGlyph);

                    var nameLabel = new Label();
                    nameLabel.AddToClassList("card-name-label");
                    nameLabel.pickingMode = PickingMode.Ignore;

                    rightCol.Add(miniPiece);
                    rightCol.Add(nameLabel);
                    card.Add(rightCol);

                    if (side == PlayerSide.Cho)
                    {
                        cardWrapper.RegisterCallback<ClickEvent>(evt =>
                        {
                            if (_currentTurn != PlayerSide.Cho) return;
                            evt.StopPropagation();
                            OnHandCardClicked(slotIndex);
                        });
                    }

                    cardWrapper.Add(card);
                    container.Add(cardWrapper);

                    slots.Add(new HandCardSlotRefs
                    {
                        Wrapper = cardWrapper,
                        Card = card,
                        CardBg = cardBg,
                        CostNum = costNum,
                        MiniPiece = miniPiece,
                        HanjaGlyph = hanjaGlyph,
                        NameLabel = nameLabel
                    });
                }
            }

            var meta = SumiThemeAssets.GetMeta(_selectedDifficulty);
            var cardBgStyle = SumiThemeAssets.GetThemeBg(_selectedDifficulty, side == PlayerSide.Cho ? "card_cho_bg" : "card_han_bg");
            var pieceBgStyle = SumiThemeAssets.GetThemeBg(_selectedDifficulty, side == PlayerSide.Cho ? "piece_cho" : "piece_han");

            for (int i = 0; i < count; i++)
            {
                var slot = slots[i];
                var pieceType = state.Hand[i];
                int cost = pieceType.GetCost();
                bool isSelected = _selectedHandCardIndex == i && side == PlayerSide.Cho;
                bool isDiscardTarget = _isDiscardMode && side == PlayerSide.Cho;
                bool isUnusable = side == PlayerSide.Cho && !state.CanSummon(_board, pieceType) && !_isDiscardMode;

                slot.Card.EnableInClassList("hand-card--selected", isSelected);
                slot.Card.EnableInClassList("hand-card--discard-target", isDiscardTarget);
                slot.Card.EnableInClassList("hand-card--unusable", isUnusable);

                SumiThemeAssets.ApplyBackground(slot.CardBg, cardBgStyle);
                SumiThemeAssets.ApplyBackground(slot.MiniPiece, pieceBgStyle);
                SumiThemeAssets.ApplyBackground(slot.HanjaGlyph, SumiThemeAssets.GetPieceGlyphBg(pieceType, side));
                slot.HanjaGlyph.style.unityBackgroundImageTintColor = SumiThemeAssets.GetPieceGlyphTint(pieceType, side, _selectedDifficulty, isUnusable);

                string costStr = cost.ToString();
                if (slot.CostNum.text != costStr) slot.CostNum.text = costStr;
                slot.CostNum.EnableInClassList("card-cost-num--disabled", isUnusable);
                if (side == PlayerSide.Cho)
                {
                    if (isUnusable) slot.CostNum.style.color = StyleKeyword.Null;
                    else slot.CostNum.style.color = meta.ChoPieceTextColor;
                }

                string pieceName = LocalizationManager.GetPieceName(pieceType, side);
                if (slot.NameLabel.text != pieceName) slot.NameLabel.text = pieceName;
            }
        }

        private void OnHandCardClicked(int handIndex)
        {
            if (!_isInteractive) return;
            if (_choState == null || _currentTurn != PlayerSide.Cho) return;

            if (_isDiscardMode)
            {
                OnDiscardRequested?.Invoke(handIndex);
                return;
            }

            if (_selectedHandCardIndex == handIndex)
            {
                ClearSelection();
                return;
            }

            var pieceType = _choState.Hand[handIndex];
            if (!_choState.CanSummon(_board, pieceType))
            {
                if (_choState.HasSummonedThisTurn)
                    ShowStatus(LocalizationManager.Get("Msg_Already_Summoned"));
                else if (_board != null && _board.GetTotalPieceCost(PlayerSide.Cho) + pieceType.GetCost() > PlayerState.MaxFieldCost)
                    ShowStatus(LocalizationManager.Get("Msg_Power_Limit_Exceeded", PlayerState.MaxFieldCost));
                else
                    ShowStatus(LocalizationManager.Get("Msg_Cost_Insufficient"));
                return;
            }

            SelectHandCard(handIndex);
        }

        public void SelectHandCard(int handIndex)
        {
            ClearSelection();

            _selectedHandCardIndex = handIndex;
            var pieceType = _choState.Hand[handIndex];
            _highlightedSpawnPositions = SpawnRuleValidator.GetSpawnablePositions(_board, PlayerSide.Cho, pieceType);

            foreach (var pos in _highlightedSpawnPositions)
            {
                AddSpawnHint(_intersectionElements[pos.Col, pos.Row]);
            }

            UpdateLastMoveHighlight();
            RefreshPlayerPanels();
            ShowStatus(LocalizationManager.Get("Msg_Select_Spawn_Cell", LocalizationManager.GetPieceName(pieceType, PlayerSide.Cho)));
        }

        // ──────────────────────────────────────────────
        // 기물 선택 / 이동·포획·소환·잔상 힌트
        // ──────────────────────────────────────────────

        public void SelectPiece(Piece piece, List<BoardPosition> legalMoves)
        {
            ClearSelection();

            _selectedPiece = piece;
            _highlightedMoves = legalMoves ?? new List<BoardPosition>();

            var selectedEl = _intersectionElements[piece.Position.Col, piece.Position.Row];
            AddSelectedRingHint(selectedEl);

            if (_pieceElements.TryGetValue(piece, out var pieceEl))
            {
                pieceEl.AddToClassList("piece-container--selected");
            }

            foreach (var move in _highlightedMoves)
            {
                var moveEl = _intersectionElements[move.Col, move.Row];
                var targetPiece = _board.GetPieceAt(move);

                if (targetPiece != null && targetPiece.Side != piece.Side)
                    AddCaptureBracketHint(move);
                else
                    AddMoveDotHint(moveEl);
            }

            UpdateLastMoveHighlight();
        }

        private void ClearIntersection(VisualElement element)
        {
            if (element == null) return;
            element.Clear();
            element.RemoveFromClassList("intersection--check");
            element.RemoveFromClassList("intersection--review-attacker");
            element.RemoveFromClassList("intersection--review-controller");
            element.RemoveFromClassList("intersection--review-target-king");
            element.RemoveFromClassList("intersection--review-blocked-pos");
        }

        public void ClearAllBoardHighlights()
        {
            if (_intersectionElements == null) return;

            for (int col = 0; col < BoardPosition.MaxCol; col++)
            {
                for (int row = 0; row < BoardPosition.MaxRow; row++)
                {
                    var cell = _intersectionElements[col, row];
                    if (cell == null) continue;
                    cell.Clear();
                }
            }

            _hintOverlayLayer?.Clear();

            foreach (var pieceEl in _pieceElements.Values)
            {
                pieceEl.RemoveFromClassList("piece-container--selected");
            }
        }

        public void ClearSelection(bool clearStatusText = true)
        {
            bool hadSelection = _selectedPiece != null || _selectedHandCardIndex >= 0 || _isEliminateMode;

            ClearAllBoardHighlights();

            if (_selectedPiece != null && _pieceElements.TryGetValue(_selectedPiece, out var pieceEl))
            {
                pieceEl.RemoveFromClassList("piece-container--selected");
            }
            _selectedPiece = null;
            _highlightedMoves.Clear();
            _selectedHandCardIndex = -1;
            _highlightedSpawnPositions.Clear();

            if (_isEliminateMode)
            {
                _eliminateTargets.Clear();
                _isEliminateMode = false;
                _btnAdChance?.RemoveFromClassList("ad-chance-btn--active");
            }

            UpdateLastMoveHighlight();
            RefreshPlayerPanels();

            if (clearStatusText && hadSelection)
            {
                ShowStatus("");
            }
        }

        private static void AddSelectedRingHint(VisualElement cell)
        {
            if (cell == null) return;
            var outer = new VisualElement { pickingMode = PickingMode.Ignore };
            outer.AddToClassList("hint-selected-outer");
            var inner = new VisualElement { pickingMode = PickingMode.Ignore };
            inner.AddToClassList("hint-selected-inner");
            outer.Add(inner);
            cell.Add(outer);
        }

        private static void AddMoveDotHint(VisualElement cell)
        {
            if (cell == null) return;
            var halo = new VisualElement { pickingMode = PickingMode.Ignore };
            halo.AddToClassList("hint-move-halo");
            var dot = new VisualElement { pickingMode = PickingMode.Ignore };
            dot.AddToClassList("hint-move-dot");
            halo.Add(dot);
            cell.Add(halo);
        }

        private static void AddSpawnHint(VisualElement cell)
        {
            if (cell == null) return;
            var ring = new VisualElement { pickingMode = PickingMode.Ignore };
            ring.AddToClassList("hint-spawn-ring");
            var dot = new VisualElement { pickingMode = PickingMode.Ignore };
            dot.AddToClassList("hint-spawn-dot");
            ring.Add(dot);
            cell.Add(ring);
        }

        private void AddCaptureBracketHint(BoardPosition pos)
        {
            var cell = _intersectionElements?[pos.Col, pos.Row];
            if (cell == null) return;
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.AddToClassList("hint-capture-box");

            var fill = new VisualElement { pickingMode = PickingMode.Ignore };
            fill.AddToClassList("hint-capture-fill");
            box.Add(fill);

            for (int i = 0; i < s_BracketCornerClasses.Length; i++)
            {
                var corner = new VisualElement { pickingMode = PickingMode.Ignore };
                corner.AddToClassList("bracket-corner");
                corner.AddToClassList(s_BracketCornerClasses[i]);
                box.Add(corner);
            }

            cell.Add(box);

            var badge = new VisualElement { pickingMode = PickingMode.Ignore };
            badge.AddToClassList("hint-capture-badge");

            var barA = new VisualElement { pickingMode = PickingMode.Ignore };
            barA.AddToClassList("hint-capture-x-bar");
            barA.AddToClassList("hint-capture-x-bar--a");
            badge.Add(barA);

            var barB = new VisualElement { pickingMode = PickingMode.Ignore };
            barB.AddToClassList("hint-capture-x-bar");
            barB.AddToClassList("hint-capture-x-bar--b");
            badge.Add(barB);

            if (_hintOverlayLayer != null)
            {
                var badgeSlot = new VisualElement { pickingMode = PickingMode.Ignore };
                badgeSlot.AddToClassList("hint-capture-badge-slot");
                PositionOverlayOnCell(badgeSlot, pos);
                badgeSlot.Add(badge);
                _hintOverlayLayer.Add(badgeSlot);
            }
            else
            {
                box.Add(badge);
            }
        }

        private static void AddLastFromDiamondHint(VisualElement cell)
        {
            if (cell == null) return;
            if (cell.Q<VisualElement>("hint-last-from") != null) return;
            var diamond = new VisualElement { name = "hint-last-from", pickingMode = PickingMode.Ignore };
            diamond.AddToClassList("hint-last-from-diamond");
            var core = new VisualElement { pickingMode = PickingMode.Ignore };
            core.AddToClassList("hint-last-from-core");
            diamond.Add(core);
            cell.Add(diamond);
        }

        // ──────────────────────────────────────────────
        // 클릭 핸들러 (보드 교차점)
        // ──────────────────────────────────────────────

        private void OnIntersectionClicked(int col, int row)
        {
            if (!_isInteractive || _board == null) return;
            var clickedPos = new BoardPosition(col, row);

            if (_isEliminateMode)
            {
                if (_eliminateTargets.Contains(clickedPos))
                {
                    var targetPiece = _board.GetPieceAt(clickedPos);
                    if (targetPiece != null)
                    {
                        SetEliminationMode(false, null);
                        OnEliminateTargetSelected?.Invoke(targetPiece);
                        return;
                    }
                }

                ShowStatus(LocalizationManager.Get("Msg_Ad_Chance_Select_Target"));
                return;
            }

            if (_selectedHandCardIndex >= 0 && _highlightedSpawnPositions.Contains(clickedPos))
            {
                OnSpawnRequested?.Invoke(_selectedHandCardIndex, clickedPos);
                return;
            }

            if (_selectedPiece != null && _highlightedMoves.Contains(clickedPos))
            {
                OnMoveRequested?.Invoke(_selectedPiece, clickedPos);
                return;
            }

            var clickedPiece = _board.GetPieceAt(clickedPos);
            if (clickedPiece != null)
            {
                if (_selectedPiece == clickedPiece)
                {
                    ClearSelection();
                    return;
                }

                OnPieceSelected?.Invoke(clickedPiece);
                return;
            }

            ClearSelection();
            RefreshPlayerPanels();
        }

        // ──────────────────────────────────────────────
        // 턴 / 상태 토스트 / 광고 로딩 / 장군 경고
        // ──────────────────────────────────────────────

        public void UpdateTurnDisplay(PlayerSide currentTurn)
        {
            _currentTurn = currentTurn;

            if (_root != null)
            {
                if (currentTurn == PlayerSide.Han)
                {
                    _root.RemoveFromClassList("turn-cho");
                    _root.AddToClassList("turn-han");
                }
                else
                {
                    _root.RemoveFromClassList("turn-han");
                    _root.AddToClassList("turn-cho");
                }
            }

            if (!_isShowingTemporaryStatus)
            {
                ShowDefaultTurnStatus();
            }
        }

        private void ApplyStatusToastTheme(AIDifficulty difficulty, PlayerSide side)
        {
            if (_statusToast == null) return;
            if (_hasAppliedToastTheme && _appliedToastDifficulty == difficulty && _appliedToastSide == side) return;

            _hasAppliedToastTheme = true;
            _appliedToastDifficulty = difficulty;
            _appliedToastSide = side;

            bool isHan = side == PlayerSide.Han;
            _statusToast.EnableInClassList("status-toast--cho", !isHan);
            _statusToast.EnableInClassList("status-toast--han", isHan);

            if (_statusToastBadge != null)
            {
                _statusToastBadge.text = isHan ? "漢" : "楚";
            }

            if (_statusToastBg != null)
            {
                SumiThemeAssets.ApplyBackground(_statusToastBg, SumiThemeAssets.GetThemeBg(difficulty, isHan ? "toast_han" : "toast_cho"));
            }
        }

        private void ShowDefaultTurnStatus()
        {
            if (_statusToast == null || _statusToastLabel == null) return;

            _isShowingTemporaryStatus = false;
            _lastToastSide = _currentTurn;
            ApplyStatusToastTheme(_selectedDifficulty, _currentTurn);

            bool isKo = LocalizationManager.CurrentLanguage == Language.Korean;
            _statusToastLabel.text = SumiThemeAssets.GetDefaultTurnStatus(_currentTurn, isKo);
            _statusToast.AddToClassList("status-toast--visible");
            _statusToast.AddToClassList("status-toast--idle");
        }

        public void ShowStatus(string message, PlayerSide side = PlayerSide.Cho)
        {
            if (_statusToast == null || _statusToastLabel == null) return;

            _hideToastSchedule?.Pause();

            if (string.IsNullOrWhiteSpace(message))
            {
                ShowDefaultTurnStatus();
                return;
            }

            _isShowingTemporaryStatus = true;
            _lastToastSide = side;
            ApplyStatusToastTheme(_selectedDifficulty, side);
            _statusToastLabel.text = message;
            _statusToast.RemoveFromClassList("status-toast--idle");
            _statusToast.AddToClassList("status-toast--visible");

            _hideToastSchedule = _statusToast.schedule.Execute(() =>
            {
                ShowDefaultTurnStatus();
            }).StartingIn(2200);
        }

        public void ShowAdLoading(bool show)
        {
            if (_adLoadingOverlay != null)
            {
                _adLoadingOverlay.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (_btnAdChance != null)
            {
                _btnAdChance.SetEnabled(!show && !_hasUsedAdChance);
            }

            _adSpinnerSchedule?.Pause();
            if (show && _adSpinnerArc != null)
            {
                _adSpinnerSchedule = _adSpinnerArc.schedule.Execute(() =>
                {
                    _adSpinnerAngle = (_adSpinnerAngle + 7f) % 360f;
                    _adSpinnerArc.style.rotate = new Rotate(Angle.Degrees(_adSpinnerAngle));
                }).Every(16);
            }
        }

        private void ShowCheckWarning()
        {
            if (_board == null) return;

            bool isCheck = false;
            foreach (var side in new[] { PlayerSide.Cho, PlayerSide.Han })
            {
                var king = _board.FindKing(side);
                if (king != null && GameRuleValidator.IsInCheck(_board, side))
                {
                    var kingEl = _intersectionElements[king.Position.Col, king.Position.Row];
                    kingEl?.AddToClassList("intersection--check");
                    isCheck = true;
                }
            }

            if (_dangerVignette != null)
            {
                _dangerVignette.EnableInClassList("danger-vignette--active", isCheck);
            }

            if (_boardContainer != null && !_isModalShown)
            {
                _boardContainer.EnableInClassList("board-container--check", isCheck);
            }
        }

        public void SetLastMove(BoardPosition from, BoardPosition to)
        {
            ClearLastMoveDiamond();
            _lastMoveFrom = from;
            _lastMoveTo = to;
            _gridRenderer?.SetLastMoveTrail(from, to);
            UpdateLastMoveHighlight();
        }

        public void ClearLastMove()
        {
            ClearLastMoveDiamond();
            _lastMoveFrom = null;
            _lastMoveTo = null;
            _gridRenderer?.SetLastMoveTrail(null, null);
        }

        private void ClearLastMoveDiamond()
        {
            if (_lastMoveFrom.HasValue)
            {
                var prevEl = _intersectionElements[_lastMoveFrom.Value.Col, _lastMoveFrom.Value.Row];
                var existing = prevEl?.Q<VisualElement>("hint-last-from");
                existing?.RemoveFromHierarchy();
            }
        }

        private void UpdateLastMoveHighlight()
        {
            if (!_lastMoveFrom.HasValue) return;

            var fromPos = _lastMoveFrom.Value;
            var fromEl = _intersectionElements[fromPos.Col, fromPos.Row];
            if (fromEl == null) return;

            bool isOverlapped =
                (_selectedPiece != null && _selectedPiece.Position.Equals(fromPos)) ||
                (_highlightedMoves != null && _highlightedMoves.Contains(fromPos)) ||
                (_highlightedSpawnPositions != null && _highlightedSpawnPositions.Contains(fromPos)) ||
                (_isEliminateMode && _eliminateTargets != null && _eliminateTargets.Contains(fromPos));

            var existing = fromEl.Q<VisualElement>("hint-last-from");
            if (isOverlapped)
            {
                existing?.RemoveFromHierarchy();
            }
            else if (existing == null)
            {
                AddLastFromDiamondHint(fromEl);
            }
        }

        public void SetEliminationMode(bool active, List<BoardPosition> targets)
        {
            ClearSelection();

            _isEliminateMode = active;
            _eliminateTargets = targets ?? new List<BoardPosition>();

            if (_isEliminateMode)
            {
                _btnAdChance?.AddToClassList("ad-chance-btn--active");

                foreach (var pos in _eliminateTargets)
                {
                    AddCaptureBracketHint(pos);
                }
            }
            else
            {
                _btnAdChance?.RemoveFromClassList("ad-chance-btn--active");
                _eliminateTargets.Clear();
            }

            UpdateLastMoveHighlight();
        }

        public void SetAdChanceButtonState(bool used, bool enabled)
        {
            _hasUsedAdChance = used;
            if (_btnAdChance == null) return;

            _btnAdChance.SetEnabled(enabled && !used);

            if (used)
            {
                SetButtonLabel(_btnAdChance, _btnAdLabel, LocalizationManager.Get("Btn_Ad_Chance_Used"));
                _btnAdChance.AddToClassList("ad-chance-btn--disabled");
                _btnAdChance.RemoveFromClassList("ad-chance-btn--active");
                if (_btnAdBg != null) _btnAdBg.style.display = DisplayStyle.None;
            }
            else
            {
                SetButtonLabel(_btnAdChance, _btnAdLabel, LocalizationManager.Get("Btn_Ad_Chance"));
                _btnAdChance.RemoveFromClassList("ad-chance-btn--disabled");
                _btnAdChance.RemoveFromClassList("ad-chance-btn--active");
                if (_btnAdBg != null) _btnAdBg.style.display = DisplayStyle.Flex;
            }
        }

        // ──────────────────────────────────────────────
        // 장군 / 멍군 수묵 오버레이 배너 (_5 ~ _12)
        // ──────────────────────────────────────────────

        public void ShowCallout(CalloutType type, PlayerSide side = PlayerSide.Cho)
        {
            if (_calloutBanner == null) return;

            _hideCalloutSchedule?.Pause();

            _calloutBanner.RemoveFromClassList("callout-banner--check");
            _calloutBanner.RemoveFromClassList("callout-banner--escape");
            _calloutBanner.RemoveFromClassList("callout-banner--side-cho");
            _calloutBanner.RemoveFromClassList("callout-banner--side-han");

            _calloutBanner.AddToClassList($"callout-banner--side-{side.ToString().ToLower()}");

            if (type == CalloutType.Check)
            {
                PlayBoardShake();
                _calloutBanner.AddToClassList("callout-banner--check");
                if (_calloutHanja != null) _calloutHanja.text = "將 軍";
                if (_calloutSubtitle != null) _calloutSubtitle.text = LocalizationManager.Get("Callout_Check");

                if (_board != null)
                {
                    foreach (var s in new[] { PlayerSide.Cho, PlayerSide.Han })
                    {
                        var king = _board.FindKing(s);
                        if (king != null && GameRuleValidator.IsInCheck(_board, s))
                        {
                            _pieceElements.TryGetValue(king, out var kingEl);
                            PlayKingDangerPulse(king.Position, kingEl, side == PlayerSide.Han);
                        }
                    }
                }
            }
            else
            {
                _calloutBanner.AddToClassList("callout-banner--escape");
                if (_calloutHanja != null) _calloutHanja.text = "應 將";
                if (_calloutSubtitle != null) _calloutSubtitle.text = LocalizationManager.Get("Callout_Escape");

                if (_board != null)
                {
                    foreach (var s in new[] { PlayerSide.Cho, PlayerSide.Han })
                    {
                        var king = _board.FindKing(s);
                        if (king != null && !GameRuleValidator.IsInCheck(_board, s))
                        {
                            PlayKingEscapePulse(king.Position, side == PlayerSide.Han);
                        }
                    }
                }
            }

            _calloutBanner.style.display = DisplayStyle.Flex;
            _calloutBanner.RemoveFromClassList("callout-banner--visible");
            _calloutBanner.AddToClassList("callout-banner--hidden");

            _calloutBanner.schedule.Execute(() =>
            {
                _calloutBanner.RemoveFromClassList("callout-banner--hidden");
                _calloutBanner.AddToClassList("callout-banner--visible");
            }).StartingIn(20);

            _hideCalloutSchedule = _calloutBanner.schedule.Execute(() =>
            {
                _calloutBanner.RemoveFromClassList("callout-banner--visible");
                _calloutBanner.AddToClassList("callout-banner--hidden");

                _calloutBanner.schedule.Execute(() =>
                {
                    if (_calloutBanner.ClassListContains("callout-banner--hidden"))
                    {
                        _calloutBanner.style.display = DisplayStyle.None;
                    }
                }).StartingIn(300);
            }).StartingIn(1050);
        }

        private void PlayKingDangerPulse(BoardPosition pos, VisualElement kingEl, bool isEnemyAttack)
        {
            if (_pieceLayer == null) return;

            if (kingEl != null)
            {
                kingEl.AddToClassList("piece-container--danger");
                kingEl.schedule.Execute(() => kingEl.RemoveFromClassList("piece-container--danger")).StartingIn(1050);
            }

            for (int i = 0; i < 2; i++)
            {
                int delay = i * 220;
                var beacon = new VisualElement { pickingMode = PickingMode.Ignore };
                beacon.AddToClassList("king-danger-beacon");
                if (isEnemyAttack) beacon.AddToClassList("king-beacon--enemy");
                PositionOverlayOnCell(beacon, pos);
                _pieceLayer.Add(beacon);

                beacon.schedule.Execute(() => beacon.AddToClassList("king-danger-beacon--play")).StartingIn(delay + 10);
                beacon.schedule.Execute(() => beacon.RemoveFromHierarchy()).StartingIn(delay + 600);
            }
        }

        private void PlayKingEscapePulse(BoardPosition pos, bool isEnemy)
        {
            if (_pieceLayer == null) return;

            var beacon = new VisualElement { pickingMode = PickingMode.Ignore };
            beacon.AddToClassList("king-escape-beacon");
            if (isEnemy) beacon.AddToClassList("king-beacon--enemy");
            PositionOverlayOnCell(beacon, pos);
            _pieceLayer.Add(beacon);

            beacon.schedule.Execute(() => beacon.AddToClassList("king-escape-beacon--play")).StartingIn(10);
            beacon.schedule.Execute(() => beacon.RemoveFromHierarchy()).StartingIn(500);
        }

        private static void SetButtonLabel(Button btn, Label innerLabel, string text)
        {
            if (innerLabel != null)
            {
                innerLabel.text = text;
            }
            else if (btn != null)
            {
                btn.text = text;
            }
        }
    }
}
