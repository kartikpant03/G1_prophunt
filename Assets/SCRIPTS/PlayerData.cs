using System;
using System.Collections;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

public struct PlayerReadyData : INetworkSerializable, IEquatable<PlayerReadyData>
{
    public ulong clientId;
    public FixedString32Bytes playerName;
    public bool isReady;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref clientId);
        serializer.SerializeValue(ref playerName);
        serializer.SerializeValue(ref isReady);
    }

    public bool Equals(PlayerReadyData other)
    {
        return clientId == other.clientId && playerName.Equals(other.playerName) && isReady == other.isReady;
    }
}
public class PlayerData : NetworkBehaviour
{
    private const int MaxNameLength = 16;
    private const int MaxNameBytes = 29;

    public TMPro.TextMeshProUGUI nameText;
    public NetworkVariable<FixedString64Bytes> playerName = new ();
    public NetworkVariable<int> CurrentPropId = new(-1);
    public NetworkVariable<int> CurrentCharacterId = new(-1);
    public NetworkVariable<bool> IsProp = new(false);
    public NetworkVariable<float> Health = new(100f);

    public override void OnNetworkSpawn()
    {
        playerName.OnValueChanged += OnPlayerNameChanged;
        UpdateNameText(playerName.Value.ToString());

        if (IsOwner)
            StartCoroutine(SendNameOnReady());
    }
    public override void OnNetworkDespawn()
    {
        playerName.OnValueChanged -= OnPlayerNameChanged;
    }
    private IEnumerator SendNameOnReady()
    {
        while (GameManager.Instance == null || !GameManager.Instance.IsInitialized)
            yield return null;

        string savedName = PlayerPrefs.GetString("PlayerName", "Player");
        SetPlayerNameServerRpc(savedName);
    }
    
    private void OnPlayerNameChanged(FixedString64Bytes oldValue, FixedString64Bytes newValue)
    {
        UpdateNameText(newValue.ToString());
    }
    private void UpdateNameText(string value)
    {
        if (nameText != null)
            nameText.text = value;
    }
    [Rpc(SendTo.Server)] 
    void SetPlayerNameServerRpc(string name)
    {
        string cleanName = FixName(name);

        playerName.Value = cleanName;
        Debug.Log($"Adding Player Data: {OwnerClientId} with Name: {cleanName}");

        if (GameManager.Instance != null)
            GameManager.Instance.AddPlayerData(OwnerClientId, cleanName);
    }
    private static string FixName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "Player";

        raw = raw.Trim();

        if (raw.Length > MaxNameLength)
            raw = raw.Substring(0, MaxNameLength);

        while (System.Text.Encoding.UTF8.GetByteCount(raw) > MaxNameBytes)
            raw = raw.Substring(0, raw.Length - 1);

        return raw;
    }
}
