using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using RescueCity.Core;
using UnityEngine;

namespace RescueCity.CityWorld
{
    /// <summary>
    /// All procedural city textures. Painting runs on worker threads (pure C#); only the GPU upload happens on the main
    /// thread. Textures do not depend on the city seed.
    /// </summary>
    public sealed class CityTextureLibrary
    {
        public Texture2D asphalt, asphaltN, pavers, paversN, concrete, concreteN, plaza, plazaN, grass, grassMacro, gravel, sand,
            roofTiles, roofTilesN, flatRoof, container, containerN, water, awnings, storefront, storefrontNight, shopSigns, helipad;
        public readonly Dictionary<Role, Texture2D> stationSigns = new Dictionary<Role, Texture2D>();
        public readonly Dictionary<FacadeKind, FacadeSet> facades = new Dictionary<FacadeKind, FacadeSet>();
        public readonly List<Texture2D> all = new List<Texture2D>();

        /// <summary>Milliseconds spent painting (wall clock) and uploading.</summary>
        public double paintMs, uploadMs;

        public static CityTextureLibrary Generate(bool parallel = true)
        {
            var lib = new CityTextureLibrary();
            var jobs = new List<(Func<TexData[]> paint, Action<Texture2D[]> assign)>();
            void Job(Func<TexData[]> paint, Action<Texture2D[]> assign) => jobs.Add((paint, assign));

            foreach (FacadeKind k in Enum.GetValues(typeof(FacadeKind)))
            {
                var kind = k;
                var tile = CityTextures.FacadeTile(kind);
                Job(() =>
                {
                    var f = CityTextures.Facade(kind);
                    return new[] { f.albedo, f.normal, f.night };
                }, t => lib.facades[kind] = new FacadeSet { albedo = t[0], normal = t[1], night = t[2], tileW = tile.x, tileH = tile.y });
            }
            Job(() => { var (a, n) = CityTextures.Storefronts(); return new[] { a, n }; }, t => { lib.storefront = t[0]; lib.storefrontNight = t[1]; });
            Job(() => { var a = CityTextures.Asphalt(out var n); return new[] { a, n }; }, t => { lib.asphalt = t[0]; lib.asphaltN = t[1]; });
            Job(() => { var a = CityTextures.Pavers(out var n); return new[] { a, n }; }, t => { lib.pavers = t[0]; lib.paversN = t[1]; });
            Job(() => { var a = CityTextures.Concrete(out var n); return new[] { a, n }; }, t => { lib.concrete = t[0]; lib.concreteN = t[1]; });
            Job(() => { var a = CityTextures.Plaza(out var n); return new[] { a, n }; }, t => { lib.plaza = t[0]; lib.plazaN = t[1]; });
            Job(() => new[] { CityTextures.Grass() }, t => lib.grass = t[0]);
            Job(() => new[] { CityTextures.GrassMacro() }, t => lib.grassMacro = t[0]);
            Job(() => new[] { CityTextures.Gravel() }, t => lib.gravel = t[0]);
            Job(() => new[] { CityTextures.Sand() }, t => lib.sand = t[0]);
            Job(() => { var a = CityTextures.RoofTiles(out var n); return new[] { a, n }; }, t => { lib.roofTiles = t[0]; lib.roofTilesN = t[1]; });
            Job(() => new[] { CityTextures.FlatRoof() }, t => lib.flatRoof = t[0]);
            Job(() => { var a = CityTextures.ContainerRibs(out var n); return new[] { a, n }; }, t => { lib.container = t[0]; lib.containerN = t[1]; });
            Job(() => new[] { CityTextures.WaterNormal() }, t => lib.water = t[0]);
            Job(() => new[] { CityTextures.Awnings() }, t => lib.awnings = t[0]);
            Job(() => new[] { CityTextures.ShopSigns() }, t => lib.shopSigns = t[0]);
            Job(() => new[] { CityTextures.Helipad() }, t => lib.helipad = t[0]);
            foreach (Role r in Enum.GetValues(typeof(Role)))
            {
                var role = r;
                Job(() => new[] { CityTextures.StationSign(role) }, t => lib.stationSigns[role] = t[0]);
            }

            var sw = System.Diagnostics.Stopwatch.StartNew();
            var painted = new TexData[jobs.Count][];
            if (parallel) Parallel.For(0, jobs.Count, i => painted[i] = jobs[i].paint());
            else for (int i = 0; i < jobs.Count; i++) painted[i] = jobs[i].paint();
            lib.paintMs = sw.Elapsed.TotalMilliseconds;

            sw.Restart();
            for (int i = 0; i < jobs.Count; i++)
            {
                var texs = new Texture2D[painted[i].Length];
                for (int k = 0; k < texs.Length; k++)
                {
                    texs[k] = painted[i][k].Upload();
                    lib.all.Add(texs[k]);
                }
                jobs[i].assign(texs);
            }
            lib.uploadMs = sw.Elapsed.TotalMilliseconds;
            return lib;
        }
    }
}
