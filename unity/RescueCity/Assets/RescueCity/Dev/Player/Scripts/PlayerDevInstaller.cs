using System.Collections.Generic;
using RescueCity.Contracts;
using RescueCity.Contracts.Stubs;
using RescueCity.Core;
using UnityEngine;

namespace RescueCity.Player.Dev
{
    /// <summary>
    /// Player Dev scene content (only when GameContext.DevScene): ground, a station facade, walls, a ramp, stairs and
    /// mock vehicles you can get into. Also shows the interaction prompt on screen.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class PlayerDevInstaller : IGameInstaller
    {
        [UnityEngine.Scripting.Preserve]
        public PlayerDevInstaller() { }

        public int Order => 210;

        /// <summary>The most recently built playground (for tests).</summary>
        public static PlayerDevInstaller Last { get; private set; }

        public MockVehicle PoliceCar, Sedan, FireTruck, Ambulance;
        public readonly List<IInteractable> Interactables = new List<IInteractable>();
        public Pose Spawn;
        public Transform Root;

        public void Install(GameContext context)
        {
            if (!context.DevScene) return;
            Last = this;
            Root = new GameObject("PlayerDevPlayground").transform;
            Root.SetParent(context.Root, false);

            var world = GameServices.Get<IWorldQuery>();
            Spawn = world.StationEntrance(Role.Police);
            var o = Spawn.position;
            var f = Spawn.rotation * Vector3.forward;
            var r = Spawn.rotation * Vector3.right;
            float yaw = Spawn.rotation.eulerAngles.y;

            Box("Ground", Layers.Ground, o + Vector3.down * 0.5f, new Vector3(240f, 1f, 240f), yaw, new Color(0.42f, 0.55f, 0.36f));
            Box("Road", Layers.Ground, o + f * 14f + Vector3.down * 0.49f, new Vector3(240f, 1f, 12f), yaw, new Color(0.25f, 0.26f, 0.28f));

            // Station facade behind the spawn (the door is behind the player).
            Box("Station", Layers.Building, o - f * 7.5f + Vector3.up * 5f, new Vector3(30f, 10f, 10f), yaw, new Color(0.78f, 0.82f, 0.9f));
            Box("StationDoor", Layers.Prop, o - f * 2.45f + Vector3.up * 1.2f, new Vector3(2.4f, 2.4f, 0.1f), yaw, new Color(0.15f, 0.25f, 0.5f));
            Box("StationSign", Layers.Building, o - f * 2.45f + Vector3.up * 3.4f, new Vector3(6f, 1f, 0.1f), yaw, new Color(0.15f, 0.3f, 0.75f));

            // Obstacles, a ramp and stairs to the left of the spawn.
            Box("Wall", Layers.Building, o - r * 10f + f * 3f + Vector3.up * 1.5f, new Vector3(0.5f, 3f, 8f), yaw, new Color(0.85f, 0.75f, 0.6f));
            Box("Crate A", Layers.Prop, o - r * 6f + f * 2f + Vector3.up * 0.5f, Vector3.one, yaw + 15f, new Color(0.7f, 0.5f, 0.3f));
            Box("Crate B", Layers.Prop, o - r * 6.5f + f * 3.4f + Vector3.up * 0.4f, Vector3.one * 0.8f, yaw - 20f, new Color(0.75f, 0.55f, 0.3f));
            var ramp = Box("Ramp", Layers.Ground, o - r * 16f + f * 2f + Vector3.up * 0.9f, new Vector3(3f, 0.3f, 7f), yaw, new Color(0.6f, 0.6f, 0.65f));
            ramp.rotation = Quaternion.Euler(-15f, yaw, 0f);
            for (int i = 0; i < 8; i++)
            {
                float h = 0.18f * (i + 1);
                Box($"Step {i}", Layers.Ground, o - r * 21f + f * (-1f + i * 0.4f) + Vector3.up * (h * 0.5f), new Vector3(3f, h, 0.4f), yaw, new Color(0.7f, 0.7f, 0.72f));
            }
            Box("Platform", Layers.Ground, o - r * 21f + f * 4f + Vector3.up * 0.72f, new Vector3(3f, 1.44f, 4f), yaw, new Color(0.7f, 0.7f, 0.72f));

            // Mock vehicles along the kerb in front of the station.
            float carYaw = yaw + 90f;
            PoliceCar = MockVehicle.Create(VehicleModel.Police, o + f * 9f + r * 4f, carYaw, Root);
            Sedan = MockVehicle.Create(VehicleModel.Sedan, o + f * 9f - r * 7f, carYaw, Root);
            FireTruck = MockVehicle.Create(VehicleModel.FireTruck, o + f * 9f + r * 15f, carYaw, Root);
            Ambulance = MockVehicle.Create(VehicleModel.Ambulance, o + f * 9f + r * 26f, carYaw, Root);

            var registry = GameServices.Get<IInteractionRegistry>();
            foreach (var v in new[] { PoliceCar, Sedan, FireTruck, Ambulance })
            {
                var vehicle = v;
                var item = new SimpleInteractable(
                    vehicle.IsService ? $"Get in the {vehicle.Model}" : "Get in",
                    () => vehicle.transform.position,
                    () => GameServices.Get<IPlayer>().EnterVehicle(vehicle),
                    radius: vehicle.Length * 0.5f + 1.5f,
                    canUse: () => vehicle && vehicle.Driver == DriverKind.None);
                registry.Register(item);
                Interactables.Add(item);
            }

            GameServices.Register<IHud>(new DevPromptHud(Root));
        }

        Transform Box(string name, int layer, Vector3 pos, Vector3 size, float yaw, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.layer = layer;
            go.transform.SetParent(Root, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            go.transform.localScale = size;
            var mat = new Material(go.GetComponent<Renderer>().sharedMaterial) { color = color };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go.transform;
        }
    }

    /// <summary>Logging HUD that also draws the interaction prompt (Dev scene only).</summary>
    public sealed class DevPromptHud : LogHud, IHud
    {
        readonly DevPromptView _view;

        public DevPromptHud(Transform root)
        {
            _view = new GameObject("DevPromptHud").AddComponent<DevPromptView>();
            _view.transform.SetParent(root, false);
        }

        public string Prompt => _view.prompt;

        void IHud.SetPrompt(string text, string actionName) => _view.prompt = text;
    }

    public sealed class DevPromptView : MonoBehaviour
    {
        public string prompt;
        GUIStyle _style;

        void OnGUI()
        {
            string role = GameServices.TryGet<IPlayer>(out var p) ? $"{p.Role}{(p.InVehicle ? $" – driving {p.Vehicle.Model} {p.Vehicle.SpeedKmh:0} km/h{(p.Vehicle.SirenOn ? " (siren)" : "")}" : "")}" : "";
            _style ??= new GUIStyle(GUI.skin.box) { fontSize = 22, alignment = TextAnchor.MiddleCenter };
            GUI.Box(new Rect(10, 10, 460, 40), role, _style);
            if (string.IsNullOrEmpty(prompt)) return;
            var rect = new Rect(Screen.width * 0.5f - 200, Screen.height - 120, 400, 50);
            GUI.Box(rect, $"[E] {prompt}", _style);
        }
    }
}
