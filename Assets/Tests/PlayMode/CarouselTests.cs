using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace SimpleScroll.Tests
{
    public class CarouselTests
    {
        private GameObject _root;
        private GameObject _prefab;
        private RectTransform _content;

        private sealed class Source : IDataSource
        {
            public GameObject Prefab;
            public int Count = 10;
            public int GetDataCount() => Count;
            public GameObject GetCellView(int index) => Prefab;
            public int GetCellViewType(int index) => 0;
            public void SetData(int index, GameObject cell) { }
        }

        private CarouselScroll Create(int axis, bool loop)
        {
            _root = new GameObject("Carousel test", typeof(RectTransform));
            _root.SetActive(false);
            var viewport = (RectTransform)_root.transform;
            viewport.sizeDelta = new Vector2(300, 300);
            _content = (RectTransform)new GameObject("Content", typeof(RectTransform)).transform;
            _content.SetParent(viewport, false);
            _prefab = new GameObject("Cell", typeof(RectTransform));
            ((RectTransform)_prefab.transform).sizeDelta = new Vector2(100, 100);
            var scroll = _root.AddComponent<CarouselScroll>();
            var baseType = typeof(BaseScroll<IDataSource>);
            baseType.GetField("_viewport", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(scroll, viewport);
            baseType.GetField("_content", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(scroll, _content);
            var scroller = baseType.GetProperty("Scroller", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(scroll);
            scroller.GetType().GetField("_axis", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(scroller, (RectTransform.Axis)axis);
            scroll.Loop = loop;
            scroll.SetDataSource(new Source { Prefab = _prefab });
            _root.SetActive(true);
            scroll.Refresh();
            return scroll;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Object.Destroy(_root);
            Object.Destroy(_prefab);
            yield return null;
        }

        private static void AttachIndicator(CarouselScroll scroll)
        {
            var holder = new GameObject("Indicators", typeof(RectTransform));
            holder.transform.SetParent(scroll.transform, false);
            var template = new GameObject("Indicator", typeof(RectTransform), typeof(Toggle));
            template.transform.SetParent(holder.transform, false);
            var toggle = template.GetComponent<Toggle>();
            toggle.isOn = false;
            typeof(CarouselScroll).GetField("_indicator", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(scroll, toggle);
        }

        private static void AssertIndicators(CarouselScroll scroll, int count, int selected)
        {
            var template = (Toggle)typeof(CarouselScroll).GetField("_indicator", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(scroll);
            var indicators = (IList)typeof(CarouselScroll).GetField("_indicators", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(scroll);
            Assert.That(template.gameObject.activeSelf, Is.False);
            Assert.That(indicators.Count, Is.GreaterThanOrEqualTo(count));
            for (var i = 0; i < indicators.Count; i++)
            {
                var toggle = (Toggle)indicators[i];
                Assert.That(toggle.gameObject.activeSelf, Is.EqualTo(i < count));
                if (i < count) Assert.That(toggle.isOn, Is.EqualTo(i == selected));
            }
        }

        [UnityTest]
        public IEnumerator IndicatorsInitializeWithoutExplicitNavigation()
        {
            foreach (var axis in new[] { 0, 1 })
            foreach (var loop in new[] { false, true })
            {
                var scroll = Create(axis, loop);
                AttachIndicator(scroll);
                yield return null;
                yield return null;
                AssertIndicators(scroll, 10, 0);
                var indicators = (IList)typeof(CarouselScroll).GetField("_indicators", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(scroll);
                var created = indicators.Count;
                yield return null;
                yield return null;
                Assert.That(indicators.Count, Is.EqualTo(created));
                Object.Destroy(_root);
                Object.Destroy(_prefab);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator LoopingIndicatorsFollowDataCountWithoutNavigation()
        {
            var scroll = Create(1, true);
            AttachIndicator(scroll);
            var source = (Source)typeof(BaseScroll<IDataSource>).GetProperty("DataSource", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(scroll);
            yield return null;
            AssertIndicators(scroll, 10, 0);
            foreach (var count in new[] { 4, 0, 12 })
            {
                source.Count = count;
                yield return null;
                yield return null;
                AssertIndicators(scroll, count, 0);
            }
        }

        [UnityTest]
        public IEnumerator IndicatorsRemainCorrectAcrossRefreshSelectionAndCountChanges()
        {
            foreach (var loop in new[] { false, true })
            {
                var scroll = Create(1, loop);
                AttachIndicator(scroll);
                var source = (Source)typeof(BaseScroll<IDataSource>).GetProperty("DataSource", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(scroll);
                yield return null;
                scroll.SetPositionIndex(9, duration: 0f);
                AssertIndicators(scroll, 10, 9);
                // A Toggle can be changed by a click. Refresh must restore the scroll's selection.
                var indicators = (IList)typeof(CarouselScroll).GetField("_indicators", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(scroll);
                ((Toggle)indicators[9]).isOn = false;
                ((Toggle)indicators[2]).isOn = true;
                for (var i = 0; i < 3; i++)
                {
                    scroll.Refresh(false);
                    yield return null;
                    AssertIndicators(scroll, 10, 9);
                }
                source.Count = 4;
                yield return null;
                yield return null;
                AssertIndicators(scroll, 4, loop ? 1 : 3);
                source.Count = 0;
                yield return null;
                yield return null;
                AssertIndicators(scroll, 0, 0);
                source.Count = 6;
                yield return null;
                yield return null;
                AssertIndicators(scroll, 6, 3);
                scroll.SetPositionIndex(-1, duration: 0f);
                AssertIndicators(scroll, 6, loop ? 5 : 0);
                Object.Destroy(_root);
                Object.Destroy(_prefab);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator SelectionCallbackCanDisableOrReplaceDataBeforeAsyncMovementStarts()
        {
            foreach (var replaceSource in new[] { false, true })
            {
                var scroll = Create(1, false);
                yield return null;
                var interrupted = false;
                scroll.OnSelected += index =>
                {
                    if (index != 3 || interrupted) return;
                    interrupted = true;
                    if (replaceSource) scroll.SetDataSource(new Source { Prefab = _prefab });
                    else scroll.enabled = false;
                };
                var pending = scroll.SetPositionIndexAsync(3, duration: 1f);
                Assert.That(pending.IsCanceled, Is.True);
                Assert.That(scroll.ScrollPosition, Is.EqualTo(0f));
                yield return null;
                Assert.That(pending.IsCanceled, Is.True);
                // A new source can independently reposition its retained selection during Refresh.
                if (!replaceSource) Assert.That(scroll.ScrollPosition, Is.EqualTo(0f));
                Object.Destroy(_root);
                Object.Destroy(_prefab);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator ImmediateNavigationRemainsAtTargetOnBothAxes()
        {
            foreach (var axis in new[] { 0, 1 })
            {
                var scroll = Create(axis, true);
                yield return null;
                scroll.SetPositionIndex(3, duration: 0f);
                var expected = axis == 0 ? -300f : 300f;
                Assert.That(scroll.ScrollPosition, Is.EqualTo(expected).Within(0.001f));
                yield return null;
                yield return null;
                Assert.That(scroll.ScrollPosition, Is.EqualTo(expected).Within(0.001f));
                Assert.That(scroll.IsIdling, Is.True);
                Assert.That(_content.localPosition[axis], Is.EqualTo(expected).Within(0.001f));
                Object.Destroy(_root);
                Object.Destroy(_prefab);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator StopPreservesMidCellPositionAndSnappingIsExplicit()
        {
            foreach (var axis in new[] { 0, 1 })
            {
                var scroll = Create(axis, false);
                yield return null;
                scroll.SetPositionIndex(3, duration: 0f);
                yield return null;
                scroll.SetNormalizedPosition(340f / 900f);
                scroll.StopScroll();
                var expected = axis == 0 ? -340f : 340f;
                for (var frame = 0; frame < 5; frame++)
                {
                    yield return null;
                    Assert.That(scroll.ScrollPosition, Is.EqualTo(expected).Within(0.001f));
                    Assert.That(scroll.IsIdling, Is.True);
                }
                // The nearest index is already selected: snapping must still move to its center.
                scroll.SnapToNearest();
                var deadline = Time.realtimeSinceStartup + 3f;
                while (!scroll.IsIdling && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(scroll.IsIdling, Is.True);
                Assert.That(scroll.ScrollPosition, Is.EqualTo(axis == 0 ? -300f : 300f).Within(0.001f));
                Object.Destroy(_root);
                Object.Destroy(_prefab);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator StopScrollDoesNotSnapCarousel()
        {
            var scroll = Create(1, false);
            yield return null;
            scroll.SetPositionIndex(3, duration: 0f);
            yield return null;
            scroll.SetNormalizedPosition(340f / 900f);
            scroll.StopScroll();
            var deadline = Time.realtimeSinceStartup + 3f;
            while (!scroll.IsIdling && Time.realtimeSinceStartup < deadline) yield return null;
            for (var frame = 0; frame < 5; frame++) yield return null;
            Assert.That(scroll.IsIdling, Is.True);
            Assert.That(scroll.ScrollPosition, Is.EqualTo(340f).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator SmoothNavigationCancelsActiveDrag()
        {
            foreach (var axis in new[] { 0, 1 })
            foreach (var next in new[] { false, true })
            {
                var scroll = Create(axis, false);
                yield return null;
                scroll.SetPositionIndex(3, duration: 0f);
                var pointer = new PointerEventData(null) { pointerDrag = _root, pointerId = 1 };
                ((IBeginDragHandler)scroll).OnBeginDrag(pointer);
                if (next) scroll.Next();
                else scroll.SetPositionIndex(6, duration: 0.3f);
                ((IEndDragHandler)scroll).OnEndDrag(pointer);

                var expected = (next ? 400f : 600f) * (axis == 0 ? -1f : 1f);
                var deadline = Time.realtimeSinceStartup + 4f;
                while (!scroll.IsIdling && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(scroll.IsIdling, Is.True);
                Assert.That(scroll.ScrollPosition, Is.EqualTo(expected).Within(0.001f));
                Object.Destroy(_root);
                Object.Destroy(_prefab);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator DurationAndEasingWorkForCarouselNavigation()
        {
            foreach (var axis in new[] { 0, 1 })
            foreach (var loop in new[] { false, true })
            {
                var scroll = Create(axis, loop);
                yield return null;
                var direction = axis == 0 ? -1f : 1f;
                scroll.SetPositionIndex(3, duration: 0.1f, easing: ScrollEase.Linear);
                var deadline = Time.realtimeSinceStartup + 2f;
                while (!scroll.IsIdling && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(scroll.IsIdling, Is.True);
                Assert.That(scroll.ScrollPosition, Is.EqualTo(300f * direction).Within(0.001f));
                scroll.Next(0.1f, ScrollEase.InQuad);
                deadline = Time.realtimeSinceStartup + 2f;
                while (!scroll.IsIdling && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(scroll.IsIdling, Is.True);
                Assert.That(scroll.ScrollPosition, Is.EqualTo(400f * direction).Within(0.001f));
                scroll.Prev(duration: 0f);
                Assert.That(scroll.ScrollPosition, Is.EqualTo(300f * direction));
                if (loop)
                {
                    scroll.SetPositionIndex(-2, duration: 0f);
                    Assert.That(scroll.ScrollPosition, Is.EqualTo(-200f * direction));
                }
                else
                {
                    scroll.SetNormalizedPosition(340f / 900f);
                    scroll.SnapToNearest(0.1f, ScrollEase.InOutCubic);
                    deadline = Time.realtimeSinceStartup + 2f;
                    while (!scroll.IsIdling && Time.realtimeSinceStartup < deadline) yield return null;
                    Assert.That(scroll.IsIdling, Is.True);
                    Assert.That(scroll.ScrollPosition, Is.EqualTo(300f * direction).Within(0.001f));
                }
                Object.Destroy(_root);
                Object.Destroy(_prefab);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator DragWithoutInertiaSnapsToSelectedCell()
            => VerifyReleaseSnaps(false, false);

        [UnityTest]
        public IEnumerator ScrollbarReleaseWithoutInertiaSnapsToNearestCell()
            => VerifyReleaseSnaps(false, true);

        [UnityTest]
        public IEnumerator DragWithInertiaKeepsCoastingToProjectedCell()
            => VerifyReleaseSnaps(true, false);

        private IEnumerator VerifyReleaseSnaps(bool inertia, bool scrollbar)
        {
            foreach (var axis in new[] { 0, 1 })
            foreach (var speed in !inertia && !scrollbar ? new[] { 0f, 1000f } : new[] { scrollbar ? 0f : 1000f })
            {
                var scroll = Create(axis, false);
                yield return null;
                scroll.SetPositionIndex(3, duration: 0f);
                yield return null;
                var direction = axis == 0 ? -1f : 1f;
                var baseType = typeof(BaseScroll<IDataSource>);
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var scroller = baseType.GetProperty("Scroller", flags).GetValue(scroll);
                var type = scroller.GetType();
                type.GetField("_inertia", flags).SetValue(scroller, inertia);
                if (scrollbar)
                {
                    var listener = baseType.GetInterface("SimpleScroll.IScrollbarEventListener");
                    listener.GetMethod("OnScrollbarHandling").Invoke(scroll, new object[] { true });
                    listener.GetMethod("OnScrollbarValueChanged").Invoke(scroll, new object[] { 340f / 900f });
                    listener.GetMethod("OnScrollbarHandling").Invoke(scroll, new object[] { false });
                }
                else
                {
                    var pointer = new PointerEventData(null) { pointerDrag = _root, pointerId = 1 };
                    ((IBeginDragHandler)scroll).OnBeginDrag(pointer);
                    type.GetProperty("ScrollPosition", flags).SetValue(scroller, 340f * direction);
                    type.GetField("_velocity", flags).SetValue(scroller, speed * direction);
                    ((IEndDragHandler)scroll).OnEndDrag(pointer);
                }
                Assert.That(type.GetProperty("State", flags).GetValue(scroller),
                    Is.EqualTo(inertia ? ScrollState.Coasting : ScrollState.Snapping));
                var expected = (speed == 0f ? 300f : 400f) * direction;
                Assert.That(type.GetProperty("TargetPosition", flags).GetValue(scroller), Is.EqualTo(expected));
                var deadline = Time.realtimeSinceStartup + 4f;
                while (!scroll.IsIdling && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(scroll.IsIdling, Is.True);
                Assert.That(scroll.ScrollPosition, Is.EqualTo(expected).Within(0.001f));
                Assert.That(_content.localPosition[axis], Is.EqualTo(expected).Within(0.001f));
                Object.Destroy(_root);
                Object.Destroy(_prefab);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator NonLoopingNavigationClampsAndLoopingAllowsNegativePositions()
        {
            var scroll = Create(1, false);
            yield return null;
            scroll.SetPositionIndex(100, duration: 0f);
            yield return null;
            Assert.That(scroll.ScrollPosition, Is.EqualTo(900f).Within(0.001f));
            scroll.SetPositionIndex(-1, duration: 0f);
            yield return null;
            Assert.That(scroll.ScrollPosition, Is.Zero);
            scroll.Loop = true;
            scroll.Refresh();
            scroll.SetPositionIndex(-2, duration: 0f);
            yield return null;
            Assert.That(scroll.ScrollPosition, Is.EqualTo(-200f).Within(0.001f));
        }
    }
}
