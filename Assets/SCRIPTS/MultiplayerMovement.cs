using Unity.Cinemachine;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public class MultiplayerMovement : NetworkBehaviour
{
    [Header("Player References")]
    [SerializeField] private GameObject player;
    [Tooltip("The Camera under the player. Empty = found automatically.")]
    [SerializeField] private Camera playerCamera;
    [SerializeField] private CinemachineCamera playerFPPCamera;
    [SerializeField] private CinemachineCamera playerTPPCamera;

    [Header("Sensitivity Settings")]
    [SerializeField] private float xSensitivity = 10f;
    [SerializeField] private float ySensitivity = 10f;

    [Header("Movement Settings")]
    [SerializeField] private float runSpeed = 5f;
    [SerializeField] private float walkSpeed = 2f;
    [SerializeField] private float jumpHeight = 1.5f;
    [SerializeField] private float gravity = -9.81f;

    [Header("Ground Check")]
    [SerializeField] private Transform groundCheck;
    [SerializeField] private Vector3 groundCheckSize = new Vector3(0.2f, 0.05f, 0.2f);
    [SerializeField] private LayerMask groundMask;

    public bool IsGrounded => isGrounded;
    public bool IsCursorLocked => isCursorLocked;

    private CharacterController controller;
    private CinemachineInputAxisController camController;
    private InputSystem_Actions inputActions;
    private InputActionReference lookReference;

    private const float FrameRate = 144f;
    private const float MaxPitch = 89f;
    private const float GroundedStickVelocity = -2f;

    private float xRotation;
    private float yRotation;
    private float verticalVelocity;
    private bool isGrounded;
    private bool isCursorLocked;

    private Transform BodyTransform => player != null ? player.transform : transform;

    public override void OnNetworkSpawn()
    {
        controller = GetComponent<CharacterController>();

        if (playerCamera == null)
            playerCamera = GetComponentInChildren<Camera>(true);

        camController = playerTPPCamera != null
            ? playerTPPCamera.GetComponent<CinemachineInputAxisController>()
            : null;

        if (!IsOwner)
        {
            DisableRemoteCameraRig();
            enabled = false;
            return;
        }

        if (groundCheck == null)
            Debug.LogWarning("MultiplayerMovement: groundCheck is not assigned, jumping will not work.", this);

        inputActions = new InputSystem_Actions();

        xRotation = 0f;
        yRotation = BodyTransform.localEulerAngles.y;
        verticalVelocity = 0f;

        SetupTppCameraInput();
        LockCursor();
    }
    public override void OnNetworkDespawn()
    {
        if (IsOwner && inputActions != null)
            UnlockCursor();
    }
    public override void OnDestroy()
    {
        if (lookReference != null)
            Destroy(lookReference);

        inputActions?.Dispose();
        inputActions = null;

        base.OnDestroy();
    }

    private void Update()
    {
        if (!IsSpawned || !IsOwner || controller == null || inputActions == null)
            return;

        HandleMenuToggle();
        if (!isCursorLocked && JoinedLobby.Instance != null && !JoinedLobby.Instance.gameObject.activeSelf)
            SetMenuOpen(false);

        Vector2 moveInput = Vector2.zero;
        if (isCursorLocked)
        {
            moveInput = inputActions.Player.Move.ReadValue<Vector2>();
            ApplyLook(inputActions.Player.Look.ReadValue<Vector2>());
        }

        isGrounded = CheckGroundBox() || controller.isGrounded;

        if (isGrounded && verticalVelocity < 0f)
            verticalVelocity = GroundedStickVelocity;

        if (isCursorLocked && isGrounded && inputActions.Player.Jump.WasPressedThisFrame())
            verticalVelocity = Mathf.Sqrt(2f * jumpHeight * Mathf.Abs(gravity));

        verticalVelocity -= Mathf.Abs(gravity) * Time.deltaTime;

        Vector3 velocity = GetHorizontalVelocity(moveInput);
        velocity.y = verticalVelocity;
        controller.Move(velocity * Time.deltaTime);
    }
    private void OnDrawGizmosSelected()
    {
        if (groundCheck == null)
            return;

        Gizmos.color = isGrounded ? Color.green : Color.red;
        Gizmos.matrix = Matrix4x4.TRS(groundCheck.position, groundCheck.rotation, Vector3.one);
        Gizmos.DrawWireCube(Vector3.zero, groundCheckSize * 2f);
    }
    private Vector3 GetHorizontalVelocity(Vector2 moveInput)
    {
        Transform body = BodyTransform;

        Vector3 direction = body.forward * moveInput.y + body.right * moveInput.x;
        direction.y = 0f;
        direction = Vector3.ClampMagnitude(direction, 1f);

        float speed = inputActions.Player.Sprint.IsPressed() ? walkSpeed : runSpeed;
        return direction * speed;
    }
    private void ApplyLook(Vector2 look)
    {
        float scale = 1f / FrameRate;

        xRotation = Mathf.Clamp(xRotation - look.y * ySensitivity * scale, -MaxPitch, MaxPitch);
        yRotation += look.x * xSensitivity * scale;

        if (playerFPPCamera != null)
            playerFPPCamera.transform.localRotation = Quaternion.Euler(xRotation, 0f, 0f);

        BodyTransform.localRotation = Quaternion.Euler(0f, yRotation, 0f);
    }
    private bool CheckGroundBox()
    {
        if (groundCheck == null) return false;

        return Physics.CheckBox(groundCheck.position, groundCheckSize, groundCheck.rotation,
            groundMask, QueryTriggerInteraction.Ignore);
    }
    private void HandleMenuToggle()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || !keyboard.escapeKey.wasPressedThisFrame)
            return;

        SetMenuOpen(isCursorLocked);
    }
    public void SetMenuOpen(bool open)
    {
        if (open) UnlockCursor();
        else LockCursor();

        if (JoinedLobby.Instance != null)
            JoinedLobby.Instance.gameObject.SetActive(open);
    }
    private void LockCursor()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        isCursorLocked = true;

        inputActions.Enable();
        if (camController != null) camController.enabled = true;
    }
    private void UnlockCursor()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        isCursorLocked = false;

        inputActions.Disable();
        if (camController != null) camController.enabled = false;
    }
    private void SetupTppCameraInput()
    {
        if (camController == null) return;

        camController.PlayerIndex = -1;

        lookReference = InputActionReference.Create(inputActions.Player.Look);
        foreach (var ctrl in camController.Controllers)
        {
            if (ctrl.Name == "Look Orbit Y")
                ctrl.Input.InputAction = lookReference;
        }

        SetSensitivity();
    }
    public void SetSensitivity()
    {
        if (camController == null) return;

        foreach (var controller in camController.Controllers)
            if (controller.Name == "Look Orbit Y")
                controller.Input.Gain = -ySensitivity;
    }
    private void DisableRemoteCameraRig()
    {
        if (playerFPPCamera != null) playerFPPCamera.enabled = false;
        if (playerTPPCamera != null) playerTPPCamera.enabled = false;
        if (camController != null) camController.enabled = false;

        if (playerCamera != null)
        {
            playerCamera.enabled = false;

            AudioListener listener = playerCamera.GetComponent<AudioListener>();
            if (listener != null) listener.enabled = false;

            CinemachineBrain brain = playerCamera.GetComponent<CinemachineBrain>();
            if (brain != null) brain.enabled = false;
        }
    }
}
