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

            /// <summary>m, from the gun to the last thing it bounced off.</summary>
            public float FlownBefore;

            /// <summary>s since the shot, over all bounces.</summary>
            public float FlightTime;

            public bool Bounced;
            public float Seed;

            /// <summary>Share of the setting after which this tracer burns at full brightness.</summary>
            public float IgniteShare;

            public Vector3 Start;
            public bool ByOtherMod;
            public bool OwnShot;

            /// <summary>Slow motion of the showcase: below 1. 0: not set, as fast as in the game.</summary>
            public float TimeShare;
        }

        // m: the game starts a bullet a fifth of the length of the weapon behind the muzzle
        private const float StartsBehindMuzzle = .3f;
        private const int MostBounces = 8;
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
                    FlownBefore = FlownBeforeBounce(__0),
                    FlightTime = FlightTimeOf(__0),
                    Bounced = HasBounced(__0),
                    Seed = SeedOf(__0.StartPosition),
                    IgniteShare = IgniteShareOf(__0),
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

        /// <summary>m, from the gun to the last thing this bullet bounced off. 0: it has not bounced.</summary>
        internal static float FlownBeforeBounce(Shot shot)
        {
            float flown = 0f;
            var earlier = shot.Parent;

            for (int bounce = 0; bounce < MostBounces && earlier != null; bounce++)
            {
                flown += (shot.StartPosition - earlier.StartPosition).magnitude;
                shot = earlier;
                earlier = shot.Parent;
            }

            return Mathf.Max(0f, flown - StartsBehindMuzzle);
        }

        /// <summary>s since the shot. The game starts at 0 again after every bounce.</summary>
        internal static float FlightTimeOf(Shot shot)
        {
            float time = 0f;

            for (int bounce = 0; bounce <= MostBounces && shot != null; bounce++)
            {
                time += shot.GetTimeSinceShot;
                shot = shot.Parent;
            }

            return time;
        }

        internal static bool HasBounced(Shot shot)
        {
            var earlier = shot.Parent;

            for (int bounce = 0; bounce < MostBounces && earlier != null; bounce++)
            {
                if (earlier.BulletState == Shot.EBulletState.RicochetHit)
                {
                    return true;
                }

                earlier = earlier.Parent;
            }

            return false;
        }

        /// <summary>So that two bullets do not flicker together.</summary>
        private static float SeedOf(Vector3 start) =>
            Mathf.Repeat(start.x * 7.3f + start.y * 5.9f + start.z * 3.1f, 100f);

        // No two tracers catch fire at the same point: with the setting at 10 m, somewhere from 6 to 10 m.
        private const float LeastIgniteShare = .6f;

        /// <summary>
        /// Differs from bullet to bullet and stays the same as long as one flies. bullet: any number of its own,
        /// for shots from exactly the same place.
        /// </summary>
        internal static float IgniteShareOf(Vector3 start, int bullet)
        {
            unchecked
            {
                uint mixed = (uint)bullet;
                mixed = (mixed ^ (uint)BitConverter.SingleToInt32Bits(start.x)) * 2654435761u;
                mixed = (mixed ^ (mixed >> 15) ^ (uint)BitConverter.SingleToInt32Bits(start.y)) * 2246822519u;
                mixed = (mixed ^ (mixed >> 13) ^ (uint)BitConverter.SingleToInt32Bits(start.z)) * 3266489917u;
                mixed ^= mixed >> 16;
                return Mathf.Lerp(LeastIgniteShare, 1f, (mixed & 0xFFFF) / 65535f);
            }
        }

        private static float IgniteShareOf(Shot shot)
        {
            // the one from the gun, so that it stays the same after a bounce
            var first = shot;

            for (int bounce = 0; bounce < MostBounces && first.Parent != null; bounce++)
            {
                first = first.Parent;
            }

            return IgniteShareOf(first.StartPosition, Key.Of(first).GetHashCode());
        }

        /// <summary>m, how far the streak of the tracer at this place in the list may reach back.</summary>
        internal static float LongestStreakAt(int index, float flownFromGun) => flownFromGun == float.MaxValue
            ? float.MaxValue
            : TracerIgnition.LongestStreak(flownFromGun, Visuals.ActiveGapAtGun * _notes[index].IgniteShare);

        /// <summary>The same for a bullet that has just hit something.</summary>
        internal static float LongestStreakAtHit(Shot shot, float flownFromGun) =>
            TracerIgnition.LongestStreak(flownFromGun, Visuals.ActiveGapAtGun * IgniteShareOf(shot));

        // s, not too large for a sine
        private static float Clock => Mathf.Repeat(Time.time, 600f);

        /// <summary>
        /// Share of the full brightness of the tracer at this place in the list: it grows after the muzzle, flickers
        /// after a bounce and goes out in the end. flownFromGun: see there.
        /// </summary>
        internal static float BrightnessAt(int index, float flownFromGun)
        {
            if (flownFromGun == float.MaxValue)
            {
                // a flare, or nobody knows what
                return 1f;
            }

            var note = _notes[index];
            return TracerIgnition.Brightness(flownFromGun, Visuals.ActiveIgniteDistance * note.IgniteShare)
                * TracerBurnout.Brightness(note.FlightTime, note.Bounced && Visuals.ActiveBounceFlicker,
                    Visuals.ActiveBurnTime, Clock, note.Seed);
        }

        /// <summary>The same for a bullet that has just hit something.</summary>
        internal static float BrightnessAtHit(Shot shot, float flownFromGun) =>
            TracerIgnition.Brightness(flownFromGun, Visuals.ActiveIgniteDistance * IgniteShareOf(shot))
            * TracerBurnout.Brightness(FlightTimeOf(shot), Visuals.ActiveBounceFlicker && HasBounced(shot),
                Visuals.ActiveBurnTime, Clock, SeedOf(shot.StartPosition));

        /// <summary>It has flown for so long that nothing burns any more.</summary>
        internal static bool HasBurntOut(Shot shot)
        {
            float burnTime = Visuals.ActiveBurnTime;
            return burnTime > 0f && FlightTimeOf(shot) >= burnTime + TracerBurnout.FadeTime;
        }

        /// <summary>
        /// m, how far the tracer at this place in the list has flown from the gun. Flares and what nobody knows
        /// burn at full brightness from the start: endless.
        /// </summary>
        internal static float FlownFromGun(int index, Vector3 place)
        {
            if (index >= _notes.Length || Time.frameCount - _notes[index].Frame > 1
                || _notes[index].Kind == Kind.Flare || _notes[index].Kind == Kind.Unknown)
            {
                return float.MaxValue;
            }

            var note = _notes[index];
            return (note.ByOtherMod ? (place - note.Start).magnitude : note.Distance) + note.FlownBefore;
        }

        /// <summary>The same for a bullet that has just hit something.</summary>
        internal static float FlownFromGunAtHit(Shot shot)
        {
            float sinceStart = (shot.HitPoint - shot.StartPosition).magnitude;
            return shot.Parent == null ? sinceStart - StartsBehindMuzzle : sinceStart + FlownBeforeBounce(shot);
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
                IgniteShare = IgniteShareOf(start, 0),
                ByOtherMod = true
            };
        }

        /// <summary>
        /// For mods that replay bullets: right after Tell, what happened before the start given there. flownBefore:
        /// m, from the gun. flightTime: s since the shot. Found by name, so keep it.
        /// </summary>
        public static void TellFlight(int place, float flownBefore, float flightTime, bool bounced)
        {
            if (place >= 0 && place < _notes.Length)
            {
                _notes[place].FlownBefore = flownBefore;
                _notes[place].FlightTime = flightTime;
                _notes[place].Bounced = bounced;
                _notes[place].Seed = SeedOf(_notes[place].Start);
            }
        }

        /// <summary>
        /// For the showcase, right after Tell. flightTime: s since the shot. flownBefore: m, from the gun to the
        /// place where it bounced.
        /// </summary>
        internal static void TellMore(int place, float timeShare, float flightTime, bool bounced, float flownBefore)
        {
            TellFlight(place, flownBefore, flightTime, bounced);

            if (place >= 0 && place < _notes.Length)
            {
                _notes[place].TimeShare = timeShare;
            }
        }

        /// <summary>How fast this tracer moves, 1 as in the game.</summary>
        internal static float TimeShareAt(int index)
        {
            bool known = index < _notes.Length && _notes[index].TimeShare > 0f
                && Time.frameCount - _notes[index].Frame <= 1;
            return known ? _notes[index].TimeShare : 1f;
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

        /// <summary>It has bounced off something since the shot.</summary>
        internal static bool HasBouncedAt(int index) => index < _notes.Length && _notes[index].Bounced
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
