using RescueCity.Contracts;
using UnityEngine;

namespace RescueCity.Bootstrap
{
    /// <summary>
    /// Single owner of IHud.SetVehicle: speed and siren from the player's vehicle.
    /// Missions add tool chips and radar readouts through the static properties instead of calling SetVehicle.
    /// </summary>
    public sealed class VehicleHudFeeder : MonoBehaviour
    {
        /// <summary>Extra chips such as "Spikes x2 [G]" or "Ladder [F]"; set by missions, null for none.</summary>
        public static string[] Tools;

        /// <summary>Police radar readout, or null.</summary>
        public static string Radar;

        float _next;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            Tools = null;
            Radar = null;
        }

        void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.1f;
            if (!GameServices.TryGet<IHud>(out var hud) || !GameServices.TryGet<IPlayer>(out var player)) return;
            var v = player.InVehicle ? player.Vehicle : null;
            hud.SetVehicle(new VehicleHudInfo
            {
                inVehicle = v != null,
                speedKmh = v != null ? v.SpeedKmh : 0f,
                sirenOn = v != null && v.IsService && v.SirenOn,
                tools = Tools ?? System.Array.Empty<string>(),
                radar = v != null ? Radar : null,
            });
        }
    }
}
