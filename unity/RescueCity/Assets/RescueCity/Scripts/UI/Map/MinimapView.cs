using System.Collections.Generic;
using RescueCity.Contracts;
using RescueCity.Core;
using RescueCity.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace RescueCity.UI
{
    /// <summary>Where the player is and which way the minimap should face. Uses IPlayer, else Camera.main.</summary>
    public static class MapContext
    {
        public static bool TryGetPlayer(out Vector3 position, out float headingDeg)
        {
            if (GameServices.TryGet<IPlayer>(out var p) && p != null && p.Transform)
            {
                position = p.Position;
                headingDeg = p.Heading * Mathf.Rad2Deg;
                return true;
            }
            var cam = Camera.main;
            if (cam)
            {
                position = cam.transform.position;
                headingDeg = cam.transform.eulerAngles.y;
                return true;
            }
            position = Vector3.zero;
            headingDeg = 0;
            return false;
        }

        /// <summary>Camera yaw in degrees, or null (north-up) without a main camera.</summary>
        public static float? CameraYaw()
        {
            var cam = Camera.main;
            return cam ? cam.transform.eulerAngles.y : (float?)null;
        }

        public static City City => GameServices.TryGet<IWorldQuery>(out var w) ? w?.City : null;

        /// <summary>Marker icons are drawn with the UI font: keep short ASCII-ish labels, replace emoji with "!".</summary>
        public static string SafeIconText(string icon)
        {
            if (string.IsNullOrEmpty(icon)) return "!";
            foreach (char ch in icon)
                if (char.IsSurrogate(ch) || ch == '\uFE0F')
                    return "!";
            return icon.Length > 2 ? icon.Substring(0, 2) : icon;
        }
    }

    /// <summary>GPS route to IMarkerService.GpsTarget, recomputed about twice a second (unscaled time).</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class GpsRoute
    {
        public const float Interval = 0.5f;
        public readonly List<Vector2> Points = new List<Vector2>();
        public int Version { get; private set; }
        float _next;
        Vector2 _lastTarget = new Vector2(float.NaN, float.NaN);

        public void Tick(bool force = false)
        {
            if (!force && Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + Interval;
            var city = MapContext.City;
            IMarker target = null;
            if (GameServices.TryGet<IMarkerService>(out var ms) && ms != null) target = ms.GpsTarget;
            if (city == null || target == null || !MapContext.TryGetPlayer(out var pos, out _))
            {
                if (Points.Count > 0)
                {
                    Points.Clear();
                    Version++;
                }
                return;
            }
            var t = target.Position;
            var list = RoadGraph.RouteBetween(city.nodes, new Vec2(pos.x, pos.z), new Vec2(t.x, t.z));
            Points.Clear();
            foreach (var v in list) Points.Add(new Vector2(v.x, v.z));
            _lastTarget = new Vector2(t.x, t.z);
            Version++;
        }

        public static readonly Color Color = RoleInfo.Hex("#b14dff");
    }

    /// <summary>A round map icon (station letter, marker glyph or waypoint star).</summary>
    public sealed class MapIcon : VisualElement
    {
        readonly Label _label;
        readonly Icon _icon;

        public MapIcon()
        {
            AddToClassList("map-icon");
            pickingMode = PickingMode.Ignore;
            _icon = new Icon(IconKind.None);
            _icon.AddToClassList("map-icon__glyph");
            Add(_icon);
            _label = new Label();
            _label.AddToClassList("map-icon__label");
            _label.pickingMode = PickingMode.Ignore;
            Add(_label);
        }

        Color _color = new Color(-1, 0, 0);
        string _text;
        IconKind _kind = (IconKind)(-1);

        public void Set(Color color, string text, IconKind icon = IconKind.None)
        {
            if (color == _color && text == _text && icon == _kind) return;
            _color = color;
            _text = text;
            _kind = icon;
            style.backgroundColor = color;
            _label.text = icon == IconKind.None ? text : "";
            _icon.Kind = icon;
            UiKit.Show(_icon, icon != IconKind.None);
        }

        public void PlaceCenter(Vector2 p)
        {
            style.left = p.x;
            style.top = p.y;
        }
    }

    /// <summary>The player arrow (white with a blue outline), drawn with Painter2D.</summary>
    public sealed class PlayerArrow : VisualElement
    {
        public PlayerArrow()
        {
            AddToClassList("player-arrow");
            pickingMode = PickingMode.Ignore;
            generateVisualContent += mgc =>
            {
                var r = contentRect;
                if (r.width < 1) return;
                var p = mgc.painter2D;
                float s = r.width / 2f;
                var c = r.center;
                p.BeginPath();
                p.MoveTo(c + new Vector2(0, -s));
                p.LineTo(c + new Vector2(s * 0.78f, s));
                p.LineTo(c + new Vector2(0, s * 0.5f));
                p.LineTo(c + new Vector2(-s * 0.78f, s));
                p.ClosePath();
                p.fillColor = Color.white;
                p.strokeColor = RoleInfo.Hex("#1b4dff");
                p.lineWidth = Mathf.Max(2f, s * 0.22f);
                p.lineJoin = LineJoin.Round;
                p.Stroke();
                p.Fill();
            };
        }
    }

    /// <summary>Draws GPS route + area circles in map-pixel space (child of the transformed map layer).</summary>
    public sealed class MapOverlay : VisualElement
    {
        public MapProjection Projection;
        public GpsRoute Route;
        public float Scale = 1f;
        public readonly List<(Vector2 world, float radius, Color color)> Areas = new List<(Vector2, float, Color)>();

        public MapOverlay(MapProjection projection, GpsRoute route)
        {
            Projection = projection;
            Route = route;
            pickingMode = PickingMode.Ignore;
            AddToClassList("map-overlay");
            generateVisualContent += Draw;
        }

        void Draw(MeshGenerationContext mgc)
        {
            var p = mgc.painter2D;
            float k = Projection.PixelsPerMeter;
            foreach (var (w, rad, col) in Areas)
            {
                var m = Projection.WorldToMap(w.x, w.y);
                p.BeginPath();
                p.Arc(m * Scale, rad * k * Scale, Angle.Degrees(0), Angle.Degrees(360), ArcDirection.Clockwise);
                p.ClosePath();
                p.fillColor = new Color(col.r, col.g, col.b, 0.28f);
                p.Fill();
                p.strokeColor = new Color(col.r, col.g, col.b, 0.9f);
                p.lineWidth = 2.5f;
                p.SetDashPattern(8, 5);
                p.Stroke();
                p.SetDashPattern(0, 0);
            }
            if (Route != null && Route.Points.Count > 1)
            {
                void Path()
                {
                    p.BeginPath();
                    for (int i = 0; i < Route.Points.Count; i++)
                    {
                        var m = Projection.WorldToMap(Route.Points[i].x, Route.Points[i].y) * Scale;
                        if (i == 0) p.MoveTo(m);
                        else p.LineTo(m);
                    }
                }
                p.lineJoin = LineJoin.Round;
                p.lineCap = LineCap.Round;
                Path();
                p.strokeColor = new Color(1, 1, 1, 0.95f);
                p.lineWidth = 9f * k * Mathf.Max(Scale, 0.6f);
                p.Stroke();
                Path();
                p.strokeColor = GpsRoute.Color;
                p.lineWidth = 5.5f * k * Mathf.Max(Scale, 0.6f);
                p.Stroke();
            }
        }
    }

    /// <summary>Circular minimap in the bottom-left HUD corner. Rotates with the camera yaw when a main camera exists.</summary>
    public sealed class MinimapView
    {
        public const float Size = 270f;
        public float SpeedKmh;
        public VisualElement Root { get; }
        public Texture2D CityTexture { get; private set; }
        public MapProjection Projection { get; private set; } = new MapProjection(CityMapRenderer.DefaultPixelsPerMeter);
        public GpsRoute Route { get; set; } = new GpsRoute();
        public float Zoom { get; private set; } = 1.3f;

        readonly VisualElement _clip, _layer, _icons;
        MapOverlay _overlay;
        readonly PlayerArrow _arrow;
        readonly Label _north;
        readonly List<MapIcon> _iconPool = new List<MapIcon>();
        readonly List<(Vector2 world, Color col, string text, IconKind kind, bool small)> _iconBuffer = new List<(Vector2, Color, string, IconKind, bool)>();
        City _city;
        int _routeVersion = -1;
        float _yaw;

        public MinimapView(VisualElement parent)
        {
            Root = UiKit.Div(parent, "minimap");
            Root.name = "minimap";
            _clip = UiKit.Div(Root, "minimap__clip");
            _layer = UiKit.Div(_clip, "minimap__layer");
            _overlay = new MapOverlay(Projection, Route);
            _layer.Add(_overlay);
            UiKit.Div(Root, "minimap__ring");
            _icons = UiKit.Div(Root, "minimap__icons");
            _arrow = new PlayerArrow();
            _arrow.AddToClassList("minimap__arrow");
            Root.Add(_arrow);
            _north = UiKit.Text(Root, "N", "minimap__north");
            UiKit.IgnorePicking(Root);
        }

        public void EnsureTexture()
        {
            var city = MapContext.City;
            if (city == null || ReferenceEquals(city, _city)) return;
            _city = city;
            CityTexture = CityMapRenderer.GetOrRender(city);
            _layer.style.backgroundImage = new StyleBackground(CityTexture);
            _layer.style.width = Projection.Width;
            _layer.style.height = Projection.Height;
            _overlay.style.width = Projection.Width;
            _overlay.style.height = Projection.Height;
        }

        public void Tick(float dt)
        {
            if (Root.panel == null || Root.resolvedStyle.display == DisplayStyle.None) return;
            EnsureTexture();
            if (_city == null) return;
            Route.Tick();

            MapContext.TryGetPlayer(out var pos, out float heading);
            var yawOpt = MapContext.CameraYaw();
            _yaw = yawOpt ?? 0f;

            // Zoom out a little at speed so drivers see further ahead.
            float targetZoom = Mathf.Lerp(1.35f, 0.75f, Mathf.InverseLerp(10f, 90f, SpeedKmh));
            Zoom = Mathf.Lerp(Zoom, targetZoom, 1f - Mathf.Exp(-3f * dt));
            float half = Size / 2f;
            var pm = Projection.WorldToMap(pos.x, pos.z);
            _layer.style.left = half - pm.x;
            _layer.style.top = half - pm.y;
            _layer.style.transformOrigin = new TransformOrigin(pm.x, pm.y, 0);
            _layer.style.scale = new Scale(new Vector3(Zoom, Zoom, 1));
            _layer.style.rotate = new Rotate(Angle.Degrees(-_yaw));
            _arrow.style.rotate = new Rotate(Angle.Degrees(heading - _yaw));

            // Areas + route are drawn in map space on the overlay.
            bool dirty = Route.Version != _routeVersion;
            _routeVersion = Route.Version;
            var areas = _overlay.Areas;
            int areaCount = 0;
            var icons = _iconBuffer;
            icons.Clear();
            foreach (var st in _city.stations)
                icons.Add((new Vector2(st.entrance.x, st.entrance.z), RoleInfo.ColorOf(st.role), RoleInfo.StationLetter(st.role), IconKind.None, true));
            if (GameServices.TryGet<IMarkerService>(out var ms) && ms != null)
            {
                foreach (var mk in ms.All)
                {
                    var mp = mk.Position;
                    if (mk.Spec.style == MarkerStyle.Area)
                    {
                        var entry = (new Vector2(mp.x, mp.z), mk.Spec.radius, mk.Spec.color);
                        if (areaCount >= areas.Count || areas[areaCount] != entry) dirty = true;
                        if (areaCount < areas.Count) areas[areaCount] = entry;
                        else areas.Add(entry);
                        areaCount++;
                    }
                    else icons.Add((new Vector2(mp.x, mp.z), mk.Spec.color, MapContext.SafeIconText(mk.Spec.icon), mk.Spec.icon == "★" ? IconKind.Star : IconKind.None, false));
                }
            }
            if (areas.Count != areaCount)
            {
                areas.RemoveRange(areaCount, areas.Count - areaCount);
                dirty = true;
            }
            if (dirty) _overlay.MarkDirtyRepaint();

            // Icons: unrotated, clamped to the rim.
            float uiPerMeter = Projection.PixelsPerMeter * Zoom;
            var player2 = new Vector2(pos.x, pos.z);
            for (int i = 0; i < icons.Count; i++)
            {
                if (i >= _iconPool.Count)
                {
                    var mi = new MapIcon();
                    _icons.Add(mi);
                    _iconPool.Add(mi);
                }
                var ic = icons[i];
                var icon = _iconPool[i];
                UiKit.Show(icon, true);
                icon.Set(ic.col, ic.text, ic.kind);
                UiKit.SetClass(icon, "map-icon--small", ic.small);
                var off = MapProjection.MinimapOffset(player2, ic.world, uiPerMeter, _yaw);
                bool clamped = MapProjection.ClampToCircle(ref off, half - 16f);
                UiKit.SetClass(icon, "map-icon--edge", clamped);
                icon.PlaceCenter(new Vector2(half, half) + off);
            }
            for (int i = icons.Count; i < _iconPool.Count; i++) UiKit.Show(_iconPool[i], false);

            // North letter on the rim.
            var n = MapProjection.MinimapOffset(Vector2.zero, new Vector2(0, 1000), 1f, _yaw).normalized * (half - 4f);
            _north.style.left = half + n.x;
            _north.style.top = half + n.y;
        }

        public int VisibleIconCount
        {
            get
            {
                int c = 0;
                foreach (var i in _iconPool)
                    if (i.style.display != DisplayStyle.None)
                        c++;
                return c;
            }
        }
    }
}
