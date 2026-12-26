using RescueCity.Contracts;
using UnityEngine;

namespace RescueCity.Vehicles
{
    /// <summary>Registers the vehicle factory and parks the police car, fire truck and ambulance at their stations.</summary>
    public sealed class VehiclesInstaller : IGameInstaller
    {
        [UnityEngine.Scripting.Preserve]
        public VehiclesInstaller() { }

        public int Order => 100;

        public void Install(GameContext context)
        {
            var go = new GameObject("Vehicles");
            go.transform.SetParent(context.Root, false);
            var factory = go.AddComponent<VehicleFactory>();
            GameServices.Register<IVehicleFactory>(factory);
            factory.SpawnServiceVehicles();
        }
    }
}
