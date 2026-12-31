using System;
using System.Numerics;

namespace DynamicLights
{
    /// <summary>
    /// The shape of a tracer, only sums. The game crosses two flat sheets, which looks like a plus sign from the
    /// front. This is one strip that turns to face the camera, with a round front and a tail that gets thinner
    /// and fades. Everything is painted with the soft round dot of the game's own texture (its upper right
    /// quarter).
    /// </summary>
    internal static class TracerShape
    {
        // the round shape needs fewer: Rings * 3 + 12 points and Rings * 12 + 12 corners
        internal const int PointsPerLayer = TracerStreak.PointsPerLayer;
        internal const int CornersPerLayer = TracerStreak.CornersPerLayer;

        // rows of points along the streak
        private const int Rings = 8;

        private const float Mid = .75f;
        private const float Half = .245f;

        internal struct Layer
        {
            public Vector3 Position;
            public Vector3 Direction;
            public Vector4 Color;

            /// <summary>For the look Cinematic: half the width for each m of distance to the eye, at least.</summary>
            public float LeastWidthPerMeter;

            /// <summary>
            /// The streak of the game texture (its lower half) in place of the dot, without the round ends.
            /// </summary>
            public bool Solid;

            /// <summary>With Solid: the whole streak of the game texture from front to back.</summary>
            public bool WholeTexture;

            /// <summary>Only seen from the front or from behind.</summary>
            public bool OnlyFromFront;

            public float Width;
            public float Length;

            /// <summary>How strong the end still is, 0 to 1.</summary>
            public float TailStrength;

            /// <summary>How strong it is when seen from the front, 0 to 1.</summary>
            public float FrontStrength;

            /// <summary>How little it gets thinner and weaker along the way, 0 to 1.</summary>
            public float Evenness;

            /// <summary>Set: drawn by TracerStreak, which only uses this, Solid, Width and Length.</summary>
            public TracerStreak.Outline Outline;
        }

        /// <summary>
        /// Writes one layer into the arrays of the mesh, as seen from the eye. pointCount and triangleCount say how
        /// much of the arrays is used already.
        /// </summary>
        internal static void Add(in Layer layer, Vector3 eye, Vector3 up, Vector3[] positions,
            Vector2[] textureCoordinates, Vector4[] color, int[] triangles, ref int pointCount, ref int triangleCount)
        {
            if (layer.Outline != null)
            {
                TracerStreak.Add(layer, eye, up, positions, textureCoordinates, color, triangles, ref pointCount,
                    ref triangleCount);
                return;
            }

            var toEye = eye - layer.Position;
            float distance = toEye.Length();

            if (distance < .01f)
            {
                return;
            }

            toEye /= distance;
            var side = Vector3.Cross(layer.Direction, toEye);

            // 0: flies straight at the camera or away from it
            float sideView = side.Length();
            side = sideView > 1e-4f ? side / sideView : Vector3.Normalize(Vector3.Cross(up, toEye));

            // flying direction, as the camera sees it
            var ahead = Vector3.Cross(toEye, side);

            // Seen from the front the strip is too short to be the other half of the dot: that half comes in as
            // it shortens, and the start of the strip goes, so there is no seam.
            float width = layer.Width;
            float tailDistance = Vector3.Distance(eye, layer.Position - layer.Direction * layer.Length);
            float seenLength = layer.Length * sideView * distance / Math.Max(.1f, tailDistance);
            float endView = Math.Clamp(1f - seenLength / (width * 1.5f), 0f, 1f);
            endView *= endView * (3f - 2f * endView);
            var fullColor = layer.Color;
            fullColor.W *= 1f + (layer.FrontStrength - 1f) * endView;

            if (layer.OnlyFromFront)
            {
                fullColor.W *= Math.Max(0f, 1f - sideView * sideView * 4f);
            }

            int firstPoint = pointCount;

            for (int index = 0; index < Rings; index++)
            {
                float part = index / (Rings - 1f);
                part *= part * .5f + .5f;

                if (layer.Solid && index == 1)
                {
                    // closer together at the front
                    part *= .35f;
                }

                float rowWidth = width * (1f - .75f * part * (1f - layer.Evenness));
                float strength = (1f - part) * (1f - part) * (1f - layer.TailStrength)
                    + layer.TailStrength * (1f - part);
                strength += (1f - part * part * part - strength) * layer.Evenness;
                var center = layer.Position - layer.Direction * (layer.Length * part);

                var rowColor = fullColor;
                rowColor.W *= strength * (1f - endView * (1f - part));
                float textureAlong = .5f;

                // from the front the streak grows softly out of the dot
                if (layer.WholeTexture)
                {
                    textureAlong = .005f + .99f * part;
                    rowWidth = width;
                    rowColor = fullColor;
                    rowColor.W *= 1f - endView;

                    if (index < 4)
                    {
                        float sideShare = Math.Min(1f, sideView * sideView * 4f);
                        rowColor.W *= sideShare + (1f - sideShare) * index / 4f;
                    }
                }
                else if (layer.Solid && index == 0)
                {
                    // fades in, the round dot of the other layers is the front
                    rowColor.W = 0f;
                }

                AddPoint(center - side * rowWidth, layer.Solid ? textureAlong - Mid : -Half,
                    layer.Solid ? .01f - Mid : 0f, rowColor, positions, textureCoordinates, color, ref pointCount);
                AddPoint(center, layer.Solid ? textureAlong - Mid : 0f, layer.Solid ? .25f - Mid : 0f, rowColor,
                    positions, textureCoordinates, color, ref pointCount);
                AddPoint(center + side * rowWidth, layer.Solid ? textureAlong - Mid : Half,
                    layer.Solid ? .49f - Mid : 0f, rowColor, positions, textureCoordinates, color, ref pointCount);

                if (index > 0)
                {
                    int rowStart = firstPoint + index * 3;
                    AddQuad(rowStart - 3, rowStart - 2, rowStart + 1, rowStart, triangles, ref triangleCount);
                    AddQuad(rowStart - 2, rowStart - 1, rowStart + 2, rowStart + 1, triangles, ref triangleCount);
                }
            }

            if (layer.Solid)
            {
                return;
            }

            AddRow(layer, fullColor, side, width, positions, textureCoordinates, color, ref pointCount);

            // the round front
            AddCap(layer, fullColor, side, ahead, width, 1f, positions, textureCoordinates, color, triangles,
                ref pointCount, ref triangleCount);
            var backColor = fullColor;
            backColor.W *= endView;
            AddRow(layer, backColor, side, width, positions, textureCoordinates, color, ref pointCount);
            AddCap(layer, backColor, side, ahead, width, -1f, positions, textureCoordinates, color, triangles,
                ref pointCount, ref triangleCount);
        }

        private static void AddRow(in Layer layer, Vector4 rowColor, Vector3 side, float width, Vector3[] positions,
            Vector2[] textureCoordinates, Vector4[] color, ref int pointCount)
        {
            AddPoint(layer.Position - side * width, -Half, 0f, rowColor, positions, textureCoordinates, color,
                ref pointCount);
            AddPoint(layer.Position, 0f, 0f, rowColor, positions, textureCoordinates, color, ref pointCount);
            AddPoint(layer.Position + side * width, Half, 0f, rowColor, positions, textureCoordinates, color,
                ref pointCount);
        }

        /// <summary>Half of the dot, from the row of points before it.</summary>
        private static void AddCap(in Layer layer, Vector4 capColor, Vector3 side, Vector3 ahead, float width,
            float sign, Vector3[] positions, Vector2[] textureCoordinates, Vector4[] color, int[] triangles,
            ref int pointCount, ref int triangleCount)
        {
            var center = layer.Position + ahead * (width * sign);
            int firstNew = pointCount;
            int firstOld = pointCount - 3;
            AddPoint(center - side * width, -Half, Half * sign, capColor, positions, textureCoordinates, color,
                ref pointCount);
            AddPoint(center, 0f, Half * sign, capColor, positions, textureCoordinates, color, ref pointCount);
            AddPoint(center + side * width, Half, Half * sign, capColor, positions, textureCoordinates, color,
                ref pointCount);
            AddQuad(firstOld, firstOld + 1, firstNew + 1, firstNew, triangles, ref triangleCount);
            AddQuad(firstOld + 1, firstOld + 2, firstNew + 2, firstNew + 1, triangles, ref triangleCount);
        }

        private static void AddPoint(Vector3 position, float offsetU, float offsetV, Vector4 pointColor,
            Vector3[] positions, Vector2[] textureCoordinates, Vector4[] color, ref int pointCount)
        {
            positions[pointCount] = position;
            textureCoordinates[pointCount] = new Vector2(Mid + offsetU, Mid + offsetV);
            color[pointCount++] = pointColor;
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

    internal static class TracerLayers
    {
        /// <summary>
        /// The own gun has moved on since the shot. A streak that reaches back to it ends at the muzzle where it
        /// is now, not beside or behind it. direction and length change; the front stays.
        /// </summary>
        internal static bool AttachToMuzzle(Vector3 front, Vector3 muzzle, ref Vector3 direction, ref float length)
        {
            const float Gap = .1f;
            var toFront = front - muzzle;
            float distance = toFront.Length();
            float along = Vector3.Dot(toFront, direction);

            if (length < along - .8f)
            {
                // does not reach back that far
                return false;
            }

            if (distance > 1f && along > distance * .97f)
            {
                direction = toFront / distance;
                length = Math.Max(.05f, distance - Gap);
            }
            else
            {
                // very close to the muzzle, or fired just before turning: only shorter
                length = Math.Clamp(along - Gap, .05f, length);
            }

            return true;
        }

        /// <summary>
        /// For rifles: long, and as thick, solid and bright as in the game along the whole way. thickness and
        /// brightness: 1 is as in the game. length: already the long one.
        /// </summary>
        internal static System.Collections.Generic.IEnumerable<TracerShape.Layer> Laser(Vector3 position,
            Vector3 direction, Vector4 color, float size, float length, float core, float halo, float haloWidth,
            float thickness, float brightness)
        {
            var bodyColor = color * brightness;
            bodyColor.W = color.W;
            yield return new TracerShape.Layer
            {
                Position = position,
                Direction = direction,
                Color = bodyColor,
                Width = size * .5f * thickness,
                Length = length,
                TailStrength = .35f,
                FrontStrength = 1f,
                Evenness = .9f,
                Solid = true
            };

            size *= .5f * thickness;
            yield return new TracerShape.Layer
            {
                Position = position,
                Direction = direction,
                Color = color,
                Width = size,
                Length = length,
                TailStrength = .35f,
                FrontStrength = .8f,
                Evenness = .9f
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
                    Width = size * .75f * haloWidth,
                    Length = length,
                    TailStrength = 0f,
                    FrontStrength = .45f,
                    Evenness = .6f
                };
            }

            if (core > 0f)
            {
                float brightest = Math.Max(color.X, Math.Max(color.Y, color.Z));
                var coreColor = Vector4.Lerp(color, new Vector4(brightest, brightest, brightest, color.W), .6f) * core;
                coreColor.W = color.W;
                yield return new TracerShape.Layer
                {
                    Position = position,
                    Direction = direction,
                    Color = coreColor,
                    Width = size * .8f,
                    Length = length * .97f,
                    TailStrength = .2f,
                    FrontStrength = 1f,
                    Evenness = 1f
                };
            }
        }

        /// <summary>
        /// As in the game, its own streak and dot in its own colors, but on one sheet that turns to the camera in
        /// place of two crossed ones. backColor: the color of the dot.
        /// </summary>
        internal static System.Collections.Generic.IEnumerable<TracerShape.Layer> VanillaStreak(Vector3 position,
            Vector3 direction, Vector4 color, Vector4 backColor, float size, float length)
        {
            // two crossed sheets, seen from any side, on average
            const float Sheets = 1.27f;
            color.X *= Sheets;
            color.Y *= Sheets;
            color.Z *= Sheets;
            yield return new TracerShape.Layer
            {
                Position = position,
                Direction = direction,
                Color = color,
                Width = size * .5f,
                Length = length,
                TailStrength = 1f,
                FrontStrength = 1f,
                Evenness = 1f,
                Solid = true,
                WholeTexture = true
            };

            if (backColor.W > 0f)
            {
                yield return new TracerShape.Layer
                {
                    Position = position - direction * (.03f * length),
                    Direction = direction,
                    Color = backColor,
                    Width = size * .5f,
                    Length = .01f,
                    TailStrength = 1f,
                    FrontStrength = 1f,
                    OnlyFromFront = true
                };
            }
        }

        /// <summary>
        /// The streak itself, a wide soft halo and a thin hot core. size and length as the game means them; core
        /// or halo 0: without it.
        /// </summary>
        internal static System.Collections.Generic.IEnumerable<TracerShape.Layer> PistolStreak(Vector3 position,
            Vector3 direction, Vector4 color, float size, float length, float core, float halo, float haloWidth)
        {
            // the dot fades towards its edge, the game's sheet does not: half the size, times 1.5
            const float Fill = .75f;
            yield return new TracerShape.Layer
            {
                Position = position,
                Direction = direction,
                Color = color,
                Width = size * Fill,
                Length = length,
                TailStrength = .35f,
                FrontStrength = .8f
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
                    Width = size * Fill * .75f * haloWidth,
                    Length = length,
                    TailStrength = 0f,
                    FrontStrength = .45f
                };
            }

            if (core > 0f)
            {
                float brightest = Math.Max(color.X, Math.Max(color.Y, color.Z));
                var coreColor = Vector4.Lerp(color, new Vector4(brightest, brightest, brightest, color.W), .6f) * core;
                coreColor.W = color.W;
                yield return new TracerShape.Layer
                {
                    Position = position,
                    Direction = direction,
                    Color = coreColor,
                    Width = size * Fill * .5f,
                    Length = length * .6f,
                    TailStrength = .2f,
                    FrontStrength = 1f
                };
            }
        }
    }
}
