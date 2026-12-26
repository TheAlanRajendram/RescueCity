using System.Collections.Generic;
using RescueCity.Contracts;
using RescueCity.Core;
using RescueCity.UI;
using RescueCity.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace RescueCity.Dev.UI
{
    /// <summary>
    /// UI Dev scene only: feeds the HUD with fake data (objective + timer, dispatch card, toasts, markers, a fake player
    /// driving around a block-out of the city) so every element can be seen. F1 dialog, F2 mission passed, F3 failed,
    /// F4 +XP, F5 rank up, F6 toast burst, F7 cycle role.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class UiDemoDriver : MonoBehaviour
    {
        public const string SceneName = "UIDev";
        public static UiDemoDriver Instance { get; private set; }

        FakePlayer _player;
        Transform _cam;
        List<Vector3> _path = new List<Vector3>();
        int _pathIndex;
        float _speed = 13f;
        float _objectiveTimer = 42f;
        float _dispatchTimer = 20f;
        float _toastTimer = 4f;
        float _meter = 0.2f;
        IMarker _objectiveMarker, _areaMarker;
        bool _fedOnce;
        public bool Freeze;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SceneManager.GetActiveScene().name != SceneName) return;
            new GameObject("UiDemoDriver").AddComponent<UiDemoDriver>();
        }

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Start()
        {
            var city = GameServices.TryGet<IWorldQuery>(out var w) ? w.City : CityGen.Generate(2026);
            BuildBlockout(city);
            var go = new GameObject("FakePlayer");
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.transform.SetParent(go.transform, false);
            body.transform.localScale = new Vector3(2f, 1.5f, 4.4f);
            body.transform.localPosition = new Vector3(0, 0.9f, 0);
            body.GetComponent<Renderer>().sharedMaterial = Mat(RoleInfo.Police);
            Destroy(body.GetComponent<Collider>());
            _player = go.AddComponent<FakePlayer>();
            GameServices.Register<IPlayer>(_player);

            // Drive a loop around a few downtown blocks.
            int[] loop = { CityGen.NodeId(4, 5), CityGen.NodeId(7, 5), CityGen.NodeId(7, 8), CityGen.NodeId(4, 8) };
            foreach (var id in loop) _path.Add(new Vector3(city.nodes[id].x - CityGen.LANE_OFFSET, 0, city.nodes[id].z));
            _player.Teleport(_path[0], 0);
            _cam = Camera.main ? Camera.main.transform : null;
        }

        static Material Mat(Color c)
        {
            var sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var m = new Material(sh) { color = c };
            return m;
        }

        void BuildBlockout(City city)
        {
            var root = new GameObject("UiDemoBlockout").transform;
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.SetParent(root);
            ground.transform.localScale = new Vector3(200, 1, 200);
            ground.GetComponent<Renderer>().sharedMaterial = Mat(new Color(0.42f, 0.62f, 0.34f));
            var road = GameObject.CreatePrimitive(PrimitiveType.Plane);
            road.transform.SetParent(root);
            road.transform.position = new Vector3(0, 0.02f, 0);
            road.transform.localScale = new Vector3((CityGen.CITY_MAX - CityGen.CITY_MIN) / 10f, 1, (CityGen.CITY_MAX - CityGen.CITY_MIN) / 10f);
            road.GetComponent<Renderer>().sharedMaterial = Mat(new Color(0.28f, 0.3f, 0.36f));
            var walk = Mat(new Color(0.82f, 0.8f, 0.76f));
            var mats = new Dictionary<BuildingKind, Material>();
            foreach (var b in city.blocks)
            {
                var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                c.transform.SetParent(root);
                c.transform.position = new Vector3(b.cx, 0.1f, b.cz);
                c.transform.localScale = new Vector3(CityGen.BLOCK, 0.2f, CityGen.BLOCK);
                c.GetComponent<Renderer>().sharedMaterial = walk;
            }
            foreach (var bd in city.buildings)
            {
                if (!mats.TryGetValue(bd.kind, out var m)) mats[bd.kind] = m = Mat(CityMapRenderer.BuildingColor(bd.kind));
                var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                c.transform.SetParent(root);
                c.transform.position = new Vector3(bd.x, bd.h / 2f, bd.z);
                c.transform.localScale = new Vector3(bd.w, bd.h, bd.d);
                c.GetComponent<Renderer>().sharedMaterial = m;
                Destroy(c.GetComponent<Collider>());
            }
        }

        static IHud Hud => GameServices.Get<IHud>();
        static IGameState State => GameServices.TryGet<IGameState>(out var s) ? s : null;

        void Update()
        {
            var st = State;
            float dt = Time.deltaTime;
            if (_player != null && !Freeze) MovePlayer(dt);
            FollowCamera();
            if (st == null || st.Mode == GameMode.Title || st.Mode == GameMode.Loading) return;
            if (!_fedOnce) FirstFeed();

            if (!Freeze)
            {
                _objectiveTimer -= dt;
                if (_objectiveTimer < 0) _objectiveTimer = 42f;
                _meter = Mathf.Repeat(_meter + dt * 0.05f, 1f);
                _dispatchTimer -= dt;
                if (_dispatchTimer < -6f) _dispatchTimer = 20f;
                _toastTimer -= dt;
                if (_toastTimer < 0)
                {
                    _toastTimer = 7f;
                    Hud.Toast("Speeder spotted on Maple Street!", ToastKind.Info);
                }
            }
            FeedObjective();
            FeedDispatch();
            Hud.SetVehicle(new VehicleHudInfo { inVehicle = true, speedKmh = _speed * 3.6f, sirenOn = Time.time % 6f < 3f, tools = new[] { "Spikes ×2", "Radar" }, radar = "Radar: 72 km/h (limit 50)" });
            Hud.SetPrompt("Talk to the driver", "Interact");

            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.f1Key.wasPressedThisFrame) ShowDialogDemo();
            if (kb.f2Key.wasPressedThisFrame) Hud.Banner("MISSION PASSED", "+120 XP – Speeder stopped safely");
            if (kb.f3Key.wasPressedThisFrame) Hud.Banner("MISSION FAILED", "The speeder got away. Press R to retry", true);
            if (kb.f4Key.wasPressedThisFrame) st.AwardXp(_player.Role, 40, "Helped a citizen");
            if (kb.f5Key.wasPressedThisFrame) st.AwardXp(_player.Role, 400, "Story mission");
            if (kb.f6Key.wasPressedThisFrame) ToastBurst();
            if (kb.f7Key.wasPressedThisFrame)
            {
                _player.SetRole((Role)(((int)_player.Role + 1) % 3));
                GameEvents.RaiseRoleChanged(_player.Role);
            }
        }

        void FirstFeed()
        {
            _fedOnce = true;
            var ms = GameServices.Get<IMarkerService>();
            var city = GameServices.Get<IWorldQuery>().City;
            var n = city.nodes[CityGen.NodeId(6, 7)];
            _objectiveMarker = ms.Add(new MarkerSpec { position = new Vector3(n.x + 30, 0, n.z), icon = "!", gps = true });
            _areaMarker = ms.Add(new MarkerSpec { position = new Vector3(city.nodes[CityGen.NodeId(5, 6)].x + 40, 0, city.nodes[CityGen.NodeId(5, 6)].z + 30), radius = 30, style = MarkerStyle.Area, color = new Color(1f, 0.35f, 0.2f), gps = false });
            Hud.Toast("Welcome to Rescue City!", ToastKind.Good);
        }

        void FeedObjective()
        {
            Hud.SetObjective(new ObjectiveInfo
            {
                title = "Stop the Speeder",
                text = "Catch the <b>red sports car</b> before it leaves the city!",
                extra = "Use your siren so cars make way.",
                timer = _objectiveTimer,
                meter = _meter,
                meterColor = RoleInfo.Hex("#3ddc84"),
            });
        }

        void FeedDispatch()
        {
            if (_dispatchTimer > 0)
                Hud.SetDispatch(new DispatchCard { title = "Cat stuck in a tree", body = "A kitten is stuck high up on Oak Street & 5th Avenue. Bring the ladder!", role = Role.Fire, timeLeft = _dispatchTimer, total = 20f });
            else Hud.SetDispatch(null);
        }

        public void ToastBurst()
        {
            Hud.Toast("Siren on – cars are making way", ToastKind.Info);
            Hud.Toast(UiFormat.XpLine(25, "Safe driving"), ToastKind.Good);
            Hud.Toast("Careful! The patient felt that bump", ToastKind.Warn);
        }

        public async void ShowDialogDemo()
        {
            var d = GameServices.Get<IDialog>();
            int i = await d.Show("Driver", "Oh! I'm sorry officer, I didn't see the speed limit sign. Am I in trouble?", new[] { "Please drive slower next time.", "Here is a ticket – stay safe!", "Have a nice day!" });
            Hud.Toast($"You picked answer {i + 1}", ToastKind.Info);
        }

        /// <summary>Sets a stable, screenshot-friendly HUD state.</summary>
        public void Pose()
        {
            Freeze = true;
            _objectiveTimer = 12.4f;
            _meter = 0.62f;
            _dispatchTimer = 14f;
            _speed = 14.5f;
            FeedObjective();
            FeedDispatch();
        }

        void MovePlayer(float dt)
        {
            var target = _path[_pathIndex];
            var pos = _player.transform.position;
            var to = target - pos;
            to.y = 0;
            if (to.magnitude < 2f)
            {
                _pathIndex = (_pathIndex + 1) % _path.Count;
                return;
            }
            float desired = Mathf.Atan2(to.x, to.z);
            float h = Mathf.LerpAngle(_player.Heading * Mathf.Rad2Deg, desired * Mathf.Rad2Deg, 1f - Mathf.Exp(-4f * dt)) * Mathf.Deg2Rad;
            _player.Teleport(pos + new Vector3(Mathf.Sin(h), 0, Mathf.Cos(h)) * _speed * dt, h);
        }

        void FollowCamera()
        {
            if (!_cam || _player == null) return;
            var p = _player.transform.position;
            var back = Quaternion.Euler(0, _player.Heading * Mathf.Rad2Deg, 0) * new Vector3(0, 0, -1);
            var want = p + back * 16f + Vector3.up * 8f;
            _cam.position = Vector3.Lerp(_cam.position, want, 1f - Mathf.Exp(-3f * Mathf.Max(Time.unscaledDeltaTime, 0.001f)));
            _cam.rotation = Quaternion.LookRotation(p + Vector3.up * 1.5f - _cam.position);
        }
    }

    /// <summary>Minimal IPlayer so the minimap has someone to follow.</summary>
    public sealed class FakePlayer : MonoBehaviour, IPlayer
    {
        public Transform Transform => transform;
        public Vector3 Position => transform.position;
        public float Heading { get; private set; }
        public Role Role { get; private set; } = Role.Police;
        public IVehicle Vehicle => null;
        public bool InVehicle => false;
        public bool InputLocked { get; set; }
        public void SetRole(Role role) => Role = role;
        public bool EnterVehicle(IVehicle vehicle) => false;
        public bool ExitVehicle() => false;

        public void Teleport(Vector3 position, float heading)
        {
            transform.SetPositionAndRotation(position, Quaternion.Euler(0, heading * Mathf.Rad2Deg, 0));
            Heading = heading;
        }

        public void SetLeash(Vector3? anchor, float length) { }
    }
}
