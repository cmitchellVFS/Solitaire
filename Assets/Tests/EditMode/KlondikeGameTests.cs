using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Solitaire.Core;

namespace Solitaire.Tests
{
    public class KlondikeGameTests
    {
        static int Up(Suit s, int rank) => Cards.FaceUp(Cards.Id(s, rank));
        static int Down(Suit s, int rank) => Cards.Id(s, rank);

        /// <summary>A layout where the given piles hold the given cards and every other card sits in the stock.</summary>
        static KlondikeGame Layout(Dictionary<int, int[]> piles, DrawMode draw = DrawMode.One, ScoringMode scoring = ScoringMode.Standard)
        {
            var layout = new int[Pile.Count][];
            var used = new HashSet<int>();
            foreach (KeyValuePair<int, int[]> kv in piles)
            {
                layout[kv.Key] = kv.Value;
                foreach (int c in kv.Value) used.Add(Cards.IdOf(c));
            }
            if (!piles.ContainsKey(Pile.Stock))
                layout[Pile.Stock] = Enumerable.Range(0, 52).Where(id => !used.Contains(id)).ToArray();
            return KlondikeGame.FromPiles(layout, draw, scoring);
        }

        [Test]
        public void Deal_HasKlondikeShape()
        {
            KlondikeGame g = KlondikeGame.NewDeal(42, DrawMode.One, ScoringMode.Standard, false);
            for (int c = 0; c < 7; c++)
            {
                IReadOnlyList<int> col = g.GetPile(Pile.Tableau(c));
                Assert.AreEqual(c + 1, col.Count);
                for (int i = 0; i < col.Count; i++) Assert.AreEqual(i == col.Count - 1, Cards.IsFaceUp(col[i]));
            }
            Assert.AreEqual(24, g.GetPile(Pile.Stock).Count);
            var all = new HashSet<int>();
            for (int p = 0; p < Pile.Count; p++)
                foreach (int card in g.GetPile(p)) all.Add(Cards.IdOf(card));
            Assert.AreEqual(52, all.Count);
        }

        [Test]
        public void Deal_SameSeedSameCards_DifferentSeedDifferentCards()
        {
            string a = KlondikeGame.NewDeal(7, DrawMode.One, ScoringMode.Standard, false).Serialize();
            string b = KlondikeGame.NewDeal(7, DrawMode.One, ScoringMode.Standard, false).Serialize();
            string c = KlondikeGame.NewDeal(8, DrawMode.One, ScoringMode.Standard, false).Serialize();
            Assert.AreEqual(a, b);
            Assert.AreNotEqual(a, c);
        }

        [Test]
        public void Tableau_NeedsAlternatingColorsOneRankLower()
        {
            KlondikeGame g = Layout(new Dictionary<int, int[]>
            {
                { Pile.Tableau(0), new[] { Up(Suit.Spades, 8) } },
                { Pile.Tableau(1), new[] { Up(Suit.Hearts, 7) } },
                { Pile.Tableau(2), new[] { Up(Suit.Clubs, 7) } },
                { Pile.Tableau(3), new[] { Up(Suit.Diamonds, 6) } },
            });
            Assert.IsTrue(g.CanMove(Pile.Tableau(1), 0, Pile.Tableau(0)), "red 7 on black 8");
            Assert.IsFalse(g.CanMove(Pile.Tableau(2), 0, Pile.Tableau(0)), "black 7 on black 8");
            Assert.IsFalse(g.CanMove(Pile.Tableau(3), 0, Pile.Tableau(0)), "6 on 8");
        }

        [Test]
        public void EmptyColumn_TakesOnlyKings()
        {
            KlondikeGame g = Layout(new Dictionary<int, int[]>
            {
                { Pile.Tableau(0), new int[0] },
                { Pile.Tableau(1), new[] { Up(Suit.Hearts, 13) } },
                { Pile.Tableau(2), new[] { Down(Suit.Clubs, 2), Up(Suit.Clubs, 12) } },
                { Pile.Tableau(3), new[] { Down(Suit.Clubs, 3), Up(Suit.Spades, 13) } },
            });
            Assert.IsFalse(g.CanMove(Pile.Tableau(2), 1, Pile.Tableau(0)));
            Assert.IsTrue(g.CanMove(Pile.Tableau(3), 1, Pile.Tableau(0)));
        }

        [Test]
        public void Foundation_BuildsUpBySuitFromAce()
        {
            KlondikeGame g = Layout(new Dictionary<int, int[]>
            {
                { Pile.Tableau(0), new[] { Up(Suit.Hearts, 2) } },
                { Pile.Tableau(1), new[] { Up(Suit.Hearts, 1) } },
                { Pile.Tableau(2), new[] { Up(Suit.Diamonds, 2) } },
            });
            Assert.IsFalse(g.CanMove(Pile.Tableau(0), 0, Pile.Foundation(0)), "2 before the ace");
            Assert.IsTrue(g.TryMove(Pile.Tableau(1), 0, Pile.Foundation(0)));
            Assert.IsFalse(g.CanMove(Pile.Tableau(2), 0, Pile.Foundation(0)), "wrong suit");
            Assert.IsTrue(g.TryMove(Pile.Tableau(0), 0, Pile.Foundation(0)));
        }

        [Test]
        public void MovingARun_MovesEveryCardAboveAndTurnsTheNextCard()
        {
            KlondikeGame g = Layout(new Dictionary<int, int[]>
            {
                { Pile.Tableau(0), new[] { Up(Suit.Clubs, 9) } },
                { Pile.Tableau(1), new[] { Down(Suit.Spades, 2), Up(Suit.Hearts, 8), Up(Suit.Spades, 7), Up(Suit.Diamonds, 6) } },
            });
            Assert.IsTrue(g.TryMove(Pile.Tableau(1), 1, Pile.Tableau(0)));
            Assert.AreEqual(4, g.GetPile(Pile.Tableau(0)).Count);
            Assert.AreEqual(1, g.GetPile(Pile.Tableau(1)).Count);
            Assert.IsTrue(Cards.IsFaceUp(g.GetPile(Pile.Tableau(1))[0]), "exposed card turns face up");
            Assert.AreEqual(5, g.Score, "a tableau-to-tableau move scores nothing; turning the card scores 5");
        }

        [Test]
        public void StandardScoring_MatchesTheTable()
        {
            KlondikeGame g = Layout(new Dictionary<int, int[]>
            {
                { Pile.Stock, new int[0] },
                { Pile.Waste, new[] { Up(Suit.Hearts, 7), Up(Suit.Spades, 1) } },
                { Pile.Tableau(0), new[] { Up(Suit.Clubs, 8) } },
                { Pile.Tableau(1), new[] { Down(Suit.Diamonds, 5), Up(Suit.Spades, 2) } },
            });
            Assert.IsTrue(g.TryMove(Pile.Waste, 1, Pile.Foundation(0)));
            Assert.AreEqual(10, g.Score, "waste to foundation +10");
            Assert.IsTrue(g.TryMove(Pile.Waste, 0, Pile.Tableau(0)));
            Assert.AreEqual(15, g.Score, "waste to tableau +5");
            Assert.IsTrue(g.TryMove(Pile.Tableau(1), 1, Pile.Foundation(0)));
            Assert.AreEqual(30, g.Score, "tableau to foundation +10, turning a card +5");
            Assert.IsFalse(g.CanMove(Pile.Foundation(0), 1, Pile.Tableau(1)), "the 2 of spades does not fit on the 5 of diamonds");
        }

        [Test]
        public void VegasScoring_AnteAndFiveDollarsPerCard()
        {
            KlondikeGame g = Layout(new Dictionary<int, int[]>
            {
                { Pile.Tableau(0), new[] { Up(Suit.Hearts, 1) } },
                { Pile.Tableau(1), new[] { Up(Suit.Clubs, 2) } },
            }, DrawMode.One, ScoringMode.Vegas);
            Assert.AreEqual(-52, g.Score);
            Assert.IsTrue(g.TryMove(Pile.Tableau(0), 0, Pile.Foundation(0)));
            Assert.AreEqual(-47, g.Score);
            Assert.IsTrue(g.TryMove(Pile.Foundation(0), 0, Pile.Tableau(1)));
            Assert.AreEqual(-52, g.Score, "taking a card off a foundation costs $5");
        }

        [Test]
        public void DrawThree_DrawsThreeAndFansThem()
        {
            KlondikeGame g = KlondikeGame.NewDeal(3, DrawMode.Three, ScoringMode.Standard, false);
            Assert.IsTrue(g.TapStock());
            Assert.AreEqual(21, g.GetPile(Pile.Stock).Count);
            Assert.AreEqual(3, g.GetPile(Pile.Waste).Count);
            Assert.AreEqual(3, g.VisibleWasteCount);
            Assert.IsTrue(g.GetPile(Pile.Waste).All(Cards.IsFaceUp));
        }

        [Test]
        public void Recycle_TurnsWasteBackInDrawOrder()
        {
            KlondikeGame g = KlondikeGame.NewDeal(5, DrawMode.One, ScoringMode.Standard, false);
            int firstStockCard = g.GetPile(Pile.Stock)[23];
            for (int i = 0; i < 24; i++) Assert.IsTrue(g.TapStock());
            Assert.AreEqual(0, g.GetPile(Pile.Stock).Count);
            Assert.IsTrue(g.TapStock(), "recycle");
            Assert.AreEqual(24, g.GetPile(Pile.Stock).Count);
            Assert.AreEqual(Cards.IdOf(firstStockCard), Cards.IdOf(g.GetPile(Pile.Stock)[23]), "first card drawn comes up first again");
            Assert.AreEqual(1, g.Recycles);
        }

        [Test]
        public void Vegas_LimitsPassesThroughTheStock()
        {
            KlondikeGame one = KlondikeGame.NewDeal(5, DrawMode.One, ScoringMode.Vegas, false);
            for (int i = 0; i < 24; i++) one.TapStock();
            Assert.IsFalse(one.CanRecycle, "Draw 1 Vegas: a single pass");
            Assert.IsFalse(one.TapStock());

            KlondikeGame three = KlondikeGame.NewDeal(5, DrawMode.Three, ScoringMode.Vegas, false);
            for (int pass = 0; pass < 3; pass++)
            {
                for (int i = 0; i < 8; i++) Assert.IsTrue(three.TapStock());
                Assert.AreEqual(pass < 2, three.CanRecycle, $"after pass {pass + 1}");
                if (pass < 2) Assert.IsTrue(three.TapStock());
            }
        }

        [Test]
        public void Undo_IsUnlimitedAndRestoresEverything()
        {
            KlondikeGame g = KlondikeGame.NewDeal(11, DrawMode.Three, ScoringMode.Standard, false);
            string start = g.Serialize();
            var states = new List<string> { start };
            for (int i = 0; i < 200; i++)
            {
                bool moved = false;
                for (int p = 0; p < Pile.Count && !moved; p++)
                {
                    IReadOnlyList<int> pile = g.GetPile(p);
                    for (int k = 0; k < pile.Count && !moved; k++) moved = g.TryAutoMove(p, k);
                }
                if (!moved && !g.TapStock()) break;
                states.Add(g.Serialize());
            }
            Assert.Greater(g.UndoDepth, 20);
            for (int i = states.Count - 1; i > 0; i--)
            {
                Assert.AreEqual(Body(states[i]), Body(g.Serialize()));
                Assert.IsTrue(g.Undo());
            }
            Assert.AreEqual(Body(start), Body(g.Serialize()));
            Assert.IsFalse(g.CanUndo);
        }

        /// <summary>The current position (third line) of a save, without the undo history.</summary>
        static string Body(string save) => save.Split('\n')[2];

        [Test]
        public void SaveAndLoad_RoundTripsWithHistory()
        {
            KlondikeGame g = KlondikeGame.NewDeal(99, DrawMode.Three, ScoringMode.Vegas, true);
            g.TapStock();
            g.TapStock();
            g.ElapsedSeconds = 12.5;
            KlondikeGame loaded = KlondikeGame.Deserialize(g.Serialize());
            Assert.NotNull(loaded);
            Assert.AreEqual(g.Serialize(), loaded.Serialize());
            Assert.AreEqual(2, loaded.UndoDepth);
            Assert.IsTrue(loaded.WinnableDeal);
            Assert.IsNull(KlondikeGame.Deserialize("garbage"));
        }

        [Test]
        public void AutoComplete_FinishesAFaceUpTable()
        {
            var cols = new List<int>[7];
            for (int c = 0; c < 7; c++) cols[c] = new List<int>();
            // Four descending alternating runs K..A, one per column.
            Suit[] a = { Suit.Spades, Suit.Hearts, Suit.Clubs, Suit.Diamonds };
            Suit[] b = { Suit.Hearts, Suit.Spades, Suit.Diamonds, Suit.Clubs };
            for (int c = 0; c < 4; c++)
                for (int r = 13; r >= 1; r--)
                    cols[c].Add(Up(r % 2 == 1 ? a[c] : b[c], r));
            var piles = new Dictionary<int, int[]> { { Pile.Stock, new int[0] } };
            for (int c = 0; c < 7; c++) piles[Pile.Tableau(c)] = cols[c].ToArray();
            KlondikeGame g = Layout(piles);

            Assert.IsTrue(g.CanAutoComplete);
            int steps = 0;
            while (g.AutoCompleteStep()) steps++;
            Assert.AreEqual(52, steps);
            Assert.IsTrue(g.IsWon);
        }
    }

    public class SolverTests
    {
        [Test]
        public void Solver_SolutionsReplayToAWin()
        {
            int solved = 0;
            for (int seed = 1; seed <= 30; seed++)
            {
                if (!WinnableDeals.IsWinnable(seed, DrawMode.Three, WinnableDeals.DefaultNodeLimit, out List<SolverMove> moves)) continue;
                solved++;
                KlondikeGame g = KlondikeGame.NewDeal(seed, DrawMode.Three, ScoringMode.Standard, true);
                Assert.IsTrue(WinnableDeals.Replay(g, moves), $"seed {seed} replays under standard scoring too");
            }
            Assert.Greater(solved, 5, "the solver should prove a fair share of Draw 3 deals");
        }

        [Test]
        public void Solver_WithUnlimitedPasses_StaysWithinItsDepth()
        {
            // Standard scoring allows endless turns of the waste. This once recursed until the stack overflowed.
            for (int seed = 1; seed <= 12; seed++)
                foreach (DrawMode draw in new[] { DrawMode.One, DrawMode.Three })
                {
                    KlondikeGame g = KlondikeGame.NewDeal(seed, draw, ScoringMode.Standard, false);
                    List<SolverMove> moves = KlondikeSolver.Solve(g, g.MaxRecycles, 60000, out _);
                    if (moves == null) continue;
                    Assert.LessOrEqual(moves.Count, KlondikeSolver.MaxDepth + 60);
                    Assert.IsTrue(WinnableDeals.Replay(KlondikeGame.NewDeal(seed, draw, ScoringMode.Standard, false), moves), $"seed {seed}");
                }
        }

        [TestCase(DrawMode.One)]
        [TestCase(DrawMode.Three)]
        public void ShippedWinnableDeals_AreWinnable(DrawMode draw)
        {
            string path = $"Assets/Resources/WinnableDeals/draw{(int)draw}.txt";
            Assert.IsTrue(File.Exists(path), path + " is missing: run Tools > Solitaire > Rebuild Winnable Deals");
            List<int> seeds = WinnableDeals.ParseSeedList(File.ReadAllText(path));
            Assert.GreaterOrEqual(seeds.Count, 100);
            Assert.AreEqual(seeds.Count, seeds.Distinct().Count(), "no duplicate seeds");

            // Re-prove an evenly spread sample (all of them takes minutes).
            for (int i = 0; i < seeds.Count; i += seeds.Count / 15)
                Assert.IsTrue(WinnableDeals.IsWinnable(seeds[i], draw, WinnableDeals.DefaultNodeLimit, out _), $"seed {seeds[i]}");
        }
    }
}
