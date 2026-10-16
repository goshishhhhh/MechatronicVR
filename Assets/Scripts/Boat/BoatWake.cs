using UnityEngine;

namespace Ferry.Boat
{
    /// <summary>
    /// Пена за кормой и у носа: частицы остаются на воде в мировых координатах, образуя след.
    /// Интенсивность растёт со скоростью лодки, на стоянке след затухает.
    /// </summary>
    public class BoatWake : MonoBehaviour
    {
        [SerializeField] private BoatController boat;
        [SerializeField] private Material foamMaterial;
        [SerializeField, Min(0.1f)] private float speedForMax = 3f;

        private ParticleSystem _stern;
        private ParticleSystem _bow;

        private void Start()
        {
            // Чуть выше воды, иначе гребни волн закрывают пену
            // За кормой и перед носом, снаружи корпуса, чуть выше воды
            _stern = Create("WakeStern", new Vector3(0f, 0.07f, -2.4f), 0.35f, 3.0f, 0.5f, 1.1f, 0.34f);
            _bow = Create("BowFoam", new Vector3(0f, 0.07f, 2.3f), 0.2f, 1.6f, 0.35f, 0.8f, 0.28f);
        }

        private ParticleSystem Create(string name, Vector3 localPosition, float radius, float lifetime, float sizeMin, float sizeMax, float alpha)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = lifetime;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(1f, 1f, 1f, alpha);
            main.maxParticles = 400;
            main.playOnAwake = true;

            var emission = ps.emission;
            emission.rateOverTime = 0f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = radius;
            shape.radiusThickness = 1f;

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.6f), new Keyframe(0.5f, 1.3f), new Keyframe(1f, 2.0f)));

            var color = ps.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            renderer.sharedMaterial = foamMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return ps;
        }

        private void Update()
        {
            if (boat == null || _stern == null)
            {
                return;
            }

            float s = Mathf.Clamp01(Mathf.Abs(boat.Speed) / speedForMax);
            // Минимальная пена даёт и сама качка, даже если лодка стоит.
            var sternEmission = _stern.emission;
            sternEmission.rateOverTime = s > 0.03f ? Mathf.Lerp(4f, 28f, s) : 0.6f;
            var bowEmission = _bow.emission;
            bowEmission.rateOverTime = s > 0.03f ? Mathf.Lerp(0f, 16f, s) : 0f;
        }
    }
}
