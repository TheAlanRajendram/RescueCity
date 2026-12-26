using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace RescueCity.Art.EditorTools
{
    [Serializable]
    public sealed class GlbMaterialInfo
    {
        public string name;
        public Color baseColor = Color.white;     // linear (glTF)
        public float metallic;
        public float roughness = 1f;
        public Color emissive = Color.black;      // linear (glTF), already multiplied by emissive strength
        public string alphaMode = "OPAQUE";
        public float alphaCutoff = 0.5f;
        public bool doubleSided;
        public float normalScale = 1f;
        public string baseTex, normalTex, ormTex, emissiveTex;
    }

    [Serializable]
    public sealed class GlbArtInfo
    {
        public string source;
        public List<GlbMaterialInfo> materials = new List<GlbMaterialInfo>();
        public GlbMaterialInfo Find(string matName) => materials.FirstOrDefault(m => m.name == matName);
    }

    /// <summary>
    /// GLB preparation: extracts the embedded images byte-exact into a Textures folder next to the .glb
    /// (so Unity's TextureImporter can compress / size / swizzle them), records the material parameters in a
    /// sidecar json and rewrites the .glb without images. Idempotent: an already stripped .glb just returns the sidecar.
    /// Texture file suffixes drive <see cref="ArtImportRules"/>: _basecolor, _normal, _mr (metal/rough), _orm (+AO), _emissive.
    /// </summary>
    public static class GlbTools
    {
        const uint Magic = 0x46546C67, ChunkJson = 0x4E4F534A, ChunkBin = 0x004E4942;

        public static string SidecarPath(string glbPath) =>
            Path.Combine(Path.GetDirectoryName(glbPath)!, "Textures", Path.GetFileNameWithoutExtension(glbPath), "art.json").Replace('\\', '/');

        public static GlbArtInfo Prepare(string glbAssetPath)
        {
            var sidecar = SidecarPath(glbAssetPath);
            var bytes = File.ReadAllBytes(glbAssetPath);
            ReadGlb(bytes, out var root, out var bin);
            var images = MiniJson.Arr(root, "images");
            if ((images == null || images.Count == 0) && File.Exists(sidecar))
                return JsonUtility.FromJson<GlbArtInfo>(File.ReadAllText(sidecar));

            var slug = Path.GetFileNameWithoutExtension(glbAssetPath);
            var texDir = Path.GetDirectoryName(sidecar)!.Replace('\\', '/');
            Directory.CreateDirectory(texDir);

            var textures = MiniJson.Arr(root, "textures");
            var bufferViews = MiniJson.Arr(root, "bufferViews");
            var materials = MiniJson.Arr(root, "materials") ?? new List<object>();

            int TexToImage(object texInfo)
            {
                if (texInfo == null || textures == null) return -1;
                int t = (int)MiniJson.Num(texInfo, "index", -1);
                if (t < 0 || t >= textures.Count) return -1;
                return (int)MiniJson.Num(textures[t], "source", -1);
            }

            // role per image (first use wins); MR images that are also occlusion become ORM
            var role = new Dictionary<int, string>();
            foreach (var m in materials)
            {
                var pbr = MiniJson.Obj(m, "pbrMetallicRoughness");
                int bc = TexToImage(MiniJson.Obj(pbr, "baseColorTexture"));
                int mr = TexToImage(MiniJson.Obj(pbr, "metallicRoughnessTexture"));
                int nm = TexToImage(MiniJson.Obj(m, "normalTexture"));
                int oc = TexToImage(MiniJson.Obj(m, "occlusionTexture"));
                int em = TexToImage(MiniJson.Obj(m, "emissiveTexture"));
                if (bc >= 0 && !role.ContainsKey(bc)) role[bc] = "basecolor";
                if (nm >= 0 && !role.ContainsKey(nm)) role[nm] = "normal";
                if (mr >= 0 && !role.ContainsKey(mr)) role[mr] = mr == oc ? "orm" : "mr";
                if (em >= 0 && !role.ContainsKey(em)) role[em] = "emissive";
            }

            var imagePath = new Dictionary<int, string>();
            if (images != null)
            {
                for (int i = 0; i < images.Count; i++)
                {
                    if (!role.TryGetValue(i, out var r)) continue;
                    int bv = (int)MiniJson.Num(images[i], "bufferView", -1);
                    if (bv < 0) continue;
                    var view = bufferViews[bv];
                    int off = (int)MiniJson.Num(view, "byteOffset", 0), len = (int)MiniJson.Num(view, "byteLength", 0);
                    var mime = MiniJson.Str(images[i], "mimeType") ?? "image/png";
                    var ext = mime.Contains("jpeg") || mime.Contains("jpg") ? ".jpg" : ".png";
                    var file = $"{texDir}/{slug}_{i}_{r}{ext}";
                    var data = new byte[len];
                    Buffer.BlockCopy(bin, off, data, 0, len);
                    File.WriteAllBytes(file, data);
                    imagePath[i] = file;
                }
            }

            var info = new GlbArtInfo { source = Path.GetFileName(glbAssetPath) };
            foreach (var m in materials)
            {
                var pbr = MiniJson.Obj(m, "pbrMetallicRoughness");
                var mi = new GlbMaterialInfo { name = MiniJson.Str(m, "name") ?? "material" };
                var bcf = MiniJson.Arr(pbr, "baseColorFactor");
                if (bcf != null) mi.baseColor = new Color((float)(double)bcf[0], (float)(double)bcf[1], (float)(double)bcf[2], (float)(double)bcf[3]);
                mi.metallic = (float)MiniJson.Num(pbr, "metallicFactor", 1);
                mi.roughness = (float)MiniJson.Num(pbr, "roughnessFactor", 1);
                var ef = MiniJson.Arr(m, "emissiveFactor");
                float strength = (float)MiniJson.Num(MiniJson.Obj(MiniJson.Obj(m, "extensions"), "KHR_materials_emissive_strength"), "emissiveStrength", 1);
                if (ef != null) mi.emissive = new Color((float)(double)ef[0], (float)(double)ef[1], (float)(double)ef[2]) * strength;
                mi.alphaMode = MiniJson.Str(m, "alphaMode") ?? "OPAQUE";
                mi.alphaCutoff = (float)MiniJson.Num(m, "alphaCutoff", 0.5);
                mi.doubleSided = m is Dictionary<string, object> dm && dm.TryGetValue("doubleSided", out var ds) && ds is bool b && b;
                mi.normalScale = (float)MiniJson.Num(MiniJson.Obj(m, "normalTexture"), "scale", 1);
                string P(int img) => img >= 0 && imagePath.TryGetValue(img, out var p) ? p : null;
                mi.baseTex = P(TexToImage(MiniJson.Obj(pbr, "baseColorTexture")));
                mi.normalTex = P(TexToImage(MiniJson.Obj(m, "normalTexture")));
                mi.ormTex = P(TexToImage(MiniJson.Obj(pbr, "metallicRoughnessTexture")));
                mi.emissiveTex = P(TexToImage(MiniJson.Obj(m, "emissiveTexture")));
                info.materials.Add(mi);
            }
            File.WriteAllText(sidecar, JsonUtility.ToJson(info, true));

            if (images != null && images.Count > 0)
                File.WriteAllBytes(glbAssetPath, StripImages(root, bin));
            return info;
        }

        static void ReadGlb(byte[] b, out Dictionary<string, object> json, out byte[] bin)
        {
            if (BitConverter.ToUInt32(b, 0) != Magic) throw new InvalidDataException("Not a GLB file");
            int offset = 12;
            json = null;
            bin = Array.Empty<byte>();
            while (offset < b.Length)
            {
                int len = BitConverter.ToInt32(b, offset);
                uint type = BitConverter.ToUInt32(b, offset + 4);
                if (type == ChunkJson) json = (Dictionary<string, object>)MiniJson.Parse(Encoding.UTF8.GetString(b, offset + 8, len));
                else if (type == ChunkBin) { bin = new byte[len]; Buffer.BlockCopy(b, offset + 8, bin, 0, len); }
                offset += 8 + len;
            }
        }

        /// <summary>Removes images/textures/samplers and their buffer views, compacting the binary chunk.</summary>
        static byte[] StripImages(Dictionary<string, object> root, byte[] bin)
        {
            var images = MiniJson.Arr(root, "images");
            var bufferViews = MiniJson.Arr(root, "bufferViews");
            var drop = new HashSet<int>();
            foreach (var img in images)
            {
                int bv = (int)MiniJson.Num(img, "bufferView", -1);
                if (bv >= 0) drop.Add(bv);
            }

            var remap = new Dictionary<int, int>();
            var newViews = new List<object>();
            var ms = new MemoryStream();
            for (int i = 0; i < bufferViews.Count; i++)
            {
                if (drop.Contains(i)) continue;
                var v = (Dictionary<string, object>)bufferViews[i];
                int off = (int)MiniJson.Num(v, "byteOffset", 0), len = (int)MiniJson.Num(v, "byteLength", 0);
                while (ms.Length % 4 != 0) ms.WriteByte(0);
                v["byteOffset"] = (double)ms.Length;
                ms.Write(bin, off, len);
                remap[i] = newViews.Count;
                newViews.Add(v);
            }
            while (ms.Length % 4 != 0) ms.WriteByte(0);
            root["bufferViews"] = newViews;

            void Remap(Dictionary<string, object> o)
            {
                if (o != null && o.TryGetValue("bufferView", out var bv) && bv is double d) o["bufferView"] = (double)remap[(int)d];
            }
            foreach (var a in MiniJson.Arr(root, "accessors") ?? new List<object>())
            {
                var acc = (Dictionary<string, object>)a;
                Remap(acc);
                var sparse = MiniJson.Obj(acc, "sparse");
                Remap(MiniJson.Obj(sparse, "indices"));
                Remap(MiniJson.Obj(sparse, "values"));
            }

            root.Remove("images");
            root.Remove("textures");
            root.Remove("samplers");
            foreach (var m in MiniJson.Arr(root, "materials") ?? new List<object>())
            {
                var md = (Dictionary<string, object>)m;
                md.Remove("normalTexture");
                md.Remove("occlusionTexture");
                md.Remove("emissiveTexture");
                var pbr = MiniJson.Obj(md, "pbrMetallicRoughness");
                pbr?.Remove("baseColorTexture");
                pbr?.Remove("metallicRoughnessTexture");
            }
            var buffers = MiniJson.Arr(root, "buffers");
            ((Dictionary<string, object>)buffers[0])["byteLength"] = (double)ms.Length;
            if (root.TryGetValue("extensionsUsed", out var eu) && eu is List<object> used) used.Remove("KHR_texture_transform");

            var jsonBytes = Encoding.UTF8.GetBytes(MiniJson.Serialize(root));
            int jsonPad = (4 - jsonBytes.Length % 4) % 4;
            var binBytes = ms.ToArray();
            var outMs = new MemoryStream();
            var w = new BinaryWriter(outMs);
            int total = 12 + 8 + jsonBytes.Length + jsonPad + 8 + binBytes.Length;
            w.Write(Magic); w.Write(2u); w.Write(total);
            w.Write(jsonBytes.Length + jsonPad); w.Write(ChunkJson); w.Write(jsonBytes);
            for (int i = 0; i < jsonPad; i++) w.Write((byte)0x20);
            w.Write(binBytes.Length); w.Write(ChunkBin); w.Write(binBytes);
            w.Flush();
            return outMs.ToArray();
        }
    }
}
