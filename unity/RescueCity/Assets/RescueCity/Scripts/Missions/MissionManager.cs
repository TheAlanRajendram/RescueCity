using System;
using System.Collections.Generic;
using RescueCity.Bootstrap;
using RescueCity.Contracts;
using RescueCity.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RescueCity.Missions
{
    public sealed class DispatchCallSpec
    {
        public string title;
        public string body;
        public Role role;
        public Func<MissionDef<MissionRuntime>> create;
    }

    public sealed class StoryMissionSpec
    {
        public string id;
        public string title;
        public Role role;
        public string description;
        public Func<MissionDef<MissionRuntime>> create;
    }

    /// <summary>Cleanup tracker owned by a single mission run.</summary>
    public sealed class MissionScope
    {
        readonly List<Action> _cleanup = new List<Action>();

        public void Add(Action action)
        {
            if (action != null) _cleanup.Add(action);
        }

        public IMarker AddMarker(MarkerSpec spec)
        {
            var m = GameServices.Get<IMarkerService>().Add(spec);
            Add(() => GameServices.Get<IMarkerService>()?.Remove(m));
            return m;
        }

        public void AddInteractable(IInteractable item)
        {
            var reg = GameServices.Get<IInteractionRegistry>();
            reg.Register(item);
            Add(() => reg.Unregister(item));
        }

        public void DisposeAll()
        {
            for (int i = _cleanup.Count - 1; i >= 0; i--)
            {
                try { _cleanup[i](); }
                catch (Exception e) { Debug.LogException(e); }
            }
            _cleanup.Clear();
        }
    }

    /// <summary>Context passed into MissionRunner steps.</summary>
    public sealed class MissionRuntime
    {
        public readonly MissionScope Scope = new MissionScope();
        public readonly MissionManager Manager;
        public string ExtraText;
        public float? MeterValue;
        public Color MeterColor = new Color(1f, 0.77f, 0.19f);

        public MissionRuntime(MissionManager manager) => Manager = manager;

        public void SetHud(string extra, float? meter = null, Color? color = null)
        {
            ExtraText = extra;
            MeterValue = meter;
            if (color.HasValue) MeterColor = color.Value;
        }

        public void ClearHud()
        {
            ExtraText = null;
            MeterValue = null;
            VehicleHudFeeder.Tools = null;
            VehicleHudFeeder.Radar = null;
        }
    }

    /// <summary>
    /// Runs one mission at a time, drives the dispatch radio (Y/N), retry (R), station doors,
    /// rewards/XP/banners, and story progression.
    /// </summary>
    public sealed class MissionManager : MonoBehaviour
    {
        readonly Dictionary<Role, List<Func<DispatchCallSpec>>> _callGens = new Dictionary<Role, List<Func<DispatchCallSpec>>>
        {
            [Role.Police] = new List<Func<DispatchCallSpec>>(),
            [Role.Fire] = new List<Func<DispatchCallSpec>>(),
            [Role.Medic] = new List<Func<DispatchCallSpec>>(),
        };

        readonly List<StoryMissionSpec> _story = new List<StoryMissionSpec>();
        readonly List<IInteractable> _stationItems = new List<IInteractable>();
        readonly Rng _rng = new Rng(12345);

        MissionRunner<MissionRuntime> _runner;
        Func<MissionDef<MissionRuntime>> _lastFactory;
        Func<MissionDef<MissionRuntime>> _retryFactory;
        float _retryTimer;

        DispatchCallSpec _pendingCall;
        float _callLeft;
        const float CallDuration = 20f;
        float _cooldown = 16f;
        IMarker _storyMarker;
        int _shownStoryIdx = -1;

        InputAction _accept, _decline, _retry;
        bool _stationsBuilt;

        public static MissionManager Instance { get; private set; }
        public bool IsActive => _runner != null && _runner.state == MissionState.Running;
        public string ActiveTitle => IsActive ? _runner.def.title : null;
        public IReadOnlyList<StoryMissionSpec> StoryMissions => _story;
        public bool DispatchEnabled { get; set; } = true;

        void Awake()
        {
            Instance = this;
            var asset = Resources.Load<InputActionAsset>("RescueCity/Controls");
            if (asset)
            {
                var map = asset.FindActionMap("Gameplay", false);
                _accept = map?.FindAction("Accept", false);
                _decline = map?.FindAction("Decline", false);
                _retry = map?.FindAction("Retry", false);
            }
        }

        public void RegisterCall(Role role, Func<DispatchCallSpec> generator)
        {
            if (generator != null) _callGens[role].Add(generator);
        }

        public void RegisterStory(StoryMissionSpec spec)
        {
            if (spec != null && !_story.Exists(s => s.id == spec.id)) _story.Add(spec);
            _shownStoryIdx = -1;
        }

        public void StartMission(Func<MissionDef<MissionRuntime>> factory)
        {
            Abort();
            _retryFactory = null;
            _pendingCall = null;
            if (GameServices.TryGet<IHud>(out var hud)) hud.SetDispatch(null);

            _lastFactory = factory;
            var def = factory();
            if (GameServices.TryGet<ICharacterRoster>(out var roster) && roster.ActiveRole != def.role)
                roster.SwitchTo(def.role, true);
            var rt = new MissionRuntime(this);
            _runner = new MissionRunner<MissionRuntime>(def, rt);
            GameEvents.RaiseMissionStarted(def.title, def.role);
            hud?.Banner(def.title, def.story ? "Story mission" : "Emergency call", false, 2.6f);
            GameEvents.RaiseSound(UiSound.Open);
        }

        public void Abort()
        {
            if (_runner != null)
            {
                _runner.ctx.ClearHud();
                _runner.Abort();
                _runner.ctx.Scope.DisposeAll();
                _runner = null;
            }
            if (GameServices.TryGet<IHud>(out var hud)) hud.SetObjective(null);
        }

        void Update()
        {
            if (!GameServices.TryGet<IGameState>(out var gs) || gs.Mode != GameMode.Play) return;
            if (!_stationsBuilt) BuildStations();

            UpdateStoryMarker(gs);
            float dt = Time.deltaTime;

            if (_retryFactory != null)
            {
                _retryTimer -= dt;
                if (_retryTimer <= 0f) _retryFactory = null;
                else if (_retry != null && _retry.WasPressedThisFrame())
                {
                    StartMission(_retryFactory);
                    return;
                }
            }

            if (_runner != null)
            {
                UpdateActiveMission(dt, gs);
                return;
            }

            if (DispatchEnabled) UpdateDispatch(dt);
        }

        void UpdateActiveMission(float dt, IGameState gs)
        {
            _runner.Update(dt);
            var hud = GameServices.TryGet<IHud>(out var h) ? h : null;

            if (_runner.state == MissionState.Running)
            {
                string extra = _runner.ctx.ExtraText;
                if (string.IsNullOrEmpty(extra) && GameServices.TryGet<IMarkerService>(out var ms) && ms.GpsTarget != null && GameServices.TryGet<IPlayer>(out var pl))
                {
                    var tp = ms.GpsTarget.Position;
                    float dist = Vector2.Distance(new Vector2(pl.Position.x, pl.Position.z), new Vector2(tp.x, tp.z));
                    if (dist > 5f) extra = $"Follow the purple line on the map ({Mathf.RoundToInt(dist)} m)";
                }
                hud?.SetObjective(new ObjectiveInfo
                {
                    title = _runner.def.title,
                    text = _runner.Objective,
                    extra = extra,
                    timer = _runner.timeLeft,
                    meter = _runner.ctx.MeterValue,
                    meterColor = _runner.ctx.MeterColor,
                });
                return;
            }

            var finished = _runner;
            finished.ctx.ClearHud();
            finished.ctx.Scope.DisposeAll();
            _runner = null;
            hud?.SetObjective(null);

            if (finished.state == MissionState.Success)
            {
                var def = finished.def;
                int total = def.xp;
                gs.AwardXp(def.role, def.xp, def.title);
                if (def.bonuses != null)
                {
                    foreach (var b in def.bonuses(finished.ctx))
                    {
                        if (b.xp <= 0) continue;
                        total += b.xp;
                        gs.AwardXp(def.role, b.xp, b.reason);
                    }
                }
                gs.Progress.MarkCompleted(def.id);
                if (def.story && gs.Progress.story < _story.Count && _story[gs.Progress.story].id == def.id)
                {
                    gs.Progress.story++;
                    _shownStoryIdx = -1;
                }
                hud?.Banner("MISSION PASSED!", $"+{total} XP", false, 3.5f);
                GameEvents.RaiseSound(UiSound.Success);
                GameEvents.RaiseMissionEnded(def.title, true, "");
                _ = gs.SaveNow();
            }
            else
            {
                hud?.Banner("MISSION FAILED", $"{finished.failReason} • Press R to try again", true, 4.5f);
                GameEvents.RaiseSound(UiSound.Fail);
                GameEvents.RaiseMissionEnded(finished.def.title, false, finished.failReason);
                _retryFactory = _lastFactory;
                _retryTimer = 14f;
            }
        }

        void UpdateDispatch(float dt)
        {
            var hud = GameServices.TryGet<IHud>(out var h) ? h : null;
            if (_pendingCall != null)
            {
                _callLeft -= dt;
                hud?.SetDispatch(new DispatchCard
                {
                    title = _pendingCall.title,
                    body = _pendingCall.body,
                    role = _pendingCall.role,
                    timeLeft = Mathf.Max(0f, _callLeft),
                    total = CallDuration,
                });
                if (_accept != null && _accept.WasPressedThisFrame())
                {
                    var call = _pendingCall;
                    _pendingCall = null;
                    hud?.SetDispatch(null);
                    StartMission(call.create);
                    _cooldown = 24f;
                    return;
                }
                if ((_decline != null && _decline.WasPressedThisFrame()) || _callLeft <= 0f)
                {
                    _pendingCall = null;
                    hud?.SetDispatch(null);
                    _cooldown = _rng.Range(20f, 35f);
                }
                return;
            }

            _cooldown -= dt;
            if (_cooldown > 0f) return;

            Role preferred = GameServices.TryGet<IPlayer>(out var p) ? p.Role : Role.Police;
            var allRoles = new[] { Role.Police, Role.Fire, Role.Medic };
            Role role = _rng.Chance(0.6) ? preferred : _rng.Pick(allRoles);
            var gens = _callGens[role];
            if (gens.Count == 0)
            {
                foreach (var r in allRoles)
                    if (_callGens[r].Count > 0) { gens = _callGens[r]; break; }
            }
            if (gens.Count == 0) { _cooldown = 8f; return; }

            var spec = _rng.Pick(gens)?.Invoke();
            if (spec == null) { _cooldown = 5f; return; }
            _pendingCall = spec;
            _callLeft = CallDuration;
            GameEvents.RaiseSound(UiSound.Radio);
            GameEvents.RaiseRadio(spec.title);
        }

        void BuildStations()
        {
            if (!GameServices.TryGet<IWorldQuery>(out var world) || !GameServices.TryGet<IInteractionRegistry>(out var reg)) return;
            _stationsBuilt = true;
            foreach (Role role in Enum.GetValues(typeof(Role)))
            {
                var st = world.City.StationFor(role);
                var pos = world.StationEntrance(role).position;
                var item = new SimpleInteractable($"Enter {st.name}", () => pos, () => _ = OpenStationAsync(role, st.name), 4.2f, false, 1);
                reg.Register(item);
                _stationItems.Add(item);
            }
        }

        void UpdateStoryMarker(IGameState gs)
        {
            int idx = gs.Progress.story;
            if (idx == _shownStoryIdx) return;
            if (!GameServices.TryGet<IMarkerService>(out var ms) || !GameServices.TryGet<IWorldQuery>(out var world)) return;
            if (_storyMarker != null) { ms.Remove(_storyMarker); _storyMarker = null; }
            if (idx >= 0 && idx < _story.Count)
            {
                var pos = world.StationEntrance(_story[idx].role).position;
                _storyMarker = ms.Add(new MarkerSpec { position = pos, color = new Color(1f, 0.77f, 0.19f), icon = "★", radius = 2.4f, gps = false, style = MarkerStyle.Station });
            }
            _shownStoryIdx = idx;
        }

        async System.Threading.Tasks.Task OpenStationAsync(Role role, string stationName)
        {
            if (!GameServices.TryGet<IDialog>(out var dialog) || !GameServices.TryGet<IGameState>(out var gs)) return;
            var choices = new List<string>();
            var actions = new List<Action>();

            int sIdx = gs.Progress.story;
            if (!IsActive && sIdx >= 0 && sIdx < _story.Count && _story[sIdx].role == role)
            {
                var st = _story[sIdx];
                choices.Add($"Story: {st.title}");
                actions.Add(() => StartMission(st.create));
            }
            string heroName = role == Role.Police ? "Officer Maya (Police)" : role == Role.Fire ? "Firefighter Sam (Fire)" : "EMT Leo (EMT)";
            choices.Add($"Switch to {heroName}");
            actions.Add(() =>
            {
                if (GameServices.TryGet<ICharacterRoster>(out var roster)) roster.SwitchTo(role, true);
                else if (GameServices.TryGet<IPlayer>(out var pl)) pl.SetRole(role);
            });
            choices.Add("Get a fresh vehicle outside");
            actions.Add(() =>
            {
                if (GameServices.TryGet<IVehicleFactory>(out var vf)) vf.RespawnServiceVehicle(role);
                GameEvents.RaiseToast("A fresh vehicle is waiting outside!", ToastKind.Info);
            });
            choices.Add("Save game");
            actions.Add(() =>
            {
                _ = gs.SaveNow();
                GameEvents.RaiseToast("Game saved.", ToastKind.Good);
            });
            choices.Add("Leave");
            actions.Add(() => { });

            int pick = await dialog.Show(stationName, "What would you like to do?", choices);
            if (pick >= 0 && pick < actions.Count) actions[pick]();
        }

        void OnDestroy()
        {
            Abort();
            if (GameServices.TryGet<IInteractionRegistry>(out var reg))
                foreach (var i in _stationItems) reg.Unregister(i);
            _stationItems.Clear();
            if (Instance == this) Instance = null;
        }
    }

    public sealed class MissionsInstaller : IGameInstaller
    {
        [UnityEngine.Scripting.Preserve]
        public MissionsInstaller() { }

        public int Order => 400;

        public void Install(GameContext context)
        {
            GameServices.Register<ISaveService>(new JsonSaveService());
            var markersGo = new GameObject("WorldMarkers");
            markersGo.transform.SetParent(context.Root, false);
            var markers = markersGo.AddComponent<WorldMarkerService>();
            GameServices.Register<IMarkerService>(markers);

            var mgrGo = new GameObject("MissionManager");
            mgrGo.transform.SetParent(context.Root, false);
            mgrGo.AddComponent<MissionManager>();
        }
    }
}
