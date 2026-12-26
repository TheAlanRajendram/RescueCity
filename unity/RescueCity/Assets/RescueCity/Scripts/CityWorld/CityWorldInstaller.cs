using RescueCity.Contracts;
using RescueCity.World;
using UnityEngine;

namespace RescueCity.CityWorld
{
    /// <summary>World stream installer: generates the city, builds it under the scene root and registers the real IWorldQuery.</summary>
    public sealed class CityWorldInstaller : IGameInstaller
    {
        [UnityEngine.Scripting.Preserve]
        public CityWorldInstaller() { }

        public int Order => 0;

        /// <summary>Result of the last install (build statistics, root object).</summary>
        public static CityBuildResult LastBuild { get; private set; }

        public void Install(GameContext context)
        {
            var city = CityGen.Generate(context.CitySeed);
            var result = CityBuilder.Build(city, context.Root, new CityBuildOptions());
            LastBuild = result;
            var query = new CityWorldQuery(city);
            var runtime = result.root.AddComponent<CityWorldRuntime>();
            runtime.visuals = result.visuals;
            runtime.query = query;
            GameServices.Register<IWorldQuery>(query);
            Debug.Log($"[CityWorld] {result}");
        }
    }
}
