using UnityEngine;
using UnityEngine.UI;

public class HomeMenu : MonoBehaviour
{
    public static HomeMenu Instance { get; private set; }

    [SerializeField] private Button playGame;
    [SerializeField] private Button quitGame;
    [SerializeField] private Button changeCharacter;
    [SerializeField] private GameObject characterPanel;
    [SerializeField] private Button characterPanelExit;
    [SerializeField] private Button[] changeModelsButton;


    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            enabled = false;
            Destroy(gameObject);
            return;
        }

        Instance = this;

        playGame.onClick.AddListener(() =>
        {
            if (MainLobby.Instance != null)
                MainLobby.Instance.gameObject.SetActive(true);

            gameObject.SetActive(false);
        });

        quitGame.onClick.AddListener(() =>
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
        });
        changeCharacter.onClick.AddListener(() =>
        {
            characterPanel.SetActive(true);
            changeCharacter.gameObject.SetActive(false);
        });
        changeCharacter.onClick.AddListener(() => SetCharacterPanel(true));
        characterPanelExit.onClick.AddListener(() => SetCharacterPanel(false));

        for (int i = 0; i < changeModelsButton.Length; i++)
        {
            int index = i;
            changeModelsButton[i].onClick.AddListener(() => 
            {
                if (SwitchCharacter.Instance != null)
                    SwitchCharacter.Instance.SelectCharacter(index);
            });
        }
        SetCharacterPanel(false);
    }
    private void Start()
    {
        characterPanel.SetActive(false);
    }
    private void SetCharacterPanel(bool open)
    {
        characterPanel.SetActive(open);
        changeCharacter.gameObject.SetActive(!open);
    }
}
