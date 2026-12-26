using System;
using System.Collections.Generic;
using RescueCity.Contracts;
using RescueCity.Core;
using UnityEngine;

namespace RescueCity.Audio
{
    /// <summary>
    /// Fully procedural audio: engines, police/fire/ambulance sirens, horn, rain ambience,
    /// cheerful background music loop, and UI/gameplay one-shots. Zero external audio files.
    /// </summary>
    public sealed class AudioSystem : MonoBehaviour
    {
        const int Rate = 44100;

        AudioSource _engine, _siren, _horn, _rain, _music, _sfx;
        AudioClip _sirenPolice, _sirenFire, _sirenMedic;
        readonly Dictionary<UiSound, AudioClip> _uiClips = new Dictionary<UiSound, AudioClip>();
        AudioClip _impactClip;
        readonly List<AudioClip> _createdClips = new List<AudioClip>();

        float _sfxVol = 0.8f;
        float _musicVol = 0.5f;
        float _lastImpact;

        public int ClipCount => _createdClips.Count;

        void Awake()
        {
            _engine = MakeSource("Engine", true, 0f);
            _engine.clip = CreateEngineClip();
            _engine.Play();

            _sirenPolice = CreateSirenClip(Role.Police);
            _sirenFire = CreateSirenClip(Role.Fire);
            _sirenMedic = CreateSirenClip(Role.Medic);
            _siren = MakeSource("Siren", true, 0f);
            _siren.clip = _sirenPolice;
            _siren.Play();

            _horn = MakeSource("Horn", true, 0f);
            _horn.clip = CreateHornClip();
            _horn.Play();

            _rain = MakeSource("Rain", true, 0f);
            _rain.clip = CreateRainClip();
            _rain.Play();

            _music = MakeSource("Music", true, 0.14f);
            _music.clip = CreateMusicClip();
            _music.Play();

            _sfx = MakeSource("SFX", false, 1f);

            _uiClips[UiSound.Click] = ToneSeq(new[] { 880f }, 0.06f, 0.25f);
            _uiClips[UiSound.Open] = ToneSeq(new[] { 660f, 990f }, 0.12f, 0.22f);
            _uiClips[UiSound.Close] = ToneSeq(new[] { 990f, 660f }, 0.12f, 0.22f);
            _uiClips[UiSound.Radio] = ToneSeq(new[] { 1200f, 0f, 1500f }, 0.24f, 0.16f);
            _uiClips[UiSound.Ticket] = ToneSeq(new[] { 1046f, 1318f }, 0.18f, 0.2f);
            _uiClips[UiSound.Xp] = ToneSeq(new[] { Note(84), Note(88) }, 0.18f, 0.18f);
            _uiClips[UiSound.Success] = ToneSeq(new[] { Note(72), Note(76), Note(79), Note(84) }, 0.55f, 0.26f);
            _uiClips[UiSound.Fail] = ToneSeq(new[] { Note(71), Note(68), Note(64) }, 0.55f, 0.22f);
            _uiClips[UiSound.RankUp] = ToneSeq(new[] { Note(67), Note(71), Note(74), Note(79), Note(83), Note(86), Note(91) }, 0.85f, 0.24f);
            _impactClip = CreateImpactClip();

            if (GameServices.TryGet<ISettingsService>(out var s))
            {
                ApplySettings(s.Current);
                s.Changed += ApplySettings;
            }
            GameEvents.Sound += OnUiSound;
            GameEvents.Impact += OnImpact;
        }

        AudioSource MakeSource(string name, bool loop, float volume)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.loop = loop;
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.volume = volume;
            return src;
        }

        void ApplySettings(GameSettings s)
        {
            if (s == null) return;
            _sfxVol = Mathf.Clamp01(s.sfxVolume);
            _musicVol = Mathf.Clamp01(s.musicVolume);
            AudioListener.volume = Mathf.Clamp01(s.masterVolume);
        }

        void OnUiSound(UiSound sound)
        {
            if (_sfx && _uiClips.TryGetValue(sound, out var clip) && clip)
                _sfx.PlayOneShot(clip, _sfxVol);
        }

        void OnImpact(Vector3 point, float strength, bool byPlayer)
        {
            if (!byPlayer || strength < 3.5f || Time.unscaledTime - _lastImpact < 0.18f) return;
            _lastImpact = Time.unscaledTime;
            _sfx.PlayOneShot(_impactClip, _sfxVol * Mathf.Clamp01(strength / 18f));
        }

        void Update()
        {
            bool playing = !GameServices.TryGet<IGameState>(out var gs) || gs.Mode == GameMode.Play;
            float dt = Time.unscaledDeltaTime;

            IVehicle v = GameServices.TryGet<IPlayer>(out var pl) && pl.InVehicle ? pl.Vehicle : null;
            float speedRatio = v != null ? Mathf.Clamp01(v.SpeedKmh / 140f) : 0f;

            float wantEngine = playing && v != null ? (0.08f + speedRatio * 0.12f) * _sfxVol : 0f;
            _engine.volume = Mathf.MoveTowards(_engine.volume, wantEngine, dt * 1.5f);
            _engine.pitch = Mathf.Lerp(0.75f, 2.0f, speedRatio);

            bool sirenOn = playing && v != null && v.IsService && v.SirenOn;
            if (sirenOn)
            {
                var targetClip = v.ServiceRole == Role.Police ? _sirenPolice : v.ServiceRole == Role.Fire ? _sirenFire : _sirenMedic;
                if (_siren.clip != targetClip)
                {
                    _siren.clip = targetClip;
                    _siren.Play();
                }
            }
            _siren.volume = Mathf.MoveTowards(_siren.volume, sirenOn ? 0.16f * _sfxVol : 0f, dt * 2f);

            bool hornOn = playing && v != null && v.Horn;
            _horn.volume = Mathf.MoveTowards(_horn.volume, hornOn ? 0.14f * _sfxVol : 0f, dt * 4f);

            float rain = playing && gs != null ? Mathf.Clamp01(gs.Rain) : 0f;
            _rain.volume = Mathf.MoveTowards(_rain.volume, rain * 0.2f * _sfxVol, dt * 0.8f);

            _music.volume = Mathf.MoveTowards(_music.volume, _musicVol * (playing ? 0.13f : 0.08f), dt * 0.5f);
        }

        // ---------------- Procedural synthesis helpers ----------------

        static float Note(int midi) => 440f * Mathf.Pow(2f, (midi - 69) / 12f);

        AudioClip Register(string name, float[] data)
        {
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            _createdClips.Add(clip);
            return clip;
        }

        AudioClip CreateEngineClip()
        {
            int len = Rate;
            var d = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / Rate;
                float s = Mathf.Sin(t * 2f * Mathf.PI * 62f) * 0.5f + Mathf.Sin(t * 2f * Mathf.PI * 124f) * 0.25f + Mathf.Sin(t * 2f * Mathf.PI * 31f) * 0.25f;
                d[i] = s * 0.6f;
            }
            return Register("EngineLoop", d);
        }

        AudioClip CreateSirenClip(Role role)
        {
            float dur = role == Role.Police ? 2f : role == Role.Fire ? 3f : 1.1f;
            int len = Mathf.RoundToInt(Rate * dur);
            var d = new float[len];
            float phase = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / Rate;
                float freq;
                if (role == Role.Police) freq = 720f + (0.5f - 0.5f * Mathf.Cos(t / dur * Mathf.PI * 2f)) * 580f;
                else if (role == Role.Fire) freq = 500f + (0.5f - 0.5f * Mathf.Cos(t / dur * Mathf.PI * 2f)) * 480f;
                else freq = t < dur * 0.5f ? 660f : 880f;
                phase += freq / Rate * Mathf.PI * 2f;
                // Softly rounded triangle/sine hybrid so it sounds pleasant for kids.
                d[i] = (Mathf.Sin(phase) * 0.75f + Mathf.Sin(phase * 2f) * 0.2f) * 0.55f;
            }
            return Register($"Siren_{role}", d);
        }

        AudioClip CreateHornClip()
        {
            int len = Rate;
            var d = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / Rate;
                d[i] = (Mathf.Sin(t * 2f * Mathf.PI * 392f) + Mathf.Sin(t * 2f * Mathf.PI * 494f)) * 0.35f;
            }
            return Register("HornLoop", d);
        }

        AudioClip CreateRainClip()
        {
            int len = Rate * 2;
            var d = new float[len];
            var rng = new System.Random(99);
            float lp = 0f;
            for (int i = 0; i < len; i++)
            {
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (n - lp) * 0.22f;
                d[i] = lp * 0.5f;
            }
            return Register("RainLoop", d);
        }

        AudioClip CreateImpactClip()
        {
            int len = Mathf.RoundToInt(Rate * 0.22f);
            var d = new float[len];
            var rng = new System.Random(7);
            float phase = 0f;
            for (int i = 0; i < len; i++)
            {
                float p = (float)i / len;
                float env = (1f - p) * (1f - p);
                phase += Mathf.Lerp(110f, 45f, p) / Rate * Mathf.PI * 2f;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.3f;
                d[i] = (Mathf.Sin(phase) * 0.7f + noise) * env * 0.75f;
            }
            return Register("Impact", d);
        }

        AudioClip ToneSeq(float[] freqs, float totalDur, float amp)
        {
            int len = Mathf.Max(64, Mathf.RoundToInt(Rate * totalDur));
            var d = new float[len];
            int seg = Mathf.Max(1, len / freqs.Length);
            float phase = 0f;
            for (int i = 0; i < len; i++)
            {
                int idx = Mathf.Min(freqs.Length - 1, i / seg);
                float f = freqs[idx];
                float local = (float)(i % seg) / seg;
                float env = Mathf.Min(1f, local * 18f) * (1f - local);
                if (f > 1f)
                {
                    phase += f / Rate * Mathf.PI * 2f;
                    d[i] = Mathf.Sin(phase) * env * amp;
                }
            }
            return Register($"Tone_{freqs.Length}_{totalDur:F2}", d);
        }

        AudioClip CreateMusicClip()
        {
            // Bright, gentle 4-bar loop: I - V - vi - IV in C major.
            const float stepSec = 0.24f;
            const int steps = 32;
            int len = Mathf.RoundToInt(Rate * stepSec * steps);
            var d = new float[len];
            int[][] chords =
            {
                new[] { 48, 60, 64, 67 },
                new[] { 43, 59, 62, 67 },
                new[] { 45, 60, 64, 69 },
                new[] { 41, 60, 65, 69 },
            };
            int[] melody = { 76, 79, 81, 79, 76, 74, 72, 74, 76, 74, 72, 71, 72, 74, 76, 79 };

            int stepLen = Mathf.RoundToInt(Rate * stepSec);
            for (int s = 0; s < steps; s++)
            {
                var chord = chords[s / 8];
                float bassF = Note(chord[0]);
                float arpF = Note(chord[1 + (s % 3)]);
                float melF = s % 2 == 0 ? Note(melody[(s / 2) % melody.Length]) : 0f;
                int start = s * stepLen;
                for (int i = 0; i < stepLen && start + i < len; i++)
                {
                    float t = (float)i / Rate;
                    float local = (float)i / stepLen;
                    float env = Mathf.Min(1f, local * 20f) * Mathf.Exp(-local * 2.4f);
                    float v = Mathf.Sin(t * 2f * Mathf.PI * bassF) * 0.22f * (1f - local * 0.35f)
                              + Mathf.Sin(t * 2f * Mathf.PI * arpF) * 0.14f * env;
                    if (melF > 0f) v += Mathf.Sin(t * 2f * Mathf.PI * melF) * 0.18f * env;
                    d[start + i] = v * 0.65f;
                }
            }
            return Register("MusicLoop", d);
        }

        void OnDestroy()
        {
            if (GameServices.TryGet<ISettingsService>(out var s)) s.Changed -= ApplySettings;
            GameEvents.Sound -= OnUiSound;
            GameEvents.Impact -= OnImpact;
            foreach (var c in _createdClips)
                if (c) Destroy(c);
            _createdClips.Clear();
        }
    }

    public sealed class AudioInstaller : IGameInstaller
    {
        [UnityEngine.Scripting.Preserve]
        public AudioInstaller() { }

        public int Order => 700;

        public void Install(GameContext context)
        {
            var go = new GameObject("AudioSystem");
            go.transform.SetParent(context.Root, false);
            go.AddComponent<AudioSystem>();
        }
    }
}
