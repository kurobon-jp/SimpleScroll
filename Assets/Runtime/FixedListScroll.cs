using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace SimpleScroll
{
    public class FixedListScroll : BaseScroll<IDataSource>
    {
        [SerializeField] private float _cellSize = 100f;
        [SerializeField] private float _space;
        [SerializeField] private ContentPadding _contentPadding;


        private float CellStride => _cellSize + _space;

        public float CellSize
        {
            get => _cellSize;
            set
            {
                _cellSize = value;
                SetDirty();
            }
        }

        public float Space
        {
            get => _space;
            set
            {
                _space = value;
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
            return Mathf.Max(0f, CellStride * dataCount - ViewportSize - _space + _contentPadding.Size);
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
            var stride = CellStride;
            var padding = _contentPadding.Start;
            var scrollPosition = Scroller.ScrollPosition;
            Content.SetLocalPosition(scrollPosition, axis);
            var offset = ScrollOffset - padding;
            var start = Mathf.Max(0, Mathf.FloorToInt(offset / stride));
            var end = Mathf.Clamp(Mathf.FloorToInt((offset + ViewportSize) / stride), start,
                dataCount - 1);
            CellViewPool.ReleaseOutOfRange(start, end);
            visibleRange = new Range(start, end);
            for (var i = start; i <= end; i++)
            {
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

                var pos = GetCellPosition(i * stride + padding, _cellSize);
                cell.SetCellPosition(pos, axis);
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
            positionIndex = Mathf.Clamp(positionIndex, 0, dataCount - 1);
            var cellOffset = CellStride * positionIndex + _contentPadding.Start;
            position = GetAlignedScrollPosition(cellOffset, _cellSize, Mathf.Clamp01(anchor)) + ToScrollPosition(offset);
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
