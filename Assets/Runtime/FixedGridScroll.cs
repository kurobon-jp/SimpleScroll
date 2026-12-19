using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace SimpleScroll
{
    public class FixedGridScroll : BaseScroll<IDataSource>
    {
        [SerializeField] private Vector2 _cellSize = new(100f, 100f);
        [SerializeField] private Vector2 _space = new(0f, 0f);
        [SerializeField] private int _column = 3;
        [SerializeField] private ContentPadding _contentPadding;


        private Vector2 CellStride => _cellSize + _space;

        public Vector2 CellSize
        {
            get => _cellSize;
            set
            {
                _cellSize = value;
                SetDirty();
            }
        }

        public Vector2 Space
        {
            get => _space;
            set
            {
                _space = value;
                SetDirty();
            }
        }

        public int Column
        {
            get => _column;
            set
            {
                _column = value;
                SetDirty();
            }
        }

        public ContentPadding ContentPadding
        {
            get => _contentPadding;
            set
            {
                _contentPadding = value;
                SetDirty();
            }
        }

        protected override float GetScrollSize()
        {
            var dataCount = DataSource.GetDataCount();
            var axis = Scroller.Axis;
            return Mathf.Max(0f,
                       CellStride[axis] * Mathf.CeilToInt(dataCount / (float)_column) - ViewportSize - _space[axis]) +
                   _contentPadding.Size;
        }

        protected override Range Reposition(float scrollDelta, bool isResized)
        {
            var visibleRange = Range.Empty;
            var dataCount = DataSource.GetDataCount();
            if (dataCount == 0)
            {
                CellViewPool.ReleaseAll();
                return visibleRange;
            }

            var axis = Scroller.Axis;
            var rowStride = CellStride[axis];
            var colStride = CellStride[axis == 0 ? 1 : 0];
            var padding = _contentPadding.Start;
            var scrollPosition = Scroller.ScrollPosition;
            Content.SetLocalPosition(scrollPosition, axis);
            var offset = ScrollOffset - padding;
            var startRow = Mathf.Max(0, Mathf.FloorToInt(offset / rowStride));
            var endRow = Mathf.FloorToInt((offset + ViewportSize - 1) / rowStride);
            var start = startRow * _column;
            var end = Mathf.Min((endRow + 1) * _column - 1, dataCount - 1);
            CellViewPool.ReleaseOutOfRange(start, end);
            visibleRange = new Range(start, end);
            for (var row = startRow; row <= endRow; row++)
            {
                var rowPos = GetCellPosition(row * rowStride + padding, _cellSize[axis]);
                for (var col = 0; col < _column; col++)
                {
                    var i = row * _column + col;
                    if (i >= dataCount) break;
                    if (CellViewPool.TryGetVisibleCell(i, out var cell))
                    {
                        if (!isResized) continue;
                    }
                    else
                    {
                        cell = CellViewPool.Get(i, Content);
                        var go = cell.gameObject;
                        go.SetActive(true);
                        DataSource.SetData(i, go);
                    }

                    var colPos = colStride * col - colStride * (_column - 1) * 0.5f;
                    cell.SetCellPosition(
                        axis == 0 ? new Vector2(rowPos, ToScrollPosition(colPos)) : new Vector2(colPos, rowPos));
                }
            }

            return visibleRange;
        }

        public void SetPositionIndex(int positionIndex, float anchor = 0.5f, float offset = 0f, float duration = 0.3f, ScrollEase easing = ScrollEase.OutCubic)
        {
            if (DataSource == null) return;
            ScrollEasing.Validate(duration, easing, offset);
            if (TryGetIndexPosition(positionIndex, anchor, offset, out var position))
                SetScrollPosition(position, duration, easing);
        }

        public Task SetPositionIndexAsync(int positionIndex, float anchor = 0.5f, float offset = 0f,
            float duration = 0.3f, ScrollEase easing = ScrollEase.OutCubic, CancellationToken cancellationToken = default)
        {
            if (cancellationToken.IsCancellationRequested) return Task.FromCanceled(cancellationToken);
            ScrollEasing.Validate(duration, easing, offset);
            if (!TryGetIndexPosition(positionIndex, anchor, offset, out var position)) return Task.CompletedTask;
            return MoveToPositionAsync(position, duration, easing, cancellationToken);
        }

        private bool TryGetIndexPosition(int positionIndex, float anchor, float offset, out float position)
        {
            position = 0f;
            if (DataSource == null) return false;
            EnsureLayout();
            var dataCount = DataSource.GetDataCount();
            if (dataCount == 0) return false;
            var axis = Scroller.Axis;
            var rowStride = CellStride[axis];
            positionIndex = Mathf.Clamp(positionIndex, 0, dataCount - 1) / _column;
            var cellOffset = rowStride * positionIndex + _contentPadding.Start;
            position = GetAlignedScrollPosition(cellOffset, _cellSize[axis], Mathf.Clamp01(anchor)) + ToScrollPosition(offset);
            return true;
        }

        public void SetScrollPosition(float position, float duration = 0.3f, ScrollEase easing = ScrollEase.OutCubic)
        {
            if (DataSource == null) return;
            MoveToPosition(position, duration, easing);
        }

        [Obsolete("Use duration: 0f for an immediate move, or specify a positive duration and easing.")]
        public void SetPositionIndex(int positionIndex, float anchor, bool smooth)
            => SetPositionIndex(positionIndex, anchor, duration: smooth ? 0.3f : 0f);

        [Obsolete("Use duration: 0f for an immediate move, or specify a positive duration and easing.")]
        public void SetPositionIndex(int positionIndex, bool smooth)
            => SetPositionIndex(positionIndex, duration: smooth ? 0.3f : 0f);

        [Obsolete("Use duration: 0f for an immediate move, or specify a positive duration and easing.")]
        public void SetScrollPosition(float position, bool smooth)
            => SetScrollPosition(position, smooth ? 0.3f : 0f);
    }
}
