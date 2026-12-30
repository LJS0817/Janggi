using NUnit.Framework;
using Janggi.Core;
using Janggi.Core.Movement;
using Janggi.AI;

namespace Janggi.Tests.EditMode
{
    /// <summary>
    /// 고난도 복합 전술(희생 유인, 발견 공격/장군, 포-포 불가, 이중 공격, 3중 포크,
    /// 과부하, 사잇수, 갇힌 기물 포획, 절대 핀 2턴 포획, 연쇄 교환) 25개 (M51 ~ M75).
    /// </summary>
    [TestFixture]
    public class JanggiAIComplexTacticsTests
    {
        private static PlayerState EmptyHand(PlayerSide side, int cost = 0) =>
            MultiTurnTestHarness.MakeState(side, cost, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);

        private static PlayerState Hand(PlayerSide side, int cost, params PieceType[] cards) =>
            MultiTurnTestHarness.MakeState(side, cost, cards);

        [Test]
        public void M51_DeflectionSacrificeLeadsToMateIn2Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Cho, new BoardPosition(5, 0)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(2, 1))); // 1행 수비 차
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 1)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 0)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(8, 2)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hell, 3);
            Assert.IsTrue(res.HanCheckmatedCho, "수비 차를 제거/유인해 3턴 내 외통을 완성해야 합니다.");
        }

        [Test]
        public void M52_HorseSacrificeClearsChariotMateIn2Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Cho, new BoardPosition(3, 1)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(5, 9)));
            // 한 마가 (5,2)에서 방해 중 -> 비켜주거나 장군 보조로 2턴 내 차 외통
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(5, 2)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(5, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 1)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3);
            Assert.IsTrue(res.HanCheckmatedCho, "마 길 비키기/협공으로 3턴 내 차 외통을 완성해야 합니다.");
        }

        [Test]
        public void M53_DiscoveredCheckWinsUndefendedEnemyCannonIn2Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(5, 9)));
            // 한 마(4,5) -> (6,4) 이동 시 (4,7) 차가 초 왕(4,0) 발견장군 + 초 차(7,2) 양걸이!
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(7, 2)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(4, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(4, 7)));

            int initCho = MultiTurnTestHarness.GetMaterialScore(b, PlayerSide.Cho);
            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 2);
            int finalCho = MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Cho);

            Assert.Less(finalCho, initCho, "발견장군 전술로 2턴 내 초 고가치 기물을 따내야 합니다.");
        }

        [Test]
        public void M54_DiscoveredAttackByMovingBlockerForChariotStrike()
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 한 마(2,5) -> (3,3) 이동 시 초 왕(4,1) 장군 + 2열 개방으로 (2,7) 한 차가 초 차(2,0) 포획!
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(2, 0)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(2, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(2, 7)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 2);
            Assert.Greater(MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Han),
                MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Cho));
        }

        [Test]
        public void M55_CannonImmunitySafeCaptureUnderEnemyCannonLine()
        {
            var b = new Board();
            b.SetupInitialPosition();
            // (1,2)에 무방비 초 마, (1,0)에 초 포, (1,1)에 초 상(포다리, (1,2) 공격 불가).
            // 한 포(1,7)가 (1,5) 다리를 넘어 (1,2) 초 마를 잡아도 초 포(1,0)는 포-포 불가라 되잡지 못함!
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(1, 0)));
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Cho, new BoardPosition(1, 1)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(1, 2)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(1, 5)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(1, 7)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 1);
            Assert.AreEqual(new BoardPosition(1, 2), res.HanMoves[0].to, "포-포 불가 규칙상 안전하므로 (1,2) 초 마를 즉시 포획해야 합니다.");
        }

        [Test]
        public void M56_DoubleAttackWithCannonOnChariotAndHorse()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(1, 2)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(7, 5)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(1, 4)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(4, 5)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(1, 7)));

            int initCho = MultiTurnTestHarness.GetMaterialScore(b, PlayerSide.Cho);
            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 2);
            Assert.Less(MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Cho), initCho - 40,
                "포로 적 차/마 중 고가치 기물을 2턴 내 반드시 포획해야 합니다.");
        }

        [Test]
        public void M57_HorseRoyalTripleForkWinsMaterialIn2Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(2, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            // 한 마(2,4) -> (3,2) 이동 시 초 왕(4,0) 장군 + 초 차(2,0) 양걸이 (초 왕은 (3,1)로 대각선 불가!)
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(2, 4)));

            int initCho = MultiTurnTestHarness.GetMaterialScore(b, PlayerSide.Cho);
            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 2);
            Assert.Less(MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Cho), initCho - 100,
                "마 왕+차 양걸이 포크로 2턴 내 초 차를 따내야 합니다.");
        }

        [Test]
        public void M58_ElephantCapturesUndefendedChariotAcrossMidboard()
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 한 상(6,6) -> (6,5)->(5,4)->(4,3) 무방비 초 차(4,3) 포획
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Han, new BoardPosition(6, 6)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(4, 3)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 1);
            Assert.AreEqual(new BoardPosition(4, 3), res.HanMoves[0].to, "상으로 무방비 초 차(4,3)를 즉시 포획해야 합니다.");
        }

        [Test]
        public void M59_CaptureEnemyCannonBridgeAndThreatenNextPiece()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(1, 2)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(1, 5))); // 포다리 겸 무방비 마
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(6, 5)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 1);
            Assert.AreEqual(new BoardPosition(1, 5), res.HanMoves[0].to, "초 포의 포다리 겸 무방비 마(1,5)를 차로 즉시 제거해야 합니다.");
        }

        [Test]
        public void M60_ExploitOverloadedDefenderIn2Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 초 차(5,2)가 초 포(1,2)와 초 마(5,5)를 동시에 지키는 과부하 상태
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(5, 2)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(1, 2)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(5, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 5)));

            int initDiff = MultiTurnTestHarness.GetMaterialScore(b, PlayerSide.Han) - MultiTurnTestHarness.GetMaterialScore(b, PlayerSide.Cho);
            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 2);
            int finalDiff = MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Han) - MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Cho);

            Assert.Greater(finalDiff, initDiff + 40, "과부하 수비자를 공략해 2턴 내 기물 순이득을 얻어야 합니다.");
        }

        [Test]
        public void M61_ZwischenzugCheckWinsExtraMaterialIn2Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 1)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(7, 1)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(1, 5)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 3)));

            int initCho = MultiTurnTestHarness.GetMaterialScore(b, PlayerSide.Cho);
            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 2);
            Assert.Less(MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Cho), initCho - 45,
                "장군 사잇수(꿰뚫기) 또는 즉시 포획으로 2턴 내 확실한 기물 이득을 취해야 합니다.");
        }

        [Test]
        public void M62_CaptureTrappedEnemyChariotIn2Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 초 차(0,8)가 구석에 갇힘
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(0, 8)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(0, 7)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(1, 8)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(2, 6)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(2, 9)));

            int initCho = MultiTurnTestHarness.GetMaterialScore(b, PlayerSide.Cho);
            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 2);
            Assert.Less(MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Cho), initCho - 100,
                "구석에 갇힌 초 차를 2턴 내 포획해야 합니다.");
        }

        [Test]
        public void M63_TrapAndCaptureEnemyHorseIn2Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 초 마(0,7)가 멱이 막혀 탈출 불가
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(0, 7)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(1, 7)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(0, 6)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(2, 8)));

            int initCho = MultiTurnTestHarness.GetMaterialScore(b, PlayerSide.Cho);
            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 2);
            Assert.Less(MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Cho), initCho - 40,
                "멱이 막혀 갇힌 초 마를 2턴 내 포획해야 합니다.");
        }

        [Test]
        public void M64_RefuseChariotForAdvisorBadTradeAndKeepAdvantage()
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 초 사(3,0)는 초 왕(4,1)이 보호 중 -> 한 차(3,4)로 사(28)를 잡으면 차(165) 손실!
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(3, 4)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 1);
            Assert.AreNotEqual(new BoardPosition(3, 0), res.HanMoves[0].to, "왕이 지키는 사(28)와 차(165)를 맞바꿔서는 안 됩니다.");
        }

        [Test]
        public void M65_SelfCreateBridgeByMovingPawnForCannonKillIn2Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 한 포(2,7) 앞 2열이 비어 있고 (2,2) 초 차가 사방(1,2 / 3,2 / 2,1 / 2,3)에 갇힘.
            // 한 병(3,5)을 (2,5)로 옮기면 다음 턴 포격으로 초 차 포획!
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(2, 7)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(3, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(2, 2)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(1, 2)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(3, 2)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(2, 1)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(2, 3)));

            int initCho = MultiTurnTestHarness.GetMaterialScore(b, PlayerSide.Cho);
            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3);
            Assert.Less(MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Cho), initCho - 100,
                "아군 병을 포다리로 이동시켜 갇힌 초 차를 3턴 내 포로 잡아야 합니다.");
        }

        [Test]
        public void M66_PreemptivelyEliminateInfiltratingChoPawn()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(4, 7))); // 궁성 바로 앞 침투 졸
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 7)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 1);
            Assert.AreEqual(new BoardPosition(4, 7), res.HanMoves[0].to, "궁성 직전까지 침투한 무방비 초 졸(4,7)을 즉시 제거해야 합니다.");
        }

        [Test]
        public void M67_ConnectedChariotsWinDefendedEnemyChariotIn2Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 한 차 2기가 2열 종대 연결 -> (2,3) 초 차(초 졸이 방어)를 잡아도 되잡고 차+졸 이득
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(2, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(2, 7)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(2, 3)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(1, 3)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 2);
            Assert.Greater(MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Han),
                MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Cho) + 120);
        }

        [Test]
        public void M68_AbsolutePinEnemyChariotToKingAndWinIn2Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Cho, new BoardPosition(3, 0)));
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Cho, new BoardPosition(5, 0)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(4, 3))); // 4열 영구 절대 핀 대상
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(5, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 6)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 5)));

            int initCho = MultiTurnTestHarness.GetMaterialScore(b, PlayerSide.Cho);
            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 2);
            Assert.Less(MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Cho), initCho - 40,
                "4열 절대 핀을 걸어 2턴 내 초 마를 따내야 합니다.");
        }

        [Test]
        public void M69_AbsolutePinEnemyCannonToKingAndWinIn2Turns()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 1)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(4, 3))); // 움직일 수 없는 포
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(5, 9)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 5)));

            int initCho = MultiTurnTestHarness.GetMaterialScore(b, PlayerSide.Cho);
            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 2);
            Assert.Less(MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Cho), initCho - 60,
                "고립된 초 포를 2턴 내 포획해야 합니다.");
        }

        [Test]
        public void M70_ClearEnemyBlockerOnBackRankThenSummonChariotIn2Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(1, 9))); // 한 1선 점거
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 6)));

            var han = Hand(PlayerSide.Han, 4, PieceType.Chariot, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = MultiTurnTestHarness.RunTurns(b, han, EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 2, gainTurnCost: true);
            Assert.IsFalse(res.ChoCheckmatedHan);
            Assert.GreaterOrEqual(res.TotalHanSpawns, 1, "2턴차 6코스트 도달 시 차를 소환해 전력을 증강해야 합니다.");
        }

        [Test]
        public void M71_ClearEnemyOccupierOnOwnCannonSpotThenSummonCannonIn2Turns()
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 한 포진지 2곳 모두 초 기물이 점거 중 -> 한 차로 (1,7) 초 졸 제거 후 다음 턴 포 소환!
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(1, 7)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(7, 7)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(1, 5)));

            var han = Hand(PlayerSide.Han, 4, PieceType.Cannon, PieceType.Cannon, PieceType.Cannon, PieceType.Cannon);
            var res = MultiTurnTestHarness.RunTurns(b, han, EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 3, gainTurnCost: true);
            Assert.GreaterOrEqual(res.TotalHanSpawns, 1, "아군 포진지를 점거한 적 졸 제거 후 3턴 내 포를 소환해야 합니다.");
        }

        [Test]
        public void M72_SafeSpawnBlockingOnChoBackRankWithoutLosingPiece()
        {
            var b = new Board();
            b.SetupInitialPosition();
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(2, 5)));
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(6, 6)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Cho, new BoardPosition(6, 4)));

            var cho = Hand(PlayerSide.Cho, 4, PieceType.Chariot, PieceType.Pawn, PieceType.Pawn, PieceType.Pawn);
            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), cho, AIDifficulty.Hard, 2, choCanSummon: true, gainTurnCost: true);
            Assert.IsFalse(res.ChoCheckmatedHan);
            Assert.GreaterOrEqual(MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Han), 150);
        }

        [Test]
        public void M73_BlockSimultaneousHorseAndElephantLegsIn1Turn()
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 초 마(2,6) + 초 상(0,5) 위협 앞에서 한 차(2,8) 보호 및 반격
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Cho, new BoardPosition(2, 6)));
            b.PlacePiece(new Piece(PieceType.Elephant, PlayerSide.Cho, new BoardPosition(0, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(5, 6)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 1);
            Assert.AreEqual(new BoardPosition(2, 6), res.HanMoves[0].to, "위협 중인 무방비 초 마(2,6)를 차로 즉시 제거해야 합니다.");
        }

        [Test]
        public void M74_ChooseMateThreateningChariotOverPassiveChariot()
        {
            var b = new Board();
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Cho, new BoardPosition(4, 0)));
            b.PlacePiece(new Piece(PieceType.King, PlayerSide.Han, new BoardPosition(4, 9)));
            b.PlacePiece(new Piece(PieceType.Advisor, PlayerSide.Han, new BoardPosition(3, 9)));
            // 초 차(1,8) + 초 차(7,6)가 외통 위협, 동시에 초 차(7,2)는 수동적. 한 차(7,8)는 (1,8)을 잡아야 외통 방지!
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(1, 8)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(6, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(7, 2)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Han, new BoardPosition(7, 8)));

            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 2);
            Assert.IsFalse(res.ChoCheckmatedHan, "외통 위협 중인 초 차(1,8)를 우선 제거해 생존해야 합니다.");
        }

        [Test]
        public void M75_TwoStepCaptureChainWinsNetMaterial()
        {
            var b = new Board();
            b.SetupInitialPosition();
            // 한 마(3,7)가 초 포(2,5)를 잡고, 초 차(2,1)가 되잡으면, 한 포(2,8)가 (2,7) 졸 넘어 (2,5) 초 차를 되잡는 2연쇄 교환!
            b.PlacePiece(new Piece(PieceType.Horse, PlayerSide.Han, new BoardPosition(3, 7)));
            b.PlacePiece(new Piece(PieceType.Pawn, PlayerSide.Han, new BoardPosition(2, 7)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Han, new BoardPosition(2, 8)));
            b.PlacePiece(new Piece(PieceType.Cannon, PlayerSide.Cho, new BoardPosition(2, 5)));
            b.PlacePiece(new Piece(PieceType.Chariot, PlayerSide.Cho, new BoardPosition(2, 1)));

            int initDiff = MultiTurnTestHarness.GetMaterialScore(b, PlayerSide.Han) - MultiTurnTestHarness.GetMaterialScore(b, PlayerSide.Cho);
            var res = MultiTurnTestHarness.RunTurns(b, EmptyHand(PlayerSide.Han), EmptyHand(PlayerSide.Cho), AIDifficulty.Hard, 2);
            int finalDiff = MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Han) - MultiTurnTestHarness.GetMaterialScore(res.FinalBoard, PlayerSide.Cho);

            Assert.Greater(finalDiff, initDiff + 50, "연쇄 교환(마→포, 초차 되잡기→한포로 초차 포획)으로 순이득을 얻어야 합니다.");
        }
    }
}
