using System;
using UnityEngine;

namespace DynamicLights
{
    /// <summary>
    /// The game draws no shadow further than about 80 m from the camera, whatever a light asks for. When a gun
    /// beyond that fires, the limit goes up for a few seconds. The sun shares the limit: its shadow pictures are
    /// divided anew, so that those close to the camera stay as sharp. With only one picture for the sun (low
    /// shadow quality) that is not possible, then the limit goes up at night only.
    /// </summary>
    internal static class Reach
    {
        private static float _gameDistance;
        private static float _raisedDistance = -1f;
        private static float _raisedUntil;
        private static float _wantedDistance;
        private static float _gameSplitTwo;
        private static Vector3 _gameSplitFour;
        private static int _cascades;
        private static bool _logged;

        /// <summary>A light is on and should be seen with shadows this far from the camera.</summary>
        internal static void Request(float distance)
        {
            float now = Time.unscaledTime;

            if (now >= _raisedUntil)
            {
                _wantedDistance = 0f;
            }

            _wantedDistance = Mathf.Max(_wantedDistance, distance);
            _raisedUntil = now + 10f;
        }

        /// <summary>What the game wants at the moment.</summary>
        internal static float GameDistance
        {
            get
            {
                float now = QualitySettings.shadowDistance;
                return _raisedDistance > 0f && Mathf.Abs(now - _raisedDistance) < .01f ? _gameDistance : now;
            }
        }

        /// <summary>Every frame, after the game has set its own distance.</summary>
        internal static void Tick()
        {
            // shadows fade out over the last part of the distance
            float gameDistance = GameDistance;
            float wantedDistance = Time.unscaledTime < _raisedUntil ? _wantedDistance * 1.15f : 0f;

            if (wantedDistance <= gameDistance || gameDistance <= 1f
                || QualitySettings.shadowCascades <= 1 && !IsNight())
            {
                Restore(gameDistance);
                return;
            }

            if (_raisedDistance < 0f)
            {
                _cascades = QualitySettings.shadowCascades;
                _gameSplitTwo = QualitySettings.shadowCascade2Split;
                _gameSplitFour = QualitySettings.shadowCascade4Split;
            }

            _gameDistance = gameDistance;
            _raisedDistance = wantedDistance;
            QualitySettings.shadowDistance = wantedDistance;
            float share = gameDistance / wantedDistance;

            if (_cascades == 4)
            {
                QualitySettings.shadowCascade4Split = _gameSplitFour * share;
            }
            else if (_cascades == 2)
            {
                QualitySettings.shadowCascade2Split = _gameSplitTwo * share;
            }

            if (!_logged)
            {
                _logged = true;
                Plugin.Log.LogDebug(
                    FormattableString.Invariant($"Distant flash: shadows up to {wantedDistance:0} m for a moment, ")
                    + FormattableString.Invariant($"the game stops at {gameDistance:0} m; ")
                    + FormattableString.Invariant($"{_cascades} shadow pictures for the sun"));
            }
        }

        internal static void Restore(float gameDistance)
        {
            if (_raisedDistance < 0f)
            {
                return;
            }

            _raisedDistance = -1f;
            QualitySettings.shadowDistance = gameDistance;

            if (_cascades == 4)
            {
                QualitySettings.shadowCascade4Split = _gameSplitFour;
            }
            else if (_cascades == 2)
            {
                QualitySettings.shadowCascade2Split = _gameSplitTwo;
            }
        }

        private static bool IsNight()
        {
            var sky = TOD_Sky.Instance;
            return sky != null && sky.IsNight;
        }
    }
}
