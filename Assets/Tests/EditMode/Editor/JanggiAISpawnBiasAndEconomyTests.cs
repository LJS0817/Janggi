using System;
using NUnit.Framework;
using Janggi.Core;
using Janggi.AI;

namespace Janggi.Tests.EditMode
{
    /// <summary>
    /// AI 소환 위치 편향(왕 근처/자기 궁성 갇힘) 회귀 테스트, 평가 함수 검증,
    /// 소환 스나이핑/방어 및 자원·리롤·난이도별 행동 테스트 20개 (S01 ~ S20).
    /// </summary>
    [TestFixture]
    public class JanggiAISpawnBiasAndEconomyTests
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
        // 1. 왕 근처(자기 궁성) 소환 편향 회귀 테스트 (S01 ~ S08)
        // ──────────────────────────────────────────────

        [Test]
        public void S01_SpawnBias_NormalChariotAvoidsBoxedSquareBehindKing()
        {
            var b = new Board();
            b.SetupInitialPosition();
            var han = MakeState(PlayerSide.Han, 6, PieceType.Chariot, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 2, PieceType.Pawn, PieceType.Horse, PieceType.Elephant, PieceType.Pawn);

            JanggiAIController.ResetHistory();
            var sp = JanggiAIController.DecideSpawn(b, han, cho, AIDifficulty.Normal);

            Assert.IsTrue(sp.shouldSpawn, "6코스트 차를 소환해야 합니다.");
            Assert.AreEqual(PieceType.Chariot, han.Hand[sp.handIndex]);
            Assert.AreNotEqual(new BoardPosition(4, 9), sp.spawnPos, "왕 바로 뒤 (4,9)에 차를 가두어 소환해서는 안 됩니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void S02_SpawnBias_StrategicChariotAvoidsBoxedSquareBehindKing(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            var han = MakeState(PlayerSide.Han, 6, PieceType.Chariot, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 2, PieceType.Pawn, PieceType.Horse, PieceType.Elephant, PieceType.Pawn);

            JanggiAIController.ResetHistory();
            var sp = JanggiAIController.DecideSpawn(b, han, cho, diff);

            Assert.IsTrue(sp.shouldSpawn);
            Assert.AreEqual(PieceType.Chariot, han.Hand[sp.handIndex]);
            Assert.AreNotEqual(new BoardPosition(4, 9), sp.spawnPos, "전략 AI가 차를 왕 바로 뒤 (4,9)에 소환해서는 안 됩니다.");
        }

        [Test]
        public void S03_SpawnBias_NormalHorseAvoidsBoxedSquareBehindKing()
        {
            var b = new Board();
            b.SetupInitialPosition();
            var han = MakeState(PlayerSide.Han, 2, PieceType.Horse, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 2, PieceType.Pawn, PieceType.Horse, PieceType.Elephant, PieceType.Pawn);

            JanggiAIController.ResetHistory();
            var sp = JanggiAIController.DecideSpawn(b, han, cho, AIDifficulty.Normal);

            Assert.IsTrue(sp.shouldSpawn);
            Assert.AreEqual(PieceType.Horse, han.Hand[sp.handIndex]);
            Assert.AreNotEqual(new BoardPosition(4, 9), sp.spawnPos, "마를 왕 바로 뒤 (4,9)에 소환하면 움직일 수 없습니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void S04_SpawnBias_StrategicHorseAvoidsBoxedSquareBehindKing(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            var han = MakeState(PlayerSide.Han, 2, PieceType.Horse, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 2, PieceType.Pawn, PieceType.Horse, PieceType.Elephant, PieceType.Pawn);

            JanggiAIController.ResetHistory();
            var sp = JanggiAIController.DecideSpawn(b, han, cho, diff);

            Assert.IsTrue(sp.shouldSpawn);
            Assert.AreEqual(PieceType.Horse, han.Hand[sp.handIndex]);
            Assert.AreNotEqual(new BoardPosition(4, 9), sp.spawnPos, "전략 AI가 마를 기동성 0인 (4,9)에 소환해서는 안 됩니다.");
        }

        [TestCase(AIDifficulty.Normal)]
        [TestCase(AIDifficulty.Hard)]
        public void S05_SpawnBias_ElephantAvoidsOwnPalaceWhenFlanksOpen(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            var han = MakeState(PlayerSide.Han, 2, PieceType.Elephant, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 2, PieceType.Pawn, PieceType.Elephant, PieceType.Pawn, PieceType.Pawn);

            JanggiAIController.ResetHistory();
            var sp = JanggiAIController.DecideSpawn(b, han, cho, diff);

            if (sp.shouldSpawn && han.Hand[sp.handIndex] == PieceType.Elephant)
            {
                Assert.AreNotEqual(new BoardPosition(4, 9), sp.spawnPos, "상을 자기 왕 뒤 (4,9)에 소환해서는 안 됩니다.");
            }
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void S06_SpawnBias_ChariotAvoidsOwnPalaceEvenWhenChoHoardsChariot(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            var han = MakeState(PlayerSide.Han, 6, PieceType.Chariot, PieceType.Pawn, PieceType.Horse, PieceType.Elephant);
            // 초가 차를 들고 4코스트 비축 중 (다음 턴 6코스트 -> CanSummonChariotNext && IsHoardingForHeavy)
            var cho = MakeState(PlayerSide.Cho, 4, PieceType.Chariot, PieceType.Pawn, PieceType.Horse, PieceType.Elephant);

            JanggiAIController.ResetHistory();
            var sp = JanggiAIController.DecideSpawn(b, han, cho, diff);

            Assert.IsTrue(sp.shouldSpawn);
            Assert.AreEqual(PieceType.Chariot, han.Hand[sp.handIndex]);
            Assert.AreNotEqual(new BoardPosition(4, 9), sp.spawnPos, "상대가 차를 비축 중이어도 왕 뒤 (4,9)에 차를 가두면 안 됩니다.");
        }

        [Test]
        public void S07_Evaluator_ChariotOpenFileDoesNotScoreHigherBehindOwnKing()
        {
            var bBehindKing = new Board();
            bBehindKing.SetupInitialPosition();
            bBehindKing.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(4, 9)));

            var bOpenFlank = new Board();
            bOpenFlank.SetupInitialPosition();
            bOpenFlank.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 9)));

            int behindScore = BoardEvaluator.EvaluateFast(bBehindKing, PlayerSide.Han);
            int openScore = BoardEvaluator.EvaluateFast(bOpenFlank, PlayerSide.Han);

            Assert.Greater(openScore, behindScore, "개방된 열 (1,9)의 차가 왕 뒤에 막힌 (4,9) 차보다 높은 점수를 받아야 합니다.");
        }

        [Test]
        public void S08_Evaluator_OwnPalaceAttackerScoresLowerThanOpenCenterFile()
        {
            var bInPalace = new Board();
            bInPalace.SetupInitialPosition();
            bInPalace.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(4, 9)));

            var bDeveloped = new Board();
            bDeveloped.SetupInitialPosition();
            bDeveloped.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(4, 5)));

            int palaceScore = BoardEvaluator.EvaluateFast(bInPalace, PlayerSide.Han);
            int devScore = BoardEvaluator.EvaluateFast(bDeveloped, PlayerSide.Han);

            Assert.Greater(devScore, palaceScore + 20, "중앙으로 전개된 마가 자기 궁성 안에 갇힌 마보다 훨씬 높은 점수를 받아야 합니다.");
        }

        // ──────────────────────────────────────────────
        // 2. 소환 방어 / 소환 스나이핑 / 포진 선택 (S09 ~ S14)
        // ──────────────────────────────────────────────

        [TestCase(AIDifficulty.Normal)]
        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void S09_CheckDefenseSpawn_BlocksChariotCheckWithPawn(AIDifficulty diff)
        {
            var b = new Board();
            // 한 왕 (4,8)이 양옆이 막혀 피하기 어려운 상황에서 초 차 (4,3)이 직선 장군
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 8)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 8)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(5, 8)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(4, 3)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(1, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(7, 7)));

            var han = MakeState(PlayerSide.Han, 1, PieceType.Pawn, PieceType.Horse, PieceType.Elephant, PieceType.Chariot);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);

            JanggiAIController.ResetHistory();
            var sp = JanggiAIController.DecideSpawn(b, han, cho, diff);

            Assert.IsTrue(sp.shouldSpawn, "장군을 막기 위해 졸을 소환해야 합니다.");
            Assert.AreEqual(new BoardPosition(4, 6), sp.spawnPos, "4열 (4,6)에 졸을 소환해 초 차 장군을 차단해야 합니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void S10_CheckDefenseSpawn_BlocksCannonCheckByInsertingSecondBridge(AIDifficulty diff)
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 8)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 8)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(5, 8)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(4, 2)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 4))); // 다리 1개 -> 장군!
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(1, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(7, 7)));

            Assert.IsTrue(GameRuleValidator.IsInCheck(b, PlayerSide.Han));

            var han = MakeState(PlayerSide.Han, 1, PieceType.Pawn, PieceType.Horse, PieceType.Elephant, PieceType.Chariot);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);

            JanggiAIController.ResetHistory();
            var sp = JanggiAIController.DecideSpawn(b, han, cho, diff);

            Assert.IsTrue(sp.shouldSpawn, "포 장군을 해소하기 위해 (4,6)에 졸을 소환해 다리를 2개로 만들어야 합니다.");
            Assert.AreEqual(new BoardPosition(4, 6), sp.spawnPos);
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void S11_SpawnSnipe_ChariotCapturesUndefendedEnemyChariot(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 2열에 초 무방비 차 배치
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(2, 4)));

            var han = MakeState(PlayerSide.Han, 6, PieceType.Chariot, PieceType.Chariot, PieceType.Chariot, PieceType.Chariot);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);

            JanggiAIController.ResetHistory();
            var sp = JanggiAIController.DecideSpawn(b, han, cho, diff);

            Assert.IsTrue(sp.shouldSpawn);
            Assert.AreEqual(PieceType.Chariot, han.Hand[sp.handIndex]);
            Assert.AreEqual(new BoardPosition(2, 9), sp.spawnPos, "2열 (2,9)에 차를 소환해 초 차(2,4)를 즉시 스나이핑해야 합니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void S12_SpawnSnipe_HorseCapturesUndefendedEnemyPieceOnRow7(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            // (1,7)에 무방비 초 차 배치 -> (0,9) 또는 (2,9)에 마 소환 시 즉시 포획 가능
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(1, 7)));

            var han = MakeState(PlayerSide.Han, 2, PieceType.Horse, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);

            JanggiAIController.ResetHistory();
            var sp = JanggiAIController.DecideSpawn(b, han, cho, diff);

            Assert.IsTrue(sp.shouldSpawn);
            Assert.AreEqual(PieceType.Horse, han.Hand[sp.handIndex]);
            Assert.IsTrue(sp.spawnPos == new BoardPosition(0, 9) || sp.spawnPos == new BoardPosition(2, 9),
                $"초 차(1,7)를 즉시 포획할 수 있는 (0,9) 또는 (2,9)에 마를 소환해야 합니다. 실제: {sp.spawnPos}");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void S13_SpawnSnipe_CannonUsesExistingBridgeToCapture(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 7열: (7,5)에 다리, (7,2)에 무방비 초 차 -> (7,7)에 포 소환 시 즉시 포획 가능
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(7, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(7, 2)));

            var han = MakeState(PlayerSide.Han, 4, PieceType.Cannon, PieceType.Pawn, PieceType.Horse, PieceType.Elephant);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);

            JanggiAIController.ResetHistory();
            var sp = JanggiAIController.DecideSpawn(b, han, cho, diff);

            Assert.IsTrue(sp.shouldSpawn);
            Assert.AreEqual(PieceType.Cannon, han.Hand[sp.handIndex]);
            Assert.AreEqual(new BoardPosition(7, 7), sp.spawnPos, "(7,7)에 포를 소환해 (7,5) 다리를 넘어 초 차(7,2)를 즉시 포획해야 합니다.");
        }

        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void S14_SpawnSelection_PrefersFlankWithActiveEnemyAssault(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 초 기물들이 좌측(0~2열)으로 집중 돌격, 우측(6~8열)은 초 4선 수비 졸로 직통 침투 차단
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(1, 5)));
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Cho, new BoardPosition(2, 4)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(0, 5)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(6, 3)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(7, 3)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(8, 3)));

            var han = MakeState(PlayerSide.Han, 6, PieceType.Chariot, PieceType.Chariot, PieceType.Chariot, PieceType.Chariot);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);

            JanggiAIController.ResetHistory();
            var sp = JanggiAIController.DecideSpawn(b, han, cho, diff);

            Assert.IsTrue(sp.shouldSpawn);
            Assert.AreEqual(PieceType.Chariot, han.Hand[sp.handIndex]);
            Assert.LessOrEqual(sp.spawnPos.Col, 3, $"좌측 공세에 맞대응하는 좌측 열(0~3)에 소환해야 합니다. 실제: {sp.spawnPos}");
        }

        // ──────────────────────────────────────────────
        // 3. 자원 관리 / 리롤 / 난이도 차별화 (S15 ~ S20)
        // ──────────────────────────────────────────────

        [Test]
        public void S15_EasyDifficulty_NeverDiscardsCards()
        {
            var b = new Board();
            b.SetupInitialPosition();
            var han = MakeState(PlayerSide.Han, 10, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 2, PieceType.Chariot, PieceType.Cannon, PieceType.Horse, PieceType.Pawn);

            JanggiAIController.ResetHistory();
            var disc = JanggiAIController.DecideDiscard(b, han, cho, AIDifficulty.Easy, 0);

            Assert.IsFalse(disc.shouldDiscard, "입문(Easy) AI는 패 버리기를 사용하지 않아야 합니다.");
        }

        [Test]
        public void S16_EasyDifficulty_SpawnsWhenAffordable()
        {
            var b = new Board();
            b.SetupInitialPosition();
            var han = MakeState(PlayerSide.Han, 6, PieceType.Chariot, PieceType.Cannon, PieceType.Horse, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);

            JanggiAIController.ResetHistory();
            var sp = JanggiAIController.DecideSpawn(b, han, cho, AIDifficulty.Easy);

            Assert.IsTrue(sp.shouldSpawn);
            Assert.IsTrue(SpawnRuleValidator.CanSpawnAt(b, PlayerSide.Han, han.Hand[sp.handIndex], sp.spawnPos));
        }

        [Test]
        public void S17_NormalDifficulty_SavesCostForChariotWhenSafe()
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 한에 전투 기물 1기가 이미 있고 위협(urgency==0)이 없는 안전 상태
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(2, 6)));

            var han = MakeState(PlayerSide.Han, 4, PieceType.Chariot, PieceType.Horse, PieceType.Elephant, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);

            JanggiAIController.ResetHistory();
            var sp = JanggiAIController.DecideSpawn(b, han, cho, AIDifficulty.Normal);

            Assert.IsFalse(sp.shouldSpawn, "보통(Normal) AI는 안전할 때 차(6코) 소환을 위해 4코스트에서 저가 소환을 참고 비축해야 합니다.");
        }

        [TestCase(AIDifficulty.Easy)]
        [TestCase(AIDifficulty.Normal)]
        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void S18_StrategicAI_DoesNotDiscardWhenCostIsZero(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            var han = MakeState(PlayerSide.Han, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var cho = MakeState(PlayerSide.Cho, 2, PieceType.Chariot, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);

            JanggiAIController.ResetHistory();
            var disc = JanggiAIController.DecideDiscard(b, han, cho, diff, 0);

            Assert.IsFalse(disc.shouldDiscard);
        }

        [TestCase(AIDifficulty.Easy)]
        [TestCase(AIDifficulty.Normal)]
        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void S19_StrategicAI_RespectsAlreadySummonedThisTurnFlag(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            var han = MakeState(PlayerSide.Han, 10, PieceType.Chariot, PieceType.Cannon, PieceType.Horse, PieceType.Pawn);
            han.HasSummonedThisTurn = true;
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);

            JanggiAIController.ResetHistory();
            var sp = JanggiAIController.DecideSpawn(b, han, cho, diff);

            Assert.IsFalse(sp.shouldSpawn, "이번 턴 이미 소환했다면 다시 소환해서는 안 됩니다.");
        }

        [TestCase(AIDifficulty.Normal)]
        [TestCase(AIDifficulty.Hard)]
        [TestCase(AIDifficulty.Hell)]
        public void S20_StrategicAI_DoesNotExceedMaxFieldCost20OnSpawn(AIDifficulty diff)
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 한 필드 코스트 16 (차 2 + 포 1 = 16)
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(0, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(8, 5)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(1, 7)));

            var han = MakeState(PlayerSide.Han, 10, PieceType.Chariot, PieceType.Chariot, PieceType.Chariot, PieceType.Chariot);
            var cho = MakeState(PlayerSide.Cho, 0, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);

            JanggiAIController.ResetHistory();
            var sp = JanggiAIController.DecideSpawn(b, han, cho, diff);

            Assert.IsFalse(sp.shouldSpawn, "필드 코스트 16에서 6코스트 차를 소환하면 상한 20을 초과하므로 소환 불가여야 합니다.");
        }
    }
}
