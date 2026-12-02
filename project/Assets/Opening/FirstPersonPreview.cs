using System;
using System.Collections.Generic;
using System.Reflection;
using GameWorld2;
using TingTing;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

[DefaultExecutionOrder(1000)]
public sealed class FirstPersonPreview : MonoBehaviour
{
    private const float MinimumMovementSquared = 1e-8f;
    private const float EyeFieldOfView = 65f;
    private const float EyeNearPlane = 0.06f;
    private const float TerminalTransitionTime = 0.4f;
    private const float MiddleDoubleClickWindow = 0.5f;

    private static readonly FieldInfo BufferedGroundWalk = typeof(PlayerRoamingState)
        .GetField("_bufferedWalkTarget", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo BufferedInteraction = typeof(PlayerRoamingState)
        .GetField("_bufferedInteractionTarget", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo IgnoreMouseInputTimer = typeof(PlayerRoamingState)
        .GetField("_ignoreMouseInputTimer", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo BubbleSpeaker = typeof(Bubble)
        .GetField("_followThis", BindingFlags.Instance | BindingFlags.NonPublic);

    private static FirstPersonPreview activePreview;

    private readonly Dictionary<Transform, Transform> headCrowns = new();
    private readonly List<(GameObject part, int layer)> mapLayers = new();
    private bool requested;
    private WorldSettings settings;
    private bool scriptedCamera;
    private ComputerInteractionState terminal;
    private Camera view;
    private Camera mapCamera;
    private int restoreCullingMask;
    private GreatCamera orbit;
    private bool restoreOrbitEnabled;
    private CharacterShell avatarShell;
    private NavMeshAgent avatarAgent;
    private Transform eyePoint;
    private DepthOfFieldScatter depthOfField;
    private SkinnedMeshRenderer body;
    private Animator avatarAnimator;
    private bool restoreDepthOfField;
    private ShadowCastingMode restoreShadows;
    private AnimatorCullingMode restoreAnimationCulling;
    private float restoreFieldOfView;
    private float restoreNearPlane;
    private Vector3 orbitPosition;
    private Quaternion orbitRotation;
    private Vector3 firstPersonPosition;
    private CursorLockMode restoreCursorLock;
    private bool restoreCursorVisibility;
    private float yaw;
    private float pitch;
    private bool showReticle;

    private Character walkingCharacter;
    private WorldCoordinate middleWalkTarget = WorldCoordinate.NONE;
    private float middleDoubleClickUntil;
    private Vector2Int movementAtInteractionClick;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        var host = new GameObject("First-Person Preview");

        PlayerRoamingState.FirstPersonRaycastFilter = FirstPersonRayOcclusion.Filter;
        DontDestroyOnLoad(host);
        host.AddComponent<FirstPersonPreview>();
    }

    private void Update()
    {
        bool toggle = Application.isFocused && Input.GetKeyDown(KeyCode.F6);

        if (!requested && !toggle) return;

        RunGameWorld game = RunGameWorld.instance;
        GameViewControls controls = game != null ? game.gameViewControls : null;
        var avatar = controls?.avatar as Character;

        Watch(avatar != null ? controls.world.settings : null);

        GameViewState state = game != null ? game.currentGameViewState : null;
        var roaming = state as PlayerRoamingState;
        bool available = CanUse(game, controls, avatar, state);

        if (toggle && state is not PlayerPauseMenu && (requested || available)) requested = !requested;

        if (!requested || !available)
        {
            RestoreView();
            return;
        }

        Camera camera = controls.camera.GetComponent<Camera>();
        CharacterShell shell = FindAvatarShell(controls, avatar);

        if (view != camera)
        {
            RestoreView();
            if (shell == null || roaming == null) return;

            BeginView(camera, controls.camera, controls.depthOfField, shell);
            BufferedGroundWalk.SetValue(roaming, WorldCoordinate.NONE);
        }
        else if (restoreOrbitEnabled && state is not (LookAtMapState or PlayerPauseMenu or FastForwardState) &&
            !Mathf.Approximately(Time.deltaTime, 0f))
        {
            // The native terminal waits on this same slider before accepting input.
            float deltaTime = terminal != null || state is ComputerInteractionState
                ? Time.deltaTime * orbit.changeStateTime / TerminalTransitionTime
                : Time.deltaTime;

            orbit.UpdateStates(deltaTime);
            orbitPosition = camera.transform.position;
            orbitRotation = camera.transform.rotation;
        }

        Ting mouseTarget = PlayerRoamingState.MouseWalkTarget;

        if (mouseTarget != null && (avatar.actionName is not ("" or "Walking") ||
            (avatar.finalTargetTing != mouseTarget && avatar.rememberToUseDoorAfterWaitingPolitely != mouseTarget)))
            PlayerRoamingState.MouseWalkTarget = null;

        if (middleWalkTarget != WorldCoordinate.NONE && (avatar.walkMode != Character.WalkMode.WALK_TO_POINT ||
            avatar.finalTargetPosition != middleWalkTarget || avatar.actionName is not ("" or "Walking")))
            middleWalkTarget = WorldCoordinate.NONE;

        bool pointerWasLocked = Cursor.lockState == CursorLockMode.Locked;
        bool pointerFree = FreePointerRequested || roaming == null || (terminal != null && orbit.slider > 0f);

        UpdatePointer(controls, shell, pointerFree);

        if (roaming != null && pointerFree)
        {
            float cooldown = (float)IgnoreMouseInputTimer.GetValue(roaming);

            // The HUD uses GUI events, while roaming checks the aim point in LateUpdate.
            IgnoreMouseInputTimer.SetValue(roaming, Mathf.Max(cooldown, 2f * Time.deltaTime));
        }

        // Ignore mouse motion from the frame in which the cursor was recaptured.
        bool canLook = showReticle && pointerWasLocked && Cursor.lockState == CursorLockMode.Locked;

        if (canLook)
        {
            yaw += Input.GetAxisRaw("Mouse X") * 2.5f;
            pitch = Mathf.Clamp(pitch - Input.GetAxisRaw("Mouse Y") * 2.5f, -80f, 80f);
        }

        bool canMove = canLook && !IsInDialogue;

        if (canMove)
        {
            bool runRequested = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool interactionPressed = Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1);
            var direction = new Vector2Int(Key(KeyCode.D, KeyCode.RightArrow) - Key(KeyCode.A, KeyCode.LeftArrow),
                Key(KeyCode.W, KeyCode.UpArrow) - Key(KeyCode.S, KeyCode.DownArrow));

            Move(avatar, shell, roaming, direction, runRequested, interactionPressed);
        }
        else
        {
            StopMoving();
            middleDoubleClickUntil = 0f;
        }

        ApplyView(avatar, shell, state);

        if (canMove && Input.GetMouseButtonDown(2)) WalkToGroundAtAim(avatar, shell, roaming);
    }

    private void LateUpdate()
    {
        if (ReferenceEquals(view, null)) return;

        RunGameWorld game = RunGameWorld.instance;
        GameViewControls controls = game != null ? game.gameViewControls : null;
        var avatar = controls?.avatar as Character;
        GameViewState state = game != null ? game.currentGameViewState : null;

        if (!CanUse(game, controls, avatar, state))
        {
            RestoreView();
            return;
        }

        CharacterShell shell = FindAvatarShell(controls, avatar);

        ApplyView(avatar, shell, state);
        UpdatePointer(controls, shell, FreePointerRequested || state is not PlayerRoamingState || terminal != null);
    }

    private bool CanUse(RunGameWorld game, GameViewControls controls, Character avatar, GameViewState state)
    {
        if (avatar == null || game.showCommandLineAndInfo || scriptedCamera ||
            (!IsInDialogue && !Mathf.Approximately(settings.cameraAutoRotateSpeed, 0f)))
            return false;

        bool terminalEditor = state is CodeEditorState &&
            terminal?.state is GameViewState.STATE.RUNNING or GameViewState.STATE.PAUSED;

        if (view != null && (state is LookAtMapState or ComputerInteractionState or PlayerPauseMenu or FastForwardState || terminalEditor))
            return true;

        return state is PlayerRoamingState && (terminal != null || controls.camera.slider < 0.001f);
    }

    private static bool FreePointerRequested => !Application.isFocused || Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
    private bool IsInDialogue => !string.IsNullOrEmpty(settings.focusedDialogue);

    private CharacterShell FindAvatarShell(GameViewControls controls, Character avatar)
    {
        string room = controls.roomChanger.currentRoom;

        if (avatar.room.name != room) return null;
        if (avatarShell != null && avatarShell.character == avatar && avatarShell.gameObject.scene.name == room)
            return avatarShell;

        return ShellManager.GetShellWithName(avatar.name) is CharacterShell shell &&
            shell.character == avatar && shell.gameObject.scene.name == room ? shell : null;
    }

    private void Watch(WorldSettings current)
    {
        if (settings == current) return;

        if (settings != null) settings.onCameraTarget -= CameraTargetChanged;
        if (current != null) current.onCameraTarget += CameraTargetChanged;

        settings = current;
        scriptedCamera = false;
    }

    private void CameraTargetChanged(string from, string to)
    {
        scriptedCamera = !string.IsNullOrEmpty(from) && !string.IsNullOrEmpty(to);

        if (scriptedCamera) RestoreView();
    }

    private void BeginView(Camera camera, GreatCamera gameCamera, DepthOfFieldScatter effect, CharacterShell shell)
    {
        view = camera;
        orbit = gameCamera;
        restoreOrbitEnabled = orbit.enabled;
        depthOfField = effect;
        restoreFieldOfView = camera.fieldOfView;
        restoreNearPlane = camera.nearClipPlane;
        restoreDepthOfField = effect.enabled;
        restoreCursorLock = Cursor.lockState;
        restoreCursorVisibility = Cursor.visible;
        yaw = shell.transform.eulerAngles.y;
        pitch = 0;
        orbitPosition = camera.transform.position;
        orbitRotation = camera.transform.rotation;

        PlayerRoamingState.FirstPersonInput = true;
        activePreview = this;

        // Advance the orbit ourselves so speech bubbles never read its temporary pose.
        orbit.enabled = false;
        camera.fieldOfView = EyeFieldOfView;
        camera.nearClipPlane = EyeNearPlane;
        effect.enabled = false;
        RefreshWallVisibility();
    }

    private static void RefreshWallVisibility()
    {
        foreach (HideGroup group in FindObjectsByType<HideGroup>(FindObjectsSortMode.None))
        {
            if (group.isActiveAndEnabled) group.RefreshVisibility();
        }
    }

    private void BindAvatarShell(CharacterShell shell)
    {
        if (body != null) body.shadowCastingMode = restoreShadows;
        if (avatarAnimator != null) avatarAnimator.cullingMode = restoreAnimationCulling;

        avatarShell = shell;
        avatarAgent = shell != null ? shell.GetComponentInChildren<NavMeshAgent>() : null;
        headCrowns.Clear();
        eyePoint = shell != null ? shell.transform.Find("CameraPoint") ?? shell.mouthPosition ?? shell.transform : null;
        body = shell != null ? shell.GetComponentInChildren<SkinnedMeshRenderer>() : null;
        avatarAnimator = shell != null ? shell.GetComponentInChildren<Animator>() : null;

        if (body != null)
        {
            restoreShadows = body.shadowCastingMode;
            body.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        }

        if (avatarAnimator != null)
        {
            restoreAnimationCulling = avatarAnimator.cullingMode;
            avatarAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }
    }

    private void ApplyView(Character avatar, CharacterShell shell, GameViewState state)
    {
        if (state is LookAtMapState)
        {
            ShowMapCamera();
            return;
        }

        HideMapCamera();

        if (state is PlayerPauseMenu)
        {
            StopMoving();
            return;
        }

        if (state is ComputerInteractionState computer) terminal = computer;
        if (state is PlayerRoamingState && orbit.slider <= 0f) terminal = null;

        if (shell != null)
        {
            if (avatarShell != shell) BindAvatarShell(shell);

            firstPersonPosition = FollowsAnimatedHead(avatar) && shell.mouthPosition != null
                ? shell.mouthPosition.position + Vector3.up * 0.126f
                : StandingEyePosition(shell);
        }

        float blend = terminal != null ? orbit.slider : 0f;
        Vector3 position = firstPersonPosition;
        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);

        if (blend > 0f)
        {
            Quaternion screenRotation = Quaternion.LookRotation(orbit.fix.lookTarget - orbit.fix.position);

            position = Vector3.Lerp(position, orbit.fix.position, blend);
            rotation = Quaternion.Slerp(rotation, screenRotation, blend);
        }

        view.transform.SetPositionAndRotation(position, rotation);
        view.fieldOfView = Mathf.Lerp(EyeFieldOfView, restoreFieldOfView, blend);
        view.nearClipPlane = Mathf.Lerp(EyeNearPlane, restoreNearPlane, blend);
    }

    private void ShowMapCamera()
    {
        if (mapCamera != null) return;

        Transform arm = view.transform.Find("MapScreenArm");
        int mapLayer = LayerMask.NameToLayer("IgnoreLevelFade");
        var overlay = new GameObject("First-Person Map Camera", typeof(Camera));

        overlay.transform.SetParent(view.transform, false);
        mapCamera = overlay.GetComponent<Camera>();
        mapCamera.CopyFrom(view);
        overlay.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        mapCamera.clearFlags = CameraClearFlags.Depth;
        mapCamera.cullingMask = 1 << mapLayer;
        mapCamera.depth = view.depth + 1f;
        mapCamera.fieldOfView = restoreFieldOfView;
        mapCamera.nearClipPlane = restoreNearPlane;

        // Render the existing map animation in front of nearby room geometry.
        restoreCullingMask = view.cullingMask;
        view.cullingMask &= ~mapCamera.cullingMask;

        foreach (Transform part in arm.GetComponentsInChildren<Transform>(true))
        {
            mapLayers.Add((part.gameObject, part.gameObject.layer));
            part.gameObject.layer = mapLayer;
        }
    }

    private void HideMapCamera()
    {
        if (mapCamera == null) return;

        mapCamera.enabled = false;
        Destroy(mapCamera.gameObject);
        mapCamera = null;

        foreach (var (part, layer) in mapLayers)
        {
            if (part != null) part.layer = layer;
        }

        mapLayers.Clear();
        if (view != null) view.cullingMask = restoreCullingMask;
    }

    private Vector3 StandingEyePosition(CharacterShell shell)
    {
        Vector3 root = shell.transform.position;
        Vector3 feet = avatarAgent != null && avatarAgent.isActiveAndEnabled && avatarAgent.isOnNavMesh
            ? avatarAgent.nextPosition : root;

        // The body can turn independently of the camera while strafing.
        return feet + Vector3.up * (eyePoint.position.y - root.y);
    }

    private static bool IsSeated(Character avatar) =>
        avatar.sitting || avatar.actionName is "GettingSeated" or "GettingUpFromSeat";

    private static bool FollowsAnimatedHead(Character avatar) =>
        IsSeated(avatar) || avatar.laying || avatar.actionName is "LayingDown" or "GettingUpFromBed" or
            "FallAsleepFromStanding" or "GettingTased" or "GettingTasedGently";

    internal static void PlaceSpeechBubble(Bubble bubble)
    {
        FirstPersonPreview preview = activePreview;

        if (preview == null || preview.view == null || bubble.bubbleType != BubbleType.TALK) return;

        var head = (Transform)BubbleSpeaker.GetValue(bubble);

        if (head == null || head.GetComponentInParent<CharacterShell>() is not CharacterShell speaker) return;

        RectTransform rect = bubble.rectTransform;
        var parent = (RectTransform)rect.parent;
        Rect canvas = parent.rect;
        Vector2 halfSize = Vector2.Scale(rect.rect.size * 0.5f, rect.localScale);
        const float padding = 16f;
        var point = new Vector2(canvas.center.x, canvas.yMin + padding);

        if (speaker != preview.avatarShell)
        {
            Transform crown = preview.FindHeadCrown(head, speaker);
            Vector3 aboveHead = crown != null ? crown.position + Vector3.up * 0.2f : head.position + Vector3.up * 0.6f;
            Vector3 pixel = preview.view.WorldToScreenPoint(aboveHead);

            if (pixel.z <= preview.view.nearClipPlane) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, pixel, null, out point)) return;
        }

        point.y += halfSize.y;

        Vector2 inset = Vector2.Min(halfSize + Vector2.one * padding, canvas.size * 0.5f);

        point.x = Mathf.Clamp(point.x, canvas.xMin + inset.x, canvas.xMax - inset.x);
        point.y = Mathf.Clamp(point.y, canvas.yMin + inset.y, canvas.yMax - inset.y);
        rect.anchoredPosition = point - canvas.center;
    }

    private Transform FindHeadCrown(Transform head, CharacterShell speaker)
    {
        if (headCrowns.TryGetValue(head, out Transform crown)) return crown;

        crown = head.Find("joint36") ?? head.Find("HeadTop");

        if (crown == null && head.name == "mouth_position")
        {
            foreach (Transform bone in speaker.GetComponentsInChildren<Transform>(true))
            {
                if (!bone.name.EndsWith(":joint36", StringComparison.Ordinal)) continue;

                crown = bone;
                break;
            }
        }

        headCrowns.Add(head, crown);

        return crown;
    }

    private void UpdatePointer(GameViewControls controls, CharacterShell shell, bool pointerFree)
    {
        CursorLockMode mode = pointerFree ? CursorLockMode.None : CursorLockMode.Locked;

        if (Cursor.lockState != mode) Cursor.lockState = mode;
        if (Cursor.visible != pointerFree) Cursor.visible = pointerFree;

        showReticle = !pointerFree && shell != null && !controls.roomChanger.busy && !controls.fade.isFading;
    }

    private void RestoreView()
    {
        StopMoving();
        HideMapCamera();

        if (ReferenceEquals(view, null)) return;

        PlayerRoamingState.FirstPersonInput = false;
        PlayerRoamingState.MouseWalkTarget = null;
        middleWalkTarget = WorldCoordinate.NONE;
        middleDoubleClickUntil = 0f;
        movementAtInteractionClick = Vector2Int.zero;
        activePreview = null;
        terminal = null;

        if (view != null)
        {
            view.transform.SetPositionAndRotation(orbitPosition, orbitRotation);
            view.fieldOfView = restoreFieldOfView;
            view.nearClipPlane = restoreNearPlane;
            RefreshWallVisibility();
        }

        if (orbit != null) orbit.enabled = restoreOrbitEnabled;
        if (depthOfField != null) depthOfField.enabled = restoreDepthOfField;
        BindAvatarShell(null);
        Cursor.lockState = restoreCursorLock;
        Cursor.visible = restoreCursorVisibility;
        showReticle = false;
        view = null;
    }

    private void WalkToGroundAtAim(Character avatar, CharacterShell shell, PlayerRoamingState roaming)
    {
        if (avatar.busy || avatar.actionName == "Sleeping" || !roaming.GetWorldTilePoint(out WorldCoordinate target))
        {
            middleDoubleClickUntil = 0f;
            return;
        }

        bool sameDestination = avatar.walkMode == Character.WalkMode.WALK_TO_POINT && avatar.finalTargetPosition == target;

        if (sameDestination && middleWalkTarget != target) return;

        if (!sameDestination)
        {
            StopMoving();
            BufferedGroundWalk.SetValue(roaming, WorldCoordinate.NONE);
            BufferedInteraction.SetValue(roaming, null);
            PlayerRoamingState.MouseWalkTarget = null;
            avatar.rememberToUseDoorAfterWaitingPolitely = null;
            avatar.WalkTo(target);

            if (avatar.walkMode != Character.WalkMode.WALK_TO_POINT || avatar.finalTargetPosition != target) return;
        }

        float now = Time.time;
        bool runRequested = now < middleDoubleClickUntil;

        middleWalkTarget = target;
        middleDoubleClickUntil = now + MiddleDoubleClickWindow;
        shell.running = runRequested && avatar.sleepinessState == Character.SleepinessState.FRESH;
        if (runRequested && !shell.running) settings.Notify(avatar.name, "Too tired to run");
    }

    private void Move(Character avatar, CharacterShell shell, PlayerRoamingState roaming, Vector2Int direction, bool runRequested,
        bool interactionPressed)
    {
        if (interactionPressed || direction == Vector2Int.zero)
        {
            movementAtInteractionClick = direction;
            StopMoving();
            return;
        }

        Ting mouseTarget = PlayerRoamingState.MouseWalkTarget;
        object bufferedInteraction = BufferedInteraction.GetValue(roaming);

        // The native mouse handler starts or buffers the interaction after this Update.
        if (movementAtInteractionClick == direction && (mouseTarget != null || bufferedInteraction != null)) return;

        movementAtInteractionClick = Vector2Int.zero;
        if (bufferedInteraction != null) BufferedInteraction.SetValue(roaming, null);

        if (avatar.laying)
        {
            if (avatar.actionName != "") return;
            if (avatar.bed != null)
            {
                avatar.GetUpFromBed();
                return;
            }

            avatar.laying = false;
            shell.SetEnableOnNavmeshAgent();

            return;
        }

        if (IsSeated(avatar))
        {
            if (avatar.sitting && avatar.actionName == "") avatar.GetUpFromSeat();
            return;
        }

        var agent = shell.GetComponentInChildren<NavMeshAgent>();

        if (agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh || agent.isOnOffMeshLink)
        {
            StopMoving();
            return;
        }

        if (mouseTarget != null || middleWalkTarget != WorldCoordinate.NONE)
        {
            PlayerRoamingState.MouseWalkTarget = null;
            middleWalkTarget = WorldCoordinate.NONE;
            middleDoubleClickUntil = 0f;

            if (mouseTarget != null && avatar.rememberToUseDoorAfterWaitingPolitely == mouseTarget)
                avatar.rememberToUseDoorAfterWaitingPolitely = null;
            if (avatar.actionName == "Walking" || avatar.walkMode != Character.WalkMode.NO_TARGET)
                avatar.CancelWalking();
        }

        // The original Inspect action persists after its result is displayed.
        if (avatar.actionName == "Inspect" && avatar.actionHasFired) avatar.StopAction();

        bool directWalking = walkingCharacter == avatar && IsDirectWalking(avatar);

        if (!directWalking && (avatar.actionName != "" || avatar.walkMode != Character.WalkMode.NO_TARGET))
        {
            walkingCharacter = null;
            return;
        }

        if (walkingCharacter == avatar && agent.isStopped)
        {
            shell.running = false;
            return;
        }

        bool running = runRequested && avatar.sleepinessState == Character.SleepinessState.FRESH;
        Vector3 heading = Quaternion.Euler(0f, yaw, 0f) * new Vector3(direction.x, 0f, direction.y).normalized;
        Vector3 start = agent.nextPosition;
        float speed = avatar.calculateFinalWalkSpeed() * (running ? 2f : 1f);
        Vector3 movement = LimitToNavMesh(agent, start, heading, speed * Time.deltaTime);

        if (movement.sqrMagnitude < MinimumMovementSquared)
        {
            StopMoving();
            return;
        }

        if (!directWalking)
        {
            if (agent.hasPath || agent.pathPending) agent.ResetPath();
            if (agent.isStopped) agent.isStopped = false;
        }

        agent.Move(movement);

        Vector3 moved = agent.nextPosition - start;

        moved.y = 0f;

        if (moved.sqrMagnitude < MinimumMovementSquared)
        {
            StopMoving();
            return;
        }

        if (!directWalking)
        {
            // Walking keeps the original animation and suppresses the shell's tile-center snap.
            avatar.StartAction("Walking", null, 99999f, 99999f);
            walkingCharacter = avatar;
        }

        shell.running = running;

        if (avatar.localPoint != MimanHelper.Vector3ToTilePoint(shell.transform.position))
            shell.ApplyTransformPositionToTing();

        shell.transform.rotation = Quaternion.LookRotation(moved);
        shell.ApplyTransformRotationToTing();
    }

    private static Vector3 LimitToNavMesh(NavMeshAgent agent, Vector3 start, Vector3 heading, float distance)
    {
        Vector3 movement = heading * distance;

        if (!agent.Raycast(start + movement, out NavMeshHit wall)) return movement;

        float clearDistance = Mathf.Clamp(Vector3.Dot(wall.position - start, heading) - 0.01f, 0f, distance);
        Vector3 approach = heading * clearDistance;
        var normal = new Vector3(wall.normal.x, 0f, wall.normal.z);
        Vector3 alongWall = approach + Vector3.ProjectOnPlane(movement - approach, normal);

        return agent.Raycast(start + alongWall, out _) ? approach : alongWall;
    }

    private static int Key(KeyCode letter, KeyCode arrow) => Input.GetKey(letter) || Input.GetKey(arrow) ? 1 : 0;

    private static bool IsDirectWalking(Character avatar) =>
        avatar.walkMode == Character.WalkMode.NO_TARGET && avatar.actionName == "Walking";

    private void StopMoving()
    {
        if (walkingCharacter != null && IsDirectWalking(walkingCharacter))
            walkingCharacter.StopAction();

        walkingCharacter = null;
    }

    private void OnGUI()
    {
        if (!showReticle || Event.current.type != EventType.Repaint) return;

        Vector2 center = view.pixelRect.center;

        GUI.DrawTexture(new Rect(center.x - 2f, Screen.height - center.y - 2f, 4f, 4f), Texture2D.whiteTexture);
    }

    private void OnDisable()
    {
        RestoreView();
        Watch(null);
    }
}
