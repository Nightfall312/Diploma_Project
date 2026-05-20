using System;
using UnityEngine;

public class CheckpointManager : MonoBehaviour
{
    private const string KeyHasSave    = "Checkpoint_HasSave";
    private const string KeyPosX       = "Checkpoint_PosX";
    private const string KeyPosY       = "Checkpoint_PosY";
    private const string KeyPosZ       = "Checkpoint_PosZ";
    private const string KeyCampfireId = "Checkpoint_CampfireId";
    private const string KeyActiveSlot = "ActiveSaveSlot";

    public static CheckpointManager Instance { get; private set; }

    public event Action OnCheckpointSaved;

    public bool HasCheckpoint => PlayerPrefs.GetInt(KeyHasSave, 0) == 1;

    public Vector3 CheckpointPosition => new Vector3(
        PlayerPrefs.GetFloat(KeyPosX, 0f),
        PlayerPrefs.GetFloat(KeyPosY, 0f),
        PlayerPrefs.GetFloat(KeyPosZ, 0f));

    public string CheckpointCampfireId => PlayerPrefs.GetString(KeyCampfireId, string.Empty);

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        RestoreCheckpointFromSlot();
    }

    // saves the last checkpoint position and writes to the active slot file
    public void SetCheckpoint(Vector3 playerPosition, string campfireId)
    {
        PlayerPrefs.SetInt   (KeyHasSave,    1);
        PlayerPrefs.SetFloat (KeyPosX,       playerPosition.x);
        PlayerPrefs.SetFloat (KeyPosY,       playerPosition.y);
        PlayerPrefs.SetFloat (KeyPosZ,       playerPosition.z);
        PlayerPrefs.SetString(KeyCampfireId, campfireId);
        PlayerPrefs.Save();

        PersistToSlot(playerPosition, campfireId);

        OnCheckpointSaved?.Invoke();
    }

    public void ClearCheckpoint()
    {
        PlayerPrefs.DeleteKey(KeyHasSave);
        PlayerPrefs.DeleteKey(KeyPosX);
        PlayerPrefs.DeleteKey(KeyPosY);
        PlayerPrefs.DeleteKey(KeyPosZ);
        PlayerPrefs.DeleteKey(KeyCampfireId);
        PlayerPrefs.Save();

        int activeSlot = PlayerPrefs.GetInt(KeyActiveSlot, -1);
        if (activeSlot >= 0 && activeSlot < SaveManager.SlotCount)
        {
            SaveData data = SaveManager.Load(activeSlot);
            data.hasCheckpoint        = false;
            data.checkpointCampfireId = string.Empty;
            SaveManager.Save(activeSlot, data);
        }
    }

    // on startup, pulls checkpoint from the chosen save slot into PlayerPrefs
    private void RestoreCheckpointFromSlot()
    {
        int activeSlot = PlayerPrefs.GetInt(KeyActiveSlot, -1);
        if (activeSlot < 0 || activeSlot >= SaveManager.SlotCount)
            return;

        SaveData data = SaveManager.Load(activeSlot);
        if (data == null || data.isEmpty || !data.hasCheckpoint)
            return;

        PlayerPrefs.SetInt   (KeyHasSave,    1);
        PlayerPrefs.SetFloat (KeyPosX,       data.checkpointX);
        PlayerPrefs.SetFloat (KeyPosY,       data.checkpointY);
        PlayerPrefs.SetFloat (KeyPosZ,       data.checkpointZ);
        PlayerPrefs.SetString(KeyCampfireId, data.checkpointCampfireId);
        PlayerPrefs.Save();
    }

    private void PersistToSlot(Vector3 playerPosition, string campfireId)
    {
        int activeSlot = PlayerPrefs.GetInt(KeyActiveSlot, -1);

        if (activeSlot < 0 || activeSlot >= SaveManager.SlotCount)
        {
            // no slot selected — default to slot 0
            activeSlot = 0;
            PlayerPrefs.SetInt(KeyActiveSlot, activeSlot);
            PlayerPrefs.Save();
        }

        SaveData data = SaveManager.Load(activeSlot);
        data.isEmpty              = false;
        data.timestamp            = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        data.hasCheckpoint        = true;
        data.checkpointX          = playerPosition.x;
        data.checkpointY          = playerPosition.y;
        data.checkpointZ          = playerPosition.z;
        data.checkpointCampfireId = campfireId;

        SaveManager.Save(activeSlot, data);
    }
}
