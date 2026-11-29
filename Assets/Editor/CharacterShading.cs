using System;
using System.IO;
using System.Linq;
using AnimeCS.Content;
using DanbaidongRP.CharacterPipeline.Editor;
using StylizedCharacters.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace AnimeCS.Editor
{
    internal static class CharacterShading
    {
        [Serializable]
        sealed class AtlasRoles
        {
            public string[] face, hair, metal, satin, transparent, cutoutPrefixes, singleSidedShell;
            public CharacterSurfaceRole Role(string name) =>
                face.Contains(name) ? CharacterSurfaceRole.Face : hair.Contains(name) ? CharacterSurfaceRole.Hair :
                metal.Contains(name) ? CharacterSurfaceRole.Metal : satin.Contains(name) ? CharacterSurfaceRole.Satin :
                CharacterToonMaterial.InferRole(name);
        }

        static AtlasRoles LoadRoles() => JsonUtility.FromJson<AtlasRoles>(
            AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Editor/CastSurfaceAssignments.json").text);

        internal static void Apply(string name, Material material)
        {
            if (IsCastMaterial(material))
            {
                if (name.StartsWith("Suomi_", StringComparison.Ordinal) ||
                    !material.shader.name.StartsWith("DanbaidongRP/PBRToon/", StringComparison.Ordinal))
                    ApplyAssignedPreset(name, material);
                return;
            }
            if (CharacterToonMaterial.IsPrepared(material)) return;
            ApplyAssignedPreset(name, material);
        }

        internal static void ApplyAssignedPreset(string name, Material material, bool forceRegenerateMaps = false)
        {
            var roles = LoadRoles();
            var mode = roles.transparent.Contains(name) ? CharacterAlphaMode.Transparent :
                roles.cutoutPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)) ?
                CharacterAlphaMode.Cutout : CharacterAlphaMode.Opaque;
            if (IsCastMaterial(material))
            {
                ApplyDanbaidongPreset(material, roles.Role(name), mode, forceRegenerateMaps);
                return;
            }
            CharacterToonMaterial.ApplyPreset(material, roles.Role(name), mode);
            bool shell = roles.singleSidedShell.Contains(name);
            material.SetFloat("_Cull", (int)(shell ? CullMode.Back : CullMode.Off));
            if (shell)
            {
                var tint = material.color;
                tint.a = .70f;
                material.color = tint;
            }
            if (mode == CharacterAlphaMode.Cutout) material.SetFloat("_Cutoff", .24f);
            EditorUtility.SetDirty(material);
        }

        private const string CastFolder = "Assets/Content/Art/Characters";
        private static bool IsCastMaterial(Material material)
        {
            string path = AssetDatabase.GetAssetPath(material);
            return path.StartsWith(CastFolder + "/", StringComparison.Ordinal) &&
                !path.StartsWith(DanbaidongLookMaps.DefaultLookDevFolder + "/", StringComparison.Ordinal);
        }

        private static void ApplyDanbaidongPreset(
            Material material,
            CharacterSurfaceRole legacyRole,
            CharacterAlphaMode mode,
            bool forceRegenerateMaps)
        {
            string name = material.name;
            bool isLily = name.StartsWith("Lily_", StringComparison.Ordinal);
            bool isLilyMain = name.StartsWith("LilyMain_", StringComparison.Ordinal);
            bool isRover = name.StartsWith("Rover_", StringComparison.Ordinal);
            string actor = name.Split('_')[0];
            bool mishty = actor == "Mishty";
            bool suomi = actor == "Suomi";
            bool eyelid = name is "Mishty_Lash_04" or "Suomi_Transparent_EyesPlus" or "Suomi_Transparent_EyeShadow";
            bool preparedMesh = isLily || isLilyMain || isRover || mishty || suomi;

            var role = eyelid ? DanbaidongSurfaceRole.Transparent :
                name == "Suomi_WhiteStockings" ? DanbaidongSurfaceRole.WhiteStockings : mishty || suomi
                ? DanbaidongMaterialPreset.InferRole(name) : ResolveDanbaidongRole(name, legacyRole, mode);
            // Legacy faces have no directional face SDF. Shade their geometry with the skin ramp.
            if (!preparedMesh && role == DanbaidongSurfaceRole.Face) role = DanbaidongSurfaceRole.Skin;

            var options = new DanbaidongApplyOptions
            {
                ActorName = actor,
                LookDevFolder = DanbaidongLookMaps.DefaultLookDevFolder,
                Cutout = suomi ? name == "Suomi_Cloth1" : mishty ? material.IsKeywordEnabled("_ALPHATEST_ON") ||
                    (material.HasProperty("_AlphaClip") && material.GetFloat("_AlphaClip") > .5f) : mode == CharacterAlphaMode.Cutout,
                MultiplyOverlay = name == "Mishty_Lash_04",
                UseMeshNormals = !preparedMesh,
                Cutoff = mishty && material.HasProperty("_Cutoff") ? material.GetFloat("_Cutoff") : 0.24f,
                FaceSdfUsesUV3 = false,
                UseVertexColorOutline = preparedMesh,
                EnableEyeSeeThrough = preparedMesh,
                PreferCylindricalHairSpec = preparedMesh,
                ForceRegenerateMaps = forceRegenerateMaps
            };

            if (!preparedMesh && material.HasProperty("_Color") && !material.shader.name.StartsWith("DanbaidongRP/"))
                options.BaseColorOverride = material.GetColor("_Color");
            if (preparedMesh && role == DanbaidongSurfaceRole.Face)
                options.BaseColorOverride = Color.white;

            if (isLily || isLilyMain)
            {
                // Soft dreamy pastel-lavender angel-ring via verified native WuWa UV0 Bangs_Hi / Hair_Hi maps
                // (restrained tint & tighter BlinnPhong pow so highlights stay translucent velvet, never solid white glare!)
                options.HairSpecTintOverride = new Color(0.46f, 0.41f, 0.56f, 1f);
                options.HairSpecSlideOverride = 0.008f;
                options.HairSpecPowerOverride = 6.5f;
                options.HairSpecMinimumOverride = 0.055f;
                // Physically conserved pearl-white silk stockings (白丝): <= 1.0 so bright white silk never glows neon or clashes with skin!
                options.StockingsInsideOverride = isLilyMain
                    ? new Color(0.95f, 0.93f, 0.92f, 1f)
                    : new Color(0.96f, 0.92f, 0.91f, 1f);
                options.StockingsOutsideOverride = isLilyMain
                    ? new Color(1.00f, 1.00f, 1.03f, 1f)
                    : new Color(1.02f, 1.01f, 1.04f, 1f);
                options.OutlineWidthMultiplier = 1.0f;
                if (name == "LilyMain_Veil") options.TransparentAlphaOverride = 0.84f;
                else if (name == "LilyMain_Glass") options.TransparentAlphaOverride = 0.42f;
                else if (name == "LilyMain_Liquid") options.TransparentAlphaOverride = 0.78f;
            }
            else if (mishty)
            {
                // Head/hat-measured cylindrical forehead angel-ring (avoids raw GFL2 hair_spc hard rectangular cutoffs & top-parting artifact!)
                options.ForceCylindricalHairSpec = true;
                options.HairSpecTintOverride = new Color(0.36f, 0.38f, 0.44f, 1f);
                options.HairSpecSlideOverride = 0.045f;
                options.HairSpecPowerOverride = 6.8f;
                options.HairSpecMinimumOverride = 0.040f;
            }
            else if (suomi)
            {
                options.ForceCylindricalHairSpec = true;
                options.HairSpecTintOverride = new Color(.92f, .85f, .74f);
                options.HairSpecSlideOverride = .11f;
                options.HairSpecPowerOverride = 3f;
                options.HairSpecMinimumOverride = .10f;
                if (role == DanbaidongSurfaceRole.WhiteStockings)
                {
                    options.StockingsInsideOverride = new Color(.99f, .96f, .92f, 1f);
                    options.StockingsOutsideOverride = new Color(.91f, .92f, .94f, 1f);
                }
                if (role is DanbaidongSurfaceRole.Face or DanbaidongSurfaceRole.Skin)
                    options.BaseColorOverride = new Color(.99f, 1.035f, 1.08f);
            }
            else if (isRover)
            {
                // Sleek dark-hair cool-silver sheen fitted to Rover's tall forehead crown
                options.ForceCylindricalHairSpec = true;
                options.HairSpecTintOverride = new Color(0.36f, 0.39f, 0.46f, 1f);
                options.HairSpecSlideOverride = 0.045f;
                options.HairSpecPowerOverride = 6.8f;
                options.HairSpecMinimumOverride = 0.045f;
                options.OutlineWidthMultiplier = 0.95f;
            }

            DanbaidongMaterialPreset.Apply(material, role, options);
            if (name is "Lily_Lash" or "LilyMain_Lash" or "Rover_Lash")
            {
                material.EnableKeyword("_LASH_INK_MASK");
                material.SetFloat("_AlphaOutter", 0.568f);
                EditorUtility.SetDirty(material);
            }
            if (name == "Lily_Stockings")
            {
                // Subtle clean pearl-white silk lift (calibrated without chalky over-exposure)
                material.SetColor("_BaseColor", new Color(1.02f, 1.01f, 1.01f, 1f));
                EditorUtility.SetDirty(material);
            }
            else if (name == "LilyMain_Stockings")
            {
                // Seamless full-leg gradient stockings & lace arm-sleeves harmonized smoothly with LilyMain_Skin
                material.SetColor("_BaseColor", new Color(0.96f, 0.96f, 0.97f, 1f));
                EditorUtility.SetDirty(material);
            }
            if (mishty && role is DanbaidongSurfaceRole.Face or DanbaidongSurfaceRole.Skin)
            {
                // The native albedos bake in amber light. Neutralize that cast while
                // retaining the red-channel headroom measured in the daylight rig.
                material.SetColor("_BaseColor", role == DanbaidongSurfaceRole.Face
                    ? new Color(.97f, 1.105f, 1.15f) : new Color(.96f, 1.07f, 1.10f));
            }
            if (suomi) ApplySuomiLighting(name, role, material);
        }

        private static void ApplySuomiLighting(string name, DanbaidongSurfaceRole role, Material material)
        {
            if (role is DanbaidongSurfaceRole.Face or DanbaidongSurfaceRole.Skin)
            {
                material.SetFloat("_DirectOcclusion", .05f);
                material.SetFloat("_ShadowSmoothNdotL", .12f);
                material.SetFloat("_ShadowStrength", .57f);
                material.SetFloat("_IndirDiffIntensity", .52f);
            }

            if (name is "Suomi_Cloth1" or "Suomi_Metal_Cloth2" or "Suomi_Cloth_Lanterns" or "Suomi_Cloth_Fur")
            {
                material.SetFloat("_DirectOcclusion", .10f);
                material.SetFloat("_DirectRimWidth", 2.4f);
                material.SetFloat("_PunctualRimWidth", 2.6f);
            }

            switch (name)
            {
                case "Suomi_EyeWhite":
                    material.SetColor("_BaseColor", new Color(1.025f, 1.01f, .985f));
                    material.SetFloat("_ShadowStrength", .12f);
                    break;
                case "Suomi_Eye":
                    material.SetColor("_BaseColor", new Color(.94f, 1.055f, 1.09f));
                    material.SetFloat("_Smoothness", .38f);
                    material.SetFloat("_IndirSpecIntensity", .16f);
                    material.SetFloat("_ParallaxScale", .143f);
                    material.SetFloat("_ParallaxMaskEdge", .8f);
                    material.SetFloat("_ParallaxMaskEdgeOffset", .2f);
                    break;
                case "Suomi_Lash":
                    material.SetFloat("_AlphaOutter", .568f);
                    break;
                case "Suomi_Hair":
                    material.SetFloat("_AnisotropicOffset", .01f);
                    material.SetFloat("_ShadowStrength", .62f);
                    material.SetFloat("_IndirDiffIntensity", .48f);
                    material.SetFloat("_DirectRimWidth", .14f);
                    material.SetColor("_DirectRimFrontCol", new Color(.94f, .89f, .81f, .45f));
                    break;
                case "Suomi_WhiteStockings":
                    material.SetFloat("_StockingsPow", 2.2f);
                    material.SetFloat("_NormalScale", .18f);
                    material.SetFloat("_Smoothness", .36f);
                    break;
                case "Suomi_Cloth_Fur":
                    material.SetFloat("_Metallic", 0f);
                    material.SetFloat("_Smoothness", .22f);
                    material.SetFloat("_NormalScale", .20f);
                    material.SetFloat("_IndirSpecIntensity", .025f);
                    material.SetFloat("_ShadowStrength", .48f);
                    material.SetColor("_DirectRimFrontCol", new Color(.93f, .94f, 1f, .20f));
                    break;
                case "Suomi_Metal_Cloth2":
                    material.SetFloat("_Metallic", 1f);
                    material.SetFloat("_Smoothness", .82f);
                    material.SetFloat("_NormalScale", .42f);
                    material.SetFloat("_ShadowStrength", .96f);
                    material.SetFloat("_IndirDiffIntensity", .28f);
                    material.SetColor("_DirectRimFrontCol", new Color(.76f, .86f, 1f, .32f));
                    break;
                case "Suomi_Cloth1":
                    material.SetFloat("_Metallic", 1f);
                    material.SetFloat("_Smoothness", .68f);
                    material.SetFloat("_NormalScale", .45f);
                    material.SetFloat("_ShadowStrength", .91f);
                    material.SetFloat("_IndirDiffIntensity", .34f);
                    material.SetColor("_DirectRimFrontCol", new Color(.77f, .85f, .96f, .36f));
                    break;
                case "Suomi_Cloth_Lanterns":
                    material.SetFloat("_Metallic", 1f);
                    material.SetFloat("_Smoothness", .76f);
                    material.SetFloat("_NormalScale", .32f);
                    break;
            }
        }

        [MenuItem("AnimeCS/美术/应用索米展示材质")]
        private static void ApplySuomiMaterials()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { CastFolder + "/GFL2_Suomi" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase)) continue;
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material && material.name.StartsWith("Suomi_", StringComparison.Ordinal))
                    ApplyAssignedPreset(material.name, material,
                        forceRegenerateMaps: DanbaidongLookMaps.UsesSuomiNativeRmo(material.name));
            }
            AssetDatabase.SaveAssets();
        }

        private static DanbaidongSurfaceRole ResolveDanbaidongRole(
            string name, CharacterSurfaceRole legacyRole, CharacterAlphaMode mode)
        {
            if (mode == CharacterAlphaMode.Transparent) return DanbaidongSurfaceRole.Transparent;
            if (name is "Lily_T00" or "LilyMain_Eye" or "Rover_T01") return DanbaidongSurfaceRole.Eye;
            if (name is "Lily_Lash" or "LilyMain_Lash" or "Rover_Lash") return DanbaidongSurfaceRole.Lash;
            if (name is "Lily_Skin" or "LilyMain_Skin" or "Rover_Skin") return DanbaidongSurfaceRole.Skin;
            if (name is "Lily_Stockings" or "LilyMain_Stockings") return DanbaidongSurfaceRole.WhiteStockings;
            if (name is "LilyMain_Veil" or "LilyMain_Glass" or "LilyMain_Liquid") return DanbaidongSurfaceRole.Transparent;
            if (name is "LilyMain_Metal" or "LilyMain_VialMetal") return DanbaidongSurfaceRole.Metal;
            if (legacyRole == CharacterSurfaceRole.Face) return DanbaidongSurfaceRole.Face;
            if (legacyRole == CharacterSurfaceRole.Hair) return DanbaidongSurfaceRole.Hair;
            if (legacyRole == CharacterSurfaceRole.Metal) return DanbaidongSurfaceRole.Metal;
            if (legacyRole == CharacterSurfaceRole.Satin) return DanbaidongSurfaceRole.Leather;
            return DanbaidongSurfaceRole.Cloth;
        }

        [MenuItem("AnimeCS/美术/重建 DanbaidongRP 角色材质与贴图")]
        public static void RebuildDanbaidongCast()
        {
            foreach (DanbaidongSurfaceRole role in Enum.GetValues(typeof(DanbaidongSurfaceRole)))
                if (role != DanbaidongSurfaceRole.Transparent && role != DanbaidongSurfaceRole.Lash)
                    DanbaidongLookMaps.GetOrCreateRamp(role, forceRegenerate: true);
            DanbaidongLookMaps.GetOrCreateHairSpecTexture(forceRegenerate: true);

            int count = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { CastFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase)) continue;
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!material || !IsCastMaterial(material)) continue;
                bool refreshMasks = material.name.IndexOf("Stocking", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    material.name.IndexOf("Skin", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    material.name.IndexOf("Hair", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    material.name.StartsWith("Rover_", StringComparison.Ordinal) ||
                                    material.name.StartsWith("LilyMain_", StringComparison.Ordinal) ||
                                    material.name.StartsWith("Suomi_", StringComparison.Ordinal);
                ApplyAssignedPreset(material.name, material, forceRegenerateMaps: refreshMasks);
                count++;
            }
            Debug.Log($"Refreshed {count} cast materials under {CastFolder}.");
            AssetDatabase.SaveAssets();
        }

        [MenuItem("AnimeCS/美术/应用角色卡通材质")]
        public static void ApplyToCast()
        {
            var folders = ContentLibrary.Catalog.Entries.OfType<CharacterDefinition>().Where(c => !c.Archived && c.Model)
                .Select(c => Path.GetDirectoryName(AssetDatabase.GetAssetPath(c.Model)).Replace('\\', '/')).Distinct().ToArray();
            foreach (var material in AssetDatabase.FindAssets("t:Material", folders).Select(AssetDatabase.GUIDToAssetPath)
                         .Where(path => path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase))
                         .Select(AssetDatabase.LoadAssetAtPath<Material>))
                Apply(material.name, material);
            ApplyToWearables();
            AssetDatabase.SaveAssets();
        }

        internal static void ApplyToWearables()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Content/Art/Wearables" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase)) continue;
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat && mat.shader.name != "AnimeCS/Hidden garment region" && !CharacterToonMaterial.IsPrepared(mat))
                    CharacterToonMaterial.Convert(mat, CharacterSurfaceRole.Fabric);
            }
        }

        [MenuItem("AnimeCS/美术/更新角色阴影与边缘光")]
        internal static void RefineCastLighting()
        {
            var roles = LoadRoles();
            var folders = ContentLibrary.Catalog.Entries.OfType<CharacterDefinition>().Where(c => !c.Archived && c.Model)
                .Select(c => Path.GetDirectoryName(AssetDatabase.GetAssetPath(c.Model)).Replace('\\', '/'))
                .Append("Assets/Content/Art/Wearables").Distinct().ToArray();
            foreach (var guid in AssetDatabase.FindAssets("t:Material", folders))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase)) continue;
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!CharacterToonMaterial.IsPrepared(material)) continue;
                CharacterToonMaterial.RefineLighting(material, roles.Role(material.name));
                EditorUtility.SetDirty(material);
            }
            AssetDatabase.SaveAssets();
        }
    }
}
