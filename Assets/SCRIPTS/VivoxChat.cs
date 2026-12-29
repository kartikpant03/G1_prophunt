using UnityEngine;
using Unity.Services.Core;
using Unity.Services.Authentication;
using Unity.Services.Vivox;
using System.Threading.Tasks;
using System;
using UnityEngine.InputSystem;

public class VivoxChat : MonoBehaviour
{
    public static VivoxChat Instance { get; private set; }

    private const int MaxInitAttempts = 5;
    private const int InitRetryDelayMs = 3000;
    private const int JoinReadyTimeoutMs = 15000;

    public string currentRoomName;
    public event EventHandler LeftVivoxRoom;
    private Task initTask;
    private bool vivoxInitialized;
    private bool isMuted;
    private bool isTransmitting;
    public bool IsVoiceReady => vivoxInitialized && VivoxService.Instance.IsLoggedIn;
    public bool IsInRoom => IsInChannel(currentRoomName);

    [Header("UI")]
    [SerializeField] private GameObject speakingMic;
    [SerializeField] private GameObject mutedMic;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            enabled = false;
            Destroy(gameObject);
            return;
        }

        Instance = this;
        isMuted = false;
    }

    private void Start()
    {
        SetIcon(speakingMic, false);
        SetIcon(mutedMic, false);

        initTask = InitializeAsync();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void OnApplicationQuit()
    {
        DisableVivoxServices();
    }

    private void Update()
    {
        if (!IsVoiceReady)
            return;

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
            return;

        if (keyboard.mKey.wasPressedThisFrame)
            MuteLocalMic();

        bool inRoom = IsInRoom;

        if (isTransmitting && (!keyboard.tKey.isPressed || !inRoom))
            StopTransmitting();
        else if (!isTransmitting && inRoom && !isMuted && keyboard.tKey.wasPressedThisFrame)
            StartTransmitting();
    }

    // ---------------- Startup (Unity Services + Vivox) ----------------

    private async Task InitializeAsync()
    {
        for (int attempt = 1; attempt <= MaxInitAttempts; attempt++)
        {
            try
            {
                await StartUnityAuthenticationServices();
                await StartVivoxServices();
                return;
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Online/voice services failed to start (attempt {attempt}/{MaxInitAttempts}): {e.Message}");

                if (attempt < MaxInitAttempts)
                {
                    try { await Task.Delay(InitRetryDelayMs, destroyCancellationToken); }
                    catch (OperationCanceledException) { return; }
                }
            }
        }

        Debug.LogError("Online/voice services could not be started. Creating or joining lobbies will fail until they can.");
    }

    private static async Task StartUnityAuthenticationServices()
    {
        if (UnityServices.State == ServicesInitializationState.Uninitialized)
        {
            await UnityServices.InitializeAsync();
        }
        else
        {
            while (UnityServices.State == ServicesInitializationState.Initializing)
                await Task.Yield();
        }

        if (!AuthenticationService.Instance.IsSignedIn)
            await AuthenticationService.Instance.SignInAnonymouslyAsync();

        Debug.Log("Logged in as - " + AuthenticationService.Instance.PlayerId);
    }
    private async Task StartVivoxServices()
    {
        if (!vivoxInitialized)
        {
            await VivoxService.Instance.InitializeAsync();
            vivoxInitialized = true;
        }

        if (!VivoxService.Instance.IsLoggedIn)
        {
            await VivoxService.Instance.LoginAsync(new LoginOptions
            {
                DisplayName = AuthenticationService.Instance.PlayerId
            });
        }

        Debug.Log("Started Vivox Services.");
    }

    private async Task<bool> WaitUntilReadyAsync(int timeoutMs)
    {
        if (initTask == null || (initTask.IsCompleted && !IsVoiceReady))
            initTask = InitializeAsync();

        await Task.WhenAny(initTask, Task.Delay(timeoutMs, destroyCancellationToken));
        return IsVoiceReady;
    }

    public async Task JoinVivoxRoom(string roomName)
    {
        if (string.IsNullOrWhiteSpace(roomName))
            throw new ArgumentException("The voice room name is empty.", nameof(roomName));

        if (!await WaitUntilReadyAsync(JoinReadyTimeoutMs))
            throw new InvalidOperationException("Voice chat is not ready (not logged in to Vivox).");

        if (IsInChannel(roomName))
        {
            currentRoomName = roomName;
            return;
        }

        if (VivoxService.Instance.ActiveChannels.Count > 0)
            await VivoxService.Instance.LeaveAllChannelsAsync();

        await VivoxService.Instance.JoinGroupChannelAsync(roomName, ChatCapability.AudioOnly);
        await VivoxService.Instance.SetChannelTransmissionModeAsync(TransmissionMode.None);

        currentRoomName = roomName;
        Debug.Log("Joined voice channel successfully. " + roomName);
    }
    public async Task LeaveVivoxRoom(string roomName)
    {
        StopTransmitting();

        if (!IsInChannel(roomName))
            return;

        await VivoxService.Instance.LeaveChannelAsync(roomName);

        Debug.Log("Left voice channel successfully. " + roomName);
        LeftVivoxRoom?.Invoke(this, EventArgs.Empty);
    }
    private bool IsInChannel(string roomName)
    {
        return !string.IsNullOrEmpty(roomName)
            && IsVoiceReady
            && VivoxService.Instance.ActiveChannels.ContainsKey(roomName);
    }

    private void StartTransmitting()
    {
        isTransmitting = true;
        SetIcon(speakingMic, true);

        FireAndLog(
            VivoxService.Instance.SetChannelTransmissionModeAsync(TransmissionMode.Single, currentRoomName),
            "Start transmitting");
    }
    private void StopTransmitting()
    {
        bool wasTransmitting = isTransmitting;
        isTransmitting = false;
        SetIcon(speakingMic, false);

        if (wasTransmitting && IsInRoom)
        {
            FireAndLog(
                VivoxService.Instance.SetChannelTransmissionModeAsync(TransmissionMode.None),
                "Stop transmitting");
        }
    }
    public void MuteLocalMic()
    {
        if (!IsVoiceReady)
            return;

        if (!isMuted)
        {
            VivoxService.Instance.MuteInputDevice();
            isMuted = true;
            StopTransmitting();
        }
        else
        {
            VivoxService.Instance.UnmuteInputDevice();
            isMuted = false;
        }

        SetIcon(mutedMic, isMuted);
    }

    public void DisableVivoxServices()
    {
        FireAndLog(DisableVivoxServicesAsync(), "Vivox logout");
    }
    public async Task DisableVivoxServicesAsync()
    {
        if (!IsVoiceReady)
            return;

        await VivoxService.Instance.LeaveAllChannelsAsync();
        await VivoxService.Instance.LogoutAsync();

        Debug.Log("Logged out of Vivox.");
    }

    private static void SetIcon(GameObject icon, bool active)
    {
        if (icon != null)
            icon.SetActive(active);
    }

    private static async void FireAndLog(Task task, string what)
    {
        try
        {
            await task;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"{what} failed: {e.Message}");
        }
    }
    [ContextMenu("Toggle Echo Test (hear yourself)")]
    public async void ToggleEchoTest()
    {
        const string EchoChannel = "EchoTest";

        if (!Application.isPlaying || !IsVoiceReady)
        {
            Debug.LogWarning("Echo test: voice is not ready (needs Play Mode and a Vivox login).");
            return;
        }

        try
        {
            if (IsInChannel(EchoChannel))
            {
                await VivoxService.Instance.LeaveChannelAsync(EchoChannel);
                Debug.Log("Echo test stopped.");
                return;
            }

            if (VivoxService.Instance.ActiveChannels.Count > 0)
            {
                Debug.LogWarning("Echo test: leave your lobby voice room first.");
                return;
            }

            await VivoxService.Instance.JoinEchoChannelAsync(EchoChannel, ChatCapability.AudioOnly);
            await VivoxService.Instance.SetChannelTransmissionModeAsync(TransmissionMode.Single, EchoChannel);
            Debug.Log("Echo test started: speak and you will hear yourself.");
        }
        catch (Exception e)
        {
            Debug.LogWarning("Echo test failed: " + e.Message);
        }
    }
}