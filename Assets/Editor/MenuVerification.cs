using System;
using System.Linq;
using System.Reflection;
using Ferry.Audio;
using Ferry.Boat;
using Ferry.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Ferry.EditorTools
{
    // Batch entry point: -executeMethod Ferry.EditorTools.MenuVerification.Run (without -quit).
    [InitializeOnLoad]
    public static class MenuVerification
    {
        private const string Key = "Ferry.MenuVerification";
        private static int _stage;
        private static double _next, _deadline;
        private static float _time, _timer;
        private static Vector3 _position;
        private static Quaternion _rotation;
        private static float[] _settings;
        private static bool _muted, _windy;
        private static Keyboard _keyboard;
        private static InputSettings _originalInput, _testInput;
        static MenuVerification()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
                _stage = 0;
                _next = EditorApplication.timeSinceStartup + 1;
                _deadline = _next + 60;
                EditorApplication.update += Tick;
            };
        }
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
            SessionState.SetBool(Key, true);
            EditorApplication.EnterPlaymode();
        }
        private static float Timer => (float)typeof(LevelDirector).GetField("_timer", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(UnityEngine.Object.FindFirstObjectByType<LevelDirector>());
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }
        private static void Tick()
        {
            try
            {
                double now = EditorApplication.timeSinceStartup;
                if (now > _deadline) throw new Exception("Menu verification timed out");
                if (now < _next) return;
                var menu = GameMenu.Instance;
                var boat = UnityEngine.Object.FindFirstObjectByType<BoatMotion>();
                Require(menu != null && boat != null, "Menu or boat missing from scene");
                switch (_stage++)
                {
                    case 0:
                        _originalInput = InputSystem.settings;
                        _testInput = UnityEngine.Object.Instantiate(_originalInput);
                        InputSystem.settings = _testInput;
                        _testInput.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                        _testInput.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                        _settings = new[] { GameSettings.Master, GameSettings.Music, GameSettings.Effects, GameSettings.Rocking, GameSettings.Haptics };
                        _muted = GameSettings.Muted;
                        _windy = GameSettings.Windy;
                        Require(GameMenu.IsBlocking && AudioListener.pause, "Main menu must pause gameplay and world audio");
                        _time = Time.time; _timer = Timer;
                        break;
                    case 1:
                        Require(Time.time == _time && Timer == _timer, "Main menu advanced the route timer");
                        menu.StartVoyage();
                        break;
                    case 2:
                        Require(!GameMenu.IsBlocking && Time.time > _time && Timer > _timer, "Start did not advance the intro");
                        menu.Pause();
                        _time = Time.time; _timer = Timer; _position = boat.transform.position; _rotation = boat.transform.rotation;
                        GameSettings.Effects = 0; GameSettings.Music = .37f; GameSettings.Master = .64f; GameSettings.Rocking = .28f; GameSettings.Haptics = .42f;
                        GameSettings.Muted = false;
                        GameSettings.Windy = true;
                        GameSettings.Save();
                        GameSettings.Defaults(); GameSettings.Load();
                        Require(Mathf.Approximately(GameSettings.Rocking, .28f) && Mathf.Approximately(GameSettings.Master, .64f) && Mathf.Approximately(GameSettings.Haptics, .42f) && GameSettings.Windy, "Preferences did not persist");
                        break;
                    case 3:
                        Require(Time.time == _time && Timer == _timer && boat.transform.position == _position && boat.transform.rotation == _rotation,
                            "Pause changed time or boat pose");
                        var levels = UnityEngine.Object.FindObjectsByType<AudioLevel>(FindObjectsSortMode.None);
                        Require(levels.Count(x => x.Music) == 1 && levels.Length > 5, "Audio routing missing");
                        foreach (var level in levels)
                        {
                            var source = level.GetComponent<AudioSource>();
                            Require(level.Music ? source.ignoreListenerPause && source.volume > 0 : source.volume == 0, "Audio category gain failed: " + source.name);
                        }
                        menu.Resume();
                        break;
                    case 4:
                        Require(Time.time > _time && !AudioListener.pause, "Resume failed");
                        GameMenu.Reload(true);
                        break;
                    case 5:
                        Require(!GameMenu.IsBlocking && Time.timeScale == 1f && Timer < 2f, "Restart did not reset the voyage");
                        GameMenu.Reload(false);
                        break;
                    case 6:
                        Require(GameMenu.IsBlocking && Time.timeScale == 0 && Timer == 0, "Return to main menu failed");
                        menu.StartVoyage();
                        _keyboard = InputSystem.AddDevice<Keyboard>();
                        QueueKey(true);
                        break;
                    case 7:
                        Require(GameMenu.IsBlocking && Time.timeScale == 0, "Escape did not pause via the Input System");
                        QueueKey(false);
                        break;
                    case 8:
                        QueueKey(true);
                        break;
                    case 9:
                        Require(!GameMenu.IsBlocking && Time.timeScale == 1f, "Escape did not resume via the Input System");
                        Restore();
                        SessionState.SetBool(Key, false);
                        EditorApplication.update -= Tick;
                        Debug.Log("MENU VERIFICATION PASSED: start, frozen route/boat, resume, audio categories, saved settings, restart, main menu, Escape input.");
                        EditorApplication.Exit(0);
                        return;
                }
                _next = now + 1;
            }
            catch (Exception ex)
            {
                Restore();
                SessionState.SetBool(Key, false);
                EditorApplication.update -= Tick;
                Debug.LogException(ex);
                EditorApplication.Exit(1);
            }
        }
        private static void Restore()
        {
            if (_keyboard != null && _keyboard.added) InputSystem.RemoveDevice(_keyboard);
            if (_originalInput != null) InputSystem.settings = _originalInput;
            if (_testInput != null) UnityEngine.Object.DestroyImmediate(_testInput);
            if (_settings == null) return;
            GameSettings.Master = _settings[0]; GameSettings.Music = _settings[1];
            GameSettings.Effects = _settings[2]; GameSettings.Rocking = _settings[3];
            GameSettings.Haptics = _settings[4];
            GameSettings.Muted = _muted;
            GameSettings.Windy = _windy;
            GameSettings.Save();
        }
        private static void QueueKey(bool pressed)
        {
            // Editor updates have a separate input buffer. Inject into the player's dynamic update.
            Action queue = null;
            queue = () =>
            {
                if (InputState.currentUpdateType != InputUpdateType.Dynamic) return;
                InputSystem.onBeforeUpdate -= queue;
                InputSystem.QueueStateEvent(_keyboard, pressed ? new KeyboardState(UnityEngine.InputSystem.Key.Escape) : new KeyboardState());
            };
            InputSystem.onBeforeUpdate += queue;
        }
    }
}
