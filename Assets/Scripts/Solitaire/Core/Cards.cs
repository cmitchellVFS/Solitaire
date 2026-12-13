namespace Solitaire.Core
{
    public enum Suit { Clubs = 0, Diamonds = 1, Hearts = 2, Spades = 3 }

    public enum DrawMode { One = 1, Three = 3 }

    public enum ScoringMode { Standard = 0, Vegas = 1 }

    /// <summary>
    /// A card is an int: bits 0-5 hold its id (suit * 13 + rank - 1, so 0-51) and bit 6 says it is face up.
    /// </summary>
    public static class Cards
    {
        public const int FaceUpFlag = 64;
        public const int DeckSize = 52;

        public static int Id(Suit suit, int rank) => (int)suit * 13 + rank - 1;
        public static int IdOf(int card) => card & 63;
        public static Suit SuitOf(int card) => (Suit)((card & 63) / 13);
        public static int RankOf(int card) => (card & 63) % 13 + 1;
        public static bool IsRed(int card)
        {
            Suit s = SuitOf(card);
            return s == Suit.Diamonds || s == Suit.Hearts;
        }

        public static bool IsFaceUp(int card) => (card & FaceUpFlag) != 0;
        public static int FaceUp(int card) => card | FaceUpFlag;
        public static int FaceDown(int card) => card & 63;

        public static string RankName(int rank)
        {
            switch (rank)
            {
                case 1: return "A";
                case 11: return "J";
                case 12: return "Q";
                case 13: return "K";
                default: return rank.ToString();
            }
        }

        public static string Name(int card) => RankName(RankOf(card)) + "CDHS"[(int)SuitOf(card)];
    }

    /// <summary>Pile indexes: stock, waste, four foundations, seven tableau columns.</summary>
    public static class Pile
    {
        public const int Stock = 0;
        public const int Waste = 1;
        public const int Foundation0 = 2;
        public const int Tableau0 = 6;
        public const int Count = 13;

        public static int Foundation(int i) => Foundation0 + i;
        public static int Tableau(int i) => Tableau0 + i;
        public static bool IsFoundation(int pile) => pile >= Foundation0 && pile < Tableau0;
        public static bool IsTableau(int pile) => pile >= Tableau0 && pile < Count;
    }

    /// <summary>SplitMix64: a small deterministic generator, so a seed deals the same cards on every platform.</summary>
    public struct DealRng
    {
        ulong state;

        public DealRng(ulong seed) { state = seed; }

        public ulong Next()
        {
            ulong z = state += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        public int Range(int n) => (int)(Next() % (ulong)n);

        public static int[] ShuffledDeck(int seed)
        {
            var deck = new int[Cards.DeckSize];
            for (int i = 0; i < deck.Length; i++) deck[i] = i;
            var rng = new DealRng((ulong)(uint)seed);
            for (int i = deck.Length - 1; i > 0; i--)
            {
                int j = rng.Range(i + 1);
                int t = deck[i];
                deck[i] = deck[j];
                deck[j] = t;
            }
            return deck;
        }
    }
}
