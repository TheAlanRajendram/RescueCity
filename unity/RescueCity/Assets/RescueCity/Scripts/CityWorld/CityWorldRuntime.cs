using System.Collections.Generic;
using RescueCity.Contracts;
using UnityEngine;

namespace RescueCity.CityWorld
{
    /// <summary>
    /// Ticks the signal cycle, feeds signal states and the night factor to <see cref="CityVisuals"/>, and moves a small pool
    /// of real point lights to the street lamps nearest the camera at night.
    /// </summary>
    public sealed class CityWorldRuntime : MonoBehaviour
    {
        public CityVisuals visuals;
        public CityWorldQuery query;

        [Tooltip("Follow IGameState.TimeOfDay. Cleared when SetNight is called explicitly (e.g. by the Lighting stream).")]
        public bool nightFromClock = true;
        [Tooltip("Real point lights placed at the nearest street lamps at night.")]
        public int streetLightPool = 10;
        public float streetLightRange = 22f;
        public float streetLightIntensity = 45f;

        readonly List<Light> _pool = new List<Light>();
        float _night = -1f, _scanTimer;
        readonly List<(float d, int i)> _nearest = new List<(float, int)>();

        /// <summary>0 = day .. 1 = night. Disables the automatic clock-driven value.</summary>
        public void SetNight(float f)
        {
            nightFromClock = false;
            ApplyNight(f);
        }

        void ApplyNight(float f)
        {
            if (Mathf.Abs(f - _night) < 0.002f) return;
            _night = f;
            if (visuals) visuals.SetNight(f);
        }

        void Update()
        {
            if (query == null) return;
            query.Signals.Update(Time.deltaTime);
            if (visuals) visuals.SetSignals(query.Signal(SignalAxis.NorthSouth), query.Signal(SignalAxis.EastWest));
            if (nightFromClock && GameServices.TryGet<IGameState>(out var state)) ApplyNight(CityLayout.NightFromHour(state.TimeOfDay));
            UpdateStreetLights();
        }

        void UpdateStreetLights()
        {
            bool on = _night > 0.25f && visuals && visuals.lampPositions.Length > 0 && streetLightPool > 0;
            if (!on)
            {
                foreach (var l in _pool) if (l.enabled) l.enabled = false;
                return;
            }
            while (_pool.Count < streetLightPool)
            {
                var go = new GameObject($"StreetLight{_pool.Count}");
                go.transform.SetParent(transform, false);
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(1f, 0.84f, 0.6f);
                l.shadows = LightShadows.None;
                l.range = streetLightRange;
                l.enabled = false;
                _pool.Add(l);
            }
            float intensity = streetLightIntensity * Mathf.InverseLerp(0.25f, 0.8f, _night);
            _scanTimer -= Time.deltaTime;
            var cam = Camera.main;
            if (_scanTimer <= 0 && cam)
            {
                _scanTimer = 0.3f;
                var p = cam.transform.position;
                _nearest.Clear();
                var lamps = visuals.lampPositions;
                for (int i = 0; i < lamps.Length; i++) _nearest.Add(((lamps[i] - p).sqrMagnitude, i));
                _nearest.Sort((a, b) => a.d.CompareTo(b.d));
                for (int k = 0; k < _pool.Count; k++)
                {
                    bool use = k < _nearest.Count;
                    _pool[k].enabled = use;
                    if (use) _pool[k].transform.position = lamps[_nearest[k].i] + Vector3.down * 0.3f;
                }
            }
            foreach (var l in _pool) l.intensity = intensity;
        }
    }
}
