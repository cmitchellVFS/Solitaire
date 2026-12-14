using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Solitaire
{
    /// <summary>
    /// Entry point: put this on one GameObject in the scene. It builds the canvas and the three screens (start,
    /// options, game), scales the UI for portrait and landscape, keeps it inside the phone's safe area, and maps
    /// keys: Esc / Android Back goes back, Ctrl+Z or Backspace undoes, F2 deals a new game.
    /// </summary>
    public sealed class SolitaireApp : MonoBehaviour
    {
        enum ScreenId { Start, Options, Game }

        GameSettings settings;
        CanvasScaler scaler;
        RectTransform canvasRect, safeRoot;
        Image background;
        StartScreen startScreen;
        OptionsScreen optionsScreen;
        GameScreen gameScreen;
        ScreenId current;
        ScreenId optionsReturn = ScreenId.Start;
        Rect lastSafeArea;
        Vector2 lastScreen;

        public GameScreen Game => gameScreen;
        public GameSettings Settings => settings;

        void Awake()
        {
            Application.targetFrameRate = Application.isMobilePlatform ? IdleFrameRate.ActiveRate : -1;
            Screen.sleepTimeout = SleepTimeout.SystemSetting;
            gameObject.AddComponent<IdleFrameRate>();
            settings = GameSettings.Load();
            EnsureEventSystem();
            BuildCanvas();

            startScreen = StartScreen.Create(safeRoot);
            optionsScreen = OptionsScreen.Create(safeRoot, settings);
            gameScreen = GameScreen.Create(safeRoot, settings);

            startScreen.ContinueRequested += ContinueGame;
            startScreen.NewGameRequested += () => StartNewGame(false);
            startScreen.WinningDealRequested += () => StartNewGame(true);
            startScreen.OptionsRequested += () => ShowOptions(ScreenId.Start);
            startScreen.QuitRequested += Quit;
            optionsScreen.BackRequested += () => Show(optionsReturn);
            optionsScreen.Changed += OnSettingsChanged;
            gameScreen.MenuRequested += () =>
            {
                gameScreen.Save();
                Show(ScreenId.Start);
            };

            OnSettingsChanged();
            Show(ScreenId.Start);
        }

        static void EnsureEventSystem()
        {
            EventSystem es = EventSystem.current != null ? EventSystem.current : FindAnyObjectByType<EventSystem>();
            if (es == null)
            {
                var go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                es = go.GetComponent<EventSystem>();
            }
            // About 1.5 mm of movement before a touch counts as a drag, so taps stay taps on high-density phones.
            es.pixelDragThreshold = Mathf.Max(8, Mathf.RoundToInt((Screen.dpi > 0 ? Screen.dpi : 160f) * 0.06f));
        }

        void BuildCanvas()
        {
            var canvasGo = new GameObject("Solitaire Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.layer = 5;
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.pixelPerfect = false;
            scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            canvasRect = (RectTransform)canvasGo.transform;

            background = UIBuilder.Image(canvasRect, "Background", null, Theme.TableColors[0]);
            background.rectTransform.Stretch();
            // Darker edges and a faint felt mottle over the flat color, whichever table color is chosen.
            UIBuilder.Image(canvasRect, "Vignette", CardArt.Vignette, Color.white).rectTransform.Stretch();

            safeRoot = UIBuilder.Rect("Safe Area", canvasRect);
            UpdateScaling(true);
        }

        void Update()
        {
            UpdateScaling(false);
            HandleKeys();
        }

        /// <summary>
        /// 720 canvas units across the short side of the screen in either orientation, and the safe area applied.
        /// </summary>
        void UpdateScaling(bool force)
        {
            var size = new Vector2(Screen.width, Screen.height);
            if (force || size != lastScreen)
            {
                IdleFrameRate.KeepAwake();
                lastScreen = size;
                bool portrait = size.y > size.x;
                scaler.referenceResolution = portrait ? new Vector2(720f, 1280f) : new Vector2(1280f, 720f);
                scaler.matchWidthOrHeight = portrait ? 0f : 1f;
            }

            Rect safe = Screen.safeArea;
            if (!force && safe == lastSafeArea) return;
            lastSafeArea = safe;
            if (size.x <= 0f || size.y <= 0f) return;
            safeRoot.anchorMin = new Vector2(safe.xMin / size.x, safe.yMin / size.y);
            safeRoot.anchorMax = new Vector2(safe.xMax / size.x, safe.yMax / size.y);
            safeRoot.offsetMin = safeRoot.offsetMax = Vector2.zero;
        }

        void HandleKeys()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (kb.escapeKey.wasPressedThisFrame) Back();
            if (current != ScreenId.Game) return;

            bool ctrl = kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed || kb.leftCommandKey.isPressed;
            if ((ctrl && kb.zKey.wasPressedThisFrame) || kb.backspaceKey.wasPressedThisFrame) gameScreen.Undo();
            if (kb.f2Key.wasPressedThisFrame) gameScreen.NewGame(gameScreen.Game != null && gameScreen.Game.WinnableDeal);
        }

        void Back()
        {
            switch (current)
            {
                case ScreenId.Options:
                    Show(optionsReturn);
                    break;
                case ScreenId.Game:
                    gameScreen.Save();
                    Show(ScreenId.Start);
                    break;
                default:
                    // Back on the start screen leaves the app on Android, as players expect; Esc on PC does nothing.
                    if (Application.platform == RuntimePlatform.Android) Quit();
                    break;
            }
        }

        void Show(ScreenId screen)
        {
            current = screen;
            startScreen.gameObject.SetActive(screen == ScreenId.Start);
            optionsScreen.gameObject.SetActive(screen == ScreenId.Options);
            gameScreen.gameObject.SetActive(screen == ScreenId.Game);
            if (screen == ScreenId.Start) startScreen.Refresh(gameScreen.HasGameInProgress || GameScreen.HasSavedGame, settings);
        }

        void ShowOptions(ScreenId returnTo)
        {
            optionsReturn = returnTo;
            Show(ScreenId.Options);
        }

        void ContinueGame()
        {
            if (gameScreen.HasGameInProgress || gameScreen.LoadSavedGame()) Show(ScreenId.Game);
            else StartNewGame(false);
        }

        void StartNewGame(bool winnable)
        {
            gameScreen.NewGame(winnable);
            Show(ScreenId.Game);
        }

        void OnSettingsChanged()
        {
            background.color = Theme.TableColors[settings.TableColor];
            gameScreen.ApplySettings();
        }

        void OnApplicationPause(bool paused)
        {
            if (paused && gameScreen != null) gameScreen.Save();
        }

        void OnApplicationQuit()
        {
            if (gameScreen != null) gameScreen.Save();
        }

        void Quit()
        {
            if (gameScreen != null) gameScreen.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
