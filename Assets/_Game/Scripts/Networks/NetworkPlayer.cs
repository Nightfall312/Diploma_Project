using Fusion;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(NetworkRigidbody3D))]
[RequireComponent(typeof(NetworkGrabSync))]
public class NetworkPlayer : NetworkBehaviour, IPlayerLeft
{
    public static NetworkPlayer Local { get; private set; }
    public static readonly List<NetworkPlayer> AllPlayers = new List<NetworkPlayer>();

    public Rigidbody    RootRigidbody   => rigidbody3D;
    public HandGrabber  LeftHandGrabber  => leftHandGrabber;
    public HandGrabber  RightHandGrabber => rightHandGrabber;

    [SerializeField] protected Rigidbody         rigidbody3D;
    [SerializeField] protected NetworkRigidbody3D networkRigidbody3D;
    [SerializeField] protected ConfigurableJoint  mainJoint;

    [SerializeField] ThirdPersonCamera thirdPersonCamera;
    [SerializeField] protected SphereCollider bodyCollider;
    [SerializeField] Animator animator;

    [Header("Grab")]
    [SerializeField] protected HandGrabber leftHandGrabber;
    [SerializeField] protected HandGrabber rightHandGrabber;
    [SerializeField] GrabIK grabIK;

    [Header("Arm controllers")]
    [SerializeField] protected ArmController leftArmController;
    [SerializeField] protected ArmController rightArmController;

    [Header("Bend")]
    [SerializeField] PlayerBend playerBend;

    [Header("Ragdoll")]
    [SerializeField] RagdollController ragdollController;

    [Header("Proxy Bone Sync")]
    [Tooltip("Root of the animation-driven skeleton (kid animated). Used to copy poses to the physics skeleton on proxy clients.")]
    [SerializeField] Transform animatedSkeletonRoot;
    [Tooltip("Root of the physics-driven skeleton (kid). Its bones are overridden by the animated skeleton on proxy clients.")]
    [SerializeField] Transform physicsSkeletonRoot;

    // parallel bone arrays built at spawn time for the animation-copy pass on proxies
    Transform[] _animBones;
    Transform[] _physicsBones;

    Vector2 moveInputVector      = Vector2.zero;
    bool    isJumpButtonPressed  = false;
    bool    isBendPressed        = false;

    Vector2          _accumulatedMouseDelta = Vector2.zero;
    NetworkInputData _lastInput;

    [Networked] float       NetMovementSpeed    { get; set; }
    [Networked] NetworkBool NetIsMovingBackward { get; set; }

    bool _isGameplayActive;
    PlayerReviveController _reviveController;

    [Header("Slope Sliding")]
    [SerializeField] float slopeSlideAngleThreshold = 20f;
    [SerializeField] float slidingLinearDamping      = 0.2f;
    [SerializeField] float slideControlMultiplier    = 0.05f;

    const float defaultMaxSpeed         = 3f;
    const float backwardInputThreshold  = 0.1f;

    protected bool isGrounded = false;
    Vector3      _groundNormal  = Vector3.up;
    RaycastHit[] raycastHits    = new RaycastHit[10];

    InputSystem_Actions inputActions;
    SyncPhysicsObject[] syncPhysicsObjects;
    NetworkGrabSync     grabSync;

    protected Quaternion _jointStartRotation;
    protected Vector3    _lastPosition;
    protected float      _lastCameraYaw;
    float _lastCameraPitch;
    float _facingYaw;

    protected virtual float MaxMoveSpeed      => defaultMaxSpeed;
    protected virtual float MoveForceMagnitude => 30f;

    void Awake()
    {
        syncPhysicsObjects = GetComponentsInChildren<SyncPhysicsObject>();
        grabSync           = GetComponent<NetworkGrabSync>();
        _reviveController  = GetComponent<PlayerReviveController>();

        if (networkRigidbody3D == null)
            networkRigidbody3D = GetComponent<NetworkRigidbody3D>();

        if (rigidbody3D == null && networkRigidbody3D != null)
            rigidbody3D = networkRigidbody3D.Rigidbody;

        if (mainJoint == null)
            mainJoint = GetComponent<ConfigurableJoint>();

        if (mainJoint != null)
            _jointStartRotation = mainJoint.transform.localRotation;

        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        if (animator != null)
            animator.applyRootMotion = false;

        if (ragdollController == null)
            ragdollController = GetComponentInChildren<RagdollController>();

        if (grabIK == null)
            grabIK = GetComponentInChildren<GrabIK>();
    }

    void OnEnable()
    {
        if (inputActions == null) return;
        inputActions.Player.Enable();
        inputActions.Player.Jump.performed += OnJump;
    }

    void OnDisable()
    {
        if (inputActions == null) return;
        inputActions.Player.Jump.performed -= OnJump;
        inputActions.Player.Disable();
    }

    void OnJump(InputAction.CallbackContext context)
    {
        isJumpButtonPressed = true;
    }

    void Update()
    {
        if (Object == null || !Object.HasInputAuthority || inputActions == null)
            return;

        if (_isGameplayActive && !PauseMenuManager.IsPaused)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible   = false;
        }

        moveInputVector = inputActions.Player.Move.ReadValue<Vector2>();
        isBendPressed   = Keyboard.current != null && Keyboard.current.leftCtrlKey.isPressed;

        if (_isGameplayActive && !PauseMenuManager.IsPaused && Mouse.current != null)
        {
            Vector2 delta = Mouse.current.delta.ReadValue();
            _accumulatedMouseDelta += delta;
            thirdPersonCamera?.FeedMouseDelta(delta);
        }
    }

    public override void Spawned()
    {
        if (!AllPlayers.Contains(this))
            AllPlayers.Add(this);

        ApplyBasePhysicsSettings();

        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        if (animator != null)
            animator.applyRootMotion = false;

        if (!Object.HasInputAuthority)
        {
            InitializeGrabbers();

            if (grabIK != null)
                grabIK.EnableIK = false;
        }

        // non-state-authority: make child Rigidbodies kinematic and zero the main drive so local physics doesn't fight the animation-copy pass or stale joint targets
        if (!Object.HasStateAuthority)
        {
            ragdollController?.SetChildrenKinematic(true);

            if (mainJoint != null)
                mainJoint.slerpDrive = new JointDrive
                {
                    positionSpring = 0f,
                    positionDamper = 0f,
                    maximumForce   = float.MaxValue
                };

            BuildProxyBoneArrays();
        }

        if (!Object.HasInputAuthority)
            return;

        if (grabIK != null)
            grabIK.EnableIK = true;

        Application.focusChanged += OnApplicationFocusChanged;
        Local = this;

        GetComponent<PlayerInteraction>()?.RegisterAsLocal();

        if (thirdPersonCamera == null)
            thirdPersonCamera = FindFirstObjectByType<ThirdPersonCamera>();

        inputActions = new InputSystem_Actions();

        if (thirdPersonCamera != null)
        {
            thirdPersonCamera.SetTarget(transform);
            thirdPersonCamera.Initialize(inputActions);
        }

        inputActions.Player.Enable();
        inputActions.Player.Jump.performed += OnJump;

        Cursor.lockState  = CursorLockMode.Locked;
        Cursor.visible    = false;
        _isGameplayActive = true;

        InitializeGrabbers();
    }

    protected virtual void ApplyBasePhysicsSettings()
    {
        if (rigidbody3D != null)
        {
            rigidbody3D.linearDamping  = 2f;
            rigidbody3D.angularDamping = 12f;
        }
    }

    void InitializeGrabbers()
    {
        leftArmController?.Initialize(-20f, 0f);
        rightArmController?.Initialize(20f, 0f);

        leftHandGrabber?.Initialize(rigidbody3D);
        rightHandGrabber?.Initialize(rigidbody3D);

        grabSync?.Initialize(leftHandGrabber, rightHandGrabber);

        Transform leftHandTransform  = leftHandGrabber  != null ? leftHandGrabber.transform  : null;
        Transform rightHandTransform = rightHandGrabber != null ? rightHandGrabber.transform : null;

        Transform leftForearmTransform =
            leftArmController?.ForearmTransform ??
            (leftHandTransform != null ? leftHandTransform.parent : null);

        Transform rightForearmTransform =
            rightArmController?.ForearmTransform ??
            (rightHandTransform != null ? rightHandTransform.parent : null);

        Transform animLeftUpper  = FindBoneByName("LeftArm",      "kid animated");
        Transform animLeftFore   = FindBoneByName("LeftForeArm",  "kid animated");
        Transform animLeftHand   = FindBoneByName("LeftHand",     "kid animated");
        Transform animRightUpper = FindBoneByName("RightArm",     "kid animated");
        Transform animRightFore  = FindBoneByName("RightForeArm", "kid animated");
        Transform animRightHand  = FindBoneByName("RightHand",    "kid animated");

        grabSync?.RegisterArmBones(
            leftArmController?.UpperArmTransform,
            leftForearmTransform,
            leftHandTransform,
            rightArmController?.UpperArmTransform,
            rightForearmTransform,
            rightHandTransform,
            animLeftUpper,
            animLeftFore,
            animLeftHand,
            animRightUpper,
            animRightFore,
            animRightHand
        );

        RegisterBodyBones();
    }

    Transform FindBoneByName(string boneName, string subtreeHint = null)
    {
        Transform root = subtreeHint != null ? FindChildContaining(transform, subtreeHint) : transform;
        if (root == null) root = transform;
        return FindChildExact(root, boneName);
    }

    static Transform FindChildContaining(Transform parent, string nameFragment)
    {
        foreach (Transform child in parent)
        {
            if (child.name.Contains(nameFragment))
                return child;

            Transform found = FindChildContaining(child, nameFragment);
            if (found != null)
                return found;
        }

        return null;
    }

    static Transform FindChildExact(Transform parent, string name)
    {
        foreach (Transform child in parent)
        {
            if (child.name == name)
                return child;

            Transform found = FindChildExact(child, name);
            if (found != null)
                return found;
        }

        return null;
    }

    void RegisterBodyBones()
    {
        if (grabSync == null) return;

        Transform phyHips   = FindBoneByName("Hips",   "kid");
        Transform phySpine  = FindBoneByName("Spine",  "kid");
        Transform phySpine1 = FindBoneByName("Spine1", "kid");
        Transform phySpine2 = FindBoneByName("Spine2", "kid");
        Transform phyNeck   = FindBoneByName("Neck",   "kid");
        Transform phyHead   = FindBoneByName("Head",   "kid");

        Transform animHips   = FindBoneByName("Hips",   "kid animated");
        Transform animSpine  = FindBoneByName("Spine",  "kid animated");
        Transform animSpine1 = FindBoneByName("Spine1", "kid animated");
        Transform animSpine2 = FindBoneByName("Spine2", "kid animated");
        Transform animNeck   = FindBoneByName("Neck",   "kid animated");
        Transform animHead   = FindBoneByName("Head",   "kid animated");

        grabSync.RegisterBodyBones(
            phyHips,  phySpine,  phySpine1,  phySpine2,  phyNeck,  phyHead,
            animHips, animSpine, animSpine1, animSpine2, animNeck, animHead);
    }

    // builds parallel bone arrays for the proxy animation-copy pass, arm and Hips bones are excluded — they're owned by NetworkGrabSync
    void BuildProxyBoneArrays()
    {
        if (animatedSkeletonRoot == null || physicsSkeletonRoot == null)
            return;

        Transform[] animAll = animatedSkeletonRoot.GetComponentsInChildren<Transform>();
        Transform[] physAll = physicsSkeletonRoot.GetComponentsInChildren<Transform>();

        var animMap = new Dictionary<string, Transform>(animAll.Length);
        foreach (Transform t in animAll)
            animMap[t.name] = t;

        var animList = new List<Transform>(physAll.Length);
        var physList = new List<Transform>(physAll.Length);

        foreach (Transform physBone in physAll)
        {
            if (s_excludedBoneNames.Contains(physBone.name))
                continue;

            if (animMap.TryGetValue(physBone.name, out Transform animBone))
            {
                physList.Add(physBone);
                animList.Add(animBone);
            }
        }

        _animBones    = animList.ToArray();
        _physicsBones = physList.ToArray();
    }

    // bones excluded from the animation-copy pass — each has a dedicated owner
    static readonly System.Collections.Generic.HashSet<string> s_excludedBoneNames =
        new System.Collections.Generic.HashSet<string>
        {
            // driven by NetworkRigidbody3D
            "Hips",
            // shoulders — no joint drive, copying animation pushes blades outward
            "LeftShoulder",  "RightShoulder",
            // arms — owned by NetworkGrabSync
            "LeftArm",       "LeftForeArm",  "LeftHand",
            "RightArm",      "RightForeArm", "RightHand",
            // body chain — owned by NetworkGrabSync body bone sync
            "Spine", "Spine1", "Spine2", "Neck", "Head", "HeadTop_End",
            // mesh-holder containers (inactive on animated skeleton, stale transforms)
            "head", "eyes", "body"
        };

    void ApplyAnimationToPhysicsBones()
    {
        if (_animBones == null || _physicsBones == null)
            return;

        for (int i = 0; i < _animBones.Length; i++)
            _physicsBones[i].SetPositionAndRotation(_animBones[i].position, _animBones[i].rotation);
    }

    public override void FixedUpdateNetwork()
    {
        if (rigidbody3D == null || bodyCollider == null)
            return;

        bool hasStateAuth = Object.HasStateAuthority;
        bool hasInputAuth = Object.HasInputAuthority;

        // proxy: only run bend
        if (!hasStateAuth && !hasInputAuth)
        {
            playerBend?.UpdateBend(false);
            return;
        }

        // local client (non-host): predict animator locally so animations play without round-trip delay
        if (!hasStateAuth && hasInputAuth)
        {
            if (animator != null)
            {
                animator.SetFloat("movementSpeed", moveInputVector.magnitude);
                animator.SetBool("isMovingBackward", moveInputVector.y < -backwardInputThreshold);
            }

            playerBend?.UpdateBend(false);
            return;
        }

        // only the host moves physics
        UpdateGrounding();

        if (GetInput(out NetworkInputData networkInputData))
        {
            _lastInput = networkInputData;
        }
        else
        {
            networkInputData = _lastInput;
            networkInputData.isJumpPressed = false;
        }

        if (_reviveController != null && !_reviveController.IsInputEnabled)
        {
            leftHandGrabber?.Release();
            rightHandGrabber?.Release();
            UpdateSyncPhysicsObjects();
            if (Runner.IsForward)
                UpdateAnimator(Vector2.zero);
            return;
        }

        _lastCameraYaw   = networkInputData.cameraYaw;
        _lastCameraPitch = networkInputData.cameraPitch;

        int activeHandCount =
            (networkInputData.isLeftGrabHeld  ? 1 : 0) +
            (networkInputData.isRightGrabHeld ? 1 : 0);

        leftHandGrabber?.SetFrameContext(activeHandCount, isGrounded);
        rightHandGrabber?.SetFrameContext(activeHandCount, isGrounded);

        if (networkInputData.isLeftGrabHeld)
        {
            if (networkInputData.leftTargetValid)
                leftArmController?.SetHandTarget(networkInputData.leftHandTarget);

            if (networkInputData.leftTargetValid || (leftHandGrabber != null && leftHandGrabber.IsGrabbing))
            {
                leftArmController?.SetGrabMode(leftHandGrabber != null && leftHandGrabber.IsGrabbing);
                leftArmController?.UpdateArm();
                leftHandGrabber?.TryGrabOrHold();
            }
        }
        else
        {
            leftHandGrabber?.Release();
            leftArmController?.SetGrabMode(false);
            leftArmController?.DriveToRest();
        }

        if (networkInputData.isRightGrabHeld)
        {
            if (networkInputData.rightTargetValid)
                rightArmController?.SetHandTarget(networkInputData.rightHandTarget);

            if (networkInputData.rightTargetValid || (rightHandGrabber != null && rightHandGrabber.IsGrabbing))
            {
                rightArmController?.SetGrabMode(rightHandGrabber != null && rightHandGrabber.IsGrabbing);
                rightArmController?.UpdateArm();
                rightHandGrabber?.TryGrabOrHold();
            }
        }
        else
        {
            rightHandGrabber?.Release();
            rightArmController?.SetGrabMode(false);
            rightArmController?.DriveToRest();
        }

        bool anyGrabbing =
            (leftHandGrabber  != null && leftHandGrabber.IsGrabbing) ||
            (rightHandGrabber != null && rightHandGrabber.IsGrabbing);

        if (anyGrabbing && rigidbody3D != null)
        {
            Vector3 av = rigidbody3D.angularVelocity;
            rigidbody3D.angularVelocity = new Vector3(av.x * 0.4f, av.y * 0.85f, av.z * 0.4f);
        }
        else if (!anyGrabbing && rigidbody3D != null)
        {
            rigidbody3D.constraints = RigidbodyConstraints.None;
        }

        _facingYaw = _lastCameraYaw;

        float forwardLean = -networkInputData.movementInput.y * 12f;
        float sideLean    = -networkInputData.movementInput.x * 5f;
        Quaternion bodyRot = Quaternion.Euler(forwardLean, _facingYaw, sideLean);

        Quaternion camYawRot = Quaternion.Euler(0f, _lastCameraYaw, 0f);
        Vector3 flatForward  = camYawRot * Vector3.forward;
        Vector3 flatRight    = camYawRot * Vector3.right;

        if (mainJoint != null)
        {
            float muscleStrength = ragdollController != null ? ragdollController.MuscleStrength : 1f;

            mainJoint.slerpDrive = ragdollController != null
                ? ragdollController.GetScaledMainDrive(muscleStrength)
                : mainJoint.slerpDrive;

            ConfigurableJointExtensions.SetTargetRotationLocal(
                mainJoint, bodyRot, _jointStartRotation);
        }

        Vector3 moveDir =
            (flatForward * networkInputData.movementInput.y +
             flatRight   * networkInputData.movementInput.x).normalized;

        Vector3 flatVelocity =
            new Vector3(rigidbody3D.linearVelocity.x, 0f, rigidbody3D.linearVelocity.z);

        float moveDirectionSpeed = moveDir.sqrMagnitude > 0f
            ? Vector3.Dot(flatVelocity, moveDir)
            : 0f;

        float inputMagnitude = networkInputData.movementInput.magnitude;

        float slopeAngle  = Vector3.Angle(Vector3.up, _groundNormal);
        bool  onSteepSlope = slopeAngle > slopeSlideAngleThreshold;

        float controlScale = (isGrounded && onSteepSlope) ? slideControlMultiplier : 1f;

        if (inputMagnitude > 0f && moveDirectionSpeed < MaxMoveSpeed)
            rigidbody3D.AddForce(moveDir * inputMagnitude * MoveForceMagnitude * controlScale);

        if (inputMagnitude < 0.1f && isGrounded && !onSteepSlope)
        {
            Vector3 flatVel = new Vector3(rigidbody3D.linearVelocity.x, 0f, rigidbody3D.linearVelocity.z);
            rigidbody3D.AddForce(-flatVel * 10f, ForceMode.Acceleration);
        }

        rigidbody3D.linearDamping = (isGrounded && onSteepSlope) ? slidingLinearDamping : 2f;

        if (isGrounded && networkInputData.isJumpPressed)
            rigidbody3D.AddForce(Vector3.up * 15f, ForceMode.Impulse);

        // only set animator params on forward ticks to avoid corruption during resimulation
        if (Runner.IsForward)
            UpdateAnimator(networkInputData.movementInput);

        grabSync?.SyncArmState(networkInputData);
        UpdateSyncPhysicsObjects();
        playerBend?.UpdateBend(networkInputData.isBendPressed);
    }

    public override void Render()
    {
        if (animator == null) return;

        // local player uses direct input for animation
        if (Object.HasInputAuthority)
        {
            animator.SetFloat("movementSpeed", moveInputVector.magnitude);
            animator.SetBool("isMovingBackward", moveInputVector.y < -backwardInputThreshold);
            return;
        }

        // remote players: drive from networked speed values, then copy pose to physics bones
        animator.SetFloat("movementSpeed", NetMovementSpeed);
        animator.SetBool("isMovingBackward", NetIsMovingBackward);

        ApplyAnimationToPhysicsBones();
    }

    void LateUpdate()
    {
        if (Object == null || Object.HasStateAuthority) return;
        ApplyAnimationToPhysicsBones();
    }

    // sends input to Fusion
    public NetworkInputData GetNetworkInput()
    {
        float yaw   = thirdPersonCamera != null ? thirdPersonCamera.CameraYaw   : 0f;
        float pitch = thirdPersonCamera != null ? thirdPersonCamera.CameraPitch : 0f;

        Quaternion camRot = Quaternion.Euler(pitch, yaw, 0f);

        bool leftHeld  = Mouse.current != null && Mouse.current.leftButton.isPressed;
        bool rightHeld = Mouse.current != null && Mouse.current.rightButton.isPressed;

        if (leftArmController != null)
        {
            if (leftHeld)
                leftArmController.AddMouseDelta(_accumulatedMouseDelta);
            leftArmController.ComputeHandTarget(camRot);
        }

        if (rightArmController != null)
        {
            if (rightHeld)
                rightArmController.AddMouseDelta(_accumulatedMouseDelta);
            rightArmController.ComputeHandTarget(camRot);
        }

        _accumulatedMouseDelta = Vector2.zero;

        NetworkInputData data = new NetworkInputData
        {
            movementInput   = moveInputVector,
            isJumpPressed   = isJumpButtonPressed,
            isBendPressed   = isBendPressed,
            isLeftGrabHeld  = leftHeld,
            isRightGrabHeld = rightHeld,
            cameraYaw       = yaw,
            cameraPitch     = pitch,
            leftHandTarget  = leftArmController  != null ? leftArmController.HandTarget  : Vector3.zero,
            rightHandTarget = rightArmController != null ? rightArmController.HandTarget : Vector3.zero,
            leftTargetValid  = leftArmController  != null && leftArmController.HasValidTarget,
            rightTargetValid = rightArmController != null && rightArmController.HasValidTarget,
        };

        isJumpButtonPressed = false;
        return data;
    }

    protected void UpdateGrounding()
    {
        isGrounded = false;

        Vector3 castOrigin = rigidbody3D.position + bodyCollider.center;
        float   radius     = bodyCollider.radius;

        int hitCount = Physics.SphereCastNonAlloc(
            castOrigin, radius, Vector3.down, raycastHits,
            radius + 0.06f, Physics.AllLayers, QueryTriggerInteraction.Ignore);

        Transform leftGrabbedRoot =
            leftHandGrabber != null && leftHandGrabber.IsGrabbing
                ? leftHandGrabber.GrabbedRoot
                : null;

        Transform rightGrabbedRoot =
            rightHandGrabber != null && rightHandGrabber.IsGrabbing
                ? rightHandGrabber.GrabbedRoot
                : null;

        for (int i = 0; i < hitCount; i++)
        {
            if (raycastHits[i].transform == null) continue;

            Transform hitRoot = raycastHits[i].transform.root;

            if (hitRoot == transform)                              continue;
            if (leftGrabbedRoot  != null && hitRoot == leftGrabbedRoot)  continue;
            if (rightGrabbedRoot != null && hitRoot == rightGrabbedRoot) continue;

            isGrounded    = true;
            _groundNormal = raycastHits[i].normal;
            break;
        }

        bool anyGrabbing =
            (leftHandGrabber  != null && leftHandGrabber.IsGrabbing) ||
            (rightHandGrabber != null && rightHandGrabber.IsGrabbing);

        if (!isGrounded)
        {
            _groundNormal = Vector3.up;
            if (!anyGrabbing)
                rigidbody3D.AddForce(Vector3.down * 35f);
        }
        else
        {
            rigidbody3D.AddForce(-_groundNormal * 18f);
        }
    }

    // only the host writes networked animator values
    protected void UpdateAnimator(Vector2 movementInput)
    {
        float speed       = movementInput.magnitude;
        bool  movingBack  = movementInput.y < -backwardInputThreshold;

        if (Object.HasStateAuthority)
        {
            NetMovementSpeed    = speed;
            NetIsMovingBackward = movingBack;
        }

        if (animator != null)
        {
            animator.SetFloat("movementSpeed",   speed);
            animator.SetBool ("isMovingBackward", movingBack);
        }
    }

    protected void UpdateSyncPhysicsObjects()
    {
        if (syncPhysicsObjects == null) return;

        for (int i = 0; i < syncPhysicsObjects.Length; i++)
        {
            if (syncPhysicsObjects[i] != null)
                syncPhysicsObjects[i].UpdateJointFromAnimation();
        }
    }

    void OnCollisionEnter(Collision collision) { }

    public void TriggerRagdollFromHit() { }

    public void PlayerLeft(PlayerRef player)
    {
        if (Object == null) return;

        if (Object.InputAuthority == player)
        {
            if (inputActions != null)
            {
                inputActions.Player.Jump.performed -= OnJump;
                inputActions.Player.Disable();
                inputActions = null;
            }

            if (Local == this)
                Local = null;
        }
    }

    void OnApplicationFocusChanged(bool hasFocus)
    {
        if (!hasFocus || !_isGameplayActive || PauseMenuManager.IsPaused) return;

        if (inputActions != null)
            inputActions.Player.Enable();

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible   = false;
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        AllPlayers.Remove(this);
        _isGameplayActive = false;
        Application.focusChanged -= OnApplicationFocusChanged;
    }

    public static void ClearLocal()
    {
        Local = null;
    }
}
