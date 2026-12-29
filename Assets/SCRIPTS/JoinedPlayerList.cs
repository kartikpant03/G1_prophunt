using System.Collections.Generic;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class JoinedPlayerList : MonoBehaviour
{
    public static JoinedPlayerList Instance { get; private set; }

    [Tooltip("Root of the whole ready/countdown UI. Empty = this object. It stays active, it is only made invisible.")]
    [SerializeField] private GameObject playerGameUI;
    [SerializeField] private TMP_Text warmupText;
    [SerializeField] private TMP_Text countdownText;
    [SerializeField] private Button readyButton;
    [SerializeField] private Transform readyStatusParent;
    [SerializeField] private Transform playersNameParent;
    [SerializeField] private GameObject readyStatusTemplate;
    [SerializeField] private GameObject playerNameTemplate;

    private readonly List<TMP_Text> nameRows = new();
    private readonly List<TMP_Text> statusRows = new();

    private NetworkList<PlayerReadyData> boundList;
    private CanvasGroup visibilityGroup;
    private TMP_Text readyButtonText;

    private GameManager.MatchState lastState = (GameManager.MatchState)(-1);
    private bool lastCanToggle;
    private int lastSeconds = int.MinValue;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            enabled = false;
            Destroy(gameObject);
            return;
        }
        Instance = this;

        if (readyButton == null || playerNameTemplate == null || readyStatusTemplate == null ||
            playersNameParent == null || readyStatusParent == null)
        {
            Debug.LogError("JoinedPlayerList: a required Inspector field is empty.", this);
            enabled = false;
            return;
        }

        // Hide with a CanvasGroup so this script (and its Update) keeps running
        GameObject target = playerGameUI != null ? playerGameUI : gameObject;
        visibilityGroup = target.GetComponent<CanvasGroup>();
        if (visibilityGroup == null)
            visibilityGroup = target.AddComponent<CanvasGroup>();

        readyButtonText = readyButton.GetComponentInChildren<TMP_Text>(true);
        readyButton.onClick.AddListener(RequestToggleReady);

        SetVisible(false);
    }

    private void OnDestroy()
    {
        if (boundList != null)
            boundList.OnListChanged -= OnReadyListChanged;

        if (Instance == this)
            Instance = null;
    }
    private void Update()
    {
        BindToGameManager();

        GameManager gm = GameManager.Instance;
        if (boundList == null || gm == null)
            return;

        GameManager.MatchState state = gm.GetMatchState();
        bool canToggle = gm.CanToggleReady;

        if (state != lastState || canToggle != lastCanToggle)
        {
            lastState = state;
            lastCanToggle = canToggle;
            RefreshStatus();
        }

        UpdateCountdownText(gm, state);
        HandleReadyKey();
    }

    // ---------------- Connection to the GameManager ----------------

    // The GameManager is created per session, so follow whichever one currently exists
    private void BindToGameManager()
    {
        GameManager gm = GameManager.Instance;
        NetworkList<PlayerReadyData> wanted =
            (gm != null && gm.IsSpawned && gm.IsInitialized) ? gm.playerReadyList : null;

        if (wanted == boundList)
            return;

        if (boundList != null)
            boundList.OnListChanged -= OnReadyListChanged;

        boundList = wanted;
        lastState = (GameManager.MatchState)(-1);   // force a status refresh
        lastSeconds = int.MinValue;

        if (boundList != null)
            boundList.OnListChanged += OnReadyListChanged;

        UpdatePlayerReadyListUI();
        RefreshStatus();
    }

    private void OnReadyListChanged(NetworkListEvent<PlayerReadyData> changeEvent)
    {
        UpdatePlayerReadyListUI();
        RefreshStatus();
    }

    // ---------------- Input ----------------

    private void HandleReadyKey()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || !keyboard.fKey.wasPressedThisFrame)
            return;

        if (Cursor.lockState != CursorLockMode.Locked)
            return;     // a menu is open

        RequestToggleReady();
    }

    private void RequestToggleReady()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || !gm.IsSpawned || !gm.CanToggleReady || !TryGetLocalEntry(out _))
            return;

        gm.ToggleReadyServerRpc();   // the label updates when the server's list changes
    }

    // ---------------- Drawing ----------------

    private void RefreshStatus()
    {
        GameManager gm = GameManager.Instance;
        bool active = boundList != null && gm != null;

        GameManager.MatchState state = active ? gm.GetMatchState() : GameManager.MatchState.Warmup;
        bool lobbyPhase = active &&
            (state == GameManager.MatchState.Warmup || state == GameManager.MatchState.Countdown);

        SetVisible(lobbyPhase);
        if (!lobbyPhase)
            return;

        if (warmupText != null)
            warmupText.text = state == GameManager.MatchState.Countdown ? "STARTING" : "WARMUP";

        bool hasEntry = TryGetLocalEntry(out PlayerReadyData me);
        bool ready = hasEntry && me.isReady;

        if (readyButtonText != null)
            readyButtonText.text = ready ? "READY" : "NOT READY";

        ColorBlock colors = readyButton.colors;
        colors.normalColor = ready ? Color.green : Color.yellow;
        readyButton.colors = colors;

        readyButton.interactable = hasEntry && gm.CanToggleReady;
    }

    private void UpdateCountdownText(GameManager gm, GameManager.MatchState state)
    {
        int seconds = state == GameManager.MatchState.Countdown ? Mathf.CeilToInt(gm.GetCountdown()) : -1;
        if (seconds == lastSeconds)
            return;

        lastSeconds = seconds;
        if (countdownText != null)
            countdownText.text = seconds >= 0 ? seconds.ToString() : string.Empty;
    }

    public void UpdatePlayerReadyListUI()
    {
        int count = boundList != null ? boundList.Count : 0;
        SetRowCount(count);

        for (int i = 0; i < count; i++)
        {
            PlayerReadyData player = boundList[i];

            nameRows[i].text = player.playerName.ToString();
            statusRows[i].text = player.isReady ? "READY" : "NOT READY";
            statusRows[i].color = player.isReady ? Color.green : Color.red;
        }
    }

    private void SetRowCount(int count)
    {
        while (nameRows.Count < count)
        {
            nameRows.Add(CreateRow(playerNameTemplate, playersNameParent));
            statusRows.Add(CreateRow(readyStatusTemplate, readyStatusParent));
        }

        while (nameRows.Count > count)
        {
            int last = nameRows.Count - 1;
            Destroy(nameRows[last].transform.root == nameRows[last].transform ? nameRows[last].gameObject : 
                                                                                GetRowRoot(nameRows[last], playersNameParent));
            Destroy(GetRowRoot(statusRows[last], readyStatusParent));

            nameRows.RemoveAt(last);
            statusRows.RemoveAt(last);
        }
    }

    private static TMP_Text CreateRow(GameObject template, Transform parent)
    {
        GameObject row = Instantiate(template, parent);
        row.SetActive(true);
        return row.GetComponentInChildren<TMP_Text>(true);
    }

    // The row is the direct child of the parent that holds the text (the text itself, or a wrapper)
    private static GameObject GetRowRoot(TMP_Text text, Transform parent)
    {
        Transform t = text.transform;
        while (t.parent != null && t.parent != parent)
            t = t.parent;
        return t.gameObject;
    }

    private bool TryGetLocalEntry(out PlayerReadyData entry)
    {
        entry = default;
        if (boundList == null || NetworkManager.Singleton == null)
            return false;

        ulong localId = NetworkManager.Singleton.LocalClientId;
        foreach (PlayerReadyData player in boundList)
        {
            if (player.clientId == localId)
            {
                entry = player;
                return true;
            }
        }
        return false;
    }

    private void SetVisible(bool visible)
    {
        if (visibilityGroup == null)
            return;

        visibilityGroup.alpha = visible ? 1f : 0f;
        visibilityGroup.interactable = visible;
        visibilityGroup.blocksRaycasts = visible;
    }
}