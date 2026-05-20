using System;
using System.Collections.Generic;

[Serializable]
public class SaveData
{
    public bool isEmpty = true;
    public string gameName;
    public string timestamp;
    public int roundNumber;
    public int money;
    public List<string> playerNames = new List<string>();

    // checkpoint fields written by CheckpointManager
    public bool hasCheckpoint;
    public float checkpointX;
    public float checkpointY;
    public float checkpointZ;
    public string checkpointCampfireId;

    /// <summary>Returns the display name for this slot. Falls back to a timestamp if no name was set.</summary>
    public string GetDisplayName()
    {
        if (isEmpty) return string.Empty;
        return string.IsNullOrWhiteSpace(gameName) ? $"Save {timestamp}" : gameName;
    }

    /// <summary>Returns a short info line shown below the game name in the Load panel.</summary>
    public string GetSummary()
    {
        if (isEmpty) return string.Empty;
        string checkpoint = hasCheckpoint ? $"Campfire: {checkpointCampfireId}" : "No checkpoint";
        return $"{timestamp}  |  {checkpoint}";
    }
}
