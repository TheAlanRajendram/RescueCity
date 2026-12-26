using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RescueCity.Core;
using RescueCity.Fire;
using RescueCity.Missions;
using RescueCity.Progression;
using RescueCity.World;

namespace RescueCity.Tests
{
    public class LogicTests
    {
        class Ctx
        {
            public bool arrived;
            public List<string> log = new List<string>();
        }

        static MissionDef<Ctx> Def(params MissionStep<Ctx>[] steps) => new MissionDef<Ctx>
        {
            id = "test", title = "Test", role = Role.Police, xp = 100, steps = steps.ToList(), cleanup = c => c.log.Add("cleanup"),
        };

        [Test]
        public void MissionRunner_AdvancesAndCleansUpOnce()
        {
            var ctx = new Ctx();
            var drive = new MissionStep<Ctx>("drive", "Drive")
            {
                update = (c, _, __) => c.arrived ? StepResult.Done : StepResult.Continue,
                exit = (c, _) => c.log.Add("exit-drive"),
            };
            var timed = new MissionStep<Ctx>("timed")
            {
                objective = c => $"Hurry {c.log.Count}",
                enter = (_, r) => r.StartTimer(5),
                update = (_, __, r) => r.stepElapsed > 2 ? StepResult.Done : StepResult.Continue,
            };
            var r = new MissionRunner<Ctx>(Def(drive, timed), ctx);
            r.Update(1);
            Assert.AreEqual("Drive", r.Objective);
            ctx.arrived = true;
            r.Update(0.1f);
            Assert.AreEqual("timed", r.Step.id);
            Assert.AreEqual("Hurry 1", r.Objective);
            for (int i = 0; i < 30; i++) r.Update(0.1f);
            Assert.AreEqual(MissionState.Success, r.state);
            CollectionAssert.AreEqual(new[] { "exit-drive", "cleanup" }, ctx.log);
        }

        [Test]
        public void MissionRunner_FailsWhenTimerRunsOut()
        {
            var ctx = new Ctx();
            var wait = new MissionStep<Ctx>("wait", "Wait") { enter = (_, run) => run.StartTimer(1) };
            var r = new MissionRunner<Ctx>(Def(wait), ctx);
            r.Update(0.6f);
            Assert.AreEqual(MissionState.Running, r.state);
            r.Update(0.6f);
            Assert.AreEqual(MissionState.Failed, r.state);
            Assert.AreEqual("Time ran out!", r.failReason);
            CollectionAssert.AreEqual(new[] { "cleanup" }, ctx.log);
        }

        [Test]
        public void MissionRunner_SupportsGotoAndFail()
        {
            var ctx = new Ctx();
            var r = new MissionRunner<Ctx>(Def(
                new MissionStep<Ctx>("a", "A") { update = (_, __, ___) => StepResult.Goto("c") },
                new MissionStep<Ctx>("b", "B"),
                new MissionStep<Ctx>("c", "C") { update = (_, __, ___) => StepResult.Fail("Suspect got away") }), ctx);
            r.Update(0.1f);
            Assert.AreEqual("c", r.Step.id);
            r.Update(0.1f);
            Assert.AreEqual(MissionState.Failed, r.state);
            Assert.AreEqual("Suspect got away", r.failReason);
        }

        [Test]
        public void Progression_LevelsRanksAndUnlocks()
        {
            Assert.AreEqual(1, ProgressionRules.RoleLevel(0));
            Assert.AreEqual(1, ProgressionRules.RoleLevel(299));
            Assert.AreEqual(2, ProgressionRules.RoleLevel(300));
            Assert.AreEqual(3, ProgressionRules.RoleLevel(900));
            Assert.AreEqual(2, ProgressionRules.RankIndex(950));
            var p = new ProgressData();
            var r1 = ProgressionRules.AddXp(p, Role.Police, 320);
            Assert.AreEqual("Rookie", r1.rankUp?.title);
            Assert.AreEqual((Role.Police, 2), r1.levelUp);
            CollectionAssert.AreEqual(new[] { "police_spikes" }, r1.unlocked.Select(u => u.id));
            var r2 = ProgressionRules.AddXp(p, Role.Police, 10);
            Assert.IsEmpty(r2.unlocked);
            Assert.IsNull(r2.rankUp);
        }

        [Test]
        public void Progression_SanitizeRepairsBrokenSaves()
        {
            var p = new ProgressData { xpFire = -5, completedIds = new List<string> { "a", "b" }, completedCounts = new List<int> { 2 }, unlocks = null, timeOfDay = 99 };
            p.Sanitize();
            Assert.AreEqual(0, p.xpFire);
            Assert.AreEqual(2, p.completedCounts.Count);
            Assert.IsNotNull(p.unlocks);
            Assert.AreEqual(9.5f, p.timeOfDay);
        }

        static Building House() => new Building { id = 0, x = 0, z = 0, w = 12, d = 12, h = 7, kind = BuildingKind.House, gableRoof = true, flammable = true };

        [Test]
        public void Fire_GrowsAndSpreadsWhenLeftAlone()
        {
            var sim = new FireSim(1);
            sim.AddBuilding(House());
            sim.IgniteNear(0, 0, -6, 1);
            for (int i = 0; i < 600; i++) sim.Update(0.1f);
            Assert.Greater(sim.LitCount(), 3);
        }

        [Test]
        public void Fire_IsExtinguishedBySprayingAtIt()
        {
            var sim = new FireSim(1);
            sim.AddBuilding(House());
            sim.IgniteNear(0, 0, -6, 2);
            for (int i = 0; i < 600 && !sim.IsOut; i++)
            {
                sim.Update(0.05f);
                var hot = sim.cells.OrderByDescending(c => c.intensity).First();
                float dx = hot.x, dz = hot.z + 16, len = (float)System.Math.Sqrt(dx * dx + dz * dz);
                sim.Spray(0, 1.5f, -16, dx / len, 0, dz / len, 25, 1.5f, 0.05f);
            }
            Assert.IsTrue(sim.IsOut);
        }
    }
}
