using System;
using System.Collections.Generic;
using System.Numerics;

namespace DynamicLights
{
    /// <summary>
    /// The look Cinematic: a tracer with a round front and an even tail, only sums. One strip that turns to face
    /// the camera. An outline says how wide and how strong it is at each point from the front to the back.
    /// </summary>
    internal static class TracerStreak
    {
        /// <summary>How wide and how strong a streak is along its length.</summary>
        internal sealed class Outline
        {
            /// <summary>0 is the front, 1 the end.</summary>
            public float[] Along;

            public float[] Width;
            public float[] Strength;

            /// <summary>Half a dot in front of it.</summary>
            public bool RoundFront;
        }

        internal const int PointsPerLayer = Rows * 3 + 12;
        internal const int CornersPerLayer = ((Rows - 1) * 4 + 8) * 3;

        // Rows of points along the streak: those of the outline and some between them. With fewer the edges look
        // wavy where the streak gets thinner.
        private const int OutlinePoints = 9;
        private const int Between = 3;
        private const int Rows = (OutlinePoints - 1) * Between + 1;

        // the soft dot is the upper right quarter of the texture of the game, the streak its lower half
        private const float DotMiddle = .75f;
        private const float DotHalf = .245f;
        private const float StreakMiddle = .25f;
        private const float StreakHalf = .24f;

        // Seen from the front or from behind every streak is a dot. It is this much thinner there, and the tail
        // of one that flies away gets a little thinner too.
        private const float WidthFromFront = .75f;
        private const float TailThinnerFromBehind = .2f;
        private const float LengthForFullWidth = 5f;

        // m: closer to the eye than this it fades
        private const float NoStrengthAt = .5f;
        private const float FullStrengthAt = 2.5f;

        private static readonly float[] Points = { 0f, .03f, .08f, .2f, .4f, .6f, .8f, .93f, 1f };

        /// <summary>The solid line. The dots of the other layers are its front.</summary>
        private static readonly Outline Body = new Outline
        {
            Along = Points,
            Width = new[] { 1f, 1f, .99f, .99f, .97f, .96f, .94f, .93f, .93f },
            Strength = new[] { 0f, 1f, .98f, .96f, .89f, .73f, .45f, .18f, 0f }
        };

        private static readonly Outline Color = new Outline
        {
            Along = Points,
            Width = new[] { 1f, 1f, .99f, .99f, .97f, .96f, .94f, .93f, .93f },
            Strength = new[] { 1f, 1f, .98f, .96f, .89f, .73f, .45f, .18f, 0f },
            RoundFront = true
        };

        private static readonly Outline Halo = new Outline
        {
            Along = Points,
            Width = new[] { 1f, .99f, .98f, .94f, .88f, .82f, .76f, .72f, .7f },
            Strength = new[] { 1f, .98f, .94f, .85f, .71f, .53f, .31f, .12f, 0f },
            RoundFront = true
        };

        private static readonly Outline Core = new Outline
        {
            Along = Points,
            Width = new[] { 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f },
            Strength = new[] { 1f, 1f, 1f, .99f, .94f, .78f, .49f, .2f, 0f },
            RoundFront = true
        };

        /// <summary>
        /// The solid streak, a wide soft halo and a hot core. size as the game means it; thickness and
        /// brightness: 1 is as in the game. core or halo 0: without it. ownBloom: 0 as usual, when the bloom of the
        /// game makes the glow. Above 0 it is painted here, 1.2 is the usual strength.
        /// </summary>
        internal static IEnumerable<TracerShape.Layer> Layers(Vector3 position, Vector3 direction, Vector4 color,
            float size, float length, float core, float halo, float haloWidth, float thickness, float brightness,
            float ownBloom)
        {
            float width = size * .5f * thickness;
            color = MoreColor(color);
            var bodyColor = color * (brightness * BodyBrightness);
            bodyColor.W = color.W;
            yield return new TracerShape.Layer
            {
                Position = position,
                Direction = direction,
                Color = bodyColor,
                Width = width,
                Length = length,
                Solid = true,
                Outline = Body
            };

            yield return new TracerShape.Layer
            {
                Position = position,
                Direction = direction,
                Color = bodyColor,
                Width = width,
                Length = length,
                Outline = Color
            };

            if (halo > 0f)
            {
                var haloColor = color;
                haloColor.W *= halo;
                yield return new TracerShape.Layer
                {
                    Position = position,
                    Direction = direction,
                    Color = haloColor,
                    Width = width * .75f * haloWidth,
                    Length = length,
                    Outline = Halo
                };
            }

            if (halo > 0f && ownBloom > 0f)
            {
                var glowColor = PureColor(color) * ownBloom;
                glowColor.W = color.W * halo;
                yield return new TracerShape.Layer
                {
                    Position = position,
                    Direction = direction,
                    Color = glowColor,
                    Width = width * .75f * haloWidth,
                    Length = length,
                    Outline = Halo
                };

                // wide, soft, and there from far away too
                yield return new TracerShape.Layer
                {
                    Position = position,
                    Direction = direction,
                    Color = glowColor,
                    Width = width * .75f * haloWidth * BloomWidth,
                    LeastWidthPerMeter = LeastBloomPerMeter,
                    Length = length,
                    Outline = Halo
                };
            }

            if (core > 0f)
            {
                float brightest = Math.Max(color.X, Math.Max(color.Y, color.Z));
                var white = new Vector4(brightest, brightest, brightest, color.W);
                var coreColor = Vector4.Lerp(color, white, .6f) * core;
                coreColor.W = color.W;
                yield return new TracerShape.Layer
                {
                    Position = position,
                    Direction = direction,
                    Color = coreColor,
                    Width = width * CoreWidth,
                    Length = length * .97f,
                    Outline = Core
                };
            }
        }

        // Compared to the look Realistic: less white in the middle, more color around it.
        private const float CoreWidth = .4f;
        private const float BodyBrightness = 1.4f;
        private const float MoreColorTimes = 1.35f;

        // For the painted bloom. BloomWidth: times the halo. LeastBloomPerMeter: m for each m of distance, a few
        // pixels on the screen, however far away.
        private const float Purity = 1.8f;
        private const float BloomWidth = 2.4f;
        private const float LeastBloomPerMeter = .006f;

        /// <summary>The same brightness to the eye, but further away from gray.</summary>
        private static Vector4 MoreColor(Vector4 color)
        {
            float gray = color.X * .2126f + color.Y * .7152f + color.Z * .0722f;
            float red = Math.Max(0f, gray + (color.X - gray) * MoreColorTimes);
            float green = Math.Max(0f, gray + (color.Y - gray) * MoreColorTimes);
            float blue = Math.Max(0f, gray + (color.Z - gray) * MoreColorTimes);
            return new Vector4(red, green, blue, color.W);
        }

        /// <summary>
        /// For the painted bloom: the strongest part stays and the others get weaker, so red stays red and does not
        /// turn orange. Yellow and the like stay as they are, because there two parts are strong.
        /// </summary>
        private static Vector4 PureColor(Vector4 color)
        {
            float brightest = Math.Max(color.X, Math.Max(color.Y, color.Z));

            if (brightest <= 0f)
            {
                return color;
            }

            float Weaker(float part) => brightest * MathF.Pow(part / brightest, Purity);
            return new Vector4(Weaker(color.X), Weaker(color.Y), Weaker(color.Z), color.W);
        }

        /// <summary>
        /// Writes one layer with an outline into the arrays of the mesh, as seen from the eye. pointCount and
        /// triangleCount say how much of the arrays is used already.
        /// </summary>
        internal static void Add(in TracerShape.Layer layer, Vector3 eye, Vector3 up, Vector3[] positions,
            Vector2[] textureCoordinates, Vector4[] colors, int[] triangles, ref int pointCount,
            ref int triangleCount)
        {
            var toEye = eye - layer.Position;
            float distance = toEye.Length();

            if (distance < .01f || layer.Length <= 0f)
            {
                return;
            }

            toEye /= distance;
            var side = Vector3.Cross(layer.Direction, toEye);

            // 0: flies straight at the camera or away from it
            float sideView = side.Length();
            side = sideView > 1e-4f ? side / sideView : Vector3.Normalize(Vector3.Cross(up, toEye));

            float layerWidth = Math.Max(layer.Width, layer.LeastWidthPerMeter * distance);

            // how long the streak looks, in widths
            float tailDistance = Vector3.Distance(eye, layer.Position - layer.Direction * layer.Length);
            float seenLength = layer.Length * sideView * distance / Math.Max(.1f, tailDistance);
            float seenWidths = seenLength / Math.Max(1e-4f, layerWidth);
            float thinner = 1f - Math.Clamp(seenWidths / LengthForFullWidth, 0f, 1f);
            float width = layerWidth * (1f - (1f - WidthFromFront) * thinner);

            // 1: only a dot is left
            float frontView = Smooth(1f - seenWidths / 1.5f);

            // 1: flies away. Then the end is closer to the eye than the front and must not look wider.
            float flyingAway = Smooth((-Vector3.Dot(layer.Direction, toEye) - .9f) / .09f);
            var outline = layer.Outline;
            int firstPoint = pointCount;

            for (int row = 0; row < Rows; row++)
            {
                var center = layer.Position - layer.Direction * (layer.Length * At(outline.Along, row));
                float rowDistance = Vector3.Distance(eye, center);
                float evenWidth = Math.Min(1f, rowDistance / distance);
                float tail = 1f - TailThinnerFromBehind * At(outline.Along, row);
                float rowWidth = width * At(outline.Width, row) * (1f + (evenWidth * tail - 1f) * flyingAway);
                var rowColor = layer.Color;
                rowColor.W *= At(outline.Strength, row) * (1f - frontView);
                rowColor.W *= Smooth((rowDistance - NoStrengthAt) / (FullStrengthAt - NoStrengthAt));

                for (int across = -1; across <= 1; across++)
                {
                    positions[pointCount] = center + side * (rowWidth * across);
                    textureCoordinates[pointCount] = layer.Solid
                        ? new Vector2(.5f, StreakMiddle + StreakHalf * across)
                        : new Vector2(DotMiddle + DotHalf * across, DotMiddle);
                    colors[pointCount++] = rowColor;
                }

                if (row == 0)
                {
                    continue;
                }

                int rowStart = firstPoint + row * 3;
                AddQuad(rowStart - 3, rowStart - 2, rowStart + 1, rowStart, triangles, ref triangleCount);
                AddQuad(rowStart - 2, rowStart - 1, rowStart + 2, rowStart + 1, triangles, ref triangleCount);
            }

            var ahead = Vector3.Cross(toEye, side);

            if (outline.RoundFront)
            {
                AddHalfDot(layer, side, ahead, width, 1f, positions, textureCoordinates, colors, triangles,
                    ref pointCount, ref triangleCount);
            }

            // from the front or from behind the other half too
            if (outline.RoundFront && frontView > 0f)
            {
                AddHalfDot(layer, side, -ahead, width, frontView, positions, textureCoordinates, colors, triangles,
                    ref pointCount, ref triangleCount);
            }
        }

        /// <summary>Half of the soft dot, from the front of the streak outwards.</summary>
        private static void AddHalfDot(in TracerShape.Layer layer, Vector3 side, Vector3 outwards, float width,
            float strength, Vector3[] positions, Vector2[] textureCoordinates, Vector4[] colors, int[] triangles,
            ref int pointCount, ref int triangleCount)
        {
            var color = layer.Color;
            color.W *= strength;
            int firstPoint = pointCount;

            for (int row = 0; row < 2; row++)
            {
                for (int across = -1; across <= 1; across++)
                {
                    positions[pointCount] = layer.Position + (side * across + outwards * row) * width;
                    textureCoordinates[pointCount] = new Vector2(DotMiddle + DotHalf * across,
                        DotMiddle + DotHalf * row);
                    colors[pointCount++] = color;
                }
            }

            AddQuad(firstPoint, firstPoint + 1, firstPoint + 4, firstPoint + 3, triangles, ref triangleCount);
            AddQuad(firstPoint + 1, firstPoint + 2, firstPoint + 5, firstPoint + 4, triangles, ref triangleCount);
        }

        /// <summary>The value of an outline at this row, between two of its points a mix of both.</summary>
        private static float At(float[] values, int row)
        {
            int point = Math.Min(row / Between, OutlinePoints - 2);
            float share = (row - point * Between) / (float)Between;
            return values[point] + (values[point + 1] - values[point]) * share;
        }

        /// <summary>0 to 1 with a soft start and end.</summary>
        private static float Smooth(float value)
        {
            value = Math.Clamp(value, 0f, 1f);
            return value * value * (3f - 2f * value);
        }

        private static void AddQuad(int first, int second, int third, int fourth, int[] triangles,
            ref int triangleCount)
        {
            triangles[triangleCount++] = first;
            triangles[triangleCount++] = second;
            triangles[triangleCount++] = third;
            triangles[triangleCount++] = first;
            triangles[triangleCount++] = third;
            triangles[triangleCount++] = fourth;
        }
    }
}
