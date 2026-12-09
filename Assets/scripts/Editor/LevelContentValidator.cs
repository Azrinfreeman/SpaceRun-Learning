using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Audits the prefab↔sound pairing in every LevelConfig asset (the data that
/// ships), independent of which scene is open.
///
/// Checks per entry: null prefab/sound, duplicate prefab/sound, zero/too-short
/// clips, and — as a WARNING only — prefab/sound leading-number mismatch.
/// Suffixes are transliteration variants ("tha"↔"tsa", "qaf"↔"kof") and are
/// deliberately not compared; the leading number is the pairing key. A number
/// mismatch means "verify this pair by ear" (e.g. Level 2 entries after the
/// 12_1sin / 12_2syin split have a known offset).
///
/// Run from: Tools → SpaceRun → Validate Level 2/3/All Content.
/// </summary>
public static class LevelContentValidator
{
    [MenuItem("Tools/SpaceRun/Validate Level 2 Content")]
    public static void ValidateLevel2() => ValidateConfigs(nameHint: "Level2");

    [MenuItem("Tools/SpaceRun/Validate Level 3 Content")]
    public static void ValidateLevel3() => ValidateConfigs(nameHint: "Level3");

    [MenuItem("Tools/SpaceRun/Validate All Content")]
    public static void ValidateAll() => ValidateConfigs(nameHint: null);

    private static void ValidateConfigs(string nameHint)
    {
        string[] guids = AssetDatabase.FindAssets("t:LevelConfig");
        int validated = 0;

        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            LevelConfig config = AssetDatabase.LoadAssetAtPath<LevelConfig>(path);
            if (config == null)
                continue;

            if (nameHint != null && !config.name.Contains(nameHint))
                continue;

            ValidateConfig(config);
            validated++;
        }

        if (validated == 0)
        {
            string what = nameHint != null ? $" matching '{nameHint}'" : "";
            Debug.LogError($"[Validator] No LevelConfig assets{what} found. Expected Assets/Configs/Level2Config and Level3Config.");
        }
    }

    private static void ValidateConfig(LevelConfig config)
    {
        string levelName = config.name;
        int errors = 0, warnings = 0;

        void Error(string msg) { Debug.LogError($"[Validator:{levelName}] {msg}", config); errors++; }
        void Warn(string msg) { Debug.LogWarning($"[Validator:{levelName}] {msg}", config); warnings++; }

        var entries = config.entries;
        if (entries == null || entries.Length == 0)
            Error("No entries assigned — the level has no content to ask questions from.");

        var seenPrefabs = new Dictionary<GameObject, int>();
        var seenSounds = new Dictionary<AudioClip, int>();
        int usablePrefabs = 0;

        if (entries != null)
        {
            for (int i = 0; i < entries.Length; i++)
            {
                GameObject prefab = entries[i] != null ? entries[i].prefab : null;
                AudioClip sound = entries[i] != null ? entries[i].sound : null;

                if (prefab == null)
                    Error($"Entry [{i}]: prefab is null.");
                else
                {
                    usablePrefabs++;
                    if (seenPrefabs.TryGetValue(prefab, out int first))
                        Error($"Entry [{i}]: prefab '{prefab.name}' duplicates entry [{first}].");
                    else
                        seenPrefabs[prefab] = i;
                }

                if (sound == null)
                {
                    Error($"Entry [{i}] ({(prefab != null ? prefab.name : "?")}): sound is null.");
                    continue;
                }

                if (seenSounds.TryGetValue(sound, out int firstSound))
                    Error($"Entry [{i}]: sound '{sound.name}' duplicates entry [{firstSound}].");
                else
                    seenSounds[sound] = i;

                if (sound.length <= 0f)
                    Error($"Entry [{i}] ({sound.name}): clip has zero length.");
                else if (sound.length < 0.2f)
                    Warn($"Entry [{i}] ({sound.name}): clip is only {sound.length:F2}s — possibly truncated.");

                if (prefab != null)
                {
                    bool prefabNumbered = EntryNumbering.TryGetLeadingNumber(prefab.name, out int prefabNumber);
                    bool soundNumbered = EntryNumbering.TryGetLeadingNumber(sound.name, out int soundNumber);

                    if (!prefabNumbered || !soundNumbered)
                        Warn($"Entry [{i}]: unnumbered asset — prefab '{prefab.name}', sound '{sound.name}'. Pairing cannot be number-checked; verify by ear.");
                    else if (prefabNumber != soundNumber)
                        Warn($"Entry [{i}]: number mismatch — prefab '{prefab.name}' (#{prefabNumber}) vs sound '{sound.name}' (#{soundNumber}). Verify this pair BY EAR.");
                }
            }
        }

        int wrongAvailable = (entries != null ? entries.Length : 0) - 1;
        if (config.wrongCount > 0 && wrongAvailable < config.wrongCount)
            Error($"Only {Mathf.Max(0, wrongAvailable)} wrong choices available (entries-1), but {config.wrongCount} are requested per question.");

        if (usablePrefabs == 0 && entries != null && entries.Length > 0)
            Error("Every entry has a null prefab.");

        int count = entries != null ? entries.Length : 0;
        string summary = $"[Validator:{levelName}] {count} entries — {errors} error(s), {warnings} warning(s).";
        if (errors > 0)
            Debug.LogError(summary, config);
        else if (warnings > 0)
            Debug.LogWarning(summary + " Fix errors first; ear-check every warning.", config);
        else
            Debug.Log(summary + " Pairing looks clean.", config);

        EditorGUIUtility.PingObject(config);
    }
}
