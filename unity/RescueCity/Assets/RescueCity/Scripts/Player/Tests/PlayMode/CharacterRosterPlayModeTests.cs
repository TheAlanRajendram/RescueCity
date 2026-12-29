using System.Collections;
using NUnit.Framework;
using RescueCity.Contracts;
using RescueCity.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace RescueCity.Player.Tests
{
    public class CharacterRosterPlayModeTests
    {
        [UnityTest]
        public IEnumerator Roster_SwapsBetweenThreeHeroes_AndBringsVehicleNearby()
        {
            yield return SceneManager.LoadSceneAsync("Main", LoadSceneMode.Single);
            yield return null;
            var start = GameServices.Get<IGameState>().StartGame(0, true);
            while (!start.IsCompleted) yield return null;

            Assert.IsTrue(GameServices.TryGet<ICharacterRoster>(out var roster));
            var police = roster.GetCharacter(Role.Police);
            var fire = roster.GetCharacter(Role.Fire);
            var medic = roster.GetCharacter(Role.Medic);
            Assert.IsNotNull(police);
            Assert.IsNotNull(fire);
            Assert.IsNotNull(medic);
            Assert.AreNotSame(police, fire);
            Assert.AreNotSame(fire, medic);
            Assert.AreSame(police, GameServices.Get<IPlayer>());

            var vf = GameServices.Get<IVehicleFactory>();

            // Switch to Firefighter: Sam becomes active and the fire truck moves right next to Sam.
            var policePos = police.Position;
            Assert.IsTrue(roster.SwitchTo(Role.Fire, true));
            yield return null;
            Assert.AreSame(fire, GameServices.Get<IPlayer>());
            Assert.AreEqual(Role.Fire, roster.ActiveRole);
            var fireTruck = vf.GetServiceVehicle(Role.Fire);
            Assert.IsNotNull(fireTruck);
            float fireDist = Vector2.Distance(new Vector2(fire.Position.x, fire.Position.z), new Vector2(fireTruck.Transform.position.x, fireTruck.Transform.position.z));
            Assert.LessOrEqual(fireDist, 18f, $"Expected fire truck next to Sam, was {fireDist:0.1} m away");

            // Police officer stayed physically where we left her.
            Assert.Less(Vector3.Distance(police.Position, policePos), 0.5f);

            // Switch to EMT: Leo becomes active and the ambulance moves right next to Leo.
            Assert.IsTrue(roster.SwitchTo(Role.Medic, true));
            yield return null;
            Assert.AreSame(medic, GameServices.Get<IPlayer>());
            var ambulance = vf.GetServiceVehicle(Role.Medic);
            Assert.IsNotNull(ambulance);
            float medDist = Vector2.Distance(new Vector2(medic.Position.x, medic.Position.z), new Vector2(ambulance.Transform.position.x, ambulance.Transform.position.z));
            Assert.LessOrEqual(medDist, 18f, $"Expected ambulance next to Leo, was {medDist:0.1} m away");

            // Entering another hero's vehicle keeps Leo's identity as EMT.
            Assert.IsTrue(medic.EnterVehicle(fireTruck));
            Assert.AreEqual(Role.Medic, medic.Role);
            medic.ExitVehicle();

            // Switch back to Police and verify police car is right next to Maya.
            Assert.IsTrue(roster.SwitchTo(Role.Police, true));
            yield return null;
            Assert.AreSame(police, GameServices.Get<IPlayer>());
            var policeCar = vf.GetServiceVehicle(Role.Police);
            Assert.IsNotNull(policeCar);
            float polDist = Vector2.Distance(new Vector2(police.Position.x, police.Position.z), new Vector2(policeCar.Transform.position.x, policeCar.Transform.position.z));
            Assert.LessOrEqual(polDist, 18f, $"Expected police car next to Maya, was {polDist:0.1} m away");
        }
    }
}
