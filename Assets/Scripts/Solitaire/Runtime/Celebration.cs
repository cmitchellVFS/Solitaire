using UnityEngine;
using UnityEngine.UI;

namespace Solitaire
{
    /// <summary>
    /// Confetti for a won game: a burst of paper bits in the suit and table colors that flutters down the screen
    /// for a few seconds. It never takes input, so the win panel's buttons work while it plays.
    /// </summary>
    public sealed class Celebration : MonoBehaviour
    {
        const int Count = 110;
        const float Gravity = 900f;

        struct Bit
        {
            public Vector2 position, velocity;
            public float spin, angle, flutter, phase;
        }

        readonly Bit[] bits = new Bit[Count];
        readonly RectTransform[] views = new RectTransform[Count];
        RectTransform area;
        bool playing;

        public bool Playing => playing;

        public static Celebration Create(Transform parent)
        {
            RectTransform rt = UIBuilder.Rect("Celebration", parent).Stretch();
            var c = rt.gameObject.AddComponent<Celebration>();
            c.area = rt;
            // A canvas of its own: the pieces move every frame, and this keeps that redraw away from the screen.
            rt.gameObject.AddComponent<Canvas>();
            Color[] palette =
            {
                Theme.Accent, Theme.Red, Theme.CardFace, Theme.CardBacks[0], Theme.CardBacks[3], new Color32(0x4F, 0xC3, 0x7A, 0xFF),
            };
            for (int i = 0; i < Count; i++)
            {
                Image img = UIBuilder.Image(rt, "Bit", null, palette[i % palette.Length]);
                img.rectTransform.anchorMin = img.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                img.rectTransform.sizeDelta = i % 3 == 0 ? new Vector2(12f, 12f) : new Vector2(10f, 20f);
                c.views[i] = img.rectTransform;
            }
            rt.gameObject.SetActive(false);
            return c;
        }

        /// <summary>Throws the confetti up from the top of the screen.</summary>
        public void Play()
        {
            Rect r = area.rect;
            for (int i = 0; i < Count; i++)
            {
                bits[i] = new Bit
                {
                    position = new Vector2(Random.Range(-0.5f, 0.5f) * r.width, r.height * 0.5f + Random.Range(0f, 140f)),
                    velocity = new Vector2(Random.Range(-220f, 220f), Random.Range(-80f, 420f)),
                    spin = Random.Range(-540f, 540f),
                    angle = Random.Range(0f, 360f),
                    flutter = Random.Range(3f, 7f),
                    phase = Random.Range(0f, Mathf.PI * 2f),
                };
            }
            playing = true;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            Step(0f);
        }

        public void Stop()
        {
            playing = false;
            gameObject.SetActive(false);
        }

        void Update()
        {
            if (!playing) return;
            IdleFrameRate.KeepAwake();
            Step(Mathf.Min(Time.unscaledDeltaTime, 0.05f));
        }

        void Step(float dt)
        {
            float floor = -area.rect.height * 0.5f - 40f;
            bool any = false;
            for (int i = 0; i < Count; i++)
            {
                ref Bit b = ref bits[i];
                b.velocity.y -= Gravity * dt;
                // Paper falls slowly: drag caps the speed, and a sideways sway makes it flutter.
                b.velocity *= 1f - Mathf.Clamp01(2.2f * dt);
                b.position += b.velocity * dt;
                b.angle += b.spin * dt;
                b.phase += b.flutter * dt;
                Vector2 pos = b.position + new Vector2(Mathf.Sin(b.phase) * 18f, 0f);
                views[i].anchoredPosition = pos;
                // Turning over in the air: the piece narrows and widens as it spins.
                views[i].localRotation = Quaternion.Euler(0f, 0f, b.angle);
                views[i].localScale = new Vector3(Mathf.Abs(Mathf.Cos(b.phase * 0.7f)) * 0.8f + 0.2f, 1f, 1f);
                if (pos.y > floor) any = true;
            }
            if (!any) Stop();
        }
    }
}
