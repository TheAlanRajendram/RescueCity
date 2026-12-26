using System.Collections;
using NUnit.Framework;
using RescueCity.Contracts;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace RescueCity.Look.Tests.PlayMode
{
    public class LookPlayModeTests
    {
        [UnityTest]
        public IEnumerator DayNightAndRain_UpdateLightingAndFog()
        {
            yield return SceneManager.LoadSceneAsync("Main", LoadSceneMode.Single);
            yield return null;
            var start = GameServices.Get<IGameState>().StartGame(0, true);
            while (!start.IsCompleted) yield return null;

            var ctrl = Object.FindFirstObjectByType<DayNightWeatherController>();
            Assert.IsNotNull(ctrl);

            ctrl.ApplyAt(12f, 0f);
            float dayNight = ctrl.NightFactor;
            float dryFog = RenderSettings.fogDensity;

            ctrl.ApplyAt(23f, 0f);
            float midnight = ctrl.NightFactor;

            ctrl.ApplyAt(12f, 1f);
            float stormFog = RenderSettings.fogDensity;

            Assert.Less(dayNight, 0.2f);
            Assert.Greater(midnight, 0.8f);
            Assert.Greater(stormFog, dryFog * 2f);
        }
    }
}
