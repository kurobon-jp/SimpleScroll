using System;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SimpleScroll
{
    public class CarouselScroll : BaseScroll<IDataSource>
    {
        [SerializeField] private float _cellSize = 100f;
        [SerializeField] private float _space = 0f;
        [SerializeField] private bool _loop = true;
        [SerializeField] private Toggle _indicator;

        private readonly List<Toggle> _indicators = new();

        private int _cellCount;
        private int _positionIndex;
        private float _scrollDelta;
        private uint _selectionVersion;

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

        public bool Loop
        {
            get => _loop;
            set
            {
                _loop = value;
                SetDirty();
            }
        }

        public event Action<int> OnSelected;
        public event Action<RectTransform, int, float> OnReposition;

        protected override void OnScrollInterrupted()
        {
            unchecked { _selectionVersion++; }
        }

        protected override void PrepareScroll()
        {
            if (!_loop && _positionIndex >= DataSource.GetDataCount()) StopScroll();
        }

        protected override float GetScrollSize()
        {
            var dataCount = DataSource.GetDataCount();
            _cellCount = Mathf.CeilToInt(ViewportSize / CellStride) + 1;
            var scrollSize = float.PositiveInfinity;
            if (!_loop)
            {
                _cellCount = Mathf.Min(_cellCount, dataCount);
                scrollSize = Mathf.Max(0f, CellStride * (dataCount - 1));
            }

            return scrollSize;
        }

        protected override void OnDrag(float targetPosition)
        {
            var scrollPos = Scroller.ScrollPosition;
            var velocity = Scroller.Velocity;
            var positionIndex = Mathf.RoundToInt(ToScrollOffset(scrollPos) / CellStride);
            if (Scroller.IsInertia)
            {
                positionIndex = Mathf.RoundToInt(ToScrollOffset(targetPosition) / CellStride);
            }
            else if (positionIndex == _positionIndex && Mathf.Abs(velocity) >= 10f)
            {
                positionIndex -= Math.Sign(velocity);
            }

            targetPosition = ToScrollPosition(positionIndex * CellStride);
            SetPositionIndex(positionIndex, true, false);
            Scroller.SetTargetPosition(targetPosition);
        }

        protected override void OnScroll(float scrollDelta)
        {
            var direction = Math.Sign(scrollDelta);
            if (direction != Math.Sign(_scrollDelta))
            {
                _scrollDelta = 0f;
            }

            _scrollDelta += scrollDelta * Scroller.ScrollSensitivity * 0.01f;
            SetPositionIndex(_positionIndex - (int)_scrollDelta, true, false);
            Scroller.MoveTo(ToScrollPosition(_positionIndex * CellStride), true);
            _scrollDelta %= 1f;
        }

        protected override Range Reposition(float scrollDelta, bool isResized)
        {
            var visibleRange = Range.Empty;
            var dataCount = DataSource.GetDataCount();
            if (dataCount == 0)
            {
                CellViewPool.ReleaseAll();
                UpdateIndicator(0);
                return visibleRange;
            }

            if (isResized)
            {
                var selected = _loop ? DataSource.GetDataIndex(_positionIndex) : Mathf.Clamp(_positionIndex, 0, dataCount - 1);
                UpdateIndicator(selected);
            }

            var axis = Scroller.Axis;
            var scrollPosition = Scroller.ScrollPosition;
            var stride = CellStride;
            var offset = ToScrollOffset(scrollPosition - stride * 0.5f);
            var start = Mathf.FloorToInt((offset - ViewportHalf) / stride);
            var end = Mathf.FloorToInt((offset + ViewportHalf) / stride);
            if (!_loop)
            {
                start = Mathf.Max(0, start);
                end = Mathf.Min(end, dataCount - 1);
                if (isResized)
                {
                    var index = Mathf.Clamp(_positionIndex, 0, dataCount - 1);
                    // Indicators were already updated once for this layout pass above.
                    if (Scroller.IsIdling) SetPositionIndex(index, false, false, updateIndicator: false);
                    else
                    {
                        SetPositionIndex(index, true, false, updateIndicator: false);
                        Scroller.SetTargetPosition(ToScrollPosition(_positionIndex * stride));
                    }
                }
            }

            CellViewPool.ReleaseOutOfRange(start, end);
            visibleRange = new Range(start, end);
            Content.SetLocalPosition(scrollPosition, axis);
            for (var i = start; i <= end; i++)
            {
                var needReposition = false;
                if (!CellViewPool.TryGetVisibleCell(i, out var cell))
                {
                    cell = CellViewPool.Get(i, Content);
                    var go = cell.gameObject;
                    go.SetActive(true);
                    DataSource.SetData(i, go);
                    needReposition = true;
                }

                var pos = ToScrollPosition(-i * stride);
                if (isResized || needReposition)
                {
                    cell.SetCellPosition(pos, axis);
                }

                OnReposition?.Invoke(cell, i, (pos + scrollPosition) / ViewportHalf);
            }

            return visibleRange;
        }

        protected override void LateUpdate()
        {
            if (Scroller.IsSnapping)
            {
                Scroller.SetTargetPosition(ToScrollPosition(_positionIndex * CellStride));
            }

            UpdatePosition();
        }

        public void Next() => SetPositionIndex(_positionIndex + 1);
        public void Prev() => SetPositionIndex(_positionIndex - 1);
        public void Next(float duration, ScrollEase easing = ScrollEase.OutCubic)
            => SetPositionIndex(_positionIndex + 1, duration, easing);
        public void Prev(float duration, ScrollEase easing = ScrollEase.OutCubic)
            => SetPositionIndex(_positionIndex - 1, duration, easing);

        /// <summary>Moves to the nearest cell center. Duration zero moves immediately.</summary>
        public void SnapToNearest(float duration = 0.3f, ScrollEase easing = ScrollEase.OutCubic)
        {
            if (DataSource == null || DataSource.GetDataCount() == 0) return;
            ScrollEasing.Validate(duration, easing);
            EnsureLayout();
            var index = Mathf.RoundToInt(ScrollOffset / CellStride);
            SetPositionIndex(index, true, false, forceNotify: duration == 0f);
            MoveToPosition(ToScrollPosition(_positionIndex * CellStride), duration, easing);
        }

        public void SetPositionIndex(int positionIndex, float duration = 0.3f, ScrollEase easing = ScrollEase.OutCubic)
        {
            if (DataSource == null || DataSource.GetDataCount() == 0) return;
            ScrollEasing.Validate(duration, easing);
            EnsureLayout();
            SetPositionIndex(positionIndex, true, false, forceNotify: duration == 0f);
            MoveToPosition(ToScrollPosition(_positionIndex * CellStride), duration, easing);
        }

        public Task SetPositionIndexAsync(int positionIndex, float duration = 0.3f,
            ScrollEase easing = ScrollEase.OutCubic, CancellationToken cancellationToken = default)
        {
            if (cancellationToken.IsCancellationRequested) return Task.FromCanceled(cancellationToken);
            ScrollEasing.Validate(duration, easing);
            if (DataSource == null || DataSource.GetDataCount() == 0) return Task.CompletedTask;
            EnsureLayout();
            // Selection and indicator listeners can interrupt before movement starts.
            var task = BeginPositionAsync(deferStart: true, cancellationToken: cancellationToken);
            if (task.IsCompleted) return task;
            try
            {
                SetPositionIndex(positionIndex, true, false, forceNotify: duration == 0f);
                StartPositionAsync(task, ToScrollPosition(_positionIndex * CellStride), duration, easing);
            }
            catch (Exception exception)
            {
                if (task.IsCanceled) Debug.LogException(exception, this);
                FailPositionRequest(task, exception);
            }
            return task;
        }

        [Obsolete("Use duration: 0f for an immediate move, or specify a positive duration and easing.")]
        public void SetPositionIndex(int positionIndex, bool smooth)
            => SetPositionIndex(positionIndex, smooth ? 0.3f : 0f);

        [Obsolete("Use duration: 0f for an immediate move, or specify a positive duration and easing.")]
        public void SnapToNearest(bool smooth)
            => SnapToNearest(smooth ? 0.3f : 0f);

        private void SetPositionIndex(int positionIndex, bool smooth, bool snap, bool updateIndicator = true,
            bool forceNotify = false)
        {
            if (DataSource == null) return;
            var version = ++_selectionVersion;
            var count = DataSource.GetDataCount();
            if (version != _selectionVersion || count == 0) return;
            var prev = _positionIndex;
            if (!_loop)
            {
                positionIndex = Mathf.Clamp(positionIndex, 0, count - 1);
            }

            if (smooth && prev == positionIndex && !forceNotify) return;
            _positionIndex = positionIndex;
            if (updateIndicator) UpdateIndicator(DataSource.GetDataIndex(positionIndex));
            if (version != _selectionVersion) return;
            OnSelected?.Invoke(positionIndex);
            if (version != _selectionVersion) return;
            if (!smooth)
            {
                MoveToPosition(ToScrollPosition(positionIndex * CellStride), false);
            }
            else if (snap)
            {
                MoveToPosition(ToScrollPosition(positionIndex * CellStride), true);
            }
        }

        private void UpdateIndicator(int index)
        {
            if (_indicator == null || DataSource == null) return;
            var dataCount = DataSource.GetDataCount();
            for (var i = _indicators.Count; i < dataCount; i++)
            {
                var go = Instantiate(_indicator.gameObject, _indicator.transform.parent);
                _indicators.Add(go.GetComponent<Toggle>());
                go.SetActive(false);
            }

            _indicator.gameObject.SetActive(false);
            for (var i = 0; i < _indicators.Count; i++)
            {
                var toggle = _indicators[i];
                toggle.gameObject.SetActive(i < dataCount);
                toggle.isOn = i == index;
            }
        }
    }
}
