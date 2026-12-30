using System;
using System.Numerics;

namespace DynamicLights
{
    /// <summary>
    /// The shape of a tracer, only sums. The game crosses two flat sheets, which looks like a plus sign from the front. This is one strip that turns to face the camera, with a round
    /// front and a tail that gets thinner and fades. Everything is painted with the soft round dot of the game's own texture (its upper right quarter).
    /// </summary>
    internal static class TracerShape
    {
        internal const int Points = Rings * 3 + 6 + 6, Corners = ((Rings - 1) * 4 + 2 + 4 + 2) * 3;
        private const int Rings = 8; private const float Mid = .75f, Half = .245f;

        internal struct Layer { public Vector3 Place, Way; public Vector4 Color; public bool Solid, Game, Face; public float Wide, Long, Tail, Front, Even; /* Solid: the streak of the game texture (its lower half) in place of the dot, as bright across most of its width, without the round ends; Tail: strength at the end, Front: strength seen from the front, Even: how little it gets thinner and weaker along the way, all of 1; Game: with Solid, the whole streak of the game texture from front to back; Face: only seen from the front or from behind */ }

        /// <summary>Writes one layer, seen from this place. p and t: how much of the arrays is used.</summary>
        internal static void Add(in Layer a, Vector3 eye, Vector3 up, Vector3[] at, Vector2[] uv, Vector4[] color, int[] tri, ref int p, ref int t)
        {
            var look = eye - a.Place; float far = look.Length(); if (far < .01f) return; look /= far;
            var side = Vector3.Cross(a.Way, look); float turned = side.Length(); // 0: flies straight at the camera or away from it
            side = turned > 1e-4f ? side / turned : Vector3.Normalize(Vector3.Cross(up, look)); var ahead = Vector3.Cross(look, side); // flying direction, as the camera sees it
            // Seen from the front the strip is too short to be the other half of the dot: that half comes in as it shortens, and the start of the strip goes, so there is no seam.
            float w = a.Wide, tail = Vector3.Distance(eye, a.Place - a.Way * a.Long), seen = a.Long * turned * far / Math.Max(.1f, tail), end = Math.Clamp(1f - seen / (w * 1.5f), 0f, 1f); end *= end * (3f - 2f * end);
            var full = a.Color; full.W *= 1f + (a.Front - 1f) * end; if (a.Face) full.W *= Math.Max(0f, 1f - turned * turned * 4f); int body = p;
            for (int i = 0; i < Rings; i++)
            {
                float s = i / (Rings - 1f); s *= s * .5f + .5f; if (a.Solid && i == 1) s *= .35f; // closer together at the front
                float wide = w * (1f - .75f * s * (1f - a.Even)), strong = (1f - s) * (1f - s) * (1f - a.Tail) + a.Tail * (1f - s); strong += (1f - s * s * s - strong) * a.Even; var c = full; c.W *= strong * (1f - end * (1f - s)); var o = a.Place - a.Way * (a.Long * s);
                float along = .5f; if (a.Game) { along = .005f + .99f * s; wide = w; c = full; c.W *= 1f - end; if (i < 4) { float seenSide = Math.Min(1f, turned * turned * 4f); c.W *= seenSide + (1f - seenSide) * i / 4f; } } /* from the front the streak grows softly out of the dot */ else if (a.Solid && i == 0) c.W = 0f; // fades in, the round dot of the other layers is the front
                Put(o - side * wide, a.Solid ? along - Mid : -Half, a.Solid ? .01f - Mid : 0f, c, at, uv, color, ref p); Put(o, a.Solid ? along - Mid : 0f, a.Solid ? .25f - Mid : 0f, c, at, uv, color, ref p); Put(o + side * wide, a.Solid ? along - Mid : Half, a.Solid ? .49f - Mid : 0f, c, at, uv, color, ref p);
                if (i > 0) { int b = body + i * 3; Quad(b - 3, b - 2, b + 1, b, tri, ref t); Quad(b - 2, b - 1, b + 2, b + 1, tri, ref t); }
            }
            if (a.Solid) return;
            Row(a, full, side, w, at, uv, color, ref p); Cap(a, full, side, ahead, w, 1f, at, uv, color, tri, ref p, ref t); // the round front
            var back = full; back.W *= end; Row(a, back, side, w, at, uv, color, ref p); Cap(a, back, side, ahead, w, -1f, at, uv, color, tri, ref p, ref t);
        }

        private static void Row(in Layer a, Vector4 c, Vector3 side, float w, Vector3[] at, Vector2[] uv, Vector4[] color, ref int p)
        {
            Put(a.Place - side * w, -Half, 0f, c, at, uv, color, ref p); Put(a.Place, 0f, 0f, c, at, uv, color, ref p); Put(a.Place + side * w, Half, 0f, c, at, uv, color, ref p);
        }

        /// <summary>Half of the dot, from the row of points before it.</summary>
        private static void Cap(in Layer a, Vector4 full, Vector3 side, Vector3 ahead, float w, float way, Vector3[] at, Vector2[] uv, Vector4[] color, int[] tri, ref int p, ref int t)
        {
            var o = a.Place + ahead * (w * way); int c = p, from = p - 3;
            Put(o - side * w, -Half, Half * way, full, at, uv, color, ref p); Put(o, 0f, Half * way, full, at, uv, color, ref p); Put(o + side * w, Half, Half * way, full, at, uv, color, ref p);
            Quad(from, from + 1, c + 1, c, tri, ref t); Quad(from + 1, from + 2, c + 2, c + 1, tri, ref t);
        }

        private static void Put(Vector3 o, float u, float v, Vector4 c, Vector3[] at, Vector2[] uv, Vector4[] color, ref int p) { at[p] = o; uv[p] = new Vector2(Mid + u, Mid + v); color[p++] = c; }
        private static void Quad(int a, int b, int c, int d, int[] tri, ref int t) { tri[t++] = a; tri[t++] = b; tri[t++] = c; tri[t++] = a; tri[t++] = c; tri[t++] = d; }
    }

    internal static class TracerLayers
    {
        /// <summary>
        /// The own gun has moved on since the shot. A streak that reaches back to it ends at the muzzle where it is now, not beside or behind it. way and length change; the front stays.
        /// </summary>
        internal static bool Attach(Vector3 front, Vector3 muzzle, ref Vector3 way, ref float length)
        {
            const float Gap = .1f; var to = front - muzzle; float far = to.Length(), along = Vector3.Dot(to, way); if (length < along - .8f) return false; // does not reach back that far
            if (far > 1f && along > far * .97f) { way = to / far; length = Math.Max(.05f, far - Gap); } else length = Math.Clamp(along - Gap, .05f, length); // very close to the muzzle, or fired just before turning: only shorter
            return true;
        }

        /// <summary>For rifles: long, and as thick, solid and bright as in the game along the whole way. thick: of the width in the game. bright: times the color. length: already the long one.</summary>
        internal static System.Collections.Generic.IEnumerable<TracerShape.Layer> Laser(Vector3 place, Vector3 way, Vector4 color, float size, float length, float core, float halo, float wide, float thick, float bright)
        {
            var body = color * bright; body.W = color.W; yield return new TracerShape.Layer { Place = place, Way = way, Color = body, Wide = size * .5f * thick, Long = length, Tail = .35f, Front = 1f, Even = .9f, Solid = true };
            size *= .5f * thick; yield return new TracerShape.Layer { Place = place, Way = way, Color = color, Wide = size, Long = length, Tail = .35f, Front = .8f, Even = .9f };
            if (halo > 0f) { var c = color; c.W *= halo; yield return new TracerShape.Layer { Place = place, Way = way, Color = c, Wide = size * .75f * wide, Long = length, Tail = 0f, Front = .45f, Even = .6f }; }
            if (core > 0f)
            {
                float top = Math.Max(color.X, Math.Max(color.Y, color.Z)); var hot = Vector4.Lerp(color, new Vector4(top, top, top, color.W), .6f) * core; hot.W = color.W;
                yield return new TracerShape.Layer { Place = place, Way = way, Color = hot, Wide = size * .8f, Long = length * .97f, Tail = .2f, Front = 1f, Even = 1f };
            }
        }

        /// <summary>As in the game, its own streak and dot in its own colors, but on one sheet that turns to the camera in place of two crossed ones. back: the color of the dot.</summary>
        internal static System.Collections.Generic.IEnumerable<TracerShape.Layer> Same(Vector3 place, Vector3 way, Vector4 color, Vector4 back, float size, float length)
        {
            const float Sheets = 1.27f; // two crossed sheets, seen from any side, on average
            color.X *= Sheets; color.Y *= Sheets; color.Z *= Sheets; yield return new TracerShape.Layer { Place = place, Way = way, Color = color, Wide = size * .5f, Long = length, Tail = 1f, Front = 1f, Even = 1f, Solid = true, Game = true };
            if (back.W > 0f) yield return new TracerShape.Layer { Place = place - way * (.03f * length), Way = way, Color = back, Wide = size * .5f, Long = .01f, Tail = 1f, Front = 1f, Face = true };
        }

        /// <summary>The streak itself, a wide soft halo and a thin hot core. size and length as the game means them; core or halo 0: without it.</summary>
        internal static System.Collections.Generic.IEnumerable<TracerShape.Layer> Of(Vector3 place, Vector3 way, Vector4 color, float size, float length, float core, float halo, float wide)
        {
            const float Fill = .75f; // the dot fades towards its edge, the game's sheet does not: half the size, times 1.5
            yield return new TracerShape.Layer { Place = place, Way = way, Color = color, Wide = size * Fill, Long = length, Tail = .35f, Front = .8f };
            if (halo > 0f) { var c = color; c.W *= halo; yield return new TracerShape.Layer { Place = place, Way = way, Color = c, Wide = size * Fill * .75f * wide, Long = length, Tail = 0f, Front = .45f }; }
            if (core > 0f)
            {
                float top = Math.Max(color.X, Math.Max(color.Y, color.Z)); var hot = Vector4.Lerp(color, new Vector4(top, top, top, color.W), .6f) * core; hot.W = color.W;
                yield return new TracerShape.Layer { Place = place, Way = way, Color = hot, Wide = size * Fill * .5f, Long = length * .6f, Tail = .2f, Front = 1f };
            }
        }
    }
}
