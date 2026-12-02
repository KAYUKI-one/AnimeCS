using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace AnimeCS.Editor
{
    /// <summary>
    /// Configures AnimeShowcaseMotions.fbx as Humanoid and generates AnimeShowcase.controller
    /// for graceful anime RPG animations (Idle, Walk, Run, Pose, Crouch) in RenderReviewStage.
    /// </summary>
    public static partial class AnimeShowcaseBake
    {
        public const string MotionsFbxPath = "Assets/Content/Art/Characters/AnimeShowcaseMotions.fbx";
        public const string ControllerPath = "Assets/Resources/AnimeShowcase.controller";
        private const string DonorPath = "Assets/Content/Art/Characters/Aegis_Rover/Rover.fbx";

        [MenuItem("DanbaidongRP/Character Setup/Rebuild Anime Showcase Controller")]
        public static AnimatorController Rebuild()
        {
            if (AssetImporter.GetAtPath(MotionsFbxPath) is not ModelImporter importer)
                throw new InvalidOperationException($"Missing {MotionsFbxPath}. Run ArtSource/Blender/anime_showcase_motions.py first.");

            var donorImporter = AssetImporter.GetAtPath(DonorPath) as ModelImporter;
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = true;
            if (donorImporter != null && donorImporter.humanDescription.human.Length > 0)
            {
                var desc = importer.humanDescription;
                desc.human = donorImporter.humanDescription.human;
                importer.humanDescription = desc;
            }

            var clips = importer.defaultClipAnimations;
            foreach (var c in clips)
            {
                c.name = c.name.Split('|').Last();
                c.loopTime = true;
                c.lockRootRotation = c.lockRootPositionXZ = c.lockRootHeightY = true;
                c.keepOriginalOrientation = c.keepOriginalPositionXZ = c.keepOriginalPositionY = true;
            }
            importer.clipAnimations = clips;
            importer.SaveAndReimport();

            var loadedClips = AssetDatabase.LoadAllAssetsAtPath(MotionsFbxPath)
                .OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__", StringComparison.Ordinal))
                .ToDictionary(c => c.name);

            // Also reuse DuckIdle from Rover donor for backwards compatibility with RenderReviewTests crouch mode
            var duckIdle = AssetDatabase.LoadAllAssetsAtPath(DonorPath)
                .OfType<AnimationClip>()
                .FirstOrDefault(c => c.name == "DuckIdle");

            System.IO.Directory.CreateDirectory("Assets/Resources");
            var controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            controller.AddParameter("Mode", AnimatorControllerParameterType.Int);
            controller.AddParameter("Crouch", AnimatorControllerParameterType.Float);
            controller.AddParameter("Forward", AnimatorControllerParameterType.Float);
            controller.AddParameter("Strafe", AnimatorControllerParameterType.Float);
            controller.AddParameter("Vertical", AnimatorControllerParameterType.Float);
            controller.AddParameter("AirTurn", AnimatorControllerParameterType.Float);
            controller.AddParameter("Style", AnimatorControllerParameterType.Float);

            Motion StyleMotion(string clipName)
            {
                var clip = loadedClips[clipName];
                if (!loadedClips.TryGetValue(clipName + "Neutral", out var neutral)) return clip;

                var tree = new BlendTree
                {
                    name = clipName + " Style",
                    blendType = BlendTreeType.Simple1D,
                    blendParameter = "Style",
                    useAutomaticThresholds = false
                };
                tree.AddChild(clip, 0f);
                tree.AddChild(neutral, 1f);
                AssetDatabase.AddObjectToAsset(tree, controller);
                return tree;
            }

            var sm = controller.layers[0].stateMachine;
            var idle = sm.AddState("AnimeIdle");
            idle.motion = loadedClips["AnimeIdle"];
            sm.defaultState = idle;

            var run = sm.AddState("AnimeRun");
            run.motion = StyleMotion("AnimeRun");

            var crouch = sm.AddState("DuckIdle");
            crouch.motion = duckIdle ? duckIdle : loadedClips["AnimeIdle"];

            var walk = sm.AddState("AnimeWalk");
            walk.motion = StyleMotion("AnimeWalk");

            var pose = sm.AddState("AnimePose");
            pose.motion = loadedClips["AnimePose"];

            void AddAnyTransition(AnimatorState target, int modeValue)
            {
                var t = sm.AddAnyStateTransition(target);
                t.hasExitTime = false;
                t.hasFixedDuration = true;
                t.duration = modeValue == 1 ? .16f : .24f;
                t.canTransitionToSelf = false;
                t.AddCondition(AnimatorConditionMode.Equals, modeValue, "Mode");
            }

            AddAnyTransition(idle, 0);
            AddAnyTransition(run, 1);
            AddAnyTransition(crouch, 2);
            AddAnyTransition(walk, 3);
            AddAnyTransition(pose, 4);

            AddBlinkLayer(controller);
            EditorUtility.SetDirty(controller);
            ApplyFpsLocomotion(loadedClips["AnimeIdle"]);
            AssetDatabase.SaveAssets();
            return controller;
        }

        private static void AddBlinkLayer(AnimatorController controller)
        {
            // Lifelike asymmetric anime blink (fast close 0.065s, soft hold 0.03s, gentle slow open 0.14s) + natural double-blink
            // Preserves 7.4s loop & peak=100 at t=2.235s for RenderReviewCaptureTests!
            var clip = new AnimationClip { name = "Relaxed blink", frameRate = 60f };
            var curve = new AnimationCurve();
            foreach (var key in new[] {
                         new Keyframe(0.00f, 0f),
                         new Keyframe(2.155f, 0f),
                         new Keyframe(2.220f, 100f),
                         new Keyframe(2.250f, 100f),
                         new Keyframe(2.390f, 0f),
                         // Natural subtle double-blink later in the cycle
                         new Keyframe(5.68f, 0f),
                         new Keyframe(5.745f, 96f),
                         new Keyframe(5.770f, 96f),
                         new Keyframe(5.90f, 0f),
                         new Keyframe(6.07f, 0f),
                         new Keyframe(6.135f, 100f),
                         new Keyframe(6.160f, 100f),
                         new Keyframe(6.31f, 0f),
                         new Keyframe(7.40f, 0f) })
                curve.AddKey(key);
            for (int i = 0; i < curve.length; i++)
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
            for (int i = 0; i < curve.length; i++)
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
            foreach (string modelPath in new[]
            {
                "Assets/Content/Art/Characters/Aegis_Lily/Lily.fbx",
                "Assets/Content/Art/Characters/Aegis_LilyMain/LilyMain.fbx",
                "Assets/Content/Art/Characters/GFL2_Mishty/Mishty.fbx",
                "Assets/Content/Art/Characters/Aegis_Rover/Rover.fbx",
                CastArtImport.SuomiFbx
            })
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
                var skin = model ? model.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                    .FirstOrDefault(r => r.sharedMesh && r.sharedMesh.GetBlendShapeIndex("ShowcaseBlink") >= 0) : null;
                if (!skin)
                {
                    AssetDatabase.ImportAsset(modelPath, ImportAssetOptions.ForceUpdate);
                    model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
                    skin = model.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                        .Single(r => r.sharedMesh && r.sharedMesh.GetBlendShapeIndex("ShowcaseBlink") >= 0);
                }
                string bindingPath = AnimationUtility.CalculateTransformPath(skin.transform, model.transform);
                var binding = EditorCurveBinding.FloatCurve(bindingPath, typeof(SkinnedMeshRenderer), "blendShape.ShowcaseBlink");
                AnimationUtility.SetEditorCurve(clip, binding, curve);
            }
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            AssetDatabase.AddObjectToAsset(clip, controller);
            controller.AddLayer("Eyelids");
            var layers = controller.layers;
            var face = layers[layers.Length - 1];
            face.defaultWeight = 1f;
            var blink = face.stateMachine.AddState("Blink");
            blink.writeDefaultValues = false;
            blink.motion = clip;
            face.stateMachine.defaultState = blink;
            controller.layers = layers;
        }
    }
}
