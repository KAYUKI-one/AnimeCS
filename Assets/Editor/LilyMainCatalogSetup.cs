using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AnimeCS.Content;
using DanbaidongRP.CharacterPipeline.Editor;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Object = UnityEngine.Object;

namespace AnimeCS.Editor
{
    /// <summary>
    /// Rebuilds the five-character showcase roster, materials, fringe shadows and portraits.
    /// </summary>
    public static class LilyMainCatalogSetup
    {
        private const string LilyMainFbx = "Assets/Content/Art/Characters/Aegis_LilyMain/LilyMain.fbx";
        private const string LocomotionPath = "Assets/Content/Art/Characters/Locomotion.controller";
        private const string PortraitFolder = "Assets/Content/UI/Portraits";
        private static readonly string[] ActiveCharacterNames = { "Rover", "Lily", "LilyMain", "Mishty", "Suomi" };

        [MenuItem("AnimeCS/美术/重建五角色核心阵容")]
        public static void RebuildFiveCharacterRoster()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // 1. Configure LilyMain.fbx as Humanoid (no Jaw misbinding) with imported custom normals & MikkTSpace tangents
            ConfigureLilyMainHumanoid();

            // Refresh the imported meshes before baking their material and animation bindings.
            string[] activeFbxPaths =
            {
                "Assets/Content/Art/Characters/Aegis_Rover/Rover.fbx",
                "Assets/Content/Art/Characters/Aegis_Lily/Lily.fbx",
                LilyMainFbx,
                "Assets/Content/Art/Characters/GFL2_Mishty/Mishty.fbx",
                CastArtImport.SuomiFbx
            };
            foreach (string fbxPath in activeFbxPaths)
            {
                AssetDatabase.ImportAsset(fbxPath, ImportAssetOptions.ForceUpdate);
            }

            CastArtImport.Remap(LilyMainFbx, character: true);
            var suomiModel = AssetDatabase.LoadAssetAtPath<GameObject>(CastArtImport.SuomiFbx);
            var suomiAnimator = suomiModel ? suomiModel.GetComponentInChildren<Animator>(true) : null;
            if (!suomiAnimator || !suomiAnimator.isHuman)
                throw new InvalidOperationException("Suomi.fbx failed to import as a valid Unity Humanoid.");
            CastArtImport.Remap(CastArtImport.SuomiFbx, character: true);

            var catalog = ContentLibrary.Catalog;
            var locomotion = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(LocomotionPath);
            var lilyMain = RegisterShowcaseCharacter(catalog, locomotion, LilyMainFbx, "LilyMain", "莉莉 · 常态", .082f);
            var suomi = RegisterShowcaseCharacter(catalog, locomotion, CastArtImport.SuomiFbx, "Suomi", "索米 · 少前2", .064f);

            for (int i = 0; i < ActiveCharacterNames.Length; i++)
            {
                var def = AssetDatabase.LoadAssetAtPath<CharacterDefinition>($"Assets/Content/Data/Characters/{ActiveCharacterNames[i]}.asset");
                if (!def) continue;
                var so = new SerializedObject(def);
                so.FindProperty("_faction").enumValueIndex =
                    (int)(ActiveCharacterNames[i] is "Lily" or "LilyMain" ? Side.Defend : Side.Attack);
                CharacterFringeBake.Bind(so, activeFbxPaths[i]);
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            UpdateCatalogRoster(catalog);
            CharacterShading.RebuildDanbaidongCast();
            BakePortrait(lilyMain);
            BakePortrait(suomi);
            AnimeShowcaseBake.Rebuild();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Debug.Log("[LilyMainCatalogSetup] Rebuilt the five-character showcase roster.");
        }

        private static CharacterDefinition RegisterShowcaseCharacter(ContentCatalog catalog, RuntimeAnimatorController controller,
            string modelPath, string name, string label, float headwearHeight)
        {
            string key = name.ToLowerInvariant();
            var character = CastArtImport.Definition<CharacterDefinition>(catalog, "Characters", name, "character." + key, label);
            var characterData = new SerializedObject(character);
            characterData.FindProperty("_displayName").stringValue = label;
            characterData.FindProperty("_archived").boolValue = false;
            characterData.FindProperty("_model").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (controller) characterData.FindProperty("_controller").objectReferenceValue = controller;
            characterData.FindProperty("_headwearOffset").vector3Value = Vector3.up * headwearHeight;
            characterData.ApplyModifiedPropertiesWithoutUndo();

            var outfit = CastArtImport.Definition<OutfitDefinition>(catalog, "Outfits", name, "outfit." + key, label);
            var outfitData = new SerializedObject(outfit);
            outfitData.FindProperty("_displayName").stringValue = label;
            outfitData.FindProperty("_archived").boolValue = false;
            outfitData.FindProperty("_character").objectReferenceValue = character;
            outfitData.FindProperty("_included").boolValue = true;
            outfitData.ApplyModifiedPropertiesWithoutUndo();
            return character;
        }

        private static void ConfigureLilyMainHumanoid()
        {
            if (AssetImporter.GetAtPath(LilyMainFbx) is not ModelImporter importer)
                throw new InvalidOperationException($"Missing ModelImporter for {LilyMainFbx}");

            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = false;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.CalculateMikk;

            // Explicitly map exact canonical bone names exported by import_pmx_to_danbaidong.py
            // so Unity's auto-mapper never grabs wrist-twist or facial helper bones!
            var desc = importer.humanDescription;
            var boneNames = new HashSet<string>(desc.skeleton.Select(s => s.name), StringComparer.Ordinal);
            var mapped = new List<HumanBone>();
            void Bind(string humanName, string boneName)
            {
                if (!boneNames.Contains(boneName)) return;
                mapped.Add(new HumanBone
                {
                    humanName = humanName,
                    boneName = boneName,
                    limit = new HumanLimit { useDefaultValues = true }
                });
            }

            Bind("Hips", "Hips");
            Bind("Spine", "Spine");
            Bind("Chest", "Chest");
            Bind("UpperChest", "UpperChest");
            Bind("Neck", "Neck");
            Bind("Head", "Head");
            Bind("LeftEye", "LeftEye");
            Bind("RightEye", "RightEye");
            Bind("LeftShoulder", "LeftShoulder");
            Bind("LeftUpperArm", "LeftUpperArm");
            Bind("LeftLowerArm", "LeftLowerArm");
            Bind("LeftHand", "LeftHand");
            Bind("RightShoulder", "RightShoulder");
            Bind("RightUpperArm", "RightUpperArm");
            Bind("RightLowerArm", "RightLowerArm");
            Bind("RightHand", "RightHand");
            Bind("LeftUpperLeg", "LeftUpperLeg");
            Bind("LeftLowerLeg", "LeftLowerLeg");
            Bind("LeftFoot", "LeftFoot");
            Bind("LeftToes", "LeftToes");
            Bind("RightUpperLeg", "RightUpperLeg");
            Bind("RightLowerLeg", "RightLowerLeg");
            Bind("RightFoot", "RightFoot");
            Bind("RightToes", "RightToes");

            foreach (string side in new[] { "Left", "Right" })
            {
                foreach (string finger in new[] { "Thumb", "Index", "Middle", "Ring", "Little" })
                {
                    foreach (string joint in new[] { "Proximal", "Intermediate", "Distal" })
                    {
                        Bind($"{side} {finger} {joint}", $"{side}{finger}{joint}");
                    }
                }
            }

            // If desc.skeleton wasn't populated yet on first import, import once as Generic/Human then apply explicit map
            if (mapped.Count == 0)
            {
                importer.SaveAndReimport();
                desc = importer.humanDescription;
                boneNames = new HashSet<string>(desc.skeleton.Select(s => s.name), StringComparer.Ordinal);
                Bind("Hips", "Hips");
                Bind("Spine", "Spine");
                Bind("Chest", "Chest");
                Bind("UpperChest", "UpperChest");
                Bind("Neck", "Neck");
                Bind("Head", "Head");
                Bind("LeftEye", "LeftEye");
                Bind("RightEye", "RightEye");
                Bind("LeftShoulder", "LeftShoulder");
                Bind("LeftUpperArm", "LeftUpperArm");
                Bind("LeftLowerArm", "LeftLowerArm");
                Bind("LeftHand", "LeftHand");
                Bind("RightShoulder", "RightShoulder");
                Bind("RightUpperArm", "RightUpperArm");
                Bind("RightLowerArm", "RightLowerArm");
                Bind("RightHand", "RightHand");
                Bind("LeftUpperLeg", "LeftUpperLeg");
                Bind("LeftLowerLeg", "LeftLowerLeg");
                Bind("LeftFoot", "LeftFoot");
                Bind("LeftToes", "LeftToes");
                Bind("RightUpperLeg", "RightUpperLeg");
                Bind("RightLowerLeg", "RightLowerLeg");
                Bind("RightFoot", "RightFoot");
                Bind("RightToes", "RightToes");
                foreach (string side in new[] { "Left", "Right" })
                    foreach (string finger in new[] { "Thumb", "Index", "Middle", "Ring", "Little" })
                        foreach (string joint in new[] { "Proximal", "Intermediate", "Distal" })
                            Bind($"{side} {finger} {joint}", $"{side}{finger}{joint}");
            }

            desc.human = mapped.ToArray();
            importer.humanDescription = desc;
            importer.SaveAndReimport();

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(LilyMainFbx);
            var animator = prefab ? prefab.GetComponentInChildren<Animator>(true) : null;
            if (!animator || !animator.isHuman)
                throw new InvalidOperationException("LilyMain.fbx failed to configure as a valid Unity Humanoid!");

            Debug.Log($"[LilyMainCatalogSetup] Configured LilyMain Humanoid avatar ({mapped.Count} mapped bones).");
        }

        private static void UpdateCatalogRoster(ContentCatalog catalog)
        {
            var data = new SerializedObject(catalog);

            // Remove null / missing GUID references left behind by deleted characters & outfits
            var entries = data.FindProperty("_entries");
            var kept = new List<Object>();
            var seen = new HashSet<Object>();
            for (int i = 0; i < entries.arraySize; i++)
            {
                var obj = entries.GetArrayElementAtIndex(i).objectReferenceValue;
                if (obj != null && seen.Add(obj))
                    kept.Add(obj);
            }
            entries.arraySize = kept.Count;
            for (int i = 0; i < kept.Count; i++)
                entries.GetArrayElementAtIndex(i).objectReferenceValue = kept[i];

            var seatOutfits = ActiveCharacterNames
                .Select(name => AssetDatabase.LoadAssetAtPath<OutfitDefinition>($"Assets/Content/Data/Outfits/{name}.asset"))
                .ToArray();

            for (int i = 0; i < seatOutfits.Length; i++)
                if (!seatOutfits[i] || !seatOutfits[i].Character)
                    throw new InvalidOperationException($"Missing showcase outfit for {ActiveCharacterNames[i]}.");

            data.FindProperty("_character").objectReferenceValue = seatOutfits[0].Character;
            data.FindProperty("_outfit").objectReferenceValue = seatOutfits[0];

            var pool = data.FindProperty("_seatOutfits");
            pool.arraySize = seatOutfits.Length;
            for (int i = 0; i < seatOutfits.Length; i++)
                pool.GetArrayElementAtIndex(i).objectReferenceValue = seatOutfits[i];

            data.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(catalog);
        }

        private static void BakePortrait(CharacterDefinition character)
        {
            if (!character || !character.Model) return;
            Directory.CreateDirectory(PortraitFolder);
            string path = $"{PortraitFolder}/{character.name}";

            var preview = new PreviewRenderUtility();
            var graph = PlayableGraph.Create(character.name + "Portrait");
            try
            {
                var cam = preview.camera;
                cam.nearClipPlane = 0.025f;
                cam.farClipPlane = 18f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.27f, 0.25f, 0.36f, 1f);
                preview.ambientColor = new Color(0.74f, 0.74f, 0.80f);
                preview.lights[0].intensity = 1.40f;
                preview.lights[0].transform.rotation = Quaternion.Euler(28f, 148f, 0f);
                preview.lights[1].intensity = 0.95f;
                preview.lights[1].transform.rotation = Quaternion.Euler(20f, -30f, 0f);

                var body = Object.Instantiate(character.Model);
                preview.AddSingleGO(body);
                body.transform.rotation = Quaternion.Euler(0f, 16f, 0f) * body.transform.rotation;
                var animator = body.GetComponentInChildren<Animator>(true);
                if (animator)
                {
                    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    var idle = character.Controller
                        ? character.Controller.animationClips.FirstOrDefault(c => c.name == "Idle")
                        : null;
                    if (idle)
                    {
                        var output = AnimationPlayableOutput.Create(graph, "Portrait", animator);
                        output.SetSourcePlayable(AnimationClipPlayable.Create(graph, idle));
                        graph.Play();
                        graph.Evaluate(0.15f);
                    }
                }

                var head = animator ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
                float headY = head ? head.position.y : 1.46f;

                foreach (bool icon in new[] { false, true })
                {
                    float focus = headY + (icon ? 0.06f : -0.22f);
                    cam.transform.position = new Vector3(0f, focus + 0.03f, icon ? 0.68f : 1.78f);
                    cam.transform.LookAt(new Vector3(0f, focus, 0f));
                    cam.fieldOfView = icon ? 27f : 31f;
                    preview.BeginStaticPreview(new Rect(0, 0, icon ? 192 : 400, icon ? 192 : 680));
                    preview.Render(true);
                    var image = preview.EndStaticPreview();
                    try
                    {
                        string outPath = path + (icon ? "Icon.png" : ".png");
                        File.WriteAllBytes(outPath, image.EncodeToPNG());
                    }
                    finally { Object.DestroyImmediate(image); }
                }
            }
            finally
            {
                graph.Destroy();
                preview.Cleanup();
            }

            foreach (string file in new[] { path + ".png", path + "Icon.png" })
            {
                AssetDatabase.ImportAsset(file, ImportAssetOptions.ForceSynchronousImport);
                if (AssetImporter.GetAtPath(file) is TextureImporter ti)
                {
                    ti.npotScale = TextureImporterNPOTScale.None;
                    ti.mipmapEnabled = false;
                    ti.textureCompression = TextureImporterCompression.Uncompressed;
                    ti.wrapMode = TextureWrapMode.Clamp;
                    ti.SaveAndReimport();
                }
            }

            var so = new SerializedObject(character);
            so.FindProperty("_portrait").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>(path + ".png");
            so.FindProperty("_icon").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>(path + "Icon.png");
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
