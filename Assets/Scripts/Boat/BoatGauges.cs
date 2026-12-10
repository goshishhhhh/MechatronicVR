using System.Collections.Generic;
using Ferry.Game;
using UnityEngine;

namespace Ferry.Boat
{
    // Диегетический прибор на носу лодки для VR: показывает крен груза (бусина на рейке)
    // и направление на активный причал (стрелка-компас).
    public class BoatGauges : MonoBehaviour
    {
        [SerializeField] private BoatMotion motion;
        [SerializeField] private BoatBalance balance;
        [SerializeField] private LevelDirector director;

        [Header("Индикатор баланса")]
        [SerializeField] private GameObject balanceGroup;
        [SerializeField] private Transform bead;
        [SerializeField] private Renderer beadRenderer;

        [Header("Компас")]
        [SerializeField] private GameObject compassGroup;
        [SerializeField] private Transform compassPivot;

        [Header("Электромотор")]
        [SerializeField] private BoatController controller;
        [SerializeField] private Renderer[] motorGaugeBars;
        [SerializeField] private Transform propellerPivot;
        [SerializeField] private float propellerSpinSpeed = 900f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private float _compassYaw;
        private MaterialPropertyBlock _barBlock;
        private readonly List<Material> _runtimeMats = new List<Material>();

        private void Awake()
        {
            if (controller == null)
            {
                controller = GetComponentInParent<BoatController>();
            }
            _barBlock = new MaterialPropertyBlock();
            IlluminateCompass();
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _runtimeMats.Count; i++)
            {
                if (_runtimeMats[i] != null) Destroy(_runtimeMats[i]);
            }
            _runtimeMats.Clear();
        }

        private void IlluminateCompass()
        {
            if (compassPivot != null)
            {
                foreach (Renderer r in compassPivot.GetComponentsInChildren<Renderer>(true))
                {
                    Material[] mats = r.materials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        Material m = mats[i];
                        if (m == null) continue;
                        m.EnableKeyword("_EMISSION");
                        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                        m.SetColor(BaseColorId, new Color(1.0f, 0.84f, 0.42f, 1f));
                        m.SetColor(EmissionColorId, new Color(1.80f, 1.05f, 0.32f, 1f));
                        _runtimeMats.Add(m);
                    }
                    r.materials = mats;
                }
            }

            if (compassGroup != null)
            {
                Transform housing = compassGroup.transform.Find("CompassBase");
                if (housing != null)
                {
                    foreach (Renderer r in housing.GetComponentsInChildren<Renderer>(true))
                    {
                        Material[] mats = r.materials;
                        for (int i = 0; i < mats.Length; i++)
                        {
                            Material m = mats[i];
                            if (m == null) continue;
                            m.EnableKeyword("_EMISSION");
                            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                            m.SetColor(EmissionColorId, new Color(0.14f, 0.10f, 0.05f, 1f));
                            _runtimeMats.Add(m);
                        }
                        r.materials = mats;
                    }
                }

                if (compassGroup.transform.Find("CompassGlow") == null)
                {
                    var lightGo = new GameObject("CompassGlow");
                    lightGo.transform.SetParent(compassGroup.transform, false);
                    lightGo.transform.localPosition = new Vector3(0f, 0.085f, 0f);
                    var light = lightGo.AddComponent<Light>();
                    light.type = LightType.Point;
                    light.color = new Color(1.0f, 0.78f, 0.42f);
                    light.range = 0.45f;
                    light.intensity = 0.40f;
                    light.shadows = LightShadows.None;
                }
            }
        }

        private void LateUpdate()
        {
            if (GameMenu.IsBlocking) return;
            UpdateBalanceGauge();
            UpdateCompass();
            UpdateMotor();
        }

        private void UpdateBalanceGauge()
        {
            if (balanceGroup != null && balanceGroup.activeSelf)
                balanceGroup.SetActive(false);
        }

        private void UpdateCompass()
        {
            bool show = director != null && director.HasActiveTarget && motion != null;
            if (compassGroup != null && compassGroup.activeSelf != show)
                compassGroup.SetActive(show);
            if (!show || compassPivot == null) return;

            Vector3 delta = director.CurrentTargetPosition - motion.transform.position;
            delta.y = 0f;
            if (delta.sqrMagnitude < 0.01f) return;

            float targetYaw = Vector3.SignedAngle(motion.Heading * Vector3.forward, delta, Vector3.up);
            _compassYaw = Mathf.LerpAngle(_compassYaw, targetYaw, 1f - Mathf.Exp(-10f * Time.deltaTime));
            compassPivot.localRotation = Quaternion.Euler(0f, _compassYaw, 0f);
        }

        private void UpdateMotor()
        {
            if (controller == null) return;

            if (propellerPivot != null && controller.MotorActive)
            {
                propellerPivot.Rotate(0f, 0f, controller.MotorThrottle * propellerSpinSpeed * Time.deltaTime, Space.Self);
            }

            if (motorGaugeBars == null || motorGaugeBars.Length == 0) return;
            if (_barBlock == null) _barBlock = new MaterialPropertyBlock();

            float bat = Mathf.Clamp01(controller.MotorBattery);
            Color litColor = bat > 0.45f
                ? new Color(0.92f, 0.72f, 0.34f, 1f)
                : bat > 0.18f
                ? new Color(0.90f, 0.46f, 0.16f, 1f)
                : new Color(0.84f, 0.22f, 0.16f, 1f);
            float pulse = controller.MotorActive ? 1.18f + 0.25f * Mathf.Sin(Time.time * 10f) : 0.85f;
            Color offColor = new Color(0.06f, 0.08f, 0.10f, 1f);

            int count = motorGaugeBars.Length;
            for (int i = 0; i < count; i++)
            {
                Renderer r = motorGaugeBars[i];
                if (r == null) continue;
                float threshold = (i + 0.25f) / count;
                bool lit = bat >= threshold;
                _barBlock.SetColor(BaseColorId, lit ? litColor : offColor);
                _barBlock.SetColor(EmissionColorId, lit ? litColor * (1.25f * pulse) : Color.black);
                r.SetPropertyBlock(_barBlock);
            }
        }
    }
}
