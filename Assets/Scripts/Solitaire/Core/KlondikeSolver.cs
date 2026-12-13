using System;
using System.Collections.Generic;

namespace Solitaire.Core
{
    /// <summary>One step of a solution, in the game's own pile indexes.</summary>
    public struct SolverMove
    {
        /// <summary>A tap on the stock: draw, or turn the waste over when the stock is empty.</summary>
        public bool IsStockTap;
        public int From;
        public int Index;
        /// <summary>A tableau pile, or -1 for "the foundation this card fits".</summary>
        public int To;

        public static SolverMove StockTap => new SolverMove { IsStockTap = true, To = -1 };

        public override string ToString() =>
            IsStockTap ? "stock" : $"{From}[{Index}] -> {(To < 0 ? "foundation" : To.ToString())}";
    }

    /// <summary>
    /// Depth-first search over Klondike positions with every card known, used to prove a deal can be won.
    /// It prunes moves that rarely matter (shuffling runs between columns, taking cards off foundations), so a
    /// deal it gives up on may still be winnable: it only ever answers "winnable" with a solution in hand.
    /// </summary>
    public sealed class KlondikeSolver
    {
        const int MaxColumn = 20;

        /// <summary>
        /// Longest line the search follows. Real solutions are 100-250 moves; the cap keeps the recursion well inside
        /// a thread's stack whatever the position.
        /// </summary>
        public const int MaxDepth = 400;

        /// <summary>
        /// Most turns of the waste the search tries. With unlimited passes (standard scoring) every turn makes a new
        /// position, so without a cap the search could draw and recycle forever.
        /// </summary>
        public const int MaxRecyclesSearched = 4;

        sealed class State
        {
            public readonly byte[] Tab = new byte[7 * MaxColumn];
            public readonly int[] Len = new int[7];
            public readonly int[] Down = new int[7];
            public readonly int[] Found = new int[4];
            public readonly byte[] Stock = new byte[24];
            public readonly byte[] Waste = new byte[24];
            public int StockLen, WasteLen, Recycles;

            public State Clone()
            {
                var c = new State();
                Buffer.BlockCopy(Tab, 0, c.Tab, 0, Tab.Length);
                Array.Copy(Len, c.Len, 7);
                Array.Copy(Down, c.Down, 7);
                Array.Copy(Found, c.Found, 4);
                Buffer.BlockCopy(Stock, 0, c.Stock, 0, 24);
                Buffer.BlockCopy(Waste, 0, c.Waste, 0, 24);
                c.StockLen = StockLen;
                c.WasteLen = WasteLen;
                c.Recycles = Recycles;
                return c;
            }

            public int Top(int col) => Tab[col * MaxColumn + Len[col] - 1];
            public int At(int col, int i) => Tab[col * MaxColumn + i];
        }

        readonly int draw;
        readonly int maxRecycles;
        readonly int nodeLimit;
        readonly HashSet<ulong> seen = new HashSet<ulong>();
        readonly List<SolverMove> path = new List<SolverMove>();
        readonly ulong[] columnHashes = new ulong[7];

        public int Nodes { get; private set; }
        public bool HitNodeLimit { get; private set; }

        KlondikeSolver(int draw, int maxRecycles, int nodeLimit)
        {
            this.draw = draw;
            this.maxRecycles = maxRecycles;
            this.nodeLimit = nodeLimit;
        }

        /// <summary>
        /// Searches for a win from the game's current position, with at most <paramref name="maxRecycles"/> turns of
        /// the waste. Returns the moves, or null when none was found within <paramref name="nodeLimit"/> positions.
        /// </summary>
        public static List<SolverMove> Solve(KlondikeGame game, int maxRecycles, int nodeLimit, out int nodes)
        {
            int recyclesLeft = maxRecycles == int.MaxValue ? MaxRecyclesSearched : Math.Max(0, maxRecycles - game.Recycles);
            var solver = new KlondikeSolver((int)game.Draw, Math.Min(recyclesLeft, MaxRecyclesSearched), nodeLimit);
            State start = solver.FromGame(game);
            bool won = solver.Search(start);
            nodes = solver.Nodes;
            return won ? new List<SolverMove>(solver.path) : null;
        }

        State FromGame(KlondikeGame game)
        {
            var s = new State();
            for (int c = 0; c < 7; c++)
            {
                IReadOnlyList<int> p = game.GetPile(Pile.Tableau(c));
                if (p.Count > MaxColumn) throw new InvalidOperationException("Column too long for the solver.");
                for (int i = 0; i < p.Count; i++)
                {
                    s.Tab[c * MaxColumn + i] = (byte)Cards.IdOf(p[i]);
                    if (!Cards.IsFaceUp(p[i])) s.Down[c] = i + 1;
                }
                s.Len[c] = p.Count;
            }
            for (int f = 0; f < 4; f++)
            {
                IReadOnlyList<int> p = game.GetPile(Pile.Foundation(f));
                if (p.Count > 0) s.Found[(int)Cards.SuitOf(p[0])] = p.Count;
            }
            IReadOnlyList<int> stock = game.GetPile(Pile.Stock);
            for (int i = 0; i < stock.Count; i++) s.Stock[i] = (byte)Cards.IdOf(stock[i]);
            s.StockLen = stock.Count;
            IReadOnlyList<int> waste = game.GetPile(Pile.Waste);
            for (int i = 0; i < waste.Count; i++) s.Waste[i] = (byte)Cards.IdOf(waste[i]);
            s.WasteLen = waste.Count;
            return s;
        }

        // ---------------------------------------------------------------- search

        bool Search(State s)
        {
            if (++Nodes > nodeLimit)
            {
                HitNodeLimit = true;
                return false;
            }
            int mark = path.Count;
            ApplySafeMoves(s);
            if (s.Found[0] == 13 && s.Found[1] == 13 && s.Found[2] == 13 && s.Found[3] == 13) return true;
            if (path.Count >= MaxDepth || !seen.Add(Hash(s)))
            {
                path.RemoveRange(mark, path.Count - mark);
                return false;
            }

            List<SolverMove> moves = Generate(s);
            foreach (SolverMove m in moves)
            {
                State child = s.Clone();
                Apply(child, m);
                path.Add(m);
                if (Search(child)) return true;
                path.RemoveAt(path.Count - 1);
                if (HitNodeLimit) break;
            }
            path.RemoveRange(mark, path.Count - mark);
            return false;
        }

        static int Rank(int id) => id % 13 + 1;
        static int SuitIndex(int id) => id / 13;
        static bool Red(int id) { int s = id / 13; return s == 1 || s == 2; }
        static bool Fits(int card, int target) => Rank(card) == Rank(target) - 1 && Red(card) != Red(target);
        static bool CanFound(State s, int card) => s.Found[SuitIndex(card)] == Rank(card) - 1;

        /// <summary>A card is safe to play up when no card that could still need it as a base is left out.</summary>
        static bool IsSafe(State s, int card)
        {
            int r = Rank(card);
            if (r <= 2) return true;
            int minOpposite = Red(card) ? Math.Min(s.Found[0], s.Found[3]) : Math.Min(s.Found[1], s.Found[2]);
            return minOpposite >= r - 1;
        }

        void ApplySafeMoves(State s)
        {
            bool changed = true;
            while (changed)
            {
                changed = false;
                if (s.WasteLen > 0)
                {
                    int card = s.Waste[s.WasteLen - 1];
                    if (CanFound(s, card) && IsSafe(s, card))
                    {
                        path.Add(new SolverMove { From = Pile.Waste, Index = s.WasteLen - 1, To = -1 });
                        s.WasteLen--;
                        s.Found[SuitIndex(card)]++;
                        changed = true;
                    }
                }
                for (int c = 0; c < 7; c++)
                {
                    if (s.Len[c] == 0) continue;
                    int card = s.Top(c);
                    if (!CanFound(s, card) || !IsSafe(s, card)) continue;
                    path.Add(new SolverMove { From = Pile.Tableau(c), Index = s.Len[c] - 1, To = -1 });
                    s.Len[c]--;
                    Reveal(s, c);
                    s.Found[SuitIndex(card)]++;
                    changed = true;
                }
            }
        }

        static void Reveal(State s, int col)
        {
            if (s.Len[col] > 0 && s.Len[col] == s.Down[col]) s.Down[col]--;
        }

        List<SolverMove> Generate(State s)
        {
            var foundation = new List<SolverMove>(4);
            var reveal = new List<SolverMove>(8);
            var partial = new List<SolverMove>(4);
            var fromWaste = new List<SolverMove>(4);
            var emptying = new List<SolverMove>(4);

            if (s.WasteLen > 0 && CanFound(s, s.Waste[s.WasteLen - 1]))
                foundation.Add(new SolverMove { From = Pile.Waste, Index = s.WasteLen - 1, To = -1 });
            for (int c = 0; c < 7; c++)
                if (s.Len[c] > 0 && CanFound(s, s.Top(c)))
                    foundation.Add(new SolverMove { From = Pile.Tableau(c), Index = s.Len[c] - 1, To = -1 });

            int firstEmpty = -1;
            for (int c = 0; c < 7; c++)
                if (s.Len[c] == 0) { firstEmpty = c; break; }

            bool kingWaiting = false;
            for (int i = 0; i < s.StockLen && !kingWaiting; i++) kingWaiting = Rank(s.Stock[i]) == 13;
            for (int i = 0; i < s.WasteLen && !kingWaiting; i++) kingWaiting = Rank(s.Waste[i]) == 13;
            for (int c = 0; c < 7 && !kingWaiting; c++)
                for (int i = 1; i < s.Len[c] && !kingWaiting; i++) kingWaiting = Rank(s.At(c, i)) == 13;

            for (int src = 0; src < 7; src++)
            {
                if (s.Len[src] == 0) continue;
                int first = s.Down[src];
                for (int i = first; i < s.Len[src]; i++)
                {
                    int card = s.At(src, i);
                    List<SolverMove> bucket;
                    if (i == first && s.Down[src] > 0) bucket = reveal;
                    else if (i == first) bucket = (Rank(card) == 13 || !kingWaiting) ? null : emptying;
                    else bucket = CanFound(s, s.At(src, i - 1)) ? partial : null;
                    if (bucket == null) continue;

                    for (int dst = 0; dst < 7; dst++)
                    {
                        if (dst == src) continue;
                        bool ok = s.Len[dst] == 0
                            ? dst == firstEmpty && Rank(card) == 13
                            : Fits(card, s.Top(dst));
                        if (ok) bucket.Add(new SolverMove { From = Pile.Tableau(src), Index = i, To = Pile.Tableau(dst) });
                    }
                }
            }

            if (s.WasteLen > 0)
            {
                int card = s.Waste[s.WasteLen - 1];
                for (int dst = 0; dst < 7; dst++)
                {
                    bool ok = s.Len[dst] == 0 ? dst == firstEmpty && Rank(card) == 13 : Fits(card, s.Top(dst));
                    if (ok) fromWaste.Add(new SolverMove { From = Pile.Waste, Index = s.WasteLen - 1, To = Pile.Tableau(dst) });
                }
            }

            // Reveal the deepest column first: face-down cards are what blocks a win.
            reveal.Sort((a, b) => s.Down[b.From - Pile.Tableau0].CompareTo(s.Down[a.From - Pile.Tableau0]));

            var all = new List<SolverMove>(foundation.Count + reveal.Count + partial.Count + fromWaste.Count + emptying.Count + 1);
            all.AddRange(foundation);
            all.AddRange(reveal);
            all.AddRange(partial);
            all.AddRange(fromWaste);
            all.AddRange(emptying);
            if (s.StockLen > 0 || (s.WasteLen > 0 && s.Recycles < maxRecycles)) all.Add(SolverMove.StockTap);
            return all;
        }

        void Apply(State s, SolverMove m)
        {
            if (m.IsStockTap)
            {
                if (s.StockLen > 0)
                {
                    int n = Math.Min(draw, s.StockLen);
                    for (int i = 0; i < n; i++) s.Waste[s.WasteLen++] = s.Stock[--s.StockLen];
                }
                else
                {
                    for (int i = s.WasteLen - 1; i >= 0; i--) s.Stock[s.StockLen++] = s.Waste[i];
                    s.WasteLen = 0;
                    s.Recycles++;
                }
                return;
            }

            if (m.From == Pile.Waste)
            {
                int card = s.Waste[--s.WasteLen];
                Place(s, card, m.To);
                return;
            }

            int src = m.From - Pile.Tableau0;
            if (m.To < 0)
            {
                int card = s.Top(src);
                s.Found[SuitIndex(card)]++;
                s.Len[src]--;
            }
            else
            {
                int dst = m.To - Pile.Tableau0;
                for (int i = m.Index; i < s.Len[src]; i++)
                    s.Tab[dst * MaxColumn + s.Len[dst]++] = s.Tab[src * MaxColumn + i];
                s.Len[src] = m.Index;
            }
            Reveal(s, src);
        }

        static void Place(State s, int card, int to)
        {
            if (to < 0) s.Found[SuitIndex(card)]++;
            else
            {
                int dst = to - Pile.Tableau0;
                s.Tab[dst * MaxColumn + s.Len[dst]++] = (byte)card;
            }
        }

        ulong Hash(State s)
        {
            // Columns are interchangeable for winnability, so hash them in sorted order.
            for (int c = 0; c < 7; c++)
            {
                ulong h = 14695981039346656037UL;
                h = Mix(h, (ulong)s.Down[c]);
                for (int i = 0; i < s.Len[c]; i++) h = Mix(h, (ulong)s.At(c, i) + 1);
                columnHashes[c] = h;
            }
            Array.Sort(columnHashes);
            ulong hash = 1469598103934665603UL;
            for (int c = 0; c < 7; c++) hash = Mix(hash, columnHashes[c]);
            for (int f = 0; f < 4; f++) hash = Mix(hash, (ulong)s.Found[f]);
            hash = Mix(hash, 1000 + (ulong)s.StockLen);
            for (int i = 0; i < s.StockLen; i++) hash = Mix(hash, s.Stock[i]);
            hash = Mix(hash, 2000 + (ulong)s.WasteLen);
            for (int i = 0; i < s.WasteLen; i++) hash = Mix(hash, s.Waste[i]);
            return Mix(hash, 3000 + (ulong)s.Recycles);
        }

        static ulong Mix(ulong h, ulong v)
        {
            h ^= v + 0x9E3779B97F4A7C15UL + (h << 6) + (h >> 2);
            return h * 1099511628211UL;
        }
    }

    public static class WinnableDeals
    {
        /// <summary>Default search budget per deal.</summary>
        public const int DefaultNodeLimit = 150000;

        /// <summary>
        /// Whether the deal can be won with Vegas pass limits (one pass in Draw 1, three in Draw 3), which also makes it
        /// winnable under standard scoring. The solution is replayed through <see cref="KlondikeGame"/> before it counts.
        /// </summary>
        public static bool IsWinnable(int seed, DrawMode draw, int nodeLimit, out List<SolverMove> solution)
        {
            KlondikeGame game = KlondikeGame.NewDeal(seed, draw, ScoringMode.Vegas, true);
            solution = KlondikeSolver.Solve(game, game.MaxRecycles, nodeLimit, out _);
            if (solution == null) return false;
            return Replay(KlondikeGame.NewDeal(seed, draw, ScoringMode.Vegas, true), solution);
        }

        /// <summary>Plays the moves on the game and says whether it ends won.</summary>
        public static bool Replay(KlondikeGame game, List<SolverMove> moves)
        {
            foreach (SolverMove m in moves)
            {
                if (m.IsStockTap)
                {
                    if (!game.TapStock()) return false;
                    continue;
                }
                IReadOnlyList<int> from = game.GetPile(m.From);
                if (m.Index < 0 || m.Index >= from.Count) return false;
                int to = m.To >= 0 ? m.To : game.FindFoundationFor(from[m.Index]);
                if (to < 0 || !game.TryMove(m.From, m.Index, to)) return false;
            }
            return game.IsWon;
        }

        /// <summary>Parses a list of seeds, one per line; lines starting with # are comments.</summary>
        public static List<int> ParseSeedList(string text)
        {
            var seeds = new List<int>();
            if (string.IsNullOrEmpty(text)) return seeds;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                if (int.TryParse(line, out int seed)) seeds.Add(seed);
            }
            return seeds;
        }
    }
}
