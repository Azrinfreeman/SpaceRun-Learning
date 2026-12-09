using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Unified quiz collectible spawner for Levels 2 and 3 (replaces
/// Level2CollectibleSpawner / Level3CollectibleSpawner). Spawn tuning comes
/// from the active LevelConfig. Each collectible gets its own dedicated X
/// lane spaced far apart so the player cannot touch multiple answers at once.
/// </summary>
public class QuizCollectibleSpawner : MonoBehaviour
{
    public static QuizCollectibleSpawner Instance { get; private set; }

    private readonly GameObjectPool collectiblePool = new GameObjectPool();

    private Transform playerTransform;
    private bool spawnRequested = false;
    private bool hasSpawned = false;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    void Start()
    {
        var player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
            playerTransform = player.transform;
    }

    public void TriggerSpawn()
    {
        if (hasSpawned)
            return;
        spawnRequested = true;
    }

    /// <summary>
    /// Resets spawn flags AND returns every live choice to the pool.
    /// (Previously only the flags were reset; callers destroyed items separately.)
    /// </summary>
    public void ResetSpawn()
    {
        hasSpawned = false;
        spawnRequested = false;
        collectiblePool.ReleaseAll();
    }

    public bool ReleaseCollectible(GameObject collectible) => collectiblePool.Release(collectible);

    public void DespawnAllItems() => collectiblePool.ReleaseAll();

    public int CountActiveExcluding(GameObject excluded) => collectiblePool.CountActiveExcluding(excluded);

    void Update()
    {
        if (!spawnRequested)
            return;
        if (QuizLevelManager.Instance == null || !QuizLevelManager.Instance.IsActive)
            return;
        if (GameManager.Instance == null || GameManager.Instance.IsGameOver)
            return;

        spawnRequested = false;
        hasSpawned = true;
        SpawnChoices();
    }

    void SpawnChoices()
    {
        var manager = QuizLevelManager.Instance;
        if (manager == null || manager.CurrentQuestion == null)
            return;

        var config = manager.CurrentConfig;
        if (config == null)
        {
            Debug.LogError("[QuizCollectibleSpawner] No active LevelConfig on QuizLevelManager.", this);
            return;
        }
        if (playerTransform == null)
        {
            var player = GameObject.FindGameObjectWithTag("Player");
            if (player != null)
                playerTransform = player.transform;
            else
            {
                Debug.LogError("[QuizCollectibleSpawner] Player not found.", this);
                return;
            }
        }

        var spawnList = new List<(GameObject prefab, AudioClip sound, bool isCorrect)>();
        spawnList.Add((manager.CurrentQuestion.prefab, manager.CurrentQuestion.sound, true));

        foreach (var w in manager.GetWrongEntries(config.wrongCount))
            spawnList.Add((w.prefab, w.sound, false));

        // Shuffle so correct is not always in the same lane
        for (int i = spawnList.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (spawnList[i], spawnList[j]) = (spawnList[j], spawnList[i]);
        }

        float baseX = playerTransform.position.x - config.spawnAheadX;
        var usedY = new List<float>();

        for (int i = 0; i < spawnList.Count; i++)
        {
            var entry = spawnList[i];
            float laneX = baseX - i * (config.laneXSpacing + Random.Range(0f, config.randomXExtra));
            float spawnY = GetSeparatedY(usedY, config);
            usedY.Add(spawnY);

            var go = collectiblePool.Get(entry.prefab, new Vector3(laneX, spawnY, 0f), Quaternion.identity);
            var item = go.GetComponent<QuizCollectibleItem>();
            if (item == null)
                item = go.AddComponent<QuizCollectibleItem>();
            item.Setup(entry.isCorrect, config.speedScale, config.fastCatchupSpeed, entry.sound);
        }
    }

    float GetSeparatedY(List<float> usedY, LevelConfig config)
    {
        float best = Random.Range(config.minSpawnY, config.maxSpawnY);
        float bestScore = 0f;

        for (int attempt = 0; attempt < 15; attempt++)
        {
            float candidate = Random.Range(config.minSpawnY, config.maxSpawnY);
            float minDist = float.MaxValue;

            foreach (float y in usedY)
                minDist = Mathf.Min(minDist, Mathf.Abs(candidate - y));

            if (usedY.Count == 0 || minDist >= config.minYSeparation)
                return candidate;

            if (minDist > bestScore)
            {
                bestScore = minDist;
                best = candidate;
            }
        }

        return best;
    }
}
