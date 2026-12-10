using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Ferry.Boat;
using Ferry.Game;
using Ferry.XR;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.XR;

namespace Ferry.Platform
{
    // Автоматически пишет диагностический лог событий и телеметрию 10 Гц в папку SessionLogs рядом с EXE.
    public sealed class SessionDiagnostics : MonoBehaviour
    {
        private static SessionDiagnostics _instance;

        private readonly object _logLock = new object();
        private readonly List<UnityEngine.XR.InputDevice> _xrDevices = new List<UnityEngine.XR.InputDevice>();
        private Stopwatch _stopwatch;

        private StreamWriter _eventsWriter;
        private StreamWriter _csvWriter;
        private string _logDir;
        private float _nextSampleTime;
        private float _nextFlushTime;
        private bool _disposed;

        private BoatController _controller;
        private BoatMotion _motion;
        private BoatCollision _collision;
        private OarRowing _oars;
        private MotionRowing _rowing;
        private VRHandRig _hands;
        private PlatformBridge _platform;
        private HapticsBridge _haptics;
        private LevelDirector _voyage;
        private Transform _head;

        private string _lastObjective = string.Empty;
        private int _lastHits;
        private int _lastRecenterCount = -1;
        private bool _lastLeftHeld;
        private bool _lastRightHeld;
        private string _lastHapticEvent = string.Empty;
        private string _lastPlatformError = string.Empty;
        private float _stuckTimer;
        private bool _stuckLogged;

        private int _errorCount;
        private float _minFps = 999f;
        private double _fpsSum;
        private int _fpsSamples;
        private float _maxSpeed;
        private float _maxRawGap;
        private float _maxVisGap;
        private float _minRawGap = 999f;
        private float _minVisGap = 999f;
        private int _heldGapSamples;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoCreate()
        {
            if (Application.isEditor || _instance != null) return;
            var go = new GameObject("SessionDiagnostics");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<SessionDiagnostics>();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            DontDestroyOnLoad(gameObject);

            _stopwatch = Stopwatch.StartNew();
            OpenLogs();
            ResolveRefs();
            WriteHeader();

            SceneManager.sceneLoaded += OnSceneLoaded;
            Application.logMessageReceivedThreaded += OnUnityLog;
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                SceneManager.sceneLoaded -= OnSceneLoaded;
                Application.logMessageReceivedThreaded -= OnUnityLog;
                CloseLogs();
                _instance = null;
            }
        }

        private void OnApplicationQuit() => CloseLogs();

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ResolveRefs();
            LogEvent($"SCENE_LOADED name={scene.name} buildIndex={scene.buildIndex}");
        }

        private void ResolveRefs()
        {
            _controller = FindAnyObjectByType<BoatController>();
            _motion = FindAnyObjectByType<BoatMotion>();
            _collision = FindAnyObjectByType<BoatCollision>();
            _oars = FindAnyObjectByType<OarRowing>();
            _rowing = FindAnyObjectByType<MotionRowing>();
            _hands = FindAnyObjectByType<VRHandRig>();
            _platform = FindAnyObjectByType<PlatformBridge>();
            _haptics = FindAnyObjectByType<HapticsBridge>();
            _voyage = FindAnyObjectByType<LevelDirector>();
            Camera cam = Camera.main;
            _head = cam != null ? cam.transform : null;

            _lastObjective = _voyage != null ? _voyage.Objective : "-";
            _lastHits = _collision != null ? _collision.Hits : 0;
            _lastRecenterCount = SeatCalibrator.RecenterCount;
            _lastLeftHeld = _oars != null && _oars.LeftOarHeld;
            _lastRightHeld = _oars != null && _oars.RightOarHeld;
            _lastHapticEvent = _haptics != null ? _haptics.LastEvent : "-";
            _lastPlatformError = _platform != null ? _platform.LastError : string.Empty;
        }

        private void OpenLogs()
        {
            string ts = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string exeDir = Path.GetDirectoryName(Application.dataPath);
            string primary = !string.IsNullOrEmpty(exeDir)
                ? Path.Combine(exeDir, "SessionLogs")
                : Path.Combine(Application.persistentDataPath, "SessionLogs");

            if (!TryOpenInDir(primary, ts))
            {
                string fallback = Path.Combine(Application.persistentDataPath, "SessionLogs");
                TryOpenInDir(fallback, ts);
            }
        }

        private bool TryOpenInDir(string dir, string ts)
        {
            try
            {
                Directory.CreateDirectory(dir);
                _logDir = dir;
                string evPath = Path.Combine(dir, $"session_{ts}_events.log");
                string csvPath = Path.Combine(dir, $"session_{ts}_telemetry.csv");
                _eventsWriter = new StreamWriter(evPath, false, new UTF8Encoding(false)) { AutoFlush = true };
                _csvWriter = new StreamWriter(csvPath, false, new UTF8Encoding(false)) { AutoFlush = false };
                _csvWriter.WriteLine(
                    "t,fps,state,menu,posX,posZ,yaw,speed,turnIn,pitch,roll,motorOn,motorBat,hits," +
                    "platOn,platP,platR,platDynP,platDynR,hapAvail,hapDevs,xrOn,headYaw," +
                    "lTrk,rTrk,lGrab,rGrab,lHeld,rHeld,lWat,rWat,lBlk,rBlk,lTouch,rTouch," +
                    "lGapM,rGapM,lVisGapM,rVisGapM,lVelZ,rVelZ,lThr,rThr,oarFwd,oarTurn,pivot");
                _csvWriter.Flush();
                return true;
            }
            catch
            {
                CloseWritersRaw();
                return false;
            }
        }

        private void WriteHeader()
        {
#if FERRY_VR_ONLY
            const string buildKind = "FERRY_VR_ONLY";
#else
            const string buildKind = "LAB";
#endif
            _xrDevices.Clear();
            InputDevices.GetDevices(_xrDevices);
            var devNames = new List<string>(_xrDevices.Count);
            for (int i = 0; i < _xrDevices.Count; i++)
            {
                devNames.Add(_xrDevices[i].name + " [" + _xrDevices[i].characteristics + "]");
            }
            string xrList = devNames.Count > 0 ? string.Join("; ", devNames) : "none";
            string transport = _platform != null ? _platform.TransportText : "-";

            lock (_logLock)
            {
                if (_eventsWriter == null) return;
                _eventsWriter.WriteLine("=== SESSION START ===");
                _eventsWriter.WriteLine($"Time: {DateTime.Now:yyyy-MM-dd HH:mm:ss} | Build: {buildKind} | Unity: {Application.unityVersion}");
                _eventsWriter.WriteLine($"OS: {SystemInfo.operatingSystem} | GPU: {SystemInfo.graphicsDeviceName} | Res: {Screen.width}x{Screen.height}");
                _eventsWriter.WriteLine(string.Format(CultureInfo.InvariantCulture,
                    "Settings: Master={0:F2} Music={1:F2} Effects={2:F2} Rocking={3:F2} Haptics={4:F2} Pixel={5} Windy={6} Muted={7}",
                    GameSettings.Master, GameSettings.Music, GameSettings.Effects, GameSettings.Rocking,
                    GameSettings.Haptics, GameSettings.Pixelation, GameSettings.Windy, GameSettings.Muted));
                _eventsWriter.WriteLine($"Platform: {transport} | XRDevices: {xrList}");
                _eventsWriter.WriteLine($"LogDir: {_logDir}");
                _eventsWriter.Flush();
            }
        }

        private void Update()
        {
            if (_disposed || _eventsWriter == null) return;

            float elapsed = _stopwatch != null ? (float)_stopwatch.Elapsed.TotalSeconds : Time.unscaledTime;
            float udt = Mathf.Max(Time.unscaledDeltaTime, 0.0001f);
            float fps = 1f / udt;
            if (elapsed > 1.5f && fps < _minFps) _minFps = fps;
            _fpsSum += fps;
            _fpsSamples++;

            if (Keyboard.current != null && Keyboard.current.f9Key.wasPressedThisFrame)
            {
                LogEvent("BOOKMARK F9 pressed by user");
            }

            CheckTransitions(Mathf.Min(Time.deltaTime, 0.05f));

            if (elapsed >= _nextSampleTime)
            {
                _nextSampleTime = elapsed + 0.10f;
                SampleTelemetry(elapsed, fps);
            }

            if (elapsed >= _nextFlushTime)
            {
                _nextFlushTime = elapsed + 1.0f;
                FlushAll();
            }
        }

        private void CheckTransitions(float dt)
        {
            string obj = _voyage != null ? _voyage.Objective : "-";
            if (!string.Equals(obj, _lastObjective, StringComparison.Ordinal))
            {
                _lastObjective = obj;
                LogEvent($"STATE -> {obj}");
            }

            int hits = _collision != null ? _collision.Hits : 0;
            if (hits != _lastHits)
            {
                _lastHits = hits;
                float spd = _controller != null ? _controller.Speed : 0f;
                LogEvent(string.Format(CultureInfo.InvariantCulture, "HIT count={0} speed={1:F2}", hits, spd));
            }

            int rec = SeatCalibrator.RecenterCount;
            if (rec != _lastRecenterCount)
            {
                _lastRecenterCount = rec;
                float hYaw = _head != null ? _head.localEulerAngles.y : 0f;
                LogEvent(string.Format(CultureInfo.InvariantCulture, "RECENTER count={0} headLocalYaw={1:F1}", rec, hYaw));
            }

            bool lHeld = _oars != null && _oars.LeftOarHeld;
            bool rHeld = _oars != null && _oars.RightOarHeld;
            if (lHeld != _lastLeftHeld)
            {
                _lastLeftHeld = lHeld;
                LogEvent($"OAR_GRIP L={(lHeld ? "GRAB" : "RELEASE")}");
            }
            if (rHeld != _lastRightHeld)
            {
                _lastRightHeld = rHeld;
                LogEvent($"OAR_GRIP R={(rHeld ? "GRAB" : "RELEASE")}");
            }

            string hapEv = _haptics != null ? _haptics.LastEvent : "-";
            if (!string.Equals(hapEv, _lastHapticEvent, StringComparison.Ordinal))
            {
                _lastHapticEvent = hapEv;
                if (!string.IsNullOrEmpty(hapEv) && hapEv != "-")
                {
                    LogEvent($"HAPTIC {hapEv}");
                }
            }

            string pErr = _platform != null ? _platform.LastError : string.Empty;
            if (!string.Equals(pErr, _lastPlatformError, StringComparison.Ordinal))
            {
                _lastPlatformError = pErr;
                if (!string.IsNullOrEmpty(pErr))
                {
                    LogEvent($"PLATFORM_ERR {pErr}");
                }
            }

            if (!GameMenu.IsBlocking && _controller != null && _rowing != null)
            {
                if (Mathf.Abs(_controller.Speed) < 0.15f && Mathf.Abs(_rowing.LastForwardThrust) > 0.25f)
                {
                    _stuckTimer += dt;
                    if (_stuckTimer > 1.5f && !_stuckLogged)
                    {
                        _stuckLogged = true;
                        Vector3 p = _controller.transform.position;
                        LogEvent(string.Format(CultureInfo.InvariantCulture,
                            "STUCK_WARN pos=({0:F2},{1:F2}) spd={2:F2} oarFwd={3:F2}",
                            p.x, p.z, _controller.Speed, _rowing.LastForwardThrust));
                    }
                }
                else
                {
                    _stuckTimer = 0f;
                    _stuckLogged = false;
                }
            }
            else
            {
                _stuckTimer = 0f;
            }
        }

        private void SampleTelemetry(float elapsed, float fps)
        {
            Transform boatTf = _motion != null ? _motion.transform : (_controller != null ? _controller.transform : null);
            Vector3 pos = boatTf != null ? boatTf.position : Vector3.zero;
            float yaw = _motion != null ? _motion.Heading.eulerAngles.y : (boatTf != null ? boatTf.eulerAngles.y : 0f);
            float spd = _controller != null ? _controller.Speed : 0f;
            if (Mathf.Abs(spd) > _maxSpeed) _maxSpeed = Mathf.Abs(spd);

            float turnIn = _controller != null ? _controller.TurnInput : 0f;
            float pitch = _motion != null ? _motion.PitchDeg : 0f;
            float roll = _motion != null ? _motion.RollDeg : 0f;
            int motorOn = _controller != null && _controller.MotorActive ? 1 : 0;
            float motorBat = _controller != null ? _controller.MotorBattery : 0f;
            int hits = _collision != null ? _collision.Hits : 0;

            int platOn = _platform != null && _platform.SendToHardware ? 1 : 0;
            float platP = _platform != null ? _platform.Pitch : 0f;
            float platR = _platform != null ? _platform.Roll : 0f;
            float platDynP = _platform != null ? _platform.DynamicPitch : 0f;
            float platDynR = _platform != null ? _platform.DynamicRoll : 0f;

            int hapAvail = _haptics != null && _haptics.IsAvailable ? 1 : 0;
            int hapDevs = _haptics != null ? _haptics.ConnectedDeviceCount : 0;
            int xrOn = !DesktopLook.Active ? 1 : 0;
            float headYaw = _head != null ? Mathf.DeltaAngle(0f, _head.localEulerAngles.y) : 0f;

            int lTrk = _hands != null && _hands.LeftTracked ? 1 : 0;
            int rTrk = _hands != null && _hands.RightTracked ? 1 : 0;
            int lGrab = _hands != null && _hands.LeftGrabbed ? 1 : 0;
            int rGrab = _hands != null && _hands.RightGrabbed ? 1 : 0;

            int lHeld = _oars != null && _oars.LeftOarHeld ? 1 : 0;
            int rHeld = _oars != null && _oars.RightOarHeld ? 1 : 0;
            int lWat = _oars != null && _oars.LeftOarInWater ? 1 : 0;
            int rWat = _oars != null && _oars.RightOarInWater ? 1 : 0;
            int lBlk = _oars != null && _oars.LeftOarBlocked ? 1 : 0;
            int rBlk = _oars != null && _oars.RightOarBlocked ? 1 : 0;
            int lTouch = _oars != null && _oars.LeftOarTouchingObstacle ? 1 : 0;
            int rTouch = _oars != null && _oars.RightOarTouchingObstacle ? 1 : 0;

            float lGap = ComputeGripGap(_hands != null ? _hands.LeftHandTransform : null, _oars != null ? _oars.LeftPivot : null, -1f);
            float rGap = ComputeGripGap(_hands != null ? _hands.RightHandTransform : null, _oars != null ? _oars.RightPivot : null, +1f);
            float lVisGap = ComputeGripGap(_hands != null ? _hands.LeftVisualTransform : null, _oars != null ? _oars.LeftPivot : null, -1f);
            float rVisGap = ComputeGripGap(_hands != null ? _hands.RightVisualTransform : null, _oars != null ? _oars.RightPivot : null, +1f);

            if (lHeld == 1 && lGap >= 0f) TrackGap(lGap, lVisGap);
            if (rHeld == 1 && rGap >= 0f) TrackGap(rGap, rVisGap);

            float lVelZ = _rowing != null ? _rowing.LastLeftVelZ : 0f;
            float rVelZ = _rowing != null ? _rowing.LastRightVelZ : 0f;
            float lThr = _rowing != null ? _rowing.LastLeftThrust : 0f;
            float rThr = _rowing != null ? _rowing.LastRightThrust : 0f;
            float oarFwd = _rowing != null ? _rowing.LastForwardThrust : 0f;
            float oarTurn = _rowing != null ? _rowing.LastTurnThrust : 0f;
            int pivot = _rowing != null && _rowing.LastPivotInPlace ? 1 : 0;

            string state = _voyage != null ? _voyage.Objective.Replace(',', ';') : "-";
            int menu = GameMenu.IsBlocking ? 1 : 0;

            string line = string.Format(CultureInfo.InvariantCulture,
                "{0:F2},{1:F1},{2},{3},{4:F2},{5:F2},{6:F1},{7:F2},{8:F2},{9:F2},{10:F2},{11},{12:F2},{13}," +
                "{14},{15:F2},{16:F2},{17:F2},{18:F2},{19},{20},{21},{22:F1}," +
                "{23},{24},{25},{26},{27},{28},{29},{30},{31},{32},{33},{34}," +
                "{35:F3},{36:F3},{37:F3},{38:F3},{39:F3},{40:F3},{41:F2},{42:F2},{43:F2},{44:F2},{45}",
                elapsed, fps, state, menu, pos.x, pos.z, yaw, spd, turnIn, pitch, roll, motorOn, motorBat, hits,
                platOn, platP, platR, platDynP, platDynR, hapAvail, hapDevs, xrOn, headYaw,
                lTrk, rTrk, lGrab, rGrab, lHeld, rHeld, lWat, rWat, lBlk, rBlk, lTouch, rTouch,
                lGap, rGap, lVisGap, rVisGap, lVelZ, rVelZ, lThr, rThr, oarFwd, oarTurn, pivot);

            lock (_logLock)
            {
                _csvWriter?.WriteLine(line);
            }
        }

        private void TrackGap(float rawGap, float visGap)
        {
            _heldGapSamples++;
            if (rawGap > _maxRawGap) _maxRawGap = rawGap;
            if (rawGap < _minRawGap) _minRawGap = rawGap;
            if (visGap >= 0f)
            {
                if (visGap > _maxVisGap) _maxVisGap = visGap;
                if (visGap < _minVisGap) _minVisGap = visGap;
            }
        }

        private static float ComputeGripGap(Transform handOrVisual, Transform pivot, float side)
        {
            if (handOrVisual == null || pivot == null) return -1f;
            Vector3 grip = pivot.TransformPoint(new Vector3(-side * 0.35f, 0f, 0f));
            return Vector3.Distance(handOrVisual.position, grip);
        }

        private void OnUnityLog(string condition, string stackTrace, LogType type)
        {
            if (type != LogType.Error && type != LogType.Assert && type != LogType.Exception) return;
            _errorCount++;
            double t = _stopwatch != null ? _stopwatch.Elapsed.TotalSeconds : 0.0;
            lock (_logLock)
            {
                if (_disposed || _eventsWriter == null) return;
                _eventsWriter.WriteLine(string.Format(CultureInfo.InvariantCulture, "[{0,7:F2}s] [{1}] {2}", t, type, condition));
                if (!string.IsNullOrEmpty(stackTrace))
                {
                    _eventsWriter.WriteLine(stackTrace.TrimEnd());
                }
                _eventsWriter.Flush();
            }
        }

        private void LogEvent(string msg)
        {
            double t = _stopwatch != null ? _stopwatch.Elapsed.TotalSeconds : 0.0;
            lock (_logLock)
            {
                if (_disposed || _eventsWriter == null) return;
                _eventsWriter.WriteLine(string.Format(CultureInfo.InvariantCulture, "[{0,7:F2}s] {1}", t, msg));
            }
        }

        private void FlushAll()
        {
            lock (_logLock)
            {
                if (_disposed) return;
                _eventsWriter?.Flush();
                _csvWriter?.Flush();
            }
        }

        private void CloseLogs()
        {
            lock (_logLock)
            {
                if (_disposed) return;
                _disposed = true;
                if (_eventsWriter != null)
                {
                    double dur = _stopwatch != null ? _stopwatch.Elapsed.TotalSeconds : 0.0;
                    double avgFps = _fpsSamples > 0 ? _fpsSum / _fpsSamples : 0.0;
                    _eventsWriter.WriteLine("=== SESSION END ===");
                    _eventsWriter.WriteLine(
                        string.Format(CultureInfo.InvariantCulture,
                            "Duration={0:F1}s | AvgFPS={1:F1} MinFPS={2:F1} | Errors={3} | Hits={4} | MaxSpeed={5:F2}",
                            dur, avgFps, _minFps > 900f ? 0f : _minFps, _errorCount,
                            _collision != null ? _collision.Hits : _lastHits, _maxSpeed));
                    if (_heldGapSamples > 0)
                    {
                        _eventsWriter.WriteLine(
                            string.Format(CultureInfo.InvariantCulture,
                                "HeldGripGap raw=[{0:F3}..{1:F3}]m visual=[{2:F3}..{3:F3}]m samples={4}",
                                _minRawGap, _maxRawGap, _minVisGap, _maxVisGap, _heldGapSamples));
                    }
                    _eventsWriter.Flush();
                }
                CloseWritersRaw();
            }
        }

        private void CloseWritersRaw()
        {
            try { _eventsWriter?.Dispose(); } catch { }
            try { _csvWriter?.Dispose(); } catch { }
            _eventsWriter = null;
            _csvWriter = null;
        }
    }
}
