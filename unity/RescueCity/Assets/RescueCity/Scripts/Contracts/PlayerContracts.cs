using System;
using RescueCity.Core;
using UnityEngine;

namespace RescueCity.Contracts
{
    /// <summary>The player character. Implemented by the Player stream.</summary>
    public interface IPlayer
    {
        Transform Transform { get; }
        /// <summary>Position of the player or of the vehicle they are driving.</summary>
        Vector3 Position { get; }
        /// <summary>Radians around +Y; forward = (sin h, 0, cos h).</summary>
        float Heading { get; }
        Role Role { get; }
        IVehicle Vehicle { get; }
        bool InVehicle { get; }
        /// <summary>When true the player ignores movement input (dialogs, cutscenes, ladder control).</summary>
        bool InputLocked { get; set; }

        void SetRole(Role role);
        bool EnterVehicle(IVehicle vehicle);
        bool ExitVehicle();
        void Teleport(Vector3 position, float heading);

        /// <summary>Limits how far the player may walk from an anchor (fire hose); null clears it.</summary>
        void SetLeash(Vector3? anchor, float length);
    }

    /// <summary>Something the player can use with the interact key ("Press E to ...").</summary>
    public interface IInteractable
    {
        Vector3 Position { get; }
        float Radius { get; }
        string Label { get; }
        /// <summary>True if usable from inside a vehicle, false if only on foot.</summary>
        bool UsableInVehicle { get; }
        /// <summary>Higher wins when several are in range.</summary>
        int Priority { get; }
        bool CanUse { get; }
        void Use();
    }

    /// <summary>Registry of the 3 distinct playable heroes (Police Officer, Firefighter, EMT).</summary>
    public interface ICharacterRoster
    {
        Role ActiveRole { get; }
        IPlayer GetCharacter(Role role);
        /// <summary>Switches control and camera to that hero; optionally brings their service vehicle next to them.</summary>
        bool SwitchTo(Role role, bool bringVehicle = true);
        event Action<Role, IPlayer> ActiveChanged;
    }

    /// <summary>Registry of interactables. Implemented by the Player stream (stub available).</summary>
    public interface IInteractionRegistry
    {
        void Register(IInteractable item);
        void Unregister(IInteractable item);
        IInteractable FindBest(Vector3 position, bool inVehicle);
    }

    /// <summary>Convenience interactable built from delegates (missions use this a lot).</summary>
    public sealed class SimpleInteractable : IInteractable
    {
        readonly Func<Vector3> _position;
        readonly Func<bool> _canUse;
        readonly Action _use;

        public SimpleInteractable(string label, Func<Vector3> position, Action use, float radius = 2.5f, bool inVehicle = false, int priority = 0, Func<bool> canUse = null)
        {
            Label = label;
            _position = position;
            _use = use;
            Radius = radius;
            UsableInVehicle = inVehicle;
            Priority = priority;
            _canUse = canUse;
        }

        public Vector3 Position => _position();
        public float Radius { get; }
        public string Label { get; set; }
        public bool UsableInVehicle { get; }
        public int Priority { get; }
        public bool CanUse => _canUse?.Invoke() ?? true;
        public void Use() => _use();
    }
}
