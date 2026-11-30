module RainRippleHeight

open Mono.Cecil
open Mono.Cecil.Cil

let apply (client: ModuleDefinition) =
    let rain = client.GetType("RainController")
    let update = rain.Methods |> Seq.find (fun method -> method.FullName = "System.Void RainController::Update(System.Boolean)")
    let height =
        client.GetType("Shell").Methods
        |> Seq.find (fun method -> method.IsStatic && method.FullName = "System.Single Shell::GetSurfaceHeight(UnityEngine.Vector3)")

    let sites =
        update.Body.Instructions
        |> Seq.choose (fun instruction ->
            match instruction.Operand with
            | :? MethodReference as called when instruction.OpCode = OpCodes.Callvirt
                                               && called.FullName = "System.Void UnityEngine.ParticleSystem::Emit(UnityEngine.Vector3,UnityEngine.Vector3,System.Single,System.Single,UnityEngine.Color32)" ->
                Some (instruction, called)
            | _ -> None)
        |> Seq.toArray

    if sites.Length <> 1 then
        failwithf "Expected one original rain ripple emission, found %d" sites.Length

    let site, emit = sites[0]
    let wrapper = MethodDefinition("EmitGroundRipple", MethodAttributes.Private ||| MethodAttributes.Static ||| MethodAttributes.HideBySig, emit.ReturnType)

    rain.Methods.Add(wrapper)
    wrapper.Parameters.Add(ParameterDefinition("particles", ParameterAttributes.None, emit.DeclaringType))

    for parameter in emit.Parameters do
        wrapper.Parameters.Add(ParameterDefinition(parameter.Name, ParameterAttributes.None, parameter.ParameterType))

    let il = wrapper.Body.GetILProcessor()
    let skip = il.Create(OpCodes.Ret)

    il.Emit(OpCodes.Ldarg_1)
    il.Emit(OpCodes.Call, height)
    il.Emit(OpCodes.Ldc_R4, 0.0f)
    il.Emit(OpCodes.Blt, skip)

    for parameter in wrapper.Parameters do
        il.Emit(OpCodes.Ldarg, parameter)

    il.Emit(OpCodes.Callvirt, emit)
    il.Append(skip)

    // The caller draws its original random values before the height check.
    site.OpCode <- OpCodes.Call
    site.Operand <- wrapper

    printfn "RAIN RIPPLE %s IL_%04X checks the original surface height" update.FullName site.Offset

    1
