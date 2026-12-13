using System;
using System.Collections.Generic;
using Solitaire.Core;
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
        RectTransform area, slotLayer, cardLayer;
        readonly CardView[] cards = new CardView[Cards.DeckSize];
        readonly Image[] slots = new Image[Pile.Count];
        readonly Vector2[] slotPos = new Vector2[Pile.Count];
        readonly Dictionary<CardView, Vector2> targets = new Dictionary<CardView, Vector2>();
        Image recycleIcon;

        Vector2 cardSize, lastAreaSize;
        float fanDown, fanUp, wasteFanX, bottomLimit;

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

            // The cards get a canvas of their own. A moving card makes Unity rebuild the draw data of its canvas,
            // and this keeps that rebuild to the 52 cards instead of the whole screen (score bar, buttons, slots).
            // A nested canvas takes its scale and draw order from the parent; it needs its own raycaster for taps.
            cardLayer.gameObject.AddComponent<Canvas>();
            cardLayer.gameObject.AddComponent<GraphicRaycaster>();

            for (int p = 0; p < Pile.Count; p++)
            {
                Image slot = UIBuilder.Image(slotLayer, "Slot " + p, CardArt.RoundedOutline, Theme.Slot);
                slot.rectTransform.anchorMin = slot.rectTransform.anchorMax = new Vector2(0f, 1f);
                slots[p] = slot;
                if (Pile.IsFoundation(p))
                {
                    Text a = UIBuilder.FitLabel(slot.transform, "A", Theme.Slot, TextAnchor.MiddleCenter);
                    a.rectTransform.Anchor(0.2f, 0.3f, 0.8f, 0.7f);
                }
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
            // Seven columns across, and room below the top row for about 2.5 card heights of fanned tableau.
            float cw = Mathf.Min(w / 8f, h / (1.4f * 3.6f), 200f);
            float ch = cw * 1.4f;
            float gap = cw * 0.12f;
            cardSize = new Vector2(cw, ch);

            float x0 = (w - (7f * cw + 6f * gap)) / 2f + cw / 2f;
            float topY = -(gap + ch / 2f);
            float tableauY = topY - ch - gap * 1.4f;
            float X(int col) => x0 + col * (cw + gap);

            slotPos[Pile.Stock] = new Vector2(X(0), topY);
            slotPos[Pile.Waste] = new Vector2(X(1), topY);
            for (int f = 0; f < 4; f++) slotPos[Pile.Foundation(f)] = new Vector2(X(3 + f), topY);
            for (int c = 0; c < 7; c++) slotPos[Pile.Tableau(c)] = new Vector2(X(c), tableauY);

            fanDown = ch * 0.11f;
            fanUp = ch * 0.27f;
            wasteFanX = cw * 0.3f;
            bottomLimit = -h + gap * 0.5f;

            for (int p = 0; p < Pile.Count; p++)
            {
                RectTransform rt = slots[p].rectTransform;
                rt.sizeDelta = cardSize;
                rt.anchoredPosition = slotPos[p];
                slots[p].pixelsPerUnitMultiplier = (CardArt.CornerRadius + 4) / Mathf.Max(1f, cw * 0.085f);
            }
            foreach (CardView c in cards) c.SetSize(cardSize);
        }

        /// <summary>Where each card of a tableau column goes, squeezing the fan when the column would run off the table.</summary>
        void TableauPositions(IReadOnlyList<int> pile, Vector2 origin, List<Vector2> result)
        {
            result.Clear();
            int down = 0;
            for (int i = 0; i < pile.Count - 1; i++)
                if (!Cards.IsFaceUp(pile[i])) down++;
            int up = Mathf.Max(0, pile.Count - 1 - down);
            float needed = down * fanDown + up * fanUp;
            float available = (origin.y - cardSize.y / 2f) - bottomLimit - cardSize.y;
            float scale = needed > available && needed > 0f ? Mathf.Max(0.2f, available / needed) : 1f;

            float y = origin.y;
            for (int i = 0; i < pile.Count; i++)
            {
                result.Add(new Vector2(origin.x, y));
                y -= (Cards.IsFaceUp(pile[i]) ? fanUp : fanDown) * scale;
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

            recycleIcon.enabled = game.GetPile(Pile.Stock).Count == 0;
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
            return true;
        }

        public void OnCardDrag(int cardId, PointerEventData e)
        {
            if (dragCards.Count == 0) return;
            Vector2 basePos = ToLocal(e) - dragGrab;
            for (int i = 0; i < dragCards.Count; i++) dragCards[i].Rect.anchoredPosition = basePos + dragOffsets[i];
        }

        /// <summary>Drops the held cards on the best legal pile, or sends them gliding back.</summary>
        public void OnCardDragEnd(int cardId, PointerEventData e)
        {
            if (dragCards.Count == 0) return;
            int to = FindDropTarget(dragCards[0].Rect.anchoredPosition, ToLocal(e));
            foreach (CardView c in dragCards) c.Dragging = false;
            dragCards.Clear();
            dragOffsets.Clear();

            if (to >= 0 && game.TryMove(dragPile, dragIndex, to)) Commit();
            else Sync(true);
        }

        void CancelDrag()
        {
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
