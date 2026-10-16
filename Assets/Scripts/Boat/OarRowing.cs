using UnityEngine;

namespace Ferry.Boat
{
    /// <summary>
    /// Гребля: аниматор гребца играет «Покой» или «Гребля» (чем быстрее лодка, тем чаще гребки),
    /// а вёсла следуют за его руками — каждое весло поворачивается вокруг уключины так,
    /// чтобы рукоять была в кисти. Поэтому вёсла и руки всегда согласованы, в том числе при смене анимаций.
    /// </summary>
    public class OarRowing : MonoBehaviour
    {
        [SerializeField] private BoatController boat;
        [SerializeField] private Animator ferryman;
        [SerializeField] private Transform leftPivot;
        [SerializeField] private Transform rightPivot;

        [Header("Темп гребли")]
        [SerializeField] private float minRate = 0.7f;
        [SerializeField] private float maxRate = 1.6f;
        [SerializeField, Min(0.1f)] private float speedForMaxRate = 3f;
        [SerializeField] private float startThreshold = 0.25f;

        private static readonly int RowingId = Animator.StringToHash("Rowing");
        private static readonly int RowSpeedId = Animator.StringToHash("RowSpeed");

        private Transform _handLeft;
        private Transform _handRight;

        private void Start()
        {
            if (ferryman == null)
            {
                return;
            }

            foreach (var t in ferryman.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Hand_L") _handLeft = t;
                if (t.name == "Hand_R") _handRight = t;
            }
        }

        private void Update()
        {
            if (boat == null || ferryman == null)
            {
                return;
            }

            float speed = boat.Speed;
            bool rowing = Mathf.Abs(speed) > startThreshold;
            float rate = Mathf.Lerp(minRate, maxRate, Mathf.Clamp01(Mathf.Abs(speed) / speedForMaxRate));

            ferryman.SetBool(RowingId, rowing);
            ferryman.SetFloat(RowSpeedId, speed >= 0f ? rate : -rate);
        }

        // После аниматора: вёсла берут положение из рук.
        private void LateUpdate()
        {
            Follow(rightPivot, _handRight, +1f);
            Follow(leftPivot, _handLeft, -1f);
        }

        /// <summary>side = +1 для правого борта, −1 для левого: наружу от уключины по оси X лодки.</summary>
        private void Follow(Transform pivot, Transform hand, float side)
        {
            if (pivot == null || hand == null)
            {
                return;
            }

            Transform parent = pivot.parent;
            Vector3 pivotPos = parent.InverseTransformPoint(pivot.position);
            Vector3 handPos = parent.InverseTransformPoint(hand.position);

            Vector3 outboard = pivotPos - handPos;
            if (outboard.sqrMagnitude < 0.0001f)
            {
                return;
            }

            pivot.localRotation = Quaternion.FromToRotation(new Vector3(side, 0f, 0f), outboard.normalized);
        }
    }
}
