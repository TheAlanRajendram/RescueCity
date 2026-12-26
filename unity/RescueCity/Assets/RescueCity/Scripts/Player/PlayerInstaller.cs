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

            var character = new GameObject("PlayerCharacter");
            character.transform.SetParent(root.transform, false);
            character.AddComponent<CharacterController>();
            var player = character.AddComponent<PlayerController>();
            player.Input = input.Input;

            if (GameServices.TryGet<IWorldQuery>(out var world)) player.SpawnAt(world.StationEntrance(Role.Police));

            var rigGo = new GameObject("PlayerCameraRig");
            rigGo.transform.SetParent(root.transform, false);
            rigGo.AddComponent<PlayerCameraRig>().Init(player);

            GameServices.Register<IPlayer>(player);
        }
    }
}
