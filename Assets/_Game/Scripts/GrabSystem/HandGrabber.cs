using System.Collections;
using System.Collections.Generic;
using Fusion;
using UnityEngine;

public class HandGrabber : MonoBehaviour
{
    [Header("References")]
    [SerializeField] Rigidbody handRigidbody;
    [Tooltip("Fingertip transform — the world position the grab targets. Child of the hand bone.")]
    [SerializeField] Transform handTip;

    [Header("Grab detection")]
    [Tooltip("Sphere radius around the hand tip used to detect grabbable colliders.")]
    [SerializeField] float     grabRadius = 0.2f;
    [SerializeField] LayerMask grabMask   = ~0;

    [Header("Object holding — SpringJoint")]
    [Tooltip("Spring stiffness pulling the grabbed object to the hand tip. 800–1200 for HFF-like grip.")]
    [SerializeField] float holdSpring = 700f;
    [Tooltip("Damper — prevents oscillation. Rule of thumb: >= 2*sqrt(spring*mass).")]
    [SerializeField] float holdDamper = 180f;
    [Tooltip("Maximum mass (kg) the player can fully lift. Heavier objects get partial gravity compensation.")]
    [SerializeField] float maxLiftableMass = 5f;

    [Header("Climbing (SpringJoint on root for static/kinematic surfaces)")]
    [SerializeField] float climbSpring      = 1800f;
    [SerializeField] float climbDamper      = 120f;
    [SerializeField] float climbTolerance   = 0.01f;
    [SerializeField] float climbMaxDistance = 0f;

    [Header("Pull-up assist (airborne climbing)")]
    [SerializeField] float pullUpForce        = 28f;
    [SerializeField] float pullUpHeightOffset = 0.05f;

    [Header("Momentum drag — pulled by moving objects while holding")]
    [SerializeField] [Range(0f, 1f)] float continuousDragFraction = 0.18f;
    [SerializeField] float maxDragSpeed = 8f;

    [Header("Release")]
    [SerializeField] float releaseImpulseScale   = 1.4f;
    [SerializeField] float ragdollFlingThreshold = 4.5f;
    [Tooltip("FixedUpdate frames to keep collision suppressed after releasing so the object " +
             "separates from the player before overlap impulses can fire.")]
    [SerializeField] int collisionRestoreFrames = 8;

    [Header("Arm bones to ignore collision with during grab")]
    [Tooltip("Assign the hand and forearm colliders of this grabber's arm. " +
             "Only these are ignored — body/head/legs keep full collision with the held item.")]
    [SerializeField] Collider[] armColliders = System.Array.Empty<Collider>();
    [SerializeField] Transform shoulderPivot;
    [SerializeField] float     maxArmReach = 0.9f;

    NetworkObject _networkObject;

    Rigidbody _rootRigidbody;
    Transform _selfRoot;

    // spring joint on the grabbed dynamic object
    SpringJoint _holdJoint;

    // root-side spring joint for climbing
    SpringJoint _climbJoint;

    readonly List<(Collider, Collider)> _ignoredPairs = new List<(Collider, Collider)>();

    bool _isGrabbing;

    Rigidbody       _grabbedRigidbody;
    GrabbableObject _grabbedObject;
    Vector3         _grabLocalOnDynamic;

    Transform         _anchorTransform;
    Vector3           _anchorLocalPoint;
    Vector3           _anchorPrevWorld;
    Vector3           _anchorVelocity;
    KinematicObstacle _anchorKinematic;

    Vector3 _grabWorldPoint;

    System.Action<float> _onReleaseFling;

    int  _activeHandCount = 1;
    bool _isGrounded      = true;

    public bool      IsGrabbing       => _isGrabbing;
    public Vector3   GrabPoint        => _grabWorldPoint;
    public Rigidbody GrabbedRigidbody => _grabbedRigidbody;

    bool HasPhysicsAuthority()
    {
        return _networkObject == null || _networkObject.HasStateAuthority;
    }

    public Transform GrabbedRoot
    {
        get
        {
            if (!_isGrabbing) return null;
            if (_grabbedRigidbody != null) return _grabbedRigidbody.transform.root;
            if (_anchorTransform  != null) return _anchorTransform.root;
            return null;
        }
    }

    // Called once by NetworkPlayer after spawning
    public void Initialize(Rigidbody rootRb)
    {
        _rootRigidbody = rootRb;
        _selfRoot      = rootRb != null ? rootRb.transform : null;
        _networkObject = rootRb != null ? rootRb.GetComponentInParent<NetworkObject>() : null;
    }

    public void SetFlingCallback(System.Action<float> callback) => _onReleaseFling = callback;

    public void SetFrameContext(int activeHandCount, bool isGrounded)
    {
        _activeHandCount = Mathf.Max(1, activeHandCount);
        _isGrounded      = isGrounded;
    }

    public void TryGrabOrHold()
    {
        if (!HasPhysicsAuthority()) return;

        if (!_isGrabbing) TryAttach();
        if (_isGrabbing)  ApplyHoldForces();
    }

    // Releases the grab. Object velocity is zeroed to prevent spring residual from launching it
    public void Release()
    {
        if (!HasPhysicsAuthority()) return;
        if (!_isGrabbing) return;

        Vector3 releaseVelocity = Vector3.zero;
        if (_grabbedRigidbody == null && _anchorVelocity.sqrMagnitude > 0.01f)
            releaseVelocity = _anchorVelocity;

        if (_grabbedRigidbody != null)
        {
            _grabbedRigidbody.linearVelocity  = Vector3.zero;
            _grabbedRigidbody.angularVelocity = Vector3.zero;
        }

        // fling the player root when releasing from a swinging anchor
        if (_rootRigidbody != null && releaseVelocity.sqrMagnitude > 0.1f)
        {
            Vector3 impulse = releaseVelocity * releaseImpulseScale;
            _rootRigidbody.AddForce(impulse, ForceMode.VelocityChange);
            if (impulse.magnitude >= ragdollFlingThreshold)
                _onReleaseFling?.Invoke(impulse.magnitude);
        }

        if (_holdJoint  != null) { Destroy(_holdJoint);  _holdJoint  = null; }
        if (_climbJoint != null) { Destroy(_climbJoint); _climbJoint = null; }

        // restore collision after a delay so the object falls clear before the impulse fires
        var pairs = new List<(Collider, Collider)>(_ignoredPairs);
        _ignoredPairs.Clear();
        StartCoroutine(RestoreCollisionDeferred(pairs, collisionRestoreFrames));

        _grabbedObject?.OnReleased();
        _grabbedObject    = null;
        _grabbedRigidbody = null;
        _anchorTransform  = null;
        _anchorKinematic  = null;
        _anchorVelocity   = Vector3.zero;
        _isGrabbing       = false;
    }

    IEnumerator RestoreCollisionDeferred(List<(Collider a, Collider b)> pairs, int frames)
    {
        for (int i = 0; i < frames; i++)
            yield return new WaitForFixedUpdate();
        foreach ((Collider a, Collider b) in pairs)
            if (a != null && b != null)
                Physics.IgnoreCollision(a, b, false);
    }

    void TryAttach()
    {
        if (_rootRigidbody == null) return;

        Vector3 tipPos = HandTipWorld();

        Collider[] hits = Physics.OverlapSphere(tipPos, grabRadius, grabMask, QueryTriggerInteraction.Ignore);

        float    bestSq  = float.MaxValue;
        Collider bestCol = null;
        Vector3  bestPt  = Vector3.zero;

        foreach (Collider col in hits)
        {
            if (IsOwnBody(col)) continue;
            Vector3 pt = ClosestPointSafe(col, tipPos);
            float   sq = (pt - tipPos).sqrMagnitude;
            if (sq < bestSq) { bestSq = sq; bestCol = col; bestPt = pt; }
        }

        if (bestCol != null) Attach(bestCol, bestPt);
    }

    void Attach(Collider col, Vector3 worldPoint)
    {
        _grabWorldPoint = worldPoint;
        _isGrabbing     = true;

        Rigidbody hitRb = col.attachedRigidbody;

        if (hitRb != null && !hitRb.isKinematic)
            AttachDynamic(hitRb, col, worldPoint);
        else if (hitRb != null)
            AttachKinematic(hitRb, col, worldPoint);
        else
            AttachStatic(col, worldPoint);
    }

    // SpringJoint on the grabbed object, connected to the root so it follows movement with no lag
    void AttachDynamic(Rigidbody hitRb, Collider col, Vector3 worldPoint)
    {
        _grabbedRigidbody = hitRb;

        Vector3 comOffset   = worldPoint - hitRb.worldCenterOfMass;
        _grabLocalOnDynamic = hitRb.transform.InverseTransformVector(comOffset);

        _ignoredPairs.Clear();
        Collider[] objCols = hitRb.GetComponentsInChildren<Collider>(true);
        foreach (Collider ac in armColliders)
            foreach (Collider oc in objCols)
                if (ac != null && oc != null)
                {
                    Physics.IgnoreCollision(ac, oc, true);
                    _ignoredPairs.Add((ac, oc));
                }

        _holdJoint = hitRb.gameObject.AddComponent<SpringJoint>();
        _holdJoint.autoConfigureConnectedAnchor = false;
        _holdJoint.connectedBody   = _rootRigidbody;
        _holdJoint.anchor          = hitRb.transform.InverseTransformPoint(worldPoint);
        _holdJoint.connectedAnchor = _rootRigidbody.transform.InverseTransformPoint(HandTipWorld());
        _holdJoint.spring          = holdSpring;
        _holdJoint.damper          = holdDamper;
        _holdJoint.minDistance     = 0f;
        _holdJoint.maxDistance     = 0f;
        _holdJoint.tolerance       = 0.001f;
        _holdJoint.enableCollision = false;

        _grabbedObject = col.GetComponentInParent<GrabbableObject>();
        _grabbedObject?.OnGrabbed();
    }

    // kinematic surface — SpringJoint on root, player is pulled toward the surface
    void AttachKinematic(Rigidbody hitRb, Collider col, Vector3 worldPoint)
    {
        _anchorTransform  = hitRb.transform;
        _anchorLocalPoint = hitRb.transform.InverseTransformPoint(worldPoint);
        _anchorPrevWorld  = worldPoint;
        _anchorVelocity   = Vector3.zero;
        _anchorKinematic  = col.GetComponentInParent<KinematicObstacle>();

        _climbJoint = _rootRigidbody.gameObject.AddComponent<SpringJoint>();
        _climbJoint.autoConfigureConnectedAnchor = false;
        _climbJoint.connectedBody   = hitRb;
        _climbJoint.spring          = climbSpring;
        _climbJoint.damper          = climbDamper;
        _climbJoint.tolerance       = climbTolerance;
        _climbJoint.minDistance     = 0f;
        _climbJoint.maxDistance     = climbMaxDistance;
        _climbJoint.enableCollision = true;

        _climbJoint.anchor          = _rootRigidbody.transform.InverseTransformPoint(HandTipWorld());
        _climbJoint.connectedAnchor = hitRb.transform.InverseTransformPoint(worldPoint);

        Vector3 av = _rootRigidbody.angularVelocity;
        _rootRigidbody.angularVelocity = new Vector3(av.x * 0.3f, av.y * 0.5f, av.z * 0.3f);
    }

    // static collider — SpringJoint on root, world-space connectedAnchor updated each tick
    void AttachStatic(Collider col, Vector3 worldPoint)
    {
        _anchorTransform  = col.transform;
        _anchorLocalPoint = col.transform.InverseTransformPoint(worldPoint);
        _anchorPrevWorld  = worldPoint;
        _anchorVelocity   = Vector3.zero;
        _anchorKinematic  = col.GetComponentInParent<KinematicObstacle>();

        _climbJoint = _rootRigidbody.gameObject.AddComponent<SpringJoint>();
        _climbJoint.autoConfigureConnectedAnchor = false;
        _climbJoint.connectedBody   = null;
        _climbJoint.connectedAnchor = worldPoint;
        _climbJoint.spring          = climbSpring;
        _climbJoint.damper          = climbDamper;
        _climbJoint.tolerance       = climbTolerance;
        _climbJoint.minDistance     = 0f;
        _climbJoint.maxDistance     = climbMaxDistance;
        _climbJoint.enableCollision = true;

        _climbJoint.anchor = _rootRigidbody.transform.InverseTransformPoint(HandTipWorld());

        Vector3 av = _rootRigidbody.angularVelocity;
        _rootRigidbody.angularVelocity = new Vector3(av.x * 0.3f, av.y * 0.5f, av.z * 0.3f);
    }

    void ApplyHoldForces()
    {
        if (_rootRigidbody == null) return;

        // keeps the grabbed object close to the hand tip each tick
        if (_grabbedRigidbody != null)
        {
            Vector3 grabWorld = _grabbedRigidbody.worldCenterOfMass
                              + _grabbedRigidbody.transform.TransformVector(_grabLocalOnDynamic);
            _grabWorldPoint = grabWorld;

            if (shoulderPivot != null && Vector3.Distance(shoulderPivot.position, grabWorld) > maxArmReach)
            {
                Release();
                return;
            }

            if (_holdJoint != null)
                _holdJoint.connectedAnchor = _rootRigidbody.transform.InverseTransformPoint(HandTipWorld());

            // partial gravity compensation so light objects feel lifted
            float mass            = _grabbedRigidbody.mass;
            float compensateFrac  = Mathf.Clamp01(1f - (mass / maxLiftableMass));
            float compensateForce = mass * -Physics.gravity.y * compensateFrac;
            _grabbedRigidbody.AddForce(Vector3.up * compensateForce, ForceMode.Force);

            float angularBleed = Mathf.Lerp(0.70f, 0.96f, Mathf.Clamp01(mass / maxLiftableMass));
            _grabbedRigidbody.angularVelocity *= angularBleed;
        }

        if (_anchorTransform != null && _climbJoint != null)
        {
            Vector3 currentWorld = _anchorTransform.TransformPoint(_anchorLocalPoint);

            if (shoulderPivot != null && Vector3.Distance(shoulderPivot.position, currentWorld) > maxArmReach)
            {
                Release();
                return;
            }

            _anchorVelocity = _anchorKinematic != null
                ? _anchorKinematic.GetVelocityAtPoint(currentWorld)
                : (currentWorld - _anchorPrevWorld) / Time.fixedDeltaTime;

            _anchorPrevWorld = currentWorld;
            _grabWorldPoint  = currentWorld;

            _climbJoint.anchor = _rootRigidbody.transform.InverseTransformPoint(HandTipWorld());

            if (_climbJoint.connectedBody == null)
                _climbJoint.connectedAnchor = currentWorld;

            InjectDragVelocity(_anchorVelocity);
        }

        // pull-up force while airborne and holding a static/kinematic surface
        bool grabAboveBody    = _grabWorldPoint.y > _rootRigidbody.position.y + pullUpHeightOffset;
        bool isHoldingDynamic = _grabbedRigidbody != null;
        if (!_isGrounded && grabAboveBody && !isHoldingDynamic)
            _rootRigidbody.AddForce(Vector3.up * (pullUpForce / _activeHandCount));
    }

    // drags the player along when holding a moving surface
    void InjectDragVelocity(Vector3 sourceVelocity)
    {
        if (_rootRigidbody == null || sourceVelocity.sqrMagnitude < 0.04f) return;

        Vector3 target = sourceVelocity * continuousDragFraction;

        Vector3 hTarget = new Vector3(target.x, 0f, target.z);
        if (hTarget.magnitude > maxDragSpeed)
            hTarget = hTarget.normalized * maxDragSpeed;

        // vertical drag is capped — objects shouldn't carry the player straight up
        const float maxUpDrag = 1.5f;
        float vTarget = Mathf.Clamp(target.y, -maxDragSpeed, maxUpDrag);

        ApplyDragTo(_rootRigidbody, new Vector3(hTarget.x, vTarget, hTarget.z));
    }

    void ApplyDragTo(Rigidbody rb, Vector3 target)
    {
        if (rb == null) return;

        // only drag in directions the object is moving faster than the player
        Vector3 current = rb.linearVelocity;

        float cx = ApplyDragAxis(current.x, target.x);
        float cy = ApplyDragAxis(current.y, target.y);
        float cz = ApplyDragAxis(current.z, target.z);

        Vector3 clamped = new Vector3(cx, cy, cz);
        if (clamped.sqrMagnitude > 0.001f)
            rb.AddForce(clamped, ForceMode.VelocityChange);
    }

    static float ApplyDragAxis(float current, float targetVal)
    {
        if (targetVal > 0f && current < targetVal) return targetVal - current;
        if (targetVal < 0f && current > targetVal) return targetVal - current;
        return 0f;
    }

    // falls back to AABB for concave MeshColliders that don't support ClosestPoint
    static Vector3 ClosestPointSafe(Collider col, Vector3 point)
    {
        bool isConcaveMesh = col is MeshCollider mc && !mc.convex;
        if (isConcaveMesh)
            return col.bounds.ClosestPoint(point);

        return col.ClosestPoint(point);
    }

    Vector3 HandTipWorld() =>
        handTip        != null ? handTip.position :
        handRigidbody  != null ? handRigidbody.position :
        _rootRigidbody.position;

    bool IsOwnBody(Collider col)
    {
        if (_selfRoot == null) return false;
        Transform t = col.transform;
        while (t != null) { if (t == _selfRoot) return true; t = t.parent; }
        return false;
    }
}
