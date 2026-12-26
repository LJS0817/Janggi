using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using Janggi.Core;
using Janggi.Core.Movement;
using Janggi.AI;

namespace Janggi.Tests.EditMode
{
    /// <summary>
    /// 장기 디펜스 AI 대표 20대 전술·전략 패턴(P01~P20) 및 방어 교환(SEE) 회귀 테스트 스위트.
    /// Unity Test Runner (EditMode)에서 실행되며 런타임 빌드에는 포함되지 않습니다.
    /// </summary>
    [TestFixture]
    public class JanggiAITacticalTests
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

        private static int MaxChoImmediateGain(Board b, PlayerState choState)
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

            if (choState != null)
            {
                bool choInCheckBeforeTurn = GameRuleValidator.IsInCheck(b, PlayerSide.Cho);
                var cNext = MakeState(PlayerSide.Cho, Math.Min(PlayerState.MaxCost, choState.CurrentCost + PlayerState.TurnCostGain), choState.Hand.ToArray());
                var tried = new HashSet<PieceType>();
                foreach (var pt in cNext.Hand)
                {
                    if (!tried.Add(pt) || !cNext.CanSummon(b, pt)) continue;
                    var positions = SpawnRuleValidator.GetSpawnablePositions(b, PlayerSide.Cho, pt);
                    foreach (var pos in positions)
                    {
                        var sim = b.Clone();
                        var sp = new Piece(pt, PlayerSide.Cho, pos);
                        sim.PlacePiece(sp);
                        // GameManager 룰: 턴 시작 장군 상태에서 소환으로 멍군 성공 시 즉시 턴 종료
                        if (choInCheckBeforeTurn && !GameRuleValidator.IsInCheck(sim, PlayerSide.Cho))
                            continue;

                        var spMoves = GameRuleValidator.GetLegalMoves(sim, sp);
                        foreach (var to in spMoves)
                        {
                            var target = sim.GetPieceAt(to);
                            if (target != null && target.Side == PlayerSide.Han)
                            {
                                var sim2 = sim.Clone();
                                sim2.MovePiece(sim2.GetPieceAt(pos), to);
                                bool canRecap = false;
                                var hanMoves = GameRuleValidator.GetAllLegalMovesForSide(sim2, PlayerSide.Han);
                                for (int h = 0; h < hanMoves.Count; h++)
                                    if (hanMoves[h].to == to) { canRecap = true; break; }
                                int gain = BoardEvaluator.GetPieceValue(target.Type) - (canRecap ? BoardEvaluator.GetPieceValue(pt) : 0);
                                if (gain > maxGain) maxGain = gain;
                            }
                        }
                    }
                }
            }
            return maxGain;
        }

        // ──────────────────────────────────────────────
        // 기본 10대 패턴 (P01 ~ P10)
        // ──────────────────────────────────────────────

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void P01_CenterCannonPressureDefense(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(4, 2)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(3, 4)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 5)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(2, 7)));

            var han = MakeState(PlayerSide.Han, 2, PieceType.Pawn, PieceType.Horse, PieceType.Elephant, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 2, PieceType.Pawn, PieceType.Horse, PieceType.Elephant, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsFalse(GameRuleValidator.IsInCheck(res.after, PlayerSide.Han), "한 왕이 장군 상태에 남아서는 안 됩니다.");
            Assert.IsFalse(ChoHasMateIn1(res.after), "상대 1수 외통수를 허용해서는 안 됩니다.");

            var choCan = res.after.GetPieceAt(new BoardPosition(4, 2));
            bool choCanStill1Bridge = false;
            if (choCan != null && choCan.Side == PlayerSide.Cho && choCan.Type == PieceType.Cannon)
            {
                var hk = res.after.FindKing(PlayerSide.Han);
                if (hk != null && hk.Position.Col == 4)
                {
                    int cnt = 0;
                    for (int r = 3; r < hk.Position.Row; r++)
                        if (res.after.HasPieceAt(new BoardPosition(4, r))) cnt++;
                    choCanStill1Bridge = (cnt == 1);
                }
            }
            Assert.IsFalse(choCanStill1Bridge, "초 중포의 1포다리 궁성 직선 위협을 방치해서는 안 됩니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void P02_DualCannonPincerDefense(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(4, 2)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 5)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(7, 7)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(6, 7)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 5)));

            var han = MakeState(PlayerSide.Han, 2, PieceType.Horse, PieceType.Pawn, PieceType.Elephant, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 2, PieceType.Pawn, PieceType.Horse, PieceType.Elephant, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsFalse(GameRuleValidator.IsInCheck(res.after, PlayerSide.Han));
            Assert.IsFalse(ChoHasMateIn1(res.after));
            Assert.Less(MaxChoImmediateGain(res.after, cho), 100);
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void P03_BaitAndChariotSpawnSnipeTrap(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(2, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(5, 5)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 4, PieceType.Chariot, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.Less(MaxChoImmediateGain(res.after, cho), 100, "미끼 졸 또는 초 1선 가로 차 스나이핑 함정에 차(145)를 헌납했습니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void P04_DualChariotMateIn1Defense(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(3, 7)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(6, 8)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(6, 4)));

            var han = MakeState(PlayerSide.Han, 2, PieceType.Horse, PieceType.Pawn, PieceType.Elephant, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsFalse(GameRuleValidator.IsInCheck(res.after, PlayerSide.Han));
            Assert.IsFalse(ChoHasMateIn1(res.after));
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void P05_HorseRoyalForkDefense(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(5, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 9)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            var simFork = res.after.Clone();
            var choH = simFork.GetPieceAt(new BoardPosition(5, 5));
            bool forkStillDeadly = false;
            if (choH != null && choH.Side == PlayerSide.Cho && GameRuleValidator.IsMoveLegal(simFork, choH, new BoardPosition(6, 7)))
            {
                simFork.MovePiece(choH, new BoardPosition(6, 7));
                if (GameRuleValidator.IsInCheck(simFork, PlayerSide.Han))
                {
                    var hanCh = simFork.GetPieceAt(new BoardPosition(7, 9));
                    if (hanCh != null && hanCh.Type == PieceType.Chariot &&
                        MoveRuleFactory.GetValidMoves(simFork, simFork.GetPieceAt(new BoardPosition(6, 7))).Contains(new BoardPosition(7, 9)))
                    {
                        forkStillDeadly = true;
                    }
                }
            }
            Assert.IsFalse(forkStillDeadly, "초 마의 왕+차 양걸이 위협을 방어하지 못했습니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void P06_OneCostPawnSpawnSnipeTrap(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(2, 4)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(2, 6)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 1, PieceType.Pawn, PieceType.Horse, PieceType.Elephant, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.Less(MaxChoImmediateGain(res.after, cho), 80, "1코스트 졸 소환 스나이핑 함정에 차(145)를 헌납했습니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void P07_AISpawnSnipeMateIn1(AIDifficulty diff)
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(5, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(2, 1)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(0, 5)));

            var han = MakeState(PlayerSide.Han, 6, PieceType.Chariot, PieceType.Pawn, PieceType.Horse, PieceType.Elephant);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsTrue(res.didSpawn, "소환 스나이핑 외통수를 위해 차를 소환해야 합니다.");
            Assert.IsTrue(GameRuleValidator.IsCheckmate(res.after, PlayerSide.Cho), "소환+즉시이동 1턴 외통수를 놓쳤습니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void P08_SharedHorseLegBlockDefense(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(3, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(2, 7)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(4, 7)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(2, 6)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.LessOrEqual(MaxChoImmediateGain(res.after, cho), 20);
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void P09_CannonSpawnBlocking(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(7, 2)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 2)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 5)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(1, 6)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 2, PieceType.Cannon, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            var occ = res.after.GetPieceAt(new BoardPosition(1, 2));
            Assert.IsNotNull(occ);
            Assert.AreEqual(PlayerSide.Han, occ.Side, "초 포의 마지막 소환지 (1,2)를 점거(스폰 블로킹)해야 합니다.");
            Assert.Less(MaxChoImmediateGain(res.after, cho), 50);
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void P10_LadderForcedMateIn2(AIDifficulty diff)
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 1)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(5, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 2)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 5)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsTrue(IsForcedMateIn2ForHan(res.after), "2수 강제 외통수(사다리 외통)를 찾지 못했습니다.");
        }

        // ──────────────────────────────────────────────
        // 고난도 10대 패턴 (P11 ~ P20)
        // ──────────────────────────────────────────────

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void P11_DiscoveredCannonCheckAndChariotFork(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 3)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(7, 2)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(4, 5)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(4, 7)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsTrue(GameRuleValidator.IsInCheck(res.after, PlayerSide.Cho), "포 발견장군을 만들어야 합니다.");
            Assert.IsNotNull(res.movedPiece);
            Assert.AreEqual(PieceType.Horse, res.movedPiece.Type);
            Assert.IsTrue(MoveRuleFactory.GetValidMoves(res.after, res.movedPiece).Contains(new BoardPosition(7, 2)), "발견장군과 동시에 적 차(7,2)를 양걸이해야 합니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void P12_AbsoluteCannonPinImmunityJumpRescue(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(4, 2)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 4)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(1, 4)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(4, 7)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(3, 6)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(2, 6)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsFalse(GameRuleValidator.IsInCheck(res.after, PlayerSide.Han));
            Assert.LessOrEqual(MaxChoImmediateGain(res.after, cho), 20, "포-포 불가 규칙을 활용한 핀 해제로 차(145)를 무손실 구출해야 합니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void P13_AbsoluteChariotPinEscape(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(4, 3)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(3, 6)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(4, 6)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 6)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(1, 7)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.Less(MaxChoImmediateGain(res.after, cho), 45);
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void P14_TripleSnipeHandTrapAvoidance(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(1, 5)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(1, 4)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(2, 4)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(6, 0)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(2, 5)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 6, PieceType.Chariot, PieceType.Cannon, PieceType.Pawn, PieceType.Elephant);
            var res = RunAITurn(b, han, cho, diff);

            Assert.Less(MaxChoImmediateGain(res.after, cho), 80, "차+포+졸 삼중 스나이핑 함정 중 하나에 차(145)를 헌납했습니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void P15_MaxFieldCost20ChariotSlotProtection(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 5)));  // 6
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(7, 7)));   // 4
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(2, 6)));    // 2
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Han, new BoardPosition(6, 6))); // 2 (합 14)
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(2, 2)));

            var han = MakeState(PlayerSide.Han, 4, PieceType.Chariot, PieceType.Horse, PieceType.Elephant, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 2, PieceType.Pawn, PieceType.Horse, PieceType.Elephant, PieceType.Pawn);

            JanggiAIController.ResetHistory();
            var disc = JanggiAIController.DecideDiscard(b, han, cho, diff, 0);
            var sp = JanggiAIController.DecideSpawn(b, han, cho, diff);

            Assert.IsFalse(disc.shouldDiscard, "차 소환 코스트(6)를 모아야 하므로 리롤을 중단해야 합니다.");
            Assert.IsFalse(sp.shouldSpawn, "남은 필드 전력 슬롯 6을 저가 기물로 막아서는 안 됩니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void P16_RerollDisciplineAndCannonTempo(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(5, 4)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 4)));

            var han = MakeState(PlayerSide.Han, 4, PieceType.Cannon, PieceType.Pawn, PieceType.Elephant, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 2, PieceType.Horse, PieceType.Pawn, PieceType.Elephant, PieceType.Pawn);

            JanggiAIController.ResetHistory();
            var disc = JanggiAIController.DecideDiscard(b, han, cho, diff, 0);
            var sp = JanggiAIController.DecideSpawn(b, han, cho, diff);

            Assert.IsFalse(disc.shouldDiscard, "4코스트와 포가 있을 때 리롤로 템포를 낭비해서는 안 됩니다.");
            Assert.IsTrue(sp.shouldSpawn);
            Assert.AreEqual(PieceType.Cannon, han.Hand[sp.handIndex]);
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void P17_PalaceDiagonalForcedMateIn2(AIDifficulty diff)
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(5, 0)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 1)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(5, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 1)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsTrue(IsForcedMateIn2ForHan(res.after), "궁성 대각선 강제 2수 외통수를 놓쳤습니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void P18_SpawnPawnBridgeAndCannonKillCombo(AIDifficulty diff)
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Cho, new BoardPosition(5, 0)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(4, 2)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(5, 9)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(4, 7)));

            var han = MakeState(PlayerSide.Han, 1, PieceType.Pawn, PieceType.Horse, PieceType.Elephant, PieceType.Chariot);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = RunAITurn(b, han, cho, diff);

            Assert.IsTrue(res.didSpawn && res.spType == PieceType.Pawn && res.spPos == new BoardPosition(4, 6), "1코스트 졸을 (4,6) 포다리로 소환해야 합니다.");
            Assert.IsNotNull(res.movedPiece);
            Assert.AreEqual(PieceType.Cannon, res.movedPiece.Type);
            Assert.AreEqual(new BoardPosition(4, 2), res.moveTo, "소환한 포다리를 넘어 적 차(4,2)를 즉시 포획해야 합니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void P19_IgnoreFreeChariotBaitToStopMateIn1(AIDifficulty diff)
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 1)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(1, 8)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(7, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(0, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(0, 7)));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);

            Assert.IsTrue(ChoHasMateIn1(b), "테스트 전제: 초의 1수 외통수 위협이 존재해야 합니다.");
            var res = RunAITurn(b, han, cho, diff);
            Assert.IsFalse(ChoHasMateIn1(res.after), "공짜 적 차 미끼에 현혹되어 1수 외통수를 허용했습니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void P20_ElephantDoubleLegSpawnSnipeTrap(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(2, 3)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(2, 5)));
            var ck = b.FindKing(PlayerSide.Cho);
            b.MovePiece(ck, new BoardPosition(5, 1));

            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 2, PieceType.Elephant, PieceType.Horse, PieceType.Horse, PieceType.Horse);
            var res = RunAITurn(b, han, cho, diff);

            Assert.Less(MaxChoImmediateGain(res.after, cho), 80, "초 상 2단계 멱 소환 스나이핑 함정에 차(145)를 헌납했습니다.");
        }

        // ──────────────────────────────────────────────
        // 방어/미방어 교환 이득(SEE) & 포 규칙 단위 검증
        // ──────────────────────────────────────────────

        [Test]
        public void SEE_DefendedVsHangingAndCannonRule()
        {
            var fn = typeof(JanggiAIController).GetMethod("ComputeSnipePenaltyWithDefense", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(fn);

            int EvalPen(Board board, Piece victim, PieceType attacker) => (int)fn.Invoke(null, new object[] { board, victim, attacker });

            // 1) 방어된 마(52) vs 초 마(52) = 순손실 0 (위축 금지), 미방어 마 = 경계(>0)
            var b1 = new Board();
            b1.SetupInitialPosition();
            var h1 = new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(4, 2));
            b1.PlacePiece(h1);
            Assert.Greater(EvalPen(b1, h1, PieceType.Horse), 0);

            b1.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(4, 6)));
            Assert.AreEqual(0, EvalPen(b1, h1, PieceType.Horse));

            // 2) 방어된 차(145) vs 초 1코 졸(18) = 순손실 127이므로 여전히 강한 경계(>30)
            var b2 = new Board();
            b2.SetupInitialPosition();
            var c2 = new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(2, 4));
            b2.PlacePiece(c2);
            b2.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(2, 8)));
            Assert.Greater(EvalPen(b2, c2, PieceType.Pawn), 30);

            // 3) 포 방어자는 초 마는 되잡을 수 있지만 초 포는 되잡을 수 없음
            var b3 = new Board();
            b3.SetupInitialPosition();
            var v3 = new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(4, 2));
            b3.PlacePiece(v3);
            b3.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(4, 5)));
            b3.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(4, 8)));
            Assert.AreEqual(0, EvalPen(b3, v3, PieceType.Horse));
            Assert.Greater(EvalPen(b3, v3, PieceType.Cannon), 0);
        }
    }
}
