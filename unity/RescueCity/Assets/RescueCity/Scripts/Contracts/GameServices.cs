using System;
using System.Collections.Generic;
using UnityEngine;

namespace RescueCity.Contracts
{
    /// <summary>
    /// Minimal service registry. Systems register their implementation of a contract interface;
    /// consumers look it up. Stubs are registered first and replaced by real systems.
    /// </summary>
    public static class GameServices
    {
        static readonly Dictionary<Type, object> Services = new Dictionary<Type, object>();

        public static event Action<Type> ServiceChanged;

        public static void Register<T>(T service) where T : class
        {
            Services[typeof(T)] = service ?? throw new ArgumentNullException(nameof(service));
            ServiceChanged?.Invoke(typeof(T));
        }

        public static void Unregister<T>(T service) where T : class
        {
            if (Services.TryGetValue(typeof(T), out var current) && ReferenceEquals(current, service))
            {
                Services.Remove(typeof(T));
                ServiceChanged?.Invoke(typeof(T));
            }
        }

        public static T Get<T>() where T : class
        {
            if (Services.TryGetValue(typeof(T), out var s)) return (T)s;
            throw new InvalidOperationException($"Service {typeof(T).Name} is not registered.");
        }

        public static bool TryGet<T>(out T service) where T : class
        {
            if (Services.TryGetValue(typeof(T), out var s))
            {
                service = (T)s;
                return true;
            }
            service = null;
            return false;
        }

        public static bool Has<T>() where T : class => Services.ContainsKey(typeof(T));

        public static void Clear()
        {
            Services.Clear();
            ServiceChanged = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnDomainLoad() => Clear();
    }
}
