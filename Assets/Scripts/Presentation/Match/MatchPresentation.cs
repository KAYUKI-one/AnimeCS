using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace AnimeCS.Play
{
    [CreateAssetMenu(menuName = "AnimeCS/界面与交火反馈")]
    public sealed class MatchPresentation : ScriptableObject
    {
        internal const float OutlineScale = .20f;
        internal const int RayWarmupRenders = 4;
        internal static void ConfigureContactShading(VolumeProfile profile)
        {
            if (!profile.TryGet<AmbientOcclusion>(out var ao)) ao = profile.Add<AmbientOcclusion>();
            ao.enabled.Override(SystemInfo.supportsComputeShaders && UniversalRenderPipeline.asset &&
                UniversalRenderPipeline.asset.mainLightShadowmapResolution >= 4096);
            ao.rayTracing.Override(false);
            ao.halfResolution.Override(true);
            ao.radius.Override(.32f);
            ao.intensity.Override(.52f);
            ao.directLightingStrength.Override(.12f);
        }

        internal static bool SupportsRayShadows => UniversalRenderPipeline.asset && UniversalRenderPipeline.asset.supportsRayTracing;

        internal static void ConfigureRayBias(VolumeProfile profile)
        {
            if (!profile.TryGet<RayTracingSettings>(out var settings)) settings = profile.Add<RayTracingSettings>(true);
            settings.rayBias.Override(.006f);
            settings.distantRayBias.Override(.030f);
            settings.extendCameraCulling.Override(true);
            settings.cullingMode.Override(RTASCullingMode.None);
        }

        internal static void SetShadowMode(Shadows shadows, bool traced, int characterMask)
        {
            shadows.rayTracing.Override(traced);
            shadows.characterLayerMask.Override(characterMask);
            shadows.dirShadowPenumbra.Override(.035f);
            shadows.characterNormalOffset.Override(.006f);
            shadows.characterHalfDirScale.Override(.65f);
            shadows.denoiser.Override(true);
            shadows.edgeAvoidingWaveletBlur.Override(true);
            shadows.perObjectShadowPenumbra.Override(.36f);
        }

        internal static bool FinishedRayWarmup(Camera rendered, Camera owner, ref int remaining) =>
            remaining > 0 && rendered == owner && owner.isActiveAndEnabled && --remaining == 0;

        [Header("UI Toolkit 布局")]
        public VisualTreeAsset lobby, hud;
        public StyleSheet theme;
        [InspectorName("大厅界面主题")] public StyleSheet lobbyTheme;
        public StyleSheet battleLoadingStyle;
        [Header("队伍大厅")]
        public GameObject lobbySet;
        [InspectorName("大厅背景材质")] public Material lobbyBackdrop;
        [InspectorName("角色脚下阴影")] public Material lobbyContactShadow;
        public AnimeCS.Content.WeaponDefinition lobbyWeapon;
        [Range(20f,55f)] public float lobbyFieldOfView = 29f;
        [Header("日光环境")] public Material daylightSky;
        public UnityEngine.Rendering.VolumeProfile daylightGrade;
        [InspectorName("大厅着色器预热")] public ShaderVariantCollection lobbyShaders;
        [InspectorName("对局着色器预热")] public ShaderVariantCollection matchShaders;
        [InspectorName("角色弹簧骨预设")] public StylizedCharacters.SecondaryMotionProfile secondaryMotion;
        [InspectorName("渲染查看色彩与辉光")] public UnityEngine.Rendering.VolumeProfile renderReviewGrade;
        [ColorUsage(false)] public Color skyLight = new Color(.76f,.81f,.86f), horizonLight=new Color(.53f,.56f,.60f), groundLight=new Color(.35f,.32f,.29f);
        [Range(.2f,3)] public float sunIntensity=1.36f;
        [Header("交火反馈")]
        [Range(0,1)] public float handlingMotion = 1;
        [Range(40f,80f)] public float viewmodelFieldOfView = 63f;
        [Range(0f,1f)] public float viewmodelZoomFollow = .15f;
        public bool hitConfirm = true;
        [InspectorName("第一人称长枪构图偏移（米）")] public Vector3 longGunViewOffset=new(.023f,-.034f,0);
        [Range(0,2)] public float cameraKickDegrees=.58f;
        public bool tracers = true, surfaceMarks = true, hitReaction = true;
        public Material tracerMaterial, impactMaterial;
        [InspectorName("枪口火光材质")] public Material muzzleMaterial;
        public AudioClip shotSound, suppressedSound, pistolSound, marksmanSound, alternateRifleSound, deviceBurstSound;
        [InspectorName("持物动作与音效库")] public HeldItemLibrary heldItems;
        public AudioClip[] bootSteps;
        public Material deviceBlast;
        public GameObject recoveryKit;
        [Range(.015f,.18f)] public float tracerSeconds = .055f;
        [Range(.003f,.09f)] public float tracerWidth = .025f;
        [Range(.03f,.4f)] public float markSize = .12f;
        [Range(1,4096)] public int maxMarks = 64;
        [Range(.06f,.50f)] public float flinchSeconds = .22f;
        [Range(0,20)] public float flinchDegrees = 9;
        [Range(0,12)] public float shotLiftDegrees = 4.2f;
        [Range(.05f,.4f)] public float shotReturnSeconds = .16f;
    }
}
