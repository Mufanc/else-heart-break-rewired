using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class ApartmentOpeningEditor
{
    private const string Requested = "ApartmentOpening.Launch";

    static ApartmentOpeningEditor()
    {
        EditorApplication.playModeStateChanged += Changed;
    }

    [MenuItem("Else Heart.Break()/Play First-Person Preview")]
    private static void LaunchFirstPersonPreview()
    {
        if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) LaunchOriginal();
    }

    [MenuItem("Else Heart.Break()/Play First-Person Preview", true)]
    private static bool CanLaunchFirstPersonPreview() => !EditorApplication.isPlayingOrWillChangePlaymode;

    public static void LaunchOriginal()
    {
        EditorSceneManager.OpenScene(EditorBuildSettings.scenes[0].path, OpenSceneMode.Single);
        SessionState.SetBool(Requested, true);
        EditorApplication.EnterPlaymode();
    }

    private static void Changed(PlayModeStateChange change)
    {
        if (change != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Requested, false)) return;

        SessionState.SetBool(Requested, false);

        if (Application.isBatchMode) return;

        var gameViewType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView", true);
        var gameView = (EditorWindow)ScriptableObject.CreateInstance(gameViewType);

        gameView.titleContent = new GUIContent("Else Heart.Break() · Unity arm64");
        gameView.minSize = new Vector2(680, 460);
        gameView.position = new Rect(90, 80, 1180, 760);
        gameView.ShowUtility();
        gameViewType.GetProperty("drawGizmos", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?.SetValue(gameView, false);
        gameView.Focus();
        Debug.Log("OPENING Game View ready");
    }
}
