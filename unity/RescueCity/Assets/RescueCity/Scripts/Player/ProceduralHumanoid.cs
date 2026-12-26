using System.Collections.Generic;
using RescueCity.Core;
using UnityEngine;

namespace RescueCity.Player
{
    /// <summary>Uniform colours per role, ported from the prototype's character.ts.</summary>
    public struct UniformLook
    {
        public Color shirt, pants, hat, skin, hair, shoes, accent;

        static Color Hex(string h) => ColorUtility.TryParseHtmlString(h, out var c) ? c : Color.magenta;

        public static UniformLook For(Role role)
        {
            var l = new UniformLook { skin = Hex("#e0ac84"), hair = Hex("#3a2a1a"), shoes = Hex("#1c1c22") };
            switch (role)
            {
                case Role.Fire:
                    l.shirt = Hex("#d2a62c");
                    l.pants = Hex("#b88f24");
                    l.hat = Hex("#c62d1f");
                    l.accent = Hex("#e8eef2");
                    break;
                case Role.Medic:
                    l.shirt = Hex("#1f9e5c");
                    l.pants = Hex("#1d4d34");
                    l.hat = l.hair;
                    l.accent = Color.white;
                    break;
                default:
                    l.shirt = Hex("#24427f");
                    l.pants = Hex("#1b2433");
                    l.hat = Hex("#14213f");
                    l.accent = Hex("#f2c230");
                    break;
            }
            return l;
        }
    }

    /// <summary>
    /// Placeholder humanoid built from primitives (no colliders) with a procedural idle / walk / run / jump / wave / spray
    /// animation. Used until the art stream fills the character catalog slots.
    /// </summary>
    public sealed class ProceduralHumanoid : MonoBehaviour
    {
        Transform _hips, _spine, _head, _legL, _legR, _kneeL, _kneeR, _armL, _armR, _elbowL, _elbowR;
        float _phase, _blend, _air, _spray, _wave, _waveTime, _time;
        float _baseHipY;

        public Role Role { get; private set; }

        public static ProceduralHumanoid Build(Role role, Transform parent)
        {
            var go = new GameObject("ProceduralHumanoid");
            go.transform.SetParent(parent, false);
            go.layer = parent.gameObject.layer;
            var h = go.AddComponent<ProceduralHumanoid>();
            h.Role = role;
            h.Construct(UniformLook.For(role));
            return h;
        }

        void Construct(UniformLook look)
        {
            var root = transform;
            _hips = Joint("Hips", root, new Vector3(0f, 0.9f, 0f));
            _baseHipY = 0.9f;
            Part(PrimitiveType.Cube, _hips, new Vector3(0f, 0f, 0f), new Vector3(0.34f, 0.2f, 0.23f), look.pants);

            _legL = Joint("LegL", _hips, new Vector3(-0.095f, -0.02f, 0f));
            _legR = Joint("LegR", _hips, new Vector3(0.095f, -0.02f, 0f));
            _kneeL = BuildLeg(_legL, look);
            _kneeR = BuildLeg(_legR, look);

            _spine = Joint("Spine", _hips, new Vector3(0f, 0.08f, 0f));
            Part(PrimitiveType.Capsule, _spine, new Vector3(0f, 0.26f, 0f), new Vector3(0.44f, 0.28f, 0.27f), look.shirt);
            Part(PrimitiveType.Cube, _spine, new Vector3(0f, 0.0f, 0f), new Vector3(0.36f, 0.06f, 0.25f), look.shoes);

            _head = Joint("Head", _spine, new Vector3(0f, 0.54f, 0f));
            Part(PrimitiveType.Cylinder, _head, new Vector3(0f, 0.02f, 0f), new Vector3(0.11f, 0.05f, 0.11f), look.skin);
            Part(PrimitiveType.Sphere, _head, new Vector3(0f, 0.19f, 0f), new Vector3(0.31f, 0.33f, 0.31f), look.skin);
            var eye = new Color(0.12f, 0.1f, 0.1f);
            Part(PrimitiveType.Sphere, _head, new Vector3(-0.06f, 0.21f, 0.142f), Vector3.one * 0.04f, eye);
            Part(PrimitiveType.Sphere, _head, new Vector3(0.06f, 0.21f, 0.142f), Vector3.one * 0.04f, eye);
            Part(PrimitiveType.Sphere, _head, new Vector3(0f, 0.16f, 0.155f), new Vector3(0.05f, 0.05f, 0.04f), look.skin * 0.95f);

            _armL = Joint("ArmL", _spine, new Vector3(-0.27f, 0.48f, 0f));
            _armR = Joint("ArmR", _spine, new Vector3(0.27f, 0.48f, 0f));
            _elbowL = BuildArm(_armL, look);
            _elbowR = BuildArm(_armR, look);

            switch (Role)
            {
                case Role.Fire:
                    Part(PrimitiveType.Sphere, _head, new Vector3(0f, 0.28f, -0.01f), new Vector3(0.36f, 0.28f, 0.38f), look.hat);
                    Part(PrimitiveType.Cylinder, _head, new Vector3(0f, 0.23f, -0.03f), new Vector3(0.45f, 0.012f, 0.5f), look.hat);
                    Part(PrimitiveType.Cube, _head, new Vector3(0f, 0.34f, 0.18f), new Vector3(0.09f, 0.1f, 0.02f), new Color(0.95f, 0.78f, 0.25f));
                    Part(PrimitiveType.Cube, _spine, new Vector3(0f, 0.14f, 0f), new Vector3(0.452f, 0.035f, 0.282f), look.accent);
                    Part(PrimitiveType.Cube, _spine, new Vector3(0f, 0.34f, 0f), new Vector3(0.452f, 0.035f, 0.282f), look.accent);
                    break;
                case Role.Medic:
                    Part(PrimitiveType.Sphere, _head, new Vector3(0f, 0.25f, -0.02f), new Vector3(0.33f, 0.27f, 0.33f), look.hair);
                    Part(PrimitiveType.Cube, _spine, new Vector3(0f, 0.36f, 0.135f), new Vector3(0.12f, 0.035f, 0.012f), look.accent);
                    Part(PrimitiveType.Cube, _spine, new Vector3(0f, 0.36f, 0.135f), new Vector3(0.035f, 0.12f, 0.012f), look.accent);
                    Part(PrimitiveType.Cube, _spine, new Vector3(0f, 0.36f, -0.135f), new Vector3(0.14f, 0.04f, 0.012f), look.accent);
                    Part(PrimitiveType.Cube, _spine, new Vector3(0f, 0.36f, -0.135f), new Vector3(0.04f, 0.14f, 0.012f), look.accent);
                    Part(PrimitiveType.Cube, _spine, new Vector3(0f, 0.14f, 0f), new Vector3(0.452f, 0.03f, 0.282f), new Color(0.85f, 0.9f, 0.85f));
                    break;
                default:
                    Part(PrimitiveType.Sphere, _head, new Vector3(0f, 0.24f, -0.03f), new Vector3(0.33f, 0.24f, 0.32f), look.hair);
                    Part(PrimitiveType.Cylinder, _head, new Vector3(0f, 0.335f, 0f), new Vector3(0.33f, 0.05f, 0.34f), look.hat);
                    Part(PrimitiveType.Cube, _head, new Vector3(0f, 0.31f, 0.17f), new Vector3(0.24f, 0.02f, 0.13f), look.hat * 0.7f);
                    Part(PrimitiveType.Cube, _head, new Vector3(0f, 0.355f, 0.172f), new Vector3(0.05f, 0.05f, 0.01f), look.accent);
                    Part(PrimitiveType.Cube, _spine, new Vector3(-0.11f, 0.4f, 0.135f), new Vector3(0.06f, 0.07f, 0.015f), look.accent);
                    Part(PrimitiveType.Cube, _spine, new Vector3(0.12f, 0.36f, 0.13f), new Vector3(0.06f, 0.1f, 0.04f), new Color(0.12f, 0.12f, 0.14f));
                    break;
            }
        }

        Transform BuildLeg(Transform hip, UniformLook look)
        {
            Part(PrimitiveType.Capsule, hip, new Vector3(0f, -0.21f, 0f), new Vector3(0.17f, 0.22f, 0.17f), look.pants);
            var knee = Joint("Knee", hip, new Vector3(0f, -0.42f, 0f));
            Part(PrimitiveType.Capsule, knee, new Vector3(0f, -0.19f, 0f), new Vector3(0.15f, 0.2f, 0.15f), look.pants);
            if (Role == Role.Fire) Part(PrimitiveType.Cylinder, knee, new Vector3(0f, -0.2f, 0f), new Vector3(0.14f, 0.02f, 0.14f), look.accent);
            Part(PrimitiveType.Cube, knee, new Vector3(0f, -0.42f, 0.05f), new Vector3(0.13f, 0.08f, 0.26f), look.shoes);
            return knee;
        }

        Transform BuildArm(Transform shoulder, UniformLook look)
        {
            Part(PrimitiveType.Sphere, shoulder, Vector3.zero, Vector3.one * 0.13f, look.shirt);
            Part(PrimitiveType.Capsule, shoulder, new Vector3(0f, -0.14f, 0f), new Vector3(0.13f, 0.16f, 0.13f), look.shirt);
            var elbow = Joint("Elbow", shoulder, new Vector3(0f, -0.29f, 0f));
            Part(PrimitiveType.Capsule, elbow, new Vector3(0f, -0.12f, 0f), new Vector3(0.115f, 0.14f, 0.115f), Role == Role.Medic ? look.skin : look.shirt);
            Part(PrimitiveType.Sphere, elbow, new Vector3(0f, -0.28f, 0f), Vector3.one * 0.115f, look.skin);
            return elbow;
        }

        static Transform Joint(string name, Transform parent, Vector3 localPos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            t.gameObject.layer = parent.gameObject.layer;
            return t;
        }

        static void Part(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale, Color color)
        {
            var go = new GameObject(type.ToString());
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = PrimitiveCache.Mesh(type);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = PrimitiveCache.Material(color);
        }

        /// <summary>Wave a hand for a moment (greeting citizens).</summary>
        public void Wave() => _waveTime = 1.4f;

        /// <summary>Advances the procedural animation. Speed in m/s.</summary>
        public void Animate(float speed, bool grounded, bool spray, float dt)
        {
            _time += dt;
            float moving = Mathf.Clamp01(speed / 0.4f);
            _blend = PlayerMath.Damp(_blend, moving, 10f, dt);
            _air = PlayerMath.Damp(_air, grounded ? 0f : 1f, 12f, dt);
            _spray = PlayerMath.Damp(_spray, spray ? 1f : 0f, 10f, dt);
            _waveTime -= dt;
            _wave = PlayerMath.Damp(_wave, _waveTime > 0f ? 1f : 0f, 8f, dt);

            float cadence = 1.1f + speed * 0.24f;
            _phase = (_phase + dt * cadence * Mathf.PI * 2f) % (Mathf.PI * 2f);
            float run = Mathf.Clamp01((speed - 3.5f) / 3.5f);
            float amp = Mathf.Lerp(28f, 50f, run) * _blend * (1f - _air);
            float s = Mathf.Sin(_phase);

            float legL = -s * amp;
            float legR = s * amp;
            float kneeL = Mathf.Max(0f, Mathf.Sin(_phase + 1.3f)) * amp * 1.3f;
            float kneeR = Mathf.Max(0f, Mathf.Sin(_phase + 1.3f + Mathf.PI)) * amp * 1.3f;
            legL = Mathf.Lerp(legL, -30f, _air);
            legR = Mathf.Lerp(legR, -10f, _air);
            kneeL = Mathf.Lerp(kneeL, 55f, _air);
            kneeR = Mathf.Lerp(kneeR, 30f, _air);

            float breathe = Mathf.Sin(_time * 2.2f) * (1f - _blend);
            float armSwing = s * amp * 0.9f;
            float armL = armSwing, armR = -armSwing;
            float armOut = 5f + _air * 30f + breathe * 1.5f;
            float elbow = -(12f + amp * 0.6f);
            armL = Mathf.Lerp(armL, -70f, _spray);
            armR = Mathf.Lerp(armR, -75f, _spray);
            float elbowSpray = Mathf.Lerp(elbow, -15f, _spray);

            _legL.localRotation = Quaternion.Euler(legL, 0f, 0f);
            _legR.localRotation = Quaternion.Euler(legR, 0f, 0f);
            _kneeL.localRotation = Quaternion.Euler(kneeL, 0f, 0f);
            _kneeR.localRotation = Quaternion.Euler(kneeR, 0f, 0f);

            _armL.localRotation = Quaternion.Euler(armL, 0f, -armOut);
            var armRRot = Quaternion.Euler(armR, 0f, armOut);
            var waveRot = Quaternion.Euler(0f, 0f, 155f);
            _armR.localRotation = Quaternion.Slerp(armRRot, waveRot, _wave);
            _elbowL.localRotation = Quaternion.Euler(elbowSpray, 0f, 0f);
            var elbowR = Quaternion.Euler(elbowSpray, 0f, 0f);
            var elbowWave = Quaternion.Euler(0f, 0f, Mathf.Sin(_time * 12f) * 25f);
            _elbowR.localRotation = Quaternion.Slerp(elbowR, elbowWave, _wave);

            float bob = Mathf.Abs(Mathf.Cos(_phase)) * 0.045f * _blend * (1f - _air) - 0.02f * _blend;
            _hips.localPosition = new Vector3(0f, _baseHipY + bob + breathe * 0.004f, 0f);
            _hips.localRotation = Quaternion.Euler(0f, s * amp * 0.12f, 0f);
            _spine.localRotation = Quaternion.Euler(speed * 1.4f * _blend + _spray * 6f, -s * amp * 0.15f, 0f);
            _head.localRotation = Quaternion.Euler(-speed * 1.0f * _blend + breathe * 1.5f, s * amp * 0.05f, 0f);
        }
    }

    /// <summary>Shared primitive meshes and colour materials (instanced from the default URP material).</summary>
    /// <remarks>Entries are validated on use, so the cache safely survives Play Mode restarts without a domain reload.</remarks>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class PrimitiveCache
    {
        static readonly Dictionary<PrimitiveType, Mesh> Meshes = new Dictionary<PrimitiveType, Mesh>();
        static readonly Dictionary<Color, Material> Materials = new Dictionary<Color, Material>();
        static Material _template;

        public static Mesh Mesh(PrimitiveType type)
        {
            if (Meshes.TryGetValue(type, out var m) && m) return m;
            var go = GameObject.CreatePrimitive(type);
            m = go.GetComponent<MeshFilter>().sharedMesh;
            if (!_template) _template = go.GetComponent<MeshRenderer>().sharedMaterial;
            Object.DestroyImmediate(go);
            Meshes[type] = m;
            return m;
        }

        public static Material Material(Color color)
        {
            if (Materials.TryGetValue(color, out var mat) && mat) return mat;
            if (!_template) Mesh(PrimitiveType.Cube);
            mat = new Material(_template) { name = $"Placeholder {ColorUtility.ToHtmlStringRGB(color)}", color = color };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.25f);
            Materials[color] = mat;
            return mat;
        }
    }
}
