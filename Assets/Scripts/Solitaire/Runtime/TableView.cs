using System;
using System.Collections.Generic;
using Solitaire.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Solitaire
{
    /// <summary>
    /// Lays out the piles for the current screen shape and keeps the 52 <see cref="CardView"/>s in step with the
    /// <see cref="KlondikeGame"/>. Handles taps (smart move), drags (drop on the pile under the card) and the stock.
    /// The cards report their input through <see cref="ICardInputHandler"/>, so they never refer back to this class.
    /// </summary>
    public sealed class TableView : MonoBehaviour, ICardInputHandler
    {
        /// <summary>Raised after every change the player made to the game here.</summary>
        public event Action Changed;

        public bool InputLocked { get; set; }
        public Vector2 CardSize => cardSize;

        KlondikeGame game;
        GameSettings settings;
        RectTransform area, slotLayer, cardLayer, overlayLayer;
        readonly CardView[] cards = new CardView[Cards.DeckSize];
        readonly Image[] slots = new Image[Pile.Count];
        readonly Image[] glows = new Image[Pile.Count];
        readonly Vector2[] slotPos = new Vector2[Pile.Count];
        readonly Dictionary<CardView, Vector2> targets = new Dictionary<CardView, Vector2>();
        Image recycleIcon;
        RectTransform stockBadge;
        TMP_Text stockCount;
        int glowBest = -2;

        Vector2 cardSize, lastAreaSize;
        float fanDown, fanUp, wasteFanX, bottomLimit;

        static readonly Color GlowLegal = new Color(Theme.Accent.r, Theme.Accent.g, Theme.Accent.b, 0.35f);
        static readonly Color GlowBest = new Color(Theme.Accent.r, Theme.Accent.g, Theme.Accent.b, 0.95f);

        readonly List<CardView> dragCards = new List<CardView>();
        readonly List<Vector2> dragOffsets = new List<Vector2>();
        Vector2 dragGrab;
        int dragPile, dragIndex;
        bool resortPending;

        public static TableView Create(RectTransform parent, GameSettings settings)
        {
            RectTransform rt = UIBuilder.Rect("Table", parent).Stretch();
            var view = rt.gameObject.AddComponent<TableView>();
            view.Build(settings);
            return view;
        }

        void Build(GameSettings gameSettings)
        {
            settings = gameSettings;
            area = (RectTransform)transform;
            slotLayer = TopLeftLayer("Slots");
            cardLayer = TopLeftLayer("Cards");
            overlayLayer = TopLeftLayer("Overlay");

            // The cards get a canvas of their own. A moving card makes Unity rebuild the draw data of its canvas,
            // and this keeps that rebuild to the 52 cards instead of the whole screen (score bar, buttons, slots).
            // A nested canvas takes its scale and draw order from the parent; it needs its own raycaster for taps.
            cardLayer.gameObject.AddComponent<Canvas>();
            cardLayer.gameObject.AddComponent<GraphicRaycaster>();

            // Halos for legal drop targets while a card is dragged. They sit under the cards, so they show as a glow
            // around the target's edges.
            for (int p = 0; p < Pile.Count; p++)
            {
                Image glow = UIBuilder.Image(slotLayer, "Glow " + p, CardArt.SoftGlow, GlowLegal);
                glow.rectTransform.anchorMin = glow.rectTransform.anchorMax = new Vector2(0f, 1f);
                glow.enabled = false;
                glows[p] = glow;
            }

            for (int p = 0; p < Pile.Count; p++)
            {
                Image slot = UIBuilder.Image(slotLayer, "Slot " + p, CardArt.RoundedOutline, Theme.Slot);
                slot.rectTransform.anchorMin = slot.rectTransform.anchorMax = new Vector2(0f, 1f);
                slots[p] = slot;
                if (Pile.IsFoundation(p)) FoundationMarks(slot.transform);
            }
            slots[Pile.Waste].enabled = false;

            Image stockSlot = slots[Pile.Stock];
            stockSlot.raycastTarget = true;
            var stockButton = stockSlot.gameObject.AddComponent<Button>();
            stockButton.transition = Selectable.Transition.None;
            stockButton.navigation = new Navigation { mode = Navigation.Mode.None };
            stockButton.onClick.AddListener(TapStock);
            recycleIcon = UIBuilder.Image(stockSlot.transform, "Recycle", CardArt.Recycle, Theme.Slot);
            recycleIcon.preserveAspect = true;
            recycleIcon.rectTransform.Anchor(0.2f, 0.3f, 0.8f, 0.7f);

            for (int id = 0; id < Cards.DeckSize; id++)
                cards[id] = CardView.Create(cardLayer, id, this, Theme.CardBacks[settings.CardBack]);

            // How many cards are left in the stock, on a pill at the foot of the pile.
            Image badge = UIBuilder.Image(overlayLayer, "Stock Count", CardArt.Rounded, new Color(0f, 0f, 0f, 0.55f));
            stockBadge = badge.rectTransform;
            stockBadge.anchorMin = stockBadge.anchorMax = new Vector2(0f, 1f);
            stockCount = UIBuilder.Label(stockBadge, "", 20, Theme.Text, TextAlignmentOptions.Center, FontStyles.Bold);
            stockCount.rectTransform.Stretch();
        }

        /// <summary>
        /// An empty foundation shows a faint A over the four suits: any ace starts any foundation, so no one suit.
        /// </summary>
        static void FoundationMarks(Transform slot)
        {
            TextMeshProUGUI a = UIBuilder.Label(slot, "A", 10, Theme.Slot, TextAlignmentOptions.Center, FontStyles.Bold);
            a.rectTransform.Anchor(0.1f, 0.38f, 0.9f, 0.82f);
            a.enableAutoSizing = true;
            a.fontSizeMin = 4f;
            a.fontSizeMax = 200f;
            Suit[] order = { Suit.Spades, Suit.Hearts, Suit.Clubs, Suit.Diamonds };
            for (int i = 0; i < 4; i++)
            {
                float x = 0.14f + i * 0.18f;
                Image pip = UIBuilder.Image(slot, "Suit", CardArt.SuitSprite(order[i]), Theme.Slot);
                pip.preserveAspect = true;
                pip.rectTransform.Anchor(x, 0.16f, x + 0.18f, 0.32f);
            }
        }

        RectTransform TopLeftLayer(string name)
        {
            RectTransform rt = UIBuilder.Rect(name, transform).Stretch();
            rt.pivot = new Vector2(0f, 1f);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        public void SetGame(KlondikeGame newGame)
        {
            CancelDrag();
            game = newGame;
            ApplyTheme();
            Layout();
            Sync(false);
        }

        public void ApplyTheme()
        {
            Color back = Theme.CardBacks[settings.CardBack];
            foreach (CardView c in cards) c.SetBackColor(back);
        }

        void Update()
        {
            Vector2 size = area.rect.size;
            if (game != null && size != lastAreaSize && size.x > 1f && size.y > 1f)
            {
                CancelDrag();
                Layout();
                Sync(false);
            }
        }

        void LateUpdate()
        {
            if (!resortPending) return;
            resortPending = false;
            SortSiblings();
        }

        /// <summary>A card stopped gliding: redraw the stacking order so it drops back into its pile.</summary>
        public void OnCardLanded(int cardId) => resortPending = true;

        // ---------------------------------------------------------------- layout

        void Layout()
        {
            Vector2 size = area.rect.size;
            lastAreaSize = size;
            float w = size.x, h = size.y;
            // Seven columns across with narrow gaps (and the same gap at each edge), and room below the top row for
            // about 2.5 card heights of fanned tableau. A tall phone is limited by its width, a landscape one by height.
            const float gapRatio = 0.055f;
            float cw = Mathf.Min(w / (7f + 8f * gapRatio), h / (1.4f * 3.6f), 200f);
            float ch = cw * 1.4f;
            float gap = cw * gapRatio;
            cardSize = new Vector2(cw, ch);
            bool tall = h > w * 1.2f;

            float x0 = (w - (7f * cw + 6f * gap)) / 2f + cw / 2f;
            float topY = -(gap * 2f + ch / 2f);
            float tableauY = topY - ch - gap * 3f;
            float X(int col) => x0 + col * (cw + gap);

            slotPos[Pile.Stock] = new Vector2(X(0), topY);
            slotPos[Pile.Waste] = new Vector2(X(1), topY);
            for (int f = 0; f < 4; f++) slotPos[Pile.Foundation(f)] = new Vector2(X(3 + f), topY);
            for (int c = 0; c < 7; c++) slotPos[Pile.Tableau(c)] = new Vector2(X(c), tableauY);

            // A face-up card shows its top strip, where the corner index is; a tall screen has room to show more.
            fanDown = ch * 0.11f;
            fanUp = ch * (tall ? 0.34f : 0.3f);
            wasteFanX = cw * 0.3f;
            bottomLimit = -h + gap;

            float corner = (CardArt.CornerRadius + 4) / Mathf.Max(1f, cw * 0.085f);
            for (int p = 0; p < Pile.Count; p++)
            {
                RectTransform rt = slots[p].rectTransform;
                rt.sizeDelta = cardSize;
                rt.anchoredPosition = slotPos[p];
                slots[p].pixelsPerUnitMultiplier = corner;
                RectTransform g = glows[p].rectTransform;
                g.sizeDelta = cardSize * new Vector2(1.3f, 1.24f);
                glows[p].pixelsPerUnitMultiplier = corner * 0.8f;
            }
            foreach (CardView c in cards) c.SetSize(cardSize);

            stockBadge.sizeDelta = new Vector2(cw * 0.5f, cw * 0.26f);
            stockBadge.anchoredPosition = slotPos[Pile.Stock] + new Vector2(0f, -ch / 2f + cw * 0.21f);
            stockCount.fontSize = cw * 0.19f;
        }

        /// <summary>Where each card of a tableau column goes, squeezing the fan when the column would run off the table.</summary>
        void TableauPositions(IReadOnlyList<int> pile, Vector2 origin, List<Vector2> result)
        {
            result.Clear();
            int down = 0;
            for (int i = 0; i < pile.Count - 1; i++)
                if (!Cards.IsFaceUp(pile[i])) down++;
            int up = Mathf.Max(0, pile.Count - 1 - down);
            float available = (origin.y - cardSize.y / 2f) - bottomLimit - cardSize.y;
            float downStep = fanDown, upStep = fanUp;
            if (down * downStep + up * upStep > available)
            {
                // Too long for the table: close up the face-down cards first, since nobody reads their backs, and
                // only then the face-up ones, which keep their corner index showing as long as they can.
                float minDown = cardSize.y * 0.04f;
                if (down > 0) downStep = Mathf.Clamp((available - up * upStep) / down, minDown, fanDown);
                if (up > 0 && down * downStep + up * upStep > available)
                    upStep = Mathf.Max(fanUp * 0.2f, (available - down * downStep) / up);
            }

            float y = origin.y;
            for (int i = 0; i < pile.Count; i++)
            {
                result.Add(new Vector2(origin.x, y));
                y -= Cards.IsFaceUp(pile[i]) ? upStep : downStep;
            }
        }

        readonly List<Vector2> scratch = new List<Vector2>(24);

        /// <summary>Moves every card to where the game says it is. Animated moves glide; the rest jump.</summary>
        public void Sync(bool animate)
        {
            if (game == null) return;
            targets.Clear();
            for (int p = 0; p < Pile.Count; p++)
            {
                IReadOnlyList<int> pile = game.GetPile(p);
                if (Pile.IsTableau(p)) TableauPositions(pile, slotPos[p], scratch);
                int visibleWaste = game.VisibleWasteCount;
                for (int i = 0; i < pile.Count; i++)
                {
                    int card = pile[i];
                    CardView view = cards[Cards.IdOf(card)];
                    Vector2 pos;
                    bool top = i == pile.Count - 1;
                    bool shadow;
                    if (Pile.IsTableau(p))
                    {
                        pos = scratch[i];
                        shadow = true;
                    }
                    else if (p == Pile.Waste)
                    {
                        int fanIndex = i - (pile.Count - visibleWaste);
                        pos = slotPos[p] + new Vector2(Mathf.Max(0, fanIndex) * wasteFanX, 0f);
                        shadow = fanIndex >= 0;
                    }
                    else
                    {
                        pos = slotPos[p];
                        shadow = top;
                    }

                    view.Pile = p;
                    view.Index = i;
                    view.SetShadow(shadow);
                    view.SetFaceUp(Cards.IsFaceUp(card), animate);
                    if (!view.Dragging) view.SetTarget(pos, animate);
                    targets[view] = pos;
                }
            }

            int stockLeft = game.GetPile(Pile.Stock).Count;
            stockBadge.gameObject.SetActive(stockLeft > 0);
            stockCount.text = stockLeft.ToString();
            recycleIcon.enabled = stockLeft == 0;
            recycleIcon.color = game.CanRecycle ? new Color(1f, 1f, 1f, 0.6f) : new Color(1f, 1f, 1f, 0.12f);
            SortSiblings();
        }

        readonly List<CardView> order = new List<CardView>(Cards.DeckSize);

        /// <summary>Draws cards pile by pile; cards still gliding draw on top so they never pass under a pile.</summary>
        void SortSiblings()
        {
            if (game == null) return;
            order.Clear();
            for (int pass = 0; pass < 2; pass++)
                for (int p = 0; p < Pile.Count; p++)
                {
                    IReadOnlyList<int> pile = game.GetPile(p);
                    for (int i = 0; i < pile.Count; i++)
                    {
                        CardView v = cards[Cards.IdOf(pile[i])];
                        bool late = v.Flying || v.Dragging;
                        if (late == (pass == 1)) order.Add(v);
                    }
                }
            for (int i = 0; i < order.Count; i++)
                if (order[i].transform.GetSiblingIndex() != i) order[i].transform.SetSiblingIndex(i);
        }

        // ---------------------------------------------------------------- taps

        public void OnCardTapped(int cardId)
        {
            CardView view = cards[cardId];
            if (InputLocked || game == null || game.IsWon || dragCards.Count > 0) return;
            if (view.Pile == Pile.Stock)
            {
                TapStock();
                return;
            }
            if (game.TryAutoMove(view.Pile, view.Index)) Commit();
            else view.Shake();
        }

        public void TapStock()
        {
            if (InputLocked || game == null || game.IsWon || dragCards.Count > 0) return;
            if (game.TapStock()) Commit();
        }

        void Commit()
        {
            Sync(true);
            Changed?.Invoke();
        }

        // ---------------------------------------------------------------- drag and drop

        Vector2 ToLocal(PointerEventData e)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(cardLayer, e.position, e.pressEventCamera, out Vector2 local);
            return local;
        }

        /// <summary>Picks up the card and every card on top of it, when the rules allow.</summary>
        public bool OnCardDragBegin(int cardId, PointerEventData e)
        {
            CardView view = cards[cardId];
            if (InputLocked || game == null || game.IsWon || dragCards.Count > 0) return false;
            if (view.Pile == Pile.Stock || !game.CanPickUp(view.Pile, view.Index)) return false;

            dragPile = view.Pile;
            dragIndex = view.Index;
            IReadOnlyList<int> pile = game.GetPile(dragPile);
            Vector2 firstPos = view.Rect.anchoredPosition;
            dragGrab = ToLocal(e) - firstPos;
            for (int i = dragIndex; i < pile.Count; i++)
            {
                CardView c = cards[Cards.IdOf(pile[i])];
                Vector2 offset = targets.TryGetValue(c, out Vector2 t) && targets.TryGetValue(view, out Vector2 t0) ? t - t0 : Vector2.zero;
                dragCards.Add(c);
                dragOffsets.Add(offset);
                c.Dragging = true;
                c.SetShadow(true);
                c.transform.SetAsLastSibling();
            }
            ShowGlows();
            return true;
        }

        public void OnCardDrag(int cardId, PointerEventData e)
        {
            if (dragCards.Count == 0) return;
            Vector2 basePos = ToLocal(e) - dragGrab;
            for (int i = 0; i < dragCards.Count; i++) dragCards[i].Rect.anchoredPosition = basePos + dragOffsets[i];
            HighlightGlow(FindDropTarget(dragCards[0].Rect.anchoredPosition, ToLocal(e)));
        }

        /// <summary>A soft halo under every pile the held cards may go to.</summary>
        void ShowGlows()
        {
            glowBest = -2;
            for (int p = 0; p < Pile.Count; p++)
            {
                bool legal = p >= Pile.Foundation0 && p != dragPile && game.CanMove(dragPile, dragIndex, p);
                glows[p].enabled = legal;
                if (!legal) continue;
                glows[p].rectTransform.anchoredPosition = DropCenter(p);
                glows[p].color = GlowLegal;
            }
        }

        /// <summary>Brightens the halo of the pile the cards would land on if let go now.</summary>
        void HighlightGlow(int best)
        {
            if (best == glowBest) return;
            glowBest = best;
            for (int p = 0; p < Pile.Count; p++)
                if (glows[p].enabled) glows[p].color = p == best ? GlowBest : GlowLegal;
        }

        void HideGlows()
        {
            foreach (Image g in glows) g.enabled = false;
            glowBest = -2;
        }

        /// <summary>Drops the held cards on the best legal pile, or sends them gliding back.</summary>
        public void OnCardDragEnd(int cardId, PointerEventData e)
        {
            if (dragCards.Count == 0) return;
            int to = FindDropTarget(dragCards[0].Rect.anchoredPosition, ToLocal(e));
            HideGlows();
            foreach (CardView c in dragCards) c.Dragging = false;
            dragCards.Clear();
            dragOffsets.Clear();

            if (to >= 0 && game.TryMove(dragPile, dragIndex, to)) Commit();
            else Sync(true);
        }

        void CancelDrag()
        {
            HideGlows();
            if (dragCards.Count == 0) return;
            foreach (CardView c in dragCards) c.Dragging = false;
            dragCards.Clear();
            dragOffsets.Clear();
        }

        /// <summary>
        /// The legal pile the dragged card overlaps most. When it overlaps none, a tableau column under the pointer
        /// counts, so a quick flick toward a column on a phone still lands.
        /// </summary>
        int FindDropTarget(Vector2 cardCenter, Vector2 pointer)
        {
            int best = -1;
            float bestArea = 0f;
            for (int p = Pile.Foundation0; p < Pile.Count; p++)
            {
                if (!game.CanMove(dragPile, dragIndex, p)) continue;
                Vector2 targetCenter = DropCenter(p);
                float ox = cardSize.x - Mathf.Abs(cardCenter.x - targetCenter.x);
                float oy = cardSize.y - Mathf.Abs(cardCenter.y - targetCenter.y);
                if (ox <= 0f || oy <= 0f) continue;
                float overlap = ox * oy;
                if (overlap > bestArea)
                {
                    bestArea = overlap;
                    best = p;
                }
            }
            if (best >= 0) return best;

            for (int c = 0; c < 7; c++)
            {
                int p = Pile.Tableau(c);
                if (Mathf.Abs(pointer.x - slotPos[p].x) <= cardSize.x * 0.56f && pointer.y <= slotPos[p].y + cardSize.y / 2f &&
                    game.CanMove(dragPile, dragIndex, p))
                    return p;
            }
            return -1;
        }

        Vector2 DropCenter(int pile)
        {
            IReadOnlyList<int> cardsInPile = game.GetPile(pile);
            if (cardsInPile.Count == 0) return slotPos[pile];
            CardView top = cards[Cards.IdOf(cardsInPile[cardsInPile.Count - 1])];
            return targets.TryGetValue(top, out Vector2 pos) ? pos : slotPos[pile];
        }
    }
}
