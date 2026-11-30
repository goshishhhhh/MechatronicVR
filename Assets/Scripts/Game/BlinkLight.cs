using UnityEngine;

namespace Ferry.Game
{
    /// <summary>Мигание огня на бую: меняет цвет Unlit-материала через MaterialPropertyBlock.</summary>
    [RequireComponent(typeof(Renderer))]
    public class BlinkLight : MonoBehaviour
    {
        [SerializeField] private Color bright = new Color(1.85f, 1.05f, 0.36f);
        [SerializeField] private Color dim = new Color(0.18f, 0.08f, 0.03f);
        [SerializeField, Min(0.2f)] private float period = 2.2f;
        [SerializeField] private float phase;

        private Renderer _renderer;
        private MaterialPropertyBlock _block;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private void Awake()
        {
            _renderer = GetComponent<Renderer>();
            _block = new MaterialPropertyBlock();
        }

        private void Update()
        {
            float t = Mathf.Repeat((Time.time + phase) / period, 1f);
            float on = t < 0.12f ? Mathf.SmoothStep(0f, 1f, t / 0.12f)
                : t < 0.32f ? 1f
                : t < 0.56f ? 1f - Mathf.SmoothStep(0f, 1f, (t - 0.32f) / 0.24f)
                : 0f;
            _renderer.GetPropertyBlock(_block);
            _block.SetColor(BaseColorId, Color.Lerp(dim, bright, on));
            _renderer.SetPropertyBlock(_block);
        }
    }
}
