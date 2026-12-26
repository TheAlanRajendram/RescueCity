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
        readonly MaterialPropertyBlock _mpb = new MaterialPropertyBlock();
        float _level = -1f;

        public LightGroup(List<Renderer> renderers, Color tint)
        {
            _renderers = renderers ?? new List<Renderer>();
            _tint = tint;
        }

        public bool Empty => _renderers.Count == 0;
        public float Level => _level;
        public IReadOnlyList<Renderer> Renderers => _renderers;

        public void Set(float level)
        {
            if (Mathf.Approximately(level, _level)) return;
            _level = level;
            _mpb.SetColor(EmissionColor, _tint * level);
            foreach (var r in _renderers)
                if (r) r.SetPropertyBlock(_mpb);
        }
    }
}
