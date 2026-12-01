using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;

namespace Ferry.XR
{
    // Отслеживает кисти в VR через TrackedPoseDriver и XR.InputDevices.
    public sealed class VRHandRig : MonoBehaviour
    {
        [SerializeField] private Transform cameraOffset;
        [SerializeField] private GameObject handModelPrefab;
        [SerializeField] private Material skinMaterial;
        [SerializeField] private Material sleeveMaterial;

        public static bool AnyHandTracked { get; private set; }

        public Transform LeftHandTransform => _left.Root;
        public Transform RightHandTransform => _right.Root;
        public bool LeftTracked => _left.Tracked;
        public bool RightTracked => _right.Tracked;
        public bool LeftGrabbed => _left.Grabbed;
        public bool RightGrabbed => _right.Grabbed;
        public float LeftGrabValue => _left.GrabValue;
        public float RightGrabValue => _right.GrabValue;
        public Vector3 LeftLocalPos => _left.LocalPos;
        public Vector3 RightLocalPos => _right.LocalPos;

        public string DiagnosticsText
        {
            get
            {
                if (DesktopLook.Active) return "VR руки: режим ПК (шлем не активен)";
                var xrDevs = new List<string>();
                var list = new List<UnityEngine.XR.InputDevice>();
                InputDevices.GetDevices(list);
                for (int i = 0; i < list.Count; i++)
                {
                    if ((list[i].characteristics & InputDeviceCharacteristics.Controller) != 0)
                        xrDevs.Add(list[i].name);
                }
                string devInfo = xrDevs.Count > 0 ? string.Join(", ", xrDevs) : "нет XR-устройств";
                return $"VR: L={(_left.Tracked ? _left.LocalPos.ToString("F2") : "нет")} R={(_right.Tracked ? _right.LocalPos.ToString("F2") : "нет")}\nУстр: {devInfo}";
            }
        }

        private readonly HandState _left = new HandState();
        private readonly HandState _right = new HandState();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => AnyHandTracked = false;

        private void Awake()
        {
            if (cameraOffset == null)
            {
                cameraOffset = transform.Find("Camera Offset") ?? transform;
            }
            _left.Init(cameraOffset, XRNode.LeftHand, false, skinMaterial, sleeveMaterial, handModelPrefab);
            _right.Init(cameraOffset, XRNode.RightHand, true, skinMaterial, sleeveMaterial, handModelPrefab);
        }

        private void OnEnable()
        {
            _left.Enable();
            _right.Enable();
            Application.onBeforeRender += OnBeforeRender;
        }

        private void OnDisable()
        {
            Application.onBeforeRender -= OnBeforeRender;
            _left.Disable();
            _right.Disable();
            AnyHandTracked = false;
        }

        private void OnDestroy()
        {
            _left.Dispose();
            _right.Dispose();
            AnyHandTracked = false;
        }

        private void Update() => UpdateHands();

        private void OnBeforeRender() => UpdateHands();

        private void UpdateHands()
        {
            if (DesktopLook.Active)
            {
                _left.Hide();
                _right.Hide();
                AnyHandTracked = false;
                return;
            }

            _left.UpdateState();
            _right.UpdateState();
            AnyHandTracked = _left.Tracked || _right.Tracked;
        }

        public void SendHaptic(bool rightHand, float amplitude, float duration)
        {
            var chars = InputDeviceCharacteristics.HeldInHand |
                (rightHand ? InputDeviceCharacteristics.Right : InputDeviceCharacteristics.Left);
            var devices = new List<UnityEngine.XR.InputDevice>();
            InputDevices.GetDevicesWithCharacteristics(chars, devices);
            if (devices.Count == 0)
            {
                devices.Add(InputDevices.GetDeviceAtXRNode(rightHand ? XRNode.RightHand : XRNode.LeftHand));
            }
            for (int i = 0; i < devices.Count; i++)
            {
                if (devices[i].isValid && devices[i].TryGetHapticCapabilities(out HapticCapabilities caps) && caps.supportsImpulse)
                {
                    devices[i].SendHapticImpulse(0, amplitude, duration);
                }
            }
        }

        private sealed class HandState
        {
            private XRNode _node;
            private bool _isRight;
            private Vector3 _restingPos;
            private Transform _fingersPivot;
            private Quaternion _fingersBaseRot = Quaternion.identity;
            private TrackedPoseDriver _driver;
            private InputAction _posAction;
            private InputAction _rotAction;
            private InputAction _gripAction;
            private InputAction _triggerAction;
            private readonly List<UnityEngine.XR.InputDevice> _foundDevices = new List<UnityEngine.XR.InputDevice>();

            public Transform Root { get; private set; }
            public bool Tracked { get; private set; }
            public bool Grabbed { get; private set; }
            public float GrabValue { get; private set; }
            public Vector3 LocalPos { get; private set; }

            public void Init(Transform parent, XRNode node, bool isRight, Material skinMat, Material sleeveMat, GameObject modelPrefab)
            {
                _node = node;
                _isRight = isRight;
                string tag = isRight ? "RightHand" : "LeftHand";
                string modelName = isRight ? "Hand_R" : "Hand_L";
                _restingPos = new Vector3(isRight ? 0.28f : -0.28f, -0.35f, 0.35f);

                var rootGo = new GameObject(tag);
                Root = rootGo.transform;
                Root.SetParent(parent, false);
                LocalPos = _restingPos;
                Root.localPosition = _restingPos;
                Root.localRotation = Quaternion.identity;

                bool builtFromPrefab = false;
                if (modelPrefab != null)
                {
                    Transform src = modelPrefab.transform.Find(modelName) ?? modelPrefab.transform.Find(tag);
                    if (src != null)
                    {
                        GameObject meshCopy = Object.Instantiate(src.gameObject, Root, false);
                        meshCopy.name = modelName;
                        meshCopy.transform.localPosition = Vector3.zero;
                        meshCopy.transform.localRotation = Quaternion.identity;
                        meshCopy.transform.localScale = Vector3.one;
                        foreach (Collider col in meshCopy.GetComponentsInChildren<Collider>(true))
                        {
                            Object.Destroy(col);
                        }
                        foreach (Transform t in meshCopy.GetComponentsInChildren<Transform>(true))
                        {
                            if (t.name.StartsWith("FingersPivot"))
                            {
                                _fingersPivot = t;
                                _fingersBaseRot = t.localRotation;
                                break;
                            }
                        }
                        builtFromPrefab = true;
                    }
                }

                if (!builtFromPrefab)
                {
                    CreatePart("Sleeve", Root, new Vector3(0f, -0.01f, -0.09f), new Vector3(0.075f, 0.060f, 0.10f), sleeveMat);
                    CreatePart("Palm", Root, new Vector3(0f, 0f, -0.01f), new Vector3(0.085f, 0.036f, 0.095f), skinMat);
                    float thumbSign = isRight ? -1f : 1f;
                    var thumb = CreatePart("Thumb", Root, new Vector3(thumbSign * 0.050f, 0.005f, 0.012f), new Vector3(0.025f, 0.025f, 0.056f), skinMat);
                    thumb.localRotation = Quaternion.Euler(0f, thumbSign * 26f, 0f);

                    var pivotGo = new GameObject("FingersPivot");
                    _fingersPivot = pivotGo.transform;
                    _fingersPivot.SetParent(Root, false);
                    _fingersPivot.localPosition = new Vector3(0f, 0.002f, 0.036f);
                    _fingersBaseRot = Quaternion.identity;
                    CreatePart("Fingers", _fingersPivot, new Vector3(0f, 0f, 0.036f), new Vector3(0.080f, 0.028f, 0.075f), skinMat);
                }

                _posAction = new InputAction(tag + "Pos", InputActionType.PassThrough, expectedControlType: "Vector3");
                _posAction.AddBinding($"<XRController>{{{tag}}}/devicePosition");
                _posAction.AddBinding($"<XRController>{{{tag}}}/pointerPosition");
                _posAction.AddBinding($"<XRController>{{{tag}}}/aimPosition");
                _posAction.AddBinding($"<OculusTouchController>{{{tag}}}/devicePosition");
                _posAction.AddBinding($"<MetaQuestTouchPlusController>{{{tag}}}/devicePosition");

                _rotAction = new InputAction(tag + "Rot", InputActionType.PassThrough, expectedControlType: "Quaternion");
                _rotAction.AddBinding($"<XRController>{{{tag}}}/deviceRotation");
                _rotAction.AddBinding($"<XRController>{{{tag}}}/pointerRotation");
                _rotAction.AddBinding($"<XRController>{{{tag}}}/aimRotation");
                _rotAction.AddBinding($"<OculusTouchController>{{{tag}}}/deviceRotation");
                _rotAction.AddBinding($"<MetaQuestTouchPlusController>{{{tag}}}/deviceRotation");

                _driver = rootGo.AddComponent<TrackedPoseDriver>();
                _driver.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
                _driver.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
                _driver.ignoreTrackingState = true;
                _driver.positionInput = new InputActionProperty(_posAction);
                _driver.rotationInput = new InputActionProperty(_rotAction);

                _gripAction = new InputAction(tag + "Grip", InputActionType.PassThrough, expectedControlType: "Axis");
                _gripAction.AddBinding($"<XRController>{{{tag}}}/grip");
                _gripAction.AddBinding($"<XRController>{{{tag}}}/gripPressed");

                _triggerAction = new InputAction(tag + "Trigger", InputActionType.PassThrough, expectedControlType: "Axis");
                _triggerAction.AddBinding($"<XRController>{{{tag}}}/trigger");
                _triggerAction.AddBinding($"<XRController>{{{tag}}}/triggerPressed");
            }

            private static Transform CreatePart(string partName, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = partName;
                Object.Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(parent, false);
                go.transform.localPosition = localPos;
                go.transform.localScale = localScale;
                if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
                return go.transform;
            }

            public void Enable()
            {
                _posAction?.Enable();
                _rotAction?.Enable();
                _gripAction?.Enable();
                _triggerAction?.Enable();
                if (_driver != null) _driver.enabled = true;
            }

            public void Disable()
            {
                if (_driver != null) _driver.enabled = false;
                _posAction?.Disable();
                _rotAction?.Disable();
                _gripAction?.Disable();
                _triggerAction?.Disable();
            }

            public void Dispose()
            {
                _posAction?.Dispose();
                _rotAction?.Dispose();
                _gripAction?.Dispose();
                _triggerAction?.Dispose();
            }

            public void Hide()
            {
                Tracked = false;
                Grabbed = false;
                GrabValue = 0f;
                if (Root != null && Root.gameObject.activeSelf)
                {
                    Root.gameObject.SetActive(false);
                }
            }

            public void UpdateState()
            {
                if (Root == null) return;
                if (!Root.gameObject.activeSelf) Root.gameObject.SetActive(true);

                // Если TrackedPoseDriver ещё не сдвинул кисть с дефолтной точки, берём позу из XR.InputDevices.
                Vector3 driverPos = Root.localPosition;
                bool driverMoved = (driverPos - _restingPos).sqrMagnitude > 0.00001f && driverPos.sqrMagnitude > 0.0001f;

                float grip = _gripAction.ReadValue<float>();
                float trig = _triggerAction.ReadValue<float>();
                bool xrTracked = driverMoved;

                var dev = FindXrHand();
                if (dev.isValid)
                {
                    if (!driverMoved &&
                        dev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.devicePosition, out Vector3 xrPos) &&
                        xrPos.sqrMagnitude > 0.0001f)
                    {
                        Root.localPosition = xrPos;
                        if (dev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.deviceRotation, out Quaternion xrRot))
                        {
                            Root.localRotation = xrRot;
                        }
                        xrTracked = true;
                    }
                    if (grip < 0.01f && dev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.grip, out float xrGrip))
                    {
                        grip = xrGrip;
                    }
                    if (trig < 0.01f && dev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.trigger, out float xrTrig))
                    {
                        trig = xrTrig;
                    }
                }

                Tracked = xrTracked;
                LocalPos = Root.localPosition;

                GrabValue = Mathf.Clamp01(Mathf.Max(grip, trig));
                Grabbed = GrabValue >= 0.30f;

                if (_fingersPivot != null)
                {
                    _fingersPivot.localRotation = _fingersBaseRot * Quaternion.Euler(GrabValue * 58f, 0f, 0f);
                }
            }

            private UnityEngine.XR.InputDevice FindXrHand()
            {
                var d = InputDevices.GetDeviceAtXRNode(_node);
                if (d.isValid) return d;

                var chars = InputDeviceCharacteristics.HeldInHand |
                    (_isRight ? InputDeviceCharacteristics.Right : InputDeviceCharacteristics.Left);
                _foundDevices.Clear();
                InputDevices.GetDevicesWithCharacteristics(chars, _foundDevices);
                return _foundDevices.Count > 0 ? _foundDevices[0] : default;
            }
        }
    }
}
