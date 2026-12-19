using System;
using UnityEngine;

namespace SimpleScroll
{
    public enum ScrollEase
    {
        Linear,
        InQuad,
        OutQuad,
        InOutQuad,
        InCubic,
        OutCubic,
        InOutCubic
    }

    internal static class ScrollEasing
    {
        internal static void Validate(float duration, ScrollEase easing, float offset = 0f)
        {
            if (float.IsNaN(offset) || float.IsInfinity(offset))
                throw new ArgumentOutOfRangeException(nameof(offset), "Offset must be finite.");
            if (duration < 0f || float.IsNaN(duration) || float.IsInfinity(duration))
                throw new ArgumentOutOfRangeException(nameof(duration), "Duration must be finite and non-negative.");
            if ((uint)easing > (uint)ScrollEase.InOutCubic)
                throw new ArgumentOutOfRangeException(nameof(easing));
        }

        internal static float Evaluate(ScrollEase easing, float t)
        {
            t = Mathf.Clamp01(t);
            switch (easing)
            {
                case ScrollEase.InQuad: return t * t;
                case ScrollEase.OutQuad: return t * (2f - t);
                case ScrollEase.InOutQuad: return t < 0.5f ? 2f * t * t : 1f - 2f * (1f - t) * (1f - t);
                case ScrollEase.InCubic: return t * t * t;
                case ScrollEase.OutCubic: return 1f - (1f - t) * (1f - t) * (1f - t);
                case ScrollEase.InOutCubic: return t < 0.5f ? 4f * t * t * t : 1f - 4f * (1f - t) * (1f - t) * (1f - t);
                default: return t;
            }
        }
    }
}
