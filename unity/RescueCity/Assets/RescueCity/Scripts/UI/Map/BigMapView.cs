using System.Collections.Generic;
using RescueCity.Contracts;
using RescueCity.Core;
using RescueCity.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace RescueCity.UI
{
    /// <summary>
    /// Full-screen city map (Map action). Left click / Submit sets a GPS waypoint (MarkerSpec with gps = true),
    /// right click / Y / Delete clears it. Gamepad and keyboard move a cursor.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class BigMapView
    {
        public static readonly Color WaypointColor = RoleInfo.Hex("#b14dff");

        public VisualElement Root { get; }
        public bool IsOpen => Root.style.display != DisplayStyle.None;
        public IMarker Waypoint { get; private set; }

        readonly UiInput _input;
        readonly GpsRoute _route;
        readonly VisualElement _frame, _map, _icons, _cursor;
        readonly MapOverlay _overlay;
        readonly PlayerArrow _arrow;
        readonly Label _location;
        readonly Glyph _setGlyph, _clearGlyph, _closeGlyph;
        readonly List<MapIcon> _iconPool = new List<MapIcon>();
        readonly List<(Vector2 world, Color col, string text, IconKind kind, bool small)> _iconBuffer = new List<(Vector2, Color, string, IconKind, bool)>();
        readonly List<Label> _stationLabels = new List<Label>();
        readonly MapProjection _proj = new MapProjection(CityMapRenderer.DefaultPixelsPerMeter);
        City _city;
        Vector2 _cursorUv = new Vector2(0.5f, 0.5f);
        bool _cursorVisible;
        int _routeVersion = -1;

        public BigMapView(VisualElement parent, UiInput input, GpsRoute route)
        {
            _input = input;
            _route = route;
            Root = UiKit.Div(parent, "bigmap");
            Root.name = "bigmap";
            var header = UiKit.Div(Root, "bigmap__header");
            UiKit.Icon(header, IconKind.Map, "bigmap__header-icon");
            UiKit.Text(header, "City Map", "bigmap__title");
            _location = UiKit.Text(header, "", "bigmap__location");

            _frame = UiKit.Div(Root, "bigmap__frame");
            _map = UiKit.Div(_frame, "bigmap__map");
            _map.name = "bigmap-map";
            _overlay = new MapOverlay(_proj, route);
            _overlay.AddToClassList("bigmap__overlay");
            _map.Add(_overlay);
            _icons = UiKit.Div(_map, "bigmap__icons");
            _arrow = new PlayerArrow();
            _arrow.AddToClassList("bigmap__arrow");
            _map.Add(_arrow);
            _cursor = UiKit.Div(_map, "bigmap__cursor");
            UiKit.Div(_cursor, "bigmap__cursor-h");
            UiKit.Div(_cursor, "bigmap__cursor-v");
            UiKit.IgnorePicking(_overlay);
            _icons.pickingMode = PickingMode.Ignore;
            _cursor.pickingMode = PickingMode.Ignore;
            foreach (var c in _cursor.Children()) c.pickingMode = PickingMode.Ignore;

            var footer = UiKit.Div(Root, "bigmap__footer");
            var legend = UiKit.Div(footer, "panel", "legend");
            LegendItem(legend, RoleInfo.Police, "P", "Police Station");
            LegendItem(legend, RoleInfo.Fire, "F", "Fire Station");
            LegendItem(legend, RoleInfo.Medic, "H", "Hospital");
            LegendItem(legend, RoleInfo.Hex("#ffc531"), "!", "Mission");
            LegendItem(legend, WaypointColor, "", "Waypoint", IconKind.Star);
            var hints = UiKit.Div(footer, "panel", "legend", "legend--hints");
            _setGlyph = Hint(hints, "Set waypoint");
            _clearGlyph = Hint(hints, "Clear");
            _closeGlyph = Hint(hints, "Close");

            _map.RegisterCallback<PointerDownEvent>(OnPointerDown);
            _map.RegisterCallback<PointerMoveEvent>(e =>
            {
                _cursorVisible = false;
                UpdateLocation(LocalToUv(e.localPosition));
            });
            _map.RegisterCallback<GeometryChangedEvent>(_ => Layout());
            UiKit.Show(Root, false);
            if (_input != null) _input.DeviceChanged += _ => RefreshHints();
        }

        static void LegendItem(VisualElement parent, Color color, string letter, string text, IconKind kind = IconKind.None)
        {
            var row = UiKit.Div(parent, "legend__item");
            var icon = new MapIcon();
            icon.AddToClassList("map-icon--inline");
            icon.Set(color, letter, kind);
            row.Add(icon);
            UiKit.Text(row, text, "legend__label");
        }

        static Glyph Hint(VisualElement parent, string text)
        {
            var row = UiKit.Div(parent, "hint");
            var g = new Glyph();
            row.Add(g);
            UiKit.Text(row, text, "hint__label");
            return g;
        }

        void RefreshHints()
        {
            bool pad = _input?.UsingGamepad ?? false;
            SetGlyph(_setGlyph, pad ? "A" : "LMB", pad);
            SetGlyph(_clearGlyph, pad ? "Y" : "RMB", pad);
            SetGlyph(_closeGlyph, pad ? "B" : _input?.Glyph("Map", false) ?? "M", pad);
        }

        static void SetGlyph(Glyph g, string text, bool pad)
        {
            g.text = text;
            foreach (var c in new[] { "glyph--key", "glyph--pad", "glyph--pad-a", "glyph--pad-b", "glyph--pad-x", "glyph--pad-y" }) g.RemoveFromClassList(c);
            g.AddToClassList(UiInput.GlyphClass(text, pad));
        }

        public void Open()
        {
            EnsureCity();
            UiKit.Show(Root, true);
            _cursorVisible = _input?.UsingGamepad ?? false;
            if (MapContext.TryGetPlayer(out var pos, out _)) _cursorUv = _proj.WorldToUv(pos.x, pos.z);
            _route.Tick(true);
            RefreshHints();
            Layout();
            Root.schedule.Execute(Layout).StartingIn(0);
        }

        public void Close() => UiKit.Show(Root, false);

        void EnsureCity()
        {
            var city = MapContext.City;
            if (city == null || ReferenceEquals(city, _city)) return;
            _city = city;
            _map.style.backgroundImage = new StyleBackground(CityMapRenderer.GetOrRender(city));
            foreach (var l in _stationLabels) l.RemoveFromHierarchy();
            _stationLabels.Clear();
            foreach (var st in city.stations)
            {
                var l = UiKit.Text(_map, st.name, "bigmap__station-name");
                l.pickingMode = PickingMode.Ignore;
                l.userData = new Vector2(st.entrance.x, st.entrance.z);
                _stationLabels.Add(l);
            }
        }

        /// <summary>Keeps the map square-ish and as large as the frame allows, preserving the texture aspect.</summary>
        void Layout()
        {
            var fr = _frame.contentRect;
            if (fr.width < 2 || fr.height < 2) return;
            float aspect = _proj.Width / (float)_proj.Height;
            float w = fr.width, h = w / aspect;
            if (h > fr.height)
            {
                h = fr.height;
                w = h * aspect;
            }
            _map.style.width = w;
            _map.style.height = h;
            _overlay.style.width = w;
            _overlay.style.height = h;
            _overlay.Scale = w / _proj.Width;
            _overlay.MarkDirtyRepaint();
        }

        Vector2 MapSize => new Vector2(_map.resolvedStyle.width, _map.resolvedStyle.height);

        Vector2 LocalToUv(Vector2 local)
        {
            var s = MapSize;
            if (s.x < 1 || s.y < 1) return new Vector2(0.5f, 0.5f);
            return new Vector2(Mathf.Clamp01(local.x / s.x), Mathf.Clamp01(local.y / s.y));
        }

        void OnPointerDown(PointerDownEvent e)
        {
            var uv = LocalToUv(e.localPosition);
            if (e.button == 0) SetWaypoint(_proj.UvToWorld(uv));
            else if (e.button == 1) ClearWaypoint();
            e.StopPropagation();
        }

        public void SetWaypoint(Vector2 worldXZ)
        {
            if (!GameServices.TryGet<IMarkerService>(out var ms) || ms == null) return;
            ClearWaypoint();
            var snapped = RoadGraph.SnapToRoad(worldXZ.x, worldXZ.y);
            float y = GameServices.TryGet<IWorldQuery>(out var w) ? w.GroundHeight(snapped.x, snapped.z) : 0f;
            Waypoint = ms.Add(new MarkerSpec
            {
                position = new Vector3(snapped.x, y, snapped.z),
                color = WaypointColor,
                icon = "★",
                radius = 4f,
                style = MarkerStyle.Objective,
                gps = true,
            });
            _route.Tick(true);
            GameEvents.RaiseSound(UiSound.Click);
        }

        public void ClearWaypoint()
        {
            if (Waypoint == null) return;
            if (GameServices.TryGet<IMarkerService>(out var ms) && ms != null) ms.Remove(Waypoint);
            Waypoint = null;
            _route.Tick(true);
        }

        /// <summary>Removes the waypoint automatically once the player reaches it.</summary>
        public void TickWaypointArrival()
        {
            if (Waypoint == null || !MapContext.TryGetPlayer(out var pos, out _)) return;
            var wp = Waypoint.Position;
            if (Vector2.Distance(new Vector2(pos.x, pos.z), new Vector2(wp.x, wp.z)) < 14f)
            {
                ClearWaypoint();
                if (GameServices.TryGet<IHud>(out var hud)) hud.Toast("You reached your waypoint!", ToastKind.Good);
            }
        }

        public void Tick(float dt)
        {
            if (!IsOpen) return;
            EnsureCity();
            _route.Tick();

            // Gamepad / keyboard cursor.
            var nav = _input?.UiAction("Navigate");
            Vector2 move = nav != null && nav.enabled ? nav.ReadValue<Vector2>() : Vector2.zero;
            if (move.sqrMagnitude > 0.04f)
            {
                _cursorVisible = true;
                _cursorUv += new Vector2(move.x, -move.y) * (0.35f * dt);
                _cursorUv = new Vector2(Mathf.Clamp01(_cursorUv.x), Mathf.Clamp01(_cursorUv.y));
                UpdateLocation(_cursorUv);
            }
            if (_cursorVisible && (_input?.WasPressed(UiInput.Submit) ?? false)) SetWaypoint(_proj.UvToWorld(_cursorUv));
            var pad = Gamepad.current;
            var kb = Keyboard.current;
            if ((pad != null && pad.buttonNorth.wasPressedThisFrame) || (kb != null && (kb.deleteKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame))) ClearWaypoint();

            var size = MapSize;
            if (size.x < 2) return;
            _cursor.style.display = _cursorVisible ? DisplayStyle.Flex : DisplayStyle.None;
            _cursor.style.left = _cursorUv.x * size.x;
            _cursor.style.top = _cursorUv.y * size.y;

            // Areas for the overlay.
            bool dirty = _route.Version != _routeVersion;
            _routeVersion = _route.Version;
            int areaCount = 0;
            var icons = _iconBuffer;
            icons.Clear();
            if (_city != null)
                foreach (var st in _city.stations)
                    icons.Add((new Vector2(st.entrance.x, st.entrance.z), RoleInfo.ColorOf(st.role), RoleInfo.StationLetter(st.role), IconKind.None, false));
            if (GameServices.TryGet<IMarkerService>(out var ms) && ms != null)
            {
                foreach (var mk in ms.All)
                {
                    var p = mk.Position;
                    if (mk.Spec.style == MarkerStyle.Area)
                    {
                        var entry = (new Vector2(p.x, p.z), mk.Spec.radius, mk.Spec.color);
                        if (areaCount >= _overlay.Areas.Count || _overlay.Areas[areaCount] != entry) dirty = true;
                        if (areaCount < _overlay.Areas.Count) _overlay.Areas[areaCount] = entry;
                        else _overlay.Areas.Add(entry);
                        areaCount++;
                    }
                    else icons.Add((new Vector2(p.x, p.z), mk.Spec.color, MapContext.SafeIconText(mk.Spec.icon), mk.Spec.icon == "★" ? IconKind.Star : IconKind.None, false));
                }
            }
            if (_overlay.Areas.Count != areaCount)
            {
                _overlay.Areas.RemoveRange(areaCount, _overlay.Areas.Count - areaCount);
                dirty = true;
            }
            if (dirty) _overlay.MarkDirtyRepaint();

            for (int i = 0; i < icons.Count; i++)
            {
                if (i >= _iconPool.Count)
                {
                    var mi = new MapIcon();
                    mi.AddToClassList("map-icon--big");
                    _icons.Add(mi);
                    _iconPool.Add(mi);
                }
                var ic = icons[i];
                var icon = _iconPool[i];
                UiKit.Show(icon, true);
                icon.Set(ic.col, ic.text, ic.kind);
                var uv = _proj.WorldToUv(ic.world.x, ic.world.y);
                icon.PlaceCenter(new Vector2(uv.x * size.x, uv.y * size.y));
            }
            for (int i = icons.Count; i < _iconPool.Count; i++) UiKit.Show(_iconPool[i], false);

            foreach (var l in _stationLabels)
            {
                var w = (Vector2)l.userData;
                var uv = _proj.WorldToUv(w.x, w.y);
                l.style.left = uv.x * size.x;
                l.style.top = uv.y * size.y + 18f;
            }

            if (MapContext.TryGetPlayer(out var pos, out float heading))
            {
                var uv = _proj.WorldToUv(pos.x, pos.z);
                _arrow.style.left = uv.x * size.x;
                _arrow.style.top = uv.y * size.y;
                _arrow.style.rotate = new Rotate(Angle.Degrees(heading));
            }
        }

        void UpdateLocation(Vector2 uv)
        {
            if (_city == null) return;
            var w = _proj.UvToWorld(uv);
            bool inCity = w.x > CityGen.CITY_MIN && w.x < CityGen.CITY_MAX && w.y > CityGen.CITY_MIN && w.y < CityGen.CITY_MAX;
            _location.text = inCity ? CityGen.DescribeLocation(_city, w.x, w.y) : w.y < CityGen.CITY_MIN ? "Harbor" : "Outskirts";
        }

        public Vector2 CursorUv
        {
            get => _cursorUv;
            set => _cursorUv = value;
        }
    }
}
