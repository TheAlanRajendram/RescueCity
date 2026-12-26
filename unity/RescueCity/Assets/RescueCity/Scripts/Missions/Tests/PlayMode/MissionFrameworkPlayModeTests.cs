using System.Collections;
using System.IO;
using NUnit.Framework;
using RescueCity.Contracts;
using RescueCity.Core;
using RescueCity.Progression;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace RescueCity.Missions.Tests.PlayMode
{
    public class MissionFrameworkPlayModeTests
    {
        [UnityTest]
        public IEnumerator JsonSaveService_PersistsAcrossInstances()
        {
            string dir = Path.Combine(Path.GetTempPath(), "rc-save-test-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                var svc = new JsonSaveService(dir);
                var p = new ProgressData { xpPolice = 250, story = 2 };
                p.MarkCompleted("m1");
                var t1 = svc.Save(1, p);
                while (!t1.IsCompleted) yield return null;

                var svc2 = new JsonSaveService(dir);
                var t2 = svc2.Load(1);
                while (!t2.IsCompleted) yield return null;
                Assert.IsNotNull(t2.Result);
                Assert.AreEqual(250, t2.Result.data.xpPolice);
                Assert.AreEqual(2, t2.Result.data.story);
                Assert.AreEqual(1, t2.Result.data.CompletedCount("m1"));

                var t3 = svc2.Delete(1);
                while (!t3.IsCompleted) yield return null;
                var t4 = svc2.Load(1);
                while (!t4.IsCompleted) yield return null;
                Assert.IsNull(t4.Result);
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        [UnityTest]
        public IEnumerator MissionManager_RunsAndRewardsMission()
        {
            yield return SceneManager.LoadSceneAsync("Main", LoadSceneMode.Single);
            yield return null;
            var gs = GameServices.Get<IGameState>();
            var start = gs.StartGame(0, true);
            while (!start.IsCompleted) yield return null;

            var mgr = MissionManager.Instance;
            Assert.IsNotNull(mgr);
            Assert.IsInstanceOf<JsonSaveService>(GameServices.Get<ISaveService>());
            Assert.IsInstanceOf<WorldMarkerService>(GameServices.Get<IMarkerService>());

            int xp0 = gs.Progress.TotalXp;
            bool done = false;
            mgr.StartMission(() => new MissionDef<MissionRuntime>
            {
                id = "smoke",
                title = "Smoke Mission",
                role = Role.Police,
                xp = 120,
                steps =
                {
                    new MissionStep<MissionRuntime>("wait", "Test")
                    {
                        update = (_, __, ___) => done ? StepResult.Done : StepResult.Continue,
                    },
                },
            });
            Assert.IsTrue(mgr.IsActive);
            done = true;
            yield return null;
            yield return null;
            Assert.IsFalse(mgr.IsActive);
            Assert.AreEqual(xp0 + 120, gs.Progress.TotalXp);
        }
    }
}
