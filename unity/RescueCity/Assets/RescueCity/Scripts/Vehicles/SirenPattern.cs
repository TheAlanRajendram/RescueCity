using RescueCity.Contracts;

namespace RescueCity.Vehicles
{
    /// <summary>Flash patterns of the light bars (pure functions of time so they are easy to test and sync).</summary>
    public static class SirenPattern
    {
        public static float Period(VehicleModel model) => model == VehicleModel.FireTruck ? 0.8f : model == VehicleModel.Ambulance ? 1.2f : 0.9f;

        /// <summary>Which colour groups are lit at time t (seconds since the siren was switched on).</summary>
        public static void Evaluate(VehicleModel model, float t, out bool red, out bool blue)
        {
            float period = Period(model);
            float p = (t % period) / period;
            if (p < 0f) p += 1f;
            switch (model)
            {
                case VehicleModel.FireTruck:
                    // Wig-wag with a triple strobe on each side.
                    red = p < 0.5f && (p % 0.1667f) < 0.11f;
                    blue = p >= 0.5f && ((p - 0.5f) % 0.1667f) < 0.11f;
                    break;
                case VehicleModel.Ambulance:
                    // Quad flash red, quad flash blue.
                    red = p < 0.45f && (p % 0.1125f) < 0.07f;
                    blue = p >= 0.5f && p < 0.95f && ((p - 0.5f) % 0.1125f) < 0.07f;
                    break;
                default:
                    // Police double-flash: red twice, blue twice, then both together.
                    red = p < 0.08f || (p > 0.13f && p < 0.21f) || (p > 0.78f && p < 0.86f);
                    blue = (p > 0.39f && p < 0.47f) || (p > 0.52f && p < 0.6f) || (p > 0.78f && p < 0.86f);
                    break;
            }
        }
    }
}
