using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace SimpleScroll.Tests
{
    public class ScrollNavigationTests
    {
        private GameObject _root;
        private GameObject _prefab;
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        private sealed class Source : LazyLayoutDataSource<int>
        {
            public GameObject Prefab;
            public readonly Dictionary<int, GameObject> Cells = new();
            public override GameObject GetCellView(int index) => Prefab;
            public override int GetCellViewType(int index) => 0;
            public override void SetData(int index, GameObject cell)
            {
                Assert.That(index, Is.InRange(0, GetDataCount() - 1));
                Cells[index] = cell;
            }
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Object.Destroy(_root);
            Object.Destroy(_prefab);
            yield return null;
        }

        private static Task NavigateAsync(Component scroll, int index, float duration, CancellationToken token = default)
        {
            if (scroll is CarouselScroll carousel) return carousel.SetPositionIndexAsync(index, duration, ScrollEase.Linear, token);
            return (Task)scroll.GetType().GetMethod("SetPositionIndexAsync")
                .Invoke(scroll, new object[] { index, 0.5f, 0f, duration, ScrollEase.Linear, token });
        }

        private static async Task NavigateSequence(Component scroll)
        {
            var thread = Thread.CurrentThread.ManagedThreadId;
            var context = new AsyncLocal<string> { Value = "navigation" };
            var first = NavigateAsync(scroll, 4, 0.05f);
            Assert.That(ExecutionContext.IsFlowSuppressed(), Is.False);
            Assert.That(context.Value, Is.EqualTo("navigation"));
            await first;
            Assert.That(Thread.CurrentThread.ManagedThreadId, Is.EqualTo(thread));
            Assert.That(context.Value, Is.EqualTo("navigation"));
            Assert.That(ExecutionContext.IsFlowSuppressed(), Is.False);
            await NavigateAsync(scroll, 7, 0.05f);
            Assert.That(Thread.CurrentThread.ManagedThreadId, Is.EqualTo(thread));
            Assert.That(context.Value, Is.EqualTo("navigation"));
            Assert.That(ExecutionContext.IsFlowSuppressed(), Is.False);
        }

        [UnityTest]
        public IEnumerator AsyncNavigationCanBeAwaitedCanceledDisabledAndReplaced()
        {
            foreach (var scrollType in new[] { typeof(FixedListScroll), typeof(FixedGridScroll), typeof(SizedListScroll), typeof(LazyLayoutListScroll), typeof(CarouselScroll) })
            {
                _root = new GameObject("Async navigation", typeof(RectTransform));
                _root.SetActive(false);
                var viewport = (RectTransform)_root.transform;
                viewport.sizeDelta = new Vector2(300, 300);
                var content = (RectTransform)new GameObject("Content", typeof(RectTransform)).transform;
                content.SetParent(viewport, false);
                _prefab = new GameObject("Cell", typeof(RectTransform));
                ((RectTransform)_prefab.transform).sizeDelta = new Vector2(100, 100);
                var scroll = _root.AddComponent(scrollType);
                var baseType = scrollType.BaseType;
                baseType.GetField("_viewport", PrivateInstance).SetValue(scroll, viewport);
                baseType.GetField("_content", PrivateInstance).SetValue(scroll, content);
                var scroller = baseType.GetProperty("Scroller", PrivateInstance).GetValue(scroll);
                scroller.GetType().GetField("_axis", PrivateInstance).SetValue(scroller, RectTransform.Axis.Vertical);
                if (scroll is CarouselScroll carousel) carousel.Loop = false;
                var source = new Source { Prefab = _prefab };
                for (var i = 0; i < 100; i++) source.Add(i);
                source.GetTotalContentSize(default, 100f, 0f);
                scrollType.GetMethod("SetDataSource").Invoke(scroll, new object[] { source });
                _root.SetActive(true);
                yield return null;
                var sequence = NavigateSequence(scroll);
                var deadline = Time.realtimeSinceStartup + 3f;
                while (!sequence.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(sequence.Exception, Is.Null);
                Assert.That(sequence.Status, Is.EqualTo(TaskStatus.RanToCompletion), scrollType.Name);
                Assert.That(source.Cells[7].transform.localPosition.y + content.localPosition.y, Is.EqualTo(0f).Within(0.001f));
                using (var cancellation = new CancellationTokenSource())
                {
                    var position = (float)scrollType.GetProperty("ScrollPosition").GetValue(scroll);
                    var pending = NavigateAsync(scroll, 30, 2f, cancellation.Token);
                    cancellation.Cancel();
                    yield return null;
                    yield return null;
                    Assert.That(pending.IsCanceled, Is.True);
                    Assert.That(scrollType.GetProperty("ScrollPosition").GetValue(scroll), Is.EqualTo(position));
                }
                var disabled = NavigateAsync(scroll, 30, 2f);
                _root.SetActive(false);
                Assert.That(disabled.IsCanceled, Is.True);
                var inactive = NavigateAsync(scroll, 30, 2f);
                Assert.That(inactive.IsFaulted, Is.True);
                Assert.That(inactive.Exception.InnerException, Is.TypeOf<InvalidOperationException>());
                _root.SetActive(true);
                yield return null;
                var replaced = NavigateAsync(scroll, 40, 2f);
                Assert.That(replaced.IsCompleted, Is.False, "The replacement test must start a movement to a different destination.");
                var replacement = new Source { Prefab = _prefab };
                for (var i = 0; i < 100; i++) replacement.Add(i);
                replacement.GetTotalContentSize(default, 100f, 0f);
                scrollType.GetMethod("SetDataSource").Invoke(scroll, new object[] { replacement });
                Assert.That(replaced.IsCanceled, Is.True);
                var empty = new Source { Prefab = _prefab };
                scrollType.GetMethod("SetDataSource").Invoke(scroll, new object[] { empty });
                Assert.That(NavigateAsync(scroll, 5, 0f).Status, Is.EqualTo(TaskStatus.RanToCompletion));
                Object.Destroy(_root);
                Object.Destroy(_prefab);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator InitialSmoothNavigationCentersIndex50WithoutRefresh()
        {
            foreach (var axis in new[] { 0, 1 })
            {
                _root = new GameObject("Initial navigation test", typeof(RectTransform));
                _root.SetActive(false);
                var viewport = (RectTransform)_root.transform;
                viewport.sizeDelta = new Vector2(960, 960);
                var content = (RectTransform)new GameObject("Content", typeof(RectTransform)).transform;
                content.SetParent(viewport, false);
                _prefab = new GameObject("Cell", typeof(RectTransform));
                ((RectTransform)_prefab.transform).sizeDelta = new Vector2(320, 320);
                var scroll = _root.AddComponent<FixedListScroll>();
                var baseType = typeof(BaseScroll<IDataSource>);
                baseType.GetField("_viewport", PrivateInstance).SetValue(scroll, viewport);
                baseType.GetField("_content", PrivateInstance).SetValue(scroll, content);
                var scroller = baseType.GetProperty("Scroller", PrivateInstance).GetValue(scroll);
                scroller.GetType().GetField("_axis", PrivateInstance).SetValue(scroller, (RectTransform.Axis)axis);
                scroll.CellSize = 320f;
                var source = new Source { Prefab = _prefab };
                for (var i = 0; i < 100; i++) source.Add(i);
                _root.SetActive(true);
                // Match Start(): assign data and navigate before the first LateUpdate, without Refresh.
                scroll.SetDataSource(source);
                scroll.SetPositionIndex(50);
                var deadline = Time.realtimeSinceStartup + 4f;
                do { yield return null; } while (!scroll.IsIdling && Time.realtimeSinceStartup < deadline);
                Assert.That(scroll.IsIdling, Is.True);
                Assert.That(source.Cells.ContainsKey(50), Is.True);
                Assert.That(source.Cells[50].transform.localPosition[axis] + content.localPosition[axis], Is.EqualTo(0f).Within(0.001f));
                Assert.That(scroll.ScrollPosition, Is.EqualTo((axis == 0 ? -1f : 1f) * 15680f).Within(0.001f));
                Object.Destroy(_root);
                Object.Destroy(_prefab);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator LazyTimedNavigationFollowsMeasuredDestinationAndOffset()
        {
            foreach (var axis in new[] { 0, 1 })
            {
                _root = new GameObject("Measured timed navigation", typeof(RectTransform));
                _root.SetActive(false);
                var viewport = (RectTransform)_root.transform;
                viewport.sizeDelta = new Vector2(300, 300);
                var content = (RectTransform)new GameObject("Content", typeof(RectTransform)).transform;
                content.SetParent(viewport, false);
                _prefab = new GameObject("Cell", typeof(RectTransform));
                ((RectTransform)_prefab.transform).sizeDelta = new Vector2(40, 40);
                var scroll = _root.AddComponent<LazyLayoutListScroll>();
                var baseType = typeof(BaseScroll<ILazyLayoutDataSource>);
                baseType.GetField("_viewport", PrivateInstance).SetValue(scroll, viewport);
                baseType.GetField("_content", PrivateInstance).SetValue(scroll, content);
                var scroller = baseType.GetProperty("Scroller", PrivateInstance).GetValue(scroll);
                scroller.GetType().GetField("_axis", PrivateInstance).SetValue(scroller, (RectTransform.Axis)axis);
                var source = new Source { Prefab = _prefab };
                for (var i = 0; i < 30; i++) source.Add(i);
                scroll.SetDataSource(source);
                _root.SetActive(true);
                scroll.SetPositionIndex(29, anchor: 1f, offset: -10f, duration: 0.2f, easing: ScrollEase.Linear);
                var deadline = Time.realtimeSinceStartup + 3f;
                do { yield return null; } while (!scroll.IsIdling && Time.realtimeSinceStartup < deadline);
                for (var frame = 0; frame < 5; frame++) yield return null;
                Assert.That(scroll.IsIdling, Is.True);
                var extent = Mathf.Max(0f, source.GetTotalContentSize(default, 100f, 0f) - 300f);
                Assert.That(scroll.ScrollPosition, Is.EqualTo((axis == 0 ? -1f : 1f) * (extent - 10f)).Within(0.001f));
                Object.Destroy(_root);
                Object.Destroy(_prefab);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator FixedList_StopsDuringMovementAndCanNavigateAgain()
            => VerifyStop(typeof(FixedListScroll));

        [UnityTest]
        public IEnumerator FixedGrid_StopsDuringMovementAndCanNavigateAgain()
            => VerifyStop(typeof(FixedGridScroll));

        [UnityTest]
        public IEnumerator SizedList_StopsDuringMovementAndCanNavigateAgain()
            => VerifyStop(typeof(SizedListScroll));

        [UnityTest]
        public IEnumerator LazyLayout_StopsDuringMovementAndCanNavigateAgain()
            => VerifyStop(typeof(LazyLayoutListScroll));

        private IEnumerator VerifyStop(Type scrollType)
        {
            foreach (var axis in new[] { 0, 1 })
            {
                _root = new GameObject("Navigation test", typeof(RectTransform));
                _root.SetActive(false);
                var viewport = (RectTransform)_root.transform;
                viewport.sizeDelta = new Vector2(300, 300);
                var content = (RectTransform)new GameObject("Content", typeof(RectTransform)).transform;
                content.SetParent(viewport, false);
                _prefab = new GameObject("Cell", typeof(RectTransform));
                ((RectTransform)_prefab.transform).sizeDelta = new Vector2(100, 100);
                var scroll = _root.AddComponent(scrollType);
                var baseType = scrollType.BaseType;
                baseType.GetField("_viewport", PrivateInstance).SetValue(scroll, viewport);
                baseType.GetField("_content", PrivateInstance).SetValue(scroll, content);
                var scroller = baseType.GetProperty("Scroller", PrivateInstance).GetValue(scroll);
                scroller.GetType().GetField("_axis", PrivateInstance).SetValue(scroller, (RectTransform.Axis)axis);
                var source = new Source { Prefab = _prefab };
                for (var i = 0; i < 100; i++) source.Add(i);
                source.GetTotalContentSize(default, 100f, 0f);
                scrollType.GetMethod("SetDataSource").Invoke(scroll, new object[] { source });
                _root.SetActive(true);
                yield return null;
                var navigate = scrollType.GetMethod("SetPositionIndex", new[] { typeof(int), typeof(float), typeof(float), typeof(float), typeof(ScrollEase) });
                var position = scrollType.GetProperty("ScrollPosition");
                navigate.Invoke(scroll, new object[] { 60, 0.5f, 0f, 0.3f, ScrollEase.OutCubic });
                var deadline = Time.realtimeSinceStartup + 2f;
                while (Mathf.Abs((float)position.GetValue(scroll)) < 1f && Time.realtimeSinceStartup < deadline)
                    yield return null;
                var stoppedPosition = (float)position.GetValue(scroll);
                Assert.That(Mathf.Abs(stoppedPosition), Is.GreaterThan(1f), "Navigation must move before stopping.");
                Assert.That(scrollType.GetProperty("IsSnapping").GetValue(scroll), Is.True);
                scrollType.GetMethod("StopScroll").Invoke(scroll, null);
                for (var frame = 0; frame < 5; frame++)
                {
                    yield return null;
                    Assert.That((float)position.GetValue(scroll), Is.EqualTo(stoppedPosition).Within(0.001f));
                    Assert.That(content.localPosition[axis], Is.EqualTo(stoppedPosition).Within(0.001f));
                    Assert.That(scrollType.GetProperty("IsIdling").GetValue(scroll), Is.True);
                }
                navigate.Invoke(scroll, new object[] { 0, 0.5f, 0f, 0f, ScrollEase.OutCubic });
                yield return null;
                yield return null;
                Assert.That((float)position.GetValue(scroll), Is.EqualTo(0f).Within(0.001f));
                navigate.Invoke(scroll, new object[] { 60, 0.5f, 0f, 0.3f, ScrollEase.OutCubic });
                _root.SetActive(false);
                _root.SetActive(true);
                for (var frame = 0; frame < 3; frame++)
                {
                    yield return null;
                    Assert.That((float)position.GetValue(scroll), Is.EqualTo(0f).Within(0.001f), "Re-enabling must not resume a canceled movement.");
                    Assert.That(scrollType.GetProperty("IsIdling").GetValue(scroll), Is.True);
                }
                Object.Destroy(_root);
                Object.Destroy(_prefab);
                yield return null;
            }
        }
    }
}
