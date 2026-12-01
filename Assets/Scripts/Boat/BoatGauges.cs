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

        private float _compassYaw;

        private void LateUpdate()
        {
            if (GameMenu.IsBlocking) return;
            UpdateBalanceGauge();
            UpdateCompass();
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
    }
}
