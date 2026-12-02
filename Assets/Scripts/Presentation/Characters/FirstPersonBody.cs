using System.Collections.Generic;
using AnimeCS.Content;
using StylizedCharacters;
using UnityEngine;

namespace AnimeCS.Play
{
    internal sealed class FirstPersonBody
    {
        private readonly FirstPersonVisibility _view = new();

        internal readonly List<(Renderer source, Mesh mesh, int[] slots)> Arms = new();

        internal FirstPersonBody(GameObject root, OutfitDefinition outfit, List<Renderer> localWearables,
            List<Renderer> gloves = null)
        {
            var regions = outfit ? outfit.Regions(false) : null;
            var preparedParts = new Dictionary<Renderer, Mesh>();
            foreach (var prepared in root.GetComponentsInChildren<PreparedCharacter>(true))
                foreach (var part in prepared.Body)
                    if (part.renderer && part.mesh) preparedParts.TryAdd(part.renderer, part.mesh);
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (gloves != null && gloves.Contains(renderer))
                {
                    var glove = renderer as SkinnedMeshRenderer;
                    Arms.Add((renderer, glove ? glove.sharedMesh : null, null));
                    _view.Conceal(renderer);
                    continue;
                }
                if (localWearables.Contains(renderer)) continue;
                if (renderer is SkinnedMeshRenderer skinned && outfit && outfit.LocalMeshes != null)
                {
                    bool bound = false;
                    foreach (var part in outfit.LocalMeshes)
                    {
                        if (part.source != skinned.sharedMesh) continue;
                        _view.Split(skinned, part.lowerBody, part.lowerBodySlots, null, null);
                        if (part.arms) Arms.Add((skinned, part.arms, part.armSlots));
                        bound = true;
                        break;
                    }
                    if (bound) continue;
                }
                byte[] mask = null;
                if (renderer is SkinnedMeshRenderer skin && regions != null)
                {
                    foreach (var region in regions)
                    {
                        if (skin.sharedMesh != region.partitioned) continue;
                        mask = region.firstPersonVisible;
                        break;
                    }
                }
                if (renderer is SkinnedMeshRenderer body)
                {
                    if (mask?.Length > 0) { _view.Split(body, mask); continue; }
                    if (preparedParts.TryGetValue(body, out var mesh)) { _view.Split(body, mesh); continue; }
                }
                _view.Conceal(renderer);
            }
        }

        internal void SetLocal(bool local) => _view.SetLocal(local);
        internal void SyncShadows() => _view.SyncShadows();
        internal void Release() => _view.Release();
    }
}
