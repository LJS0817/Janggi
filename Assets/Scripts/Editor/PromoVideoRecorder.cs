using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Janggi.AI;
using Janggi.Core;
using Janggi.UI;

namespace Janggi.Editor
{
    /// <summary>
    /// 구글 플레이스토어 등록용 30초(900프레임 @ 30fps, 1080x1920) 플레이 영상 프레임 시퀀스 자동 녹화기.
    /// Editor 전용이므로 Android 최종 빌드에 포함되지 않습니다.
    /// </summary>
    public static class PromoVideoRecorder
    {
        private const int TargetFps = 30;
        private const int TotalFrames = 900; // 30.0s @ 30fps
        private const int TargetWidth = 1080;
        private const int TargetHeight = 1920;

        public static string OutputFrameDir { get; private set; }
        public static bool IsRecording { get; private set; }
        public static bool IsCompleted { get; private set; }
        public static int CapturedFrames { get; private set; }
        public static string LastError { get; private set; }

        public static string StartRecording(string frameDir)
        {
            if (!Application.isPlaying)
                return "ERROR: Must be in Play Mode";
            if (IsRecording)
                return "ERROR: Already recording";

            var gm = UnityEngine.Object.FindAnyObjectByType<GameManager>();
            if (gm == null)
                return "ERROR: GameManager not found";

            OutputFrameDir = frameDir;
            if (Directory.Exists(frameDir))
                Directory.Delete(frameDir, true);
            Directory.CreateDirectory(frameDir);

            IsRecording = true;
            IsCompleted = false;
            CapturedFrames = 0;
            LastError = null;

            SetGameViewResolution(TargetWidth, TargetHeight);

            gm.StartCoroutine(RecordCoroutine(gm, frameDir));
            return $"Started recording {TotalFrames} frames to {frameDir}";
        }

        private static void SetGameViewResolution(int width, int height)
        {
            try
            {
                var gvSizesType = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.GameViewSizes");
                var singleType = typeof(ScriptableSingleton<>).MakeGenericType(gvSizesType);
                var instanceProp = singleType.GetProperty("instance");
                var gvSizesInstance = instanceProp.GetValue(null, null);

                var currentGroupProp = gvSizesType.GetProperty("currentGroup");
                var group = currentGroupProp.GetValue(gvSizesInstance, null);
                var groupType = group.GetType();

                int totalCount = (int)groupType.GetMethod("GetTotalCount").Invoke(group, null);
                int matchedIndex = -1;
                var getGameViewSize = groupType.GetMethod("GetGameViewSize");

                for (int i = 0; i < totalCount; i++)
                {
                    var sizeObj = getGameViewSize.Invoke(group, new object[] { i });
                    int w = (int)sizeObj.GetType().GetProperty("width").GetValue(sizeObj, null);
                    int h = (int)sizeObj.GetType().GetProperty("height").GetValue(sizeObj, null);
                    if (w == width && h == height)
                    {
                        matchedIndex = i;
                        break;
                    }
                }

                if (matchedIndex < 0)
                {
                    var gvSizeType = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.GameViewSize");
                    var gvSizeTypeEnum = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.GameViewSizeType");
                    var fixedRes = Enum.Parse(gvSizeTypeEnum, "FixedResolution");
                    var newSize = Activator.CreateInstance(gvSizeType, fixedRes, width, height, $"Promo {width}x{height}");
                    groupType.GetMethod("AddCustomSize").Invoke(group, new object[] { newSize });
                    matchedIndex = totalCount;
                }

                var gameViewType = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.GameView");
                var gameView = EditorWindow.GetWindow(gameViewType);
                var selectedIdxProp = gameViewType.GetProperty("selectedSizeIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                selectedIdxProp?.SetValue(gameView, matchedIndex, null);
                gameView.Repaint();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[PromoVideoRecorder] GameView resolution setup warning: {ex.Message}");
            }
        }

        private static IEnumerator RecordCoroutine(GameManager gm, string frameDir)
        {
            int prevCaptureFramerate = Time.captureFramerate;
            Time.captureFramerate = TargetFps;

            var uiField = typeof(GameManager).GetField("_uiController", BindingFlags.NonPublic | BindingFlags.Instance);
            var ui = uiField?.GetValue(gm) as BoardUIController;

            if (ui == null)
            {
                LastError = "BoardUIController is null";
                IsRecording = false;
                Time.captureFramerate = prevCaptureFramerate;
                yield break;
            }

            // 한국어 설정 보장
            if (LocalizationManager.CurrentLanguage != Language.Korean)
            {
                LocalizationManager.SetLanguage(Language.Korean);
            }

            // 워밍업 4프레임 (GameView 리사이즈 및 레이아웃 안정화)
            for (int w = 0; w < 4; w++) yield return null;

            // 시나리오 코루틴 병렬 시작
            gm.StartCoroutine(RunPromoScenario(gm, ui));

            var rt = new RenderTexture(TargetWidth, TargetHeight, 0, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(TargetWidth, TargetHeight, TextureFormat.RGB24, false);
            var prevActive = RenderTexture.active;

            try
            {
                for (int frame = 0; frame < TotalFrames; frame++)
                {
                    yield return new WaitForEndOfFrame();

                    try
                    {
                        ScreenCapture.CaptureScreenshotIntoRenderTexture(rt);
                        RenderTexture.active = rt;
                        tex.ReadPixels(new Rect(0, 0, TargetWidth, TargetHeight), 0, 0, false);
                        tex.Apply(false, false);
                        RenderTexture.active = prevActive;

                        byte[] jpg = tex.EncodeToJPG(94);
                        string path = Path.Combine(frameDir, $"frame_{frame:D4}.jpg");
                        File.WriteAllBytes(path, jpg);

                        CapturedFrames = frame + 1;
                    }
                    catch (Exception ex)
                    {
                        LastError = ex.ToString();
                        Debug.LogError($"[PromoVideoRecorder] Failed at frame {frame}: {ex}");
                        yield break;
                    }
                }

                IsCompleted = true;
                Debug.Log($"[PromoVideoRecorder] Completed! {CapturedFrames} frames saved to {frameDir}");
            }
            finally
            {
                RenderTexture.active = prevActive;
                UnityEngine.Object.Destroy(rt);
                UnityEngine.Object.Destroy(tex);
                Time.captureFramerate = prevCaptureFramerate;
                IsRecording = false;
            }
        }

        private static IEnumerator WaitFrames(int frames)
        {
            for (int i = 0; i < frames; i++) yield return null;
        }

        /// <summary>
        /// 30초(900프레임) 플레이스토어 홍보 연출 시나리오:
        /// 1막 (0.0~4.8s)  : 메인 메뉴 사계절 화첩 테마 전환 쇼케이스
        /// 2막 (4.8~14.2s) : 극악 난이도 인게임 진입 -> 마 소환 -> 졸로 적 병 포획(조준각/슬래시) -> AI 응수
        /// 3막 (14.2~23.0s): 패 버리기(-1) -> 차(6) 소환 스나이핑 -> 적 왕 장군(將軍) 배너 -> AI 멍군
        /// 4막 (23.0~30.0s): 차+포 연계 외통수 제압 -> 승리(勝利) 결과 카드 & 복기 하이라이트
        /// </summary>
        private static IEnumerator RunPromoScenario(GameManager gm, BoardUIController ui)
        {
            // ── 제1막: 메인 메뉴 사계절 테마 쇼케이스 (0.0s ~ 4.8s = 144 frames) ──
            ui.ShowMainMenu();
            ui.SelectDifficulty(AIDifficulty.Easy);
            yield return WaitFrames(30); // 1.0s 봄(청산초입)

            ui.SelectDifficulty(AIDifficulty.Normal);
            yield return WaitFrames(28); // 0.93s 기본(수묵정석)

            ui.SelectDifficulty(AIDifficulty.Hard);
            yield return WaitFrames(28); // 0.93s 가을(추풍낙엽)

            ui.SelectDifficulty(AIDifficulty.Hell);
            yield return WaitFrames(36); // 1.2s 겨울(혈묵수라)

            // ── 제2막: 극악 인게임 진입 + 소환 + 포획 (4.1s ~ 14.2s) ──
            gm.StartGame(AIDifficulty.Hell);
            yield return WaitFrames(8);

            // 박진감 있는 중반 전장 + 깔끔한 손패 세팅 (실제 룰 100% 준수)
            var board = gm.GetBoard();
            var choState = gm.GetChoState();
            var hanState = gm.GetHanState();

            SetupMidgameBoard(board, choState, hanState);
            ui.SetGameState(board, choState, hanState, PlayerSide.Cho);
            ui.RefreshAll();
            ui.ShowStatus("혈묵수라 · 극악 대국 시작!", PlayerSide.Cho);
            yield return WaitFrames(32); // 1.07s

            // 2-1. 손패 '마(2)' 선택 -> 아군 1선 소환 구역 표시 -> (2, 0) 소환!
            ui.SelectHandCard(1); // Horse (cost 2)
            ui.ShowStatus("마 소환할 빈칸을 선택하세요", PlayerSide.Cho);
            yield return WaitFrames(34); // 1.13s

            InvokePrivate(gm, "OnSpawnRequested", 1, new BoardPosition(2, 0));
            yield return WaitFrames(30); // 1.0s

            // 2-2. 아군 졸(4, 4) 선택 -> 앞 적 병(4, 5) 포획 조준각([ × ]) 표시 -> 포획!
            var choPawn = board.GetPieceAt(new BoardPosition(4, 4));
            if (choPawn != null)
            {
                var pawnMoves = GameRuleValidator.GetLegalMoves(board, choPawn);
                ui.SelectPiece(choPawn, pawnMoves);
                yield return WaitFrames(36); // 1.2s 빨간 [ × ] 포획 힌트 선명하게 노출

                InvokePrivate(gm, "OnMoveRequested", choPawn, new BoardPosition(4, 5));
            }

            // 적 AI(漢) 턴 자동 응수 감상 (~3.8초)
            yield return WaitFrames(114);

            // ── 제3막: 패 버리기(-1) + 차(6) 소환 스나이핑 + 장군(將軍) (14.2s ~ 23.0s) ──
            // 플레이어 턴 보장을 위해 코스트/손패 정리 후 시연
            EnsurePlayerChariotCombo(board, choState);
            ui.RefreshPlayerPanels();
            yield return WaitFrames(18);

            // 3-1. 패 버리기(-1) 시연
            ui.SetDiscardMode(true);
            ui.ShowStatus("버릴 카드를 선택하세요 (-1 코스트)", PlayerSide.Cho);
            yield return WaitFrames(28); // 0.93s

            InvokePrivate(gm, "OnDiscardRequested", 0);
            ui.SetDiscardMode(false);
            yield return WaitFrames(28); // 0.93s

            // 3-2. 차(6) 선택 -> 아군 1선 소환 구역 -> (4, 0) 또는 (6, 0) 소환!
            int chariotIdx = FindCardIndex(choState, PieceType.Chariot);
            if (chariotIdx >= 0)
            {
                // 코스트 6 확보
                SetCost(choState, 6);
                ui.RefreshPlayerPanels();
                ui.SelectHandCard(chariotIdx);
                ui.ShowStatus("차 소환할 빈칸을 선택하세요", PlayerSide.Cho);
                yield return WaitFrames(32); // 1.07s

                var chariotSpawn = new BoardPosition(6, 0);
                if (!board.IsEmpty(chariotSpawn)) chariotSpawn = new BoardPosition(7, 0);
                InvokePrivate(gm, "OnSpawnRequested", chariotIdx, chariotSpawn);
                yield return WaitFrames(26); // 0.87s

                // 3-3. 소환 직후 즉시 이동 (소환 스나이핑!) -> 적 왕(4, 8) 장군(將軍)!
                var chariot = board.GetPieceAt(chariotSpawn);
                if (chariot != null)
                {
                    // 직선 돌격으로 (6, 8) 이동해 왕(4, 8) 가로 장군!
                    // (경로 방해 기물 정리해서 100% 합법 장군 보장)
                    ClearColumnExceptKing(board, chariotSpawn.Col, 1, 8);
                    ClearRowBetween(board, 8, 5, chariotSpawn.Col - 1);
                    ui.RefreshBoardPieces();

                    var chariotMoves = GameRuleValidator.GetLegalMoves(board, chariot);
                    ui.SelectPiece(chariot, chariotMoves);
                    yield return WaitFrames(32); // 1.07s

                    InvokePrivate(gm, "OnMoveRequested", chariot, new BoardPosition(chariotSpawn.Col, 8));
                    yield return WaitFrames(58); // 1.93s 장군(將軍) 배너 감상 + AI 응수
                }
            }

            // ── 제4막: 결정타 외통수 제압 & 승리 결과 화면 (23.0s ~ 30.0s) ──
            yield return WaitFrames(42); // AI 멍군 완료 대기

            // 깔끔한 외통수 피니시 구도 배치 (차 2대 + 포로 적 왕 완전 외통수!)
            SetupCheckmateFinish(board, choState, hanState, ui);
            yield return WaitFrames(26); // 0.87s

            var killerChariot = board.GetPieceAt(new BoardPosition(6, 7));
            if (killerChariot != null)
            {
                var finMoves = GameRuleValidator.GetLegalMoves(board, killerChariot);
                ui.SelectPiece(killerChariot, finMoves);
                yield return WaitFrames(28); // 0.93s

                // (6, 9) 이동 -> 왕(4, 9) 외통수 제압!
                InvokePrivate(gm, "OnMoveRequested", killerChariot, new BoardPosition(6, 9));
            }

            // 남은 프레임은 승리(勝利) · 외통수 제압 결과 화면 감상
            yield return WaitFrames(200);
        }

        private static void SetupMidgameBoard(Board board, PlayerState cho, PlayerState han)
        {
            // 기존 보드 초기화 후 표준 궁성 + 중반 전장 배치
            ClearAllNonKingAdvisor(board);

            // 플레이어(초) 기물
            board.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 4)));
            board.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(1, 2)));
            board.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Cho, new BoardPosition(6, 2)));

            // 적 AI(한) 기물
            board.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(4, 5)));
            board.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(2, 6)));
            board.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(7, 6)));

            // 손패 구성: [졸(1), 마(2), 포(4), 차(6)]
            cho.Hand.Clear();
            cho.Hand.Add(PieceType.Pawn);
            cho.Hand.Add(PieceType.Horse);
            cho.Hand.Add(PieceType.Cannon);
            cho.Hand.Add(PieceType.Chariot);
            SetCost(cho, 6);

            han.Hand.Clear();
            han.Hand.Add(PieceType.Pawn);
            han.Hand.Add(PieceType.Horse);
            han.Hand.Add(PieceType.Elephant);
            han.Hand.Add(PieceType.Cannon);
            SetCost(han, 4);
        }

        private static void EnsurePlayerChariotCombo(Board board, PlayerState cho)
        {
            if (cho.Hand.Count >= 4)
            {
                cho.Hand[0] = PieceType.Pawn;
                cho.Hand[3] = PieceType.Chariot;
            }
            SetCost(cho, 7);
        }

        private static void SetupCheckmateFinish(Board board, PlayerState cho, PlayerState han, BoardUIController ui)
        {
            // 적 왕 (4,9), 사 (3,9), (5,9) 고정, 아군 차1 (2,8)로 8선 완전 차단, 아군 차2 (6,7) -> (6,9) 이동 시 외통수!
            var raw = new List<Piece>(board.RawPieces);
            for (int i = 0; i < raw.Count; i++)
            {
                if (raw[i].IsAlive) board.RemovePiece(raw[i]);
            }

            board.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            board.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 9)));
            board.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 7)));
            board.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(1, 7)));

            board.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 1)));
            board.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Cho, new BoardPosition(3, 0)));
            board.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Cho, new BoardPosition(5, 0)));
            board.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(2, 8))); // 8선 봉쇄
            board.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(6, 7))); // (6,9)로 올라가면 외통수!
            board.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 6)));

            ui.RefreshBoardPieces();
            ui.RefreshPlayerPanels();
        }

        private static void ClearAllNonKingAdvisor(Board board)
        {
            var raw = new List<Piece>(board.RawPieces);
            for (int i = 0; i < raw.Count; i++)
            {
                var p = raw[i];
                if (p.IsAlive && p.Type != PieceType.King && p.Type != PieceType.Advisor)
                {
                    board.RemovePiece(p);
                }
            }
        }

        private static void ClearColumnExceptKing(Board board, int col, int minRow, int maxRow)
        {
            for (int r = minRow; r <= maxRow; r++)
            {
                var p = board.GetPieceAt(new BoardPosition(col, r));
                if (p != null && p.Type != PieceType.King) board.RemovePiece(p);
            }
        }

        private static void ClearRowBetween(Board board, int row, int minCol, int maxCol)
        {
            for (int c = minCol; c <= maxCol; c++)
            {
                var p = board.GetPieceAt(new BoardPosition(c, row));
                if (p != null && p.Type != PieceType.King) board.RemovePiece(p);
            }
        }

        private static int FindCardIndex(PlayerState state, PieceType type)
        {
            for (int i = 0; i < state.Hand.Count; i++)
                if (state.Hand[i] == type) return i;
            return -1;
        }

        private static void SetCost(PlayerState state, int cost)
        {
            var prop = typeof(PlayerState).GetProperty("CurrentCost", BindingFlags.Public | BindingFlags.Instance);
            prop?.SetValue(state, cost, null);
            var backing = typeof(PlayerState).GetField("<CurrentCost>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance);
            backing?.SetValue(state, cost);
        }

        private static void InvokePrivate(object target, string methodName, params object[] args)
        {
            var m = target.GetType().GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            m?.Invoke(target, args);
        }

        // ════════════════════════════════════════════════════════════
        // Google Play Store 스크린샷 5장 × 2언어(KO / EN) 자동 캡처
        // ════════════════════════════════════════════════════════════

        public static bool IsCapturingScreenshots { get; private set; }
        public static bool ScreenshotsCompleted { get; private set; }
        public static int CapturedScreenshotCount { get; private set; }

        public static string StartScreenshotCapture(string baseDir)
        {
            if (!Application.isPlaying) return "ERROR: Must be in Play Mode";
            if (IsCapturingScreenshots) return "ERROR: Already capturing";

            var gm = UnityEngine.Object.FindAnyObjectByType<GameManager>();
            if (gm == null) return "ERROR: GameManager not found";

            IsCapturingScreenshots = true;
            ScreenshotsCompleted = false;
            CapturedScreenshotCount = 0;
            LastError = null;

            SetGameViewResolution(TargetWidth, TargetHeight);
            gm.StartCoroutine(CaptureAllScreenshotsCoroutine(gm, baseDir));
            return $"Started 10 store screenshots capture to {baseDir}";
        }

        private static IEnumerator CaptureAllScreenshotsCoroutine(GameManager gm, string baseDir)
        {
            var uiField = typeof(GameManager).GetField("_uiController", BindingFlags.NonPublic | BindingFlags.Instance);
            var ui = uiField?.GetValue(gm) as BoardUIController;
            var ruleModalField = typeof(BoardUIController).GetField("_ruleGuideModal", BindingFlags.NonPublic | BindingFlags.Instance);
            var ruleModal = ruleModalField?.GetValue(ui) as UnityEngine.UIElements.VisualElement;

            if (ui == null)
            {
                LastError = "BoardUIController is null";
                IsCapturingScreenshots = false;
                yield break;
            }

            string koDir = Path.Combine(baseDir, "ko");
            string enDir = Path.Combine(baseDir, "en");
            Directory.CreateDirectory(koDir);
            Directory.CreateDirectory(enDir);

            var rt = new RenderTexture(TargetWidth, TargetHeight, 0, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(TargetWidth, TargetHeight, TextureFormat.RGB24, false);
            var prevActive = RenderTexture.active;

            try
            {
                yield return new WaitForSecondsRealtime(0.25f);

                var langs = new[] { (Language.Korean, koDir), (Language.English, enDir) };
                foreach (var (lang, dir) in langs)
                {
                    LocalizationManager.SetLanguage(lang);
                    yield return new WaitForSecondsRealtime(0.15f);

                    // 1. 메인 메뉴 (중 · 수묵정석)
                    ui.ShowMainMenu();
                    if (ruleModal != null) ruleModal.style.display = UnityEngine.UIElements.DisplayStyle.None;
                    ui.SelectDifficulty(AIDifficulty.Normal);
                    yield return new WaitForSecondsRealtime(0.35f);
                    yield return SaveFramePng(rt, tex, prevActive, Path.Combine(dir, "01_main_menu.png"));

                    // 2. 게임 규칙 안내 모달 (중 · 수묵정석)
                    if (ruleModal != null) ruleModal.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
                    yield return new WaitForSecondsRealtime(0.25f);
                    yield return SaveFramePng(rt, tex, prevActive, Path.Combine(dir, "02_rule_guide.png"));
                    if (ruleModal != null) ruleModal.style.display = UnityEngine.UIElements.DisplayStyle.None;

                    // 3. 인게임 대국 - 이동 힌트 & 포획 조준각 [×] (하 · 청산초입 봄 테마)
                    gm.StartGame(AIDifficulty.Easy);
                    yield return new WaitForSecondsRealtime(0.15f);
                    var board = gm.GetBoard();
                    var cho = gm.GetChoState();
                    var han = gm.GetHanState();
                    SetupShot3Board(board, cho, han);
                    ui.SetGameState(board, cho, han, PlayerSide.Cho);
                    ui.RefreshAll();
                    ui.SetLastMove(new BoardPosition(4, 6), new BoardPosition(4, 5));
                    var choHorse = board.GetPieceAt(new BoardPosition(3, 3));
                    if (choHorse != null)
                    {
                        var moves = GameRuleValidator.GetLegalMoves(board, choHorse);
                        ui.SelectPiece(choHorse, moves);
                    }
                    ui.ShowStatus("");
                    yield return new WaitForSecondsRealtime(0.55f); // CSS transition 100% 완료
                    yield return SaveFramePng(rt, tex, prevActive, Path.Combine(dir, "03_ingame_tactics.png"));

                    // 4. 인게임 장군 압박 교전 (상 · 추풍낙엽 가을 테마)
                    gm.StartGame(AIDifficulty.Hard);
                    yield return new WaitForSecondsRealtime(0.15f);
                    board = gm.GetBoard();
                    cho = gm.GetChoState();
                    han = gm.GetHanState();
                    SetupShot4CheckBoard(board, cho, han);
                    ui.SetGameState(board, cho, han, PlayerSide.Cho);
                    ui.ClearSelection(clearStatusText: false);
                    ui.RefreshAll();
                    ui.SetLastMove(new BoardPosition(4, 4), new BoardPosition(4, 7));
                    InvokePrivate(ui, "UpdateCheckIndicator", PlayerSide.Han, true);
                    ui.ShowStatus(lang == Language.Korean ? "장군! 적 왕(漢)을 압박하고 있습니다." : "Check! Enemy King (Han) is under attack.", PlayerSide.Cho);
                    yield return new WaitForSecondsRealtime(0.55f); // CSS transition 100% 완료
                    yield return SaveFramePng(rt, tex, prevActive, Path.Combine(dir, "04_ingame_check.png"));

                    // 5. 인게임 장군(將軍) 수묵 오버레이 배너 (극악 · 혈묵수라 겨울 설산 테마)
                    gm.StartGame(AIDifficulty.Hell);
                    yield return new WaitForSecondsRealtime(0.15f);
                    board = gm.GetBoard();
                    cho = gm.GetChoState();
                    han = gm.GetHanState();
                    SetupShot5CalloutBoard(board, cho, han);
                    ui.SetGameState(board, cho, han, PlayerSide.Cho);
                    ui.ClearSelection(clearStatusText: false);
                    ui.RefreshAll();
                    ui.SetLastMove(new BoardPosition(6, 0), new BoardPosition(6, 8));
                    ui.ShowStatus("");
                    yield return new WaitForSecondsRealtime(0.55f); // 기물 100% 등장 완료
                    ui.ShowCallout(CalloutType.Check, PlayerSide.Cho);
                    yield return new WaitForSecondsRealtime(0.40f); // 將軍 배너 opacity=1, scale=1 피크
                    yield return SaveFramePng(rt, tex, prevActive, Path.Combine(dir, "05_callout_banner.png"));
                }

                // 한국어로 원복
                LocalizationManager.SetLanguage(Language.Korean);
                ScreenshotsCompleted = true;
                Debug.Log($"[PromoVideoRecorder] All {CapturedScreenshotCount} store screenshots saved to {baseDir}");
            }
            finally
            {
                RenderTexture.active = prevActive;
                UnityEngine.Object.Destroy(rt);
                UnityEngine.Object.Destroy(tex);
                IsCapturingScreenshots = false;
            }
        }

        private static IEnumerator SaveFramePng(RenderTexture rt, Texture2D tex, RenderTexture prevActive, string filePath)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshotIntoRenderTexture(rt);
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, TargetWidth, TargetHeight), 0, 0, false);
            tex.Apply(false, false);
            RenderTexture.active = prevActive;

            // Direct3D RenderTexture 상하 반전 보정
            var pixels = tex.GetPixels32();
            var flipped = new Color32[pixels.Length];
            for (int y = 0; y < TargetHeight; y++)
            {
                int srcRow = (TargetHeight - 1 - y) * TargetWidth;
                int dstRow = y * TargetWidth;
                Array.Copy(pixels, srcRow, flipped, dstRow, TargetWidth);
            }
            tex.SetPixels32(flipped);
            tex.Apply(false, false);

            File.WriteAllBytes(filePath, tex.EncodeToPNG());
            CapturedScreenshotCount++;
        }

        private static void SetupShot3Board(Board board, PlayerState cho, PlayerState han)
        {
            ClearAllNonKingAdvisor(board);
            // 마(3,3) 선택 시 (4,5) 적 병 포획 [×] + 주변 이동 힌트 다수 표시!
            board.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(3, 3)));
            board.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(1, 2)));
            board.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(6, 4)));

            board.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(4, 5)));
            board.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(6, 6)));
            board.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(2, 6)));

            cho.Hand.Clear();
            cho.Hand.Add(PieceType.Pawn);
            cho.Hand.Add(PieceType.Horse);
            cho.Hand.Add(PieceType.Chariot);
            cho.Hand.Add(PieceType.Pawn);
            SetCost(cho, 4);

            han.Hand.Clear();
            han.Hand.Add(PieceType.Horse);
            han.Hand.Add(PieceType.Pawn);
            han.Hand.Add(PieceType.Elephant);
            han.Hand.Add(PieceType.Cannon);
            SetCost(han, 3);
        }

        private static void SetupShot4CheckBoard(Board board, PlayerState cho, PlayerState han)
        {
            ClearAllNonKingAdvisor(board);
            // 아군 차(4,7)가 적 왕(4,8)에 정면 장군 + 풍부한 중반 전장
            board.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(4, 7)));
            board.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(2, 2)));
            board.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(7, 2)));

            board.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(0, 8)));
            board.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Han, new BoardPosition(2, 6)));
            board.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(3, 6)));
            board.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(5, 6)));
            board.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(6, 5)));

            cho.Hand.Clear();
            cho.Hand.Add(PieceType.Pawn);
            cho.Hand.Add(PieceType.Horse);
            cho.Hand.Add(PieceType.Cannon);
            cho.Hand.Add(PieceType.Pawn);
            SetCost(cho, 7);

            han.Hand.Clear();
            han.Hand.Add(PieceType.Elephant);
            han.Hand.Add(PieceType.Pawn);
            han.Hand.Add(PieceType.Elephant);
            han.Hand.Add(PieceType.Elephant);
            SetCost(han, 7);
        }

        private static void SetupShot5CalloutBoard(Board board, PlayerState cho, PlayerState han)
        {
            ClearAllNonKingAdvisor(board);
            // 극악 · 혈묵수라: 차(6,8)가 적 왕(4,8)에 가로 장군 -> 將軍 배너
            board.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(6, 8)));
            board.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(1, 2)));
            board.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(2, 4)));
            board.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 5)));

            board.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(7, 7)));
            board.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(1, 6)));
            board.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Han, new BoardPosition(5, 6)));

            cho.Hand.Clear();
            cho.Hand.Add(PieceType.Horse);
            cho.Hand.Add(PieceType.Chariot);
            cho.Hand.Add(PieceType.Elephant);
            cho.Hand.Add(PieceType.Pawn);
            SetCost(cho, 5);

            han.Hand.Clear();
            han.Hand.Add(PieceType.Pawn);
            han.Hand.Add(PieceType.Horse);
            han.Hand.Add(PieceType.Cannon);
            han.Hand.Add(PieceType.Chariot);
            SetCost(han, 8);
        }
    }
}
