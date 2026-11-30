using UnityEngine;

namespace Ferry.Game
{
    /// <summary>
    /// Причал уровня: где швартоваться, где стоят и куда выходят пассажиры.
    /// Начало координат объекта — кончик причала, пирс уходит назад по локальной оси −Z.
    /// </summary>
    public class DockStop : MonoBehaviour
    {
        [SerializeField] private string stopName = "Причал";
        [Tooltip("Место швартовки лодки в локальных координатах причала.")]
        [SerializeField] private Vector3 berthLocal = new Vector3(2.2f, 0f, -2.2f);
        [SerializeField, Min(0.5f)] private float berthRadius = 3.0f;
        [SerializeField, Min(0.5f)] private float visualRingRadius = 1.65f;
        [SerializeField] private float visualRingOutboard = 0.95f;
        [SerializeField] private GameObject beacon;
        [SerializeField] private GameObject ring;

        public string StopName => stopName;
        public float BerthRadius => berthRadius;
        private float Side => Mathf.Sign(berthLocal.x);
        public Vector3 DeckEdge => transform.TransformPoint(new Vector3(Side * 0.84f, 0.57f, berthLocal.z));
        public Vector3 BoatEntryLocal => new Vector3(-Side * .63f, .34f, 0f);

        public bool IsWaterSide(Vector3 position) => transform.InverseTransformPoint(position).x * Side > 1.5f;

        public Vector3 BerthPosition
        {
            get
            {
                Vector3 p = transform.TransformPoint(berthLocal);
                p.y = 0f;
                return p;
            }
        }

        /// <summary>Точка на настиле, где стоит или куда выходит пассажир номер index.</summary>
        public Vector3 PierSpot(int index)
        {
            float x = index % 2 == 0 ? -0.4f : 0.4f;
            float z = -1.4f - 0.55f * (index / 2);
            return transform.TransformPoint(new Vector3(x, 0.57f, z));
        }

        private void Awake()
        {
            Vector3 visualPos = transform.TransformPoint(berthLocal + new Vector3(Side * visualRingOutboard, 0f, 0f));
            visualPos.y = 0f;

            if (ring != null)
            {
                ring.transform.position = visualPos + Vector3.up * 0.12f;
                ring.transform.localScale = Vector3.one * visualRingRadius;
            }

            if (beacon != null)
            {
                beacon.transform.position = visualPos;
            }

            SetTargeted(false);
        }

        public void SetTargeted(bool targeted)
        {
            if (beacon != null)
            {
                beacon.SetActive(targeted);
            }

            if (ring != null)
            {
                ring.SetActive(targeted);
            }
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(Application.isPlaying ? BerthPosition : transform.TransformPoint(berthLocal), berthRadius);
        }
    }
}
