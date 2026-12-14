using System;
using Solitaire.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Solitaire
{
    /// <summary>Title, a fan of aces and the main menu. Stacks vertically on a portrait screen, side by side otherwise.</summary>
    public sealed class StartScreen : MonoBehaviour
    {
        public event Action ContinueRequested, NewGameRequested, WinningDealRequested, OptionsRequested, QuitRequested;

        RectTransform hero, menu;
        Button continueButton;
        TMP_Text modeText;
        bool? portrait;

        public static StartScreen Create(RectTransform parent)
        {
            RectTransform rt = UIBuilder.Rect("Start Screen", parent).Stretch();
            var screen = rt.gameObject.AddComponent<StartScreen>();
            screen.Build();
            return screen;
        }

        void Build()
        {
            hero = UIBuilder.Rect("Hero", transform);
            menu = UIBuilder.Rect("Menu", transform);

            RectTransform fan = UIBuilder.Rect("Aces", hero);
            fan.anchorMin = fan.anchorMax = new Vector2(0.5f, 0.66f);
            fan.sizeDelta = Vector2.zero;
            Suit[] order = { Suit.Spades, Suit.Hearts, Suit.Clubs, Suit.Diamonds };
            for (int i = 0; i < order.Length; i++)
            {
                CardView card = CardView.Create(fan, Cards.Id(order[i], 1), null, Theme.CardBacks[0]);
                card.Rect.anchorMin = card.Rect.anchorMax = new Vector2(0.5f, 0.5f);
                card.Rect.pivot = new Vector2(0.5f, 0f);
                card.SetSize(new Vector2(120f, 168f));
                card.SetFaceUp(true, false);
                float t = i - 1.5f;
                card.SetTarget(new Vector2(t * 46f, -120f + Mathf.Abs(t) * -8f), false);
                card.Rect.localRotation = Quaternion.Euler(0f, 0f, -t * 11f);
            }

            TextMeshProUGUI title = UIBuilder.Label(hero, "Klondike", 112, Theme.Text, TextAlignmentOptions.Center, FontStyles.Bold);
            title.characterSpacing = -7f;
            title.rectTransform.Anchor(0f, 0.22f, 1f, 0.42f);
            TextMeshProUGUI subtitle = UIBuilder.Label(hero, "SOLITAIRE", 34, Theme.Accent, TextAlignmentOptions.Center, FontStyles.Bold);
            subtitle.characterSpacing = 40f;
            subtitle.rectTransform.Anchor(0f, 0.12f, 1f, 0.22f);

            VerticalLayoutGroup column = UIBuilder.Column(menu, 16f, new RectOffset(0, 0, 0, 0), TextAnchor.MiddleCenter);
            column.childForceExpandHeight = false;
            continueButton = UIBuilder.Button(menu, "Continue", () => ContinueRequested?.Invoke(), Theme.Accent, Theme.ButtonText, 34, 84f);
            UIBuilder.Button(menu, "New Game", () => NewGameRequested?.Invoke(), Theme.Button, Theme.ButtonText, 34, 84f);
            UIBuilder.Button(menu, "Winning Deal", () => WinningDealRequested?.Invoke(), Theme.Button, Theme.ButtonText, 34, 84f);
            UIBuilder.Button(menu, "Options", () => OptionsRequested?.Invoke(), Theme.ButtonQuiet, Theme.Text, 34, 84f);
            if (Application.platform != RuntimePlatform.Android && Application.platform != RuntimePlatform.IPhonePlayer &&
                Application.platform != RuntimePlatform.WebGLPlayer)
                UIBuilder.Button(menu, "Quit", () => QuitRequested?.Invoke(), Theme.ButtonQuiet, Theme.Text, 34, 84f);
            modeText = UIBuilder.Label(menu, "", 24, Theme.TextDim);
            UIBuilder.Layout(modeText, 48f);
        }

        public void Refresh(bool canContinue, GameSettings settings)
        {
            continueButton.gameObject.SetActive(canContinue);
            modeText.text = $"Draw {(int)settings.Draw} · {(settings.Scoring == ScoringMode.Vegas ? "Vegas" : "Standard")} scoring";
        }

        void Update()
        {
            var rect = ((RectTransform)transform).rect;
            bool isPortrait = rect.height > rect.width;
            if (portrait == isPortrait) return;
            portrait = isPortrait;
            if (isPortrait)
            {
                hero.Anchor(0.05f, 0.5f, 0.95f, 0.97f);
                menu.Anchor(0.12f, 0.04f, 0.88f, 0.52f);
            }
            else
            {
                hero.Anchor(0.02f, 0.06f, 0.52f, 0.94f);
                menu.Anchor(0.58f, 0.06f, 0.94f, 0.94f);
            }
        }
    }

    /// <summary>Draw mode, scoring, auto-finish, timer and colors. Saved as soon as they change.</summary>
    public sealed class OptionsScreen : MonoBehaviour
    {
        public event Action BackRequested;
        public event Action Changed;

        GameSettings settings;
        ScrollRect scroll;

        public static OptionsScreen Create(RectTransform parent, GameSettings settings)
        {
            RectTransform rt = UIBuilder.Rect("Options Screen", parent).Stretch();
            var screen = rt.gameObject.AddComponent<OptionsScreen>();
            screen.Build(settings);
            return screen;
        }

        void Update()
        {
            // A flicked list keeps gliding after the finger lifts: draw it at full rate until it stops.
            if (scroll != null && scroll.velocity.sqrMagnitude > 1f) IdleFrameRate.KeepAwake();
        }

        void Build(GameSettings gameSettings)
        {
            settings = gameSettings;

            // Header with a back button.
            RectTransform header = UIBuilder.Rect("Header", transform);
            header.anchorMin = new Vector2(0f, 1f);
            header.anchorMax = Vector2.one;
            header.pivot = new Vector2(0.5f, 1f);
            header.sizeDelta = new Vector2(0f, 110f);
            header.anchoredPosition = Vector2.zero;
            TextMeshProUGUI title = UIBuilder.Label(header, "Options", 56, Theme.Text, TextAlignmentOptions.Center, FontStyles.Bold);
            title.rectTransform.Stretch();
            Button back = UIBuilder.Button(header, "Back", () => BackRequested?.Invoke(), Theme.ButtonQuiet, Theme.Text, 30, 70f);
            RectTransform backRt = (RectTransform)back.transform;
            backRt.anchorMin = backRt.anchorMax = new Vector2(0f, 0.5f);
            backRt.pivot = new Vector2(0f, 0.5f);
            backRt.sizeDelta = new Vector2(150f, 70f);
            backRt.anchoredPosition = new Vector2(20f, 0f);

            // Scrolling list, so it fits a landscape phone.
            RectTransform viewport = UIBuilder.Rect("Viewport", transform).Stretch(0f, 110f, 0f, 0f);
            viewport.gameObject.AddComponent<RectMask2D>();
            Image hit = viewport.gameObject.AddComponent<Image>();
            hit.color = Color.clear;

            RectTransform content = UIBuilder.Rect("Content", viewport);
            content.anchorMin = new Vector2(0.5f, 1f);
            content.anchorMax = new Vector2(0.5f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.sizeDelta = new Vector2(640f, 0f);
            UIBuilder.Column(content, 10f, new RectOffset(20, 20, 10, 40));
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;

            Section(content, "Draw");
            UIBuilder.Segmented(content, new[] { "Draw 1", "Draw 3" }, settings.Draw == DrawMode.Three ? 1 : 0,
                i => Set(() => settings.Draw = i == 1 ? DrawMode.Three : DrawMode.One));

            Section(content, "Scoring");
            UIBuilder.Segmented(content, new[] { "Standard", "Vegas" }, (int)settings.Scoring,
                i => Set(() => settings.Scoring = (ScoringMode)i));
            Note(content, "Vegas: start at -$52, earn $5 per card on a foundation. One pass through the deck in Draw 1, three in Draw 3.");

            Section(content, "Auto-finish when every card is face up");
            UIBuilder.Segmented(content, new[] { "On", "Off" }, settings.AutoFinish ? 0 : 1, i => Set(() => settings.AutoFinish = i == 0));

            Section(content, "Timer");
            UIBuilder.Segmented(content, new[] { "Show", "Hide" }, settings.ShowTimer ? 0 : 1, i => Set(() => settings.ShowTimer = i == 0));

            Section(content, "Table");
            UIBuilder.Segmented(content, Theme.TableColorNames, settings.TableColor, i => Set(() => settings.TableColor = i), Theme.TableColors);

            Section(content, "Card back");
            UIBuilder.Segmented(content, Theme.CardBackNames, settings.CardBack, i => Set(() => settings.CardBack = i), Theme.CardBacks);

            Note(content, "Draw and scoring changes apply from your next game.");
        }

        void Set(Action change)
        {
            change();
            settings.Save();
            Changed?.Invoke();
        }

        static void Section(RectTransform parent, string text)
        {
            TextMeshProUGUI t = UIBuilder.Label(parent, text, 28, Theme.Text, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            UIBuilder.Layout(t, 52f);
        }

        static void Note(RectTransform parent, string text)
        {
            TextMeshProUGUI t = UIBuilder.Label(parent, text, 22, Theme.TextDim, TextAlignmentOptions.TopLeft);
            t.textWrappingMode = TextWrappingModes.Normal;
            UIBuilder.Layout(t, 64f);
        }
    }
}
