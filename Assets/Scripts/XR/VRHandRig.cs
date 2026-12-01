using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace Ferry.XR
{
    // Отслеживает контроллеры/руки в VR и показывает стилизованные кисти в лодке.
    public sealed class VRHandRig : MonoBehaviour
    {
        [SerializeField] private Transform cameraOffset;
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
            _left.Init(this, cameraOffset, XRNode.LeftHand, false, skinMaterial, sleeveMaterial);
            _right.Init(this, cameraOffset, XRNode.RightHand, true, skinMaterial, sleeveMaterial);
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

            _left.UpdatePose();
            _right.UpdatePose();
            AnyHandTracked = _left.Tracked || _right.Tracked;
        }

        public void SendHaptic(bool rightHand, float amplitude, float duration)
        {
            var device = InputDevices.GetDeviceAtXRNode(rightHand ? XRNode.RightHand : XRNode.LeftHand);
            if (device.isValid && device.TryGetHapticCapabilities(out HapticCapabilities caps) && caps.supportsImpulse)
            {
                device.SendHapticImpulse(0, amplitude, duration);
            }
        }

        private sealed class HandState
        {
            private XRNode _node;
            private bool _isRight;
            private Transform _fingersPivot;
            private InputAction _posAction;
            private InputAction _rotAction;
            private InputAction _trackedAction;
            private InputAction _gripAction;
            private InputAction _triggerAction;
            private bool _hasPose;

            public Transform Root { get; private set; }
            public bool Tracked { get; private set; }
            public bool Grabbed { get; private set; }
            public float GrabValue { get; private set; }
            public Vector3 LocalPos { get; private set; }

            public void Init(VRHandRig owner, Transform parent, XRNode node, bool isRight, Material skinMat, Material sleeveMat)
            {
                _node = node;
                _isRight = isRight;
                string tag = isRight ? "RightHand" : "LeftHand";

                var rootGo = new GameObject(isRight ? "RightHand" : "LeftHand");
                Root = rootGo.transform;
                Root.SetParent(parent, false);
                LocalPos = new Vector3(isRight ? 0.28f : -0.28f, -0.35f, 0.35f);
                Root.localPosition = LocalPos;
                Root.localRotation = Quaternion.identity;

                CreatePart("Sleeve", Root, new Vector3(0f, -0.01f, -0.08f), new Vector3(0.068f, 0.056f, 0.09f), sleeveMat);
                CreatePart("Palm", Root, new Vector3(0f, 0f, -0.01f), new Vector3(0.072f, 0.032f, 0.085f), skinMat);
                float thumbSign = isRight ? -1f : 1f;
                var thumb = CreatePart("Thumb", Root, new Vector3(thumbSign * 0.044f, 0.004f, 0.01f), new Vector3(0.022f, 0.022f, 0.05f), skinMat);
                thumb.localRotation = Quaternion.Euler(0f, thumbSign * 26f, 0f);

                var pivotGo = new GameObject("FingersPivot");
                _fingersPivot = pivotGo.transform;
                _fingersPivot.SetParent(Root, false);
                _fingersPivot.localPosition = new Vector3(0f, 0.002f, 0.032f);
                CreatePart("Fingers", _fingersPivot, new Vector3(0f, 0f, 0.032f), new Vector3(0.068f, 0.024f, 0.065f), skinMat);

                _posAction = new InputAction(tag + "Pos", InputActionType.Value);
                _posAction.AddBinding($"<XRController>{{{tag}}}/devicePosition");
                _posAction.AddBinding($"<XRController>{{{tag}}}/pointerPosition");
                _posAction.AddBinding($"<XRController>{{{tag}}}/aimPosition");

                _rotAction = new InputAction(tag + "Rot", InputActionType.Value);
                _rotAction.AddBinding($"<XRController>{{{tag}}}/deviceRotation");
                _rotAction.AddBinding($"<XRController>{{{tag}}}/pointerRotation");
                _rotAction.AddBinding($"<XRController>{{{tag}}}/aimRotation");

                _trackedAction = new InputAction(tag + "Tracked", InputActionType.Button);
                _trackedAction.AddBinding($"<XRController>{{{tag}}}/isTracked");

                _gripAction = new InputAction(tag + "Grip", InputActionType.Value);
                _gripAction.AddBinding($"<XRController>{{{tag}}}/grip");
                _gripAction.AddBinding($"<XRController>{{{tag}}}/gripPressed");

                _triggerAction = new InputAction(tag + "Trigger", InputActionType.Value);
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
                _trackedAction?.Enable();
                _gripAction?.Enable();
                _triggerAction?.Enable();
            }

            public void Disable()
            {
                _posAction?.Disable();
                _rotAction?.Disable();
                _trackedAction?.Disable();
                _gripAction?.Disable();
                _triggerAction?.Disable();
            }

            public void Dispose()
            {
                _posAction?.Dispose();
                _rotAction?.Dispose();
                _trackedAction?.Dispose();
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

            public void UpdatePose()
            {
                if (Root == null) return;
                if (!Root.gameObject.activeSelf) Root.gameObject.SetActive(true);

                Vector3 pos = _posAction.ReadValue<Vector3>();
                Quaternion rot = _rotAction.ReadValue<Quaternion>();
                bool sysTracked = _trackedAction.IsPressed() || pos.sqrMagnitude > 0.0001f;
                float grip = _gripAction.ReadValue<float>();
                float trig = _triggerAction.ReadValue<float>();

                var xrDev = InputDevices.GetDeviceAtXRNode(_node);
                if (xrDev.isValid)
                {
                    if (!sysTracked &&
                        xrDev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.devicePosition, out Vector3 xrPos) &&
                        xrPos.sqrMagnitude > 0.0001f)
                    {
                        pos = xrPos;
                        if (xrDev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.deviceRotation, out Quaternion xrRot))
                        {
                            rot = xrRot;
                        }
                        sysTracked = true;
                    }
                    if (grip < 0.01f && xrDev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.grip, out float xrGrip))
                    {
                        grip = xrGrip;
                    }
                    if (trig < 0.01f && xrDev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.trigger, out float xrTrig))
                    {
                        trig = xrTrig;
                    }
                }

                Tracked = sysTracked;
                if (sysTracked)
                {
                    _hasPose = true;
                    LocalPos = pos;
                    Root.localPosition = pos;
                    if (rot.x != 0f || rot.y != 0f || rot.z != 0f || rot.w != 0f)
                    {
                        Root.localRotation = rot;
                    }
                }
                else if (!_hasPose)
                {
                    LocalPos = new Vector3(_isRight ? 0.28f : -0.28f, -0.35f, 0.35f);
                    Root.localPosition = LocalPos;
                    Root.localRotation = Quaternion.identity;
                }

                GrabValue = Mathf.Clamp01(Mathf.Max(grip, trig));
                Grabbed = GrabValue >= 0.35f;

                if (_fingersPivot != null)
                {
                    _fingersPivot.localRotation = Quaternion.Euler(GrabValue * 58f, 0f, 0f);
                }
            }
        }
    }
}
