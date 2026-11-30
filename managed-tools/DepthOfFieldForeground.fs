module DepthOfFieldForeground

open Mono.Cecil
open Mono.Cecil.Cil

let restore (target: ModuleDefinition) (engineType: string -> TypeDefinition) =
    let foreground = target.GetType("DepthOfField34")
    let helperName = "BlitForegroundWithSnapshot"

    if isNull foreground then
        failwith "Missing original DepthOfField34"

    let resolved typeName name result args =
        let ty = engineType ("UnityEngine." + typeName)

        ty.Methods
        |> Seq.find (fun m ->
            m.Name = name && not m.HasGenericParameters && m.ReturnType.FullName = result
            && (m.Parameters |> Seq.map (fun a -> a.ParameterType.FullName) |> Seq.toList) = args)
        |> target.ImportReference

    let texture = "UnityEngine.Texture"
    let renderTexture = "UnityEngine.RenderTexture"
    let material = "UnityEngine.Material"
    let blit = resolved "Graphics" "Blit" "System.Void" [texture; renderTexture; material; "System.Int32"]

    let rec previous (i: Instruction) =
        if i.Previous.OpCode = OpCodes.Nop then previous i.Previous else i.Previous

    let candidates methodName =
        let original = foreground.Methods |> Seq.find (fun m -> m.Name = methodName)

        original.Body.Instructions
        |> Seq.filter (fun i ->
            match i.Operand with
            | :? MethodReference as called when
                i.OpCode = OpCodes.Call && (called.FullName = blit.FullName || called.Name = helperName) ->
                let loadMaterial = previous (previous i)
                let receiver = previous loadMaterial
                let destination = previous receiver

                match loadMaterial.Operand with
                | :? FieldReference as field ->
                    destination.OpCode = OpCodes.Ldarg_2 && receiver.OpCode = OpCodes.Ldarg_0
                    && field.Name = "dofBlurMaterial"
                | _ -> false
            | _ -> false)
        |> Seq.toArray

    let direct, hex = candidates "BlurFg", candidates "BlurHex"

    if direct.Length <> 2 || hex.Length <> 2 then
        failwithf "Unexpected original foreground writes: BlurFg %d, BlurHex %d" direct.Length hex.Length

    let sites = Array.append direct hex
    let byName = foreground.Methods |> Seq.tryFind (fun m -> m.Name = helperName)

    match byName with
    | Some helper ->
        if sites |> Array.exists (fun i -> (i.Operand :?> MethodReference).FullName <> helper.FullName) then
            failwith "Partial DepthOfField34 foreground migration"

        0
    | None ->
        if sites |> Array.exists (fun i -> (i.Operand :?> MethodReference).FullName <> blit.FullName) then
            failwith "Unexpected source of DepthOfField34 foreground blit"

        let getTexture = resolved "Material" "GetTexture" texture ["System.String"]
        let setTexture = resolved "Material" "SetTexture" "System.Void" ["System.String"; texture]
        let equal = resolved "Object" "op_Equality" "System.Boolean" ["UnityEngine.Object"; "UnityEngine.Object"]
        let descriptor = "UnityEngine.RenderTextureDescriptor"
        let getDescriptor = resolved "RenderTexture" "get_descriptor" descriptor []
        let getTemporary = resolved "RenderTexture" "GetTemporary" renderTexture [descriptor]
        let releaseTemporary = resolved "RenderTexture" "ReleaseTemporary" "System.Void" [renderTexture]
        let copyTexture = resolved "Graphics" "CopyTexture" "System.Void" [texture; texture]
        let helper = MethodDefinition(helperName, MethodAttributes.Private ||| MethodAttributes.Static, target.TypeSystem.Void)

        for p in blit.Parameters do
            helper.Parameters.Add(ParameterDefinition(p.Name, p.Attributes, p.ParameterType))

        let previous = VariableDefinition(blit.Parameters[0].ParameterType)
        let snapshot = VariableDefinition(blit.Parameters[1].ParameterType)

        helper.Body.InitLocals <- true
        helper.Body.Variables.Add previous
        helper.Body.Variables.Add snapshot

        let il = helper.Body.GetILProcessor()
        let validPass = il.Create(OpCodes.Ldarg_2)
        let beginTry = il.Create(OpCodes.Ldarg_1)
        let beginFinally = il.Create(OpCodes.Ldarg_2)
        let plainBlit = il.Create(OpCodes.Ldarg_0)
        let exit = il.Create(OpCodes.Ret)
        let emitBlitArgs () =
            il.Emit OpCodes.Ldarg_0
            il.Emit OpCodes.Ldarg_1
            il.Emit OpCodes.Ldarg_2
            il.Emit OpCodes.Ldarg_3

        il.Emit OpCodes.Ldarg_3
        il.Emit OpCodes.Ldc_I4_1
        il.Emit(OpCodes.Beq, validPass)
        il.Emit OpCodes.Ldarg_3
        il.Emit OpCodes.Ldc_I4_2
        il.Emit(OpCodes.Bne_Un, plainBlit)
        il.Append validPass
        il.Emit(OpCodes.Ldstr, "_TapHigh")
        il.Emit(OpCodes.Callvirt, getTexture)
        il.Emit(OpCodes.Stloc, previous)
        il.Emit(OpCodes.Ldloc, previous)
        il.Emit OpCodes.Ldarg_1
        il.Emit(OpCodes.Call, equal)
        il.Emit(OpCodes.Brfalse, plainBlit)
        il.Emit OpCodes.Ldarg_1
        il.Emit(OpCodes.Callvirt, getDescriptor)
        il.Emit(OpCodes.Call, getTemporary)
        il.Emit(OpCodes.Stloc, snapshot)
        il.Append beginTry
        il.Emit(OpCodes.Ldloc, snapshot)
        il.Emit(OpCodes.Call, copyTexture)

        for property, propertyType in [
            "filterMode", "UnityEngine.FilterMode"
            "wrapModeU", "UnityEngine.TextureWrapMode"
            "wrapModeV", "UnityEngine.TextureWrapMode"
            "wrapModeW", "UnityEngine.TextureWrapMode"
            "anisoLevel", "System.Int32"
            "mipMapBias", "System.Single"
        ] do
            let get = resolved "Texture" ("get_" + property) propertyType []
            let set = resolved "Texture" ("set_" + property) "System.Void" [propertyType]

            il.Emit(OpCodes.Ldloc, snapshot)
            il.Emit OpCodes.Ldarg_1
            il.Emit(OpCodes.Callvirt, get)
            il.Emit(OpCodes.Callvirt, set)

        il.Emit OpCodes.Ldarg_2
        il.Emit(OpCodes.Ldstr, "_TapHigh")
        il.Emit(OpCodes.Ldloc, snapshot)
        il.Emit(OpCodes.Callvirt, setTexture)
        emitBlitArgs ()
        il.Emit(OpCodes.Call, blit)
        il.Emit(OpCodes.Leave, exit)
        il.Append beginFinally
        il.Emit(OpCodes.Ldstr, "_TapHigh")
        il.Emit(OpCodes.Ldloc, previous)
        il.Emit(OpCodes.Callvirt, setTexture)
        il.Emit(OpCodes.Ldloc, snapshot)
        il.Emit(OpCodes.Call, releaseTemporary)
        il.Emit OpCodes.Endfinally
        il.Append plainBlit
        il.Emit OpCodes.Ldarg_1
        il.Emit OpCodes.Ldarg_2
        il.Emit OpCodes.Ldarg_3
        il.Emit(OpCodes.Call, blit)
        il.Append exit

        let cleanup = ExceptionHandler(ExceptionHandlerType.Finally)

        cleanup.TryStart <- beginTry
        cleanup.TryEnd <- beginFinally
        cleanup.HandlerStart <- beginFinally
        cleanup.HandlerEnd <- plainBlit
        helper.Body.ExceptionHandlers.Add cleanup
        foreground.Methods.Add helper

        for site in sites do
            site.Operand <- helper

        sites.Length
