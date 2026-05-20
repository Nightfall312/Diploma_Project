using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(PlayerInput))]
public class RespawnController : MonoBehaviour
{
    private const float  ClearHoldDuration = 2f;
    private const string ActionRespawn     = "Player/Respawn";
    private const string ActionClearSave   = "Player/ClearSave";

    private InputAction _respawnAction;
    private InputAction _clearSaveAction;
    private float       _clearHoldTimer;

    private void Awake()
    {
        var playerInput = GetComponent<PlayerInput>();
        _respawnAction   = playerInput.actions.FindAction(ActionRespawn);
        _clearSaveAction = playerInput.actions.FindAction(ActionClearSave);
    }

    private void Update()
    {
        HandleRespawn();
        HandleClearSave();
    }

    private void HandleRespawn()
    {
        bool respawnPressed = _respawnAction != null
            ? _respawnAction.WasPressedThisFrame()
            : Keyboard.current.rKey.wasPressedThisFrame;

        if (!respawnPressed) return;

        if (CheckpointManager.Instance == null || !CheckpointManager.Instance.HasCheckpoint)
        {
            Debug.Log("No checkpoint saved yet.");
            return;
        }

        RespawnAtCheckpoint();
    }

    // hold for 2 seconds to wipe the save and reload
    private void HandleClearSave()
    {
        bool clearHeld = _clearSaveAction != null
            ? _clearSaveAction.IsPressed()
            : Keyboard.current.backspaceKey.isPressed;

        if (clearHeld)
        {
            _clearHoldTimer += Time.deltaTime;

            if (_clearHoldTimer >= ClearHoldDuration)
            {
                _clearHoldTimer = 0f;
                CheckpointManager.Instance?.ClearCheckpoint();
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            }
        }
        else
        {
            _clearHoldTimer = 0f;
        }
    }

    // teleports to checkpoint position and snaps to ground
    private void RespawnAtCheckpoint()
    {
        Vector3 saved = CheckpointManager.Instance.CheckpointPosition;

        const float rayHeight = 500f;
        Vector3 origin = new Vector3(saved.x, rayHeight, saved.z);

        Vector3 targetPosition = Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 1000f,
                ~0, QueryTriggerInteraction.Ignore)
            ? hit.point
            : saved;

        var rb         = GetComponent<Rigidbody>();
        var controller = GetComponent<CharacterController>();

        if (controller != null)
        {
            controller.enabled = false;
            transform.position = targetPosition;
            controller.enabled = true;
        }
        else if (rb != null)
        {
            rb.linearVelocity  = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.MovePosition(targetPosition);
        }
        else
        {
            transform.position = targetPosition;
        }
    }
}
