using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

public class SceneLoader : MonoBehaviour
{
    public enum Scene
    {
        LoadingScene,
        LobbyScene,
        MultiplayerScene
    }
    private static Scene? pendingScene;
    private static AsyncOperation loadingScreenOperation;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        pendingScene = null;
        loadingScreenOperation = null;
    }
    public static void Load(Scene target)
    {
        if (target == Scene.LoadingScene)
        {
            Debug.LogError("SceneLoader.Load: the loading screen cannot be a destination.");
            return;
        }

        pendingScene = target;

        bool onLoadingScreen = SceneManager.GetActiveScene().name == Scene.LoadingScene.ToString();
        bool loadingScreenRequested = loadingScreenOperation != null && !loadingScreenOperation.isDone;

        if (onLoadingScreen || loadingScreenRequested)
            return;     // already there (or on its way), only the destination changed

        loadingScreenOperation = LoadLocal(Scene.LoadingScene);
    }
    public static bool LoadNetwork(Scene target)
    {
        if (target == Scene.LoadingScene)
        {
            Debug.LogError("SceneLoader.LoadNetwork: the loading screen cannot be a destination.");
            return false;
        }

        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsServer || nm.SceneManager == null)
        {
            Debug.LogError("SceneLoader.LoadNetwork: needs a running host or server with scene management enabled.");
            return false;
        }

        string sceneName = target.ToString();
        if (!Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError($"SceneLoader.LoadNetwork: scene '{sceneName}' is not in the Build Settings.");
            return false;
        }

        SceneEventProgressStatus status = nm.SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
        if (status != SceneEventProgressStatus.Started)
        {
            Debug.LogError($"SceneLoader.LoadNetwork: the scene load did not start ({status}).");
            return false;
        }

        return true;
    }

    // Leaves the loading screen for the destination set by Load(). Works once per Load().
    public static void SceneLoaderCallback()
    {
        if (pendingScene == null)
        {
            Debug.LogWarning("SceneLoader.SceneLoaderCallback: no pending scene (it was already loaded).");
            return;
        }

        NetworkManager nm = NetworkManager.Singleton;
        if (nm != null && nm.IsListening)
        {
            Debug.LogError("SceneLoader.SceneLoaderCallback: a network session is still running. Shut it down first, or use LoadNetwork().");
            return;
        }

        Scene target = pendingScene.Value;
        pendingScene = null;
        LoadLocal(target);
    }

    private static AsyncOperation LoadLocal(Scene target)
    {
        string sceneName = target.ToString();

        if (!Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError($"SceneLoader: scene '{sceneName}' is not in the Build Settings, or its name does not match the enum.");
            return null;
        }

        return SceneManager.LoadSceneAsync(sceneName);
    }
}
