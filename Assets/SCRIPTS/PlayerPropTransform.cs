using Unity.Cinemachine;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerPropTransform : NetworkBehaviour
{
    private InputSystem_Actions inputActions;
    private PlayerData playerData;

    [SerializeField] private GameObject player;
    [SerializeField] private Transform propParent;
    [SerializeField] private GameObject characterModel;
    [SerializeField] private CinemachineCamera playerFPPCamera;
    [SerializeField] private CinemachineCamera playerTPPCamera;
    [SerializeField] private Camera mainCamera;

    private GameObject propModel;
    private CharacterController playerController;
    private int fppLayer;
    private int tppLayer;

    private float defaultHeight;
    private float defaultRadius;
    private Vector3 defaultCenter;

    private void Awake()
    {
        inputActions = new InputSystem_Actions();


        fppLayer = LayerMask.NameToLayer("FPPplayer");
        tppLayer = LayerMask.NameToLayer("TPPplayer");
    }
    public override void OnNetworkSpawn()
    {
        playerData = player.GetComponent<PlayerData>();

        playerData.CurrentPropId.OnValueChanged += OnPropChanged;
        playerData.IsProp.OnValueChanged += OnPropStateChanged;

        if (IsOwner)
        {
            inputActions.Enable();
            EnableFPPCamera(true);

            playerController = player.GetComponent<CharacterController>();
            defaultHeight = playerController.height;
            defaultRadius = playerController.radius;
            defaultCenter = playerController.center;
        }
    }
    public override void OnNetworkDespawn()
    {
        if (playerData != null)
        {
            playerData.CurrentPropId.OnValueChanged -= OnPropChanged;
            playerData.IsProp.OnValueChanged -= OnPropStateChanged;
        }

        if (IsOwner)
            inputActions.Disable();
    }
    private void Update()
    {
        if (!IsOwner) return;

        if (Keyboard.current.bKey.wasPressedThisFrame && playerData.CurrentPropId.Value >= 0)
        {
            Debug.Log("B key pressed");
            ToggleCharacterPropServerRpc();
        }

        if (inputActions.Player.Interact.WasPressedThisFrame())
        {
            Debug.Log("E key pressed");
            Ray propRay = new (mainCamera.transform.position, mainCamera.transform.forward);
            if (Physics.Raycast(propRay, out RaycastHit propHit, 15f))
            {
                Debug.DrawRay(propRay.origin, propRay.direction * propHit.distance, Color.green);
                Debug.Log("Hit: " + propHit.collider.name);

                GameObject newProp = propHit.collider.gameObject;
                if (newProp.layer == LayerMask.NameToLayer("Props"))
                {
                    Debug.Log("Prop hit: " + newProp.name);
                    PropObject propDetail = propHit.collider.gameObject.GetComponent<PropObject>();

                    TransformToPropServerRpc(propDetail.propID);
                    EnableTPPCamera(true);
                }
            }
            else
            {
                Debug.DrawRay(propRay.origin, propRay.direction * propHit.distance, Color.red);
            }
        }
        if (Keyboard.current.vKey.wasPressedThisFrame)
        {
            if (playerFPPCamera.enabled)
                EnableTPPCamera(true);
            else
                EnableFPPCamera(true);
        }
    }
    [Rpc(SendTo.Server)] private void TransformToPropServerRpc(int propId)
    {
        Debug.Log("Server RPC");
        playerData.CurrentPropId.Value = propId;
        playerData.IsProp.Value = true;
    }
    [Rpc(SendTo.Server)] private void ToggleCharacterPropServerRpc()
    {
        Debug.Log("Server RPC");
        playerData.IsProp.Value = !playerData.IsProp.Value;
    }
    private void OnPropChanged(int oldValue, int newValue)
    {
        Debug.Log("Prop Changed: " + newValue);
        if (newValue == -1)
            return;

        if (propModel != null)
            Destroy(propModel);

        PropObject prop = PropDatabase.Instance.props[newValue];
        propModel = Instantiate(prop.propPrefab, propParent);
        propModel.transform.localPosition = Vector3.zero;
        propModel.transform.localRotation = Quaternion.identity;
        propModel.transform.localScale = Vector3.one;
        UpdateCharacterController(prop);
    }
    private void OnPropStateChanged(bool oldValue, bool newValue)
    {
        Debug.Log("IsProp = " + newValue);
        if (newValue)
            TransformCharacterToProp();
        else
            TransformPropToCharacter();
    }
    private void TransformPropToCharacter()
    {
        characterModel.SetActive(true);
        propParent.gameObject.SetActive(false);

        if (propModel != null)
        {
            Destroy(propModel);
            propModel = null;
        }

        if (IsOwner)
        {
            playerController.height = defaultHeight;
            playerController.radius = defaultRadius;
            playerController.center = defaultCenter;
        }
    }
    private void TransformCharacterToProp()
    {
        characterModel.SetActive(false);
        propParent.gameObject.SetActive(true);
    }
    private void UpdateCharacterController(PropObject propDetails)
    {
        if (!IsOwner) return;

        playerController.height = propDetails.controllerHeight;
        playerController.radius = propDetails.controllerWidth;
        playerController.center = propDetails.controllerCentre;
    }
    public void EnableFPPCamera(bool value)
    {
        playerFPPCamera.enabled = value;
        playerTPPCamera.enabled = !value;
        foreach (Transform child in characterModel.GetComponentsInChildren<Transform>(true))
        {
            child.gameObject.layer = fppLayer;
        }
    }
    public void EnableTPPCamera(bool value)
    {
        playerTPPCamera.enabled = value;
        playerFPPCamera.enabled = !value;
        foreach (Transform child in characterModel.GetComponentsInChildren<Transform>(true))
        {
            child.gameObject.layer = tppLayer;
        }
    }
}
