using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Solitaire
{
    /// <summary>
    /// Saves battery on phones by drawing fewer frames while nothing on screen changes. The game keeps updating
    /// every frame (input, timer, saves); only rendering slows, to <see cref="IdleRenderRate"/> frames a second.
    /// It goes back to full rate as soon as a finger or key is down, or anything that animates calls
    /// <see cref="KeepAwake"/>, and stays there for <see cref="LingerSeconds"/> after the last activity.
    /// </summary>
    public sealed class IdleFrameRate : MonoBehaviour
    {
        /// <summary>Frames a second the app aims for while active.</summary>
        public const int ActiveRate = 60;

        /// <summary>Frames a second drawn while the screen is still.</summary>
        public const int IdleRenderRate = 10;

        /// <summary>How long full rate holds after the last activity, so button fades and flicks finish smoothly.</summary>
        public const float LingerSeconds = 1f;

        static float lastActive = float.NegativeInfinity;

        /// <summary>On by default on phones and tablets only; tests and the Editor can switch it on.</summary>
        public static bool Enabled { get; set; } = Application.isMobilePlatform;

        // With domain reload off in the Editor, statics outlive a Play session: put them back to their start values.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            lastActive = float.NegativeInfinity;
            Enabled = Application.isMobilePlatform;
            OnDemandRendering.renderFrameInterval = 1;
        }

        /// <summary>True while rendering is slowed.</summary>
        public static bool Idle => OnDemandRendering.renderFrameInterval > 1;

        /// <summary>Call every frame something on screen moves or changes, to draw at full rate.</summary>
        public static void KeepAwake() => lastActive = Time.unscaledTime;

        void OnEnable() => KeepAwake();

        void OnApplicationFocus(bool focused)
        {
            if (focused) KeepAwake();
        }

        // LateUpdate: runs after every Update and coroutine of this frame, so their KeepAwake calls count at once.
        void LateUpdate()
        {
            if (InputActive()) KeepAwake();

            bool idle = Enabled && Time.unscaledTime - lastActive > LingerSeconds;
            int interval = idle ? Mathf.Max(1, ActiveRate / IdleRenderRate) : 1;
            if (OnDemandRendering.renderFrameInterval != interval) OnDemandRendering.renderFrameInterval = interval;
        }

        static bool InputActive()
        {
            Pointer pointer = Pointer.current;
            if (pointer != null && pointer.press.isPressed) return true;

            Touchscreen touch = Touchscreen.current;
            if (touch != null && touch.primaryTouch.press.isPressed) return true;

            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.scroll.ReadValue() != Vector2.zero) return true;

            Keyboard keyboard = Keyboard.current;
            return keyboard != null && keyboard.anyKey.isPressed;
        }
    }
}