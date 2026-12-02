using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace StylizedCharacters
{
    /// <summary>Keeps first-person color and full-body shadows on the same animated skeleton.</summary>
    public sealed class FirstPersonVisibility
    {
        public const uint CharacterFillRenderingLayer = 1u << 3;
        public const uint FirstPersonColorRenderingLayer = 1u << 4;

        private sealed class Part
        {
            internal Renderer Source, Shadow;
            internal SkinnedMeshRenderer Body;
            internal SkinnedMeshRenderer Color;
            internal Renderer ArmColor;
            internal Mesh Full, Local, Arms;
            internal int[] ColorSlots, ArmSlots;
            internal byte[] Mask;
            internal int Layer;
            internal ShadowCastingMode Cast;
            internal RayTracingMode Rays;
            internal bool Prepared, OwnsMesh, WholeGlove;
        }

        private readonly List<Part> _parts = new();
        private readonly int _hidden = LayerMask.NameToLayer(CharacterCamera.HiddenLayer);
        private int _armLayer = -1;
        public bool Local { get; private set; }

        /// <summary>Registers a complete renderer to conceal. It retains a shadow on its original layer.</summary>
        public void Conceal(Renderer renderer) => Add(renderer, null);

        /// <summary>Registers a readable skinned mesh and the packed mask of visible vertices baked for it.</summary>
        public void Split(SkinnedMeshRenderer renderer, byte[] mask) => Add(renderer, mask);

        /// <summary>Registers an editor-baked mesh with the same skin, blend shapes and material slots.</summary>
        public void Split(SkinnedMeshRenderer renderer, Mesh mesh) => Add(renderer, null, mesh);

        public void Split(SkinnedMeshRenderer renderer, Mesh lower, int[] lowerSlots, Mesh arms, int[] armSlots) =>
            Add(renderer, null, lower, lowerSlots, arms, armSlots);

        public void Glove(Renderer renderer) => Add(renderer, null, wholeGlove: true);

        private void Add(Renderer renderer, byte[] mask, Mesh local = null, int[] colorSlots = null,
            Mesh arms = null, int[] armSlots = null, bool wholeGlove = false)
        {
            if (!renderer) return;
            var body = renderer as SkinnedMeshRenderer;
            _parts.Add(new Part { Source = renderer, Body = body, Full = body ? body.sharedMesh : null,
                Mask = mask, Local = local, ColorSlots = colorSlots, Arms = arms, ArmSlots = armSlots,
                WholeGlove = wholeGlove, Cast = renderer.shadowCastingMode, Rays = renderer.rayTracingMode, Layer = renderer.gameObject.layer });
        }

        public void SetLocal(bool local, int armLayer = -1)
        {
            if (Local == local && (!local || _armLayer == armLayer)) return;
            Local = local;
            _armLayer = armLayer;
            foreach (var part in _parts)
            {
                if (!part.Source) continue;
                if (local)
                {
                    Prepare(part);
                    if (_hidden >= 0)
                    {
                        part.Source.gameObject.layer = _hidden;
                        part.Source.rayTracingMode = RayTracingMode.Off;
                    }
                    part.Source.shadowCastingMode = _hidden >= 0 ? ShadowCastingMode.Off : ShadowCastingMode.ShadowsOnly;
                    if (part.Shadow)
                    {
                        part.Shadow.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                        part.Shadow.enabled = part.Source.enabled;
                    }
                    if (part.Color) part.Color.enabled = part.Source.enabled;
                    if (part.ArmColor)
                    {
                        part.ArmColor.gameObject.layer = armLayer >= 0 ? armLayer : part.Layer;
                        part.ArmColor.enabled = part.Source.enabled;
                    }
                }
                else
                {
                    part.Source.gameObject.layer = part.Layer;
                    part.Source.shadowCastingMode = part.Cast;
                    part.Source.rayTracingMode = part.Rays;
                    if (part.Shadow)
                    {
                        part.Shadow.enabled = false;
                        // The projector collects by casting mode, even for disabled renderers.
                        part.Shadow.shadowCastingMode = ShadowCastingMode.Off;
                    }
                    if (part.Color) part.Color.enabled = false;
                    if (part.ArmColor) part.ArmColor.enabled = false;
                }
            }
        }

        private void Prepare(Part part)
        {
            if (part.Prepared) return;
            part.Prepared = true;
            if (!part.Local && part.Full && part.Full.isReadable && part.Mask?.Length == (part.Full.vertexCount + 7) / 8)
            {
                part.Local = MakeVisibleMesh(part.Full, part.Mask);
                part.OwnsMesh = true;
            }
            if (part.Local)
            {
                part.Color = CopyRenderer(part, part.Local, "First-person body", ShadowCastingMode.Off, part.ColorSlots) as SkinnedMeshRenderer;
                if (part.Color) ConfigureLocalColor(part.Color);
            }
            if (part.Arms || part.WholeGlove)
            {
                part.ArmColor = CopyRenderer(part, part.Arms ? part.Arms : part.Full, "First-person arms",
                    ShadowCastingMode.Off, part.ArmSlots);
                if (part.ArmColor) ConfigureLocalColor(part.ArmColor);
            }
            if (part.Cast == ShadowCastingMode.Off || _hidden < 0) return;
            // The shadow renderer stays on the world layer even when the color renderer is culled.
            part.Shadow = CopyRenderer(part, part.Full, "Full character shadow", ShadowCastingMode.ShadowsOnly);
            if (part.Shadow) part.Shadow.rayTracingMode = part.Rays;
        }

        public static void ConfigureLocalColor(Renderer renderer)
        {
            renderer.receiveShadows = false;
            renderer.rayTracingMode = RayTracingMode.Off;
            renderer.renderingLayerMask |= FirstPersonColorRenderingLayer | CharacterFillRenderingLayer;
        }

        public static Mesh MakeVisibleMesh(Mesh source, byte[] mask)
        {
            var mesh = Object.Instantiate(source);
            mesh.name = source.name + " (first person)";
            var retained = new List<int>();
            for (int sub = 0; sub < source.subMeshCount; sub++)
            {
                int[] indices = source.GetTriangles(sub);
                retained.Clear();
                for (int i = 0; i < indices.Length; i += 3)
                {
                    int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                    if (!Visible(a) || !Visible(b) || !Visible(c)) continue;
                    retained.Add(a); retained.Add(b); retained.Add(c);
                }
                mesh.SetTriangles(retained, sub, false);
            }
            return mesh;

            bool Visible(int index) => (mask[index >> 3] & (1 << (index & 7))) != 0;
        }

        private static Renderer CopyRenderer(Part part, Mesh mesh, string name, ShadowCastingMode mode, int[] slots = null) =>
            CopyRenderer(part.Source, mesh, part.Source.transform, name, part.Layer, mode, slots);

        public static Renderer CopyRenderer(Renderer source, Mesh mesh, Transform parent, string name, int layer,
            ShadowCastingMode mode, int[] slots = null)
        {
            var pivot = new GameObject(name) { layer = layer };
            pivot.transform.SetParent(parent, false);
            Renderer renderer = null;
            if (source is SkinnedMeshRenderer body)
            {
                var skin = pivot.AddComponent<SkinnedMeshRenderer>();
                skin.sharedMesh = mesh;
                skin.bones = body.bones;
                skin.rootBone = body.rootBone;
                skin.localBounds = body.localBounds;
                skin.quality = body.quality;
                skin.updateWhenOffscreen = body.updateWhenOffscreen;
                renderer = skin;
            }
            else if (source is MeshRenderer && source.TryGetComponent<MeshFilter>(out var filter))
            {
                pivot.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                renderer = pivot.AddComponent<MeshRenderer>();
            }
            if (!renderer) { Destroy(pivot); return null; }
            var materials = source.sharedMaterials;
            if (slots == null) renderer.sharedMaterials = materials;
            else
            {
                var selected = new Material[slots.Length];
                for (int i = 0; i < slots.Length; i++) selected[i] = materials[slots[i]];
                renderer.sharedMaterials = selected;
            }
            if (source.HasPropertyBlock())
            {
                var block = new MaterialPropertyBlock();
                source.GetPropertyBlock(block);
                if (!block.isEmpty) renderer.SetPropertyBlock(block);
                for (int i = 0; i < (slots?.Length ?? materials.Length); i++)
                {
                    source.GetPropertyBlock(block, slots == null ? i : slots[i]);
                    if (!block.isEmpty) renderer.SetPropertyBlock(block, i);
                }
            }
            renderer.renderingLayerMask = source.renderingLayerMask | CharacterFillRenderingLayer;
            renderer.lightProbeUsage = source.lightProbeUsage;
            renderer.probeAnchor = source.probeAnchor;
            renderer.receiveShadows = source.receiveShadows;
            renderer.shadowCastingMode = mode;
            return renderer;
        }

        /// <summary>Call after evaluated blend shapes have been applied to the animated renderers.</summary>
        public void SyncShadows()
        {
            if (!Local) return;
            foreach (var part in _parts)
                if (part.Body && (part.Color || part.Shadow || part.ArmColor))
                {
                    for (int shape = 0; shape < part.Full.blendShapeCount; shape++)
                    {
                        float weight = part.Body.GetBlendShapeWeight(shape);
                        if (part.Color && shape < part.Local.blendShapeCount) part.Color.SetBlendShapeWeight(shape, weight);
                        if (part.ArmColor is SkinnedMeshRenderer arms) arms.SetBlendShapeWeight(shape, weight);
                        if (part.Shadow is SkinnedMeshRenderer shadow) shadow.SetBlendShapeWeight(shape, weight);
                    }
                }
        }

        public void Release()
        {
            SetLocal(false);
            foreach (var part in _parts)
            {
                if (part.OwnsMesh && part.Local) Destroy(part.Local);
                if (part.Shadow) Destroy(part.Shadow.gameObject);
                if (part.Color) Destroy(part.Color.gameObject);
                if (part.ArmColor) Destroy(part.ArmColor.gameObject);
            }
            _parts.Clear();
        }

        private static void Destroy(Object target)
        {
            if (Application.isPlaying) Object.Destroy(target);
            else Object.DestroyImmediate(target);
        }
    }
}
