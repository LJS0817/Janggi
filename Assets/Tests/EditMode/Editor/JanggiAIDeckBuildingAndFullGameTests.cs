using System.Linq;
using NUnit.Framework;
using Janggi.Core;
using Janggi.AI;

namespace Janggi.Tests.EditMode
{
    /// <summary>
    /// 덱 빌딩·리롤·코스트(+2/+1)·스폰 스나이핑·소환 편향 복합 검증 및
    /// 멀티턴 매크로/풀 보드 대국 시나리오 25개 (M76 ~ M100).
    /// </summary>
    [TestFixture]
    public class JanggiAIDeckBuildingAndFullGameTests
    {
        private static PlayerState Hand(PlayerSide side, int cost, params PieceType[] cards) =>
            MultiTurnTestHarness.MakeState(side, cost, cards);

        private static PlayerState EmptyHand(PlayerSide side, int cost = 0) =>
            MultiTurnTestHarness.MakeState(side, cost, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);

        [Test]
        public void M76_OpeningFourTurnBuildupDevelopsCombatPiecesLegally()
        {
            var b = new Board();
            b.SetupInitialPosition();

            var han = Hand(PlayerSide.Han, 2, PieceType.Horse, PieceType.Cannon, PieceType.Chariot, PieceType.Pawn);
            var cho = Hand(PlayerSide.Cho, 2, PieceType.Horse, PieceType.Pawn, PieceType.Elephant, PieceType.Pawn);

            var res = MultiTurnTestHarness.RunTurns(b, han, cho, AIDifficulty.Hard, 4, choCanSummon: true, gainTurnCost: true, allowHanDiscard: true);
            Assert.IsFalse(res.ChoCheckmatedHan);
            Assert.GreaterOrEqual(res.TotalHanSpawns, 1, "초반 4턴 빌드업 동안 최소 1기 이상 전투 기물을 소환해야 합니다.");
        }

        [Test]
        public void M77_FourPawnsHandWithHighCostTriggersRerollOnStrategicAI()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 5)));

            var han = Hand(PlayerSide.Han, 6, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = Hand(PlayerSide.Cho, 2, PieceType.Horse, PieceType.Pawn, PieceType.Elephant, PieceType.Pawn);

            JanggiAIController.ResetHistory();
            var d = JanggiAIController.DecideDiscard(b, han, cho, AIDifficulty.Hell, 0);
            Assert.IsTrue(d.shouldDiscard, "극악 AI는 4졸 약한 패에 6코스트 보유 시 리롤로 고가치 기물을 탐색해야 합니다.");
        }

        [Test]
        public void M78_WaitAtFieldCost14ThenSummonChariotNextTurn()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 5)));  // 6
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(7, 7)));   // 4
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(2, 6)));    // 2
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Han, new BoardPosition(6, 6))); // 2 (합 14)
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 3)));

            var han = Hand(PlayerSide.Han, 4, PieceType.Chariot, PieceType.Horse, PieceType.Elephant, PieceType.Pawn);
            var res = MultiTurnTestHarness.RunTurns(b, han, EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 2, gainTurnCost: true);

            Assert.IsTrue(res.HanSpawns.Any(s => s.type == PieceType.Chariot),
                "1턴차 4코스트에서 저가 소환을 참고 2턴차 6코스트에 차를 소환해야 합니다.");
            Assert.LessOrEqual(res.FinalBoard.GetTotalPieceCost(PlayerSide.Han), PlayerState.MaxFieldCost);
        }

        [Test]
        public void M79_CaptureBonusCostEnablesNextTurnChariotSummon()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(2, 6)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(2, 5))); // 안전한 Row 5 공짜 마 (처치 시 +1 코스트)

            // 1턴차 3코스트 + 처치(+1) = 4코스트 -> 2턴차 시작(+2) = 6코스트 차 소환!
            var han = Hand(PlayerSide.Han, 3, PieceType.Chariot, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = MultiTurnTestHarness.RunTurns(b, han, EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 2, gainTurnCost: true);

            Assert.IsTrue(res.HanSpawns.Any(s => s.type == PieceType.Chariot),
                "기물 처치 +1 코스트 보너스를 얻어 2턴차에 차(6코스트)를 소환해야 합니다.");
        }

        [Test]
        public void M80_CaptureBonusCostEnablesEarlyCannonSummon()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(6, 6)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(6, 5))); // 안전한 Row 5 공짜 졸 (처치 시 +1 코스트)

            // 1턴차 1코스트 + 처치(+1) = 2코스트 -> 2턴차 시작(+2) = 4코스트 포 소환!
            var han = Hand(PlayerSide.Han, 1, PieceType.Cannon, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = MultiTurnTestHarness.RunTurns(b, han, EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 2, gainTurnCost: true);

            Assert.IsTrue(res.HanSpawns.Any(s => s.type == PieceType.Cannon),
                "기물 처치 +1 코스트로 2턴차 4코스트 포를 조기 소환해야 합니다.");
        }

        [Test]
        public void M81_NearMaxFieldCost18SummonsHorseForImmediateSnipe()
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 한 필드 코스트 18 (차 3기)
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(0, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(5, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(8, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(1, 7))); // (0,9)/(2,9) 마 소환 즉시 포획 대상!

            var han = Hand(PlayerSide.Han, 6, PieceType.Chariot, PieceType.Cannon, PieceType.Horse, PieceType.Pawn);
            var res = MultiTurnTestHarness.RunTurns(b, han, EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 1);

            Assert.IsTrue(res.HanSpawns.Any(s => s.type == PieceType.Horse), "필드 상한 20 내에서 마(2코)를 소환해 즉시 적 차를 잡아야 합니다.");
            Assert.LessOrEqual(res.FinalBoard.GetTotalPieceCost(PlayerSide.Han), PlayerState.MaxFieldCost);
        }

        [Test]
        public void M82_DoubleTurnHorseSnipeAndFollowupAttack()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(1, 7))); // 1턴차 마 스나이핑 대상
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(3, 6)));

            var han = Hand(PlayerSide.Han, 2, PieceType.Horse, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            int initCho = MultiTurnTestHarness.GetMaterialScore(b, PlayerSide.Cho);
            var res = MultiTurnTestHarness.RunTurns(b, han, EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 2, gainTurnCost: true);

            Assert.Less(MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Cho), initCho - 60,
                "마 소환 스나이핑으로 초 포(1,7)를 즉시 제거하고 2턴 우세를 유지해야 합니다.");
        }

        [Test]
        public void M83_ChariotSpawnSnipeEliminatesEnemyCannonImmediately()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(7, 2)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 4)));

            var han = Hand(PlayerSide.Han, 6, PieceType.Chariot, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            int initCho = MultiTurnTestHarness.GetMaterialScore(b, PlayerSide.Cho);
            var res = MultiTurnTestHarness.RunTurns(b, han, EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 1);

            Assert.Less(MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Cho), initCho - 60,
                "(7,9) 차 소환 즉시 (7,2) 무방비 초 포를 스나이핑해야 합니다.");
        }

        [Test]
        public void M84_SafeSpawnWhileChoHoldsChariotReadyToSummon()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(2, 4)));

            var han = Hand(PlayerSide.Han, 6, PieceType.Chariot, PieceType.Horse, PieceType.Pawn, PieceType.Pawn);
            var cho = Hand(PlayerSide.Cho, 6, PieceType.Chariot, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);

            var res = MultiTurnTestHarness.RunTurns(b, han, cho, AIDifficulty.Hard, 2, choCanSummon: true, gainTurnCost: true);
            Assert.IsFalse(res.ChoCheckmatedHan);
            Assert.GreaterOrEqual(res.TotalHanSpawns, 1);
        }

        [Test]
        public void M85_MaintainDoubleCannonSpotLockdownOver2Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(7, 2)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 2)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 5)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(1, 6)));

            var cho = Hand(PlayerSide.Cho, 2, PieceType.Cannon, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), cho, AIDifficulty.Hard, 2, choCanSummon: true, gainTurnCost: true);

            Assert.IsFalse(res.ChoCheckmatedHan);
            Assert.AreEqual(0, res.FinalBoard.GetPiecesBySide(PlayerSide.Cho).Count(p => p.Type == PieceType.Cannon),
                "초 포진지 봉쇄로 2턴 동안 초 포 소환을 차단해야 합니다.");
        }

        [Test]
        public void M86_ProtectHighValuePieceAgainstChoHorseAndElephantHand()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(2, 5)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(2, 2)));

            var cho = Hand(PlayerSide.Cho, 2, PieceType.Horse, PieceType.Elephant, PieceType.Horse, PieceType.Elephant);
            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), cho, AIDifficulty.Hell, 2, choCanSummon: true, gainTurnCost: true);

            Assert.IsFalse(res.ChoCheckmatedHan);
            Assert.GreaterOrEqual(MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Han), 150);
        }

        [Test]
        public void M87_SpawnBias_PrefersOpenFlankOverSingleEmptyPalaceSlot()
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 9행 중 (4,9) 궁성 칸과 (7,9) 외곽 칸만 비워둠
            foreach (int c in new[] { 0, 1, 2, 6, 8 })
                b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(c, 9)));

            var han = Hand(PlayerSide.Han, 6, PieceType.Chariot, PieceType.Chariot, PieceType.Chariot, PieceType.Chariot);
            JanggiAIController.ResetHistory();
            var sp = JanggiAIController.DecideSpawn(b, han, EmptyHand(PlayerSide.Cho), AIDifficulty.Hard);

            Assert.IsTrue(sp.shouldSpawn);
            Assert.AreEqual(new BoardPosition(7, 9), sp.spawnPos, "궁성 뒤 (4,9) 대신 개방된 외곽 (7,9)에 소환해야 합니다.");
        }

        [Test]
        public void M88_SpawnBias_PrefersCorner0_9OverTrappedBehindKing4_9()
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 9행 중 (0,9)와 (4,9)만 비워둠
            foreach (int c in new[] { 1, 2, 6, 7, 8 })
                b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(c, 9)));

            var han = Hand(PlayerSide.Han, 2, PieceType.Horse, PieceType.Horse, PieceType.Horse, PieceType.Horse);
            JanggiAIController.ResetHistory();
            var sp = JanggiAIController.DecideSpawn(b, han, EmptyHand(PlayerSide.Cho), AIDifficulty.Normal);

            Assert.IsTrue(sp.shouldSpawn);
            Assert.AreEqual(new BoardPosition(0, 9), sp.spawnPos, "기동성 0인 (4,9) 대신 움직일 수 있는 (0,9)에 마를 소환해야 합니다.");
        }

        [Test]
        public void M89_SpawnBias_StillAllows4_9WhenItIsTheOnlyCheckDefenseSquare()
        {
            var b = new Board();
            // 한 왕(3,9), 초 차(8,9)가 9행 가로 장군 중 -> (4,9)에 기물을 소환해야만 장군 차단!
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(3, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 8)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(4, 8)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(8, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(1, 8)));
            // (5,9),(6,9),(7,9)는 이미 막혀있다고 가정하면 안 되므로 빈칸 중 (4,9)만 유효하게 (5,9),(6,9),(7,9)에 아군 졸 배치하면 장군 자체가 안 됨!
            // 대신 초 차가 (5,9)에 붙어 장군 -> (4,9)가 유일한 차단 칸!
            b.RemovePiece(b.GetPieceAt(new BoardPosition(8, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(5, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(5, 4))); // (5,9) 보호

            var han = Hand(PlayerSide.Han, 2, PieceType.Horse, PieceType.Horse, PieceType.Horse, PieceType.Horse);
            JanggiAIController.ResetHistory();
            var sp = JanggiAIController.DecideSpawn(b, han, EmptyHand(PlayerSide.Cho), AIDifficulty.Hard);

            Assert.IsTrue(sp.shouldSpawn, "유일한 장군 차단 칸이면 (4,9)에도 정상적으로 소환할 수 있어야 합니다.");
            Assert.AreEqual(new BoardPosition(4, 9), sp.spawnPos);
        }

        [Test]
        public void M90_PrioritizeDevelopingIdleBackRankPiecesOverLowCostSpam()
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 9행에 이미 마 2기가 미전개 상태로 대기 중
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(1, 9)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(7, 9)));

            var han = Hand(PlayerSide.Han, 4, PieceType.Elephant, PieceType.Pawn, PieceType.Horse, PieceType.Pawn);
            JanggiAIController.ResetHistory();
            var sp = JanggiAIController.DecideSpawn(b, han, EmptyHand(PlayerSide.Cho), AIDifficulty.Hard);

            Assert.IsFalse(sp.shouldSpawn, "미전개 기물이 2기 이상 쌓여 있을 때는 저가 추가 소환 대신 기존 기물 전개를 우선해야 합니다.");
        }

        [Test]
        public void M91_MaxCost10SpendsCostToSummonPowerPiece()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(2, 6)));

            var han = Hand(PlayerSide.Han, 10, PieceType.Chariot, PieceType.Cannon, PieceType.Horse, PieceType.Pawn);
            JanggiAIController.ResetHistory();
            var sp = JanggiAIController.DecideSpawn(b, han, EmptyHand(PlayerSide.Cho), AIDifficulty.Hard);

            Assert.IsTrue(sp.shouldSpawn, "10코스트 만충 상태에서는 핵심 전투 기물을 소환해야 합니다.");
            Assert.AreEqual(PieceType.Chariot, han.Hand[sp.handIndex]);
        }

        [Test]
        public void M92_NormalDifficultyCompletesDualChariotMateWithin4Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 1)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(5, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 2)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 4)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Normal, 4);
            Assert.IsTrue(res.HanCheckmatedCho, "보통(Normal) 난이도도 쌍차 우세 종반에서 4턴 내 외통을 완성해야 합니다.");
        }

        [Test]
        public void M93_EasyDifficultyPlays5LegalTurnsWithoutException()
        {
            var b = new Board();
            b.SetupInitialPosition();

            var han = Hand(PlayerSide.Han, 4, PieceType.Chariot, PieceType.Cannon, PieceType.Horse, PieceType.Pawn);
            var cho = Hand(PlayerSide.Cho, 4, PieceType.Horse, PieceType.Elephant, PieceType.Pawn, PieceType.Pawn);

            var res = MultiTurnTestHarness.RunTurns(b, han, cho, AIDifficulty.Easy, 5, choCanSummon: true, gainTurnCost: true);
            Assert.GreaterOrEqual(res.HanTurnsPlayed, 1);
            Assert.IsNotNull(res.FinalBoard.FindKing(PlayerSide.Han));
        }

        [Test]
        public void M94_HardAIGainsAdvantageOverSmartChoIn6TurnMidgame()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(2, 5)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(7, 7)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(2, 3)));
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Cho, new BoardPosition(6, 3)));

            var han = Hand(PlayerSide.Han, 4, PieceType.Chariot, PieceType.Horse, PieceType.Pawn, PieceType.Elephant);
            var cho = Hand(PlayerSide.Cho, 2, PieceType.Horse, PieceType.Pawn, PieceType.Elephant, PieceType.Pawn);

            var res = MultiTurnTestHarness.RunTurns(b, han, cho, AIDifficulty.Hard, 6, choCanSummon: true, gainTurnCost: true);
            Assert.IsFalse(res.ChoCheckmatedHan);
            Assert.IsTrue(res.HanCheckmatedCho ||
                          MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Han) >
                          MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Cho));
        }

        [Test]
        public void M95_HellAIConvertsChariotCannonHorseEndgameWithin5Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 1)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Cho, new BoardPosition(5, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 3)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 3)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(3, 6)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(4, 4)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hell, 5);
            Assert.IsTrue(res.HanCheckmatedCho, "극악 AI는 쌍차+중포 우세 종반을 5턴 내 외통으로 마무리해야 합니다.");
        }

        [Test]
        public void M96_CheckDefenseSpawnEndsTurnImmediatelyWithoutExtraMove()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 8)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 8)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(5, 8)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(4, 3)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(1, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(7, 7)));

            var han = Hand(PlayerSide.Han, 1, PieceType.Pawn, PieceType.Horse, PieceType.Elephant, PieceType.Pawn);
            var res = MultiTurnTestHarness.RunTurns(b, han, EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 1);

            Assert.AreEqual(1, res.TotalHanSpawns, "장군 차단을 위해 1기 소환해야 합니다.");
            Assert.AreEqual(0, res.HanMoves.Count, "장군 상태에서 소환으로 멍군 성공 시 추가 이동 없이 즉시 턴 종료되어야 합니다.");
        }

        [Test]
        public void M97_SurviveChoTripleSnipeHandOver2TurnsWithoutLosingChariot()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(3, 5)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(1, 4)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(2, 4)));

            var cho = Hand(PlayerSide.Cho, 6, PieceType.Chariot, PieceType.Cannon, PieceType.Horse, PieceType.Pawn);
            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), cho, AIDifficulty.Hell, 2, choCanSummon: true, gainTurnCost: true);

            Assert.IsFalse(res.ChoCheckmatedHan);
            Assert.GreaterOrEqual(MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Han), 150,
                "상대 3중 스나이핑 손패 속에서도 2턴 동안 차를 지켜내야 합니다.");
        }

        [Test]
        public void M98_SummonChariotOnOpenBackRankAndEliminateInvadingChoChariot()
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 초 차가 한 1선 (0,9)을 점거 중 -> 한 차를 (6,9)나 (1,9)에 소환해 즉시 초 차 제거!
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(0, 9)));

            var han = Hand(PlayerSide.Han, 6, PieceType.Chariot, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            int initCho = MultiTurnTestHarness.GetMaterialScore(b, PlayerSide.Cho);
            var res = MultiTurnTestHarness.RunTurns(b, han, EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 1);

            Assert.Less(MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Cho), initCho - 100,
                "한 1선(0,9)을 점거한 초 차를 1선 차 소환 즉시 가로 이동으로 제거해야 합니다.");
        }

        [Test]
        public void M99_BikjangPressureConvertsToCheckmateWithin4Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 1)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 8)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 2)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 3)));

            Assert.IsTrue(GameRuleValidator.IsBikjang(b));
            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 4);
            Assert.IsTrue(res.HanCheckmatedCho, "빅장 상태에서 쌍차로 4턴 내 외통을 완성해야 합니다.");
        }

        [Test]
        public void M100_FullComplex14PieceBoard3TurnBattleNoBlunderOrTimeout()
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 양측 14기 이상 풀 보드 복합 전투 + 6코스트 + 혼합 손패
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(0, 3)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(1, 2)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(2, 4)));
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Cho, new BoardPosition(6, 3)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 4)));

            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(8, 6)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(7, 7)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(5, 6)));
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Han, new BoardPosition(2, 6)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(4, 6)));

            var han = Hand(PlayerSide.Han, 6, PieceType.Chariot, PieceType.Cannon, PieceType.Horse, PieceType.Pawn);
            var cho = Hand(PlayerSide.Cho, 4, PieceType.Cannon, PieceType.Horse, PieceType.Elephant, PieceType.Pawn);

            var res = MultiTurnTestHarness.RunTurns(b, han, cho, AIDifficulty.Hard, 3, choCanSummon: true, gainTurnCost: true, allowHanDiscard: true);
            Assert.IsFalse(res.ChoCheckmatedHan, "복합 16기 풀 보드 대국에서 3턴 내 외통을 당해서는 안 됩니다.");
            Assert.GreaterOrEqual(res.HanTurnsPlayed, 1);
            Assert.IsNotNull(res.FinalBoard.FindKing(PlayerSide.Han));
        }
    }
}
