using Ferry.Water;
using UnityEngine;

namespace Ferry.Game
{
    // Низкие клочья тумана над водой: медленно плывут по течению на дистанции от кокпита.
    public class RiverMist : MonoBehaviour
    {
        [SerializeField] private Transform boat;
        [SerializeField] private Material mistMaterial;

        private ParticleSystem _mist;
        private float _emitTimer;

        private void Start()
        {
            if (mistMaterial == null) return;

            var go = new GameObject("WaterMist");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(7f, 11f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(2.6f, 5.2f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.55f, 0.68f, 0.78f, 0.08f);
            main.maxParticles = 45;
            main.playOnAwake = false;

            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            var color = ps.colorOverLifetime;
            color.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0.8f, 0.75f), new GradientAlphaKey(0f, 1f) });
            color.color = grad;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            r.sharedMaterial = mistMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            _mist = ps;
        }

        private void Update()
        {
            if (boat == null || _mist == null || GameMenu.IsBlocking) return;

            _emitTimer += Time.deltaTime * (GameSettings.Windy ? 5.5f : 3.8f);
            while (_emitTimer >= 1f)
            {
                _emitTimer -= 1f;
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float dist = Random.Range(8.5f, 28f);
                Vector3 pos = boat.position + new Vector3(Mathf.Cos(angle) * dist, 0f, Mathf.Sin(angle) * dist);
                pos.y = WaveField.Height(pos.x, pos.z, Time.time) + Random.Range(0.25f, 0.55f);

                Vector3 drift = RiverReach.Flow(pos) * 0.45f;
                if (GameSettings.Windy) drift += new Vector3(0.25f, 0f, 0.12f);

                var ep = new ParticleSystem.EmitParams
                {
                    position = pos,
                    velocity = drift,
                    applyShapeToPosition = false
                };
                _mist.Emit(ep, 1);
            }
        }
    }
}
