using System;
using System.Collections.Generic;
using TMPro;
using Unity.Services.Lobbies.Models;
using Unity.Services.Vivox;
using UnityEngine;
using UnityEngine.UI;

public class JoinedLobby : MonoBehaviour
{
    public static JoinedLobby Instance { get; private set; }

    [SerializeField] private TextMeshProUGUI lobbyName;
    [SerializeField] private TextMeshProUGUI lobbyCode;
    [SerializeField] private Button leaveLobby;

    [SerializeField] private TMP_Dropdown inputDropdown;
    [SerializeField] private TMP_Dropdown outputDropdown;

    private List<VivoxInputDevice> inputOptions = new();
    private List<VivoxOutputDevice> outputOptions = new();
    private bool deviceEventsSubscribed;

    private static bool VoiceReady =>
        VivoxChat.Instance != null && VivoxChat.Instance.IsVoiceReady;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        gameObject.SetActive(false);

        leaveLobby.onClick.AddListener(OnLeaveClicked);
        inputDropdown.onValueChanged.AddListener(OnInputDeviceSelected);
        outputDropdown.onValueChanged.AddListener(OnOutputDeviceSelected);
    }

    private void OnEnable()
    {
        RefreshLobbyInfo();
        RefreshDevices();
    }
    private void OnDisable()
    {
        UnsubscribeDeviceEvents();
    }

    private void OnDestroy()
    {
        UnsubscribeDeviceEvents();

        if (Instance == this)
            Instance = null;
    }

    private void Update()
    {
        if (!deviceEventsSubscribed)
            RefreshDevices();
    }

    private void RefreshLobbyInfo()
    {
        Lobby lobby = LobbySettings.Instance != null ? LobbySettings.Instance.GetLobby() : null;

        leaveLobby.gameObject.SetActive(lobby != null);
        if (lobby == null)
            return;

        lobbyName.text = "Name : " + lobby.Name;
        lobbyCode.text = "Code : " + (string.IsNullOrEmpty(lobby.LobbyCode) ? "-" : lobby.LobbyCode);
    }

    private void OnLeaveClicked()
    {
        gameObject.SetActive(false);

        if (LobbySettings.Instance != null)
            LobbySettings.Instance.LeaveCurrentLobby();

        if (MainLobby.Instance != null)
            MainLobby.Instance.gameObject.SetActive(true);
    }


    private void RefreshDevices()
    {
        if (!VoiceReady)
            return;

        VivoxService.Instance.AvailableInputDevicesChanged += UpdateInputMicOptions;
        VivoxService.Instance.AvailableOutputDevicesChanged += UpdateOutputSoundOptions;
        deviceEventsSubscribed = true;

        UpdateInputMicOptions();
        UpdateOutputSoundOptions();
    }
    private void UnsubscribeDeviceEvents()
    {
        if (!deviceEventsSubscribed)
            return;

        deviceEventsSubscribed = false;
        VivoxService.Instance.AvailableInputDevicesChanged -= UpdateInputMicOptions;
        VivoxService.Instance.AvailableOutputDevicesChanged -= UpdateOutputSoundOptions;
    }

    private void UpdateInputMicOptions()
    {
        inputOptions = new List<VivoxInputDevice>(VivoxService.Instance.AvailableInputDevices);
        inputDropdown.ClearOptions();
        inputDropdown.AddOptions(inputOptions.ConvertAll(device => device.DeviceName));

        string activeName = VivoxService.Instance.ActiveInputDevice.DeviceName;
        int index = inputOptions.FindIndex(device => device.DeviceName == activeName);
        if (index >= 0)
            inputDropdown.SetValueWithoutNotify(index);
    }
    private void UpdateOutputSoundOptions()
    {
        outputOptions = new List<VivoxOutputDevice>(VivoxService.Instance.AvailableOutputDevices);
        outputDropdown.ClearOptions();
        outputDropdown.AddOptions(outputOptions.ConvertAll(device => device.DeviceName));

        string activeName = VivoxService.Instance.ActiveOutputDevice.DeviceName;
        int index = outputOptions.FindIndex(device => device.DeviceName == activeName);
        if (index >= 0)
            outputDropdown.SetValueWithoutNotify(index);
    }
    private async void OnInputDeviceSelected(int index)
    {
        if (!VoiceReady || index < 0 || index >= inputOptions.Count)
            return;

        try
        {
            await VivoxService.Instance.SetActiveInputDeviceAsync(inputOptions[index]);
        }
        catch (Exception e)
        {
            Debug.LogWarning("Could not change the microphone: " + e.Message);
        }
    }
    private async void OnOutputDeviceSelected(int index)
    {
        if (!VoiceReady || index < 0 || index >= outputOptions.Count)
            return;

        try
        {
            await VivoxService.Instance.SetActiveOutputDeviceAsync(outputOptions[index]);
        }
        catch (Exception e)
        {
            Debug.LogWarning("Could not change the speakers: " + e.Message);
        }
    }
}
