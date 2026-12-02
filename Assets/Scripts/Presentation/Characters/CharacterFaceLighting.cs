using System.Collections.Generic;
using AnimeCS.Content;
using UnityEngine;

namespace AnimeCS.Play
{
    [DisallowMultipleComponent, DefaultExecutionOrder(1200)]
    internal sealed class CharacterFaceLighting : MonoBehaviour
    {
        private static readonly int FaceMap = Shader.PropertyToID("_FaceLightMap");
        private static readonly int Front = Shader.PropertyToID("_FaceFrontDirWS");
        private static readonly int Right = Shader.PropertyToID("_FaceRightDirWS");
        private static readonly int HeadCenter = Shader.PropertyToID("_HeadCenterWS");
        private static readonly int HeadMatrix = Shader.PropertyToID("_WorldToHeadMatrix");
        private MaterialPropertyBlock _properties;
        private Transform _basis;
        private readonly List<SkinnedMeshRenderer> _clothing = new();
        private Dictionary<(SkinnedMeshRenderer renderer, int slot), MaterialPropertyBlock> _faces = new();

        internal static CharacterFaceLighting Bind(GameObject body, Transform basis, CharacterDefinition definition)
        {
            if (!body.TryGetComponent<CharacterFaceLighting>(out var lighting))
            {
                lighting = body.AddComponent<CharacterFaceLighting>();
                if (definition && definition.FringeMesh && definition.FringeMaterial)
                    AddFringe(body, definition);
            }
            lighting._properties ??= new MaterialPropertyBlock();
            lighting._basis = basis;
            lighting.RefreshSlots();
            return lighting;
        }

        private static void AddFringe(GameObject body, CharacterDefinition definition)
        {
            var source = body.GetComponentInChildren<SkinnedMeshRenderer>(true);
            var authored = definition.Model.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (!source || !authored || source.sharedMesh != authored.sharedMesh) return;
            var fringe = new GameObject("Fringe shadow").AddComponent<SkinnedMeshRenderer>();
            fringe.transform.SetParent(source.transform, false);
            fringe.sharedMesh = definition.FringeMesh;
            fringe.sharedMaterial = definition.FringeMaterial;
            fringe.bones = source.bones;
            fringe.rootBone = source.rootBone;
            fringe.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            fringe.receiveShadows = false;
        }

        internal void IncludeClothing(SkinnedMeshRenderer skin)
        {
            if (!skin.transform.IsChildOf(transform) && !_clothing.Contains(skin)) _clothing.Add(skin);
        }

        internal void RefreshSlots()
        {
            var previous = _faces;
            _faces = new(previous.Count);
            var skins = new List<SkinnedMeshRenderer>();
            GetComponentsInChildren(true, skins);
            foreach (var skin in _clothing)
                if (skin && !skins.Contains(skin)) skins.Add(skin);
            var materials = new List<Material>();
            foreach (var skin in skins)
            {
                skin.GetSharedMaterials(materials);
                for (int slot = 0; slot < materials.Count; slot++)
                {
                    var material = materials[slot];
                    if (!material || !(material.HasProperty(FaceMap) || material.HasProperty(HeadCenter))) continue;
                    var key = (skin, slot);
                    if (!previous.Remove(key, out var original))
                    {
                        skin.GetPropertyBlock(_properties, slot);
                        if (!_properties.isEmpty)
                        {
                            original = _properties;
                            _properties = new MaterialPropertyBlock();
                        }
                    }
                    _faces.Add(key, original);
                }
            }
            // A partition can move a face onto another slot of the same renderer.
            // Restore each retired slot's own block and release an originally empty override.
            foreach (var face in previous)
            {
                var (renderer, slot) = face.Key;
                if (!renderer) continue;
                renderer.GetSharedMaterials(materials);
                if (slot < materials.Count) renderer.SetPropertyBlock(face.Value, slot);
            }
            enabled = _faces.Count > 0;
            LateUpdate();
        }

        private void LateUpdate()
        {
            if (!_basis || _faces.Count == 0) return;
            var front = _basis.forward;
            var right = _basis.right;
            var center = _basis.position;
            var matrix = _basis.worldToLocalMatrix;
            foreach (var face in _faces)
            {
                var (renderer, slot) = face.Key;
                if (!renderer) continue;
                renderer.GetPropertyBlock(_properties, slot);
                _properties.SetVector(Front, front);
                _properties.SetVector(Right, right);
                _properties.SetVector(HeadCenter, center);
                _properties.SetMatrix(HeadMatrix, matrix);
                renderer.SetPropertyBlock(_properties, slot);
            }
        }
    }
}
