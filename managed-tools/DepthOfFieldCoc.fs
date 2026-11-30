module DepthOfFieldCoc

open Mono.Cecil
open Mono.Cecil.Cil

let private findSource (target: ModuleDefinition) (methodName, materialName, passCode, passOperand) =
    let methodDef =
        target.GetTypes()
        |> Seq.collect (fun ty -> ty.Methods)
        |> Seq.find (fun methodDef -> methodDef.FullName = methodName)

    let sources =
        methodDef.Body.Instructions
        |> Seq.windowed 6
        |> Seq.choose (fun code ->
            match code[3].Operand, code[5].Operand with
            | (:? FieldReference as field), (:? MethodReference as call) when
                (code[0].OpCode = OpCodes.Ldarg_1 || code[0].OpCode = OpCodes.Ldnull)
                && code[1].OpCode = OpCodes.Ldarg_1 && code[2].OpCode = OpCodes.Ldarg_0
                && code[3].OpCode = OpCodes.Ldfld && field.FullName = materialName
                && code[4].OpCode = passCode && code[4].Operand = passOperand
                && code[5].OpCode = OpCodes.Call
                && call.FullName = "System.Void UnityEngine.Graphics::Blit(UnityEngine.Texture,UnityEngine.RenderTexture,UnityEngine.Material,System.Int32)" -> Some code[0]
            | _ -> None)
        |> Seq.toArray

    if sources.Length <> 1 then
        failwithf "Expected one original CoC call in %s for %O %O; found %d" methodName passCode passOperand sources.Length

    sources[0]

let restore (target: ModuleDefinition) =
    let writeScatter = "System.Void DepthOfFieldScatter::WriteCoc(UnityEngine.RenderTexture,UnityEngine.RenderTexture,UnityEngine.RenderTexture,System.Boolean)"
    let scatterMaterial = "UnityEngine.Material DepthOfFieldScatter::dofHdrMaterial"
    let calls = [
        "System.Void DepthOfField34::OnRenderImage(UnityEngine.RenderTexture,UnityEngine.RenderTexture)",
            "UnityEngine.Material DepthOfField34::dofMaterial", OpCodes.Ldc_I4_3, null
        writeScatter, scatterMaterial, OpCodes.Ldc_I4_S, box 13y
        writeScatter, scatterMaterial, OpCodes.Ldc_I4_0, null
    ]
    let changed = calls |> List.map (findSource target) |> List.filter (fun source -> source.OpCode = OpCodes.Ldarg_1)

    // These alpha-only passes sample depth/overlap through unmodified UVs, without the source color texture.
    for instruction in changed do
        instruction.OpCode <- OpCodes.Ldnull

    changed.Length
