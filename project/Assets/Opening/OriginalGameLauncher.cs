using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class OriginalGameLauncher
{
    private static readonly int LegacyBakedShadowDistance = Shader.PropertyToID("_LegacyBakedShadowDistance");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Configure()
    {
#if UNITY_EDITOR
        string workspace = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));

        WorldOwner.INIT_DATA_PATH = Path.Combine(workspace, "InitData") + "/";
        WorldOwner.QUICKSAVE_DATA_PATH = Path.Combine(workspace, "temp", "original-saves") + "/";
#else
        WorldOwner.INIT_DATA_PATH = Path.Combine(Application.streamingAssetsPath, "InitData") + "/";
        WorldOwner.QUICKSAVE_DATA_PATH = Path.Combine(Application.persistentDataPath, "Saves") + "/";
#endif
        Directory.CreateDirectory(WorldOwner.QUICKSAVE_DATA_PATH);
        SceneManager.sceneLoaded -= PrepareScene;
        SceneManager.sceneLoaded += PrepareScene;
    }

#if UNITY_EDITOR
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void LoadRequestedSave()
    {
        string[] arguments = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(arguments, "-original-save");

        if (index < 0) return;

        if (index + 1 == arguments.Length || !File.Exists(arguments[index + 1]))
            throw new FileNotFoundException("The original preview requires a local save file.");

        UnityEngine.Object.FindFirstObjectByType<MainMenu>().LoadGame(Path.GetFullPath(arguments[index + 1]));
    }
#endif

    private static void PrepareScene(Scene scene, LoadSceneMode mode)
    {
        Camera.onPreRender -= SetLegacyBakedShadowDistance;

        if (scene.name == "SecretArcade")
            Camera.onPreRender += SetLegacyBakedShadowDistance;

        if (!scene.path.StartsWith("Assets/RoomScenes/", StringComparison.Ordinal) || !WorldOwner.instance.worldIsLoaded) return;

        // The forward world camera supplies depth for the original soft-particle shaders.
        RunGameWorld.instance.GetComponent<Camera>().depthTextureMode |= DepthTextureMode.Depth;
    }

    private static void SetLegacyBakedShadowDistance(Camera camera)
        => Shader.SetGlobalFloat(LegacyBakedShadowDistance, QualitySettings.shadowDistance);
}
