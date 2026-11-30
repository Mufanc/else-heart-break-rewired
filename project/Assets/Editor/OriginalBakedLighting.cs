using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class OriginalBakedLighting
{
    [Serializable]
    private sealed class Source
    {
        public Room[] scenes;
    }

    [Serializable]
    private sealed class Room
    {
        public string path;
        public int mode;
        public Page[] pages;
        public Binding[] renderers;
    }

    [Serializable]
    private sealed class Page
    {
        public Atlas color;
        public Atlas secondary;
    }

    [Serializable]
    private sealed class Atlas
    {
        public string name;
        public int width;
        public int height;
        public int format;
        public int mipCount;
        public int filterMode;
        public int aniso;
        public int wrap;
        public float mipBias;
        public string payload;
    }

    [Serializable]
    private sealed class Binding
    {
        public long id;
        public int index;
        public float[] st;
        public bool staticBatched;

        // These source meshes contain atlas-space UVs in their static batches.
        public Vector4 AtlasTransform => staticBatched ? new Vector4(1, 1, 0, 0) : new Vector4(st[0], st[1], st[2], st[3]);
    }

    public static void Install()
    {
        string[] arguments = Environment.GetCommandLineArgs();
        int flag = Array.IndexOf(arguments, "-original-lightmap-manifest");

        if (flag < 0 || flag + 1 == arguments.Length)
            throw new ArgumentException("Supply -original-lightmap-manifest <manifest.json>.");

        string file = Path.GetFullPath(arguments[flag + 1]);
        var source = JsonUtility.FromJson<Source>(File.ReadAllText(file));

        foreach (Room room in source.scenes)
        {
            if (!File.Exists(LightingPath(room)))
                InstallRoom(room, Path.GetDirectoryName(file));
        }

        AssetDatabase.Refresh();

        foreach (Room room in source.scenes)
            BindBakedMaterials(room);

        AssetDatabase.Refresh();

        foreach (Room room in source.scenes)
            VerifyRoom(room, Path.GetDirectoryName(file));
    }

    private static string LightingPath(Room room) => Path.ChangeExtension(room.path, null) + "/OriginalBakedLighting.asset";

    private static void InstallRoom(Room room, string inputFolder)
    {
        Scene scene = EditorSceneManager.OpenScene(room.path);
        Dictionary<long, MeshRenderer> renderers = SceneRenderers(scene);
        string assetPath = LightingPath(room);

        if (File.Exists(assetPath))
            throw new IOException($"Lighting asset already exists at {assetPath}");

        if (room.renderers.Any(binding => !renderers.ContainsKey(binding.id) || binding.index >= room.pages.Length))
            throw new InvalidDataException($"Original renderer or atlas slot missing from {room.path}");

        var lighting = new LightingDataAsset(scene);
        AssetDatabase.CreateAsset(lighting, assetPath);
        using var serialized = new SerializedObject(lighting);
        var inspectorMode = typeof(SerializedObject).GetProperty("inspectorMode", BindingFlags.Instance | BindingFlags.NonPublic);
        inspectorMode.SetValue(serialized, Enum.Parse(inspectorMode.PropertyType, "Debug"));

        // Unity's second atlas binding carries Unity 4 Near data for the compatibility shaders.
        serialized.FindProperty("m_LightmapsMode").intValue =
            (int)(room.mode == 1 ? LightmapsMode.CombinedDirectional : LightmapsMode.NonDirectional);
        SerializedProperty pages = serialized.FindProperty("m_Lightmaps");
        pages.arraySize = room.pages.Length;

        for (int i = 0; i < room.pages.Length; i++)
        {
            Page source = room.pages[i];
            var page = pages.GetArrayElementAtIndex(i);
            page.FindPropertyRelative("m_Lightmap").objectReferenceValue = ImportAtlas(source.color, inputFolder, lighting);

            if (!string.IsNullOrEmpty(source.secondary?.payload))
                page.FindPropertyRelative("m_DirLightmap").objectReferenceValue = ImportAtlas(source.secondary, inputFolder, lighting);
        }

        SerializedProperty layouts = serialized.FindProperty("m_LightmappedRendererData");
        SerializedProperty identifiers = serialized.FindProperty("m_LightmappedRendererDataIDs");
        layouts.arraySize = identifiers.arraySize = room.renderers.Length;

        for (int i = 0; i < room.renderers.Length; i++)
        {
            Binding binding = room.renderers[i];
            var layout = layouts.GetArrayElementAtIndex(i);
            var id = identifiers.GetArrayElementAtIndex(i);
            var rendererId = GlobalObjectId.GetGlobalObjectIdSlow(renderers[binding.id]);

            layout.FindPropertyRelative("lightmapIndex").intValue = binding.index;
            layout.FindPropertyRelative("lightmapIndexDynamic").intValue = ushort.MaxValue;
            layout.FindPropertyRelative("lightmapST").vector4Value = binding.AtlasTransform;
            layout.FindPropertyRelative("lightmapSTDynamic").vector4Value = new Vector4(1, 1, 0, 0);
            id.FindPropertyRelative("targetObject").longValue = (long)rendererId.targetObjectId;
            id.FindPropertyRelative("targetPrefab").longValue = (long)rendererId.targetPrefabId;
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();

        if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(lighting, out string guid, out long localId))
            throw new InvalidOperationException($"Cannot resolve {assetPath}");

        string sceneText = File.ReadAllText(room.path);
        var yaml = new Regex(@"(?m)^LightmapSettings:\r?\n  m_ObjectHideFlags: 0\r?$");

        if (yaml.Matches(sceneText).Count != 1 || sceneText.Contains("  m_LightingDataAsset:"))
            throw new InvalidDataException($"Unexpected lightmap settings in {room.path}");

        sceneText = yaml.Replace(sceneText, match =>
            match.Value + $"\n  m_LightingDataAsset: {{fileID: {localId}, guid: {guid}, type: 2}}");
        File.WriteAllText(room.path, sceneText);
    }

    private static void BindBakedMaterials(Room room)
    {
        Scene scene = EditorSceneManager.OpenScene(room.path);
        var renderers = SceneRenderers(scene);
        var lighting = AssetDatabase.LoadAssetAtPath<LightingDataAsset>(LightingPath(room));
        var bakedMaterials = new Dictionary<Material, Material>();
        var bindings = room.renderers.Select(binding => binding.id).ToHashSet();
        string original = File.ReadAllText(room.path);

        // The renderer documents also carry mesh batching and component links from Unity 4.
        const string rendererYaml = @"(?ms)^--- !u!23 &(-?\d+)\r?\n.*?(?=^--- |\z)";
        const string materialsYaml = @"(?m)^  m_Materials:\r?\n(?<refs>(?:  - \{[^\r\n]+\}\r?\n)+)";
        const string referenceYaml = @"\{fileID: (-?\d+)(?:, guid: [0-9a-f]+, type: \d+)?\}";
        string updated = Regex.Replace(original, rendererYaml, document =>
        {
            long id = long.Parse(document.Groups[1].Value);
            if (!bindings.Contains(id)) return document.Value;

            Material[] materials = renderers[id].sharedMaterials;
            return Regex.Replace(document.Value, materialsYaml, list =>
            {
                int index = 0;
                string references = Regex.Replace(list.Groups["refs"].Value, referenceYaml, reference =>
                {
                    Material material = materials[index++];
                    if (material == null) return reference.Value;

                    string shaderName = BakedShaderName(material.shader.name, reference.Groups[1].Value);
                    if (shaderName == null) return reference.Value;

                    if (!bakedMaterials.TryGetValue(material, out Material baked))
                    {
                        var shader = AssetDatabase.LoadAssetAtPath<Shader>($"Assets/Shader/LegacyBaked{shaderName}.shader");

                        if (shader == null || ShaderUtil.ShaderHasError(shader))
                            throw new InvalidOperationException($"Legacy baked shader failed: {shaderName}");

                        baked = new Material(material) { shader = shader, name = material.name };
                        baked.SetFloat("_LegacyDualLightmap", room.mode == 1 ? 1f : 0f);
                        AssetDatabase.AddObjectToAsset(baked, lighting);
                        bakedMaterials.Add(material, baked);
                    }

                    if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(baked, out string guid, out long localId))
                        throw new InvalidOperationException($"Cannot resolve baked material {baked.name}");

                    return $"{{fileID: {localId}, guid: {guid}, type: 2}}";
                });

                if (index != materials.Length)
                    throw new InvalidDataException($"Material list mismatch for {scene.name}:{id}");

                return list.Value.Substring(0, list.Groups["refs"].Index - list.Index) + references;
            });
        });

        if (updated == original) return;

        AssetDatabase.SaveAssets();
        File.WriteAllText(room.path, updated);
        Debug.Log($"ORIGINAL LIGHTMAP SHADERS {scene.name}: {bakedMaterials.Count} materials");
    }

    private static string BakedShaderName(string current, string materialId) => (current, materialId) switch
    {
        ("Legacy Shaders/Diffuse" or "Diffuse", _) => "Diffuse",
        ("Legacy Shaders/Bumped Diffuse" or "Bumped Diffuse", _) => "BumpedDiffuse",
        ("Legacy Shaders/Reflective/Bumped Specular" or "Reflective/Bumped Specular", _) => "ReflectiveBumpedSpecular",
        ("Self-Illumin/Diffuse", _) => "IlluminDiffuse",
        ("BothFaceCullingDiffuse", _) => "NoFaceCullingDiffuse",
        ("Transparent/Diffuse", _) => "AlphaDiffuse",
        ("Transparent/Cutout/Diffuse", _) => "AlphaTestDiffuse",
        (_, "10302") => "Diffuse",
        ("Special/DiffuseDualLightmap" or "Special/TerminalGlass" or "Custom/AnimatedScrollingTexture", _) => null,
        _ when current.StartsWith("ElseHeartbreak/Legacy Baked/", StringComparison.Ordinal) => null,
        _ => throw new InvalidDataException($"Unrecognized original baked shader {current} ({materialId})"),
    };

    private static Texture2D ImportAtlas(Atlas atlas, string folder, LightingDataAsset lighting)
    {
        var texture = new Texture2D(atlas.width, atlas.height, (TextureFormat)atlas.format, atlas.mipCount, true)
        {
            name = atlas.name,
            filterMode = (FilterMode)atlas.filterMode,
            anisoLevel = atlas.aniso,
            wrapMode = (TextureWrapMode)atlas.wrap,
            mipMapBias = atlas.mipBias,
        };

        byte[] bytes = File.ReadAllBytes(Path.Combine(folder, atlas.payload));

        if (texture.GetRawTextureData<byte>().Length != bytes.Length)
            throw new InvalidDataException($"Texture size mismatch for {atlas.name}");

        texture.LoadRawTextureData(bytes);
        texture.Apply(false, false);
        AssetDatabase.AddObjectToAsset(texture, lighting);

        return texture;
    }

    private static Dictionary<long, MeshRenderer> SceneRenderers(Scene scene)
        => scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<MeshRenderer>(true))
            .ToDictionary(renderer => (long)GlobalObjectId.GetGlobalObjectIdSlow(renderer).targetObjectId);

    private static void VerifyRoom(Room room, string folder)
    {
        Scene scene = EditorSceneManager.OpenScene(room.path);
        LightmapData[] pages = LightmapSettings.lightmaps;

        if (pages.Length != room.pages.Length)
            throw new InvalidOperationException($"{scene.name} loaded {pages.Length} of {room.pages.Length} original atlas slots");

        for (int i = 0; i < pages.Length; i++)
        {
            VerifyAtlas(room.pages[i].color, pages[i].lightmapColor, folder);
            VerifyAtlas(room.pages[i].secondary, pages[i].lightmapDir, folder);
        }

        var renderers = SceneRenderers(scene);

        foreach (Binding binding in room.renderers)
        {
            MeshRenderer renderer = renderers[binding.id];

            if (renderer.lightmapIndex != binding.index || (renderer.lightmapScaleOffset - binding.AtlasTransform).sqrMagnitude > 1e-10f)
                throw new InvalidOperationException($"Incorrect atlas binding for {scene.name}:{binding.id} {renderer.name} ({renderer.lightmapIndex}, {renderer.lightmapScaleOffset})");
        }

        Debug.Log($"ORIGINAL LIGHTMAP {scene.name}: {pages.Length} atlas slots, {room.renderers.Length} renderer bindings");
    }

    private static void VerifyAtlas(Atlas source, Texture2D texture, string folder)
    {
        if (string.IsNullOrEmpty(source?.payload))
        {
            if (texture != null) throw new InvalidDataException("Unexpected secondary atlas");

            return;
        }

        if (texture == null || texture.name != source.name || texture.mipmapCount != source.mipCount
            || !texture.GetRawTextureData().SequenceEqual(File.ReadAllBytes(Path.Combine(folder, source.payload))))
            throw new InvalidDataException($"Original atlas bytes differ for {source.name}");
    }
}
