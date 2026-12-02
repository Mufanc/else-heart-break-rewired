module FirstPersonInput

open Mono.Cecil
open Mono.Cecil.Cil

let private addFirstPersonReturn (active: FieldDefinition) (method: MethodDefinition) (emit: ILProcessor -> Instruction list) =
    let il = method.Body.GetILProcessor()
    let first = method.Body.Instructions[0]

    il.InsertBefore(first, il.Create(OpCodes.Ldsfld, active))
    il.InsertBefore(first, il.Create(OpCodes.Brfalse, first))

    for instruction in emit il do
        il.InsertBefore(first, instruction)

    il.InsertBefore(first, il.Create(OpCodes.Ret))

let keepWallsVisible (client: ModuleDefinition) (active: FieldDefinition) =
    let group = client.GetType("HideGroup")
    let methodNamed name = group.Methods |> Seq.find (fun method -> method.Name = name)
    let shouldShow = methodNamed "get_ShouldShow"
    let refresh = methodNamed "Update"
    let code = refresh.Body.Instructions
    let showing =
        code |> Seq.windowed 2 |> Seq.pick (fun pair ->
            match pair[1].Operand with
            | :? Instruction as target when pair[0].OpCode = OpCodes.Ldloc_0 && pair[1].OpCode = OpCodes.Brfalse ->
                Some target
            | _ -> None)

    let comparison =
        code |> Seq.skip (code.IndexOf(showing) + 1) |> Seq.takeWhile (fun instruction -> instruction.OpCode <> OpCodes.Bge_Un)
        |> Seq.toArray

    if comparison.Length <> 7 then failwith "Unexpected HideGroup visibility comparison"

    let branch = comparison[comparison.Length - 1].Next
    let il = refresh.Body.GetILProcessor()

    addFirstPersonReturn active shouldShow (fun il -> [il.Create(OpCodes.Ldc_I4_1)])

    for instruction in comparison do
        il.Remove(instruction)

    il.InsertAfter(showing, il.Create(OpCodes.Call, shouldShow))
    branch.OpCode <- OpCodes.Brtrue

    let update = MethodDefinition("Update", refresh.Attributes, refresh.ReturnType)
    let updateIl = update.Body.GetILProcessor()

    refresh.Name <- "RefreshVisibility"
    refresh.IsPublic <- true
    group.Methods.Add(update)
    updateIl.Emit(OpCodes.Ldarg_0)
    updateIl.Emit(OpCodes.Call, refresh)
    updateIl.Emit(OpCodes.Ret)

    2

let trackMouseWalk (roaming: TypeDefinition) (active: FieldDefinition) =
    let mouse = roaming.Methods |> Seq.find (fun method -> method.Name = "HandleMouseInput")
    let sites =
        mouse.Body.Instructions
        |> Seq.choose (fun instruction ->
            match instruction.Operand with
            | :? MethodReference as called when called.DeclaringType.FullName = "GameWorld2.Character" ->
                match called.Name with
                | "WalkToTingAndInteract" | "WalkToTingAndHack" | "WalkToTingAndUseHandItem" ->
                    Some (instruction, called)
                | _ -> None
            | _ -> None)
        |> Seq.toArray

    if sites.Length <> 4 then failwithf "Expected 4 mouse interaction walks, found %d" sites.Length

    let buffered = roaming.Fields |> Seq.find (fun field -> field.Name = "_bufferedInteractionTarget")
    let target = FieldDefinition("MouseWalkTarget", FieldAttributes.Public ||| FieldAttributes.Static, buffered.FieldType)
    let il = mouse.Body.GetILProcessor()

    roaming.Fields.Add(target)

    for site, called in sites do
        if called.Parameters.Count <> 1 ||
           not (List.contains called.Parameters[0].ParameterType.FullName ["TingTing.Ting"; "GameWorld2.MimanTing"]) then
            failwithf "Unexpected mouse interaction signature: %s" called.FullName

        il.InsertBefore(site, il.Create(OpCodes.Ldsfld, active))
        il.InsertBefore(site, il.Create(OpCodes.Brfalse, site))
        il.InsertBefore(site, il.Create(OpCodes.Dup))
        il.InsertBefore(site, il.Create(OpCodes.Stsfld, target))

    sites.Length

let stabilizePosition (client: ModuleDefinition) (active: FieldDefinition) =
    let shell = client.GetType("Shell")
    let character = client.GetType("CharacterShell")
    let getCharacter = character.Methods |> Seq.find (fun method -> method.Name = "get_character")
    let memberMethod name =
        client.GetMemberReferences()
        |> Seq.pick (function
            | :? MethodReference as method when method.FullName = name -> Some method
            | _ -> None)

    let isAvatar = memberMethod "System.Boolean GameWorld2.Character::get_isAvatar()"
    let changed = memberMethod "System.Boolean TingTing.WorldCoordinate::op_Inequality(TingTing.WorldCoordinate,TingTing.WorldCoordinate)"
    let method = shell.Methods |> Seq.find (fun method -> method.Name = "OnPositionChanged")
    let first = method.Body.Instructions[0]
    let afterSnap =
        method.Body.Instructions |> Seq.windowed 2 |> Seq.pick (fun code ->
            match code[0].Operand, code[1].Operand with
            | (:? MethodReference as method), (:? Instruction as target)
                when method.FullName = "System.Boolean Shell::ShouldSnapPosAndDir()" && code[1].OpCode = OpCodes.Brfalse ->
                Some target
            | _ -> None)

    let il = method.Body.GetILProcessor()

    // Relay notifies on repeated coordinates, including the fallback write in ShellUpdate.
    for instruction in
        [il.Create(OpCodes.Ldsfld, active)
         il.Create(OpCodes.Brfalse, first)
         il.Create(OpCodes.Ldarg_1)
         il.Create(OpCodes.Ldarg_2)
         il.Create(OpCodes.Call, changed)
         il.Create(OpCodes.Brtrue, first)
         il.Create(OpCodes.Ldarg_0)
         il.Create(OpCodes.Isinst, character)
         il.Create(OpCodes.Brfalse, first)
         il.Create(OpCodes.Ldarg_0)
         il.Create(OpCodes.Castclass, character)
         il.Create(OpCodes.Callvirt, getCharacter)
         il.Create(OpCodes.Callvirt, isAvatar)
         il.Create(OpCodes.Brtrue, afterSnap)] do
        il.InsertBefore(first, instruction)

    printfn "FIRST PERSON POSITION skipped grid snaps for unchanged avatar coordinates"

    let setPosition = memberMethod "System.Void TingTing.Ting::set_position(TingTing.WorldCoordinate)"
    let getRoom = memberMethod "TingTing.Room TingTing.Ting::get_room()"
    let getTile = memberMethod "TingTing.PointTileNode TingTing.Room::GetTile(GameTypes.IntPoint)"
    let localPosition =
        client.GetMemberReferences()
        |> Seq.pick (function
            | :? FieldReference as field when field.FullName = "GameTypes.IntPoint TingTing.WorldCoordinate::localPosition" ->
                Some field
            | _ -> None)

    let sync = MethodDefinition("SyncPositionFromTransform", MethodAttributes.Assembly ||| MethodAttributes.Static,
        client.TypeSystem.Void)
    let position = ParameterDefinition("position", ParameterAttributes.None, setPosition.Parameters[0].ParameterType)

    sync.Parameters.Add(ParameterDefinition("ting", ParameterAttributes.None, setPosition.DeclaringType))
    sync.Parameters.Add(position)
    shell.Methods.Add(sync)

    let syncIl = sync.Body.GetILProcessor()
    let write = syncIl.Create(OpCodes.Ldarg_0)
    let doneWriting = syncIl.Create(OpCodes.Ret)

    // Keep the avatar's last valid game tile while the physical path crosses a grid gap.
    syncIl.Emit(OpCodes.Ldarg_0)
    syncIl.Emit(OpCodes.Isinst, isAvatar.DeclaringType)
    syncIl.Emit(OpCodes.Brfalse, write)
    syncIl.Emit(OpCodes.Ldarg_0)
    syncIl.Emit(OpCodes.Castclass, isAvatar.DeclaringType)
    syncIl.Emit(OpCodes.Callvirt, isAvatar)
    syncIl.Emit(OpCodes.Brfalse, write)
    syncIl.Emit(OpCodes.Ldarg_0)
    syncIl.Emit(OpCodes.Callvirt, getRoom)
    syncIl.Emit(OpCodes.Ldarga, position)
    syncIl.Emit(OpCodes.Ldfld, localPosition)
    syncIl.Emit(OpCodes.Callvirt, getTile)
    syncIl.Emit(OpCodes.Brfalse, doneWriting)
    syncIl.Append(write)
    syncIl.Emit(OpCodes.Ldarg_1)
    syncIl.Emit(OpCodes.Callvirt, setPosition)
    syncIl.Append(doneWriting)

    for owner, name in [shell, "ApplyTransformPositionToTing"; shell, "SnapTingToShellPosition"; character, "ShellUpdate"] do
        let site =
            (owner.Methods |> Seq.find (fun method -> method.Name = name)).Body.Instructions
            |> Seq.filter (fun instruction ->
                match instruction.Operand with
                | :? MethodReference as target -> target.FullName = setPosition.FullName
                | _ -> false)
            |> Seq.exactlyOne

        site.OpCode <- OpCodes.Call
        site.Operand <- sync

    4

let private keepTooltipNearAim (client: ModuleDefinition) (active: FieldDefinition) (pointer: MethodDefinition) =
    let shell = client.GetType("Shell")
    let anchor = shell.Methods |> Seq.find (fun method -> method.Name = "AnchorPointOnScreen")
    let draw = shell.Methods |> Seq.find (fun method -> method.Name = "OnGUI")
    let show = shell.Fields |> Seq.find (fun field -> field.Name = "_showTooltip")
    let first = anchor.Body.Instructions[0]
    let project =
        anchor.Body.Instructions |> Seq.find (fun instruction ->
            match instruction.Operand with
            | :? MethodReference as method -> method.FullName = "UnityEngine.Vector3 UnityEngine.Camera::WorldToScreenPoint(UnityEngine.Vector3)"
            | _ -> false)
    let il = anchor.Body.GetILProcessor()
    let firstDraw = draw.Body.Instructions[0]

    for instruction in
        [il.Create(OpCodes.Ldsfld, active)
         il.Create(OpCodes.Brfalse, first)
         il.Create(OpCodes.Call, pointer)
         il.Create(OpCodes.Br, project.Next)] do
        il.InsertBefore(first, instruction)

    // First-person labels share one screen position, so only draw the current target.
    addFirstPersonReturn active draw (fun il ->
        [il.Create(OpCodes.Ldarg_0); il.Create(OpCodes.Ldfld, show); il.Create(OpCodes.Brtrue, firstDraw)])

    2

let private filterPointerHits (client: ModuleDefinition) (roaming: TypeDefinition) (active: FieldDefinition) =
    let raycastName = "UnityEngine.RaycastHit[] UnityEngine.Physics::RaycastAll(UnityEngine.Ray,System.Single)"
    let sites =
        ["GetWorldTilePoint"; "GetInteractableShellUnderMouse"; "IsGameObjectUnderMouse"]
        |> List.map (fun name ->
            let method = roaming.Methods |> Seq.find (fun item -> item.Name = name)
            let hit =
                method.Body.Instructions |> Seq.pick (fun instruction ->
                    match instruction.Operand with
                    | :? MethodReference as target when target.FullName = raycastName -> Some (instruction, target)
                    | _ -> None)

            method.Body.GetILProcessor(), hit)

    let _, (_, raycast) = List.head sites
    let hits = raycast.ReturnType
    let func = TypeReference("System", "Func`2", client, client.TypeSystem.CoreLibrary)
    let callbackType = GenericInstanceType(func)

    func.GenericParameters.Add(GenericParameter("T", func))
    func.GenericParameters.Add(GenericParameter("TResult", func))
    callbackType.GenericArguments.Add(hits)
    callbackType.GenericArguments.Add(hits)

    let invoke = MethodReference("Invoke", func.GenericParameters[1], callbackType)
    let callback = FieldDefinition("FirstPersonRaycastFilter", FieldAttributes.Public ||| FieldAttributes.Static, callbackType)
    let filter = MethodDefinition("FilterPointerHits", MethodAttributes.Private ||| MethodAttributes.Static, hits)

    invoke.HasThis <- true
    invoke.Parameters.Add(ParameterDefinition(func.GenericParameters[0]))
    filter.Parameters.Add(ParameterDefinition(hits))
    roaming.Fields.Add(callback)
    roaming.Methods.Add(filter)

    let il = filter.Body.GetILProcessor()
    let unchanged = il.Create(OpCodes.Ldarg_0)

    il.Emit(OpCodes.Ldsfld, active)
    il.Emit(OpCodes.Brfalse, unchanged)
    il.Emit(OpCodes.Ldsfld, callback)
    il.Emit(OpCodes.Brfalse, unchanged)
    il.Emit(OpCodes.Ldsfld, callback)
    il.Emit(OpCodes.Ldarg_0)
    il.Emit(OpCodes.Callvirt, invoke)
    il.Emit(OpCodes.Ret)
    il.Append(unchanged)
    il.Emit(OpCodes.Ret)

    for siteIl, (site, _) in sites do
        siteIl.InsertAfter(site, siteIl.Create(OpCodes.Call, filter))

    sites.Length

let apply (client: ModuleDefinition) (unityType: string -> TypeDefinition) =
    let roaming = client.GetType("PlayerRoamingState")
    let methodNamed name = roaming.Methods |> Seq.find (fun method -> method.Name = name)
    let importMethod typeName name parameters =
        (unityType typeName).Methods
        |> Seq.find (fun method ->
            method.Name = name && (method.Parameters |> Seq.map (fun p -> p.ParameterType.FullName) |> Seq.toList) = parameters)
        |> client.ImportReference

    let input = importMethod "UnityEngine.Input" "get_mousePosition" []
    let mainCamera = importMethod "UnityEngine.Camera" "get_main" []
    let viewportToScreen = importMethod "UnityEngine.Camera" "ViewportToScreenPoint" ["UnityEngine.Vector3"]
    let vector = importMethod "UnityEngine.Vector3" ".ctor" ["System.Single"; "System.Single"; "System.Single"]

    let active = FieldDefinition("FirstPersonInput", FieldAttributes.Public ||| FieldAttributes.Static, client.TypeSystem.Boolean)
    let pointer = MethodDefinition("GetRoamingPointer", MethodAttributes.Assembly ||| MethodAttributes.Static, input.ReturnType)

    roaming.Fields.Add(active)
    roaming.Methods.Add(pointer)

    let il = pointer.Body.GetILProcessor()
    let original = il.Create(OpCodes.Call, input)

    il.Emit(OpCodes.Ldsfld, active)
    il.Emit(OpCodes.Brfalse, original)
    il.Emit(OpCodes.Call, mainCamera)
    il.Emit(OpCodes.Ldc_R4, 0.5f)
    il.Emit(OpCodes.Ldc_R4, 0.5f)
    il.Emit(OpCodes.Ldc_R4, 0.0f)
    il.Emit(OpCodes.Newobj, vector)
    il.Emit(OpCodes.Callvirt, viewportToScreen)
    il.Emit(OpCodes.Ret)
    il.Append(original)
    il.Emit(OpCodes.Ret)

    let mutable changed = 0

    for name, expected in ["get_mouseScreenPosition", 2; "OnUpdate", 5; "HoveringActionMenu", 1
                           "GetInteractableShellUnderMouse", 1; "IsGameObjectUnderMouse", 1; "GetWorldTilePoint", 1] do
        let sites =
            (methodNamed name).Body.Instructions
            |> Seq.filter (fun instruction ->
                match instruction.Operand with
                | :? MethodReference as called -> instruction.OpCode = OpCodes.Call && called.FullName = input.FullName
                | _ -> false)
            |> Seq.toArray

        if sites.Length <> expected then
            failwithf "Expected %d original mouse reads in %s, found %d" expected name sites.Length

        for site in sites do
            site.Operand <- pointer
            changed <- changed + 1

    let ground = methodNamed "GetWorldTilePoint"
    let mouseGround = MethodDefinition("GetWorldTilePointForMouse", ground.Attributes, ground.ReturnType)
    let target = ground.Parameters[0]
    let mouseGroundIl = mouseGround.Body.GetILProcessor()
    let groundCall =
        (methodNamed "HandleMouseInput").Body.Instructions |> Seq.filter (fun instruction ->
            match instruction.Operand with
            | :? MethodReference as called -> called.FullName = ground.FullName
            | _ -> false) |> Seq.exactlyOne
    let noCoordinate =
        ground.Body.Instructions |> Seq.pick (fun instruction ->
            match instruction.Operand with
            | :? FieldReference as field when field.FullName = "TingTing.WorldCoordinate TingTing.WorldCoordinate::NONE" -> Some field
            | _ -> None)

    mouseGround.Parameters.Add(ParameterDefinition(target.Name, target.Attributes, target.ParameterType))
    roaming.Methods.Add(mouseGround)
    ground.IsPublic <- true
    groundCall.Operand <- mouseGround

    mouseGroundIl.Emit(OpCodes.Ldarg_0)
    mouseGroundIl.Emit(OpCodes.Ldarg_1)
    mouseGroundIl.Emit(OpCodes.Call, ground)
    mouseGroundIl.Emit(OpCodes.Ret)

    addFirstPersonReturn active mouseGround (fun il ->
        [il.Create(OpCodes.Ldarg_1)
         il.Create(OpCodes.Ldsfld, noCoordinate)
         il.Create(OpCodes.Stobj, noCoordinate.FieldType)
         il.Create(OpCodes.Ldc_I4_0)])
    addFirstPersonReturn active (methodNamed "ControlCamera") (fun _ -> [])

    let keyInput = methodNamed "HandleKeyInput"
    let hackKey, getKeyDown, skipHack =
        keyInput.Body.Instructions |> Seq.windowed 3 |> Seq.pick (fun code ->
            match code[0].Operand, code[1].Operand, code[2].Operand with
            | (:? sbyte as key), (:? MethodReference as called), (:? Instruction as target)
                when key = 104y && code[0].OpCode = OpCodes.Ldc_I4_S &&
                     called.FullName = "System.Boolean UnityEngine.Input::GetKeyDown(UnityEngine.KeyCode)" &&
                     code[2].OpCode = OpCodes.Brfalse ->
                Some (code[0], code[1], target)
            | _ -> None)

    let keys = keyInput.Body.GetILProcessor()
    let originalHackKey = keys.Create(OpCodes.Ldc_I4_S, unbox<sbyte> hackKey.Operand)

    hackKey.OpCode <- OpCodes.Ldsfld
    hackKey.Operand <- active
    keys.InsertAfter(hackKey, keys.Create(OpCodes.Brtrue, skipHack))
    keys.InsertBefore(getKeyDown, originalHackKey)

    printfn "FIRST PERSON INPUT centered %d roaming reads and gated ground walking, orbit controls and H" changed

    changed + 3 + stabilizePosition client active + trackMouseWalk roaming active + keepWallsVisible client active +
        keepTooltipNearAim client active pointer + filterPointerHits client roaming active
