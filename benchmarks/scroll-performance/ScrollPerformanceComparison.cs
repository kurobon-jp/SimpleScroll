// Copied into isolated Unity projects by prepare.py; never imported by the application project.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using SimpleScroll;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Unity.Profiling;
using Object = UnityEngine.Object;

public class ScrollPerformanceComparison
{
    [UnityTest]
    public IEnumerator CompletionSourceAllocations()
    {
        yield return null;
        var result = "";
        foreach (var suppress in new[] { false, true })
        {
            Action operation = () =>
            {
                if (suppress)
                {
                    using (System.Threading.ExecutionContext.SuppressFlow())
                        AllocationSink = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                }
                else AllocationSink = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            };
            for (var i = 0; i < 32; i++) operation();
            using (var recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC.Alloc", 65536,
                ProfilerRecorderOptions.StartImmediately | ProfilerRecorderOptions.CollectOnlyOnCurrentThread))
            {
                for (var i = 0; i < 32; i++) operation();
                recorder.Stop();
                result += suppress + ": " + recorder.Count / 32d + " allocation events\n";
            }
        }
        File.WriteAllText(Environment.GetEnvironmentVariable("SIMPLESCROLL_BENCH_OUTPUT"), result);
    }

    private static object AllocationSink;

#if BENCH_CURRENT
    [UnityTest]
    public IEnumerator RequestOverhead()
    {
        yield return null;
        _report.variant = "current_request_overhead";
        foreach (var name in new[] { "FixedListScroll", "FixedGridScroll", "SizedListScroll", "LazyLayoutListScroll", "CarouselScroll" })
        using (var view = Create(name, 1000, 1))
        {
            view.Initialize();
            view.navigate(0, false);
            view.Tick();
            Measure(view, "request_sync_start_stop", () => { view.navigate(500, true); view.stop(); });
            Measure(view, "request_async_start_stop", () =>
            {
                var task = view.navigateAsync(500, 0.3f);
                view.stop();
                if (!task.IsCanceled) throw new InvalidOperationException("Not canceled");
            });
        }
        Save();
        yield return null;
    }
#endif

    [UnityTest]
    public IEnumerator AllocationCalibration()
    {
        yield return null;
        var before = GC.GetAllocatedBytesForCurrentThread();
        using (var recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC.Alloc", 16384,
            ProfilerRecorderOptions.StartImmediately | ProfilerRecorderOptions.CollectOnlyOnCurrentThread))
        {
            for (var i = 0; i < 10; i++) AllocationSink = new byte[1024];
            recorder.Stop();
            var samples = recorder.ToArray();
            long sum = 0;
            foreach (var sample in samples) sum += sample.Value;
            File.WriteAllText(Environment.GetEnvironmentVariable("SIMPLESCROLL_BENCH_OUTPUT"),
                "thread=" + (GC.GetAllocatedBytesForCurrentThread() - before) + " recorder=" + sum + " count=" + samples.Length + " valid=" + recorder.Valid);
        }
        yield return null;
    }
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private const int Samples = 7;
    private const float Dt = 1f / 60f;
    private readonly Report _report = new Report();
    private bool _allocationOnly;

    [Serializable] private class Report
    {
        public string variant, unity, cpu, os, utc;
        public int processorCount;
        public long timerFrequency;
        public bool profilerEnabled;
        public string allocationMeasurement;
        public List<Row> rows = new List<Row>();
    }

    [Serializable] private class Row
    {
        public string component, scenario;
        public int count, axis, samples, batch;
        public double[] usPerOperation, bytesPerOperation, framesPerOperation, createdPerOperation, bindsPerOperation;
        public int[] collections;
        public int retainedCells, indicatorInstances;
        public double allocationEventsPerOperation = -1;
    }

    private sealed class Source : LazyLayoutDataSource<int>
    {
        public GameObject prefab;
        public long created, binds;
        public override GameObject GetCellView(int index) { created++; return prefab; }
        public override int GetCellViewType(int index) => 0;
        public override void SetData(int index, GameObject cell) { binds++; }
        public void Invalidate() { for (var i = 0; i < GetDataCount(); i++) this[i] = i; }
    }

    private sealed class View : IDisposable
    {
        public GameObject root, prefab, indicators;
        public RectTransform content;
        public Component component;
        public Source source;
        public Action update, stop;
        public Action<bool> refresh;
        public Action<int, bool> navigate;
        public Action<float> setPosition;
        public Action<ScrollState> setState;
        public Func<float> position, extent;
        public Func<bool> idle;
        public Func<float, float> coreUpdate;
        public Action<float, bool> coreMove;
#if BENCH_CURRENT
        public Func<int, float, Task> navigateAsync;
        public Action<float, float, ScrollEase> coreTimed;
#endif
        public long frames;
        public int axis, count;
        public string name;
        public void Tick() { update(); frames++; }
        public void Initialize() { refresh(true); Tick(); }
        public void Dispose()
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(prefab);
        }
    }

    private static View Create(string name, int count, int axis, bool loop = false, bool indicator = false, float actualSize = 100f)
    {
        var view = new View { name = name, count = count, axis = axis };
        view.root = new GameObject("Benchmark " + name, typeof(RectTransform));
        view.root.SetActive(false);
        var viewport = (RectTransform)view.root.transform;
        viewport.sizeDelta = new Vector2(600, 600);
        view.content = (RectTransform)new GameObject("Content", typeof(RectTransform)).transform;
        view.content.SetParent(viewport, false);
        view.prefab = new GameObject("Cell", typeof(RectTransform));
        ((RectTransform)view.prefab.transform).sizeDelta = new Vector2(actualSize, actualSize);
        var type = typeof(FixedListScroll).Assembly.GetType("SimpleScroll." + name);
        view.component = view.root.AddComponent(type);
        var baseType = type.BaseType;
        baseType.GetField("_viewport", Hidden).SetValue(view.component, viewport);
        baseType.GetField("_content", Hidden).SetValue(view.component, view.content);
        var scroller = baseType.GetProperty("Scroller", Hidden).GetValue(view.component);
        var scrollerType = scroller.GetType();
        scrollerType.GetField("_axis", Hidden).SetValue(scroller, (RectTransform.Axis)axis);
        scrollerType.GetField("_dragFrame", Hidden).SetValue(scroller, Time.frameCount);
        view.update = (Action)Delegate.CreateDelegate(typeof(Action), view.component,
            baseType.GetMethod("UpdatePosition", Hidden, null, Type.EmptyTypes, null));
        view.stop = (Action)Delegate.CreateDelegate(typeof(Action), view.component, type.GetMethod("StopScroll"));
        view.refresh = (Action<bool>)Delegate.CreateDelegate(typeof(Action<bool>), view.component, type.GetMethod("Refresh", new[] { typeof(bool) }));
        view.position = (Func<float>)Delegate.CreateDelegate(typeof(Func<float>), scroller, scrollerType.GetProperty("ScrollPosition", Hidden).GetGetMethod(true));
        view.extent = (Func<float>)Delegate.CreateDelegate(typeof(Func<float>), scroller, scrollerType.GetProperty("ScrollSize", Hidden).GetGetMethod(true));
        view.idle = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), scroller, scrollerType.GetProperty("IsIdling", Hidden).GetGetMethod(true));
        view.setPosition = (Action<float>)Delegate.CreateDelegate(typeof(Action<float>), scroller, scrollerType.GetProperty("ScrollPosition", Hidden).GetSetMethod(true));
        view.setState = (Action<ScrollState>)Delegate.CreateDelegate(typeof(Action<ScrollState>), scroller, scrollerType.GetProperty("State", Hidden).GetSetMethod(true));
        view.coreUpdate = (Func<float, float>)Delegate.CreateDelegate(typeof(Func<float, float>), scroller, scrollerType.GetMethod("Update", Hidden));
        view.coreMove = (Action<float, bool>)Delegate.CreateDelegate(typeof(Action<float, bool>), scroller, scrollerType.GetMethod("MoveTo", Hidden));
#if BENCH_CURRENT
        view.coreTimed = (Action<float, float, ScrollEase>)Delegate.CreateDelegate(typeof(Action<float, float, ScrollEase>), scroller, scrollerType.GetMethod("ScrollTo", Hidden));
#endif
        view.source = new Source { prefab = view.prefab };
        for (var i = 0; i < count; i++) view.source.Add(i);
        // SizedList requires known sizes; LazyLayout alone starts with unmeasured estimates.
        if (!(view.component is LazyLayoutListScroll)) view.source.GetTotalContentSize(default, 100f, 0f);
        if (view.component is CarouselScroll carousel)
        {
            carousel.Loop = loop;
            if (indicator)
            {
                view.indicators = new GameObject("Indicators", typeof(RectTransform));
                view.indicators.transform.SetParent(view.root.transform, false);
                var template = new GameObject("Template", typeof(RectTransform), typeof(Toggle));
                template.transform.SetParent(view.indicators.transform, false);
                template.GetComponent<Toggle>().isOn = false;
                type.GetField("_indicator", Hidden).SetValue(carousel, template.GetComponent<Toggle>());
            }
#if BENCH_CURRENT
            view.navigate = (index, smooth) => carousel.SetPositionIndex(index, duration: smooth ? 0.3f : 0f);
            view.navigateAsync = (index, duration) => carousel.SetPositionIndexAsync(index, duration);
#else
            view.navigate = (index, smooth) => carousel.SetPositionIndex(index, smooth);
#endif
        }
        else if (view.component is FixedListScroll list)
        {
#if BENCH_CURRENT
            view.navigate = (index, smooth) => list.SetPositionIndex(index, duration: smooth ? 0.3f : 0f);
            view.navigateAsync = (index, duration) => list.SetPositionIndexAsync(index, duration: duration);
#else
            view.navigate = (index, smooth) => list.SetPositionIndex(index, smooth: smooth);
#endif
        }
        else if (view.component is FixedGridScroll grid)
        {
#if BENCH_CURRENT
            view.navigate = (index, smooth) => grid.SetPositionIndex(index, duration: smooth ? 0.3f : 0f);
            view.navigateAsync = (index, duration) => grid.SetPositionIndexAsync(index, duration: duration);
#else
            view.navigate = (index, smooth) => grid.SetPositionIndex(index, smooth: smooth);
#endif
        }
        else if (view.component is SizedListScroll sized)
        {
#if BENCH_CURRENT
            view.navigate = (index, smooth) => sized.SetPositionIndex(index, duration: smooth ? 0.3f : 0f);
            view.navigateAsync = (index, duration) => sized.SetPositionIndexAsync(index, duration: duration);
#else
            view.navigate = (index, smooth) => sized.SetPositionIndex(index, smooth: smooth);
#endif
        }
        else if (view.component is LazyLayoutListScroll lazy)
        {
#if BENCH_CURRENT
            view.navigate = (index, smooth) => lazy.SetPositionIndex(index, duration: smooth ? 0.3f : 0f);
            view.navigateAsync = (index, duration) => lazy.SetPositionIndexAsync(index, duration: duration);
#else
            view.navigate = (index, smooth) => lazy.SetPositionIndex(index, smooth: smooth);
#endif
        }
        type.GetMethod("SetDataSource").Invoke(view.component, new object[] { view.source });
        view.root.SetActive(true);
        return view;
    }

    private Row Measure(View view, string scenario, Action operation, int batch = 1024, int warmup = 256)
    {
        for (var i = 0; i < warmup; i++) operation();
        var row = new Row
        {
            component = view.name, count = view.count, axis = view.axis, scenario = scenario,
            samples = Samples, batch = batch,
            usPerOperation = new double[Samples], bytesPerOperation = null,
            framesPerOperation = new double[Samples], createdPerOperation = new double[Samples],
            bindsPerOperation = new double[Samples], collections = new int[Samples]
        };
        if (_allocationOnly)
        {
            var iterations = Math.Min(batch, 32);
            using (var recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC.Alloc", 65536,
                ProfilerRecorderOptions.StartImmediately | ProfilerRecorderOptions.CollectOnlyOnCurrentThread))
            {
                for (var i = 0; i < iterations; i++) operation();
                recorder.Stop();
                Assert.That(recorder.Valid, Is.True);
                Assert.That(recorder.Count, Is.LessThan(65536));
                row.allocationEventsPerOperation = recorder.Count / (double)iterations;
            }
            _report.rows.Add(row);
            return row;
        }
        for (var sample = 0; sample < Samples; sample++)
        {
            var created = view.source.created;
            var binds = view.source.binds;
            var frames = view.frames;
            var collections = GC.CollectionCount(0);
            var start = Stopwatch.GetTimestamp();
            for (var i = 0; i < batch; i++) operation();
            var ticks = Stopwatch.GetTimestamp() - start;
            row.usPerOperation[sample] = ticks * 1000000d / Stopwatch.Frequency / batch;
            row.framesPerOperation[sample] = (view.frames - frames) / (double)batch;
            row.createdPerOperation[sample] = (view.source.created - created) / (double)batch;
            row.bindsPerOperation[sample] = (view.source.binds - binds) / (double)batch;
            row.collections[sample] = GC.CollectionCount(0) - collections;
        }
        row.retainedCells = view.content.childCount;
        row.indicatorInstances = view.indicators == null ? 0 : view.indicators.transform.childCount - 1;
        _report.rows.Add(row);
        return row;
    }

    private void Cold(string name, int count, bool loop = false, bool indicator = false, float size = 100f)
    {
        if (_allocationOnly) return;
        // Object/prototype and source-list setup is excluded; first layout and cell creation are measured.
        using (var warm = Create(name, count, 1, loop, indicator, size)) warm.Initialize();
        var row = new Row
        {
            component = name, count = count, axis = 1,
            scenario = indicator ? "indicator_cold_" + loop : size == 100f ? "cold_layout" : "measured_cold_layout",
            samples = Samples, batch = 1,
            usPerOperation = new double[Samples], bytesPerOperation = null,
            framesPerOperation = new double[Samples], createdPerOperation = new double[Samples],
            bindsPerOperation = new double[Samples], collections = new int[Samples]
        };
        for (var sample = 0; sample < Samples; sample++)
        using (var view = Create(name, count, 1, loop, indicator, size))
        {
            var start = Stopwatch.GetTimestamp();
            view.Initialize();
            row.usPerOperation[sample] = (Stopwatch.GetTimestamp() - start) * 1000000d / Stopwatch.Frequency;
            row.framesPerOperation[sample] = view.frames;
            row.createdPerOperation[sample] = view.source.created;
            row.bindsPerOperation[sample] = view.source.binds;
            row.retainedCells = view.content.childCount;
            row.indicatorInstances = view.indicators == null ? 0 : view.indicators.transform.childCount - 1;
        }
        _report.rows.Add(row);
    }

    private static void Move(View view, int index, bool smooth)
    {
        view.navigate(index, smooth);
        var guard = 0;
        do { view.Tick(); } while (!view.idle() && ++guard < 1000);
        if (guard >= 1000) throw new InvalidOperationException("Movement did not converge.");
        if (view.component is LazyLayoutListScroll) { view.Tick(); view.Tick(); }
    }

    private void ComponentCases(string name, int count, int axis)
    {
        using (var view = Create(name, count, axis))
        {
            view.Initialize();
            Measure(view, "idle", view.Tick);
            var direction = axis == 0 ? -1f : 1f;
            var range = Math.Min(view.extent(), 50000f);
            view.setState(ScrollState.Dragging);
            var phase = 0;
            Measure(view, "drag_update", () =>
            {
                // Identical pointer-owned positions; pointer coordinate conversion itself is excluded.
                var offset = 20f + (phase++ * 13 % Math.Max(100, (int)range - 40));
                view.setPosition(direction * offset);
                view.Tick();
            });
            view.stop();
            phase = 0;
            Measure(view, "immediate_move", () =>
            {
                view.navigate(10 + phase++ * 17 % (Math.Min(count, 200) - 20), false);
                view.Tick();
                if (name == "LazyLayoutListScroll") view.Tick();
            }, 512);
            if (axis == 0) return;
            phase = 0;
            Measure(view, "smooth_move_complete", () => Move(view, phase++ % 2 == 0 ? count / 2 : 0, true), 16, 4);
            Measure(view, "start_stop", () =>
            {
                view.navigate(count / 2, true);
                view.Tick();
                view.stop();
                view.Tick();
                view.navigate(0, false);
                view.Tick();
            }, 256, 64);
            Measure(view, "refresh_keep", () => { view.refresh(false); view.Tick(); }, 64, 8);
            Measure(view, "refresh_rebind", () => { view.refresh(true); view.Tick(); }, 64, 8);
#if BENCH_CURRENT
            phase = 0;
            Measure(view, "async_move_complete", () =>
            {
                var task = view.navigateAsync(phase++ % 2 == 0 ? count / 2 : 0, 0.3f);
                var guard = 0;
                while (!task.IsCompleted && ++guard < 1000) view.Tick();
                if (task.Status != TaskStatus.RanToCompletion) throw new InvalidOperationException("Async move failed.");
            }, 16, 4);
            Measure(view, "async_start_stop", () =>
            {
                view.navigate(0, false);
                view.Tick();
                var task = view.navigateAsync(count / 2, 1f);
                view.stop();
                view.Tick();
                if (!task.IsCanceled) throw new InvalidOperationException("Async stop failed.");
            }, 256, 64);
#endif
        }
    }

    private void IndicatorCases(int count, bool loop)
    {
        Cold("CarouselScroll", count, loop, true);
        using (var view = Create("CarouselScroll", count, 1, loop, true))
        {
            view.Initialize();
            view.navigate(1, false); // Make both variants populate indicators before steady-state comparison.
            view.Tick();
            Measure(view, "indicator_idle_" + loop, view.Tick);
            Measure(view, "indicator_refresh_" + loop, () => { view.refresh(false); view.Tick(); }, 32, 4);
        }
    }

    private void MeasuredCases(int count)
    {
        Cold("LazyLayoutListScroll", count, size: 40f);
        using (var view = Create("LazyLayoutListScroll", count, 1, actualSize: 40f))
        {
            view.Initialize();
            var lazy = (LazyLayoutListScroll)view.component;
            Measure(view, "measured_normalized_refresh", () =>
            {
                view.source.Invalidate();
                lazy.Refresh(1f, false);
                var previous = view.extent();
                var stable = 0;
                var guard = 0;
                while (stable < 2 && guard++ < 1000)
                {
                    view.Tick();
                    var extent = view.extent();
                    stable = previous == extent ? stable + 1 : 0;
                    previous = extent;
                }
                if (guard >= 1000) throw new InvalidOperationException("Measured extent did not converge.");
            }, 8, 2);
        }
    }

    private void CoreCases()
    {
        using (var view = Create("FixedListScroll", 100, 1))
        {
            view.Initialize();
            var target = 0f;
            Measure(view, "core_legacy", () =>
            {
                target = target == 0f ? 800f : 0f;
                view.coreMove(target, true);
                while (!view.idle()) { view.coreUpdate(Dt); view.frames++; }
            }, 128, 16);
#if BENCH_CURRENT
            foreach (ScrollEase easing in Enum.GetValues(typeof(ScrollEase)))
            {
                var ease = easing;
                Measure(view, "core_timed_" + easing, () =>
                {
                    target = target == 0f ? 800f : 0f;
                    view.coreTimed(target, 1f, ease);
                    while (!view.idle()) { view.coreUpdate(Dt); view.frames++; }
                }, 128, 16);
            }
#endif
        }
    }

    private void Save()
    {
        var path = Environment.GetEnvironmentVariable("SIMPLESCROLL_BENCH_OUTPUT");
        if (string.IsNullOrEmpty(path)) throw new InvalidOperationException("SIMPLESCROLL_BENCH_OUTPUT is required.");
        File.WriteAllText(path, JsonUtility.ToJson(_report, true));
    }

    [UnityTest]
    public IEnumerator Compare()
    {
        yield return null;
#if BENCH_CURRENT
        _report.variant = "current";
#else
        _report.variant = "baseline";
#endif
        _report.unity = Application.unityVersion;
        _report.cpu = SystemInfo.processorType;
        _report.os = SystemInfo.operatingSystem;
        _report.processorCount = SystemInfo.processorCount;
        _report.timerFrequency = Stopwatch.Frequency;
        _report.profilerEnabled = UnityEngine.Profiling.Profiler.enabled;
        _allocationOnly = Environment.GetEnvironmentVariable("SIMPLESCROLL_BENCH_ALLOC") == "1";
        _report.allocationMeasurement = _allocationOnly ? "GC.Alloc marker event count; separately recorded outside CPU measurements" : "GC.GetAllocatedBytesForCurrentThread returns zero on this runtime; byte fields are invalid, consult separate allocation runs";
        _report.utc = DateTime.UtcNow.ToString("O");
        // JIT/warm-up for both GC counters and timer reads, outside every measured region.
        GC.GetAllocatedBytesForCurrentThread(); Stopwatch.GetTimestamp();
        foreach (var count in new[] { 100, 10000 })
        {
            foreach (var name in new[] { "FixedListScroll", "FixedGridScroll", "SizedListScroll", "LazyLayoutListScroll", "CarouselScroll" })
            {
                Cold(name, count);
                ComponentCases(name, count, 1);
                ComponentCases(name, count, 0);
            }
            MeasuredCases(count);
        }
        foreach (var count in new[] { 10, 100, 1000 })
        foreach (var loop in new[] { false, true }) IndicatorCases(count, loop);
        CoreCases();
        Save();
        Assert.That(_report.rows.Count, Is.GreaterThan(100));
        yield return null;
    }
}
