using UnityEngine;

namespace Ferry.Boat
{
    /// <summary>
    /// Передаёт шейдеру моря положение лодки, чтобы внутри корпуса вода не рисовалась.
    /// Без выреза поверхность моря просвечивает сквозь дно, потому что дно лодки ниже уровня воды.
    /// </summary>
    public class HullWaterCutout : MonoBehaviour
    {
        private static readonly int WorldToLocalId = Shader.PropertyToID("_FerryBoatWorldToLocal");
        private static readonly int EnabledId = Shader.PropertyToID("_FerryCutoutEnabled");
        private static readonly int LanternId = Shader.PropertyToID("_FerryWaterLantern");
        private Light _lantern;

        private void OnEnable()
        {
            var lantern = transform.Find("LanternLight");
            _lantern = lantern != null ? lantern.GetComponent<Light>() : null;
            Apply();
        }

        private void OnDisable()
        {
            Shader.SetGlobalFloat(EnabledId, 0f);
            Shader.SetGlobalVector(LanternId, Vector4.zero);
        }

        // После BoatMotion.Update, чтобы вырез совпадал с итоговым положением лодки.
        private void LateUpdate() => Apply();

        public void Apply()
        {
            Shader.SetGlobalMatrix(WorldToLocalId, transform.worldToLocalMatrix);
            Shader.SetGlobalFloat(EnabledId, 1f);
            Vector4 lamp = Vector4.zero;
            if (_lantern != null && _lantern.isActiveAndEnabled)
            {
                Vector3 p = _lantern.transform.position;
                lamp = new Vector4(p.x, p.y, p.z, _lantern.intensity);
            }
            Shader.SetGlobalVector(LanternId, lamp);
        }
    }
}
