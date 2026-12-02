using System;
using System.Collections.Generic;
using System.Linq;
using AnimeCS.Content;
using AnimeCS.Play;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AnimeCS.Editor
{
    public static partial class AnimeShowcaseBake
    {
        private const string FpsArt = "Assets/Content/Art/FPS/";
        private const string ThirdPerson = FpsArt + "ThirdPerson/Terraformer/";
        private const string FirstPerson = FpsArt + "FirstPerson/Terraformer/";
        private const string BankPath = "Assets/Resources/FpsPresentationBank.asset";
        private const string GameplayPath = "Assets/Content/Art/Characters/Locomotion.controller";
        private static readonly string[] Directions = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

        [MenuItem("AnimeCS/Bake FPS Presentation")]
        public static void BakeFpsPresentation()
        {
            PrepareHumanoids();
            var clips = new List<AnimationClip>(28);
            var camera = new FpsPresentationBank.CameraTrack[4];
            foreach (CameraGait gait in Enum.GetValues(typeof(CameraGait)))
            {
                var clip = Required<AnimationClip>(FpsArt + "Camera/AFP/" + gait + ".anim");
                clips.Add(clip);
                camera[(int)gait] = CameraKeys(clip);
            }
            var weapon = new FpsPresentationBank.WeaponTrack[5];
            foreach (string name in new[] { "Idle", "Run", "Sprint", "Shoot", "Reload", "ScopeAim" })
            {
                clips.Add(ModelClip(FirstPerson, "Firstperson--" + name));
                var clip = ModelClip(FirstPerson, "Firstperson--" + name + "_Weapon");
                clips.Add(clip);
                if (Enum.TryParse<WeaponMotion>(name, out var motion)) weapon[(int)motion] = WeaponKeys(clip);
            }
            foreach (var direction in Directions) clips.Add(ModelClip(ThirdPerson, "Locomotion--Run_" + direction));
            foreach (var name in new[] { "Idle", "Aim_Mid", "Reload", "Reload_Weapon" })
                clips.Add(ModelClip(ThirdPerson, "Stand--" + name));
            var groups = AudioGroups();
            if (clips.Count != 28 || groups.Sum(g => g.clips.Length) != 28)
                throw new InvalidOperationException("The FPS manifest requires 28 animation clips and 28 audio clips.");

            var bank = AssetDatabase.LoadAssetAtPath<FpsPresentationBank>(BankPath);
            if (!bank)
            {
                bank = ScriptableObject.CreateInstance<FpsPresentationBank>();
                AssetDatabase.CreateAsset(bank, BankPath);
            }
            bank.audioGroups = groups;
            bank.sourceClips = clips.ToArray();
            bank.cameraTracks = camera;
            bank.weaponTracks = weapon;
            bank.slides = BuildSlides(bank);
            ApplyFpsLocomotion(AssetDatabase.LoadAllAssetsAtPath(MotionsFbxPath).OfType<AnimationClip>().Single(c => c.name == "AnimeIdle"));
            EditorUtility.SetDirty(bank);
            AssetDatabase.SaveAssetIfDirty(bank);
        }

        private static T Required<T>(string path) where T : Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException("Missing FPS asset " + path);

        private static AnimationClip ModelClip(string folder, string file) =>
            AssetDatabase.LoadAllAssetsAtPath(folder + file + ".anim.fbx").OfType<AnimationClip>()
                .Single(c => c.name == file.Substring(file.IndexOf("--", StringComparison.Ordinal) + 2));

        private static void PrepareHumanoids()
        {
            var files = Directions.Select(d => "Locomotion--Run_" + d).Concat(new[] { "Stand--Idle", "Stand--Aim_Mid", "Stand--Reload" });
            foreach (var file in files)
            {
                string path = ThirdPerson + file + ".anim.fbx";
                var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                var defs = importer.clipAnimations;
                if (defs.Length == 0) defs = importer.defaultClipAnimations;
                bool changed = importer.animationType != ModelImporterAnimationType.Human || !importer.importAnimation;
                importer.animationType = ModelImporterAnimationType.Human;
                importer.importAnimation = true;
                foreach (var clip in defs)
                {
                    changed |= !clip.loopTime || !clip.lockRootRotation || !clip.lockRootHeightY || !clip.lockRootPositionXZ;
                    clip.loopTime = clip.lockRootRotation = clip.lockRootHeightY = clip.lockRootPositionXZ = true;
                }
                if (changed)
                {
                    importer.clipAnimations = defs;
                    importer.SaveAndReimport();
                }
                var avatar = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().Single();
                if (!avatar.isHuman || !avatar.isValid) throw new InvalidOperationException("Invalid humanoid avatar " + path);
            }
        }

        private static FpsPresentationBank.AudioGroup[] AudioGroups()
        {
            var sets = new FpsPresentationBank.AudioGroup[Enum.GetValues(typeof(FpsCue)).Length];
            void Bind(FpsCue cue, string folder, string name, string ext, int count = 0)
            {
                var clips = new AudioClip[Math.Max(1, count)];
                for (int i = 0; i < clips.Length; i++)
                {
                    string suffix = count == 0 ? "" : "_" + (i + 1).ToString("00");
                    clips[i] = Required<AudioClip>("Assets/Content/Audio/FPS/" + folder + "/" + name + suffix + ext);
                }
                sets[(int)cue].clips = clips;
            }
            Bind(FpsCue.Pistol, "Fire", "shot_pistol", ".wav", 1);
            Bind(FpsCue.SuppressedPistol, "Fire", "shot_pistol_suppressed", ".wav", 2);
            Bind(FpsCue.Rifle, "Fire", "shot_rifle", ".wav", 2);
            Bind(FpsCue.Smg, "Fire", "shot_smg", ".wav", 1);
            Bind(FpsCue.Shotgun, "Fire", "shot_shotgun", ".wav", 1);
            Bind(FpsCue.Sniper, "Fire", "shot_sniper", ".wav", 2);
            Bind(FpsCue.MagOut, "Foley", "mag_out", ".wav");
            Bind(FpsCue.MagIn, "Foley", "mag_in", ".wav");
            Bind(FpsCue.BoltRack, "Foley", "bolt_rack", ".wav");
            Bind(FpsCue.Draw, "Foley", "weapon_draw", ".wav");
            Bind(FpsCue.DryFire, "Foley", "dry_fire", ".wav");
            Bind(FpsCue.Casing, "Impacts", "casing_concrete", ".wav");
            Bind(FpsCue.Impact, "Impacts", "impact_metal", ".ogg", 2);
            Bind(FpsCue.Concrete, "Footsteps", "step_concrete", ".ogg", 3);
            Bind(FpsCue.Stone, "Footsteps", "step_stone", ".ogg", 2);
            Bind(FpsCue.Metal, "Footsteps", "step_metal", ".wav", 3);
            Bind(FpsCue.Wood, "Footsteps", "step_wood", ".ogg", 3);
            return sets;
        }

        private static AnimationCurve[] Curves(AnimationClip clip, string path, string property, int components)
        {
            var result = new AnimationCurve[components];
            var bindings = AnimationUtility.GetCurveBindings(clip);
            for (int i = 0; i < components; i++)
            {
                string key = property + "." + "xyzw"[i];
                var binding = bindings.Single(b => b.path == path && b.propertyName == key);
                result[i] = AnimationUtility.GetEditorCurve(clip, binding);
            }
            return result;
        }

        private static Vector3 VectorAt(AnimationCurve[] c, float t) =>
            new(c[0].Evaluate(t), c[1].Evaluate(t), c[2].Evaluate(t));
        private static Quaternion RotationAt(AnimationCurve[] c, float t) =>
            new Quaternion(c[0].Evaluate(t), c[1].Evaluate(t), c[2].Evaluate(t), c[3].Evaluate(t)).normalized;

        private static Vector3 Signed(Vector3 v) =>
            new(Mathf.DeltaAngle(0f, v.x), Mathf.DeltaAngle(0f, v.y), Mathf.DeltaAngle(0f, v.z));

        private static FpsPresentationBank.CameraTrack CameraKeys(AnimationClip clip)
        {
            var track = new FpsPresentationBank.CameraTrack { seconds = clip.length, rotation = new Vector3[Mathf.RoundToInt(clip.length * 60f) + 1] };
            var curves = Curves(clip, "", "localEulerAnglesRaw", 3);
            var rest = VectorAt(curves, 0f);
            Vector3 center = default;
            int last = track.rotation.Length - 1;
            for (int i = 0; i <= last; i++)
            {
                track.rotation[i] = Signed(VectorAt(curves, clip.length * i / last) - rest);
                if (i < last) center += track.rotation[i];
            }
            center /= last;
            for (int i = 0; i <= last; i++) track.rotation[i] -= center;
            return track;
        }

        private static FpsPresentationBank.WeaponTrack WeaponKeys(AnimationClip clip)
        {
            const string main = "Skeleton/Main", mag = main + "/Magazine", slide = main + "/Slide";
            var bodyPos = Curves(clip, main, "m_LocalPosition", 3);
            var bodyRot = Curves(clip, main, "m_LocalRotation", 4);
            var magPos = Curves(clip, mag, "m_LocalPosition", 3);
            var magRot = Curves(clip, mag, "m_LocalRotation", 4);
            var slidePos = Curves(clip, slide, "m_LocalPosition", 3);
            var p0 = VectorAt(bodyPos, 0f);
            var m0 = VectorAt(magPos, 0f);
            var s0 = VectorAt(slidePos, 0f);
            var r0 = Quaternion.Inverse(RotationAt(bodyRot, 0f));
            var mr0 = Quaternion.Inverse(RotationAt(magRot, 0f));
            var samples = new FpsPresentationBank.WeaponSample[Mathf.RoundToInt(clip.length * clip.frameRate) + 1];
            for (int i = 0; i < samples.Length; i++)
            {
                float time = clip.length * i / (samples.Length - 1);
                samples[i] = new FpsPresentationBank.WeaponSample
                {
                    body = VectorAt(bodyPos, time) - p0,
                    angles = Signed((RotationAt(bodyRot, time) * r0).eulerAngles),
                    magazine = VectorAt(magPos, time) - m0,
                    magazineRotation = RotationAt(magRot, time) * mr0,
                    slide = VectorAt(slidePos, time) - s0
                };
            }
            return new FpsPresentationBank.WeaponTrack { seconds = clip.length, samples = samples };
        }

        [MenuItem("AnimeCS/Bake Third-Person Standing Gait")]
        public static void BakeStandingGait()
        {
            var controller = Required<AnimatorController>(GameplayPath);
            var idle = AssetDatabase.LoadAllAssetsAtPath(MotionsFbxPath).OfType<AnimationClip>().Single(c => c.name == "AnimeIdle");
            ApplyStandingGait(controller, idle);
            AssetDatabase.SaveAssetIfDirty(controller);
        }

        private static void ApplyStandingGait(AnimatorController controller, AnimationClip idle)
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath(GameplayPath);
            var standing = assets.OfType<BlendTree>().Single(t => t.name == "站立移动");
            var existing = assets.OfType<AnimationClip>().ToDictionary(c => c.name);
            var anime = AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(idle)).OfType<AnimationClip>();
            var walk = anime.Single(c => c.name == "AnimeWalk");
            var run = anime.Single(c => c.name == "AnimeRun");
            var sources = Directions.Select(d => ModelClip(ThirdPerson, "Locomotion--Run_" + d)).ToArray();
            var steps = new AnimationClip[Directions.Length];
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                Animator PreviewRig(string name)
                {
                    var model = Required<GameObject>($"Assets/Content/Art/Characters/Aegis_{name}/{name}.fbx");
                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
                    return instance.GetComponentInChildren<Animator>();
                }
                var lily = PreviewRig("Lily");
                using var handler = new HumanPoseHandler(lily.avatar, lily.transform);
                for (int i = 0; i < steps.Length; i++)
                    if (i != 0 && i != 4) steps[i] = BakeSideStep(sources[i], lily, handler);

                var clips = steps.Where(c => c).Concat(new[] { idle, walk, run, sources[4] }).ToArray();
                CheckGaitClearance(lily, clips);
                CheckGaitClearance(PreviewRig("LilyMain"), clips);

                var children = new ChildMotion[1 + Directions.Length * 2];
                children[0] = new ChildMotion { motion = idle, timeScale = 1f };
                for (int i = 0; i < steps.Length; i++)
                {
                    var step = steps[i];
                    if (step && existing.TryGetValue(step.name, out var saved))
                    {
                        EditorUtility.CopySerialized(step, saved);
                        EditorUtility.SetDirty(saved);
                        step = saved;
                    }
                    else if (step) AssetDatabase.AddObjectToAsset(step, controller);

                    float angle = i * Mathf.PI / 4f;
                    Vector2 axis = new(Mathf.Sin(angle), Mathf.Cos(angle));
                    var directionClip = step ? step : sources[i];
                    var slow = i == 0 ? walk : directionClip;
                    var fast = i == 0 ? run : directionClip;
                    // Match the original cadence and align the forward takes' support foot with their neighbours.
                    children[1 + i] = new ChildMotion { motion = slow, position = axis * .51f,
                        timeScale = .58f * slow.length / sources[i].length, cycleOffset = i == 0 ? 56f / 64f : 0f };
                    children[1 + Directions.Length + i] = new ChildMotion { motion = fast, position = axis,
                        timeScale = fast.length / sources[i].length, cycleOffset = i == 0 ? 39f / 64f : 0f };
                }
                standing.blendType = BlendTreeType.FreeformDirectional2D;
                standing.blendParameter = "Strafe";
                standing.blendParameterY = "Forward";
                standing.children = children;
                EditorUtility.SetDirty(standing);
                EditorUtility.SetDirty(controller);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
                foreach (var step in steps)
                    if (step && !AssetDatabase.Contains(step)) Object.DestroyImmediate(step);
            }
        }

        private static AnimationClip BakeSideStep(AnimationClip source, Animator rig, HumanPoseHandler handler)
        {
            const int samples = 32;
            var space = rig.transform;
            var hips = rig.GetBoneTransform(HumanBodyBones.Hips);
            (Transform thigh, Transform knee, Transform ankle, float side)[] legs = {
                (rig.GetBoneTransform(HumanBodyBones.LeftUpperLeg), rig.GetBoneTransform(HumanBodyBones.LeftLowerLeg), rig.GetBoneTransform(HumanBodyBones.LeftFoot), -1f),
                (rig.GetBoneTransform(HumanBodyBones.RightUpperLeg), rig.GetBoneTransform(HumanBodyBones.RightLowerLeg), rig.GetBoneTransform(HumanBodyBones.RightFoot), 1f)
            };
            var bindings = AnimationUtility.GetCurveBindings(source).Where(b => b.type == typeof(Animator) &&
                (b.propertyName.Contains(" Leg ") || b.propertyName.Contains(" Foot "))).ToList();
            var muscles = bindings.Select(b => Array.IndexOf(HumanTrait.MuscleName, b.propertyName)).ToArray();
            foreach (var goal in new[] { "LeftFootT.", "RightFootT." })
                foreach (char axis in "xyz") bindings.Add(EditorCurveBinding.FloatCurve("", typeof(Animator), goal + axis));
            var values = new float[bindings.Count, samples];
            var pose = new HumanPose();
            float scale = rig.humanScale;
            for (int frame = 0; frame < samples; frame++)
            {
                source.SampleAnimation(rig.gameObject, source.length * frame / samples);
                float hipX = space.InverseTransformPoint(hips.position).x;
                var left = space.InverseTransformPoint(legs[0].ankle.position);
                var right = space.InverseTransformPoint(legs[1].ankle.position);
                float leftX = (left.x - hipX) / scale, rightX = (right.x - hipX) / scale;
                float leftLane = FootLane(-leftX), rightLane = FootLane(rightX);
                // Give the lower foot more of its recorded contact travel while the other foot closes or opens.
                float rightSupport = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-.18f, .18f, (left.y - right.y) / scale));
                float correction = .5f * Mathf.Lerp(leftX + leftLane, rightX - rightLane, rightSupport);
                float room = (correction > 0f ? leftLane : rightLane) - .025f;
                float shift = room * (float)Math.Tanh(correction / room);
                foreach (var (thigh, knee, ankle, side) in legs)
                {
                    var target = side < 0f ? left : right;
                    target.x = hipX + (shift + (side < 0f ? -leftLane : rightLane)) * scale;
                    var animatedBend = Vector3.ProjectOnPlane(knee.position - thigh.position, ankle.position - thigh.position);
                    var pole = Vector3.forward + Vector3.right * (side * .12f) + space.InverseTransformDirection(animatedBend).normalized * .18f;
                    PlaceGaitFoot(thigh, knee, ankle, space.TransformPoint(target), space.TransformDirection(pole));

                    // The neutral Humanoid thigh already swings about 30 degrees forward on this rig.
                    var upper = space.InverseTransformDirection(knee.position - thigh.position);
                    float pitch = Mathf.Atan2(upper.z, -upper.y) * Mathf.Rad2Deg;
                    float swing = Mathf.SmoothStep(0f, 1f, (right.y - left.y) * side / (.16f * scale));
                    float reduction = .28f * Mathf.Max(0f, pitch - 30f) * swing;
                    if (reduction <= 0f) continue;

                    var lower = space.InverseTransformDirection(ankle.position - knee.position);
                    float shinPitch = Mathf.Atan2(lower.z, -lower.y) * Mathf.Rad2Deg;
                    float bend = Mathf.Max(0f, Mathf.DeltaAngle(shinPitch, pitch));
                    var footRotation = ankle.rotation;
                    thigh.rotation = Quaternion.AngleAxis(reduction, space.right) * thigh.rotation;
                    knee.rotation = Quaternion.AngleAxis(-Mathf.Min(reduction, bend), space.right) * knee.rotation;
                    ankle.rotation = footRotation;
                }
                handler.GetHumanPose(ref pose);
                for (int i = 0; i < muscles.Length; i++) values[i, frame] = pose.muscles[muscles[i]];
                // Humanoid states with Foot IK enabled consume the clip's body-relative goal tracks.
                for (int axis = 0; axis < 3; axis++)
                {
                    values[muscles.Length + axis, frame] = pose.ikGoalPositions[(int)AvatarIKGoal.LeftFoot][axis];
                    values[muscles.Length + 3 + axis, frame] = pose.ikGoalPositions[(int)AvatarIKGoal.RightFoot][axis];
                }
            }

            var curves = new AnimationCurve[bindings.Count];
            for (int i = 0; i < curves.Length; i++)
            {
                var keys = new Keyframe[samples + 1];
                for (int frame = 0; frame <= samples; frame++)
                {
                    float tangent = (values[i, (frame + 1) % samples] - values[i, (frame + samples - 1) % samples])
                        * samples / (2f * source.length);
                    keys[frame] = new Keyframe(source.length * frame / samples, values[i, frame % samples], tangent, tangent);
                }
                curves[i] = new AnimationCurve(keys);
            }
            var clip = Object.Instantiate(source);
            clip.name = "Side step " + source.name;
            clip.hideFlags = HideFlags.None;
            AnimationUtility.SetEditorCurves(clip, bindings.ToArray(), curves);
            return clip;
        }

        // Half-widths in avatar units. The closed step keeps clearance when adjacent Humanoid poses blend.
        private static float FootLane(float outward) => .193f + .086f * (float)Math.Tanh((outward - .07f) / .22f);

        private static void PlaceGaitFoot(Transform thigh, Transform knee, Transform ankle, Vector3 target, Vector3 pole)
        {
            var upper = knee.position - thigh.position;
            var lower = ankle.position - knee.position;
            var reach = target - thigh.position;
            var axis = reach.normalized;
            float distance = Mathf.Clamp(reach.magnitude, Mathf.Abs(upper.magnitude - lower.magnitude) + .0001f,
                upper.magnitude + lower.magnitude - .0001f);
            float along = (upper.sqrMagnitude - lower.sqrMagnitude + distance * distance) / (2f * distance);
            var bend = Vector3.ProjectOnPlane(pole, axis).normalized;
            var kneeOffset = axis * along + bend * Mathf.Sqrt(Mathf.Max(0f, upper.sqrMagnitude - along * along));
            var footRotation = ankle.rotation;
            thigh.rotation = Quaternion.FromToRotation(upper, kneeOffset) * thigh.rotation;
            var ankleTarget = thigh.position + axis * distance;
            knee.rotation = Quaternion.FromToRotation(ankle.position - knee.position, ankleTarget - knee.position) * knee.rotation;
            ankle.rotation = footRotation;
        }

        private static void CheckGaitClearance(Animator rig, AnimationClip[] clips)
        {
            var left = rig.GetBoneTransform(HumanBodyBones.LeftFoot);
            var right = rig.GetBoneTransform(HumanBodyBones.RightFoot);
            var leftKnee = rig.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            var rightKnee = rig.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            foreach (var clip in clips)
                for (int frame = 0; frame < 64; frame++)
                {
                    clip.SampleAnimation(rig.gameObject, clip.length * frame / 64f);
                    var axis = rig.transform.right;
                    float ankle = Vector3.Dot(right.position - left.position, axis);
                    float knee = Vector3.Dot(rightKnee.position - leftKnee.position, axis);
                    if (ankle < .08f || knee <= 0f)
                        throw new InvalidOperationException($"{rig.name} {clip.name} frame {frame}/64: ankles {ankle:F4} m, knees {knee:F4} m.");
                }
        }

        [MenuItem("AnimeCS/Bake Third-Person Hold")]
        public static void BakeStandingHold()
        {
            var controller = Required<AnimatorController>(GameplayPath);
            var neutral = AssetDatabase.LoadAllAssetsAtPath(MotionsFbxPath).OfType<AnimationClip>().Single(c => c.name == "AnimeIdle");
            ApplyStandingHold(controller, neutral);
            AssetDatabase.SaveAssetIfDirty(controller);
        }

        private static void ApplyStandingHold(AnimatorController controller, AnimationClip neutral)
        {
            var hold = controller.layers.Single(l => l.name == "Upper Body").stateMachine.states.Single(s => s.state.name == "Hold").state;
            var source = ModelClip(ThirdPerson, "Stand--Idle");
            var saved = AssetDatabase.LoadAllAssetsAtPath(GameplayPath).OfType<AnimationClip>().SingleOrDefault(c => c.name == source.name);
            var clip = Object.Instantiate(source);
            try
            {
                clip.name = source.name;
                clip.hideFlags = HideFlags.None;
                // Preserve the rifle arm and hand tracks. A turned, nodding head also projects roll onto the eye line.
                var bindings = AnimationUtility.GetCurveBindings(neutral).Where(b => b.type == typeof(Animator) && b.path.Length == 0 &&
                    (b.propertyName.StartsWith("Spine ", StringComparison.Ordinal) || b.propertyName.StartsWith("Chest ", StringComparison.Ordinal) ||
                     b.propertyName.StartsWith("UpperChest ", StringComparison.Ordinal) || b.propertyName.StartsWith("Neck ", StringComparison.Ordinal) ||
                     b.propertyName.StartsWith("Head ", StringComparison.Ordinal) || b.propertyName.StartsWith("Left Shoulder ", StringComparison.Ordinal) ||
                     b.propertyName.StartsWith("Right Shoulder ", StringComparison.Ordinal))).ToArray();
                var curves = new AnimationCurve[bindings.Length];
                int count = Mathf.Max(2, Mathf.RoundToInt(source.length * source.frameRate));
                float step = source.length / count;
                for (int i = 0; i < bindings.Length; i++)
                {
                    var reference = AnimationUtility.GetEditorCurve(neutral, bindings[i]);
                    var recorded = AnimationUtility.GetEditorCurve(source, bindings[i]);
                    var values = new float[count];
                    float mean = 0f;
                    for (int j = 0; j < count; j++)
                    {
                        values[j] = recorded?.Evaluate(j * step) ?? 0f;
                        mean += values[j];
                    }
                    mean /= count;
                    string muscle = bindings[i].propertyName;
                    bool breathing = muscle.EndsWith("Nod Down-Up", StringComparison.Ordinal) ||
                        (muscle.EndsWith("Front-Back", StringComparison.Ordinal) && !muscle.Contains("Shoulder"));
                    for (int j = 0; j < count; j++)
                        values[j] = reference.Evaluate(neutral.length * j / count) + (values[j] - mean) * (breathing ? .10f : .04f);
                    var keys = new Keyframe[count + 1];
                    for (int j = 0; j <= count; j++)
                    {
                        float tangent = (values[(j + 1) % count] - values[(j + count - 1) % count]) / (2f * step);
                        keys[j] = new Keyframe(j * step, values[j % count], tangent, tangent);
                    }
                    curves[i] = new AnimationCurve(keys);
                }
                AnimationUtility.SetEditorCurves(clip, bindings, curves);
                if (saved)
                {
                    EditorUtility.CopySerialized(clip, saved);
                    EditorUtility.SetDirty(saved);
                }
                else
                {
                    AssetDatabase.AddObjectToAsset(clip, controller);
                    saved = clip;
                }
                hold.motion = saved;
                EditorUtility.SetDirty(hold);
                EditorUtility.SetDirty(controller);
            }
            finally
            {
                if (!AssetDatabase.Contains(clip)) Object.DestroyImmediate(clip);
            }
        }

        private static void ApplyFpsLocomotion(AnimationClip idle)
        {
            var controller = Required<AnimatorController>(GameplayPath);
            ApplyStandingGait(controller, idle);
            void Parameter(string name, AnimatorControllerParameterType type)
            {
                if (!controller.parameters.Any(p => p.name == name)) controller.AddParameter(name, type);
            }
            Parameter("Reloading", AnimatorControllerParameterType.Bool);
            Parameter("ReloadPhase", AnimatorControllerParameterType.Float);
            var upper = controller.layers.Single(l => l.name == "Upper Body").stateMachine;
            var hold = upper.defaultState;
            ApplyStandingHold(controller, idle);
            var reload = upper.states.Select(s => s.state).FirstOrDefault(s => s.name == "Reload");
            if (!reload) reload = upper.AddState("Reload");
            reload.motion = ModelClip(ThirdPerson, "Stand--Reload");
            reload.timeParameter = "ReloadPhase";
            reload.timeParameterActive = true;
            reload.writeDefaultValues = false;
            void Transition(AnimatorState from, AnimatorState to, bool enter)
            {
                if (from.transitions.Any(t => t.destinationState == to)) return;
                var t = from.AddTransition(to);
                t.hasExitTime = false;
                t.hasFixedDuration = true;
                t.duration = enter ? .075f : .11f;
                t.AddCondition(enter ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0, "Reloading");
            }
            Transition(hold, reload, true);
            Transition(reload, hold, false);
            EditorUtility.SetDirty(hold);
            EditorUtility.SetDirty(reload);
            EditorUtility.SetDirty(upper);
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssetIfDirty(controller);
        }

        private static FpsPresentationBank.SlideMesh[] BuildSlides(FpsPresentationBank bank)
        {
            // These six authored mesh islands are the upper pistol slides and the two precision bolts.
            // Other receiver meshes have no independently identifiable moving shell.
            var anchors = new Dictionary<string, Vector3>
            {
                { "weapon.street20", new(0f, -.067f, .058f) }, { "weapon.heavy50", new(0f, -.086f, .076f) },
                { "weapon.verdict57", new(0f, -.047f, .073f) }, { "weapon.whitefalcon12s", new(.001f, -.064f, .066f) },
                { "weapon.feather08", new(.030f, -.083f, .081f) }, { "weapon.longglass96", new(.026f, -.089f, .047f) }
            };
            var catalog = AssetDatabase.FindAssets("t:WeaponDefinition").Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<WeaponDefinition>).Where(w => anchors.ContainsKey(w.Id)).OrderBy(w => w.Id);
            var existing = AssetDatabase.LoadAllAssetsAtPath(BankPath).OfType<Mesh>().ToDictionary(m => m.name);
            var output = new List<FpsPresentationBank.SlideMesh>(anchors.Count);
            foreach (var weapon in catalog)
            {
                var model = weapon.PosedModel(false);
                var filter = model.GetComponentsInChildren<MeshFilter>(true).Single(f => f.name == "Body");
                var source = filter.sharedMesh;
                var vertices = source.vertices;
                int[] roots = Enumerable.Range(0, vertices.Length).ToArray();
                int Root(int i)
                {
                    while (roots[i] != i) i = roots[i] = roots[roots[i]];
                    return i;
                }
                var welds = new Dictionary<Vector3, int>();
                for (int i = 0; i < vertices.Length; i++)
                    if (welds.TryGetValue(vertices[i], out int root)) roots[i] = root; else welds.Add(vertices[i], i);
                var triangles = source.triangles;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    int root = Root(triangles[i]);
                    roots[Root(triangles[i + 1])] = root;
                    roots[Root(triangles[i + 2])] = root;
                }
                var islands = new Dictionary<int, Bounds>();
                for (int i = 0; i < vertices.Length; i++)
                {
                    int root = roots[i] = Root(i);
                    var pos = model.transform.InverseTransformPoint(filter.transform.TransformPoint(vertices[i]));
                    if (!islands.TryGetValue(root, out var bounds)) bounds = new Bounds(pos, Vector3.zero);
                    bounds.Encapsulate(pos);
                    islands[root] = bounds;
                }
                int moving = islands.Single(p => (p.Value.center - anchors[weapon.Id]).sqrMagnitude < .0016f * .0016f).Key;
                var delta = new Vector3[vertices.Length];
                var weights = new BoneWeight[vertices.Length];
                Vector3 travel = filter.transform.InverseTransformVector(Vector3.back * (weapon.Class == WeaponClass.Pistol ? .031f : .046f));
                for (int i = 0; i < vertices.Length; i++)
                {
                    if (roots[i] == moving) delta[i] = travel;
                    weights[i].weight0 = 1f;
                }
                // The imported buffers, topology, material slots, UVs and bind pose stay intact at weight zero.
                var mesh = Object.Instantiate(source);
                mesh.name = weapon.Id + " action slide";
                mesh.bindposes = new[] { Matrix4x4.identity };
                mesh.boneWeights = weights;
                mesh.AddBlendShapeFrame("Slide", 100f, delta, null, null);
                if (mesh.blendShapeCount != 1) throw new InvalidOperationException("Cannot bake slide for " + weapon.Id);
                if (existing.TryGetValue(mesh.name, out var previous))
                {
                    EditorUtility.CopySerialized(mesh, previous);
                    Object.DestroyImmediate(mesh);
                    mesh = previous;
                    EditorUtility.SetDirty(mesh);
                }
                else AssetDatabase.AddObjectToAsset(mesh, bank);
                output.Add(new FpsPresentationBank.SlideMesh { source = source, animated = mesh });
            }
            if (output.Count != anchors.Count) throw new InvalidOperationException("Missing authored slide model.");
            return output.ToArray();
        }
    }
}
