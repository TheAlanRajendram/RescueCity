using System.Collections.Generic;
using System.IO;
using System.Linq;
using RescueCity.Contracts;
using UnityEditor;
using UnityEngine;

namespace RescueCity.Art.EditorTools
{
    /// <summary>
    /// The Grab3D cozy villagers are static single meshes in A-pose. This auto-rigger fits a 17-bone humanoid
    /// skeleton from the mesh proportions (hands = outermost vertices, head = 'skin' submesh above the shoulders),
    /// skins it with smooth two-bone weights by body region, builds a Mecanim Humanoid avatar from a T-posed copy of
    /// the skeleton (so retargeted clips keep the arms where they belong) and wires the shared Character controller.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class CharacterRigger
    {
        public const string GeneratedDir = ArtLibrary.Out + "Characters/Generated/";

        sealed class Joints
        {
            public float H, hipsY, spineY, chestY, neckY, headY, kneeY, ankleY;
            public Vector3 shoulderL, shoulderR, elbowL, elbowR, wristL, wristR;
            public float legX, armRadius;
        }

        public static GameObject Build(ArtItem item, GameObject src, Dictionary<string, Material> mats)
        {
            var inst = ArtLibraryBuilder.InstantiateModel(src, mats);
            var (mesh, materials) = Combine(inst);
            Object.DestroyImmediate(inst);

            var b = mesh.bounds;
            var offset = new Vector3(b.center.x, b.min.y, b.center.z);
            var verts = mesh.vertices;
            for (int i = 0; i < verts.Length; i++) verts[i] -= offset;
            mesh.vertices = verts;
            mesh.RecalculateBounds();

            var j = FitJoints(mesh, materials);
            var root = new GameObject(item.Name);
            var bones = BuildSkeleton(root.transform, j, out var map);
            var body = new GameObject("Body");
            body.transform.SetParent(root.transform, false);

            mesh.boneWeights = ComputeWeights(mesh.vertices, j);
            mesh.bindposes = bones.Select(t => t.worldToLocalMatrix * body.transform.localToWorldMatrix).ToArray();
            mesh.name = item.Name + "_Skinned";

            Directory.CreateDirectory(GeneratedDir);
            var meshPath = $"{GeneratedDir}{item.Name}_Rig.asset";
            AssetDatabase.DeleteAsset(meshPath);
            AssetDatabase.CreateAsset(mesh, meshPath);

            var smr = body.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = mesh;
            smr.bones = bones;
            smr.rootBone = map["Hips"];
            smr.sharedMaterials = materials;
            // tight in Y (pivot stays on the ground for bounds-based placement), some room in X/Z for swinging limbs
            smr.localBounds = new Bounds(mesh.bounds.center - map["Hips"].localPosition, mesh.bounds.size + new Vector3(0.3f, 0f, 0.3f));

            var avatar = BuildAvatar(root, map);
            avatar.name = item.Name + "_Avatar";
            AssetDatabase.AddObjectToAsset(avatar, meshPath);
            AssetDatabase.SaveAssets();

            var animator = root.AddComponent<Animator>();
            animator.avatar = avatar;
            animator.runtimeAnimatorController = AnimationLibrary.CharacterController();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layers.Character;
            return root;
        }

        static (Mesh, Material[]) Combine(GameObject inst)
        {
            var combine = new List<CombineInstance>();
            var mats = new List<Material>();
            foreach (var mf in inst.GetComponentsInChildren<MeshFilter>(true))
            {
                var r = mf.GetComponent<MeshRenderer>();
                for (int s = 0; s < mf.sharedMesh.subMeshCount; s++)
                {
                    combine.Add(new CombineInstance { mesh = mf.sharedMesh, subMeshIndex = s, transform = mf.transform.localToWorldMatrix });
                    mats.Add(r.sharedMaterials[Mathf.Min(s, r.sharedMaterials.Length - 1)]);
                }
            }
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.CombineMeshes(combine.ToArray(), false, true);
            return (mesh, mats.ToArray());
        }

        static Joints FitJoints(Mesh mesh, Material[] mats)
        {
            var v = mesh.vertices;
            float H = mesh.bounds.size.y;
            var j = new Joints { H = H };

            // hands: outermost vertices below the head on each side (character faces +Z, its left is -X)
            float maxL = v.Where(p => p.y < 0.6f * H && p.x < 0).Select(p => -p.x).DefaultIfEmpty(0.3f * H).Max();
            float maxR = v.Where(p => p.y < 0.6f * H && p.x > 0).Select(p => p.x).DefaultIfEmpty(0.3f * H).Max();
            var handL = Centroid(v.Where(p => p.y < 0.6f * H && -p.x > 0.85f * maxL));
            var handR = Centroid(v.Where(p => p.y < 0.6f * H && p.x > 0.85f * maxR));

            // chin: lowest 'skin' vertex near the centre line in the upper body
            float handX = Mathf.Min(maxL, maxR);
            var headSkin = SubmeshVerts(mesh, mats, "skin").Where(p => Mathf.Abs(p.x) < 0.45f * handX && p.y > 0.4f * H).ToList();
            float chin = headSkin.Count > 20 ? headSkin.Min(p => p.y) : 0.56f * H;
            chin = Mathf.Clamp(chin, 0.45f * H, 0.7f * H);

            j.neckY = chin - 0.01f * H;
            j.headY = chin + 0.03f * H;
            j.hipsY = Mathf.Min(0.30f * H, j.neckY - 0.18f * H);
            j.chestY = Mathf.Lerp(j.hipsY, j.neckY, 0.6f);
            j.spineY = Mathf.Lerp(j.hipsY, j.neckY, 0.25f);
            j.kneeY = j.hipsY * 0.55f;
            j.ankleY = 0.06f * H;

            float shoulderY = j.neckY - 0.03f * H;
            var torsoSlice = v.Where(p => p.y > shoulderY - 0.08f * H && p.y < shoulderY - 0.02f * H && Mathf.Abs(p.x) < 0.75f * handX).ToList();
            float torsoHalf = torsoSlice.Count > 0 ? torsoSlice.Max(p => Mathf.Abs(p.x)) : 0.3f * handX;
            float sx = Mathf.Clamp(torsoHalf * 0.7f, 0.08f * H, 0.6f * handX);
            j.shoulderL = new Vector3(-sx, shoulderY, 0);
            j.shoulderR = new Vector3(sx, shoulderY, 0);
            handL.z = handR.z = 0;
            j.wristL = Vector3.Lerp(j.shoulderL, handL, 0.82f);
            j.wristR = Vector3.Lerp(j.shoulderR, handR, 0.82f);
            j.elbowL = Vector3.Lerp(j.shoulderL, j.wristL, 0.5f);
            j.elbowR = Vector3.Lerp(j.shoulderR, j.wristR, 0.5f);
            j.armRadius = Mathf.Max(0.07f * H, Vector3.Distance(j.shoulderL, handL) * 0.35f);

            var feetL = SubmeshVerts(mesh, mats, "shoe").Where(p => p.x < 0).ToList();
            j.legX = feetL.Count > 0 ? Mathf.Clamp(-Centroid(feetL).x, 0.04f * H, sx) : 0.5f * sx;
            return j;
        }

        static List<Vector3> SubmeshVerts(Mesh mesh, Material[] mats, string token)
        {
            var v = mesh.vertices;
            var set = new HashSet<int>();
            for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
                if (mats[s] && mats[s].name.ToLowerInvariant().Contains(token))
                    foreach (var i in mesh.GetTriangles(s)) set.Add(i);
            return set.Select(i => v[i]).ToList();
        }

        static Vector3 Centroid(IEnumerable<Vector3> pts)
        {
            var sum = Vector3.zero;
            int n = 0;
            foreach (var p in pts) { sum += p; n++; }
            return n > 0 ? sum / n : Vector3.zero;
        }

        static readonly string[] BoneOrder =
        {
            "Hips", "Spine", "Chest", "Neck", "Head",
            "LeftUpperArm", "LeftLowerArm", "LeftHand", "RightUpperArm", "RightLowerArm", "RightHand",
            "LeftUpperLeg", "LeftLowerLeg", "LeftFoot", "RightUpperLeg", "RightLowerLeg", "RightFoot",
        };

        static Transform[] BuildSkeleton(Transform root, Joints j, out Dictionary<string, Transform> map)
        {
            var m = new Dictionary<string, Transform>();
            void Bone(string name, string parent, Vector3 pos)
            {
                var t = new GameObject(name).transform;
                t.SetParent(parent == null ? root : m[parent], false);
                t.position = pos;
                m[name] = t;
            }
            float lx = j.legX;
            Bone("Hips", null, new Vector3(0, j.hipsY, 0));
            Bone("Spine", "Hips", new Vector3(0, j.spineY, 0));
            Bone("Chest", "Spine", new Vector3(0, j.chestY, 0));
            Bone("Neck", "Chest", new Vector3(0, j.neckY, 0));
            Bone("Head", "Neck", new Vector3(0, j.headY, 0));
            Bone("LeftUpperArm", "Chest", j.shoulderL);
            Bone("LeftLowerArm", "LeftUpperArm", j.elbowL);
            Bone("LeftHand", "LeftLowerArm", j.wristL);
            Bone("RightUpperArm", "Chest", j.shoulderR);
            Bone("RightLowerArm", "RightUpperArm", j.elbowR);
            Bone("RightHand", "RightLowerArm", j.wristR);
            Bone("LeftUpperLeg", "Hips", new Vector3(-lx, j.hipsY - 0.02f * j.H, 0));
            Bone("LeftLowerLeg", "LeftUpperLeg", new Vector3(-lx, j.kneeY, 0));
            Bone("LeftFoot", "LeftLowerLeg", new Vector3(-lx, j.ankleY, 0));
            Bone("RightUpperLeg", "Hips", new Vector3(lx, j.hipsY - 0.02f * j.H, 0));
            Bone("RightLowerLeg", "RightUpperLeg", new Vector3(lx, j.kneeY, 0));
            Bone("RightFoot", "RightLowerLeg", new Vector3(lx, j.ankleY, 0));
            map = m;
            return BoneOrder.Select(n => m[n]).ToArray();
        }

        static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, x));

        /// <summary>Two-bone weights per vertex by body region, blended smoothly across each joint.</summary>
        static BoneWeight[] ComputeWeights(Vector3[] v, Joints j)
        {
            int Idx(string n) => System.Array.IndexOf(BoneOrder, n);
            var w = new BoneWeight[v.Length];
            float blend = 0.03f * j.H;
            for (int i = 0; i < v.Length; i++)
            {
                var p = v[i];
                string a, b;
                float t;
                bool left = p.x < 0;
                var s = left ? j.shoulderL : j.shoulderR;
                var wr = left ? j.wristL : j.wristR;
                string L = left ? "Left" : "Right";
                var armDir = wr - s;
                float u = Vector3.Dot(p - s, armDir) / armDir.sqrMagnitude;
                float armDist = Vector3.Distance(p, s + armDir * Mathf.Clamp(u, 0, 1.4f));
                bool isArm = u > 0.05f && Mathf.Abs(p.x) > Mathf.Abs(s.x) * 0.95f && armDist < j.armRadius && p.y < j.neckY;

                if (p.y > j.neckY - blend && !isArm)
                {
                    a = "Chest"; b = "Head"; t = Smooth(j.neckY - blend, j.neckY + blend, p.y);
                }
                else if (isArm)
                {
                    if (u < 0.15f) { a = "Chest"; b = L + "UpperArm"; t = Smooth(0.05f, 0.2f, u); }
                    else if (u < 0.75f) { a = L + "UpperArm"; b = L + "LowerArm"; t = Smooth(0.42f, 0.58f, u); }
                    else { a = L + "LowerArm"; b = L + "Hand"; t = Smooth(0.95f, 1.05f, u); }
                }
                else if (p.y < j.hipsY + blend)
                {
                    if (Mathf.Abs(p.x) < j.legX * 0.25f && p.y > j.kneeY) { a = b = "Hips"; t = 0; }
                    else if (p.y > j.kneeY + blend * 1.5f) { a = "Hips"; b = L + "UpperLeg"; t = 1 - Smooth(j.hipsY - blend, j.hipsY + blend, p.y); }
                    else if (p.y > j.kneeY - blend) { a = L + "UpperLeg"; b = L + "LowerLeg"; t = 1 - Smooth(j.kneeY - blend, j.kneeY + blend * 1.5f, p.y); }
                    else if (p.y > j.ankleY) { a = L + "LowerLeg"; b = L + "Foot"; t = 1 - Smooth(j.ankleY - blend * 0.5f, j.ankleY + blend, p.y); }
                    else { a = b = L + "Foot"; t = 0; }
                }
                else if (p.y < j.spineY) { a = "Hips"; b = "Spine"; t = Smooth(j.hipsY, j.spineY + blend, p.y); }
                else { a = "Spine"; b = "Chest"; t = Smooth(j.spineY, j.chestY, p.y); }

                w[i] = a == b
                    ? new BoneWeight { boneIndex0 = Idx(a), weight0 = 1 }
                    : new BoneWeight { boneIndex0 = Idx(a), weight0 = 1 - t, boneIndex1 = Idx(b), weight1 = t };
            }
            return w;
        }

        static Avatar BuildAvatar(GameObject root, Dictionary<string, Transform> map)
        {
            // Describe the skeleton in T-pose: rotate the upper arms so each arm chain points straight out sideways.
            var saved = new Dictionary<Transform, Quaternion>();
            foreach (var side in new[] { "Left", "Right" })
            {
                var up = map[side + "UpperArm"];
                var dir = (map[side + "Hand"].position - up.position).normalized;
                saved[up] = up.localRotation;
                up.rotation = Quaternion.FromToRotation(dir, side == "Left" ? Vector3.left : Vector3.right) * up.rotation;
            }

            var skeleton = root.GetComponentsInChildren<Transform>(true)
                .Select(t => new SkeletonBone { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale })
                .ToArray();
            var human = BoneOrder.Select(n => new HumanBone { boneName = n, humanName = HumanName(n), limit = new HumanLimit { useDefaultValues = true } }).ToArray();
            var desc = new HumanDescription
            {
                human = human,
                skeleton = skeleton,
                upperArmTwist = 0.5f, lowerArmTwist = 0.5f, upperLegTwist = 0.5f, lowerLegTwist = 0.5f,
                armStretch = 0.05f, legStretch = 0.05f, feetSpacing = 0f, hasTranslationDoF = false,
            };
            var avatar = AvatarBuilder.BuildHumanAvatar(root, desc);
            foreach (var kv in saved) kv.Key.localRotation = kv.Value;
            if (!avatar.isValid || !avatar.isHuman) Debug.LogError($"[Art] Humanoid avatar for {root.name} is invalid");
            return avatar;
        }

        static string HumanName(string bone) => HumanTrait.BoneName.First(n => n.Replace(" ", "") == bone);
    }

    /// <summary>Wraps animated animal models: URP materials, ground-centred root, Generic Animator on the Model child.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class AnimalBuilder
    {
        public static GameObject Build(ArtItem item, GameObject src)
        {
            Dictionary<string, Material> mats = null;
            Material single = null;
            var stem = Path.GetFileNameWithoutExtension(item.Source);
            var folder = ArtLibraryBuilder.MaterialRoot + stem;
            Directory.CreateDirectory(folder);
            if (item.Source.EndsWith(".fbx"))
            {
                // Vuena: one albedo + ORM texture per animal
                var dir = Path.GetDirectoryName(item.Source)!.Replace('\\', '/');
                single = ArtLibraryBuilder.CreateOrUpdateMaterial($"{folder}/{stem}.mat", new GlbMaterialInfo
                {
                    name = stem, baseColor = Color.white, metallic = 0, roughness = 1,
                    baseTex = $"{dir}/{stem}_albedo.png", ormTex = $"{dir}/{stem}_orm.png",
                });
            }
            else
            {
                // glTFast materials -> URP Lit with the same factors (Quaternius animals are flat colours)
                mats = new Dictionary<string, Material>();
                foreach (var r in src.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                {
                    if (!m || mats.ContainsKey(m.name)) continue;
                    var c = m.HasProperty("baseColorFactor") ? m.GetColor("baseColorFactor") : m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
                    float rough = m.HasProperty("roughnessFactor") ? m.GetFloat("roughnessFactor") : 0.8f;
                    float metal = m.HasProperty("metallicFactor") ? m.GetFloat("metallicFactor") : 0f;
                    mats[m.name] = ArtLibraryBuilder.CreateOrUpdateMaterial($"{folder}/{ArtLibraryBuilder.Sanitize(m.name)}.mat",
                        new GlbMaterialInfo { name = m.name, baseColor = c.linear, metallic = metal, roughness = rough });
                }
            }

            var model = ArtLibraryBuilder.InstantiateModel(src, mats);
            if (single)
                foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                    r.sharedMaterials = Enumerable.Repeat(single, r.sharedMaterials.Length).ToArray();
            var size = ArtLibraryBuilder.RendererBounds(model).size;
            float k = item.TargetLength > 0 ? item.TargetLength / Mathf.Max(size.x, size.z) : item.TargetHeight > 0 ? item.TargetHeight / size.y : 1f;
            model.transform.localScale *= k;
            var root = ArtLibraryBuilder.Wrap(item.Name, model);

            var animator = model.GetComponent<Animator>();
            if (!animator) animator = model.AddComponent<Animator>();
            animator.runtimeAnimatorController = AnimationLibrary.AnimalController(item);
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            if (item.Source.EndsWith(".fbx"))
                animator.avatar = AssetDatabase.LoadAllAssetsAtPath(item.Source).OfType<Avatar>().FirstOrDefault();
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layers.Character;
            return root;
        }
    }
}

