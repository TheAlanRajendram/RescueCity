using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace RescueCity.Art.EditorTools
{
    /// <summary>
    /// Animator controllers for catalog characters and animals.
    /// Character parameters (shared contract): Speed (float m/s), Grounded (bool), Jump (trigger), InVehicle (bool),
    /// Spray (bool), Wave (trigger). Animals: Speed, Grounded, Jump.
    /// Clips: Quaternius Universal Animation Library (CC0, humanoid) + a generated humanoid Wave clip.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class AnimationLibrary
    {
        public const string Dir = ArtLibrary.Out + "Animation/";
        public const string UalPath = ArtLibrary.ThirdParty + "Quaternius/UniversalAnimationLibrary/UAL1_Standard.fbx";
        public const string CharacterControllerPath = Dir + "Character.controller";

        /// <summary>UAL import: Humanoid, clip names without the "Armature|" prefix, loops on *_Loop clips.</summary>
        public static void SetupUalImporter()
        {
            if (!(AssetImporter.GetAtPath(UalPath) is ModelImporter mi)) return;
            bool changed = false;
            if (mi.animationType != ModelImporterAnimationType.Human)
            {
                mi.animationType = ModelImporterAnimationType.Human;
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                changed = true;
            }
            if (mi.clipAnimations.Length == 0 || changed || mi.clipAnimations[0].keepOriginalOrientation)
            {
                if (changed) { mi.SaveAndReimport(); changed = false; }
                var clips = mi.defaultClipAnimations;
                foreach (var c in clips)
                {
                    c.name = c.name.Replace("Armature|", "");
                    bool loop = c.name.EndsWith("_Loop");
                    c.loopTime = loop;
                    c.lockRootRotation = c.lockRootHeightY = c.lockRootPositionXZ = true;
                    c.keepOriginalOrientation = false;   // UAL's armature faces -Z: base the root on the body orientation
                    c.keepOriginalPositionY = true;
                    c.keepOriginalPositionXZ = false;
                }
                mi.clipAnimations = clips;
                changed = true;
            }
            if (changed) mi.SaveAndReimport();
        }

        static AnimationClip Ual(string name) =>
            AssetDatabase.LoadAllAssetsAtPath(UalPath).OfType<AnimationClip>().FirstOrDefault(c => c.name == name);

        public static RuntimeAnimatorController CharacterController()
        {
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(CharacterControllerPath);
            if (existing) return existing;
            SetupUalImporter();
            Directory.CreateDirectory(Dir);

            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(CharacterControllerPath);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter(new AnimatorControllerParameter { name = "Grounded", type = AnimatorControllerParameterType.Bool, defaultBool = true });
            ctrl.AddParameter("Jump", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("InVehicle", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Spray", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Wave", AnimatorControllerParameterType.Trigger);

            var sm = ctrl.layers[0].stateMachine;
            var tree = new BlendTree { name = "Locomotion", blendType = BlendTreeType.Simple1D, blendParameter = "Speed", useAutomaticThresholds = false };
            AssetDatabase.AddObjectToAsset(tree, ctrl);
            tree.AddChild(Ual("Idle_Loop"), 0f);
            tree.AddChild(Ual("Walk_Loop"), 1.4f);
            tree.AddChild(Ual("Jog_Fwd_Loop"), 3.5f);
            tree.AddChild(Ual("Sprint_Loop"), 6.5f);
            var loco = sm.AddState("Locomotion");
            loco.motion = tree;
            sm.defaultState = loco;

            var jumpStart = sm.AddState("JumpStart");
            jumpStart.motion = Ual("Jump_Start");
            var jumpAir = sm.AddState("JumpAir");
            jumpAir.motion = Ual("Jump_Loop");
            var jumpLand = sm.AddState("JumpLand");
            jumpLand.motion = Ual("Jump_Land");
            var drive = sm.AddState("InVehicle");
            drive.motion = Ual("Driving_Loop");

            var t = sm.AddAnyStateTransition(jumpStart);
            t.AddCondition(AnimatorConditionMode.If, 0, "Jump");
            t.AddCondition(AnimatorConditionMode.IfNot, 0, "InVehicle");
            t.duration = 0.1f;
            t.canTransitionToSelf = false;
            t = jumpStart.AddTransition(jumpAir);
            t.hasExitTime = true; t.exitTime = 0.6f; t.duration = 0.15f;
            t = jumpStart.AddTransition(jumpLand);
            t.AddCondition(AnimatorConditionMode.If, 0, "Grounded"); t.hasExitTime = true; t.exitTime = 0.5f; t.duration = 0.1f;
            t = jumpAir.AddTransition(jumpLand);
            t.AddCondition(AnimatorConditionMode.If, 0, "Grounded"); t.duration = 0.1f;
            t = jumpLand.AddTransition(loco);
            t.hasExitTime = true; t.exitTime = 0.35f; t.duration = 0.2f;
            t = jumpLand.AddTransition(loco);
            t.AddCondition(AnimatorConditionMode.Greater, 0.5f, "Speed"); t.duration = 0.15f;

            t = sm.AddAnyStateTransition(drive);
            t.AddCondition(AnimatorConditionMode.If, 0, "InVehicle");
            t.duration = 0.2f; t.canTransitionToSelf = false;
            t = drive.AddTransition(loco);
            t.AddCondition(AnimatorConditionMode.IfNot, 0, "InVehicle"); t.duration = 0.25f;

            // Arms layer: spraying the hose (both arms forward, holding) and waving (right arm), over any locomotion.
            AddArmLayer(ctrl, "Spray", BuildMask("ArmsMask", true, true), layer =>
            {
                var empty = layer.stateMachine.AddState("Empty");
                layer.stateMachine.defaultState = empty;
                var spray = layer.stateMachine.AddState("Spray");
                spray.motion = Ual("Idle_Torch_Loop");
                var tr = empty.AddTransition(spray); tr.AddCondition(AnimatorConditionMode.If, 0, "Spray"); tr.duration = 0.2f;
                tr = spray.AddTransition(empty); tr.AddCondition(AnimatorConditionMode.IfNot, 0, "Spray"); tr.duration = 0.25f;
            });
            AddArmLayer(ctrl, "Wave", BuildMask("RightArmMask", false, true), layer =>
            {
                var empty = layer.stateMachine.AddState("Empty");
                layer.stateMachine.defaultState = empty;
                var wave = layer.stateMachine.AddState("Wave");
                wave.motion = WaveClip();
                var tr = empty.AddTransition(wave); tr.AddCondition(AnimatorConditionMode.If, 0, "Wave"); tr.duration = 0.15f;
                tr = wave.AddTransition(empty); tr.hasExitTime = true; tr.exitTime = 0.9f; tr.duration = 0.2f;
            });
            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            return ctrl;
        }

        static void AddArmLayer(AnimatorController ctrl, string name, AvatarMask mask, System.Action<AnimatorControllerLayer> fill)
        {
            ctrl.AddLayer(name);
            var layers = ctrl.layers;
            var layer = layers[layers.Length - 1];
            layer.defaultWeight = 1f;
            layer.avatarMask = mask;
            layer.blendingMode = AnimatorLayerBlendingMode.Override;
            fill(layer);
            ctrl.layers = layers;
        }

        static AvatarMask BuildMask(string name, bool left, bool right)
        {
            var path = Dir + name + ".mask";
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(path);
            if (!mask) { mask = new AvatarMask(); AssetDatabase.CreateAsset(mask, path); }
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++) mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, left);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers, left);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, right);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, right);
            EditorUtility.SetDirty(mask);
            return mask;
        }

        /// <summary>A friendly 2 s wave: right arm raised, hand swinging in-out (UAL Standard has no wave clip).</summary>
        static AnimationClip WaveClip()
        {
            var path = Dir + "Wave.anim";
            AssetDatabase.DeleteAsset(path);
            var clip = new AnimationClip { name = "Wave", frameRate = 30 };
            void Curve(string muscle, AnimationCurve c) => AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), muscle), c);
            Curve("Right Arm Down-Up", new AnimationCurve(new Keyframe(0, 0.2f), new Keyframe(0.3f, 1.0f), new Keyframe(1.7f, 1.0f), new Keyframe(2f, 0.2f)));
            Curve("Right Arm Front-Back", AnimationCurve.Constant(0, 2, 0.15f));
            Curve("Right Arm Twist In-Out", AnimationCurve.Constant(0, 2, 0f));
            Curve("Right Forearm Stretch", new AnimationCurve(new Keyframe(0, 0.6f), new Keyframe(0.3f, 0.2f), new Keyframe(1.7f, 0.2f), new Keyframe(2f, 0.6f)));
            Curve("Right Forearm Twist In-Out", AnimationCurve.Constant(0, 2, 0f));
            var swing = new AnimationCurve();
            for (int k = 0; k <= 8; k++) swing.AddKey(0.3f + k * 0.175f, k % 2 == 0 ? -1f : 1f);
            swing.AddKey(0, 0); swing.AddKey(2f, 0);
            Curve("Right Hand In-Out", swing);
            Curve("Right Hand Down-Up", AnimationCurve.Constant(0, 2, 0f));
            AssetDatabase.CreateAsset(clip, path);
            return clip;
        }

        /// <summary>Per-animal controller (Generic clips bound to that model's own hierarchy).</summary>
        public static RuntimeAnimatorController AnimalController(ArtItem item)
        {
            var path = $"{Dir}Animal_{item.Name}.controller";
            AssetDatabase.DeleteAsset(path);
            Directory.CreateDirectory(Dir);
            var all = AssetDatabase.LoadAllAssetsAtPath(item.Source).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview") && !c.name.Contains("|")).ToList();
            AnimationClip C(params string[] names) => names.Select(n => all.FirstOrDefault(c => c.name == n)).FirstOrDefault(c => c);
            if (item.Source.EndsWith(".fbx")) SetFbxLoops(item.Source, "idle", "walk", "run", "fly", "idle_alt", "sit", "sleep");

            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter(new AnimatorControllerParameter { name = "Grounded", type = AnimatorControllerParameterType.Bool, defaultBool = true });
            ctrl.AddParameter("Jump", AnimatorControllerParameterType.Trigger);
            var sm = ctrl.layers[0].stateMachine;
            var tree = new BlendTree { name = "Locomotion", blendType = BlendTreeType.Simple1D, blendParameter = "Speed", useAutomaticThresholds = false };
            AssetDatabase.AddObjectToAsset(tree, ctrl);
            tree.AddChild(C("Idle", "idle"), 0f);
            tree.AddChild(C("Walk", "walk"), 1.0f);
            var fast = C("Gallop", "run", "fly");
            if (fast) tree.AddChild(fast, 3.5f);
            var loco = sm.AddState("Locomotion");
            loco.motion = tree;
            sm.defaultState = loco;
            var jumpClip = C("Gallop_Jump", "Jump_ToIdle", "jump");
            if (jumpClip)
            {
                var jump = sm.AddState("Jump");
                jump.motion = jumpClip;
                var t = sm.AddAnyStateTransition(jump);
                t.AddCondition(AnimatorConditionMode.If, 0, "Jump"); t.duration = 0.1f; t.canTransitionToSelf = false;
                t = jump.AddTransition(loco); t.hasExitTime = true; t.exitTime = 0.9f; t.duration = 0.15f;
            }
            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            return ctrl;
        }

        static void SetFbxLoops(string path, params string[] loops)
        {
            if (!(AssetImporter.GetAtPath(path) is ModelImporter mi)) return;
            var clips = mi.clipAnimations.Length > 0 ? mi.clipAnimations : mi.defaultClipAnimations;
            bool changed = false;
            foreach (var c in clips)
            {
                bool loop = loops.Contains(c.name);
                if (c.loopTime != loop) { c.loopTime = loop; changed = true; }
            }
            if (changed || mi.clipAnimations.Length == 0)
            {
                mi.clipAnimations = clips;
                mi.SaveAndReimport();
            }
        }
    }
}


