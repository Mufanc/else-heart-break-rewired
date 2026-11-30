using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class OriginalStandaloneBuild
{
    public static void BuildMacArm64()
    {
        string[] arguments = Environment.GetCommandLineArgs();
        int outputArgument = Array.IndexOf(arguments, "-original-build-path");

        if (outputArgument < 0 || outputArgument + 1 == arguments.Length)
            throw new BuildFailedException("Provide an output path with -original-build-path <path.app>.");

        string output = Path.GetFullPath(arguments[outputArgument + 1]);
        string[] scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();

        if (!output.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
            throw new BuildFailedException("The macOS build location must end in .app.");

        if (Directory.Exists(output) || File.Exists(output))
            throw new BuildFailedException($"The macOS build output already exists: {output}");

        if (scenes.Length == 0)
            throw new BuildFailedException("Enable the original scenes in Build Settings.");

        Directory.CreateDirectory(Path.GetDirectoryName(output));

        var namedTarget = NamedBuildTarget.Standalone;
        string macTarget = BuildPipeline.GetBuildTargetName(BuildTarget.StandaloneOSX);
        string architecture = EditorUserBuildSettings.GetPlatformSettings(macTarget, "Architecture");
        var backend = PlayerSettings.GetScriptingBackend(namedTarget);
        var stripping = PlayerSettings.GetManagedStrippingLevel(namedTarget);
        string identifier = PlayerSettings.GetApplicationIdentifier(namedTarget);
        string company = PlayerSettings.companyName;
        string product = PlayerSettings.productName;

        try
        {
            EditorUserBuildSettings.SetPlatformSettings(macTarget, "Architecture", nameof(OSArchitecture.ARM64));
            PlayerSettings.SetScriptingBackend(namedTarget, ScriptingImplementation.Mono2x);
            PlayerSettings.SetManagedStrippingLevel(namedTarget, ManagedStrippingLevel.Disabled);
            PlayerSettings.SetApplicationIdentifier(namedTarget, "local.elseheartbreak.arm64");
            PlayerSettings.companyName = "Else Heart.Break() Local Port";
            PlayerSettings.productName = "Else Heart.Break()";

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = output,
                target = BuildTarget.StandaloneOSX,
                options = BuildOptions.None,
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);

            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException($"macOS ARM64 build finished with {report.summary.result}.");

            Debug.Log($"ORIGINAL STANDALONE ARM64 Mono build succeeded: {scenes.Length} scenes at {report.summary.outputPath}");
        }
        finally
        {
            PlayerSettings.companyName = company;
            PlayerSettings.productName = product;
            PlayerSettings.SetApplicationIdentifier(namedTarget, identifier);
            PlayerSettings.SetManagedStrippingLevel(namedTarget, stripping);
            PlayerSettings.SetScriptingBackend(namedTarget, backend);
            EditorUserBuildSettings.SetPlatformSettings(macTarget, "Architecture", architecture);
        }
    }
}

public sealed class OriginalInitDataBuildProcessor : BuildPlayerProcessor
{
    public override void PrepareForBuild(BuildPlayerContext context)
    {
        if (context.BuildPlayerOptions.target != BuildTarget.StandaloneOSX) return;

        string initData = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "InitData"));

        if (!File.Exists(Path.Combine(initData, "WorldSettings.json")))
            throw new BuildFailedException($"Original game data is missing from {initData}");

        foreach (string file in Directory.EnumerateFiles(initData, "*", SearchOption.AllDirectories).OrderBy(path => path, StringComparer.Ordinal))
        {
            if (Path.GetFileName(file) == ".DS_Store") continue;

            string relative = Path.GetRelativePath(initData, file);

            context.AddAdditionalPathToStreamingAssets(file, Path.Combine("InitData", relative));
        }
    }
}
