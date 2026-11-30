#!/bin/zsh
set -euo pipefail

dlls_only=0

if [[ ${1:-} == --dlls-only ]]; then
    dlls_only=1
    shift
fi

if (( $# < 3 )); then
    print -u2 "Usage: zsh stage.sh [--dlls-only] ORIGINAL_MANAGED PROJECT UNITY_MANAGED [ADDITIONAL_UNITY_MANAGED...]"
    exit 2
fi

types_tool_dir=${0:A:h}
managed_source=$1
unity_project=$2
shift 2

managed_plugins="$unity_project/Assets/Plugins/Original"
managed_logs="$types_tool_dir/../logs"
shader_resources="$unity_project/Assets/Resources"
cecil_library=${EHB_MONO_CECIL:?Set EHB_MONO_CECIL to Mono.Cecil.dll.}
dotnet=${DOTNET:?Set DOTNET to the dotnet executable.}
cecil_library=${cecil_library:A}
dotnet=${dotnet:A}

if [[ ! -r "$cecil_library" || ! -x "$dotnet" ]]; then
    print -u2 'Check DOTNET and EHB_MONO_CECIL. They must point to the dotnet executable and Mono.Cecil.dll.'
    exit 1
fi

if (( ! dlls_only )); then
    python=${PYTHON:?Set PYTHON to the Python 3 executable for script remapping.}
    python=${python:A}

    : ${EHB_LIBSYSTEM:?Set EHB_LIBSYSTEM to the macOS system library providing CC_MD4.}

    [[ -x "$python" ]] || {
        print -u2 -r -- "PYTHON is not executable: $python"
        exit 1
    }
fi

mkdir -p "$managed_logs"

managed_output="$managed_plugins"

if (( dlls_only )); then
    managed_output=$(mktemp -d "$managed_logs/dlls.XXXXXX")
    trap 'rm -rf -- "$managed_output"' EXIT
fi

"$dotnet" fsi --nologo "--reference:$cecil_library" --exec "$types_tool_dir/PrepareClient.fsx" \
    "$managed_source" "$managed_output" "$@" > "$managed_logs/managed-stage.txt"

if (( dlls_only )); then
    # The project assets already reference these plugin GUIDs.
    for dll in "$managed_output/"*.dll; do
        if [[ ! -f "$managed_plugins/${dll:t}.meta" ]]; then
            print -u2 -r -- "Missing Unity metadata for ${dll:t}."
            exit 1
        fi
    done

    mv -f -- "$managed_output/"*.dll "$managed_plugins/"
    exit 0
fi

"$dotnet" fsi --nologo "--reference:$cecil_library" --exec "$types_tool_dir/ScriptTypes.fsx" \
    "$managed_plugins" > "$managed_logs/original-script-types.tsv"
"$python" "$types_tool_dir/remap_scripts.py" "$managed_logs/original-script-types.tsv" "$unity_project/Assets" \
    "$managed_plugins" --apply

mkdir -p "$shader_resources"
cp -p "$types_tool_dir/LegacyColoredLines.shader" "$types_tool_dir/LegacyColoredLines.shader.meta" "$shader_resources/"
