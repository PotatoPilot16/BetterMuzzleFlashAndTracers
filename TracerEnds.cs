using System.Collections.Generic;
using UnityEngine;

namespace DynamicLights
{
    /// <summary>
    /// Bullets that have just landed. The game takes a bullet out of its list in the picture in which it hits, so
    /// its streak would disappear up to 16 m before the wall. Here it is kept until its end has arrived too, which
    /// takes a few hundredths of a second.
    /// </summary>
    internal static class TracerEnds
    {
        internal struct End
        {
            public Vector3 Position;
            public Vector3 Direction;
            public Color Color;
            public float Size;

            /// <summary>m/s</summary>
            public float Speed;

            /// <summary>m, from the gun or from the last thing it bounced off.</summary>
            public float Flown;

            /// <summary>m, since the last picture.</summary>
            public float Way;

            public bool Rifle;

            /// <summary>It had bounced off something else before.</summary>
            public bool Bounced;

            /// <summary>Slow motion of the showcase: below 1.</summary>
            public float TimeShare;

            /// <summary>When it was first drawn at its place, below 0 before that.</summary>
            public float FirstShown;

            /// <summary>The list of the game still draws it in this picture.</summary>
            public int NotInFrame;

            public float AddedAt;
        }

        // s
        private const float LongestTime = .5f;
        private const int MostAtOnce = 40;

        internal static readonly List<End> List = new List<End>();

        /// <summary>The look of the game stays as it is.</summary>
        internal static bool Wanted => Visuals.SmoothFlight.Value && Visuals.RoundShape.Value && !Visuals.VanillaLike;

        internal static void Add(End end)
        {
            if (List.Count >= MostAtOnce)
            {
                List.RemoveAt(0);
            }

            end.AddedAt = Time.time;
            List.Add(end);
        }

        /// <summary>Those that nobody has drawn, and at the end of a raid all.</summary>
        internal static void RemoveOld()
        {
            for (int index = List.Count - 1; index >= 0; index--)
            {
                float age = (Time.time - List[index].AddedAt) * List[index].TimeShare;

                if (age > LongestTime || age < 0f)
                {
                    List.RemoveAt(index);
                }
            }
        }

        /// <summary>How far the bullet would have come since then. So much of the streak has arrived.</summary>
        internal static float WayAfterHit(int index)
        {
            var end = List[index];

            if (end.FirstShown < 0f)
            {
                end.FirstShown = Time.time;
                List[index] = end;
            }

            return (Time.time - end.FirstShown) * end.Speed * end.TimeShare;
        }
    }
}
