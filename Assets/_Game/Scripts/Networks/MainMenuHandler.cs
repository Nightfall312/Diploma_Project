using System;
using System.Linq;
using System.Threading.Tasks;
using Fusion;
using Fusion.Photon.Realtime;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class MainMenuUIManager : MonoBehaviour
{
    [Header("Panels")]
    [SerializeField] GameObject mainPanel;
    [SerializeField] GameObject joinPanel;
    [SerializeField] GameObject loadPanel;
    [SerializeField] GameObject newGamePanel;

    [Header("Main Panel Buttons")]
    [SerializeField] Button newGameButton;
    [SerializeField] Button loadGameButton;
    [SerializeField] Button joinGameButton;
    [SerializeField] Button quitButton;

    [Header("Join Panel")]
    [SerializeField] TMP_InputField roomCodeInput;
    [SerializeField] Button confirmJoinButton;
    [SerializeField] Button cancelJoinButton;

    [Header("Load Panel — one entry per slot")]
    [Tooltip("Label that shows the game name (or 'Empty Slot N') per slot.")]
    [SerializeField] TMP_Text[] slotNameLabels;
    [Tooltip("Label that shows the save summary (timestamp, checkpoint) per slot.")]
    [SerializeField] TMP_Text[] slotInfoLabels;
    [Tooltip("The action button per slot — shows 'Load Game' or 'New Game'.")]
    [SerializeField] Button[] slotButtons;
    [Tooltip("Text component inside each slot button.")]
    [SerializeField] TMP_Text[] slotButtonLabels;
    [Tooltip("Delete button per slot — only interactable when the slot has data.")]
    [SerializeField] Button[] slotDeleteButtons;
    [SerializeField] Button closeLoadButton;

    [Header("New Game Panel")]
    [Tooltip("Input field for the player to type the lobby / game name.")]
    [SerializeField] TMP_InputField gameNameInput;
    [Tooltip("Slot buttons inside the New Game panel (1 per slot).")]
    [SerializeField] Button[] newGameSlotButtons;
    [Tooltip("Labels for the slot buttons in the New Game panel.")]
    [SerializeField] TMP_Text[] newGameSlotLabels;
    [SerializeField] Button cancelNewGameButton;

    [Header("Status")]
    [SerializeField] TMP_Text statusText;

    [Header("Network")]
    [SerializeField] NetworkRunner networkRunnerPrefab;

    [Header("Scene")]
    [SerializeField] string gameSceneName = "SampleScene";

    const string DefaultRoom     = "TestRoom";
    const string LobbyName       = "OurLobbyID";
    const string FixedRegion     = "asia";
    const string FixedAppVersion = "1.0";

    // checkpoint keys mirrored here so they can be cleared without CheckpointManager being alive
    const string KeyHasSave    = "Checkpoint_HasSave";
    const string KeyPosX       = "Checkpoint_PosX";
    const string KeyPosY       = "Checkpoint_PosY";
    const string KeyPosZ       = "Checkpoint_PosZ";
    const string KeyCampfireId = "Checkpoint_CampfireId";

    int _selectedSlot = -1;

    void Start()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible   = true;

        newGameButton.onClick.AddListener(OnNewGameClicked);
        loadGameButton.onClick.AddListener(OnLoadGameClicked);
        joinGameButton.onClick.AddListener(OnJoinGameClicked);
        quitButton.onClick.AddListener(OnQuitClicked);

        confirmJoinButton.onClick.AddListener(OnConfirmJoinClicked);
        cancelJoinButton.onClick.AddListener(OnCancelJoinClicked);

        if (closeLoadButton != null)
            closeLoadButton.onClick.AddListener(OnCloseLoadClicked);

        if (slotButtons != null)
        {
            for (int i = 0; i < slotButtons.Length; i++)
            {
                int slot = i;
                if (slotButtons[i] != null)
                    slotButtons[i].onClick.AddListener(() => OnLoadSlotClicked(slot));
            }
        }

        if (slotDeleteButtons != null)
        {
            for (int i = 0; i < slotDeleteButtons.Length; i++)
            {
                int slot = i;
                if (slotDeleteButtons[i] != null)
                    slotDeleteButtons[i].onClick.AddListener(() => OnDeleteSlotClicked(slot));
            }
        }

        if (newGameSlotButtons != null)
        {
            for (int i = 0; i < newGameSlotButtons.Length; i++)
            {
                int slot = i;
                if (newGameSlotButtons[i] != null)
                    newGameSlotButtons[i].onClick.AddListener(() => OnNewGameSlotConfirmed(slot));
            }
        }

        if (cancelNewGameButton != null)
            cancelNewGameButton.onClick.AddListener(OnCancelNewGameClicked);

        ShowMainPanel();
        SetStatus(string.Empty);
    }

    void OnNewGameClicked()
    {
        RefreshNewGameSlotLabels();
        ShowNewGamePanel();
    }

    void OnLoadGameClicked()
    {
        RefreshLoadSlots();
        ShowLoadPanel();
    }

    void OnJoinGameClicked()
    {
        roomCodeInput.text = string.Empty;
        mainPanel.SetActive(false);
        joinPanel.SetActive(true);
    }

    void OnQuitClicked()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // confirms new game in the chosen slot, clears stale checkpoint, starts session
    void OnNewGameSlotConfirmed(int slot)
    {
        string name = gameNameInput != null ? gameNameInput.text.Trim() : string.Empty;
        if (string.IsNullOrEmpty(name))
        {
            SetStatus("Enter a game name first.");
            return;
        }

        SaveData data = new SaveData
        {
            isEmpty   = false,
            gameName  = name,
            timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
        };
        SaveManager.Save(slot, data);

        ClearCheckpointPrefs();

        _selectedSlot = slot;
        SetButtonsInteractable(false);
        SetStatus($"Starting \"{name}\"...");
        _ = StartSession(GameMode.Host, name);
    }

    void OnCancelNewGameClicked()
    {
        ShowMainPanel();
        SetStatus(string.Empty);
    }

    // loads existing save, or redirects to new game panel for empty slots
    void OnLoadSlotClicked(int slot)
    {
        SaveData data = SaveManager.Load(slot);

        if (data.isEmpty)
        {
            _selectedSlot = slot;
            RefreshNewGameSlotLabels();
            ShowNewGamePanel();
            return;
        }

        _selectedSlot = slot;
        SetButtonsInteractable(false);
        SetStatus($"Loading \"{data.GetDisplayName()}\"...");
        _ = StartSession(GameMode.Host, data.gameName);
    }

    void OnCloseLoadClicked()
    {
        ShowMainPanel();
    }

    void OnDeleteSlotClicked(int slot)
    {
        SaveManager.Delete(slot);
        RefreshLoadSlots();
        SetStatus($"Slot {slot + 1} deleted.");
    }

    void OnConfirmJoinClicked()
    {
        string room = roomCodeInput.text.Trim();
        if (string.IsNullOrEmpty(room))
        {
            SetStatus("Paste an invite code.");
            return;
        }

        SetButtonsInteractable(false);
        SetStatus("Joining session...");
        _ = StartSession(GameMode.Client, room);
    }

    void OnCancelJoinClicked()
    {
        ShowMainPanel();
        SetStatus(string.Empty);
    }

    async Task StartSession(GameMode mode, string roomName)
    {
        NetworkRunner existing = FindFirstObjectByType<NetworkRunner>();
        if (existing != null)
            Destroy(existing.gameObject);

        NetworkRunner runner = Instantiate(networkRunnerPrefab);
        runner.name         = "Network Runner";
        runner.ProvideInput = true;

        INetworkSceneManager sceneManager =
            runner.GetComponents<MonoBehaviour>().OfType<INetworkSceneManager>().FirstOrDefault()
            ?? runner.gameObject.AddComponent<NetworkSceneManagerDefault>();

        int sceneIndex = SceneUtility.GetBuildIndexByScenePath(
            $"Assets/_Game/Scenes/{gameSceneName}.unity"
        );

        FusionAppSettings customSettings = BuildCustomAppSettings();

        StartGameResult result = await runner.StartGame(new StartGameArgs
        {
            GameMode                = mode,
            SessionName             = roomName,
            CustomLobbyName         = LobbyName,
            Scene                   = SceneRef.FromIndex(sceneIndex),
            SceneManager            = sceneManager,
            CustomPhotonAppSettings = customSettings,
            PlayerCount             = 4,
        });

        if (result.Ok)
        {
            PlayerPrefs.SetInt("ActiveSaveSlot", _selectedSlot);
            PlayerPrefs.Save();
            SetStatus("Connected! Loading...");
        }
        else
        {
            SetStatus($"Failed: {result.ShutdownReason}");
            SetButtonsInteractable(true);
            Destroy(runner.gameObject);
        }
    }

    FusionAppSettings BuildCustomAppSettings()
    {
        FusionAppSettings appSettings = PhotonAppSettings.Global.AppSettings.GetCopy();
        appSettings.UseNameServer = true;
        appSettings.AppVersion    = FixedAppVersion;
        appSettings.FixedRegion   = FixedRegion;
        return appSettings;
    }

    void RefreshLoadSlots()
    {
        if (slotButtons == null) return;

        for (int i = 0; i < slotButtons.Length; i++)
        {
            SaveData data = SaveManager.Load(i);

            if (slotNameLabels != null && i < slotNameLabels.Length && slotNameLabels[i] != null)
                slotNameLabels[i].text = data.isEmpty ? $"Empty Slot {i + 1}" : data.GetDisplayName();

            if (slotInfoLabels != null && i < slotInfoLabels.Length && slotInfoLabels[i] != null)
                slotInfoLabels[i].text = data.isEmpty ? string.Empty : data.GetSummary();

            if (slotButtonLabels != null && i < slotButtonLabels.Length && slotButtonLabels[i] != null)
                slotButtonLabels[i].text = data.isEmpty ? "New Game" : "Load Game";

            if (slotDeleteButtons != null && i < slotDeleteButtons.Length && slotDeleteButtons[i] != null)
                slotDeleteButtons[i].interactable = !data.isEmpty;
        }
    }

    void RefreshNewGameSlotLabels()
    {
        if (newGameSlotLabels == null) return;

        for (int i = 0; i < newGameSlotLabels.Length; i++)
        {
            if (newGameSlotLabels[i] == null) continue;

            SaveData data = SaveManager.Load(i);
            newGameSlotLabels[i].text = data.isEmpty
                ? $"Slot {i + 1}  (empty)"
                : $"Slot {i + 1}  — {data.GetDisplayName()}  (overwrite)";
        }
    }

    void ShowMainPanel()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible   = true;

        mainPanel.SetActive(true);
        joinPanel.SetActive(false);
        if (loadPanel    != null) loadPanel.SetActive(false);
        if (newGamePanel != null) newGamePanel.SetActive(false);
    }

    void ShowLoadPanel()
    {
        mainPanel.SetActive(false);
        if (loadPanel    != null) loadPanel.SetActive(true);
        if (newGamePanel != null) newGamePanel.SetActive(false);
    }

    void ShowNewGamePanel()
    {
        mainPanel.SetActive(false);
        if (loadPanel    != null) loadPanel.SetActive(false);
        if (newGamePanel != null)
        {
            newGamePanel.SetActive(true);
            if (gameNameInput != null)
                gameNameInput.text = string.Empty;
        }
    }

    void SetButtonsInteractable(bool value)
    {
        newGameButton.interactable     = value;
        loadGameButton.interactable    = value;
        joinGameButton.interactable    = value;
        confirmJoinButton.interactable = value;
    }

    void SetStatus(string message)
    {
        if (statusText != null)
            statusText.text = message;
    }

    // clears checkpoint PlayerPrefs so fresh sessions always spawn at the start
    void ClearCheckpointPrefs()
    {
        PlayerPrefs.DeleteKey(KeyHasSave);
        PlayerPrefs.DeleteKey(KeyPosX);
        PlayerPrefs.DeleteKey(KeyPosY);
        PlayerPrefs.DeleteKey(KeyPosZ);
        PlayerPrefs.DeleteKey(KeyCampfireId);
        PlayerPrefs.Save();
    }
}
