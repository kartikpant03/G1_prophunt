using System;
using Unity.Netcode;
using UnityEngine;

public class GameManager : NetworkBehaviour
{
    public static GameManager Instance { get; private set; }
    public enum MatchState
    {
        Warmup,
        Countdown,
        InGame,
        Finished
    }

    [Header("Settings")]
    [SerializeField] private int minPlayersToStart = 1;
    [SerializeField] private float countdownDuration = 10f;
    [SerializeField] private float lockCountdownAt = 3f;
    [NonSerialized] public NetworkVariable<MatchState> currentState = new(MatchState.Warmup);
    private NetworkVariable<float> countdownTimer = new(10f);
    public NetworkList<PlayerReadyData> playerReadyList;

    public bool IsInitialized { get; private set; }
    private bool countdownStarted;
    private bool InLobbyPhase => currentState.Value == MatchState.Warmup || currentState.Value == MatchState.Countdown;
    public bool CanToggleReady => currentState.Value == MatchState.Warmup ||
                                  (currentState.Value == MatchState.Countdown && countdownTimer.Value > lockCountdownAt);

    private void Awake()
    {
        Instance = this;
        IsInitialized = false;
        playerReadyList = new NetworkList<PlayerReadyData>();
    }
    public override void OnDestroy()
    {
        if (Instance == this)
            Instance = null;

        base.OnDestroy();
    }
    public override void OnNetworkSpawn()
    {
        if (IsServer)
            NetworkManager.Singleton.OnClientDisconnectCallback += OnClientDisconnected;

        IsInitialized = true;
    }
    public override void OnNetworkDespawn()
    {
        if (IsServer)
            NetworkManager.Singleton.OnClientDisconnectCallback -= OnClientDisconnected;

        IsInitialized = false;
    }
    private void Update()
    {
        if (!IsServer || !IsSpawned) return;
        if (currentState.Value != MatchState.Countdown) return;

        countdownTimer.Value -= Time.deltaTime;
        if (countdownTimer.Value <= 0f)
            StartMatch();
    }

    private void OnClientDisconnected(ulong clientId)
    {
        for (int i = 0; i < playerReadyList.Count; i++) 
            if (playerReadyList[i].clientId == clientId)
            {
                playerReadyList.RemoveAt(i);
                break;
            }
        if (InLobbyPhase)
            CheckAllPlayersReady();
    }
    public void AddPlayerData(ulong clientId, string newName)
    {
        if (!IsServer) return;

        foreach (var player in playerReadyList)
            if (player.clientId == clientId)
                return;

        playerReadyList.Add(new PlayerReadyData
        {
            playerName = newName,
            clientId = clientId,
            isReady = false
        });

        if (InLobbyPhase)
            CheckAllPlayersReady();
    }
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)] 
    public void ToggleReadyServerRpc(RpcParams rpcParams = default)
    {
        if (!CanToggleReady) return;

        ulong senderId = rpcParams.Receive.SenderClientId;

        for (int i = 0; i < playerReadyList.Count; i++)
            if (playerReadyList[i].clientId == senderId)
            {
                PlayerReadyData data = playerReadyList[i];
                data.isReady = !data.isReady;
                playerReadyList[i] = data;

                break;
            }
        
        CheckAllPlayersReady();
    }
    private void CheckAllPlayersReady()
    {
        if (playerReadyList.Count < minPlayersToStart)
        {
            StopCountdown();
            return;
        }
        foreach (var player in playerReadyList)
        {
            if (player.isReady == false)
            {
                StopCountdown();
                return;
            }
        }
        StartCountdown();    
    }
    private void StartCountdown()
    {
        if (countdownStarted) return;

        countdownStarted = true;
        currentState.Value = MatchState.Countdown;
        countdownTimer.Value = countdownDuration;
    }
    private void StopCountdown()
    {
        if (!countdownStarted) return;

        countdownStarted = false;
        currentState.Value = MatchState.Warmup;
        countdownTimer.Value = countdownDuration;
    }
    private void StartMatch()
    {
        countdownStarted = false;
        currentState.Value = MatchState.InGame;
        Debug.Log("MATCH STARTED");

        AssignHunters();
        AssignHiders();
        
    }
    private void AssignHunters()
    {
        
    }
    private void AssignHiders()
    {
        
    }
    public void ResetLobby()
    {
        if (!IsServer) return;

        for (int i = 0; i < playerReadyList.Count; i++)
        {
            PlayerReadyData data = playerReadyList[i];
            data.isReady = false;
            playerReadyList[i] = data;
        }

        countdownStarted = false;
        currentState.Value = MatchState.Warmup;
        countdownTimer.Value = countdownDuration;
    }
    public MatchState GetMatchState()
    {
        return currentState.Value;
    }
    public float GetCountdown()
    {
        return countdownTimer.Value;
    }
}
