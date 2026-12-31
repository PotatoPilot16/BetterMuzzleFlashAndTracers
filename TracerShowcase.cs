using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using EFT.Ballistics;
using JsonType;
using UnityEngine;
#if !SPT41
using KeyboardShortcut = BepInEx.Unity.IL2CPP.Configuration.KeyboardShortcut;
#endif

namespace DynamicLights
{
    /// <summary>
    /// Shows the tracers without a gun: a key starts a round of scenes around the place where the player stands.
    /// The rounds are only pictures. They go into the list of tracers of the game, so they are drawn, give light
    /// and make sparks like real ones, but no bullet flies and nobody is hurt or alarmed.
    /// </summary>
    internal static class TracerShowcase
    {
        private const string RifleCaliber = "Caliber556x45NATO";
        private const string PistolCaliber = "Caliber9x19PARA";

        // m/s
        private const float RifleSpeed = 940f;
        private const float PistolSpeed = 400f;

        // s
        private const float PauseBeforeScene = 1.5f;
        private const float PauseAfterScene = 1.5f;

        // m
        private const float FurthestHit = 400f;
        private const float SlowMotionLength = 90f;
        private const float WayToBounce = 40f;

        // a ricochet in the game keeps this share of the speed
        private const float SpeedAfterBounce = .7f;
        private const float BounceAngle = 25f;

        private enum Course
        {
            AcrossTheView,
            AwayFromYou,
            TowardsYou
        }

        private sealed class Scene
        {
            public string Name;
            public Course Course;
            public bool Pistol;
            public TaxonomyColor Color;
            public int Rounds;

            /// <summary>Seconds between two rounds.</summary>
            public float Interval;

            /// <summary>1: as fast as in the game.</summary>
            public float TimeShare = 1f;

            public bool Bounced;

            /// <summary>Seconds the round has already flown when it appears.</summary>
            public float FlownFor;
        }

        private sealed class Flight
        {
            public Vector3 Start;
            public Vector3 Direction;
            public float Length;
            public float Speed;
            public float TimeShare;
            public float StartTime;
            public string Caliber;
            public Color Color;
            public bool Bounced;
            public float FlownFor;
            public bool Lands;
            public bool Arrived;
            public Vector3 Normal;
            public MaterialType Material;

            /// <summary>m, from the gun to the place where it bounced.</summary>
            public float FlownBefore;

            /// <summary>Where it goes after a bounce at the end of this stretch. null: it does not bounce.</summary>
            public Flight AfterBounce;
        }

        private static readonly Scene[] Scenes =
        {
            new Scene { Name = "rifle, past you", Course = Course.AcrossTheView, Color = TaxonomyColor.red,
                Rounds = 6, Interval = .35f },
            new Scene { Name = "rifle, away from you", Course = Course.AwayFromYou,
                Color = TaxonomyColor.tracerGreen, Rounds = 6, Interval = .35f },
            new Scene { Name = "rifle, towards you", Course = Course.TowardsYou, Color = TaxonomyColor.red,
                Rounds = 6, Interval = .35f },
            new Scene { Name = "pistol, past you", Course = Course.AcrossTheView, Pistol = true,
                Color = TaxonomyColor.tracerGreen, Rounds = 6, Interval = .35f },
            new Scene { Name = "rifle, full auto", Course = Course.AcrossTheView, Color = TaxonomyColor.red,
                Rounds = 25, Interval = .08f },
            new Scene { Name = "rifle, slow motion", Course = Course.AcrossTheView, Color = TaxonomyColor.red,
                Rounds = 3, Interval = 1f, TimeShare = .03f },
            new Scene { Name = "pistol, slow motion", Course = Course.AcrossTheView, Pistol = true,
                Color = TaxonomyColor.tracerGreen, Rounds = 3, Interval = 1f, TimeShare = .07f },
            new Scene { Name = "after a bounce, slow motion", Course = Course.AcrossTheView,
                Color = TaxonomyColor.red, Rounds = 3, Interval = 1f, TimeShare = .05f, Bounced = true },
            new Scene { Name = "burning out", Course = Course.AwayFromYou, Color = TaxonomyColor.red, Rounds = 6,
                Interval = .5f, FlownFor = 2.6f }
        };

        private static readonly List<Flight> Flights = new List<Flight>();
        private static ConfigEntry<KeyboardShortcut> _startKey;
        private static ConfigEntry<bool> _allLooks;
        private static TracersLight _game;
        private static bool _running;
        private static int _errors;
        private static int _lookIndex;
        private static int _sceneIndex;
        private static int _roundsFired;
        private static float _nextRound;
        private static float _sceneEnd;

        // where the player stood and looked at the start
        private static Vector3 _eye;
        private static Vector3 _forward;
        private static Vector3 _right;

        /// <summary>The look that is shown right now, in place of the one in the settings.</summary>
        internal static TracerLook? ShownLook => _running && _allLooks.Value
            ? Looks[_lookIndex] : (TracerLook?)null;

        private static readonly TracerLook[] Looks =
        {
            TracerLook.Realistic,
            TracerLook.VanillaLike,
            TracerLook.Cinematic
        };

        private static int LookCount => _allLooks.Value ? Looks.Length : 1;

        internal static void Bind(ConfigFile config)
        {
            const string section = "8. Tracer showcase";
            _startKey = config.Bind(section, "Start / stop (key)", KeyboardShortcut.Empty,
                Menu.Simple(1, "Press it in a raid, best in the dark and next to a wall. Shows tracers from the side, "
                    + "away from you, towards you, in full auto and in slow motion, around the place where you "
                    + "stand. You can walk around meanwhile. Only pictures: no bullet flies and nobody is hurt."));
            _allLooks = config.Bind(section, "All looks in turn", true,
                Menu.Simple(2, "On: every scene once with each look, one right after the other. "
                    + "Off: only what is chosen in section 1. Your choice there is not changed."));
        }

        /// <summary>Every frame, after the game has drawn the real tracers.</summary>
        internal static void Tick()
        {
            if (_errors >= 3)
            {
                return;
            }

            try
            {
                if (Runner.IsPressed(_startKey))
                {
                    if (_running)
                    {
                        Stop("Tracer showcase: stopped");
                    }
                    else
                    {
                        Start();
                    }
                }

                if (!_running)
                {
                    return;
                }

                if (_game == null || Camera.main == null)
                {
                    // the raid is over
                    Stop("Tracer showcase: stopped");
                    return;
                }

                Continue();
                Draw();
            }
            catch (Exception error)
            {
                _errors++;
                Plugin.Log.LogError($"Tracer showcase: {error}");
                Stop("Tracer showcase: stopped by an error");
            }
        }

        private static void Start()
        {
            var camera = Camera.main;
            _game = UnityEngine.Object.FindObjectOfType<TracersLight>();

            if (camera == null || _game == null)
            {
                Notice.Say("Tracer showcase: only in a raid");
                return;
            }

            _eye = camera.transform.position;
            _forward = camera.transform.forward;
            _forward.y = 0f;

            if (_forward.sqrMagnitude < .01f)
            {
                // looking straight up or down
                _forward = camera.transform.up;
                _forward.y = 0f;
            }

            _forward = _forward.normalized;
            _right = Vector3.Cross(Vector3.up, _forward);
            _lookIndex = 0;
            _running = true;
            StartScene(0);
        }

        private static void Stop(string message)
        {
            _running = false;
            Flights.Clear();
            Notice.Say(message);
        }

        private static void StartScene(int sceneIndex)
        {
            _sceneIndex = sceneIndex;
            _roundsFired = 0;
            _nextRound = Time.time + PauseBeforeScene;
            _sceneEnd = float.MaxValue;
            bool modOn = Plugin.On.Value && Visuals.On.Value;
            string look = modOn ? Visuals.ActiveLook.ToString() : "as in the game";
            Notice.Say($"{look}: {Scenes[sceneIndex].Name} ({sceneIndex + 1} of {Scenes.Length})");
        }

        /// <summary>Fires the next round, or goes on to the next look and the next scene.</summary>
        private static void Continue()
        {
            var scene = Scenes[_sceneIndex];
            float now = Time.time;

            if (_roundsFired < scene.Rounds)
            {
                if (now >= _nextRound)
                {
                    Fire(scene, now);
                    _roundsFired++;
                    _nextRound = now + scene.Interval;
                }

                return;
            }

            if (Flights.Count > 0)
            {
                return;
            }

            if (_sceneEnd == float.MaxValue)
            {
                _sceneEnd = now + PauseAfterScene;
            }

            if (now < _sceneEnd)
            {
                return;
            }

            // the same scene with the next look, so that they can be compared
            _lookIndex++;

            if (_lookIndex < LookCount)
            {
                StartScene(_sceneIndex);
                return;
            }

            _lookIndex = 0;

            if (_sceneIndex + 1 < Scenes.Length)
            {
                StartScene(_sceneIndex + 1);
            }
            else
            {
                Stop("Tracer showcase: finished");
            }
        }

        private static void Fire(Scene scene, float now)
        {
            // every round a little beside the last one
            float offset = (_roundsFired % 5 - 2) * .25f;
            FindCourse(scene.Course, offset, out var start, out var direction);
            float furthest = scene.TimeShare < 1f ? SlowMotionLength : FurthestHit;
            var flight = new Flight
            {
                Start = start,
                Direction = direction,
                Length = furthest,
                Speed = scene.Pistol ? PistolSpeed : RifleSpeed,
                TimeShare = scene.TimeShare,
                FlownFor = scene.FlownFor,
                StartTime = now,
                Caliber = scene.Pistol ? PistolCaliber : RifleCaliber,
                Color = TaxonomyColorExtension.ToColor(scene.Color)
            };

            FindEnd(flight);

            if (scene.Bounced && flight.Length > WayToBounce)
            {
                flight.Length = WayToBounce;
                flight.Lands = false;
                flight.AfterBounce = MakeBounce(flight);
            }

            Flights.Add(flight);
        }

        /// <summary>The second stretch: a little slower, and up from a surface that nobody sees.</summary>
        private static Flight MakeBounce(Flight before)
        {
            var axis = Vector3.Cross(before.Direction, Vector3.up).normalized;
            var after = new Flight
            {
                Start = before.Start + before.Direction * before.Length,
                Direction = Quaternion.AngleAxis(BounceAngle, axis) * before.Direction,
                Length = SlowMotionLength - before.Length,
                Speed = before.Speed * SpeedAfterBounce,
                TimeShare = before.TimeShare,
                Bounced = true,
                FlownFor = before.FlownFor + before.Length / before.Speed,
                FlownBefore = before.Length,
                Caliber = before.Caliber,
                Color = before.Color
            };
            FindEnd(after);
            return after;
        }

        /// <summary>Shorter when something is in the way.</summary>
        private static void FindEnd(Flight flight)
        {
            if (Physics.Raycast(flight.Start, flight.Direction, out var hit, flight.Length, TracerGlow.SolidLayers,
                QueryTriggerInteraction.Ignore))
            {
                var collider = hit.collider.GetComponentInParent<BallisticCollider>();
                flight.Length = hit.distance;
                flight.Lands = true;
                flight.Normal = hit.normal;
                flight.Material = collider == null ? default(MaterialType) : collider.TypeOfMaterial;
            }
        }

        private static void FindCourse(Course course, float offset, out Vector3 start, out Vector3 direction)
        {
            var aside = _right * offset;
            var higher = Vector3.up * (offset * .5f);

            switch (course)
            {
                case Course.AwayFromYou:
                    start = _eye + _right * .6f - Vector3.up * .2f;
                    direction = _forward;
                    start += aside * .3f;
                    break;

                case Course.TowardsYou:
                    // past the right shoulder
                    var target = _eye + _right * 1.5f + aside * .3f;
                    start = FurthestFree(target, _forward, 90f);
                    direction = -_forward;
                    break;

                default:
                    var middle = FurthestFree(_eye, _forward, 8f) + higher;
                    start = FurthestFree(middle, -_right, 45f);
                    direction = _right;
                    break;
            }
        }

        /// <summary>This far in this direction, or half a meter before the wall that is in the way.</summary>
        private static Vector3 FurthestFree(Vector3 from, Vector3 direction, float distance)
        {
            if (Physics.Raycast(from, direction, out var hit, distance, TracerGlow.SolidLayers,
                QueryTriggerInteraction.Ignore))
            {
                distance = Mathf.Max(0f, hit.distance - .5f);
            }

            return from + direction * distance;
        }

        private static void Draw()
        {
            var list = _game.Tracers();

            if (list == null)
            {
                return;
            }

            bool added = false;

            for (int index = Flights.Count - 1; index >= 0; index--)
            {
                var flight = Flights[index];

                if (flight.Arrived)
                {
                    Flights.RemoveAt(index);
                    continue;
                }

                // seconds the bullet has flown, also in slow motion
                float age = (Time.time - flight.StartTime) * flight.TimeShare;
                float distance = age * flight.Speed;

                if (age >= _game._maxFlyingTime)
                {
                    Flights.RemoveAt(index);
                    continue;
                }

                if (distance >= flight.Length)
                {
                    // one last picture at the end of the way
                    distance = flight.Length;
                    flight.Arrived = true;
                    ShowHit(flight, age);
                }

                if (distance < .1f)
                {
                    continue;
                }

                AddTracer(flight, age, distance);
                added = true;
            }

            if (added)
            {
                _game.UpdateTracers();
                _game.ClearMeshLater();
            }
        }

        /// <summary>With the same numbers as TracersLight.CreateShotTracer.</summary>
        private static void AddTracer(Flight flight, float age, float distance)
        {
            var list = _game.Tracers();
            float shareOfFlight = age / _game._maxFlyingTime;
            var color = flight.Color;
            color.a *= _game._colorAlphaCurve.Evaluate(shareOfFlight);
            list.Add(new TracersLight.TracerInfo(flight.Start + flight.Direction * distance, flight.Direction, color,
                color, _game._sizeTimeCurve.Evaluate(shareOfFlight), flight.Speed * _game._speedModifier));
            TracerKind.Tell(list.Count - 1, flight.Caliber, flight.Start);
            TracerKind.TellMore(list.Count - 1, flight.TimeShare, flight.FlownFor + age, flight.Bounced,
                flight.FlownBefore);
        }

        /// <summary>The rest of the streak still has to arrive, as it does with a real bullet.</summary>
        private static void AddEnd(Flight flight, float age)
        {
            if (!TracerEnds.Wanted)
            {
                return;
            }

            float shareOfFlight = age / _game._maxFlyingTime;
            var color = flight.Color;
            color.a *= _game._colorAlphaCurve.Evaluate(shareOfFlight);
            float flown = flight.FlownBefore + flight.Length;
            float igniteShare = TracerKind.IgniteShareOf(flight.Start, 0);
            color.a *= TracerIgnition.Brightness(flown, Visuals.ActiveIgniteDistance * igniteShare)
                * TracerBurnout.Brightness(flight.FlownFor + age, false, Visuals.ActiveBurnTime, 0f, 0f);
            TracerEnds.Add(new TracerEnds.End
            {
                Position = flight.Start + flight.Direction * flight.Length,
                Direction = flight.Direction,
                Color = color,
                Size = _game._sizeTimeCurve.Evaluate(shareOfFlight),
                Speed = flight.Speed,
                Flown = Mathf.Min(flight.Length,
                    TracerIgnition.LongestStreak(flown, Visuals.ActiveGapAtGun * igniteShare)),
                Rifle = flight.Caliber == RifleCaliber,
                Bounced = flight.Bounced,
                TimeShare = flight.TimeShare,
                FirstShown = Time.time,
                NotInFrame = Time.frameCount
            });
        }

        private static void ShowHit(Flight flight, float age)
        {
            if (flight.AfterBounce != null)
            {
                AddEnd(flight, age);
                flight.AfterBounce.StartTime = Time.time;
                Flights.Add(flight.AfterBounce);
                return;
            }

            if (flight.Lands)
            {
                AddEnd(flight, age);
                TracerHit.Tell(flight.Start + flight.Direction * flight.Length, flight.Normal, flight.Direction,
                    flight.Caliber, flight.Color, (int)flight.Material);
            }
        }
    }
}
