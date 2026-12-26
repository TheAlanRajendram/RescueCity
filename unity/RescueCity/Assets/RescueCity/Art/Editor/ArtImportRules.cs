using System.IO;
using UnityEditor;
using UnityEngine;

namespace RescueCity.Art.EditorTools
{
    /// <summary>
    /// Import defaults for third-party art. Only applied the first time an asset is imported
    /// (importSettingsMissing), so later tweaks by <see cref="ArtLibraryBuilder"/> or by hand stick.
    /// </summary>
    sealed class ArtImportRules : AssetPostprocessor
    {
        public const string ThirdPartyRoot = "Assets/ThirdParty/";

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(ThirdPartyRoot) || !assetImporter.importSettingsMissing) return;
            var ti = (TextureImporter)assetImporter;
            var name = Path.GetFileNameWithoutExtension(assetPath).ToLowerInvariant();
            ApplyTextureRules(ti, assetPath, name);
        }

        public const string Marker = "rescuecity-art-rules-v1";

        public static void ApplyTextureRules(TextureImporter ti, string path, string name)
        {
            ti.userData = Marker;
            ti.mipmapEnabled = true;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.maxTextureSize = 1024;
            ti.anisoLevel = 2;

            if (path.Contains("/HDRI/"))
            {
                ti.textureType = TextureImporterType.Default;
                ti.textureShape = TextureImporterShape.Texture2D;
                ti.sRGBTexture = false;
                ti.maxTextureSize = path.Contains("_4k") ? 4096 : 2048;
                ti.wrapModeU = TextureWrapMode.Repeat;
                ti.wrapModeV = TextureWrapMode.Clamp;
                return;
            }

            bool polyHaven = path.Contains("/PolyHaven/Textures/");
            if (polyHaven)
            {
                ti.maxTextureSize = 2048;
                ti.anisoLevel = 8;
                ti.wrapMode = TextureWrapMode.Repeat;
            }

            if (name.EndsWith("_normal") || name.Contains("_nor_gl"))
            {
                ti.textureType = TextureImporterType.NormalMap;
                ti.sRGBTexture = false;
            }
            else if (name.EndsWith("_mr") || name.EndsWith("_orm") || name.Contains("_arm_"))
            {
                // glTF ORM layout (R=AO, G=roughness, B=metal) -> URP mask (R=metal, G=AO, A=smoothness)
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = false;
                ti.swizzleR = TextureImporterSwizzle.B;
                ti.swizzleG = name.EndsWith("_mr") ? TextureImporterSwizzle.One : TextureImporterSwizzle.R;
                ti.swizzleB = TextureImporterSwizzle.Zero;
                ti.swizzleA = TextureImporterSwizzle.OneMinusG;
            }
            else
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = true;
            }
        }

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(ThirdPartyRoot) || !assetImporter.importSettingsMissing) return;
            var mi = (ModelImporter)assetImporter;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.importCameras = false;
            mi.importLights = false;
            mi.isReadable = false;
            mi.meshCompression = ModelImporterMeshCompression.Off;

            if (assetPath.Contains("/UniversalAnimationLibrary/"))
            {
                // Humanoid clip library: its own avatar, clips retarget onto any humanoid
                mi.animationType = ModelImporterAnimationType.Human;
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                mi.importAnimation = true;
            }
            else if (assetPath.Contains("/Vuena/"))
            {
                mi.animationType = ModelImporterAnimationType.Generic;
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                mi.importAnimation = true;
            }
        }
    }
}
