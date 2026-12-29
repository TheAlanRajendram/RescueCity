using RescueCity.Contracts;
using RescueCity.Core;
using UnityEngine;

namespace RescueCity.Player
{
    /// <summary>Creates the player, its input service and camera rig, and registers IPlayer.</summary>
    public sealed class PlayerInstaller : IGameInstaller
    {
        [UnityEngine.Scripting.Preserve]
        public PlayerInstaller() { }

        public int Order => 200;

        public void Install(GameContext context)
        {
            var root = new GameObject("Player");
            root.transform.SetParent(context.Root, false);

            var inputGo = new GameObject("PlayerInput");
            inputGo.transform.SetParent(root.transform, false);
            var input = inputGo.AddComponent<PlayerInputService>();

            GameServices.TryGet<IWorldQuery>(out var world);

            PlayerController CreateHero(Role role, string name)
            {
                var go = new GameObject(name);
                go.transform.SetParent(root.transform, false);
                go.AddComponent<CharacterController>();
                var c = go.AddComponent<PlayerController>();
                c.Input = input.Input;
                c.SetRole(role);
                if (world != null) c.SpawnAt(world.StationEntrance(role));
                return c;
            }

            var police = CreateHero(Role.Police, "Hero_Police_Maya");
            var fire = CreateHero(Role.Fire, "Hero_Fire_Sam");
            var medic = CreateHero(Role.Medic, "Hero_EMT_Leo");

            var rigGo = new GameObject("PlayerCameraRig");
            rigGo.transform.SetParent(root.transform, false);
            var rig = rigGo.AddComponent<PlayerCameraRig>();
            rig.Init(police);
            fire.CameraRig = rig;
            medic.CameraRig = rig;

            var rosterGo = new GameObject("CharacterRoster");
            rosterGo.transform.SetParent(root.transform, false);
            var roster = rosterGo.AddComponent<CharacterRoster>();
            roster.Init(rig, police, fire, medic);

            GameServices.Register<IPlayer>(police);
            GameServices.Register<ICharacterRoster>(roster);
        }
    }
}
