using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

public class SwitchCharacter : MonoBehaviour
{
    public static SwitchCharacter Instance { get; private set; }

    public const string PrefsKey = "CurrentCharacter";
    private const int LobbyLayerIndex = 0;
    private const int MovementLayerIndex = 1;

    [SerializeField] private GameObject[] characterModels;
    [SerializeField] private Transform characterParent;

    public GameObject characterModel;
    private Animator animator;
    private int shownIndex = -1;

    private void Awake()
    {
        // Not the lobby, or a network session is already running -> stay out of the way.
        bool inLobby = SceneManager.GetActiveScene().name == SceneLoader.Scene.LobbyScene.ToString();
        bool networkRunning = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;

        if (!inLobby || networkRunning)
        {
            enabled = false;
            return;
        }

        Instance = this;    // scene-bound: the newest lobby copy always wins
    }
    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }
    private void Start()
    {
        SpawnModel(ClampIndex(PlayerPrefs.GetInt(PrefsKey, 0)));
        ActivateLobbyAnimation();
    }
    public void SelectCharacter(int index)
    {
        index = ClampIndex(index);

        PlayerPrefs.SetInt(PrefsKey, index);
        PlayerPrefs.Save();

        if (characterModel != null && index == shownIndex)
            return;     // already showing this one

        // Remember the pose, so the new model continues the same animation
        bool hadPose = false;
        int stateHash = 0;
        float normalizedTime = 0f;

        if (animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null)
        {
            AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(LobbyLayerIndex);
            stateHash = info.fullPathHash;
            normalizedTime = info.normalizedTime % 1f;
            hadPose = true;
        }

        SpawnModel(index);
        ActivateLobbyAnimation();

        if (hadPose && animator != null && animator.HasState(LobbyLayerIndex, stateHash))
            animator.Play(stateHash, LobbyLayerIndex, normalizedTime);
    }

    private void SpawnModel(int index)
    {
        if (characterModels == null || characterModels.Length == 0)
        {
            Debug.LogError("SwitchCharacter: no character models assigned.", this);
            return;
        }

        if (characterModel != null)
        {
            characterModel.SetActive(false);    // Destroy() only happens at end of frame
            Destroy(characterModel);
            characterModel = null;
            animator = null;
        }

        if (characterModels[index] == null)
        {
            Debug.LogError($"SwitchCharacter: character slot {index} is empty.", this);
            return;
        }

        characterModel = Instantiate(characterModels[index], characterParent);
        shownIndex = index;

        animator = characterModel.GetComponentInChildren<Animator>(true);
        if (animator == null)
            Debug.LogWarning("SwitchCharacter: the character prefab has no Animator.", characterModel);
    }

    private int ClampIndex(int index)
    {
        if (characterModels == null || characterModels.Length == 0)
            return 0;

        return Mathf.Clamp(index, 0, characterModels.Length - 1);
    }

    private void ActivateLobbyAnimation()
    {
        if (animator == null || animator.layerCount <= MovementLayerIndex)
            return;

        animator.SetLayerWeight(LobbyLayerIndex, 1f);
        animator.SetLayerWeight(MovementLayerIndex, 0f);
    }
}
