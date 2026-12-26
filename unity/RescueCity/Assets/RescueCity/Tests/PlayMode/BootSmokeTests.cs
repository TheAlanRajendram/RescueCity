using System.Collections;
using System.Linq;
using NUnit.Framework;
using RescueCity.Bootstrap;
using RescueCity.Contracts;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace RescueCity.Tests.PlayMode
{
    public class BootSmokeTests
    {
        [UnityTest]
        public IEnumerator MainScene_BootsIntoPlayWithServices()
        {
            yield return SceneManager.LoadSceneAsync("Main", LoadSceneMode.Single);
            for (int i = 0; i < 10; i++) yield return null;

            CollectionAssert.Contains(GameBootstrap.InstalledNames.ToList(), "StubInstaller");
            Assert.IsTrue(GameServices.Has<IWorldQuery>());
            Assert.IsTrue(GameServices.Has<IHud>());
            Assert.IsTrue(GameServices.Has<ISaveService>());
            var state = GameServices.Get<IGameState>();
            Assert.IsTrue(state.Mode == GameMode.Play || state.Mode == GameMode.Title, $"mode was {state.Mode}");
            if (state.Mode == GameMode.Play)
            {
                float t0 = state.TimeOfDay;
                yield return new WaitForSeconds(0.5f);
                Assert.Greater(state.TimeOfDay, t0, "game clock should advance in Play mode");
            }
        }

        [UnityTest]
        public IEnumerator AwardXp_RaisesEvents()
        {
            yield return SceneManager.LoadSceneAsync("Main", LoadSceneMode.Single);
            yield return null;
            int xpEvents = 0;
            string rank = null;
            System.Action<Core.Role, int, string> onXp = (_, __, ___) => xpEvents++;
            System.Action<int, string> onRank = (_, t) => rank = t;
            GameEvents.XpAwarded += onXp;
            GameEvents.RankUp += onRank;
            GameServices.Get<IGameState>().AwardXp(Core.Role.Fire, 350, "test");
            GameEvents.XpAwarded -= onXp;
            GameEvents.RankUp -= onRank;
            Assert.AreEqual(1, xpEvents);
            Assert.AreEqual("Rookie", rank);
        }
    }
}
