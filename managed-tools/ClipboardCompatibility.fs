module ClipboardCompatibility

open System.Reflection
open Mono.Cecil
open Mono.Cecil.Cil

let restore (client: ModuleDefinition) (guiUtility: TypeDefinition) =
    let isPublicStatic (method: MethodDefinition) =
        not (isNull method) && method.IsPublic && method.IsStatic

    let property = guiUtility.Properties |> Seq.find (fun item -> item.Name = "systemCopyBuffer")

    if property.PropertyType.FullName <> "System.String"
       || not (isPublicStatic property.GetMethod && isPublicStatic property.SetMethod) then
        failwith "Expected public static GUIUtility.systemCopyBuffer accessors"

    let helper = client.GetType("ClipboardHelper")
    let method = helper.Methods |> Seq.find (fun item ->
        item.FullName = "System.Reflection.PropertyInfo ClipboardHelper::GetSystemCopyBufferProperty()")
    let instructions = method.Body.Instructions
    let tokens =
        instructions |> Seq.filter (fun instruction ->
            match instruction.Operand with
            | :? TypeReference as ty -> instruction.OpCode = OpCodes.Ldtoken && ty.FullName = guiUtility.FullName
            | _ -> false)
        |> Seq.length
    let lookups =
        instructions |> Seq.windowed 3 |> Seq.choose (fun code ->
            match code[2].Operand with
            | :? MethodReference as called when
                code[0].OpCode = OpCodes.Ldstr && code[0].Operand = box property.Name
                && code[1].OpCode = OpCodes.Ldc_I4_S && code[2].OpCode = OpCodes.Callvirt
                && called.FullName = "System.Reflection.PropertyInfo System.Type::GetProperty(System.String,System.Reflection.BindingFlags)" ->
                Some code[1]
            | _ -> None)
        |> Seq.toArray

    if not method.IsStatic || tokens <> 1 || lookups.Length <> 1 then
        failwith "Unrecognized original ClipboardHelper lookup"

    let flags = lookups[0]
    let original = BindingFlags.Static ||| BindingFlags.NonPublic
    let modern = original ||| BindingFlags.Public

    match unbox<sbyte> flags.Operand with
    | value when value = sbyte (int modern) -> 0
    | value when value = sbyte (int original) ->
        flags.Operand <- box (sbyte (int modern))
        printfn "CLIPBOARD %s IL_%04X BindingFlags %d -> %d" method.FullName flags.Offset (int original) (int modern)
        1
    | value -> failwithf "Unexpected clipboard BindingFlags %d" value
