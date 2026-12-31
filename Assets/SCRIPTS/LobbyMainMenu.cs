using System.Collections.Generic;
using TMPro;
using Unity.Services.Lobbies.Models;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class MainLobby : MonoBehaviour
{
    public static MainLobby Instance { get; private set; }

    [SerializeField] private int maxFPS = 144;
    [SerializeField] private Button createLobby;
    [SerializeField] private Button quickJoin;
    [SerializeField] private Button joinCode;
    [SerializeField] private TMP_InputField inputCode;
    [SerializeField] private Button exitMainMenu;
    public TMP_InputField clientName;
    [SerializeField] private Transform lobbyContainer;
    [SerializeField] private Transform lobbyTemplate;
    [SerializeField] private TextMeshProUGUI clientNameLobby;

    private bool returningToLobby;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        gameObject.SetActive(false);

        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = maxFPS;

        clientName.onValueChanged.AddListener(UpdatePlayerNamePreview);

        createLobby.onClick.AddListener(() =>
        {
            if (CreateLobby.Instance == null)
                return;
            CreateLobby.Instance.gameObject.SetActive(true);
            gameObject.SetActive(false);
        });

        quickJoin.onClick.AddListener(() =>
        {
            if (!CanStartSession())
                return;
            gameObject.SetActive(false);
            SceneLoader.Load(SceneLoader.Scene.MultiplayerScene);
            LobbySettings.Instance.QuickJoinLobby();
        });

        joinCode.onClick.AddListener(() =>
        {
            string code = inputCode.text.Trim();
            if (code.Length == 0 || !CanStartSession())
                return;
            gameObject.SetActive(false);
            SceneLoader.Load(SceneLoader.Scene.MultiplayerScene);
            LobbySettings.Instance.JoinLobbyByCode(code);
        });

        exitMainMenu.onClick.AddListener(() =>
        {
            gameObject.SetActive(false);
            if (HomeMenu.Instance != null)
                HomeMenu.Instance.gameObject.SetActive(true);
        });
    }
    private void Start()
    {
        LobbySettings.Instance.LobbyListChanged += LobbySettings_LobbyListChanged;
        UpdateLobbyList(new List<Lobby>());
        lobbyTemplate.gameObject.SetActive(false);
    }
    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;

        LobbySettings.Instance.LobbyListChanged -= LobbySettings_LobbyListChanged;
        if (Instance == this)
            Instance = null;
    }
    private static bool CanStartSession()
    {
        return LobbySettings.Instance != null && LobbySettings.Instance.CanStartSession;
    }
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == SceneLoader.Scene.LoadingScene.ToString())
            returningToLobby = true;

        else if (scene.name == SceneLoader.Scene.LobbyScene.ToString() && returningToLobby)
        {
            returningToLobby = false;
            ShowMainMenu();
        }
    }
    private void ShowMainMenu()
    {
        if (HomeMenu.Instance != null) HomeMenu.Instance.gameObject.SetActive(false);
        if (CreateLobby.Instance != null) CreateLobby.Instance.gameObject.SetActive(false);
        if (JoinedLobby.Instance != null) JoinedLobby.Instance.gameObject.SetActive(false);

        gameObject.SetActive(true);
    }
    private void LobbySettings_LobbyListChanged(object sender, LobbySettings.LobbyListChangedEventArgs e)
    {
        UpdateLobbyList(e.lobbyList);
    }
    private void UpdateLobbyList(List<Lobby> lobbyList)
    {
        foreach (Transform child in lobbyContainer)
        {
            if (child == lobbyTemplate) continue;
            Destroy(child.gameObject);
        }
        foreach (Lobby lobby in lobbyList)
        {
            Transform lobbyTransform = Instantiate(lobbyTemplate, lobbyContainer);
            lobbyTransform.gameObject.SetActive(true);
            lobbyTransform.GetComponent<LobbyListJoin>().SetLobby(lobby);
        }
    }
    private void UpdatePlayerNamePreview(string newName)
    {
        clientNameLobby.text = newName;

        PlayerPrefs.SetString("PlayerName", newName);
        PlayerPrefs.Save();
    }

}
