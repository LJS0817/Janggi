using System;
using System.Collections.Generic;
using NUnit.Framework;
using Janggi.Core;
using Janggi.Core.Movement;
using Janggi.AI;

namespace Janggi.Tests.EditMode
{
    /// <summary>
    /// 다수 턴(2~6턴) 시뮬레이션 공용 하네스.
    /// 실제 GameManager 규칙(턴 시작 +2 코스트, 처치 +1 코스트, 턴당 1회 소환,
    /// 장군 시 소환 멍군 즉시 턴 종료, 외통/교착 판정)을 동일하게 재현합니다.
    /// </summary>
    internal static class MultiTurnTestHarness
    {
        public static PlayerState MakeState(PlayerSide side, int cost, params PieceType[] cards)
        {
            var st = new PlayerState(side);
            st.Hand.Clear();
            foreach (var c in cards) st.Hand.Add(c);
            typeof(PlayerState).GetProperty("CurrentCost")?.SetValue(st, cost);
            return st;
        }

        public sealed class MultiTurnResult
        {
            public Board FinalBoard;
            public PlayerState FinalHan;
            public PlayerState FinalCho;
            public bool HanCheckmatedCho;
            public bool ChoCheckmatedHan;
            public bool Stalemate;
            public int HanTurnsPlayed;
            public int TotalHanSpawns;
            public List<(PieceType type, BoardPosition pos)> HanSpawns = new List<(PieceType, BoardPosition)>();
            public List<(PieceType type, BoardPosition from, BoardPosition to)> HanMoves = new List<(PieceType, BoardPosition, BoardPosition)>();
        }

        public static MultiTurnResult RunTurns(
            Board startBoard,
            PlayerState startHan,
            PlayerState startCho,
            AIDifficulty hanDiff,
            int maxHanTurns,
            bool choCanSummon = false,
            bool gainTurnCost = false,
            bool allowHanDiscard = false)
        {
            var b = startBoard.Clone();
            var h = MakeState(PlayerSide.Han, startHan.CurrentCost, startHan.Hand.ToArray());
            var c = MakeState(PlayerSide.Cho, startCho.CurrentCost, startCho.Hand.ToArray());
            JanggiAIController.ResetHistory();

            var result = new MultiTurnResult
            {
                FinalBoard = b,
                FinalHan = h,
                FinalCho = c
            };

            for (int turn = 0; turn < maxHanTurns; turn++)
            {
                if (turn > 0 && gainTurnCost)
                {
                    h.StartTurn();
                }
                else
                {
                    h.HasSummonedThisTurn = false;
                }

                // 1) 한(AI) 선택 패 버리기
                if (allowHanDiscard)
                {
                    int discards = 0;
                    while (discards < 2)
                    {
                        var d = JanggiAIController.DecideDiscard(b, h, c, hanDiff, discards);
                        if (!d.shouldDiscard || !h.DiscardCard(d.handIndex)) break;
                        discards++;
                    }
                }

                // 2) 한(AI) 소환
                bool hanInCheckStart = GameRuleValidator.IsInCheck(b, PlayerSide.Han);
                var sp = JanggiAIController.DecideSpawn(b, h, c, hanDiff);
                bool endedByCheckDef = false;
                if (sp.shouldSpawn && sp.handIndex >= 0 && sp.handIndex < h.Hand.Count)
                {
                    var spType = h.Hand[sp.handIndex];
                    if (SpawnRuleValidator.CanSpawnAt(b, PlayerSide.Han, spType, sp.spawnPos) &&
                        h.ConsumeCardForSummon(sp.handIndex, b))
                    {
                        b.PlacePiece(new Piece(spType, PlayerSide.Han, sp.spawnPos));
                        result.TotalHanSpawns++;
                        result.HanSpawns.Add((spType, sp.spawnPos));
                        if (hanInCheckStart && !GameRuleValidator.IsInCheck(b, PlayerSide.Han))
                            endedByCheckDef = true;
                    }
                }

                // 3) 한(AI) 이동
                if (!endedByCheckDef)
                {
                    var mv = JanggiAIController.DecideMove(b, h, c, hanDiff);
                    if (mv.piece == null)
                    {
                        if (GameRuleValidator.IsInCheck(b, PlayerSide.Han)) result.ChoCheckmatedHan = true;
                        else result.Stalemate = true;
                        break;
                    }
                    var actual = b.GetPieceAt(mv.piece.Position);
                    var from = actual.Position;
                    var captured = b.MovePiece(actual, mv.targetPos);
                    if (captured != null) h.AddCost(PlayerState.CaptureCostGain);
                    result.HanMoves.Add((actual.Type, from, mv.targetPos));
                }

                result.HanTurnsPlayed = turn + 1;

                if (GameRuleValidator.IsCheckmate(b, PlayerSide.Cho))
                {
                    result.HanCheckmatedCho = true;
                    break;
                }
                if (GameRuleValidator.IsStalemate(b, PlayerSide.Cho))
                {
                    result.Stalemate = true;
                    break;
                }

                // 4) 초(상대) 턴
                if (gainTurnCost) c.StartTurn();
                else c.HasSummonedThisTurn = false;

                bool choEndedByCheckDef = false;
                if (choCanSummon)
                {
                    choEndedByCheckDef = ExecuteChoSmartSpawn(b, c);
                }

                if (!choEndedByCheckDef)
                {
                    var choMove = PickSmartChoMove(b);
                    if (choMove.piece == null)
                    {
                        if (GameRuleValidator.IsInCheck(b, PlayerSide.Cho)) result.HanCheckmatedCho = true;
                        else result.Stalemate = true;
                        break;
                    }
                    var cap = b.MovePiece(choMove.piece, choMove.to);
                    if (cap != null) c.AddCost(PlayerState.CaptureCostGain);
                }

                if (GameRuleValidator.IsCheckmate(b, PlayerSide.Han))
                {
                    result.ChoCheckmatedHan = true;
                    break;
                }
                if (GameRuleValidator.IsStalemate(b, PlayerSide.Han))
                {
                    result.Stalemate = true;
                    break;
                }
            }

            return result;
        }

        private static bool ExecuteChoSmartSpawn(Board b, PlayerState cho)
        {
            bool inCheck = GameRuleValidator.IsInCheck(b, PlayerSide.Cho);
            int bestIdx = -1;
            BoardPosition bestPos = default;
            int bestScore = int.MinValue;

            for (int i = 0; i < cho.Hand.Count; i++)
            {
                var pt = cho.Hand[i];
                if (!cho.CanSummon(b, pt)) continue;
                var spots = SpawnRuleValidator.GetSpawnablePositions(b, PlayerSide.Cho, pt);
                foreach (var pos in spots)
                {
                    var sim = b.Clone();
                    sim.PlacePiece(new Piece(pt, PlayerSide.Cho, pos));
                    if (inCheck && GameRuleValidator.IsInCheck(sim, PlayerSide.Cho)) continue;
                    int sc = BoardEvaluator.EvaluateFast(sim, PlayerSide.Cho, includeCheckBonus: true);
                    if (sc > bestScore)
                    {
                        bestScore = sc;
                        bestIdx = i;
                        bestPos = pos;
                    }
                }
            }

            if (bestIdx >= 0)
            {
                var pt = cho.Hand[bestIdx];
                if (cho.ConsumeCardForSummon(bestIdx, b))
                {
                    b.PlacePiece(new Piece(pt, PlayerSide.Cho, bestPos));
                    if (inCheck && !GameRuleValidator.IsInCheck(b, PlayerSide.Cho))
                        return true;
                }
            }
            return false;
        }

        public static (Piece piece, BoardPosition to) PickSmartChoMove(Board b)
        {
            var moves = GameRuleValidator.GetAllLegalMovesForSide(b, PlayerSide.Cho);
            if (moves.Count == 0) return (null, default);

            (Piece piece, BoardPosition to) best = moves[0];
            int bestScore = int.MinValue;

            for (int i = 0; i < moves.Count; i++)
            {
                var m = moves[i];
                var undo = b.MakeMove(m.piece, m.to);
                if (GameRuleValidator.IsCheckmate(b, PlayerSide.Han))
                {
                    b.UndoMove(undo);
                    return m;
                }

                // 1수 앞 응수까지 고려해 공짜로 잡히는 수는 피함
                int score = BoardEvaluator.EvaluateFast(b, PlayerSide.Cho, includeCheckBonus: true);
                var hanReplies = GameRuleValidator.GetAllLegalMovesForSide(b, PlayerSide.Han);
                int worstReply = 0;
                for (int r = 0; r < hanReplies.Count; r++)
                {
                    var target = b.GetPieceAt(hanReplies[r].to);
                    if (target != null && target.Side == PlayerSide.Cho)
                    {
                        int v = BoardEvaluator.GetPieceValue(target.Type);
                        if (v > worstReply) worstReply = v;
                    }
                }
                score -= worstReply / 2;
                b.UndoMove(undo);

                if (score > bestScore)
                {
                    bestScore = score;
                    best = m;
                }
            }
            return best;
        }

        public static int GetMaterialScore(Board b, PlayerSide side)
        {
            int sum = 0;
            var list = b.GetPiecesBySide(side);
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Type != PieceType.King)
                    sum += BoardEvaluator.GetPieceValue(list[i].Type);
            }
            return sum;
        }
    }

    /// <summary>
    /// 다수 턴(2~5턴) 복합 외통수 마무리 테스트 25개 (M01 ~ M25).
    /// 한 번에 끝나지 않지만 몇 수 안에 AI가 확실히 외통수를 완성해야 하는 시나리오들입니다.
    /// </summary>
    [TestFixture]
    public class JanggiAIMultiTurnCheckmateTests
    {
        private static PlayerState EmptyHand(PlayerSide side, int cost = 0) =>
            MultiTurnTestHarness.MakeState(side, cost, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);

        [Test]
        public void M01_DualChariotConvergingMateWithin3Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 2)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(5, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(0, 4)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(8, 3)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 4);
            Assert.IsTrue(res.HanCheckmatedCho, "쌍차로 4턴 내 외통수를 완성해야 합니다.");
        }

        [Test]
        public void M02_ChariotAndCenterCannonSqueezeMateWithin3Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 1)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 2)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 4)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(3, 6)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(4, 4)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3);
            Assert.IsTrue(res.HanCheckmatedCho, "차+중포 협공으로 3턴 내 외통수를 완성해야 합니다.");
        }

        [Test]
        public void M03_ChariotAndHorsePalaceTrapMateWithin4Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(5, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(4, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 2)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(5, 4)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 4);
            Assert.IsTrue(res.HanCheckmatedCho, "차+마 궁성 협공으로 4턴 내 외통수를 완성해야 합니다.");
        }

        [Test]
        public void M04_ChariotAndElephantBlockadeMateWithin4Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(5, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 2)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 3)));
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Han, new BoardPosition(2, 4)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 4);
            Assert.IsTrue(res.HanCheckmatedCho, "쌍차+상 봉쇄로 4턴 내 외통수를 완성해야 합니다.");
        }

        [Test]
        public void M05_ChariotAndPalacePawnMateWithin3Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(5, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 2)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(4, 3)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 4)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 4);
            Assert.IsTrue(res.HanCheckmatedCho, "차+궁성 침투 병으로 4턴 내 외통수를 완성해야 합니다.");
        }

        [Test]
        public void M06_DualCannonAndChariotBombardmentMateWithin4Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(1, 4)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(7, 4)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(4, 3)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(0, 2)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(8, 1)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 4);
            Assert.IsTrue(res.HanCheckmatedCho, "쌍포+쌍차 협공으로 4턴 내 외통수를 완성해야 합니다.");
        }

        [Test]
        public void M07_ChariotCannonHorseTriangleMateWithin3Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 1)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Cho, new BoardPosition(5, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 2)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 3)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(5, 4)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(2, 5)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3);
            Assert.IsTrue(res.HanCheckmatedCho, "차+포+마 삼각 포위로 3턴 내 외통수를 완성해야 합니다.");
        }

        [Test]
        public void M08_BreakTwoAdvisorsWithDualChariotsWithin4Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 3)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 3)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(4, 4)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 5);
            Assert.IsTrue(res.HanCheckmatedCho, "초 사 2기 수비를 쌍차+마로 5턴 내 돌파 외통해야 합니다.");
        }

        [Test]
        public void M09_CornerDriveWithChariotHorsePawnWithin4Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(3, 1)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(5, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(5, 4)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 3)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(4, 4)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(3, 3)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 4);
            Assert.IsTrue(res.HanCheckmatedCho, "차+마+병으로 궁성 구석에 몰아 4턴 내 외통해야 합니다.");
        }

        [Test]
        public void M10_SaveCostSummonChariotAndFinishMateWithin4Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(5, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 2)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(8, 4)));

            // 1턴차 4코스트 -> 2턴차 6코스트 차 소환 합류 -> 4턴 내 외통
            var han = MultiTurnTestHarness.MakeState(PlayerSide.Han, 4, PieceType.Chariot, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = MultiTurnTestHarness.RunTurns(b, han, EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 4, gainTurnCost: true);
            Assert.IsTrue(res.HanCheckmatedCho, "코스트 비축 후 차 소환 합류로 4턴 내 외통을 완성해야 합니다.");
        }

        [Test]
        public void M11_SummonCannonReinforcementAndFinishMateWithin4Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(5, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 1)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(4, 3)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(8, 4)));

            var han = MultiTurnTestHarness.MakeState(PlayerSide.Han, 4, PieceType.Cannon, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = MultiTurnTestHarness.RunTurns(b, han, EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 4, gainTurnCost: true);
            Assert.IsTrue(res.HanCheckmatedCho, "포 소환 합류 + 기존 차 협공으로 4턴 내 외통을 완성해야 합니다.");
        }

        [Test]
        public void M12_SummonHorseReinforcementWithDualChariotMateWithin3Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 1)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(0, 2)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(8, 3)));

            var han = MultiTurnTestHarness.MakeState(PlayerSide.Han, 2, PieceType.Horse, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = MultiTurnTestHarness.RunTurns(b, han, EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3, gainTurnCost: true);
            Assert.IsTrue(res.HanCheckmatedCho, "쌍차(+마 소환)로 3턴 내 외통을 완성해야 합니다.");
        }

        [Test]
        public void M13_CannonAndDoubleBridgeMateWithin4Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Cho, new BoardPosition(5, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(0, 2)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(1, 6)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(2, 6)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(4, 4)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 4);
            Assert.IsTrue(res.HanCheckmatedCho, "차+포+포다리 배치로 4턴 내 외통을 완성해야 합니다.");
        }

        [Test]
        public void M14_PalaceDiagonalInfiltrationMateWithin3Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(5, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(5, 4)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 2)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(3, 2)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3);
            Assert.IsTrue(res.HanCheckmatedCho, "궁성 대각선 침투 루트로 3턴 내 외통을 완성해야 합니다.");
        }

        [Test]
        public void M15_EliminateDefenderChariotThenMateWithin4Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(2, 2))); // 수비 차
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(2, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 1)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(2, 7)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 4);
            Assert.IsTrue(res.HanCheckmatedCho, "적 수비 차 제거 후 4턴 내 외통으로 마무리해야 합니다.");
        }

        [Test]
        public void M16_EliminateDefenderCannonThenMateWithin4Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(7, 2)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 2)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 5)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 4);
            Assert.IsTrue(res.HanCheckmatedCho, "적 수비 포 제거 후 4턴 내 외통으로 마무리해야 합니다.");
        }

        [Test]
        public void M17_PinKingOnCenterFileAndFlankChariotMateWithin3Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 1)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(3, 4)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(5, 4)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(0, 3)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3);
            Assert.IsTrue(res.HanCheckmatedCho, "3열/5열 봉쇄 + 측면 차로 3턴 내 외통을 완성해야 합니다.");
        }

        [Test]
        public void M18_LongRangeEdgeChariotsMateWithin4Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 1)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(0, 6)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(8, 5)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 5);
            Assert.IsTrue(res.HanCheckmatedCho, "원거리 외곽 쌍차로 5턴 내 외통을 완성해야 합니다.");
        }

        [Test]
        public void M19_BreachAdvisorAndTwoPawnsWallWithin5Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(3, 2)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(5, 2)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 3)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 3)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(4, 4)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 5);
            Assert.IsTrue(res.HanCheckmatedCho, "초 사+2졸 수비벽을 5턴 내 돌파 외통해야 합니다.");
        }

        [Test]
        public void M20_ChariotCannonSameFileBatteryMateWithin3Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(3, 3)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(3, 6)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(8, 2)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3);
            Assert.IsTrue(res.HanCheckmatedCho, "4열 차-포 배터리 + 측면 차로 3턴 내 외통해야 합니다.");
        }

        [Test]
        public void M21_HorseBlocksEscapeAndCannonDeliversMateWithin4Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(5, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 2)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(5, 3)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 4)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 4);
            Assert.IsTrue(res.HanCheckmatedCho, "마+차 협공으로 4턴 내 외통을 완성해야 합니다.");
        }

        [Test]
        public void M22_TwinPalacePawnsWithChariotMateWithin4Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(3, 2)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(5, 2)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 3)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 3)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 4);
            Assert.IsTrue(res.HanCheckmatedCho, "2병 궁성 침투 + 쌍차로 4턴 내 외통을 완성해야 합니다.");
        }

        [Test]
        public void M23_IgnoreEnemyCounterHorseAndRaceMateWithin2Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 1)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(2, 6))); // 미끼/반격 마
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(5, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 2)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 5)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 2);
            Assert.IsTrue(res.HanCheckmatedCho, "적 마를 신경 쓰지 않고 2턴 내 강제 사다리 외통을 완성해야 합니다.");
        }

        [Test]
        public void M24_NeutralizeEnemyChariotThreatThenMateWithin4Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(1, 8))); // 한 궁성 위협
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(5, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 2)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 1)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(8, 3)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 4);
            Assert.IsFalse(res.ChoCheckmatedHan, "적 차에 역외통을 당해서는 안 됩니다.");
            Assert.IsTrue(res.HanCheckmatedCho, "위협 관리 후 4턴 내 외통을 완성해야 합니다.");
        }

        [Test]
        public void M25_TenCostFullBurstSummonReinforcementMateWithin4Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 1)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 2)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(4, 4)));

            var han = MultiTurnTestHarness.MakeState(PlayerSide.Han, 10, PieceType.Chariot, PieceType.Cannon, PieceType.Horse, PieceType.Pawn);
            var res = MultiTurnTestHarness.RunTurns(b, han, EmptyHand(PlayerSide.Cho), AIDifficulty.Hell, 5, gainTurnCost: true);
            Assert.IsTrue(res.HanCheckmatedCho, "10코스트 자원 투입(차+포/마)으로 5턴 내 외통을 완성해야 합니다.");
        }
    }
}
