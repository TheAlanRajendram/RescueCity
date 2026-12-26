using RescueCity.Core;
using RescueCity.World;
using UnityEngine;

namespace RescueCity.Contracts
{
    public enum SignalColor { Red, Yellow, Green }
    public enum SignalAxis { NorthSouth, EastWest }

    /// <summary>Read-only queries about the city. Implemented by the World stream; a data-only stub exists.</summary>
    public interface IWorldQuery
    {
        /// <summary>The generated city layout (pure data, meters; x right, z forward, y up).</summary>
        City City { get; }

        /// <summary>Ground height at a point (roads/sidewalks are near 0).</summary>
        float GroundHeight(float x, float z);

        bool IsOnRoad(float x, float z);

        /// <summary>Current state of the synchronized traffic-signal cycle for an axis.</summary>
        SignalColor Signal(SignalAxis axis);

        /// <summary>World-space entrance of the police/fire station or hospital.</summary>
        Pose StationEntrance(Role role);

        /// <summary>Where that service's vehicle is parked at its station.</summary>
        Pose StationVehicleSpot(Role role);

        /// <summary>True once the pedestrian NavMesh (sidewalks, parks, crosswalks) is built. False when there is none.</summary>
        bool PedestrianNavMeshReady { get; }
    }

    public static class WorldMath
    {
        public static Vector3 ToWorld(Vec2 p, float y = 0f) => new Vector3(p.x, y, p.z);
        public static Vec2 ToVec2(Vector3 v) => new Vec2(v.x, v.z);

        /// <summary>Converts a logic heading (radians, forward = (sin, cos)) to a Unity rotation.</summary>
        public static Quaternion HeadingToRotation(float heading) => Quaternion.Euler(0f, heading * Mathf.Rad2Deg, 0f);

        public static float RotationToHeading(Quaternion q) => q.eulerAngles.y * Mathf.Deg2Rad;

        public static Pose SpotToPose(Spot s, float y = 0f) => new Pose(new Vector3(s.x, y, s.z), HeadingToRotation(s.heading));
    }
}
