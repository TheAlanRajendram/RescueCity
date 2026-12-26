using NUnit.Framework;
using RescueCity.Contracts;
using RescueCity.Contracts.Stubs;
using RescueCity.World;
using UnityEngine;

namespace RescueCity.Tests
{
    public class ContractTests
    {
        [TearDown]
        public void Cleanup() => GameServices.Clear();

        [Test]
        public void SignalCycle_AlternatesAxes()
        {
            var s = new SignalCycle();
            Assert.AreEqual(2, s.State(false));
            Assert.AreEqual(0, s.State(true));
            s.Update(SignalCycle.Green + 0.5f);
            Assert.AreEqual(1, s.State(false));
            s.Update(SignalCycle.Yellow + SignalCycle.AllRed);
            Assert.AreEqual(0, s.State(false));
            Assert.AreEqual(2, s.State(true));
            s.Update(SignalCycle.Half);
            Assert.AreEqual(2, s.State(false));
        }

        [Test]
        public void GameServices_RegisterReplaceAndUnregister()
        {
            var a = new LogHud();
            var b = new LogHud();
            GameServices.Register<IHud>(a);
            GameServices.Register<IHud>(b);
            Assert.AreSame(b, GameServices.Get<IHud>());
            GameServices.Unregister<IHud>(a);
            Assert.AreSame(b, GameServices.Get<IHud>(), "unregistering a replaced service must not remove the current one");
            GameServices.Unregister<IHud>(b);
            Assert.IsFalse(GameServices.Has<IHud>());
        }

        [Test]
        public void InteractionRegistry_PrefersPriorityThenDistance()
        {
            var reg = new SimpleInteractionRegistry();
            var near = new SimpleInteractable("near", () => new Vector3(1, 0, 0), () => { });
            var far = new SimpleInteractable("far", () => new Vector3(2, 0, 0), () => { });
            var important = new SimpleInteractable("important", () => new Vector3(2.4f, 0, 0), () => { }, priority: 1);
            var car = new SimpleInteractable("car", () => Vector3.zero, () => { }, inVehicle: true);
            reg.Register(near);
            reg.Register(far);
            Assert.AreEqual("near", reg.FindBest(Vector3.zero, false).Label);
            reg.Register(important);
            Assert.AreEqual("important", reg.FindBest(Vector3.zero, false).Label);
            reg.Register(car);
            Assert.AreEqual("car", reg.FindBest(Vector3.zero, true).Label);
            Assert.IsNull(reg.FindBest(new Vector3(50, 0, 0), false));
        }

        [Test]
        public void StubWorld_ExposesStations()
        {
            var w = new StubWorldQuery(2026);
            var p = w.StationEntrance(Core.Role.Police);
            Assert.AreEqual(-310f, p.position.x, 0.01f);
            Assert.IsTrue(w.IsOnRoad(CityGen.RoadPos(3), 40f));
        }
    }
}
