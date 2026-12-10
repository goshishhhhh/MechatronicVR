using Ferry.Game;
using UnityEngine;

namespace Ferry.Game
{
    // Вращение прожектора и лёгкое мерцание фонаря на речном маяке.
    public sealed class LighthouseBeacon : MonoBehaviour
    {
        [SerializeField] private Transform beamPivot;
        [SerializeField] private float spinSpeed = 18f;
        [SerializeField] private Renderer lanternGlow;
        [SerializeField] private float minEmission = 0.85f;
        [SerializeField] private float maxEmission = 1.25f;

        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private MaterialPropertyBlock _block;
        private Color _baseEmission = new Color(2.6f, 1.45f, 0.42f, 1f);

        private void Awake()
        {
            _block = new MaterialPropertyBlock();
            if (lanternGlow != null && lanternGlow.sharedMaterial != null && lanternGlow.sharedMaterial.HasProperty(EmissionColorId))
            {
                _baseEmission = lanternGlow.sharedMaterial.GetColor(EmissionColorId);
            }
        }

        private void Update()
        {
            if (GameMenu.IsBlocking) return;
            if (beamPivot != null)
            {
                beamPivot.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.Self);
            }

            if (lanternGlow != null && _block != null)
            {
                float pulse = Mathf.Lerp(minEmission, maxEmission, 0.5f + 0.5f * Mathf.Sin(Time.time * 2.1f));
                _block.SetColor(EmissionColorId, _baseEmission * pulse);
                lanternGlow.SetPropertyBlock(_block);
            }
        }
    }
}
