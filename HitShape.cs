using System;
using System.Collections.Generic;
using System.Numerics;

namespace DynamicLights
{
    /// <summary>
    /// What is seen where a tracer hits, only sums: a short flash, burning bits of the tracer that fly off, and the bullet that goes on glowing where it got stuck. All of it follows from the
    /// place and the time since the hit, so the same hit looks the same again.
    /// </summary>
    internal static class HitShape
    {
        internal enum Ground { Hard, Soft, Thin, Water }
        internal struct Hit { public Vector3 At, Normal, Way; public Vector4 Color; public Ground On; public bool Stuck; /* Burn: s, how long it burns off in the hole; 0: sparks */ public float Burn; }

        internal const float Flash = .1f, Longest = .75f; private const float Pull = 9.81f, Drag = 2.5f;

        /// <summary>s: how long there is something to see.</summary>
        internal static float Lasts(in Hit h, float glow) => h.Burn > 0f ? h.Burn : Math.Max(Longest, h.Stuck ? Ember(h, glow) : 0f);

        /// <summary>Softer ground holds the bullet, hard ground breaks it up.</summary>
        private static float Ember(in Hit h, float glow) => glow * (h.On == Ground.Soft ? 1f : .4f);

        /// <summary>Of 1, for the light on the surroundings.</summary>
        internal static float Light(in Hit h, float age, float glow, float bright)
        {
            if (h.Burn > 0f) return .6f * Fire(h, age);
            float flash = Math.Max(0f, 1f - age / (Flash * 1.6f)), ember = h.Stuck && Ember(h, glow) > 0f ? Math.Max(0f, 1f - age / Ember(h, glow)) : 0f;
            return (h.On == Ground.Water ? .4f : h.On == Ground.Thin ? .5f : 1f) * bright * flash * flash + .12f * ember * ember;
        }

        /// <summary>Of 1: a bullet that is no tracer hits steel. As short as the flash of the game.</summary>
        internal static float Steel(float age) { float left = Math.Clamp(1f - age / SteelLasts, 0f, 1f); return left * left; }
        internal const float SteelLasts = .12f;

        /// <summary>
        /// A small soft glow around the sparks on metal. Low enough that the camera does not make a white ball of it. eye: it comes a little towards it, or the metal would cut it in half.
        /// </summary>
        internal static void Sparkle(Vector3 at, Vector3 normal, Vector3 color, float age, Vector3 eye, float bright, List<TracerShape.Layer> to)
        {
            if (age < 0f || age >= SparkleLasts || bright <= 0f) return; var look = eye - at; float far = look.Length(); if (far < .3f || Vector3.Dot(look, normal) <= 0f) return; // from behind the metal is in the way
            float left = 1f - age / SparkleLasts; left *= left; var place = at + normal * .03f + look / far * .05f; float thin = Math.Min(far, 80f) * .0015f;
            void Dot(float much, float wide) => to.Add(new TracerShape.Layer { Place = place, Way = normal, Color = new Vector4(color * (much * bright), left), Wide = Math.Max(wide, thin), Long = .01f, Tail = 0f, Front = 1f });
            Dot(.35f, .11f); Dot(.8f, .035f);
        }
        internal const float SparkleLasts = .15f;

        // ---------------------------------------------------------------- burning off

        /// <summary>0 to 1: catches at once, flickers, and gets weaker over the second half.</summary>
        private static float Fire(in Hit h, float age)
        {
            if (age < 0f || age >= h.Burn) return 0f; float left = Left(age / h.Burn), seed = (HashCode(h.At) & 1023) * .37f;
            float flicker = .5f + .5f * MathF.Sin(age * 41f + seed) * MathF.Sin(age * 67f + seed * 2.3f), sputter = MathF.Sin(age * 9f + seed) > .82f ? .55f : 1f; // sputters now and then
            return left * (.65f + .35f * flicker) * sputter;
        }

        /// <summary>1 for the first half, then down to 0.</summary>
        internal static float Left(float part) => part < .45f ? 1f : Math.Max(0f, 1f - (part - .45f) / .55f);

        /// <summary>How many sparks come at once from this ground, of those on hard ground.</summary>
        internal static int Many(int sparks, Ground on) => (int)MathF.Round(sparks * (on == Ground.Hard ? 1f : on == Ground.Soft ? .5f : on == Ground.Thin ? .3f : 0f));

        /// <summary>Only the burning point in the hole, for the sparks of the game: small, so that it fits them.</summary>
        internal static void Point(in Hit h, float age, float far, float bright, List<TracerShape.Layer> to)
        {
            float top = Math.Max(h.Color.X, Math.Max(h.Color.Y, h.Color.Z)), fire = Fire(h, age); if (top <= 0f || age < 0f || age >= h.Burn) return; var tint = h.Color * (2f * bright / top); float white = tint.X + tint.Y + tint.Z; var spot = h.At + h.Normal * .015f; var normal = h.Normal;
            void Dot(Vector4 c, float strong, float wide) { c.W = strong; to.Add(new TracerShape.Layer { Place = spot, Way = normal, Color = c, Wide = wide, Long = .01f, Tail = 0f, Front = 1f }); }
            Dot(tint * .25f, .5f * fire, .09f); Dot(Vector4.Lerp(tint, new Vector4(white, white, white, 1f), .3f), Math.Min(1f, .2f + fire) * Left(age / h.Burn), Math.Max(.016f + .01f * fire, Math.Min(far, 80f) * .0011f));
        }

        /// <summary>The bullet sits in the hole it made and the tracer in its base burns off: a small, hot, flickering point with a glow, spitting sparks back out of the hole.</summary>
        internal static void Burning(in Hit h, float age, int sparks, float far, float bright, List<TracerShape.Layer> to)
        {
            float top = Math.Max(h.Color.X, Math.Max(h.Color.Y, h.Color.Z)), fire = Fire(h, age); if (top <= 0f || age < 0f || age >= h.Burn) return; var normal = h.Normal; float thin = Math.Min(far, 80f) * .0011f;
            var hot = Vector4.Lerp(h.Color, new Vector4(top, top, top, 1f), .5f) * (3f * bright); var glow = h.Color * bright;
            void Dot(float off, Vector4 c, float strong, float wide) { c.W = strong; to.Add(new TracerShape.Layer { Place = Out(off), Way = normal, Color = c, Wide = wide, Long = .01f, Tail = 0f, Front = 1f }); }
            var spot = h.At; Vector3 Out(float off) => spot + normal * off;
            Dot(.05f, glow, .45f * fire, .18f + .05f * fire); Dot(.025f, hot, .3f * fire, .06f + .03f * fire); Dot(.015f, hot, Math.Min(1f, .25f + fire), Math.Max(.026f, thin) * (1f + .8f * fire));

            sparks = (int)MathF.Round(sparks * Math.Clamp(h.Burn, .5f, 6f) * .8f); var dice = new Random(HashCode(h.At)); float Next() => (float)dice.NextDouble(); var back = Vector3.Normalize(normal * 1.2f - h.Way * .6f);
            for (int i = 0; i < sparks; i++)
            {
                float born = h.Burn * .85f * (i + Next()) / sparks, life = .12f + .28f * Next(), fast = Next(), a = Next() * (2f * MathF.PI), z = Next() * 2f - 1f, r = MathF.Sqrt(Math.Max(0f, 1f - z * z)), size = .4f + .5f * Next(), t = age - born; if (t < 0f || t >= life) continue;
                var way = back + new Vector3(r * MathF.Cos(a), r * MathF.Sin(a), z) * .6f; float up = Vector3.Dot(way, normal); if (up < .1f) way += normal * (.1f - up); way = Vector3.Normalize(way);
                float v = 1f + 3f * fast * fast, slow = MathF.Exp(-Drag * t); var speed = way * (v * slow) - Vector3.UnitY * (Pull * (1f - slow) / Drag); var at = spot + normal * .02f + way * (v * (1f - slow) / Drag) - Vector3.UnitY * (Pull / Drag * (t - (1f - slow) / Drag));
                float below = Vector3.Dot(at - spot, normal) - .02f; if (below < 0f) { at -= normal * below; speed -= normal * Math.Min(0f, Vector3.Dot(speed, normal)); }
                float pace = speed.Length(), left = 1f - t / life; var c = hot; c.W = Math.Min(1f, 1.5f * left);
                var spark = new TracerShape.Layer { Place = at, Way = pace > .05f ? speed / pace : normal, Color = c, Wide = Math.Max(.014f, thin) * size, Long = Math.Clamp(Math.Min(pace * .03f, pace * t), .01f, .15f), Tail = .15f, Front = 1f, Even = .4f }; to.Add(spark);
                spark.Color = glow; spark.Color.W = .45f * c.W; spark.Wide *= 3.5f; to.Add(spark);
            }
        }

        // ---------------------------------------------------------------- flash and sparks

        /// <summary>bright: of the flash, 0 to 1. far, m: to the eye. From afar the sparks are drawn a little thicker, or they would be thinner than a pixel.</summary>
        internal static void Add(in Hit h, float age, int sparks, float glow, float core, float far, float bright, List<TracerShape.Layer> to)
        {
            float top = Math.Max(h.Color.X, Math.Max(h.Color.Y, h.Color.Z)); if (top <= 0f || age < 0f) return;
            var hot = Vector4.Lerp(h.Color, new Vector4(top, top, top, 1f), .6f) * Math.Max(1f, core); var normal = h.Normal; var place = h.At + normal * .03f;
            void Dot(Vector4 c, float strong, float wide) { c.W = strong; to.Add(new TracerShape.Layer { Place = place, Way = normal, Color = c, Wide = wide, Long = .01f, Tail = 0f, Front = 1f }); }
            if (age < Flash) { float left = 1f - age / Flash, much = h.On == Ground.Thin || h.On == Ground.Water ? .5f : 1f; much *= bright; Dot(h.Color, .5f * left * much, .4f); Dot(hot, left * much, .08f + .04f * left); }
            if (h.Stuck && Ember(h, glow) > 0f && age < Ember(h, glow)) { float left = 1f - age / Ember(h, glow); Dot(h.Color, .35f * left, .12f); Dot(hot, left, .02f + .015f * left); }
            if (age >= Longest) return;

            sparks = Many(sparks, h.On);
            var dice = new Random(HashCode(h.At)); float Next() => (float)dice.NextDouble();
            var off = h.Way - 2f * Vector3.Dot(h.Way, h.Normal) * h.Normal; float flat = 1f - Math.Abs(Vector3.Dot(h.Way, h.Normal)); // the flatter the hit, the more goes on in the flying direction
            for (int i = 0; i < sparks; i++)
            {
                float a = Next() * (2f * MathF.PI), z = Next() * 2f - 1f, r = MathF.Sqrt(Math.Max(0f, 1f - z * z)), fast = Next(), life = Longest * (.3f + .7f * Next()), size = .6f + .8f * Next();
                if (age >= life) continue;
                var way = h.Normal * .55f + off * (.2f + .9f * flat) + new Vector3(r * MathF.Cos(a), r * MathF.Sin(a), z) * .65f; float up = Vector3.Dot(way, h.Normal); if (up < .05f) way += h.Normal * (.05f - up); way = Vector3.Normalize(way);
                float v = (h.On == Ground.Soft ? 2f + 5f * fast * fast : 3f + 12f * fast * fast), slow = MathF.Exp(-Drag * age); var speed = way * (v * slow) - Vector3.UnitY * (Pull * (1f - slow) / Drag);
                var at = place + way * (v * (1f - slow) / Drag) - Vector3.UnitY * (Pull / Drag * (age - (1f - slow) / Drag));
                float below = Vector3.Dot(at - place, h.Normal); if (below < 0f) { at -= h.Normal * below; speed -= h.Normal * Math.Min(0f, Vector3.Dot(speed, h.Normal)); } // it lies on the ground, or slides down the wall
                float pace = speed.Length(), left = 1f - age / life; var c = Vector4.Lerp(h.Color * 2f, hot, .1f + .6f * left); c.W = Math.Min(1f, 1.6f * left);
                var spark = new TracerShape.Layer { Place = at, Way = pace > .05f ? speed / pace : h.Normal, Color = c, Wide = Math.Max(.018f, Math.Min(far, 80f) * .0011f) * size, Long = Math.Clamp(Math.Min(pace * .03f, pace * age), .01f, .4f), Tail = .15f, Front = 1f, Even = .4f }; to.Add(spark);
                spark.Color = h.Color; spark.Color.W = .5f * c.W; spark.Wide *= 3.5f; to.Add(spark); // its glow, in the color of the tracer
            }
        }

        /// <summary>0 to 1, evenly spread. It follows from the exact place, so a replay of the raid decides the same.</summary>
        internal static float Luck(Vector3 p)
        {
            uint h = 2166136261; foreach (float f in new[] { p.X, p.Y, p.Z }) { h = unchecked((h ^ unchecked((uint)BitConverter.SingleToInt32Bits(f))) * 16777619); h ^= h >> 15; }
            h = unchecked((h ^ h >> 16) * 0x85ebca6b); h = unchecked((h ^ h >> 13) * 0xc2b2ae35); h ^= h >> 16; return (h >> 8) / 16777216f;
        }

        private static int HashCode(Vector3 p) => unchecked((int)MathF.Round(p.X * 50f) * 73856093 ^ (int)MathF.Round(p.Y * 50f) * 19349663 ^ (int)MathF.Round(p.Z * 50f) * 83492791);
    }
}