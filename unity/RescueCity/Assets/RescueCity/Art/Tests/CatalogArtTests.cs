using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RescueCity.Contracts;
using UnityEditor;
using UnityEngine;

namespace RescueCity.Art.Tests
{
    /// <summary>Validates every filled PrefabCatalog slot: loads, renders, has sane real-world size, URP materials, colliders.</summary>
    public class CatalogArtTests
    {
        const string CatalogPath = "Assets/RescueCity/Resources/RescueCity/PrefabCatalog.asset";

        // key prefix -> (min, max) of the checked dimension in metres, after the catalog scale
        static readonly Dictionary<string, (string dim, float min, float max)> Ranges = new Dictionary<string, (string, float, float)>
        {
            [CatalogKeys.BuildingTower] = ("height", 30f, 160f),
            [CatalogKeys.BuildingOffice] = ("height", 10f, 45f),
            [CatalogKeys.BuildingShop] = ("height", 4f, 26f),
            [CatalogKeys.BuildingHouse] = ("height", 4f, 12f),
            [CatalogKeys.BuildingWarehouse] = ("height", 6f, 30f),
            [CatalogKeys.BuildingPolice] = ("height", 6f, 30f),
            [CatalogKeys.BuildingFire] = ("height", 6f, 30f),
            [CatalogKeys.BuildingHospital] = ("height", 8f, 40f),
            [CatalogKeys.VehicleSedan] = ("length", 3.5f, 6.5f),
            [CatalogKeys.VehicleHatch] = ("length", 3.2f, 5.5f),
            [CatalogKeys.VehicleVan] = ("length", 4f, 7f),
            [CatalogKeys.VehiclePickup] = ("length", 4f, 6.5f),
            [CatalogKeys.VehicleBus] = ("length", 9f, 15f),
            [CatalogKeys.VehiclePolice] = ("length", 3.5f, 6.5f),
            [CatalogKeys.VehicleFireTruck] = ("length", 6f, 12f),
            [CatalogKeys.VehicleAmbulance] = ("length", 4.5f, 8f),
            [CatalogKeys.CharacterAdult] = ("height", 1.0f, 2.1f),
            [CatalogKeys.CharacterChild] = ("height", 0.8f, 1.7f),
            [CatalogKeys.CharacterPolice] = ("height", 1.0f, 2.1f),
            [CatalogKeys.CharacterFirefighter] = ("height", 1.0f, 2.1f),
            [CatalogKeys.CharacterParamedic] = ("height", 1.0f, 2.1f),
            [CatalogKeys.AnimalCat] = ("length", 0.3f, 0.9f),
            [CatalogKeys.AnimalDog] = ("length", 0.4f, 1.3f),
            [CatalogKeys.AnimalBird] = ("height", 0.1f, 0.6f),
            [CatalogKeys.PropTree] = ("height", 3f, 25f),
            [CatalogKeys.PropLamp] = ("height", 3f, 12f),
            [CatalogKeys.PropHydrant] = ("height", 0.4f, 1.2f),
            [CatalogKeys.PropBench] = ("length", 1f, 3f),
            [CatalogKeys.PropBush] = ("height", 0.3f, 2.5f),
            [CatalogKeys.PropContainer] = ("length", 5.5f, 13f),
            [CatalogKeys.PropBin] = ("height", 0.5f, 1.6f),
            [CatalogKeys.PropPlanter] = ("height", 0.3f, 2f),
            [CatalogKeys.PropFountain] = ("height", 0.8f, 8f),
            [CatalogKeys.PropPlayground] = ("height", 1f, 5f),
            [CatalogKeys.PropCrane] = ("height", 20f, 70f),
            [CatalogKeys.PropTrafficLight] = ("height", 2.5f, 8f),
            [CatalogKeys.PropBusStop] = ("height", 2f, 4f),
        };

        static PrefabCatalog Catalog => AssetDatabase.LoadAssetAtPath<PrefabCatalog>(CatalogPath);

        static IEnumerable<TestCaseData> FilledEntries()
        {
            var catalog = Catalog;
            if (!catalog) yield break;
            foreach (var e in catalog.entries)
                for (int i = 0; i < e.prefabs.Count; i++)
                    yield return new TestCaseData(e.key, i).SetName($"Catalog_{e.key.Replace('/', '_')}_{i}");
        }

        [Test]
        public void Catalog_HasEveryKey_AndNoNullVariants()
        {
            var catalog = Catalog;
            Assert.IsNotNull(catalog, "PrefabCatalog asset missing");
            foreach (var key in CatalogKeys.All) Assert.IsNotNull(catalog.Find(key), $"no entry for {key}");
            foreach (var e in catalog.entries)
            {
                Assert.IsTrue(e.prefabs.All(p => p), $"{e.key} has a missing prefab reference");
                Assert.Greater(e.scale, 0f, $"{e.key} scale");
            }
        }

        [TestCaseSource(nameof(FilledEntries))]
        public void CatalogPrefab_IsValid(string key, int variant)
        {
            var entry = Catalog.Find(key);
            var prefab = entry.prefabs[variant];
            Assert.IsNotNull(prefab, $"{key}[{variant}] does not load");

            var go = Object.Instantiate(prefab);
            try
            {
                go.transform.localScale *= entry.scale;
                var renderers = go.GetComponentsInChildren<Renderer>(true);
                Assert.IsNotEmpty(renderers, $"{prefab.name} has no renderers");

                foreach (var r in renderers)
                foreach (var m in r.sharedMaterials)
                {
                    Assert.IsNotNull(m, $"{prefab.name}/{r.name} has a missing material");
                    Assert.IsNotNull(m.shader, $"{m.name} has no shader");
                    Assert.IsTrue(m.shader.isSupported, $"{m.name}: shader {m.shader.name} not supported (magenta)");
                    StringAssert.DoesNotContain("InternalErrorShader", m.shader.name, $"{m.name} is magenta");
                    StringAssert.StartsWith("Universal Render Pipeline/", m.shader.name, $"{prefab.name}: {m.name} is not a URP shader");
                }
                foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    Assert.IsNotNull(smr.sharedMesh, $"{prefab.name}/{smr.name} has no mesh");
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                    Assert.IsNotNull(mf.sharedMesh, $"{prefab.name}/{mf.name} has no mesh");

                var b = renderers[0].bounds;
                foreach (var r in renderers) b.Encapsulate(r.bounds);
                Assert.AreEqual(0f, b.min.y, 0.05f, $"{prefab.name}: pivot must be at ground level (min y = {b.min.y:F2})");
                Assert.Less(Mathf.Abs(b.center.x), b.extents.x * 0.5f + 0.1f, $"{prefab.name}: pivot not centred on X");
                Assert.Less(Mathf.Abs(b.center.z), b.extents.z * 0.5f + 0.1f, $"{prefab.name}: pivot not centred on Z");

                if (Ranges.TryGetValue(key, out var range))
                {
                    float v = range.dim == "height" ? b.size.y : Mathf.Max(b.size.x, b.size.z);
                    Assert.That(v, Is.InRange(range.min, range.max), $"{prefab.name}: {range.dim} {v:F2} m outside [{range.min}, {range.max}]");
                }

                if (key.StartsWith("building/"))
                {
                    var cols = go.GetComponentsInChildren<Collider>(true);
                    Assert.IsNotEmpty(cols, $"{prefab.name} has no collider");
                    Assert.IsTrue(cols.All(c => c.gameObject.layer == Layers.Building), $"{prefab.name}: colliders must be on the Building layer");
                }
                else if (key.StartsWith("prop/"))
                {
                    var cols = go.GetComponentsInChildren<Collider>(true);
                    Assert.IsNotEmpty(cols, $"{prefab.name} has no collider");
                    Assert.IsTrue(cols.All(c => c.gameObject.layer == Layers.Prop), $"{prefab.name}: colliders must be on the Prop layer");
                }
                else if (key.StartsWith("vehicle/"))
                {
                    var t = go.transform;
                    foreach (var n in new[] { "Body", "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR", "Headlights", "BrakeLights" })
                        Assert.IsNotNull(t.Find(n), $"{prefab.name} lacks rig child {n}");
                    Assert.Greater(t.Find("Wheel_FL").localPosition.z, t.Find("Wheel_RL").localPosition.z, $"{prefab.name}: front wheels must be at +Z");
                    Assert.Less(t.Find("Wheel_FL").localPosition.x, 0f, $"{prefab.name}: left wheels must be at -X");
                    if (key == CatalogKeys.VehiclePolice || key == CatalogKeys.VehicleFireTruck || key == CatalogKeys.VehicleAmbulance)
                    {
                        Assert.IsNotNull(t.Find("Siren_Red"), $"{prefab.name} lacks Siren_Red");
                        Assert.IsNotNull(t.Find("Siren_Blue"), $"{prefab.name} lacks Siren_Blue");
                    }
                    if (key == CatalogKeys.VehicleFireTruck)
                    {
                        Assert.IsNotNull(t.Find("LadderPivot"), $"{prefab.name} lacks LadderPivot");
                        Assert.IsNotNull(t.Find("HoseMount"), $"{prefab.name} lacks HoseMount");
                    }
                }
                else if (key.StartsWith("character/"))
                {
                    var anim = go.GetComponent<Animator>();
                    Assert.IsNotNull(anim, $"{prefab.name} has no Animator");
                    Assert.IsTrue(anim.avatar && anim.avatar.isValid && anim.avatar.isHuman, $"{prefab.name}: Humanoid avatar required");
                    Assert.IsNotNull(anim.runtimeAnimatorController, $"{prefab.name} has no controller");
                    var ctrl = (UnityEditor.Animations.AnimatorController)anim.runtimeAnimatorController;
                    foreach (var (name, type) in new[]
                             {
                                 ("Speed", AnimatorControllerParameterType.Float), ("Grounded", AnimatorControllerParameterType.Bool),
                                 ("Jump", AnimatorControllerParameterType.Trigger), ("InVehicle", AnimatorControllerParameterType.Bool),
                                 ("Spray", AnimatorControllerParameterType.Bool), ("Wave", AnimatorControllerParameterType.Trigger),
                             })
                        Assert.IsTrue(ctrl.parameters.Any(p => p.name == name && p.type == type), $"{prefab.name}: controller lacks {name} ({type})");
                    var clips = ctrl.animationClips.Select(c => c.name).ToList();
                    foreach (var c in new[] { "Idle_Loop", "Walk_Loop", "Jog_Fwd_Loop", "Jump_Start" })
                        CollectionAssert.Contains(clips, c, $"{prefab.name}: controller lacks clip {c}");
                }
                else if (key.StartsWith("animal/"))
                {
                    var anim = go.GetComponentInChildren<Animator>();
                    Assert.IsNotNull(anim, $"{prefab.name} has no Animator");
                    Assert.IsNotNull(anim.runtimeAnimatorController, $"{prefab.name} has no controller");
                    Assert.IsTrue(anim.runtimeAnimatorController.animationClips.Length >= 2, $"{prefab.name}: needs idle + walk clips");
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
