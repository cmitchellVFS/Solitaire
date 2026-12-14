using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Solitaire.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Solitaire.Tests
{
    /// <summary>
    /// Plays the real scene with a virtual mouse: every click and drag goes through the Input System and the UI
    /// event system, as a player's mouse or finger would.
    /// </summary>
    public class GameplayInputTests
    {
        Mouse mouse;
        InputSettings.EditorInputBehaviorInPlayMode savedBehavior;
        SolitaireApp app;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            savedBehavior = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            mouse = InputSystem.AddDevice<Mouse>("TestMouse");
            mouse.MakeCurrent();

            SceneManager.LoadScene("Solitaire");
            yield return null;
            yield return null;
            app = Object.FindAnyObjectByType<SolitaireApp>();
            Assert.NotNull(app, "the Solitaire scene has a SolitaireApp");
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return null;
            InputSystem.RemoveDevice(mouse);
            InputSystem.settings.editorInputBehaviorInPlayMode = savedBehavior;
        }

        // ---------------------------------------------------------------- helpers

        IEnumerator MoveTo(Vector2 screen, bool down)
        {
            var state = new MouseState { position = screen }.WithButton(MouseButton.Left, down);
            InputSystem.QueueStateEvent(mouse, state);
            yield return null;
        }

        IEnumerator Click(Vector2 screen)
        {
            yield return MoveTo(screen + new Vector2(3f, 3f), false);
            yield return MoveTo(screen, false);
            yield return MoveTo(screen, true);
            yield return null;
            yield return MoveTo(screen, false);
            yield return null;
        }

        IEnumerator Drag(Vector2 from, Vector2 to)
        {
            yield return MoveTo(from + new Vector2(2f, 2f), false);
            yield return MoveTo(from, false);
            yield return MoveTo(from, true);
            for (int i = 1; i <= 12; i++) yield return MoveTo(Vector2.Lerp(from, to, i / 12f), true);
            yield return MoveTo(to, false);
            yield return null;
        }

        static Vector2 ScreenPos(Component c) => ((RectTransform)c.transform).position; // overlay canvas: world = screen

        IEnumerator ClickButton(string label)
        {
            Button button = null;
            foreach (Button b in Object.FindObjectsByType<Button>())
            {
                TMP_Text t = b.GetComponentInChildren<TMP_Text>();
                if (t != null && t.text == label && b.isActiveAndEnabled) button = b;
            }
            Assert.NotNull(button, $"a visible \"{label}\" button");
            yield return Click(ScreenPos(button));
        }

        static CardView ViewOf(int card)
        {
            foreach (CardView v in Object.FindObjectsByType<CardView>())
                if (v.Id == Cards.IdOf(card) && v.Pile >= 0) return v;
            return null;
        }

        /// <summary>
        /// Waits until every card has stopped gliding. Timed in seconds, not frames: the Editor's frame rate is
        /// uncapped, so a frame count can run out before a glide (about 0.3 s) does.
        /// </summary>
        static IEnumerator Settle()
        {
            float deadline = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < deadline)
            {
                bool moving = false;
                foreach (CardView v in Object.FindObjectsByType<CardView>()) moving |= v.Flying;
                if (!moving) yield break;
                yield return null;
            }
            Assert.Fail("cards were still gliding after 3 seconds");
        }

        /// <summary>Finds a deal whose opening has a tableau top card that fits on another column's top card.</summary>
        static (int seed, int from, int to) FindOpeningMove()
        {
            for (int seed = 1; seed < 500; seed++)
            {
                KlondikeGame g = KlondikeGame.NewDeal(seed, DrawMode.One, ScoringMode.Standard, false);
                for (int a = 0; a < 7; a++)
                    for (int b = 0; b < 7; b++)
                        if (a != b && g.CanMove(Pile.Tableau(a), a, Pile.Tableau(b)))
                            return (seed, Pile.Tableau(a), Pile.Tableau(b));
            }
            Assert.Fail("no deal with an opening tableau move");
            return default;
        }

        // ---------------------------------------------------------------- tests

        [UnityTest]
        public IEnumerator StartScreen_NewGameButton_DealsAGame()
        {
            yield return ClickButton("New Game");
            Assert.NotNull(app.Game.Game, "a game was dealt");
            Assert.IsTrue(app.Game.isActiveAndEnabled, "the game screen is showing");
            Assert.AreEqual(0, app.Game.Game.Moves);
        }

        [UnityTest]
        public IEnumerator WinningDealButton_DealsAProvenSeed()
        {
            yield return ClickButton("Winning Deal");
            KlondikeGame g = app.Game.Game;
            Assert.IsTrue(g.WinnableDeal);
            Assert.IsTrue(WinnableDeals.IsWinnable(g.Seed, g.Draw, WinnableDeals.DefaultNodeLimit, out _), $"seed {g.Seed}");
        }

        [UnityTest]
        public IEnumerator DragAndDrop_MovesACard_AndUndoPutsItBack()
        {
            yield return ClickButton("New Game");
            (int seed, int from, int to) = FindOpeningMove();
            app.Game.Deal(seed, DrawMode.One, ScoringMode.Standard, false);
            yield return null;
            yield return Settle();

            KlondikeGame g = app.Game.Game;
            int card = g.GetPile(from)[g.GetPile(from).Count - 1];
            int target = g.GetPile(to)[g.GetPile(to).Count - 1];
            Vector2 start = ScreenPos(ViewOf(card));
            Vector2 drop = ScreenPos(ViewOf(target)) + new Vector2(0f, -((RectTransform)ViewOf(target).transform).rect.height * 0.25f);

            yield return Drag(start, drop);
            yield return Settle();
            Assert.AreEqual(1, g.Moves, "the drag made one move");
            Assert.AreEqual(Cards.IdOf(card), Cards.IdOf(g.GetPile(to)[g.GetPile(to).Count - 1]), "the card is on the target column");
            Assert.AreEqual(to, ViewOf(card).Pile);

            yield return ClickButton("Undo");
            yield return Settle();
            Assert.AreEqual(0, g.Moves);
            Assert.AreEqual(Cards.IdOf(card), Cards.IdOf(g.GetPile(from)[g.GetPile(from).Count - 1]), "undo put it back");
        }

        [UnityTest]
        public IEnumerator DragToAnIllegalPlace_LeavesTheGameUnchanged()
        {
            yield return ClickButton("New Game");
            app.Game.Deal(1, DrawMode.One, ScoringMode.Standard, false);
            yield return Settle();
            KlondikeGame g = app.Game.Game;
            int card = g.GetPile(Pile.Tableau(0))[0];
            Vector2 start = ScreenPos(ViewOf(card));
            yield return Drag(start, start + new Vector2(0f, -Screen.height * 0.35f));
            yield return Settle();
            Assert.AreEqual(0, g.Moves);
            Assert.AreEqual(Pile.Tableau(0), ViewOf(card).Pile);
            Assert.Less(Vector2.Distance(ScreenPos(ViewOf(card)), start), 1f, "the card glided back");
        }

        [UnityTest]
        public IEnumerator Tap_MovesACardToWhereItFits()
        {
            yield return ClickButton("New Game");
            (int seed, int from, int to) = FindOpeningMove();
            app.Game.Deal(seed, DrawMode.One, ScoringMode.Standard, false);
            yield return Settle();
            KlondikeGame g = app.Game.Game;
            int card = g.GetPile(from)[g.GetPile(from).Count - 1];

            yield return Click(ScreenPos(ViewOf(card)));
            yield return Settle();
            Assert.AreEqual(1, g.Moves, "the tap made one move");
            Assert.AreNotEqual(from, ViewOf(card).Pile, "the card left its column");
        }

        [UnityTest]
        public IEnumerator TappingTheStock_DrawsOneOrThree()
        {
            yield return ClickButton("New Game");
            app.Game.Deal(3, DrawMode.Three, ScoringMode.Standard, false);
            yield return Settle();
            KlondikeGame g = app.Game.Game;
            CardView top = ViewOf(g.GetPile(Pile.Stock)[g.GetPile(Pile.Stock).Count - 1]);
            yield return Click(ScreenPos(top));
            yield return Settle();
            Assert.AreEqual(3, g.GetPile(Pile.Waste).Count);
            Assert.AreEqual(21, g.GetPile(Pile.Stock).Count);
        }

        [UnityTest]
        public IEnumerator OptionsScreen_ChangesDrawMode()
        {
            app.Settings.Draw = DrawMode.One;
            yield return ClickButton("Options");
            yield return ClickButton("Draw 3");
            Assert.AreEqual(DrawMode.Three, app.Settings.Draw);
            yield return ClickButton("Draw 1");
            Assert.AreEqual(DrawMode.One, app.Settings.Draw);
            yield return ClickButton("Back");
            yield return ClickButton("New Game");
            Assert.AreEqual(DrawMode.One, app.Game.Game.Draw);
        }

        [Test]
        public void Settings_OnFirstLaunch_DefaultToDrawThree()
        {
            const string key = "solitaire.draw";
            bool had = PlayerPrefs.HasKey(key);
            int saved = PlayerPrefs.GetInt(key);
            try
            {
                PlayerPrefs.DeleteKey(key);
                Assert.AreEqual(DrawMode.Three, GameSettings.Load().Draw);
                Assert.AreEqual(DrawMode.Three, new GameSettings().Draw);
            }
            finally
            {
                if (had) PlayerPrefs.SetInt(key, saved);
            }
        }

        [UnityTest]
        public IEnumerator IdleFrameRate_SlowsWhenStill_AndWakesOnPress()
        {
            bool saved = IdleFrameRate.Enabled;
            IdleFrameRate.Enabled = true; // on by default only on phones
            try
            {
                yield return ClickButton("New Game");
                yield return Settle();
                Assert.IsFalse(IdleFrameRate.Idle, "full rate right after the click");

                yield return new WaitForSecondsRealtime(IdleFrameRate.LingerSeconds + 0.3f);
                Assert.IsTrue(IdleFrameRate.Idle, "rendering slows once nothing moves");

                Vector2 corner = new Vector2(5f, 5f);
                yield return MoveTo(corner, true);
                yield return null;
                Assert.IsFalse(IdleFrameRate.Idle, "a press brings full rate back at once");
                yield return MoveTo(corner, false);
            }
            finally
            {
                IdleFrameRate.Enabled = saved;
                UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = 1;
            }
        }
    }
}
