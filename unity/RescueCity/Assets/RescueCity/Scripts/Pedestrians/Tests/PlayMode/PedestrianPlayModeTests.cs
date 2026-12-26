using System.Collections;
using NUnit.Framework;
using RescueCity.Contracts;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace RescueCity.Pedestrians.Tests.PlayMode
{
    public class PedestrianPlayModeTests
    {
        [UnityTest]
        public IEnumerator Pedestrians_SpawnNearPlayerAndRegisterQuery()
        {
            yield return SceneManager.LoadSceneAsync("Main", LoadSceneMode.Single);
            yield return null;
            var start = GameServices.Get<IGameState>().StartGame(0, true);
            while (!start.IsCompleted) yield return null;

            Assert.IsTrue(GameServices.TryGet<IPedestrianQuery>(out var query));
            var sys = Object.FindFirstObjectByType<PedestrianSystem>();
            Assert.IsNotNull(sys);

            yield return new WaitForSeconds(1.2f);
            Assert.Greater(sys.Count, 0, "pedestrians should spawn near the player");
            Assert.IsFalse(query.AnyAhead(new Vector3(5000f, 0f, 5000f), Vector3.forward, 10f, 2f));
        }
    }
}
