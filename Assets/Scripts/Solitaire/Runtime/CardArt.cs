using System;
using Solitaire.Core;
using UnityEngine;

namespace Solitaire
{
    /// <summary>
    /// Draws every sprite the game uses at startup (rounded panels, suit symbols, the card-back pattern), so the
    /// project needs no image assets and the art stays sharp at any resolution.
    /// </summary>
    public static class CardArt
    {
        /// <summary>Corner radius of the rounded sprites, in texture pixels. Their 9-slice border is a little larger.</summary>
        public const int CornerRadius = 24;

        static Sprite rounded, roundedOutline, cardFace, pattern, recycle, softShadow;
        static readonly Sprite[] suits = new Sprite[4];

        /// <summary>A filled rounded rectangle (9-sliced), tinted by the Image color.</summary>
        public static Sprite Rounded => rounded ? rounded : rounded = MakeRounded(0f, false);

        /// <summary>The outline of a rounded rectangle (9-sliced).</summary>
        public static Sprite RoundedOutline => roundedOutline ? roundedOutline : roundedOutline = MakeRounded(4f, false);

        /// <summary>A card face: off-white with a thin grey edge (9-sliced).</summary>
        public static Sprite CardFace => cardFace ? cardFace : cardFace = MakeRounded(2.5f, true);

        /// <summary>A blurred rounded rectangle used as a drop shadow (9-sliced).</summary>
        public static Sprite SoftShadow => softShadow ? softShadow : softShadow = MakeShadow();

        /// <summary>A repeating diamond lattice for card backs.</summary>
        public static Sprite Pattern => pattern ? pattern : pattern = MakePattern();

        /// <summary>A circular arrow shown on the empty stock when the waste can be turned over.</summary>
        public static Sprite Recycle => recycle ? recycle : recycle = MakeRecycle();

        public static Sprite SuitSprite(Suit suit)
        {
            int i = (int)suit;
            if (!suits[i]) suits[i] = MakeSuit(suit);
            return suits[i];
        }

        // ---------------------------------------------------------------- rounded rectangles

        static float RoundedRectDistance(float px, float py, float halfW, float halfH, float r)
        {
            float qx = Mathf.Abs(px) - (halfW - r);
            float qy = Mathf.Abs(py) - (halfH - r);
            float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
            float inside = Mathf.Min(Mathf.Max(qx, qy), 0f);
            return outside + inside - r;
        }

        static Sprite MakeRounded(float outline, bool cardEdge)
        {
            const int size = 96;
            var tex = NewTexture(size, size, false);
            var pixels = new Color32[size * size];
            float half = size / 2f;
            Color edge = new Color32(0xB9, 0xB6, 0xAE, 0xFF);
            Color face = Theme.CardFace;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = RoundedRectDistance(x + 0.5f - half, y + 0.5f - half, half - 1f, half - 1f, CornerRadius);
                    float outer = Mathf.Clamp01(0.5f - d);
                    Color c;
                    if (cardEdge)
                    {
                        float inner = Mathf.Clamp01(0.5f - (d + outline));
                        c = Color.Lerp(edge, face, inner);
                        c.a = outer;
                    }
                    else if (outline > 0f)
                    {
                        float inner = Mathf.Clamp01(0.5f - (d + outline));
                        c = new Color(1f, 1f, 1f, Mathf.Clamp01(outer - inner));
                    }
                    else c = new Color(1f, 1f, 1f, outer);
                    pixels[y * size + x] = c;
                }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            int b = CornerRadius + 4;
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        static Sprite MakeShadow()
        {
            const int size = 96;
            const float blur = 10f;
            var tex = NewTexture(size, size, false);
            var pixels = new Color32[size * size];
            float half = size / 2f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = RoundedRectDistance(x + 0.5f - half, y + 0.5f - half, half - blur - 1f, half - blur - 1f, CornerRadius - 6);
                    float a = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((d + blur * 0.5f) / (blur * 1.5f)));
                    pixels[y * size + x] = new Color(0f, 0f, 0f, a);
                }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            int b = CornerRadius + 12;
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        // ---------------------------------------------------------------- suits

        /// <summary>The classic heart curve, mapped so the shape fills the square [-1, 1] with its tip at the bottom.</summary>
        static bool InHeart(float u, float v)
        {
            float x = u * 1.2f;
            float y = v * 1.18f + 0.125f;
            float a = x * x + y * y - 1f;
            return a * a * a - x * x * y * y * y <= 0f;
        }

        static bool InStem(float u, float v, float top)
        {
            if (v < -0.95f || v > top) return false;
            float t = (top - v) / (top + 0.95f);
            return Mathf.Abs(u) <= 0.06f + 0.30f * t * t;
        }

        static bool InCircle(float u, float v, float cx, float cy, float r) => (u - cx) * (u - cx) + (v - cy) * (v - cy) <= r * r;

        /// <summary>
        /// Whether the point (u, v) lies inside the suit symbol drawn in the square [-1, 1] (v up). Shared with the
        /// app-icon generator so the icon's pips match the cards.
        /// </summary>
        public static bool InSuit(Suit suit, float u, float v)
        {
            switch (suit)
            {
                case Suit.Hearts:
                    return InHeart(u / 0.98f, v / 0.98f);
                case Suit.Diamonds:
                    return Mathf.Abs(u) / 0.74f + Mathf.Abs(v) / 0.98f <= 1f;
                case Suit.Spades:
                    return InHeart(u / 0.82f, -(v - 0.17f) / 0.80f) || InStem(u, v, -0.25f);
                default:
                    return InCircle(u, v, 0f, 0.47f, 0.33f) || InCircle(u, v, -0.42f, -0.08f, 0.33f) ||
                           InCircle(u, v, 0.42f, -0.08f, 0.33f) || InCircle(u, v, 0f, 0.1f, 0.2f) || InStem(u, v, -0.05f);
            }
        }

        static Sprite MakeSuit(Suit suit)
        {
            const int size = 128;
            const int ss = 4;
            var tex = NewTexture(size, size, true);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int hits = 0;
                    for (int sy = 0; sy < ss; sy++)
                        for (int sx = 0; sx < ss; sx++)
                        {
                            float u = ((x + (sx + 0.5f) / ss) / size) * 2f - 1f;
                            float v = ((y + (sy + 0.5f) / ss) / size) * 2f - 1f;
                            if (InSuit(suit, u, v)) hits++;
                        }
                    pixels[y * size + x] = new Color(1f, 1f, 1f, hits / (float)(ss * ss));
                }
            tex.SetPixels32(pixels);
            tex.Apply(true, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        // ---------------------------------------------------------------- pattern and icons

        static Sprite MakePattern()
        {
            const int size = 32;
            var tex = NewTexture(size, size, true);
            tex.wrapMode = TextureWrapMode.Repeat;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float a = DistanceToLattice(x + 0.5f, y + 0.5f, size);
                    float line = Mathf.Clamp01(1.6f - a);
                    float dot = Mathf.Clamp01(3.2f - new Vector2(x + 0.5f - size / 2f, y + 0.5f - size / 2f).magnitude);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Max(line, dot));
                }
            tex.SetPixels32(pixels);
            tex.Apply(true, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        }

        static float DistanceToLattice(float x, float y, int size)
        {
            float d1 = Mathf.Repeat(x + y, size);
            float d2 = Mathf.Repeat(x - y, size);
            d1 = Mathf.Min(d1, size - d1);
            d2 = Mathf.Min(d2, size - d2);
            return Mathf.Min(d1, d2) * 0.7071f;
        }

        static Sprite MakeRecycle()
        {
            const int size = 128;
            const int ss = 4;
            var tex = NewTexture(size, size, true);
            var pixels = new Color32[size * size];
            const float radius = 0.58f, width = 0.13f;
            const float gapStart = 20f, gapEnd = 75f;
            float tipAngle = gapStart * Mathf.Deg2Rad;
            var tipCenter = new Vector2(Mathf.Cos(tipAngle), Mathf.Sin(tipAngle)) * radius;
            // The arc runs counter-clockwise from the gap's far side round to tipAngle, so the arrow points that way.
            var tangent = new Vector2(-Mathf.Sin(tipAngle), Mathf.Cos(tipAngle));
            var normal = new Vector2(Mathf.Cos(tipAngle), Mathf.Sin(tipAngle));
            Vector2 a = tipCenter + normal * 0.26f, b = tipCenter - normal * 0.26f, c = tipCenter + tangent * 0.3f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int hits = 0;
                    for (int sy = 0; sy < ss; sy++)
                        for (int sx = 0; sx < ss; sx++)
                        {
                            float u = ((x + (sx + 0.5f) / ss) / size) * 2f - 1f;
                            float v = ((y + (sy + 0.5f) / ss) / size) * 2f - 1f;
                            float r = Mathf.Sqrt(u * u + v * v);
                            float ang = Mathf.Repeat(Mathf.Atan2(v, u) * Mathf.Rad2Deg, 360f);
                            bool ring = Mathf.Abs(r - radius) <= width / 2f && (ang < gapStart || ang > gapEnd);
                            if (ring || InTriangle(new Vector2(u, v), a, b, c)) hits++;
                        }
                    pixels[y * size + x] = new Color(1f, 1f, 1f, hits / (float)(ss * ss));
                }
            tex.SetPixels32(pixels);
            tex.Apply(true, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Cross(p, a, b), d2 = Cross(p, b, c), d3 = Cross(p, c, a);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }

        static float Cross(Vector2 p, Vector2 a, Vector2 b) => (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);

        static Texture2D NewTexture(int w, int h, bool mips)
        {
            return new Texture2D(w, h, TextureFormat.RGBA32, mips)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
                anisoLevel = 1,
            };
        }
    }
}
