using System.Collections;
using System.IO;
using System.Linq;
using AnimeCS.Play;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace AnimeCS.Tests
{
    public sealed class RenderReviewCaptureTests
    {
        private static readonly string[] Actors = { "lilymain", "lily", "mishty", "rover", "suomi" };

        [UnityTest] public IEnumerator CaptureReferenceLighting()
        {
            var folder = System.Environment.GetEnvironmentVariable("REVIEW_CAPTURE_DIR");
            if (string.IsNullOrEmpty(folder)) Assert.Ignore("Set REVIEW_CAPTURE_DIR for graphical review.");
            Directory.CreateDirectory(folder);
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/Gameplay/LocalMatch.unity");
            var game = Object.FindAnyObjectByType<LocalGame>();
            while (!game.InLobby) yield return null;
            var root = Object.FindAnyObjectByType<UIDocument>().rootVisualElement;
            void Click(string name)
            {
                var button = root.Q<Button>(name);
                Assert.IsNotNull(button, name);
                using var submit = NavigationSubmitEvent.GetPooled();
                submit.target = button;
                button.SendEvent(submit);
            }
            Click("auth-render-review");
            yield return null;
            var camera = SceneManager.GetActiveScene().GetRootGameObjects().Single().GetComponentInChildren<Camera>();
            Click("review-closeup");
            Click("review-pause");
            foreach (string actor in Actors)
            {
                Click("review-character." + actor);
                int lightCount = System.Environment.GetEnvironmentVariable("REVIEW_CAPTURE_RIM") == "1" ? 3 : 2;
                for (int light = 0; light < lightCount; light++)
                {
                    Click("review-light-" + light);
                    string suffix = light == 0 ? "-studio" : light == 1 ? "-daylight" : "-rim";
                    string path = Path.Combine(folder, actor + suffix);
                    var original = camera.targetTexture;
                    var post = camera.GetUniversalAdditionalCameraData();
                    foreach (bool hdr in new[]{false,true})
                    {
                        var rt = RenderTexture.GetTemporary(960,720,24,hdr ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32,hdr ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
                        camera.targetTexture = rt;
                        post.renderPostProcessing = !hdr;
                        for (int frame=0; frame<12; frame++) yield return null;
                        var previous = RenderTexture.active;
                        RenderTexture.active = rt;
                        var tex = new Texture2D(rt.width,rt.height,hdr ? TextureFormat.RGBAHalf : TextureFormat.RGBA32,false,hdr);
                        tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                        tex.Apply();
                        if (hdr) File.WriteAllBytes(path+".rgba16f",tex.GetRawTextureData());
                        else File.WriteAllBytes(path+".png",tex.EncodeToPNG());
                        Object.Destroy(tex);
                        RenderTexture.active=previous;
                        camera.targetTexture=original;
                        RenderTexture.ReleaseTemporary(rt);
                    }
                    post.renderPostProcessing=true;
                }
            }
            // Verify responsive Bloom control visually (boost Bloom intensity & lower threshold on LilyMain)
            Click("review-character.lilymain");
            Click("review-light-0");
            var bloomSlider = root.Q<Slider>("review-bloom");
            var threshSlider = root.Q<Slider>("review-bloom-threshold");
            Assert.That(bloomSlider.value, Is.EqualTo(.52f));
            Assert.That(threshSlider.value, Is.EqualTo(.75f));
            bloomSlider.value = 1.0f;
            threshSlider.value = 0.58f;
            for (int frame = 0; frame < 8; frame++) yield return null;
            SaveView(camera, Path.Combine(folder, "lilymain-bloom-high.png"));
            bloomSlider.value = .52f;
            threshSlider.value = .75f;
            // Also capture high-angle hair crown (Mishty & Lily) and low-angle looking-up eyes (Lily) to verify angel-ring & sclera harmony!
            var reviewField = typeof(LocalGame).GetField("_renderReview", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var reviewObj = reviewField?.GetValue(game);
            var stageField = reviewObj?.GetType().GetField("_stage", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var stageObj = stageField?.GetValue(reviewObj);
            var orbitMethod = stageObj?.GetType().GetMethod("Orbit", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (orbitMethod != null)
            {
                Click("review-light-0");
                Click("review-character.mishty");
                Click("review-closeup");
                orbitMethod.Invoke(stageObj, new object[] { new Vector2(0f, 125f) });
                for (int frame = 0; frame < 6; frame++) yield return null;
                SaveView(camera, Path.Combine(folder, "mishty-topdown.png"));

                Click("review-character.lily");
                Click("review-closeup");
                orbitMethod.Invoke(stageObj, new object[] { new Vector2(0f, 125f) });
                for (int frame = 0; frame < 6; frame++) yield return null;
                SaveView(camera, Path.Combine(folder, "lily-topdown.png"));

                Click("review-closeup");
                orbitMethod.Invoke(stageObj, new object[] { new Vector2(0f, -110f) });
                for (int frame = 0; frame < 6; frame++) yield return null;
                SaveView(camera, Path.Combine(folder, "lily-lookup.png"));

                // Side-profile close-ups matching user feedback Image 2 (Lily braid) & Image 3 (Rover face-neck seam)
                Click("review-character.lily");
                Click("review-closeup");
                orbitMethod.Invoke(stageObj, new object[] { new Vector2(210f, 0f) });
                for (int frame = 0; frame < 6; frame++) yield return null;
                SaveView(camera, Path.Combine(folder, "lily-braid-side.png"));

                Click("review-closeup");
                orbitMethod.Invoke(stageObj, new object[] { new Vector2(-285f, 0f) });
                for (int frame = 0; frame < 6; frame++) yield return null;
                SaveView(camera, Path.Combine(folder, "lily-veil-rear-quarter.png"));

                Click("review-character.suomi");
                Click("review-closeup");
                orbitMethod.Invoke(stageObj, new object[] { new Vector2(0f, 125f) });
                for (int frame = 0; frame < 6; frame++) yield return null;
                SaveView(camera, Path.Combine(folder, "suomi-topdown.png"));

                Click("review-character.rover");
                Click("review-closeup");
                orbitMethod.Invoke(stageObj, new object[] { new Vector2(-190f, -15f) });
                for (int frame = 0; frame < 6; frame++) yield return null;
                SaveView(camera, Path.Combine(folder, "rover-jaw-side.png"));
            }
            string[] motionActors = System.Environment.GetEnvironmentVariable("REVIEW_CAPTURE_MOTION") == "1"
                ? Actors : new[] { "suomi" };
            Click("review-full");
            Click("review-light-0");
            Click("review-pause");
            foreach (string actor in motionActors)
            {
                Click("review-character." + actor);
                var rig = camera.transform.parent.GetComponentInChildren<Animator>();
                foreach (var (button, label) in new[] { ("review-motion-3", "walk"), ("review-motion-1", "run"), ("review-turn", "turn") })
                {
                    Click(button);
                    yield return new WaitForSecondsRealtime(label == "turn" ? .16f : .42f);
                    SaveView(camera, Path.Combine(folder, actor + "-" + label + ".png"));
                    if (label != "turn")
                    {
                        yield return new WaitForSecondsRealtime(.26f);
                        SaveView(camera, Path.Combine(folder, actor + "-" + label + "-2.png"));
                    }
                }
                // Side-angle walk/run ankle check on Lily matching user Image 1
                if (actor == "lily" && orbitMethod != null)
                {
                    Click("review-full");
                    Click("review-motion-1");
                    orbitMethod.Invoke(stageObj, new object[] { new Vector2(180f, 35f) });
                    yield return new WaitForSecondsRealtime(.35f);
                    SaveView(camera, Path.Combine(folder, "lily-run-side-ankle.png"));
                    Click("review-motion-3");
                    yield return new WaitForSecondsRealtime(.45f);
                    SaveView(camera, Path.Combine(folder, "lily-walk-side-ankle.png"));
                    Click("review-full");
                }
                Click("review-turn");
                Click("review-motion-0");
                Click("review-closeup");
                yield return new WaitForSecondsRealtime(.5f);
                var skin = rig.GetComponentsInChildren<SkinnedMeshRenderer>()
                    .Single(r => r.sharedMesh.GetBlendShapeIndex("ShowcaseBlink") >= 0);
                int shape = skin.sharedMesh.GetBlendShapeIndex("ShowcaseBlink");
                rig.Play("Eyelids.Blink", 1, 2.235f / 7.4f);
                rig.Update(0f);
                Assert.Greater(skin.GetBlendShapeWeight(shape), 90f, actor + " eyelid binding");
                Click("review-pause");
                yield return null;
                yield return null;
                SaveView(camera, Path.Combine(folder, actor + "-blink.png"));
                Click("review-pause");
                Click("review-full");
            }
            Click("review-back");
        }

        [UnityTest]
        public IEnumerator VerifyDx12RayTracingStability()
        {
            var folder = System.Environment.GetEnvironmentVariable("REVIEW_DX12_RT_DIR");
            if (string.IsNullOrEmpty(folder)) Assert.Ignore("Set REVIEW_DX12_RT_DIR for DX12 Ray Tracing stability check.");
            Assert.IsTrue(SystemInfo.supportsRayTracing, $"DX12 Ray Tracing required (device={SystemInfo.graphicsDeviceName}, api={SystemInfo.graphicsDeviceType}).");
            Directory.CreateDirectory(folder);
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/Gameplay/LocalMatch.unity");
            var game = Object.FindAnyObjectByType<LocalGame>();
            while (!game.InLobby) yield return null;
            var root = Object.FindAnyObjectByType<UIDocument>().rootVisualElement;
            void Click(string name)
            {
                var button = root.Q<Button>(name);
                Assert.IsNotNull(button, name);
                using var submit = NavigationSubmitEvent.GetPooled();
                submit.target = button;
                button.SendEvent(submit);
            }
            Click("auth-render-review");
            yield return null;
            var camera = SceneManager.GetActiveScene().GetRootGameObjects().Single().GetComponentInChildren<Camera>();

            var reviewField = typeof(LocalGame).GetField("_renderReview", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var reviewObj = reviewField?.GetValue(game);
            var stageField = reviewObj?.GetType().GetField("_stage", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var stageObj = stageField?.GetValue(reviewObj);
            var setRt = stageObj?.GetType().GetMethod("SetRayTracingShadows", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var resizeMethod = stageObj?.GetType().GetMethod("Resize", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var orbitMethod = stageObj?.GetType().GetMethod("Orbit", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var zoomMethod = stageObj?.GetType().GetMethod("Zoom", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(setRt, "RenderReviewStage.SetRayTracingShadows");
            var shadows = (Shadows)stageObj.GetType().GetField("_shadows",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(stageObj);
            Assert.IsNotNull(shadows, "Render Review Shadows volume");
            Assert.That(root.Q<Button>("review-character.lilymain").ClassListContains("selected"), Is.True);

            foreach (var (actor, file) in new[]
            {
                ("lilymain", "rt-default-startup.png"),
                ("lily", "rt-switch-lily.png"),
                ("suomi", "rt-switch-suomi.png")
            })
            {
                if (actor != "lilymain") Click("review-character." + actor);
                for (int f = 0; f < 6; f++) yield return null;
                Assert.That(shadows.rayTracing.value, Is.True, actor + " default DXR shadows");
                yield return MeasureFrameStability(camera, 8, f => f == 0 ? Path.Combine(folder, file) : null, actor);
            }

            Assert.IsNotNull(zoomMethod, "RenderReviewStage.Zoom");
            Click("review-light-0");
            Click("review-pause");
            foreach (string actor in new[] { "rover", "lily" })
            {
                Click("review-character." + actor);
                Click("review-closeup");
                zoomMethod.Invoke(stageObj, new object[] { 3f });
                for (int frame = 0; frame < 12; frame++) yield return null;
                Assert.That(shadows.rayTracing.value, Is.True, actor + " eye close-up DXR shadows");
                SaveView(camera, Path.Combine(folder, actor + "-rt-eyes.png"));
            }

            // Stress-test at high 2.5K viewport + 125% renderScale (previously exceeded DX12 65,535 X-dispatch limit!)
            Click("review-character.lilymain");
            Click("review-light-0");
            Click("review-full");
            var rp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            float prevScale = rp ? rp.renderScale : 1f;

            try
            {
                if (rp) rp.renderScale = 1.25f;
                Assert.IsNotNull(resizeMethod, "RenderReviewStage.Resize");
                var highRes = (RenderTexture)resizeMethod.Invoke(stageObj, new object[] { new Vector2Int(1600, 1000), 2 });
                // Warm up temporal history
                for (int f = 0; f < 16; f++) yield return null;
                Assert.That(camera.targetTexture, Is.SameAs(highRes));
                Assert.That(shadows.rayTracing.value, Is.True, "High-res DXR shadows");

                // Measure real GPU/frame time with RT ON vs OFF at high resolution
                float t0 = Time.realtimeSinceStartup;
                for (int f = 0; f < 30; f++) yield return null;
                float msRtOn = (Time.realtimeSinceStartup - t0) * 1000f / 30f;

                yield return MeasureFrameStability(camera, 10,
                    f => f < 3 || f == 9 ? Path.Combine(folder, $"rt-highres-{f:D2}.png") : null, "High-res");

                // Also test orbiting camera across 8 frames to confirm ZERO black-background / shadow drop frames!
                float minOrbitLum = 1f;
                for (int f = 0; f < 8; f++)
                {
                    orbitMethod?.Invoke(stageObj, new object[] { new Vector2(45f, 0f) });
                    yield return null;
                    yield return null;
                    var rt = camera.targetTexture;
                    var prevActive = RenderTexture.active;
                    var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                    try
                    {
                        RenderTexture.active = rt;
                        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                        tex.Apply();
                        if (f == 0 || f == 3 || f == 6)
                            File.WriteAllBytes(Path.Combine(folder, $"rt-orbit-{f:D2}.png"), tex.EncodeToPNG());
                        var pixels = tex.GetPixels32();
                        double lumSum = 0;
                        for (int i = 0; i < pixels.Length; i++)
                            lumSum += 0.2126 * pixels[i].r + 0.7152 * pixels[i].g + 0.0722 * pixels[i].b;
                        minOrbitLum = Mathf.Min(minOrbitLum, (float)(lumSum / (pixels.Length * 255.0)));
                    }
                    finally
                    {
                        RenderTexture.active = prevActive;
                        Object.Destroy(tex);
                    }
                }

                setRt.Invoke(stageObj, new object[] { false });
                for (int f = 0; f < 8; f++) yield return null;
                float t1 = Time.realtimeSinceStartup;
                for (int f = 0; f < 30; f++) yield return null;
                float msRtOff = (Time.realtimeSinceStartup - t1) * 1000f / 30f;

                var activeRt = camera.targetTexture;
                Debug.Log($"[DX12-RT-Stability] rt={activeRt.width}x{activeRt.height} @ scale={(rp ? rp.renderScale : 1f):F2}, minOrbitLum={minOrbitLum:F4}, msRtOn={msRtOn:F2}ms, msRtOff={msRtOff:F2}ms");
                Assert.Greater(minOrbitLum, 0.14f, $"Orbiting DX12 RT frame dropped to black ({minOrbitLum:F4})");
            }
            finally
            {
                if (rp) rp.renderScale = prevScale;
            }
            Click("review-back");
        }

        private static IEnumerator MeasureFrameStability(Camera camera, int frames, System.Func<int, string> file, string label)
        {
            var rt = camera.targetTexture;
            Assert.IsNotNull(rt, label + " camera target");
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            Color32[] previous = null;
            float previousLuminance = 0f;
            float worstBrightJump = 0f, worstMeanDiff = 0f, minLuminance = 1f;
            try
            {
                for (int f = 0; f < frames; f++)
                {
                    if (f > 0) yield return null;
                    Assert.That(camera.targetTexture, Is.SameAs(rt), label + " capture target");
                    var active = RenderTexture.active;
                    try
                    {
                        RenderTexture.active = rt;
                        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                        tex.Apply();
                    }
                    finally { RenderTexture.active = active; }
                    string path = file(f);
                    if (path != null) File.WriteAllBytes(path, tex.EncodeToPNG());
                    var pixels = tex.GetPixels32();
                    double luminanceSum = 0.0, diffSum = 0.0;
                    for (int i = 0; i < pixels.Length; i++)
                    {
                        var p = pixels[i];
                        luminanceSum += 0.2126 * p.r + 0.7152 * p.g + 0.0722 * p.b;
                        if (previous == null) continue;
                        var q = previous[i];
                        diffSum += Mathf.Abs(p.r - q.r) + Mathf.Abs(p.g - q.g) + Mathf.Abs(p.b - q.b);
                    }
                    float luminance = (float)(luminanceSum / (pixels.Length * 255.0));
                    minLuminance = Mathf.Min(minLuminance, luminance);
                    if (previous != null)
                    {
                        worstBrightJump = Mathf.Max(worstBrightJump, Mathf.Abs(luminance - previousLuminance));
                        worstMeanDiff = Mathf.Max(worstMeanDiff, (float)(diffSum / (pixels.Length * 3.0 * 255.0)));
                    }
                    previous = pixels;
                    previousLuminance = luminance;
                }
            }
            finally { Object.Destroy(tex); }
            Debug.Log($"[DX12-RT-Stability] {label}, worstMeanPixelDiff={worstMeanDiff:F5}, worstFrameLumJump={worstBrightJump:F5}");
            Assert.Greater(minLuminance, 0.14f, label + " DX12 RT frame dropped to black");
            Assert.Less(worstBrightJump, 0.008f, label + " DX12 RT frame luminance flickered");
            Assert.Less(worstMeanDiff, 0.015f, label + " DX12 RT frame-to-frame pixel delta was too noisy");
        }

        private static void SaveView(Camera camera, string path)
        {
            var previous = RenderTexture.active;
            var rt = camera.targetTexture;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                File.WriteAllBytes(path, tex.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                Object.Destroy(tex);
            }
        }
    }
}
