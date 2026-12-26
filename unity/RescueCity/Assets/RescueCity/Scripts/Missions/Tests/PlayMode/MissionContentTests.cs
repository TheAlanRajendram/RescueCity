using System.Collections;
using NUnit.Framework;
using RescueCity.Contracts;
using RescueCity.Missions.Content;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace RescueCity.Missions.Tests.PlayMode
{
    public class MissionContentTests
    {
        [UnityTest]
        public IEnumerator AllMissions_StartTickAndAbortCleanly()
        {
            yield return SceneManager.LoadSceneAsync("Main", LoadSceneMode.Single);
            yield return null;
            var gs = GameServices.Get<IGameState>();
            var start = gs.StartGame(0, true);
            while (!start.IsCompleted) yield return null;

            var mgr = MissionManager.Instance;
            Assert.IsNotNull(mgr);
            Assert.AreEqual(4, mgr.StoryMissions.Count);

            var factories = new System.Func<MissionDef<MissionRuntime>>[]
            {
                () => PoliceMissions.CreatePursuit(11),
                () => PoliceMissions.CreatePatrol(12),
                () => PoliceMissions.CreateLostAndFound(13),
                () => FireMissions.CreateBuildingFire(14),
                () => FireMissions.CreateLadderRescue(15, true),
                () => FireMissions.CreateLadderRescue(16, false),
                () => MedicMissions.CreateTransport(17),
            };

            foreach (var f in factories)
            {
                mgr.StartMission(f);
                yield return null;
                yield return null;
                Assert.IsTrue(mgr.IsActive, $"mission did not start: {mgr.ActiveTitle}");
                mgr.Abort();
                Assert.IsFalse(mgr.IsActive);
                gs.Rain = 0f;
            }

            foreach (var st in mgr.StoryMissions)
            {
                mgr.StartMission(st.create);
                yield return null;
                Assert.IsTrue(mgr.IsActive, $"story mission did not start: {st.id}");
                mgr.Abort();
                gs.Rain = 0f;
            }
        }
    }
}
