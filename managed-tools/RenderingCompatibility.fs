module RenderingCompatibility

open System.Text.RegularExpressions
open Mono.Cecil
open Mono.Cecil.Cil

let originalLineShader =
    """Shader "Lines/Colored Blended" {SubShader { Pass { Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off Fog { Mode Off } BindChannels { Bind "vertex", vertex Bind "color", color }} } }"""

let restoreLines (target: ModuleDefinition) (engineType: string -> TypeDefinition) =
    let api typeName methodName argType =
        (engineType typeName).Methods
        |> Seq.find (fun candidate ->
            candidate.Name = methodName && not candidate.HasGenericParameters
            && candidate.Parameters.Count = 1 && candidate.Parameters[0].ParameterType.FullName = argType)
        |> target.ImportReference

    let fromShader = api "UnityEngine.Material" ".ctor" "UnityEngine.Shader"
    let loadShader = api "UnityEngine.Resources" "Load" "System.String"
    let shaderType = fromShader.Parameters[0].ParameterType

    let methodOperand (instruction: Instruction) =
        match instruction.Operand with
        | :? MethodReference as called -> called.FullName
        | _ -> ""

    let sites =
        target.GetTypes()
        |> Seq.collect (fun ty -> ty.Methods)
        |> Seq.filter (fun method -> method.HasBody)
        |> Seq.collect (fun method ->
            method.Body.Instructions
            |> Seq.filter (fun instruction -> methodOperand instruction = "System.Void UnityEngine.Material::.ctor(System.String)")
            |> Seq.map (fun instruction -> method, instruction))
        |> Seq.toArray

    if sites.Length <> 2 then
        failwithf "Expected the two original shader-source constructors, found %d" sites.Length

    for method, allocate in sites do
        let original = allocate.Previous
        let instructions = method.Body.Instructions |> Seq.toArray
        let shaderFlags = instructions[instructions.Length - 5..instructions.Length - 2]

        if method.Name <> "CreateLineMaterial" || allocate.OpCode <> OpCodes.Newobj || original.OpCode <> OpCodes.Ldstr
           || Regex.Replace(unbox<string> original.Operand, @"\s+", " ") <> originalLineShader
           || instructions.Length <> 14 || method.Body.ExceptionHandlers.Count <> 0
           || instructions[2].OpCode <> OpCodes.Brtrue || instructions[2].Operand <> (instructions[13] :> obj)
           || shaderFlags[0].OpCode <> OpCodes.Ldsfld
           || methodOperand shaderFlags[1] <> "UnityEngine.Shader UnityEngine.Material::get_shader()"
           || shaderFlags[2].OpCode <> OpCodes.Ldc_I4_S || unbox<sbyte> shaderFlags[2].Operand <> 13y
           || methodOperand shaderFlags[3] <> "System.Void UnityEngine.Object::set_hideFlags(UnityEngine.HideFlags)"
           || shaderFlags[3].Next.OpCode <> OpCodes.Ret then
            failwithf "Unrecognized original line shader setup: %s" method.FullName

        let il = method.Body.GetILProcessor()

        original.Operand <- "LegacyColoredLines"
        il.InsertBefore(allocate, il.Create(OpCodes.Call, loadShader))
        il.InsertBefore(allocate, il.Create(OpCodes.Castclass, shaderType))
        allocate.Operand <- fromShader

        // The shader is a shared imported asset. The original per-material flags still apply.
        for instruction in shaderFlags do il.Remove(instruction)

        printfn "LINE MATERIAL %s" method.FullName

    sites.Length
