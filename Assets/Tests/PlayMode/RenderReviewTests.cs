using System.Collections;
using System.Linq;
using AnimeCS.Play;
using NUnit.Framework;
using StylizedCharacters;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace AnimeCS.Tests
{
    public sealed class RenderReviewTests
    {
        [UnityTest] public IEnumerator ReviewOpensOfflineAndKeepsItsCameraAndRigInsideTheStudio()
        {
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/Gameplay/LocalMatch.unity");
            var game = Object.FindAnyObjectByType<LocalGame>();
            while (!game.InLobby) yield return null;
            var root = Object.FindAnyObjectByType<UIDocument>().rootVisualElement;
            var gameplay = SceneManager.GetActiveScene();
            int cameraMask = Camera.main.cullingMask;
            var mainCameraData = Camera.main.GetUniversalAdditionalCameraData();
            int volumeMask = mainCameraData.volumeLayerMask;

            void Click(string name)
            {
                var button = root.Q<Button>(name);
                Assert.That(button, Is.Not.Null, name);
                using var submit = NavigationSubmitEvent.GetPooled();
                submit.target = button;
                button.SendEvent(submit);
            }

            yield return null;
            Assert.That(root.Q<Button>("auth-render-review").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            Assert.That(root.Q<Button>("render-review").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            game.OpenRenderReview();
            yield return null;
            if (!Application.isBatchMode) yield return new WaitForEndOfFrame();
            else yield return null;
            var studio = SceneManager.GetActiveScene();
            Assert.That(studio.name, Is.EqualTo("Render Review"));
            Assert.That(game.InLobby, Is.True);
            Assert.That(root.Q("review-roster").Query<Button>(className: "review-card").ToList(), Has.Count.EqualTo(5));
            var stage = studio.GetRootGameObjects().Single();
            var camera = stage.GetComponentInChildren<Camera>();
            Assert.That(camera.targetTexture, Is.Not.Null);
            Assert.That(camera.GetUniversalAdditionalCameraData().antialiasing, Is.EqualTo(AntialiasingMode.SubpixelMorphologicalAntiAliasing));
            Assert.That(mainCameraData.volumeLayerMask.value, Is.Zero);
            Assert.That(root.Q<Slider>("review-outline").value, Is.EqualTo(.2f));
            Assert.That(root.Q<Slider>("review-bloom").value, Is.EqualTo(.52f));
            Assert.That(root.Q<Slider>("review-bloom-threshold").value, Is.EqualTo(.75f));
            var lilyMain = stage.GetComponentsInChildren<SkinnedMeshRenderer>()
                .Single(renderer => renderer.name == "LilyMainBody");
            Assert.That(lilyMain.sharedMesh.HasVertexAttribute(VertexAttribute.TexCoord2), Is.True, "projected face SDF");
            Assert.That(lilyMain.sharedMesh.HasVertexAttribute(VertexAttribute.TexCoord3), Is.True, "smoothed outline normals");
            Assert.That(lilyMain.sharedMaterials.Any(m => m.shader.name == "DanbaidongRP/PBRToon/Eye"), Is.True);
            Assert.That(lilyMain.sharedMaterials.Any(m => m.shader.name == "DanbaidongRP/PBRToon/Stockings"), Is.True);
            var width = camera.targetTexture.width;
            yield return LobbyTestServices.Capture("RenderReviewLilyMain");

            Click("review-samples-1");
            Assert.That(camera.targetTexture.width, Is.LessThan(width));
            Click("review-samples-0");
            Assert.That(camera.targetTexture.width, Is.EqualTo(width));
            Click("review-character.lily");
            Click("review-motion-2");
            Click("review-light-1");
            yield return new WaitForSecondsRealtime(.35f);

            Assert.That(root.Q<Label>("review-character").text, Does.Contain("莉莉"));
            var animator = stage.GetComponentInChildren<Animator>();
            Assert.That(animator.avatar.isHuman && animator.avatar.isValid, Is.True);
            Assert.That(animator.GetFloat("Crouch"), Is.GreaterThan(.85f));
            Assert.That(stage.GetComponentInChildren<HumanoidSecondaryMotion>().JointCount, Is.GreaterThan(0));
            var skin = animator.GetComponentInChildren<SkinnedMeshRenderer>();
            int face = System.Array.FindIndex(skin.sharedMaterials, material => material.shader.name == "DanbaidongRP/PBRToon/Face");
            Assert.That(face, Is.GreaterThanOrEqualTo(0));
            Assert.That(skin.sharedMaterials[face].GetTexture("_FaceLightMap").name, Is.EqualTo("LilyFaceSDF"));
            Assert.That(skin.sharedMaterials.Any(material => material.shader.name == "DanbaidongRP/PBRToon/Eye"), Is.True);
            var hairs = skin.sharedMaterials.Where(material => material.shader.name == "DanbaidongRP/PBRToon/Hair").ToArray();
            Assert.That(hairs, Is.Not.Empty);
            Assert.That(hairs.All(hair => hair.IsKeywordEnabled("FLAG_HAIRMASK") && hair.GetTexture("_ShadowRampTex")), Is.True);
            var veil = skin.sharedMaterials.Single(material => material.name == "Lily_T07");
            Assert.That(veil.renderQueue >= 3000 && !veil.GetShaderPassEnabled("ShadowCaster"), Is.True);
            var properties = new MaterialPropertyBlock();
            skin.GetPropertyBlock(properties, face);
            Assert.That(properties.GetVector("_FaceFrontDirWS").sqrMagnitude, Is.GreaterThan(.9f));
            Assert.That(properties.GetVector("_HeadCenterWS").y, Is.GreaterThan(.8f));
            Assert.That(properties.GetFloat("_OutlineWidth"), Is.EqualTo(skin.sharedMaterials[face].GetFloat("_OutlineWidth") * .2f).Within(.001f));
            var fringe = stage.GetComponentsInChildren<SkinnedMeshRenderer>().Single(renderer => renderer.name == "Fringe shadow");
            Assert.That(fringe.sharedMesh.vertexCount, Is.GreaterThan(0));
            Assert.That(fringe.sharedMaterial.GetFloat("_FriStencilComp"), Is.EqualTo((float)CompareFunction.Equal));
            var key = stage.transform.Find("Key");
            var direction = key.forward;
            root.Q<Slider>("review-yaw").value = 45f;
            Assert.Greater(Vector3.Angle(direction, key.forward), 15f);
            root.Q<Slider>("review-pitch").value = 8f;
            var rim = stage.transform.Find("Rim").GetComponent<Light>();
            root.Q<Slider>("review-rim").value = 0f;
            Assert.AreEqual(0f, rim.intensity);
            root.Q<Slider>("review-outline").value = .5f;
            skin.GetPropertyBlock(properties, face);
            Assert.That(properties.GetFloat("_OutlineWidth"), Is.EqualTo(skin.sharedMaterials[face].GetFloat("_OutlineWidth") * .5f).Within(.001f));
            var grading = stage.transform.Find("Global Volume").GetComponent<Volume>();
            root.Q<Slider>("review-exposure").value = -.5f;
            root.Q<Slider>("review-bloom").value = .65f;
            root.Q<Slider>("review-bloom-threshold").value = .60f;
            Assert.IsTrue(grading.profile.TryGet<ColorAdjustments>(out var color));
            Assert.IsTrue(grading.profile.TryGet<Bloom>(out var bloom));
            Assert.AreEqual(-.5f, color.postExposure.value);
            Assert.AreEqual(.65f, bloom.intensity.value);
            Assert.AreEqual(.60f, bloom.threshold.value);
            Assert.IsTrue(grading.sharedProfile.TryGet<ColorAdjustments>(out var authored));
            Assert.AreEqual(0f, authored.postExposure.value);
            Assert.That(root.Q<Foldout>("review-graphics"), Is.Not.Null);
            Assert.That(root.Q<Toggle>("review-raytracing"), Is.Not.Null);
            var distance = camera.transform.position.z;
            yield return LobbyTestServices.Capture("RenderReviewLily");
            Click("review-closeup");
            Assert.That(camera.transform.position.z, Is.LessThan(distance - 1f));
            yield return LobbyTestServices.Capture("RenderReviewLilyCloseup");
            Click("review-back");
            yield return null;
            Assert.That(root.Q("render-review-screen"), Is.Null);
            Assert.That(Camera.main.cullingMask, Is.EqualTo(cameraMask));
            Assert.That(mainCameraData.volumeLayerMask.value, Is.EqualTo(volumeMask));
            Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(gameplay));
        }
    }
}
