module ChineseCompatibility

open Mono.Cecil
open Mono.Cecil.Cil

let private methodNamed (ty: TypeDefinition) name = ty.Methods |> Seq.find (fun m -> m.Name = name)
let private called (instruction: Instruction) = instruction.Operand :?> MethodReference
let private insert (method: MethodDefinition) target code =
    let il = method.Body.GetILProcessor()
    for item in method.Body.Instructions do
        if item.OpCode.OperandType = OperandType.ShortInlineBrTarget then
            let name = string item.OpCode.Code
            item.OpCode <- unbox<OpCode> (typeof<OpCodes>.GetField(name.Substring(0, name.Length - 2)).GetValue(null))
    for instruction in code do il.InsertBefore(target, instruction)

let world (target: ModuleDefinition) =
    let translator = target.GetType("GameWorld2.Translator")
    let language = translator.NestedTypes |> Seq.find (fun t -> t.Name = "Language")
    if language.Fields |> Seq.exists (fun f -> f.Name = "SIMPLIFIED_CHINESE") then failwith "Chinese already patched"
    let field = FieldDefinition("SIMPLIFIED_CHINESE", FieldAttributes.Public ||| FieldAttributes.Static ||| FieldAttributes.Literal ||| FieldAttributes.HasDefault, language)
    field.Constant <- 4
    language.Fields.Add(field)
    let load = methodNamed translator "LoadTranslationFiles"
    let code = load.Body.Instructions |> Seq.toArray
    let dictionary = translator.Fields |> Seq.find (fun f -> f.Name = "_dict")
    let add = code |> Array.find (fun i -> i.OpCode = OpCodes.Callvirt && (called i).Name = "Add") |> called
    let create = code |> Array.find (fun i -> i.OpCode = OpCodes.Newobj && (called i).DeclaringType.FullName.StartsWith("System.Collections.Generic.Dictionary`2<System.String")) |> called
    let scan = code |> Array.findIndex (fun i -> i.OpCode = OpCodes.Call && (called i).Name = "GetFilesRecursively")
    insert load code[scan - 2] [
        Instruction.Create(OpCodes.Ldarg_0); Instruction.Create(OpCodes.Ldfld, dictionary)
        Instruction.Create(OpCodes.Ldc_I4_4); Instruction.Create(OpCodes.Newobj, create)
        Instruction.Create(OpCodes.Callvirt, add)
    ]
    let found = methodNamed translator "FoundFile"
    let first = found.Body.Instructions[0]
    let endsWith = found.Body.Instructions |> Seq.find (fun i -> i.OpCode = OpCodes.Callvirt && (called i).Name = "EndsWith") |> called
    let contains = found.Body.Instructions |> Seq.find (fun i -> i.OpCode = OpCodes.Callvirt && (called i).Name = "Contains") |> called
    let read = methodNamed translator "LoadTranslationsFile"
    let scanDirectories = methodNamed translator "GetFilesRecursively"
    let firstScan = scanDirectories.Body.Instructions[0]
    let path = read.Body.Instructions |> Seq.find (fun i -> i.OpCode = OpCodes.Call && (called i).DeclaringType.FullName = "System.IO.Path") |> called
    let fileName = MethodReference("GetFileName", target.TypeSystem.String, path.DeclaringType)
    fileName.Parameters.Add(ParameterDefinition(target.TypeSystem.String))
    let startsWith = MethodReference("StartsWith", target.TypeSystem.Boolean, target.TypeSystem.String, HasThis = true)
    startsWith.Parameters.Add(ParameterDefinition(target.TypeSystem.String))
    let empty = Instruction.Create(OpCodes.Ldc_I4_0)
    insert scanDirectories firstScan [
        Instruction.Create(OpCodes.Ldarg_1); Instruction.Create(OpCodes.Call, fileName); Instruction.Create(OpCodes.Ldstr, ".")
        Instruction.Create(OpCodes.Callvirt, startsWith); Instruction.Create(OpCodes.Brtrue, empty)
        Instruction.Create(OpCodes.Ldarg_1); Instruction.Create(OpCodes.Call, fileName); Instruction.Create(OpCodes.Ldstr, ".bak")
        Instruction.Create(OpCodes.Callvirt, endsWith); Instruction.Create(OpCodes.Brfalse, firstScan)
        empty; Instruction.Create(OpCodes.Newarr, target.TypeSystem.String); Instruction.Create(OpCodes.Ret)
    ]
    insert found first [
        Instruction.Create(OpCodes.Ldarg_1); Instruction.Create(OpCodes.Ldstr, ".zh-Hans.mtf")
        Instruction.Create(OpCodes.Callvirt, endsWith); Instruction.Create(OpCodes.Brfalse, first)
        Instruction.Create(OpCodes.Ldarg_0); Instruction.Create(OpCodes.Ldarg_1); Instruction.Create(OpCodes.Ldc_I4_4)
        Instruction.Create(OpCodes.Call, read); Instruction.Create(OpCodes.Ret)
    ]
    for i in found.Body.Instructions do
        if i.OpCode = OpCodes.Ldstr && (i.Operand = box ".eng" || i.Operand = box ".lat") then
            i.Operand <- box (string i.Operand + ".mtf")
            i.Next.Operand <- endsWith
    let refresh = methodNamed (target.GetType("GameWorld2.World")) "RefreshTranslationLanguage"
    let instructions = refresh.Body.Instructions |> Seq.toArray
    let lastAdd = instructions |> Array.filter (fun i -> i.OpCode = OpCodes.Callvirt && (called i).Name = "Add") |> Array.last
    insert refresh lastAdd.Next [
        Instruction.Create(OpCodes.Ldloc_1); Instruction.Create(OpCodes.Ldstr, "zh-Hans")
        Instruction.Create(OpCodes.Ldc_I4_4); Instruction.Create(OpCodes.Callvirt, called lastAdd)
    ]
    printfn "CHINESE original Translator extended with independent language 4"
    1

let client (target: ModuleDefinition) =
    let bridge = TypeDefinition("", "RewiredLocalization", TypeAttributes.Public ||| TypeAttributes.Abstract ||| TypeAttributes.Sealed, target.TypeSystem.Object)
    target.Types.Add(bridge)
    let func = TypeReference("System", "Func`2", target, target.TypeSystem.Object.Scope)
    let arg = GenericParameter("T", func)
    let result = GenericParameter("TResult", func)
    func.GenericParameters.Add(arg)
    func.GenericParameters.Add(result)
    let generic = GenericInstanceType(func)
    generic.GenericArguments.Add(target.TypeSystem.String)
    generic.GenericArguments.Add(target.TypeSystem.String)
    let handler = FieldDefinition("Handler", FieldAttributes.Public ||| FieldAttributes.Static, generic)
    bridge.Fields.Add(handler)
    let generation = FieldDefinition("Generation", FieldAttributes.Public ||| FieldAttributes.Static, target.TypeSystem.Int32)
    bridge.Fields.Add(generation)
    let apply = MethodDefinition("Text", MethodAttributes.Public ||| MethodAttributes.Static, target.TypeSystem.String)
    apply.Parameters.Add(ParameterDefinition("text", ParameterAttributes.None, target.TypeSystem.String))
    bridge.Methods.Add(apply)
    let invoke = MethodReference("Invoke", result, generic, HasThis = true)
    invoke.Parameters.Add(ParameterDefinition(arg))
    let il = apply.Body.GetILProcessor()
    let fallback = Instruction.Create(OpCodes.Ldarg_0)
    for ins in [
        Instruction.Create(OpCodes.Ldsfld, handler); Instruction.Create(OpCodes.Brfalse, fallback)
        Instruction.Create(OpCodes.Ldsfld, handler); Instruction.Create(OpCodes.Ldarg_0)
        Instruction.Create(OpCodes.Callvirt, invoke); Instruction.Create(OpCodes.Ret)
        fallback; Instruction.Create(OpCodes.Ret)
    ] do il.Append(ins)
    let mutable count = 0
    let rec types (ty: TypeDefinition) = seq { yield ty; for child in ty.NestedTypes do yield! types child }
    for ty in target.Types |> Seq.collect types |> Seq.toArray do
        if ty <> bridge && ty.Name <> "CodeEditorSuggestionMaker" then
            for method in ty.Methods do
                if method.HasBody then
                    for instruction in method.Body.Instructions |> Seq.toArray do
                        if instruction.OpCode = OpCodes.Call || instruction.OpCode = OpCodes.Callvirt || instruction.OpCode = OpCodes.Newobj then
                            match instruction.Operand with
                            | :? MethodReference as call when
                                (call.DeclaringType.FullName = "UnityEngine.GUIContent" ||
                                 ((call.DeclaringType.FullName = "UnityEngine.GUI" || call.DeclaringType.FullName = "UnityEngine.GUILayout") &&
                                  List.contains call.Name ["Label"; "Box"; "Button"; "RepeatButton"; "Toggle"])) &&
                                (call.Parameters |> Seq.exists (fun p -> p.ParameterType.FullName = "System.String")) &&
                                not (call.Parameters |> Seq.exists (fun p -> p.ParameterType.IsByReference)) ->
                                let locals = call.Parameters |> Seq.map (fun p -> VariableDefinition(p.ParameterType)) |> Seq.toArray
                                for local in locals do method.Body.Variables.Add(local)
                                method.Body.InitLocals <- true
                                let stores = locals |> Array.rev |> Array.map (fun v -> Instruction.Create(OpCodes.Stloc, v))
                                let loads = locals |> Array.collect (fun v ->
                                    if v.VariableType.FullName = "System.String" then [|Instruction.Create(OpCodes.Ldloc, v); Instruction.Create(OpCodes.Call, apply)|]
                                    else [|Instruction.Create(OpCodes.Ldloc, v)|])
                                insert method instruction (Seq.append stores loads)
                                count <- count + 1
                            | _ -> ()
    let dialogue = target.GetType("DialogueSubstate")
    let update = methodNamed dialogue "ConversationUpdate"
    let stamp = FieldDefinition("_rewiredGeneration", FieldAttributes.Private, target.TypeSystem.Int32)
    dialogue.Fields.Add(stamp)
    let active = dialogue.Fields |> Seq.find (fun f -> f.Name = "_activeDialogueNode")
    let options = dialogue.Fields |> Seq.find (fun f -> f.Name = "_dialogueOptions")
    let clear = update.Body.Instructions |> Seq.find (fun i -> i.OpCode = OpCodes.Callvirt && (called i).Name = "Clear") |> called
    let first = update.Body.Instructions[0]
    insert update first [
        Instruction.Create(OpCodes.Ldarg_0); Instruction.Create(OpCodes.Ldfld, stamp)
        Instruction.Create(OpCodes.Ldsfld, generation); Instruction.Create(OpCodes.Beq, first)
        Instruction.Create(OpCodes.Ldarg_0); Instruction.Create(OpCodes.Ldsfld, generation); Instruction.Create(OpCodes.Stfld, stamp)
        Instruction.Create(OpCodes.Ldarg_0); Instruction.Create(OpCodes.Ldfld, options); Instruction.Create(OpCodes.Callvirt, clear)
        Instruction.Create(OpCodes.Ldarg_0); Instruction.Create(OpCodes.Ldnull); Instruction.Create(OpCodes.Stfld, active)
    ]
    printfn "CHINESE %d UI presentation sites connected to optional translation delegate" count
    count + 1
