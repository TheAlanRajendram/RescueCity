using System;
using RescueCity.Core;
using UnityEngine;

namespace RescueCity.Contracts
{
    public enum VehicleModel { Sedan, Hatch, Van, Pickup, Bus, Police, FireTruck, Ambulance }
    public enum DriverKind { None, Player, AI }

    /// <summary>Normalized driving input. Throttle/brake 0..1, steer -1 (left) .. 1 (right).</summary>
    [Serializable]
    public struct VehicleControls
    {
        public float throttle;
        public float brake;
        public float steer;
        public bool handbrake;

        public static readonly VehicleControls None = default;
        public static readonly VehicleControls Parked = new VehicleControls { brake = 1, handbrake = true };
    }

    /// <summary>Any drivable car/truck. Implemented by the Vehicles stream.</summary>
    public interface IVehicle
    {
        Transform Transform { get; }
        VehicleModel Model { get; }
        bool IsService { get; }
        /// <summary>Only meaningful when IsService is true.</summary>
        Role ServiceRole { get; }
        DriverKind Driver { get; set; }
        VehicleControls Controls { get; set; }
        Vector3 Velocity { get; }
        /// <summary>Signed forward speed in m/s.</summary>
        float ForwardSpeed { get; }
        float SpeedKmh { get; }
        float Length { get; }
        float Width { get; }
        bool SirenOn { get; set; }
        /// <summary>True while the horn is held (audio reads it).</summary>
        bool Horn { get; set; }
        /// <summary>1 = healthy tyres, lower after driving over spike strips.</summary>
        float TireHealth { get; set; }
        /// <summary>Stops despawning by traffic/cleanup systems (mission and player vehicles).</summary>
        bool Persistent { get; set; }
        /// <summary>Free-form tag used by AI/missions, e.g. "suspect", "speeder".</summary>
        string Tag { get; set; }

        /// <summary>Where the driver gets out (left side), with a passenger-side fallback.</summary>
        Pose ExitPose(bool passengerSide);

        /// <summary>Teleports the vehicle and clears its velocity.</summary>
        void Teleport(Vector3 position, float heading);

        /// <summary>Impact strength in m/s and contact point; raised for any collision.</summary>
        event Action<IVehicle, float, Vector3> Impacted;
    }

    /// <summary>Extra abilities of the fire truck.</summary>
    public interface IFireTruck : IVehicle
    {
        /// <summary>Ladder yaw relative to the truck (rad), pitch 0..~1.25 rad, extension 0..1.</summary>
        float LadderYaw { get; set; }
        float LadderPitch { get; set; }
        float LadderExtend { get; set; }
        Vector3 LadderTip { get; }
        /// <summary>True when the ladder is raised or extended (the truck should not drive).</summary>
        bool LadderDeployed { get; }
        /// <summary>Point on the truck where the hose connects.</summary>
        Transform HoseMount { get; }
    }

    /// <summary>Creates vehicles. Implemented by the Vehicles stream.</summary>
    public interface IVehicleFactory
    {
        IVehicle Spawn(VehicleModel model, Vector3 position, float heading, Color? paint = null);
        void Despawn(IVehicle vehicle);

        /// <summary>The parked/assigned police car, fire truck or ambulance (null if none).</summary>
        IVehicle GetServiceVehicle(Role role);

        /// <summary>Replaces the service vehicle with a fresh one at its station (unless the player is driving it).</summary>
        IVehicle RespawnServiceVehicle(Role role);
    }
}
