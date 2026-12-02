using System;
using AnimeCS.Content;
using UnityEngine;

namespace AnimeCS.Play
{
    internal enum FpsCue { Pistol, SuppressedPistol, Rifle, Smg, Shotgun, Sniper, MagOut, MagIn, BoltRack, Draw, DryFire, Casing, Impact, Concrete, Stone, Metal, Wood }
    internal enum CameraGait { Idle, CrouchWalk, Walk, Run }
    internal enum WeaponMotion { Idle, Run, Sprint, Shoot, Reload }

    public sealed class FpsPresentationBank : ScriptableObject
    {
        [Serializable] internal struct AudioGroup { public AudioClip[] clips; }
        [Serializable] internal struct CameraTrack { public float seconds; public Vector3[] rotation; }

        [Serializable]
        internal struct WeaponSample
        {
            public Vector3 body, angles, magazine, slide;
            public Quaternion magazineRotation;

            public static WeaponSample Blend(in WeaponSample a, in WeaponSample b, float t) => new()
            {
                body = Vector3.Lerp(a.body, b.body, t),
                angles = Vector3.Lerp(a.angles, b.angles, t),
                magazine = Vector3.Lerp(a.magazine, b.magazine, t),
                magazineRotation = Quaternion.Slerp(a.magazineRotation, b.magazineRotation, t),
                slide = Vector3.Lerp(a.slide, b.slide, t)
            };
        }

        [Serializable] internal struct WeaponTrack { public float seconds; public WeaponSample[] samples; }
        [Serializable] internal struct SlideMesh { public Mesh source, animated; }
        [SerializeField] internal AudioGroup[] audioGroups;
        [SerializeField] internal AnimationClip[] sourceClips;
        [SerializeField] internal CameraTrack[] cameraTracks;
        [SerializeField] internal WeaponTrack[] weaponTracks;
        [SerializeField] internal SlideMesh[] slides;

        private static FpsPresentationBank _loaded;
        internal static FpsPresentationBank Load() => _loaded ? _loaded : _loaded = Resources.Load<FpsPresentationBank>("FpsPresentationBank");

        internal AudioClip Sound(FpsCue cue)
        {
            var variants = audioGroups[(int)cue].clips;
            return variants.Length == 1 ? variants[0] : variants[UnityEngine.Random.Range(0, variants.Length)];
        }

        internal static FpsCue Fire(WeaponClass category, bool suppressed, string item)
        {
            if (item != null && item.IndexOf("shotgun", StringComparison.OrdinalIgnoreCase) >= 0) return FpsCue.Shotgun;
            return category switch
            {
                WeaponClass.Pistol => suppressed ? FpsCue.SuppressedPistol : FpsCue.Pistol,
                WeaponClass.Smg => FpsCue.Smg,
                WeaponClass.HeavySniper or WeaponClass.LightSniper => FpsCue.Sniper,
                _ => FpsCue.Rifle
            };
        }

        internal Mesh SlidingMesh(Mesh source)
        {
            foreach (var slide in slides) if (slide.source == source) return slide.animated;
            return null;
        }

        internal Vector3 CameraRotation(CameraGait gait, float phase)
        {
            var keys = cameraTracks[(int)gait].rotation;
            float frame = Mathf.Repeat(phase, 1f) * (keys.Length - 1);
            int i = (int)frame;
            return Vector3.Lerp(keys[i], keys[Mathf.Min(i + 1, keys.Length - 1)], frame - i);
        }

        internal WeaponSample Sample(WeaponMotion motion, float normalized)
        {
            var keys = weaponTracks[(int)motion].samples;
            float frame = Mathf.Clamp01(normalized) * (keys.Length - 1);
            int i = (int)frame;
            return WeaponSample.Blend(keys[i], keys[Mathf.Min(i + 1, keys.Length - 1)], frame - i);
        }

        internal float Seconds(WeaponMotion motion) => weaponTracks[(int)motion].seconds;
    }
}
