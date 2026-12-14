using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Solitaire.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Solitaire
{
    /// <summary>The table with its score bar, its buttons (Menu, New, Restart, Undo, Finish) and the win panel.</summary>
    public sealed class GameScreen : MonoBehaviour
    {
        public event Action MenuRequested;

        public KlondikeGame Game { get; private set; }
        public TableView Table { get; private set; }

        /// <summary>
        /// How far the bars' backgrounds reach past the safe area, in canvas units: under the status bar, the
        /// navigation bar and a landscape notch, so the screen edges match the bars instead of showing bare table.
        /// </summary>
        const float Bleed = 400f;

        GameSettings settings;
        TMP_Text scoreText, movesText, timeText, modeText;
        Button undoButton, finishButton;
        GameObject winPanel;
        RectTransform winCard;
        TMP_Text winStats;
        Celebration celebration;
        bool autoFinishing, saveDirty, wonShown;
        float saveTimer;

        static string SavePath => Path.Combine(Application.persistentDataPath, "klondike-save.txt");

        public static GameScreen Create(RectTransform parent, GameSettings settings)
        {
            RectTransform rt = UIBuilder.Rect("Game Screen", parent).Stretch();
            var screen = rt.gameObject.AddComponent<GameScreen>();
            screen.Build(settings);
            return screen;
        }

        void Build(GameSettings gameSettings)
        {
            settings = gameSettings;
            const float topHeight = 92f, bottomHeight = 112f;

            // Score bar. Its background runs on up under the status bar.
            RectTransform topRt = UIBuilder.Rect("Score Bar", transform);
            topRt.anchorMin = new Vector2(0f, 1f);
            topRt.anchorMax = Vector2.one;
            topRt.pivot = new Vector2(0.5f, 1f);
            topRt.sizeDelta = new Vector2(0f, topHeight);
            topRt.anchoredPosition = Vector2.zero;
            UIBuilder.Image(topRt, "Background", null, Theme.Bar).rectTransform.Stretch(-Bleed, -Bleed, -Bleed, 0f);

            RectTransform stats = UIBuilder.Rect("Stats", topRt).Anchor(0f, 0.38f, 1f, 1f);
            UIBuilder.Row(stats, 8f, new RectOffset(16, 16, 4, 0));
            scoreText = StatLabel(stats);
            movesText = StatLabel(stats);
            timeText = StatLabel(stats);
            modeText = UIBuilder.Label(topRt, "", 22, Theme.TextDim);
            modeText.rectTransform.Anchor(0f, 0f, 1f, 0.42f);

            // Tool bar. Its background runs on down under the navigation bar.
            RectTransform bottom = UIBuilder.Rect("Button Bar", transform);
            bottom.anchorMin = Vector2.zero;
            bottom.anchorMax = new Vector2(1f, 0f);
            bottom.pivot = new Vector2(0.5f, 0f);
            bottom.sizeDelta = new Vector2(0f, bottomHeight);
            bottom.anchoredPosition = Vector2.zero;
            UIBuilder.Image(bottom, "Background", null, Theme.Bar).rectTransform.Stretch(-Bleed, 0f, -Bleed, -Bleed);
            RectTransform buttons = UIBuilder.Rect("Buttons", bottom).Stretch();
            HorizontalLayoutGroup row = UIBuilder.Row(buttons, 12f, new RectOffset(16, 16, 12, 12));
            row.childForceExpandHeight = false;
            row.childAlignment = TextAnchor.MiddleCenter;

            BarButton(buttons, "Menu", CardArt.MenuIcon, () => MenuRequested?.Invoke(), Theme.ButtonQuiet, Theme.Text);
            BarButton(buttons, "New", CardArt.NewIcon, () => NewGame(Game != null && Game.WinnableDeal), Theme.ButtonQuiet, Theme.Text);
            BarButton(buttons, "Restart", CardArt.Recycle, Restart, Theme.ButtonQuiet, Theme.Text);
            // Undo is the button a player reaches for most: solid, and a little wider than the rest.
            undoButton = BarButton(buttons, "Undo", CardArt.UndoIcon, Undo, Theme.Button, Theme.ButtonText, 1.5f);
            finishButton = BarButton(buttons, "Finish", CardArt.FinishIcon, () => StartAutoFinish(), Theme.Accent, Theme.ButtonText, 1.5f);

            // Table between the bars.
            RectTransform tableArea = UIBuilder.Rect("Table Area", transform).Stretch(0f, topHeight, 0f, bottomHeight);
            Table = TableView.Create(tableArea, settings);
            Table.Changed += OnTableChanged;

            BuildWinPanel();
            celebration = Celebration.Create(transform);
        }

        static TMP_Text StatLabel(RectTransform parent)
        {
            TextMeshProUGUI t = UIBuilder.Label(parent, "", 30, Theme.Text, TextAlignmentOptions.Center, FontStyles.Bold);
            UIBuilder.Layout(t, -1f, -1f, 1f);
            return t;
        }

        static Button BarButton(RectTransform parent, string label, Sprite icon, UnityEngine.Events.UnityAction onClick,
            Color background, Color foreground, float flexible = 1f)
        {
            Button b = UIBuilder.IconButton(parent, label, icon, onClick, background, foreground, 88f);
            UIBuilder.Layout(b, 88f, 110f, flexible);
            return b;
        }

        void BuildWinPanel()
        {
            Image dim = UIBuilder.Image(transform, "Win Panel", null, new Color(0f, 0f, 0f, 0.45f));
            dim.rectTransform.Stretch(-Bleed, -Bleed, -Bleed, -Bleed);
            dim.raycastTarget = true;
            winPanel = dim.gameObject;

            // The panel sits in the middle of the safe area, not of the bled dim.
            RectTransform safe = UIBuilder.Rect("Safe", dim.transform).Stretch(Bleed, Bleed, Bleed, Bleed);
            Image card = UIBuilder.Image(safe, "Panel", CardArt.Rounded, Theme.CardFace, 1.2f);
            RectTransform rt = card.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(560f, 0f);
            winCard = rt;
            UIBuilder.Column(rt, 18f, new RectOffset(40, 40, 36, 40), TextAnchor.MiddleCenter);
            var fitter = rt.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            Image crown = UIBuilder.Image(rt, "Crown", CardArt.Crown(13), Theme.Accent);
            crown.preserveAspect = true;
            UIBuilder.Layout(crown, 72f);
            TextMeshProUGUI title = UIBuilder.Label(rt, "You won!", 60, Theme.ButtonText, TextAlignmentOptions.Center, FontStyles.Bold);
            UIBuilder.Layout(title, 76f);
            winStats = UIBuilder.Label(rt, "", 30, Theme.ButtonText);
            winStats.lineSpacing = 20f;
            UIBuilder.Layout(winStats, 110f);
            UIBuilder.Button(rt, "New Game", () => NewGame(Game != null && Game.WinnableDeal), Theme.TableColors[0], Theme.Text, 30);
            UIBuilder.Button(rt, "Menu", () => MenuRequested?.Invoke(), new Color(0.85f, 0.84f, 0.8f), Theme.ButtonText, 30);
            winPanel.SetActive(false);
        }

        // ---------------------------------------------------------------- games

        public bool HasGameInProgress => Game != null && !Game.IsWon;

        /// <summary>Deals a new game with the current options. A winning deal comes from the solver-proven lists.</summary>
        public void NewGame(bool winnable)
        {
            int seed = winnable ? PickWinnableSeed(settings.Draw) : UnityEngine.Random.Range(1, int.MaxValue);
            if (seed <= 0) winnable = false;
            if (seed <= 0) seed = UnityEngine.Random.Range(1, int.MaxValue);
            StartGame(KlondikeGame.NewDeal(seed, settings.Draw, settings.Scoring, winnable));
        }

        /// <summary>Deals a specific seed; used by tests and tools.</summary>
        public void Deal(int seed, DrawMode draw, ScoringMode scoring, bool winnable) =>
            StartGame(KlondikeGame.NewDeal(seed, draw, scoring, winnable));

        public void Restart()
        {
            if (Game == null) return;
            StartGame(KlondikeGame.NewDeal(Game.Seed, Game.Draw, Game.Scoring, Game.WinnableDeal));
        }

        public bool LoadSavedGame()
        {
            try
            {
                if (!File.Exists(SavePath)) return false;
                KlondikeGame saved = KlondikeGame.Deserialize(File.ReadAllText(SavePath));
                if (saved == null || saved.IsWon) return false;
                StartGame(saved);
                return true;
            }
            catch (IOException) { return false; }
        }

        public static bool HasSavedGame => File.Exists(SavePath);

        void StartGame(KlondikeGame game)
        {
            StopAllCoroutines();
            autoFinishing = false;
            wonShown = false;
            Table.InputLocked = false;
            Game = game;
            Table.SetGame(game);
            winPanel.SetActive(false);
            celebration.Stop();
            saveDirty = true;
            RefreshHud();
        }

        static readonly Dictionary<DrawMode, List<int>> winnableSeeds = new Dictionary<DrawMode, List<int>>();

        static int PickWinnableSeed(DrawMode draw)
        {
            if (!winnableSeeds.TryGetValue(draw, out List<int> seeds))
            {
                var asset = Resources.Load<TextAsset>("WinnableDeals/draw" + (int)draw);
                seeds = WinnableDeals.ParseSeedList(asset != null ? asset.text : null);
                winnableSeeds[draw] = seeds;
            }
            if (seeds.Count == 0)
            {
                Debug.LogWarning($"No winnable Draw {(int)draw} deals found in Resources/WinnableDeals; dealing at random.");
                return -1;
            }
            return seeds[UnityEngine.Random.Range(0, seeds.Count)];
        }

        public void Undo()
        {
            if (Game == null || autoFinishing || !Game.CanUndo) return;
            Game.Undo();
            if (!Game.IsWon)
            {
                winPanel.SetActive(false);
                celebration.Stop();
            }
            wonShown = Game.IsWon;
            Table.Sync(true);
            saveDirty = true;
            RefreshHud();
        }

        void OnTableChanged()
        {
            saveDirty = true;
            RefreshHud();
            if (Game.IsWon) OnWon();
            else if (Game.CanAutoComplete && settings.AutoFinish) StartAutoFinish();
        }

        void StartAutoFinish()
        {
            if (autoFinishing || Game == null || !Game.CanAutoComplete) return;
            StartCoroutine(AutoFinish());
        }

        IEnumerator AutoFinish()
        {
            autoFinishing = true;
            Table.InputLocked = true;
            RefreshHud();
            var wait = new WaitForSecondsRealtime(0.07f);
            while (Game.AutoCompleteStep())
            {
                IdleFrameRate.KeepAwake();
                Table.Sync(true);
                RefreshHud();
                yield return wait;
            }
            Table.InputLocked = false;
            autoFinishing = false;
            saveDirty = true;
            RefreshHud();
            if (Game.IsWon) OnWon();
        }

        void OnWon()
        {
            if (wonShown) return;
            wonShown = true;
            StartCoroutine(ShowWinPanel());
        }

        IEnumerator ShowWinPanel()
        {
            yield return new WaitForSecondsRealtime(0.4f);
            if (Game == null || !Game.IsWon) yield break;
            DeleteSave();
            celebration.Play();
            yield return new WaitForSecondsRealtime(1.1f);
            if (Game == null || !Game.IsWon) yield break;

            winStats.text = $"{ScoreLine()}\nMoves: {Game.Moves}    Time: {FormatTime(Game.ElapsedSeconds)}";
            winPanel.SetActive(true);
            winPanel.transform.SetAsLastSibling();
            celebration.transform.SetAsLastSibling();

            // Pop the panel in: a quick overshoot from slightly small.
            const float popSeconds = 0.32f;
            for (float t = 0f; t < popSeconds; t += Time.unscaledDeltaTime)
            {
                IdleFrameRate.KeepAwake();
                float x = t / popSeconds - 1f;
                float s = 1f + 2.4f * x * x * x + 1.4f * x * x; // ease-out-back, 0 -> 1
                winCard.localScale = Vector3.one * Mathf.LerpUnclamped(0.8f, 1f, s);
                yield return null;
            }
            winCard.localScale = Vector3.one;
        }

        // ---------------------------------------------------------------- HUD, time and saving

        string ScoreLine() => Game.Scoring == ScoringMode.Vegas
            ? (Game.Score < 0 ? $"-${-Game.Score}" : $"${Game.Score}")
            : $"Score: {Game.Score}";

        static string FormatTime(double seconds)
        {
            int s = (int)seconds;
            return s >= 3600 ? $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}" : $"{s / 60}:{s % 60:00}";
        }

        void RefreshHud()
        {
            if (Game == null) return;
            scoreText.text = Game.Scoring == ScoringMode.Vegas ? "Vegas " + ScoreLine() : ScoreLine();
            movesText.text = $"Moves: {Game.Moves}";
            timeText.gameObject.SetActive(settings.ShowTimer);
            timeText.text = FormatTime(Game.ElapsedSeconds);
            string passes = Game.Scoring == ScoringMode.Vegas
                ? $" · pass {Mathf.Min(Game.Recycles + 1, Game.MaxRecycles + 1)} of {Game.MaxRecycles + 1}"
                : "";
            modeText.text = $"Draw {(int)Game.Draw} · {(Game.Scoring == ScoringMode.Vegas ? "Vegas" : "Standard")}{passes} · " +
                            $"{(Game.WinnableDeal ? "Winning deal" : "Deal")} #{Game.Seed}";
            bool canUndo = Game.CanUndo && !autoFinishing;
            if (undoButton.interactable != canUndo)
            {
                undoButton.interactable = canUndo;
                // A turned-off button fades to a ghost of the bar, so its dark icon goes light to stay readable.
                undoButton.SetForeground(canUndo ? Theme.ButtonText : new Color(1f, 1f, 1f, 0.45f));
            }
            finishButton.gameObject.SetActive(Game.CanAutoComplete && !autoFinishing);
        }

        /// <summary>Called when options change while a game is open.</summary>
        public void ApplySettings()
        {
            Table.ApplyTheme();
            RefreshHud();
        }

        void Update()
        {
            if (Game == null) return;
            if (!Game.IsWon && Game.Moves > 0 && Application.isFocused)
            {
                double before = Game.ElapsedSeconds;
                Game.ElapsedSeconds += Time.unscaledDeltaTime;
                if ((int)before != (int)Game.ElapsedSeconds && settings.ShowTimer) timeText.text = FormatTime(Game.ElapsedSeconds);
            }

            saveTimer -= Time.unscaledDeltaTime;
            if (saveDirty && saveTimer <= 0f) Save();
        }

        /// <summary>Writes the game in progress (with its undo history) so it can be continued after a restart.</summary>
        public void Save()
        {
            saveDirty = false;
            saveTimer = 2f;
            if (Game == null) return;
            if (Game.IsWon || (Game.Moves == 0 && !Game.CanUndo))
            {
                // Nothing worth continuing: a finished game, or a fresh deal that replaces the old save.
                DeleteSave();
                return;
            }
            try
            {
                File.WriteAllText(SavePath, Game.Serialize());
            }
            catch (IOException e)
            {
                Debug.LogWarning("Could not save the game: " + e.Message);
            }
        }

        static void DeleteSave()
        {
            try
            {
                if (File.Exists(SavePath)) File.Delete(SavePath);
            }
            catch (IOException) { }
        }
    }
}
