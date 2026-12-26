using UnityEngine;
using UnityEngine.UIElements;
using Janggi.Core;

namespace Janggi.UI
{
    /// <summary>
    /// Painter2D 기반 9x10 장기판 격자선 + 궁성 사선(X) + 직전 수 금빛 점선 궤적 렌더러.
    /// </summary>
    public class JanggiGridElement : VisualElement
    {
        private Color _gridColor = new Color(0.075f, 0.2f, 0.294f, 0.68f);
        private float _lineWidth = 2.2f;
        private BoardPosition? _trailFrom;
        private BoardPosition? _trailTo;
        private readonly Color _trailColor = new Color(0.769f, 0.545f, 0.157f, 0.92f); // #C48B28

        public JanggiGridElement()
        {
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0;
            style.top = 0;
            style.right = 0;
            style.bottom = 0;
            generateVisualContent += OnGenerateVisualContent;
        }

        public void SetGridColor(Color color)
        {
            _gridColor = color;
            MarkDirtyRepaint();
        }

        public void SetLastMoveTrail(BoardPosition? from, BoardPosition? to)
        {
            _trailFrom = from;
            _trailTo = to;
            MarkDirtyRepaint();
        }

        private Vector2 GetIntersectionPoint(int col, int row, float width, float height)
        {
            float cellW = width / BoardPosition.MaxCol;
            float cellH = height / BoardPosition.MaxRow;
            float x = (col + 0.5f) * cellW;
            float y = (BoardPosition.MaxRow - 1 - row + 0.5f) * cellH;
            return new Vector2(x, y);
        }

        private void OnGenerateVisualContent(MeshGenerationContext mgc)
        {
            var painter = mgc.painter2D;
            if (painter == null) return;

            var rect = contentRect;
            if (rect.width <= 1f || rect.height <= 1f) return;

            float w = rect.width;
            float h = rect.height;
            float scaledLineWidth = Mathf.Max(1.4f, w * 0.0028f);
            _lineWidth = scaledLineWidth;

            painter.strokeColor = _gridColor;
            painter.lineWidth = _lineWidth;
            painter.lineCap = LineCap.Butt;

            // 1. 가로선 10줄 (row 0..9)
            painter.BeginPath();
            for (int row = 0; row < BoardPosition.MaxRow; row++)
            {
                Vector2 p0 = GetIntersectionPoint(0, row, w, h);
                Vector2 p1 = GetIntersectionPoint(BoardPosition.MaxCol - 1, row, w, h);
                painter.MoveTo(p0);
                painter.LineTo(p1);
            }

            // 2. 세로선 9줄 (col 0..8)
            for (int col = 0; col < BoardPosition.MaxCol; col++)
            {
                Vector2 p0 = GetIntersectionPoint(col, BoardPosition.MaxRow - 1, w, h);
                Vector2 p1 = GetIntersectionPoint(col, 0, w, h);
                painter.MoveTo(p0);
                painter.LineTo(p1);
            }

            // 3. 상단 궁성(漢) 대각선 X: (3,9)-(5,7) & (5,9)-(3,7)
            painter.MoveTo(GetIntersectionPoint(3, 9, w, h));
            painter.LineTo(GetIntersectionPoint(5, 7, w, h));
            painter.MoveTo(GetIntersectionPoint(5, 9, w, h));
            painter.LineTo(GetIntersectionPoint(3, 7, w, h));

            // 4. 하단 궁성(楚) 대각선 X: (3,2)-(5,0) & (5,2)-(3,0)
            painter.MoveTo(GetIntersectionPoint(3, 2, w, h));
            painter.LineTo(GetIntersectionPoint(5, 0, w, h));
            painter.MoveTo(GetIntersectionPoint(5, 2, w, h));
            painter.LineTo(GetIntersectionPoint(3, 0, w, h));
            painter.Stroke();

            // 5. 직전 수 금빛 점선 궤적 (from -> to)
            if (_trailFrom.HasValue && _trailTo.HasValue && !_trailFrom.Value.Equals(_trailTo.Value))
            {
                Vector2 start = GetIntersectionPoint(_trailFrom.Value.Col, _trailFrom.Value.Row, w, h);
                Vector2 end = GetIntersectionPoint(_trailTo.Value.Col, _trailTo.Value.Row, w, h);
                DrawDashedLine(painter, start, end, _trailColor, Mathf.Max(2.6f, w * 0.0055f), Mathf.Max(8f, w * 0.015f), Mathf.Max(6f, w * 0.011f));
            }
        }

        private static void DrawDashedLine(Painter2D painter, Vector2 start, Vector2 end, Color color, float width, float dashLen, float gapLen)
        {
            Vector2 delta = end - start;
            float totalLen = delta.magnitude;
            if (totalLen < 1f) return;

            Vector2 dir = delta / totalLen;
            painter.strokeColor = color;
            painter.lineWidth = width;
            painter.lineCap = LineCap.Round;
            painter.BeginPath();

            float dist = 0f;
            while (dist < totalLen)
            {
                float segEnd = Mathf.Min(dist + dashLen, totalLen);
                painter.MoveTo(start + dir * dist);
                painter.LineTo(start + dir * segEnd);
                dist += dashLen + gapLen;
            }
            painter.Stroke();
        }
    }
}
