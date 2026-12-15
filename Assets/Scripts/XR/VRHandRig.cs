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
        public Transform LeftVisualTransform => _left.Visual;
        public Transform RightVisualTransform => _right.Visual;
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

        // Awake создаёт и настраивает оба 3D-манипулятора кистей (левый и правый) до первого Start.
        private void Awake()
        {
            if (cameraOffset == null)
            {
                cameraOffset = transform.Find("Camera Offset") ?? transform;
            }
            _left.Init(cameraOffset, XRNode.LeftHand, false, skinMaterial, sleeveMaterial, handModelPrefab);
            _right.Init(cameraOffset, XRNode.RightHand, true, skinMaterial, sleeveMaterial, handModelPrefab);
        }

        // OnEnable/OnDisable подписывают обновление кистей на событие перед самым рендером кадра, чтобы руки не отставали от вёсел.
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

        private const float GripOffsetY = -0.044f;
        private const float GripOffsetZ = -0.030f;
        private const float GripMcpDeg = 42f;
        private const float GripPipDeg = 92f;

        public void SetOarGrip(bool rightHand, Transform pivot, Vector3 localGripPos, float side, float dt)
        {
            (rightHand ? _right : _left).SetAttachment(pivot, localGripPos, side, dt);
        }

        private sealed class HandState
        {
            private bool _isRight;
            private XRNode _node;
            private Vector3 _restingPos;
            private readonly Transform[] _fingerBase = new Transform[4];
            private readonly Transform[] _fingerTip = new Transform[4];
            private readonly Quaternion[] _fingerBaseRest = new Quaternion[4];
            private readonly Quaternion[] _fingerTipRest = new Quaternion[4];
            private Transform _thumbBase;
            private Transform _thumbTip;
            private Quaternion _thumbBaseRest = Quaternion.identity;
            private Quaternion _thumbTipRest = Quaternion.identity;
            private TrackedPoseDriver _driver;
            private readonly List<Material> _runtimeMats = new List<Material>();
            private InputAction _posAction;
            private InputAction _rotAction;
            private InputAction _gripAction;
            private InputAction _triggerAction;
            private readonly List<UnityEngine.XR.InputDevice> _foundDevices = new List<UnityEngine.XR.InputDevice>();
            private Transform _rigOrigin;
            private Transform _visual;
            private Vector3 _visualRestPos;
            private Quaternion _visualRestRot = Quaternion.identity;
            private Vector3 _palmLocalOffset = new Vector3(0f, -0.038f, 0.085f);
            private Transform _attachPivot;
            private Transform _lastAttachPivot;
            private Vector3 _attachLocalPos;
            private float _attachSide = 1f;
            private float _attachBlend;

            public Transform Root { get; private set; }
            public Transform Visual => _visual;
            public bool Tracked { get; private set; }
            public bool Grabbed { get; private set; }
            public float GrabValue { get; private set; }
            public Vector3 LocalPos { get; private set; }

            public void Init(Transform parent, XRNode node, bool isRight, Material skinMat, Material sleeveMat, GameObject modelPrefab)
            {
                if (Root != null)
                {
                    if (Application.isPlaying) Object.Destroy(Root.gameObject);
                    else Object.DestroyImmediate(Root.gameObject);
                }
                _node = node;
                _isRight = isRight;
                _rigOrigin = parent != null && parent.parent != null ? parent.parent : parent;
                string tag = isRight ? "RightHand" : "LeftHand";
                string modelName = isRight ? "Hand_R" : "Hand_L";
                _restingPos = new Vector3(isRight ? 0.28f : -0.28f, -0.35f, 0.35f);

                var rootGo = new GameObject(tag);
                Root = rootGo.transform;
                Root.SetParent(parent, false);
                LocalPos = _restingPos;
                Root.localPosition = _restingPos;
                Root.localRotation = Quaternion.identity;

                if (modelPrefab != null)
                {
                    Transform src = modelPrefab.transform.Find(modelName) ?? modelPrefab.transform.Find(tag);
                    Transform srcSkinned = modelPrefab.transform.Find(modelName + "_Mesh");
                    if (src != null)
                    {
                        GameObject meshCopy;
                        Quaternion gripAlign = Quaternion.Euler(38f, 0f, isRight ? -90f : 90f);
                        if (srcSkinned != null)
                        {
                            meshCopy = new GameObject(modelName);
                            meshCopy.transform.SetParent(Root, false);
                            meshCopy.transform.localPosition = Vector3.zero;
                            meshCopy.transform.localRotation = gripAlign;
                            meshCopy.transform.localScale = Vector3.one;

                            GameObject armCopy = Object.Instantiate(src.gameObject, meshCopy.transform, false);
                            armCopy.name = src.name;
                            armCopy.transform.localPosition = Vector3.zero;
                            armCopy.transform.localRotation = src.localRotation;
                            armCopy.transform.localScale = src.localScale;

                            var boneMap = new Dictionary<string, Transform>();
                            foreach (Transform bt in armCopy.GetComponentsInChildren<Transform>(true))
                            {
                                if (!boneMap.ContainsKey(bt.name))
                                {
                                    boneMap.Add(bt.name, bt);
                                }
                            }

                            GameObject skinnedCopy = Object.Instantiate(srcSkinned.gameObject, meshCopy.transform, false);
                            skinnedCopy.name = srcSkinned.name;
                            skinnedCopy.transform.localPosition = Vector3.zero;
                            skinnedCopy.transform.localRotation = srcSkinned.localRotation;
                            skinnedCopy.transform.localScale = srcSkinned.localScale;

                            foreach (SkinnedMeshRenderer smr in skinnedCopy.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                            {
                                if (smr.rootBone != null && boneMap.TryGetValue(smr.rootBone.name, out Transform newRoot))
                                {
                                    smr.rootBone = newRoot;
                                }
                                Transform[] oldBones = smr.bones;
                                Transform[] newBones = new Transform[oldBones.Length];
                                for (int bi = 0; bi < oldBones.Length; bi++)
                                {
                                    Transform ob = oldBones[bi];
                                    newBones[bi] = (ob != null && boneMap.TryGetValue(ob.name, out Transform nb)) ? nb : ob;
                                }
                                smr.bones = newBones;
                            }
                        }
                        else
                        {
                            meshCopy = Object.Instantiate(src.gameObject, Root, false);
                            meshCopy.name = modelName;
                            meshCopy.transform.localPosition = Vector3.zero;
                            meshCopy.transform.localRotation = gripAlign * src.localRotation;
                            meshCopy.transform.localScale = src.localScale;
                        }
                        foreach (Collider col in meshCopy.GetComponentsInChildren<Collider>(true))
                        {
                            Object.Destroy(col);
                        }

                        foreach (Renderer r in meshCopy.GetComponentsInChildren<Renderer>(true))
                        {
                            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                            r.receiveShadows = false;
                            if (r is SkinnedMeshRenderer smr)
                            {
                                smr.updateWhenOffscreen = true;
                            }
                            Material[] mats = r.materials;
                            for (int mi = 0; mi < mats.Length; mi++)
                            {
                                Material mat = mats[mi];
                                if (mat == null) continue;
                                string mn = mat.name;
                                Color em = mn.IndexOf("Cloak", System.StringComparison.OrdinalIgnoreCase) >= 0
                                    ? new Color(0.026f, 0.030f, 0.038f, 1f)
                                    : mn.IndexOf("Glove", System.StringComparison.OrdinalIgnoreCase) >= 0
                                    ? new Color(0.038f, 0.030f, 0.022f, 1f)
                                    : new Color(0.130f, 0.105f, 0.088f, 1f);
                                mat.EnableKeyword("_EMISSION");
                                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                                mat.SetColor("_EmissionColor", em);
                                _runtimeMats.Add(mat);
                            }
                            r.materials = mats;
                        }

                        string[] fingerNames = { "Index", "Middle", "Ring", "Pinky" };
                        foreach (Transform t in meshCopy.GetComponentsInChildren<Transform>(true))
                        {
                            string tn = t.name;
                            for (int i = 0; i < 4; i++)
                            {
                                string mcp = fingerNames[i] + "_MCP";
                                string pip = fingerNames[i] + "_PIP";
                                if (tn == mcp || tn.EndsWith("_" + mcp))
                                {
                                    _fingerBase[i] = t;
                                    _fingerBaseRest[i] = t.localRotation;
                                }
                                else if (tn == pip || tn.EndsWith("_" + pip))
                                {
                                    _fingerTip[i] = t;
                                    _fingerTipRest[i] = t.localRotation;
                                }
                            }
                            if (tn == "Thumb_MCP" || tn.EndsWith("_Thumb_MCP"))
                            {
                                _thumbBase = t;
                                _thumbBaseRest = t.localRotation;
                            }
                            else if (tn == "Thumb_PIP" || tn.EndsWith("_Thumb_PIP"))
                            {
                                _thumbTip = t;
                                _thumbTipRest = t.localRotation;
                            }
                        }
                        _visual = meshCopy.transform;
                        _visualRestPos = _visual.localPosition;
                        _visualRestRot = _visual.localRotation;
                        if (_fingerBase[1] != null || _fingerBase[2] != null)
                        {
                            Transform refKnuckle = _fingerBase[1] != null ? _fingerBase[1] : _fingerBase[2];
                            Vector3 knuckleLocal = _visual.InverseTransformPoint(refKnuckle.position);
                            // Центр хвата в локальных координатах _visual: по центру кисти (X=0), под ладонью и перед запястьем с зазором под радиус 2.1 см.
                            _palmLocalOffset = new Vector3(0f, knuckleLocal.y + GripOffsetY, knuckleLocal.z + GripOffsetZ);
                        }
                    }
                }

                _posAction = new InputAction(tag + "Pos", InputActionType.PassThrough, expectedControlType: "Vector3");
                _posAction.AddBinding($"<XRController>{{{tag}}}/devicePosition");
                _posAction.AddBinding($"<OculusTouchController>{{{tag}}}/devicePosition");
                _posAction.AddBinding($"<MetaQuestTouchPlusController>{{{tag}}}/devicePosition");

                _rotAction = new InputAction(tag + "Rot", InputActionType.PassThrough, expectedControlType: "Quaternion");
                _rotAction.AddBinding($"<XRController>{{{tag}}}/deviceRotation");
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
                _gripAction.AddBinding($"<OculusTouchController>{{{tag}}}/grip");
                _gripAction.AddBinding($"<OculusTouchController>{{{tag}}}/gripPressed");
                _gripAction.AddBinding($"<MetaQuestTouchPlusController>{{{tag}}}/grip");
                _gripAction.AddBinding($"<MetaQuestTouchPlusController>{{{tag}}}/gripPressed");

                _triggerAction = new InputAction(tag + "Trigger", InputActionType.PassThrough, expectedControlType: "Axis");
                _triggerAction.AddBinding($"<XRController>{{{tag}}}/trigger");
                _triggerAction.AddBinding($"<XRController>{{{tag}}}/triggerPressed");
                _triggerAction.AddBinding($"<OculusTouchController>{{{tag}}}/trigger");
                _triggerAction.AddBinding($"<OculusTouchController>{{{tag}}}/triggerPressed");
                _triggerAction.AddBinding($"<MetaQuestTouchPlusController>{{{tag}}}/trigger");
                _triggerAction.AddBinding($"<MetaQuestTouchPlusController>{{{tag}}}/triggerPressed");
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
                for (int i = 0; i < _runtimeMats.Count; i++)
                {
                    if (_runtimeMats[i] != null) Object.Destroy(_runtimeMats[i]);
                }
                _runtimeMats.Clear();
            }

            public void Hide()
            {
                Tracked = false;
                Grabbed = false;
                GrabValue = 0f;
                _attachPivot = null;
                _lastAttachPivot = null;
                _attachBlend = 0f;
                ApplyAttachment();
                if (Root != null && Root.gameObject.activeSelf)
                {
                    Root.gameObject.SetActive(false);
                }
            }

            public void SetAttachment(Transform pivot, Vector3 localGripPos, float side, float dt)
            {
                _attachPivot = pivot;
                if (pivot != null)
                {
                    _lastAttachPivot = pivot;
                    _attachLocalPos = localGripPos;
                    _attachSide = side;
                }
                if (pivot == null && dt <= 0f)
                {
                    _attachBlend = 0f;
                    _lastAttachPivot = null;
                }
                else
                {
                    float target = pivot != null ? 1f : 0f;
                    float rate = pivot != null ? 18f : 14f;
                    _attachBlend = Mathf.MoveTowards(_attachBlend, target, dt * rate);
                    if (_attachBlend <= 0.001f)
                    {
                        _lastAttachPivot = null;
                    }
                }
                ApplyAttachment();
            }

            // При хвате весла плавно примагничиваем визуальную кисть к рукояти (Vector3.Lerp / Quaternion.Slerp).
            public void ApplyAttachment()
            {
                if (_visual == null || Root == null) return;
                Transform activePivot = _attachPivot != null ? _attachPivot : _lastAttachPivot;
                if (activePivot != null && _attachBlend > 0.001f)
                {
                    Vector3 freePos = Root.TransformPoint(_visualRestPos);
                    Quaternion freeRot = Root.rotation * _visualRestRot;

                    // Перпендикулярный рукояти базис + наклон запястья в сторону плеча игрока, чтобы стержень не резал кисть по диагонали.
                    Vector3 gripCenter = activePivot.TransformPoint(_attachLocalPos);
                    Vector3 shaftOutboard = activePivot.TransformDirection(new Vector3(_attachSide, 0f, 0f)).normalized;
                    Vector3 barRight = _attachSide > 0f ? shaftOutboard : -shaftOutboard;
                    Vector3 upRef = activePivot.parent != null ? activePivot.parent.up : Vector3.up;
                    Vector3 boatFwd = activePivot.parent != null ? activePivot.parent.forward : Vector3.forward;

                    Vector3 handUpBase = Vector3.ProjectOnPlane(upRef, barRight);
                    if (handUpBase.sqrMagnitude < 1e-4f) handUpBase = Vector3.up;
                    else handUpBase.Normalize();
                    Vector3 handFwdBase = Vector3.Cross(barRight, handUpBase).normalized;
                    if (Vector3.Dot(handFwdBase, boatFwd) < 0f)
                    {
                        handFwdBase = -handFwdBase;
                        handUpBase = Vector3.Cross(handFwdBase, barRight).normalized;
                    }

                    Transform torsoFrame = _rigOrigin != null ? _rigOrigin : activePivot.parent;
                    Vector3 shoulderWorld = torsoFrame != null
                        ? torsoFrame.TransformPoint(new Vector3(_isRight ? 0.22f : -0.22f, 0.70f, -0.08f))
                        : gripCenter - boatFwd * 0.45f;

                    Vector3 backFromBar = Vector3.ProjectOnPlane(shoulderWorld - gripCenter, barRight);
                    float pitchDeg = 12f;
                    if (backFromBar.sqrMagnitude > 1e-4f)
                    {
                        pitchDeg = Mathf.Clamp(Vector3.SignedAngle(-handFwdBase, backFromBar.normalized, barRight), -25f, 35f);
                    }

                    Quaternion gripBasis = Quaternion.LookRotation(handFwdBase, handUpBase);
                    Quaternion targetRot = Quaternion.AngleAxis(pitchDeg, barRight) * gripBasis;

                    Vector3 targetPos = gripCenter - targetRot * _palmLocalOffset;

                    float t = Mathf.SmoothStep(0f, 1f, _attachBlend);
                    _visual.SetPositionAndRotation(Vector3.Lerp(freePos, targetPos, t), Quaternion.Slerp(freeRot, targetRot, t));
                }
                else
                {
                    _visual.localPosition = _visualRestPos;
                    _visual.localRotation = _visualRestRot;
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

                // Ограничиваем силу хвата [0..1] через Clamp01 и сгибаем кости пальцев пропорционально нажатию Grip/Trigger.
                GrabValue = Mathf.Clamp01(Mathf.Max(grip, trig));
                Grabbed = GrabValue >= 0.30f;

                float gFree = Mathf.SmoothStep(0f, 1f, GrabValue);
                float g = Mathf.Lerp(gFree, 1.0f, _attachBlend);
                ApplyFingerCurl(g);
                ApplyAttachment();
            }

            private void ApplyFingerCurl(float g)
            {
                // Углы сгибания пальцев при хвате рукоятки весла.
                float mcpDeg = Mathf.Lerp(54f, GripMcpDeg, _attachBlend);
                float pipDeg = Mathf.Lerp(64f, GripPipDeg, _attachBlend);
                for (int i = 0; i < 4; i++)
                {
                    if (_fingerBase[i] != null)
                    {
                        _fingerBase[i].localRotation = _fingerBaseRest[i] * Quaternion.Euler(-g * mcpDeg, 0f, 0f);
                    }
                    if (_fingerTip[i] != null)
                    {
                        _fingerTip[i].localRotation = _fingerTipRest[i] * Quaternion.Euler(-g * pipDeg, 0f, 0f);
                    }
                }
                float side = _isRight ? 1f : -1f;
                if (_thumbBase != null)
                {
                    _thumbBase.localRotation = _thumbBaseRest * Quaternion.Euler(-g * Mathf.Lerp(28f, 18f, _attachBlend), side * g * Mathf.Lerp(18f, 10f, _attachBlend), 0f);
                }
                if (_thumbTip != null)
                {
                    _thumbTip.localRotation = _thumbTipRest * Quaternion.Euler(-g * Mathf.Lerp(42f, 32f, _attachBlend), 0f, 0f);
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
