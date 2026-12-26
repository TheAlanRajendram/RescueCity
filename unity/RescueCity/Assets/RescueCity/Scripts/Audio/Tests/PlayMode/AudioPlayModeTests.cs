using System.Collections;
using NUnit.Framework;
using RescueCity.Contracts;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace RescueCity.Audio.Tests.PlayMode
{
    public class AudioPlayModeTests
    {
        [UnityTest]
        public IEnumerator AudioSystem_BuildsProceduralClipsAndHandlesEvents()
        {
            yield return SceneManager.LoadSceneAsync("Main", LoadSceneMode.Single);
            yield return null;
            var audio = Object.FindAnyObjectByType<AudioSystem>();
            Assert.IsNotNull(audio);
            Assert.GreaterOrEqual(audio.ClipCount, 15);
            GameEvents.RaiseSound(UiSound.Click);
            GameEvents.RaiseSound(UiSound.Radio);
            GameEvents.RaiseImpact(Vector3.zero, 8f, true);
            yield return null;
        }
    }
}
