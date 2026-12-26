using RescueCity.Contracts;
using RescueCity.World;
using UnityEngine;

namespace RescueCity.CityWorld
{
    /// <summary>
    /// World stream installer: generates the city, builds it under the scene root (or reuses a city baked into the scene
    /// by <c>CityBakeTool</c>) and registers the real IWorldQuery.
    /// </summary>
    public sealed class CityWorldInstaller : IGameInstaller
    {
        [UnityEngine.Scripting.Preserve]
        public CityWorldInstaller() { }

        public int Order => 0;

        /// <summary>Result of the last runtime build (null when a baked city was reused).</summary>
        public static CityBuildResult LastBuild { get; private set; }

        public void Install(GameContext context)
        {
            var city = CityGen.Generate(context.CitySeed);
            var visuals = FindBaked(context.CitySeed);
            GameObject root;
            if (visuals)
            {
                root = visuals.gameObject;
                LastBuild = null;
                Debug.Log($"[CityWorld] Reusing baked city '{root.name}' (seed {context.CitySeed}).");
            }
            else
            {
                var result = CityBuilder.Build(city, context.Root, new CityBuildOptions());
                LastBuild = result;
                root = result.root;
                visuals = result.visuals;
                Debug.Log($"[CityWorld] {result}");
            }
            var query = new CityWorldQuery(city);
            var runtime = root.GetComponent<CityWorldRuntime>();
            if (!runtime) runtime = root.AddComponent<CityWorldRuntime>();
            runtime.visuals = visuals;
            runtime.query = query;
            GameServices.Register<IWorldQuery>(query);

            var nav = root.GetComponent<CityNavMesh>();
            if (!nav) nav = root.AddComponent<CityNavMesh>();
            nav.Build(city);
        }

        static CityVisuals FindBaked(int seed)
        {
            foreach (var v in Object.FindObjectsByType<CityVisuals>(FindObjectsInactive.Exclude))
                if (v.baked && v.citySeed == seed && v.batches != null && v.batches.Count > 0) return v;
            return null;
        }
    }
}
