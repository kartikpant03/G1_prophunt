using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CreateLobby : MonoBehaviour
{
    public static CreateLobby Instance { get; private set; }

    [SerializeField] private Button createPublic;
    [SerializeField] private Button createPrivate;
    [SerializeField] private Button exitLobbyButton;
    [SerializeField] private TMP_InputField lobbyName;
    [SerializeField] private TMP_InputField maxPeople;

    [Header("Allowed player count")]
    [SerializeField] private int minPlayers = 2;
    [SerializeField] private int maxPlayersLimit = 16;
    [SerializeField] private int defaultPlayers = 4;
    public int maxPlayers = 20;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            enabled = false;
            Destroy(gameObject);
            return;
        }

        Instance = this;

        exitLobbyButton.onClick.AddListener(() =>
        {
            gameObject.SetActive(false);

            if (MainLobby.Instance != null)
                MainLobby.Instance.gameObject.SetActive(true);
        });
   

        maxPeople.contentType = TMP_InputField.ContentType.IntegerNumber;
        maxPeople.characterLimit = 3;

        createPublic.onClick.AddListener(() => CreateNewLobby(false));
        createPrivate.onClick.AddListener(() => CreateNewLobby(true));

        gameObject.SetActive(false);
    }
    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }
    private void CreateNewLobby(bool isPrivate)
    {
        LobbySettings settings = LobbySettings.Instance;
        if (settings == null || !settings.CanStartSession)
            return;

        maxPlayers = ReadMaxPlayers();

        SceneLoader.Load(SceneLoader.Scene.MultiplayerScene);
        LobbySettings.Instance.CreateNewLobby(lobbyName.text, isPrivate);
        gameObject.SetActive(false);
    }

    private int ReadMaxPlayers()
    {
        int min = Mathf.Max(1, minPlayers);
        int max = Mathf.Max(min, maxPlayersLimit);

        if (!int.TryParse(maxPeople.text, out int value))
            value = defaultPlayers;

        value = Mathf.Clamp(value, min, max);
        maxPeople.SetTextWithoutNotify(value.ToString());
        return value;
    }
}
