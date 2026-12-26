using System;
using RescueCity.Contracts;
using RescueCity.Core;

namespace RescueCity.Vehicles
{
    /// <summary>Tuning for one vehicle model (meters, kg, m/s, m/s², radians). Values ported from the browser prototype.</summary>
    [Serializable]
    public struct CarSpec
    {
        public float length;
        public float width;
        public float height;
        public float mass;
        /// <summary>Top speed in m/s with healthy tyres.</summary>
        public float maxSpeed;
        public float accel;
        public float brake;
        public float reverseMax;
        public float wheelBase;
        public float maxSteer;
        /// <summary>Lateral grip: how quickly sideways sliding decays (1/s).</summary>
        public float grip;

        public CarSpec(float length, float width, float height, float mass, float maxSpeed, float accel, float brake, float reverseMax, float wheelBase, float maxSteer, float grip)
        {
            this.length = length;
            this.width = width;
            this.height = height;
            this.mass = mass;
            this.maxSpeed = maxSpeed;
            this.accel = accel;
            this.brake = brake;
            this.reverseMax = reverseMax;
            this.wheelBase = wheelBase;
            this.maxSteer = maxSteer;
            this.grip = grip;
        }
    }

    public static class VehicleSpecs
    {
        public static readonly CarSpec Sedan = new CarSpec(4.5f, 1.9f, 1.45f, 1300, 30, 7, 14, 7, 2.7f, 0.6f, 9);
        public static readonly CarSpec Hatch = new CarSpec(3.9f, 1.8f, 1.5f, 1100, 27, 7.5f, 14, 7, 2.4f, 0.62f, 9);
        public static readonly CarSpec Van = new CarSpec(5.2f, 2.05f, 2.2f, 2000, 24, 5, 11, 6, 3.2f, 0.55f, 8);
        public static readonly CarSpec Pickup = new CarSpec(5.1f, 2.0f, 1.8f, 1800, 28, 6.5f, 12, 7, 3.1f, 0.56f, 8.5f);
        /// <summary>12 m city bus: slow, heavy, but turns tight enough for city corners.</summary>
        public static readonly CarSpec Bus = new CarSpec(12f, 2.55f, 3.15f, 12000, 19, 3.6f, 9, 5, 6.0f, 0.62f, 7.5f);
        public static readonly CarSpec Police = new CarSpec(4.8f, 1.95f, 1.5f, 1600, 42, 11, 18, 9, 2.85f, 0.6f, 10);
        public static readonly CarSpec FireTruck = new CarSpec(8.8f, 2.5f, 3.1f, 9000, 31, 6.5f, 12, 6, 5.0f, 0.55f, 8);
        public static readonly CarSpec Ambulance = new CarSpec(6.0f, 2.2f, 2.7f, 3000, 36, 8.5f, 15, 7, 3.6f, 0.56f, 9);

        public static CarSpec For(VehicleModel model)
        {
            switch (model)
            {
                case VehicleModel.Sedan: return Sedan;
                case VehicleModel.Hatch: return Hatch;
                case VehicleModel.Van: return Van;
                case VehicleModel.Pickup: return Pickup;
                case VehicleModel.Bus: return Bus;
                case VehicleModel.Police: return Police;
                case VehicleModel.FireTruck: return FireTruck;
                case VehicleModel.Ambulance: return Ambulance;
                default: throw new ArgumentOutOfRangeException(nameof(model), model, null);
            }
        }

        public static bool IsService(VehicleModel model) => model == VehicleModel.Police || model == VehicleModel.FireTruck || model == VehicleModel.Ambulance;

        public static Role RoleFor(VehicleModel model) => model == VehicleModel.FireTruck ? Role.Fire : model == VehicleModel.Ambulance ? Role.Medic : Role.Police;

        public static VehicleModel ServiceModel(Role role) => role == Role.Fire ? VehicleModel.FireTruck : role == Role.Medic ? VehicleModel.Ambulance : VehicleModel.Police;

        public static string CatalogKey(VehicleModel model)
        {
            switch (model)
            {
                case VehicleModel.Sedan: return CatalogKeys.VehicleSedan;
                case VehicleModel.Hatch: return CatalogKeys.VehicleHatch;
                case VehicleModel.Van: return CatalogKeys.VehicleVan;
                case VehicleModel.Pickup: return CatalogKeys.VehiclePickup;
                case VehicleModel.Bus: return CatalogKeys.VehicleBus;
                case VehicleModel.Police: return CatalogKeys.VehiclePolice;
                case VehicleModel.FireTruck: return CatalogKeys.VehicleFireTruck;
                case VehicleModel.Ambulance: return CatalogKeys.VehicleAmbulance;
                default: return null;
            }
        }

        /// <summary>Friendly name for prompts ("Get in the police car").</summary>
        public static string DisplayName(VehicleModel model)
        {
            switch (model)
            {
                case VehicleModel.Police: return "police car";
                case VehicleModel.FireTruck: return "fire truck";
                case VehicleModel.Ambulance: return "ambulance";
                case VehicleModel.Bus: return "bus";
                case VehicleModel.Van: return "van";
                case VehicleModel.Pickup: return "pickup";
                default: return "car";
            }
        }
    }
}
