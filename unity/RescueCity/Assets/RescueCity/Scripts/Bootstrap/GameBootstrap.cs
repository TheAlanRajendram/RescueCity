using System;
using System.Collections.Generic;
using System.Linq;
using RescueCity.Contracts;
using UnityEngine;

namespace RescueCity.Bootstrap
{
    /// <summary>
    /// Composition root. Runs every IGameInstaller (stubs first, then real systems) and then starts the game.
    /// Lives in the generated Main scene and in every stream's Dev scene.
    /// </summary>
    [DefaultExecutionOrder(-10000)]
    public sealed class GameBootstrap : MonoBehaviour
    {
        [Tooltip("Shared city seed; every stream must use the same city.")]
        public int citySeed = 2026;

        [Tooltip("Dev scenes: only run installers whose type name contains one of these (stubs always run). Empty = all.")]
        public string[] onlyInstallers = Array.Empty<string>();

        public bool devScene;

        [Tooltip("Start a fresh game in this slot when no title screen is installed.")]
        public int autoStartSlot;

        public static GameContext Context { get; private set; }
        public static IReadOnlyList<string> InstalledNames => _installed;
        static readonly List<string> _installed = new List<string>();

        void Awake()
        {
            _installed.Clear();
            Context = new GameContext { Root = transform, CitySeed = citySeed, DevScene = devScene, OnlyInstallers = onlyInstallers ?? Array.Empty<string>() };
            foreach (var installer in DiscoverInstallers(Context.OnlyInstallers))
            {
                try
                {
                    installer.Install(Context);
                    _installed.Add(installer.GetType().Name);
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }

            var state = new GameStateService();
            GameServices.Register<IGameState>(state);
            var ticker = gameObject.AddComponent<GameStateTicker>();
            ticker.state = state;
            gameObject.AddComponent<VehicleHudFeeder>();
        }

        async void Start()
        {
            if (Context.TitleScreenAvailable) GameServices.Get<IGameState>().Mode = GameMode.Title;
            else await GameServices.Get<IGameState>().StartGame(autoStartSlot, true);
        }

        public static List<IGameInstaller> DiscoverInstallers(string[] only)
        {
            var list = new List<IGameInstaller>();
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var name = asm.GetName().Name;
                if (!name.StartsWith("RescueCity", StringComparison.Ordinal) || name.Contains(".Tests")) continue;
                Type[] types;
                try
                {
                    types = asm.GetTypes();
                }
                catch (System.Reflection.ReflectionTypeLoadException e)
                {
                    types = e.Types.Where(t => t != null).ToArray();
                }
                foreach (var t in types)
                {
                    if (t.IsAbstract || t.IsInterface || !typeof(IGameInstaller).IsAssignableFrom(t)) continue;
                    if (t.GetConstructor(Type.EmptyTypes) == null) continue;
                    var inst = (IGameInstaller)Activator.CreateInstance(t);
                    bool allowed = inst.Order <= -1000 || only == null || only.Length == 0 || only.Any(o => t.Name.IndexOf(o, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (allowed) list.Add(inst);
                }
            }
            return list.OrderBy(i => i.Order).ThenBy(i => i.GetType().FullName, StringComparer.Ordinal).ToList();
        }
    }

    /// <summary>Advances game time and play time.</summary>
    public sealed class GameStateTicker : MonoBehaviour
    {
        internal GameStateService state;

        void Update() => state?.Tick(Time.deltaTime);
    }
}
