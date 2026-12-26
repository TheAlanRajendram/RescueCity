using System.Collections;
using NUnit.Framework;
using RescueCity.Contracts;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace RescueCity.Traffic.Tests.PlayMode
{
    public class TrafficPlayModeTests
    {
        [UnityTest]
        public IEnumerator TrafficSystem_SpawnsSpecialFleesAndPullsOver()
        {
            yield return SceneManager.LoadSceneAsync("Main", LoadSceneMode.Single);
            yield return null;
            var state = GameServices.Get<IGameState>();
            var start = state.StartGame(0, true);
            while (!start.IsCompleted) yield return null;

            Assert.IsTrue(GameServices.TryGet<ITrafficService>(out var traffic));
            var suspect = traffic.SpawnSpecial(GameServices.Get<IPlayer>().Position, 60f, 180f, TrafficMode.Flee);
            Assert.IsNotNull(suspect);
            Assert.AreEqual(TrafficMode.Flee, traffic.GetMode(suspect));
            var p0 = suspect.Transform.position;
            yield return new WaitForSeconds(1.2f);
            Assert.Greater(Vector3.Distance(p0, suspect.Transform.position), 1f, "fleeing car should drive");

            traffic.PullOver(suspect);
            Assert.AreEqual(TrafficMode.PullOver, traffic.GetMode(suspect));
            var predicted = traffic.PredictAhead(suspect, 25f);
            Assert.Greater(Vector3.Distance(predicted, suspect.Transform.position), 1f);

            traffic.Release(suspect);
            Assert.IsFalse(suspect.Persistent);
            Assert.AreEqual(TrafficMode.Normal, traffic.GetMode(suspect));
        }
    }
}
