using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using RescueCity.Core;
using RescueCity.Progression;
using RescueCity.World;
using UnityEngine;

namespace RescueCity.Contracts.Stubs
{
    /// <summary>City data + signal timing without any visuals. Real World stream replaces it.</summary>
    public class StubWorldQuery : IWorldQuery
    {
        public readonly SignalCycle Signals = new SignalCycle();
        public City City { get; }

        public StubWorldQuery(int seed) => City = CityGen.Generate(seed);

        public float GroundHeight(float x, float z) => 0f;
        public bool IsOnRoad(float x, float z) => CityGen.IsOnRoad(x, z);
        public SignalColor Signal(SignalAxis axis) => (SignalColor)Signals.State(axis == SignalAxis.EastWest);
        public Pose StationEntrance(Role role) => WorldMath.SpotToPose(City.StationFor(role).entrance);
        public Pose StationVehicleSpot(Role role) => WorldMath.SpotToPose(City.StationFor(role).vehicle);
        public bool PedestrianNavMeshReady => false;
    }

    /// <summary>Prints HUD calls to the console (rate-limited for per-frame calls).</summary>
    public class LogHud : IHud
    {
        string _lastObjective;
        public void SetVisible(bool visible) { }

        public void SetObjective(ObjectiveInfo? info)
        {
            string s = info.HasValue ? $"{info.Value.title}: {info.Value.text}" : null;
            if (s == _lastObjective) return;
            _lastObjective = s;
            if (s != null) Debug.Log($"[HUD] Objective: {s}");
        }

        public void SetPrompt(string text, string actionName = "Interact") { }
        public void SetVehicle(VehicleHudInfo info) { }
        public void SetDispatch(DispatchCard? card) { }
        public void SetRole(Role role, string rankTitle, float rankProgress, int policeLevel, int fireLevel, int medicLevel) { }
        public void SetClock(float hours, bool raining) { }
        public void Toast(string text, ToastKind kind = ToastKind.Info, float seconds = 3.5f) => Debug.Log($"[HUD] Toast ({kind}): {text}");
        public void Banner(string big, string sub, bool fail = false, float seconds = 3.2f) => Debug.Log($"[HUD] Banner: {big} – {sub}");
    }

    /// <summary>Answers every dialog with its first choice on the next frame. Useful for tests and Dev scenes.</summary>
    public class AutoDialog : IDialog
    {
        public bool IsOpen { get; private set; }

        public async Task<int> Show(string speaker, string text, IReadOnlyList<string> choices)
        {
            IsOpen = true;
            Debug.Log($"[Dialog] {speaker}: {text} -> {(choices.Count > 0 ? choices[0] : "")}");
            await Task.Yield();
            IsOpen = false;
            return 0;
        }
    }

    public class InMemorySaveService : ISaveService
    {
        readonly Dictionary<int, SaveSlotInfo> _slots = new Dictionary<int, SaveSlotInfo>();

        public Task<SaveSlotInfo> Load(int slot) => Task.FromResult(_slots.TryGetValue(slot, out var s) ? s : null);

        public Task Save(int slot, ProgressData data)
        {
            _slots[slot] = new SaveSlotInfo { slot = slot, savedAt = DateTime.Now, data = JsonUtility.FromJson<ProgressData>(JsonUtility.ToJson(data)) };
            return Task.CompletedTask;
        }

        public Task Delete(int slot)
        {
            _slots.Remove(slot);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<SaveSlotInfo>> List()
        {
            IReadOnlyList<SaveSlotInfo> list = Enumerable.Range(0, SaveConstants.SlotCount).Select(i => _slots.TryGetValue(i, out var s) ? s : null).ToList();
            return Task.FromResult(list);
        }
    }

    public class InMemorySettingsService : ISettingsService
    {
        public GameSettings Current { get; private set; } = new GameSettings();
        public event Action<GameSettings> Changed;

        public void Apply(GameSettings settings)
        {
            Current = settings;
            Changed?.Invoke(settings);
        }
    }

    /// <summary>Fully working, non-visual interaction registry (the Player stream may replace or keep it).</summary>
    public class SimpleInteractionRegistry : IInteractionRegistry
    {
        readonly List<IInteractable> _items = new List<IInteractable>();

        public void Register(IInteractable item)
        {
            if (!_items.Contains(item)) _items.Add(item);
        }

        public void Unregister(IInteractable item) => _items.Remove(item);

        public IInteractable FindBest(Vector3 position, bool inVehicle)
        {
            IInteractable best = null;
            float bestScore = float.PositiveInfinity;
            foreach (var i in _items)
            {
                if (i.UsableInVehicle != inVehicle || !i.CanUse) continue;
                var p = i.Position;
                float d = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(position.x, position.z));
                if (d > i.Radius) continue;
                float score = d - i.Priority * 100f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = i;
                }
            }
            return best;
        }
    }

    /// <summary>Non-visual marker list; the Missions stream replaces it with beams/rings/minimap icons.</summary>
    public class SimpleMarkerService : IMarkerService
    {
        sealed class Marker : IMarker
        {
            public MarkerSpec Spec { get; set; }
            public Vector3 Position => Spec.follow ? Spec.follow.position : Spec.position;
        }

        readonly List<IMarker> _markers = new List<IMarker>();
        public IReadOnlyList<IMarker> All => _markers;

        public IMarker Add(MarkerSpec spec)
        {
            var m = new Marker { Spec = spec };
            _markers.Add(m);
            return m;
        }

        public void Remove(IMarker marker)
        {
            if (marker != null) _markers.Remove(marker);
        }

        public IMarker GpsTarget => _markers.LastOrDefault(m => m.Spec.gps && m.Spec.style != MarkerStyle.Area);
    }

    /// <summary>Registers every stub first so any stream can run in isolation.</summary>
    public sealed class StubInstaller : IGameInstaller
    {
        [UnityEngine.Scripting.Preserve]
        public StubInstaller() { }

        public int Order => -1000;

        public void Install(GameContext context)
        {
            var world = new StubWorldQuery(context.CitySeed);
            GameServices.Register<IWorldQuery>(world);
            GameServices.Register<IHud>(new LogHud());
            GameServices.Register<IDialog>(new AutoDialog());
            GameServices.Register<ISaveService>(new InMemorySaveService());
            GameServices.Register<ISettingsService>(new InMemorySettingsService());
            GameServices.Register<IInteractionRegistry>(new SimpleInteractionRegistry());
            GameServices.Register<IMarkerService>(new SimpleMarkerService());
            var ticker = new GameObject("StubSignalTicker").AddComponent<StubSignalTicker>();
            ticker.transform.SetParent(context.Root, false);
            ticker.world = world;
        }
    }

    /// <summary>Advances the stub signal cycle while the stub world is the active one.</summary>
    public sealed class StubSignalTicker : MonoBehaviour
    {
        public StubWorldQuery world;

        void Update()
        {
            if (GameServices.TryGet<IWorldQuery>(out var w) && ReferenceEquals(w, world)) world.Signals.Update(Time.deltaTime);
        }
    }
}
