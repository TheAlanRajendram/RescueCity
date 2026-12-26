using System;
using RescueCity.Contracts;
using UnityEngine;
using QualityLevel = RescueCity.Contracts.QualityLevel;
using UnityEngine.InputSystem;

namespace RescueCity.UI
{
    /// <summary>
    /// ISettingsService backed by PlayerPrefs (JSON). Applies quality (QualitySettings level by name, else by index),
    /// master volume (AudioListener.volume) and keyboard binding overrides on the shared Controls asset.
    /// Music/SFX volume, look sensitivity, invert Y and show FPS are read by the owning streams via Current/Changed.
    /// </summary>
    public sealed class PlayerPrefsSettingsService : ISettingsService
    {
        public const string DefaultKey = "RescueCity.Settings.v1";

        readonly string _key;
        readonly InputActionAsset _controls;

        public GameSettings Current { get; private set; }
        public event Action<GameSettings> Changed;

        public PlayerPrefsSettingsService(string key = DefaultKey, InputActionAsset controls = null)
        {
            _key = key;
            _controls = controls;
            Current = Load(key);
            ApplyToEngine(Current);
        }

        public static GameSettings Load(string key)
        {
            var json = PlayerPrefs.GetString(key, "");
            if (string.IsNullOrEmpty(json)) return new GameSettings();
            try
            {
                var s = JsonUtility.FromJson<GameSettings>(json);
                return Sanitize(s ?? new GameSettings());
            }
            catch (Exception)
            {
                return new GameSettings();
            }
        }

        public static GameSettings Clone(GameSettings s) => JsonUtility.FromJson<GameSettings>(JsonUtility.ToJson(s ?? new GameSettings()));

        static GameSettings Sanitize(GameSettings s)
        {
            s.masterVolume = Mathf.Clamp01(s.masterVolume);
            s.musicVolume = Mathf.Clamp01(s.musicVolume);
            s.sfxVolume = Mathf.Clamp01(s.sfxVolume);
            s.lookSensitivity = float.IsNaN(s.lookSensitivity) ? 1f : Mathf.Clamp(s.lookSensitivity, 0.2f, 3f);
            if (!Enum.IsDefined(typeof(QualityLevel), s.quality)) s.quality = QualityLevel.High;
            s.bindingOverrides ??= "";
            return s;
        }

        public void Apply(GameSettings settings)
        {
            Current = Sanitize(Clone(settings));
            PlayerPrefs.SetString(_key, JsonUtility.ToJson(Current));
            ApplyToEngine(Current);
            Changed?.Invoke(Current);
        }

        /// <summary>Flushes PlayerPrefs to disk (called when leaving the settings screen).</summary>
        public void Flush() => PlayerPrefs.Save();

        void ApplyToEngine(GameSettings s)
        {
            int level = QualityIndex(s.quality, QualitySettings.names);
            if (level >= 0 && level != QualitySettings.GetQualityLevel()) QualitySettings.SetQualityLevel(level, true);
            QualitySettings.lodBias = s.quality switch
            {
                QualityLevel.Low => 0.6f,
                QualityLevel.Medium => 1f,
                QualityLevel.High => 1.5f,
                _ => 2f,
            };
            if (!Application.isEditor)
            {
                Screen.fullScreenMode = s.fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
                Screen.fullScreen = s.fullscreen;
            }
            AudioListener.volume = s.masterVolume;
            if (_controls != null)
            {
                _controls.RemoveAllBindingOverrides();
                if (!string.IsNullOrEmpty(s.bindingOverrides))
                {
                    try
                    {
                        _controls.LoadBindingOverridesFromJson(s.bindingOverrides);
                    }
                    catch (Exception e)
                    {
                        Debug.LogWarning($"[UI] Ignoring broken key bindings: {e.Message}");
                    }
                }
            }
        }

        /// <summary>Quality level by matching name (Low/Medium/High/Ultra), else spread across the available levels.</summary>
        public static int QualityIndex(QualityLevel q, string[] names)
        {
            if (names == null || names.Length == 0) return -1;
            for (int i = 0; i < names.Length; i++)
                if (string.Equals(names[i], q.ToString(), StringComparison.OrdinalIgnoreCase))
                    return i;
            return Mathf.Clamp(Mathf.RoundToInt((int)q / 3f * (names.Length - 1)), 0, names.Length - 1);
        }
    }
}
