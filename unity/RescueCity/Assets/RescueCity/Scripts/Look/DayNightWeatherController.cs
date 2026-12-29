using RescueCity.Contracts;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using QualityLevel = RescueCity.Contracts.QualityLevel;

namespace RescueCity.Look
{
    /// <summary>
    /// Day/night sky, sun/moon directional lighting, fog, post-processing volume,
    /// rain particles (from IGameState.Rain) and dynamic URP shadow distance by quality preset.
    /// </summary>
    public sealed class DayNightWeatherController : MonoBehaviour
    {
        static readonly Color DayLight = new Color(1.0f, 0.96f, 0.88f);
        static readonly Color SunsetLight = new Color(1.0f, 0.66f, 0.42f);
        static readonly Color MoonLight = new Color(0.62f, 0.72f, 0.98f);

        static readonly Color DayFog = new Color(0.74f, 0.84f, 0.93f);
        static readonly Color SunsetFog = new Color(0.90f, 0.68f, 0.54f);
        static readonly Color NightFog = new Color(0.09f, 0.14f, 0.25f);
        static readonly Color StormFog = new Color(0.42f, 0.46f, 0.52f);

        Light _sun;
        Material _sky;
        ParticleSystem _rain;
        ParticleSystem.EmissionModule _rainEmit;
        Volume _volume;
        VolumeProfile _profile;
        float _rainSmoothed;
        float _lightningTimer = 9f;
        float _flash;

        public float NightFactor { get; private set; }
        public float RainIntensity => _rainSmoothed;

        void Start()
        {
            FindOrCreateSun();
            SetupSky();
            SetupVolume();
            SetupRain();

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.ambientMode = AmbientMode.Trilight;

            if (GameServices.TryGet<ISettingsService>(out var s))
            {
                ApplyQuality(s.Current.quality);
                s.Changed += OnSettingsChanged;
            }
            ApplyAt(GameServices.TryGet<IGameState>(out var gs) ? gs.TimeOfDay : 9.5f, 0f);
        }

        void OnSettingsChanged(GameSettings s)
        {
            if (s != null) ApplyQuality(s.quality);
        }

        static void ApplyQuality(QualityLevel q)
        {
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.shadowDistance = q switch
                {
                    QualityLevel.Low => 70f,
                    QualityLevel.Medium => 125f,
                    QualityLevel.High => 200f,
                    _ => 280f,
                };
            }
        }

        void FindOrCreateSun()
        {
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l.type == LightType.Directional) { _sun = l; break; }
            }
            if (!_sun)
            {
                var go = new GameObject("Sun");
                go.transform.SetParent(transform, false);
                _sun = go.AddComponent<Light>();
                _sun.type = LightType.Directional;
            }
            _sun.shadows = LightShadows.Soft;
            _sun.shadowStrength = 0.85f;
        }

        void SetupSky()
        {
            var tpl = Resources.Load<Material>("RescueCity/Materials/ProceduralSky");
            if (tpl)
            {
                _sky = new Material(tpl);
            }
            else
            {
                var shader = Shader.Find("Skybox/Procedural");
                if (!shader) return;
                _sky = new Material(shader);
            }
            _sky.SetFloat("_SunSize", 0.035f);
            _sky.SetFloat("_SunSizeConvergence", 6f);
            RenderSettings.skybox = _sky;
        }

        void SetupVolume()
        {
            var go = new GameObject("LookVolume");
            go.transform.SetParent(transform, false);
            _volume = go.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = 1f;
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();

            var tone = _profile.Add<Tonemapping>(true);
            tone.mode.overrideState = true;
            tone.mode.value = TonemappingMode.ACES;

            var bloom = _profile.Add<Bloom>(true);
            bloom.threshold.overrideState = true;
            bloom.threshold.value = 1.0f;
            bloom.intensity.overrideState = true;
            bloom.intensity.value = 0.35f;
            bloom.scatter.overrideState = true;
            bloom.scatter.value = 0.6f;

            var color = _profile.Add<ColorAdjustments>(true);
            color.postExposure.overrideState = true;
            color.postExposure.value = 0.12f;
            color.contrast.overrideState = true;
            color.contrast.value = 6f;
            color.saturation.overrideState = true;
            color.saturation.value = 10f;

            var vig = _profile.Add<Vignette>(true);
            vig.intensity.overrideState = true;
            vig.intensity.value = 0.14f;
            vig.smoothness.overrideState = true;
            vig.smoothness.value = 0.55f;

            _volume.sharedProfile = _profile;
        }

        void SetupRain()
        {
            var go = new GameObject("RainParticles");
            go.transform.SetParent(transform, false);
            _rain = go.AddComponent<ParticleSystem>();
            var main = _rain.main;
            main.maxParticles = 3000;
            main.startLifetime = 0.9f;
            main.startSpeed = 32f;
            main.startSize = 0.045f;
            main.startColor = new Color(0.8f, 0.88f, 1f, 0.55f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 0.5f;

            var shape = _rain.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(65f, 1f, 65f);
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

            _rainEmit = _rain.emission;
            _rainEmit.rateOverTime = 0f;

            var ren = go.GetComponent<ParticleSystemRenderer>();
            ren.renderMode = ParticleSystemRenderMode.Stretch;
            ren.lengthScale = 3.2f;
            ren.velocityScale = 0.04f;
            ren.shadowCastingMode = ShadowCastingMode.Off;
            ren.receiveShadows = false;
            var tpl = Resources.Load<Material>("RescueCity/Materials/ParticleAlpha");
            var shader = tpl ? null : (Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit"));
            var mat = tpl ? new Material(tpl) : shader ? new Material(shader) : null;
            if (mat)
            {
                var tex = CreateRaindropTexture();
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.82f, 0.90f, 1f, 0.55f));
                if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
                if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
                if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                mat.renderQueue = (int)RenderQueue.Transparent;
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                ren.material = mat;
                _rainMat = mat;
                _rainTex = tex;
            }
        }

        Material _rainMat;
        Texture2D _rainTex;

        static Texture2D CreateRaindropTexture()
        {
            const int w = 8, h = 32;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float fy = Mathf.Sin((y + 0.5f) / h * Mathf.PI);
                for (int x = 0; x < w; x++)
                {
                    float fx = 1f - Mathf.Abs((x + 0.5f) / w * 2f - 1f);
                    byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(fx * fx * fy) * 200f);
                    pixels[y * w + x] = new Color32(220, 235, 255, a);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            float hours = 9.5f;
            float targetRain = 0f;
            if (GameServices.TryGet<IGameState>(out var gs))
            {
                hours = gs.TimeOfDay;
                targetRain = Mathf.Clamp01(gs.Rain);
            }

            _rainSmoothed = Mathf.MoveTowards(_rainSmoothed, targetRain, Mathf.Max(dt, 0.016f) * 0.45f);
            _flash = Mathf.Max(0f, _flash - dt * 3.2f);
            if (_rainSmoothed > 0.6f)
            {
                _lightningTimer -= dt;
                if (_lightningTimer <= 0f)
                {
                    _lightningTimer = Random.Range(7f, 15f);
                    _flash = 1f;
                }
            }

            ApplyAt(hours, _rainSmoothed);

            if (_rain)
            {
                var cam = Camera.main;
                if (cam) _rain.transform.position = cam.transform.position + Vector3.up * 20f;
                _rainEmit.rateOverTime = _rainSmoothed * 2200f;
            }
        }

        public void ApplyAt(float hours, float storm)
        {
            float elev = Mathf.Sin((hours - 6f) / 12f * Mathf.PI);
            float az = (hours - 6f) / 12f * Mathf.PI + 0.5f;
            float sunset = Mathf.Clamp01(1f - Mathf.Abs(elev) * 4f);
            NightFactor = 1f - Mathf.Clamp01(elev * 4f + 0.5f);

            if (_sun)
            {
                if (elev > 0.02f)
                {
                    float pitch = Mathf.Lerp(8f, 70f, Mathf.Clamp01(elev));
                    _sun.transform.rotation = Quaternion.Euler(pitch, az * Mathf.Rad2Deg, 0f);
                    _sun.color = Color.Lerp(DayLight, SunsetLight, sunset * 0.85f);
                    _sun.intensity = Mathf.Lerp(1.65f, 1.05f, sunset) * Mathf.Lerp(1f, 0.4f, storm) * Mathf.Clamp(elev * 5f, 0.25f, 1f);
                }
                else
                {
                    _sun.transform.rotation = Quaternion.Euler(48f, -145f, 0f);
                    _sun.color = MoonLight;
                    _sun.intensity = 0.42f * (1f - storm * 0.45f) + _flash * 2.2f;
                }
            }

            Color ambSky = Color.Lerp(new Color(0.56f, 0.72f, 0.90f), new Color(0.14f, 0.19f, 0.34f), NightFactor);
            ambSky = Color.Lerp(ambSky, new Color(0.35f, 0.39f, 0.46f), storm * 0.7f);
            RenderSettings.ambientSkyColor = ambSky + Color.white * (_flash * 0.5f);
            RenderSettings.ambientEquatorColor = Color.Lerp(new Color(0.45f, 0.47f, 0.50f), new Color(0.11f, 0.14f, 0.22f), NightFactor);
            RenderSettings.ambientGroundColor = Color.Lerp(new Color(0.30f, 0.28f, 0.24f), new Color(0.08f, 0.09f, 0.12f), NightFactor);

            Color fog = Color.Lerp(DayFog, SunsetFog, sunset * 0.8f);
            fog = Color.Lerp(fog, NightFog, NightFactor);
            fog = Color.Lerp(fog, StormFog * Mathf.Lerp(1f, 0.4f, NightFactor), storm * 0.85f);
            RenderSettings.fogColor = fog;
            RenderSettings.fogDensity = Mathf.Lerp(0.00095f, 0.0038f, storm);

            if (_sky)
            {
                _sky.SetFloat("_AtmosphereThickness", Mathf.Lerp(0.95f, 1.35f, sunset * 0.6f));
                Color skyTint = Color.Lerp(new Color(0.5f, 0.5f, 0.5f), new Color(0.15f, 0.19f, 0.35f), NightFactor);
                skyTint = Color.Lerp(skyTint, new Color(0.32f, 0.36f, 0.42f), storm * 0.85f);
                _sky.SetColor("_SkyTint", skyTint);
                _sky.SetFloat("_Exposure", Mathf.Lerp(1.15f, 0.28f, NightFactor) * Mathf.Lerp(1f, 0.62f, storm) + _flash * 0.8f);
            }
        }

        void OnDestroy()
        {
            if (GameServices.TryGet<ISettingsService>(out var s)) s.Changed -= OnSettingsChanged;
            if (_sky) Destroy(_sky);
            if (_profile) Destroy(_profile);
            if (_rainMat) Destroy(_rainMat);
            if (_rainTex) Destroy(_rainTex);
        }
    }

    public sealed class LookInstaller : IGameInstaller
    {
        [UnityEngine.Scripting.Preserve]
        public LookInstaller() { }

        public int Order => 600;

        public void Install(GameContext context)
        {
            var go = new GameObject("DayNightWeather");
            go.transform.SetParent(context.Root, false);
            go.AddComponent<DayNightWeatherController>();
        }
    }
}
