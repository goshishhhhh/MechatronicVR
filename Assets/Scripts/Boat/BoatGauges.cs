using Ferry.Game;
using UnityEngine;

namespace Ferry.Boat
{
    /// <summary>
    /// Диегетический прибор на носу лодки для VR: показывает крен груза (бусина на рейке)
    /// и направление на активный причал (стрелка-компас).
    /// </summary>
    public class BoatGauges : MonoBehaviour
    {
        [SerializeField] private BoatMotion motion;
        [SerializeField] private BoatBalance balance;
        [SerializeField] private LevelDirector director;

        [Header("Индикатор баланса")]
        [SerializeField] private GameObject balanceGroup;
        [SerializeField] private Transform bead;
        [SerializeField] private Renderer beadRenderer;
        [SerializeField] private float railHalfSpan = 0.18f;

        [Header("Компас")]
        [SerializeField] private GameObject compassGroup;
        [SerializeField] private Transform compassPivot;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly Color SafeColor = new Color(0.35f, 0.88f, 0.52f);
        private static readonly Color WarnColor = new Color(1f, 0.72f, 0.25f);
        private static readonly Color DangerColor = new Color(1f, 0.30f, 0.22f);

        private MaterialPropertyBlock _mpb;
        private float _beadX;

        private void Awake() => _mpb = new MaterialPropertyBlock();

        private void LateUpdate()
        {
            UpdateBalanceGauge();
            UpdateCompass();
        }

        private void UpdateBalanceGauge()
        {
            bool show = balance != null && balance.Active;
            if (balanceGroup != null && balanceGroup.activeSelf != show)
                balanceGroup.SetActive(show);
            if (!show || bead == null) return;

            float norm = Mathf.Clamp(balance.RollBias / 14f, -1f, 1f);
            float targetX = norm * railHalfSpan;
            _beadX = Mathf.Lerp(_beadX, targetX, 1f - Mathf.Exp(-12f * Time.deltaTime));
            Vector3 p = bead.localPosition;
            p.x = _beadX;
            bead.localPosition = p;

            if (beadRenderer != null)
            {
                float abs = Mathf.Abs(balance.RollBias);
                Color c = abs > balance.SpillDegrees ? DangerColor : abs > balance.WarnDegrees ? WarnColor : SafeColor;
                _mpb.SetColor(BaseColorId, c);
                beadRenderer.SetPropertyBlock(_mpb);
            }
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

            float yaw = Vector3.SignedAngle(motion.Heading * Vector3.forward, delta, Vector3.up);
            compassPivot.localRotation = Quaternion.Euler(0f, yaw, 0f);
        }
    }
}
