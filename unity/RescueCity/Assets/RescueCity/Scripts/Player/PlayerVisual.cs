using System.Collections.Generic;
using RescueCity.Contracts;
using RescueCity.Core;
using UnityEngine;

namespace RescueCity.Player
{
    /// <summary>
    /// The player's look: the catalog character for the current role, or a procedural placeholder.
    /// <para>
    /// Art contract for catalog prefabs (character/police, character/firefighter, character/paramedic): pivot at the feet,
    /// facing +Z, about 1.8 m tall, ideally a Humanoid (Mixamo) rig with an Animator Controller exposing these parameters
    /// (each is optional; missing ones are skipped):
    /// <list type="bullet">
    /// <item><c>Speed</c> float – horizontal speed in m/s (idle 0, walk ~3.4, run ~7.2).</item>
    /// <item><c>Grounded</c> bool – false while jumping / falling.</item>
    /// <item><c>Jump</c> trigger – fired when a jump starts.</item>
    /// <item><c>InVehicle</c> bool – true while driving (the model is hidden, but keep a seated pose for future use).</item>
    /// <item><c>Spray</c> bool – holding the fire hose / using a tool.</item>
    /// <item><c>Wave</c> trigger – friendly greeting when talking to someone.</item>
    /// </list>
    /// Root motion is disabled; the CharacterController moves the player. Colliders on the prefab are disabled.
    /// </para>
    /// </summary>
    public sealed class PlayerVisual : MonoBehaviour
    {
        public static readonly int SpeedParam = Animator.StringToHash("Speed");
        public static readonly int GroundedParam = Animator.StringToHash("Grounded");
        public static readonly int JumpParam = Animator.StringToHash("Jump");
        public static readonly int InVehicleParam = Animator.StringToHash("InVehicle");
        public static readonly int SprayParam = Animator.StringToHash("Spray");
        public static readonly int WaveParam = Animator.StringToHash("Wave");

        readonly HashSet<int> _params = new HashSet<int>();
        GameObject _model;
        Animator _animator;
        ProceduralHumanoid _procedural;
        bool _visible = true;

        public Role Role { get; private set; }
        public GameObject Model => _model;
        public Animator Animator => _animator;
        public ProceduralHumanoid Procedural => _procedural;
        public bool Visible => _visible;

        public static string CatalogKey(Role role) => role switch
        {
            Role.Fire => CatalogKeys.CharacterFirefighter,
            Role.Medic => CatalogKeys.CharacterParamedic,
            _ => CatalogKeys.CharacterPolice,
        };

        public void Build(Role role)
        {
            Role = role;
            if (_model) Destroy(_model);
            _model = null;
            _animator = null;
            _procedural = null;
            _params.Clear();

            var go = PrefabCatalog.Instance.Instantiate(CatalogKey(role), transform.position, transform.rotation, transform);
            if (go)
            {
                go.name = $"Model ({role})";
                foreach (var c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true)) rb.isKinematic = true;
                SetLayer(go.transform, gameObject.layer);
                _animator = go.GetComponentInChildren<Animator>();
                if (_animator)
                {
                    _animator.applyRootMotion = false;
                    if (_animator.runtimeAnimatorController)
                        foreach (var p in _animator.parameters) _params.Add(p.nameHash);
                    if (!_animator.avatar || !_animator.avatar.isHuman)
                        Debug.LogWarning($"[Player] {CatalogKey(role)} has an Animator without a Humanoid avatar; parameters are still driven.");
                }
                _model = go;
            }
            else
            {
                _procedural = ProceduralHumanoid.Build(role, transform);
                _model = _procedural.gameObject;
            }
            ApplyVisible();
        }

        public void SetVisible(bool visible)
        {
            _visible = visible;
            ApplyVisible();
        }

        void ApplyVisible()
        {
            if (!_model) return;
            foreach (var r in _model.GetComponentsInChildren<Renderer>(true)) r.enabled = _visible;
        }

        /// <summary>Per-frame animation update.</summary>
        public void Tick(float speed, bool grounded, bool inVehicle, bool spray, float dt)
        {
            if (_animator)
            {
                SetFloat(SpeedParam, speed);
                SetBool(GroundedParam, grounded);
                SetBool(InVehicleParam, inVehicle);
                SetBool(SprayParam, spray);
            }
            else if (_procedural && _visible)
            {
                _procedural.Animate(speed, grounded, spray, dt);
            }
        }

        public void TriggerJump()
        {
            if (_animator && _params.Contains(JumpParam)) _animator.SetTrigger(JumpParam);
        }

        public void TriggerWave()
        {
            if (_animator && _params.Contains(WaveParam)) _animator.SetTrigger(WaveParam);
            if (_procedural) _procedural.Wave();
        }

        void SetFloat(int id, float v)
        {
            if (_params.Contains(id)) _animator.SetFloat(id, v);
        }

        void SetBool(int id, bool v)
        {
            if (_params.Contains(id)) _animator.SetBool(id, v);
        }

        static void SetLayer(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            for (int i = 0; i < t.childCount; i++) SetLayer(t.GetChild(i), layer);
        }
    }
}
