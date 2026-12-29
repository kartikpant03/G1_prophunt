using System;
using Unity.Netcode;
using UnityEngine;

public class PlayerCharacter : NetworkBehaviour
{
    [SerializeField] private GameObject[] characterPrefabs;
    [SerializeField] private Transform characterParent;
    [SerializeField] private CharacterAnimation characterAnimation;
    public event Action<GameObject> CharacterSpawned;
    public GameObject CurrentCharacter => currentCharacter;

    private int requestedLayer = -1;
    private PlayerData playerData;
    private GameObject currentCharacter;
    private const int LobbyLayerIndex = 0;
    private const int MovementLayerIndex = 1;

    public override void OnNetworkSpawn()
    {
        playerData = GetComponentInParent<PlayerData>();
        if (playerData == null)
        {
            Debug.LogError("PlayerCharacter: no PlayerData found on this player or its parents.", this);
            return;
        }

        playerData.CurrentCharacterId.OnValueChanged += OnCharacterChanged;
        ApplyCharacter(playerData.CurrentCharacterId.Value);

        if (IsOwner)
        {
            int selected = PlayerPrefs.GetInt("CurrentCharacter", 0);
            SetCharacterServerRpc(selected);
        }
    }
    public override void OnNetworkDespawn()
    {
        if (playerData != null)
            playerData.CurrentCharacterId.OnValueChanged -= OnCharacterChanged;
    }

    [Rpc(SendTo.Server)] private void SetCharacterServerRpc(int index)
    {
        if (playerData.CurrentCharacterId.Value != -1)
            return;

        if (index < 0 || index >= characterPrefabs.Length)
            index = 0;

        playerData.CurrentCharacterId.Value = index;
    }

    private void OnCharacterChanged(int oldValue, int newValue)
    {
        ApplyCharacter(newValue);
    }
    private void ApplyCharacter(int index)
    {
        if (currentCharacter != null)
        {
            currentCharacter.SetActive(false);
            Destroy(currentCharacter);
            currentCharacter = null;
        }

        if (index < 0)
            return;

        if (index >= characterPrefabs.Length || characterPrefabs[index] == null)
        {
            Debug.LogWarning($"PlayerCharacter: invalid character index {index}.", this);
            return;
        }

        currentCharacter = Instantiate(characterPrefabs[index], characterParent);

        Animator animator = currentCharacter.GetComponentInChildren<Animator>(true);
        if (animator != null)
        {
            animator.SetLayerWeight(LobbyLayerIndex, 0f);
            animator.SetLayerWeight(MovementLayerIndex, 1f);
        }
        else
        {
            Debug.LogWarning("PlayerCharacter: character prefab has no Animator.", currentCharacter);
        }

        if (characterAnimation != null)
            characterAnimation.animator = animator;

        if (requestedLayer >= 0)
            SetLayerRecursive(currentCharacter, requestedLayer);

        CharacterSpawned?.Invoke(currentCharacter);
    }

    public void SetCharacterLayer(int layer)
    {
        requestedLayer = layer;

        if (currentCharacter != null)
            SetLayerRecursive(currentCharacter, layer);
    }

    private static void SetLayerRecursive(GameObject root, int layer)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            t.gameObject.layer = layer;
    }
}
