using Unity.Netcode;
using UnityEngine;

public class CharacterAnimation : NetworkBehaviour
{
    private static readonly int MoveHash = Animator.StringToHash("Move");
    private static readonly int StrafeHash = Animator.StringToHash("Strafe");
    private static readonly int JumpBlendHash = Animator.StringToHash("Jump");
    private static readonly int JumpTriggerHash = Animator.StringToHash("JumpTrigger");

    [Header("Speeds (keep equal to MultiplayerMovement)")]
    [SerializeField] private float walkSpeed = 2f;
    [SerializeField] private float runSpeed = 5f;

    [Header("Ground check (presentation only)")]
    [SerializeField] private Transform groundCheck;
    [SerializeField] private Vector3 groundCheckSize = new Vector3(0.2f, 0.05f, 0.2f);
    [SerializeField] private LayerMask groundMask;

    [Header("Tuning")]
    [Tooltip("Upward speed (m/s) needed after leaving the ground to count as a jump. Your jump launches at about 5.4.")]
    [SerializeField] private float jumpVelocityThreshold = 4f;
    [Tooltip("Anything faster than this in one frame is a teleport (spawn, respawn), not movement.")]
    [SerializeField] private float maxPlausibleSpeed = 40f;
    [SerializeField] private float idleDeadZone = 0.05f;
    [SerializeField] private float moveSmoothing = 15f;
    [SerializeField] private float strafeSmoothing = 10f;

    [Tooltip("The object that moves and turns with the player. Empty = the root NetworkObject.")]
    [SerializeField] private Transform bodyRoot;

    private Animator currentAnimator;
    private bool parametersChecked;
    private bool parametersValid;

    private Vector3 lastPosition;
    private bool wasGrounded = true;
    public Animator animator
    {
        get => currentAnimator;
        set
        {
            currentAnimator = value;
            parametersChecked = false;
            parametersValid = false;
        }
    }

    public override void OnNetworkSpawn()
    {
        if (bodyRoot == null)
            bodyRoot = NetworkObject.transform;

        if (groundCheck == null)
            Debug.LogWarning("CharacterAnimation: groundCheck is not assigned, jump animation will not play.", this);

        lastPosition = bodyRoot.position;
        wasGrounded = CheckGrounded();
    }

    private void LateUpdate()
    {
        if (!IsSpawned || bodyRoot == null) return;

        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        // Velocity from real movement, so it works for the local player and for remote players
        Vector3 position = bodyRoot.position;
        Vector3 worldVelocity = (position - lastPosition) / dt;
        lastPosition = position;

        if (worldVelocity.magnitude > maxPlausibleSpeed)
            worldVelocity = Vector3.zero;   // teleport

        bool groundedNow = CheckGrounded();
        bool jumped = wasGrounded && !groundedNow && worldVelocity.y > jumpVelocityThreshold;
        wasGrounded = groundedNow;

        if (!AnimatorReady()) return;

        // Horizontal velocity relative to the direction the player is facing
        Vector3 flat = new Vector3(worldVelocity.x, 0f, worldVelocity.z);
        Vector3 local = bodyRoot.InverseTransformDirection(flat);

        float blend = ToBlendValue(flat.magnitude);          // 0..2 from total speed
        Vector2 dir = new Vector2(local.x, local.z);
        float maxComp = Mathf.Max(Mathf.Abs(dir.x), Mathf.Abs(dir.y));
        if (maxComp > 0.0001f) dir /= maxComp;               // strongest axis becomes 1

        float moveTarget = dir.y * blend;
        float strafeTarget = dir.x * blend;
        if (moveTarget < 0f)
            strafeTarget = -strafeTarget;

        float currentMove = currentAnimator.GetFloat(MoveHash);
        currentAnimator.SetFloat(MoveHash, Mathf.Lerp(currentMove, moveTarget, dt * moveSmoothing));

        float currentStrafe = currentAnimator.GetFloat(StrafeHash);
        currentAnimator.SetFloat(StrafeHash, Mathf.Lerp(currentStrafe, strafeTarget, dt * strafeSmoothing));

        currentAnimator.SetFloat(JumpBlendHash, (moveTarget + 2f) / 4f);

        if (jumped)
        {
            currentAnimator.ResetTrigger(JumpTriggerHash);
            currentAnimator.SetTrigger(JumpTriggerHash);
        }
    }

    private bool CheckGrounded()
    {
        if (groundCheck == null) return true;

        return Physics.CheckBox(groundCheck.position, groundCheckSize, Quaternion.identity,
            groundMask, QueryTriggerInteraction.Ignore);
    }

    // 0 = idle, 1 = walk speed, 2 = run speed (the values your blend tree expects)
    private float ToBlendValue(float speed)
    {
        float abs = Mathf.Abs(speed);
        if (abs < idleDeadZone) return 0f;

        float walk = Mathf.Max(walkSpeed, 0.01f);
        float value = abs <= walk
            ? abs / walk
            : 1f + (abs - walk) / Mathf.Max(runSpeed - walk, 0.01f);

        return Mathf.Min(value, 2f) * Mathf.Sign(speed);
    }
    private bool AnimatorReady()
    {
        if (currentAnimator == null ||
            !currentAnimator.isActiveAndEnabled ||
            currentAnimator.runtimeAnimatorController == null)
            return false;

        if (!parametersChecked)
        {
            parametersChecked = true;
            parametersValid = HasParameter(MoveHash) && HasParameter(StrafeHash) &&
                              HasParameter(JumpBlendHash) && HasParameter(JumpTriggerHash);

            if (!parametersValid)
                Debug.LogError("CharacterAnimation: the Animator Controller needs the parameters Move, Strafe, Jump (float) and JumpTrigger (trigger).", currentAnimator);
        }

        return parametersValid;
    }
    private bool HasParameter(int hash)
    {
        foreach (AnimatorControllerParameter p in currentAnimator.parameters)
            if (p.nameHash == hash)
                return true;
        return false;
    }
}
