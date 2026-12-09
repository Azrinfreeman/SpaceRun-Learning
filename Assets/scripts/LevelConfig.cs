using UnityEngine;

/// <summary>What happens after a wrong answer in a quiz level.</summary>
public enum WrongAnswerBehaviour
{
    /// <summary>Ask a different random question (Level 2).</summary>
    NewQuestion,

    /// <summary>Replay the same question's sound, then respawn choices (Level 3).</summary>
    ReplaySameQuestion
}

/// <summary>One prefab↔sound pair. The pairing lives in the LevelConfig asset.</summary>
[System.Serializable]
public class QuizEntry
{
    [Tooltip("Collectible prefab for this letter/word")]
    public GameObject prefab;

    [Tooltip("Spoken sound for this letter/word")]
    public AudioClip sound;
}

/// <summary>
/// Per-level quiz configuration, replacing the duplicated Level2/Level3
/// manager + spawner fields. One asset per level (Assets/Configs/Level2Config,
/// Level3Config); QuizLevelManager swaps configs via StartLevel(config).
/// </summary>
[CreateAssetMenu(fileName = "LevelConfig", menuName = "SpaceRun/Level Config")]
public class LevelConfig : ScriptableObject
{
    [Header("Entries (prefab + sound)")]
    public QuizEntry[] entries;

    [Header("Question Settings")]
    public int soundRepeatCount = 3;
    public float repeatInterval = 1.2f;
    public float initialDelay = 0.5f;
    public int wrongCount = 2;

    [Header("Score")]
    public float correctScoreValue = 15f;
    public float wrongScorePenalty = 5f;
    [Tooltip("Progress slider step per correct answer")]
    public int progressStep = 5;

    [Header("Wrong Answer")]
    public WrongAnswerBehaviour wrongBehaviour = WrongAnswerBehaviour.NewQuestion;

    [Header("UI")]
    public float feedbackDuration = 1f;

    [Header("Spawn Position")]
    [Tooltip("Distance to the LEFT of player where first collectible spawns.")]
    public float spawnAheadX = 18f;
    [Tooltip("X gap between each collectible lane")]
    public float laneXSpacing = 8f;
    [Tooltip("Random extra X added per lane for variety")]
    public float randomXExtra = 2f;
    [Tooltip("Y range each collectible can spawn in")]
    public float minSpawnY = -1.5f;
    public float maxSpawnY = 2.5f;
    [Tooltip("Min Y distance between collectibles so they dont stack vertically")]
    public float minYSeparation = 1.8f;

    [Header("Scroll Speed")]
    [Range(0.1f, 1f)]
    public float speedScale = 0.6f;
    public float fastCatchupSpeed = 40f;

    [Header("Editor AutoBuild (folders)")]
    [Tooltip("Folder containing the collectible prefabs for this level.")]
    public string prefabFolderPath = "";
    [Tooltip("Folder containing the matching sounds. Prefabs under this folder are excluded.")]
    public string soundFolderPath = "";
}
