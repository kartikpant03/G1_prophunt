using Unity.Cinemachine;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerPropTransform : NetworkBehaviour
{
    private InputSystem_Actions inputActions;
    private PlayerData playerData;
    private CharacterController playerController;

    [SerializeField] private GameObject player;
    [SerializeField] private Transform propParent;
    [SerializeField] private PlayerCharacter playerCharacter;
    [SerializeField] private CinemachineCamera playerFPPCamera;
    [SerializeField] private CinemachineCamera playerTPPCamera;
    [SerializeField] private Camera mainCamera;

    private GameObject propModel;
    private int builtPropId = -1;

    private const float InteractDistance = 15f;  
    private int fppLayer;
    private int tppLayer;
    private int propsLayer;
    private int currentViewLayer = -1;

    private float defaultHeight;
    private float defaultRadius;
    private Vector3 defaultCenter;

    private void Awake()
    {
        inputActions = new InputSystem_Actions();

        fppLayer = LayerMask.NameToLayer("FPPplayer");
        tppLayer = LayerMask.NameToLayer("TPPplayer");
        propsLayer = LayerMask.NameToLayer("Props");

        if (fppLayer < 0 || tppLayer < 0 || propsLayer < 0)
            Debug.LogError("PlayerPropTransform: layer 'FPPplayer', 'TPPplayer' or 'Props' is missing.", this);

        if (playerCharacter == null && player != null)
            playerCharacter = player.GetComponentInChildren<PlayerCharacter>(true);
    }
    public override void OnNetworkSpawn()
    {
        playerData = player.GetComponent<PlayerData>();
        if (playerData == null)
        {
            Debug.LogError("PlayerPropTransform: no PlayerData on the player object.", this);
            return;
        }

        playerData.CurrentPropId.OnValueChanged += OnPropChanged;
        playerData.IsProp.OnValueChanged += OnPropStateChanged;

        if (playerCharacter != null)
            playerCharacter.CharacterSpawned += OnCharacterSpawned;
        
        propParent.gameObject.SetActive(true);

        if (IsOwner)
        {
            inputActions.Enable();

            playerController = player.GetComponent<CharacterController>();
            if (playerController != null)
            {
                defaultHeight = playerController.height;
                defaultRadius = playerController.radius;
                defaultCenter = playerController.center;
            }
            SetFirstPerson(true);
        }
        ApplyState();
    }
    public override void OnNetworkDespawn()
    {
        if (playerData != null)
        {
            playerData.CurrentPropId.OnValueChanged -= OnPropChanged;
            playerData.IsProp.OnValueChanged -= OnPropStateChanged;
        }

        if (playerCharacter != null)
            playerCharacter.CharacterSpawned -= OnCharacterSpawned;

        if (IsOwner)
            inputActions.Disable();
    }
    private void Update()
    {
        if (!IsOwner || playerData == null) return;
        if (Cursor.lockState != CursorLockMode.Locked) return;

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.bKey.wasPressedThisFrame)
                ToggleCharacterPropServerRpc();

            if (keyboard.vKey.wasPressedThisFrame)
                SetFirstPerson(!playerFPPCamera.enabled);
        }
        if (inputActions.Player.Interact.WasPressedThisFrame())
            TransformIntoProp();
    }
    private void TransformIntoProp()
    {
        Ray ray = new(mainCamera.transform.position, mainCamera.transform.forward);
        RaycastHit[] hits = Physics.RaycastAll(ray, InteractDistance, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider.transform.IsChildOf(player.transform))
                continue;   // our own body or prop

            if (hit.collider.gameObject.layer != propsLayer)
                return;

            PropObject propObject = hit.collider.GetComponentInParent<PropObject>();
            if (propObject == null)
            {
                Debug.LogWarning("Hit an object on the Props layer without a PropObject: " + hit.collider.name);
                return;
            }

            TransformToPropServerRpc(propObject.propID);
            return;
        }
    }
    [Rpc(SendTo.Server)] private void TransformToPropServerRpc(int propId)
    {
        if (!TryGetProp(propId, out _))
            return;

        if (playerData.IsProp.Value && playerData.CurrentPropId.Value == propId)
            return;

        playerData.CurrentPropId.Value = propId;
        playerData.IsProp.Value = true;
    }
    [Rpc(SendTo.Server)] private void ToggleCharacterPropServerRpc()
    {
        if (!TryGetProp(playerData.CurrentPropId.Value, out _))
            return;

        playerData.IsProp.Value = !playerData.IsProp.Value;
    }
    private void OnPropChanged(int oldValue, int newValue)
    {
        ApplyState();
    }
    private void OnPropStateChanged(bool oldValue, bool newValue)
    {
        ApplyState();

        if (IsOwner && newValue)
            SetFirstPerson(false);
    }
    private void OnCharacterSpawned(GameObject character)
    {
        ApplyCharacterVisibility();
    }
    private void ApplyState()
    {
        if (playerData == null) return;

        ApplyCharacterVisibility();
        RebuildPropIfNeeded();
    }
    private bool WantsProp(out PropObject prop)
    {
        prop = null;
        return playerData.IsProp.Value && TryGetProp(playerData.CurrentPropId.Value, out prop);
    }
    private void ApplyCharacterVisibility()
    {
        if (playerData == null || playerCharacter == null) return;

        GameObject character = playerCharacter.CurrentCharacter;
        if (character != null)
            character.SetActive(!WantsProp(out _));
    }
    private void RebuildPropIfNeeded()
    {
        bool wantsProp = WantsProp(out PropObject prop);
        int desiredId = wantsProp ? prop.propID : -1;

        if (desiredId == builtPropId)
            return;     // already showing the right thing

        if (propModel != null)
        {
            propModel.SetActive(false);   // Destroy() only happens at end of frame
            Destroy(propModel);
            propModel = null;
        }

        builtPropId = desiredId;

        if (wantsProp)
            propModel = BuildPropClone(prop);

        if (IsOwner)
            UpdateCharacterController(wantsProp ? prop : null);
    }
    private GameObject BuildPropClone(PropObject prop)
    {
        GameObject source = prop.propPrefab != null ? prop.propPrefab : prop.gameObject;
        Vector3 worldScale = source.transform.lossyScale;

        GameObject clone = Instantiate(source, propParent);
        clone.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        clone.transform.localScale = worldScale;

        // The clone is only a visual: no physics, and it must not look like a world prop
        foreach (Collider col in clone.GetComponentsInChildren<Collider>(true))
            col.enabled = false;

        foreach (Rigidbody rb in clone.GetComponentsInChildren<Rigidbody>(true))
        {
            rb.isKinematic = true;
            rb.detectCollisions = false;
        }

        foreach (PropObject leftover in clone.GetComponentsInChildren<PropObject>(true))
            Destroy(leftover);

        SetLayerRecursive(clone, GetPropVisualLayer());
        return clone;
    }
    private int GetPropVisualLayer()
    {
        return IsOwner && currentViewLayer >= 0 ? currentViewLayer : 0;
    }

    private void UpdateCharacterController(PropObject propDetails)
    {
        if (!IsOwner || playerController == null) return;

        if (propDetails == null)
        {
            playerController.height = defaultHeight;
            playerController.radius = defaultRadius;
            playerController.center = defaultCenter;
            return;
        }

        if (propDetails.controllerHeight <= 0f || propDetails.controllerWidth <= 0f)
        {
            Debug.LogWarning($"Prop {propDetails.name} has no controller size set. Controller was not resized.", propDetails);
            return;
        }

        playerController.height = propDetails.controllerHeight;
        playerController.radius = Mathf.Min(propDetails.controllerWidth, propDetails.controllerHeight) * 0.5f;
        playerController.center = propDetails.controllerCentre;
    }
    public void SetFirstPerson(bool firstPerson)
    {
        playerFPPCamera.enabled = firstPerson;
        playerTPPCamera.enabled = !firstPerson;

        currentViewLayer = firstPerson ? fppLayer : tppLayer;
        if (currentViewLayer < 0) return;

        if (playerCharacter != null)
            playerCharacter.SetCharacterLayer(currentViewLayer);

        if (propModel != null)
            SetLayerRecursive(propModel, currentViewLayer);
    }
    private static bool TryGetProp(int propId, out PropObject prop)
    {
        prop = null;
        if (propId < 0 || PropDatabase.Instance == null || PropDatabase.Instance.props == null)
            return false;

        foreach (PropObject candidate in PropDatabase.Instance.props)
        {
            if (candidate != null && candidate.propID == propId)
            {
                prop = candidate;
                return true;
            }
        }
        return false;
    }
    private static void SetLayerRecursive(GameObject root, int layer)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            t.gameObject.layer = layer;
    }
}
