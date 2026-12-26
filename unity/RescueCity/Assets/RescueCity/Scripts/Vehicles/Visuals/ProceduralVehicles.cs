using System;
using System.Collections.Generic;
using RescueCity.Contracts;
using UnityEngine;

namespace RescueCity.Vehicles.Visuals
{
    /// <summary>
    /// Builds good-looking placeholder vehicles from code (ported from the browser prototype's vehicleMeshes.ts, plus a city bus).
    /// Meshes are cached per model; each spawn only creates a small GameObject hierarchy that follows the VehicleRig naming convention.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class ProceduralVehicles
    {
        public sealed class WheelSlot
        {
            public string name;
            public float x, z;
            public bool front;
        }

        sealed class Template
        {
            public Mesh body;
            public int[] bodyChannels;
            public readonly Mesh[] lights = new Mesh[5];
            public Mesh ladderBase;
            public int[] ladderBaseChannels;
            public readonly List<Mesh> ladderFlies = new List<Mesh>();
            public readonly List<int[]> ladderFlyChannels = new List<int[]>();
            public readonly List<WheelSlot> wheels = new List<WheelSlot>();
            public float wheelRadius;
            public Vector3? lightbar;
            public Vector3? hoseMount;
            public string livery;
            public bool fixedPaint;
        }

        public static readonly string[] LightGroupNames = { "Headlights", "BrakeLights", "ReverseLights", "Siren_Red", "Siren_Blue" };

        public static readonly Color[] CivilianColors =
        {
            VehiclePalette.Hex("#d8dde3"), VehiclePalette.Hex("#24272c"), VehiclePalette.Hex("#b0161e"), VehiclePalette.Hex("#1d4fa3"),
            VehiclePalette.Hex("#f2c230"), VehiclePalette.Hex("#2c8c4a"), VehiclePalette.Hex("#7a8693"), VehiclePalette.Hex("#e86f1c"),
            VehiclePalette.Hex("#6b3fa0"), VehiclePalette.Hex("#9fd0e8"),
        };

        public static readonly Vector3 LadderPivotLocal = new Vector3(0f, 2.78f, -VehicleSpecs.FireTruck.length / 2f + 1.0f);
        public const float LadderBaseLength = 6.8f, LadderFlyLength = 6.5f, LadderFlyTravel = 5.2f, LadderFlyStart = 0.2f;
        public const int LadderFlyCount = 3;

        static readonly Dictionary<VehicleModel, Template> Cache = new Dictionary<VehicleModel, Template>();
        static Mesh _wheel;
        static int[] _wheelChannels;

        public static bool HasFixedPaint(VehicleModel model) => VehicleSpecs.IsService(model);

        public static Color DefaultPaint(VehicleModel model) => model == VehicleModel.Bus ? VehiclePalette.Hex("#f3f4f0") : CivilianColors[0];

        /// <summary>Creates the visual hierarchy (Body, Wheel_*, light groups, ladder) under a new "Model" object.</summary>
        public static GameObject Build(VehicleModel model, Color paint, Transform parent)
        {
            var t = Get(model);
            var root = new GameObject("Model");
            root.transform.SetParent(parent, false);
            var paintColor = t.fixedPaint ? Color.white : paint;

            var body = new GameObject("Body");
            body.transform.SetParent(root.transform, false);
            AddRenderer(body, t.body, t.bodyChannels, paintColor, t.livery, true);

            for (int i = 0; i < t.lights.Length; i++)
            {
                if (!t.lights[i]) continue;
                var go = new GameObject(LightGroupNames[i]);
                go.transform.SetParent(body.transform, false);
                AddRenderer(go, t.lights[i], new[] { MeshKit.Lamp }, paintColor, null, false);
            }
            if (t.lightbar.HasValue)
            {
                var lb = new GameObject("Lightbar").transform;
                lb.SetParent(body.transform, false);
                lb.localPosition = t.lightbar.Value;
            }
            if (t.hoseMount.HasValue)
            {
                var hm = new GameObject("HoseMount").transform;
                hm.SetParent(body.transform, false);
                hm.localPosition = t.hoseMount.Value;
                hm.localRotation = Quaternion.Euler(0, 90, 0);
            }
            if (t.ladderBase)
            {
                var pivot = new GameObject("LadderPivot");
                pivot.transform.SetParent(body.transform, false);
                pivot.transform.localPosition = LadderPivotLocal;
                AddRenderer(pivot, t.ladderBase, t.ladderBaseChannels, paintColor, null, true);
                var parentT = pivot.transform;
                for (int i = 0; i < t.ladderFlies.Count; i++)
                {
                    var fly = new GameObject("LadderFly" + (i + 1));
                    fly.transform.SetParent(parentT, false);
                    fly.transform.localPosition = new Vector3(0, 0.035f, LadderFlyStart);
                    AddRenderer(fly, t.ladderFlies[i], t.ladderFlyChannels[i], paintColor, null, true);
                    parentT = fly.transform;
                }
                var tip = new GameObject("LadderTip").transform;
                tip.SetParent(parentT, false);
                tip.localPosition = new Vector3(0, 0.2f, LadderFlyLength);
            }

            var wheel = WheelMesh();
            foreach (var w in t.wheels)
            {
                var go = new GameObject(w.name);
                go.transform.SetParent(root.transform, false);
                go.transform.localPosition = new Vector3(w.x, t.wheelRadius, w.z);
                go.transform.localScale = Vector3.one * (t.wheelRadius * 2f);
                AddRenderer(go, wheel, _wheelChannels, paintColor, null, true);
            }

            var rig = root.AddComponent<VehicleRig>();
            rig.wheelRadius = t.wheelRadius;
            rig.paletteLamps = true;
            rig.ladderFlyTravel = LadderFlyTravel;
            rig.ladderBaseLength = LadderBaseLength;
            VehicleRig.AutoMap(root);
            return root;
        }

        static void AddRenderer(GameObject go, Mesh mesh, int[] channels, Color paint, string livery, bool shadows)
        {
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            int count = mesh.subMeshCount;
            var mats = new Material[count];
            for (int i = 0; i < count; i++)
            {
                int ch = channels[Mathf.Min(i, channels.Length - 1)];
                mats[i] = VehicleMaterials.ForChannel(ch, paint, livery);
            }
            r.sharedMaterials = mats;
            r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes;
        }

        static Template Get(VehicleModel model)
        {
            if (Cache.TryGetValue(model, out var t) && t.body) return t;
            t = new Builder(model).Build();
            Cache[model] = t;
            VehiclePalette.Apply();
            return t;
        }

        /// <summary>Unit-diameter wheel along the X axis (tyre + rim + spokes + hub), shared by every vehicle.</summary>
        static Mesh WheelMesh()
        {
            if (_wheel) return _wheel;
            var w = new MeshKit();
            const float hw = 0.17f;
            w.C(MeshKit.Detail, C.Rubber);
            w.Lathe(new List<Vector2>
            {
                new Vector2(0.36f, -hw), new Vector2(0.44f, -hw - 0.005f), new Vector2(0.49f, -hw + 0.035f), new Vector2(0.5f, -hw + 0.07f),
                new Vector2(0.5f, hw - 0.07f), new Vector2(0.49f, hw - 0.035f), new Vector2(0.44f, hw + 0.005f), new Vector2(0.36f, hw),
            }, 24, 50f, 0f, 0f);
            w.C(MeshKit.Detail, C.Steel);
            w.Lathe(new List<Vector2> { new Vector2(0.355f, hw - 0.005f), new Vector2(0.355f, -hw + 0.005f) }, 20);
            for (int s = -1; s <= 1; s += 2)
            {
                w.C(MeshKit.Detail, VehiclePalette.Grey(0.16f)).Cyl(0.35f, 0.02f, 'x', s * (hw - 0.03f), 0, 0, 20);
                w.C(MeshKit.Chrome, C.Chrome).Torus(0.345f, 0.022f, s * (hw - 0.01f), 0, 0, 20, 5);
                w.C(MeshKit.Chrome, VehiclePalette.Grey(0.78f));
                for (int k = 0; k < 5; k++)
                {
                    float a = k * 72f;
                    int side = s;
                    w.At(new Vector3(side * (hw - 0.012f), 0, 0), new Vector3(a, 0, 0), () => w.Box(0.03f, 0.075f, 0.3f, 0, 0, 0.18f, 0.01f));
                }
                w.C(MeshKit.Chrome, C.Chrome).Cyl(0.085f, 0.04f, 'x', s * (hw - 0.005f), 0, 0, 12, 0.065f);
            }
            _wheel = w.ToMesh("VehicleWheel", out _wheelChannels);
            VehiclePalette.Apply();
            return _wheel;
        }

        // ------------------------------------------------------------------ colours

        static class C
        {
            public static readonly Color Black = VehiclePalette.Grey(0.03f);
            public static readonly Color Dark = VehiclePalette.Grey(0.07f);
            public static readonly Color Trim = VehiclePalette.Grey(0.12f);
            public static readonly Color Grille = VehiclePalette.Grey(0.05f);
            public static readonly Color Rubber = VehiclePalette.Grey(0.06f);
            public static readonly Color Steel = VehiclePalette.Grey(0.35f);
            public static readonly Color Silver = VehiclePalette.Grey(0.62f);
            public static readonly Color Chrome = VehiclePalette.Grey(0.9f);
            public static readonly Color Plate = VehiclePalette.Hex("#f3f0e2");
            public static readonly Color HeadOff = new Color(0.92f, 0.92f, 0.88f);
            public static readonly Color HeadGlow = new Color(1f, 0.95f, 0.82f);
            public static readonly Color TailOff = new Color(0.45f, 0.03f, 0.04f);
            public static readonly Color TailGlow = new Color(1f, 0.06f, 0.05f);
            public static readonly Color Amber = new Color(1f, 0.5f, 0.05f);
            public static readonly Color RevOff = VehiclePalette.Grey(0.7f);
            public static readonly Color RevGlow = new Color(0.95f, 0.97f, 1f);
            public static readonly Color RedLens = new Color(0.55f, 0.05f, 0.06f);
            public static readonly Color RedGlow = new Color(1f, 0.05f, 0.04f);
            public static readonly Color BlueLens = new Color(0.08f, 0.16f, 0.6f);
            public static readonly Color BlueGlow = new Color(0.1f, 0.3f, 1f);
            public static readonly Color GlassTint = VehiclePalette.Hex("#22303f");
            public static readonly Color White = VehiclePalette.Grey(0.97f);
            public static readonly Color FireRed = VehiclePalette.Hex("#c81e1e");
        }

        struct CarShape
        {
            public float r, yb, noseY, cowlZ, beltY, deckZ, deckY, tailY, wsZ, roofFZ, roofRZ, rwZ, roofY, tumble, cPillar;
        }

        struct Arch
        {
            public float zc, ra, yc, span;
            public Arch(float zc, float ra, float yc, float span = 0) { this.zc = zc; this.ra = ra; this.yc = yc; this.span = span; }
        }

        static Vector2 P(float z, float y) => new Vector2(z, y);
        static Vector3 P3(float x, float y, float z) => new Vector3(x, y, z);

        /// <summary>Bottom edge (rear to front) with semicircular wheel-arch notches.</summary>
        static List<Vector2> ArchedBottom(float yb, IEnumerable<Arch> arches, int steps = 9)
        {
            var pts = new List<Vector2>();
            var sorted = new List<Arch>(arches);
            sorted.Sort((a, b) => a.zc.CompareTo(b.zc));
            foreach (var a in sorted)
            {
                float d = a.yc - yb;
                if (Mathf.Abs(d) >= a.ra) continue;
                float beta = Mathf.Asin(d / a.ra);
                float a0 = Mathf.PI + beta, a1 = -beta;
                float half = a.span / 2f;
                for (int k = 0; k <= steps; k++)
                {
                    float t = a0 + (a1 - a0) * k / steps;
                    if (half > 0 && k > 0)
                    {
                        float tp = a0 + (a1 - a0) * (k - 1) / steps;
                        if ((tp > Mathf.PI / 2) != (t > Mathf.PI / 2))
                        {
                            pts.Add(P(a.zc - half, a.yc + a.ra));
                            pts.Add(P(a.zc + half, a.yc + a.ra));
                        }
                    }
                    float zc = t > Mathf.PI / 2 ? a.zc - half : a.zc + half;
                    pts.Add(P(zc + Mathf.Cos(t) * a.ra, a.yc + Mathf.Sin(t) * a.ra));
                }
            }
            return pts;
        }

        static List<Vector2> Concat(List<Vector2> a, List<Vector2> b)
        {
            a.AddRange(b);
            return a;
        }

        // ------------------------------------------------------------------ builder

        sealed class Builder
        {
            readonly VehicleModel _model;
            readonly MeshKit _b = new MeshKit();
            readonly MeshKit _head = new MeshKit(), _brake = new MeshKit(), _rev = new MeshKit(), _red = new MeshKit(), _blue = new MeshKit();
            readonly Template _t = new Template();
            Color _paint = Color.white;

            public Builder(VehicleModel model) => _model = model;

            // Channel helpers on the body kit.
            MeshKit Paint(Color? c = null) => _b.C(MeshKit.Paint, c ?? _paint);
            MeshKit Det(Color c) => _b.C(MeshKit.Detail, c);
            MeshKit Chr(Color c) => _b.C(MeshKit.Chrome, c);
            MeshKit Gls() => _b.C(MeshKit.Glass, C.GlassTint);
            MeshKit Lmp(Color c) => _b.Lens(c, Color.black);
            MeshKit Head() => _head.Lens(C.HeadOff, C.HeadGlow);
            MeshKit Tail() => _brake.Lens(C.TailOff, C.TailGlow);
            MeshKit Rev() => _rev.Lens(C.RevOff, C.RevGlow);
            MeshKit Red() => _red.Lens(C.RedLens, C.RedGlow);
            MeshKit Blue() => _blue.Lens(C.BlueLens, C.BlueGlow);

            static void Sides(Action<float> body)
            {
                body(-1f);
                body(1f);
            }

            public Template Build()
            {
                var s = VehicleSpecs.For(_model);
                float W = s.width, L = s.length, wb = s.wheelBase / 2f;
                _t.fixedPaint = HasFixedPaint(_model);
                _paint = _model == VehicleModel.Police ? VehiclePalette.Hex("#f4f6f8")
                    : _model == VehicleModel.FireTruck ? C.FireRed
                    : _model == VehicleModel.Ambulance ? VehiclePalette.Hex("#f5f6f2")
                    : Color.white;
                float r = 0.34f;
                float wheelX = W / 2 - 0.17f;
                var extraWheels = new List<WheelSlot>();

                switch (_model)
                {
                    case VehicleModel.Sedan:
                        r = 0.34f;
                        CarBodyShape(W, L, wb, new CarShape { r = 0.34f, yb = 0.3f, noseY = 0.76f, cowlZ = 0.95f, beltY = 0.95f, deckZ = -1.3f, deckY = 0.98f, tailY = 0.96f, wsZ = 0.92f, roofFZ = 0.12f, roofRZ = -0.78f, rwZ = -1.32f, roofY = 1.42f, tumble = 0.2f, cPillar = 0.16f });
                        wheelX = W / 2 - 0.15f;
                        break;
                    case VehicleModel.Hatch:
                        r = 0.33f;
                        CarBodyShape(W, L, wb, new CarShape { r = 0.33f, yb = 0.3f, noseY = 0.78f, cowlZ = 0.75f, beltY = 0.98f, deckZ = -1.72f, deckY = 0.99f, tailY = 0.99f, wsZ = 0.73f, roofFZ = -0.05f, roofRZ = -1.55f, rwZ = -1.86f, roofY = 1.48f, tumble = 0.18f, cPillar = 0.2f });
                        Paint().Box(W - 0.5f, 0.04f, 0.18f, 0, 1.49f, -1.62f, 0.015f);
                        wheelX = W / 2 - 0.15f;
                        break;
                    case VehicleModel.Police:
                        r = 0.35f;
                        PoliceCar(W, L, wb);
                        wheelX = W / 2 - 0.15f;
                        break;
                    case VehicleModel.Pickup:
                        r = 0.4f;
                        Pickup(W, L, wb, r);
                        wheelX = W / 2 - 0.16f;
                        break;
                    case VehicleModel.Van:
                        r = 0.38f;
                        Van(W, L, wb, r);
                        wheelX = W / 2 - 0.16f;
                        break;
                    case VehicleModel.Ambulance:
                        r = 0.42f;
                        Ambulance(W, L, wb, r);
                        wheelX = W / 2 - 0.18f;
                        break;
                    case VehicleModel.Bus:
                        r = 0.5f;
                        Bus(W, L, wb, r);
                        wheelX = W / 2 - 0.3f;
                        break;
                    case VehicleModel.FireTruck:
                        r = 0.55f;
                        FireTruck(W, L, wb, r);
                        wheelX = W / 2 - 0.24f;
                        extraWheels.Add(new WheelSlot { name = "Wheel_RL2", x = -wheelX, z = -wb - 1.15f });
                        extraWheels.Add(new WheelSlot { name = "Wheel_RR2", x = wheelX, z = -wb - 1.15f });
                        Ladder();
                        break;
                }

                _t.wheelRadius = r;
                _t.wheels.Add(new WheelSlot { name = "Wheel_FL", x = -wheelX, z = wb, front = true });
                _t.wheels.Add(new WheelSlot { name = "Wheel_FR", x = wheelX, z = wb, front = true });
                _t.wheels.Add(new WheelSlot { name = "Wheel_RL", x = -wheelX, z = -wb });
                _t.wheels.Add(new WheelSlot { name = "Wheel_RR", x = wheelX, z = -wb });
                _t.wheels.AddRange(extraWheels);

                // Undercarriage and arch liners so you can't see through the wheel wells.
                Det(C.Black).Box(W - 0.3f, 0.1f, L - 0.7f, 0, Mathf.Max(0.22f, r * 0.75f), 0);
                foreach (var wl in _t.wheels)
                    if (wl.x > 0) Det(C.Black).Box(W - 0.6f, r * 1.5f, r * 2.1f, 0, r + 0.05f, wl.z);

                _t.body = _b.ToMesh("VehicleBody_" + _model, out _t.bodyChannels);
                var kits = new[] { _head, _brake, _rev, _red, _blue };
                for (int i = 0; i < kits.Length; i++)
                    if (!kits[i].Empty) _t.lights[i] = kits[i].ToMesh($"Vehicle{LightGroupNames[i]}_{_model}", out _);
                return _t;
            }

            // -------------------------------------------------------------- shared pieces

            void CarBodyShape(float W, float L, float wb, CarShape sh)
            {
                float zf = L / 2, ra = sh.r + 0.075f, yb = sh.yb;
                var prof = new List<Vector2>
                {
                    P(zf - 0.18f, yb), P(zf - 0.04f, yb + 0.09f), P(zf, yb + 0.24f), P(zf - 0.01f, sh.noseY - 0.1f), P(zf - 0.08f, sh.noseY - 0.015f),
                    P(zf - 0.22f, sh.noseY + 0.02f), P(zf - 0.6f, sh.noseY + (sh.beltY - sh.noseY) * 0.45f), P(sh.cowlZ, sh.beltY), P(sh.deckZ, sh.deckY),
                    P(-zf + 0.32f, sh.deckY - 0.01f), P(-zf + 0.08f, sh.tailY - 0.03f), P(-zf, sh.tailY - 0.14f), P(-zf, yb + 0.22f), P(-zf + 0.05f, yb + 0.07f),
                    P(-zf + 0.2f, yb),
                };
                prof.AddRange(ArchedBottom(yb, new[] { new Arch(-wb, ra, sh.r), new Arch(wb, ra, sh.r) }));
                Paint().Extrude(prof, W / 2, 0.075f, 38f);

                float gw = W / 2 - 0.12f, gTop = gw - sh.tumble;
                Gls().Extrude(new List<Vector2> { P(sh.wsZ, sh.beltY - 0.05f), P(sh.roofFZ, sh.roofY - 0.03f), P(sh.roofRZ, sh.roofY - 0.03f), P(sh.rwZ, sh.deckY - 0.05f) },
                    gw, 0.05f, 20f, 0f, sh.beltY, sh.roofY, sh.tumble);
                Paint().Extrude(new List<Vector2> { P(sh.roofFZ + 0.09f, sh.roofY - 0.05f), P(sh.roofFZ - 0.02f, sh.roofY + 0.025f), P(sh.roofRZ + 0.03f, sh.roofY + 0.025f), P(sh.roofRZ - 0.1f, sh.roofY - 0.05f) },
                    gTop + 0.03f, 0.03f);
                float zB = (sh.roofFZ + sh.roofRZ) / 2 + 0.12f;
                float rearDoorZ = Mathf.Max(sh.rwZ + 0.08f, -wb + ra * 0.6f);
                Paint();
                _b.MirrorX(() =>
                {
                    _b.Strut(P3(gw + 0.008f, sh.beltY - 0.01f, sh.wsZ - 0.03f), P3(gTop + 0.02f, sh.roofY - 0.01f, sh.roofFZ + 0.02f), 0.07f, 0.07f);
                    _b.Strut(P3(gw + 0.008f, sh.deckY - 0.01f, sh.rwZ + 0.05f + sh.cPillar * 0.3f), P3(gTop + 0.02f, sh.roofY - 0.01f, sh.roofRZ - 0.02f + sh.cPillar * 0.3f), 0.06f, sh.cPillar);
                    _b.Box(0.09f, 0.1f, 0.16f, W / 2 + 0.07f, sh.beltY + 0.08f, sh.wsZ - 0.16f, 0.03f);
                });
                _b.MirrorX(() =>
                {
                    Det(C.Black).Strut(P3(gw + 0.012f, sh.beltY, zB), P3(gTop + 0.02f, sh.roofY - 0.03f, zB - 0.06f), 0.02f, 0.08f);
                    Chr(C.Chrome).Strut(P3(gw + 0.02f, sh.beltY + 0.005f, sh.wsZ - 0.05f), P3(gw + 0.02f, sh.beltY + 0.005f, sh.rwZ + 0.08f), 0.015f, 0.02f);
                    Det(C.Black).Box(0.1f, 0.03f, 0.05f, W / 2 + 0.01f, sh.beltY + 0.04f, sh.wsZ - 0.12f);
                    Gls().Box(0.012f, 0.075f, 0.12f, W / 2 + 0.12f, sh.beltY + 0.08f, sh.wsZ - 0.16f);
                    // Door lines, handles and side skirts.
                    float sideX = W / 2 + 0.004f;
                    Det(C.Black);
                    foreach (var z in new[] { sh.wsZ + 0.02f, zB }) _b.Box(0.01f, sh.beltY - yb - 0.2f, 0.012f, sideX, (sh.beltY + yb + 0.14f) / 2, z);
                    _b.Box(0.01f, sh.beltY - sh.r - ra - 0.04f, 0.012f, sideX, (sh.beltY + sh.r + ra) / 2 - 0.01f, rearDoorZ);
                    Det(C.Trim).Box(0.05f, 0.08f, wb * 2 - ra * 2 - 0.1f, W / 2 - 0.02f, yb + 0.05f, 0);
                    Chr(C.Chrome);
                    foreach (var z in new[] { zB - 0.12f, rearDoorZ - 0.12f }) _b.Box(0.02f, 0.03f, 0.13f, sideX + 0.008f, sh.beltY - 0.12f, z);
                });
                // Front: grille, bumper, plate, headlights, indicators.
                Chr(C.Chrome).Box(W * 0.42f, 0.15f, 0.04f, 0, sh.noseY - 0.16f, zf - 0.005f, 0.015f);
                Det(C.Grille).Box(W * 0.42f - 0.05f, 0.11f, 0.04f, 0, sh.noseY - 0.16f, zf + 0.003f);
                Chr(C.Chrome);
                for (int k = 0; k < 2; k++) _b.Box(W * 0.42f - 0.06f, 0.012f, 0.01f, 0, sh.noseY - 0.18f + k * 0.04f, zf + 0.025f);
                Det(C.Trim).Box(W - 0.12f, 0.1f, 0.12f, 0, yb + 0.1f, zf - 0.04f, 0.03f);
                Det(C.Black).Box(W * 0.5f, 0.06f, 0.04f, 0, yb + 0.1f, zf + 0.025f);
                Det(C.Plate).Box(0.46f, 0.11f, 0.02f, 0, yb + 0.24f, zf + 0.008f, 0.008f);
                var headRot = new Vector3(0, 0.22f * Mathf.Rad2Deg, 0);
                Head();
                _head.MirrorX(() => _head.At(P3(W / 2 - 0.3f, sh.noseY - 0.07f, zf - 0.07f), headRot, () => _head.Box(0.38f, 0.11f, 0.12f, 0, 0, 0, 0.035f)));
                Lmp(C.Amber);
                _b.MirrorX(() => _b.Box(0.09f, 0.06f, 0.1f, W / 2 - 0.06f, sh.noseY - 0.1f, zf - 0.17f, 0.02f));
                Chr(C.Chrome);
                _b.MirrorX(() => _b.At(P3(W / 2 - 0.3f, sh.noseY - 0.07f, zf - 0.085f), headRot, () => _b.Box(0.4f, 0.13f, 0.11f, 0, 0, 0, 0.03f)));
                // Rear: tail/brake/reverse lights, plate, bumper, exhaust, third brake light.
                float ty = sh.tailY - 0.1f;
                Sides(side =>
                {
                    Tail().Box(0.36f, 0.12f, 0.06f, side * (W / 2 - 0.27f), ty, -zf + 0.01f, 0.025f);
                    Rev().Box(0.1f, 0.06f, 0.05f, side * (W / 2 - 0.55f), ty - 0.02f, -zf + 0.003f, 0.015f);
                });
                Tail().Box(0.34f, 0.035f, 0.03f, 0, sh.roofY - 0.06f, sh.roofRZ - 0.12f);
                Det(C.Plate).Box(0.46f, 0.11f, 0.02f, 0, yb + 0.3f, -zf - 0.006f, 0.008f);
                Det(C.Trim).Box(W - 0.12f, 0.11f, 0.12f, 0, yb + 0.1f, -zf + 0.04f, 0.03f);
                Chr(C.Chrome).Cyl(0.035f, 0.14f, 'z', W / 2 - 0.45f, yb + 0.04f, -zf + 0.02f, 8);
                // Wipers.
                Det(C.Black);
                foreach (var x in new[] { -0.42f, 0.1f }) _b.Strut(P3(x, sh.beltY + 0.01f, sh.wsZ - 0.04f), P3(x + 0.42f, sh.beltY + 0.04f, sh.wsZ - 0.1f), 0.02f, 0.012f);
            }

            void Lightbar(float width, float y, float z, int n)
            {
                Det(C.Black);
                Sides(side => _b.Box(0.06f, 0.05f, 0.36f, side * (width / 2 - 0.08f), y + 0.02f, z, 0.01f));
                Det(VehiclePalette.Grey(0.18f)).Box(width, 0.06f, 0.3f, 0, y + 0.07f, z, 0.02f);
                float seg = (width - 0.2f) / (2 * n);
                for (int k = 0; k < n; k++)
                {
                    float x = 0.1f + seg * (k + 0.5f);
                    Red().Box(seg - 0.02f, 0.11f, 0.28f, -x, y + 0.155f, z, 0.025f);
                    Blue().Box(seg - 0.02f, 0.11f, 0.28f, x, y + 0.155f, z, 0.025f);
                }
                Lmp(C.HeadOff).Box(0.18f, 0.08f, 0.28f, 0, y + 0.14f, z, 0.02f);
                Det(VehiclePalette.Grey(0.18f)).Box(width - 0.04f, 0.03f, 0.28f, 0, y + 0.225f, z, 0.012f);
                _t.lightbar = P3(0, y + 0.3f, z);
            }

            /// <summary>Thin glass panel between two points (windshields, rear windows).</summary>
            void Pane(Vector3 a, Vector3 b, float width, float outward)
            {
                float dz = b.z - a.z, dy = b.y - a.y;
                float l = Mathf.Sqrt(dz * dz + dy * dy);
                if (l < 1e-4f) return;
                float nz = dy / l * outward, ny = -dz / l * outward;
                Gls().Strut(P3(a.x, a.y + ny, a.z + nz), P3(b.x, b.y + ny, b.z + nz), width, 0.03f);
            }

            void SideWindows(float x, List<Vector2> poly)
            {
                Gls();
                Sides(side => _b.Extrude(poly, 0.012f, 0.006f, 0f, side * x));
            }

            void RearLights(float W, float zr, float y, bool tall)
            {
                Sides(side =>
                {
                    float x = side * (W / 2 - 0.12f);
                    float h = tall ? 0.42f : 0.16f;
                    Tail().Box(0.16f, h, 0.05f, x, y, zr - 0.005f, 0.02f);
                    Lmp(C.Amber).Box(0.16f, 0.07f, 0.05f, x, y - h / 2 - 0.05f, zr - 0.005f, 0.015f);
                    Rev().Box(0.16f, 0.07f, 0.05f, x, y - h / 2 - 0.13f, zr - 0.005f, 0.015f);
                });
            }

            void TruckFront(float W, float zf, float yLights, float yGrille, float grilleH, bool chromeGrille)
            {
                if (chromeGrille) Chr(C.Chrome); else Det(C.Trim);
                _b.Box(W * 0.5f, grilleH, 0.05f, 0, yGrille, zf, 0.02f);
                Det(C.Grille).Box(W * 0.5f - 0.06f, grilleH - 0.06f, 0.05f, 0, yGrille, zf + 0.01f);
                if (chromeGrille) Chr(C.Chrome); else Det(C.Trim);
                for (int k = 0; k < 3; k++) _b.Box(W * 0.5f - 0.08f, 0.014f, 0.012f, 0, yGrille - grilleH / 2 + 0.06f + k * ((grilleH - 0.12f) / 2), zf + 0.035f);
                Sides(side =>
                {
                    Head().Box(0.3f, 0.16f, 0.06f, side * (W / 2 - 0.26f), yLights, zf, 0.04f);
                    Lmp(C.Amber).Box(0.1f, 0.16f, 0.06f, side * (W / 2 - 0.06f), yLights, zf - 0.01f, 0.03f);
                    Chr(C.Chrome).Box(0.44f, 0.2f, 0.05f, side * (W / 2 - 0.2f), yLights, zf - 0.02f, 0.03f);
                });
            }

            void Bumper(float W, float z, float y, float h, Color color, float? plateY = null)
            {
                if (color == C.Chrome) Chr(color); else Det(color);
                _b.Box(W + 0.04f, h, 0.2f, 0, y, z, 0.04f);
                if (plateY.HasValue) Det(C.Plate).Box(0.46f, 0.11f, 0.02f, 0, plateY.Value, z + Mathf.Sign(z) * 0.105f, 0.008f);
            }

            void MirrorsTall(float W, float y, float z, bool big)
            {
                _b.MirrorX(() =>
                {
                    if (big) Chr(C.Chrome); else Det(C.Black);
                    _b.Strut(P3(W / 2 - 0.02f, y - 0.1f, z), P3(W / 2 + 0.16f, y, z - 0.04f), 0.03f, 0.03f);
                    Det(C.Black).Box(0.1f, big ? 0.36f : 0.2f, 0.08f, W / 2 + 0.2f, y, z - 0.05f, 0.025f);
                    Gls().Box(0.08f, big ? 0.32f : 0.17f, 0.01f, W / 2 + 0.2f, y, z - 0.095f);
                });
            }

            /// <summary>Livery quads on both flanks; texture reads left-to-right from either side.</summary>
            void Decal(string livery, float halfWidth, float length, float height, float y, float zc)
            {
                _t.livery = livery;
                float z0 = zc - length / 2, z1 = zc + length / 2, y0 = y - height / 2, y1 = y + height / 2;
                float x = halfWidth;
                _b.TexQuad(P3(x, y0, z0), P3(x, y0, z1), P3(x, y1, z1), P3(x, y1, z0), Vector3.right);
                _b.TexQuad(P3(-x, y0, z1), P3(-x, y0, z0), P3(-x, y1, z0), P3(-x, y1, z1), Vector3.left);
            }

            // -------------------------------------------------------------- models

            void PoliceCar(float W, float L, float wb)
            {
                var sh = new CarShape { r = 0.35f, yb = 0.3f, noseY = 0.77f, cowlZ = 1.0f, beltY = 0.96f, deckZ = -1.42f, deckY = 0.99f, tailY = 0.97f, wsZ = 0.98f, roofFZ = 0.16f, roofRZ = -0.84f, rwZ = -1.4f, roofY = 1.44f, tumble = 0.2f, cPillar = 0.16f };
                CarBodyShape(W, L, wb, sh);
                // Push bar.
                Det(C.Black);
                Sides(side => _b.Box(0.06f, 0.42f, 0.06f, side * 0.42f, 0.6f, L / 2 + 0.12f, 0.015f));
                _b.Box(0.98f, 0.06f, 0.06f, 0, 0.78f, L / 2 + 0.12f, 0.015f);
                _b.Box(0.98f, 0.06f, 0.06f, 0, 0.5f, L / 2 + 0.12f, 0.015f);
                _b.Box(0.9f, 0.04f, 0.2f, 0, 0.42f, L / 2 + 0.04f);
                // Grille flashers.
                Red().Box(0.11f, 0.06f, 0.03f, -0.24f, 0.68f, L / 2 + 0.01f);
                Blue().Box(0.11f, 0.06f, 0.03f, 0.24f, 0.68f, L / 2 + 0.01f);
                Lightbar(1.3f, sh.roofY + 0.03f, -0.3f, 3);
                // Antenna and spotlight.
                Det(C.Black).Strut(P3(0.35f, sh.roofY, -0.7f), P3(0.38f, sh.roofY + 0.55f, -0.78f), 0.012f, 0.012f);
                Chr(C.Chrome).Cyl(0.06f, 0.1f, 'z', -(W / 2 - 0.05f), sh.beltY + 0.1f, sh.wsZ - 0.08f, 10);
                Lmp(C.HeadOff).Cyl(0.05f, 0.02f, 'z', -(W / 2 - 0.05f), sh.beltY + 0.1f, sh.wsZ - 0.02f, 10);
                Decal(LiveryTextures.Police, W / 2 + 0.013f, 2 * (wb - 0.43f) - 0.08f, 0.52f, 0.64f, 0);
            }

            void Pickup(float W, float L, float wb, float r)
            {
                float zf = L / 2, yb = 0.45f, ra = r + 0.08f, belt = 1.15f, bedFloor = 0.95f, cabRear = -0.45f;
                var prof = new List<Vector2>
                {
                    P(zf - 0.15f, yb), P(zf - 0.02f, yb + 0.1f), P(zf, yb + 0.25f), P(zf, 1.0f), P(zf - 0.1f, 1.08f), P(zf - 0.5f, 1.12f), P(0.95f, belt),
                    P(cabRear, belt), P(cabRear, bedFloor), P(-zf + 0.08f, bedFloor), P(-zf, bedFloor - 0.08f), P(-zf, yb + 0.15f), P(-zf + 0.12f, yb),
                };
                prof.AddRange(ArchedBottom(yb, new[] { new Arch(-wb, ra, r), new Arch(wb, ra, r) }));
                Paint().Extrude(prof, W / 2, 0.07f);
                Paint().Extrude(new List<Vector2> { P(0.98f, belt - 0.03f), P(0.3f, 1.77f), P(-0.3f, 1.79f), P(cabRear + 0.02f, 1.75f), P(cabRear + 0.02f, belt - 0.03f) }, W / 2 - 0.05f, 0.07f);
                Pane(P3(0, belt + 0.06f, 0.9f), P3(0, 1.69f, 0.37f), W - 0.36f, 0.02f);
                Pane(P3(0, belt + 0.1f, cabRear + 0.02f), P3(0, 1.67f, cabRear + 0.02f), W - 0.5f, -0.02f);
                SideWindows(W / 2 - 0.05f + 0.002f, new List<Vector2> { P(0.8f, belt + 0.07f), P(0.32f, 1.67f), P(-0.33f, 1.67f), P(-0.33f, belt + 0.07f) });
                float bedLen = zf + cabRear, bedZ = (cabRear - zf) / 2;
                Paint();
                Sides(side => _b.Box(0.08f, 0.45f, bedLen, side * (W / 2 - 0.04f), bedFloor + 0.22f, bedZ, 0.02f));
                _b.Box(W, 0.45f, 0.08f, 0, bedFloor + 0.22f, -zf + 0.04f, 0.02f);
                _b.Box(W - 0.1f, 0.12f, 0.08f, 0, bedFloor + 0.06f, cabRear - 0.02f, 0.02f);
                Det(C.Trim).Box(W - 0.16f, 0.02f, bedLen - 0.1f, 0, bedFloor + 0.01f, bedZ);
                Det(C.Black);
                for (int k = 0; k < 6; k++) _b.Box(0.04f, 0.025f, bedLen - 0.15f, -0.6f + k * 0.24f, bedFloor + 0.025f, bedZ);
                Chr(C.Chrome);
                Sides(side => _b.Box(0.05f, 0.04f, bedLen - 0.04f, side * (W / 2 - 0.04f), bedFloor + 0.46f, bedZ));
                _b.MirrorX(() =>
                {
                    Det(C.Black).Box(0.01f, belt - yb - 0.2f, 0.012f, W / 2 + 0.004f, (belt + yb + 0.1f) / 2, 0.95f);
                    _b.Box(0.01f, belt - yb - 0.2f, 0.012f, W / 2 + 0.004f, (belt + yb + 0.1f) / 2, cabRear + 0.04f);
                    Chr(C.Chrome).Box(0.02f, 0.035f, 0.14f, W / 2 + 0.012f, belt - 0.12f, cabRear + 0.2f);
                });
                TruckFront(W, zf + 0.01f, 0.9f, 0.78f, 0.28f, true);
                Bumper(W, zf + 0.06f, yb + 0.12f, 0.22f, C.Chrome, yb + 0.12f);
                Bumper(W, -zf - 0.05f, yb + 0.12f, 0.2f, C.Chrome, yb + 0.12f);
                RearLights(W, -zf, 1.08f, true);
                MirrorsTall(W, belt + 0.12f, 0.78f, false);
            }

            void Van(float W, float L, float wb, float r)
            {
                float zf = L / 2, yb = 0.42f, ra = r + 0.08f, belt = 1.14f, roof = 2.16f, wsBase = zf - 0.82f, wsTop = zf - 1.5f;
                var prof = new List<Vector2>
                {
                    P(zf - 0.15f, yb), P(zf - 0.02f, yb + 0.1f), P(zf, yb + 0.25f), P(zf - 0.02f, 0.96f), P(zf - 0.2f, 1.08f), P(wsBase, belt),
                    P(wsTop, roof - 0.06f), P(wsTop - 0.22f, roof), P(-zf + 0.1f, roof), P(-zf, roof - 0.08f), P(-zf, yb + 0.15f), P(-zf + 0.12f, yb),
                };
                prof.AddRange(ArchedBottom(yb, new[] { new Arch(-wb, ra, r), new Arch(wb, ra, r) }));
                Paint().Extrude(prof, W / 2, 0.09f);
                Pane(P3(0, belt + 0.04f, wsBase - 0.04f), P3(0, roof - 0.1f, wsTop + 0.02f), W - 0.28f, 0.02f);
                float sx = W / 2 + 0.002f;
                SideWindows(sx, new List<Vector2> { P(wsBase - 0.12f, belt + 0.05f), P(wsTop - 0.03f, roof - 0.2f), P(wsTop - 0.75f, roof - 0.2f), P(wsTop - 0.75f, belt + 0.05f) });
                SideWindows(sx, new List<Vector2> { P(wsTop - 0.95f, belt + 0.05f), P(wsTop - 0.95f, roof - 0.2f), P(-zf + 0.35f, roof - 0.2f), P(-zf + 0.35f, belt + 0.05f) });
                Gls();
                Sides(side => _b.Box(0.5f, 0.6f, 0.03f, side * 0.42f, roof - 0.55f, -zf - 0.01f, 0.02f));
                _b.MirrorX(() =>
                {
                    Det(C.Black).Box(0.012f, 0.03f, 1.6f, W / 2 + 0.006f, belt + 0.02f, wsTop - 1.6f);
                    _b.Box(0.012f, belt - yb - 0.2f, 0.012f, W / 2 + 0.006f, (belt + yb + 0.1f) / 2, wsBase - 0.02f);
                    foreach (var z in new[] { wsTop - 0.85f, wsTop - 2.0f }) _b.Box(0.012f, roof - yb - 0.35f, 0.012f, W / 2 + 0.006f, (roof + yb) / 2 - 0.05f, z);
                    Chr(C.Chrome).Box(0.02f, 0.035f, 0.14f, W / 2 + 0.014f, belt - 0.1f, wsTop - 0.7f);
                    Det(C.Trim).Box(0.05f, 0.1f, wb * 2 - ra * 2 - 0.1f, W / 2 - 0.02f, yb + 0.05f, 0);
                });
                Det(C.Black).Box(0.012f, roof - yb - 0.4f, 0.03f, 0, (roof + yb) / 2, -zf - 0.01f);
                TruckFront(W, zf - 0.01f, 0.88f, 0.7f, 0.22f, false);
                Bumper(W, zf + 0.04f, yb + 0.1f, 0.2f, C.Trim, yb + 0.12f);
                Bumper(W, -zf - 0.04f, yb + 0.1f, 0.2f, C.Trim, yb + 0.3f);
                RearLights(W, -zf, 1.25f, true);
                Tail().Box(0.4f, 0.04f, 0.03f, 0, roof - 0.08f, -zf - 0.01f);
                MirrorsTall(W, belt + 0.18f, wsBase - 0.1f, false);
                Chr(C.Silver);
                foreach (var z in new[] { -1.5f, -0.3f, 0.6f }) _b.Box(W - 0.3f, 0.04f, 0.05f, 0, roof + 0.06f, z, 0.015f);
                Sides(side => _b.Box(0.05f, 0.05f, 2.6f, side * (W / 2 - 0.18f), roof + 0.03f, -0.45f, 0.015f));
            }

            void Ambulance(float W, float L, float wb, float r)
            {
                float zf = L / 2, yb = 0.48f, ra = r + 0.08f, belt = 1.2f, cabRoof = 1.98f, wsBase = zf - 0.82f, wsTop = zf - 1.42f, boxFront = zf - 2.05f;
                var prof = new List<Vector2>
                {
                    P(zf - 0.15f, yb), P(zf - 0.02f, yb + 0.1f), P(zf, yb + 0.26f), P(zf - 0.02f, 1.02f), P(zf - 0.2f, 1.14f), P(wsBase, belt),
                    P(wsTop, cabRoof - 0.06f), P(wsTop - 0.2f, cabRoof), P(boxFront - 0.2f, cabRoof), P(boxFront - 0.2f, 0.95f), P(-zf + 0.1f, 0.95f), P(-zf, 0.88f),
                    P(-zf, yb + 0.15f), P(-zf + 0.12f, yb),
                };
                prof.AddRange(ArchedBottom(yb, new[] { new Arch(-wb, ra, r), new Arch(wb, ra, r) }));
                Paint().Extrude(prof, W / 2 - 0.02f, 0.08f);
                Pane(P3(0, belt + 0.04f, wsBase - 0.04f), P3(0, cabRoof - 0.1f, wsTop + 0.02f), W - 0.3f, 0.02f);
                SideWindows(W / 2 - 0.02f + 0.002f, new List<Vector2> { P(wsBase - 0.12f, belt + 0.05f), P(wsTop - 0.02f, cabRoof - 0.16f), P(boxFront + 0.12f, cabRoof - 0.16f), P(boxFront + 0.12f, belt + 0.05f) });
                // Patient module.
                float bw = W + 0.06f, boxLen = boxFront + zf, bzc = (boxFront - zf) / 2, top = 2.72f;
                var boxProf = new List<Vector2> { P(boxFront, 0.62f), P(boxFront, top), P(-zf, top), P(-zf, 0.62f) };
                boxProf.AddRange(ArchedBottom(0.62f, new[] { new Arch(-wb, ra, r) }));
                Paint().Extrude(boxProf, bw / 2, 0.08f);
                Det(C.Trim);
                foreach (var (z0, z1) in new[] { (boxFront - 0.05f, -wb + ra + 0.02f), (-wb - ra - 0.02f, -zf + 0.05f) }) _b.Box(bw + 0.01f, 0.14f, z0 - z1, 0, 0.7f, (z0 + z1) / 2, 0.03f);
                Det(VehiclePalette.Hex("#d62d20")).Box(bw + 0.012f, 0.1f, boxLen - 0.12f, 0, top - 0.25f, bzc);
                Det(VehiclePalette.Grey(0.85f)).Box(0.9f, 0.16f, 0.8f, 0, top + 0.08f, bzc + 0.4f, 0.04f);
                Det(VehiclePalette.Grey(0.5f)).Box(0.6f, 0.02f, 0.5f, 0, top + 0.17f, bzc + 0.4f);
                _b.MirrorX(() =>
                {
                    Det(C.Black);
                    _b.Box(0.012f, 1.7f, 0.012f, bw / 2 + 0.002f, 1.62f, boxFront - 0.2f);
                    _b.Box(0.012f, 1.7f, 0.012f, bw / 2 + 0.002f, 1.62f, boxFront - 1.05f);
                    Chr(C.Chrome).Box(0.02f, 0.04f, 0.16f, bw / 2 + 0.01f, 1.35f, boxFront - 0.9f);
                });
                float zr = -zf;
                Det(C.Black).Box(0.015f, top - 0.75f, 0.02f, 0, (top + 0.72f) / 2, zr - 0.012f);
                Gls();
                Sides(side => _b.Box(0.55f, 0.5f, 0.02f, side * 0.42f, 2.0f, zr - 0.012f, 0.02f));
                Chr(C.Chrome).Box(0.04f, 0.16f, 0.03f, 0.08f, 1.4f, zr - 0.02f);
                Chr(C.Silver).Box(1.4f, 0.06f, 0.35f, 0, 0.6f, zr - 0.15f, 0.02f);
                RearLights(bw, zr, 1.3f, true);
                Tail().Box(0.4f, 0.05f, 0.03f, 0, top - 0.08f, zr - 0.012f);
                // Corner beacons on the module.
                foreach (var (x, z, red) in new[] { (-1f, boxFront - 0.12f, true), (1f, boxFront - 0.12f, false), (-1f, zr + 0.12f, true), (1f, zr + 0.12f, false) })
                {
                    float px = x * (bw / 2 - 0.12f);
                    Det(C.Black).Box(0.22f, 0.05f, 0.22f, px, top + 0.02f, z);
                    (red ? Red() : Blue()).Box(0.18f, 0.12f, 0.18f, px, top + 0.1f, z, 0.04f);
                }
                Red();
                _red.MirrorX(() => _red.Box(0.03f, 0.1f, 0.25f, bw / 2 + 0.005f, top - 0.45f, bzc));
                Lightbar(1.3f, cabRoof + 0.01f, wsTop - 0.3f, 3);
                _t.lightbar = P3(0, top + 0.25f, bzc);
                TruckFront(W - 0.04f, zf - 0.01f, 0.9f, 0.72f, 0.24f, false);
                Bumper(W, zf + 0.04f, yb + 0.1f, 0.22f, C.Trim, yb + 0.12f);
                _b.MirrorX(() => Det(C.Trim).Box(0.05f, 0.1f, wb * 2 - ra * 2 - 0.1f, W / 2 - 0.04f, yb + 0.05f, 0));
                MirrorsTall(W, belt + 0.2f, wsBase - 0.1f, false);
                Decal(LiveryTextures.Ambulance, bw / 2 + 0.012f, boxLen - 0.3f, 1.7f, 1.55f, bzc);
            }

            void FireTruck(float W, float L, float wb, float r)
            {
                float zf = L / 2, yb = 0.78f, ra = r + 0.09f, cabBack = zf - 2.7f, cabTop = 2.5f;
                var white = C.White;
                var cab = new List<Vector2> { P(zf, yb + 0.02f), P(zf + 0.02f, 1.5f), P(zf - 0.12f, cabTop - 0.05f), P(zf - 0.3f, cabTop), P(cabBack, cabTop), P(cabBack, yb) };
                cab.AddRange(ArchedBottom(yb, new[] { new Arch(wb, ra, r) }));
                Paint().Extrude(cab, W / 2, 0.09f);
                Paint(white).Box(W - 0.3f, 0.1f, 1.6f, 0, cabTop + 0.04f, zf - 1.0f, 0.04f);
                Pane(P3(0, 1.58f, zf + 0.025f), P3(0, cabTop - 0.12f, zf - 0.1f), W - 0.3f, 0.015f);
                SideWindows(W / 2 + 0.002f, new List<Vector2> { P(zf - 0.2f, 1.55f), P(zf - 0.25f, cabTop - 0.14f), P(zf - 1.15f, cabTop - 0.14f), P(zf - 1.15f, 1.55f) });
                SideWindows(W / 2 + 0.002f, new List<Vector2> { P(zf - 1.3f, 1.55f), P(zf - 1.3f, cabTop - 0.14f), P(cabBack + 0.15f, cabTop - 0.14f), P(cabBack + 0.15f, 1.55f) });
                Det(white).Box(W + 0.01f, 0.12f, 2.38f, 0, 1.42f, zf - 1.19f, 0.02f);
                _b.MirrorX(() =>
                {
                    Det(C.Black);
                    foreach (var z in new[] { zf - 0.12f, zf - 1.22f, cabBack + 0.05f }) _b.Box(0.012f, cabTop - yb - 0.25f, 0.012f, W / 2 + 0.004f, (cabTop + yb) / 2, z);
                    Chr(C.Chrome);
                    _b.Strut(P3(W / 2 + 0.06f, 1.0f, zf - 0.18f), P3(W / 2 + 0.06f, 2.1f, zf - 0.18f), 0.03f, 0.03f);
                    _b.Strut(P3(W / 2 + 0.06f, 1.0f, cabBack + 0.12f), P3(W / 2 + 0.06f, 2.1f, cabBack + 0.12f), 0.03f, 0.03f);
                    Chr(C.Silver).Box(0.34f, 0.05f, 0.9f, W / 2 - 0.1f, 0.72f, zf - 0.7f);
                    _b.Box(0.34f, 0.05f, 0.9f, W / 2 - 0.1f, 0.72f, zf - 1.75f);
                });
                Chr(C.Chrome).Box(1.2f, 0.62f, 0.05f, 0, 1.05f, zf + 0.02f, 0.03f);
                Det(C.Grille).Box(1.1f, 0.52f, 0.05f, 0, 1.05f, zf + 0.035f);
                Chr(C.Chrome);
                for (int k = 0; k < 6; k++) _b.Box(1.08f, 0.018f, 0.02f, 0, 0.83f + k * 0.088f, zf + 0.06f);
                Bumper(W, zf + 0.12f, 0.62f, 0.3f, C.Chrome, 0.62f);
                Sides(side =>
                {
                    Head().Box(0.32f, 0.2f, 0.06f, side * (W / 2 - 0.3f), 1.0f, zf + 0.025f, 0.05f);
                    Lmp(C.Amber).Box(0.12f, 0.2f, 0.06f, side * (W / 2 - 0.08f), 1.0f, zf + 0.015f, 0.03f);
                    Red().Box(0.17f, 0.09f, 0.03f, side * (W / 2 - 0.3f), 1.24f, zf + 0.03f, 0.02f);
                    Chr(C.Chrome).Box(0.48f, 0.42f, 0.04f, side * (W / 2 - 0.24f), 1.08f, zf + 0.012f, 0.03f);
                });
                MirrorsTall(W, 1.95f, zf - 0.25f, true);
                Lightbar(1.9f, cabTop + 0.08f, zf - 0.55f, 4);

                // Body with roller-shutter compartments.
                float bodyTop = 2.6f, bz0 = cabBack - 0.06f;
                var bodyProf = new List<Vector2> { P(bz0, yb), P(bz0, bodyTop), P(-zf + 0.06f, bodyTop), P(-zf, bodyTop - 0.06f), P(-zf, yb) };
                bodyProf.AddRange(ArchedBottom(yb, new[] { new Arch(-wb - 0.575f, ra, r, 1.15f) }));
                Paint().Extrude(bodyProf, W / 2, 0.07f);
                float shTop = bodyTop - 0.95f;
                var shutters = new[] { (bz0 - 0.15f, -wb + ra + 0.12f, yb + 0.1f, shTop), (-wb - 1.15f - ra - 0.05f, -zf + 0.15f, yb + 0.1f, shTop) };
                _b.MirrorX(() =>
                {
                    foreach (var (z0, z1, y0, y1) in shutters)
                    {
                        if (z0 - z1 < 0.4f) continue;
                        float len = z0 - z1;
                        int doors = Mathf.Max(1, Mathf.RoundToInt(len / 1.4f));
                        float dl = len / doors;
                        for (int d = 0; d < doors; d++)
                        {
                            float dz = z0 - dl * (d + 0.5f);
                            Chr(C.Silver).Box(0.03f, y1 - y0, dl - 0.08f, W / 2 + 0.008f, (y0 + y1) / 2, dz, 0.01f);
                            Det(VehiclePalette.Grey(0.4f));
                            int ribs = Mathf.FloorToInt((y1 - y0) / 0.09f);
                            for (int k = 1; k < ribs; k++) _b.Box(0.01f, 0.012f, dl - 0.1f, W / 2 + 0.024f, y0 + k * 0.09f, dz);
                            Chr(C.Chrome).Box(0.03f, 0.04f, 0.3f, W / 2 + 0.03f, y0 + 0.08f, dz);
                        }
                    }
                });
                Chr(C.Chrome);
                Sides(side => _b.Box(0.04f, 0.04f, bz0 + zf - 0.2f, side * (W / 2 - 0.05f), bodyTop + 0.12f, (bz0 - zf) / 2));
                foreach (var z in new[] { bz0 - 0.4f, -zf + 0.4f })
                    Sides(side => _b.Box(0.04f, 0.12f, 0.04f, side * (W / 2 - 0.05f), bodyTop + 0.06f, z));
                Det(VehiclePalette.Grey(0.25f)).Box(1.1f, 0.12f, 0.2f, 0, bodyTop + 0.06f, bz0 - 0.4f);
                float rz = -zf - 0.1f;
                Sides(side =>
                {
                    float x = side * 0.55f;
                    Chr(C.Silver).Cyl(0.24f, 0.36f, 'x', x, 1.6f, rz, 16);
                    Det(VehiclePalette.Hex("#f2c230"));
                    for (int k = 0; k < 3; k++) _b.Torus(0.21f, 0.045f, x - 0.11f + k * 0.11f, 1.6f, rz, 14, 5);
                    Chr(C.Chrome).Cyl(0.28f, 0.025f, 'x', x - 0.19f, 1.6f, rz, 16);
                    _b.Cyl(0.28f, 0.025f, 'x', x + 0.19f, 1.6f, rz, 16);
                });
                Chr(C.Silver).Box(W - 0.2f, 0.06f, 0.45f, 0, 0.72f, -zf - 0.2f);
                Det(C.Black).Box(W - 0.1f, 0.25f, 0.1f, 0, 0.9f, -zf - 0.02f);
                RearLights(W, -zf, 1.35f, true);
                foreach (var (x, red) in new[] { (-1f, true), (1f, false) })
                {
                    float px = x * (W / 2 - 0.15f);
                    (red ? Red() : Blue()).Box(0.18f, 0.14f, 0.18f, px, bodyTop + 0.1f, -zf + 0.15f, 0.04f);
                }
                Lmp(C.Amber);
                _b.MirrorX(() =>
                {
                    foreach (var z in new[] { bz0 - 0.2f, -1.5f, -zf + 0.2f }) _b.Box(0.02f, 0.05f, 0.1f, W / 2 + 0.01f, yb + 0.06f, z);
                });
                Det(C.Black).Box(W - 0.9f, 0.3f, L - 1.2f, 0, 0.62f, -0.2f);
                // Pump panel where the hose connects.
                Chr(C.Silver).Box(0.04f, 0.5f, 0.7f, W / 2 + 0.01f, 1.25f, -0.9f, 0.02f);
                Det(VehiclePalette.Hex("#f2c230")).Cyl(0.07f, 0.12f, 'x', W / 2 + 0.07f, 1.25f, -0.9f, 12);
                _t.hoseMount = P3(W / 2 + 0.14f, 1.25f, -0.9f);
                Decal(LiveryTextures.Fire, W / 2 + 0.012f, 5.6f, 1.0f, 2.05f, -1.35f);
            }

            void Bus(float W, float L, float wb, float r)
            {
                float zf = L / 2, yb = 0.36f, ra = r + 0.08f, roof = 3.0f;
                var prof = new List<Vector2>
                {
                    P(zf - 0.15f, yb), P(zf - 0.02f, yb + 0.12f), P(zf, yb + 0.3f), P(zf + 0.02f, 1.2f), P(zf, roof - 0.25f), P(zf - 0.08f, roof - 0.06f), P(zf - 0.3f, roof),
                    P(-zf + 0.2f, roof), P(-zf + 0.04f, roof - 0.08f), P(-zf, roof - 0.25f), P(-zf, yb + 0.25f), P(-zf + 0.12f, yb),
                };
                prof.AddRange(ArchedBottom(yb, new[] { new Arch(-wb, ra, r), new Arch(wb, ra, r) }));
                Paint().Extrude(prof, W / 2, 0.1f, 40f);
                // Darker skirt + roof cap.
                Det(VehiclePalette.Hex("#2b3440")).Box(W + 0.01f, 0.22f, L - 0.3f, 0, yb + 0.14f, 0, 0.04f);
                Paint(VehiclePalette.Grey(0.9f)).Box(W - 0.2f, 0.08f, L - 0.8f, 0, roof + 0.02f, 0, 0.03f);
                // Big windshield + destination sign.
                Gls().Box(W - 0.24f, 1.45f, 0.05f, 0, 1.95f, zf + 0.005f, 0.03f);
                Det(C.Black).Box(W - 0.3f, 0.34f, 0.05f, 0, roof - 0.27f, zf + 0.01f, 0.02f);
                _head.Lens(VehiclePalette.Hex("#3a2a05"), VehiclePalette.Hex("#ffb300")).Box(W - 0.7f, 0.2f, 0.03f, 0, roof - 0.27f, zf + 0.03f);
                Det(C.Black).Box(0.05f, 1.1f, 0.012f, 0, 1.95f, zf + 0.035f);
                // Side windows with pillars; doors on the right (passenger) side.
                float winY0 = 1.32f, winY1 = 2.62f, winZ0 = -zf + 0.7f, winZ1 = zf - 0.45f;
                Gls();
                Sides(side => _b.Box(0.03f, winY1 - winY0, winZ1 - winZ0, side * (W / 2 + 0.005f), (winY0 + winY1) / 2, (winZ0 + winZ1) / 2, 0.02f));
                Det(C.Black);
                Sides(side =>
                {
                    for (float z = winZ0 + 1.3f; z < winZ1 - 0.6f; z += 1.3f) _b.Box(0.04f, winY1 - winY0, 0.09f, side * (W / 2 + 0.012f), (winY0 + winY1) / 2, z);
                    _b.Box(0.035f, 0.05f, winZ1 - winZ0, side * (W / 2 + 0.012f), winY0 - 0.02f, (winZ0 + winZ1) / 2);
                });
                foreach (var (zc, w) in new[] { (zf - 1.05f, 1.15f), (-1.3f, 1.25f) })
                {
                    Det(C.Black).Box(0.03f, 2.42f, w + 0.08f, W / 2 + 0.008f, 0.27f + 1.21f, zc, 0.02f);
                    Gls().Box(0.03f, 2.25f, w - 0.06f, W / 2 + 0.02f, 0.3f + 1.12f, zc, 0.02f);
                    Det(C.Black).Box(0.03f, 2.25f, 0.04f, W / 2 + 0.03f, 0.3f + 1.12f, zc);
                    Chr(C.Chrome).Box(0.03f, 0.9f, 0.025f, W / 2 + 0.04f, 1.4f, zc - w / 4);
                    Chr(C.Chrome).Box(0.03f, 0.9f, 0.025f, W / 2 + 0.04f, 1.4f, zc + w / 4);
                }
                // Rear: engine grille, window, lights.
                float zr = -zf;
                Gls().Box(W - 0.5f, 0.75f, 0.04f, 0, roof - 0.6f, zr - 0.005f, 0.03f);
                Det(C.Grille).Box(W - 0.6f, 0.5f, 0.04f, 0, 1.1f, zr - 0.01f, 0.02f);
                Det(C.Trim);
                for (int k = 0; k < 5; k++) _b.Box(W - 0.66f, 0.03f, 0.02f, 0, 0.9f + k * 0.1f, zr - 0.03f);
                RearLights(W, zr, 1.75f, true);
                Bumper(W - 0.02f, zr - 0.05f, yb + 0.2f, 0.3f, C.Trim, yb + 0.5f);
                Tail().Box(0.6f, 0.05f, 0.03f, 0, roof - 0.12f, zr - 0.01f);
                // Front lights, bumper, mirrors on arms.
                Sides(side =>
                {
                    Chr(C.Chrome).Box(0.5f, 0.24f, 0.04f, side * (W / 2 - 0.35f), 0.82f, zf + 0.015f, 0.03f);
                    Head().Box(0.2f, 0.17f, 0.05f, side * (W / 2 - 0.25f), 0.82f, zf + 0.03f, 0.04f);
                    Head().Box(0.16f, 0.15f, 0.05f, side * (W / 2 - 0.48f), 0.82f, zf + 0.03f, 0.04f);
                    Lmp(C.Amber).Box(0.12f, 0.1f, 0.05f, side * (W / 2 - 0.1f), 1.02f, zf + 0.02f, 0.02f);
                });
                Bumper(W - 0.02f, zf + 0.05f, yb + 0.2f, 0.32f, C.Trim, yb + 0.22f);
                _b.MirrorX(() =>
                {
                    Det(C.Black).Strut(P3(W / 2 - 0.05f, roof - 0.35f, zf - 0.1f), P3(W / 2 + 0.25f, roof - 0.45f, zf + 0.35f), 0.04f, 0.04f);
                    Det(C.Black).Box(0.08f, 0.42f, 0.22f, W / 2 + 0.28f, roof - 0.75f, zf + 0.37f, 0.03f);
                });
                // Roof AC pods and side indicators.
                Det(VehiclePalette.Grey(0.85f)).Box(1.5f, 0.28f, 2.6f, 0, roof + 0.15f, -1.2f, 0.1f);
                Det(VehiclePalette.Grey(0.6f)).Box(1.1f, 0.03f, 2.0f, 0, roof + 0.3f, -1.2f);
                Det(VehiclePalette.Grey(0.85f)).Box(1.0f, 0.12f, 0.9f, 0, roof + 0.08f, 2.4f, 0.05f);
                Lmp(C.Amber);
                _b.MirrorX(() =>
                {
                    foreach (var z in new[] { zf - 0.4f, 0f, -zf + 0.4f }) _b.Box(0.02f, 0.06f, 0.12f, W / 2 + 0.01f, yb + 0.32f, z);
                });
                Decal(LiveryTextures.Bus, W / 2 + 0.012f, 2.8f, 0.56f, 0.8f, 0.95f);
                Det(VehiclePalette.Hex("#12a3b5"));
                Sides(side => _b.Box(0.012f, 0.1f, L - 0.3f, side * (W / 2 + 0.004f), 1.19f, 0f));
                Det(VehiclePalette.Hex("#8bd13f"));
                Sides(side => _b.Box(0.012f, 0.035f, L - 0.3f, side * (W / 2 + 0.004f), 1.115f, 0f));
            }

            void Ladder()
            {
                // Base section with turntable.
                var b = new MeshKit();
                b.C(MeshKit.Detail, VehiclePalette.Grey(0.3f)).Cyl(0.62f, 0.18f, 'y', 0, -0.18f, 0, 20);
                b.C(MeshKit.Paint, C.FireRed).Box(1.0f, 0.4f, 1.0f, 0, 0.05f, 0.1f, 0.06f);
                b.C(MeshKit.Chrome, C.Chrome).Cyl(0.12f, 1.1f, 'x', 0, 0.12f, 0.25f, 10);
                LadderSection(b, 0.45f, LadderBaseLength, 0.3f, 0.25f);
                _t.ladderBase = b.ToMesh("LadderBase", out _t.ladderBaseChannels);
                for (int i = 0; i < LadderFlyCount; i++)
                {
                    var f = new MeshKit();
                    float half = 0.45f - 0.06f * (i + 1);
                    LadderSection(f, half, LadderFlyLength, 0.3f - 0.04f * (i + 1), 0.0f);
                    if (i == LadderFlyCount - 1)
                    {
                        f.C(MeshKit.Paint, C.FireRed).Box(half * 2 + 0.12f, 0.14f, 0.12f, 0, 0.14f, LadderFlyLength - 0.04f, 0.03f);
                        f.C(MeshKit.Detail, C.White).Box(half * 2 + 0.13f, 0.04f, 0.13f, 0, 0.14f, LadderFlyLength - 0.04f);
                    }
                    _t.ladderFlies.Add(f.ToMesh("LadderFly" + (i + 1), out var ch));
                    _t.ladderFlyChannels.Add(ch);
                }
            }

            static void LadderSection(MeshKit g, float half, float len, float railH, float z0)
            {
                g.C(MeshKit.Chrome, C.Silver);
                foreach (var side in new[] { -1f, 1f })
                {
                    float x = side * half;
                    g.Box(0.07f, 0.1f, len - z0, x, 0.12f, (len + z0) / 2, 0.015f);
                    g.Box(0.05f, 0.05f, len - z0 - 0.2f, x, 0.12f + railH + 0.1f, (len + z0) / 2 + 0.05f, 0.012f);
                    int posts = Mathf.Max(2, Mathf.RoundToInt((len - z0) / 0.8f));
                    for (int k = 0; k <= posts; k++)
                    {
                        float z = z0 + 0.1f + k * ((len - z0 - 0.2f) / posts);
                        g.Box(0.035f, railH, 0.035f, x, 0.12f + railH / 2 + 0.05f, z);
                        if (k < posts) g.Strut(P3(x, 0.14f, z), P3(x, 0.12f + railH + 0.08f, z + (len - z0 - 0.2f) / posts), 0.025f, 0.025f);
                    }
                }
                g.C(MeshKit.Chrome, C.Chrome);
                int rungs = Mathf.FloorToInt((len - z0 - 0.2f) / 0.37f);
                for (int k = 0; k <= rungs; k++) g.Cyl(0.022f, half * 2 - 0.04f, 'x', 0, 0.12f, z0 + 0.1f + k * 0.37f, 6);
            }
        }
    }
}
