using System.Collections.Generic;
using RescueCity.Core;
using UnityEngine;

namespace RescueCity.Contracts
{
    public enum TrafficMode { Normal, Flee, PullOver, Parked, Surrendered }

    /// <summary>Controls civilian traffic, speeders, fleeing suspects, and parked cars.</summary>
    public interface ITrafficService
    {
        IReadOnlyList<IVehicle> Vehicles { get; }
        bool Enabled { get; set; }

        /// <summary>Spawns an AI-driven car on a road edge between minDist and maxDist of a point.</summary>
        IVehicle SpawnSpecial(Vector3 near, float minDist, float maxDist, TrafficMode mode, VehicleModel model = VehicleModel.Sedan, Color? paint = null);

        void SetMode(IVehicle vehicle, TrafficMode mode);
        TrafficMode GetMode(IVehicle vehicle);

        /// <summary>Asks a vehicle to pull over to the right curb and stop.</summary>
        void PullOver(IVehicle vehicle);

        /// <summary>Releases a mission-owned vehicle back to normal despawn rules.</summary>
        void Release(IVehicle vehicle);

        /// <summary>World point a fleeing suspect is heading toward (used for spike strip placement).</summary>
        Vector3 PredictAhead(IVehicle vehicle, float distanceMeters);
    }

    /// <summary>Optional crossing / pedestrian presence provider so traffic stops safely for people on crosswalks.</summary>
    public interface IPedestrianQuery
    {
        /// <summary>True if a pedestrian is directly ahead in the given ground-plane box (center + forward + half extents).</summary>
        bool AnyAhead(Vector3 origin, Vector3 forward, float maxDist, float halfWidth);
    }
}
