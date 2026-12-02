using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace AnimeCS.Play
{
    /// <summary>Owns the offscreen targets for the active local match view.</summary>
    internal sealed class ViewmodelCamera
    {
        internal const int Layer = 28;
        internal const int Mask = 1 << Layer;
        internal static ViewmodelCamera Active { get; private set; }
        internal static Camera FirstPersonWorld { get; private set; }
        internal readonly Camera World;
        internal Camera Camera { get; private set; }
        internal RTHandle Depth { get; private set; }
        internal RTHandle ColorTarget { get; private set; }
        internal RenderTargetInfo ColorInfo { get; private set; }
        internal int DepthFrame = -1;
        internal MeshRenderer Flash;
        internal Mesh FlashMesh;

        private readonly UniversalAdditionalCameraData _worldData;
        private UniversalRenderPipelineAsset _pipeline;
        private ScriptableRenderer _renderer;
        private UniversalAdditionalCameraData _data;
        private int _rendererIndex = -1;
        private RenderTexture _target;

        internal ViewmodelCamera(Camera world)
        {
            World = world;
            _worldData = world.GetUniversalAdditionalCameraData();
        }

        // The lower body remains visible when a scope hides the offscreen camera.
        internal void SetLocalBody(bool visible)
        {
            if (visible) FirstPersonWorld = World;
            else if (FirstPersonWorld == World) FirstPersonWorld = null;
        }

        // Graphics presets may change the active renderer during a match.
        internal bool Supported()
        {
            var pipeline = UniversalRenderPipeline.asset;
            var renderer = _worldData.scriptableRenderer;
            if (pipeline == _pipeline && renderer == _renderer) return _rendererIndex >= 0;
            _pipeline = pipeline;
            _renderer = renderer;
            _rendererIndex = -1;
            if (pipeline)
                for (int i = 0; i < pipeline.rendererDataList.Length; i++)
                {
                    if (pipeline.GetRenderer(i) != renderer) continue;
                    foreach (var feature in pipeline.rendererDataList[i].rendererFeatures)
                        if (feature is ViewmodelCompositeFeature && feature.isActive) _rendererIndex = i;
                    break;
                }
            if (_data && _rendererIndex >= 0) _data.SetRenderer(_rendererIndex);
            return _rendererIndex >= 0;
        }

        internal void Sync(float fov, float zoomFollow, float combatFov)
        {
            if (!Camera)
            {
                // Keep the gameplay camera hierarchy and its AudioListener independent.
                var go = new GameObject("ViewmodelCamera");
                go.transform.SetParent(World.transform.parent, false);
                Camera = go.AddComponent<Camera>();
                Camera.enabled = false;
                Camera.cullingMask = Mask;
                Camera.clearFlags = CameraClearFlags.SolidColor;
                Camera.backgroundColor = Color.clear;
                Camera.nearClipPlane = .025f;
                Camera.allowHDR = true;
                Camera.allowMSAA = false;
                Camera.useOcclusionCulling = false;
                _data = Camera.GetUniversalAdditionalCameraData();
                _data.renderType = CameraRenderType.Base;
                _data.SetRenderer(_rendererIndex);
                _data.renderPostProcessing = false;
                _data.antialiasing = AntialiasingMode.None;
            }

            int width = Mathf.Max(1, World.pixelWidth), height = Mathf.Max(1, World.pixelHeight);
            if (!_target || width != _target.width || height != _target.height) Resize(width, height);
            Camera.transform.SetPositionAndRotation(World.transform.position, World.transform.rotation);
            Camera.depth = Mathf.Floor(World.depth) - 1f;
            Camera.farClipPlane = World.farClipPlane;
            Camera.aspect = World.aspect;
            Camera.fieldOfView = Mathf.Clamp(fov + (World.fieldOfView - combatFov) * zoomFollow, 15f, 100f);
            _data.volumeLayerMask = _worldData.volumeLayerMask;
            _data.volumeTrigger = _worldData.volumeTrigger ? _worldData.volumeTrigger : World.transform;
            _data.renderShadows = _worldData.renderShadows;
            Active = this;
            Camera.enabled = true;
        }

        private void Resize(int width, int height)
        {
            ReleaseTargets();
            var desc = new RenderTextureDescriptor(width, height, GraphicsFormat.R16G16B16A16_SFloat,
                SystemInfo.GetGraphicsFormat(DefaultFormat.DepthStencil)) { msaaSamples = 1 };
            _target = new RenderTexture(desc) { name = "Viewmodel HDR", filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp };
            _target.Create();
            Camera.targetTexture = _target;
            // The camera target also has a depth/stencil attachment. Import just its color aspect.
            ColorTarget = RTHandles.Alloc(new RenderTargetIdentifier(_target), "Viewmodel HDR");
            ColorInfo = new RenderTargetInfo { width = width, height = height, volumeDepth = 1,
                msaaSamples = 1, format = desc.graphicsFormat };
            Depth = RTHandles.Alloc(width, height, colorFormat: GraphicsFormat.R32_SFloat,
                filterMode: FilterMode.Point, wrapMode: TextureWrapMode.Clamp, name: "Viewmodel private depth");
        }

        internal void Disable()
        {
            if (Active == this) Active = null;
            if (Camera) Camera.enabled = false;
            Flash = null;
            FlashMesh = null;
            ReleaseTargets();
        }

        private void ReleaseTargets()
        {
            DepthFrame = -1;
            if (Camera) Camera.targetTexture = null;
            ColorTarget?.Release();
            Depth?.Release();
            ColorTarget = Depth = null;
            if (!_target) return;
            _target.Release();
            Object.Destroy(_target);
            _target = null;
        }

        internal void Dispose()
        {
            SetLocalBody(false);
            Disable();
            if (Camera) Object.Destroy(Camera.gameObject);
        }
    }
}
