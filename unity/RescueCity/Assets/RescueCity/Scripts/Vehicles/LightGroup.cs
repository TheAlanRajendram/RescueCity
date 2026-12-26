using System.Collections.Generic;
using UnityEngine;

namespace RescueCity.Vehicles
{
    /// <summary>Switches the emission of a set of lamp renderers through a MaterialPropertyBlock (keeps materials shared).</summary>
    public sealed class LightGroup
    {
        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        readonly List<Renderer> _renderers;
        readonly Color _tint;
        readonly float _baseLevel;
        readonly MaterialPropertyBlock _mpb = new MaterialPropertyBlock();
        float _level = -1f;

        /// <param name="baseLevel">Emission level the shared material already has; at that level no property block is used (keeps SRP batching).</param>
        public LightGroup(List<Renderer> renderers, Color tint, float baseLevel = 0f)
        {
            _renderers = renderers ?? new List<Renderer>();
            _tint = tint;
            _baseLevel = baseLevel;
        }

        public bool Empty => _renderers.Count == 0;
        public float BaseLevel => _baseLevel;
        public float Level => _level;
        public IReadOnlyList<Renderer> Renderers => _renderers;

        public void Set(float level)
        {
            if (Mathf.Approximately(level, _level)) return;
            _level = level;
            bool plain = Mathf.Approximately(level, _baseLevel);
            if (!plain) _mpb.SetColor(EmissionColor, _tint * level);
            foreach (var r in _renderers)
            {
                if (!r) continue;
                if (HideWhenOff) r.enabled = level > _baseLevel + 0.01f;
                if (plain) r.SetPropertyBlock(null);
                else r.SetPropertyBlock(_mpb);
            }
        }

        /// <summary>Generated lenses on catalog art are only shown while lit (the art paints its own lamps).</summary>
        public bool HideWhenOff { get; set; }
    }
}
