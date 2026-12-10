using Ferry.XR;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;

namespace Ferry.Game
{
    // Управляет пикселизацией рендера через RenderScale и Point-апскейл URP.
    public sealed class PixelationController : MonoBehaviour
    {
        private int _appliedMode = -1;
        private bool _appliedDesktop;
        private UniversalRenderPipelineAsset _appliedAsset;

        private void Awake() => Apply(force: true);

        private void OnEnable() => Apply(force: true);

        private void Update() => Apply(force: false);

        private void OnDestroy()
        {
            if (_appliedAsset != null)
            {
                _appliedAsset.renderScale = 1f;
                _appliedAsset.upscalingFilter = UpscalingFilterSelection.Auto;
                _appliedAsset.msaaSampleCount = 4;
            }
        }

        private void Apply(bool force)
        {
            var urp = (GraphicsSettings.defaultRenderPipeline ?? QualitySettings.renderPipeline) as UniversalRenderPipelineAsset;
            if (urp == null) return;

            int mode = GameSettings.Pixelation;
            bool desktop = DesktopLook.Active;
            if (!force && urp == _appliedAsset && mode == _appliedMode && desktop == _appliedDesktop)
            {
                return;
            }

            _appliedAsset = urp;
            _appliedMode = mode;
            _appliedDesktop = desktop;

            switch (mode)
            {
                case 0:
                    urp.renderScale = 1f;
                    urp.upscalingFilter = UpscalingFilterSelection.Auto;
                    urp.msaaSampleCount = 4;
                    if (XRSettings.isDeviceActive)
                    {
                        XRSettings.eyeTextureResolutionScale = 1f;
                    }
                    break;
                case 1:
                    urp.renderScale = desktop ? 0.56f : 0.68f;
                    urp.upscalingFilter = UpscalingFilterSelection.Point;
                    urp.msaaSampleCount = 1;
                    break;
                case 3:
                    urp.renderScale = desktop ? 0.28f : 0.44f;
                    urp.upscalingFilter = UpscalingFilterSelection.Point;
                    urp.msaaSampleCount = 1;
                    break;
                default:
                    urp.renderScale = desktop ? 0.40f : 0.55f;
                    urp.upscalingFilter = UpscalingFilterSelection.Point;
                    urp.msaaSampleCount = 1;
                    break;
            }
        }
    }
}
