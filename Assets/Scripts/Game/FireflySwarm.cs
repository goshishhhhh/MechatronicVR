using UnityEngine;

namespace Ferry.Game
{
    /// <summary>
    /// Небольшой рой ночных светлячков у причалов и водопада.
    /// </summary>
    public class FireflySwarm : MonoBehaviour
    {
        [SerializeField] private Material glowMaterial;
        [SerializeField] private float radius = 7.5f;
        [SerializeField] private float height = 2.6f;
        [SerializeField] private int count = 22;

        private void Start()
        {
            if (glowMaterial == null) return;

            var go = new GameObject("Fireflies");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, height * 0.5f + 0.45f, 0f);

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 7.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.06f, 0.18f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.11f);
            main.startColor = new Color(1f, 0.85f, 0.42f, 0.85f);
            main.maxParticles = count;
            main.playOnAwake = true;

            var emission = ps.emission;
            emission.rateOverTime = Mathf.Max(2f, count / 5f);

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(radius * 2f, height, radius * 2f);

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.35f;
            noise.frequency = 0.45f;

            var color = ps.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0.9f, 0.7f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = glowMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
    }
}
