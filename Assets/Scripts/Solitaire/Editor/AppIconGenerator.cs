using System.IO;
using System.Text;
using Solitaire.Core;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Solitaire.EditorTools
{
    /// <summary>
    /// Draws the app icon, a fan of three cards (a card back, the heart and the spade) on the table green, and sets
    /// it as the app's icon: the default icon (used on PC) and the two layers of Android's adaptive icon. The app
    /// needs Android 8 or later, where every launcher uses the adaptive icon, so the deprecated round and legacy
    /// Android icons are left empty. Run it again from Tools > Solitaire > Generate App Icons after changing the art.
    /// </summary>
    public static class AppIconGenerator
    {
        public const string Folder = "Assets/Art/Icons";
        const int Size = 1024;
        const int Supersample = 3;

        // The fan is drawn in "fan units": every card fits inside a circle of FanRadius around the origin.
        const float HalfW = 0.34f, HalfH = 0.475f, Corner = 0.06f;
        const float FanAngle = 18f;
        const float CardRise = 0.05f;
        const float FanRadius = 0.86f;
        static readonly Vector2 Pivot = new Vector2(0f, -0.9f);

        static readonly Color TableGreen = Theme.TableColors[0];
        static readonly Color BackColor = Theme.CardBacks[0];
        static readonly Color Edge = new Color32(0xB9, 0xB6, 0xAE, 0xFF);

        enum Backdrop { None, RoundedSquare, FullBleed }

        struct Card
        {
            public Vector2 Center;
            public float Cos, Sin;
            public bool FaceUp;
            public Suit Suit;
        }

        [MenuItem("Tools/Solitaire/Generate App Icons")]
        public static void GenerateMenu() => Debug.Log(GenerateAndAssign());

        /// <summary>Writes the icon PNGs to <see cref="Folder"/> and assigns them in Player Settings.</summary>
        public static string GenerateAndAssign()
        {
            Directory.CreateDirectory(Folder);
            Card[] fan = BuildFan();

            // Default icon: a rounded square, as Windows and app stores show it.
            Texture2D icon = Write("AppIcon", Render(fan, Backdrop.RoundedSquare, 0.40f));
            // Adaptive icon (Android 8+): the launcher masks both layers to its own shape and may move the foreground,
            // so the cards stay inside the safe zone, the central 66 of 108 dp (radius 0.305 of the layer).
            Texture2D background = Write("AppIconBackground", Render(fan, Backdrop.FullBleed, 0f));
            Texture2D foreground = Write("AppIconForeground", Render(fan, Backdrop.None, 0.31f));

            return Assign(icon, background, foreground);
        }

        static Card[] BuildFan()
        {
            // Left to right, drawn back to front: a card back, the heart, then the spade on top.
            float[] angles = { FanAngle, 0f, -FanAngle };
            bool[] faceUp = { false, true, true };
            Suit[] suits = { Suit.Spades, Suit.Hearts, Suit.Spades };
            var cards = new Card[3];
            for (int i = 0; i < 3; i++)
            {
                float a = angles[i] * Mathf.Deg2Rad;
                float cos = Mathf.Cos(a), sin = Mathf.Sin(a);
                Vector2 arm = new Vector2(0f, CardRise) - Pivot;
                cards[i] = new Card
                {
                    Center = Pivot + new Vector2(arm.x * cos - arm.y * sin, arm.x * sin + arm.y * cos),
                    Cos = cos,
                    Sin = sin,
                    FaceUp = faceUp[i],
                    Suit = suits[i],
                };
            }
            return cards;
        }

        // ---------------------------------------------------------------- drawing

        static Color32[] Render(Card[] fan, Backdrop backdrop, float fitRadius)
        {
            var pixels = new Color32[Size * Size];
            float scale = fitRadius / FanRadius;
            bool drawCards = fitRadius > 0f;
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    Color sum = Color.clear;
                    for (int sy = 0; sy < Supersample; sy++)
                        for (int sx = 0; sx < Supersample; sx++)
                        {
                            var p = new Vector2((x + (sx + 0.5f) / Supersample) / Size, (y + (sy + 0.5f) / Supersample) / Size);
                            Color c = BackdropAt(backdrop, p);
                            if (drawCards) c = DrawFan(fan, c, (p - new Vector2(0.5f, 0.5f)) / scale);
                            sum += c;
                        }
                    Color avg = sum / (Supersample * Supersample);
                    // Stored premultiplied while drawing; PNGs want straight alpha.
                    if (avg.a > 0.0001f) avg = new Color(avg.r / avg.a, avg.g / avg.a, avg.b / avg.a, avg.a);
                    pixels[y * Size + x] = avg;
                }
            return pixels;
        }

        static Color BackdropAt(Backdrop backdrop, Vector2 p)
        {
            if (backdrop == Backdrop.None) return Color.clear;
            if (backdrop == Backdrop.RoundedSquare && RoundedRect(p - new Vector2(0.5f, 0.5f), 0.47f, 0.47f, 0.2f) > 0f) return Color.clear;

            // Table green, a little lighter toward the top centre, like a lamp over the table.
            float t = Mathf.Clamp01((p - new Vector2(0.5f, 0.6f)).magnitude / 0.75f);
            Color light = Color.Lerp(TableGreen, Color.white, 0.12f);
            Color dark = Color.Lerp(TableGreen, Color.black, 0.2f);
            Color c = Color.Lerp(light, dark, t * t);
            c.a = 1f;
            return c;
        }

        static Color DrawFan(Card[] fan, Color dst, Vector2 f)
        {
            foreach (Card card in fan)
            {
                // Soft shadow down and to the right of each card.
                float ds = RoundedRect(ToCard(card, f - new Vector2(0.015f, -0.03f)), HalfW, HalfH, Corner);
                float shadow = 0.32f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.05f, 0.05f, ds)));
                dst = Over(dst, new Color(0f, 0f, 0f, shadow));

                Vector2 q = ToCard(card, f);
                if (RoundedRect(q, HalfW, HalfH, Corner) > 0f) continue;
                dst = Over(dst, card.FaceUp ? Face(card.Suit, q) : Back(q));
            }
            return dst;
        }

        static Vector2 ToCard(Card card, Vector2 f)
        {
            Vector2 d = f - card.Center;
            return new Vector2(d.x * card.Cos + d.y * card.Sin, -d.x * card.Sin + d.y * card.Cos);
        }

        static Color Face(Suit suit, Vector2 q)
        {
            if (RoundedRect(q, HalfW, HalfH, Corner) > -0.012f) return Edge;
            Color ink = Theme.SuitColor(suit);
            // A corner pip, which stays visible where the next card covers this one, and a large centre pip.
            if (Pip(suit, q, new Vector2(-HalfW + 0.14f, HalfH - 0.15f), 0.11f)) return ink;
            if (Pip(suit, q, new Vector2(0f, -0.02f), 0.22f)) return ink;
            return Theme.CardFace;
        }

        static bool Pip(Suit suit, Vector2 q, Vector2 center, float half)
        {
            Vector2 uv = (q - center) / half;
            return Mathf.Abs(uv.x) <= 1f && Mathf.Abs(uv.y) <= 1f && CardArt.InSuit(suit, uv.x, uv.y);
        }

        static Color Back(Vector2 q)
        {
            Color c = BackColor;
            float inner = RoundedRect(q, HalfW - 0.045f, HalfH - 0.045f, Corner - 0.03f);
            if (Mathf.Abs(inner + 0.008f) <= 0.008f) return Color.Lerp(c, Color.white, 0.6f);
            if (inner < -0.03f)
            {
                const float period = 0.1f;
                float a = Mathf.Repeat(q.x + q.y, period), b = Mathf.Repeat(q.x - q.y, period);
                float line = Mathf.Min(Mathf.Min(a, period - a), Mathf.Min(b, period - b)) * 0.7071f;
                if (line < 0.007f) c = Color.Lerp(c, Color.white, 0.2f);
            }
            return c;
        }

        static float RoundedRect(Vector2 p, float halfW, float halfH, float r)
        {
            float qx = Mathf.Abs(p.x) - (halfW - r), qy = Mathf.Abs(p.y) - (halfH - r);
            float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
            return outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        /// <summary>Straight-alpha source over a premultiplied destination; returns premultiplied.</summary>
        static Color Over(Color dst, Color src)
        {
            float a = src.a;
            return new Color(src.r * a + dst.r * (1f - a), src.g * a + dst.g * (1f - a), src.b * a + dst.b * (1f - a), a + dst.a * (1f - a));
        }

        // ---------------------------------------------------------------- files and Player Settings

        static Texture2D Write(string name, Color32[] pixels)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            tex.SetPixels32(pixels);
            tex.Apply();
            string path = $"{Folder}/{name}.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static string Assign(Texture2D icon, Texture2D background, Texture2D foreground)
        {
            var log = new StringBuilder("App icons written to " + Folder + "\n");
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            log.Append("Default icon: AppIcon\n");

            NamedBuildTarget android = NamedBuildTarget.Android;
            foreach (PlatformIconKind kind in PlayerSettings.GetSupportedIconKinds(android))
            {
                PlatformIcon[] icons = PlayerSettings.GetPlatformIcons(android, kind);
                string name = kind.ToString();
                bool adaptive = name.Contains("Adaptive");
                foreach (PlatformIcon platformIcon in icons)
                {
                    if (adaptive) platformIcon.SetTextures(background, foreground);
                    else platformIcon.SetTextures(new Texture2D[platformIcon.maxLayerCount]);
                }
                PlayerSettings.SetPlatformIcons(android, kind, icons);
                log.Append($"Android {name}: {(adaptive ? icons.Length + " sizes" : "left empty")}\n");
            }
            AssetDatabase.SaveAssets();
            return log.ToString();
        }
    }
}