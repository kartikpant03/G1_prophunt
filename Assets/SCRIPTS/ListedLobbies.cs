using TMPro;
using Unity.Services.Lobbies.Models;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Button))]
public class LobbyListJoin : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI joinLobbyName;

    private Lobby lobby;

    private void Awake()
    {
        GetComponent<Button>().onClick.AddListener(() =>
        {
            if (MainLobby.Instance != null)
                MainLobby.Instance.gameObject.SetActive(false);

            SceneLoader.Load(SceneLoader.Scene.MultiplayerScene);
            LobbySettings.Instance.JoinLobbyByID(lobby.Id);
        });
    }
    public void SetLobby(Lobby lobby)
    {
        this.lobby = lobby;
        joinLobbyName.text = lobby.Name;
    }
}
