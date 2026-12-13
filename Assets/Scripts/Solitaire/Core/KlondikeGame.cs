using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Solitaire.Core
{
    /// <summary>
    /// Klondike rules, scoring and unlimited undo. Pure C#: the Unity side only reads piles and calls moves.
    /// </summary>
    /// <remarks>
    /// Standard scoring: waste to tableau +5, waste or tableau to foundation +10, turning a tableau card +5,
    /// foundation to tableau -15, recycling the waste -100 (Draw 1) or -20 from the third recycle on (Draw 3).
    /// The score never drops below 0.
    /// Vegas scoring: the game starts at -52, each card to a foundation is +5 and each card taken off one is -5.
    /// Vegas limits the passes through the stock: one in Draw 1, three in Draw 3.
    /// </remarks>
    public sealed class KlondikeGame
    {
        public const int VegasAnte = 52;
        const int SaveVersion = 1;

        readonly List<int>[] piles = new List<int>[Pile.Count];
        readonly List<Snapshot> history = new List<Snapshot>();

        public int Seed { get; private set; }
        public DrawMode Draw { get; private set; }
        public ScoringMode Scoring { get; private set; }
        public bool WinnableDeal { get; private set; }
        public int Score { get; private set; }
        public int Moves { get; private set; }
        public int Recycles { get; private set; }

        /// <summary>How many waste cards from the last draw are still fanned out (Draw 3 shows up to three).</summary>
        public int WasteFan { get; private set; }

        /// <summary>Play time, kept by the caller and saved with the game. Undo does not change it.</summary>
        public double ElapsedSeconds { get; set; }

        KlondikeGame()
        {
            for (int i = 0; i < piles.Length; i++) piles[i] = new List<int>(24);
        }

        public static KlondikeGame NewDeal(int seed, DrawMode draw, ScoringMode scoring, bool winnableDeal)
        {
            var game = new KlondikeGame
            {
                Seed = seed,
                Draw = draw,
                Scoring = scoring,
                WinnableDeal = winnableDeal,
            };
            int[] deck = DealRng.ShuffledDeck(seed);
            int k = 0;
            for (int row = 0; row < 7; row++)
                for (int col = row; col < 7; col++)
                    game.piles[Pile.Tableau(col)].Add(col == row ? Cards.FaceUp(deck[k++]) : deck[k++]);
            while (k < deck.Length) game.piles[Pile.Stock].Add(deck[k++]);
            game.Score = scoring == ScoringMode.Vegas ? -VegasAnte : 0;
            return game;
        }

        /// <summary>Builds a game from explicit piles (cards with face flags), for tests and tools.</summary>
        public static KlondikeGame FromPiles(int[][] layout, DrawMode draw, ScoringMode scoring)
        {
            if (layout == null || layout.Length != Pile.Count) throw new ArgumentException("Expected 13 piles.");
            var game = new KlondikeGame { Draw = draw, Scoring = scoring };
            for (int p = 0; p < Pile.Count; p++)
                if (layout[p] != null) game.piles[p].AddRange(layout[p]);
            game.Score = scoring == ScoringMode.Vegas ? -VegasAnte : 0;
            return game;
        }

        public IReadOnlyList<int> GetPile(int pile) => piles[pile];

        public int MaxRecycles => Scoring == ScoringMode.Vegas ? (Draw == DrawMode.One ? 0 : 2) : int.MaxValue;

        public bool CanUndo => history.Count > 0;
        public int UndoDepth => history.Count;

        public bool IsWon
        {
            get
            {
                for (int f = 0; f < 4; f++)
                    if (piles[Pile.Foundation(f)].Count != 13) return false;
                return true;
            }
        }

        /// <summary>Number of waste cards to show fanned out.</summary>
        public int VisibleWasteCount
        {
            get
            {
                int count = piles[Pile.Waste].Count;
                if (count == 0) return 0;
                if (Draw == DrawMode.One) return 1;
                return Math.Min(count, Math.Max(1, Math.Min(3, WasteFan)));
            }
        }

        // ---------------------------------------------------------------- stock

        public bool CanRecycle => piles[Pile.Stock].Count == 0 && piles[Pile.Waste].Count > 0 && Recycles < MaxRecycles;
        public bool CanTapStock => piles[Pile.Stock].Count > 0 || CanRecycle;

        /// <summary>Draws from the stock, or turns the waste back over when the stock is empty.</summary>
        public bool TapStock()
        {
            List<int> stock = piles[Pile.Stock], waste = piles[Pile.Waste];
            if (stock.Count > 0)
            {
                PushHistory();
                int n = Math.Min((int)Draw, stock.Count);
                for (int i = 0; i < n; i++)
                {
                    int card = stock[stock.Count - 1];
                    stock.RemoveAt(stock.Count - 1);
                    waste.Add(Cards.FaceUp(card));
                }
                WasteFan = n;
                Moves++;
                return true;
            }
            if (!CanRecycle) return false;

            PushHistory();
            for (int i = waste.Count - 1; i >= 0; i--) stock.Add(Cards.FaceDown(waste[i]));
            waste.Clear();
            Recycles++;
            WasteFan = 0;
            if (Scoring == ScoringMode.Standard)
            {
                if (Draw == DrawMode.One) AddScore(-100);
                else if (Recycles >= 3) AddScore(-20);
            }
            Moves++;
            return true;
        }

        // ---------------------------------------------------------------- moves

        public static bool FitsOnTableau(int card, int target) =>
            Cards.IsFaceUp(target) && Cards.RankOf(card) == Cards.RankOf(target) - 1 && Cards.IsRed(card) != Cards.IsRed(target);

        public bool CanPlaceOnFoundation(int card, int foundationPile)
        {
            List<int> f = piles[foundationPile];
            if (f.Count == 0) return Cards.RankOf(card) == 1;
            int top = f[f.Count - 1];
            return Cards.SuitOf(top) == Cards.SuitOf(card) && Cards.RankOf(card) == Cards.RankOf(top) + 1;
        }

        /// <summary>The foundation a card can go to, or -1. A foundation already holding its suit comes first.</summary>
        public int FindFoundationFor(int card)
        {
            for (int f = 0; f < 4; f++)
                if (piles[Pile.Foundation(f)].Count > 0 && CanPlaceOnFoundation(card, Pile.Foundation(f))) return Pile.Foundation(f);
            if (Cards.RankOf(card) != 1) return -1;
            for (int f = 0; f < 4; f++)
                if (piles[Pile.Foundation(f)].Count == 0) return Pile.Foundation(f);
            return -1;
        }

        /// <summary>Whether the card at <paramref name="index"/> (and any cards on top of it) can be picked up.</summary>
        public bool CanPickUp(int pile, int index)
        {
            if (pile == Pile.Stock) return false;
            List<int> p = piles[pile];
            if (index < 0 || index >= p.Count || !Cards.IsFaceUp(p[index])) return false;
            if (!Pile.IsTableau(pile)) return index == p.Count - 1;
            for (int i = index; i < p.Count - 1; i++)
                if (!FitsOnTableau(p[i + 1], p[i])) return false;
            return true;
        }

        public bool CanMove(int from, int index, int to)
        {
            if (from == to || to == Pile.Stock || to == Pile.Waste) return false;
            if (Pile.IsFoundation(from) && Pile.IsFoundation(to)) return false;
            if (!CanPickUp(from, index)) return false;
            int card = piles[from][index];
            int count = piles[from].Count - index;
            if (Pile.IsFoundation(to)) return count == 1 && CanPlaceOnFoundation(card, to);
            List<int> dest = piles[to];
            if (dest.Count == 0) return Cards.RankOf(card) == 13;
            return FitsOnTableau(card, dest[dest.Count - 1]);
        }

        public bool TryMove(int from, int index, int to)
        {
            if (!CanMove(from, index, to)) return false;
            PushHistory();

            List<int> src = piles[from];
            int count = src.Count - index;
            piles[to].AddRange(src.GetRange(index, count));
            src.RemoveRange(index, count);

            if (from == Pile.Waste) WasteFan = Math.Max(0, WasteFan - 1);
            ScoreMove(from, to);

            if (Pile.IsTableau(from) && src.Count > 0 && !Cards.IsFaceUp(src[src.Count - 1]))
            {
                src[src.Count - 1] = Cards.FaceUp(src[src.Count - 1]);
                if (Scoring == ScoringMode.Standard) AddScore(5);
            }
            Moves++;
            return true;
        }

        void ScoreMove(int from, int to)
        {
            bool toFoundation = Pile.IsFoundation(to);
            bool fromFoundation = Pile.IsFoundation(from);
            if (Scoring == ScoringMode.Vegas)
            {
                if (toFoundation) AddScore(5);
                else if (fromFoundation) AddScore(-5);
                return;
            }
            if (toFoundation) AddScore(10);
            else if (fromFoundation) AddScore(-15);
            else if (from == Pile.Waste) AddScore(5);
        }

        void AddScore(int delta)
        {
            Score += delta;
            if (Scoring == ScoringMode.Standard && Score < 0) Score = 0;
        }

        /// <summary>
        /// The move a tap makes: the top card to a foundation if it fits, otherwise the run to a tableau column
        /// (a non-empty column first, then an empty one for a King).
        /// </summary>
        public bool TryAutoMove(int pile, int index)
        {
            if (!CanPickUp(pile, index)) return false;
            List<int> p = piles[pile];
            int card = p[index];
            if (index == p.Count - 1 && !Pile.IsFoundation(pile))
            {
                int f = FindFoundationFor(card);
                if (f >= 0) return TryMove(pile, index, f);
            }
            for (int c = 0; c < 7; c++)
            {
                int t = Pile.Tableau(c);
                if (t != pile && piles[t].Count > 0 && CanMove(pile, index, t)) return TryMove(pile, index, t);
            }
            bool alreadyAtBase = Pile.IsTableau(pile) && index == 0;
            if (!alreadyAtBase)
                for (int c = 0; c < 7; c++)
                {
                    int t = Pile.Tableau(c);
                    if (piles[t].Count == 0 && CanMove(pile, index, t)) return TryMove(pile, index, t);
                }
            return false;
        }

        /// <summary>True once every card is out of the stock and waste and face up: the rest plays itself.</summary>
        public bool CanAutoComplete
        {
            get
            {
                if (IsWon || piles[Pile.Stock].Count > 0 || piles[Pile.Waste].Count > 0) return false;
                for (int c = 0; c < 7; c++)
                    foreach (int card in piles[Pile.Tableau(c)])
                        if (!Cards.IsFaceUp(card)) return false;
                return true;
            }
        }

        /// <summary>Moves the lowest tableau card that fits to its foundation.</summary>
        public bool AutoCompleteStep()
        {
            int best = -1, bestRank = 99;
            for (int c = 0; c < 7; c++)
            {
                List<int> p = piles[Pile.Tableau(c)];
                if (p.Count == 0) continue;
                int card = p[p.Count - 1];
                if (Cards.RankOf(card) < bestRank && FindFoundationFor(card) >= 0)
                {
                    best = Pile.Tableau(c);
                    bestRank = Cards.RankOf(card);
                }
            }
            if (best < 0) return false;
            List<int> src = piles[best];
            return TryMove(best, src.Count - 1, FindFoundationFor(src[src.Count - 1]));
        }

        // ---------------------------------------------------------------- undo

        sealed class Snapshot
        {
            public int[][] Piles;
            public int Score, Moves, Recycles, WasteFan;
        }

        void PushHistory() => history.Add(Capture());

        Snapshot Capture()
        {
            var s = new Snapshot { Piles = new int[Pile.Count][], Score = Score, Moves = Moves, Recycles = Recycles, WasteFan = WasteFan };
            for (int p = 0; p < Pile.Count; p++) s.Piles[p] = piles[p].ToArray();
            return s;
        }

        void Restore(Snapshot s)
        {
            for (int p = 0; p < Pile.Count; p++)
            {
                piles[p].Clear();
                piles[p].AddRange(s.Piles[p]);
            }
            Score = s.Score;
            Moves = s.Moves;
            Recycles = s.Recycles;
            WasteFan = s.WasteFan;
        }

        /// <summary>Takes back the last move. There is no limit: every move back to the deal can be undone.</summary>
        public bool Undo()
        {
            if (history.Count == 0) return false;
            Restore(history[history.Count - 1]);
            history.RemoveAt(history.Count - 1);
            return true;
        }

        // ---------------------------------------------------------------- save and load

        /// <summary>Text form of the game, its undo history included.</summary>
        public string Serialize()
        {
            var sb = new StringBuilder();
            var inv = CultureInfo.InvariantCulture;
            sb.Append("KLONDIKE ").Append(SaveVersion).Append('\n');
            sb.Append(Seed).Append(' ').Append((int)Draw).Append(' ').Append((int)Scoring).Append(' ')
              .Append(WinnableDeal ? 1 : 0).Append(' ').Append(ElapsedSeconds.ToString("R", inv)).Append('\n');
            AppendSnapshot(sb, Capture());
            foreach (Snapshot s in history) AppendSnapshot(sb, s);
            return sb.ToString();
        }

        static void AppendSnapshot(StringBuilder sb, Snapshot s)
        {
            sb.Append(s.Score).Append(' ').Append(s.Moves).Append(' ').Append(s.Recycles).Append(' ').Append(s.WasteFan);
            foreach (int[] pile in s.Piles)
            {
                sb.Append(" /");
                foreach (int card in pile) sb.Append(' ').Append(card);
            }
            sb.Append('\n');
        }

        /// <summary>Reads a saved game, or returns null when the text is not a valid save.</summary>
        public static KlondikeGame Deserialize(string text)
        {
            try
            {
                string[] lines = text.Replace("\r", "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                if (lines.Length < 3 || lines[0] != "KLONDIKE " + SaveVersion) return null;
                string[] meta = lines[1].Split(' ');
                var game = new KlondikeGame
                {
                    Seed = int.Parse(meta[0], CultureInfo.InvariantCulture),
                    Draw = (DrawMode)int.Parse(meta[1], CultureInfo.InvariantCulture),
                    Scoring = (ScoringMode)int.Parse(meta[2], CultureInfo.InvariantCulture),
                    WinnableDeal = meta[3] == "1",
                    ElapsedSeconds = double.Parse(meta[4], CultureInfo.InvariantCulture),
                };
                if (game.Draw != DrawMode.One && game.Draw != DrawMode.Three) return null;

                Snapshot current = ParseSnapshot(lines[2]);
                if (current == null) return null;
                for (int i = 3; i < lines.Length; i++)
                {
                    Snapshot s = ParseSnapshot(lines[i]);
                    if (s == null) return null;
                    game.history.Add(s);
                }
                game.Restore(current);
                return game;
            }
            catch (FormatException) { return null; }
            catch (IndexOutOfRangeException) { return null; }
            catch (OverflowException) { return null; }
        }

        static Snapshot ParseSnapshot(string line)
        {
            string[] parts = line.Split('/');
            if (parts.Length != Pile.Count + 1) return null;
            string[] head = parts[0].Trim().Split(' ');
            var s = new Snapshot
            {
                Score = int.Parse(head[0], CultureInfo.InvariantCulture),
                Moves = int.Parse(head[1], CultureInfo.InvariantCulture),
                Recycles = int.Parse(head[2], CultureInfo.InvariantCulture),
                WasteFan = int.Parse(head[3], CultureInfo.InvariantCulture),
                Piles = new int[Pile.Count][],
            };
            var seen = new bool[Cards.DeckSize];
            int total = 0;
            for (int p = 0; p < Pile.Count; p++)
            {
                string body = parts[p + 1].Trim();
                string[] tokens = body.Length == 0 ? new string[0] : body.Split(' ');
                s.Piles[p] = new int[tokens.Length];
                for (int i = 0; i < tokens.Length; i++)
                {
                    int card = int.Parse(tokens[i], CultureInfo.InvariantCulture);
                    int id = Cards.IdOf(card);
                    if (card < 0 || card > 127 || id >= Cards.DeckSize || seen[id]) return null;
                    seen[id] = true;
                    s.Piles[p][i] = card;
                    total++;
                }
            }
            return total == Cards.DeckSize ? s : null;
        }
    }
}
