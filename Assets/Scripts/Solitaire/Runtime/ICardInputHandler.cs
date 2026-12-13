using UnityEngine.EventSystems;

namespace Solitaire
{
    /// <summary>
    /// Receives what happens to a card on screen: taps, drags and the end of its glide. Cards are named by their
    /// id (0-51, as <c>Cards.IdOf</c> gives it), so this interface depends on no view class, and the card views
    /// that call it depend only on this interface.
    /// </summary>
    public interface ICardInputHandler
    {
        /// <summary>The card was tapped or clicked without being dragged.</summary>
        void OnCardTapped(int cardId);

        /// <summary>A drag is starting on the card. Return false to refuse it (a face-down card, say).</summary>
        bool OnCardDragBegin(int cardId, PointerEventData eventData);

        /// <summary>The pointer moved during a drag the handler accepted.</summary>
        void OnCardDrag(int cardId, PointerEventData eventData);

        /// <summary>The drag ended: the handler decides where the card lands.</summary>
        void OnCardDragEnd(int cardId, PointerEventData eventData);

        /// <summary>The card finished gliding to its target.</summary>
        void OnCardLanded(int cardId);
    }
}