using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Janggi.Core;
using Janggi.Core.Movement;

namespace Janggi.Tests.EditMode
{
    /// <summary>
    /// 장기 핵심 게임 규칙(행마법, 궁성 대각선, 포 특수 규칙, 장군/외통/교착/빅장, 소환 구역, 코스트/손패)
    /// 30개 고유 시나리오 테스트 스위트 (R01 ~ R30).
    /// </summary>
    [TestFixture]
    public class JanggiCoreRulesTests
    {
        private static PlayerState MakeState(PlayerSide side, int cost, params PieceType[] cards)
        {
            var st = new PlayerState(side);
            st.Hand.Clear();
            foreach (var c in cards) st.Hand.Add(c);
            typeof(PlayerState).GetProperty("CurrentCost")?.SetValue(st, cost);
            return st;
        }

        // ──────────────────────────────────────────────
        // 1. 보드 초기화 및 기물 속성 (R01 ~ R03)
        // ──────────────────────────────────────────────

        [Test]
        public void R01_InitialBoardSetup_HasOnlyKingsAndAdvisorsAtStandardPositions()
        {
            var b = new Board();
            b.SetupInitialPosition();

            Assert.AreEqual(6, b.GetAllPieces().Count);
            Assert.AreEqual(new BoardPosition(4, 1), b.FindKing(PlayerSide.Cho).Position);
            Assert.AreEqual(new BoardPosition(4, 8), b.FindKing(PlayerSide.Han).Position);

            Assert.AreEqual(PieceType.Advisor, b.GetPieceAt(new BoardPosition(3, 0)).Type);
            Assert.AreEqual(PieceType.Advisor, b.GetPieceAt(new BoardPosition(5, 0)).Type);
            Assert.AreEqual(PieceType.Advisor, b.GetPieceAt(new BoardPosition(3, 9)).Type);
            Assert.AreEqual(PieceType.Advisor, b.GetPieceAt(new BoardPosition(5, 9)).Type);

            Assert.AreEqual(0, b.GetTotalPieceCost(PlayerSide.Cho));
            Assert.AreEqual(0, b.GetTotalPieceCost(PlayerSide.Han));
        }

        [Test]
        public void R02_PieceCostsAndSummonableFlags_MatchSpec()
        {
            Assert.AreEqual(0, PieceType.King.GetCost());
            Assert.AreEqual(0, PieceType.Advisor.GetCost());
            Assert.AreEqual(1, PieceType.Pawn.GetCost());
            Assert.AreEqual(2, PieceType.Horse.GetCost());
            Assert.AreEqual(2, PieceType.Elephant.GetCost());
            Assert.AreEqual(4, PieceType.Cannon.GetCost());
            Assert.AreEqual(6, PieceType.Chariot.GetCost());

            Assert.IsFalse(PieceType.King.IsSummonable());
            Assert.IsFalse(PieceType.Advisor.IsSummonable());
            Assert.IsTrue(PieceType.Pawn.IsSummonable());
            Assert.IsTrue(PieceType.Horse.IsSummonable());
            Assert.IsTrue(PieceType.Elephant.IsSummonable());
            Assert.IsTrue(PieceType.Cannon.IsSummonable());
            Assert.IsTrue(PieceType.Chariot.IsSummonable());
        }

        [Test]
        public void R03_BoardMakeAndUndoMove_RestoresCapturedPieceAndGridExactly()
        {
            var b = new Board();
            b.SetupInitialPosition();
            var attacker = new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(2, 5));
            var victim = new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(2, 2));
            b.PlacePiece(attacker);
            b.PlacePiece(victim);

            var undo = b.MakeMove(attacker, new BoardPosition(2, 2));
            Assert.IsFalse(victim.IsAlive);
            Assert.AreSame(attacker, b.GetPieceAt(new BoardPosition(2, 2)));
            Assert.IsNull(b.GetPieceAt(new BoardPosition(2, 5)));

            b.UndoMove(undo);
            Assert.IsTrue(victim.IsAlive);
            Assert.AreSame(attacker, b.GetPieceAt(new BoardPosition(2, 5)));
            Assert.AreSame(victim, b.GetPieceAt(new BoardPosition(2, 2)));
            Assert.AreEqual(new BoardPosition(2, 5), attacker.Position);
            Assert.AreEqual(new BoardPosition(2, 2), victim.Position);
        }

        // ──────────────────────────────────────────────
        // 2. 행마법 (R04 ~ R15)
        // ──────────────────────────────────────────────

        [Test]
        public void R04_KingAndAdvisor_RestrictedToOwnPalace()
        {
            var b = new Board();
            var choKing = new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(3, 2));
            var hanAdv = new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(5, 7));
            b.PlacePiece(choKing);
            b.PlacePiece(hanAdv);

            var kingMoves = MoveRuleFactory.GetValidMoves(b, choKing);
            Assert.IsTrue(kingMoves.All(m => m.IsInsidePalace(PlayerSide.Cho)));
            Assert.IsFalse(kingMoves.Contains(new BoardPosition(2, 2)));
            Assert.IsFalse(kingMoves.Contains(new BoardPosition(3, 3)));

            var advMoves = MoveRuleFactory.GetValidMoves(b, hanAdv);
            Assert.IsTrue(advMoves.All(m => m.IsInsidePalace(PlayerSide.Han)));
            Assert.IsFalse(advMoves.Contains(new BoardPosition(6, 7)));
            Assert.IsFalse(advMoves.Contains(new BoardPosition(5, 6)));
        }

        [Test]
        public void R05_KingAndAdvisor_PalaceDiagonalOnlyViaCenter()
        {
            var b = new Board();
            // 궁성 변의 중점 (3,1)에서는 대각선(4,0 / 4,2) 이동 불가
            var midKing = new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(3, 1));
            b.PlacePiece(midKing);
            var midMoves = MoveRuleFactory.GetValidMoves(b, midKing);
            Assert.IsFalse(midMoves.Contains(new BoardPosition(4, 0)));
            Assert.IsFalse(midMoves.Contains(new BoardPosition(4, 2)));
            Assert.IsTrue(midMoves.Contains(new BoardPosition(4, 1)));

            // 궁성 중앙 (4,8)에서는 4개 꼭짓점 대각선 모두 가능
            var centerKing = new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 8));
            b.PlacePiece(centerKing);
            var centerMoves = MoveRuleFactory.GetValidMoves(b, centerKing);
            Assert.IsTrue(centerMoves.Contains(new BoardPosition(3, 7)));
            Assert.IsTrue(centerMoves.Contains(new BoardPosition(5, 7)));
            Assert.IsTrue(centerMoves.Contains(new BoardPosition(3, 9)));
            Assert.IsTrue(centerMoves.Contains(new BoardPosition(5, 9)));
        }

        [Test]
        public void R06_Pawn_ForwardAndSidewaysOnly_NoBackward()
        {
            var b = new Board();
            var choPawn = new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 4));
            var hanPawn = new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(6, 5));
            b.PlacePiece(choPawn);
            b.PlacePiece(hanPawn);

            var choMoves = MoveRuleFactory.GetValidMoves(b, choPawn);
            CollectionAssert.AreEquivalent(
                new[] { new BoardPosition(4, 5), new BoardPosition(3, 4), new BoardPosition(5, 4) },
                choMoves);

            var hanMoves = MoveRuleFactory.GetValidMoves(b, hanPawn);
            CollectionAssert.AreEquivalent(
                new[] { new BoardPosition(6, 4), new BoardPosition(5, 5), new BoardPosition(7, 5) },
                hanMoves);
        }

        [Test]
        public void R07_Pawn_PalaceForwardDiagonalAllowed_BackwardDiagonalForbidden()
        {
            var b = new Board();
            // 한 병이 초 궁성 (3,2)에 있을 때 전방(row-1) 대각선 (4,1) 허용
            var hanPawnCorner = new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(3, 2));
            b.PlacePiece(hanPawnCorner);
            var movesCorner = MoveRuleFactory.GetValidMoves(b, hanPawnCorner);
            Assert.IsTrue(movesCorner.Contains(new BoardPosition(4, 1)));

            // 한 병이 초 궁성 중앙 (4,1)에 있을 때 전방 대각선 (3,0), (5,0)은 허용되지만 후방 대각선 (3,2), (5,2)는 금지
            var b2 = new Board();
            var hanPawnCenter = new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(4, 1));
            b2.PlacePiece(hanPawnCenter);
            var movesCenter = MoveRuleFactory.GetValidMoves(b2, hanPawnCenter);
            Assert.IsTrue(movesCenter.Contains(new BoardPosition(3, 0)));
            Assert.IsTrue(movesCenter.Contains(new BoardPosition(5, 0)));
            Assert.IsFalse(movesCenter.Contains(new BoardPosition(3, 2)));
            Assert.IsFalse(movesCenter.Contains(new BoardPosition(5, 2)));
        }

        [Test]
        public void R08_Horse_EightDirectionsAndLegBlocking()
        {
            var b = new Board();
            var horse = new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(4, 5));
            b.PlacePiece(horse);

            Assert.AreEqual(8, MoveRuleFactory.GetValidMoves(b, horse).Count);

            // 위쪽 멱 (4,6)과 왼쪽 멱 (3,5) 차단
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(4, 6)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(3, 5)));

            var blockedMoves = MoveRuleFactory.GetValidMoves(b, horse);
            Assert.AreEqual(4, blockedMoves.Count);
            Assert.IsFalse(blockedMoves.Contains(new BoardPosition(3, 7)));
            Assert.IsFalse(blockedMoves.Contains(new BoardPosition(5, 7)));
            Assert.IsFalse(blockedMoves.Contains(new BoardPosition(2, 6)));
            Assert.IsFalse(blockedMoves.Contains(new BoardPosition(2, 4)));
        }

        [Test]
        public void R09_Elephant_TwoStageLegBlocking()
        {
            var b = new Board();
            var elephant = new Piece(PieceType.Elephant, PlayerSide.Han, new BoardPosition(4, 5));
            b.PlacePiece(elephant);
            Assert.AreEqual(8, MoveRuleFactory.GetValidMoves(b, elephant).Count);

            // 1단계 멱 (4,6) 차단 -> (2,8), (6,8) 둘 다 차단
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 6)));
            // 2단계 멱 (5,3)만 차단 -> (6,2)만 차단되고 (2,2)는 유지
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(5, 3)));

            var moves = MoveRuleFactory.GetValidMoves(b, elephant);
            Assert.IsFalse(moves.Contains(new BoardPosition(2, 8)));
            Assert.IsFalse(moves.Contains(new BoardPosition(6, 8)));
            Assert.IsFalse(moves.Contains(new BoardPosition(6, 2)));
            Assert.IsTrue(moves.Contains(new BoardPosition(2, 2)));
        }

        [Test]
        public void R10_Chariot_OrthogonalSlideAndCaptureStop()
        {
            var b = new Board();
            var chariot = new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(4, 4));
            b.PlacePiece(chariot);
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(4, 6))); // 아군 앞 정지
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 2))); // 적군 포획 후 정지

            var moves = MoveRuleFactory.GetValidMoves(b, chariot);
            Assert.IsTrue(moves.Contains(new BoardPosition(4, 5)));
            Assert.IsFalse(moves.Contains(new BoardPosition(4, 6)));
            Assert.IsFalse(moves.Contains(new BoardPosition(4, 7)));

            Assert.IsTrue(moves.Contains(new BoardPosition(4, 3)));
            Assert.IsTrue(moves.Contains(new BoardPosition(4, 2)));
            Assert.IsFalse(moves.Contains(new BoardPosition(4, 1)));
        }

        [Test]
        public void R11_Chariot_PalaceDiagonalSlideAcrossCenter()
        {
            var b = new Board();
            var chariot = new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(3, 2));
            b.PlacePiece(chariot);

            var openMoves = MoveRuleFactory.GetValidMoves(b, chariot);
            Assert.IsTrue(openMoves.Contains(new BoardPosition(4, 1)));
            Assert.IsTrue(openMoves.Contains(new BoardPosition(5, 0)));

            // 중앙 (4,1)에 적 기물이 있으면 (4,1)까지만 가능하고 (5,0) 관통 불가
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 1)));
            var blockedMoves = MoveRuleFactory.GetValidMoves(b, chariot);
            Assert.IsTrue(blockedMoves.Contains(new BoardPosition(4, 1)));
            Assert.IsFalse(blockedMoves.Contains(new BoardPosition(5, 0)));
        }

        [Test]
        public void R12_Cannon_RequiresExactlyOneNonCannonBridge()
        {
            var b = new Board();
            var cannon = new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(4, 7));
            b.PlacePiece(cannon);

            // 다리 없음 -> 이동 불가
            Assert.AreEqual(0, MoveRuleFactory.GetValidMoves(b, cannon).Count);

            // 다리 1개 (4,5) 배치 -> (4,4), (4,3), (4,2) 등 이동 가능
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(4, 5)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(4, 2)));

            var moves = MoveRuleFactory.GetValidMoves(b, cannon);
            Assert.IsFalse(moves.Contains(new BoardPosition(4, 6)));
            Assert.IsFalse(moves.Contains(new BoardPosition(4, 5)));
            Assert.IsTrue(moves.Contains(new BoardPosition(4, 4)));
            Assert.IsTrue(moves.Contains(new BoardPosition(4, 3)));
            Assert.IsTrue(moves.Contains(new BoardPosition(4, 2)));
            Assert.IsFalse(moves.Contains(new BoardPosition(4, 1)));
        }

        [Test]
        public void R13_Cannon_CannotJumpOverOrCaptureAnotherCannon()
        {
            var b = new Board();
            var cannon = new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(4, 7));
            b.PlacePiece(cannon);

            // 다리가 포인 경우 넘을 수 없음
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(4, 5)));
            Assert.AreEqual(0, MoveRuleFactory.GetValidMoves(b, cannon).Count);

            // 일반 다리 너머에 적 포가 있을 때 빈칸은 갈 수 있지만 적 포는 포획 불가
            var b2 = new Board();
            var c2 = new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(4, 7));
            b2.PlacePiece(c2);
            b2.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(4, 5)));
            b2.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(4, 2)));

            var moves = MoveRuleFactory.GetValidMoves(b2, c2);
            Assert.IsTrue(moves.Contains(new BoardPosition(4, 4)));
            Assert.IsTrue(moves.Contains(new BoardPosition(4, 3)));
            Assert.IsFalse(moves.Contains(new BoardPosition(4, 2)));
            Assert.IsFalse(moves.Contains(new BoardPosition(4, 1)));
        }

        [Test]
        public void R14_Cannon_PalaceDiagonalJumpOverCenterOnly()
        {
            var b = new Board();
            var cannon = new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(3, 2));
            b.PlacePiece(cannon);

            // 중앙이 비어 있으면 대각선 이동 불가
            Assert.IsFalse(MoveRuleFactory.GetValidMoves(b, cannon).Contains(new BoardPosition(5, 0)));

            // 중앙에 일반 기물 배치 시 (5,0)으로 대각선 점프 가능
            var bridge = new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 1));
            b.PlacePiece(bridge);
            Assert.IsTrue(MoveRuleFactory.GetValidMoves(b, cannon).Contains(new BoardPosition(5, 0)));

            // 중앙이 포면 대각선 점프 불가
            b.RemovePiece(bridge);
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(4, 1)));
            Assert.IsFalse(MoveRuleFactory.GetValidMoves(b, cannon).Contains(new BoardPosition(5, 0)));
        }

        [Test]
        public void R15_BoardBoundary_NoOutOfBoundsMoves()
        {
            var corners = new[]
            {
                new BoardPosition(0, 0), new BoardPosition(8, 0),
                new BoardPosition(0, 9), new BoardPosition(8, 9)
            };
            var types = new[] { PieceType.Pawn, PieceType.Horse, PieceType.Elephant, PieceType.Chariot, PieceType.Cannon };

            foreach (var corner in corners)
            {
                foreach (var pt in types)
                {
                    var b = new Board();
                    var p = new Piece(pt, PlayerSide.Han, corner);
                    b.PlacePiece(p);
                    var moves = MoveRuleFactory.GetValidMoves(b, p);
                    Assert.IsTrue(moves.All(m => m.IsValid()), $"{pt} at {corner} produced out-of-bounds move.");
                }
            }
        }

        // ──────────────────────────────────────────────
        // 3. 장군 / 핀 / 외통 / 스테일메이트 / 빅장 (R16 ~ R22)
        // ──────────────────────────────────────────────

        [Test]
        public void R16_AbsolutePin_PinnedPieceCannotExposeOwnKing()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 8)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 1)));
            var pinnedHorse = new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(4, 6));
            b.PlacePiece(pinnedHorse);
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(4, 3)));

            var legal = GameRuleValidator.GetLegalMoves(b, pinnedHorse);
            Assert.AreEqual(0, legal.Count, "적 차에 절대 핀 걸린 마는 어떤 합법수도 둘 수 없어야 합니다.");
        }

        [Test]
        public void R17_DoubleCheck_OnlyKingMoveCanResolve()
        {
            var b = new Board();
            var hanKing = new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 8));
            b.PlacePiece(hanKing);
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(3, 0)));
            // 차(4,5) + 마(5,6) 동시 양장군
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(4, 5)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(5, 6)));
            // 한 차가 초 차를 잡을 수 있는 위치에 있어도 양장군이므로 잡기 불가
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 5)));

            Assert.IsTrue(GameRuleValidator.IsInCheck(b, PlayerSide.Han));
            var allLegal = GameRuleValidator.GetAllLegalMovesForSide(b, PlayerSide.Han);
            Assert.IsNotEmpty(allLegal);
            Assert.IsTrue(allLegal.All(m => m.piece.Type == PieceType.King), "양장군에서는 왕의 이동만 합법이어야 합니다.");
        }

        [Test]
        public void R18_Checkmate_BasicLadderMateDetected()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 0)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 1)));

            Assert.IsTrue(GameRuleValidator.IsInCheck(b, PlayerSide.Cho));
            Assert.IsTrue(GameRuleValidator.IsCheckmate(b, PlayerSide.Cho));
            Assert.IsFalse(GameRuleValidator.IsStalemate(b, PlayerSide.Cho));
        }

        [Test]
        public void R19_Checkmate_NotCheckmateWhenDefenderCanBlockOrCapture()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 0)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 1)));
            // 초 차가 (1,0)을 잡거나 (2,0)을 막을 수 있음
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(2, 5)));

            Assert.IsTrue(GameRuleValidator.IsInCheck(b, PlayerSide.Cho));
            Assert.IsFalse(GameRuleValidator.IsCheckmate(b, PlayerSide.Cho));
        }

        [Test]
        public void R20_Stalemate_NoLegalMovesWithoutCheck()
        {
            var b = new Board();
            // 초 왕 (3,0)이 장군은 아니지만 (4,0), (3,1), (4,1) 모두 한 차 2기에 통제됨
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(5, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(4, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 1)));

            Assert.IsFalse(GameRuleValidator.IsInCheck(b, PlayerSide.Cho));
            Assert.IsTrue(GameRuleValidator.IsStalemate(b, PlayerSide.Cho));
            Assert.IsFalse(GameRuleValidator.IsCheckmate(b, PlayerSide.Cho));
        }

        [Test]
        public void R21_Bikjang_UnobstructedSameColumnKings()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 1)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 8)));

            Assert.IsTrue(GameRuleValidator.IsBikjang(b));

            var blocker = new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 4));
            b.PlacePiece(blocker);
            Assert.IsFalse(GameRuleValidator.IsBikjang(b));

            b.RemovePiece(blocker);
            b.MovePiece(b.FindKing(PlayerSide.Han), new BoardPosition(5, 8));
            Assert.IsFalse(GameRuleValidator.IsBikjang(b));
        }

        [Test]
        public void R22_AnalyzeGameOver_IdentifiesCheckmateDirectAttackersAndEscapes()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            var checker = new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 0));
            var controller = new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 1));
            b.PlacePiece(checker);
            b.PlacePiece(controller);

            var review = GameRuleValidator.AnalyzeGameOver(b, PlayerSide.Cho, isDraw: false, isPlayerWin: false);
            Assert.IsTrue(review.IsCheckmate);
            Assert.AreSame(b.FindKing(PlayerSide.Cho), review.KingPiece);
            Assert.IsTrue(review.DirectAttackers.Contains(checker));
            Assert.IsNotEmpty(review.BlockedEscapePositions);
        }

        // ──────────────────────────────────────────────
        // 4. 소환 구역 / 스폰 블로킹 / 즉시 장군 금지 (R23 ~ R26)
        // ──────────────────────────────────────────────

        [Test]
        public void R23_SpawnZones_PawnCannonAndBackRankLines()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(3, 1)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(5, 8)));

            var choPawns = SpawnRuleValidator.GetSpawnablePositions(b, PlayerSide.Cho, PieceType.Pawn);
            Assert.AreEqual(9, choPawns.Count);
            Assert.IsTrue(choPawns.All(p => p.Row == 3));

            var hanPawns = SpawnRuleValidator.GetSpawnablePositions(b, PlayerSide.Han, PieceType.Pawn);
            Assert.AreEqual(9, hanPawns.Count);
            Assert.IsTrue(hanPawns.All(p => p.Row == 6));

            var choCannons = SpawnRuleValidator.GetSpawnablePositions(b, PlayerSide.Cho, PieceType.Cannon);
            CollectionAssert.AreEquivalent(new[] { new BoardPosition(1, 2), new BoardPosition(7, 2) }, choCannons);

            var hanCannons = SpawnRuleValidator.GetSpawnablePositions(b, PlayerSide.Han, PieceType.Cannon);
            CollectionAssert.AreEquivalent(new[] { new BoardPosition(1, 7), new BoardPosition(7, 7) }, hanCannons);

            var hanHorses = SpawnRuleValidator.GetSpawnablePositions(b, PlayerSide.Han, PieceType.Horse);
            Assert.AreEqual(9, hanHorses.Count);
            Assert.IsTrue(hanHorses.All(p => p.Row == 9));
        }

        [Test]
        public void R24_SpawnBlocking_OccupiedSquaresExcluded()
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 한이 초 포진지 2곳을 모두 점거
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(1, 2)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(7, 2)));

            var choCannons = SpawnRuleValidator.GetSpawnablePositions(b, PlayerSide.Cho, PieceType.Cannon);
            Assert.AreEqual(0, choCannons.Count);
            Assert.IsFalse(SpawnRuleValidator.CanSpawnAt(b, PlayerSide.Cho, PieceType.Cannon, new BoardPosition(1, 2)));
        }

        [Test]
        public void R25_SpawnRule_DirectCheckOnSpawnForbidden()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 1)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(3, 8)));

            // 4열이 비어 있으므로 한 차를 (4,9)에 소환하면 즉시 장군 -> 금지되어야 함
            var chariotSpawns = SpawnRuleValidator.GetSpawnablePositions(b, PlayerSide.Han, PieceType.Chariot);
            Assert.IsFalse(chariotSpawns.Contains(new BoardPosition(4, 9)));
            Assert.IsTrue(chariotSpawns.Contains(new BoardPosition(0, 9)));
        }

        [Test]
        public void R26_SpawnRule_MaxFieldCost20BlocksSummon()
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 한 필드 코스트 18 (차 3기)
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(0, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(2, 5)));

            Assert.AreEqual(18, b.GetTotalPieceCost(PlayerSide.Han));
            Assert.IsEmpty(SpawnRuleValidator.GetSpawnablePositions(b, PlayerSide.Han, PieceType.Cannon)); // 18+4=22 > 20
            Assert.IsNotEmpty(SpawnRuleValidator.GetSpawnablePositions(b, PlayerSide.Han, PieceType.Horse)); // 18+2=20 <= 20
        }

        // ──────────────────────────────────────────────
        // 5. 코스트 / 손패 / 패 버리기 상태 관리 (R27 ~ R30)
        // ──────────────────────────────────────────────

        [Test]
        public void R27_PlayerState_TurnCostGainCapsAtMax10()
        {
            var st = MakeState(PlayerSide.Cho, 9, PieceType.Pawn, PieceType.Horse, PieceType.Cannon, PieceType.Chariot);
            st.HasSummonedThisTurn = true;
            st.StartTurn();

            Assert.AreEqual(PlayerState.MaxCost, st.CurrentCost);
            Assert.IsFalse(st.HasSummonedThisTurn);
        }

        [Test]
        public void R28_PlayerState_SummonConsumesCostSetsOncePerTurnAndRefillsHand()
        {
            var b = new Board();
            b.SetupInitialPosition();
            var st = MakeState(PlayerSide.Cho, 6, PieceType.Chariot, PieceType.Pawn, PieceType.Horse, PieceType.Elephant);

            bool ok = st.ConsumeCardForSummon(0, b);
            Assert.IsTrue(ok);
            Assert.AreEqual(0, st.CurrentCost);
            Assert.IsTrue(st.HasSummonedThisTurn);
            Assert.AreEqual(PlayerState.HandSize, st.Hand.Count);
            Assert.IsFalse(st.CanSummon(b, PieceType.Pawn), "한 턴에 두 번 소환할 수 없어야 합니다.");
        }

        [Test]
        public void R29_PlayerState_DiscardCostsOneAndAllowedMultipleTimesPerTurn()
        {
            var st = MakeState(PlayerSide.Cho, 3, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);

            Assert.IsTrue(st.DiscardCard(0));
            Assert.IsTrue(st.DiscardCard(1));
            Assert.IsTrue(st.DiscardCard(2));
            Assert.AreEqual(0, st.CurrentCost);
            Assert.AreEqual(PlayerState.HandSize, st.Hand.Count);
            Assert.IsFalse(st.DiscardCard(3));
        }

        [Test]
        public void R30_PlayerState_CannotSummonOrDiscardWithInsufficientCost()
        {
            var b = new Board();
            b.SetupInitialPosition();
            var st = MakeState(PlayerSide.Cho, 0, PieceType.Chariot, PieceType.Cannon, PieceType.Horse, PieceType.Pawn);

            Assert.IsFalse(st.CanSummon(b, PieceType.Pawn));
            Assert.IsFalse(st.ConsumeCardForSummon(3, b));
            Assert.IsFalse(st.DiscardCard(0));
            Assert.AreEqual(0, st.CurrentCost);
            Assert.IsFalse(st.HasSummonedThisTurn);
        }
    }
}
