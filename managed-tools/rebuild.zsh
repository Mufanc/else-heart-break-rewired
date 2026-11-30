#!/bin/zsh
set -eu

tools_root=${0:A:h}
project_root=${tools_root:h}
unity_editor=${UNITY_EDITOR:?Set UNITY_EDITOR to the Unity Editor executable.}
dotnet=${DOTNET:?Set DOTNET to the dotnet executable.}
cecil_library=${EHB_MONO_CECIL:?Set EHB_MONO_CECIL to Mono.Cecil.dll.}
temp_root=${TMPDIR:?Set TMPDIR to a short writable temporary directory for Unity.}
unity_editor=${unity_editor:A}
dotnet=${dotnet:A}
cecil_library=${cecil_library:A}
temp_root=${temp_root:A}
unity_resources="${unity_editor:h:h}/Resources"
original_managed="$project_root/original-managed"
managed_plugins="$project_root/project/Assets/Plugins/Original"
managed_logs="$project_root/logs"

[[ -x "$unity_editor" && -x "$dotnet" && -r "$cecil_library" ]] || {
    print -u2 'Check UNITY_EDITOR, DOTNET and EHB_MONO_CECIL. They must point to installed executables and Mono.Cecil.dll.'
    exit 1
}
[[ -d "$temp_root" && -w "$temp_root" ]] || {
    print -u2 -r -- "TMPDIR is not a writable directory: $temp_root"
    exit 1
}
[[ -f "$original_managed/SHA256SUMS" && -d "$managed_plugins" ]] || {
    print -u2 'Restore original-managed and project/Assets from the complete project before rebuilding DLLs.'
    exit 1
}

(
    cd "$original_managed"
    shasum -a 256 -c SHA256SUMS
)

mkdir -p "$managed_logs"

rebuild_lock="$managed_logs/unity.lock"
before=""
unity_tmp=""
restore_ready=0

if ! mkdir "$rebuild_lock"; then
    print -u2 -r -- "Another build or DLL rebuild is using $rebuild_lock."
    exit 1
fi

cleanup() {
    local exit_code=$?

    if (( exit_code != 0 && restore_ready )); then
        if ! cp -p "$before/"*.dll "$managed_plugins/"; then
            print -u2 -r -- "Restore the previous DLLs from $before."
            exit_code=1
        fi
    fi

    if [[ -n "$unity_tmp" ]]; then
        rm -rf -- "$unity_tmp"
    fi

    rmdir "$rebuild_lock"

    return "$exit_code"
}

trap cleanup EXIT
trap 'exit 143' TERM
trap 'exit 130' INT

before=$(mktemp -d "$managed_logs/dlls-before-rebuild.XXXXXX")

cp -p "$managed_plugins/"*.dll "$before/"

restore_ready=1

EHB_MONO_CECIL="$cecil_library" zsh "$tools_root/stage.sh" --dlls-only \
    "$original_managed" "$project_root/project" "$unity_resources/Scripting/Managed"

# Bee uses Unix socket paths with a short macOS length limit.
unity_tmp=$(mktemp -d "$temp_root/eh-unity.XXXXXX")

env TMPDIR="$unity_tmp" "$unity_editor" -batchmode -nographics -accept-apiupdate -quit \
    -projectPath "$project_root/project" -logFile "$managed_logs/rebuild-dlls-import.log"

restore_ready=0

print -r -- "Rebuilt game DLLs from $original_managed"
print -r -- "Previous DLLs: $before"
