# Else Heart.Break() Rewired

Else Heart.Break() 的 macOS Apple Silicon 移植工程，使用 Unity 6 构建 ARM64 独立应用。项目以原版资源、数据和游戏逻辑为基线，通过兼容代码适配引擎差异。

游戏资源、初始数据、游戏 DLL 和原始 DLL 基线均保存在项目内，构建和维护使用本地文件。

## 环境要求

- macOS，Apple Silicon。
- 已激活的 Unity **6000.3.29f1** ARM64 编辑器，包含 macOS Mono Player 支持。
- `just`，用于运行项目构建命令。

重新生成游戏 DLL 时，额外需要包含 F# Interactive（`dotnet fsi`）的 .NET SDK，以及 Unity 编辑器附带的 `Mono.Cecil.dll`。

## 构建与运行

在项目根目录设置环境变量。`UNITY_EDITOR` 指向 Unity 可执行文件，`TMPDIR` 指向已存在、可写的短路径临时目录。

```sh
export UNITY_EDITOR="/path/to/Unity.app/Contents/MacOS/Unity"
export TMPDIR="/private/tmp"

just build
open "build/Else Heart.Break().app"
```

上述路径是配置示例，脚本从环境变量读取。Unity 构建工具使用 Unix socket，临时目录路径过长会导致构建失败。

默认输出为 `build/Else Heart.Break().app`，日志为 `build/Else Heart.Break().build.log`。输出路径须以 `.app` 结尾且尚未存在，可通过参数指定。

```sh
just build "build/Else Heart.Break()-dev.app"
```

独立应用包含运行所需的游戏数据。编辑器内运行时，从 Unity 打开 `project/`，游戏读取项目根目录下的 `InitData/`。

## 开发与维护

场景、资源、C# 和着色器在 `project/Assets/` 中维护，修改后运行 `just build`。

### 重新生成游戏 DLL

游戏 DLL 的兼容修改在 `managed-tools/` 的 F# 源码中维护。修改后，关闭当前工程的 Unity 编辑器，保留构建所需的 `UNITY_EDITOR`、`TMPDIR`，再配置以下变量。

```sh
export DOTNET="$(command -v dotnet)"
export EHB_MONO_CECIL="/path/to/Unity.app/Contents/Resources/BuildPipeline/Compilation/ApiUpdater/Mono.Cecil.dll"

just rebuild-dlls
just build "build/Else Heart.Break()-updated.app"
```

`just rebuild-dlls` 从 `original-managed/` 中的原始 DLL 生成适配结果，写入 `project/Assets/Plugins/Original/`。日常构建直接使用这些处理后的 DLL。

处理日志与 DLL 备份保存在 `logs/`，重生成失败时自动恢复备份。

## 项目结构

| 路径 | 用途 |
| --- | --- |
| `project/Assets/` | Unity 游戏资源、场景、C# 和着色器。 |
| `project/Assets/RoomScenes/` | 房间场景、烘焙光照及其绑定。 |
| `project/Assets/Plugins/Original/` | 日常构建使用的游戏 DLL。 |
| `project/Assets/Opening/` | 启动入口和运行时兼容代码。 |
| `project/Assets/Editor/` | Unity 编辑器工具与 ARM64 构建入口。 |
| `project/Packages/`、`project/ProjectSettings/` | Unity 依赖、项目设置和场景构建清单。 |
| `InitData/` | 原版世界设置、剧情、Sprak 程序、NPC 日程与翻译。 |
| `original-managed/` | 原始 DLL 基线与校验清单。 |
| `managed-tools/` | DLL 兼容修改的 F# 源码与重生成脚本。 |
| `justfile`、`build-arm64.zsh` | 命令行构建入口。 |
| `build/`、`logs/` | 应用包、日志与维护备份，由 Git 忽略。 |
