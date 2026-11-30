"""Relink exported MonoScript pointers to plugin types from the original DLLs."""

import argparse
import ctypes
from hashlib import md5
import os
from pathlib import Path
import re
import uuid


SCRIPT_REFERENCE = re.compile(rb"(m_Script: \{fileID: )(-?\d+), guid: ([a-f0-9]{32}), type: 3}")
GUID_LINE = re.compile(rb"^guid: ([a-f0-9]{32})$", re.MULTILINE)

LIBSYSTEM = os.environ.get("EHB_LIBSYSTEM")

if not LIBSYSTEM:
    raise RuntimeError("Set EHB_LIBSYSTEM to the macOS system library providing CC_MD4.")

MD4 = ctypes.CDLL(LIBSYSTEM).CC_MD4
MD4.argtypes = [ctypes.c_char_p, ctypes.c_uint32, ctypes.c_void_p]
MD4.restype = ctypes.c_void_p


def guid(text):
    return uuid.UUID(bytes_le=md5(text.encode(), usedforsecurity=False).digest()).hex.encode()


def file_id(namespace, name):
    key = b"s\x00\x00\x00" + (namespace + name).encode()
    digest = ctypes.create_string_buffer(16)

    MD4(key, len(key), digest)

    return str(int.from_bytes(digest.raw[:4], byteorder="little", signed=True)).encode()


def source_assembly(name):
    return {
        "ElseHeartbreakClient": "Assembly-CSharp",
        "ElseHeartbreakClientFirstpass": "Assembly-CSharp-firstpass",
    }.get(name, name)


def script_references(assets, identities, known_scripts=frozenset()):
    updates = {}
    missing = {}
    count = 0

    for path in sorted(assets.rglob("*")):
        if path.suffix not in {".prefab", ".unity", ".asset", ".controller", ".overrideController"} or not path.is_file():
            continue

        with path.open("rb") as stream:
            if stream.read(5) != b"%YAML":
                continue

            data = b"%YAML" + stream.read()

        for match in SCRIPT_REFERENCE.finditer(data):
            if match[2] == b"11500000" and match[3] not in identities and match[3] not in known_scripts:
                missing.setdefault(match[3], set()).add(path.relative_to(assets))

        def replace(match):
            nonlocal count

            if match[2] != b"11500000" or match[3] not in identities:
                return match[0]

            dll_guid, local_id = identities[match[3]]
            count += 1

            return match[1] + local_id + b", guid: " + dll_guid + b", type: 3}"

        result = SCRIPT_REFERENCE.sub(replace, data)

        if result != data:
            updates[path] = result

    return updates, missing, count


def plugin_meta(assembly_guid):
    return b"""fileFormatVersion: 2
guid: """ + assembly_guid + b"""
PluginImporter:
  externalObjects: {}
  serializedVersion: 2
  iconMap: {}
  executionOrder: {}
  defineConstraints: []
  isPreloaded: 0
  isOverridable: 0
  isExplicitlyReferenced: 1
  validateReferences: 1
  platformData:
  - first:
      Any:
    second:
      enabled: 1
      settings: {}
  userData:
  assetBundleName:
  assetBundleVariant:
"""


def write(path, data):
    temporary = path.with_name(path.name + ".tmp")

    temporary.write_bytes(data)
    temporary.replace(path)


def main():
    parser = argparse.ArgumentParser(description=__doc__)

    parser.add_argument("types", type=Path)
    parser.add_argument("assets", type=Path)
    parser.add_argument("plugins", type=Path)
    parser.add_argument("--known-scripts", type=Path, action="append", default=[], metavar="DIRECTORY")
    parser.add_argument("--apply", action="store_true")

    args = parser.parse_args()
    assemblies = {}
    identities = {}

    for plugin in args.plugins.glob("*.dll"):
        assembly = source_assembly(plugin.stem)

        if assembly in assemblies:
            raise SystemExit(f"Multiple plugin files represent {assembly}")

        assemblies[assembly] = plugin

    if not assemblies:
        raise SystemExit(f"No original managed plugins in {args.plugins}")

    for line in args.types.read_text().splitlines():
        assembly, namespace, name = line.split("\t")
        assembly = source_assembly(assembly)

        if assembly in assemblies:
            identities[guid(assembly + namespace + name)] = (guid(assembly), file_id(namespace, name))

    expected = b"21602d65bb4bc96285bff13eb4d0b173"

    if guid("Assembly-CSharpCharacterShell") != expected or expected not in identities:
        raise SystemExit("CharacterShell GUID does not resolve to the original client")

    known_scripts = set()
    for directory in args.known_scripts:
        if not directory.is_dir():
            raise SystemExit(f"Script directory does not exist: {directory}")

        for meta in directory.rglob("*.cs.meta"):
            match = GUID_LINE.search(meta.read_bytes())
            if match:
                known_scripts.add(match[1])

    updates, missing, count = script_references(args.assets, identities, known_scripts)

    for source, files in sorted(missing.items()):
        print("UNKNOWN", source.decode(), ", ".join(str(path) for path in sorted(files)))

    print(f"{count} script references in {len(updates)} assets, {len(missing)} unknown source GUIDs")

    if args.apply and not missing:
        for assembly, plugin in sorted(assemblies.items()):
            meta = plugin.with_suffix(".dll.meta")
            wanted = guid(assembly)

            if meta.exists():
                existing = GUID_LINE.search(meta.read_bytes())

                if existing is None or existing[1] != wanted:
                    raise SystemExit(f"Existing plugin GUID differs from the export convention in {meta}")
            else:
                write(meta, plugin_meta(wanted))

        for path, data in updates.items():
            write(path, data)

    return bool(missing)


if __name__ == "__main__":
    raise SystemExit(main())
