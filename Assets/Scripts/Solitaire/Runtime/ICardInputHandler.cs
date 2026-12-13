using UnityEngine.EventSystems;

namespace Solitaire
{
    /// <summary>
    /// Receives what happens to a <see cref="CardView"/>: taps, drags and the end of its glide. CardView knows only
    /// this interface, so it does not depend on the table (or anything else) that lays cards out.
    /// </summary>
    public interface ICardInputHandler
    {
        /// <summary>The card was tapped or clicked without being dragged.</summary>
        void OnCardTapped(CardView card);

        /// <summary>A drag is starting on the card. Return false to refuse it (a face-down card, say).</summary>
        bool OnCardDragBegin(CardView card, PointerEventData eventData);

        /// <summary>The pointer moved during a drag the handler accepted.</summary>
        void OnCardDrag(CardView card, PointerEventData eventData);

        /// <summary>The drag ended: the handler decides where the card lands.</summary>
        void OnCardDragEnd(CardView card, PointerEventData eventData);

        /// <summary>The card finished gliding to its target.</summary>
        void OnCardLanded(CardView card);
    }
}
