using Solitaire.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Solitaire
{
    /// <summary>
    /// One card on screen. It glides toward the position it is given, flips with a short squash, and forwards taps
    /// and drags to its <see cref="ICardInputHandler"/>. Without a handler it is decoration and ignores input.
    /// </summary>
    public sealed class CardView : MonoBehaviour,
        IPointerClickHandler, IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        const float GlideSpeed = 18f;
        const float FlipSeconds = 0.14f;

        public int Id { get; private set; }
        public int Pile { get; set; } = -1;
        public int Index { get; set; }
        public bool FaceUp { get; private set; }
        public bool Flying { get; private set; }
        public bool Dragging { get; set; }
        public RectTransform Rect { get; private set; }

        ICardInputHandler handler;
        Image shadow, face, back, pattern, backFrame;
        GameObject faceContent;
        Vector2 target;
        float flipTimer;
        bool pendingFace;
        float shakeTimer;

        /// <param name="inputHandler">Receives the card's taps and drags; null for a card that is only shown.</param>
        public static CardView Create(Transform parent, int id, ICardInputHandler inputHandler, Color backColor)
        {
            RectTransform rt = UIBuilder.Rect(Cards.Name(id), parent);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            var view = rt.gameObject.AddComponent<CardView>();
            view.Build(id, inputHandler, backColor);
            return view;
        }

        void Build(int id, ICardInputHandler inputHandler, Color backColor)
        {
            Id = Cards.IdOf(id);
            handler = inputHandler;
            Rect = (RectTransform)transform;

            shadow = UIBuilder.Image(transform, "Shadow", CardArt.SoftShadow, new Color(0f, 0f, 0f, 0.32f));
            shadow.rectTransform.Anchor(-0.07f, -0.075f, 1.07f, 1.03f);

            face = UIBuilder.Image(transform, "Face", CardArt.CardFace, Color.white);
            face.rectTransform.Stretch();
            face.raycastTarget = handler != null;

            faceContent = UIBuilder.Rect("Content", face.transform).Stretch().gameObject;
            Suit suit = Cards.SuitOf(Id);
            int rank = Cards.RankOf(Id);
            Color ink = Theme.SuitColor(suit);
            Sprite suitSprite = CardArt.SuitSprite(suit);

            Text rankLabel = UIBuilder.FitLabel(faceContent.transform, Cards.RankName(rank), ink, TextAnchor.UpperLeft);
            rankLabel.rectTransform.Anchor(0.07f, 0.765f, 0.62f, 0.975f);
            PreserveImage(faceContent.transform, "Corner Suit", suitSprite, ink).rectTransform.Anchor(0.64f, 0.79f, 0.93f, 0.965f);

            if (rank >= 11)
            {
                Image frame = UIBuilder.Image(faceContent.transform, "Frame", CardArt.RoundedOutline, new Color(ink.r, ink.g, ink.b, 0.45f), 4f);
                frame.rectTransform.Anchor(0.1f, 0.06f, 0.9f, 0.72f);
                Image wash = UIBuilder.Image(faceContent.transform, "Wash", CardArt.Rounded, new Color(ink.r, ink.g, ink.b, 0.07f), 4f);
                wash.rectTransform.Anchor(0.1f, 0.06f, 0.9f, 0.72f);
                Text letter = UIBuilder.FitLabel(faceContent.transform, Cards.RankName(rank), ink, TextAnchor.MiddleCenter);
                letter.rectTransform.Anchor(0.15f, 0.25f, 0.85f, 0.68f);
                PreserveImage(faceContent.transform, "Suit", suitSprite, ink).rectTransform.Anchor(0.38f, 0.1f, 0.62f, 0.27f);
            }
            else
            {
                float inset = rank == 1 ? 0.14f : 0.2f;
                PreserveImage(faceContent.transform, "Suit", suitSprite, ink).rectTransform.Anchor(inset, 0.08f, 1f - inset, 0.68f);
            }

            back = UIBuilder.Image(transform, "Back", CardArt.Rounded, backColor);
            back.rectTransform.Stretch();
            back.raycastTarget = handler != null;
            pattern = UIBuilder.Image(back.transform, "Pattern", CardArt.Pattern, new Color(1f, 1f, 1f, 0.17f));
            pattern.type = Image.Type.Tiled;
            pattern.rectTransform.Anchor(0.1f, 0.075f, 0.9f, 0.925f);
            backFrame = UIBuilder.Image(back.transform, "Frame", CardArt.RoundedOutline, new Color(1f, 1f, 1f, 0.6f));
            backFrame.rectTransform.Anchor(0.06f, 0.045f, 0.94f, 0.955f);

            SetFaceUp(false, false);
        }

        static Image PreserveImage(Transform parent, string name, Sprite sprite, Color color)
        {
            Image img = UIBuilder.Image(parent, name, sprite, color);
            img.preserveAspect = true;
            return img;
        }

        /// <summary>Sets the card's size and scales its rounded corners and back pattern to match.</summary>
        public void SetSize(Vector2 size)
        {
            Rect.sizeDelta = size;
            float border = CardArt.CornerRadius + 4;
            float corner = Mathf.Max(1f, border / Mathf.Max(1f, size.x * 0.085f));
            face.pixelsPerUnitMultiplier = corner;
            back.pixelsPerUnitMultiplier = corner;
            backFrame.pixelsPerUnitMultiplier = corner * 1.3f;
            shadow.pixelsPerUnitMultiplier = corner * 0.8f;
            pattern.pixelsPerUnitMultiplier = 32f / Mathf.Max(1f, size.x * 0.16f);
        }

        public void SetBackColor(Color color) => back.color = color;

        public void SetFaceUp(bool up, bool animate)
        {
            if (animate && up != FaceUp && isActiveAndEnabled)
            {
                pendingFace = up;
                flipTimer = FlipSeconds;
                FaceUp = up;
                return;
            }
            FaceUp = up;
            flipTimer = 0f;
            ApplyFace(up);
            transform.localScale = Vector3.one;
        }

        void ApplyFace(bool up)
        {
            back.gameObject.SetActive(!up);
            faceContent.SetActive(up);
        }

        public void SetShadow(bool visible) => shadow.enabled = visible;

        /// <summary>Moves the card toward <paramref name="position"/>; with animate false it jumps there.</summary>
        public void SetTarget(Vector2 position, bool animate)
        {
            target = position;
            if (!animate || !isActiveAndEnabled)
            {
                Rect.anchoredPosition = position;
                Flying = false;
                return;
            }
            Flying = (Rect.anchoredPosition - position).sqrMagnitude > 0.25f;
        }

        public void Shake() => shakeTimer = 0.3f;

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (Flying || Dragging || flipTimer > 0f || shakeTimer > 0f) IdleFrameRate.KeepAwake();
            if (flipTimer > 0f)
            {
                flipTimer -= dt;
                float t = 1f - Mathf.Clamp01(flipTimer / FlipSeconds);
                if (t >= 0.5f && back.gameObject.activeSelf == pendingFace) ApplyFace(pendingFace);
                transform.localScale = new Vector3(Mathf.Abs(Mathf.Cos(t * Mathf.PI)), 1f, 1f);
                if (flipTimer <= 0f)
                {
                    ApplyFace(pendingFace);
                    transform.localScale = Vector3.one;
                }
            }

            if (Dragging) return;

            Vector2 pos = Rect.anchoredPosition;
            if (Flying)
            {
                pos = Vector2.Lerp(pos, target, 1f - Mathf.Exp(-GlideSpeed * dt));
                if ((pos - target).sqrMagnitude < 0.25f)
                {
                    pos = target;
                    Flying = false;
                    handler?.OnCardLanded(Id);
                }
            }
            else pos = target;

            if (shakeTimer > 0f)
            {
                shakeTimer -= dt;
                pos.x += Mathf.Sin(shakeTimer * 70f) * Rect.sizeDelta.x * 0.06f * (shakeTimer / 0.3f);
            }
            Rect.anchoredPosition = pos;
        }

        // ---------------------------------------------------------------- input

        public void OnPointerClick(PointerEventData eventData)
        {
            if (handler == null || eventData.dragging || eventData.button != PointerEventData.InputButton.Left) return;
            handler.OnCardTapped(Id);
        }

        public void OnInitializePotentialDrag(PointerEventData eventData) => eventData.useDragThreshold = true;

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (handler == null || !handler.OnCardDragBegin(Id, eventData)) eventData.pointerDrag = null;
        }

        public void OnDrag(PointerEventData eventData) => handler?.OnCardDrag(Id, eventData);

        public void OnEndDrag(PointerEventData eventData) => handler?.OnCardDragEnd(Id, eventData);
    }
}
