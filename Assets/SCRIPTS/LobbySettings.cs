using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Lobbies;
using Unity.Services.Lobbies.Models;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

public class LobbySettings : MonoBehaviour
{
    public static LobbySettings Instance { get; private set; }
    private const string Relay_JoinCode_Key = "RelayJoinCode";
    private const string IdleVoiceRoomName = "Lobby";
    private const float HeartbeatInterval = 15f;
    private const float LobbyListInterval = 2f;
    private const int MaxLobbyNameLength = 64;

    public event EventHandler CreateLobbyFailed;
    public event EventHandler QuickJoinLobbyFailed;
    public event EventHandler JoinLobbyCodeFailed;
    public event EventHandler LeaveLobbyFailed;

    public event EventHandler<LobbyListChangedEventArgs> LobbyListChanged;
    public class LobbyListChangedEventArgs : EventArgs
    {
        public List<Lobby> lobbyList;
    }

    [SerializeField] private GameObject gameManagerPrefab;

    private float heartBeatTimer;
    private float lobbyListTimer;
    private Lobby joinedLobby;
    private bool isBusy;
    private bool isListing;
    private string activeVoiceRoom;
    public bool CanStartSession => !isBusy && joinedLobby == null;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            enabled = false;
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }
    private void Start()
    {
        heartBeatTimer = 1f;
        lobbyListTimer = 1f;

        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(null);
    }
    private void OnDestroy()
    {
        UnsubscribeDisconnect();

        if (Instance == this)
            Instance = null;
    }

    private void Update()
    {
        if (!ServicesReady())
            return;

        HandleHeartBeat();
        HandleLobbyList();
    }
    public Lobby GetLobby()
    {
        return joinedLobby;
    }
    public bool IsLobbyHost()
    {
        return joinedLobby != null && ServicesReady() && joinedLobby.HostId == AuthenticationService.Instance.PlayerId;
    }
    private static bool ServicesReady()
    {
        return UnityServices.State == ServicesInitializationState.Initialized && AuthenticationService.Instance.IsSignedIn;
    }
    public void HandleHeartBeat()
    {
        if (!IsLobbyHost())
            return;

        heartBeatTimer -= Time.deltaTime;
        if (heartBeatTimer > 0f)
            return;

        heartBeatTimer = HeartbeatInterval;
        SendHeartbeat(joinedLobby.Id);
    }
    private async void SendHeartbeat(string lobbyId)
    {
        try
        {
            await LobbyService.Instance.SendHeartbeatPingAsync(lobbyId);
        }
        catch (Exception e)
        {
            Debug.LogWarning("Lobby heartbeat failed: " + e.Message);
        }
    }
    private void HandleLobbyList()
    {
        if (joinedLobby != null || isBusy || isListing)
            return;

        if (SceneManager.GetActiveScene().name != SceneLoader.Scene.LobbyScene.ToString())
            return;

        lobbyListTimer -= Time.deltaTime;
        if (lobbyListTimer > 0f)
            return;

        lobbyListTimer = LobbyListInterval;
        ListLobbies();
    }
    private async void ListLobbies()
    {
        isListing = true;
        try
        {
            QueryLobbiesOptions queryLobbiesOptions = new QueryLobbiesOptions()
            {
                Filters = new List<QueryFilter>
                {
                    new QueryFilter(QueryFilter.FieldOptions.AvailableSlots, "0", QueryFilter.OpOptions.GT)
                }
            };
            QueryResponse queryResponse = await LobbyService.Instance.QueryLobbiesAsync(queryLobbiesOptions);

            if (joinedLobby != null)
                return;

            LobbyListChanged?.Invoke(this, new LobbyListChangedEventArgs
            {
                lobbyList = queryResponse.Results
            });
        }
        catch (Exception e)
        {
            Debug.Log(e);
        }
        finally
        {
            isListing = false;
        }
    }
    public async void CreateNewLobby(string lobbyName, bool isPrivate)
    {
        if (isBusy || joinedLobby != null)
            return;

        isBusy = true;
        try
        {
            await ShutdownNetworkAsync();

            int maxPlayers = GetMaxPlayers();

            Allocation allocation = await RelayService.Instance.CreateAllocationAsync(Mathf.Max(1, maxPlayers - 1));
            string relayJoinCode = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);

            joinedLobby = await LobbyService.Instance.CreateLobbyAsync(CleanLobbyName(lobbyName), maxPlayers, new CreateLobbyOptions
            {
                IsPrivate = isPrivate,
                Data = new Dictionary<string, DataObject>
                {
                    { Relay_JoinCode_Key, new DataObject(DataObject.VisibilityOptions.Member, relayJoinCode) }
                }
            });
            heartBeatTimer = HeartbeatInterval;

            SetRelayData(allocation);
            await StartHostSessionAsync();
        }
        catch (Exception e)
        {
            Debug.Log(e);
            await LeaveSessionAsync();
            CreateLobbyFailed?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            isBusy = false;
        }
    }
    public void JoinLobbyByCode(string lobbyCode)
    {
        string code = string.IsNullOrWhiteSpace(lobbyCode) ? string.Empty : lobbyCode.Trim().ToUpperInvariant();

        JoinFlow(() => LobbyService.Instance.JoinLobbyByCodeAsync(code), () => JoinLobbyCodeFailed?.Invoke(this, EventArgs.Empty));
    }

    public void JoinLobbyByID(string lobbyID)
    {
        JoinFlow(() => LobbyService.Instance.JoinLobbyByIdAsync(lobbyID), () => JoinLobbyCodeFailed?.Invoke(this, EventArgs.Empty));
    }

    public void QuickJoinLobby()
    {
        JoinFlow(() => LobbyService.Instance.QuickJoinLobbyAsync(), () => QuickJoinLobbyFailed?.Invoke(this, EventArgs.Empty));
    }

    private async void JoinFlow(Func<Task<Lobby>> joinRequest, Action raiseFailed)
    {
        if (isBusy || joinedLobby != null)
            return;

        isBusy = true;
        try
        {
            await ShutdownNetworkAsync();

            joinedLobby = await joinRequest();

            if (joinedLobby.Data == null || !joinedLobby.Data.TryGetValue(Relay_JoinCode_Key, out DataObject relayCode))
                throw new InvalidOperationException("The lobby has no relay join code.");

            JoinAllocation joinAllocation = await RelayService.Instance.JoinAllocationAsync(relayCode.Value);
            SetRelayData(joinAllocation);

            await StartClientSessionAsync();
        }
        catch (Exception e)
        {
            Debug.Log(e);
            await LeaveSessionAsync();
            raiseFailed?.Invoke();
        }
        finally
        {
            isBusy = false;
        }
    }

    public async void LeaveCurrentLobby()
    {
        if (isBusy)
            return;

        isBusy = true;
        try
        {
            bool lobbyCleanedUp = await LeaveSessionAsync();
            if (!lobbyCleanedUp)
                LeaveLobbyFailed?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            isBusy = false;
        }
    }

    private async void OnClientDisconnected(ulong clientId)
    {
        if (isBusy)
            return;

        isBusy = true;
        try
        {
            Debug.Log("Disconnected from the host.");
            await LeaveSessionAsync();
        }
        finally
        {
            isBusy = false;
        }
    }

    private async Task<bool> LeaveSessionAsync()
    {
        bool lobbyCleanedUp = false;
        bool sceneQueued = false;

        try
        {
            UnsubscribeDisconnect();
            await ShutdownNetworkAsync();

            SceneLoader.Load(SceneLoader.Scene.LobbyScene);
            sceneQueued = true;

            lobbyCleanedUp = await CleanUpServicesAsync();
        }
        catch (Exception e)
        {
            Debug.LogException(e);
        }
        finally
        {
            if (!sceneQueued)
                SceneLoader.Load(SceneLoader.Scene.LobbyScene);

            SceneLoader.SceneLoaderCallback();
        }

        return lobbyCleanedUp;
    }

    private async Task<bool> CleanUpServicesAsync()
    {
        await TryLeaveVoiceAsync();

        Lobby lobby = joinedLobby;
        joinedLobby = null;

        if (lobby == null)
            return true;

        if (!ServicesReady())
            return false;

        string playerId = AuthenticationService.Instance.PlayerId;
        try
        {
            if (lobby.HostId == playerId)
                await LobbyService.Instance.DeleteLobbyAsync(lobby.Id);
            else
                await LobbyService.Instance.RemovePlayerAsync(lobby.Id, playerId);

            return true;
        }
        catch (LobbyServiceException e) when (e.Reason == LobbyExceptionReason.LobbyNotFound)
        {
            return true;
        }
        catch (Exception e)
        {
            Debug.Log(e);
            return false;
        }
    }

    private async Task StartHostSessionAsync()
    {
        await TryJoinVoiceAsync();

        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null)
            throw new InvalidOperationException("There is no NetworkManager in the scene.");

        if (!nm.StartHost())
            throw new InvalidOperationException("NetworkManager.StartHost() failed.");

        SpawnGameManager();
        SceneLoader.LoadNetwork(SceneLoader.Scene.MultiplayerScene);
    }

    private async Task StartClientSessionAsync()
    {
        await TryJoinVoiceAsync();

        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null)
            throw new InvalidOperationException("There is no NetworkManager in the scene.");

        nm.OnClientDisconnectCallback += OnClientDisconnected;

        if (!nm.StartClient())
            throw new InvalidOperationException("NetworkManager.StartClient() failed.");
    }

    private void SpawnGameManager()
    {
        if (GameManager.Instance != null)
            return;

        if (gameManagerPrefab == null || !gameManagerPrefab.TryGetComponent(out NetworkObject prefabNetworkObject))
            throw new InvalidOperationException("LobbySettings: 'Game Manager Prefab' is missing or has no NetworkObject.");

        GameObject gameManager = Instantiate(gameManagerPrefab);
        gameManager.GetComponent<NetworkObject>().Spawn();
    }

    private static async Task ShutdownNetworkAsync()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null)
            return;

        if (nm.IsListening)
            nm.Shutdown();

        while (nm != null && nm.ShutdownInProgress)
            await Task.Yield();
    }

    private void UnsubscribeDisconnect()
    {
        if (NetworkManager.Singleton != null)
            NetworkManager.Singleton.OnClientDisconnectCallback -= OnClientDisconnected;
    }

    private static UnityTransport GetTransport()
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.TryGetComponent(out UnityTransport transport))
            throw new InvalidOperationException("The NetworkManager has no UnityTransport.");

        return transport;
    }

    private static void SetRelayData(Allocation allocation)
    {
        GetTransport().SetRelayServerData(AllocationUtils.ToRelayServerData(allocation, "dtls"));
    }

    private static void SetRelayData(JoinAllocation joinAllocation)
    {
        GetTransport().SetRelayServerData(AllocationUtils.ToRelayServerData(joinAllocation, "dtls"));
    }

    private async Task TryJoinVoiceAsync()
    {
        if (VivoxChat.Instance == null || joinedLobby == null)
            return;

        string room = joinedLobby.Id;

        try
        {
            await VivoxChat.Instance.JoinVivoxRoom(room);
            VivoxChat.Instance.currentRoomName = room;
            activeVoiceRoom = room;
        }
        catch (Exception e)
        {
            Debug.LogWarning("Voice chat is not available: " + e.Message);
        }
    }

    private async Task TryLeaveVoiceAsync()
    {
        string room = activeVoiceRoom;
        activeVoiceRoom = null;

        if (room == null || VivoxChat.Instance == null)
            return;

        try
        {
            await VivoxChat.Instance.LeaveVivoxRoom(room);
        }
        catch (Exception e)
        {
            Debug.LogWarning("Leaving the voice room failed: " + e.Message);
        }

        VivoxChat.Instance.currentRoomName = IdleVoiceRoomName;
    }

    private static int GetMaxPlayers()
    {
        int max = CreateLobby.Instance != null ? CreateLobby.Instance.maxPlayers : 4;
        return Mathf.Clamp(max, 1, 100);
    }

    private static string CleanLobbyName(string raw)
    {
        string name = string.IsNullOrWhiteSpace(raw) ? "Lobby" : raw.Trim();
        return name.Length > MaxLobbyNameLength ? name.Substring(0, MaxLobbyNameLength) : name;
    }
}