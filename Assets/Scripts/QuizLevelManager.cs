using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
using System.Linq;
#endif

/// <summary>
/// Unified quiz level manager for Levels 2 and 3 (replaces Level2Manager /
/// Level3Manager). All per-level data lives in a LevelConfig asset; the only
/// behavioural difference between levels is LevelConfig.wrongBehaviour.
///
/// GameManager calls StartLevel(level2Config) / StartLevel(level3Config).
/// </summary>
public class QuizLevelManager : MonoBehaviour
{
    public static QuizLevelManager Instance { get; private set; }

    [Header("Config")]
    [Tooltip("Config used when StartLevel is called without one (editor default).")]
    public LevelConfig initialConfig;

    [Header("Spawner")]
    public QuizCollectibleSpawner spawner;

    [Header("UI (optional)")]
    public TextMeshProUGUI feedbackText;

    // ── Runtime state ──────────────────────────────────────────────
    public QuizEntry CurrentQuestion { get; private set; }
    public LevelConfig CurrentConfig { get; private set; }
    public bool WaitingForCollect { get; private set; } = false;
    public bool IsActive { get; private set; } = false;

    private AudioSource audioSource;
    private List<int> usedIndices = new List<int>();
    private bool questionAnswered = false;
    private Coroutine soundCoroutine = null;

    // Track which index is the current question so we compare by index, not reference
    private int currentQuestionIndex = -1;

    private string LogPrefix => $"[QuizLevelManager:{(CurrentConfig != null ? CurrentConfig.name : "?")}]";

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        CurrentConfig = initialConfig;

        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;

        if (CurrentConfig != null)
            ValidateEntries(CurrentConfig);
    }

    /// <summary>Logs any entry with a missing prefab/sound up front, instead of failing only when randomly picked.</summary>
    public void ValidateEntries(LevelConfig config)
    {
        if (config == null || config.entries == null || config.entries.Length == 0)
        {
            Debug.LogError($"{LogPrefix} No entries assigned in config!", this);
            return;
        }

        for (int i = 0; i < config.entries.Length; i++)
        {
            if (config.entries[i] == null || config.entries[i].prefab == null)
                Debug.LogError($"{LogPrefix} Entry [{i}] has no prefab!", this);
            if (config.entries[i] == null || config.entries[i].sound == null)
                Debug.LogError($"{LogPrefix} Entry [{i}] has no sound!", this);
        }
    }

    // ── Public API ─────────────────────────────────────────────────

    public void StartLevel(LevelConfig config = null)
    {
        if (config != null)
            CurrentConfig = config;

        if (CurrentConfig == null)
        {
            Debug.LogError($"{LogPrefix} StartLevel called with no config assigned!", this);
            return;
        }

        ValidateEntries(CurrentConfig);

        IsActive = true;
        questionAnswered = false;
        currentQuestionIndex = -1;
        usedIndices.Clear();

        LoadNextQuestion();
    }

    public void StopLevel()
    {
        IsActive = false;

        if (soundCoroutine != null)
        {
            StopCoroutine(soundCoroutine);
            soundCoroutine = null;
        }

        // Cancel only question-flow invokes (blanket CancelInvoke would also
        // cancel the pending HideFeedback, leaving "Correct!"/"Wrong!"
        // stuck on screen over the end panel / next run).
        CancelInvoke(nameof(LoadNextQuestion));
        CancelInvoke(nameof(LoadNewRandomQuestion));
        CancelInvoke(nameof(ReplayQuestionSound));
        HideFeedback();
    }

    /// <summary>Returns live choices to the spawner pool and resets its flags.</summary>
    public void ResetSpawnItems() => spawner?.ResetSpawn();

    public void OnCollected(GameObject collectedPrefabRef, bool isCorrect)
    {
        if (!IsActive || CurrentQuestion == null || CurrentConfig == null)
            return;
        if (questionAnswered)
            return;

        float feedbackDuration = CurrentConfig.feedbackDuration;

        if (isCorrect)
        {
            questionAnswered = true;
            WaitingForCollect = false;

            if (soundCoroutine != null)
            {
                StopCoroutine(soundCoroutine);
                soundCoroutine = null;
            }

            GameManager.Instance?.AddScore(CurrentConfig.correctScoreValue);
            ProgressSlider.instance?.addProgress(CurrentConfig.progressStep);
            ShowFeedback("Correct!", true);

            spawner?.ResetSpawn();

            Invoke(nameof(LoadNextQuestion), feedbackDuration + 0.3f);
        }
        else
        {
            GameManager.Instance?.AddScore(-CurrentConfig.wrongScorePenalty);
            ShowFeedback("Wrong!", false);

            spawner?.ResetSpawn();

            if (soundCoroutine == null)
            {
                if (CurrentConfig.wrongBehaviour == WrongAnswerBehaviour.ReplaySameQuestion)
                    Invoke(nameof(ReplayQuestionSound), feedbackDuration + 0.3f);
                else
                    Invoke(nameof(LoadNewRandomQuestion), feedbackDuration + 0.3f);
            }
        }
    }

    /// <summary>
    /// Called when a collectible scrolls off screen without being collected.
    /// If it was the last one in the batch, loads a new question.
    /// </summary>
    public void OnCollectibleMissed(GameObject missed)
    {
        if (!IsActive)
            return;

        // Tracked by the spawner's pool instead of a scene-wide Find scan.
        int count = spawner != null
            ? spawner.CountActiveExcluding(missed)
            : (QuizCollectibleSpawner.Instance != null
                ? QuizCollectibleSpawner.Instance.CountActiveExcluding(missed)
                : 0);

        if (count == 0)
        {
            spawner?.ResetSpawn();
            if (soundCoroutine != null)
            {
                StopCoroutine(soundCoroutine);
                soundCoroutine = null;
            }
            questionAnswered = false;
            CancelInvoke(nameof(LoadNextQuestion));
            CancelInvoke(nameof(LoadNewRandomQuestion));
            CancelInvoke(nameof(ReplayQuestionSound));
            Invoke(nameof(LoadNewRandomQuestion), 0.5f);
        }
    }

    public GameObject GetCorrectPrefab()
    {
        return CurrentQuestion?.prefab;
    }

    /// <summary>
    /// Returns N wrong entries by INDEX comparison, not prefab reference.
    /// This prevents the bug where two entries with similar references slip through.
    /// </summary>
    public List<QuizEntry> GetWrongEntries(int count)
    {
        var wrong = new List<QuizEntry>();
        var pool = new List<QuizEntry>();

        if (CurrentConfig?.entries == null)
            return wrong;

        var entries = CurrentConfig.entries;
        for (int i = 0; i < entries.Length; i++)
        {
            if (i == currentQuestionIndex)
                continue;
            if (entries[i] == null || entries[i].prefab == null)
                continue;

            pool.Add(entries[i]);
        }

        // Shuffle pool
        for (int i = pool.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (pool[i], pool[j]) = (pool[j], pool[i]);
        }

        int take = Mathf.Min(count, pool.Count);

        for (int i = 0; i < take; i++)
            wrong.Add(pool[i]);

        if (wrong.Count < count)
        {
            Debug.LogWarning(
                $"{LogPrefix} Only {wrong.Count} wrong entries available, needed {count}. Add more entries to the LevelConfig."
            );
        }

        return wrong;
    }

    // ── Private ────────────────────────────────────────────────────

    private void LoadNewRandomQuestion()
    {
        var entries = CurrentConfig?.entries;
        if (entries == null || entries.Length == 0)
            return;

        questionAnswered = false;
        WaitingForCollect = false;

        int idx;
        int safety = 0;

        do
        {
            idx = Random.Range(0, entries.Length);
            safety++;
        } while (idx == currentQuestionIndex && entries.Length > 1 && safety < 100);

        currentQuestionIndex = idx;
        CurrentQuestion = entries[idx];

        if (CurrentQuestion == null || CurrentQuestion.prefab == null)
        {
            Debug.LogError($"{LogPrefix} Entry [{idx}] has no prefab assigned!");
            return;
        }
        if (CurrentQuestion.sound == null)
            Debug.LogWarning($"{LogPrefix} Entry [{idx}] has no sound assigned!");

        Debug.Log($"{LogPrefix} New random question: entry[{idx}] prefab={CurrentQuestion.prefab.name}");

        if (soundCoroutine != null)
        {
            StopCoroutine(soundCoroutine);
            soundCoroutine = null;
        }

        soundCoroutine = StartCoroutine(PlayQuestionSoundRepeat(CurrentConfig.initialDelay));
    }

    private void LoadNextQuestion()
    {
        var entries = CurrentConfig?.entries;
        if (entries == null || entries.Length == 0)
        {
            Debug.LogError($"{LogPrefix} No entries assigned in Inspector!");
            return;
        }

        questionAnswered = false;
        WaitingForCollect = false;

        if (usedIndices.Count >= entries.Length)
            usedIndices.Clear();

        int idx;
        int safety = 0;

        do
        {
            idx = Random.Range(0, entries.Length);
            safety++;
        } while (usedIndices.Contains(idx) && safety < 100);

        usedIndices.Add(idx);
        currentQuestionIndex = idx;
        CurrentQuestion = entries[idx];

        if (CurrentQuestion == null || CurrentQuestion.prefab == null)
        {
            Debug.LogError($"{LogPrefix} Entry [{idx}] has no prefab assigned!");
            return;
        }

        if (CurrentQuestion.sound == null)
            Debug.LogWarning($"{LogPrefix} Entry [{idx}] has no sound assigned!");

        Debug.Log($"{LogPrefix} Question: entry[{idx}] prefab={CurrentQuestion.prefab.name}");

        if (soundCoroutine != null)
        {
            StopCoroutine(soundCoroutine);
            soundCoroutine = null;
        }

        soundCoroutine = StartCoroutine(PlayQuestionSoundRepeat(CurrentConfig.initialDelay));
    }

    private IEnumerator PlayQuestionSoundRepeat(float startDelay)
    {
        yield return new WaitForSeconds(startDelay);

        for (int i = 0; i < CurrentConfig.soundRepeatCount; i++)
        {
            if (CurrentQuestion?.sound != null)
                audioSource.PlayOneShot(CurrentQuestion.sound);

            float clipLen = CurrentQuestion?.sound != null ? CurrentQuestion.sound.length : 0.5f;
            yield return new WaitForSeconds(clipLen + CurrentConfig.repeatInterval);
        }

        soundCoroutine = null;
        WaitingForCollect = true;

        spawner?.TriggerSpawn();
    }

    private void ReplayQuestionSound()
    {
        if (soundCoroutine != null)
            return;

        soundCoroutine = StartCoroutine(ReplaySoundOnly());
    }

    private IEnumerator ReplaySoundOnly()
    {
        // Clear leftover collectibles first (pooled release, no Find scan)
        spawner?.DespawnAllItems();

        for (int i = 0; i < CurrentConfig.soundRepeatCount; i++)
        {
            if (CurrentQuestion?.sound != null)
                audioSource.PlayOneShot(CurrentQuestion.sound);

            float clipLen = CurrentQuestion?.sound != null ? CurrentQuestion.sound.length : 0.5f;
            yield return new WaitForSeconds(clipLen + CurrentConfig.repeatInterval);
        }

        soundCoroutine = null;
        WaitingForCollect = true;

        spawner?.TriggerSpawn();
    }

    private void ShowFeedback(string message, bool correct)
    {
        if (feedbackText == null)
            return;

        feedbackText.text = message;
        feedbackText.color = correct ? Color.green : Color.red;
        feedbackText.gameObject.SetActive(true);

        float duration = CurrentConfig != null ? CurrentConfig.feedbackDuration : 1f;
        Invoke(nameof(HideFeedback), duration);
    }

    private void HideFeedback()
    {
        if (feedbackText != null)
            feedbackText.gameObject.SetActive(false);
    }

#if UNITY_EDITOR

    [ContextMenu("Auto Build Entries From Config Folders")]
    private void AutoBuildEntriesFromConfigFolders()
    {
        LevelConfig config = CurrentConfig != null ? CurrentConfig : initialConfig;
        if (config == null)
        {
            Debug.LogError($"{LogPrefix} No config assigned — assign initialConfig first.");
            return;
        }
        if (string.IsNullOrWhiteSpace(config.prefabFolderPath) || string.IsNullOrWhiteSpace(config.soundFolderPath))
        {
            Debug.LogError($"{LogPrefix} Config folders not set (prefabFolderPath / soundFolderPath on '{config.name}').");
            return;
        }

        string soundFolder = config.soundFolderPath.Replace("\\", "/").ToLower();

        string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { config.prefabFolderPath });
        List<GameObject> prefabList = prefabGuids
            .Select(guid => AssetDatabase.GUIDToAssetPath(guid))
            .Where(path =>
            {
                string fixedPath = path.Replace("\\", "/").ToLower();
                return !fixedPath.Contains(soundFolder);
            })
            .Select(path => AssetDatabase.LoadAssetAtPath<GameObject>(path))
            .Where(prefab => prefab != null)
            .ToList();

        string[] audioGuids = AssetDatabase.FindAssets("t:AudioClip", new[] { config.soundFolderPath });
        List<AudioClip> soundList = audioGuids
            .Select(guid => AssetDatabase.GUIDToAssetPath(guid))
            .Select(path => AssetDatabase.LoadAssetAtPath<AudioClip>(path))
            .Where(clip => clip != null)
            .ToList();

        if (prefabList.Count == 0)
        {
            Debug.LogError($"{LogPrefix} No prefabs found inside '{config.prefabFolderPath}'.");
            return;
        }
        if (soundList.Count == 0)
        {
            Debug.LogError($"{LogPrefix} No sounds found inside '{config.soundFolderPath}'.");
            return;
        }

        // Pair by leading catalogue number, NOT by list position (see Phase 1):
        // alphabetical pairing silently shifts entries after a missing/extra/
        // split file. On any ambiguity, abort WITHOUT touching config.entries.
        var prefabByNumber = new Dictionary<int, GameObject>();
        var errors = new List<string>();

        foreach (var prefab in prefabList)
        {
            if (!EntryNumbering.TryGetLeadingNumber(prefab.name, out int num))
            {
                Debug.LogWarning($"{LogPrefix} Prefab '{prefab.name}' has no leading number — skipped.");
                continue;
            }
            if (prefabByNumber.ContainsKey(num))
                errors.Add($"Duplicate prefab number {num}: '{prefabByNumber[num].name}' and '{prefab.name}'.");
            else
                prefabByNumber[num] = prefab;
        }

        var soundsByNumber = new Dictionary<int, List<AudioClip>>();
        foreach (var clip in soundList)
        {
            if (!EntryNumbering.TryGetLeadingNumber(clip.name, out int num))
            {
                Debug.LogWarning($"{LogPrefix} Sound '{clip.name}' has no leading number — ignored.");
                continue;
            }
            if (!soundsByNumber.TryGetValue(num, out var list))
                soundsByNumber[num] = list = new List<AudioClip>();
            list.Add(clip);
        }

        var numbers = new List<int>(prefabByNumber.Keys);
        numbers.Sort();

        foreach (int num in numbers)
        {
            if (!soundsByNumber.TryGetValue(num, out var clips))
                errors.Add($"No sound numbered {num} for prefab '{prefabByNumber[num].name}'.");
            else if (clips.Count > 1)
                errors.Add($"Prefab '{prefabByNumber[num].name}' (number {num}) matches {clips.Count} sounds at that number — rename them to unique numbers first.");
        }

        if (errors.Count > 0)
        {
            foreach (var e in errors)
                Debug.LogError($"{LogPrefix} AutoBuild aborted — " + e);
            Debug.LogError($"{LogPrefix} AutoBuild aborted: config entries were NOT changed. Fix the file numbers/names, then re-run.");
            return;
        }

        config.entries = new QuizEntry[numbers.Count];

        for (int i = 0; i < numbers.Count; i++)
        {
            int num = numbers[i];
            config.entries[i] = new QuizEntry { prefab = prefabByNumber[num], sound = soundsByNumber[num][0] };

            Debug.Log($"{LogPrefix} Element {i} (#{num}): Prefab = {prefabByNumber[num].name}, Sound = {soundsByNumber[num][0].name}");
        }

        EditorUtility.SetDirty(config);
        AssetDatabase.SaveAssets();

        Debug.Log($"{LogPrefix} Auto build complete. Created {numbers.Count} entries in '{config.name}'.");
    }

#endif
}
