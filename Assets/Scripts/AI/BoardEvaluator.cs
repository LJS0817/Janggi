using System;
using Janggi.Core;

namespace Janggi.AI
{
    /// <summary>
    /// 장기 보드 상태를 정량적으로 평가하는 엔진.
    /// 기물 가치(차>포>마>상=사>졸), 차 개방열/궁성 조준, 포 다리·궁성 압박,
    /// 왕 안전도, 스폰 블로킹을 고속 평가합니다.
    /// </summary>
    public static class BoardEvaluator
    {
        public const int CheckmateScore = 99999;
        public const int CheckBonus = 55;

        /// <summary>
        /// 기물의 기본 점수 (장기 덱빌딩 밸런스 반영)
        /// 차(145) > 포(78) > 마(52) > 상(34) > 사(30) > 졸(18)
        /// </summary>
        public static int GetPieceValue(PieceType type)
        {
            switch (type)
            {
                case PieceType.King:     return 10000;
                case PieceType.Chariot:  return 165;
                case PieceType.Cannon:   return 78;
                case PieceType.Horse:    return 52;
                case PieceType.Elephant: return 34;
                case PieceType.Advisor:  return 28;
                case PieceType.Pawn:     return 18;
                default:                 return 0;
            }
        }

        /// <summary>
        /// 외통수 판정을 포함한 전체 보드 평가 (외부 단일 평가용).
        /// </summary>
        public static int Evaluate(Board board, PlayerSide forSide)
        {
            var oppositeSide = forSide.Opposite();

            if (GameRuleValidator.IsCheckmate(board, oppositeSide))
                return CheckmateScore;

            if (GameRuleValidator.IsCheckmate(board, forSide))
                return -CheckmateScore;

            return EvaluateFast(board, forSide, includeCheckBonus: true);
        }

        /// <summary>
        /// 탐색 리프 노드용 고속 평가 (IsCheckmate 전체 합법수 생성을 생략하여 10~20배 빠름).
        /// </summary>
        public static int EvaluateFast(Board board, PlayerSide forSide, bool includeCheckBonus = false)
        {
            var oppositeSide = forSide.Opposite();
            var myKing = board.FindKing(forSide);
            var enemyKing = board.FindKing(oppositeSide);

            if (enemyKing == null) return CheckmateScore;
            if (myKing == null) return -CheckmateScore;

            int score = 0;
            int myMaterial = 0;
            int enemyMaterial = 0;
            var allPieces = board.GetAllPieces();

            for (int i = 0; i < allPieces.Count; i++)
            {
                var piece = allPieces[i];
                var targetKing = piece.Side == forSide ? enemyKing : myKing;
                int baseVal = GetPieceValue(piece.Type);
                int pieceScore = baseVal + GetPositionBonus(board, piece, targetKing);

                if (piece.Side == forSide)
                {
                    score += pieceScore;
                    if (piece.Type != PieceType.King) myMaterial += baseVal;
                }
                else
                {
                    score -= pieceScore;
                    if (piece.Type != PieceType.King) enemyMaterial += baseVal;
                }
            }

            // 궁성 주변 적 위협 밀집도 (공격적 과감함 강화: 적 궁성 압박에 1.30배 가중)
            score -= EvaluateKingDanger(board, myKing, oppositeSide);
            score += (int)Math.Round(EvaluateKingDanger(board, enemyKing, forSide) * 1.30);

            // 우세 시 종반 마무리 압박(Mop-up Evaluation):
            // 소폭 우세(+50 이상)부터 적극적인 궁성 압박을 유도합니다.
            int materialDiff = myMaterial - enemyMaterial;
            if (materialDiff >= 50)
            {
                score += EvaluateMopUpPressure(allPieces, forSide, enemyKing, materialDiff);
            }
            else if (materialDiff <= -50)
            {
                score -= EvaluateMopUpPressure(allPieces, oppositeSide, myKing, -materialDiff);
            }

            if (includeCheckBonus)
            {
                if (GameRuleValidator.IsInCheck(board, oppositeSide))
                    score += CheckBonus;
                if (GameRuleValidator.IsInCheck(board, forSide))
                    score -= CheckBonus;
            }

            return score;
        }

        /// <summary>
        /// 제로-할당(Zero-Allocation) 종반 마무리 압박 평가.
        /// 공격 기물 2기 이상 + 기물 우세(+160 이상)일 때만 작동하며, 최대 48점 상한으로
        /// 일반 전술·스폰 블로킹·스나이핑 경계를 방해하지 않고 우세 국면을 외통수로 유도합니다.
        /// </summary>
        private static int EvaluateMopUpPressure(System.Collections.Generic.List<Piece> allPieces, PlayerSide winningSide, Piece losingKing, int advantage)
        {
            if (losingKing == null) return 0;

            int pressure = 0;
            int attackerCount = 0;
            var kp = losingKing.Position;

            for (int i = 0; i < allPieces.Count; i++)
            {
                var p = allPieces[i];
                if (p.Side != winningSide) continue;
                if (p.Type == PieceType.King || p.Type == PieceType.Advisor) continue;

                attackerCount++;
                int dCol = Math.Abs(p.Position.Col - kp.Col);
                int dRow = Math.Abs(p.Position.Row - kp.Row);
                int dist = dCol + dRow;

                switch (p.Type)
                {
                    case PieceType.Chariot:
                        pressure += Math.Max(0, 10 - dist);
                        if (dRow <= 1 || dCol <= 1) pressure += 4;
                        break;
                    case PieceType.Cannon:
                    case PieceType.Horse:
                        pressure += Math.Max(0, 9 - dist);
                        break;
                    case PieceType.Elephant:
                    case PieceType.Pawn:
                        pressure += Math.Max(0, 7 - dist) / 2;
                        break;
                }
            }

            // 단독 1기만으로는 외통수 몰이가 불완전하므로 2기 이상 공격 기물 보유 시에만 발동
            if (attackerCount < 2) return 0;

            int backRow = (losingKing.Side == PlayerSide.Cho) ? 0 : 9;
            if (kp.Row == backRow) pressure += 8;
            if (kp.Col == 3 || kp.Col == 5) pressure += 4;

            double scale = Math.Min(1.5, advantage / 180.0);
            int total = (int)Math.Round(pressure * scale);
            return Math.Min(48, total);
        }

        /// <summary>
        /// 왕 주변 3칸 이내 적 공격 기물들의 압박도를 계산합니다.
        /// </summary>
        private static int EvaluateKingDanger(Board board, Piece king, PlayerSide attackerSide)
        {
            if (king == null) return 0;

            int danger = 0;
            int nearbyAttackers = 0;
            var kp = king.Position;
            var attackers = board.GetPiecesBySide(attackerSide);

            for (int i = 0; i < attackers.Count; i++)
            {
                var atk = attackers[i];
                if (atk.Type == PieceType.King || atk.Type == PieceType.Advisor) continue;

                int dist = Math.Abs(atk.Position.Col - kp.Col) + Math.Abs(atk.Position.Row - kp.Row);
                switch (atk.Type)
                {
                    case PieceType.Chariot:
                        if (atk.Position.Col == kp.Col || atk.Position.Row == kp.Row)
                        {
                            int blockers = CountPiecesBetween(board, atk.Position, kp);
                            if (blockers == 0) danger += 36;
                            else if (blockers == 1) danger += 18;
                        }
                        if (dist <= 4) { danger += 16; nearbyAttackers++; }
                        break;

                    case PieceType.Cannon:
                        if (atk.Position.Col == kp.Col || atk.Position.Row == kp.Row)
                        {
                            int blockers = CountPiecesBetween(board, atk.Position, kp);
                            if (blockers == 1) danger += 32; // 포다리 1개 = 즉시 장군 위협선
                            else if (blockers == 2) danger += 12;
                        }
                        if (dist <= 5) { danger += 10; nearbyAttackers++; }
                        break;

                    case PieceType.Horse:
                        if (dist <= 3) { danger += 18; nearbyAttackers++; }
                        else if (dist <= 4) danger += 8;
                        break;

                    case PieceType.Elephant:
                        if (dist <= 4) { danger += 10; nearbyAttackers++; }
                        break;

                    case PieceType.Pawn:
                        if (dist <= 2) { danger += 14; nearbyAttackers++; }
                        break;
                }
            }

            // 다중 공격 기물이 동시에 궁성을 압박할 때 시너지 가중치
            if (nearbyAttackers >= 2)
                danger += nearbyAttackers * 12;

            return danger;
        }

        private static bool IsOwnKingBetween(Board board, BoardPosition a, BoardPosition b, PlayerSide side)
        {
            var king = board.FindKing(side);
            if (king == null) return false;
            var k = king.Position;
            if (a.Col == b.Col && k.Col == a.Col)
                return k.Row > Math.Min(a.Row, b.Row) && k.Row < Math.Max(a.Row, b.Row);
            if (a.Row == b.Row && k.Row == a.Row)
                return k.Col > Math.Min(a.Col, b.Col) && k.Col < Math.Max(a.Col, b.Col);
            return false;
        }

        private static int CountPiecesBetween(Board board, BoardPosition a, BoardPosition b)
        {
            int count = 0;
            if (a.Col == b.Col)
            {
                int minR = Math.Min(a.Row, b.Row);
                int maxR = Math.Max(a.Row, b.Row);
                for (int r = minR + 1; r < maxR; r++)
                {
                    if (board.HasPieceAt(new BoardPosition(a.Col, r))) count++;
                }
            }
            else if (a.Row == b.Row)
            {
                int minC = Math.Min(a.Col, b.Col);
                int maxC = Math.Max(a.Col, b.Col);
                for (int c = minC + 1; c < maxC; c++)
                {
                    if (board.HasPieceAt(new BoardPosition(c, a.Row))) count++;
                }
            }
            return count;
        }

        /// <summary>
        /// 기물의 위치 및 방어/공격 상태에 따른 전술적 보너스 점수를 계산합니다.
        /// </summary>
        private static int GetPositionBonus(Board board, Piece piece, Piece enemyKing)
        {
            int bonus = 0;
            var pos = piece.Position;
            bool isHan = piece.Side == PlayerSide.Han;

            // 1. 궁성 내 수비력 평가 (초반 왕/사 무의미 이동 유인을 낮추기 위해 보너스 절제)
            if (piece.Type == PieceType.King)
            {
                int idealRow = isHan ? 8 : 1;
                if (pos.Col == 4 && pos.Row == idealRow) bonus += 4;
                else if (pos.Row == (isHan ? 9 : 0)) bonus += 2;

                int advisorDefenders = 0;
                var myPieces = board.GetPiecesBySide(piece.Side);
                for (int i = 0; i < myPieces.Count; i++)
                {
                    var p = myPieces[i];
                    if (p.Type == PieceType.Advisor &&
                        Math.Abs(p.Position.Col - pos.Col) <= 1 &&
                        Math.Abs(p.Position.Row - pos.Row) <= 1)
                    {
                        advisorDefenders++;
                    }
                }
                bonus += advisorDefenders * 4;
                return bonus;
            }

            if (piece.Type == PieceType.Advisor)
            {
                int centerRow = isHan ? 8 : 1;
                if (pos.Col >= 3 && pos.Col <= 5 && Math.Abs(pos.Row - centerRow) <= 1)
                    bonus += 2;
                return bonus;
            }

            // 2. 공격 기물 위치 평가
            // 자기 궁성(3x3) 안의 공격 기물은 왕/사의 행마·피난처를 막고 기동성도 낮으므로
            // 중앙열 보너스를 주지 않고 혼잡 감점을 적용 (최후방 소환 시 왕 바로 뒤/옆 편향 방지)
            bool inOwnPalace = pos.Col >= 3 && pos.Col <= 5 && (isHan ? pos.Row >= 7 : pos.Row <= 2);
            if (inOwnPalace)
            {
                bonus -= 8;
            }
            else if (pos.Col >= 3 && pos.Col <= 5)
            {
                bonus += 10;
            }

            switch (piece.Type)
            {
                case PieceType.Pawn:
                    int advance = isHan ? (9 - pos.Row) : pos.Row;
                    bonus += advance * 4;
                    if (pos.Row == (isHan ? 6 : 3)) bonus -= 5; // 소환선 미전개 감점
                    // 적 궁성 근처 침투 보너스
                    if ((isHan && pos.Row <= 2 && pos.Col >= 3 && pos.Col <= 5) ||
                        (!isHan && pos.Row >= 7 && pos.Col >= 3 && pos.Col <= 5))
                    {
                        bonus += 18;
                    }
                    break;

                case PieceType.Horse:
                    // 마는 중앙 진출 및 적 궁성 3~4칸 거리에서 매우 강력
                    if (pos.Row >= 3 && pos.Row <= 6) bonus += 18;
                    else if ((isHan && pos.Row >= 7 && pos.Row <= 8) || (!isHan && pos.Row >= 1 && pos.Row <= 2)) bonus += 6;
                    if ((isHan && pos.Row <= 3) || (!isHan && pos.Row >= 6)) bonus += 20;
                    if (pos.Col == 0 || pos.Col == 8) bonus -= 7;
                    if (pos.Row == (isHan ? 9 : 0)) bonus -= 14; // 최후방 미전개 정체 감점 강화
                    break;

                case PieceType.Elephant:
                    if (pos.Row >= 3 && pos.Row <= 6) bonus += 12;
                    else if ((isHan && pos.Row >= 7 && pos.Row <= 8) || (!isHan && pos.Row >= 1 && pos.Row <= 2)) bonus += 5;
                    if (pos.Col == 0 || pos.Col == 8) bonus -= 6;
                    if (pos.Row == (isHan ? 9 : 0)) bonus -= 10; // 최후방 미전개 정체 감점 강화
                    break;

                case PieceType.Chariot:
                    // 차는 적 진영 침투 + 개방된 열 장악 + 적 왕과 같은 행/열 압박이 핵심
                    if ((isHan && pos.Row <= 3) || (!isHan && pos.Row >= 6))
                        bonus += 36;
                    else if (pos.Row >= 4 && pos.Row <= 5)
                        bonus += 22;

                    // 최후방 구석 정체 감점 (적극 전개 유도)
                    if (pos.Row == (isHan ? 9 : 0))
                        bonus -= 16;

                    // 실제 개방열 검사: 전진 방향(적 진영 쪽)에 아군 기물이 하나라도 막고 있으면 개방열 아님
                    // (자기 왕 바로 뒤에 선 차를 '개방열'로 오판하던 문제 수정)
                    bool openFile = true;
                    int fwd = isHan ? -1 : 1;
                    for (int r = pos.Row + fwd; r >= 0 && r < BoardPosition.MaxRow; r += fwd)
                    {
                        var p = board.GetPieceAt(new BoardPosition(pos.Col, r));
                        if (p != null && p.Side == piece.Side)
                        {
                            openFile = false;
                            break;
                        }
                    }
                    if (openFile) bonus += 16;

                    // 적 왕과 같은 열 또는 행 조준 보너스 (사이에 낀 기물이 1개 이하일 때만 실질 압박으로 인정)
                    // 단, 그 1개가 자기 왕이면 조준이 아니라 자기 왕 뒤에 숨은 것이므로 제외
                    if (enemyKing != null && (pos.Col == enemyKing.Position.Col || pos.Row == enemyKing.Position.Row) &&
                        CountPiecesBetween(board, pos, enemyKing.Position) <= 1 &&
                        !IsOwnKingBetween(board, pos, enemyKing.Position, piece.Side))
                        bonus += 20;
                    break;

                case PieceType.Cannon:
                    // 포는 중앙열(3~5) 및 적 궁성 직선 조준 시 가치 급상승
                    if (pos.Col >= 3 && pos.Col <= 5) bonus += 18;
                    if (enemyKing != null && (pos.Col == enemyKing.Position.Col || pos.Row == enemyKing.Position.Row))
                    {
                        int between = CountPiecesBetween(board, pos, enemyKing.Position);
                        if (between == 1) bonus += 30; // 다리 1개 확보 = 즉시 장군 위협
                        else if (between == 0) bonus += 10;
                    }
                    if ((isHan && pos.Row >= 5 && pos.Row <= 7) || (!isHan && pos.Row >= 2 && pos.Row <= 4))
                        bonus += 6;
                    break;
            }

            // 상대 핵심 소환 구역 점거(스폰 블로킹) 보너스 (기물 가치에 맞춰 차등: 차/포를 적 졸 소환선에 무리하게 세우지 않음)
            bonus += GetSpawnBlockingBonus(piece);

            return bonus;
        }

        private static int GetSpawnBlockingBonus(Piece piece)
        {
            var pos = piece.Position;
            if (piece.Side == PlayerSide.Han)
            {
                // 초 포진지(2곳뿐) 점거는 매우 높은 가치
                if (pos == new BoardPosition(1, 2) || pos == new BoardPosition(7, 2)) return 18;
                // 초 1선(차/마/상 소환선) 점거
                if (pos.Row == 0) return 10;
                // 초 4선(졸 소환선): 차/포를 세우면 1코스트 졸 스나이핑에 취약하므로 저가 기물에만 소폭 가산
                if (pos.Row == 3 && piece.Type != PieceType.Chariot && piece.Type != PieceType.Cannon) return 5;
            }
            else
            {
                if (pos == new BoardPosition(1, 7) || pos == new BoardPosition(7, 7)) return 18;
                if (pos.Row == 9) return 10;
                if (pos.Row == 6 && piece.Type != PieceType.Chariot && piece.Type != PieceType.Cannon) return 5;
            }
            return 0;
        }

        /// <summary>
        /// 해당 기물이 상대방의 핵심 소환 구역(4선, 1선, 포진지)을 점거(스폰 블로킹)하고 있는지 판정합니다.
        /// </summary>
        public static bool IsBlockingOpponentSpawn(Piece piece)
        {
            var pos = piece.Position;
            if (piece.Side == PlayerSide.Han)
            {
                if (pos.Row == 3) return true; // 초의 졸 소환선 (4선)
                if (pos.Row == 0) return true; // 초의 차/마/상 소환선 (1선)
                if (pos == new BoardPosition(1, 2) || pos == new BoardPosition(7, 2)) return true; // 초 포진지
            }
            else
            {
                if (pos.Row == 6) return true; // 한의 졸 소환선 (6선)
                if (pos.Row == 9) return true; // 한의 차/마/상 소환선 (9선)
                if (pos == new BoardPosition(1, 7) || pos == new BoardPosition(7, 7)) return true; // 한 포진지
            }

            return false;
        }
    }
}
