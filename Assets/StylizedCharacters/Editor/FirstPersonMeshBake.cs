using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace StylizedCharacters.Editor
{
    public static class FirstPersonMeshBake
    {
        /// <summary>Builds compact, independently skinned parts from the actual wardrobe mesh.</summary>
        public static void BakeParts(Animator animator, SkinnedMeshRenderer skin, Mesh source, Material[] materials,
            out Mesh arms, out int[] armSlots, out Mesh lower, out int[] lowerSlots)
        {
            var bones = skin.bones;
            var poses = source.bindposes;
            var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            var spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            var chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            if (!chest)
            {
                // Chest is optional in a Humanoid avatar. Follow the actual head ancestry
                // to identify its branch separately from skirts parented directly to Spine.
                chest = animator.GetBoneTransform(HumanBodyBones.Head);
                while (chest.parent && chest.parent != spine) chest = chest.parent;
            }
            var left = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            var right = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            var neck = animator.GetBoneTransform(HumanBodyBones.Neck) ?? animator.GetBoneTransform(HumanBodyBones.Head);
            var armBones = new bool[bones.Length];
            var legBones = new bool[bones.Length];
            var skirtBones = new bool[bones.Length];
            var waistBones = new bool[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                var b = bones[i];
                if (!b) continue;
                // Several LilyMain sleeves and veil joints are also named "Skirt". The
                // animated chain takes precedence over the imported spring-joint name.
                if (b.IsChildOf(left) || b.IsChildOf(right)) armBones[i] = true;
                else if (!b.IsChildOf(neck))
                {
                    legBones[i] = b.IsChildOf(hips) && !b.IsChildOf(spine);
                    waistBones[i] = b == spine;
                    // The imported Mishty skirt is parented to Chest. A true skirt chain
                    // can reach above the pelvis, unlike the skin used to close the waist.
                    for (var p = b; p && p != hips && p != spine; p = p.parent)
                    {
                        if (p.name.IndexOf("Skirt", StringComparison.OrdinalIgnoreCase) < 0 &&
                            !p.name.StartsWith("SpringCloth_Spine", StringComparison.Ordinal)) continue;
                        skirtBones[i] = true;
                        legBones[i] = false;
                        break;
                    }
                }
            }

            var toModel = animator.transform.worldToLocalMatrix * skin.transform.localToWorldMatrix;
            Vector3 Joint(Transform t) => toModel.MultiplyPoint3x4(poses[Array.IndexOf(bones,t)].inverse.MultiplyPoint3x4(Vector3.zero));
            float pelvis = Joint(hips).y;
            float waistHeight = pelvis + (Joint(chest).y - pelvis) * .43f;
            var leftElbow = Joint(animator.GetBoneTransform(HumanBodyBones.LeftLowerArm));
            var rightElbow = Joint(animator.GetBoneTransform(HumanBodyBones.RightLowerArm));
            var leftWrist = Joint(animator.GetBoneTransform(HumanBodyBones.LeftHand));
            var rightWrist = Joint(animator.GetBoneTransform(HumanBodyBones.RightHand));
            var fromModel = toModel.inverse;

            using var read = MeshUtility.AcquireReadOnlyMeshData(source);
            var data = read[0];
            using var positions = new NativeArray<Vector3>(source.vertexCount, Allocator.Temp);
            data.GetVertices(positions);
            var weights = source.boneWeights;
            var armVertices = new bool[weights.Length];
            var lowerVertices = new bool[weights.Length];
            for (int i = 0; i < weights.Length; i++)
            {
                float arm = Sum(weights[i], armBones), leg = Sum(weights[i], legBones);
                float y = toModel.MultiplyPoint3x4(positions[i]).y;
                armVertices[i] = arm >= .58f && leg < .15f;
                float skirt = Sum(weights[i], skirtBones);
                lowerVertices[i] = arm < .15f && (skirt >= .5f || y <= waistHeight &&
                    (leg + skirt >= .50f || y <= pelvis + .025f && leg + skirt + Sum(weights[i], waistBones) >= .85f));
            }
            var sleeve = new bool[source.vertexCount];
            arms = Compact(source, data, positions, armVertices, materials, sleeve, TaperSleeve, out armSlots);
            lower = Compact(source, data, positions, lowerVertices, materials, null, RecessWaist, out lowerSlots);

            void RecessWaist(Vector3[] vertices)
            {
                // The simulation eye is vertically above the pelvis. Recess the local
                // waist along its bind mesh and keep the feet on the world skeleton.
                var ankle = Joint(animator.GetBoneTransform(HumanBodyBones.LeftFoot));
                var toes = animator.GetBoneTransform(HumanBodyBones.LeftToes);
                var forward = toes && Array.IndexOf(bones,toes) >= 0 ? Joint(toes) - ankle : Vector3.forward;
                forward = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
                // A single toe may point outwards in the bind pose. The character faces
                // along the model Z axis, with its sign established by the foot.
                forward = forward.z < 0 ? Vector3.back : Vector3.forward;
                var shift = fromModel.MultiplyVector(-forward * .44f);
                for (int i = 0; i < vertices.Length; i++)
                {
                    float height = toModel.MultiplyPoint3x4(vertices[i]).y;
                    vertices[i] += shift * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ankle.y + .06f, pelvis, height));
                }
            }

            void TaperSleeve(Vector3[] vertices)
            {
                // Compact marked the retained fur vertices in the new vertex order. Smoothly
                // taper only the thick outer fur, leaving the wrist seam and skirt untouched.
                for (int i = 0; i < vertices.Length; i++)
                {
                    if (!sleeve[i]) continue;
                    var p = toModel.MultiplyPoint3x4(vertices[i]);
                    bool isLeft = (p - leftWrist).sqrMagnitude < (p - rightWrist).sqrMagnitude;
                    var wrist = isLeft ? leftWrist : rightWrist;
                    var axis = (wrist - (isLeft ? leftElbow : rightElbow)).normalized;
                    var radial = Vector3.ProjectOnPlane(p - wrist, axis);
                    float taper = Mathf.SmoothStep(0f, .18f, Mathf.InverseLerp(.035f, .10f, radial.magnitude));
                    vertices[i] -= fromModel.MultiplyVector(radial * taper);
                }
            }
        }

        private static Mesh Compact(Mesh source, Mesh.MeshData data, NativeArray<Vector3> positions,
            bool[] visible, Material[] materials, bool[] sleeve, Action<Vector3[]> deform, out int[] slots)
        {
            var remap = new Dictionary<int,int>();
            var vertices = new List<int>();
            var submeshes = new List<List<int>>();
            var keptSlots = new List<int>();
            for (int sub = 0; sub < data.subMeshCount; sub++)
            {
                using var indices = new NativeArray<int>(data.GetSubMesh(sub).indexCount, Allocator.Temp);
                data.GetIndices(indices, sub);
                var kept = new List<int>();
                bool fur = sleeve != null && materials[sub] && materials[sub].name == "Suomi_Cloth_Fur";
                for (int i = 0; i < indices.Length; i += 3)
                {
                    if (!visible[indices[i]] || !visible[indices[i+1]] || !visible[indices[i+2]]) continue;
                    for (int j = 0; j < 3; j++)
                    {
                        int src = indices[i+j];
                        if (!remap.TryGetValue(src, out int index))
                        {
                            remap.Add(src, index = vertices.Count);
                            vertices.Add(src);
                        }
                        if (fur) sleeve[index] = true;
                        kept.Add(index);
                    }
                }
                if (kept.Count == 0) continue;
                keptSlots.Add(sub);
                submeshes.Add(kept);
            }
            slots = keptSlots.ToArray();
            if (vertices.Count == 0) return null;
            var mesh = new Mesh { name = source.name + (sleeve != null ? " Arms" : " Lower Body"),
                indexFormat = vertices.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            var compactPositions = Remap(positions, vertices);
            deform(compactPositions);
            mesh.vertices = compactPositions;
            if (data.HasVertexAttribute(VertexAttribute.Normal))
            {
                using var normals = new NativeArray<Vector3>(source.vertexCount, Allocator.Temp);
                data.GetNormals(normals);
                mesh.normals = Remap(normals, vertices);
            }
            if (data.HasVertexAttribute(VertexAttribute.Tangent))
            {
                using var tangents = new NativeArray<Vector4>(source.vertexCount, Allocator.Temp);
                data.GetTangents(tangents);
                mesh.tangents = Remap(tangents, vertices);
            }
            if (data.HasVertexAttribute(VertexAttribute.Color))
            {
                using var colors = new NativeArray<Color32>(source.vertexCount, Allocator.Temp);
                data.GetColors(colors);
                mesh.colors32 = Remap(colors, vertices);
            }
            CopyUVs(data, mesh, vertices);
            mesh.bindposes = source.bindposes;
            var counts = source.GetBonesPerVertex();
            var all = source.GetAllBoneWeights();
            var offsets = new int[counts.Length + 1];
            for (int i = 0; i < counts.Length; i++) offsets[i+1] = offsets[i] + counts[i];
            int weightCount = 0;
            foreach (int v in vertices) weightCount += counts[v];
            var keptCounts = new byte[vertices.Count];
            using var keptWeights = new NativeArray<BoneWeight1>(weightCount, Allocator.Temp);
            int cursor = 0;
            for (int i = 0; i < vertices.Count; i++)
            {
                int v = vertices[i];
                keptCounts[i] = counts[v];
                NativeArray<BoneWeight1>.Copy(all, offsets[v], keptWeights, cursor, counts[v]);
                cursor += counts[v];
            }
            using var nativeCounts = new NativeArray<byte>(keptCounts, Allocator.Temp);
            mesh.SetBoneWeights(nativeCounts, keptWeights);
            mesh.subMeshCount = slots.Length;
            for (int i = 0; i < slots.Length; i++) mesh.SetTriangles(submeshes[i], i, false);
            // The look-down mesh is posed entirely by the live leg/skirt bones. On DX12,
            // dense morph buffers on a repacked local mesh can drop its skinned draw.
            if (sleeve != null && source.blendShapeCount > 0) CopyBlendShapes(source, mesh, vertices);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(false);
            return mesh;
        }

        private static T[] Remap<T>(NativeArray<T> source, List<int> vertices) where T : struct
        {
            var result = new T[vertices.Count];
            for (int i = 0; i < result.Length; i++) result[i] = source[vertices[i]];
            return result;
        }

        private static void CopyUVs(Mesh.MeshData data, Mesh mesh, List<int> vertices)
        {
            using var uvs = new NativeArray<Vector4>(data.vertexCount, Allocator.Temp);
            for (int channel = 0; channel < 8; channel++)
            {
                var attribute = VertexAttribute.TexCoord0 + channel;
                if (!data.HasVertexAttribute(attribute)) continue;
                data.GetUVs(channel, uvs);
                // UV4 carries XYZ smooth normals. Preserve the dimension of every source channel.
                switch (data.GetVertexAttributeDimension(attribute))
                {
                    case 1:
                        using (var scalars = new NativeArray<float>(vertices.ConvertAll(v => uvs[v].x).ToArray(), Allocator.Temp))
                            mesh.SetUVs(channel, scalars);
                        break;
                    case 2:
                        mesh.SetUVs(channel, vertices.ConvertAll(v => (Vector2)uvs[v]));
                        break;
                    case 3:
                        mesh.SetUVs(channel, vertices.ConvertAll(v => (Vector3)uvs[v]));
                        break;
                    case 4:
                        mesh.SetUVs(channel, Remap(uvs, vertices));
                        break;
                }
            }
        }

        private static void CopyBlendShapes(Mesh source, Mesh mesh, List<int> vertices)
        {
            var dv = new Vector3[source.vertexCount];
            var dn = new Vector3[dv.Length];
            var dt = new Vector3[dv.Length];
            var vFrame = new Vector3[vertices.Count];
            var nFrame = new Vector3[vertices.Count];
            var tFrame = new Vector3[vertices.Count];
            for (int shape = 0; shape < source.blendShapeCount; shape++)
                for (int frame = 0; frame < source.GetBlendShapeFrameCount(shape); frame++)
                {
                    source.GetBlendShapeFrameVertices(shape, frame, dv, dn, dt);
                    for (int i = 0; i < vertices.Count; i++)
                    {
                        int v = vertices[i];
                        vFrame[i] = dv[v]; nFrame[i] = dn[v]; tFrame[i] = dt[v];
                    }
                    mesh.AddBlendShapeFrame(source.GetBlendShapeName(shape),
                        source.GetBlendShapeFrameWeight(shape, frame), vFrame, nFrame, tFrame);
                }
        }

        /// <summary>Classifies bind-pose vertices. Mask indices remain valid on a material repartition of the same mesh.</summary>
        public static byte[] Create(Animator humanoid, SkinnedMeshRenderer skin)
        {
            if (!humanoid || !humanoid.isHuman || !skin || !skin.sharedMesh) return null;
            var head = humanoid.GetBoneTransform(HumanBodyBones.Neck) ?? humanoid.GetBoneTransform(HumanBodyBones.Head);
            var left = humanoid.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            var right = humanoid.GetBoneTransform(HumanBodyBones.RightUpperArm);
            if (!head || !left || !right) return null;
            var mesh = skin.sharedMesh;
            var weights = mesh.boneWeights;
            if (mesh.vertexCount != weights.Length) return null;
            var bones = skin.bones;
            var arms = new bool[bones.Length];
            var concealed = new bool[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                var bone = bones[i];
                if (!bone) continue;
                arms[i] = bone.IsChildOf(left) || bone.IsChildOf(right);
                string name = bone.name;
                concealed[i] = bone.IsChildOf(head) || name.StartsWith("SpringHair_", System.StringComparison.Ordinal) ||
                    HumanoidSpringImport.IsLooseGarment(name) ||
                    name.StartsWith("SpringCloth_UpperChest_", System.StringComparison.Ordinal) ||
                    name.StartsWith("SpringCloth_Chest_", System.StringComparison.Ordinal) ||
                    name.Contains("Shoulder_");
            }
            // These atlases contain open garment shells. Showing the shoulders through the hands
            // keeps the live grip visible without looking through a cut waist, collar or skirt.
            var mask = new byte[(weights.Length + 7) / 8];
            for (int i = 0; i < weights.Length; i++)
            {
                BoneWeight w = weights[i];
                bool visible = Sum(w, concealed) < .27f && Sum(w, arms) >= .58f;
                if (visible) mask[i >> 3] |= (byte)(1 << (i & 7));
            }
            return mask;
        }

        private static float Sum(BoneWeight w, bool[] region) =>
            (region[w.boneIndex0] ? w.weight0 : 0f) +
            (region[w.boneIndex1] ? w.weight1 : 0f) +
            (region[w.boneIndex2] ? w.weight2 : 0f) +
            (region[w.boneIndex3] ? w.weight3 : 0f);

        /// <summary>Finds foot-local sole points from the imported boot geometry rather than the ankle's vertical projection.</summary>
        public static Vector3[] MeasureSoles(Animator humanoid, SkinnedMeshRenderer skin)
        {
            if (!humanoid || !humanoid.isHuman || !skin || !skin.sharedMesh) return null;
            var boneIds = new[] { HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftToes, HumanBodyBones.RightToes };
            var bones = skin.bones;
            var mesh = skin.sharedMesh;
            var positions = mesh.vertices;
            var weights = mesh.boneWeights;
            var bind = mesh.bindposes;
            if (positions.Length != weights.Length) return null;
            var result = new Vector3[boneIds.Length];
            for (int foot = 0; foot < result.Length; foot++)
            {
                var bone = humanoid.GetBoneTransform(boneIds[foot]);
                int index = bone ? System.Array.IndexOf(bones, bone) : -1;
                if (index < 0 || index >= bind.Length) continue;
                float lowest = float.PositiveInfinity;
                Vector3 point = default;
                for (int v = 0; v < positions.Length; v++)
                {
                    if (weights[v].boneIndex0 != index) continue;
                    var height = skin.transform.TransformPoint(positions[v]).y;
                    if (height >= lowest) continue;
                    lowest = height;
                    point = positions[v];
                }
                if (!float.IsPositiveInfinity(lowest)) result[foot] = bind[index].MultiplyPoint3x4(point);
            }
            return result;
        }
    }
}
