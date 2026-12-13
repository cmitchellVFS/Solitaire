using Solitaire.Core;
using UnityEngine;

namespace Solitaire
{
    /// <summary>Player options, kept in PlayerPrefs.</summary>
    public sealed class GameSettings
    {
        public DrawMode Draw = DrawMode.Three;
        public ScoringMode Scoring = ScoringMode.Standard;
        public bool AutoFinish = true;
        public bool ShowTimer = true;
        public int TableColor;
        public int CardBack;

        const string Prefix = "solitaire.";

        public static GameSettings Load()
        {
            return new GameSettings
            {
                Draw = PlayerPrefs.GetInt(Prefix + "draw", 3) == 1 ? DrawMode.One : DrawMode.Three,
                Scoring = PlayerPrefs.GetInt(Prefix + "scoring", 0) == 1 ? ScoringMode.Vegas : ScoringMode.Standard,
                AutoFinish = PlayerPrefs.GetInt(Prefix + "autoFinish", 1) == 1,
                ShowTimer = PlayerPrefs.GetInt(Prefix + "showTimer", 1) == 1,
                TableColor = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "tableColor", 0), 0, Theme.TableColors.Length - 1),
                CardBack = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "cardBack", 0), 0, Theme.CardBacks.Length - 1),
            };
        }

        public void Save()
        {
            PlayerPrefs.SetInt(Prefix + "draw", (int)Draw);
            PlayerPrefs.SetInt(Prefix + "scoring", (int)Scoring);
            PlayerPrefs.SetInt(Prefix + "autoFinish", AutoFinish ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "showTimer", ShowTimer ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "tableColor", TableColor);
            PlayerPrefs.SetInt(Prefix + "cardBack", CardBack);
            PlayerPrefs.Save();
        }
    }

    /// <summary>Colors shared by every screen.</summary>
    public static class Theme
    {
        public static readonly string[] TableColorNames = { "Green", "Blue", "Burgundy", "Slate" };
        public static readonly Color[] TableColors =
        {
            new Color32(0x1E, 0x6B, 0x45, 0xFF),
            new Color32(0x1D, 0x4E, 0x7A, 0xFF),
            new Color32(0x6E, 0x22, 0x2F, 0xFF),
            new Color32(0x33, 0x3D, 0x47, 0xFF),
        };

        public static readonly string[] CardBackNames = { "Navy", "Crimson", "Forest", "Plum" };
        public static readonly Color[] CardBacks =
        {
            new Color32(0x24, 0x3B, 0x8C, 0xFF),
            new Color32(0xA8, 0x23, 0x2E, 0xFF),
            new Color32(0x2E, 0x6E, 0x3A, 0xFF),
            new Color32(0x63, 0x34, 0x7E, 0xFF),
        };

        public static readonly Color Red = new Color32(0xC6, 0x28, 0x28, 0xFF);
        public static readonly Color Black = new Color32(0x1F, 0x1F, 0x24, 0xFF);
        public static readonly Color CardFace = new Color32(0xFD, 0xFC, 0xF8, 0xFF);
        public static readonly Color Text = new Color32(0xF4, 0xF1, 0xE8, 0xFF);
        public static readonly Color TextDim = new Color(1f, 1f, 1f, 0.7f);
        public static readonly Color Bar = new Color(0f, 0f, 0f, 0.28f);
        public static readonly Color Button = new Color32(0xF4, 0xF1, 0xE8, 0xFF);
        public static readonly Color ButtonText = new Color32(0x1F, 0x2A, 0x24, 0xFF);
        public static readonly Color ButtonQuiet = new Color(1f, 1f, 1f, 0.14f);
        public static readonly Color Accent = new Color32(0xF2, 0xC1, 0x4E, 0xFF);
        public static readonly Color Slot = new Color(1f, 1f, 1f, 0.22f);

        public static Color SuitColor(Suit suit) => suit == Suit.Diamonds || suit == Suit.Hearts ? Red : Black;

        /// <summary>A darker shade of a table color, for panels drawn over it.</summary>
        public static Color Shade(Color c, float amount) => Color.Lerp(c, Color.black, amount);
    }
}
