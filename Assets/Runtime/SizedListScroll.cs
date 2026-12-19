using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace SimpleScroll
{
    public class SizedListScroll : BaseScroll<ISizedDataSource>
    {
        [SerializeField] private float _space;
        [SerializeField] private ContentPadding _contentPadding;

        private float[] _offsets = Array.Empty<float>();

        public ContentPadding ContentPadding
        {
            get => _contentPadding;
            set
            {
                _contentPadding = value;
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

        protected override float GetScrollSize()
        {
            var dataCount = DataSource.GetDataCount();
            if (dataCount != _offsets.Length)
            {
                Array.Resize(ref _offsets, dataCount);
            }

            var offset = _contentPadding.Start;
            for (var i = 0; i < dataCount; i++)
            {
                _offsets[i] = offset;
                offset += DataSource.GetCellViewSize(i);
                if (i < dataCount - 1)
                {
                    offset += _space;
                }
            }

            offset += _contentPadding.End;
            return Mathf.Max(0f, offset - ViewportSize);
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
            var scrollPosition = Scroller.ScrollPosition;
            Content.SetLocalPosition(scrollPosition, axis);
            scrollPosition = ScrollOffset;
            var start = Array.BinarySearch(_offsets, scrollPosition);
            if (start < 0)
            {
                start = Mathf.Max(~start - 1, 0);
            }

            var end = start;
            var viewportSize = ViewportSize + scrollPosition - _offsets[start];
            for (var i = start; i < dataCount; i++)
            {
                viewportSize -= DataSource.GetCellViewSize(i);
                end = i;
                if (viewportSize < 0) break;
            }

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

                var offset = _offsets[i];
                var size = DataSource.GetCellViewSize(i);
                var pos = GetCellPosition(offset, size);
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
            var size = DataSource.GetCellViewSize(positionIndex);
            position = GetAlignedScrollPosition(_offsets[positionIndex], size, anchor) + ToScrollPosition(offset);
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
