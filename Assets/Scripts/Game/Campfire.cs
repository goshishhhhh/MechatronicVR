using UnityEngine;

namespace Ferry.Game
{
    // Костёр на берегу: живые искры, пламя и лёгкий дым с учётом ветра.
    public class Campfire : MonoBehaviour
    {
        [SerializeField] private Material flameMaterial;
        [SerializeField] private Material smokeMaterial;

        private ParticleSystem _flame;
        private ParticleSystem _smoke;
        private ParticleSystem _embers;
        private bool _lastWindy;

        private void Start()
        {
            if (flameMaterial != null)
            {
                _flame = CreateFlame();
                _embers = CreateEmbers();
            }
            if (smokeMaterial != null)
            {
                _smoke = CreateSmoke();
                _lastWindy = GameSettings.Windy;
            }
        }

        private void Update()
        {
            if (_lastWindy == GameSettings.Windy) return;
            _lastWindy = GameSettings.Windy;
            float drift = _lastWindy ? 0.45f : 0.12f;
            if (_smoke != null)
            {
                var vel = _smoke.velocityOverLifetime;
                vel.x = new ParticleSystem.MinMaxCurve(drift);
            }
            if (_embers != null)
            {
                var vel = _embers.velocityOverLifetime;
                vel.x = new ParticleSystem.MinMaxCurve(drift);
            }
        }

        private ParticleSystem CreateFlame()
        {
            var ps = CreateSystem("Flames", new Vector3(0f, 0.16f, 0f), flameMaterial, 24);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.35f, 0.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.13f);
            main.gravityModifier = -0.25f;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.78f, 0.30f, 0.95f),
                new Color(1f, 0.36f, 0.10f, 0.85f));

            var emission = ps.emission;
            emission.rateOverTime = 20f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 16f;
            shape.radius = 0.14f;

            var colorOverLife = ps.colorOverLifetime;
            colorOverLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.85f, 0.4f), 0f), new GradientColorKey(new Color(1f, 0.35f, 0.08f), 1f) },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            colorOverLife.color = grad;

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.15f));
            return ps;
        }

        private ParticleSystem CreateEmbers()
        {
            var ps = CreateSystem("Embers", new Vector3(0f, 0.24f, 0f), flameMaterial, 16);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 3.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.04f);
            main.gravityModifier = -0.18f;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.80f, 0.35f, 0.95f),
                new Color(1f, 0.42f, 0.12f, 0.9f));

            var emission = ps.emission;
            emission.rateOverTime = 4.5f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 22f;
            shape.radius = 0.16f;

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(GameSettings.Windy ? 0.45f : 0.12f);
            vel.y = new ParticleSystem.MinMaxCurve(0f);
            vel.z = new ParticleSystem.MinMaxCurve(0f);

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.35f;
            noise.frequency = 0.85f;

            var colorOverLife = ps.colorOverLifetime;
            colorOverLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.82f, 0.35f), 0f), new GradientColorKey(new Color(1f, 0.3f, 0.05f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
            colorOverLife.color = grad;
            return ps;
        }

        private ParticleSystem CreateSmoke()
        {
            var ps = CreateSystem("Smoke", new Vector3(0f, 0.42f, 0f), smokeMaterial, 14);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.28f, 0.48f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.36f);
            main.startColor = new Color(0.55f, 0.58f, 0.64f, 0.24f);

            var emission = ps.emission;
            emission.rateOverTime = 5f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 12f;
            shape.radius = 0.12f;

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(GameSettings.Windy ? 0.45f : 0.12f);
            vel.y = new ParticleSystem.MinMaxCurve(0.1f);
            vel.z = new ParticleSystem.MinMaxCurve(0f);

            var colorOverLife = ps.colorOverLifetime;
            colorOverLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(new Color(0.6f, 0.62f, 0.66f), 0f), new GradientColorKey(new Color(0.35f, 0.38f, 0.42f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.25f, 0.2f), new GradientAlphaKey(0f, 1f) });
            colorOverLife.color = grad;

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 2.2f));
            return ps;
        }

        private ParticleSystem CreateSystem(string goName, Vector3 localPos, Material mat, int maxParticles)
        {
            var go = new GameObject(goName);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticles;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }
    }
}
