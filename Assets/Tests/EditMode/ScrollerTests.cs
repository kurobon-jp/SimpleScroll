using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace SimpleScroll.Tests
{
    public class ScrollerTests
    {
        private const BindingFlags InternalInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly Type ScrollerType = typeof(FixedListScroll).Assembly.GetType("SimpleScroll.Scroller");
        private object _scroller;

        private void Create(int axis)
        {
            _scroller = Activator.CreateInstance(ScrollerType, true);
            ScrollerType.GetField("_axis", InternalInstance).SetValue(_scroller, (RectTransform.Axis)axis);
            Call("Initialize", 1000f);
        }

        private object Get(string name) => ScrollerType.GetProperty(name, InternalInstance).GetValue(_scroller);
        private void Set(string name, object value) => ScrollerType.GetProperty(name, InternalInstance).SetValue(_scroller, value);
        private object Call(string name, params object[] args) => ScrollerType.GetMethod(name, InternalInstance).Invoke(_scroller, args);

        [TestCase(0, ScrollEase.Linear, 0.25f)]
        [TestCase(1, ScrollEase.Linear, 0.25f)]
        [TestCase(0, ScrollEase.InQuad, 0.0625f)]
        [TestCase(1, ScrollEase.InQuad, 0.0625f)]
        [TestCase(0, ScrollEase.OutQuad, 0.4375f)]
        [TestCase(1, ScrollEase.OutQuad, 0.4375f)]
        [TestCase(0, ScrollEase.InOutQuad, 0.125f)]
        [TestCase(1, ScrollEase.InOutQuad, 0.125f)]
        [TestCase(0, ScrollEase.InCubic, 0.015625f)]
        [TestCase(1, ScrollEase.InCubic, 0.015625f)]
        [TestCase(0, ScrollEase.OutCubic, 0.578125f)]
        [TestCase(1, ScrollEase.OutCubic, 0.578125f)]
        [TestCase(0, ScrollEase.InOutCubic, 0.0625f)]
        [TestCase(1, ScrollEase.InOutCubic, 0.0625f)]
        public void TimedMovementUsesEasingAndFinishesAtRequestedTime(int axis, ScrollEase easing, float quarter)
        {
            Create(axis);
            var direction = axis == 0 ? -1f : 1f;
            Call("ScrollTo", 800f * direction, 1f, easing);
            Call("Update", 0f);
            Assert.That(Get("ScrollPosition"), Is.EqualTo(0f));
            Call("Update", 0.25f);
            Assert.That(Get("ScrollPosition"), Is.EqualTo(800f * direction * quarter).Within(0.001f));
            Call("Update", 0.5f);
            Assert.That(Get("IsSnapping"), Is.True);
            Call("Update", 0.25f);
            Assert.That(Get("ScrollPosition"), Is.EqualTo(800f * direction));
            Assert.That(Get("IsIdling"), Is.True);
        }

        [Test]
        public void VerySmallTimedMoveStillHonorsDuration()
        {
            Create(1);
            Call("ScrollTo", 0.0001f, 1f, ScrollEase.Linear);
            Call("Update", 0.25f);
            Assert.That(Get("IsSnapping"), Is.True);
            Assert.That((float)Get("ScrollPosition"), Is.EqualTo(0.000025f).Within(0.0000001f));
            Call("Update", 0.75f);
            Assert.That(Get("IsIdling"), Is.True);
            Assert.That(Get("ScrollPosition"), Is.EqualTo(0.0001f));
        }

        [Test]
        public void UndefinedEasingDoesNotCancelCurrentMovement()
        {
            Create(1);
            Call("ScrollTo", 800f, 1f, ScrollEase.Linear);
            var exception = Assert.Throws<TargetInvocationException>(() => Call("ScrollTo", 100f, 1f, (ScrollEase)999));
            Assert.That(exception.InnerException, Is.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(Get("TargetPosition"), Is.EqualTo(800f));
        }

        [TestCase(0)]
        [TestCase(1)]
        public void TimedRetargetingKeepsTheOriginalDeadline(int axis)
        {
            Create(axis);
            var direction = axis == 0 ? -1f : 1f;
            Call("ScrollTo", 800f * direction, 1f, ScrollEase.Linear);
            Call("Update", 0.25f);
            Call("SetTargetPosition", 600f * direction);
            Assert.That(Get("ScrollPosition"), Is.EqualTo(200f * direction));
            Call("Update", 0.25f);
            Assert.That(Get("IsSnapping"), Is.True);
            Call("Update", 0.5f);
            Assert.That(Get("ScrollPosition"), Is.EqualTo(600f * direction));
            Assert.That(Get("IsIdling"), Is.True);
        }

        [TestCase(0)]
        [TestCase(1)]
        public void TimedMovementRebasesAfterExtentClampsItsPosition(int axis)
        {
            Create(axis);
            var direction = axis == 0 ? -1f : 1f;
            Call("MoveTo", 800f * direction, false);
            Call("ScrollTo", 100f * direction, 1f, ScrollEase.Linear);
            Call("Update", 0.25f);
            Assert.That(Get("ScrollPosition"), Is.EqualTo(625f * direction));
            Call("Initialize", 500f);
            Assert.That(Get("ScrollPosition"), Is.EqualTo(500f * direction));
            Call("Update", 0.1f);
            Assert.That((float)Get("ScrollPosition") * direction, Is.EqualTo(446.6667f).Within(0.001f));
            Call("Update", 0.65f);
            Assert.That(Get("ScrollPosition"), Is.EqualTo(100f * direction));
            Assert.That(Get("IsIdling"), Is.True);
        }

        [TestCase(0)]
        [TestCase(1)]
        public void TimedMovementCanShiftStopAndRestart(int axis)
        {
            Create(axis);
            var direction = axis == 0 ? -1f : 1f;
            Call("ScrollTo", 800f * direction, 1f, ScrollEase.Linear);
            Call("Update", 0.25f);
            Call("ShiftPosition", 50f * direction);
            Call("Update", 0.25f);
            Assert.That(Get("ScrollPosition"), Is.EqualTo(450f * direction).Within(0.001f));
            Call("Stop");
            Call("Update", 10f);
            Assert.That(Get("ScrollPosition"), Is.EqualTo(450f * direction).Within(0.001f));
            Call("ScrollTo", 600f * direction, 0f, ScrollEase.Linear);
            Assert.That(Get("ScrollPosition"), Is.EqualTo(600f * direction));
            Assert.That(Get("IsIdling"), Is.True);
        }

        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void InvalidDurationDoesNotCancelCurrentMovement(float duration)
        {
            Create(1);
            Call("ScrollTo", 800f, 1f, ScrollEase.Linear);
            var exception = Assert.Throws<TargetInvocationException>(() => Call("ScrollTo", 100f, duration, ScrollEase.Linear));
            Assert.That(exception.InnerException, Is.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(Get("TargetPosition"), Is.EqualTo(800f));
            Assert.That(Get("IsSnapping"), Is.True);
        }

        [TestCase(0)]
        [TestCase(1)]
        public void TimedCompletionListenerCanStartTheNextMove(int axis)
        {
            Create(axis);
            var direction = axis == 0 ? -1f : 1f;
            var change = new ScrollEvent();
            ScrollerType.GetField("_onValueChanged", InternalInstance).SetValue(_scroller, change);
            change.AddListener(value =>
            {
                if (value != 400f * direction) return;
                Assert.That(Get("IsIdling"), Is.True);
                Call("ScrollTo", 800f * direction, 1f, ScrollEase.Linear);
            });
            Call("ScrollTo", 400f * direction, 1f, ScrollEase.Linear);
            Call("Update", 1f);
            Assert.That(Get("TargetPosition"), Is.EqualTo(800f * direction));
            Assert.That(Get("IsSnapping"), Is.True);
            Call("Update", 1f);
            Assert.That(Get("ScrollPosition"), Is.EqualTo(800f * direction));
        }

        [TestCase(0, ScrollState.Snapping)]
        [TestCase(1, ScrollState.Snapping)]
        [TestCase(0, ScrollState.Coasting)]
        [TestCase(1, ScrollState.Coasting)]
        public void StopClearsMovementAndIdleUpdatesDoNotMove(int axis, ScrollState state)
        {
            Create(axis);
            var direction = axis == 0 ? -1f : 1f;
            Call("MoveTo", 200f * direction, false);
            Call("MoveTo", 800f * direction, true);
            Set("State", state);
            ScrollerType.GetField("_velocity", InternalInstance).SetValue(_scroller, 300f * direction);
            Call("Stop");
            for (var frame = 0; frame < 5; frame++)
            {
                Assert.That(Call("Update", 0.02f), Is.EqualTo(0f));
                Assert.That(Get("ScrollPosition"), Is.EqualTo(200f * direction));
                Assert.That(Get("TargetPosition"), Is.EqualTo(200f * direction));
                Assert.That(Get("Velocity"), Is.EqualTo(0f));
                Assert.That(Get("State"), Is.EqualTo(ScrollState.Idle));
            }
            Call("MoveTo", 500f * direction, false);
            Assert.That(Get("ScrollPosition"), Is.EqualTo(500f * direction));
            Assert.That(Call("Update", 0.02f), Is.EqualTo(0f));
        }

        [TestCase(0, false, false)]
        [TestCase(1, false, false)]
        [TestCase(0, false, true)]
        [TestCase(1, false, true)]
        [TestCase(0, true, false)]
        [TestCase(1, true, false)]
        [TestCase(0, true, true)]
        [TestCase(1, true, true)]
        public void CompletionListenerCanStartAnotherMovement(int axis, bool smooth, bool nextSmooth)
        {
            Create(axis);
            Call("Initialize", 2000f);
            var direction = axis == 0 ? -1f : 1f;
            var destination = 800f * direction;
            var nextDestination = 1200f * direction;
            var notifications = 0;
            var changed = new ScrollEvent();
            ScrollerType.GetField("_onValueChanged", InternalInstance).SetValue(_scroller, changed);
            changed.AddListener(value =>
            {
                if (value != destination) return;
                notifications++;
                Assert.That(Get("State"), Is.EqualTo(ScrollState.Idle), "Completion must be finalized before notification.");
                Assert.That(Get("TargetPosition"), Is.EqualTo(destination));
                Call("MoveTo", nextDestination, nextSmooth);
            });
            Call("MoveTo", destination, smooth);
            for (var frame = 0; frame < 1000 && notifications == 0; frame++) Call("Update", 0.02f);
            Assert.That(notifications, Is.EqualTo(1));
            Assert.That(Get("TargetPosition"), Is.EqualTo(nextDestination), "The listener's destination must survive notification.");
            Assert.That(Get("State"), Is.EqualTo(nextSmooth ? ScrollState.Snapping : ScrollState.Idle));
            Assert.That(Get("ScrollPosition"), Is.EqualTo(nextSmooth ? destination : nextDestination));
            for (var frame = 0; frame < 1000 && !(bool)Get("IsIdling"); frame++) Call("Update", 0.02f);
            Assert.That(Get("ScrollPosition"), Is.EqualTo(nextDestination));
            Assert.That(Get("State"), Is.EqualTo(ScrollState.Idle));
        }

        [TestCase(0)]
        [TestCase(1)]
        public void LayoutShiftPreservesDistanceToTarget(int axis)
        {
            Create(axis);
            var direction = axis == 0 ? -1f : 1f;
            Call("MoveTo", 200f * direction, false);
            Call("MoveTo", 800f * direction, true);
            Call("ShiftPosition", 50f * direction);
            Assert.That(Get("ScrollPosition"), Is.EqualTo(250f * direction));
            Assert.That(Get("TargetPosition"), Is.EqualTo(850f * direction));
            Assert.That(Get("State"), Is.EqualTo(ScrollState.Snapping));
            Call("Stop");
            Call("ShiftPosition", -50f * direction);
            Assert.That(Get("TargetPosition"), Is.EqualTo(Get("ScrollPosition")));
            Assert.That(Call("Update", 0.02f), Is.EqualTo(0f));
        }

        [TestCase(0)]
        [TestCase(1)]
        public void RetargetingCoastingPreservesVelocity(int axis)
        {
            Create(axis);
            Set("State", ScrollState.Coasting);
            ScrollerType.GetField("_velocity", InternalInstance).SetValue(_scroller, 300f);
            var velocity = Get("Velocity");
            Call("SetTargetPosition", axis == 0 ? -800f : 800f);
            Assert.That(Get("Velocity"), Is.EqualTo(velocity));
            Assert.That(Get("State"), Is.EqualTo(ScrollState.Coasting));
        }

        [TestCase(0, 1f / 30f)]
        [TestCase(1, 1f / 30f)]
        [TestCase(0, 1f / 120f)]
        [TestCase(1, 1f / 120f)]
        public void SnappingFinishesAtDestinationAtDifferentFrameRates(int axis, float deltaTime)
        {
            Create(axis);
            var expected = axis == 0 ? -800f : 800f;
            Call("MoveTo", expected, true);
            for (var frame = 0; frame < 3600 && !(bool)Get("IsIdling"); frame++) Call("Update", deltaTime);
            Assert.That(Get("ScrollPosition"), Is.EqualTo(expected));
            Assert.That(Get("State"), Is.EqualTo(ScrollState.Idle));
            Assert.That(Call("Update", deltaTime), Is.EqualTo(0f));
        }

        [TestCase(0)]
        [TestCase(1)]
        public void ZeroDeltaTimeDoesNotCompletePendingMovement(int axis)
        {
            Create(axis);
            Call("MoveTo", axis == 0 ? -800f : 800f, true);
            Assert.That(Call("Update", 0f), Is.EqualTo(0f));
            Assert.That(Get("ScrollPosition"), Is.EqualTo(0f));
            Assert.That(Get("State"), Is.EqualTo(ScrollState.Snapping));
        }

        [TestCase(0)]
        [TestCase(1)]
        public void SnappingCompletesWhenPositiveStepRoundsToCurrentFloat(int axis)
        {
            Create(axis);
            var direction = axis == 0 ? -1f : 1f;
            Call("MoveTo", 300f * direction, false);
            Call("MoveTo", 300.01f * direction, true);
            Call("Update", 0.0001f);
            Assert.That(Get("ScrollPosition"), Is.EqualTo(300f * direction));
            Assert.That(Get("State"), Is.EqualTo(ScrollState.Snapping));
            for (var frame = 0; frame < 5000 && !(bool)Get("IsIdling"); frame++) Call("Update", 0.0001f);
            Assert.That(Get("ScrollPosition"), Is.EqualTo(300.01f * direction));
            Assert.That(Get("State"), Is.EqualTo(ScrollState.Idle));
        }

        [TestCase(0)]
        [TestCase(1)]
        public void CoastingReturnsFromOverscrollAndFinishesWithinBounds(int axis)
        {
            Create(axis);
            var direction = axis == 0 ? -1f : 1f;
            Call("MoveTo", 900f * direction, false);
            Set("State", ScrollState.Coasting);
            ScrollerType.GetField("_velocity", InternalInstance).SetValue(_scroller, 6000f * direction);
            Call("SetTargetPosition", 1900f * direction);
            for (var frame = 0; frame < 1000 && !(bool)Get("IsIdling"); frame++) Call("Update", 0.02f);
            Assert.That(Get("ScrollPosition"), Is.EqualTo(1000f * direction));
            Assert.That(Get("State"), Is.EqualTo(ScrollState.Idle));
        }

        [TestCase(0)]
        [TestCase(1)]
        public void InfiniteScrollAllowsMovementInBothDirections(int axis)
        {
            Create(axis);
            Call("Initialize", float.PositiveInfinity);
            Call("MoveTo", -200f, false);
            Assert.That(Get("ScrollPosition"), Is.EqualTo(-200f));
            Call("MoveTo", 200f, false);
            Assert.That(Get("ScrollPosition"), Is.EqualTo(200f));
        }

        [TestCase(0)]
        [TestCase(1)]
        public void ResizeConstrainsActiveTarget(int axis)
        {
            Create(axis);
            var direction = axis == 0 ? -1f : 1f;
            Call("MoveTo", 200f * direction, false);
            Call("MoveTo", 800f * direction, true);
            Call("Initialize", 100f);
            Assert.That(Get("ScrollPosition"), Is.EqualTo(100f * direction));
            Assert.That(Get("TargetPosition"), Is.EqualTo(100f * direction));
            Call("Update", 0.02f);
            Assert.That(Get("State"), Is.EqualTo(ScrollState.Idle));
        }
    }
}
