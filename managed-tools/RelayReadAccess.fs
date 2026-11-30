module RelayReadAccess

open Mono.Cecil
open Mono.Cecil.Cil

let apply (relay: ModuleDefinition) =
    let iterator = relay.GetType("RelayLib.RelayTwo/<Load>c__Iterator2")
    let moveNext = iterator.Methods |> Seq.find (fun method -> method.Name = "MoveNext")
    let opening =
        moveNext.Body.Instructions
        |> Seq.choose (fun instruction ->
            match instruction.Operand with
            | :? MethodReference as called when instruction.OpCode = OpCodes.Newobj
                                                && called.DeclaringType.FullName = "System.IO.FileStream" ->
                Some (instruction, called)
            | _ -> None)
        |> Seq.exactlyOne

    let instruction, constructor = opening
    let prefix = "System.Void System.IO.FileStream::.ctor(System.String,System.IO.FileMode"

    match constructor.FullName with
    | signature when signature = prefix + ")" && instruction.Previous.OpCode = OpCodes.Ldc_I4_3 ->
        let read = MethodReference(constructor.Name, constructor.ReturnType, constructor.DeclaringType, HasThis = true)
        let access = TypeReference("System.IO", "FileAccess", relay, constructor.DeclaringType.Scope, true)
        let il = moveNext.Body.GetILProcessor()

        for parameter in constructor.Parameters do
            read.Parameters.Add(ParameterDefinition(parameter.ParameterType))

        read.Parameters.Add(ParameterDefinition(access))
        il.InsertBefore(instruction, il.Create(OpCodes.Ldc_I4_1))
        instruction.Operand <- read
        printfn "RELAY %s IL_%04X FileMode.Open, FileAccess.Read" moveNext.FullName instruction.Offset

        1
    | signature when signature = prefix + ",System.IO.FileAccess)"
                     && instruction.Previous.OpCode = OpCodes.Ldc_I4_1
                     && instruction.Previous.Previous.OpCode = OpCodes.Ldc_I4_3 -> 0
    | _ -> failwithf "Unexpected original Relay load constructor: %s" constructor.FullName
