using System;
using UnityEngine;

namespace DynamicLights
{
    /// <summary>
    /// The game draws no shadow further than about 80 m from the camera, whatever a light asks for. When a gun beyond that fires, the limit goes up for a few seconds. The sun shares the
    /// limit: its shadow pictures are divided anew, so that those close to the camera stay as sharp. With only one picture for the sun (low shadow quality) that is not possible, then
    /// the limit goes up at night only.
    /// </summary>
    internal static class Reach
    {
        private static float _base, _ours = -1f, _until, _wanted, _two; private static Vector3 _four; private static int _cascades; private static bool _told;

        /// <summary>A light is on and should be seen with shadows this far from the camera.</summary>
        internal static void Need(float far) { float now = Time.unscaledTime; if (now >= _until) _wanted = 0f; _wanted = Mathf.Max(_wanted, far); _until = now + 10f; }

        /// <summary>What the game wants at the moment.</summary>
        internal static float Game { get { float now = QualitySettings.shadowDistance; return _ours > 0f && Mathf.Abs(now - _ours) < .01f ? _base : now; } }

        /// <summary>Every frame, after the game has set its own distance.</summary>
        internal static void Tick()
        {
            float game = Game, want = Time.unscaledTime < _until ? _wanted * 1.15f : 0f; // shadows fade out over the last part of the distance
            if (want <= game || game <= 1f || QualitySettings.shadowCascades <= 1 && !Night()) { Back(game); return; }
            if (_ours < 0f) { _cascades = QualitySettings.shadowCascades; _two = QualitySettings.shadowCascade2Split; _four = QualitySettings.shadowCascade4Split; }
            _base = game; _ours = want; QualitySettings.shadowDistance = want; float part = game / want;
            if (_cascades == 4) QualitySettings.shadowCascade4Split = _four * part; else if (_cascades == 2) QualitySettings.shadowCascade2Split = _two * part;
            if (!_told) { _told = true; Plugin.Log.LogDebug(FormattableString.Invariant($"Distant flash: shadows up to {want:0} m for a moment, the game stops at {game:0} m; {_cascades} shadow pictures for the sun")); }
        }

        internal static void Back(float game)
        {
            if (_ours < 0f) return; _ours = -1f; QualitySettings.shadowDistance = game;
            if (_cascades == 4) QualitySettings.shadowCascade4Split = _four; else if (_cascades == 2) QualitySettings.shadowCascade2Split = _two;
        }

        private static bool Night() { var sky = TOD_Sky.Instance; return sky != null && sky.IsNight; }
    }
}
