using StylizedCharacters;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace AnimeCS.Play
{
    public sealed class ViewmodelCompositeFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader compositeShader;
        private Material _material;
        private ViewmodelPass _capture, _composite;
        private LocalShadowPass _localShadows;

        public override void Create()
        {
            CoreUtils.Destroy(_material);
            _material = compositeShader ? CoreUtils.CreateEngineMaterial(compositeShader) : null;
            _localShadows = new LocalShadowPass(_material);
            _capture = new ViewmodelPass(true, _material);
            _composite = new ViewmodelPass(false, _material);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            var view = ViewmodelCamera.Active;
            if (!_material) return;
            var camera = renderingData.cameraData.camera;
            if (camera == ViewmodelCamera.FirstPersonWorld || camera == view?.Camera)
                renderer.EnqueuePass(_localShadows);
            if (view == null) return;
            if (camera == view.Camera) renderer.EnqueuePass(_capture);
            else if (camera == view.World && view.DepthFrame == Time.frameCount) renderer.EnqueuePass(_composite);
        }

        protected override void Dispose(bool disposing) => CoreUtils.Destroy(_material);

        // PBRToon samples the screen-space shadow texture directly in CharacterForward.
        // Keep the original caster in world shadows and mask only the visible local receivers.
        private sealed class LocalShadowPass : ScriptableRenderPass
        {
            private static readonly ShaderTagId GBuffer = new("UniversalGBuffer");
            private static readonly int ProjectedShadows = Shader.PropertyToID("_PerObjectScreenSpaceShadowmapTexture");
            private readonly Material _material;
            private sealed class PassData { internal RendererListHandle receivers; }

            internal LocalShadowPass(Material material)
            {
                _material = material;
                renderPassEvent = RenderPassEvent.BeforeRenderingDeferredLights + 1;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                if (!resources.screenSpaceShadowsTexture.IsValid()) return;
                var camera = frameData.Get<UniversalCameraData>().camera;
                using var builder = graph.AddRasterRenderPass<PassData>("First-person shadow receivers", out var pass);
                if (camera == ViewmodelCamera.Active?.Camera)
                {
                    builder.SetRenderAttachment(resources.screenSpaceShadowsTexture, 0, AccessFlags.WriteAll);
                    builder.SetGlobalTextureAfterPass(graph.defaultResources.whiteTexture, ProjectedShadows);
                    builder.SetRenderFunc(static (PassData _, RasterGraphContext ctx) =>
                        ctx.cmd.ClearRenderTarget(RTClearFlags.Color, Color.white, 1f, 0));
                    return;
                }

                var drawing = new DrawingSettings(GBuffer, new SortingSettings(camera))
                    { overrideMaterial = _material, overrideMaterialPassIndex = 2, enableInstancing = true };
                var filter = new FilteringSettings(RenderQueueRange.opaque, camera.cullingMask,
                    FirstPersonVisibility.FirstPersonColorRenderingLayer);
                pass.receivers = graph.CreateRendererList(new RendererListParams(
                    frameData.Get<UniversalRenderingData>().cullResults, drawing, filter));
                builder.UseRendererList(pass.receivers);
                builder.SetRenderAttachment(resources.screenSpaceShadowsTexture, 0, AccessFlags.ReadWrite);
                builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.Read);
                builder.SetRenderFunc(static (PassData data, RasterGraphContext ctx) => ctx.cmd.DrawRendererList(data.receivers));
            }
        }

        private sealed class ViewmodelPass : ScriptableRenderPass
        {
            private readonly bool _capture;
            private readonly Material _material;
            private readonly MaterialPropertyBlock _properties = new();
            private static readonly int ColorId = Shader.PropertyToID("_ViewmodelColor");
            private static readonly int DepthId = Shader.PropertyToID("_ViewmodelDepth");
            private static readonly int ProjectionId = Shader.PropertyToID("_ViewmodelProjection");
            private static readonly Vector4 UnitScale = new(1, 1, 0, 0);

            private sealed class PassData
            {
                internal TextureHandle depth;
                internal ViewmodelCamera view;
                internal Material material;
                internal MaterialPropertyBlock properties;
                internal Matrix4x4 projection;
            }

            internal ViewmodelPass(bool capture, Material material)
            {
                _capture = capture;
                _material = material;
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
                requiresIntermediateTexture = true;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var view = ViewmodelCamera.Active;
                if (view == null) return;
                var resources = frameData.Get<UniversalResourceData>();
                using var builder = graph.AddRasterRenderPass<PassData>(
                    _capture ? "Capture viewmodel depth" : "Composite viewmodel HDR", out var pass);
                pass.view = view;
                pass.material = _material;
                var privateDepth = graph.ImportTexture(view.Depth);
                if (_capture)
                {
                    // The deferred renderer can discard its final camera-target depth. Export the
                    // live attachment after outlines and transparents, before leaving this graph.
                    pass.depth = resources.activeDepthTexture;
                    builder.UseTexture(pass.depth);
                    builder.SetRenderAttachment(privateDepth, 0, AccessFlags.WriteAll);
                    builder.SetRenderFunc(static (PassData data, RasterGraphContext ctx) =>
                    {
                        Blitter.BlitTexture(ctx.cmd, data.depth, UnitScale, data.material, 0);
                        data.view.DepthFrame = Time.frameCount;
                    });
                }
                else
                {
                    builder.UseTexture(graph.ImportTexture(view.ColorTarget, view.ColorInfo));
                    builder.UseTexture(privateDepth);
                    builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
                    pass.properties = _properties;
                    pass.projection = GL.GetGPUProjectionMatrix(view.Camera.projectionMatrix, true);
                    builder.SetRenderFunc(static (PassData data, RasterGraphContext ctx) =>
                    {
                        var source = data.view;
                        var props = data.properties;
                        props.SetTexture(ColorId, source.Camera.targetTexture);
                        props.SetTexture(DepthId, source.Depth.rt);
                        ctx.cmd.DrawProcedural(Matrix4x4.identity, data.material, 1, MeshTopology.Triangles, 3, 1, props);
                        // The additive flash has no surface depth. Draw it once over the combined HDR
                        // image, testing the private gun depth and preserving the scene behind its glow.
                        if (source.Flash && source.FlashMesh && source.Flash.gameObject.activeInHierarchy)
                        {
                            props.SetMatrix(ProjectionId, data.projection);
                            ctx.cmd.DrawMesh(source.FlashMesh, source.Flash.localToWorldMatrix,
                                source.Flash.sharedMaterial, 0, 1, props);
                        }
                    });
                }
            }
        }
    }
}
