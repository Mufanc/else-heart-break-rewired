using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public static class LegacyParticleAssetTemplates
{
    [Serializable]
    private sealed class Input
    {
        public Effect[] effects = Array.Empty<Effect>();
    }

    [Serializable]
    private sealed class Effect
    {
        public string key = "";
        public string material = "";
        public float minSize = -1;
        public float maxSize = -1;
        public float minEnergy = -1;
        public float maxEnergy = -1;
        public float minEmission = -1;
        public float maxEmission = -1;
        public Vector3 worldVelocity = Vector3.zero;
        public Vector3 localVelocity = Vector3.zero;
        public Vector3 rndVelocity = Vector3.zero;
        public Vector3 tangentVelocity = Vector3.zero;
        public float emitterVelocityScale = 0;
        public float angularVelocity = 0;
        public float rndAngularVelocity = 0;
        public bool rndRotation = false;
        public Vector3 ellipsoid = Vector3.zero;
        public float minEmitterRange = 0;
        public bool worldSpace = true;
        public bool oneShot = false;
        public bool emit = true;
        public Vector3 force = Vector3.zero;
        public Vector3 rndForce = Vector3.zero;
        public Color[] colors = Array.Empty<Color>();
        public float sizeGrow = 0;
        public float damping = 1;
        public float maxParticleSize = -1;
        public bool rendererEnabled = true;
        public int castShadows = 0;
        public bool receiveShadows = false;
        public int sortingLayerID = 0;
        public int sortingOrder = 0;
        public int rendererMode = 0;
        public float cameraVelocityScale = 0;
        public float lengthScale = 2;
        public float velocityScale = 0;
        public int uvTilesX = 1;
        public int uvTilesY = 1;
        public int uvCycles = 1;
    }

    public static void Export()
    {
        string source = ReadPath("-legacy-particle-specs");
        string output = ReadPath("-legacy-particle-output");
        string relative = Path.GetRelativePath(Application.dataPath, output);
        var input = JsonUtility.FromJson<Input>(File.ReadAllText(source));

        if (relative != ".." && !relative.StartsWith("../", StringComparison.Ordinal))
            throw new ArgumentException("The template output directory must be outside Assets.");

        if (EditorSettings.serializationMode != SerializationMode.ForceText)
            throw new InvalidOperationException("The project must serialize prefab assets as text.");

        if (input?.effects == null || input.effects.Length == 0)
            throw new InvalidDataException("Provide at least one effect in the effects array.");

        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var materials = new Dictionary<string, Material>();

        foreach (Effect effect in input.effects)
        {
            if (effect == null || !Regex.IsMatch(effect.key ?? "", @"\A[A-Za-z0-9][A-Za-z0-9_.-]*\z") || !keys.Add(effect.key))
                throw new InvalidDataException($"Invalid or duplicate effect key '{effect?.key}'.");

            Validate(effect);

            string path = effect.material.StartsWith("Assets/", StringComparison.Ordinal)
                ? effect.material : AssetDatabase.GUIDToAssetPath(effect.material);
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);

            if (material == null)
                throw new InvalidDataException($"{effect.key}: material '{effect.material}' did not resolve to a project asset.");

            materials.Add(effect.key, material);
        }

        string folder = "__LegacyParticleTemplates_" + Guid.NewGuid().ToString("N");
        string folderGuid = AssetDatabase.CreateFolder("Assets", folder);

        if (string.IsNullOrEmpty(folderGuid))
            throw new IOException("Unable to create the temporary prefab asset folder.");

        string assetFolder = AssetDatabase.GUIDToAssetPath(folderGuid);
        Scene scene = default;

        try
        {
            scene = EditorSceneManager.NewPreviewScene();

            foreach (Effect effect in input.effects)
            {
                var root = new GameObject(effect.key);

                try
                {
                    SceneManager.MoveGameObjectToScene(root, scene);
                    Configure(root.AddComponent<ParticleSystem>(), materials[effect.key], effect);
                    root.AddComponent<LegacyParticleDynamics>().Configure(JsonUtility.ToJson(effect));

                    string path = $"{assetFolder}/{effect.key}.prefab";
                    PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);

                    if (!saved) throw new IOException($"Unable to save '{path}'.");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(root);
                }
            }

            string diskFolder = Path.Combine(Application.dataPath, Path.GetFileName(assetFolder));

            Directory.CreateDirectory(output);

            foreach (string key in keys)
                File.Copy(Path.Combine(diskFolder, key + ".prefab"), Path.Combine(output, key + ".prefab"), true);

            Debug.Log($"LEGACY PARTICLE TEMPLATES exported {keys.Count} prefabs to {output}");
        }
        finally
        {
            if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene);

            if (!AssetDatabase.DeleteAsset(assetFolder))
                throw new IOException($"Unable to remove temporary asset folder '{assetFolder}'.");
        }
    }

    private static string ReadPath(string flag)
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, flag);

        if (index < 0 || index + 1 == args.Length || args[index + 1].StartsWith("-", StringComparison.Ordinal))
            throw new ArgumentException($"Provide a path with {flag}.");

        return Path.GetFullPath(args[index + 1]);
    }

    private static void Validate(Effect effect)
    {
        if (string.IsNullOrWhiteSpace(effect.material) ||
            !(effect.minSize >= 0 && effect.maxSize >= effect.minSize &&
              effect.minEnergy >= 0 && effect.maxEnergy > 0 && effect.maxEnergy >= effect.minEnergy &&
              effect.minEmission >= 0 && effect.maxEmission >= effect.minEmission &&
              effect.maxParticleSize >= 0))
            throw new InvalidDataException($"{effect.key}: missing material or invalid size, lifetime, or emission ranges.");

        if (effect.colors == null || (effect.colors.Length != 0 && effect.colors.Length != 5) ||
            !(effect.minEmitterRange >= 0 && float.IsFinite(effect.minEmitterRange)) ||
            !(effect.sizeGrow > -1 && effect.rndAngularVelocity >= 0 && effect.damping >= 0 && float.IsFinite(effect.damping)) ||
            effect.rendererMode != 0 ||
            !Enum.IsDefined(typeof(ShadowCastingMode), effect.castShadows) ||
            effect.uvTilesX < 1 || effect.uvTilesY < 1 || effect.uvCycles < 1)
            throw new InvalidDataException($"{effect.key}: unsupported shape, velocity, animator, or renderer parameters.");

        if (ParticleCapacity(effect) > int.MaxValue)
            throw new InvalidDataException($"{effect.key}: the particle capacity exceeds Unity's supported range.");
    }

    private static double ParticleCapacity(Effect effect) =>
        1 + Math.Ceiling(effect.maxEmission * ((double)effect.maxEnergy + (effect.oneShot ? 1 : 0)));

    private static void Configure(ParticleSystem system, Material material, Effect effect)
    {
        system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = system.main;

        main.maxParticles = (int)ParticleCapacity(effect);
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Shape;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;

        var emission = system.emission;
        var shape = system.shape;

        emission.enabled = false;
        shape.enabled = false;
        // Authored animation clips drive the scale even when the native emitter is disabled.
        shape.scale = effect.ellipsoid;

        if (effect.uvTilesX > 1 || effect.uvTilesY > 1)
        {
            var sheet = system.textureSheetAnimation;

            sheet.enabled = true;
            sheet.numTilesX = effect.uvTilesX;
            sheet.numTilesY = effect.uvTilesY;
            sheet.cycleCount = effect.uvCycles;
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0, 1, 1));
        }

        ConfigureRenderer(system.GetComponent<ParticleSystemRenderer>(), material, effect);
    }

    private static void ConfigureRenderer(ParticleSystemRenderer renderer, Material material, Effect effect)
    {
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.alignment = ParticleSystemRenderSpace.View;
        renderer.sortMode = ParticleSystemSortMode.None;
        renderer.cameraVelocityScale = effect.cameraVelocityScale;
        renderer.lengthScale = effect.lengthScale;
        renderer.velocityScale = effect.velocityScale;
        renderer.maxParticleSize = effect.maxParticleSize;
        renderer.shadowCastingMode = (ShadowCastingMode)effect.castShadows;
        renderer.receiveShadows = effect.receiveShadows;
        renderer.sortingLayerID = effect.sortingLayerID;
        renderer.sortingOrder = effect.sortingOrder;
        renderer.sharedMaterial = material;
        renderer.enabled = effect.rendererEnabled;
    }
}
