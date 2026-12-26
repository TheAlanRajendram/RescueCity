using System;
using System.Collections.Generic;
using RescueCity.Contracts;
using RescueCity.Vehicles.Visuals;
using UnityEngine;

namespace RescueCity.Vehicles
{
    /// <summary>
    /// Makes imported catalog vehicles usable even when the art is incomplete: measures the model, finds or infers wheels,
    /// generates lamp / siren lenses at the rig markers (or at sensible spots from the bounds), adds telescoping ladder
    /// sections and a ladder tip for fire trucks. Never throws for odd art; callers fall back to procedural visuals if it does.
    /// </summary>
    public static class ArtRig
    {
        /// <summary>Measured size of a vehicle model in the vehicle's local space.</summary>
        public static Bounds LocalBounds(Transform root, Transform space, Func<Renderer, bool> include = null)
        {
            var b = new Bounds();
            bool init = false;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (include != null && !include(r)) continue;
                Bounds lb;
                var m = r.transform.localToWorldMatrix;
                if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh) lb = mf.sharedMesh.bounds;
                else if (r is SkinnedMeshRenderer smr) lb = smr.localBounds;
                else continue;
                var c = lb.center;
                var e = lb.extents;
                for (int i = 0; i < 8; i++)
                {
                    var corner = c + Vector3.Scale(e, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = space.InverseTransformPoint(m.MultiplyPoint3x4(corner));
                    if (!init) { b = new Bounds(p, Vector3.zero); init = true; }
                    else b.Encapsulate(p);
                }
            }
            return b;
        }

        /// <summary>Completes the rig of an instantiated catalog model. Returns the model bounds in vehicle space.</summary>
        public static Bounds Prepare(GameObject art, VehicleModel model, Transform vehicle)
        {
            var rig = VehicleRig.AutoMap(art);
            var bounds = LocalBounds(art.transform, vehicle, r => !r.GetComponentInParent<VehicleRigGenerated>());
            if (bounds.size.sqrMagnitude < 0.01f)
            {
                var spec = VehicleSpecs.For(model);
                bounds = new Bounds(new Vector3(0f, spec.height / 2f, 0f), new Vector3(spec.width, spec.height, spec.length));
            }

            var body = rig.body ? rig.body : art.transform;
            FixWheels(rig, art.transform, vehicle, bounds);
            if (rig.ladderPivot) FixLadder(rig);

            float hw = bounds.extents.x, top = bounds.max.y;
            Vector3 Marker(string name, Vector3 fallback)
            {
                foreach (var t in art.GetComponentsInChildren<Transform>(true))
                    if (string.Equals(t.name, name, StringComparison.OrdinalIgnoreCase)) return vehicle.InverseTransformPoint(t.position);
                return fallback;
            }

            float lampY = bounds.min.y + bounds.size.y * 0.32f;
            if (rig.headlights.Count == 0)
            {
                var m = Marker("Headlights", new Vector3(0f, lampY, bounds.max.z));
                foreach (var s in new[] { -1f, 1f })
                    AddLens(rig.headlights, body, vehicle, "Headlights", new Vector3(s * hw * 0.66f, m.y, m.z - 0.02f), new Vector3(hw * 0.38f, 0.13f, 0.07f), new Color(0.92f, 0.92f, 0.88f), new Color(1f, 0.95f, 0.82f));
            }
            Vector3 brake = Marker("BrakeLights", new Vector3(0f, lampY + 0.08f, bounds.min.z));
            if (rig.brakeLights.Count == 0)
            {
                foreach (var s in new[] { -1f, 1f })
                    AddLens(rig.brakeLights, body, vehicle, "BrakeLights", new Vector3(s * hw * 0.7f, brake.y, brake.z + 0.02f), new Vector3(hw * 0.3f, 0.12f, 0.07f), new Color(0.45f, 0.03f, 0.04f), new Color(1f, 0.06f, 0.05f));
            }
            if (rig.reverseLights.Count == 0)
            {
                var m = Marker("ReverseLights", brake + new Vector3(0f, -0.1f, 0f));
                foreach (var s in new[] { -1f, 1f })
                    AddLens(rig.reverseLights, body, vehicle, "ReverseLights", new Vector3(s * hw * 0.38f, m.y, m.z + 0.02f), new Vector3(0.12f, 0.07f, 0.06f), VehiclePalette.Grey(0.7f), new Color(0.95f, 0.97f, 1f));
            }

            if (VehicleSpecs.IsService(model))
            {
                var redM = Marker("Siren_Red", new Vector3(-0.35f, top, 0f));
                var blueM = Marker("Siren_Blue", new Vector3(0.35f, top, 0f));
                var lens = new Vector3(0.3f, 0.14f, 0.24f);
                // Prefer the modelled light bar / beacons: markers are sometimes placed in mid-air.
                var bar = LocalBounds(art.transform, vehicle, r =>
                {
                    var n = r.name.ToLowerInvariant();
                    return (n.Contains("lightbar") || n.Contains("light_bar") || n.Contains("beacon")) && !r.GetComponentInParent<VehicleRigGenerated>();
                });
                if (bar.size.x > 0.3f)
                {
                    lens = new Vector3(bar.size.x * 0.42f, lens.y, Mathf.Clamp(bar.size.z + 0.04f, 0.15f, 0.4f));
                    float bottom = bar.max.y - lens.y * 0.85f;
                    redM = new Vector3(bar.min.x + bar.size.x * 0.25f, bottom, bar.center.z);
                    blueM = new Vector3(bar.max.x - bar.size.x * 0.25f, bottom, bar.center.z);
                }
                else
                {
                    // Markers can float in mid-air: check them against the real surface, else use the roof's highest
                    // feature (on emergency vehicles that is the light bar).
                    using (var probe = new SurfaceProbe(art, rig, vehicle))
                    {
                        bool Valid(ref Vector3 m)
                        {
                            var s = probe.Height(m.x, m.z);
                            if (!s.HasValue || m.y - s.Value > 0.3f || s.Value - m.y > 0.3f) return false;
                            m.y = s.Value - lens.y * 0.4f;
                            return true;
                        }
                        if (!Valid(ref redM) || !Valid(ref blueM))
                        {
                            var roof = probe.HighestAlongZ(bounds.min.z, bounds.max.z);
                            if (roof.HasValue)
                            {
                                redM = new Vector3(-0.32f, roof.Value.y - lens.y * 0.4f, roof.Value.z);
                                blueM = new Vector3(0.32f, roof.Value.y - lens.y * 0.4f, roof.Value.z);
                            }
                        }
                    }
                }
                if (rig.sirenRed.Count == 0)
                    AddLens(rig.sirenRed, body, vehicle, "Siren_Red", redM + new Vector3(0f, lens.y / 2f, 0f), lens, new Color(0.55f, 0.05f, 0.06f), new Color(1f, 0.05f, 0.04f));
                if (rig.sirenBlue.Count == 0)
                    AddLens(rig.sirenBlue, body, vehicle, "Siren_Blue", blueM + new Vector3(0f, lens.y / 2f, 0f), lens, new Color(0.08f, 0.16f, 0.6f), new Color(0.1f, 0.3f, 1f));
                if (!rig.lightbar)
                {
                    var lb = new GameObject("Lightbar").transform;
                    lb.SetParent(body, false);
                    lb.position = vehicle.TransformPoint((redM + blueM) / 2f + new Vector3(0f, 0.25f, 0f));
                    rig.lightbar = lb;
                }
            }
            if (model == VehicleModel.FireTruck && !rig.hoseMount)
            {
                var hm = new GameObject("HoseMount").transform;
                hm.SetParent(body, false);
                hm.position = vehicle.TransformPoint(new Vector3(hw, bounds.min.y + 1.2f, bounds.center.z));
                rig.hoseMount = hm;
            }
            VehiclePalette.Apply();
            return bounds;
        }

        static void AddLens(List<Renderer> group, Transform parent, Transform vehicle, string name, Vector3 vehicleLocal, Vector3 size, Color off, Color glow)
        {
            var kit = new MeshKit();
            kit.Lens(off, glow).Box(size.x, size.y, size.z, 0f, 0f, 0f, Mathf.Min(0.03f, size.y * 0.3f));
            var go = new GameObject(name + "_Lens");
            go.AddComponent<VehicleRigGenerated>();
            go.transform.SetParent(parent, false);
            go.transform.position = vehicle.TransformPoint(vehicleLocal);
            go.transform.rotation = vehicle.rotation;
            go.AddComponent<MeshFilter>().sharedMesh = kit.ToMesh(name + "_Lens", out _);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = VehicleMaterials.Lamp;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            group.Add(r);
        }

        static void FixWheels(VehicleRig rig, Transform root, Transform vehicle, Bounds bounds)
        {
            rig.wheels.RemoveAll(w => !w.transform);
            if (rig.wheels.Count == 0)
            {
                // Fallback: anything that looks like a wheel or tyre mesh.
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    var n = r.name.ToLowerInvariant();
                    if (!(n.Contains("wheel") || n.Contains("tire") || n.Contains("tyre")) || n.Contains("steering") || n.Contains("spare")) continue;
                    if (rig.wheels.Exists(w => r.transform.IsChildOf(w.transform))) continue;
                    var local = vehicle.InverseTransformPoint(r.bounds.center);
                    rig.wheels.Add(new VehicleRig.Wheel { transform = r.transform, front = local.z > bounds.center.z });
                }
            }
            float radius = 0f;
            for (int i = 0; i < rig.wheels.Count; i++)
            {
                var w = rig.wheels[i];
                var wb = LocalBounds(w.transform, w.transform.parent ? w.transform.parent : w.transform);
                if (wb.size.sqrMagnitude < 1e-6f) continue;
                radius = Mathf.Max(radius, Mathf.Max(wb.extents.y, wb.extents.z));
                // Spin needs the pivot at the hub: insert one if the mesh is off-centre.
                var hub = wb.center;
                if (Vector3.Distance(hub, w.transform.localPosition) > 0.05f)
                {
                    var pivot = new GameObject(w.transform.name + "_Hub").transform;
                    pivot.SetParent(w.transform.parent, false);
                    pivot.localPosition = hub;
                    w.transform.SetParent(pivot, true);
                    w.transform = pivot;
                    rig.wheels[i] = w;
                }
            }
            if (radius > 0.05f) rig.wheelRadius = radius;
        }

        static void FixLadder(VehicleRig rig)
        {
            var pivot = rig.ladderPivot;
            var lb = LocalBounds(pivot, pivot);
            if (lb.size.sqrMagnitude < 0.01f) return;
            float dir = Mathf.Abs(lb.max.z) >= Mathf.Abs(lb.min.z) ? 1f : -1f;
            float length = dir > 0 ? lb.max.z : -lb.min.z;
            if (length < 0.5f) return;
            rig.ladderDirection = dir;
            rig.ladderBaseLength = length;
            if (rig.ladderFlies.Count == 0)
            {
                // Telescoping sections cloned from the ladder mesh so the art ladder reaches ~22 m.
                float travel = length * 0.85f;
                int flies = Mathf.Clamp(Mathf.CeilToInt((22.5f - length) / travel), 1, 6);
                var source = new List<Transform>();
                foreach (Transform c in pivot) source.Add(c);
                Transform parent = pivot;
                for (int i = 0; i < flies; i++)
                {
                    var fly = new GameObject("LadderFly" + (i + 1)).transform;
                    fly.gameObject.AddComponent<VehicleRigGenerated>();
                    fly.SetParent(parent, false);
                    fly.localPosition = new Vector3(0f, 0.03f, 0f);
                    fly.localScale = new Vector3(0.9f, 0.92f, 1f);
                    foreach (var s in source)
                    {
                        if (!s.GetComponentInChildren<Renderer>()) continue;
                        var copy = UnityEngine.Object.Instantiate(s.gameObject, fly, false);
                        copy.name = s.name;
                    }
                    rig.ladderFlies.Add(fly);
                    parent = fly;
                }
                rig.ladderFlyTravel = travel * dir;
                if (!rig.ladderTip)
                {
                    var tip = new GameObject("LadderTip").transform;
                    tip.SetParent(parent, false);
                    tip.localPosition = new Vector3(0f, lb.center.y, length * dir);
                    rig.ladderTip = tip;
                }
            }
            else if (!rig.ladderTip)
            {
                var tip = new GameObject("LadderTip").transform;
                tip.SetParent(rig.ladderFlies[rig.ladderFlies.Count - 1], false);
                tip.localPosition = new Vector3(0f, lb.center.y, length * dir);
                rig.ladderTip = tip;
            }
        }
    }

    /// <summary>Marks objects created by <see cref="ArtRig"/> (excluded from size measurements).</summary>
    public sealed class VehicleRigGenerated : MonoBehaviour { }

    /// <summary>Temporary mesh colliders on the body of a catalog model, to find surface heights (removed on Dispose).</summary>
    sealed class SurfaceProbe : IDisposable
    {
        readonly List<MeshCollider> _colliders = new List<MeshCollider>();
        readonly Transform _vehicle;
        readonly float _top;

        public SurfaceProbe(GameObject art, VehicleRig rig, Transform vehicle)
        {
            _vehicle = vehicle;
            _top = 50f;
            foreach (var mf in art.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh;
                if (!mesh || !mesh.isReadable || mf.GetComponentInParent<VehicleRigGenerated>()) continue;
                if (rig.ladderPivot && mf.transform.IsChildOf(rig.ladderPivot)) continue;
                if (rig.wheels.Exists(w => w.transform && mf.transform.IsChildOf(w.transform))) continue;
                var c = mf.gameObject.AddComponent<MeshCollider>();
                c.sharedMesh = mesh;
                _colliders.Add(c);
            }
            Physics.SyncTransforms();
        }

        /// <summary>Height (vehicle-local y) of the topmost surface at vehicle-local (x, z), or null.</summary>
        public float? Height(float x, float z)
        {
            var origin = _vehicle.TransformPoint(new Vector3(x, _top, z));
            var ray = new Ray(origin, -_vehicle.up);
            float best = float.PositiveInfinity;
            foreach (var c in _colliders)
                if (c && c.Raycast(ray, out var hit, _top * 2f) && hit.distance < best) best = hit.distance;
            if (float.IsPositiveInfinity(best)) return null;
            return _top - best;
        }

        /// <summary>Highest surface along the centre line (light bars on emergency vehicles) as (y, z).</summary>
        public (float y, float z)? HighestAlongZ(float minZ, float maxZ)
        {
            var samples = new List<(float y, float z)>();
            for (float z = minZ + 0.05f; z <= maxZ - 0.05f; z += 0.1f)
            {
                var h = Height(0f, z);
                if (h.HasValue) samples.Add((h.Value, z));
            }
            if (samples.Count == 0) return null;
            float max = float.NegativeInfinity;
            foreach (var s in samples) max = Mathf.Max(max, s.y);
            float sum = 0f;
            int n = 0;
            foreach (var s in samples)
                if (s.y >= max - 0.04f) { sum += s.z; n++; }
            return (max, sum / n);
        }

        public void Dispose()
        {
            foreach (var c in _colliders)
                if (c) UnityEngine.Object.DestroyImmediate(c);
            _colliders.Clear();
        }
    }
}
