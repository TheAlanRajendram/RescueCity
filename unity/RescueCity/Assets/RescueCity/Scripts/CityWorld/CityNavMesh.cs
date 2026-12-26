using System.Collections.Generic;
using RescueCity.Contracts;
using RescueCity.World;
using UnityEngine;
using UnityEngine.AI;

namespace RescueCity.CityWorld
{
    /// <summary>
    /// Pedestrian NavMesh (agent type 0 / Humanoid): sidewalks, plazas, parks and lots are walkable, roads only at
    /// crosswalks; buildings, containers, ponds, trees and lamp posts are holes. Built asynchronously on worker threads
    /// from the city colliders, so it never blocks startup. Query with UnityEngine.AI.NavMesh once <see cref="Ready"/>.
    /// </summary>
    public sealed class CityNavMesh : MonoBehaviour
    {
        public float voxelSize = 0.25f;
        public float agentRadius = 0.35f;

        /// <summary>True once the NavMesh data is built and added.</summary>
        public static bool Ready { get; private set; }

        /// <summary>Seconds the asynchronous build took (wall clock).</summary>
        public float BuildSeconds { get; private set; }

        NavMeshData _data;
        NavMeshDataInstance _instance;
        AsyncOperation _op;
        float _start;

        /// <summary>Starts the asynchronous build for the city under this object.</summary>
        public void Build(City city)
        {
            Ready = false;
            var sources = CollectSources(city);
            var settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = agentRadius;
            settings.agentClimb = 0.3f;
            settings.agentSlope = 30f;
            settings.overrideVoxelSize = true;
            settings.voxelSize = voxelSize;
            settings.overrideTileSize = true;
            settings.tileSize = 256;
            var bounds = new Bounds(new Vector3(0, 10f, 0), new Vector3(CityGen.CITY_MAX * 2f + 20f, 40f, CityGen.CITY_MAX * 2f + 20f));
            _data = new NavMeshData(settings.agentTypeID) { name = "CityPedestrianNavMesh" };
            _instance = NavMesh.AddNavMeshData(_data);
            _start = Time.realtimeSinceStartup;
            _op = NavMeshBuilder.UpdateNavMeshDataAsync(_data, settings, sources, bounds);
        }

        void Update()
        {
            if (_op == null || !_op.isDone) return;
            _op = null;
            BuildSeconds = Time.realtimeSinceStartup - _start;
            Ready = true;
        }

        void OnDestroy()
        {
            if (_instance.valid) _instance.Remove();
            if (_data) Destroy(_data);
            Ready = false;
        }

        List<NavMeshBuildSource> CollectSources(City city)
        {
            var sources = new List<NavMeshBuildSource>();
            foreach (var col in GetComponentsInChildren<Collider>())
            {
                int layer = col.gameObject.layer;
                var m = col.transform.localToWorldMatrix;
                switch (col)
                {
                    case MeshCollider mc when mc.sharedMesh && layer == Layers.Ground:
                        sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Mesh, sourceObject = mc.sharedMesh, transform = m, area = 0 });
                        break;
                    case MeshCollider mc when mc.sharedMesh && (layer == Layers.Building || layer == Layers.Prop):
                        sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Mesh, sourceObject = mc.sharedMesh, transform = m, area = 1 });
                        break;
                    case BoxCollider bc when layer == Layers.Building || layer == Layers.Prop:
                        sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, size = bc.size, transform = m * Matrix4x4.Translate(bc.center), area = 1 });
                        break;
                    case CapsuleCollider cc when layer == Layers.Prop:
                        sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, size = new Vector3(cc.radius * 2f, cc.height, cc.radius * 2f), transform = m * Matrix4x4.Translate(cc.center), area = 1 });
                        break;
                }
            }

            // Crosswalks: walkable strips across the road at every intersection arm.
            const float hw = CityGen.ROAD_W / 2f;
            foreach (var n in city.nodes)
            foreach (var id in n.neighbors)
            {
                var o = city.nodes[id];
                float fx = Mathf.Sign(o.x - n.x) * (Mathf.Abs(o.x - n.x) > 0.1f ? 1 : 0), fz = Mathf.Sign(o.z - n.z) * (Mathf.Abs(o.z - n.z) > 0.1f ? 1 : 0);
                float d = hw + 2.6f;
                var c = new Vector3(n.x + fx * d, -0.05f, n.z + fz * d);
                var size = Mathf.Abs(fx) > 0.5f ? new Vector3(4.2f, 0.1f, CityGen.ROAD_W + 1f) : new Vector3(CityGen.ROAD_W + 1f, 0.1f, 4.2f);
                sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, size = size, transform = Matrix4x4.Translate(c), area = 0 });
            }

            // Ponds are raised water: not walkable (octagon from two boxes).
            foreach (var b in city.blocks)
            {
                if (!b.hasPond) continue;
                var s = new Vector3(b.pond.r * 2f * 0.92f, 1f, b.pond.r * 2f * 0.92f);
                var p = new Vector3(b.pond.x, CityLayout.PondLevel, b.pond.z);
                sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, size = s, transform = Matrix4x4.TRS(p, Quaternion.identity, Vector3.one), area = 1 });
                sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, size = s, transform = Matrix4x4.TRS(p, Quaternion.Euler(0, 45, 0), Vector3.one), area = 1 });
            }
            return sources;
        }
    }
}
