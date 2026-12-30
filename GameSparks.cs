using System;
using System.Collections.Generic;
using UnityEngine;

namespace DynamicLights
{
    /// <summary>
    /// The game's own sparks, those of a bullet on metal, in the color of the tracer: a copy of the game's spark
    /// object with another tint, fed with the numbers of the game (speed, drag, wobble, thickness). The flash is
    /// the game's own too. Everything comes from the running game, nothing of it is in this mod. The original
    /// objects stay as they are.
    /// </summary>
    internal static class GameSparks
    {
        private const string CopyName = "Dynamic tracer sparks";
        private const int MostCopies = 8;
        private static readonly int TintProperty = Shader.PropertyToID("_TintColor");
        private static readonly List<(SimpleSparksRenderer Sparks, Material Paint, Color Color)> Copies =
            new List<(SimpleSparksRenderer, Material, Color)>();
        private static SimpleSparksAdapter _gameSparks;
        private static ParticleSystemAdapter _gameFlash;
        private static ParticleSystemAdapter _gameBurst;
        private static float _nextSearch;
        private static float _tintBrightness;
        private static int _nextCopy;
        private static bool _broken;

        /// <summary>Something went wrong with the game's objects: ours from now on.</summary>
        internal static void Broken(Exception error)
        {
            _broken = true;
            Plugin.Log.LogWarning($"The game's sparks do not work, tracer hits get ours: {error}");
        }

        /// <summary>False: the game has no such sparks at the moment, then ours are drawn.</summary>
        internal static bool Ready()
        {
            if (_broken)
            {
                return false;
            }

            if (_gameSparks != null && _gameSparks.SimpleSparksObject != null)
            {
                return true;
            }

            if (Time.unscaledTime < _nextSearch)
            {
                return false;
            }

            _nextSearch = Time.unscaledTime + 5f;
            Copies.Clear();
            _nextCopy = 0;
            _gameSparks = null;
            _gameFlash = _gameBurst = null;

            foreach (var adapter in UnityEngine.Object.FindObjectsByType<SimpleSparksAdapter>(FindObjectsSortMode.None))
            {
                if (adapter != null && adapter.gameObject.name == "SimpleSparksRenderer"
                    && adapter.SimpleSparksObject != null)
                {
                    _gameSparks = adapter;
                    break;
                }
            }

            if (_gameSparks == null)
            {
                Plugin.Log.LogDebug("The game's sparks were not found, tracer hits get ours.");
                return false;
            }

            foreach (var adapter in UnityEngine.Object.FindObjectsByType<ParticleSystemAdapter>(
                FindObjectsSortMode.None))
            {
                if (adapter == null)
                {
                    continue;
                }

                string name = adapter.gameObject.name;

                if (name == "Effect Spark" && _gameFlash == null)
                {
                    _gameFlash = adapter;
                }
                else if (name == "Effect Sparks" && _gameBurst == null)
                {
                    _gameBurst = adapter;
                }
            }

            foreach (var curve in new[]
            {
                _gameSparks.LifetimeCurve,
                _gameSparks.SpeedCurve,
                _gameSparks.GravityCurve,
                _gameSparks.DragCurve
            }

            )
            {
                if (curve.Values == null || curve.Values.Length < 128)
                {
                    throw new InvalidOperationException("curve without values");
                }
            }

            foreach (var curve in new[]
            {
                _gameSparks.EmissionCurve,
                _gameSparks.SizeCurve,
                _gameSparks.TurbulenceAmplitudeCurve,
                _gameSparks.TurbulenceFrequencyCurve
            }

            )
            {
                if (curve.Values == null || curve.Values.Length < 128)
                {
                    throw new InvalidOperationException("byte curve without values");
                }
            }

            var material = _gameSparks.SimpleSparksObject.GetComponent<MeshRenderer>()?.sharedMaterial;
            _tintBrightness = material != null && material.HasProperty(TintProperty)
                ? material.GetColor(TintProperty).maxColorComponent : 2f;
            Plugin.Log.LogDebug(
                $"The game's sparks found, tint {_tintBrightness:0.##}, "
                + $"flash {_gameFlash != null}, {_gameBurst != null}");
            return true;
        }

        /// <summary>
        /// color: brightest part 1. One copy for each color, the oldest is painted over when there are too many.
        /// </summary>
        private static SimpleSparksRenderer CopyFor(Color color)
        {
            for (int index = Copies.Count - 1; index >= 0; index--)
            {
                var copy = Copies[index];

                if (copy.Sparks == null || copy.Paint == null)
                {
                    Copies.RemoveAt(index);
                    continue;
                }

                if (Mathf.Abs(copy.Color.r - color.r) + Mathf.Abs(copy.Color.g - color.g)
                    + Mathf.Abs(copy.Color.b - color.b) < .03f)
                {
                    return copy.Sparks;
                }
            }

            (SimpleSparksRenderer Sparks, Material Paint, Color Color) result;

            if (Copies.Count >= MostCopies)
            {
                _nextCopy %= Copies.Count;
                result = Copies[_nextCopy];
                result.Color = color;
                Copies[_nextCopy++] = result;
            }
            else
            {
                var original = _gameSparks.SimpleSparksObject.transform;
                var clone = UnityEngine.Object.Instantiate(original.gameObject, original.parent);
                clone.name = CopyName;
                clone.transform.SetPositionAndRotation(original.position, original.rotation);

                for (int index = clone.transform.childCount - 1; index >= 0; index--)
                {
                    // only the sparks themselves
                    UnityEngine.Object.Destroy(clone.transform.GetChild(index).gameObject);
                }

                var meshRenderer = clone.GetComponent<MeshRenderer>();
                result = (clone.GetComponent<SimpleSparksRenderer>(), meshRenderer.material, color);
                Copies.Add(result);
            }

            result.Paint.SetColor(TintProperty, new Color(color.r * _tintBrightness, color.g * _tintBrightness,
                color.b * _tintBrightness, 1f));
            return result.Sparks;
        }

        /// <summary>
        /// One spark, like SimpleSparksAdapter.Emit: one place on the game's curves decides everything about it.
        /// delay: from now, in s.
        /// </summary>
        private static void EmitSpark(SimpleSparksRenderer sparksRenderer, Vector3 position, Vector3 direction,
            float delay, float speedShare, float strength)
        {
            int sample = UnityEngine.Random.Range(0, 128);
            float ValueOf(SimpleSparksAdapter.CurveValue curve) => curve.Values[sample];
            byte ByteValueOf(SimpleSparksAdapter.ByteCurveValue curve) => curve.Values[sample];
            sparksRenderer.EmitSeg(position, direction * (ValueOf(_gameSparks.SpeedCurve) * speedShare),
                Time.time + delay, ValueOf(_gameSparks.GravityCurve), ValueOf(_gameSparks.DragCurve),
                ValueOf(_gameSparks.LifetimeCurve), (byte)Mathf.Clamp(ByteValueOf(_gameSparks.EmissionCurve) * strength,
                0f, 255f), ByteValueOf(_gameSparks.SizeCurve), ByteValueOf(_gameSparks.TurbulenceAmplitudeCurve),
                ByteValueOf(_gameSparks.TurbulenceFrequencyCurve));
        }

        /// <summary>Flash and sparks at the moment of the hit. flash: of the game's, 0 to 1.</summary>
        internal static void Hit(Vector3 position, Vector3 normal, Color color, int sparkCount, float flash)
        {
            var start = position + normal * .01f;

            if (flash > .01f)
            {
                EmitFlash(_gameFlash, start, normal, color, flash);
                EmitFlash(_gameBurst, start, normal, color, flash);
            }

            if (sparkCount <= 0)
            {
                return;
            }

            var sparksRenderer = CopyFor(color);

            for (int index = 0; index < sparkCount; index++)
            {
                EmitSpark(sparksRenderer, start, normal + UnityEngine.Random.onUnitSphere, 0f, 1f, 1f);
            }
        }

        /// <summary>
        /// The sparks that come out of the hole for as long as the bullet burns, all at once: each has its own
        /// start.
        /// </summary>
        internal static void Burn(Vector3 position, Vector3 normal, Color color, int sparkCount, float duration)
        {
            if (sparkCount <= 0)
            {
                return;
            }

            var start = position + normal * .01f;
            var sparksRenderer = CopyFor(color);

            for (int index = 0; index < sparkCount; index++)
            {
                float delay = duration * .85f * (index + UnityEngine.Random.value) / sparkCount;
                EmitSpark(sparksRenderer, start, normal + UnityEngine.Random.onUnitSphere, delay, .55f,
                    .4f + .6f * HitShape.BurnLeft(delay / duration));
            }
        }

        private static void EmitFlash(ParticleSystemAdapter adapter, Vector3 position, Vector3 normal, Color color,
            float strength)
        {
            if (adapter == null || adapter.ParticleSystemObject == null)
            {
                return;
            }

            var gameColor = adapter.Color;
            byte Tinted(byte gameValue, float share) => (byte)Mathf.Clamp(
                gameValue * Mathf.Pow(Mathf.Clamp01(share * strength), 1f / 2.2f), 0f, 255f);

            try
            {
                adapter.Color = new Color32(Tinted(gameColor.r, color.r), Tinted(gameColor.g, color.g),
                    Tinted(gameColor.b, color.b), gameColor.a);
                adapter.Emit(position, normal);
            }
            finally
            {
                adapter.Color = gameColor;
            }
        }
    }
}
