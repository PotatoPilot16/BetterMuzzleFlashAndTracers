using System;
using System.Collections.Generic;
using System.Numerics;

namespace DynamicLights
{
    /// <summary>
    /// What is seen where a tracer hits, only sums: a short flash, burning bits of the tracer that fly off, and
    /// the bullet that goes on glowing where it got stuck. All of it follows from the place and the time since
    /// the hit, so the same hit looks the same again.
    /// </summary>
    internal static class HitShape
    {
        internal enum Ground
        {
            Hard,
            Soft,
            Thin,
            Water
        }

        internal struct Hit
        {
            public Vector3 Position;
            public Vector3 Normal;
            public Vector3 Direction;
            public Vector4 Color;
            public Ground Ground;

            // How long it burns off in the hole, in s. 0: sparks instead.
            public bool Stuck;
            public float BurnTime;
        }

        internal const float FlashLasts = .1f;
        internal const float SparksLast = .75f;
        private const float Gravity = 9.81f;
        private const float Drag = 2.5f;

        /// <summary>How long there is something to see, in s.</summary>
        internal static float DurationOf(in Hit hit, float glow) => hit.BurnTime > 0f
            ? hit.BurnTime : Math.Max(SparksLast, hit.Stuck ? EmberTime(hit, glow) : 0f);

        /// <summary>Softer ground holds the bullet, hard ground breaks it up.</summary>
        private static float EmberTime(in Hit hit, float glow) => glow * (hit.Ground == Ground.Soft ? 1f : .4f);

        /// <summary>Of 1, for the light on the surroundings.</summary>
        internal static float LightOf(in Hit hit, float age, float glow, float brightness)
        {
            if (hit.BurnTime > 0f)
            {
                return .6f * FireStrength(hit, age);
            }

            float flash = Math.Max(0f, 1f - age / (FlashLasts * 1.6f));
            float ember = hit.Stuck && EmberTime(hit, glow) > 0f ? Math.Max(0f, 1f - age / EmberTime(hit, glow)) : 0f;
            return (hit.Ground == Ground.Water ? .4f : hit.Ground == Ground.Thin
                ? .5f : 1f) * brightness * flash * flash + .12f * ember * ember;
        }

        /// <summary>Of 1: a bullet that is no tracer hits steel. As short as the flash of the game.</summary>
        internal static float SteelLight(float age)
        {
            float remaining = Math.Clamp(1f - age / SteelLasts, 0f, 1f);
            return remaining * remaining;
        }

        internal const float SteelLasts = .12f;

        /// <summary>
        /// A small soft glow around the sparks on metal. Low enough that the camera does not make a white ball of
        /// it. eye: it comes a little towards it, or the metal would cut it in half.
        /// </summary>
        internal static void AddMetalGlow(Vector3 position, Vector3 normal, Vector3 color, float age, Vector3 eye,
            float brightness, List<TracerShape.Layer> layers)
        {
            if (age < 0f || age >= MetalGlowLasts || brightness <= 0f)
            {
                return;
            }

            var toEye = eye - position;
            float distance = toEye.Length();

            if (distance < .3f || Vector3.Dot(toEye, normal) <= 0f)
            {
                // from behind the metal is in the way
                return;
            }

            float remaining = 1f - age / MetalGlowLasts;
            remaining *= remaining;
            var center = position + normal * .03f + toEye / distance * .05f;
            float thinnest = Math.Min(distance, 80f) * .0015f;
            void AddDot(float strength, float width) => layers.Add(
                new TracerShape.Layer { Position = center, Direction = normal,
                Color = new Vector4(color * (strength * brightness), remaining), Width = Math.Max(width, thinnest),
                Length = .01f, TailStrength = 0f, FrontStrength = 1f });
            AddDot(.35f, .11f);
            AddDot(.8f, .035f);
        }

        internal const float MetalGlowLasts = .15f;

        // ---------------------------------------------------------------- burning off

        /// <summary>0 to 1: catches at once, flickers, and gets weaker over the second half.</summary>
        private static float FireStrength(in Hit hit, float age)
        {
            if (age < 0f || age >= hit.BurnTime)
            {
                return 0f;
            }

            float remaining = BurnLeft(age / hit.BurnTime);
            float seed = (SeedAt(hit.Position) & 1023) * .37f;

            // sputters now and then
            float flicker = .5f + .5f * MathF.Sin(age * 41f + seed) * MathF.Sin(age * 67f + seed * 2.3f);
            float sputter = MathF.Sin(age * 9f + seed) > .82f ? .55f : 1f;
            return remaining * (.65f + .35f * flicker) * sputter;
        }

        /// <summary>1 for the first half, then down to 0.</summary>
        internal static float BurnLeft(float part) => part < .45f ? 1f : Math.Max(0f, 1f - (part - .45f) / .55f);

        /// <summary>How many sparks come at once from this ground, of those on hard ground.</summary>
        internal static int SparkCountOn(int sparkCount, Ground ground) =>
            (int)MathF.Round(sparkCount * (ground == Ground.Hard ? 1f : ground == Ground.Soft
            ? .5f : ground == Ground.Thin ? .3f : 0f));

        /// <summary>
        /// Only the burning point in the hole, for the sparks of the game: small, so that it fits them.
        /// </summary>
        internal static void AddBurningPoint(in Hit hit, float age, float distance, float brightness,
            List<TracerShape.Layer> layers)
        {
            float brightest = Math.Max(hit.Color.X, Math.Max(hit.Color.Y, hit.Color.Z));
            float fire = FireStrength(hit, age);

            if (brightest <= 0f || age < 0f || age >= hit.BurnTime)
            {
                return;
            }

            var tint = hit.Color * (2f * brightness / brightest);
            float white = tint.X + tint.Y + tint.Z;
            var center = hit.Position + hit.Normal * .015f;
            var normal = hit.Normal;
            void AddDot(Vector4 color, float strength, float width)
            {
                color.W = strength;
                layers.Add(new TracerShape.Layer { Position = center, Direction = normal, Color = color, Width = width,
                    Length = .01f, TailStrength = 0f, FrontStrength = 1f });
            }

            AddDot(tint * .25f, .5f * fire, .09f);
            AddDot(Vector4.Lerp(tint, new Vector4(white, white, white, 1f), .3f),
                Math.Min(1f, .2f + fire) * BurnLeft(age / hit.BurnTime),
                Math.Max(.016f + .01f * fire, Math.Min(distance, 80f) * .0011f));
        }

        /// <summary>
        /// The bullet sits in the hole it made and the tracer in its base burns off: a small, hot, flickering
        /// point with a glow, spitting sparks back out of the hole.
        /// </summary>
        internal static void AddBurningBullet(in Hit hit, float age, int sparkCount, float distance, float brightness,
            List<TracerShape.Layer> layers)
        {
            float brightest = Math.Max(hit.Color.X, Math.Max(hit.Color.Y, hit.Color.Z));
            float fire = FireStrength(hit, age);

            if (brightest <= 0f || age < 0f || age >= hit.BurnTime)
            {
                return;
            }

            var normal = hit.Normal;
            float thinnest = Math.Min(distance, 80f) * .0011f;
            var hotColor = Vector4.Lerp(hit.Color, new Vector4(brightest, brightest, brightest, 1f),
                .5f) * (3f * brightness);
            var glowColor = hit.Color * brightness;
            void AddDot(float height, Vector4 color, float strength, float width)
            {
                color.W = strength;
                layers.Add(new TracerShape.Layer { Position = Above(height), Direction = normal, Color = color,
                    Width = width, Length = .01f, TailStrength = 0f, FrontStrength = 1f });
            }

            var hole = hit.Position;
            Vector3 Above(float height) => hole + normal * height;
            AddDot(.05f, glowColor, .45f * fire, .18f + .05f * fire);
            AddDot(.025f, hotColor, .3f * fire, .06f + .03f * fire);
            AddDot(.015f, hotColor, Math.Min(1f, .25f + fire), Math.Max(.026f, thinnest) * (1f + .8f * fire));
            sparkCount = (int)MathF.Round(sparkCount * Math.Clamp(hit.BurnTime, .5f, 6f) * .8f);
            var random = new Random(SeedAt(hit.Position));
            float Next() => (float)random.NextDouble();
            var outward = Vector3.Normalize(normal * 1.2f - hit.Direction * .6f);

            for (int index = 0; index < sparkCount; index++)
            {
                float startTime = hit.BurnTime * .85f * (index + Next()) / sparkCount;
                float lifetime = .12f + .28f * Next();
                float speedChance = Next();
                float angle = Next() * (2f * MathF.PI);
                float axial = Next() * 2f - 1f;
                float radial = MathF.Sqrt(Math.Max(0f, 1f - axial * axial));
                float size = .4f + .5f * Next();
                float sparkAge = age - startTime;

                if (sparkAge < 0f || sparkAge >= lifetime)
                {
                    continue;
                }

                var direction = outward + new Vector3(radial * MathF.Cos(angle), radial * MathF.Sin(angle),
                    axial) * .6f;
                float upward = Vector3.Dot(direction, normal);

                if (upward < .1f)
                {
                    direction += normal * (.1f - upward);
                }

                direction = Vector3.Normalize(direction);
                float startSpeed = 1f + 3f * speedChance * speedChance;
                float dragLeft = MathF.Exp(-Drag * sparkAge);
                var velocity = direction * (startSpeed * dragLeft) - Vector3.UnitY * (Gravity * (1f - dragLeft) / Drag);
                var position = hole + normal * .02f + direction * (startSpeed * (1f - dragLeft) / Drag)
                    - Vector3.UnitY * (Gravity / Drag * (sparkAge - (1f - dragLeft) / Drag));
                float clearance = Vector3.Dot(position - hole, normal) - .02f;

                if (clearance < 0f)
                {
                    position -= normal * clearance;
                    velocity -= normal * Math.Min(0f, Vector3.Dot(velocity, normal));
                }

                float currentSpeed = velocity.Length();
                float remaining = 1f - sparkAge / lifetime;
                var color = hotColor;
                color.W = Math.Min(1f, 1.5f * remaining);
                var spark = new TracerShape.Layer
                {
                    Position = position,
                    Direction = currentSpeed > .05f ? velocity / currentSpeed : normal,
                    Color = color,
                    Width = Math.Max(.014f, thinnest) * size,
                    Length = Math.Clamp(Math.Min(currentSpeed * .03f, currentSpeed * sparkAge), .01f, .15f),
                    TailStrength = .15f,
                    FrontStrength = 1f,
                    Evenness = .4f
                };

                layers.Add(spark);
                spark.Color = glowColor;
                spark.Color.W = .45f * color.W;
                spark.Width *= 3.5f;
                layers.Add(spark);
            }
        }

        // ---------------------------------------------------------------- flash and sparks

        /// <summary>
        /// brightness: of the flash, 0 to 1. distance: to the eye, in m. From afar the sparks are drawn a little
        /// thicker, or they would be thinner than a pixel.
        /// </summary>
        internal static void AddFlashAndSparks(in Hit hit, float age, int sparkCount, float glow, float core,
            float distance, float brightness, List<TracerShape.Layer> layers)
        {
            float brightest = Math.Max(hit.Color.X, Math.Max(hit.Color.Y, hit.Color.Z));

            if (brightest <= 0f || age < 0f)
            {
                return;
            }

            var hotColor = Vector4.Lerp(hit.Color, new Vector4(brightest, brightest, brightest, 1f), .6f) * Math.Max(1f,
                core);
            var normal = hit.Normal;
            var center = hit.Position + normal * .03f;
            void AddDot(Vector4 color, float strength, float width)
            {
                color.W = strength;
                layers.Add(new TracerShape.Layer { Position = center, Direction = normal, Color = color, Width = width,
                    Length = .01f, TailStrength = 0f, FrontStrength = 1f });
            }

            if (age < FlashLasts)
            {
                float remaining = 1f - age / FlashLasts;
                float share = hit.Ground == Ground.Thin || hit.Ground == Ground.Water ? .5f : 1f;
                share *= brightness;
                AddDot(hit.Color, .5f * remaining * share, .4f);
                AddDot(hotColor, remaining * share, .08f + .04f * remaining);
            }

            if (hit.Stuck && EmberTime(hit, glow) > 0f && age < EmberTime(hit, glow))
            {
                float remaining = 1f - age / EmberTime(hit, glow);
                AddDot(hit.Color, .35f * remaining, .12f);
                AddDot(hotColor, remaining, .02f + .015f * remaining);
            }

            if (age >= SparksLast)
            {
                return;
            }

            sparkCount = SparkCountOn(sparkCount, hit.Ground);
            var random = new Random(SeedAt(hit.Position));
            float Next() => (float)random.NextDouble();
            var reflected = hit.Direction - 2f * Vector3.Dot(hit.Direction, hit.Normal) * hit.Normal;

            // the flatter the hit, the more goes on in the flying direction
            float flatness = 1f - Math.Abs(Vector3.Dot(hit.Direction, hit.Normal));

            for (int index = 0; index < sparkCount; index++)
            {
                float angle = Next() * (2f * MathF.PI);
                float axial = Next() * 2f - 1f;
                float radial = MathF.Sqrt(Math.Max(0f, 1f - axial * axial));
                float speedChance = Next();
                float lifetime = SparksLast * (.3f + .7f * Next());
                float size = .6f + .8f * Next();

                if (age >= lifetime)
                {
                    continue;
                }

                var direction = hit.Normal * .55f + reflected * (.2f + .9f * flatness)
                    + new Vector3(radial * MathF.Cos(angle), radial * MathF.Sin(angle), axial) * .65f;
                float upward = Vector3.Dot(direction, hit.Normal);

                if (upward < .05f)
                {
                    direction += hit.Normal * (.05f - upward);
                }

                direction = Vector3.Normalize(direction);
                float startSpeed = (hit.Ground == Ground.Soft
                    ? 2f + 5f * speedChance * speedChance : 3f + 12f * speedChance * speedChance);
                float dragLeft = MathF.Exp(-Drag * age);
                var velocity = direction * (startSpeed * dragLeft) - Vector3.UnitY * (Gravity * (1f - dragLeft) / Drag);
                var position = center + direction * (startSpeed * (1f - dragLeft) / Drag)
                    - Vector3.UnitY * (Gravity / Drag * (age - (1f - dragLeft) / Drag));
                float clearance = Vector3.Dot(position - center, hit.Normal);

                // it lies on the ground, or slides down the wall
                if (clearance < 0f)
                {
                    position -= hit.Normal * clearance;
                    velocity -= hit.Normal * Math.Min(0f, Vector3.Dot(velocity, hit.Normal));
                }

                float currentSpeed = velocity.Length();
                float remaining = 1f - age / lifetime;
                var color = Vector4.Lerp(hit.Color * 2f, hotColor, .1f + .6f * remaining);
                color.W = Math.Min(1f, 1.6f * remaining);
                var spark = new TracerShape.Layer
                {
                    Position = position,
                    Direction = currentSpeed > .05f ? velocity / currentSpeed : hit.Normal,
                    Color = color,
                    Width = Math.Max(.018f, Math.Min(distance, 80f) * .0011f) * size,
                    Length = Math.Clamp(Math.Min(currentSpeed * .03f, currentSpeed * age), .01f, .4f),
                    TailStrength = .15f,
                    FrontStrength = 1f,
                    Evenness = .4f
                };

                layers.Add(spark);
                spark.Color = hit.Color;
                spark.Color.W = .5f * color.W;
                spark.Width *= 3.5f;

                // its glow, in the color of the tracer
                layers.Add(spark);
            }
        }

        /// <summary>
        /// 0 to 1, evenly spread. It follows from the exact place, so a replay of the raid decides the same.
        /// </summary>
        internal static float ChanceAt(Vector3 point)
        {
            uint hash = 2166136261;

            foreach (float coordinate in new[]
            {
                point.X,
                point.Y,
                point.Z
            }

            )
            {
                hash = unchecked((hash ^ unchecked((uint)BitConverter.SingleToInt32Bits(coordinate))) * 16777619);
                hash ^= hash >> 15;
            }

            hash = unchecked((hash ^ hash >> 16) * 0x85ebca6b);
            hash = unchecked((hash ^ hash >> 13) * 0xc2b2ae35);
            hash ^= hash >> 16;
            return (hash >> 8) / 16777216f;
        }

        private static int SeedAt(Vector3 point) =>
            unchecked((int)MathF.Round(point.X * 50f) * 73856093 ^ (int)MathF.Round(point.Y * 50f)
            * 19349663 ^ (int)MathF.Round(point.Z * 50f) * 83492791);
    }
}
