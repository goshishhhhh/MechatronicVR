using UnityEngine;

namespace Ferry.Game
{
    // Управляет плотностью тумана и наклонной ветреной моросью при выборе погоды «Ветреная переправа».
    public class WeatherAtmosphere : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private Material rainMaterial;
        [SerializeField] private float calmFog = 0.0115f;
        [SerializeField] private float windyFog = 0.0165f;

        private static readonly int WindFactorId = Shader.PropertyToID("_FerryWindFactor");
        private static readonly Color CalmFogColor = new Color(0.105f, 0.165f, 0.220f);
        private static readonly Color WindyFogColor = new Color(0.088f, 0.140f, 0.190f);

        private ParticleSystem _drizzle;
        private ParticleSystem.EmissionModule _emission;
        private float _windFactor;

        private void Start()
        {
            Shader.SetGlobalFloat(WindFactorId, GameSettings.Windy ? 1f : 0f);
            if (rainMaterial != null)
            {
                _drizzle = CreateDrizzle();
                _emission = _drizzle.emission;
            }
        }

        private void OnDestroy() => Shader.SetGlobalFloat(WindFactorId, 0f);

        private void LateUpdate()
        {
            bool windy = GameSettings.Windy;
            float dt = Time.unscaledDeltaTime;
            _windFactor = Mathf.MoveTowards(_windFactor, windy ? 1f : 0f, 0.8f * dt);
            Shader.SetGlobalFloat(WindFactorId, _windFactor);

            float targetFog = windy ? windyFog : calmFog;
            RenderSettings.fogDensity = Mathf.MoveTowards(RenderSettings.fogDensity, targetFog, 0.008f * dt);
            RenderSettings.fogColor = Color.Lerp(CalmFogColor, WindyFogColor, _windFactor);

            if (_drizzle == null) return;
            if (target != null)
            {
                _drizzle.transform.position = target.position + new Vector3(1.2f, 4.5f, 1.5f);
            }
            _emission.rateOverTime = windy && !GameMenu.IsBlocking ? 65f : 0f;
        }

        private ParticleSystem CreateDrizzle()
        {
            var go = new GameObject("WindDrizzle");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 0.85f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(6.5f, 8.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.06f);
            main.startColor = new Color(0.72f, 0.82f, 0.92f, 0.28f);
            main.maxParticles = 180;
            main.playOnAwake = true;

            go.transform.rotation = Quaternion.Euler(72f, 200f, 0f);

            var emission = ps.emission;
            emission.rateOverTime = 0f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(14f, 14f, 6f);

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 4.2f;
            renderer.sharedMaterial = rainMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return ps;
        }
    }
}
