using UnityEngine;

namespace Ferry.Boat
{
    // Заглушка баланса лодки: крен груза и заливание отключены, качка идёт только от волн.
    public class BoatBalance : MonoBehaviour
    {
        [SerializeField] private BoatMotion motion;
        [SerializeField] private BoatController controller;
        [SerializeField] private Transform head;
        [SerializeField] private Transform[] passengerSeats;
        [SerializeField] private Transform ferrymanSeat;
        [SerializeField] private Material splashMaterial;

        public static float Lean => 0f;

        public bool Active { get; set; }
        public float IncidentWeight { get; set; }
        public float Load { get; set; } = 1f;
        public float RollBias => 0f;
        public float Shift => 0f;
        public int Spills => 0;
        public bool Warning => false;
        public bool SpillToast => false;
        public float ComfortPercent => 100f;
        public float WarnDegrees => 6f;
        public float SpillDegrees => 10f;

        public void ResetBalance()
        {
            IncidentWeight = 0f;
            if (motion != null) motion.SetBias(0f, 0f);
        }

        private void Update()
        {
            if (motion != null) motion.SetBias(0f, 0f);
        }
    }
}
