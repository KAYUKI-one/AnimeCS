using System.IO;
using DanbaidongRP.CharacterPipeline.Editor;
using UnityEditor;

namespace AnimeCS.Editor
{
    internal static class CharacterFringeBake
    {
        internal static void Bind(SerializedObject character, string modelPath)
        {
            string name = Path.GetFileNameWithoutExtension(modelPath);
            string explicitHair = name switch
            {
                "Lily" => "Lily_T05",
                "LilyMain" => "LilyMain_HairBangs",
                "Rover" => "Rover_T04",
                "Suomi" => "Suomi_Hair",
                _ => null
            };
            string folder = Path.GetDirectoryName(modelPath).Replace('\\', '/');
            if (explicitHair == null && !File.Exists($"{folder}/{name}Face.txt")) return;

            var (mesh, material) = DanbaidongCharacterSetupTool.BakeFringeMesh(
                modelPath, DanbaidongLookMaps.DefaultLookDevFolder, explicitHair);
            if (!mesh || !material) return;

            character.FindProperty("_fringeMesh").objectReferenceValue = mesh;
            character.FindProperty("_fringeMaterial").objectReferenceValue = material;
        }
    }
}
