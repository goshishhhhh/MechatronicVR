using UnityEngine;

namespace Ferry.Water
{
    // Связывает луну в небе с направленным светом: диск стоит там, откуда идёт лунный свет,
    // поэтому блик на воде всегда ведёт к видимой луне.
    [RequireComponent(typeof(Light))]
    public class SkyMoon : MonoBehaviour
    {
        private static readonly int MoonDirId = Shader.PropertyToID("_FerryMoonDir");

        private void OnEnable() => Apply();

        private void Update() => Apply();

        public void Apply()
        {
            Vector3 toMoon = -transform.forward;
            Shader.SetGlobalVector(MoonDirId, new Vector4(toMoon.x, toMoon.y, toMoon.z, 0f));
        }
    }
}
