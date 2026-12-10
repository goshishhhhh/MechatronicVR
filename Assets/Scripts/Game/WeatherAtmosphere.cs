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
        private static readonly Color RapidsFogColor = new Color(0.072f, 0.132f, 0.185f);
        private static readonly Color BasinFogColor = new Color(0.118f, 0.175f, 0.235f);
        private static readonly Color DockWarmColor = new Color(0.122f, 0.168f, 0.212f);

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

            float x = target != null ? target.position.x : 0f;
            float z = target != null ? target.position.z : 0f;
            float dockWarm = Mathf.Max(
                Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(20f, 50f, z)),
                Mathf.Max(
                    Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(318f, 338f, z)) * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(348f, 368f, z)),
                    Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(485f, 512f, z))));
            float marshMist = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(158f, 185f, z))
                * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(280f, 306f, z))
                * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(-8f, 8f, x));
            float rapidsMask = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(372f, 396f, z))
                * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(455f, 476f, z));
            float basinMask = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(470f, 495f, z)) * (1f - dockWarm);

            float targetFog = (windy ? windyFog : calmFog) + marshMist * 0.0042f + rapidsMask * 0.0032f + basinMask * 0.0020f - dockWarm * 0.0012f;
            Color baseColor = Color.Lerp(CalmFogColor, WindyFogColor, _windFactor);
            baseColor = Color.Lerp(baseColor, RapidsFogColor, rapidsMask * 0.75f);
            baseColor = Color.Lerp(baseColor, BasinFogColor, basinMask * 0.65f);
            baseColor = Color.Lerp(baseColor, DockWarmColor, dockWarm * 0.55f);

            RenderSettings.fogDensity = Mathf.MoveTowards(RenderSettings.fogDensity, targetFog, 0.008f * dt);
            RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, baseColor, 1f - Mathf.Exp(-1.8f * dt));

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
