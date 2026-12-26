using RescueCity.Contracts;
using RescueCity.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RescueCity.Vehicles.Dev
{
    /// <summary>
    /// Vehicles Dev scene only: a flat ground with grey building blocks for the whole stub city, plus a fenced test arena
    /// east of the city with walls, concrete blocks and parked cars, and a keyboard/gamepad driver.
    /// </summary>
    public sealed class VehiclesDevArenaInstaller : IGameInstaller
    {
        public const string SceneName = "VehiclesDev";
        public static readonly Vector3 ArenaCenter = new Vector3(CityGen.CITY_MAX + 140f, 0f, 0f);
        public const float ArenaSize = 110f;

        [UnityEngine.Scripting.Preserve]
        public VehiclesDevArenaInstaller() { }

        // Before VehiclesInstaller (100) so the ground exists when service vehicles are parked.
        public int Order => 50;

        public void Install(GameContext context)
        {
            if (SceneManager.GetActiveScene().name != SceneName) return;
            var root = new GameObject("VehiclesDevArena").transform;
            root.SetParent(context.Root, false);
            Build(root, GameServices.Get<IWorldQuery>().City);
            var driver = new GameObject("DevVehicleDriver").AddComponent<DevVehicleDriver>();
            driver.transform.SetParent(root, false);
            driver.spawnPoint = ArenaCenter + new Vector3(-ArenaSize / 2 + 12f, 0f, -ArenaSize / 2 + 12f);
            driver.spawnHeading = Mathf.PI / 4f;
        }

        static Material Mat(Color c, float smooth = 0.2f)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var m = new Material(shader);
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smooth);
            return m;
        }

        static GameObject Box(Transform parent, string name, Vector3 center, Vector3 size, Material mat, int layer, bool collider = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.layer = layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!collider) Object.Destroy(go.GetComponent<Collider>());
            return go;
        }

        public static void Build(Transform root, City city)
        {
            var grass = Mat(new Color(0.36f, 0.55f, 0.3f));
            var asphalt = Mat(new Color(0.16f, 0.17f, 0.19f), 0.35f);
            var concrete = Mat(new Color(0.72f, 0.72f, 0.7f));
            var stripe = Mat(new Color(0.95f, 0.85f, 0.2f));
            var wall = Mat(new Color(0.85f, 0.42f, 0.18f));
            var buildingMats = new[] { Mat(new Color(0.82f, 0.78f, 0.7f)), Mat(new Color(0.7f, 0.76f, 0.82f)), Mat(new Color(0.86f, 0.7f, 0.62f)), Mat(new Color(0.75f, 0.8f, 0.72f)) };

            // One big ground slab (top at y = 0) covering the city and the arena.
            float minX = CityGen.WORLD_MIN_X - 20f, maxX = ArenaCenter.x + ArenaSize, minZ = CityGen.WATER_Z - 20f, maxZ = CityGen.WORLD_MAX_Z + 20f;
            Box(root, "Ground", new Vector3((minX + maxX) / 2, -0.5f, (minZ + maxZ) / 2), new Vector3(maxX - minX, 1f, maxZ - minZ), grass, Layers.Ground);

            var roads = new GameObject("Roads").transform;
            roads.SetParent(root, false);
            float span = CityGen.CITY_MAX - CityGen.CITY_MIN;
            for (int i = 0; i <= CityGen.GRID; i++)
            {
                float p = CityGen.RoadPos(i);
                Box(roads, "RoadNS" + i, new Vector3(p, 0.005f, 0f), new Vector3(CityGen.ROAD_W, 0.01f, span), asphalt, Layers.Ground, false);
                Box(roads, "RoadEW" + i, new Vector3(0f, 0.006f, p), new Vector3(span, 0.01f, CityGen.ROAD_W), asphalt, Layers.Ground, false);
            }

            var blocks = new GameObject("Buildings").transform;
            blocks.SetParent(root, false);
            int k = 0;
            foreach (var c in city.colliders)
            {
                float w = c.maxX - c.minX, d = c.maxZ - c.minZ;
                Box(blocks, "Building" + k, new Vector3((c.minX + c.maxX) / 2, c.height / 2, (c.minZ + c.maxZ) / 2), new Vector3(w, c.height, d), buildingMats[k % buildingMats.Length], Layers.Building);
                k++;
            }

            // Fenced test arena: asphalt pad, low walls, concrete blocks in a slalom, a few parked civilians.
            var arena = new GameObject("Arena").transform;
            arena.SetParent(root, false);
            arena.localPosition = ArenaCenter;
            float h = ArenaSize / 2f;
            Box(arena, "Pad", new Vector3(0, 0.004f, 0), new Vector3(ArenaSize, 0.01f, ArenaSize), asphalt, Layers.Ground, false);
            Box(arena, "WallN", new Vector3(0, 1f, h), new Vector3(ArenaSize + 2, 2f, 1f), wall, Layers.Building);
            Box(arena, "WallS", new Vector3(0, 1f, -h), new Vector3(ArenaSize + 2, 2f, 1f), wall, Layers.Building);
            Box(arena, "WallE", new Vector3(h, 1f, 0), new Vector3(1f, 2f, ArenaSize + 2), wall, Layers.Building);
            Box(arena, "WallW", new Vector3(-h, 1f, 0), new Vector3(1f, 2f, ArenaSize + 2), wall, Layers.Building);
            for (int i = 0; i < 6; i++)
                Box(arena, "Slalom" + i, new Vector3(-h + 20f + i * 12f, 0.5f, -10f + (i % 2) * 4f), new Vector3(1.2f, 1f, 1.2f), concrete, Layers.Building);
            Box(arena, "BigBlock", new Vector3(20f, 2f, 25f), new Vector3(8f, 4f, 8f), concrete, Layers.Building);
            for (int i = 0; i < 10; i++)
                Box(arena, "ParkingLine" + i, new Vector3(-30f + i * 6f, 0.012f, 34f), new Vector3(0.15f, 0.01f, 5.5f), stripe, Layers.Ground, false);
        }

        /// <summary>Parked cars in the arena's parking row (called by the driver once the factory exists).</summary>
        public static void SpawnParked(IVehicleFactory factory)
        {
            var models = new[] { VehicleModel.Sedan, VehicleModel.Hatch, VehicleModel.Van, VehicleModel.Pickup, VehicleModel.Sedan, VehicleModel.Hatch };
            for (int i = 0; i < models.Length; i++)
            {
                var pos = ArenaCenter + new Vector3(-27f + i * 6f, 0f, 34f);
                var v = factory.Spawn(models[i], pos, 0f);
                v.Persistent = true;
            }
            var bus = factory.Spawn(VehicleModel.Bus, ArenaCenter + new Vector3(-40f, 0f, 10f), 0f);
            bus.Persistent = true;
        }
    }
}
