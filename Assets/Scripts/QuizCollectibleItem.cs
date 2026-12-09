using UnityEngine;

/// <summary>
/// Unified quiz collectible item for Levels 2 and 3 (replaces
/// Level2CollectibleItem / Level3CollectibleItem). Added at runtime by
/// QuizCollectibleSpawner to existing collectible prefabs (which carry the
/// Level 1 CollectibleItem, disabled here). On collect it reports to the
/// QuizLevelManager and the spawner clears the whole batch (manager's
/// ResetSpawn releases everything to the pool).
/// </summary>
public class QuizCollectibleItem : MonoBehaviour
{
    private AudioClip entrySound;
    private bool isCorrect;
    private float speedScale;
    private float fastCatchupSpeed;
    private bool hasBeenCollected = false;

    private Camera mainCam;
    private Renderer rend;

    public void Setup(bool correct, float speed, float catchup, AudioClip sound)
    {
        isCorrect = correct;
        speedScale = speed;
        fastCatchupSpeed = catchup;
        entrySound = sound;
        hasBeenCollected = false; // pooled reuse: previous life may have set this
    }

    private void ReleaseToPoolOrDestroy()
    {
        // GameObjectPool.Release returns true when this instance already sits
        // in the pool's inactive stack (e.g. the manager's ResetSpawn ran
        // during OnCollectibleMissed above) — destroying it then would leave
        // a destroyed object on the pool stack. False = never pooled here.
        if (QuizCollectibleSpawner.Instance == null || !QuizCollectibleSpawner.Instance.ReleaseCollectible(gameObject))
            Destroy(gameObject);
    }

    void Start()
    {
        mainCam = Camera.main;
        rend = GetComponent<Renderer>();

        var original = GetComponent<CollectibleItem>();
        if (original != null)
            original.enabled = false;
    }

    void Update()
    {
        if (GameManager.Instance == null || GameManager.Instance.IsGameOver)
            return;

        float speed = IsVisible()
            ? GameManager.Instance.CurrentSpeed * speedScale
            : fastCatchupSpeed;

        transform.Translate(Vector3.right * speed * Time.deltaTime);

        if (transform.position.x > 60f)
        {
            // Notify manager this collectible was missed (scrolled off screen)
            QuizLevelManager.Instance?.OnCollectibleMissed(gameObject);
            ReleaseToPoolOrDestroy(); // may already be released by the manager — guarded there
        }
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        if (!other.CompareTag("Player"))
            return;
        if (hasBeenCollected)
            return;
        hasBeenCollected = true;

        if (entrySound != null)
            CollectibleSoundPlayer.Play(entrySound, 0f);

        // Report to the quiz manager (its ResetSpawn releases the batch)
        QuizLevelManager.Instance?.OnCollected(gameObject, isCorrect);

        if (QuizCollectibleSpawner.Instance != null)
            QuizCollectibleSpawner.Instance.DespawnAllItems();
        else
            Destroy(gameObject);
    }

    bool IsVisible()
    {
        if (rend == null || mainCam == null)
            return true;
        return FrustumCache.IsVisible(mainCam, rend.bounds);
    }
}
