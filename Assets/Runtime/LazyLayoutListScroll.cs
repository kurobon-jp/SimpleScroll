using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace SimpleScroll
{
    public class LazyLayoutListScroll : BaseScroll<ILazyLayoutDataSource>
    {
        [FormerlySerializedAs("_defaultCellSize")]
        [SerializeField] private float _estimatedCellSize = 100f;
        [SerializeField] private float _space;
        [SerializeField] private ContentPadding _contentPadding;

        private int _targetIndex = -1;
        private float _targetAnchor;
        private float _targetOffset;
        private float _targetDuration;
        private ScrollEase _targetEasing;
        private bool _targetStarted;
        private uint _indexRequestVersion;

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
            var contentSize = DataSource.GetTotalContentSize(_contentPadding, _estimatedCellSize, _space);
            return Mathf.Max(0f, contentSize - ViewportSize);
        }

        protected override void OnScrollInterrupted()
        {
            unchecked { _indexRequestVersion++; }
            _targetIndex = -1;
        }

        protected override bool HasPendingPositionRequest => _targetIndex >= 0;

        protected override void PrepareScroll()
        {
            if (_targetIndex >= DataSource.GetDataCount()) StopScroll();
        }

        protected override Range Reposition(float scrollDelta, bool isResized)
        {
            var visibleRange = Range.Empty;
            var dataCount = DataSource.GetDataCount();
            if (dataCount == 0)
            {
                Content.SetLocalPosition(0f, Scroller.Axis);
                CellViewPool.ReleaseAll();
                return visibleRange;
            }

            var axis = Scroller.Axis;
            var scrollPosition = ScrollOffset;

            var start = DataSource.FindDataIndex(scrollPosition);
            var end = start;
            var offset = DataSource.GetCellViewOffset(start);
            var viewportSize = ViewportSize + scrollPosition - offset;
            for (var i = start; i < dataCount; i++)
            {
                viewportSize -= DataSource.GetCellViewSize(i) + _space;
                end = i;
                if (viewportSize <= 0) break;
            }

            CellViewPool.ReleaseOutOfRange(start, end);
            // Offset navigation can leave the requested cell outside the viewport.
            // Measure it explicitly rather than completing against a cached estimate.
            if (_targetIndex >= 0 && (_targetIndex < start || _targetIndex > end))
                LayoutCell(_targetIndex, isResized, axis, 0f);
            var sizeDelta = 0f;
            for (var i = start; i <= end; i++)
            {
                sizeDelta += LayoutCell(i, isResized, axis, 0f);
                if (end != i || end >= dataCount - 1 ||
                    DataSource.GetCellViewOffset(end + 1) >= scrollPosition + ViewportSize) continue;
                end++;
            }

            if (sizeDelta != 0f && ToScrollOffset(scrollDelta) < 0f)
            {
                sizeDelta = ToScrollPosition(-sizeDelta);
                Scroller.ShiftPosition(sizeDelta);
            }

            var requestVersion = _indexRequestVersion;
            var canCompleteIndex = false;
            if (_targetIndex >= 0)
            {
                var size = DataSource.GetCellViewSize(_targetIndex);
                offset = DataSource.GetCellViewOffset(_targetIndex);
                var targetPosition = ClampPosition(GetAlignedScrollPosition(offset, size, _targetAnchor) + ToScrollPosition(_targetOffset));
                // A jump must get a layout pass at its destination before it can complete.
                var wasAtTarget = Mathf.Abs(targetPosition - Scroller.ScrollPosition) < 0.001f;
                var version = _indexRequestVersion;
                if (!_targetStarted)
                {
                    _targetStarted = true;
                    Scroller.ScrollTo(targetPosition, _targetDuration, _targetEasing);
                }
                else if (Scroller.IsSnapping) Scroller.SetTargetPosition(targetPosition);
                else Scroller.ScrollTo(targetPosition, 0f, _targetEasing);
                canCompleteIndex = version == _indexRequestVersion && wasAtTarget && Scroller.IsIdling;
            }

            scrollPosition = ScrollOffset;
            sizeDelta = 0f;
            if (start > 0 && DataSource.GetCellViewOffset(start) > scrollPosition)
            {
                do
                {
                    sizeDelta = LayoutCell(--start, isResized, axis, sizeDelta, true);
                } while (start > 0 && DataSource.GetCellViewOffset(start) + sizeDelta > scrollPosition);
            }

            var visibleStart = start;
            var visibleEnd = end;
            scrollPosition -= sizeDelta;
            if (sizeDelta != 0f)
            {
                visibleStart = DataSource.FindDataIndex(scrollPosition);
                visibleEnd = DataSource.FindDataIndex(scrollPosition + ViewportSize);
            }

            visibleRange = new Range(visibleStart, visibleEnd);
            Scroller.ShiftPosition(-sizeDelta);
            Content.SetLocalPosition(Scroller.ScrollPosition, axis);

            // Backfilling can measure more cells and change the aligned destination again.
            if (canCompleteIndex && requestVersion == _indexRequestVersion && _targetIndex >= 0 && Scroller.IsIdling)
            {
                var size = DataSource.GetCellViewSize(_targetIndex);
                offset = DataSource.GetCellViewOffset(_targetIndex);
                var target = ClampPosition(GetAlignedScrollPosition(offset, size, _targetAnchor) + ToScrollPosition(_targetOffset));
                if (Mathf.Abs(target - Scroller.ScrollPosition) < 0.001f) _targetIndex = -1;
            }
            
            return visibleRange;
        }

        private float LayoutCell(int index, bool isResized, int axis, float sizeDelta,
            bool hasDeltaOffset = false)
        {
            var needRebuild = false;
            if (CellViewPool.TryGetVisibleCell(index, out var cell))
            {
                needRebuild |= isResized;
            }
            else
            {
                cell = CellViewPool.Get(index, Content);
                var go = cell.gameObject;
                go.SetActive(true);
                DataSource.SetData(index, go);
                needRebuild = true;
            }

            if (needRebuild)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(cell);
            }

            var actualSize = Mathf.Max(0, cell.rect.size[axis]);
            var size = DataSource.GetCellViewSize(index);
            if (!Mathf.Approximately(size, actualSize))
            {
                sizeDelta += size - actualSize;
                size = actualSize;
                DataSource.SetCellViewSize(index, size);
                var contentSize = DataSource.GetTotalContentSize(_contentPadding, _estimatedCellSize, _space);
                Scroller.ScrollSize = Mathf.Max(0, contentSize - ViewportSize);
            }

            var offset = DataSource.GetCellViewOffset(index);
            var pos = GetCellPosition(offset, size);
            if (hasDeltaOffset)
            {
                pos -= sizeDelta;
            }

            cell.SetCellPosition(pos, axis);
            return sizeDelta;
        }

        public void SetPositionIndex(int positionIndex, float anchor = 0.5f, float offset = 0f, float duration = 0.3f, ScrollEase easing = ScrollEase.OutCubic)
        {
            if (DataSource == null) return;
            ScrollEasing.Validate(duration, easing, offset);
            StopScroll();
            SetIndexRequest(positionIndex, anchor, offset, duration, easing);
        }

        public Task SetPositionIndexAsync(int positionIndex, float anchor = 0.5f, float offset = 0f,
            float duration = 0.3f, ScrollEase easing = ScrollEase.OutCubic, CancellationToken cancellationToken = default)
        {
            if (cancellationToken.IsCancellationRequested) return Task.FromCanceled(cancellationToken);
            ScrollEasing.Validate(duration, easing, offset);
            if (DataSource == null || DataSource.GetDataCount() == 0) return Task.CompletedTask;
            var task = BeginPositionAsync(deferStart: false, cancellationToken: cancellationToken);
            if (!task.IsCompleted) SetIndexRequest(positionIndex, anchor, offset, duration, easing);
            return task;
        }

        private void SetIndexRequest(int positionIndex, float anchor, float offset, float duration, ScrollEase easing)
        {
            var dataCount = DataSource.GetDataCount();
            if (dataCount == 0) return;
            positionIndex = Mathf.Clamp(positionIndex, 0, dataCount - 1);
            _targetIndex = positionIndex;
            _targetAnchor = anchor;
            _targetOffset = offset;
            _targetDuration = duration;
            _targetEasing = easing;
            _targetStarted = false;
        }

        [Obsolete("Use duration: 0f for an immediate move, or specify a positive duration and easing.")]
        public void SetPositionIndex(int positionIndex, float anchor, bool smooth)
            => SetPositionIndex(positionIndex, anchor, duration: smooth ? 0.3f : 0f);

        [Obsolete("Use duration: 0f for an immediate move, or specify a positive duration and easing.")]
        public void SetPositionIndex(int positionIndex, bool smooth)
            => SetPositionIndex(positionIndex, duration: smooth ? 0.3f : 0f);
    }
}
