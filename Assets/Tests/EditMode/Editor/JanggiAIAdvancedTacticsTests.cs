using System;
using System.Collections.Generic;
using NUnit.Framework;
using Janggi.Core;
using Janggi.Core.Movement;
using Janggi.AI;

namespace Janggi.Tests.EditMode
{
    /// <summary>
    /// 다양하고 복잡한 장기 AI 전술·전략 시나리오 29개 (T01 ~ T29).
    /// 기존 21개 + CoreRules 30개 + SpawnBiasAndEconomy 20개 + 본 29개 = 총 100개 고유 시나리오.
    /// </summary>
    [TestFixture]
    public class JanggiAIAdvancedTacticsTests
    {
        private static PlayerState MakeState(PlayerSide side, int cost, params PieceType[] cards)
        {
            var st = new PlayerState(side);
            st.Hand.Clear();
            foreach (var c in cards) st.Hand.Add(c);
            typeof(PlayerState).GetProperty("CurrentCost")?.SetValue(st, cost);
            return st;
        }

        private static (bool didSpawn, PieceType spType, BoardPosition spPos, Piece movedPiece, BoardPosition moveFrom, BoardPosition moveTo, Board after)
            RunAITurn(Board startBoard, PlayerState hanState, PlayerState choState, AIDifficulty diff)
        {
            var b = startBoard.Clone();
            var h = MakeState(PlayerSide.Han, hanState.CurrentCost, hanState.Hand.ToArray());
            var c = MakeState(PlayerSide.Cho, choState.CurrentCost, choState.Hand.ToArray());
            JanggiAIController.ResetHistory();

            bool inCheckAtStart = GameRuleValidator.IsInCheck(b, PlayerSide.Han);
            var sp = JanggiAIController.DecideSpawn(b, h, c, diff);
            bool didSpawn = false;
            PieceType spType = default;
            BoardPosition spPos = default;
            bool endedByCheckDef = false;

            if (sp.shouldSpawn && sp.handIndex >= 0 && sp.handIndex < h.Hand.Count)
            {
                spType = h.Hand[sp.handIndex];
                if (h.ConsumeCardForSummon(sp.handIndex, b))
                {
                    didSpawn = true;
                    spPos = sp.spawnPos;
                    b.PlacePiece(new Piece(spType, PlayerSide.Han, spPos));
                    if (inCheckAtStart && !GameRuleValidator.IsInCheck(b, PlayerSide.Han))
                        endedByCheckDef = true;
                }
            }

            Piece moved = null;
            BoardPosition mFrom = default;
            BoardPosition mTo = default;
            if (!endedByCheckDef)
            {
                var mv = JanggiAIController.DecideMove(b, h, c, diff);
                if (mv.piece != null)
                {
                    mFrom = mv.piece.Position;
                    moved = b.GetPieceAt(mFrom);
                    mTo = mv.targetPos;
                    b.MovePiece(moved, mTo);
                }
            }
            return (didSpawn, spType, spPos, moved, mFrom, mTo, b);
        }

        private static bool ChoHasMateIn1(Board b)
        {
            var moves = GameRuleValidator.GetAllLegalMovesForSide(b, PlayerSide.Cho);
            for (int i = 0; i < moves.Count; i++)
            {
                var sim = b.Clone();
                sim.MovePiece(sim.GetPieceAt(moves[i].piece.Position), moves[i].to);
                if (GameRuleValidator.IsCheckmate(sim, PlayerSide.Han)) return true;
            }
            return false;
        }

        private static bool IsForcedMateIn2ForHan(Board boardAfterHanMove)
        {
            if (GameRuleValidator.IsCheckmate(boardAfterHanMove, PlayerSide.Cho))
                return true;

            var choReplies = GameRuleValidator.GetAllLegalMovesForSide(boardAfterHanMove, PlayerSide.Cho);
            if (choReplies.Count == 0) return false;

            foreach (var cr in choReplies)
            {
                var simC = boardAfterHanMove.Clone();
                simC.MovePiece(simC.GetPieceAt(cr.piece.Position), cr.to);
                bool hanHasMate = false;
                var hanNext = GameRuleValidator.GetAllLegalMovesForSide(simC, PlayerSide.Han);
                foreach (var hm in hanNext)
                {
                    var simH = simC.Clone();
                    simH.MovePiece(simH.GetPieceAt(hm.piece.Position), hm.to);
                    if (GameRuleValidator.IsCheckmate(simH, PlayerSide.Cho))
                    {
                        hanHasMate = true;
                        break;
                    }
                }
                if (!hanHasMate) return false;
            }
            return true;
        }

        private static int MaxChoImmediateGain(Board b)
        {
            int maxGain = 0;
            var moves = GameRuleValidator.GetAllLegalMovesForSide(b, PlayerSide.Cho);
            for (int i = 0; i < moves.Count; i++)
            {
                var target = b.GetPieceAt(moves[i].to);
                if (target != null && target.Side == PlayerSide.Han)
                {
                    var sim = b.Clone();
                    sim.MovePiece(sim.GetPieceAt(moves[i].piece.Position), moves[i].to);
                    bool canRecap = false;
                    var hanMoves = GameRuleValidator.GetAllLegalMovesForSide(sim, PlayerSide.Han);
                    for (int h = 0; h < hanMoves.Count; h++)
                        if (hanMoves[h].to == moves[i].to) { canRecap = true; break; }
                    int gain = BoardEvaluator.GetPieceValue(target.Type) - (canRecap ? BoardEvaluator.GetPieceValue(moves[i].piece.Type) : 0);
                    if (gain > maxGain) maxGain = gain;
                }
            }
            return maxGain;
        }

        // ──────────────────────────────────────────────
        // 1. 외통수 공격 및 소환-외통 콤보 (T01 ~ T07)
        // ──────────────────────────────────────────────

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T01_MateIn1_PalaceDiagonalChariotStrike(AIDifficulty diff)
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(3, 1)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 1))); // 시작 시 장군 차단
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(5, 9)));
            // 한 차(5,2)가 궁성 대각선으로 (4,1) 초 졸을 잡으면 한 차(7,1) 보호를 받아 1수 외통
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(5, 2)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 1)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsTrue(GameRuleValidator.IsCheckmate(res.after, PlayerSide.Cho), "차 궁성 대각선 1수 외통수를 놓쳤습니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T02_MateIn1_CannonPalaceDiagonalJumpMate(AIDifficulty diff)
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(5, 0)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(5, 1)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            // 한 포(3,6)가 다리(3,4) 넘어 (3,2) 도착 -> 궁성 중앙 아군 마(4,1) 넘어 (5,0) 초 왕 대각선 1수 외통
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(3, 6)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(3, 4)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(4, 1)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(4, 5)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsTrue(GameRuleValidator.IsCheckmate(res.after, PlayerSide.Cho), "궁성 대각선 포 1수 외통수를 놓쳤습니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T03_MateIn1_HorseCheckmateWithBlockedEscapes(AIDifficulty diff)
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Cho, new BoardPosition(3, 1)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(5, 9)));
            // 한 차(4,5)가 (4,1) 통제, 한 마(6,3)->(5,1) 이동으로 1수 외통
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(4, 5)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(6, 3)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsTrue(GameRuleValidator.IsCheckmate(res.after, PlayerSide.Cho), "마 1수 외통수를 놓쳤습니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T04_MateIn1_PawnPalaceDiagonalFinish(AIDifficulty diff)
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(5, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            // 한 병(3,2)->(4,1) 궁성 대각선 전진, 마(5,3)가 (4,1) 보호, 차 2기가 3열/5열 통제
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(3, 2)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(5, 3)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(3, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(5, 5)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsTrue(GameRuleValidator.IsCheckmate(res.after, PlayerSide.Cho), "궁성 대각선 병 1수 외통수를 놓쳤습니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T05_SpawnMateIn1_CannonSummonAndImmediateCheckmate(AIDifficulty diff)
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 1)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(4, 2)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            // (1,7)에 포 소환 -> (1,4) 다리 넘어 (1,1) 이동 -> (2,1) 아군 병 넘어 (4,1) 초 왕 외통
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(1, 4)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(2, 1)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(3, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(5, 5)));

            var han = MakeState(PlayerSide.Han, 4, PieceType.Cannon, PieceType.Pawn, PieceType.Horse, PieceType.Elephant);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsTrue(res.didSpawn && res.spType == PieceType.Cannon, "포 소환 스나이핑 외통을 위해 포를 소환해야 합니다.");
            Assert.IsTrue(GameRuleValidator.IsCheckmate(res.after, PlayerSide.Cho), "포 소환+즉시이동 1수 외통을 놓쳤습니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T06_SpawnMateIn1_PawnBridgeEnablesCannonCheckmate(AIDifficulty diff)
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Cho, new BoardPosition(5, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            // (2,6)에 졸 소환 -> (0,6) 한 포가 (4,6)으로 이동 -> (4,3) 아군 병 넘어 초 왕(4,0) 외통
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(4, 3)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(0, 6)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(0, 1)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(8, 1)));

            var han = MakeState(PlayerSide.Han, 1, PieceType.Pawn, PieceType.Horse, PieceType.Elephant, PieceType.Horse);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsTrue(res.didSpawn && res.spType == PieceType.Pawn, "포다리 졸 소환으로 1수 외통을 완성해야 합니다.");
            Assert.IsTrue(GameRuleValidator.IsCheckmate(res.after, PlayerSide.Cho), "졸 포다리 소환 + 포 이동 1수 외통을 놓쳤습니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T07_ForcedMateIn2_ChariotAndCannonCoordination(AIDifficulty diff)
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Cho, new BoardPosition(5, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(5, 9)));
            // 1수째 한 차(1,2)->(1,1)로 1행 봉쇄 -> 2수째 한 포(1,6)->(4,6) (다리 2,6 넘고, 4,4 넘어) 강제 2수 외통
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 2)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(1, 6)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(2, 6)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(4, 4)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsTrue(IsForcedMateIn2ForHan(res.after), "차+포 협공 2수 강제 외통수를 놓쳤습니다.");
        }

        // ──────────────────────────────────────────────
        // 2. 정밀 수비 및 생존 (T08 ~ T14)
        // ──────────────────────────────────────────────

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T08_Defense_EscapeDoubleCheckWithKingOnly(AIDifficulty diff)
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 8)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(4, 4)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(5, 6)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 4)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsNotNull(res.movedPiece);
            Assert.AreEqual(PieceType.King, res.movedPiece.Type, "양장군에서는 반드시 왕이 피해야 합니다.");
            Assert.IsFalse(GameRuleValidator.IsInCheck(res.after, PlayerSide.Han));
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T09_Defense_CaptureCheckingChariotInsteadOfRetreating(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 초 차가 (4,5)에서 장군, 한 차가 (1,5)에서 무방비 초 차를 바로 잡을 수 있음
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(4, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 5)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.AreEqual(new BoardPosition(4, 5), res.moveTo, "무방비로 장군 부른 초 차(4,5)를 즉시 포획해야 합니다.");
            Assert.IsFalse(GameRuleValidator.IsInCheck(res.after, PlayerSide.Han));
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T10_Defense_BlockHorseCheckByPlacingPieceOnLeg(AIDifficulty diff)
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 8)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 8)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(5, 8)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(4, 9)));
            // 초 마(5,6)가 (5,7) 멱을 거쳐 한 왕(4,8) 장군, 한 졸(6,7)이 (5,7)로 이동해 멱을 막아 장군 해소 가능
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(5, 6)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(1, 7))); // (3,7),(4,7),(5,7) 통제하지만 (5,7) 막으면 장군 해제
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(6, 7)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsFalse(GameRuleValidator.IsInCheck(res.after, PlayerSide.Han), "마의 멱(5,7)을 막아 장군을 해소해야 합니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T11_Defense_MoveBridgeAwayToNeutralizeCannonThreat(AIDifficulty diff)
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 8)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 8)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(5, 8)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(4, 9)));
            // 초 포(4,2)가 아군 졸(4,5)을 포다리로 장군 중 -> 아군 졸(4,5)을 옆으로 치우면 장군 해제!
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(4, 2)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(4, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(1, 7)));

            Assert.IsTrue(GameRuleValidator.IsInCheck(b, PlayerSide.Han));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsFalse(GameRuleValidator.IsInCheck(res.after, PlayerSide.Han), "포다리 졸을 옆으로 치워 포 장군을 해제해야 합니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T12_Defense_StopPalaceDiagonalChariotMateIn1(AIDifficulty diff)
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(3, 9)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(3, 8)));
            // 초 차(5,7)가 궁성 대각선 (4,8)로 들어가면 초 차(7,8) 보호로 1수 외통 위협
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(5, 7)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(7, 8)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(5, 4)));

            Assert.IsTrue(ChoHasMateIn1(b));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsFalse(ChoHasMateIn1(res.after), "초 차의 궁성 대각선 1수 외통 위협을 저지해야 합니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T13_Defense_PreventPawnAndChariotPalaceBreachMate(AIDifficulty diff)
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(5, 9)));
            // 초 졸(3,7) + 초 차(1,8) + 초 차(7,8) -> 초 졸이 (4,8) 진입 시 외통 위협
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(3, 7)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(7, 8)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(2, 7)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(3, 4)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsFalse(ChoHasMateIn1(res.after), "초 졸+차 궁성 침투 1수 외통 위협을 저지해야 합니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T14_Defense_KingStepsToOnlySafePalaceSquare(AIDifficulty diff)
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 8)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 8)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 9)));
            // 4열(초 차 4,3) 장군 + 7행(초 차 7,7) 통제 -> (5,8) 또는 (5,9)로 안전 탈출
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(4, 3)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(7, 7)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsFalse(GameRuleValidator.IsInCheck(res.after, PlayerSide.Han));
            Assert.IsFalse(ChoHasMateIn1(res.after));
        }

        // ──────────────────────────────────────────────
        // 3. 기물 교환 / 포획 / 전술 모티프 (T15 ~ T22)
        // ──────────────────────────────────────────────

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T15_Tactics_CaptureFreeEnemyChariotOverPawn(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(3, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(1, 5))); // 공짜 차
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(7, 5)));    // 공짜 졸

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.AreEqual(new BoardPosition(1, 5), res.moveTo, "공짜 졸 대신 공짜 적 차(1,5)를 우선 포획해야 합니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T16_Tactics_AvoidLosingChariotForDefendedPawn(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(2, 5)));
            // (2,3) 초 졸은 (2,1) 초 차가 방어 중 -> 한 차로 잡으면 차 손실
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(2, 3)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(2, 1)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.AreNotEqual(new BoardPosition(2, 3), res.moveTo, "초 차가 지키는 미끼 졸(2,3)을 차로 잡아서는 안 됩니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T17_Tactics_ProfitableExchangeHorseForChariot(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 한 마(2,5)가 초 차(1,3)를 잡을 수 있음 (초 졸(0,3)이 되잡더라도 마(52) vs 차(165) = +113 대이득)
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(2, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(1, 3)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(0, 3)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.AreEqual(new BoardPosition(1, 3), res.moveTo, "마로 적 차(1,3)를 잡는 고이득 교환을 실행해야 합니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T18_Tactics_CannonSnipesUndefendedChariotAcrossBoard(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(1, 7)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(1, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(1, 1)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.AreEqual(new BoardPosition(1, 1), res.moveTo, "포다리(1,5)를 넘어 무방비 적 차(1,1)를 즉시 포획해야 합니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T19_Tactics_ElephantLongRangeCaptureAvoidingLegs(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 한 상(2,6) -> (2,5)->(3,4)->(4,3) 무방비 적 포(4,3) 포획
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Han, new BoardPosition(2, 6)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(4, 3)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.AreEqual(new BoardPosition(4, 3), res.moveTo, "상의 장거리 이동으로 무방비 적 포(4,3)를 포획해야 합니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T20_Tactics_SkewerChariotBehindKing(AIDifficulty diff)
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(3, 1)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(6, 1))); // 왕 뒤 무방비 차
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(5, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(4, 9)));
            // 한 차(1,5)->(1,1) 이동 시 초 왕(3,1) 장군 + 뒤의 초 차(6,1) 꿰뚫기(Skewer)!
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 5)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.AreEqual(new BoardPosition(1, 1), res.moveTo, "(1,1) 장군으로 초 왕 뒤의 적 차(6,1)를 꿰뚫어야 합니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T21_Tactics_ChariotForkKingAndCannon(AIDifficulty diff)
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(3, 1)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(7, 5))); // 무방비 적 포
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(5, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(4, 9)));
            // 한 차(7,3)->(7,1) 이동 시 초 왕(3,1) 장군 + 초 포(7,5) 동시 양걸이!
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 3)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsTrue(res.moveTo == new BoardPosition(7, 5) || res.moveTo == new BoardPosition(7, 1),
                "무방비 적 포를 즉시 잡거나 장군 양걸이로 이득을 취해야 합니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T22_Tactics_DesperadoCaptureBeforeBeingLost(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 한 차(4,4)가 초 차(4,2)와 초 차(2,4)에 둘러싸여 도주 시에도 포획 위험이지만 (4,2) 초 차와 맞교환 또는 (6,4) 공짜 적 포 포획 가능
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(4, 4)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(4, 2)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(3, 2))); // (4,2) 보호
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(2, 4)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsTrue(res.moveTo == new BoardPosition(2, 4) || res.moveTo == new BoardPosition(4, 2),
                "포위된 차는 무의미하게 후퇴하기보다 적 차를 제거해야 합니다.");
        }

        // ──────────────────────────────────────────────
        // 4. 복잡한 중·종반 및 상대 손패 대응 (T23 ~ T29)
        // ──────────────────────────────────────────────

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T23_HandAwareness_AvoidMovingChariotIntoChoHorseSpawnSnipe(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 초가 마(2코)를 들고 있고 다음 턴 소환 가능. 한 차(2,5)가 초 졸(2,2)을 잡으면 (1,0) 마 소환 스나이핑에 피격됨
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(2, 5)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(2, 2)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 2, PieceType.Horse, PieceType.Horse, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.AreNotEqual(new BoardPosition(2, 2), res.moveTo, "초 마 소환 스나이핑 함정 칸(2,2)에 무방비 차를 진입시켜서는 안 됩니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T24_HandAwareness_AvoidHangingChariotOnChoChariotSpawnLine(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 초가 차(6코) 소환 가능 상태. 한 차(6,5)가 (6,3)의 미끼 졸을 먹으면 6열이 열려 초 차(6,0) 스나이핑에 피격
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(6, 5)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(6, 3)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(6, 6))); // 방어 없음

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 6, PieceType.Chariot, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.AreNotEqual(new BoardPosition(6, 3), res.moveTo, "초 차 소환 직통 스나이핑 함정(6,3)에 차를 밀어넣어서는 안 됩니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T25_ComplexEndgame_MopUpWithChariotAndHorseVsLoneKing(AIDifficulty diff)
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 1)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(5, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 5)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(6, 5)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsNotNull(res.movedPiece);
            Assert.IsTrue(res.movedPiece.Type == PieceType.Chariot || res.movedPiece.Type == PieceType.Horse,
                "압도적 우세 종반에서는 왕/사 셔플 대신 공격 기물(차/마)로 적 궁성을 압박해야 합니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T26_ComplexMidgame_BreakOpponentCannonBattery(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 초 중포(4,2) + 포다리 졸(4,5)이 한 궁성 조준. 한 차(7,5)가 (4,5) 포다리를 제거해 포대 파괴 가능
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(4, 2)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 5)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsFalse(GameRuleValidator.IsInCheck(res.after, PlayerSide.Han));
            Assert.Less(MaxChoImmediateGain(res.after), 50);
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T27_ComplexMidgame_ProtectHangingCannonUnderDualAttack(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 한 포(6,6)가 초 차(6,3)에 공격받고 있음. (5,6) 아군 졸을 다리로 안전 대피 또는 (2,6) 이동 가능
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(6, 6)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(5, 6)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(6, 3)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 7)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.Less(MaxChoImmediateGain(res.after), 60, "초 차에 공격받는 무방비 한 포(6,6)를 방치해서는 안 됩니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void T28_ComplexMidgame_PawnShieldPreventsChariotInfiltration(AIDifficulty diff)
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(5, 9)));
            // 한 병(4,7)이 초 차(4,4)의 4열 침투를 막고 있고, 초 차(1,8)가 8행을 장악 중.
            // 만약 한 병(4,7)을 옆으로 치우면 초 차(4,4)->(4,8) 또는 (4,7) 침투로 치명적 위협
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(4, 7)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(4, 4)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(1, 8)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 5)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsFalse(ChoHasMateIn1(res.after), "방어 방패를 열어 1수 외통수를 허용해서는 안 됩니다.");
        }

        [Test]
        public void T29_NormalDifficulty_TakesImmediateCheckmate()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(5, 9)));
            // 한 차(1,1)가 1행 통제, 한 차(7,4)->(7,0) 이동 시 즉시 1수 외통
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 1)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 4)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, AIDifficulty.Normal);

            Assert.IsTrue(GameRuleValidator.IsCheckmate(res.after, PlayerSide.Cho), "보통(Normal) 난이도도 눈앞의 1수 외통수는 즉시 실행해야 합니다.");
        }
    }
}
