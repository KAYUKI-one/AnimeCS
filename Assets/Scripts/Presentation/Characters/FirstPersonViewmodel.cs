using System.Collections.Generic;
using AnimeCS.Content;
using StylizedCharacters;
using UnityEngine;
using UnityEngine.Rendering;

namespace AnimeCS.Play
{
    // A transform-only copy of the native skin hierarchy. The character animator never writes these bones.
    internal sealed class FirstPersonViewmodel
    {
        internal readonly Transform Frame;
        private readonly WeaponGripRig _grip;
        private readonly Transform _skeleton;
        private readonly Vector3 _shoulderRest;
        private Vector3 _framing;
        private AppearancePresenter.ReloadInsert _insert;
        internal Transform Mount { get; private set; }
        internal MeshRenderer Flash { get; private set; }
        internal Mesh FlashMesh { get; private set; }
        private int _layer = -1;

        internal FirstPersonViewmodel(Transform visuals, Transform model, Transform template, Animator animator, FirstPersonBody body)
        {
            Frame = AppearancePresenter.NewRoot("First-person viewmodel", visuals).transform;
            _skeleton = new GameObject("Armature").transform;
            _skeleton.SetParent(Frame, false);
            var copies = new Dictionary<Transform, (Transform rest, Transform copy)>
            {
                [model.parent] = (null, _skeleton)
            };

            Transform CopyBone(Transform source)
            {
                if (!source) return null;
                if (copies.TryGetValue(source, out var known)) return known.copy;
                var parent = CopyBone(source.parent);
                var parentRest = copies[source.parent].rest;
                // Native children retain prefab order. Bound wardrobe meshes may also have an external pivot.
                var rest = source == model ? template :
                    parentRest && source.GetSiblingIndex() < parentRest.childCount ? parentRest.GetChild(source.GetSiblingIndex()) : null;
                var pose = rest ? rest : source;
                var copy = new GameObject(source.name).transform;
                copy.SetParent(parent, false);
                copy.SetLocalPositionAndRotation(pose.localPosition, pose.localRotation);
                copy.localScale = pose.localScale;
                copies.Add(source, (rest, copy));
                return copy;
            }

            _grip = new WeaponGripRig(animator, Frame, CopyBone);
            foreach (var part in body.Arms)
            {
                var color = FirstPersonVisibility.CopyRenderer(part.source, part.mesh, CopyBone(part.source.transform),
                    "First-person arms", ViewmodelCamera.Layer, ShadowCastingMode.Off, part.slots);
                if (!color) continue;
                color.enabled = part.source.enabled;
                var anchor = part.source.probeAnchor;
                color.probeAnchor = anchor && anchor.IsChildOf(model.parent) ? CopyBone(anchor) : null;
                if (color is not SkinnedMeshRenderer skin) continue;
                var bones = skin.bones;
                for (int i = 0; i < bones.Length; i++) bones[i] = CopyBone(bones[i]);
                skin.bones = bones;
                skin.rootBone = CopyBone(skin.rootBone);
                skin.updateWhenOffscreen = true;
                var source = (SkinnedMeshRenderer)part.source;
                for (int shape = 0; shape < part.mesh.blendShapeCount; shape++)
                    skin.SetBlendShapeWeight(shape, source.GetBlendShapeWeight(shape));
            }
            _grip.PlaceViewShoulders(_skeleton);
            _shoulderRest = _skeleton.localPosition;
        }

        internal void Equip(GameObject mount, GameObject flash, WeaponDefinition weapon, FpsPresentationBank bank)
        {
            if (Mount) AppearancePresenter.Retire(Mount.gameObject);
            Mount = mount ? mount.transform : null;
            if (Mount) Mount.name = "Viewmodel item";
            _insert = Mount ? new AppearancePresenter.ReloadInsert(Mount, bank) : default;
            Flash = flash ? flash.GetComponent<MeshRenderer>() : null;
            FlashMesh = Flash ? flash.GetComponent<MeshFilter>().sharedMesh : null;
            _framing = Vector3.zero;
            if (weapon && weapon.Class != WeaponClass.Knife && weapon.Class != WeaponClass.Pistol)
            {
                // Carry the shoulders with the grip so framing never stretches the arms off their contacts.
                float stock = Mathf.Max(0f, weapon.Grip.z - weapon.ShoulderPad.z);
                float barrel = Mathf.Max(0f, weapon.Muzzle(true).z - weapon.Grip.z);
                float drop = (weapon.Optics != null ? .030f : .012f) + .09f * barrel;
                _framing = new Vector3(.12f + .08f * barrel, -drop, Mathf.Clamp(stock * .32f + .018f, .043f, .123f));
            }
            _skeleton.localPosition = _shoulderRest + _framing;
            _layer = -1;
        }

        internal void SetPass(bool offscreen)
        {
            int layer = offscreen ? ViewmodelCamera.Layer : AppearancePresenter.CharacterLayer;
            if (_layer == layer) return;
            _layer = layer;
            foreach (var node in Frame.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = layer;
            foreach (var renderer in Frame.GetComponentsInChildren<Renderer>(true))
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                FirstPersonVisibility.ConfigureLocalColor(renderer);
            }
            // The deferred composite draws the depthless additive flash once, over the private weapon depth.
            if (Flash) Flash.forceRenderingOff = offscreen;
        }

        internal void SetVisible(bool visible)
        {
            if (Frame.gameObject.activeSelf != visible) Frame.gameObject.SetActive(visible);
        }

        internal void Pose(Vector3 eye, Quaternion aim, WeaponDefinition weapon, bool device,
            float swing, in WeaponActionPose action, float sight, bool flash)
        {
            Frame.SetPositionAndRotation(eye, aim);
            if (!Mount) return;
            _insert.Apply(Mount, action.InsertOffset, action.Hinge, action.InsertRotation, action.SlideOffset);
            if (weapon) _grip.Pose(Frame, Mount, weapon, aim, true, swing, action, _insert.Bounds,
                eye: Frame.TransformPoint(_framing), sight: sight);
            else if (device) _grip.PoseDevice(Frame, Mount, aim, true, action);
            else _grip.PoseKnife(Frame, Mount, null, aim, true, 0f, action);
            if (Flash && Flash.gameObject.activeSelf != flash) Flash.gameObject.SetActive(flash);
        }

        internal void Release() => AppearancePresenter.Retire(Frame.gameObject);
    }
}
