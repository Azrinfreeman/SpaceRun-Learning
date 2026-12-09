using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    [Header("Speed Settings")]
    public float startSpeed = 5f;
    public float maxSpeed = 20f;
    public float speedIncreaseRate = 0.5f;

    [Header("Score")]
    public float scoreMultiplier = 1f;

    [Header("Level")]
    [Tooltip("1 = Level 1, 2 = Level 2, 3 = Level 3")]
    public int currentLevel = 1;

    [Header("Quiz Levels (2 & 3)")]
    [SerializeField] private QuizLevelManager quizLevelManager;
    [SerializeField] private LevelConfig level2Config;
    [SerializeField] private LevelConfig level3Config;

    // Runtime state
    public float CurrentSpeed { get; private set; }
    public float Score { get; private set; }
    public bool IsGameOver { get; set; }

    private float highScore = 0f;

    private UIManager uiManager;
    private PlayerController player;
    private PlayerHealth playerHealth;
    private GroundSpawner groundSpawner;
    private CollectibleSpawner collectibleSpawner;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        // NOTE: highScore is loaded in Start()/StartGame(), after
        // currentLevel is known — loading here would use the default level.
    }

    private string HighScoreKey => $"HighScore_L{currentLevel}";

    private void LoadHighScore()
    {
        if (PlayerPrefs.HasKey(HighScoreKey))
        {
            highScore = PlayerPrefs.GetFloat(HighScoreKey, 0f);
        }
        else if (currentLevel == 1 && PlayerPrefs.HasKey("HighScore"))
        {
            // Migrate the legacy shared key into the Level 1 slot.
            highScore = PlayerPrefs.GetFloat("HighScore", 0f);
        }
        else
        {
            highScore = 0f;
        }
    }

    private void SaveHighScoreIfBeaten()
    {
        if (Score > highScore)
        {
            highScore = Score;
            PlayerPrefs.SetFloat(HighScoreKey, highScore);
            PlayerPrefs.Save();
        }
    }

    void Start()
    {
        uiManager = FindFirstObjectByType<UIManager>();
        player = FindFirstObjectByType<PlayerController>();
        playerHealth = FindFirstObjectByType<PlayerHealth>();
        groundSpawner = FindFirstObjectByType<GroundSpawner>();
        collectibleSpawner = FindFirstObjectByType<CollectibleSpawner>();
        if (quizLevelManager == null)
            quizLevelManager = FindFirstObjectByType<QuizLevelManager>();

        currentLevel = MainMenuManager.SelectedLevel;
        LoadHighScore();
    }

    void Update()
    {
        if (IsGameOver)
            return;

        CurrentSpeed = Mathf.Min(CurrentSpeed + speedIncreaseRate * Time.deltaTime, maxSpeed);
        Score += CurrentSpeed * scoreMultiplier * Time.deltaTime;

        uiManager?.UpdateScore(Score);
    }

    public void AddScore(float amount)
    {
        if (IsGameOver)
            return;
        Score = Mathf.Max(0f, Score + amount);
        uiManager?.UpdateScore(Score);
    }

    public void StartGame()
    {
        // Level may have changed (menu selection / RestartGame).
        currentLevel = MainMenuManager.SelectedLevel;
        LoadHighScore();

        IsGameOver = false;
        CurrentSpeed = startSpeed;
        Score = 0f;

        uiManager?.ShowGame();
        uiManager?.UpdateScore(0f);
        uiManager?.UpdateHighScore(highScore);

        // One quiz manager, config swapped per level (was an if-chain over
        // two duplicated manager classes).
        quizLevelManager?.StopLevel();
        if (currentLevel == 2)
            StartQuizLevel(level2Config, 2);
        else if (currentLevel == 3)
            StartQuizLevel(level3Config, 3);

        if (collectibleSpawner != null)
            collectibleSpawner.gameObject.SetActive(currentLevel == 1);
    }

    /// <summary>
    /// Starts a quiz level by config. A null config is a wiring error and
    /// must NOT fall back to whatever config the manager already holds
    /// (that silently plays the previous level's content).
    /// </summary>
    private void StartQuizLevel(LevelConfig config, int level)
    {
        if (config == null)
        {
            Debug.LogError(
                $"[GameManager] Level {level} selected but its LevelConfig is not assigned " +
                $"(level{level}Config on GameManager). Quiz level not started.", this);
            return;
        }

        quizLevelManager?.StartLevel(config);
    }

    public void GameOver() => EndGame(completed: false);

    public void GameComplete() => EndGame(completed: true);

    /// <summary>Shared end-of-game path (was duplicated in GameOver/GameComplete).</summary>
    private void EndGame(bool completed)
    {
        if (IsGameOver)
            return; // idempotent — never fire twice in one round

        IsGameOver = true;

        quizLevelManager?.StopLevel();

        SaveHighScoreIfBeaten();

        if (completed)
            uiManager?.ShowGameCompleted(Score, highScore);
        else
            uiManager?.ShowGameOver(Score, highScore);
    }

    public void RestartGame()
    {
        if (player != null)
        {
            player.transform.position = new Vector3(-4.3f, 0f, 0f);
            player.ResetPlayer();

            var anim = player.GetComponent<Animator>();
            if (anim != null)
                anim.Play("CharacterRun");
        }

        currentLevel = MainMenuManager.SelectedLevel;

        playerHealth?.ResetHealth();
        groundSpawner?.ResetSpawner();
        collectibleSpawner?.ResetSpawner();

        // ResetSpawnItems() returns live quiz choices to the pool —
        // no scene-wide Find/Destroy sweep needed here anymore.
        quizLevelManager?.ResetSpawnItems();
        quizLevelManager?.StopLevel();

        if (uiManager != null)
        {
            uiManager.gameCompletePanel.SetActive(false);
            uiManager.gameOverPanel.SetActive(false);
        }

        // FIX: Use ResetSlider() instead of manually zeroing the value.
        // ResetSlider() also stops any in-progress coroutine and resets
        // isFull, so GameComplete() won't fire again immediately on restart.
        ProgressSlider.instance?.ResetSlider();

        StartGame();
    }

    public void GoHome()
    {
        quizLevelManager?.StopLevel();
        SceneManager.LoadScene("Menu");
    }
}