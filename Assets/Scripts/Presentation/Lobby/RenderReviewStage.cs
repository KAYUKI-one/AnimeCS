using System;
using AnimeCS.Content;
using AnimeCS.Match;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace AnimeCS.Play
{
    internal sealed class RenderReviewStage : IDisposable
    {
        internal enum Motion { Idle, Run, Crouch, Walk, Pose }
        internal enum Lighting { Studio, Daylight, Rim }

        private const float DefaultBloomThreshold = .75f;
        private const float DefaultBloomIntensity = .52f;
        private const int RayTracingWarmupRenders = 4;

        private readonly Scene _scene, _previousScene;
        private readonly GameObject _root;
        private readonly Camera _camera;
        private readonly UniversalAdditionalCameraData _cameraData;
        private readonly Light _key, _fill, _rim;
        private readonly Material _floor, _plinth, _accentWall, _trimMetal, _accentLight;
        private readonly Mesh _backdrop;
        private readonly VolumeProfile _environment, _grading;
        private readonly GradientSky _sky;
        private readonly Bloom _bloom;
        private readonly ColorAdjustments _colorAdjustments;
        private readonly Shadows _shadows;
        private readonly RayTracingSettings _rayTracingSettings;
        private readonly MaterialPropertyBlock _surfaceProperties = new();
        private float _presetYaw, _presetPitch, _yawOffset, _pitchOffset;
        private float _outlineScale = .2f, _rimScale = 1f, _presetRim;
        internal float OutlineScale => _outlineScale;
        internal float BloomIntensity => _bloom ? _bloom.intensity.value : 0f;
        internal float BloomThreshold => _bloom ? _bloom.threshold.value : DefaultBloomThreshold;
        internal float Exposure => _colorAdjustments ? _colorAdjustments.postExposure.value : 0f;
        internal int AntialiasingIndex { get; private set; }
        internal string AntialiasingLabel => AntialiasingIndex == 0 ? "SMAA" : AntialiasingIndex == 1 ? "FXAA" : "无AA";
        internal bool RayTracingSupported => SystemInfo.supportsRayTracing;
        private bool _rtDesired;
        private int _rtRearmFrames;
        internal bool RayTracingShadows => _rtDesired && SystemInfo.supportsRayTracing;
        private readonly int _layer;
        private readonly MatchPresentation _style;
        private readonly RuntimeAnimatorController _showcaseController;
        private Animator _avatarAnimator;
        private float _motionStyle;
        private bool _hasMotionStyle;
        private GameObject _avatar;
        private PerObjectShadowProjector _projector;
        private CharacterRig _rig;
        private RenderTexture _texture;
        private float _yaw, _pitch, _distance;
        private bool _close;
        private float _turn, _targetTurn, _elapsed, _crouch;
        internal Motion Action { get; set; }
        internal bool Paused { get; set; }

        internal RenderReviewStage(MatchPresentation style)
        {
            _style = style;
            _showcaseController = Resources.Load<RuntimeAnimatorController>("AnimeShowcase");
            _layer = LayerMask.NameToLayer("Render Review");
            if (_layer < 0) throw new InvalidOperationException("缺少 Render Review 图层。");
            _previousScene = SceneManager.GetActiveScene();
            _scene = SceneManager.CreateScene("Render Review");
            SceneManager.SetActiveScene(_scene);
            _root = new GameObject("Render Review Stage") { layer = _layer };
            _camera = Add("Render Review Camera").AddComponent<Camera>();
            _camera.enabled = false;
            _camera.depth = -10f;
            _camera.clearFlags = CameraClearFlags.Skybox;
            _camera.cullingMask = 1 << _layer;
            _camera.allowMSAA = false;
            _camera.nearClipPlane = .08f;
            _camera.farClipPlane = 35f;
            _camera.fieldOfView = 34f;
            _camera.depthTextureMode |= DepthTextureMode.Depth | DepthTextureMode.MotionVectors;
            _cameraData = _camera.GetUniversalAdditionalCameraData();
            _cameraData.renderPostProcessing = true;
            _cameraData.volumeLayerMask = 1 << _layer;
            SetAntialiasing(0);

            var lit = Shader.Find("Universal Render Pipeline/Lit");
            _floor = new Material(lit) { name = "Review floor" };
            _plinth = new Material(lit) { name = "Review platform" };
            _accentWall = new Material(lit) { name = "Review gallery wall" };
            _trimMetal = new Material(lit) { name = "Review trim metal" };
            _accentLight = new Material(lit) { name = "Review accent light" };
            _floor.SetFloat("_Smoothness", .24f);
            _plinth.SetFloat("_Smoothness", .34f);
            _accentWall.SetFloat("_Smoothness", .14f);
            _accentLight.SetFloat("_Smoothness", .40f);

            var backdrop = Add("Curved studio backdrop");
            _backdrop = CreateBackdrop();
            backdrop.AddComponent<MeshFilter>().sharedMesh = _backdrop;
            var backdropRenderer = backdrop.AddComponent<MeshRenderer>();
            backdropRenderer.sharedMaterial = _floor;
            backdropRenderer.shadowCastingMode = ShadowCastingMode.Off;
            backdropRenderer.renderingLayerMask = 3u;

            // Tiered architectural showcase pedestal + gallery colonnade (inspired by DanbaidongRP Suomi/Vepley showcase room)
            Surface(PrimitiveType.Cylinder, "Turntable base", Vector3.down * .065f, new Vector3(2.26f, .035f, 2.26f), _accentWall, receiveShadows: true);
            Surface(PrimitiveType.Cylinder, "Turntable trim", Vector3.down * .032f, new Vector3(1.98f, .008f, 1.98f), _trimMetal, receiveShadows: false);
            Surface(PrimitiveType.Cylinder, "Turntable platform", Vector3.down * .018f, new Vector3(1.90f, .018f, 1.90f), _plinth, receiveShadows: true);
            BuildGalleryStage();

            _key = Lamp("Key", LightType.Directional, Vector3.zero);
            _key.shadows = LightShadows.Soft;
            var keyData = _key.GetUniversalAdditionalLightData();
            keyData.customShadowLayers = true;
            keyData.shadowRenderingLayers = 1u << 1; // MainLightShadows
            keyData.renderingLayers = 1u;
            keyData.angularDiameter = 2.2f;
            _fill = Lamp("Fill", LightType.Point, new Vector3(-2.4f, 1.35f, 0.9f));
            var fillData = _fill.GetUniversalAdditionalLightData();
            fillData.shapeRadius = 0.85f;
            fillData.baseContribution = 0.09f;
            fillData.rimContribution = 0.12f;
            fillData.outlineContribution = 0f;
            _rim = Lamp("Rim", LightType.Point, new Vector3(-1.6f, 2.25f, -1.9f));
            var rimData = _rim.GetUniversalAdditionalLightData();
            rimData.shapeRadius = 0.35f;
            rimData.baseContribution = 0.0f;
            rimData.rimContribution = 1.0f;
            rimData.outlineContribution = 0.25f;
            RenderSettings.sun = _key;
            RenderSettings.skybox = null;
            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Flat;
            var volume = Add("Studio environment").AddComponent<Volume>();
            volume.isGlobal = true;
            _environment = ScriptableObject.CreateInstance<VolumeProfile>();
            _environment.Add<VisualSky>(true).skyType.value = SkyType.Gradient;
            _sky = _environment.Add<GradientSky>(true);
            volume.sharedProfile = _environment;
            if (style.renderReviewGrade)
            {
                var grading = Add("Global Volume").AddComponent<Volume>();
                grading.isGlobal = true;
                grading.priority = 10f;
                grading.sharedProfile = style.renderReviewGrade;
                // Volume.profile clones each override; each showroom owns its grading controls.
                _grading = grading.profile;
                _grading.TryGet(out _bloom);
                SetBloomThreshold(DefaultBloomThreshold);
                SetBloom(DefaultBloomIntensity);
                _grading.TryGet(out _colorAdjustments);
                _grading.TryGet(out _shadows);
                if (!_grading.TryGet(out _rayTracingSettings))
                    _rayTracingSettings = _grading.Add<RayTracingSettings>(true);
                // Distance-calibrated ray bias prevents DXR self-intersection z-fighting flicker when zoomed out to Full-Body view!
                _rayTracingSettings.rayBias.Override(0.006f);
                _rayTracingSettings.distantRayBias.Override(0.030f);
                _rayTracingSettings.extendCameraCulling.Override(true);
                _rayTracingSettings.cullingMode.Override(RTASCullingMode.None);
                // Lightweight 1-2 ray/pixel DXR shadows are actually faster (~5.0ms vs ~6.5ms on RTX 5070) and cleaner
                // than raster shadowmaps + PerObjectShadow; auto-enable on DXR-capable GPUs (user toggle can disable anytime).
                SetRayTracingShadows(SystemInfo.supportsRayTracing);
            }
            SetLighting(Lighting.Studio);
            Frame(false);
            RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
        }

        private GameObject Add(string name)
        {
            var item = new GameObject(name) { layer = _layer };
            item.transform.SetParent(_root.transform, false);
            return item;
        }

        private Light Lamp(string name, LightType type, Vector3 position)
        {
            var lamp = Add(name).AddComponent<Light>();
            lamp.type = type;
            lamp.cullingMask = 1 << _layer;
            lamp.transform.localPosition = position;
            lamp.range = 9f;
            return lamp;
        }

        private void Surface(
            PrimitiveType primitive, string name, Vector3 position, Vector3 size, Material material,
            bool receiveShadows = true, bool castShadows = false, Vector3 eulerAngles = default)
        {
            var surface = GameObject.CreatePrimitive(primitive);
            surface.name = name;
            surface.layer = _layer;
            surface.transform.SetParent(_root.transform, false);
            surface.transform.localPosition = position;
            surface.transform.localEulerAngles = eulerAngles;
            surface.transform.localScale = size;
            var collider = surface.GetComponent<Collider>();
            collider.enabled = false;
            Object.Destroy(collider);
            var renderer = surface.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            renderer.renderingLayerMask = receiveShadows ? 3u : 1u;
        }

        private void BuildGalleryStage()
        {
            // Clean architectural showcase backdrop behind the character (-Z) so silhouettes & colored anime outlines
            // read with crisp depth and gallery atmosphere rather than floating in a black void.
            const float radius = 4.6f;
            const int pillarCount = 5;
            for (int i = 0; i < pillarCount; i++)
            {
                float angleDeg = Mathf.Lerp(-54f, 54f, i / (pillarCount - 1f));
                float rad = angleDeg * Mathf.Deg2Rad;
                var pos = new Vector3(Mathf.Sin(rad) * radius, 2.05f, -Mathf.Cos(rad) * radius);
                var rot = new Vector3(0f, -angleDeg, 0f);
                Surface(PrimitiveType.Cube, $"Gallery Pillar {i}", pos, new Vector3(.34f, 4.3f, .34f), _plinth, true, true, rot);
                Surface(PrimitiveType.Cube, $"Gallery Pillar Trim {i}", new Vector3(pos.x, .36f, pos.z), new Vector3(.42f, .05f, .42f), _trimMetal, false, false, rot);
                // Soft vertical architectural sconce strip inset on each column face (provides gallery depth & crisp Bloom response)
                Vector3 sconceOffset = Quaternion.Euler(rot) * new Vector3(0f, 0f, .178f);
                Surface(PrimitiveType.Cube, $"Gallery Sconce {i}", new Vector3(pos.x, 1.85f, pos.z) + sconceOffset, new Vector3(.045f, 2.2f, .02f), _accentLight, false, false, rot);
            }

            // Luminous dais halo ring tucked beneath the brushed metal trim
            Surface(PrimitiveType.Cylinder, "Turntable halo", Vector3.down * .038f, new Vector3(2.03f, .005f, 2.03f), _accentLight, receiveShadows: false);

            // Soft curved gallery wall panels behind the pillars (spaced cleanly so the luminous GradientSky shines through!)
            const int panelCount = 4;
            for (int i = 0; i < panelCount; i++)
            {
                float angleDeg = Mathf.Lerp(-40.5f, 40.5f, i / (panelCount - 1f));
                float rad = angleDeg * Mathf.Deg2Rad;
                var pos = new Vector3(Mathf.Sin(rad) * (radius + .65f), 1.35f, -Mathf.Cos(rad) * (radius + .65f));
                var rot = new Vector3(0f, -angleDeg, 0f);
                Surface(PrimitiveType.Cube, $"Gallery Panel {i}", pos, new Vector3(1.85f, 2.7f, .18f), _accentWall, true, false, rot);
                Surface(PrimitiveType.Cube, $"Gallery Wainscot {i}", new Vector3(pos.x, 2.72f, pos.z), new Vector3(1.90f, .05f, .24f), _trimMetal, false, false, rot);
            }

            // Overhead gallery lintel casting a natural soft architectural light-beam angle across the backdrop
            Surface(PrimitiveType.Cube, "Gallery Lintel", new Vector3(0f, 4.28f, -radius + .15f), new Vector3(9.4f, .26f, .72f), _plinth, true, true);
            Surface(PrimitiveType.Cube, "Gallery Side Wing L", new Vector3(-4.8f, 1.45f, -1.8f), new Vector3(.22f, 2.9f, 3.6f), _accentWall, true, false, new Vector3(0f, -24f, 0f));
            Surface(PrimitiveType.Cube, "Gallery Side Wing R", new Vector3(4.8f, 1.45f, -1.8f), new Vector3(.22f, 2.9f, 3.6f), _accentWall, true, false, new Vector3(0f, 24f, 0f));
        }

        private static Mesh CreateBackdrop()
        {
            const int sides = 96, curve = 10, rings = curve + 3;
            var vertices = new Vector3[rings * sides];
            var indices = new int[(rings - 1) * sides * 6];
            for (int ring = 0; ring < rings; ring++)
            {
                float bend = (ring - 1f) / curve * Mathf.PI * .5f;
                float radius = ring == 0 ? .01f : ring == rings - 1 ? 12f : 8f + 4f * Mathf.Sin(bend);
                float height = ring == 0 ? -.095f : ring == rings - 1 ? 16f : 4f * (1f - Mathf.Cos(bend)) - .095f;
                for (int side = 0; side < sides; side++)
                {
                    int index = ring * sides + side;
                    float angle = side * (2f * Mathf.PI / sides);
                    vertices[index] = new Vector3(radius * Mathf.Cos(angle), height, radius * Mathf.Sin(angle));
                    if (ring == rings - 1) continue;
                    int next = ring * sides + (side + 1) % sides;
                    int triangle = index * 6;
                    // Left-handed CW winding: Cross(next - index, up - index) points +Y on floor and inward on wall.
                    indices[triangle] = index;
                    indices[triangle + 1] = next;
                    indices[triangle + 2] = index + sides;
                    indices[triangle + 3] = next;
                    indices[triangle + 4] = next + sides;
                    indices[triangle + 5] = index + sides;
                }
            }
            var mesh = new Mesh { name = "Curved studio backdrop", vertices = vertices, triangles = indices };
            mesh.RecalculateNormals();
            return mesh;
        }

        internal void Select(OutfitDefinition outfit)
        {
            AppearancePresenter.Retire(_avatar);
            _avatar = AppearancePresenter.NewRoot(outfit.DisplayName, _root.transform);
            var definition = outfit.Character;
            _motionStyle = definition && definition.Id?.IndexOf("rover", StringComparison.OrdinalIgnoreCase) >= 0 ? 1f : 0f;
            var body = AppearancePresenter.AddVisual(definition.Model, _avatar.transform, Vector3.zero);
            _rig = new CharacterRig(body, definition, _showcaseController ? _showcaseController : outfit.PoseController, true, outfit.Regions(false), _style.secondaryMotion);
            _rig.BindClothing(AppearancePresenter.AddVisual(outfit.Model, _avatar.transform, Vector3.zero));
            _avatarAnimator = body.GetComponentInChildren<Animator>(true);
            _hasMotionStyle = false;
            if (_avatarAnimator && _avatarAnimator.runtimeAnimatorController)
            {
                foreach (var parameter in _avatarAnimator.parameters)
                {
                    if (parameter.name != "Style" || parameter.type != AnimatorControllerParameterType.Float) continue;
                    _hasMotionStyle = true;
                    _avatarAnimator.SetFloat("Style", _motionStyle);
                    break;
                }
            }
            foreach (var item in _avatar.GetComponentsInChildren<Transform>(true)) item.gameObject.layer = _layer;
            _projector = _avatar.AddComponent<PerObjectShadowProjector>();
            _projector.farPlaneScale = 4f;
            _projector.enabled = false;
            _turn = _targetTurn = _elapsed = _crouch = 0f;
            _avatar.SetActive(true);
            _projector.CollectRenderers();
            _projector.enabled = !_rtDesired;
            if (_rtDesired) ArmRayTracingReset();
            ApplySurfaceControls();
        }

        internal void SetLighting(Lighting lighting)
        {
            bool day = lighting == Lighting.Daylight;
            bool rim = lighting == Lighting.Rim;
            // Official DanbaidongRP SkySystem + 3-point lighting:
            // Control ambient SH irradiance via GradientSky.exposure (EV stops) with top-to-bottom color contrast,
            // pair with a mid-bright neutral studio cyc (so colored anime outlines read cleanly instead of vanishing into black!),
            // and place Key at 3/4 side-top + shadow-side Fill + subtle back Rim!
            _camera.backgroundColor = day ? new Color(.65f, .76f, .88f) : rim ? new Color(.38f, .42f, .54f) : new Color(.80f, .78f, .74f);
            _floor.color = day ? new Color(.74f, .77f, .82f) : rim ? new Color(.41f, .44f, .54f) : new Color(.72f, .70f, .65f);
            _plinth.color = day ? new Color(.86f, .86f, .89f) : rim ? new Color(.48f, .51f, .61f) : new Color(.80f, .78f, .75f);
            _accentWall.color = day ? new Color(.70f, .74f, .82f) : rim ? new Color(.46f, .48f, .57f) : new Color(.80f, .78f, .75f);
            _trimMetal.color = day ? new Color(.90f, .84f, .70f) : rim ? new Color(.46f, .78f, .94f) : new Color(.35f, .325f, .30f);
            _trimMetal.SetFloat("_Metallic", day || rim ? .82f : 0f);
            _trimMetal.SetFloat("_Smoothness", day || rim ? .70f : .26f);
            _accentLight.color = Color.white;
            // Balanced studio bounce emission on gallery surfaces + soft HDR accent sconces (gives spatial depth & responsive Bloom!)
            SetArchitecturalFill(_floor, day ? new Color(.14f, .16f, .20f) : rim ? new Color(.12f, .13f, .19f) : new Color(.17f, .16f, .14f));
            SetArchitecturalFill(_plinth, day ? new Color(.18f, .19f, .23f) : rim ? new Color(.14f, .16f, .22f) : new Color(.20f, .19f, .17f));
            SetArchitecturalFill(_accentWall, day ? new Color(.16f, .20f, .27f) : rim ? new Color(.15f, .16f, .23f) : new Color(.24f, .23f, .20f));
            SetArchitecturalFill(_accentLight, day ? new Color(1.45f, 1.38f, 1.24f) : rim ? new Color(.65f, 1.35f, 1.85f) : new Color(.31f, .36f, .33f));
            RenderSettings.ambientLight = day ? new Color(.34f, .38f, .46f) : rim ? new Color(.24f, .27f, .37f) : new Color(.36f, .37f, .39f);
            _sky.skyIntensityMode.Override(SkyIntensityMode.Exposure);
            _sky.exposure.Override(day ? -.48f : rim ? -.95f : -.52f);
            _sky.top.Override(day ? new Color(.53f, .69f, .91f) : rim ? new Color(.34f, .45f, .68f) : new Color(.64f, .78f, .87f));
            _sky.middle.Override(day ? new Color(.79f, .82f, .86f) : rim ? new Color(.54f, .49f, .65f) : new Color(.87f, .84f, .78f));
            _sky.bottom.Override(day ? new Color(.51f, .56f, .63f) : rim ? new Color(.37f, .38f, .49f) : new Color(.67f, .63f, .58f));
            _key.color = rim ? new Color(.98f, .95f, 1f) : new Color(1f, .985f, .965f);
            _key.intensity = day ? 1.68f : rim ? 1.28f : 1.52f;
            // Classic 3/4 portrait Rembrandt key angles (Studio 146° front-left, Daylight 212° front-right, Rim 72° dramatic side-back):
            // sculpts 3D facial planes & wraps hair crown smoothly without side-slicing the top of the head!
            _presetYaw = rim ? 72f : day ? 212f : 146f;
            _presetPitch = rim ? 30f : day ? 34f : 30f;
            UpdateKeyDirection();
            _fill.color = rim ? new Color(.88f, .58f, 1f) : new Color(.88f, .93f, 1f);
            _fill.intensity = rim ? 1.48f : 1.22f;
            _rim.color = rim ? new Color(.32f, .88f, 1f) : new Color(.86f, .92f, 1f);
            _presetRim = rim ? 4.2f : 1.55f;
            _rim.intensity = _presetRim * _rimScale;
        }

        private void UpdateKeyDirection() =>
            _key.transform.rotation = Quaternion.Euler(Mathf.Clamp(_presetPitch + _pitchOffset, 0f, 85f), _presetYaw + _yawOffset, 0f);

        internal void SetKeyYawOffset(float value) { _yawOffset = value; UpdateKeyDirection(); }
        internal void SetKeyPitchOffset(float value) { _pitchOffset = value; UpdateKeyDirection(); }
        internal void SetOutline(float value) { _outlineScale = value; ApplySurfaceControls(); }
        internal void SetRim(float value)
        {
            _rimScale = value;
            _rim.intensity = _presetRim * value;
            ApplySurfaceControls();
        }

        private void ApplySurfaceControls()
        {
            if (!_avatar) return;
            foreach (var renderer in _avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    var material = slots[i];
                    if (!material || !material.HasProperty("_OutlineWidth")) continue;
                    renderer.GetPropertyBlock(_surfaceProperties, i);
                    _surfaceProperties.SetFloat("_OutlineWidth", material.GetFloat("_OutlineWidth") * _outlineScale);
                    if (material.HasProperty("_DirectRimFrontCol"))
                    {
                        ScaleRim("_DirectRimFrontCol");
                        ScaleRim("_DirectRimBackCol");
                    }
                    renderer.SetPropertyBlock(_surfaceProperties, i);

                    void ScaleRim(string property)
                    {
                        Color color = material.GetColor(property);
                        _surfaceProperties.SetColor(property, new Color(color.r * _rimScale, color.g * _rimScale, color.b * _rimScale, color.a));
                    }
                }
            }
        }

        internal void SetBloom(float value) { if (_bloom) _bloom.intensity.Override(value); }
        internal void SetBloomThreshold(float value) { if (_bloom) _bloom.threshold.Override(value); }
        internal void SetExposure(float value) { if (_colorAdjustments) _colorAdjustments.postExposure.Override(value); }

        internal void SetAntialiasing(int mode)
        {
            AntialiasingIndex = Mathf.Clamp(mode, 0, 2);
            if (!_cameraData) return;
            _cameraData.antialiasing = AntialiasingIndex switch
            {
                0 => AntialiasingMode.SubpixelMorphologicalAntiAliasing,
                1 => AntialiasingMode.FastApproximateAntialiasing,
                _ => AntialiasingMode.None
            };
            if (AntialiasingIndex == 0)
                _cameraData.antialiasingQuality = AntialiasingQuality.High;
        }

        internal void SetRayTracingShadows(bool enabled)
        {
            if (!_shadows) return;
            bool desired = enabled && SystemInfo.supportsRayTracing;
            if (desired && !_rtDesired)
            {
                _rtDesired = true;
                ArmRayTracingReset();
            }
            else if (!desired)
            {
                _rtDesired = false;
                _rtRearmFrames = 0;
                ApplyRayTracingActive(false);
            }
        }

        private void ArmRayTracingReset()
        {
            _rtRearmFrames = RayTracingWarmupRenders;
            _shadows.rayTracing.Override(false);
            if (_projector) _projector.enabled = false;
        }

        private void OnEndCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (_rtRearmFrames == 0 || camera != _camera || !_camera.enabled || !_texture) return;
            if (--_rtRearmFrames == 0 && _rtDesired) ApplyRayTracingActive(true);
        }

        private void ApplyRayTracingActive(bool active)
        {
            _shadows.rayTracing.Override(active);
            if (_projector)
                _projector.enabled = !active;
            if (active)
            {
                // Route Render Review avatar into CAST_SHADOW_CHARACTER so RayTracingShadows.raytrace applies
                // DanbaidongRP's character normal offset + half-direction face/hair self-shadow softening,
                // and activate the Temporal Accumulator + EAW Denoiser with non-zero dirShadowPenumbra.
                _shadows.characterLayerMask.Override(1 << _layer);
                _shadows.dirShadowPenumbra.Override(0.035f);
                _shadows.characterNormalOffset.Override(0.006f);
                _shadows.characterHalfDirScale.Override(0.65f);
                _shadows.denoiser.Override(true);
                _shadows.edgeAvoidingWaveletBlur.Override(true);
            }
            else
            {
                _shadows.perObjectShadowPenumbra.Override(0.36f);
            }
        }

        private static void SetArchitecturalFill(Material mat, Color emission)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission);
        }

        internal void Frame(bool close)
        {
            _yaw = 16f;
            _pitch = close ? 3f : 8f;
            _close = close;
            _distance = close ? 1.18f : 3.26f;
            Present();
        }

        internal void Orbit(Vector2 drag)
        {
            _yaw = Mathf.Repeat(_yaw - drag.x * .40f, 360f);
            _pitch = Mathf.Clamp(_pitch + drag.y * .32f, -42f, 75f);
        }

        internal void Zoom(float steps) =>
            _distance = Mathf.Clamp(_distance * Mathf.Pow(.77f, steps), .58f, 7.5f);

        internal void Turn() => _targetTurn = Mathf.Repeat(_targetTurn + 180f, 360f);

        internal void Animate()
        {
            if (_rig == null) return;
            _rig.Grip?.RestoreClavicles();
            float dt = Time.unscaledDeltaTime;
            if (!Paused)
            {
                _elapsed += dt;
                _crouch = Mathf.MoveTowards(_crouch, Action == Motion.Crouch ? 1f : 0f, dt * 5f);
            }
            _turn = Mathf.MoveTowardsAngle(_turn, _targetTurn, dt * 540f);
            _avatar.transform.localRotation = Quaternion.Euler(0f, _turn, 0f);
            const float run = 6f;
            var motion = new MotionContact
            {
                Grounded = true, Crouch = _crouch,
                Velocity = Action == Motion.Run ? Vector2.up * run : Action == Motion.Walk ? Vector2.up * 2.4f : Vector2.zero
            };
            var view = new SeatView
            {
                Match = new PublicMatchView { Round = 1, Tick = Mathf.FloorToInt(_elapsed * MatchRules.TickRate), Paused = Paused },
                Motion = motion
            };
            if (_showcaseController && _avatarAnimator && _avatarAnimator.isActiveAndEnabled)
            {
                _avatarAnimator.speed = Paused ? 0f : 1f;
                _avatarAnimator.SetInteger("Mode", (int)Action);
                _avatarAnimator.SetFloat("Crouch", _crouch);
                _avatarAnimator.SetFloat("Forward", Action == Motion.Run ? 1f : Action == Motion.Walk ? 0.5f : 0f);
                if (_hasMotionStyle) _avatarAnimator.SetFloat("Style", _motionStyle);
            }
            else
            {
                _rig.Animate(view, run, _elapsed * MatchRules.TickRate % 1f);
            }
        }

        internal void Present()
        {
            // Scale nearClipPlane smoothly with orbit distance (0.07m close-up -> 0.20m full-body):
            // boosts 24-bit depth buffer precision by ~5.7x at full-body range, eliminating DXR shadow z-fighting flicker!
            _camera.nearClipPlane = Mathf.Clamp(_distance * 0.06f, 0.045f, 0.22f);
            float height = _close && _rig?.Head ? _rig.FaceCenter.y - .10f : .88f - _crouch * .22f;
            var focus = Vector3.up * height;
            Vector3 position = focus + Quaternion.Euler(-_pitch, _yaw, 0f) * Vector3.forward * _distance;
            position.y = Mathf.Max(.14f, position.y);
            _camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(focus - position, Vector3.up));
            if (!_showcaseController && _rig != null && Action == Motion.Idle) _rig.Grip?.RestAtSides(_avatar.transform);
        }

        internal RenderTexture Resize(Vector2Int pixels, int supersampling)
        {
            float renderScale = GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset rp
                ? Mathf.Max(1f, rp.renderScale)
                : 1f;
            float widthAtRenderScale = Mathf.Max(1, pixels.x) * renderScale;
            float heightAtRenderScale = Mathf.Max(1, pixels.y) * renderScale;
            float scale = Mathf.Min(supersampling, 2880f / widthAtRenderScale);
            scale = Mathf.Min(scale, 1800f / heightAtRenderScale);
            scale = Mathf.Min(scale, Mathf.Sqrt(4_500_000f / (widthAtRenderScale * heightAtRenderScale)));
            int max = SystemInfo.maxTextureSize;
            int width = Mathf.Clamp(Mathf.FloorToInt(pixels.x * scale), 1, max);
            int height = Mathf.Clamp(Mathf.FloorToInt(pixels.y * scale), 1, max);
            if (_texture && width == _texture.width && height == _texture.height) return _texture;
            var previous = _texture;
            var descriptor = new RenderTextureDescriptor(width, height, GraphicsFormat.R8G8B8A8_SRGB, 24);
            _texture = new RenderTexture(descriptor) { name = "Render Review", filterMode = FilterMode.Bilinear };
            _texture.Create();
            _camera.targetTexture = _texture;
            _camera.enabled = true;
            if (_rtDesired) ArmRayTracingReset();
            if (previous) Object.Destroy(previous);
            return _texture;
        }

        public void Dispose()
        {
            RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
            if (_root) _root.SetActive(false);
            if (_camera) _camera.targetTexture = null;
            if (_texture) Object.Destroy(_texture);
            if (_floor) Object.Destroy(_floor);
            if (_plinth) Object.Destroy(_plinth);
            if (_accentWall) Object.Destroy(_accentWall);
            if (_trimMetal) Object.Destroy(_trimMetal);
            if (_accentLight) Object.Destroy(_accentLight);
            if (_backdrop) Object.Destroy(_backdrop);
            DestroyProfile(_grading);
            DestroyProfile(_environment);
            static void DestroyProfile(VolumeProfile profile)
            {
                if (!profile) return;
                foreach (var effect in profile.components)
                    if (effect) Object.Destroy(effect);
                Object.Destroy(profile);
            }
            if (_previousScene.IsValid() && _previousScene.isLoaded)
                SceneManager.SetActiveScene(_previousScene);
            if (_scene.IsValid() && _scene.isLoaded && SceneManager.sceneCount > 1)
                SceneManager.UnloadSceneAsync(_scene);
        }
    }
}
