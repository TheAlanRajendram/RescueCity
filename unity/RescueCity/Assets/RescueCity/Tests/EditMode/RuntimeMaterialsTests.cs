using NUnit.Framework;
using UnityEngine;

namespace RescueCity.Tests
{
    public class RuntimeMaterialsTests
    {
        [TestCase("RescueCity/Materials/MarkerTransparent")]
        [TestCase("RescueCity/Materials/HoseLine")]
        [TestCase("RescueCity/Materials/ParticleAdditive")]
        [TestCase("RescueCity/Materials/ParticleAlpha")]
        [TestCase("RescueCity/Materials/ProceduralSky")]
        public void RuntimeMaterialTemplate_ExistsWithValidShader(string resourcePath)
        {
            var mat = Resources.Load<Material>(resourcePath);
            Assert.IsNotNull(mat, $"Missing runtime material template at Resources/{resourcePath}.mat");
            Assert.IsNotNull(mat.shader, $"Material {resourcePath} has null shader");
            Assert.IsTrue(mat.shader.isSupported, $"Shader {mat.shader.name} is not supported");
            Assert.AreNotEqual("Hidden/InternalErrorShader", mat.shader.name, $"Material {resourcePath} uses error shader");
        }
    }
}
