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

        private void Awake()
        {
            if (controller == null)
            {
                controller = GetComponentInParent<BoatController>();
            }
            _barBlock = new MaterialPropertyBlock();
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
                ? new Color(0.22f, 0.85f, 0.72f, 1f)
                : bat > 0.18f
                ? new Color(0.95f, 0.65f, 0.22f, 1f)
                : new Color(0.92f, 0.26f, 0.20f, 1f);
            float pulse = controller.MotorActive ? 1.25f + 0.35f * Mathf.Sin(Time.time * 10f) : 0.95f;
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
