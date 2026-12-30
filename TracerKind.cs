using System;
using System.Collections.Generic;
using EFT.Ballistics;
using EFT.InventoryLogic;
using UnityEngine;

namespace DynamicLights
{
    /// <summary>
    /// The game's list of tracers does not say what was fired. So this notes, for each place in the list, the
    /// kind of round and how far it has flown, while the game fills the list.
    /// </summary>
    internal static class TracerKind
    {
        internal enum Kind : byte
        {
            Unknown,
            Small,
            Rifle,
            Flare
        }

        private struct Note
        {
            public int Frame;
            public Kind Kind;
            public float Distance;
            public Vector3 Start;
            public bool ByOtherMod;
            public bool OwnShot;
        }

        // m: the game starts a bullet a fifth of the length of the weapon behind the muzzle
        private const float StartsBehindMuzzle = .3f;
        private static Note[] _notes = new Note[64];
        private static readonly Dictionary<Key, Kind> KnownRounds = new Dictionary<Key, Kind>();
        private static int _errors;
        private static readonly HashSet<string> PistolCalibers =
            CaliberSet("9x18PM 9x18PMM 9x19PARA 127x33 9x21 9x33R 1143x23ACP 762x25TT 57x28 46x30 22LR 10x25 9x17 "
                + "11x33R 12g 20g 23x75");
        private static readonly HashSet<string> FlareCalibers = CaliberSet("26x75 20x1mm 30x29 40mmRU 40x46 725");

        private static HashSet<string> CaliberSet(string names)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string name in names.Split(' '))
            {
                set.Add("Caliber" + name);
            }

            return set;
        }

        /// <summary>Rounds of other mods that are in no list count as rifle rounds.</summary>
        internal static Kind KindOf(string caliber) => string.IsNullOrEmpty(caliber)
            ? Kind.Unknown : FlareCalibers.Contains(caliber) ? Kind.Flare : PistolCalibers.Contains(caliber)
            ? Kind.Small : Kind.Rifle;

        public static void BeforeTracerAdded(TracersLight __instance, out int __state)
        {
            __state = -1;

            try
            {
                __state = __instance.Tracers()?.Count ?? -1;
            }
            catch (Exception)
            {
            }
        }

        public static void AfterTracerAdded(TracersLight __instance, Shot __0, int __state)
        {
            if (__state < 0 || _errors >= 3)
            {
                return;
            }

            try
            {
                var list = __instance.Tracers();

                if (list == null || list.Count != __state + 1)
                {
                    return;
                }

                if (__state >= _notes.Length)
                {
                    Array.Resize(ref _notes, __state * 2);
                }

                // not one that bounced off
                bool firstFlight = __0.Parent == null && __0.FragmentIndex == 0;
                _notes[__state] = new Note
                {
                    Frame = Time.frameCount,
                    Kind = KindOf(__0),
                    Distance = (list[__state].PositionShift - __0.StartPosition).magnitude - (firstFlight
                    ? StartsBehindMuzzle : 0f),
                    OwnShot = firstFlight && (__0.Player?.iPlayer?.IsYourPlayer ?? false)
                };
            }
            catch (Exception error)
            {
                if (++_errors <= 3)
                {
                    Plugin.Log.LogError($"Kind of tracer: {error}");
                }
            }
        }

        /// <summary>
        /// For mods that put tracers into the list of the game themselves: right after adding one, its place in
        /// the list, the caliber ("Caliber556x45NATO") and where the bullet started. Found by name, so keep it.
        /// </summary>
        public static void Tell(int place, string caliber, Vector3 start)
        {
            if (place < 0 || place > 4096)
            {
                return;
            }

            if (place >= _notes.Length)
            {
                Array.Resize(ref _notes, Math.Max(place + 1, _notes.Length * 2));
            }

            _notes[place] = new Note
            {
                Frame = Time.frameCount,
                Kind = KindOf(caliber),
                Distance = float.MaxValue,
                Start = start,
                ByOtherMod = true
            };
        }

        private static Kind KindOf(Shot shot)
        {
            var round = shot.Ammo?.Template;

            if (round == null)
            {
                return Kind.Unknown;
            }

            if (KnownRounds.TryGetValue(Key.Of(round), out var kind))
            {
                return kind;
            }

            return KnownRounds[Key.Of(round)] = KindOf(round.TryCast<AmmoTemplate>()?.Caliber);
        }

        /// <summary>Fired by the player, and has not bounced off anything.</summary>
        internal static bool IsOwnShot(int index) => index < _notes.Length && _notes[index].OwnShot
            && Time.frameCount - _notes[index].Frame <= 1;

        /// <summary>The tracer at this place in the list. speed, m/s: for lists somebody else has filled.</summary>
        internal static Kind KindAt(int index, float speed, Vector3 place, out float distance)
        {
            distance = float.MaxValue;

            if (index < _notes.Length && _notes[index].Kind != Kind.Unknown
                && Time.frameCount - _notes[index].Frame <= 1)
            {
                distance = _notes[index].ByOtherMod ? (place - _notes[index].Start).magnitude : _notes[index].Distance;
                return _notes[index].Kind;
            }

            return speed >= 550f ? Kind.Rifle : Kind.Small;
        }
    }
}
