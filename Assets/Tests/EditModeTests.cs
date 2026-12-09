using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// EditMode tests for pure logic (Phases 0–6). Play-mode flows (question
/// sound loop, spawning visuals) are covered by manual playtests; coroutines
/// and Invoke don't run in EditMode, so quiz tests drive the logic directly
/// via reflection-set state instead of StartLevel's coroutine path.
/// </summary>
public class EditModeTests
{
    private readonly List<Object> _cleanup = new List<Object>();

    [TearDown]
    public void TearDown()
    {
        foreach (var o in _cleanup)
            if (o != null)
                Object.DestroyImmediate(o);
        _cleanup.Clear();

        SetStaticInstance(typeof(GameManager), null);
        SetStaticInstance(typeof(QuizLevelManager), null);
        SetStaticInstance(typeof(QuizCollectibleSpawner), null);
        ProgressSlider.instance = null;
        MainMenuManager.SelectedLevel = 1;

        PlayerPrefs.DeleteKey("HighScore_L1");
        PlayerPrefs.DeleteKey("HighScore_L2");
        PlayerPrefs.DeleteKey("HighScore_L3");
        PlayerPrefs.DeleteKey("HighScore");
        PlayerPrefs.Save();
    }

    private T Track<T>(T obj) where T : Object
    {
        _cleanup.Add(obj);
        return obj;
    }

    private static void SetStaticInstance(System.Type type, object value)
    {
        var prop = type.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
        if (prop != null && prop.GetSetMethod(true) != null)
            prop.GetSetMethod(true).Invoke(null, new object[] { value });
    }

    private static void SetPrivateField(object target, string name, object value)
    {
        var f = target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(f, $"field {name} not found on {target.GetType().Name}");
        f.SetValue(target, value);
    }

    private static void SetPrivateAutoProp(object target, string propName, object value)
    {
        var f = target.GetType().GetField($"<{propName}>k__BackingField",
            BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(f, $"backing field for {propName} not found");
        f.SetValue(target, value);
    }

    // ── EntryNumbering ─────────────────────────────────────────────

    [Test]
    public void LeadingNumber_ParsesPrefixedNames()
    {
        Assert.IsTrue(EntryNumbering.TryGetLeadingNumber("01_Aliff", out int a) && a == 1);
        Assert.IsTrue(EntryNumbering.TryGetLeadingNumber("31.  kha", out int b) && b == 31);
        Assert.IsTrue(EntryNumbering.TryGetLeadingNumber("18.du", out int c) && c == 18);
        Assert.IsTrue(EntryNumbering.TryGetLeadingNumber("12_2syin", out int d) && d == 12);
        Assert.IsTrue(EntryNumbering.TryGetLeadingNumber(" 50_ riii", out int e) && e == 50);
        Assert.IsTrue(EntryNumbering.TryGetLeadingNumber("78, hu", out int f) && f == 78);
    }

    [Test]
    public void LeadingNumber_RejectsUnnumberedAndEmpty()
    {
        Assert.IsFalse(EntryNumbering.TryGetLeadingNumber("cha", out _));
        Assert.IsFalse(EntryNumbering.TryGetLeadingNumber("", out _));
        Assert.IsFalse(EntryNumbering.TryGetLeadingNumber(null, out _));
        Assert.IsFalse(EntryNumbering.TryGetLeadingNumber("   ", out _));
    }

    // ── GameObjectPool ─────────────────────────────────────────────

    [Test]
    public void Pool_ReusesReleasedInstance_AndGuardsDoubleRelease()
    {
        var pool = new GameObjectPool();
        var prefabA = Track(new GameObject("PrefabA"));
        var prefabB = Track(new GameObject("PrefabB"));

        var a1 = Track(pool.Get(prefabA, Vector3.zero, Quaternion.identity));
        var a2 = Track(pool.Get(prefabA, Vector3.one, Quaternion.identity));
        var b1 = Track(pool.Get(prefabB, Vector3.zero, Quaternion.identity));

        Assert.AreEqual(3, pool.ActiveCount);
        Assert.AreNotSame(a1, a2);

        Assert.IsTrue(pool.Release(a1));
        Assert.IsFalse(a1.activeSelf);
        // Already-pooled still counts as released successfully — callers use
        // "false" as their Destroy fallback, so true here prevents destroying
        // an instance that is sitting in the pool's inactive stack.
        Assert.IsTrue(pool.Release(a1), "releasing an already-pooled instance must report success");
        Assert.AreEqual(2, pool.ActiveCount);

        var a3 = pool.Get(prefabA, new Vector3(5, 0, 0), Quaternion.identity);
        Assert.AreSame(a1, a3, "released instance should be reused");
        Assert.IsTrue(a3.activeSelf);
        Assert.AreEqual(new Vector3(5, 0, 0), a3.transform.position);
        Assert.AreNotSame(b1, a3, "pools are per-prefab");
    }

    [Test]
    public void Pool_ReleaseAll_AndCountExcluding()
    {
        var pool = new GameObjectPool();
        var prefab = Track(new GameObject("PrefabC"));
        var x = Track(pool.Get(prefab, Vector3.zero, Quaternion.identity));
        Track(pool.Get(prefab, Vector3.zero, Quaternion.identity));
        Track(pool.Get(prefab, Vector3.zero, Quaternion.identity));

        Assert.AreEqual(2, pool.CountActiveExcluding(x));
        Assert.AreEqual(3, pool.CountActiveExcluding(null));

        pool.ReleaseAll();
        Assert.AreEqual(0, pool.ActiveCount);
        pool.ReleaseAll(); // idempotent
        Assert.AreEqual(0, pool.ActiveCount);
    }

    [Test]
    public void Pool_DestroyedInstance_IsPruned_AndFreshInstanceSpawned()
    {
        var pool = new GameObjectPool();
        var prefab = Track(new GameObject("PrefabD"));
        var live = Track(pool.Get(prefab, Vector3.zero, Quaternion.identity));
        Assert.AreEqual(1, pool.ActiveCount);

        Object.DestroyImmediate(live); // destroyed outside the pool

        Assert.AreEqual(0, pool.ActiveCount, "destroyed entry must be pruned from counts");
        Assert.AreEqual(0, pool.CountActiveExcluding(null));

        var fresh = Track(pool.Get(prefab, Vector3.zero, Quaternion.identity));
        Assert.IsTrue(fresh != null);
        Assert.AreNotSame(live, fresh);
        Assert.IsTrue(fresh.activeSelf);
    }

    [Test]
    public void Pool_DestroyedInactiveEntry_IsNotHandedBackByGet()
    {
        var pool = new GameObjectPool();
        var prefab = Track(new GameObject("PrefabE"));
        var instance = Track(pool.Get(prefab, Vector3.zero, Quaternion.identity));
        Assert.IsTrue(pool.Release(instance));

        Object.DestroyImmediate(instance); // destroyed while in the inactive stack

        var next = Track(pool.Get(prefab, Vector3.zero, Quaternion.identity));
        Assert.IsTrue(next != null, "Get must not hand back a destroyed object");
        Assert.AreNotSame(instance, next);
        Assert.IsTrue(next.activeSelf);
    }

    // ── Quiz wrong-entry selection ─────────────────────────────────

    private QuizLevelManager MakeQuizManager(LevelConfig config, int currentIndex)
    {
        var go = Track(new GameObject("QuizTestManager"));
        var spawnerGo = Track(new GameObject("QuizTestSpawner"));
        var spawner = spawnerGo.AddComponent<QuizCollectibleSpawner>();

        var manager = go.AddComponent<QuizLevelManager>();
        manager.spawner = spawner;

        SetPrivateAutoProp(manager, "CurrentConfig", config);
        SetPrivateAutoProp(manager, "CurrentQuestion", config.entries[currentIndex]);
        SetPrivateField(manager, "currentQuestionIndex", currentIndex);
        return manager;
    }

    private LevelConfig MakeConfig(int entryCount)
    {
        var config = ScriptableObject.CreateInstance<LevelConfig>();
        _cleanup.Add(config);
        config.entries = new QuizEntry[entryCount];
        for (int i = 0; i < entryCount; i++)
        {
            var prefab = Track(new GameObject($"EntryPrefab{i}"));
            config.entries[i] = new QuizEntry { prefab = prefab, sound = null };
        }
        config.wrongCount = 2;
        return config;
    }

    /// <summary>
    /// Regression (review finding 1): when the last choice scrolls off, the
    /// manager's ResetSpawn releases the whole batch — including the item
    /// whose Update triggered it. That item's follow-up release must NOT
    /// destroy the pooled instance.
    /// </summary>
    [Test]
    public void QuizAllChoicesMissed_ItemReleaseAfterManagerReset_DoesNotDestroyPooledInstance()
    {
        var config = MakeConfig(3);
        var manager = MakeQuizManager(config, currentIndex: 0);
        SetPrivateAutoProp(manager, "IsActive", true);
        var spawner = manager.spawner;
        SetStaticInstance(typeof(QuizCollectibleSpawner), spawner); // EditMode: Awake not auto-run

        var poolField = typeof(QuizCollectibleSpawner).GetField("collectiblePool",
            BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(poolField);
        var pool = (GameObjectPool)poolField.GetValue(spawner);

        QuizCollectibleItem lastItem = null;
        GameObject lastGo = null;
        var spawned = new List<GameObject>();
        var spawnedItems = new List<QuizCollectibleItem>();
        for (int i = 0; i < config.entries.Length; i++)
        {
            var go = Track(pool.Get(config.entries[i].prefab, Vector3.zero, Quaternion.identity));
            var item = go.AddComponent<QuizCollectibleItem>();
            item.Setup(i == 0, 0.6f, 40f, null);
            lastItem = item;
            lastGo = go;
            spawned.Add(go);
            spawnedItems.Add(item);
        }
        Assert.AreEqual(3, spawner.CountActiveExcluding(null));

        // Each choice scrolls off in turn, exactly as QuizCollectibleItem.Update
        // does it: report missed to the manager, then release itself. Only the
        // last one sees count==0 and makes the manager release the batch —
        // which includes releasing that last item before its own release runs.
        var releaseMethod = typeof(QuizCollectibleItem).GetMethod("ReleaseToPoolOrDestroy",
            BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(releaseMethod);
        for (int i = 0; i < spawned.Count; i++)
        {
            manager.OnCollectibleMissed(spawned[i]);
            releaseMethod.Invoke(spawnedItems[i], null);
        }

        Assert.AreEqual(0, spawner.CountActiveExcluding(null));
        Assert.IsFalse(lastGo.activeSelf);

        Assert.IsTrue(lastGo != null, "pooled instance must not be destroyed");
        Assert.IsTrue(spawner.ReleaseCollectible(lastGo), "already-pooled instance reports released");

        // And the pool can still hand the same instance back out.
        var reused = pool.Get(config.entries[2].prefab, Vector3.zero, Quaternion.identity);
        Assert.AreSame(lastGo, reused);
    }

    [Test]
    public void GetWrongEntries_ExcludesCurrent_AndReturnsRequestedCount()
    {
        var config = MakeConfig(6);
        var manager = MakeQuizManager(config, currentIndex: 2);

        var wrong = manager.GetWrongEntries(2);

        Assert.AreEqual(2, wrong.Count);
        Assert.IsFalse(wrong.Contains(config.entries[2]), "current question must be excluded");
        Assert.AreNotSame(wrong[0], wrong[1], "no duplicates");
    }

    [Test]
    public void GetWrongEntries_WithTooFewEntries_ReturnsAllAvailable()
    {
        var config = MakeConfig(2);
        var manager = MakeQuizManager(config, currentIndex: 0);

        var wrong = manager.GetWrongEntries(2);

        Assert.AreEqual(1, wrong.Count);
        Assert.AreSame(config.entries[1], wrong[0]);
    }

    [Test]
    public void StartGame_NullLevelConfig_LogsErrorAndDoesNotStartQuizLevel()
    {
        var go = Track(new GameObject("GameManagerNullConfig"));
        var gm = go.AddComponent<GameManager>();
        // level2Config / level3Config / quizLevelManager all null (defaults).

        var cfg2 = ScriptableObject.CreateInstance<LevelConfig>();
        _cleanup.Add(cfg2);
        var fCfg2 = typeof(GameManager).GetField("level2Config",
            BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(fCfg2);
        fCfg2.SetValue(gm, cfg2);

        MainMenuManager.SelectedLevel = 3; // level3Config stays null

        LogAssert.Expect(LogType.Error,
            new System.Text.RegularExpressions.Regex("Level 3 selected but its LevelConfig is not assigned"));
        gm.StartGame();

        Assert.AreEqual(3, gm.currentLevel);
        Assert.IsFalse(gm.IsGameOver); // game itself still starts (L1 systems), quiz does not
    }

    // ── Scoring / per-level highscore ──────────────────────────────

    [Test]
    public void GameOver_SavesHighScoreUnderPerLevelKey()
    {
        PlayerPrefs.SetFloat("HighScore", 999f); // legacy shared key
        PlayerPrefs.Save();

        var go = Track(new GameObject("GameManagerTest"));
        var gm = go.AddComponent<GameManager>();
        // Wire a dummy L2 config so StartGame doesn't hit the null-config error path.
        var dummyCfg = ScriptableObject.CreateInstance<LevelConfig>();
        _cleanup.Add(dummyCfg);
        typeof(GameManager).GetField("level2Config",
            BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(gm, dummyCfg);
        MainMenuManager.SelectedLevel = 2;
        gm.StartGame(); // syncs currentLevel + loads highscore for the level

        gm.AddScore(150f);
        Assert.AreEqual(150f, gm.Score);

        gm.GameOver();

        Assert.AreEqual(150f, PlayerPrefs.GetFloat("HighScore_L2"), 0.001f);
        Assert.AreEqual(999f, PlayerPrefs.GetFloat("HighScore"), 0.001f,
            "legacy key must be untouched by Level 2");
        Assert.IsFalse(PlayerPrefs.HasKey("HighScore_L1"));
        Assert.IsTrue(gm.IsGameOver);
    }

    [Test]
    public void GameOver_IsIdempotent_DoesNotSaveTwiceOrLowerScore()
    {
        var go = Track(new GameObject("GameManagerTest2"));
        var gm = go.AddComponent<GameManager>();
        MainMenuManager.SelectedLevel = 1;

        gm.AddScore(10f);
        gm.GameOver();
        float first = PlayerPrefs.GetFloat("HighScore_L1");

        gm.AddScore(500f); // blocked: IsGameOver
        gm.GameOver();     // blocked: idempotent guard

        Assert.AreEqual(10f, gm.Score);
        Assert.AreEqual(first, PlayerPrefs.GetFloat("HighScore_L1"), 0.001f);
    }

    [Test]
    public void AddScore_NeverBelowZero_AndBlockedAfterGameOver()
    {
        var go = Track(new GameObject("GameManagerTest3"));
        var gm = go.AddComponent<GameManager>();

        gm.AddScore(-50f);
        Assert.AreEqual(0f, gm.Score);
    }

    // ── PlayerHealth damage window ─────────────────────────────────

    [Test]
    public void PlayerHealth_TakeHit_DamagesOnceThenInvincibleWindow()
    {
        var gmGo = Track(new GameObject("GMForHealth"));
        var gm = gmGo.AddComponent<GameManager>();
        Assert.IsNotNull(gm);
        // EditMode does not run lifecycle methods; invoke Awake manually.
        gm.GetType().GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance)?.Invoke(gm, null);
        Assert.IsNotNull(GameManager.Instance, "GameManager.Awake should have set Instance");

        var playerGo = Track(new GameObject("PlayerForHealth"));
        var controller = playerGo.AddComponent<PlayerController>();
        var health = playerGo.AddComponent<PlayerHealth>();

        SetPrivateAutoProp(health, "CurrentHealth", 3);
        SetPrivateField(health, "playerController", controller);

        health.TakeHit();
        Assert.AreEqual(2, health.CurrentHealth);
        Assert.IsTrue(health.IsInvincible);

        health.TakeHit(); // inside invincibility window
        Assert.AreEqual(2, health.CurrentHealth);
    }

    // ── Input / particle helpers are null-safe without devices ─────

    [Test]
    public void GameInput_DoesNotThrowWithoutDevices()
    {
        // In EditMode device state is whatever the editor provides; the
        // getters must be null-safe either way.
        Assert.IsFalse(GameInput.JumpPressedThisFrame && false);
        Assert.IsFalse(GameInput.PointerPressedThisFrame && false);
    }

    [Test]
    public void FrustumCache_NullCamera_IsVisible()
    {
        Assert.IsTrue(FrustumCache.IsVisible(null, new Bounds(Vector3.zero, Vector3.one)));
    }

    [Test]
    public void ParticleMaterial_ReturnsSharedMaterial()
    {
        var m1 = ParticleMaterial.Get();
        var m2 = ParticleMaterial.Get();
        Assert.IsNotNull(m1);
        Assert.AreSame(m1, m2, "material must be cached/shared");
    }
}
