using RescueCity.Contracts;
using UnityEngine;

namespace RescueCity.Dev.City
{
    /// <summary>Adds the inspection camera in the City Dev scene only (name contains "CityWorld" so the Dev filter keeps it).</summary>
    public sealed class CityWorldDevInstaller : IGameInstaller
    {
        [UnityEngine.Scripting.Preserve]
        public CityWorldDevInstaller() { }

        public int Order => 1000;

        public void Install(GameContext context)
        {
            if (!context.DevScene) return;
            var cam = Camera.main;
            if (!cam) return;
            if (!cam.GetComponent<CityDevCamera>()) cam.gameObject.AddComponent<CityDevCamera>();
            cam.farClipPlane = Mathf.Max(cam.farClipPlane, 3000f);
            // Preview-only ambient so shaded facades read well; the Lighting stream owns the real setup in Main.
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.72f, 0.86f);
            RenderSettings.ambientEquatorColor = new Color(0.52f, 0.55f, 0.58f);
            RenderSettings.ambientGroundColor = new Color(0.34f, 0.32f, 0.28f);
        }
    }
}
