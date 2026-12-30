using System;
using System.Collections.Generic;
using System.Diagnostics;
using Janggi.Core;
using Janggi.Core.Movement;

namespace Janggi.AI
{
    /// <summary>
    /// 장기 덱빌딩 디펜스 PvE AI 컨트롤러 (고도화 버전).
    /// 난이도별 3단계 의사결정 파이프라인을 제공합니다:
    ///   0단계: DecideDiscard — 빌드업을 위한 패 버리기(차/포 리롤, 코스트 유보, 위기 대응)
    ///   1단계: DecideSpawn   — 인내심·전력 상한(20) 관리·졸 남용 억제·소환+즉시이동 결합 시뮬레이션
    ///   2단계: DecideMove    — 시간 예산 기반 Iterative Deepening Alpha-Beta + Quiescence(포획 연장) 탐색
    /// </summary>
    public static class JanggiAIController
    {
        private static readonly Random _random = new Random();

        // 무의미한 왕/사 왕복 방지용 직전 수 기록
        private static BoardPosition? _lastHanMoveFrom;
        private static BoardPosition? _lastHanMoveTo;

        // 플레이어(초)의 공개 행동 추적 (코스트 비축·리롤·공세 방향 감지용)
        private static int _prevChoCost = -1;
        private static int _prevChoFieldCost = -1;
        private static int _choHoardTurns = 0;
        private static int _choDiscardsLastTurn = 0;
        private static int _choPendingDiscards = 0;

        // 탐색 중 시간 예산 관리
        private static Stopwatch _searchTimer;
        private static long _searchBudgetMs;
        private static bool _searchTimedOut;

        /// <summary>
        /// 플레이어(초)가 패 버리기를 수행했을 때 GameManager에서 호출하여
        /// AI가 플레이어의 리롤/빌드업 의도를 인지할 수 있게 합니다 (공개 정보).
        /// </summary>
        public static void NotifyPlayerDiscard()
        {
            _choPendingDiscards++;
        }

        /// <summary>
        /// AI 턴 시작 시 플레이어의 직전 턴 공개 상태(코스트 비축 여부·필드 변화·리롤 횟수)를 1회 갱신합니다.
        /// </summary>
        private static void ObservePlayerTurn(Board board, PlayerState playerState)
        {
            if (board == null || playerState == null) return;

            int currCost = playerState.CurrentCost;
            int currField = board.GetTotalPieceCost(PlayerSide.Cho);

            if (_prevChoCost >= 0)
            {
                bool didNotSummon = currField <= _prevChoFieldCost;
                bool savedCost = currCost >= _prevChoCost + 1;
                if (didNotSummon && savedCost && currCost >= 2)
                    _choHoardTurns = Math.Min(6, _choHoardTurns + 1);
                else
                    _choHoardTurns = 0;
            }

            _choDiscardsLastTurn = _choPendingDiscards;
            _choPendingDiscards = 0;
            _prevChoCost = currCost;
            _prevChoFieldCost = currField;
        }

        /// <summary>
        /// 공개된 플레이어(초)의 손패·코스트·필드 전력·최근 행동(비축/리롤/공세 측면)을 종합한 의도 프로필.
        /// 너무 과도하게 반응해 AI가 위축되지 않도록 난이도별 상한(Clamp) 내에서만 의사결정에 반영합니다.
        /// </summary>
        private readonly struct OpponentHandProfile
        {
            public readonly bool IsValid;
            public readonly int NextTurnCost;
            public readonly bool HasChariot;
            public readonly bool HasCannon;
            public readonly bool CanSummonChariotNext;
            public readonly bool ChariotInTwoTurns;
            public readonly bool CanSummonCannonNext;
            public readonly bool CannonInTwoTurns;
            public readonly bool CanSummonHorseNext;
            public readonly bool CanSummonElephantNext;
            public readonly bool CanSummonPawnNext;
            public readonly bool HasOnlyWeakHand;

            // 플레이어 의도(빌드업 / 공세) 분석 결과
            public readonly bool IsHoardingForHeavy;   // 코스트 비축 중(차/포 폭탄 준비)
            public readonly bool IsRerollingWeak;      // 리롤 중이거나 저코스트 약한 패 상태
            public readonly bool IsFlankAssault;       // 특정 측면/중앙에 공격 기물 집중 돌격
            public readonly int ThreatFlankCol;        // 위협 집중 열 (0..8, 없으면 -1)

            public OpponentHandProfile(Board board, PlayerState playerState)
            {
                if (board == null || playerState == null || playerState.Hand == null || playerState.Hand.Count == 0)
                {
                    IsValid = false;
                    NextTurnCost = 0;
                    HasChariot = false;
                    HasCannon = false;
                    CanSummonChariotNext = false;
                    ChariotInTwoTurns = false;
                    CanSummonCannonNext = false;
                    CannonInTwoTurns = false;
                    CanSummonHorseNext = false;
                    CanSummonElephantNext = false;
                    CanSummonPawnNext = false;
                    HasOnlyWeakHand = false;
                    IsHoardingForHeavy = false;
                    IsRerollingWeak = false;
                    IsFlankAssault = false;
                    ThreatFlankCol = -1;
                    return;
                }

                IsValid = true;
                NextTurnCost = Math.Min(PlayerState.MaxCost, playerState.CurrentCost + PlayerState.TurnCostGain);
                int choFieldCost = board.GetTotalPieceCost(PlayerSide.Cho);

                HasChariot = CountInHand(playerState.Hand, PieceType.Chariot) > 0;
                HasCannon = CountInHand(playerState.Hand, PieceType.Cannon) > 0;
                bool hasHorse = CountInHand(playerState.Hand, PieceType.Horse) > 0;
                bool hasElephant = CountInHand(playerState.Hand, PieceType.Elephant) > 0;
                bool hasPawn = CountInHand(playerState.Hand, PieceType.Pawn) > 0;
                HasOnlyWeakHand = !HasChariot && !HasCannon;

                bool canFitChariot = choFieldCost + PieceType.Chariot.GetCost() <= PlayerState.MaxFieldCost;
                bool canFitCannon = choFieldCost + PieceType.Cannon.GetCost() <= PlayerState.MaxFieldCost;
                bool canFitHorse = choFieldCost + PieceType.Horse.GetCost() <= PlayerState.MaxFieldCost;
                bool canFitElephant = choFieldCost + PieceType.Elephant.GetCost() <= PlayerState.MaxFieldCost;
                bool canFitPawn = choFieldCost + PieceType.Pawn.GetCost() <= PlayerState.MaxFieldCost;

                CanSummonChariotNext = HasChariot && canFitChariot && NextTurnCost >= PieceType.Chariot.GetCost();
                ChariotInTwoTurns = HasChariot && canFitChariot && NextTurnCost >= PieceType.Chariot.GetCost() - PlayerState.TurnCostGain;
                bool hasOpenChoCannonSpot = board.IsEmpty(new BoardPosition(1, 2)) || board.IsEmpty(new BoardPosition(7, 2));
                CanSummonCannonNext = HasCannon && canFitCannon && NextTurnCost >= PieceType.Cannon.GetCost() && hasOpenChoCannonSpot;
                CannonInTwoTurns = HasCannon && canFitCannon && NextTurnCost >= PieceType.Cannon.GetCost() - PlayerState.TurnCostGain && hasOpenChoCannonSpot;
                CanSummonHorseNext = hasHorse && canFitHorse && NextTurnCost >= PieceType.Horse.GetCost();
                CanSummonElephantNext = hasElephant && canFitElephant && NextTurnCost >= PieceType.Elephant.GetCost();
                CanSummonPawnNext = hasPawn && canFitPawn && NextTurnCost >= PieceType.Pawn.GetCost();

                // 의도 1: 차/포 폭탄 빌드업(코스트 비축) 감지
                IsHoardingForHeavy =
                    CanSummonChariotNext ||
                    (ChariotInTwoTurns && (_choHoardTurns >= 1 || playerState.CurrentCost >= 3)) ||
                    (playerState.CurrentCost >= 5 && choFieldCost <= 6 && (HasChariot || HasCannon));

                // 의도 2: 리롤 중이거나 저코스트 약한 패 (빌드업 템포 공백)
                IsRerollingWeak = HasOnlyWeakHand && (_choDiscardsLastTurn > 0 || playerState.CurrentCost <= 2);

                // 의도 3: 전방 공세 측면 분석 (초 기물이 Row 4 이상 전진해 몰리는 열 파악)
                int leftWeight = 0, centerWeight = 0, rightWeight = 0;
                int colWeightedSum = 0, totalWeight = 0;
                var choPieces = board.GetPiecesBySide(PlayerSide.Cho);
                for (int i = 0; i < choPieces.Count; i++)
                {
                    var p = choPieces[i];
                    if (p.Type == PieceType.King || p.Type == PieceType.Advisor) continue;
                    if (p.Position.Row < 4) continue;

                    int w = p.Type switch
                    {
                        PieceType.Chariot  => 4,
                        PieceType.Cannon   => 3,
                        PieceType.Horse    => 2,
                        PieceType.Elephant => 2,
                        PieceType.Pawn     => 1,
                        _ => 1
                    };
                    if (p.Position.Row >= 6) w += 1;

                    if (p.Position.Col <= 2) leftWeight += w;
                    else if (p.Position.Col >= 6) rightWeight += w;
                    else centerWeight += w;

                    colWeightedSum += p.Position.Col * w;
                    totalWeight += w;
                }

                IsFlankAssault = totalWeight >= 4 || leftWeight >= 4 || centerWeight >= 4 || rightWeight >= 4;
                ThreatFlankCol = totalWeight > 0 ? (int)Math.Round((double)colWeightedSum / totalWeight) : -1;
            }
        }

        private static float GetHandAwarenessWeight(AIDifficulty difficulty)
        {
            return difficulty switch
            {
                AIDifficulty.Easy   => 0.0f,
                AIDifficulty.Normal => 0.35f,
                AIDifficulty.Hard   => 0.80f,
                AIDifficulty.Hell   => 1.00f,
                _ => 0.0f
            };
        }

        public static void ResetHistory()
        {
            _lastHanMoveFrom = null;
            _lastHanMoveTo = null;
            _prevChoCost = -1;
            _prevChoFieldCost = -1;
            _choHoardTurns = 0;
            _choDiscardsLastTurn = 0;
            _choPendingDiscards = 0;
        }

        // ──────────────────────────────────────────────
        // 0. 빌드업 패 버리기 판단 (DecideDiscard)
        // ──────────────────────────────────────────────

        /// <summary>
        /// AI가 1 코스트를 지불해 패를 버리고 새 기물을 뽑을지 결정합니다.
        /// 난이도에 따라 패 버리기 횟수·인내심·차(車) 빌드업 집중도가 뚜렷하게 달라집니다.
        /// </summary>
        public static (bool shouldDiscard, int handIndex) DecideDiscard(
            Board board,
            PlayerState aiState,
            PlayerState playerState,
            AIDifficulty difficulty,
            int discardsThisTurn)
        {
            if (board == null || aiState == null || aiState.Hand.Count == 0)
                return (false, -1);

            // AI 턴 시작 시(첫 호출) 플레이어의 직전 턴 공개 행동(비축/리롤) 관측
            if (discardsThisTurn == 0)
                ObservePlayerTurn(board, playerState);

            if (aiState.CurrentCost < PlayerState.DiscardCost)
                return (false, -1);

            // [하] 입문: 패 버리기 미사용
            if (difficulty == AIDifficulty.Easy)
                return (false, -1);

            int maxDiscards = difficulty switch
            {
                AIDifficulty.Normal => 1,
                AIDifficulty.Hard   => 2,
                AIDifficulty.Hell   => 3,
                _ => 0
            };

            if (discardsThisTurn >= maxDiscards)
                return (false, -1);

            bool isHanInCheck = GameRuleValidator.IsInCheck(board, PlayerSide.Han);
            int urgency = EvaluateDefensiveUrgency(board, playerState);
            var oppProfile = new OpponentHandProfile(board, playerState);
            int hanFieldCost = board.GetTotalPieceCost(PlayerSide.Han);
            int hanChariots = CountPieceType(board, PlayerSide.Han, PieceType.Chariot);
            int hanCannons = CountPieceType(board, PlayerSide.Han, PieceType.Cannon);
            int hanHeavyOnBoard = hanChariots + hanCannons;

            int chariotInHand = CountInHand(aiState.Hand, PieceType.Chariot);
            int cannonInHand = CountInHand(aiState.Hand, PieceType.Cannon);
            int horseInHand = CountInHand(aiState.Hand, PieceType.Horse);
            int pawnInHand = CountInHand(aiState.Hand, PieceType.Pawn);
            int elephantInHand = CountInHand(aiState.Hand, PieceType.Elephant);

            bool canFitChariot = hanFieldCost + PieceType.Chariot.GetCost() <= PlayerState.MaxFieldCost;
            bool canFitCannon = hanFieldCost + PieceType.Cannon.GetCost() <= PlayerState.MaxFieldCost;

            // [중] 보통: 안전하고 코스트가 충분(5+)하며 중기물이 없을 때만 졸/상 1회 정리
            if (difficulty == AIDifficulty.Normal)
            {
                if (isHanInCheck || urgency >= 2)
                    return (false, -1);

                // 이미 보드나 손패에 차/포가 있으면 코스트가 넘칠 때(9+)만 졸/상 1장 정리 (난이도별 리롤 빈도 질서 유지)
                if (chariotInHand > 0 || cannonInHand > 0 || hanHeavyOnBoard >= 1)
                {
                    if (aiState.CurrentCost >= 9 && (pawnInHand > 0 || elephantInHand > 0))
                    {
                        int idx = PickWorstDiscardCandidate(aiState.Hand, keepCannon: true, keepSingleHorse: true);
                        if (idx >= 0) return (true, idx);
                    }
                    return (false, -1);
                }

                if (aiState.CurrentCost >= 5 && (pawnInHand + elephantInHand) >= 2)
                {
                    // 플레이어가 당장 차를 소환할 수 있고 아군 중기물이 없으면 5코스트에서 무리한 1회 리롤 자제
                    if (oppProfile.CanSummonChariotNext && hanHeavyOnBoard == 0 && aiState.CurrentCost < 7)
                        return (false, -1);

                    int idx = PickWorstDiscardCandidate(aiState.Hand, keepCannon: true, keepSingleHorse: true);
                    if (idx >= 0) return (true, idx);
                }

                return (false, -1);
            }

            // [상] 숙련: 차(6) 또는 포(4) 핵심 빌드업 확보용 절제된 패 순환 (이미 중기물 전개 후 과잉 리롤 억제)
            if (difficulty == AIDifficulty.Hard)
            {
                // 장군 또는 극심한 위기: 수비 가능한 기물이 이미 있으면 패 버리기 중단
                if (isHanInCheck || urgency >= 2)
                {
                    bool hasAffordableDefender = HasAnyAffordableCard(board, aiState);
                    if (hasAffordableDefender || aiState.CurrentCost < 3)
                        return (false, -1);

                    int emIdx = PickWorstDiscardCandidate(aiState.Hand, keepCannon: true, keepSingleHorse: true);
                    return emIdx >= 0 ? (true, emIdx) : (false, -1);
                }

                // 차를 이미 확보했고 필드에 들어갈 자리가 있다면 -> 6코스트까지 비축
                if (chariotInHand > 0 && canFitChariot)
                {
                    if (aiState.CurrentCost >= 8 && (pawnInHand > 0 || elephantInHand > 0))
                    {
                        int idx = PickWorstDiscardCandidate(aiState.Hand, keepCannon: true, keepSingleHorse: true);
                        if (idx >= 0) return (true, idx);
                    }
                    return (false, -1);
                }

                // 이미 보드에 중기물(차/포)이 올라와 있으면 턴당 1회·잉여 코스트(6+)일 때만 보조 리롤
                if (hanHeavyOnBoard >= 1)
                {
                    if (discardsThisTurn == 0 && aiState.CurrentCost >= 6 && canFitChariot && (pawnInHand > 0 || elephantInHand > 0))
                    {
                        int idx = PickWorstDiscardCandidate(aiState.Hand, keepCannon: true, keepSingleHorse: true);
                        if (idx >= 0) return (true, idx);
                    }
                    return (false, -1);
                }

                // 아직 보드에 중기물이 없고 손패에 포가 있으면 4코스트 모아 포부터 빠르게 전개
                if (cannonInHand > 0 && canFitCannon && aiState.CurrentCost >= 3 && aiState.CurrentCost < 5)
                    return (false, -1);

                // 차/포 탐색 리롤 (절제된 유보 코스트)
                if (canFitChariot)
                {
                    int hanCombatPieces = CountCombatPieces(board, PlayerSide.Han);
                    int reserveCost = urgency == 0 ? 1 : 3;

                    // 초반 전투 기물이 0기이고 마/상이 손패에 있으면 첫 턴 선발 배치용 2코스트 유보 (왕/사 셔플 방지)
                    if (hanCombatPieces == 0 && (horseInHand > 0 || elephantInHand > 0))
                        reserveCost = Math.Max(reserveCost, 2);

                    // 공개된 플레이어 패 및 의도 반영 (절제된 범위: ±1 코스트 조절)
                    if (oppProfile.IsRerollingWeak && urgency == 0)
                        reserveCost = 0;
                    else if (oppProfile.HasOnlyWeakHand && urgency == 0)
                        reserveCost = 0;
                    else if ((oppProfile.CanSummonChariotNext || oppProfile.IsHoardingForHeavy || oppProfile.IsFlankAssault) && hanChariots == 0)
                        reserveCost = Math.Min(4, reserveCost + 1);

                    if (aiState.CurrentCost > reserveCost || aiState.CurrentCost >= 8)
                    {
                        int idx = PickWorstDiscardCandidate(aiState.Hand, keepCannon: true, keepSingleHorse: true);
                        if (idx >= 0) return (true, idx);
                    }
                    return (false, -1);
                }

                if (canFitCannon && cannonInHand == 0 && aiState.CurrentCost >= 5)
                {
                    int idx = PickWorstDiscardCandidate(aiState.Hand, keepCannon: true, keepSingleHorse: true);
                    if (idx >= 0) return (true, idx);
                }

                return (false, -1);
            }

            // [극악] 신: 전략적 차/포 빌드업 리롤 — 과잉 리롤 중독 및 포 폐기 방지,
            //            이미 중기물(차/포) 확보 시 코스트를 전개·압박으로 전환
            if (difficulty == AIDifficulty.Hell)
            {
                // 장군/임박한 궁성 위협: 당장 막을 기물이 있으면 절대 코스트 낭비 금지
                if (isHanInCheck || urgency >= 2)
                {
                    bool hasAffordableUseful = false;
                    for (int i = 0; i < aiState.Hand.Count; i++)
                    {
                        if (aiState.CanSummon(board, aiState.Hand[i]))
                        {
                            hasAffordableUseful = true;
                            break;
                        }
                    }

                    if (!hasAffordableUseful && aiState.CurrentCost >= 3 && discardsThisTurn < 2)
                    {
                        int idx = PickWorstDiscardCandidate(aiState.Hand, keepCannon: true, keepSingleHorse: true);
                        if (idx >= 0) return (true, idx);
                    }
                    return (false, -1);
                }

                // 1) 손패에 이미 차가 있고 배치 가능하면:
                //    - 6코스트 미만이면 즉시 리롤 중단하고 6코스트까지 100% 비축
                //    - 8코스트 이상 오버플로우 시에만 잉여 1~2코스트로 추가 차/포 리롤
                if (chariotInHand > 0 && canFitChariot)
                {
                    bool canAddSecondHeavy = (hanFieldCost + 10 <= PlayerState.MaxFieldCost);
                    if (aiState.CurrentCost >= 8 && canAddSecondHeavy && chariotInHand < 2 && discardsThisTurn < 2 &&
                        (pawnInHand > 0 || elephantInHand > 0))
                    {
                        int idx = PickWorstDiscardCandidate(aiState.Hand, keepCannon: true, keepSingleHorse: true);
                        if (idx >= 0) return (true, idx);
                    }
                    return (false, -1);
                }

                // 2) 보드에 아직 중기물이 없고 손패에 포(4)가 있으며 코스트가 3~4면:
                //    포를 버리고 8% 차 도박을 하지 말고 포부터 전개해 주도권 확보!
                if (hanHeavyOnBoard == 0 && cannonInHand > 0 && canFitCannon && aiState.CurrentCost >= 3 && aiState.CurrentCost <= 5)
                {
                    return (false, -1);
                }

                // 3) 이미 보드에 차 1기 이상(또는 중기물 2기 이상)이 올라와 있다면 과잉 리롤 중단:
                //    코스트를 기물 전개·지원(포/마/쌍차)에 우선 사용하고, 코스트가 6 이상 남을 때만 1회 정리
                if (hanChariots >= 1 || hanHeavyOnBoard >= 2)
                {
                    if (discardsThisTurn == 0 && aiState.CurrentCost >= 6 && canFitChariot && (pawnInHand > 0 || elephantInHand > 0))
                    {
                        int idx = PickWorstDiscardCandidate(aiState.Hand, keepCannon: true, keepSingleHorse: true);
                        if (idx >= 0) return (true, idx);
                    }
                    else if (aiState.CurrentCost >= 9 && (pawnInHand > 0 || elephantInHand > 0))
                    {
                        int idx = PickWorstDiscardCandidate(aiState.Hand, keepCannon: true, keepSingleHorse: true);
                        if (idx >= 0) return (true, idx);
                    }
                    return (false, -1);
                }

                // 4) 아직 보드에 차가 없고 손패에도 차가 없을 때 -> 효율적 차/포 빌드업 리롤
                if (canFitChariot)
                {
                    int reserveCost = urgency == 0 ? 0 : 2;
                    int hanCombatPieces = CountCombatPieces(board, PlayerSide.Han);
                    int choCombatPieces = CountCombatPieces(board, PlayerSide.Cho);

                    // 초반 전투 기물이 0기이고 마/상이 손패에 있으면 첫 턴 선발 배치용 2코스트 유보 (왕/사 셔플 방지)
                    if (hanCombatPieces == 0 && (horseInHand > 0 || elephantInHand > 0))
                        reserveCost = Math.Max(reserveCost, 2);

                    // 이미 보드에 포 1기가 올라와 있으면 과잉 리롤 억제 (턴당 1회·2코스트 이상 유보)
                    if (hanCannons >= 1)
                    {
                        if (discardsThisTurn >= 1 && aiState.CurrentCost < 8)
                            return (false, -1);
                        reserveCost = Math.Max(reserveCost, 2);
                    }

                    if (choCombatPieces >= hanCombatPieces + 2 && urgency >= 1)
                        reserveCost = Math.Max(reserveCost, 3);

                    // 공개된 플레이어 패 및 빌드업/공세 의도 반영 (과도한 위축 없이 사전 대비)
                    if (oppProfile.IsRerollingWeak)
                    {
                        if (urgency == 1 && reserveCost > 1) reserveCost -= 1;
                    }
                    else if (oppProfile.HasOnlyWeakHand && !oppProfile.IsFlankAssault)
                    {
                        if (urgency == 1 && reserveCost > 1) reserveCost -= 1;
                    }
                    else if ((oppProfile.CanSummonChariotNext || oppProfile.IsHoardingForHeavy) && hanHeavyOnBoard == 0 && hanCombatPieces <= 1)
                    {
                        // 플레이어가 차/포 폭탄을 비축 중인데 아군 방어가 비어 있으면 사전 방어 기물 배치용 2코스트 유보
                        reserveCost = Math.Max(reserveCost, 2);
                    }
                    else if (oppProfile.IsFlankAssault && hanCombatPieces <= 1)
                    {
                        // 플레이어가 한쪽 측면으로 돌격 중이면 2코스트 방어 여력 확보
                        reserveCost = Math.Max(reserveCost, 2);
                    }
                    else if (oppProfile.CanSummonCannonNext && hanCombatPieces == 0 && urgency == 0)
                    {
                        reserveCost = Math.Max(reserveCost, 1);
                    }

                    if (aiState.CurrentCost > reserveCost || aiState.CurrentCost >= 8)
                    {
                        // 포(4)는 절대 버리지 않고(keepCannon: true), 졸 -> 상 -> (중복 마) 순으로만 깔끔하게 순환
                        bool keepSingleHorse = (urgency >= 1 || hanCombatPieces == 0) && horseInHand == 1 && cannonInHand == 0;
                        int idx = PickWorstDiscardCandidate(aiState.Hand, keepCannon: true, keepSingleHorse: keepSingleHorse);
                        if (idx >= 0) return (true, idx);
                    }
                    return (false, -1);
                }

                // 5) 필드가 15+ 전력으로 차 자리가 당장 없는 경우 -> 포(4) 확보 또는 9+ 오버플로우 정리
                if (canFitCannon && cannonInHand == 0 && aiState.CurrentCost >= 5 && discardsThisTurn == 0)
                {
                    int idx = PickWorstDiscardCandidate(aiState.Hand, keepCannon: true, keepSingleHorse: true);
                    if (idx >= 0) return (true, idx);
                }
                else if (aiState.CurrentCost >= 9 && (pawnInHand > 0 || elephantInHand > 0))
                {
                    int idx = PickWorstDiscardCandidate(aiState.Hand, keepCannon: true, keepSingleHorse: true);
                    if (idx >= 0) return (true, idx);
                }

                return (false, -1);
            }

            return (false, -1);
        }

        /// <summary>
        /// 버릴 가치가 가장 높은(전투 효율이 낮은) 카드 인덱스를 선택합니다.
        /// 우선순위: 졸(1) → 상(2) → 중복 마(2) → (허용 시) 단일 마 → 중복 포(4). 차(6)는 절대 버리지 않음.
        /// </summary>
        private static int PickWorstDiscardCandidate(List<PieceType> hand, bool keepCannon, bool keepSingleHorse)
        {
            // 1순위: 졸/병 (가장 먼저 정리)
            int pawnIdx = FindFirstInHand(hand, PieceType.Pawn);
            if (pawnIdx >= 0) return pawnIdx;

            // 2순위: 상 (기동성/효율 낮음)
            int eleIdx = FindFirstInHand(hand, PieceType.Elephant);
            if (eleIdx >= 0) return eleIdx;

            // 3순위: 마 (중복이면 무조건, 허용 시 단일 마도 차 탐색을 위해 정리)
            int horseCount = CountInHand(hand, PieceType.Horse);
            if (horseCount > 1 || (!keepSingleHorse && horseCount == 1))
            {
                int horseIdx = FindFirstInHand(hand, PieceType.Horse);
                if (horseIdx >= 0) return horseIdx;
            }

            // 4순위: 포 (중복이거나 keepCannon=false 일 때만 정리)
            int cannonCount = CountInHand(hand, PieceType.Cannon);
            if (cannonCount > 1 || (!keepCannon && cannonCount == 1))
            {
                int cannonIdx = FindFirstInHand(hand, PieceType.Cannon);
                if (cannonIdx >= 0) return cannonIdx;
            }

            return -1;
        }

        // ──────────────────────────────────────────────
        // 1. 소환 판단 (DecideSpawn)
        // ──────────────────────────────────────────────

        /// <summary>
        /// AI의 손패와 현재 보드 상태를 분석하여 기물 소환 여부, 손패 인덱스, 소환 좌표를 결정합니다.
        /// </summary>
        public static (bool shouldSpawn, int handIndex, BoardPosition spawnPos) DecideSpawn(
            Board board, PlayerState aiState, PlayerState playerState, AIDifficulty difficulty)
        {
            if (board == null || aiState == null || aiState.HasSummonedThisTurn || aiState.Hand.Count == 0)
                return (false, -1, default);

            switch (difficulty)
            {
                case AIDifficulty.Easy:
                    return DecideSpawnEasy(board, aiState);

                case AIDifficulty.Normal:
                    return DecideSpawnNormal(board, aiState, playerState);

                case AIDifficulty.Hard:
                    return DecideSpawnStrategic(board, aiState, playerState, isHell: false);

                case AIDifficulty.Hell:
                    return DecideSpawnStrategic(board, aiState, playerState, isHell: true);

                default:
                    return DecideSpawnNormal(board, aiState, playerState);
            }
        }

        /// <summary>[하] 코스트가 모이는 대로 무작위 소환</summary>
        private static (bool, int, BoardPosition) DecideSpawnEasy(Board board, PlayerState aiState)
        {
            var affordableIndices = new List<int>();
            for (int i = 0; i < aiState.Hand.Count; i++)
            {
                if (aiState.CanSummon(board, aiState.Hand[i]))
                    affordableIndices.Add(i);
            }

            if (affordableIndices.Count == 0) return (false, -1, default);

            int chosenIndex = affordableIndices[_random.Next(affordableIndices.Count)];
            var pieceType = aiState.Hand[chosenIndex];

            var spawnPositions = SpawnRuleValidator.GetSpawnablePositions(board, PlayerSide.Han, pieceType);
            if (spawnPositions.Count == 0) return (false, -1, default);

            var chosenPos = spawnPositions[_random.Next(spawnPositions.Count)];
            return (true, chosenIndex, chosenPos);
        }

        /// <summary>[중] 차/포 보유 시 자원 비축 인내심 + 졸 남용 제한 + 기본 전술 소환</summary>
        private static (bool, int, BoardPosition) DecideSpawnNormal(Board board, PlayerState aiState, PlayerState playerState)
        {
            bool isHanInCheck = GameRuleValidator.IsInCheck(board, PlayerSide.Han);
            int urgency = EvaluateDefensiveUrgency(board, playerState);
            int hanFieldCost = board.GetTotalPieceCost(PlayerSide.Han);

            // 장군 시 방어 소환 우선
            if (isHanInCheck)
            {
                var def = FindBestCheckDefenseSpawn(board, aiState);
                if (def.shouldSpawn) return def;
            }

            bool hasChariot = CountInHand(aiState.Hand, PieceType.Chariot) > 0 && hanFieldCost + 6 <= PlayerState.MaxFieldCost;
            bool hasCannon = CountInHand(aiState.Hand, PieceType.Cannon) > 0 && hanFieldCost + 4 <= PlayerState.MaxFieldCost;
            int hanCombatPieces = CountCombatPieces(board, PlayerSide.Han);

            // 인내심: 차/포가 손패에 있고 급하지 않으면 해당 코스트까지 비축
            // 단, 보드에 전투 기물이 0기(왕/사만 존재)이고 코스트가 아직 4 미만이면 첫 선발 공격 기물(마/상/졸) 배치를 허용해
            // 초반 왕/사만 셔플하는 수동적 패턴을 방지합니다.
            if (urgency == 0)
            {
                bool allowOpeningAttacker = (hanCombatPieces == 0 && aiState.CurrentCost >= 2 && aiState.CurrentCost < 4);
                if (hasChariot && aiState.CurrentCost < PieceType.Chariot.GetCost() && !allowOpeningAttacker)
                    return (false, -1, default);
                if (hasCannon && aiState.CurrentCost < PieceType.Cannon.GetCost() && !allowOpeningAttacker)
                    return (false, -1, default);
            }

            int hanPawns = CountPieceType(board, PlayerSide.Han, PieceType.Pawn);
            int hanHorses = CountPieceType(board, PlayerSide.Han, PieceType.Horse);
            int hanElephants = CountPieceType(board, PlayerSide.Han, PieceType.Elephant);
            int hanCannons = CountPieceType(board, PlayerSide.Han, PieceType.Cannon);
            int undevelopedCount = CountUndevelopedPieces(board, PlayerSide.Han);
            int baseEval = BoardEvaluator.EvaluateFast(board, PlayerSide.Han, includeCheckBonus: true);
            var oppProfile = new OpponentHandProfile(board, playerState);
            float handAwareness = GetHandAwarenessWeight(AIDifficulty.Normal);

            int bestCardIndex = -1;
            BoardPosition bestPos = default;
            int bestScore = int.MinValue;
            var triedTypes = new HashSet<PieceType>();

            for (int i = 0; i < aiState.Hand.Count; i++)
            {
                var pieceType = aiState.Hand[i];
                if (!triedTypes.Add(pieceType)) continue;
                if (!aiState.CanSummon(board, pieceType)) continue;

                // 미전개 기물 누적 방지: 이미 2기 이상이 소환선에 놀고 있으면(긴급/코스트 과잉/차·포 제외) 기존 기물 활용 우선
                if (undevelopedCount >= 2 && urgency < 2 && aiState.CurrentCost < 8 &&
                    pieceType != PieceType.Chariot && pieceType != PieceType.Cannon)
                    continue;

                // 기물 편중 방지: 졸 2기 이상 또는 마/상 2기 이상 남발 억제
                if (pieceType == PieceType.Pawn && hanPawns >= 2 && urgency < 2)
                    continue;
                if (pieceType == PieceType.Horse && hanHorses >= 2 && urgency < 2 && aiState.CurrentCost < 8)
                    continue;
                if (pieceType == PieceType.Elephant && hanElephants >= 2 && urgency < 2 && aiState.CurrentCost < 8)
                    continue;

                var spawnPositions = SpawnRuleValidator.GetSpawnablePositions(board, PlayerSide.Han, pieceType);
                foreach (var pos in spawnPositions)
                {
                    var simBoard = board.Clone();
                    var spawned = new Piece(pieceType, PlayerSide.Han, pos);
                    simBoard.PlacePiece(spawned);

                    int score = BoardEvaluator.EvaluateFast(simBoard, PlayerSide.Han, includeCheckBonus: true);
                    score += EvaluateOpponentHandBoardAdjustment(simBoard, in oppProfile, handAwareness);

                    // 소환 직후 유리한 포획이 가능하면 가산점
                    var moves = GameRuleValidator.GetLegalMoves(simBoard, spawned);
                    int bestCapBonus = 0;
                    for (int m = 0; m < moves.Count; m++)
                    {
                        var target = simBoard.GetPieceAt(moves[m]);
                        if (target != null && target.Side == PlayerSide.Cho)
                        {
                            int capVal = BoardEvaluator.GetPieceValue(target.Type);
                            if (capVal > bestCapBonus) bestCapBonus = capVal / 2;
                        }
                    }

                    // 기물 등급 + 중복 체감(Diminishing Returns) 반영: 1~2기 마/상/포다리 졸은 활용, 남발은 억제
                    int tierBonus = pieceType switch
                    {
                        PieceType.Chariot  => 35,
                        PieceType.Cannon   => hanCannons == 0 ? 22 : 12,
                        PieceType.Horse    => hanHorses == 0 ? 12 : (hanHorses == 1 ? 2 : -14),
                        PieceType.Elephant => hanElephants == 0 ? 4 : -10,
                        PieceType.Pawn     => (hanPawns == 0 && hanCannons >= 1) ? 0 : -12,
                        _ => 0
                    };

                    int idlePenalty = (undevelopedCount > 0 && urgency < 2 && aiState.CurrentCost < 8 && bestCapBonus < 25)
                        ? undevelopedCount * 8
                        : 0;

                    // 소환 직후 갈 곳이 거의 없는 칸(예: 왕 바로 뒤 9행 중앙)은 사실상 죽은 기물이므로 감점
                    int boxedPenalty = (pieceType != PieceType.Pawn && moves.Count <= 1) ? 14 : 0;

                    int total = score + bestCapBonus + tierBonus - idlePenalty - boxedPenalty;
                    if (total > bestScore)
                    {
                        bestScore = total;
                        bestCardIndex = i;
                        bestPos = pos;
                    }
                }
            }

            if (bestCardIndex >= 0 && bestScore > baseEval + 10)
                return (true, bestCardIndex, bestPos);

            return (false, -1, default);
        }

        /// <summary>
        /// [상 / 극악] 전략적 빌드업 소환 엔진:
        /// 1) 소환+이동 즉시 외통수
        /// 2) 장군 방어 최적 소환
        /// 3) 인내심(차 6코스트 비축) + 필드 전력(20) 슬롯 보존 + 졸 남용 차단
        /// 4) 소환+즉시이동 결합 2수(상대 응수 포함) 평가로 진짜 소환 스나이핑과 빌드업 타이밍 결정
        /// </summary>
        private static (bool, int, BoardPosition) DecideSpawnStrategic(
            Board board, PlayerState aiState, PlayerState playerState, bool isHell)
        {
            _searchTimer = Stopwatch.StartNew();
            _searchBudgetMs = isHell ? 120 : 80;
            _searchTimedOut = false;

            bool isHanInCheck = GameRuleValidator.IsInCheck(board, PlayerSide.Han);
            int urgency = EvaluateDefensiveUrgency(board, playerState);
            int hanFieldCost = board.GetTotalPieceCost(PlayerSide.Han);
            int hanPawns = CountPieceType(board, PlayerSide.Han, PieceType.Pawn);
            int hanHorses = CountPieceType(board, PlayerSide.Han, PieceType.Horse);
            int hanElephants = CountPieceType(board, PlayerSide.Han, PieceType.Elephant);
            int hanChariots = CountPieceType(board, PlayerSide.Han, PieceType.Chariot);
            int hanCannons = CountPieceType(board, PlayerSide.Han, PieceType.Cannon);
            int hanCombatPieces = CountCombatPieces(board, PlayerSide.Han);
            int undevelopedCount = CountUndevelopedPieces(board, PlayerSide.Han);

            // 1순위: 소환 + 즉시 이동으로 단 1턴 외통수(Checkmate) 가능 여부 탐색
            var mateSpawn = FindImmediateCheckmateSpawn(board, aiState);
            if (mateSpawn.shouldSpawn)
                return mateSpawn;

            // 2순위: 현재 장군 상태일 때 소환으로 즉시 장군 해소 가능한 최선의 방어 소환
            if (isHanInCheck)
            {
                var defSpawn = FindBestCheckDefenseSpawn(board, aiState);
                if (defSpawn.shouldSpawn)
                    return defSpawn;
                return (false, -1, default);
            }

            bool hasChariotInHand = CountInHand(aiState.Hand, PieceType.Chariot) > 0 && (hanFieldCost + 6 <= PlayerState.MaxFieldCost);
            bool hasCannonInHand = CountInHand(aiState.Hand, PieceType.Cannon) > 0 && (hanFieldCost + 4 <= PlayerState.MaxFieldCost);

            // 공개된 플레이어 패 위협 프로필 (상: 0.70 가중 / 극악: 1.00 가중, 상한 적용으로 위축 방지)
            var oppProfile = new OpponentHandProfile(board, playerState);
            float handAwareness = isHell ? GetHandAwarenessWeight(AIDifficulty.Hell) : GetHandAwarenessWeight(AIDifficulty.Hard);

            // 소환하지 않고 현재 보드에서 최선의 1수(+상대 응수)를 두었을 때의 기준 점수
            // (소환 평가 시에는 소환 자체 위축 방지를 위해 상대 패 보정을 0.65배로 완화해 열 선택 위주로 반영)
            float spawnHandAwareness = handAwareness * 0.65f;
            int baselineScore = EvaluateBestMoveTwoPly(board, PlayerSide.Han, in oppProfile, spawnHandAwareness);

            int bestCardIndex = -1;
            BoardPosition bestPos = default;
            int bestNetScore = int.MinValue;

            // 고가치 기물(차 -> 포 -> 마 -> 상 -> 졸) 순으로 평가하여 예산 내 핵심 빌드업 우선 보장
            var uniqueCardIndices = new List<int>(aiState.Hand.Count);
            var triedTypes = new HashSet<PieceType>();
            for (int i = 0; i < aiState.Hand.Count; i++)
            {
                var pt = aiState.Hand[i];
                if (triedTypes.Add(pt) && aiState.CanSummon(board, pt))
                    uniqueCardIndices.Add(i);
            }
            uniqueCardIndices.Sort((a, b) => aiState.Hand[b].GetCost().CompareTo(aiState.Hand[a].GetCost()));

            for (int u = 0; u < uniqueCardIndices.Count; u++)
            {
                if (_searchTimer.ElapsedMilliseconds >= _searchBudgetMs)
                {
                    _searchTimedOut = true;
                    break;
                }

                int i = uniqueCardIndices[u];
                var pieceType = aiState.Hand[i];
                int pieceCost = pieceType.GetCost();

                // ── 빌드업 규율 / 졸 남용 차단 / 필드 전력 상한(20) 보호 ──
                bool allowOnlyHighSwing = false;

                // (A) 차를 이미 들고 있는데 코스트가 6 미만이면 저가 기물에 코스트 소비 억제 (인내심!)
                //     단, 보드에 전투 기물이 0기이고 아직 코스트가 4 미만이면 마/상 1기 선발 배치를 허용해 초반 왕/사 셔플 방지
                if (hasChariotInHand && pieceType != PieceType.Chariot && aiState.CurrentCost < PieceType.Chariot.GetCost())
                {
                    bool allowOpeningScout = (hanCombatPieces == 0 && aiState.CurrentCost >= 2 && aiState.CurrentCost < 4 &&
                                              (pieceType == PieceType.Horse || pieceType == PieceType.Elephant));
                    if (urgency < 2 && !allowOpeningScout)
                        allowOnlyHighSwing = true;
                }

                // (B) 극악에서 차 없이 안전 빌드업 중(urgency==0, cost<6)이면 무분별한 저가 기물 소환 억제
                //     단, 아군 전투 기물이 0기뿐이면 초반 템포 및 왕/사 셔플 방지를 위해 첫 전투 기물(마/상/포) 1기 배치 허용
                if (isHell && !hasChariotInHand && urgency == 0 && aiState.CurrentCost < PieceType.Chariot.GetCost())
                {
                    bool allowFirstTempoPiece = (hanCombatPieces == 0 && aiState.CurrentCost >= 2 &&
                                                 (pieceType == PieceType.Horse || pieceType == PieceType.Elephant || pieceType == PieceType.Cannon));
                    if (!allowFirstTempoPiece &&
                        (pieceType == PieceType.Pawn || pieceType == PieceType.Elephant || pieceType == PieceType.Horse))
                        allowOnlyHighSwing = true;
                }

                // (C) 상 난이도에서 안전 빌드업 중(urgency==0, cost<4)이고 포가 손패에 있으면 졸/상 소비 억제
                if (!isHell && hasCannonInHand && pieceType != PieceType.Cannon && pieceType != PieceType.Chariot &&
                    urgency == 0 && aiState.CurrentCost < PieceType.Cannon.GetCost())
                {
                    allowOnlyHighSwing = true;
                }

                // (D) 필드 전력 상한(20) 보호: 차(6)가 들어갈 자리를 저가 기물로 막지 않음
                if (pieceType != PieceType.Chariot &&
                    hanFieldCost + PieceType.Chariot.GetCost() <= PlayerState.MaxFieldCost &&
                    hanFieldCost + pieceCost > PlayerState.MaxFieldCost - PieceType.Chariot.GetCost())
                {
                    // 손패에 이미 차가 있고 급박한 위기가 아니면, 차 슬롯(6)을 침범하는 저가 배치는 무조건 차단!
                    if (hasChariotInHand && urgency < 2)
                        continue;

                    bool isNeededFirstCannon = (pieceType == PieceType.Cannon && hanCannons == 0 && hanChariots >= 1);
                    if (urgency < 2 && !isNeededFirstCannon)
                        allowOnlyHighSwing = true;
                }

                // (E) 기물 편중/남발 차단 (졸/마/상 균형 유지):
                //     - 졸: 포다리용 1기는 전술적 허용, 2기 이상은 남용 차단
                //     - 마: 2기까지는 적극 활용, 3기 이상 남발 차단
                //     - 상: 1기까지는 상황별 활용, 2기 이상 남발 차단
                if (urgency < 2)
                {
                    if (pieceType == PieceType.Pawn)
                    {
                        bool usefulCannonBridge = (hanPawns == 0 && hanCannons >= 1);
                        if (hanPawns >= 2 || (isHell && !usefulCannonBridge) || (!isHell && hanPawns >= 1))
                            allowOnlyHighSwing = true;
                    }
                    else if (pieceType == PieceType.Horse && hanHorses >= 2 && aiState.CurrentCost < 8)
                    {
                        allowOnlyHighSwing = true;
                    }
                    else if (pieceType == PieceType.Elephant && hanElephants >= 1 && aiState.CurrentCost < 8)
                    {
                        allowOnlyHighSwing = true;
                    }
                }

                // (F) 기존 배치 기물 활용 우선: 소환선에 미전개 기물이 2기 이상 쌓여 있으면 저가 신규 소환 억제
                if (undevelopedCount >= 2 && urgency < 2 && aiState.CurrentCost < 8 &&
                    pieceType != PieceType.Chariot && pieceType != PieceType.Cannon)
                {
                    allowOnlyHighSwing = true;
                }

                var spawnPositions = SpawnRuleValidator.GetSpawnablePositions(board, PlayerSide.Han, pieceType);
                if (spawnPositions.Count == 0) continue;

                foreach (var pos in spawnPositions)
                {
                    if (_searchTimer.ElapsedMilliseconds >= _searchBudgetMs)
                    {
                        _searchTimedOut = true;
                        break;
                    }

                    var simBoard = board.Clone();
                    var newPiece = new Piece(pieceType, PlayerSide.Han, pos);
                    simBoard.PlacePiece(newPiece);

                    // 소환 직후 '새 기물의 이동(소환 스나이핑)' + '기존 기물의 핵심 이동' 통합 2수 평가 (상대 패 보정 포함)
                    int afterTurnScore = EvaluateBestFollowUpAfterSpawn(simBoard, newPiece, isHell, in oppProfile, spawnHandAwareness);
                    int tacticalDelta = afterTurnScore - baselineScore;

                    // allowOnlyHighSwing 필터가 걸린 기물은 '기물 자체 가치'를 제외한 순수 전술 이득(포획/포다리 콤보/치명 압박)이
                    // 충분할 때만 예외 소환 허용 (마/상의 자체 가치 +52로 필터가 우회되는 현상 차단!)
                    if (allowOnlyHighSwing)
                    {
                        int pureTacticalGain = tacticalDelta - BoardEvaluator.GetPieceValue(pieceType);
                        int requiredPureSwing = isHell ? 32 : 24;
                        if (pureTacticalGain < requiredPureSwing)
                            continue;
                    }

                    // 전략적 빌드업 가치 + 중복 체감(마/상/졸 과잉 배제 및 남발 동시 방지)
                    int strategicBonus = 0;
                    switch (pieceType)
                    {
                        case PieceType.Chariot:
                            strategicBonus += isHell ? 54 : 44;
                            break;
                        case PieceType.Cannon:
                            strategicBonus += (hanCannons == 0 ? 32 : 14);
                            break;
                        case PieceType.Horse:
                            strategicBonus += (hanHorses == 0 ? (urgency >= 1 ? 16 : 12) : (hanHorses == 1 ? 2 : -18));
                            break;
                        case PieceType.Elephant:
                            strategicBonus += (hanElephants == 0 ? (urgency >= 1 ? 8 : 2) : -14);
                            break;
                        case PieceType.Pawn:
                            if (hanPawns == 0 && hanCannons >= 1) strategicBonus += 2; // 포다리용 첫 졸은 유용
                            else strategicBonus -= (isHell ? 18 : 12) + hanPawns * 10;
                            break;
                    }

                    // 이미 소환선에 미전개 기물이 남아 있으면 신규 배치보다 기존 기물 이동·전개 우선
                    int idleBackRankPenalty = 0;
                    if (undevelopedCount > 0 && urgency < 2 && aiState.CurrentCost < 8 && tacticalDelta < 45)
                    {
                        idleBackRankPenalty = undevelopedCount * (isHell ? 12 : 10);
                        if (pieceType == PieceType.Chariot) idleBackRankPenalty /= 3;
                    }

                    // 소환 직후 갈 곳이 거의 없는 칸(예: 왕 바로 뒤 9행 중앙)은 사실상 죽은 기물이므로 감점하고
                    // 아래의 중앙열 선호 보정에서도 제외 (9행 3~5열은 전부 자기 궁성 칸이라 왕 근처 편향의 원인이 됨)
                    int spawnMobility = GameRuleValidator.GetLegalMoves(simBoard, newPiece).Count;
                    bool isBoxedSpawn = pieceType != PieceType.Pawn && spawnMobility <= 1;
                    if (isBoxedSpawn) strategicBonus -= 14;

                    // 공개된 상대 패 및 빌드업/공세 의도 기반 소환 열(Column) 선호 보정 (졸 남발 방지: 전투 주력 기물 한정)
                    if ((oppProfile.CanSummonChariotNext || oppProfile.IsHoardingForHeavy) && !isBoxedSpawn && pos.Col >= 3 && pos.Col <= 5)
                    {
                        if (pieceType == PieceType.Chariot)
                            strategicBonus += (int)Math.Round(10 * handAwareness);
                        else if ((pieceType == PieceType.Cannon || pieceType == PieceType.Horse) && hanCombatPieces <= 1)
                            strategicBonus += (int)Math.Round(6 * handAwareness);
                    }
                    if ((oppProfile.CanSummonCannonNext || oppProfile.CannonInTwoTurns) && (pos.Col == 1 || pos.Col == 7) &&
                        (pieceType == PieceType.Chariot || pieceType == PieceType.Cannon || pieceType == PieceType.Horse))
                    {
                        strategicBonus += (int)Math.Round(8 * handAwareness);
                    }
                    if (oppProfile.IsFlankAssault && oppProfile.ThreatFlankCol >= 0 &&
                        pieceType != PieceType.Pawn && Math.Abs(pos.Col - oppProfile.ThreatFlankCol) <= 2)
                    {
                        // 플레이어 공세가 몰리는 측면에 맞대응 기물(차/포/마/상) 배치 열 우선
                        strategicBonus += (int)Math.Round(6 * handAwareness);
                    }

                    // 코스트 기회비용: 코스트가 넉넉(8+)하면 페널티 완화, 부족할수록 아끼도록 유도
                    int costPenaltyPerPoint = aiState.CurrentCost >= 8 ? 4 : (isHell ? 11 : 9);
                    int costOpportunityPenalty = pieceCost * costPenaltyPerPoint;

                    // 차(6)를 배치할 때는 코스트가 정확히 목표 달성이므로 기회비용 대폭 면제
                    if (pieceType == PieceType.Chariot)
                    {
                        costOpportunityPenalty = 12;
                    }
                    else if (pieceType == PieceType.Cannon && hanCannons == 0)
                    {
                        costOpportunityPenalty = 16;
                    }

                    int netScore = tacticalDelta + strategicBonus - costOpportunityPenalty - idleBackRankPenalty;
                    if (netScore > bestNetScore)
                    {
                        bestNetScore = netScore;
                        bestCardIndex = i;
                        bestPos = pos;
                    }
                }
            }

            // 최소 이득 기준을 넘겨야만 소환 실행 (상대 패·의도에 따라 사전 대응/인내심 완급 소폭 조절)
            int minGainThreshold = urgency >= 2 ? 0 : (isHell ? 18 : 12);
            if (urgency == 0 && (oppProfile.HasOnlyWeakHand || oppProfile.IsRerollingWeak) && !oppProfile.IsFlankAssault)
            {
                minGainThreshold += 4;
            }
            else if ((oppProfile.CanSummonChariotNext || oppProfile.IsHoardingForHeavy) && hanCombatPieces == 0)
            {
                // 아군 필드가 완전히 비어 있는데 상대가 차를 비축 중일 때만 사전 대응 문턱 소폭 완화
                minGainThreshold = Math.Max(8, minGainThreshold - 4);
            }

            if (bestCardIndex >= 0 && bestNetScore >= minGainThreshold)
                return (true, bestCardIndex, bestPos);

            return (false, -1, default);
        }

        /// <summary>소환 + 즉시 이동으로 단 1턴 외통수를 낼 수 있는 조합 탐색</summary>
        private static (bool shouldSpawn, int handIndex, BoardPosition spawnPos) FindImmediateCheckmateSpawn(
            Board board, PlayerState aiState)
        {
            var triedTypes = new HashSet<PieceType>();
            for (int i = 0; i < aiState.Hand.Count; i++)
            {
                var pieceType = aiState.Hand[i];
                if (!triedTypes.Add(pieceType)) continue;
                if (!aiState.CanSummon(board, pieceType)) continue;

                var spawnPositions = SpawnRuleValidator.GetSpawnablePositions(board, PlayerSide.Han, pieceType);
                foreach (var pos in spawnPositions)
                {
                    if (_searchTimer.ElapsedMilliseconds >= _searchBudgetMs)
                    {
                        _searchTimedOut = true;
                        break;
                    }

                    var simBoard = board.Clone();
                    var newPiece = new Piece(pieceType, PlayerSide.Han, pos);
                    simBoard.PlacePiece(newPiece);

                    var legalMoves = GameRuleValidator.GetLegalMoves(simBoard, newPiece);
                    foreach (var move in legalMoves)
                    {
                        var undo = simBoard.MakeMove(newPiece, move);
                        bool isMate = GameRuleValidator.IsCheckmate(simBoard, PlayerSide.Cho);
                        simBoard.UndoMove(undo);

                        if (isMate)
                        {
                            return (true, i, pos);
                        }
                    }

                    // 소환한 기물이 기존 아군 포의 포다리가 되어 즉시 1수 외통을 만드는 조합 탐색
                    if (pieceType != PieceType.Cannon)
                    {
                        var hanPieces = simBoard.GetPiecesBySide(PlayerSide.Han);
                        for (int p = 0; p < hanPieces.Count; p++)
                        {
                            var cannon = hanPieces[p];
                            if (cannon.Type != PieceType.Cannon) continue;
                            if (cannon.Position.Col != pos.Col && cannon.Position.Row != pos.Row) continue;

                            var cannonMoves = GameRuleValidator.GetLegalMoves(simBoard, cannon);
                            for (int cm = 0; cm < cannonMoves.Count; cm++)
                            {
                                var undo = simBoard.MakeMove(cannon, cannonMoves[cm]);
                                bool isMate = GameRuleValidator.IsCheckmate(simBoard, PlayerSide.Cho);
                                simBoard.UndoMove(undo);

                                if (isMate)
                                {
                                    return (true, i, pos);
                                }
                            }
                        }
                    }
                }
            }
            return (false, -1, default);
        }

        /// <summary>장군을 소환으로 해소할 수 있는 최선의 방어 소환 탐색 (상대 응수까지 고려)</summary>
        private static (bool shouldSpawn, int handIndex, BoardPosition spawnPos) FindBestCheckDefenseSpawn(
            Board board, PlayerState aiState)
        {
            int bestIdx = -1;
            BoardPosition bestPos = default;
            int bestScore = int.MinValue;
            var triedTypes = new HashSet<PieceType>();

            for (int i = 0; i < aiState.Hand.Count; i++)
            {
                var pieceType = aiState.Hand[i];
                if (!triedTypes.Add(pieceType)) continue;
                if (!aiState.CanSummon(board, pieceType)) continue;

                var spawnPositions = SpawnRuleValidator.GetSpawnablePositions(board, PlayerSide.Han, pieceType);
                foreach (var pos in spawnPositions)
                {
                    if (_searchTimer.ElapsedMilliseconds >= _searchBudgetMs)
                    {
                        _searchTimedOut = true;
                        break;
                    }

                    var simBoard = board.Clone();
                    simBoard.PlacePiece(new Piece(pieceType, PlayerSide.Han, pos));

                    if (!GameRuleValidator.IsInCheck(simBoard, PlayerSide.Han))
                    {
                        // 소환으로 장군 해소 시 턴이 종료되므로 상대(초)의 최선 응수 1수까지 확인
                        int evalAfterReply = EvaluateOpponentBestReply(simBoard, PlayerSide.Cho);
                        int score = evalAfterReply - pieceType.GetCost() * 6;
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestIdx = i;
                            bestPos = pos;
                        }
                    }
                }
            }

            if (bestIdx >= 0)
                return (true, bestIdx, bestPos);

            return (false, -1, default);
        }

        /// <summary>
        /// 소환 직후 가능한 최선의 1수(방금 소환한 기물의 스나이핑 이동 + 기존 기물 상위 이동)를
        /// 상대(초)의 최선 반격까지 포함해 2수로 평가합니다.
        /// </summary>
        private static int EvaluateBestFollowUpAfterSpawn(
            Board boardAfterSpawn,
            Piece spawnedPiece,
            bool isHell,
            in OpponentHandProfile oppProfile,
            float handAwareness)
        {
            var candidates = new List<(Piece piece, BoardPosition to)>();

            // 1. 방금 소환한 기물의 모든 합법수 (소환 스나이핑 최우선!)
            var spawnedMoves = GameRuleValidator.GetLegalMoves(boardAfterSpawn, spawnedPiece);
            for (int i = 0; i < spawnedMoves.Count; i++)
            {
                candidates.Add((spawnedPiece, spawnedMoves[i]));
            }

            // 2. 기존 아군 기물의 포획수 및 상위 이동수 일부 포함 (소환으로 포다리/방어벽 세운 뒤 기존 기물 타격)
            var existingPieces = boardAfterSpawn.GetPiecesBySide(PlayerSide.Han);
            for (int i = 0; i < existingPieces.Count; i++)
            {
                var p = existingPieces[i];
                if (p == spawnedPiece) continue;
                var moves = GameRuleValidator.GetLegalMoves(boardAfterSpawn, p);
                for (int m = 0; m < moves.Count; m++)
                {
                    if (boardAfterSpawn.HasPieceAt(moves[m]) || p.Type == PieceType.Chariot || p.Type == PieceType.Cannon)
                    {
                        candidates.Add((p, moves[m]));
                    }
                }
            }

            if (candidates.Count == 0)
            {
                return EvaluateOpponentBestReply(boardAfterSpawn, PlayerSide.Cho) +
                       EvaluateOpponentHandBoardAdjustment(boardAfterSpawn, in oppProfile, handAwareness);
            }

            SortMovesByMVVLVA(boardAfterSpawn, candidates);
            int limit = Math.Min(candidates.Count, isHell ? 7 : 5);
            int bestVal = int.MinValue;

            for (int i = 0; i < limit; i++)
            {
                if (i > 0 && _searchTimer != null && _searchTimer.ElapsedMilliseconds >= _searchBudgetMs)
                    break;

                var m = candidates[i];
                var sim = boardAfterSpawn.Clone();
                var simP = sim.GetPieceAt(m.piece.Position);
                sim.MovePiece(simP, m.to);

                int val = EvaluateOpponentBestReply(sim, PlayerSide.Cho);
                if (val < BoardEvaluator.CheckmateScore - 1000 && val > -BoardEvaluator.CheckmateScore + 1000)
                {
                    val += EvaluateOpponentHandBoardAdjustment(sim, in oppProfile, handAwareness);
                }
                if (val > bestVal) bestVal = val;
            }

            return bestVal;
        }

        /// <summary>현재 보드에서 소환 없이 둘 수 있는 최선의 2수(내 1수 + 상대 최선 응수) 점수</summary>
        private static int EvaluateBestMoveTwoPly(
            Board board,
            PlayerSide side,
            in OpponentHandProfile oppProfile,
            float handAwareness)
        {
            var moves = GameRuleValidator.GetAllLegalMovesForSide(board, side);
            if (moves.Count == 0)
                return GameRuleValidator.IsInCheck(board, side) ? -BoardEvaluator.CheckmateScore : 0;

            SortMovesByMVVLVA(board, moves);
            int limit = Math.Min(moves.Count, 8);
            int best = int.MinValue;

            for (int i = 0; i < limit; i++)
            {
                if (i > 0 && _searchTimer != null && _searchTimer.ElapsedMilliseconds >= _searchBudgetMs)
                    break;

                var m = moves[i];
                var sim = board.Clone();
                var simP = sim.GetPieceAt(m.piece.Position);
                sim.MovePiece(simP, m.to);

                int val = EvaluateOpponentBestReply(sim, side.Opposite());
                if (val < BoardEvaluator.CheckmateScore - 1000 && val > -BoardEvaluator.CheckmateScore + 1000)
                {
                    val += EvaluateOpponentHandBoardAdjustment(sim, in oppProfile, handAwareness);
                }
                if (val > best) best = val;
            }
            return best;
        }

        /// <summary>상대의 최선 응수 1수(+포획 교환) 후 한(AI) 관점 점수를 반환</summary>
        private static int EvaluateOpponentBestReply(Board board, PlayerSide opponentSide)
        {
            var oppMoves = GameRuleValidator.GetAllLegalMovesForSide(board, opponentSide);
            if (oppMoves.Count == 0)
            {
                return GameRuleValidator.IsInCheck(board, opponentSide)
                    ? BoardEvaluator.CheckmateScore - 2
                    : 0;
            }

            SortMovesByMVVLVA(board, oppMoves);
            int worstForHan = int.MaxValue;
            int limit = Math.Min(oppMoves.Count, 10);

            for (int i = 0; i < limit; i++)
            {
                if (i > 0 && _searchTimer != null && _searchTimer.ElapsedMilliseconds >= _searchBudgetMs)
                    break;

                var m = oppMoves[i];
                var sim = board.Clone();
                var simP = sim.GetPieceAt(m.piece.Position);
                bool wasCapture = sim.HasPieceAt(m.to);
                sim.MovePiece(simP, m.to);

                int eval = wasCapture
                    ? Quiescence(sim, 1, int.MinValue / 2, int.MaxValue / 2, isMaximizing: true)
                    : BoardEvaluator.EvaluateFast(sim, PlayerSide.Han, includeCheckBonus: true);

                if (eval < worstForHan) worstForHan = eval;
            }

            return worstForHan;
        }

        // ──────────────────────────────────────────────
        // 2. 이동 판단 (DecideMove — Iterative Deepening + Quiescence)
        // ──────────────────────────────────────────────

        /// <summary>
        /// 현재 보드 상태에서 AI 난이도에 맞는 최적의 이동 합법수를 결정합니다.
        /// </summary>
        public static (Piece piece, BoardPosition targetPos) DecideMove(
            Board board, PlayerState aiState, PlayerState playerState, AIDifficulty difficulty)
        {
            var allLegalMoves = GameRuleValidator.GetAllLegalMovesForSide(board, PlayerSide.Han);
            if (allLegalMoves.Count == 0)
                return (null, default);

            var oppProfile = new OpponentHandProfile(board, playerState);
            float handAwareness = GetHandAwarenessWeight(difficulty);

            (Piece piece, BoardPosition to) chosen;

            switch (difficulty)
            {
                case AIDifficulty.Easy:
                    chosen = DecideMoveEasy(board, allLegalMoves);
                    break;

                case AIDifficulty.Normal:
                    chosen = DecideMoveIterative(board, allLegalMoves, maxDepth: 2, quiescenceDepth: 2, budgetMs: 70, in oppProfile, handAwareness);
                    break;

                case AIDifficulty.Hard:
                    chosen = DecideMoveIterative(board, allLegalMoves, maxDepth: 3, quiescenceDepth: 2, budgetMs: 135, in oppProfile, handAwareness);
                    break;

                case AIDifficulty.Hell:
                    chosen = DecideMoveIterative(board, allLegalMoves, maxDepth: 4, quiescenceDepth: 3, budgetMs: 165, in oppProfile, handAwareness);
                    break;

                default:
                    chosen = DecideMoveIterative(board, allLegalMoves, maxDepth: 2, quiescenceDepth: 1, budgetMs: 60, in oppProfile, handAwareness);
                    break;
            }

            if (chosen.piece != null)
            {
                _lastHanMoveFrom = chosen.piece.Position;
                _lastHanMoveTo = chosen.to;
            }

            return chosen;
        }

        /// <summary>[하] 25% 무작위 수, 75% 1수 앞 탐색</summary>
        private static (Piece, BoardPosition) DecideMoveEasy(Board board, List<(Piece piece, BoardPosition to)> moves)
        {
            if (_random.NextDouble() < 0.25)
            {
                return moves[_random.Next(moves.Count)];
            }

            var emptyProfile = default(OpponentHandProfile);
            return DecideMoveIterative(board, moves, maxDepth: 1, quiescenceDepth: 0, budgetMs: 30, in emptyProfile, handAwareness: 0f);
        }

        /// <summary>
        /// 시간 예산 기반 Iterative Deepening Alpha-Beta + Quiescence 탐색.
        /// 프레임 드롭 없이 지정된 최대 깊이까지 탐색하며, 직전 얕은 깊이의 최선수를 최우선 정렬합니다.
        /// </summary>
        private static (Piece, BoardPosition) DecideMoveIterative(
            Board board,
            List<(Piece piece, BoardPosition to)> moves,
            int maxDepth,
            int quiescenceDepth,
            long budgetMs,
            in OpponentHandProfile oppProfile,
            float handAwareness)
        {
            SortMovesByMVVLVA(board, moves);

            bool isHanInCheckAtRoot = GameRuleValidator.IsInCheck(board, PlayerSide.Han);
            int hanCombatPiecesAtRoot = CountCombatPieces(board, PlayerSide.Han);
            var choKingAtRoot = board.FindKing(PlayerSide.Cho);
            int urgencyAtRoot = EvaluateDefensiveUrgency(board, null);

            (Piece bestPiece, BoardPosition bestTo) = moves[0];
            _searchTimer = Stopwatch.StartNew();
            _searchBudgetMs = budgetMs;
            _searchTimedOut = false;

            for (int depth = 1; depth <= maxDepth; depth++)
            {
                int alpha = -BoardEvaluator.CheckmateScore - 1000;
                int beta = BoardEvaluator.CheckmateScore + 1000;
                int iterBestVal = int.MinValue;
                (Piece piece, BoardPosition to) iterBestMove = bestPiece != null ? (bestPiece, bestTo) : moves[0];

                // 이전 깊이에서 찾은 최선수를 맨 앞으로 배치해 Alpha-Beta 가지치기 극대화
                if (depth > 1 && bestPiece != null)
                {
                    int pvIdx = moves.FindIndex(m => m.piece == bestPiece && m.to == bestTo);
                    if (pvIdx > 0)
                    {
                        var pv = moves[pvIdx];
                        moves.RemoveAt(pvIdx);
                        moves.Insert(0, pv);
                    }
                }

                bool completedDepth = true;

                for (int i = 0; i < moves.Count; i++)
                {
                    if (depth > 1 && _searchTimer.ElapsedMilliseconds >= _searchBudgetMs)
                    {
                        _searchTimedOut = true;
                        completedDepth = false;
                        break;
                    }

                    var m = moves[i];
                    var simBoard = board.Clone();
                    var simPiece = simBoard.GetPieceAt(m.piece.Position);
                    var capturedTarget = simBoard.GetPieceAt(m.to);
                    bool isCapture = capturedTarget != null;
                    bool originAttackedByCho = isCapture && IsSquareAttackedByCho(board, m.piece.Position, m.piece.Type);
                    simBoard.MovePiece(simPiece, m.to);

                    // 루트 전술 보정(rootBias)을 Minimax 호출 전에 선계산하여
                    // searchAlpha = alpha - rootBias로 window-shifting함으로써
                    // Fail-Low된 열등한 수가 루트 보정으로 최선수를 역전하는 Alpha-Beta 버그를 원천 차단합니다.
                    int handAdj = handAwareness > 0f
                        ? EvaluateOpponentHandBoardAdjustment(simBoard, in oppProfile, handAwareness)
                        : 0;
                    int rootBias = handAdj;

                    bool destAttackedByCho = IsSquareAttackedByCho(simBoard, m.to, m.piece.Type);
                    // 보드상 안전하더라도 상대 손패 소환 스나이핑 위험이 큰 칸(handAdj < -15)은 안전 보너스 제외
                    bool isTrulySafe = !destAttackedByCho && handAdj >= -15;
                    bool causesCheck = GameRuleValidator.IsInCheck(simBoard, PlayerSide.Cho);

                    // 1) 초반/평시 왕·사 무의미 이동 억제 (전투 기물이 보드에 있으면 공격 기물 전개를 최우선!)
                    if (!isHanInCheckAtRoot && !isCapture &&
                        (m.piece.Type == PieceType.King || m.piece.Type == PieceType.Advisor))
                    {
                        if (hanCombatPiecesAtRoot > 0)
                        {
                            int palacePenalty = m.piece.Type == PieceType.King ? 38 : 28;
                            if (urgencyAtRoot >= 2) palacePenalty /= 4;
                            rootBias -= palacePenalty;
                        }
                        else if (m.piece.Type == PieceType.King)
                        {
                            rootBias -= 14;
                        }
                    }

                    // 2) 안전 포획 / 이득 교환 / 장군 포획 적극 우대
                    if (isCapture)
                    {
                        int capVal = BoardEvaluator.GetPieceValue(capturedTarget.Type);
                        int atkVal = BoardEvaluator.GetPieceValue(m.piece.Type);

                        if (isTrulySafe)
                        {
                            // 되잡히지 않고 상대 손패 스나이핑 위험도 없는 안전한 포획은 망설이지 않고 우선 실행
                            rootBias += capVal >= 50 ? 14 : 8;
                        }
                        else if (!destAttackedByCho && capVal > atkVal)
                        {
                            rootBias += 8;
                        }
                        else if (capVal > atkVal)
                        {
                            // 되잡히더라도 상위 기물을 잡는 순이득 교환은 적극 실행
                            rootBias += 8;
                        }
                        else if (m.piece.Type == PieceType.Chariot &&
                                 capturedTarget.Type == PieceType.Chariot &&
                                 urgencyAtRoot < 2 && !causesCheck && !originAttackedByCho)
                        {
                            // 위기가 아니고 내 차도 안전할 때만 무리한 차 맞교환을 소폭 억제
                            rootBias -= 16;
                        }

                        if (causesCheck)
                        {
                            // 잡으면서 장군을 거는 공격적 포획 우대
                            rootBias += 12;
                        }
                    }

                    // 3) 공격적 과감함 보너스: 전투 기물이 안전하게 적 궁성 방향으로 전진하거나 안전한 장군을 걸 때 가점
                    if (m.piece.Type != PieceType.King && m.piece.Type != PieceType.Advisor && isTrulySafe)
                    {
                        if (choKingAtRoot != null)
                        {
                            int oldDist = Math.Abs(m.piece.Position.Col - choKingAtRoot.Position.Col) +
                                          Math.Abs(m.piece.Position.Row - choKingAtRoot.Position.Row);
                            int newDist = Math.Abs(m.to.Col - choKingAtRoot.Position.Col) +
                                          Math.Abs(m.to.Row - choKingAtRoot.Position.Row);
                            if (newDist < oldDist)
                            {
                                rootBias += (m.to.Row <= 4 && (m.piece.Type == PieceType.Chariot || m.piece.Type == PieceType.Cannon || m.piece.Type == PieceType.Horse))
                                    ? 14
                                    : 9;
                            }
                        }

                        if (causesCheck && !isCapture)
                        {
                            rootBias += 18;
                        }
                    }

                    // 4) 직전 비포획 수를 그대로 되돌리는 왕복(셔플) 감점
                    if (!isCapture &&
                        _lastHanMoveFrom.HasValue && _lastHanMoveTo.HasValue &&
                        m.piece.Position == _lastHanMoveTo.Value && m.to == _lastHanMoveFrom.Value)
                    {
                        rootBias -= 28;
                    }

                    int searchAlpha = Math.Max(-BoardEvaluator.CheckmateScore - 1000, alpha - rootBias);
                    int rawVal = Minimax(simBoard, depth - 1, ply: 1, searchAlpha, beta, isMaximizing: false, quiescenceDepth);

                    // 외통수 확정 구간에서는 루트 보정 없이 순수 외통 점수만 사용
                    int val = (rawVal < BoardEvaluator.CheckmateScore - 1000 &&
                               rawVal > -BoardEvaluator.CheckmateScore + 1000)
                        ? rawVal + rootBias
                        : rawVal;

                    if (_searchTimedOut)
                    {
                        completedDepth = false;
                        break;
                    }

                    if (val > iterBestVal)
                    {
                        iterBestVal = val;
                        iterBestMove = m;
                    }

                    if (val > alpha) alpha = val;

                    // 즉시 외통수 발견 시 더 깊은 탐색 불필요
                    if (iterBestVal >= BoardEvaluator.CheckmateScore - 10)
                        break;
                }

                if (completedDepth || depth == 1)
                {
                    bestPiece = iterBestMove.piece;
                    bestTo = iterBestMove.to;

                    if (iterBestVal >= BoardEvaluator.CheckmateScore - 10)
                        break;
                }
                else
                {
                    break;
                }
            }

            _searchTimer.Stop();
            return (bestPiece, bestTo);
        }

        private static int Minimax(
            Board board,
            int depth,
            int ply,
            int alpha,
            int beta,
            bool isMaximizing,
            int quiescenceDepth)
        {
            if (_searchTimer != null && _searchTimer.ElapsedMilliseconds >= _searchBudgetMs)
            {
                _searchTimedOut = true;
                return BoardEvaluator.EvaluateFast(board, PlayerSide.Han);
            }

            if (depth <= 0)
            {
                // 리프 노드라도 장군 상태라면 외통수(Checkmate)를 즉시 확정해 2수/3수 외통수 놓침 방지
                var leafSide = isMaximizing ? PlayerSide.Han : PlayerSide.Cho;
                if (GameRuleValidator.IsInCheck(board, leafSide))
                {
                    if (GameRuleValidator.GetAllLegalMovesForSide(board, leafSide).Count == 0)
                    {
                        return isMaximizing
                            ? -(BoardEvaluator.CheckmateScore - ply)
                            : (BoardEvaluator.CheckmateScore - ply);
                    }
                }

                if (quiescenceDepth > 0)
                    return Quiescence(board, quiescenceDepth, alpha, beta, isMaximizing);
                return BoardEvaluator.EvaluateFast(board, PlayerSide.Han, includeCheckBonus: true);
            }

            var currentSide = isMaximizing ? PlayerSide.Han : PlayerSide.Cho;
            var legalMoves = GameRuleValidator.GetAllLegalMovesForSide(board, currentSide);

            if (legalMoves.Count == 0)
            {
                if (GameRuleValidator.IsInCheck(board, currentSide))
                {
                    // 빠른 외통수 우대 / 패배 지연
                    return isMaximizing
                        ? -(BoardEvaluator.CheckmateScore - ply)
                        : (BoardEvaluator.CheckmateScore - ply);
                }
                return 0; // 스테일메이트 무승부
            }

            SortMovesByMVVLVA(board, legalMoves);

            if (isMaximizing)
            {
                int maxEval = int.MinValue;
                for (int i = 0; i < legalMoves.Count; i++)
                {
                    var m = legalMoves[i];
                    var undo = board.MakeMove(m.piece, m.to);
                    int eval = Minimax(board, depth - 1, ply + 1, alpha, beta, false, quiescenceDepth);
                    board.UndoMove(undo);

                    if (_searchTimedOut) return maxEval == int.MinValue ? eval : maxEval;

                    if (eval > maxEval) maxEval = eval;
                    if (eval > alpha) alpha = eval;
                    if (beta <= alpha) break;
                }
                return maxEval;
            }
            else
            {
                int minEval = int.MaxValue;
                for (int i = 0; i < legalMoves.Count; i++)
                {
                    var m = legalMoves[i];
                    var undo = board.MakeMove(m.piece, m.to);
                    int eval = Minimax(board, depth - 1, ply + 1, alpha, beta, true, quiescenceDepth);
                    board.UndoMove(undo);

                    if (_searchTimedOut) return minEval == int.MaxValue ? eval : minEval;

                    if (eval < minEval) minEval = eval;
                    if (eval < beta) beta = eval;
                    if (beta <= alpha) break;
                }
                return minEval;
            }
        }

        /// <summary>
        /// 포획 연장 탐색(Quiescence Search): 리프 노드에서 기물 교환이 진행 중일 때
        /// 포획 수만 추가로 탐색하여 수평선 효과(Horizon Effect, 공짜 기물 헌납)를 차단합니다.
        /// </summary>
        private static int Quiescence(Board board, int qDepth, int alpha, int beta, bool isMaximizing)
        {
            int standPat = BoardEvaluator.EvaluateFast(board, PlayerSide.Han, includeCheckBonus: false);

            if (qDepth <= 0 || (_searchTimer != null && _searchTimer.ElapsedMilliseconds >= _searchBudgetMs))
                return standPat;

            if (isMaximizing)
            {
                if (standPat >= beta) return standPat;
                if (standPat > alpha) alpha = standPat;
            }
            else
            {
                if (standPat <= alpha) return standPat;
                if (standPat < beta) beta = standPat;
            }

            var side = isMaximizing ? PlayerSide.Han : PlayerSide.Cho;
            var captureMoves = GetLegalCaptureMoves(board, side);
            if (captureMoves.Count == 0)
                return standPat;

            SortMovesByMVVLVA(board, captureMoves);
            int limit = Math.Min(captureMoves.Count, 8);

            if (isMaximizing)
            {
                int best = standPat;
                for (int i = 0; i < limit; i++)
                {
                    var m = captureMoves[i];
                    var undo = board.MakeMove(m.piece, m.to);
                    int score = Quiescence(board, qDepth - 1, alpha, beta, false);
                    board.UndoMove(undo);

                    if (score > best) best = score;
                    if (score > alpha) alpha = score;
                    if (beta <= alpha) break;
                }
                return best;
            }
            else
            {
                int best = standPat;
                for (int i = 0; i < limit; i++)
                {
                    var m = captureMoves[i];
                    var undo = board.MakeMove(m.piece, m.to);
                    int score = Quiescence(board, qDepth - 1, alpha, beta, true);
                    board.UndoMove(undo);

                    if (score < best) best = score;
                    if (score < beta) beta = score;
                    if (beta <= alpha) break;
                }
                return best;
            }
        }

        private static List<(Piece piece, BoardPosition to)> GetLegalCaptureMoves(Board board, PlayerSide side)
        {
            var captures = new List<(Piece, BoardPosition)>();
            var pieces = board.GetPiecesBySide(side);
            var enemySide = side.Opposite();

            for (int i = 0; i < pieces.Count; i++)
            {
                var p = pieces[i];
                var rawMoves = MoveRuleFactory.GetValidMoves(board, p);
                for (int m = 0; m < rawMoves.Count; m++)
                {
                    var target = board.GetPieceAt(rawMoves[m]);
                    if (target != null && target.Side == enemySide)
                    {
                        if (GameRuleValidator.IsMoveLegal(board, p, rawMoves[m]))
                            captures.Add((p, rawMoves[m]));
                    }
                }
            }

            return captures;
        }

        /// <summary>
        /// MVV-LVA (포획 이득 우선) + 적 궁성 직선 조준/근접 수 우선 정렬 (클론 없는 고속 가지치기)
        /// </summary>
        private static void SortMovesByMVVLVA(Board board, List<(Piece piece, BoardPosition to)> moves)
        {
            if (moves.Count <= 1) return;

            var movingSide = moves[0].piece.Side;
            var enemyKing = board.FindKing(movingSide.Opposite());
            int ekCol = enemyKing != null ? enemyKing.Position.Col : -1;
            int ekRow = enemyKing != null ? enemyKing.Position.Row : -1;

            moves.Sort((a, b) =>
            {
                int scoreA = ComputeMoveOrderScore(board, a.piece, a.to, ekCol, ekRow);
                int scoreB = ComputeMoveOrderScore(board, b.piece, b.to, ekCol, ekRow);
                return scoreB.CompareTo(scoreA);
            });
        }

        private static int ComputeMoveOrderScore(Board board, Piece piece, BoardPosition to, int ekCol, int ekRow)
        {
            int score = 0;
            var target = board.GetPieceAt(to);
            if (target != null)
                score += BoardEvaluator.GetPieceValue(target.Type) * 10 - BoardEvaluator.GetPieceValue(piece.Type);

            // 적 왕과 같은 행/열에 서는 차/포/마/졸 수를 우선 탐색해 외통수 가지치기 속도 대폭 향상
            if (ekCol >= 0)
            {
                if ((piece.Type == PieceType.Chariot || piece.Type == PieceType.Cannon) && (to.Col == ekCol || to.Row == ekRow))
                    score += 45;
                int dist = Math.Abs(to.Col - ekCol) + Math.Abs(to.Row - ekRow);
                if (dist <= 3) score += 20;
            }

            int forward = piece.Side == PlayerSide.Han ? (piece.Position.Row - to.Row) : (to.Row - piece.Position.Row);
            score += forward;
            return score;
        }

        // ──────────────────────────────────────────────
        // 3. 상황 분석 헬퍼 (상대 패 보정 / 위협도 / 손패 / 보드 카운트)
        // ──────────────────────────────────────────────

        /// <summary>
        /// AI(한)의 턴 종료 직후 보드 상태가 플레이어(초)의 공개된 패·의도(5기물 소환 스나이핑,
        /// 방어/미방어 교환 이득 구분, 스폰 블로킹, 빌드업 차단 및 궁성 사전 방어)에 얼마나 유리/불리한지 평가합니다.
        /// 포지션 보너스(+8~+26)와 순수 교환 손실 기반 스나이핑 위험(-24~-55)을 분리 상한(Clamp) 처리해,
        /// 방어된 전진 기물의 압박은 유지하면서도 공짜 피격·불리한 교환은 정밀하게 차단합니다.
        /// </summary>
        private static int EvaluateOpponentHandBoardAdjustment(
            Board boardAfterHanTurn,
            in OpponentHandProfile opp,
            float awareness)
        {
            if (awareness <= 0f || !opp.IsValid)
                return 0;

            int posBonus = 0;
            int snipePenalty = 0;

            // 1) 초 졸(1코스트, Row 3 소환) 즉시 스나이핑 경계 — 방어 여부 및 교환 순손실 반영
            if (opp.CanSummonPawnNext)
            {
                int worstPawnSnipe = 0;
                for (int col = 0; col < BoardPosition.MaxCol; col++)
                {
                    var pRow4 = boardAfterHanTurn.GetPieceAt(new BoardPosition(col, 4));
                    if (pRow4 != null && pRow4.Side == PlayerSide.Han && pRow4.Type != PieceType.King)
                    {
                        if (boardAfterHanTurn.IsEmpty(new BoardPosition(col, 3)))
                        {
                            int pen = ComputeSnipePenaltyWithDefense(boardAfterHanTurn, pRow4, PieceType.Pawn);
                            if (pen > worstPawnSnipe) worstPawnSnipe = pen;
                        }
                    }

                    var pRow3 = boardAfterHanTurn.GetPieceAt(new BoardPosition(col, 3));
                    if (pRow3 != null && pRow3.Side == PlayerSide.Han && pRow3.Type != PieceType.King)
                    {
                        bool leftEmpty = col > 0 && boardAfterHanTurn.IsEmpty(new BoardPosition(col - 1, 3));
                        bool rightEmpty = col < BoardPosition.MaxCol - 1 && boardAfterHanTurn.IsEmpty(new BoardPosition(col + 1, 3));
                        if (leftEmpty || rightEmpty)
                        {
                            int pen = ComputeSnipePenaltyWithDefense(boardAfterHanTurn, pRow3, PieceType.Pawn);
                            if (pen > worstPawnSnipe) worstPawnSnipe = pen;
                        }
                    }
                }
                snipePenalty += worstPawnSnipe;
            }

            // 2) 초 마(2코스트, Row 0 소환) 즉시 스나이핑 경계 — 방어된 마/포 맞교환은 위축 금지, 공짜/손해 피격만 경계
            if (opp.CanSummonHorseNext)
            {
                int worstHorseSnipe = 0;
                for (int sx = 0; sx < BoardPosition.MaxCol; sx++)
                {
                    if (!boardAfterHanTurn.IsEmpty(new BoardPosition(sx, 0))) continue;

                    if (boardAfterHanTurn.IsEmpty(new BoardPosition(sx, 1)))
                    {
                        worstHorseSnipe = Math.Max(worstHorseSnipe, GetSnipePenaltyAt(boardAfterHanTurn, sx - 1, 2, PieceType.Horse));
                        worstHorseSnipe = Math.Max(worstHorseSnipe, GetSnipePenaltyAt(boardAfterHanTurn, sx + 1, 2, PieceType.Horse));
                    }
                    if (sx >= 2 && boardAfterHanTurn.IsEmpty(new BoardPosition(sx - 1, 0)))
                        worstHorseSnipe = Math.Max(worstHorseSnipe, GetSnipePenaltyAt(boardAfterHanTurn, sx - 2, 1, PieceType.Horse));
                    if (sx <= BoardPosition.MaxCol - 3 && boardAfterHanTurn.IsEmpty(new BoardPosition(sx + 1, 0)))
                        worstHorseSnipe = Math.Max(worstHorseSnipe, GetSnipePenaltyAt(boardAfterHanTurn, sx + 2, 1, PieceType.Horse));
                }
                snipePenalty += worstHorseSnipe;
            }

            // 3) 초 상(2코스트, Row 0 소환) 즉시 스나이핑 경계 — 방어 여부 및 교환 순손실 반영
            if (opp.CanSummonElephantNext)
            {
                int worstEleSnipe = 0;
                for (int sx = 0; sx < BoardPosition.MaxCol; sx++)
                {
                    if (!boardAfterHanTurn.IsEmpty(new BoardPosition(sx, 0))) continue;

                    if (boardAfterHanTurn.IsEmpty(new BoardPosition(sx, 1)))
                    {
                        if (sx >= 2 && boardAfterHanTurn.IsEmpty(new BoardPosition(sx - 1, 2)))
                            worstEleSnipe = Math.Max(worstEleSnipe, GetSnipePenaltyAt(boardAfterHanTurn, sx - 2, 3, PieceType.Elephant));
                        if (sx <= BoardPosition.MaxCol - 3 && boardAfterHanTurn.IsEmpty(new BoardPosition(sx + 1, 2)))
                            worstEleSnipe = Math.Max(worstEleSnipe, GetSnipePenaltyAt(boardAfterHanTurn, sx + 2, 3, PieceType.Elephant));
                    }
                    if (sx >= 3 && boardAfterHanTurn.IsEmpty(new BoardPosition(sx - 1, 0)) && boardAfterHanTurn.IsEmpty(new BoardPosition(sx - 2, 1)))
                        worstEleSnipe = Math.Max(worstEleSnipe, GetSnipePenaltyAt(boardAfterHanTurn, sx - 3, 2, PieceType.Elephant));
                    if (sx <= BoardPosition.MaxCol - 4 && boardAfterHanTurn.IsEmpty(new BoardPosition(sx + 1, 0)) && boardAfterHanTurn.IsEmpty(new BoardPosition(sx + 2, 1)))
                        worstEleSnipe = Math.Max(worstEleSnipe, GetSnipePenaltyAt(boardAfterHanTurn, sx + 3, 2, PieceType.Elephant));
                }
                snipePenalty += worstEleSnipe;
            }

            // 4) 초 포(4코스트, (1,2)/(7,2) 소환): 스폰 블로킹(방어된 점거 우대) & 포다리 순손실 즉사선 회피
            if (opp.CanSummonCannonNext || opp.CannonInTwoTurns)
            {
                int cannonRisk = 0;
                int[] choCannonCols = { 1, 7 };

                // 남은 초 포진지가 완전히 봉쇄되었는지 확인 (2곳 모두 점거 시 상대 손패의 4코스트 포 완전 봉인!)
                bool choCannonFullyBlocked =
                    boardAfterHanTurn.HasPieceAt(new BoardPosition(1, 2)) &&
                    boardAfterHanTurn.HasPieceAt(new BoardPosition(7, 2));

                for (int c = 0; c < choCannonCols.Length; c++)
                {
                    int col = choCannonCols[c];
                    var cPos = new BoardPosition(col, 2);
                    var occ = boardAfterHanTurn.GetPieceAt(cPos);

                    if (occ != null && occ.Side == PlayerSide.Han)
                    {
                        // 포 소환지 직접 점거(빌드업 차단):
                        // 마지막 포진지까지 완전 봉쇄하면 상대 포 카드를 완전히 묶으므로 높은 전략 보너스 부여
                        if (choCannonFullyBlocked)
                            posBonus += opp.CanSummonCannonNext ? 48 : 24;
                        else
                            posBonus += opp.CanSummonCannonNext ? 18 : 10;
                        continue;
                    }

                    if (occ != null || !opp.CanSummonCannonNext) continue;

                    Piece bridge = null;
                    for (int row = 3; row < BoardPosition.MaxRow; row++)
                    {
                        var p = boardAfterHanTurn.GetPieceAt(new BoardPosition(col, row));
                        if (p == null) continue;

                        if (bridge == null)
                        {
                            if (p.Type == PieceType.Cannon) break;
                            bridge = p;
                        }
                        else
                        {
                            if (p.Side == PlayerSide.Han && p.Type != PieceType.Cannon)
                            {
                                if (p.Type == PieceType.King)
                                    cannonRisk = Math.Max(cannonRisk, 18);
                                else
                                    cannonRisk = Math.Max(cannonRisk, ComputeSnipePenaltyWithDefense(boardAfterHanTurn, p, PieceType.Cannon));
                            }
                            break;
                        }
                    }

                    int dir = (col == 1) ? 1 : -1;
                    Piece hBridge = null;
                    for (int x = col + dir; x >= 0 && x < BoardPosition.MaxCol; x += dir)
                    {
                        var p = boardAfterHanTurn.GetPieceAt(new BoardPosition(x, 2));
                        if (p == null) continue;

                        if (hBridge == null)
                        {
                            if (p.Type == PieceType.Cannon) break;
                            hBridge = p;
                        }
                        else
                        {
                            if (p.Side == PlayerSide.Han && p.Type != PieceType.Cannon)
                            {
                                cannonRisk = Math.Max(cannonRisk, ComputeSnipePenaltyWithDefense(boardAfterHanTurn, p, PieceType.Cannon));
                            }
                            break;
                        }
                    }
                }

                snipePenalty += cannonRisk;
            }

            // 5) 초 차(6코스트, Row 0 소환) 및 비축 빌드업 대응:
            //    - 초 1선 점거(스폰 블로킹)로 빌드업 공간 축소
            //    - 수직(Col) 및 수평(Row 0) 양방향 직통 차 소환 스나이핑 순손실 경계!
            if (opp.CanSummonChariotNext || opp.IsHoardingForHeavy)
            {
                int chariotRisk = 0;
                int blockBonus = 0;

                for (int col = 0; col < BoardPosition.MaxCol; col++)
                {
                    var backPos = new BoardPosition(col, 0);
                    var occ = boardAfterHanTurn.GetPieceAt(backPos);

                    if (occ != null && occ.Side == PlayerSide.Han)
                    {
                        blockBonus += (col >= 3 && col <= 5) ? 7 : 4;
                        continue;
                    }

                    if (occ != null || !opp.CanSummonChariotNext) continue;

                    // (a) 수직(row 1..9) 첫 기물 직통 스나이핑 검사 (왕 직통 열은 소환 즉시 장군 금지로 제외)
                    for (int row = 1; row < BoardPosition.MaxRow; row++)
                    {
                        var first = boardAfterHanTurn.GetPieceAt(new BoardPosition(col, row));
                        if (first == null) continue;

                        if (first.Side == PlayerSide.Han && first.Type != PieceType.King)
                        {
                            int pen = ComputeSnipePenaltyWithDefense(boardAfterHanTurn, first, PieceType.Chariot);
                            if (pen > chariotRisk) chariotRisk = pen;
                        }
                        break;
                    }

                    // (b) 수평(Row 0 좌/우) 첫 기물 직통 스나이핑 검사!
                    //     한 기물이 초 1선(Row 0)에 올라갔을 때 옆 빈칸에 초 차 소환 후 가로 이동 포획 방지
                    for (int dir = -1; dir <= 1; dir += 2)
                    {
                        for (int x = col + dir; x >= 0 && x < BoardPosition.MaxCol; x += dir)
                        {
                            var hFirst = boardAfterHanTurn.GetPieceAt(new BoardPosition(x, 0));
                            if (hFirst == null) continue;

                            if (hFirst.Side == PlayerSide.Han && hFirst.Type != PieceType.King)
                            {
                                int pen = ComputeSnipePenaltyWithDefense(boardAfterHanTurn, hFirst, PieceType.Chariot);
                                if (pen > chariotRisk) chariotRisk = pen;
                            }
                            break;
                        }
                    }
                }

                posBonus += Math.Min(10, blockBonus);
                snipePenalty += chariotRisk;
            }

            int maxPos = awareness >= 0.95f ? 56 : (awareness >= 0.65f ? 48 : 24);
            int maxSnipe = awareness >= 0.95f ? 72 : (awareness >= 0.65f ? 62 : 32);

            int scaledPos = Math.Min(maxPos, (int)Math.Round(posBonus * awareness));
            int scaledSnipe = Math.Min(maxSnipe, (int)Math.Round(snipePenalty * awareness));
            return scaledPos - scaledSnipe;
        }

        private static int GetSnipePenaltyAt(Board board, int col, int row, PieceType attackerType)
        {
            if (col < 0 || col >= BoardPosition.MaxCol || row < 0 || row >= BoardPosition.MaxRow)
                return 0;
            var victim = board.GetPieceAt(new BoardPosition(col, row));
            if (victim == null || victim.Side != PlayerSide.Han || victim.Type == PieceType.King)
                return 0;

            return ComputeSnipePenaltyWithDefense(board, victim, attackerType);
        }

        /// <summary>
        /// 피격 대상 한 기물이 다른 아군 기물의 방어(되잡기)를 받고 있는지 여부에 따라
        /// 실제 교환 순손실(SEE) 기반 스나이핑 경계 점수를 계산합니다.
        /// - 방어됨 + 동급/상위 공격자(netLoss <= 0): 감점 0 (전진 압박 유지!)
        /// - 방어됨 + 하위 공격자(예: 1코스트 졸 -> 차): (피해자 가치 - 공격자 가치) 비례 감점
        /// - 미방어(공짜 피격): 피해자 전체 가치 비례 감점 (미끼 졸 함정은 회피하되 소환 위축 방지)
        /// </summary>
        private static int ComputeSnipePenaltyWithDefense(Board board, Piece victim, PieceType attackerType)
        {
            int victimVal = BoardEvaluator.GetPieceValue(victim.Type);
            int attackerVal = BoardEvaluator.GetPieceValue(attackerType);

            bool defended = IsSquareDefendedByHan(board, victim.Position, excludePiece: victim, incomingAttackerType: attackerType);
            if (defended)
            {
                int netLoss = victimVal - attackerVal;
                if (netLoss <= 0)
                    return 0; // 동급 맞교환 또는 오히려 이득 교환 -> 위축 없이 압박 유지!

                // 방어된 상태라도 하위 기물(졸 18)에 상위 기물(차 145 / 포 78 / 마 52)을 내주면 큰 손해
                return Math.Min(58, (int)Math.Round(netLoss * 0.45));
            }
            else
            {
                // 아군 방어가 전혀 없는 공짜 피격(Hanging)
                if (victim.Type == PieceType.Pawn)
                    return 7;
                return Math.Min(72, (int)Math.Round(victimVal * 0.50));
            }
        }

        /// <summary>
        /// 제로-할당(Zero-Allocation) 고속 기하 판정으로 targetPos가 다른 한(AI) 기물에 의해
        /// 되잡기(방어) 가능한지 검사합니다. 포의 '포는 포를 잡을 수 없음' 규칙까지 정확히 반영합니다.
        /// </summary>
        private static bool IsSquareDefendedByHan(Board board, BoardPosition target, Piece excludePiece, PieceType incomingAttackerType)
        {
            var hanPieces = board.GetPiecesBySide(PlayerSide.Han);
            for (int i = 0; i < hanPieces.Count; i++)
            {
                var def = hanPieces[i];
                if (def == excludePiece) continue;

                var dp = def.Position;
                int dc = target.Col - dp.Col;
                int dr = target.Row - dp.Row;
                int adc = Math.Abs(dc);
                int adr = Math.Abs(dr);

                switch (def.Type)
                {
                    case PieceType.Chariot:
                        if ((dc == 0 || dr == 0) && CountBetweenOrthogonal(board, dp, target) == 0)
                            return true;
                        break;

                    case PieceType.Cannon:
                        // 포는 상대 포를 되잡을 수 없음!
                        if (incomingAttackerType == PieceType.Cannon) break;
                        if ((dc == 0 || dr == 0) && HasSingleNonCannonBridge(board, dp, target))
                            return true;
                        break;

                    case PieceType.Horse:
                        if (adc == 1 && adr == 2)
                        {
                            var leg = new BoardPosition(dp.Col, dp.Row + (dr > 0 ? 1 : -1));
                            if (board.IsEmpty(leg)) return true;
                        }
                        else if (adc == 2 && adr == 1)
                        {
                            var leg = new BoardPosition(dp.Col + (dc > 0 ? 1 : -1), dp.Row);
                            if (board.IsEmpty(leg)) return true;
                        }
                        break;

                    case PieceType.Elephant:
                        if (adc == 2 && adr == 3)
                        {
                            int sgnC = dc > 0 ? 1 : -1;
                            int sgnR = dr > 0 ? 1 : -1;
                            if (board.IsEmpty(new BoardPosition(dp.Col, dp.Row + sgnR)) &&
                                board.IsEmpty(new BoardPosition(dp.Col + sgnC, dp.Row + sgnR * 2)))
                                return true;
                        }
                        else if (adc == 3 && adr == 2)
                        {
                            int sgnC = dc > 0 ? 1 : -1;
                            int sgnR = dr > 0 ? 1 : -1;
                            if (board.IsEmpty(new BoardPosition(dp.Col + sgnC, dp.Row)) &&
                                board.IsEmpty(new BoardPosition(dp.Col + sgnC * 2, dp.Row + sgnR)))
                                return true;
                        }
                        break;

                    case PieceType.Pawn:
                        // 한 졸은 전진(dr == -1, dc == 0) 또는 좌우(dr == 0, adc == 1)로 방어 가능
                        if ((dr == -1 && dc == 0) || (dr == 0 && adc == 1))
                            return true;
                        break;

                    case PieceType.Advisor:
                    case PieceType.King:
                        // 한 궁성(Col 3..5, Row 7..9) 내부 인접 방어
                        if (target.Col >= 3 && target.Col <= 5 && target.Row >= 7 && target.Row <= 9)
                        {
                            if (adc + adr == 1) return true;
                            if (adc == 1 && adr == 1)
                            {
                                bool isCenter = (dp.Col == 4 && dp.Row == 8) || (target.Col == 4 && target.Row == 8);
                                if (isCenter) return true;
                            }
                        }
                        break;
                }
            }
            return false;
        }

        /// <summary>
        /// 제로-할당 고속 기하 판정으로 target 칸이 플레이어(초) 기물의 공격(되잡기) 사정권에 있는지 검사합니다.
        /// 차(車)의 무리한 기물 교환 억제 및 안전한 전진 공격 판정에 사용됩니다.
        /// </summary>
        private static bool IsSquareAttackedByCho(Board board, BoardPosition target, PieceType targetPieceType)
        {
            var choPieces = board.GetPiecesBySide(PlayerSide.Cho);
            for (int i = 0; i < choPieces.Count; i++)
            {
                var atk = choPieces[i];
                var ap = atk.Position;
                int dc = target.Col - ap.Col;
                int dr = target.Row - ap.Row;
                int adc = Math.Abs(dc);
                int adr = Math.Abs(dr);

                switch (atk.Type)
                {
                    case PieceType.Chariot:
                        if ((dc == 0 || dr == 0) && CountBetweenOrthogonal(board, ap, target) == 0)
                            return true;
                        break;

                    case PieceType.Cannon:
                        if (targetPieceType == PieceType.Cannon) break;
                        if ((dc == 0 || dr == 0) && HasSingleNonCannonBridge(board, ap, target))
                            return true;
                        break;

                    case PieceType.Horse:
                        if (adc == 1 && adr == 2)
                        {
                            var leg = new BoardPosition(ap.Col, ap.Row + (dr > 0 ? 1 : -1));
                            if (board.IsEmpty(leg)) return true;
                        }
                        else if (adc == 2 && adr == 1)
                        {
                            var leg = new BoardPosition(ap.Col + (dc > 0 ? 1 : -1), ap.Row);
                            if (board.IsEmpty(leg)) return true;
                        }
                        break;

                    case PieceType.Elephant:
                        if (adc == 2 && adr == 3)
                        {
                            int sgnC = dc > 0 ? 1 : -1;
                            int sgnR = dr > 0 ? 1 : -1;
                            if (board.IsEmpty(new BoardPosition(ap.Col, ap.Row + sgnR)) &&
                                board.IsEmpty(new BoardPosition(ap.Col + sgnC, ap.Row + sgnR * 2)))
                                return true;
                        }
                        else if (adc == 3 && adr == 2)
                        {
                            int sgnC = dc > 0 ? 1 : -1;
                            int sgnR = dr > 0 ? 1 : -1;
                            if (board.IsEmpty(new BoardPosition(ap.Col + sgnC, ap.Row)) &&
                                board.IsEmpty(new BoardPosition(ap.Col + sgnC * 2, ap.Row + sgnR)))
                                return true;
                        }
                        break;

                    case PieceType.Pawn:
                        // 초 졸은 전진(dr == +1, dc == 0) 또는 좌우(dr == 0, adc == 1)로 공격 가능
                        if ((dr == 1 && dc == 0) || (dr == 0 && adc == 1))
                            return true;
                        break;

                    case PieceType.Advisor:
                    case PieceType.King:
                        // 초 궁성(Col 3..5, Row 0..2) 내부 인접 공격
                        if (target.Col >= 3 && target.Col <= 5 && target.Row >= 0 && target.Row <= 2)
                        {
                            if (adc + adr == 1) return true;
                            if (adc == 1 && adr == 1)
                            {
                                bool isCenter = (ap.Col == 4 && ap.Row == 1) || (target.Col == 4 && target.Row == 1);
                                if (isCenter) return true;
                            }
                        }
                        break;
                }
            }
            return false;
        }

        private static int CountBetweenOrthogonal(Board board, BoardPosition a, BoardPosition b)
        {
            int count = 0;
            if (a.Col == b.Col)
            {
                int minR = Math.Min(a.Row, b.Row);
                int maxR = Math.Max(a.Row, b.Row);
                for (int r = minR + 1; r < maxR; r++)
                    if (board.HasPieceAt(new BoardPosition(a.Col, r))) count++;
            }
            else if (a.Row == b.Row)
            {
                int minC = Math.Min(a.Col, b.Col);
                int maxC = Math.Max(a.Col, b.Col);
                for (int c = minC + 1; c < maxC; c++)
                    if (board.HasPieceAt(new BoardPosition(c, a.Row))) count++;
            }
            return count;
        }

        private static bool HasSingleNonCannonBridge(Board board, BoardPosition a, BoardPosition b)
        {
            int count = 0;
            if (a.Col == b.Col)
            {
                int minR = Math.Min(a.Row, b.Row);
                int maxR = Math.Max(a.Row, b.Row);
                for (int r = minR + 1; r < maxR; r++)
                {
                    var p = board.GetPieceAt(new BoardPosition(a.Col, r));
                    if (p != null)
                    {
                        if (p.Type == PieceType.Cannon) return false;
                        count++;
                        if (count > 1) return false;
                    }
                }
            }
            else if (a.Row == b.Row)
            {
                int minC = Math.Min(a.Col, b.Col);
                int maxC = Math.Max(a.Col, b.Col);
                for (int c = minC + 1; c < maxC; c++)
                {
                    var p = board.GetPieceAt(new BoardPosition(c, a.Row));
                    if (p != null)
                    {
                        if (p.Type == PieceType.Cannon) return false;
                        count++;
                        if (count > 1) return false;
                    }
                }
            }
            return count == 1;
        }

        /// <summary>
        /// 소환 직후 아직 초기 소환선(한: 1선 Row 9 또는 졸 4선 Row 6)에 머물러 있는 미전개 전투 기물 수를 반환합니다.
        /// </summary>
        private static int CountUndevelopedPieces(Board board, PlayerSide side)
        {
            int count = 0;
            int backRow = (side == PlayerSide.Han) ? 9 : 0;
            int pawnRow = (side == PlayerSide.Han) ? 6 : 3;
            var pieces = board.GetPiecesBySide(side);

            for (int i = 0; i < pieces.Count; i++)
            {
                var p = pieces[i];
                if (p.Type == PieceType.Chariot || p.Type == PieceType.Horse || p.Type == PieceType.Elephant)
                {
                    if (p.Position.Row == backRow) count++;
                }
                else if (p.Type == PieceType.Pawn)
                {
                    if (p.Position.Row == pawnRow) count++;
                }
            }
            return count;
        }

        /// <summary>
        /// 한(AI) 진영의 수비 긴급도를 0(여유/빌드업) ~ 2(긴급 수비)로 평가합니다.
        /// </summary>
        private static int EvaluateDefensiveUrgency(Board board, PlayerState playerState)
        {
            if (GameRuleValidator.IsInCheck(board, PlayerSide.Han))
                return 2;

            var hanKing = board.FindKing(PlayerSide.Han);
            if (hanKing == null) return 2;

            int threatScore = 0;
            var choPieces = board.GetPiecesBySide(PlayerSide.Cho);
            for (int i = 0; i < choPieces.Count; i++)
            {
                var p = choPieces[i];
                if (p.Type == PieceType.King || p.Type == PieceType.Advisor) continue;

                int distToKing = Math.Abs(p.Position.Col - hanKing.Position.Col) +
                                 Math.Abs(p.Position.Row - hanKing.Position.Row);

                if (p.Type == PieceType.Chariot)
                {
                    threatScore += p.Position.Row >= 5 ? 4 : 2;
                    if (p.Position.Col == hanKing.Position.Col || p.Position.Row == hanKing.Position.Row)
                        threatScore += 2;
                }
                else if (p.Type == PieceType.Cannon)
                {
                    threatScore += p.Position.Row >= 4 ? 3 : 1;
                }
                else if (p.Type == PieceType.Horse || p.Type == PieceType.Elephant)
                {
                    if (p.Position.Row >= 6 || distToKing <= 4) threatScore += 3;
                    else if (p.Position.Row >= 4) threatScore += 1;
                }
                else if (p.Type == PieceType.Pawn)
                {
                    if (p.Position.Row >= 7 && Math.Abs(p.Position.Col - hanKing.Position.Col) <= 2)
                        threatScore += 2;
                }
            }

            // 플레이어가 당장 다음 턴에 차를 소환할 수 있으면 압박 가산
            if (playerState != null &&
                CountInHand(playerState.Hand, PieceType.Chariot) > 0 &&
                playerState.CurrentCost + PlayerState.TurnCostGain >= PieceType.Chariot.GetCost())
            {
                threatScore += 1;
            }

            // 아군 전투 기물이 많으면 압박 상쇄
            int hanPower = board.GetTotalPieceCost(PlayerSide.Han);
            if (hanPower >= 6) threatScore -= 2;
            else if (hanPower >= 4) threatScore -= 1;

            if (threatScore >= 5) return 2;
            if (threatScore >= 2) return 1;
            return 0;
        }

        private static bool HasAnyAffordableCard(Board board, PlayerState state)
        {
            for (int i = 0; i < state.Hand.Count; i++)
            {
                if (state.CanSummon(board, state.Hand[i]))
                    return true;
            }
            return false;
        }

        private static int CountInHand(List<PieceType> hand, PieceType type)
        {
            int count = 0;
            for (int i = 0; i < hand.Count; i++)
            {
                if (hand[i] == type) count++;
            }
            return count;
        }

        private static int FindFirstInHand(List<PieceType> hand, PieceType type)
        {
            for (int i = 0; i < hand.Count; i++)
            {
                if (hand[i] == type) return i;
            }
            return -1;
        }

        private static int CountPieceType(Board board, PlayerSide side, PieceType type)
        {
            int count = 0;
            var pieces = board.GetPiecesBySide(side);
            for (int i = 0; i < pieces.Count; i++)
            {
                if (pieces[i].Type == type) count++;
            }
            return count;
        }

        private static int CountCombatPieces(Board board, PlayerSide side)
        {
            int count = 0;
            var pieces = board.GetPiecesBySide(side);
            for (int i = 0; i < pieces.Count; i++)
            {
                if (pieces[i].Type != PieceType.King && pieces[i].Type != PieceType.Advisor)
                    count++;
            }
            return count;
        }
    }
}
