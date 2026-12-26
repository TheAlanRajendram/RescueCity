using RescueCity.Contracts;
using RescueCity.Core;
using RescueCity.World;
using UnityEngine;

namespace RescueCity.CityWorld
{
    /// <summary>The real <see cref="IWorldQuery"/>: analytic ground/road rules that match the built geometry and colliders.</summary>
    public sealed class CityWorldQuery : IWorldQuery
    {
        public readonly SignalCycle Signals = new SignalCycle();
        public City City { get; }

        public CityWorldQuery(City city) => City = city;

        public float GroundHeight(float x, float z) => CityLayout.GroundHeight(City, x, z);

        public bool IsOnRoad(float x, float z) => CityLayout.IsOnRoad(City, x, z);

        public SignalColor Signal(SignalAxis axis) => (SignalColor)Signals.State(axis == SignalAxis.EastWest);

        public Pose StationEntrance(Role role)
        {
            var s = City.StationFor(role).entrance;
            return WorldMath.SpotToPose(s, GroundHeight(s.x, s.z));
        }

        public bool PedestrianNavMeshReady => CityNavMesh.Ready;

        public Pose StationVehicleSpot(Role role)
        {
            var s = City.StationFor(role).vehicle;
            return WorldMath.SpotToPose(s, GroundHeight(s.x, s.z));
        }
    }
}
