using System;
using System.Reflection;
using Ferry.Boat;
using Ferry.Game;
using Ferry.Platform;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.XR;
using Object = UnityEngine.Object;

namespace Ferry.EditorTools
{
    [InitializeOnLoad]
    public static class VoyageVerification
    {
        private const string Key = "Ferry.VoyageVerification";
        private static readonly Vector2[][] Routes =
        {
            new[] { new Vector2(4, 35), new Vector2(4, 65), new Vector2(13, 94) },
            new[] { new Vector2(16, 108), new Vector2(14, 124), new Vector2(8, 145),
                new Vector2(-8, 166), new Vector2(-9, 185), new Vector2(-17, 214) }
        };
        private static LevelDirector _director;
        private static BoatController _boat;
        private static BoatMotion _motion;
        private static BoatBalance _balance;
        private static PlatformBridge _bridge;
        private static Gamepad _gamepad;
        private static float _pitch, _roll;
        private static bool _lanternOut, _relit, _paused;
        private static double _deadline, _resumeAt;
        private static int _leg, _waypoint;
        private static string _previousState;
        private static Vector3 _pausedPose;

        static VoyageVerification()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
                _deadline = EditorApplication.timeSinceStartup + 150;
                EditorApplication.update += Check;
            };
        }

        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
            SessionState.SetBool(Key, true);
            EditorApplication.EnterPlaymode();
        }

        private static T Field<T>(string name) =>
            (T)typeof(LevelDirector).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_director);

        private static void Check()
        {
            try
            {
                if (EditorApplication.timeSinceStartup > _deadline)
                    throw new Exception($"Voyage timed out at {_previousState}, waypoint {_waypoint}, position {_boat?.transform.position}");
                if (_gamepad == null)
                {
                    _director = Object.FindAnyObjectByType<LevelDirector>();
                    _boat = Object.FindAnyObjectByType<BoatController>();
                    _motion = _boat.GetComponent<BoatMotion>();
                    _balance = _boat.GetComponent<BoatBalance>();
                    _bridge = Object.FindAnyObjectByType<PlatformBridge>();
                    _bridge.SetHardware(true);
                    Require(!_bridge.SendToHardware, "The test player must remain in simulation");
                    var settings = Object.Instantiate(InputSystem.settings);
                    settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                    settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                    InputSystem.settings = settings;
                    _gamepad = InputSystem.AddDevice<Gamepad>();
                    InputSystem.onBeforeUpdate += Steer;
                    GameMenu.Instance.StartVoyage();
                    Time.timeScale = 3f;
                }

                string state = Field<object>("_state").ToString();
                if (state != _previousState)
                {
                    Debug.Log($"Voyage: {state} · {_boat.transform.position}");
                    _previousState = state;
                }
                _pitch = Mathf.Max(_pitch, Mathf.Abs(_bridge.Pitch));
                _roll = Mathf.Max(_roll, Mathf.Abs(_bridge.Roll));
                Require(_bridge.Pitch >= _bridge.PitchLimits.x && _bridge.Pitch <= _bridge.PitchLimits.y &&
                    Mathf.Abs(_bridge.Roll) <= _bridge.RollLimit, "Simulator exceeded its configured range");

                if (state == "ToDropoff")
                {
                    var passengers = Field<Transform[]>("passengers");
                    var seats = Field<Transform[]>("seatAnchors");
                    Require(passengers[0].parent == seats[0] && passengers[1].parent == seats[1],
                        "Passengers must be seated before departure");
                    bool dark = !Field<GameObject>("lantern").activeSelf;
                    _lanternOut |= dark;
                    _relit |= _lanternOut && !dark;
                    if (dark && !_paused)
                    {
                        _paused = true;
                        _pausedPose = _boat.transform.position;
                        GameMenu.Instance.Pause();
                        _resumeAt = EditorApplication.timeSinceStartup + 1.2;
                    }
                }

                if (_resumeAt > 0 && EditorApplication.timeSinceStartup >= _resumeAt)
                {
                    Require(_boat.transform.position == _pausedPose && !Field<GameObject>("lantern").activeSelf,
                        "Pause did not freeze the boat and the lantern incident");
                    Require(Mathf.Abs(_bridge.Pitch) + Mathf.Abs(_bridge.Roll) < .15f,
                        "The platform simulator did not return to neutral");
                    GameMenu.Instance.Resume();
                    Time.timeScale = 3f;
                    _resumeAt = 0;
                }

                if (!_director.IsFinished) return;
                Require(_lanternOut && _relit && _paused, "The lantern incident did not complete");
                Require(_pitch > .1f && _roll > .1f, "The simulator did not respond to the boat");
                var dock = Field<DockStop>("dropoffDock");
                var delivered = Field<Transform[]>("passengers");
                Require(delivered[0].parent == dock.transform && delivered[1].parent == dock.transform && !_boat.enabled,
                    "Voyage must end with both passengers ashore and the boat stopped");
                Debug.Log($"VOYAGE VERIFICATION PASSED · {_director.HeadsetStatus} · simulator {_pitch:0.0}°/{_roll:0.0}°");
                Finish(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                Finish(1);
            }
        }

        private static void Steer()
        {
            if (InputState.currentUpdateType != InputUpdateType.Dynamic || _gamepad == null) return;
            Vector2 command = Vector2.zero;
            float lean = 0f;
            string state = _previousState;
            if (!GameMenu.IsBlocking && (state == "ToPickup" || state == "ToDropoff"))
            {
                int leg = state == "ToPickup" ? 0 : 1;
                if (leg != _leg)
                {
                    _leg = leg;
                    _waypoint = 0;
                }
                var dock = Field<DockStop>(leg == 0 ? "pickupDock" : "dropoffDock");
                Vector3 berth = dock.BerthPosition;
                Vector2 pos = new Vector2(_boat.transform.position.x, _boat.transform.position.z);
                Vector2[] route = Routes[leg];
                if (_waypoint < route.Length && Vector2.Distance(pos, route[_waypoint]) < 3.5f)
                {
                    _waypoint++;
                    Debug.Log($"Voyage: leg {leg + 1} waypoint {_waypoint}/{route.Length} · {pos}");
                }
                bool docking = _waypoint == route.Length;
                Vector2 offset = (docking ? new Vector2(berth.x, berth.z) : route[_waypoint]) - pos;
                float distance = offset.magnitude;
                if (!docking || distance > 1.5f || !dock.IsWaterSide(_boat.transform.position))
                {
                    float angle = Mathf.DeltaAngle(_motion.Heading.eulerAngles.y, Mathf.Atan2(offset.x, offset.y) * Mathf.Rad2Deg);
                    float throttle = Mathf.Abs(angle) > 30f ? 0f : docking ? Mathf.Clamp(distance / 10f, .2f, .86f) : .88f;
                    command = Vector2.ClampMagnitude(new Vector2(Mathf.Clamp(angle / 30f, -1f, 1f), throttle), 1f);
                }
                if (leg == 1) lean = Mathf.Clamp(_balance.RollBias / 4f, -1f, 1f);
            }
            InputSystem.QueueStateEvent(_gamepad, new GamepadState { leftStick = command, rightStick = new Vector2(lean, 0f) });
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static void Finish(int code)
        {
            InputSystem.onBeforeUpdate -= Steer;
            EditorApplication.update -= Check;
            SessionState.SetBool(Key, false);
            EditorApplication.Exit(code);
        }
    }
}
