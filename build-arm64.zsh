#!/bin/zsh
set -eu

project_root=${0:A:h}
unity_editor=${UNITY_EDITOR:?Set UNITY_EDITOR to the Unity Editor executable.}
temp_root=${TMPDIR:?Set TMPDIR to a short writable temporary directory for Unity.}
output_app=${1:-"$project_root/build/release/Else Heart.Break().app"}
unity_editor=${unity_editor:A}
temp_root=${temp_root:A}
output_app=${output_app:a}

if [[ ! -f "$project_root/InitData/WorldSettings.json" || ! -f "$project_root/project/Assets/Plugins/Original/ElseHeartbreakClient.dll" ]]; then
    print -u2 'The local InitData or prepared game DLLs are missing. Restore the complete project files before building.'
    exit 1
fi

[[ -x "$unity_editor" ]] || {
    print -u2 "Unity executable not found: $unity_editor"
    exit 1
}
[[ -d "$temp_root" && -w "$temp_root" ]] || {
    print -u2 -r -- "TMPDIR is not a writable directory: $temp_root"
    exit 1
}
[[ "$output_app" == *.app && ! -L "$output_app" && ( ! -e "$output_app" || -d "$output_app" ) ]] || {
    print -u2 "Choose a .app output path that is not a file or symbolic link: $output_app"
    exit 1
}

build_log=${output_app%.app}.build.log
mkdir -p -- "${output_app:h}"
mkdir -p "$project_root/logs"

unity_lock="$project_root/logs/unity.lock"
unity_tmp=""

if ! mkdir "$unity_lock"; then
    print -u2 -r -- "Another build or DLL rebuild is using $unity_lock."
    exit 1
fi

trap '[[ -z "$unity_tmp" ]] || rm -rf -- "$unity_tmp"; rmdir "$unity_lock"' EXIT
trap 'exit 143' TERM
trap 'exit 130' INT

# Bee uses Unix socket paths with a short macOS length limit.
unity_tmp=$(mktemp -d "$temp_root/eh-unity.XXXXXX")

env TMPDIR="$unity_tmp" "$unity_editor" -batchmode -nographics -accept-apiupdate -quit \
    -projectPath "$project_root/project" -buildTarget OSXUniversal \
    -executeMethod OriginalStandaloneBuild.BuildMacArm64 \
    -original-build-path "$output_app" -logFile "$build_log"

print -r -- "$output_app"
