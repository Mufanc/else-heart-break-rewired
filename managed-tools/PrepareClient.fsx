#load "LightIntensity.fs"
#load "RenderingCompatibility.fs"
#load "DepthOfFieldCoc.fs"
#load "DepthOfFieldForeground.fs"
#load "RainRippleHeight.fs"
#load "ClipboardCompatibility.fs"
#load "RelayReadAccess.fs"
#load "ChineseCompatibility.fs"
#load "FirstPersonInput.fs"

open System
open System.Collections.Generic
open System.IO
open System.Security.Cryptography
open Mono.Cecil
open Mono.Cecil.Cil

let args = fsi.CommandLineArgs
let source, destination = Path.GetFullPath(args[1]), Path.GetFullPath(args[2])
let unityRoots = args[3..]

let clientNames =
    dict ["Assembly-CSharp", "ElseHeartbreakClient"; "Assembly-CSharp-firstpass", "ElseHeartbreakClientFirstpass"]

let gameAssemblies =
    [
        "Assembly-CSharp"; "Assembly-CSharp-firstpass"; "Assembly-UnityScript"; "Assembly-UnityScript-firstpass"
        "Boo.Lang"; "GameTypes"; "GameWorld2"; "Grimm"; "Newtonsoft.Json"
        "ProgrammingLanguageNr1"; "Relay"; "TingTing"; "UnityScript.Lang"
    ]

let typeChanges =
    dict [
        for name in [
            "NavMesh"; "NavMeshAgent"; "NavMeshHit"; "NavMeshObstacle"; "NavMeshObstacleShape"
            "NavMeshPath"; "NavMeshPathStatus"; "NavMeshTriangulation"; "ObstacleAvoidanceType"
            "OffMeshLink"; "OffMeshLinkData"; "OffMeshLinkType"
        ] do
            "UnityEngine." + name, "UnityEngine.AI." + name

        "UnityEngine.PhysicMaterial", "UnityEngine.PhysicsMaterial"
        "UnityEngine.PhysicMaterialCombine", "UnityEngine.PhysicsMaterialCombine"
    ]

let componentGetters =
    set [
        "get_animation"; "get_audio"; "get_camera"; "get_collider"; "get_collider2D"
        "get_constantForce"; "get_hingeJoint"; "get_light"; "get_particleSystem"
        "get_renderer"; "get_rigidbody"; "get_rigidbody2D"
    ]

if String.Equals(destination, source, StringComparison.OrdinalIgnoreCase) ||
   destination.StartsWith(source.TrimEnd(Path.DirectorySeparatorChar) + string Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) then
    failwith "Destination overlaps the original game directory"

let rec types (ty: TypeDefinition) =
    seq {
        yield ty
        yield! ty.NestedTypes |> Seq.collect types
    }

let modules =
    unityRoots
    |> Seq.collect (fun root -> Directory.EnumerateFiles(root, "UnityEngine*.dll", SearchOption.AllDirectories))
    |> Seq.distinctBy Path.GetFileName
    |> Seq.map AssemblyDefinition.ReadAssembly
    |> Seq.toArray

let unityTypes = Dictionary<string, TypeDefinition>()

for assembly in modules do
    for ty in assembly.MainModule.Types |> Seq.collect types do
        if ty.Namespace.StartsWith("UnityEngine", StringComparison.Ordinal) then
            unityTypes.TryAdd(ty.FullName, ty) |> ignore

if unityRoots.Length > 0 && not (unityTypes.ContainsKey("UnityEngine.AI.NavMeshAgent")) then
    failwith "Supply the Unity 6 Managed directories containing UnityEngine.AIModule.dll and CoreModule.dll"

let engineScope (ty: TypeReference) =
    match ty.Scope with
    | :? AssemblyNameReference as reference -> reference.Name = "UnityEngine" || reference.Name.StartsWith("UnityEngine.")
    | _ -> false

let rec signature (ty: TypeReference) =
    match ty with
    | :? GenericParameter as parameter -> sprintf "%A:%d" parameter.Type parameter.Position
    | :? GenericInstanceType as generic ->
        signature generic.ElementType + "<" + (generic.GenericArguments |> Seq.map signature |> String.concat ",") + ">"
    | :? ArrayType as array -> signature array.ElementType + "[" + String.replicate (array.Rank - 1) "," + "]"
    | :? ByReferenceType as reference -> signature reference.ElementType + "&"
    | _ -> ty.FullName

let sameMethod (old: MethodReference) (candidate: MethodDefinition) =
    old.Name = candidate.Name &&
    old.HasThis = candidate.HasThis &&
    old.GenericParameters.Count = candidate.GenericParameters.Count &&
    old.Parameters.Count = candidate.Parameters.Count &&
    signature old.ReturnType = signature candidate.ReturnType &&
    Seq.forall2
        (fun (left: ParameterDefinition) (right: ParameterDefinition) -> signature left.ParameterType = signature right.ParameterType)
        old.Parameters candidate.Parameters

let relevantTypes = set [
    "CharacterShell"; "Shell"; "SoundDictionary"; "MimanHelper"; "ShellManager"; "WorldOwner"; "WalkSoundManager"; "MessageCollector"
]

let resolveMethod owner old =
    match unityTypes.TryGetValue(owner) with
    | true, ty -> ty.Methods |> Seq.tryFind (sameMethod old)
    | false, _ -> None

let auditMethod (method: MethodDefinition) =
    if relevantTypes.Contains(method.DeclaringType.Name) && method.HasBody then
        for instruction in method.Body.Instructions do
            match instruction.Operand with
            | :? MethodReference as called when engineScope called.DeclaringType ->
                let definition = called.GetElementMethod()
                let owner = definition.DeclaringType.GetElementType().FullName

                if (resolveMethod owner definition).IsNone then
                    printfn "UNRESOLVED %s IL_%04X %s" method.FullName instruction.Offset called.FullName
            | _ -> ()

let patchAssembly (assembly: AssemblyDefinition) =
    let client = assembly.MainModule
    let mutable count = 0

    for ty in client.GetTypeReferences() do
        if engineScope ty then
            match typeChanges.TryGetValue(ty.FullName) with
            | true, replacement ->
                let previous = ty.FullName
                let modern = client.ImportReference(unityTypes[replacement])

                ty.Scope <- modern.Scope
                ty.Namespace <- modern.Namespace
                ty.Name <- modern.Name
                count <- count + 1
                printfn "TYPE %s -> %s" previous modern.FullName
            | false, _ -> ()

    for ty in client.Types |> Seq.collect types do
        for method in ty.Methods do
            if method.HasBody then
                for instruction in method.Body.Instructions do
                    match instruction.Operand with
                    | :? MethodReference as called when
                        (instruction.OpCode = OpCodes.Call || instruction.OpCode = OpCodes.Callvirt) &&
                        called.HasThis && called.Parameters.Count = 0 && engineScope called.DeclaringType &&
                        (called.DeclaringType.FullName = "UnityEngine.Component" ||
                         called.DeclaringType.FullName = "UnityEngine.GameObject") &&
                        componentGetters.Contains(called.Name) ->
                        let replacement = unityTypes[called.DeclaringType.FullName].Methods |> Seq.find (fun candidate ->
                            candidate.Name = "GetComponent" && candidate.GenericParameters.Count = 1 && candidate.Parameters.Count = 0)
                        let specialization = new GenericInstanceMethod(client.ImportReference(replacement))

                        specialization.GenericArguments.Add(called.ReturnType)
                        printfn "CALL %s IL_%04X %s -> %s" method.FullName instruction.Offset called.FullName specialization.FullName
                        instruction.Operand <- specialization
                        count <- count + 1
                    | :? MethodReference as called when
                        called.DeclaringType.FullName = "UnityEngine.AudioLowPassFilter" &&
                        called.Name = "set_lowpassResonaceQ" && engineScope called.DeclaringType ->
                        let replacement = unityTypes[called.DeclaringType.FullName].Methods |> Seq.find (fun candidate ->
                            candidate.Name = "set_lowpassResonanceQ" && candidate.Parameters.Count = 1 &&
                            candidate.Parameters[0].ParameterType.FullName = "System.Single")

                        printfn "CALL %s IL_%04X %s -> %s" method.FullName instruction.Offset called.FullName replacement.FullName
                        instruction.Operand <- client.ImportReference(replacement)
                        count <- count + 1
                    | _ -> ()

            auditMethod method

    count <- count + LightIntensity.restore client (LightIntensity.resolveClamp unityTypes["UnityEngine.Mathf"])

    if assembly.Name.Name = "Assembly-CSharp" then
        count <- count + RenderingCompatibility.restoreLines client (fun name -> unityTypes[name])
        count <- count + RainRippleHeight.apply client
        count <- count + ClipboardCompatibility.restore client unityTypes["UnityEngine.GUIUtility"]
        count <- count + ChineseCompatibility.client client
        count <- count + FirstPersonInput.apply client (fun name -> unityTypes[name])

    if assembly.Name.Name = "Assembly-UnityScript-firstpass" then
        let coc = DepthOfFieldCoc.restore client
        let foreground = DepthOfFieldForeground.restore client (fun name -> unityTypes[name])

        count <- count + coc + foreground
        printfn "DEPTH OF FIELD %d CoC passes and %d foreground passes" coc foreground

    count

let renameClientReferences (assembly: AssemblyDefinition) =
    let mutable count = 0

    match clientNames.TryGetValue(assembly.Name.Name) with
    | true, name ->
        assembly.Name.Name <- name
        assembly.MainModule.Name <- name + ".dll"
        count <- count + 1
    | false, _ -> ()

    for reference in assembly.MainModule.AssemblyReferences do
        match clientNames.TryGetValue(reference.Name) with
        | true, name ->
            reference.Name <- name
            count <- count + 1
        | false, _ -> ()

    count

let hash path =
    use input = File.OpenRead(path)
    Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant()

Directory.CreateDirectory(destination) |> ignore

for name in gameAssemblies do
    let filename = name + ".dll"
    let input = Path.Combine(source, filename)

    use assembly = AssemblyDefinition.ReadAssembly(input, ReaderParameters(InMemory = true))

    let patched =
        if unityRoots.Length > 0 && (assembly.MainModule.AssemblyReferences |> Seq.exists (fun reference -> reference.Name = "UnityEngine")) then
            patchAssembly assembly + renameClientReferences assembly
        elif unityRoots.Length > 0 then
            let relayReadAccess = if name = "Relay" then RelayReadAccess.apply assembly.MainModule else 0

            let chinese = if name = "GameWorld2" then ChineseCompatibility.world assembly.MainModule else 0

            relayReadAccess + chinese + renameClientReferences assembly
        else
            0

    let output = Path.Combine(destination, assembly.Name.Name + ".dll")

    if patched > 0 then
        let temporary = output + ".tmp"

        assembly.Write(temporary)

        use verified = AssemblyDefinition.ReadAssembly(temporary, ReaderParameters(InMemory = true))

        if verified.Name.FullName <> assembly.Name.FullName then
            failwithf "Assembly identity changed in %s" filename

        File.Move(temporary, output, true)
    else
        File.Copy(input, output, true)

    printfn "STAGED %s %d changes %s -> %s" filename patched (hash input) (hash output)

for assembly in modules do
    assembly.Dispose()
