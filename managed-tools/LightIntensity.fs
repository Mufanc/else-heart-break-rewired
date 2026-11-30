module LightIntensity

open Mono.Cecil
open Mono.Cecil.Cil

let private helperName = "ElseHeartbreak.Compatibility.LightIntensity"

let resolveClamp (mathf: TypeDefinition) =
    mathf.Methods
    |> Seq.find (fun method ->
        method.Name = "Clamp" && method.IsStatic && method.ReturnType.FullName = "System.Single"
        && method.Parameters.Count = 3
        && (method.Parameters |> Seq.forall (fun parameter -> parameter.ParameterType.FullName = "System.Single")))

let private isIntensitySetter (called: MethodReference) =
    called.Name = "set_intensity" && called.DeclaringType.FullName = "UnityEngine.Light"
    && called.HasThis && called.ReturnType.FullName = "System.Void" && called.Parameters.Count = 1
    && called.Parameters[0].ParameterType.FullName = "System.Single"
    && (match called.DeclaringType.Scope with
        | :? AssemblyNameReference as scope -> scope.Name = "UnityEngine" || scope.Name = "UnityEngine.CoreModule"
        | _ -> false)

let private callsites (client: ModuleDefinition) =
    seq {
        for ty in client.GetTypes() do
            if ty.FullName <> helperName then
                for method in ty.Methods do
                    if method.HasBody then
                        for instruction in method.Body.Instructions do
                            match instruction.Operand with
                            | :? MethodReference as called when isIntensitySetter called -> yield method, instruction, called
                            | _ -> ()
    }

let hasUnpatchedCalls client = callsites client |> Seq.isEmpty |> not

let private writeAdapter (client: ModuleDefinition) (clamp: MethodReference) (setter: MethodReference) =
    let typeAccess = TypeAttributes.NotPublic ||| TypeAttributes.Abstract ||| TypeAttributes.Sealed
    let helper = TypeDefinition("ElseHeartbreak.Compatibility", "LightIntensity", typeAccess, client.TypeSystem.Object)
    let methodAccess = MethodAttributes.Assembly ||| MethodAttributes.Static ||| MethodAttributes.HideBySig
    let apply = MethodDefinition("Set", methodAccess, client.TypeSystem.Void)

    client.Types.Add(helper)
    helper.Methods.Add(apply)
    apply.Parameters.Add(ParameterDefinition("light", ParameterAttributes.None, setter.DeclaringType))
    apply.Parameters.Add(ParameterDefinition("intensity", ParameterAttributes.None, client.TypeSystem.Single))

    let il = apply.Body.GetILProcessor()

    // Unity 4's native setter clamps to [0, 8] before updating the light.
    il.Emit(OpCodes.Ldarg_0)
    il.Emit(OpCodes.Ldarg_1)
    il.Emit(OpCodes.Ldc_R4, 0.0f)
    il.Emit(OpCodes.Ldc_R4, 8.0f)
    il.Emit(OpCodes.Call, client.ImportReference(clamp))
    il.Emit(OpCodes.Callvirt, setter)
    il.Emit(OpCodes.Ret)

    apply

let restore (client: ModuleDefinition) (clamp: MethodReference) =
    let sites = callsites client |> Seq.toArray

    if sites.Length > 0 then
        if not (isNull (client.GetType(helperName))) then failwithf "Adapter name already used in %s" client.Name

        for method, instruction, _ in sites do
            if instruction.OpCode <> OpCodes.Callvirt then
                failwithf "Unexpected Light.intensity opcode %O in %s" instruction.OpCode method.FullName

        let _, _, setter = sites[0]
        let adapter = writeAdapter client clamp setter

        for method, instruction, _ in sites do
            printfn "CALL %s IL_%04X %s -> %s" method.FullName instruction.Offset setter.FullName adapter.FullName
            instruction.OpCode <- OpCodes.Call
            instruction.Operand <- adapter

    sites.Length
