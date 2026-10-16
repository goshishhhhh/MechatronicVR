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

        private void OnEnable() => Apply();

        private void OnDisable() => Shader.SetGlobalFloat(EnabledId, 0f);

        // После BoatMotion.Update, чтобы вырез совпадал с итоговым положением лодки.
        private void LateUpdate() => Apply();

        public void Apply()
        {
            Shader.SetGlobalMatrix(WorldToLocalId, transform.worldToLocalMatrix);
            Shader.SetGlobalFloat(EnabledId, 1f);
        }
    }
}
