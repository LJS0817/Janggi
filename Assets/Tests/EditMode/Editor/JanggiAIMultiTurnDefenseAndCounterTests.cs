using NUnit.Framework;
using Janggi.Core;
using Janggi.AI;

namespace Janggi.Tests.EditMode
{
    /// <summary>
    /// 다수 턴(2~5턴) 복합 수비, 위기 탈출 및 역전 시나리오 25개 (M26 ~ M50).
    /// </summary>
    [TestFixture]
    public class JanggiAIMultiTurnDefenseAndCounterTests
    {
        private static PlayerState Hand(PlayerSide side, int cost, params PieceType[] cards) =>
            MultiTurnTestHarness.MakeState(side, cost, cards);

        private static PlayerState EmptyHand(PlayerSide side, int cost = 0) =>
            MultiTurnTestHarness.MakeState(side, cost, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);

        [Test]
        public void M26_SurviveDualChariotOnslaughtFor3Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(2, 6)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(6, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 7)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(7, 7)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(4, 6)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han, 2), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3, gainTurnCost: true);
            Assert.IsFalse(res.ChoCheckmatedHan, "초 쌍차 파상공세 속에서 3턴 동안 외통을 당해서는 안 됩니다.");
        }

        [Test]
        public void M27_SurviveCenterCannonAndChariotAssaultFor3Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(4, 2)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(6, 6)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 5)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(2, 7)));

            var res = MultiTurnTestHarness.RunTurns(b, Hand(PlayerSide.Han, 2, PieceType.Horse, PieceType.Pawn, PieceType.Elephant, PieceType.Pawn),
                EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3, gainTurnCost: true);
            Assert.IsFalse(res.ChoCheckmatedHan, "초 중포+차 합동 공세 속에서 3턴 생존해야 합니다.");
        }

        [Test]
        public void M28_SurviveHorseAndCannonPalaceIncursionFor3Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(5, 6)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(1, 7)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(2, 7)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 6)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(6, 8)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3);
            Assert.IsFalse(res.ChoCheckmatedHan, "초 마+포 궁성 침투에서 3턴 생존해야 합니다.");
        }

        [Test]
        public void M29_SurviveContinuousCheckRelayFor3Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(4, 4))); // 시작 장군
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(6, 6)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(0, 7)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(2, 7)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han, 2), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3, gainTurnCost: true);
            Assert.IsFalse(res.ChoCheckmatedHan, "연속 장군 릴레이 속에서도 3턴 생존해야 합니다.");
        }

        [Test]
        public void M30_DefendFromEmptyFieldWithCannonSummonFor3Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(3, 5)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 5)));

            var han = Hand(PlayerSide.Han, 4, PieceType.Cannon, PieceType.Horse, PieceType.Pawn, PieceType.Elephant);
            var res = MultiTurnTestHarness.RunTurns(b, han, EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3, gainTurnCost: true);
            Assert.IsFalse(res.ChoCheckmatedHan);
            Assert.GreaterOrEqual(res.TotalHanSpawns, 1, "열세 상황에서 수비/반격 기물을 소환해야 합니다.");
        }

        [Test]
        public void M31_DefendFromEmptyFieldWithChariotSummonCounterFor3Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(2, 5)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(5, 5)));

            var han = Hand(PlayerSide.Han, 6, PieceType.Chariot, PieceType.Horse, PieceType.Pawn, PieceType.Elephant);
            var res = MultiTurnTestHarness.RunTurns(b, han, EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3, gainTurnCost: true);
            Assert.IsFalse(res.ChoCheckmatedHan);
            Assert.GreaterOrEqual(res.TotalHanSpawns, 1);
        }

        [Test]
        public void M32_SurviveAgainstChoChariotBombSummonFor3Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(2, 6)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(7, 7)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(4, 6)));

            var han = Hand(PlayerSide.Han, 4, PieceType.Cannon, PieceType.Horse, PieceType.Pawn, PieceType.Elephant);
            var cho = Hand(PlayerSide.Cho, 6, PieceType.Chariot, PieceType.Horse, PieceType.Pawn, PieceType.Pawn);
            var res = MultiTurnTestHarness.RunTurns(b, han, cho, AIDifficulty.Hard, 3, choCanSummon: true, gainTurnCost: true);
            Assert.IsFalse(res.ChoCheckmatedHan, "초의 6코스트 차 소환 폭탄에도 3턴 생존해야 합니다.");
        }

        [Test]
        public void M33_SurviveAgainstChoCannonBombSummonFor3Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(1, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 6)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(2, 7)));

            var han = Hand(PlayerSide.Han, 2, PieceType.Horse, PieceType.Pawn, PieceType.Elephant, PieceType.Pawn);
            var cho = Hand(PlayerSide.Cho, 4, PieceType.Cannon, PieceType.Pawn, PieceType.Horse, PieceType.Pawn);
            var res = MultiTurnTestHarness.RunTurns(b, han, cho, AIDifficulty.Hard, 3, choCanSummon: true, gainTurnCost: true);
            Assert.IsFalse(res.ChoCheckmatedHan, "초의 4코스트 포 소환 공세에도 3턴 생존해야 합니다.");
        }

        [Test]
        public void M34_CrushThreeAdvancingChoPawnsWaveIn3Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(2, 5)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 5)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(6, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 6)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(6, 7)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3);
            Assert.IsFalse(res.ChoCheckmatedHan);
            Assert.Greater(MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Han),
                MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Cho));
        }

        [Test]
        public void M35_SurviveWithOnlyOneAdvisorLeftFor3Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 1)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 8)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(6, 6)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(5, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(2, 7)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(6, 8)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3);
            Assert.IsFalse(res.ChoCheckmatedHan, "사 1기 상실 상태에서도 3턴 생존해야 합니다.");
        }

        [Test]
        public void M36_SurviveWithLoneKingNoAdvisorsFor3Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 1)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 8)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(2, 5)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(7, 4)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(7, 6)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 7)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(6, 7)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(4, 6)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3);
            Assert.IsFalse(res.ChoCheckmatedHan, "사가 모두 없는 단독 왕 상태에서도 차+포로 3턴 생존해야 합니다.");
        }

        [Test]
        public void M37_RescuePinnedDefenderAndSurvive3Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(4, 3)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(4, 6))); // 절대 핀
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 6)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(3, 5)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3);
            Assert.IsFalse(res.ChoCheckmatedHan);
        }

        [Test]
        public void M38_EvadeRepeatedHorseForkThreatsFor3Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(5, 5)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(7, 8)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(6, 8)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 6)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3);
            Assert.IsFalse(res.ChoCheckmatedHan);
            Assert.Greater(MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Han), 150);
        }

        [Test]
        public void M39_DefendSimultaneousHorseAndElephantInvasionFor3Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(3, 5)));
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Cho, new BoardPosition(6, 4)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(2, 7)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(6, 7)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3);
            Assert.IsFalse(res.ChoCheckmatedHan);
        }

        [Test]
        public void M40_SurviveCrisisThenCounterCaptureEnemyChariotIn2Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 초 차(4,5) 장군 + 초 차(1,4) 무방비. 한 차(1,7)가 (4,7) 막거나 (1,4) 잡는 수 판단
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(4, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(1, 4)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 5)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 2);
            Assert.IsFalse(res.ChoCheckmatedHan);
            Assert.GreaterOrEqual(MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Han),
                MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Cho));
        }

        [Test]
        public void M41_CheckDefenseSpawnThenCounterattackFor3Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 8)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 8)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(5, 8)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(4, 3)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 5)));

            var han = Hand(PlayerSide.Han, 1, PieceType.Pawn, PieceType.Horse, PieceType.Elephant, PieceType.Pawn);
            var res = MultiTurnTestHarness.RunTurns(b, han, EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3, gainTurnCost: true);
            Assert.IsFalse(res.ChoCheckmatedHan, "장군 소환 방어 후 3턴 생존 및 반격해야 합니다.");
        }

        [Test]
        public void M42_DismantleDualCannonBridgesOver3Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(4, 2)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 4)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(1, 2)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(1, 4)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 4)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(2, 6)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3);
            Assert.IsFalse(res.ChoCheckmatedHan, "초 쌍포 포다리를 해체하며 3턴 생존해야 합니다.");
        }

        [Test]
        public void M43_EscapeFromBackRankCornerPressureFor3Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 1)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(5, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(5, 4))); // 장군
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(7, 7)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 7)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3);
            Assert.IsFalse(res.ChoCheckmatedHan, "궁성 하단 구석 압박에서 3턴 탈출·생존해야 합니다.");
        }

        [Test]
        public void M44_StopChariotAndPawnPalaceDiagonalBreachFor3Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(3, 6)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(5, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 6)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(6, 7)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3);
            Assert.IsFalse(res.ChoCheckmatedHan, "초 차+졸 궁성 대각선 침투를 3턴 저지해야 합니다.");
        }

        [Test]
        public void M45_BalancedMidgameSkirmishMaintainsParityOver3Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(1, 4)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(7, 2)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(3, 4)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 5)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(1, 7)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(5, 6)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3);
            Assert.IsFalse(res.ChoCheckmatedHan);
            Assert.GreaterOrEqual(MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Han), 160,
                "동급 전력 중반 난전에서 치명적 기물 손실 없이 버텨야 합니다.");
        }

        [Test]
        public void M46_SaveCannonUnderChariotAndElephantAssaultFor3Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(6, 6)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(5, 6)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(6, 3)));
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Cho, new BoardPosition(4, 3)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 6)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3);
            Assert.IsFalse(res.ChoCheckmatedHan);
            Assert.GreaterOrEqual(MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Han), 200);
        }

        [Test]
        public void M47_ZeroCostMobilityDefenseSurvives3Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(3, 5)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(6, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(2, 7)));
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Han, new BoardPosition(7, 7)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han, 0), EmptyHand(PlayerSide.Cho, 0), AIDifficulty.Hard, 3);
            Assert.IsFalse(res.ChoCheckmatedHan);
        }

        [Test]
        public void M48_BuildMaterialLeadWhileChoIsWeakOver3Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(2, 4)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(6, 4)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(6, 6)));

            var han = Hand(PlayerSide.Han, 4, PieceType.Cannon, PieceType.Horse, PieceType.Pawn, PieceType.Elephant);
            var res = MultiTurnTestHarness.RunTurns(b, han, EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3, gainTurnCost: true);
            Assert.IsFalse(res.ChoCheckmatedHan);
            Assert.Greater(MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Han),
                MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Cho) + 120);
        }

        [Test]
        public void M49_DefendInitialCheckThenReverseIntoMateWithin4Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(5, 9)));
            // 초 차(4,5)가 시작부터 장군을 걸지만, 한 차(1,5)로 공짜 포획 후 쌍차로 4턴 내 역전 외통!
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(4, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 2)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 4);
            Assert.IsFalse(res.ChoCheckmatedHan);
            Assert.IsTrue(res.HanCheckmatedCho, "초 장군 수비(적 차 제거) 후 4턴 내 역전 외통을 완성해야 합니다.");
        }

        [Test]
        public void M50_HeavyFullArmyBrawlSurvives3TurnsWithoutBlunder()
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 양측 16코스트 풀전력 난전
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(0, 4)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(8, 4)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(1, 2)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(3, 3)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(0, 6)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(8, 6)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(7, 7)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(5, 6)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3);
            Assert.IsFalse(res.ChoCheckmatedHan, "풀전력 난전에서 3턴 내 외통을 당해서는 안 됩니다.");
        }
    }
}
