# Physics-Based Cooperative Multiplayer Game — Unity Diploma Thesis

> **Stack:** Unity 6000.3 · Universal Render Pipeline · Photon Fusion 2 · Host Mode
> **Purpose:** Complete system-by-system technical analysis with code listings, equations, diagram guidance, and screenshot recommendations.

---

## Table of Contents

1. Project Overview & Architecture
2. Active Ragdoll & Movement System
3. Grabbing & Interaction System
4. Multiplayer Networking System
5. Player Input System
6. Camera System
7. Checkpoint & Save System
8. Player Health, Death & Revival System
9. Statue Object System
10. Environment & Hazard Systems
11. UI Systems
12. Utility & Support Systems
13. Thesis Recommendations

---

## 1. Project Overview & Architecture

### What the Project Is

A cooperative physics-based multiplayer game in the style of *Human Fall Flat* and *Gang Beasts*. Two or more players control active-ragdoll characters and must physically push, drag, and carry a heavy statue object through obstacle-laden levels while avoiding lava zones, cannon projectiles, and environmental traps. All character movement is driven by physics joint forces rather than conventional animation, creating emergent, unpredictable behaviour rooted in Newtonian mechanics.

### Top-Level Architecture

```
MainMenuUIManager           — session creation, save slot selection
      │
      └──► NetworkRunnerHandler ──► Photon Fusion NetworkRunner
                                           │
                              INetworkRunnerCallbacks (Spawner)
                                           │
                                ┌──────────┴────────────┐
                           NetworkPlayer           NetworkPlayer
                          (Host/Authority)         (Client/Proxy)
                                │
                 ┌──────────────┼──────────────┐
           RagdollController  HandGrabber   PlayerHealth
           ArmController      GrabIK        PlayerReviveController
           PlayerBend         NetworkGrabSync
           SyncPhysicsObject  ThirdPersonCamera
```

### Script Inventory

| Category | Scripts |
|---|---|
| Player core | `NetworkPlayer`, `DrunkNetworkPlayer`, `NetworkInputData` |
| Active ragdoll | `RagdollController`, `ArmController`, `PlayerBend`, `SyncPhysicsObject` |
| Grab system | `HandGrabber`, `GrabbableObject`, `GrabIK`, `KinematicObstacle` |
| Networking | `NetworkRunnerHandler`, `Spawner`, `NetworkRigidbody3D`, `NetworkGrabSync` |
| Camera | `ThirdPersonCamera` |
| Health/death | `PlayerHealth`, `PlayerReviveController`, `PlayerDeathManager` |
| Save/checkpoint | `CheckpointManager`, `CampFire`, `PlayerInteraction`, `SaveManager`, `SaveData`, `RespawnController` |
| Statue | `StatueHealth`, `GrabbableObject` |
| Hazards | `LavaDamageZone`, `Shooting`, `BulletHit`, `CannonTrigger`, `CannonTriggerOff` |
| UI | `PlayerHealthUI`, `StatueHealthUI`, `ReviveProgressUI`, `DeathScreenUI`, `CheckpointNotificationUI`, `InteractionProgressUI`, `MainMenuUIManager`, `PauseMenuManager` |
| Utils | `ConfigurableJointExtensions`, `SyncPhysicsObject`, `Utils` |

### Most Important Scripts for the Thesis

| Priority | Script | Why |
|---|---|---|
| ★★★ | `NetworkPlayer.cs` | Root of all player logic, physics, input |
| ★★★ | `HandGrabber.cs` | Complete grab/hold/climb/throw physics |
| ★★★ | `RagdollController.cs` | Active ragdoll joint drive scaling |
| ★★★ | `NetworkGrabSync.cs` | Full bone state network replication |
| ★★★ | `NetworkRigidbody3D.cs` | Custom physics interpolation layer |
| ★★ | `ArmController.cs` | Two-bone IK via ConfigurableJoint |
| ★★ | `PlayerReviveController.cs` | Cooperative revival state machine |
| ★★ | `CheckpointManager.cs` | Persistence + post-save side effects |
| ★★ | `ConfigurableJointExtensions.cs` | Joint-space quaternion math |
| ★ | `StatueHealth.cs` | Networked damage on the objective |
| ★ | `Spawner.cs` | Fusion player lifecycle |

---

## 2. Active Ragdoll & Movement System

### What It Does

All limb movement is driven by `ConfigurableJoint` angular spring forces — not by animation clips. At low movement speeds the character stands upright and resists tipping. At high speeds, joint spring strengths are reduced in real time so the body goes progressively limp, replicating the emergent physics feel of *Human Fall Flat*. On death, all drives are zeroed instantly. On revive, drives ramp back up gradually so the body physically stands up rather than snapping upright.

### Scripts Responsible

| Script | Role |
|---|---|
| `RagdollController.cs` | Velocity→muscle-strength mapping, collapse/recovery |
| `NetworkPlayer.cs` | Applies scaled main-joint drive each fixed tick |
| `ArmController.cs` | Drives arm ConfigurableJoints toward the mouse target |
| `PlayerBend.cs` | Bends spine joint when Ctrl is held |
| `SyncPhysicsObject.cs` | Bridges Animator output with physics joint target |
| `ConfigurableJointExtensions.cs` | Quaternion joint-space math |

### Important Variables

**RagdollController**

| Field | Default | Meaning |
|---|---|---|
| `uprightSpring` | 700 | Main joint positionSpring |
| `uprightDamper` | 35 | Main joint positionDamper |
| `velocityLimpThreshold` | 4 m/s | Speed where weakening begins |
| `velocityFullLimpSpeed` | 9 m/s | Speed where muscles are at minimum |
| `minMuscleStrength` | 0.08 | Floor strength fraction |
| `MuscleStrength` | – | Current smoothed fraction (0–1) |

**ArmController**

| Member | Purpose |
|---|---|
| `upperArmJoint` | ConfigurableJoint driven by mouse pitch/yaw |
| `armReach` | Radius of the sphere on which the hand target lies |
| `AddMouseDelta(Vector2)` | Accumulates raw mouse delta into yaw/pitch |
| `ComputeHandTarget(Quaternion)` | Projects pitch/yaw onto a sphere around the shoulder |
| `UpdateArm()` | Drives the upper arm joint toward the computed target |
| `SetGrabMode(bool)` | Softens arm drive during an active grab |

### How It Works — Step by Step

**Step 1 — Initialisation**
`RagdollController.Awake` collects all child `ConfigurableJoint` components (the limb bones), saves their default slerp drives, and writes the initial upright drive to the main joint.

**Step 2 — Velocity sampling (every physics tick)**

```csharp
float speed = rootRb.linearVelocity.magnitude;

_muscleScaleTarget = speed <= velocityLimpThreshold
    ? 1f
    : Mathf.Lerp(1f, minMuscleStrength,
          Mathf.InverseLerp(velocityLimpThreshold,
                            velocityFullLimpSpeed, speed));

MuscleStrength = Mathf.Lerp(MuscleStrength, _muscleScaleTarget,
                             muscleScaleSmoothing * Time.fixedDeltaTime);
```

**Step 3 — Drive scaling**

```csharp
b.joint.slerpDrive = new JointDrive
{
    positionSpring = d.positionSpring * t,
    positionDamper = d.positionDamper * Mathf.Sqrt(t),  // approximates critical damping
    maximumForce   = float.MaxValue
};
```

The damper is scaled by `√t` rather than `t` to approximate critical damping as the spring weakens.

**Step 4 — Main joint written by NetworkPlayer**

```csharp
// NetworkPlayer.FixedUpdateNetwork
float muscleStrength = ragdollController.MuscleStrength;
mainJoint.slerpDrive = ragdollController.GetScaledMainDrive(muscleStrength);
ConfigurableJointExtensions.SetTargetRotationLocal(
    mainJoint, bodyRot, _jointStartRotation);
```

**Step 5 — Arm control**
`ArmController.ComputeHandTarget` maps accumulated mouse pitch/yaw onto a sphere of radius `armReach` around the shoulder pivot. `DriveJointToward` converts the world-space target direction to joint-local space via `ConfigurableJointExtensions` and writes it to the joint's `targetRotation`.

**Step 6 — Collapse / Recovery**

```csharp
// RagdollController.SetCollapsed
public void SetCollapsed(bool collapsed, float recoverySpeed = 0.35f)
{
    _forceCollapsed = collapsed;
    if (collapsed)
    {
        MuscleStrength    = 0f;
        _recoveryProgress = 0f;
        ApplyScaledLimbDrives(0f);
        mainJoint.slerpDrive = new JointDrive
            { positionSpring = 0f, positionDamper = 0f, maximumForce = float.MaxValue };
    }
    else
    {
        _recoverySpeed    = recoverySpeed;
        _recoveryProgress = MuscleStrength;
    }
}
```

### Physics Principles

**PD Controller (ConfigurableJoint slerp drive):**
```
τ = Kp · (θ_target − θ_current) − Kd · ω
```

**Critical damping heuristic:**
```
Kd ∝ √Kp    (approximates Kd = 2√(Kp · I) for variable bone inertia)
```

**Velocity-based muscle scaling:**
```
MuscleScale(v) = Lerp(1, MuscleMin, InverseLerp(v_limp, v_full, v))
```

### Multiplayer Behaviour

`RagdollController` is a plain `MonoBehaviour`. It runs on all peers. Velocity scaling is skipped on proxies (their Rigidbodies are kinematic so `linearVelocity = 0`). Collapse and recovery drive writes run on proxies too, so dead players fall and revived players stand up correctly on all clients with zero extra RPCs.

### Important Unity Components

- `ConfigurableJoint` — angular spring on every bone
- `Rigidbody` — physics simulation per bone
- `NetworkObject` — authority identification
- `NetworkRigidbody3D` (custom) — position/rotation sync for root

---

## 3. Grabbing & Interaction System

### What It Does

Left and right mouse buttons independently grab nearby objects. Three grab modes:

1. **Dynamic objects** — `SpringJoint` on the grabbed object pulls its contact point toward the hand tip
2. **Kinematic surfaces** — `SpringJoint` on the player root anchors them (climbing, hanging)
3. **Static surfaces** — Same as kinematic; world anchor updated each tick

### Scripts Responsible

| Script | Role |
|---|---|
| `HandGrabber.cs` | Core grab detection, joint creation, force application, release |
| `GrabbableObject.cs` | Networked grab-count tracking on grabbed objects |
| `NetworkGrabSync.cs` | Replicates arm bone transforms and grab state to proxies |
| `GrabIK.cs` | Animator IK driven to the hand/grab contact point |
| `ArmController.cs` | Computes the world-space hand target from mouse input |
| `KinematicObstacle.cs` | Provides velocity at a world point for momentum transfer |
| `NetworkRigidbody3D.cs` | Lifts kinematic override on proxy clients during grab |

### Important Variables

| Field | Default | Meaning |
|---|---|---|
| `holdSpring` | 400 | PD spring pulling object to hand tip |
| `holdDamper` | 80 | PD damper |
| `maxLiftableMass` | 5 kg | Above this, gravity compensation = 0 |
| `heavyObjectLateralForce` | 120 N | Horizontal push force for heavy objects |
| `heavyObjectMaxSpeed` | 2.5 m/s | Speed cap for lateral assist |
| `climbSpring / climbDamper` | 1800 / 120 | Climbing joint constants |
| `pullUpForce` | 28 N | Upward assist while airborne on climb |
| `releaseImpulseScale` | 1.4 | Throw impulse multiplier |

### How It Works — Step by Step

**Step 1 — Button held: `TryGrabOrHold` called from NetworkPlayer**

```csharp
public void TryGrabOrHold()
{
    if (!_isGrabbing) TryAttach();
    if (_isGrabbing)  ApplyHoldForces();
}
```

**Step 2 — Grab detection (`TryAttach`)**
An `OverlapSphere` of radius `grabRadius` around the hand tip detects nearby colliders. The closest non-self collider is selected. Its attached Rigidbody determines which attach path is used.

**Step 3 — Dynamic object attach**

```csharp
// HandGrabber.cs — AttachDynamic
void AttachDynamic(Rigidbody hitRb, Collider col, Vector3 worldPoint)
{
    _grabbedRigidbody   = hitRb;
    Vector3 comOffset   = worldPoint - hitRb.worldCenterOfMass;
    _grabLocalOnDynamic = hitRb.transform.InverseTransformVector(comOffset);

    // Suppress arm vs object self-collision
    Collider[] objCols = hitRb.GetComponentsInChildren<Collider>(true);
    foreach (Collider ac in armColliders)
        foreach (Collider oc in objCols)
        {
            Physics.IgnoreCollision(ac, oc, true);
            _ignoredPairs.Add((ac, oc));
        }

    // Spring ON the grabbed object, connected to WORLD (no reaction on arm)
    _holdJoint = hitRb.gameObject.AddComponent<SpringJoint>();
    _holdJoint.autoConfigureConnectedAnchor = false;
    _holdJoint.connectedBody   = null;   // world = infinite mass
    _holdJoint.anchor          = hitRb.transform.InverseTransformPoint(worldPoint);
    _holdJoint.connectedAnchor = HandTipWorld();
    _holdJoint.spring          = holdSpring;
    _holdJoint.damper          = holdDamper;
    _holdJoint.minDistance     = 0f;
    _holdJoint.maxDistance     = 0f;

    _grabbedObject = col.GetComponentInParent<GrabbableObject>();
    _grabbedObject?.OnGrabbed();
}
```

> **Why spring on the object, not the hand?** Newton's 3rd law: a spring between a 0.1 kg hand and a 1.5 kg object would accelerate the hand 15× faster than the object. By placing the spring on the object connected to world (infinite inertia), only the object accelerates toward the hand tip.

**Step 4 — Force application per tick (`ApplyHoldForces`)**

```csharp
// Move world anchor to hand tip
_holdJoint.connectedAnchor = HandTipWorld();

// Gravity compensation
float mass           = _grabbedRigidbody.mass;
float compensateFrac = Mathf.Clamp01(1f - (mass / maxLiftableMass));
_grabbedRigidbody.AddForce(
    Vector3.up * (mass * -Physics.gravity.y * compensateFrac), ForceMode.Force);

// Heavy object lateral assist (statue drag)
if (mass > maxLiftableMass)
{
    Vector3 toHand     = HandTipWorld() - grabWorldHeavy;
    Vector3 lateralDir = new Vector3(toHand.x, 0f, toHand.z).normalized;
    float   lateralSpeed = Vector3.Dot(
        new Vector3(_grabbedRigidbody.linearVelocity.x, 0f,
                    _grabbedRigidbody.linearVelocity.z), lateralDir);

    if (lateralSpeed < heavyObjectMaxSpeed)
        _grabbedRigidbody.AddForce(lateralDir * heavyObjectLateralForce, ForceMode.Force);
}
```

**Step 5 — Climbing (`AttachKinematic` / `AttachStatic`)**
A `SpringJoint` is added to the **player root** Rigidbody. When airborne and the grab point is above the player's centre, an upward pull-up force is applied:

```csharp
bool grabAboveBody = _grabWorldPoint.y > _rootRigidbody.position.y + pullUpHeightOffset;
if (!_isGrounded && grabAboveBody && !isHoldingDynamic)
    _rootRigidbody.AddForce(Vector3.up * (pullUpForce / _activeHandCount));
```

**Step 6 — Release and throw**

```csharp
// Velocity at contact point (rigid body kinematics)
Vector3 r           = grabWorld - _grabbedRigidbody.worldCenterOfMass;
releaseVelocity     = _grabbedRigidbody.linearVelocity
                    + Vector3.Cross(_grabbedRigidbody.angularVelocity, r);

// Momentum-conserving impulse on player
float ratio     = mObj / (mObj + mPlayer);
Vector3 impulse = releaseVelocity * (ratio * releaseImpulseScale);
_rootRigidbody.AddForce(impulse, ForceMode.VelocityChange);
```

### Physics Equations

| Equation | Usage |
|---|---|
| `F = −k·Δx − c·ẋ` | SpringJoint grab force |
| `F_grav = m·g·Clamp(1 − m/m_max, 0, 1)` | Gravity compensation |
| `v_contact = v_com + ω × r` | Release throw velocity |
| `J = v_contact · m_obj/(m_obj + m_player) · scale` | Throw impulse |

### Multiplayer Behaviour

`HandGrabber` runs grab decisions on state authority only. `GrabbableObject.FixedUpdateNetwork` runs on proxies:

```csharp
if (Object.HasStateAuthority) return;
bool shouldBeGrabbed = NetworkedGrabCount > 0;
_netRb?.SetGrabbedLocally(shouldBeGrabbed);
```

This lifts the kinematic constraint on the proxy's Rigidbody when the host confirms a grab, allowing the proxy to display the object moving with the hand.

### Unity Components Used

- `SpringJoint` — created at runtime on grabbed object or player root
- `Rigidbody` — physics integration on all dynamic bodies
- `Physics.OverlapSphere` — trigger-free contact detection
- `Physics.IgnoreCollision` — suppress arm vs object self-collision
- `ConfigurableJoint` — arm drives (upper arm, forearm)

---

## 4. Multiplayer Networking System

### Architecture — Fusion Host Mode

```
CLIENT                          HOST (State Authority)
───────                         ──────────────────────
Update() mouse/keys
GetNetworkInput()  ──struct──►  FixedUpdateNetwork()
                                Physics simulation
                                Write [Networked] props
                   ◄──state──   Broadcast to all clients
Render()
BufferInterpolator
Apply to kinematic bones
```

### NetworkInputData Struct

```csharp
public struct NetworkInputData : INetworkInput
{
    public Vector2     movementInput;      // WASD
    public NetworkBool isJumpPressed;
    public NetworkBool isLeftGrabHeld;     // Left mouse
    public NetworkBool isRightGrabHeld;    // Right mouse
    public NetworkBool isBendPressed;      // Ctrl
    public float       cameraYaw;
    public float       cameraPitch;
    public Vector3     leftHandTarget;     // world-space hand tip
    public Vector3     rightHandTarget;
    public NetworkBool leftTargetValid;
    public NetworkBool rightTargetValid;
}
```

One struct per client per tick — sent reliably ordered to the host.

### Custom NetworkRigidbody3D

```csharp
// State authority writes:
NetPosition = _rb.position;
NetRotation = _rb.rotation;
NetVelocity = _rb.linearVelocity;

// Proxies interpolate in Render():
var interp = new NetworkBehaviourBufferInterpolator(this);
Vector3    pos = interp.Vector3(nameof(NetPosition));
Quaternion rot = interp.Quaternion(nameof(NetRotation));
transform.SetPositionAndRotation(pos, rot);

// Grab lifts kinematic override on proxy:
public void SetGrabbedLocally(bool grabbed)
{
    _isGrabbedLocally = grabbed;
    _rb.isKinematic   = !grabbed && !Object.HasStateAuthority;
}
```

### Bone Synchronisation — NetworkGrabSync

```csharp
// State authority — FixedUpdateNetwork
if (_leftUpperArm != null)
{
    NetLeftUpperArmPos = _leftUpperArm.position;
    NetLeftUpperArmRot = _leftUpperArm.rotation;
}
// ... (6 arm bones + up to 16 body bones)

// Proxy — LateUpdate (after Animator)
var interp = new NetworkBehaviourBufferInterpolator(this);
ApplyBone(_leftUpperArm, _leftUpperArmRb,
    interp.Vector3(nameof(NetLeftUpperArmPos)),
    interp.Quaternion(nameof(NetLeftUpperArmRot)));
```

All proxy arm/body bone Rigidbodies are set **kinematic** and their `ConfigurableJoint` drives are **zeroed** so local physics doesn't fight the network-driven poses.

### Spawner Flow

```csharp
// Spawner.cs
public void OnPlayerJoined(NetworkRunner runner, PlayerRef player)
{
    if (runner.IsServer)
    {
        Vector3 spawnPos = ResolveSpawnPosition();
        NetworkPlayer obj = runner.Spawn(prefab, spawnPos,
                                          spawnPoint.rotation, player);
        _spawnedPlayers[player] = obj;
        PlayerDeathManager.Instance?.RegisterPlayer();
    }
}

private Vector3 ResolveSpawnPosition()
{
    if (CheckpointManager.Instance != null
        && CheckpointManager.Instance.HasCheckpoint)
        return CheckpointManager.Instance.CheckpointPosition;

    return spawnPoint.position + Vector3.up * spawnHeightOffset;
}
```

### All-Dead and Scene Reload

```csharp
// PlayerDeathManager.cs
int activePlayers = 0;
foreach (NetworkPlayer player in NetworkPlayer.AllPlayers)
{
    PlayerReviveController revive = player.GetComponent<PlayerReviveController>();
    if (revive == null || revive.State == PlayerReviveState.Active)
        activePlayers++;
}

if (totalSpawned > 0 && activePlayers == 0)
{
    _reloadScheduled = true;
    ReloadCountdown  = reloadDelay;
    RPC_BroadcastAllDead(reloadDelay);
}
```

### Networking Challenges Solved

| Problem | Solution |
|---|---|
| Arm bones simulate freely on clients | Set kinematic on proxies; world-space snapshot every host tick, applied in `LateUpdate` |
| SpringJoint grab doesn't work on proxy | `GrabbableObject.FixedUpdateNetwork` calls `SetGrabbedLocally` based on `NetworkedGrabCount` |
| Dead player drives wrong on all clients | `RagdollController.SetCollapsed` writes drives outside the proxy guard |
| Mouse delta consumed twice | Single consumption in `NetworkPlayer.Update`, fed to camera and stored for `GetNetworkInput` |
| Stale hand target before first mouse move | `leftTargetValid` / `rightTargetValid` flags prevent joint drives to wrong position |

---

## 5. Player Input System

### Input Assembly

```csharp
// NetworkPlayer.GetNetworkInput()
NetworkInputData data = new NetworkInputData
{
    movementInput    = moveInputVector,
    isJumpPressed    = isJumpButtonPressed,
    isBendPressed    = Keyboard.current.leftCtrlKey.isPressed,
    isLeftGrabHeld   = Mouse.current.leftButton.isPressed,
    isRightGrabHeld  = Mouse.current.rightButton.isPressed,
    cameraYaw        = thirdPersonCamera.CameraYaw,
    cameraPitch      = thirdPersonCamera.CameraPitch,
    leftHandTarget   = leftArmController.HandTarget,
    rightHandTarget  = rightArmController.HandTarget,
    leftTargetValid  = leftArmController.HasValidTarget,
    rightTargetValid = rightArmController.HasValidTarget,
};
isJumpButtonPressed    = false;
_accumulatedMouseDelta = Vector2.zero;
```

### Mouse Delta Single-Consumption

```csharp
// NetworkPlayer.Update
Vector2 delta = Mouse.current.delta.ReadValue();
_accumulatedMouseDelta += delta;
thirdPersonCamera?.FeedMouseDelta(delta);
```

`_accumulatedMouseDelta` is fed to both arm controllers in `GetNetworkInput` then zeroed — one read, two consumers, no double-drain.

### Input Gating on Death

```csharp
if (_reviveController != null && !_reviveController.IsInputEnabled)
{
    leftHandGrabber?.Release();
    rightHandGrabber?.Release();
    UpdateSyncPhysicsObjects();
    return;
}
```

---

## 6. Camera System

### How It Works

```csharp
// ThirdPersonCamera.LateUpdate
yaw   += look.x * mouseSensitivity;
pitch -= look.y * mouseSensitivity;
pitch  = Mathf.Clamp(pitch, minVerticalAngle, maxVerticalAngle);

_smoothedPitch = Mathf.SmoothDamp(_smoothedPitch, pitch,
                                   ref _pitchSmoothVel, PitchSmoothTime);

Quaternion rotation = Quaternion.Euler(_smoothedPitch, yaw, 0f);
Vector3    pivot    = target.position + targetOffset;
Vector3    direction = rotation * Vector3.back;

// Sphere-cast collision avoidance
float actualDist = distance;
if (Physics.SphereCast(pivot, collisionRadius, direction,
                        out RaycastHit hit, distance, collisionMask))
    actualDist = Mathf.Max(hit.distance - collisionRadius, 0.5f);

transform.position = pivot + direction * actualDist;
transform.rotation = rotation;
```

Runs in `LateUpdate` to read the final post-physics character position for the frame. `SphereCast` instead of `Raycast` prevents thin-wall clipping. On player death, `DeathScreenUI` calls `thirdPersonCamera.SetTarget(spectateTarget)` to redirect the orbit to a surviving player.

### Key Variables

| Member | Purpose |
|---|---|
| `distance` | Current camera orbit distance |
| `targetDistance` | Desired distance (smoothly approached) |
| `yaw / pitch` | Euler angles of the orbit |
| `_smoothedPitch` | `SmoothDamp`-filtered pitch for vertical lag |
| `collisionMask` | Layers the sphere-cast checks against |

---

## 7. Checkpoint & Save System

### What It Does

Players hold E near a campfire for a configurable duration. On completion the campfire lights permanently, the checkpoint is saved to both `PlayerPrefs` (fast runtime access) and a JSON slot file (cross-session persistence). On the next scene load, players spawn at the saved position. When saved: dead players are revived and teleported there, and the statue's health is fully restored.

### Scripts Responsible

| Script | Role |
|---|---|
| `CheckpointManager.cs` | Singleton — reads/writes checkpoint; triggers post-save effects |
| `CampFire.cs` | Networked interactable — RPC to host on ignition |
| `PlayerInteraction.cs` | Local hold-to-interact timer and fire detection |
| `SaveManager.cs` | JSON serialisation to `Application.persistentDataPath` |
| `SaveData.cs` | Serialisable data class for one save slot |
| `RespawnController.cs` | Manual respawn via input action |
| `Spawner.cs` | Reads checkpoint on player spawn |

### Campfire Interaction and RPC

```csharp
// PlayerInteraction.cs
if (IsInteractHeld())
{
    _holdTimer += Time.deltaTime;
    if (_holdTimer >= holdDuration)
    {
        _nearbyFire.TryLight(transform.position);
        _holdTimer = 0f;
    }
}

// CampFire.cs
[Rpc(RpcSources.All, RpcTargets.StateAuthority)]
private void RPC_RequestLight(Vector3 playerPosition)
{
    if (NetIsLit) return;
    NetIsLit = true;
    CheckpointManager.Instance?.SetCheckpoint(playerPosition, campfireId);
}
```

### Dual-Layer Persistence

```csharp
// CheckpointManager.SetCheckpoint

// Fast layer — PlayerPrefs
PlayerPrefs.SetFloat(KeyPosX, playerPosition.x);
PlayerPrefs.Save();

// Durable layer — JSON slot file
SaveData data = SaveManager.Load(activeSlot);
data.hasCheckpoint        = true;
data.checkpointX          = playerPosition.x;
data.checkpointY          = playerPosition.y;
data.checkpointZ          = playerPosition.z;
data.checkpointCampfireId = campfireId;
SaveManager.Save(activeSlot, data);   // JsonUtility + File.WriteAllText
```

### Post-Save Revival

```csharp
// CheckpointManager.ReviveDeadPlayers
foreach (NetworkPlayer player in NetworkPlayer.AllPlayers)
{
    PlayerReviveController revive = player.GetComponent<PlayerReviveController>();
    if (!revive.TryGetState(out PlayerReviveState state)) continue;
    if (state == PlayerReviveState.Active) continue;

    Rigidbody rb = player.RootRigidbody;
    rb.linearVelocity  = Vector3.zero;
    rb.angularVelocity = Vector3.zero;
    rb.MovePosition(CheckpointPosition);

    player.GetComponent<PlayerHealth>()?.ResetHealth();
}
```

---

## 8. Player Health, Death & Revival System

### State Machine

```
Active ──(HP <= 0)──► Dead ──(alive player grabs body)──► Reviving
  ^                    ^                                      │
  │                    └──────(grab released/reviver dies)────┘
  └──────────────────────────(revive timer complete)──────────┘
```

### Scripts Responsible

| Script | Role |
|---|---|
| `PlayerHealth.cs` | Networked HP, fall damage, damage API |
| `PlayerReviveController.cs` | State machine: Active → Dead → Reviving → Active |
| `RagdollController.cs` | Joint drives zeroed on death, ramped on revive |
| `PlayerDeathManager.cs` | All-dead detection and scene reload |
| `LavaDamageZone.cs` | Continuous trigger damage |
| `BulletHit.cs` | Projectile impact damage |

### Fall Damage Detection

```csharp
// PlayerHealth.CheckFallDamage
float downwardSpeed = -_rigidbody.linearVelocity.y;

if (downwardSpeed > fallDamageThreshold)
{
    _wasAirborne           = true;
    _previousDownwardSpeed = downwardSpeed;
}
else if (_wasAirborne)
{
    _wasAirborne = false;
    float damage = (_previousDownwardSpeed - fallDamageThreshold)
                   * fallDamageMultiplier;
    damage = Mathf.Min(damage, maxFallDamage);
    if (damage > 0f) ApplyDamage(damage);
}
```

**Physics:** `D = (v_peak − v_threshold) · k_mult` — linear approximation of impact impulse damage, capped at `maxFallDamage`.

### ReviveController FixedUpdateNetwork

```csharp
// PlayerReviveController.cs
public override void FixedUpdateNetwork()
{
    if (!Object.HasStateAuthority) return;

    switch (State)
    {
        case PlayerReviveState.Active:
            if (_health.CurrentHealth <= 0f) TransitionToDead();
            break;

        case PlayerReviveState.Dead:
            PlayerRef grabber = FindGrabbingAlivePlayer();
            if (grabber != PlayerRef.None)
            {
                RevivingPlayer = grabber;
                ReviveProgress = 0f;
                State          = PlayerReviveState.Reviving;
            }
            break;

        case PlayerReviveState.Reviving:
            if (!IsRevivingPlayerStillGrabbing())
            {
                RevivingPlayer = PlayerRef.None;
                ReviveProgress = 0f;
                State          = PlayerReviveState.Dead;
            }
            else
            {
                ReviveProgress += Runner.DeltaTime / reviveDuration;
                if (ReviveProgress >= 1f) CompleteRevive();
            }
            break;
    }
}
```

`FindGrabbingAlivePlayer` checks `HandGrabber.GrabbedRigidbody == _rootRb` for every alive player — this is the physical coupling between the grab system and the cooperative revival mechanic.

### Damage Authority Routing

| Source | Path |
|---|---|
| Fall | `FixedUpdateNetwork` internal — always state authority |
| Lava | `OnTriggerStay` guards `HasStateAuthority` |
| Bullet (local) | `TakeDamage` guards `HasStateAuthority` |
| Bullet (remote) | `RPC_TakeDamageFromBullet` — executes on state authority |

---

## 9. Statue Object System

### What It Does

The statue is the primary cooperative objective. It is a heavy networked Rigidbody that players push, drag, and carry through the level. It accrues damage from high-speed collisions and throws. Its health is tracked on the HUD. When it enters a `CannonTriggerOff` zone, cannon hazards deactivate.

### Scripts Responsible

| Script | Role |
|---|---|
| `StatueHealth.cs` | Networked HP, throw damage, collision damage |
| `GrabbableObject.cs` | Networked grab count, kinematic state control |
| `NetworkRigidbody3D.cs` | Syncs statue position/rotation/velocity |
| `StatueHealthUI.cs` | HUD health bar |
| `CannonTriggerOff.cs` | Stops cannons when statue enters zone |
| `CheckpointManager.cs` | Restores statue health on checkpoint save |

### Damage Calculation

```csharp
// Throw damage — StatueHealth.FixedUpdateNetwork
if (_previousGrabCount > 0 && currentGrabCount == 0)
{
    float speed = _velocityBeforeRelease.magnitude;
    if (speed > throwSpeedThreshold)
        ApplyDamage((speed - throwSpeedThreshold) * throwDamageMultiplier);
}

// Collision damage — StatueHealth.OnCollisionEnter
float impactSpeed = collision.relativeVelocity.magnitude;
if (impactSpeed > collisionDamageThreshold)
    ApplyDamage((impactSpeed - collisionDamageThreshold) * collisionDamageMultiplier);
```

Both modes: `D = (v − v_threshold) · k` — linearly models how kinetic energy above a safe threshold causes structural damage.

### Cooperative Carrying Physics

Both players can simultaneously grab the statue (up to 4 hands, 4 concurrent `SpringJoint`s). `NetworkedGrabCount` tracks all. The lateral assist force compounds when two players push in the same direction, making cooperative transport meaningfully faster than solo effort.

### Health Restoration on Checkpoint

```csharp
// StatueHealth.RestoreFullHealth
public void RestoreFullHealth()
{
    if (!Object.HasStateAuthority) return;
    CurrentHealth = maxHealth;
}
```

The `[Networked]` property replicates to all clients automatically via Fusion state synchronisation.

---

## 10. Environment & Hazard Systems

### Lava Damage Zone

```csharp
// LavaDamageZone.cs
void OnTriggerStay(Collider other)
{
    PlayerHealth health = other.GetComponentInParent<PlayerHealth>();
    if (health == null || !health.Object.HasStateAuthority) return;

    PlayerReviveController revive = health.GetComponent<PlayerReviveController>();
    if (revive != null && revive.State != PlayerReviveState.Active) return;

    health.TakeDamage(damagePerSecond * Time.fixedDeltaTime);
}
```

`Time.fixedDeltaTime` multiplication makes damage frame-rate independent.

### Cannon System

```
CannonTrigger.OnTriggerEnter ──► Shooting.StartShooting()
                                      │
                                 Coroutine fires BulletPrefab
                                 rb.linearVelocity = -forward * BulletSpeed
                                      │
                                 BulletHit.OnCollisionEnter
                                 ── TakeDamage or RPC

CannonTriggerOff.OnTriggerEnter (tag == "Statue") ──► StopShooting()
```

**BulletHit authority-aware damage routing:**

```csharp
if (health.Object.HasStateAuthority)
    health.TakeDamage(damage);
else
    health.RPC_TakeDamageFromBullet(damage);
```

### Kinematic Obstacle Velocity

```csharp
// KinematicObstacle.cs
LinearVelocity  = (transform.position - _prevPosition) / dt;

Quaternion delta = transform.rotation * Quaternion.Inverse(_prevRotation);
delta.ToAngleAxis(out float angleDeg, out Vector3 axis);
AngularVelocity = axis * (angleDeg * Mathf.Deg2Rad / dt);

// Velocity at grab contact point:
// v = v_linear + omega x (p - r_origin)
Vector3 tangential = Vector3.Cross(AngularVelocity, worldPoint - transform.position);
return (LinearVelocity + tangential) * momentumTransferScale;
```

Used by `HandGrabber.InjectDragVelocity` to drag the player along with moving platforms.

---

## 11. UI Systems

### Event-Driven Health Bar Pattern

```csharp
// PlayerHealth.cs — fires in Render() for local player
public static event System.Action<float> OnHealthFractionChanged;

// PlayerHealthUI.cs
void OnEnable()  => PlayerHealth.OnHealthFractionChanged += SetTargetFraction;
void OnDisable() => PlayerHealth.OnHealthFractionChanged -= SetTargetFraction;

void Update()
{
    float current = Mathf.Lerp(healthSlider.value, _targetFraction,
                                Time.deltaTime * smoothSpeed);
    healthSlider.value = current;
    fillImage.color    = Color.Lerp(lowHealthColor, fullHealthColor, current);
}
```

### UI Overview

| Script | System | Technique |
|---|---|---|
| `PlayerHealthUI.cs` | Player HP bar | Event subscription + `Lerp` |
| `StatueHealthUI.cs` | Statue HP bar | Event subscription + `Lerp` |
| `ReviveProgressUI.cs` | Revive ring | Polls `NetworkPlayer.AllPlayers` each `Update` |
| `DeathScreenUI.cs` | Death panel + spectator | Event subscription + coroutine fade |
| `CheckpointNotificationUI.cs` | Save notification | Event subscription + coroutine fade in/hold/out |
| `InteractionProgressUI.cs` | Campfire hold ring | Polls `PlayerInteraction.LocalInstance.HoldProgress` |
| `MainMenuUIManager.cs` | Full main menu | Async Fusion session start |
| `PauseMenuManager.cs` | Pause overlay | Reads session name, shuts down runner |

### Checkpoint Notification Coroutine

```csharp
// CheckpointNotificationUI.cs
private IEnumerator NotificationRoutine()
{
    yield return StartCoroutine(FadeTo(1f, fadeDuration));
    yield return new WaitForSeconds(displayDuration);
    yield return StartCoroutine(FadeTo(0f, fadeDuration));
}
```

Subscribed to `CheckpointManager.Instance.OnCheckpointSaved` — fully decoupled from the save system.

### Death Screen Spectator

```csharp
// DeathScreenUI.cs
Transform spectateTarget = FindSpectateTarget();
if (spectateTarget != null && thirdPersonCamera != null)
    thirdPersonCamera.SetTarget(spectateTarget);
```

`FindSpectateTarget` iterates all `NetworkPlayer` instances, skips the local dead player and any other dead players, and returns the nearest survivor.

---

## 12. Utility & Support Systems

### ConfigurableJointExtensions

The most mathematically critical utility. Unity's `ConfigurableJoint.targetRotation` is expressed in a joint-specific frame defined by `joint.axis` and `joint.secondaryAxis` — not world or parent-local space. Writing a rotation directly produces incorrect drives.

```csharp
// ConfigurableJointExtensions.cs
static void SetTargetRotationInternal(
    ConfigurableJoint joint,
    Quaternion targetRotation,
    Quaternion startRotation,
    Space space)
{
    Vector3 right   = joint.axis;
    Vector3 forward = Vector3.Cross(joint.axis, joint.secondaryAxis).normalized;
    Vector3 up      = Vector3.Cross(forward, right).normalized;

    Quaternion J      = Quaternion.LookRotation(forward, up); // world → joint space
    Quaternion result = Quaternion.Inverse(J);
    result *= Quaternion.Inverse(targetRotation) * startRotation;
    result *= J;

    joint.targetRotation = result;
}
```

**Equation:** `q_joint = J^-1 · (q_target^-1 · q_start) · J`

Used by every arm drive, every ragdoll limb drive, and the spine bend — it underlies the entire active ragdoll system.

### SyncPhysicsObject

Bridges the Animator-driven animated copy with the physics joint. When `syncAnimation = true`, the joint's target rotation is set from the animated Rigidbody's local rotation each tick:

```csharp
public void UpdateJointFromAnimation()
{
    if (!syncAnimation) return;
    ConfigurableJointExtensions.SetTargetRotationLocal(
        joint, animatedRigidbody3D.transform.localRotation, startLocalRotation);
}
```

### DrunkNetworkPlayer

A gameplay variant inheriting `NetworkPlayer`. Overrides `MaxMoveSpeed` and `ApplyBasePhysicsSettings` to produce higher linear damping and a stiffer upright spring, demonstrating the extensibility of the base player architecture:

```csharp
public class DrunkNetworkPlayer : NetworkPlayer
{
    const float DrunkMaxSpeed = 1.8f;
    protected override float MaxMoveSpeed => DrunkMaxSpeed;

    protected override void ApplyBasePhysicsSettings()
    {
        rigidbody3D.linearDamping  = 6f;
        rigidbody3D.angularDamping = 14f;
        mainJoint.slerpDrive = new JointDrive
        {
            positionSpring = 1200f,
            positionDamper = 50f,
            maximumForce   = float.MaxValue
        };
    }
}
```

---

## 13. Thesis Recommendations

### Priority Scripts for Code Listings

| # | Script | Thesis Section |
|---|---|---|
| 1 | `HandGrabber.cs` — `AttachDynamic` + `ApplyHoldForces` | Grab physics |
| 2 | `RagdollController.cs` — `FixedUpdate` + `SetCollapsed` | Active ragdoll |
| 3 | `NetworkGrabSync.cs` — `FixedUpdateNetwork` + `LateUpdate` | Network sync |
| 4 | `NetworkRigidbody3D.cs` — full file | Network physics |
| 5 | `ConfigurableJointExtensions.cs` — full file | Math / utilities |
| 6 | `PlayerReviveController.cs` — `FixedUpdateNetwork` | Cooperative mechanics |
| 7 | `NetworkInputData.cs` — full struct | Input pipeline |
| 8 | `CheckpointManager.cs` — `SetCheckpoint` + `ReviveDeadPlayers` | Persistence |
| 9 | `ArmController.cs` — `ComputeHandTarget` + `DriveJointToward` | IK / arm control |
| 10 | `StatueHealth.cs` — full file | Game objective |

### Gameplay Screenshots to Capture

1. Two players simultaneously grabbing the statue — cooperative physics
2. Player ragdolling from a fall — velocity-based limp
3. Campfire hold-progress ring filling up — interaction feedback
4. Death screen with spectator camera on surviving player
5. Revive progress ring — one player reviving another
6. Statue health bar low after multiple impacts
7. Player climbing a ledge one-handed — pull-up assist
8. Cannon firing at players — hazard system
9. Checkpoint notification UI appearing after fire is lit
10. Main menu save slot selection panel

### Inspector Screenshots to Include

1. `NetworkPlayer` prefab hierarchy — all bone Rigidbodies
2. `HandGrabber` — `holdSpring`, `holdDamper`, `maxLiftableMass`, `heavyObjectLateralForce`
3. `RagdollController` — `uprightSpring`, `velocityLimpThreshold`, `velocityFullLimpSpeed`
4. `ConfigurableJoint` on the main body bone — axis, secondaryAxis, slerp drive settings
5. `StatueHealth` — `collisionDamageThreshold`, `throwSpeedThreshold`
6. `NetworkGrabSync` — all `[Networked]` bone arrays
7. `PlayerReviveController` — `reviveDuration`, `reviveHealth`
8. `CampFire` — `campfireId`, `interactionRadius`

### Architecture Diagrams to Draw

1. **System relationship diagram** — all scripts as boxes, arrows for calls/events/references
2. **Input pipeline** — Mouse → ArmController → NetworkInputData → Fusion → FixedUpdateNetwork → HandGrabber
3. **Grab force diagram** — SpringJoint on object, world anchor at hand tip, gravity compensation arrow, lateral assist arrow
4. **Ragdoll state diagram** — Full drives / Zero drives / Ramp drives (Active / Dead / Reviving)
5. **Network data flow** — Host physics → [Networked] props → BufferInterpolator → Proxy LateUpdate bone write
6. **Save system flow** — Campfire hold → RPC → CheckpointManager → PlayerPrefs + JSON → Spawn resolution
7. **Player lifecycle state machine** — Active / Dead / Reviving with guard conditions

### Key Equations Summary

| Equation | System |
|---|---|
| `τ = Kp(θ_t − θ) − Kd·ω` | Joint drive PD controller |
| `Kd ∝ √Kp` | Critical damping heuristic |
| `MuscleScale = Lerp(1, min, InverseLerp(v_limp, v_full, v))` | Velocity-based limp |
| `F_grav = m·g·Clamp(1 − m/m_max, 0, 1)` | Gravity compensation |
| `v_contact = v_com + ω × r` | Release throw velocity |
| `J = v_contact · m_obj/(m_obj + m_player) · scale` | Throw impulse |
| `F_spring = −k·Δx − c·ẋ` | SpringJoint grab |
| `D = (v − v_threshold) · k_mult` | Statue/fall damage |
| `q_joint = J^-1 · (q_t^-1 · q_0) · J` | Joint-space target rotation |
| `v_tangential = ω × (p − r_origin)` | Obstacle velocity at point |

### Tightly Integrated System Groups

**Group A — Active Ragdoll Core**
`NetworkPlayer` ↔ `RagdollController` ↔ `ArmController` ↔ `ConfigurableJointExtensions` ↔ `SyncPhysicsObject`

**Group B — Grab & Object Interaction**
`HandGrabber` ↔ `GrabbableObject` ↔ `NetworkRigidbody3D` ↔ `NetworkGrabSync` ↔ `ArmController` ↔ `GrabIK`

**Group C — Cooperative Revival**
`PlayerReviveController` ↔ `HandGrabber` ↔ `PlayerHealth` ↔ `RagdollController` ↔ `PlayerDeathManager`

**Group D — Persistence & Progression**
`PlayerInteraction` ↔ `CampFire` ↔ `CheckpointManager` ↔ `SaveManager` ↔ `Spawner` ↔ `StatueHealth`

---

*Report generated from complete source code analysis of 38 C# scripts across 7 subsystems.*
