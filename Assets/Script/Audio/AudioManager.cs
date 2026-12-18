using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public class AudioManager : MonoBehaviour
{
    public static AudioManager Instance { get; private set; }

    [Header("Musik latar")]
    [SerializeField] private AudioClip menuMusic;
    [Tooltip("Musik saat countdown waktu hampir habis (Rush Mode).")]
    [SerializeField] private AudioClip rushMusic;
    [Range(0f, 1f)] [SerializeField] private float musicVolume = 0.6f;

    [Header("Pergantian scene")]
    [Tooltip("Centang = saat pindah scene, musik lama dihentikan (memudar) kecuali scene baru menentukan musiknya lewat SceneMusic.")]
    [SerializeField] private bool stopMusicOnSceneChange = true;
    [Tooltip("Lama musik lama memudar sebelum berhenti (detik). 0 = langsung berhenti.")]
    [SerializeField] private float fadeOutTime = 0.8f;

    [Header("Efek suara UI")]
    [SerializeField] private AudioClip clickSound;
    [SerializeField] private AudioClip hoverSound;
    [SerializeField] private AudioClip panelSound;   // suara tiap panel cutscene
    [Range(0f, 1f)] [SerializeField] private float sfxVolume = 1f;

    private AudioSource musicSource;
    private AudioSource sfxSource;

    private string lastSceneName;
    private bool musicClaimed;       // true = scene yang aktif sudah menentukan musiknya (PlayMusic / KeepMusic)
    private Coroutine fadeRoutine;
    private AudioClip normalMusic;
    public bool IsRushMode { get; private set; }

    private void Awake()
    {
        // Hanya boleh ada satu AudioManager
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);

        musicSource = gameObject.AddComponent<AudioSource>();
        musicSource.loop = true;
        musicSource.playOnAwake = false;
        musicSource.volume = musicVolume;

        sfxSource = gameObject.AddComponent<AudioSource>();
        sfxSource.playOnAwake = false;

        lastSceneName = SceneManager.GetActiveScene().name;
        SceneManager.sceneLoaded += OnSceneLoaded;

        PlayMusic(menuMusic);
    }

    private void OnDestroy()
    {
        if (Instance == this) SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    // ---------- Pergantian scene ----------
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;
        if (scene.name == lastSceneName) return;   // scene yang sama dimuat ulang: musik dibiarkan
        lastSceneName = scene.name;

        musicClaimed = false;
        IsRushMode = false;
        if (stopMusicOnSceneChange) StartCoroutine(StopMusicIfUnclaimed());
    }

    // Beri waktu scene baru untuk menentukan musiknya (SceneMusic jalan di Start). Kalau tidak ada yang menentukan, musik lama dihentikan.
    private IEnumerator StopMusicIfUnclaimed()
    {
        yield return null;
        yield return null;
        if (musicClaimed) yield break;

        if (fadeOutTime <= 0f) StopMusic();
        else fadeRoutine = StartCoroutine(FadeOutRoutine());
    }

    private IEnumerator FadeOutRoutine()
    {
        float start = musicSource.volume;
        float t = 0f;
        while (t < fadeOutTime)
        {
            t += Time.unscaledDeltaTime;
            musicSource.volume = Mathf.Lerp(start, 0f, t / fadeOutTime);
            yield return null;
        }
        musicSource.Stop();
        musicSource.volume = musicVolume;
        fadeRoutine = null;
    }

    private void CancelFade()
    {
        if (fadeRoutine != null)
        {
            StopCoroutine(fadeRoutine);
            fadeRoutine = null;
        }
    }

    // ---------- Musik ----------
    public void PlayMusic(AudioClip clip)
    {
        if (clip == null) return;

        musicClaimed = true;
        normalMusic = clip;
        IsRushMode = false;
        CancelFade();
        musicSource.volume = musicVolume;

        if (musicSource.clip == clip && musicSource.isPlaying) return;
        musicSource.clip = clip;
        musicSource.Play();
    }

    // Beralih ke BGM Rush (misal saat countdown tersisa <= 10 detik), lalu kembali ke normalMusic saat dimatikan.
    public void SetRushMode(bool active)
    {
        if (active == IsRushMode) return;
        IsRushMode = active;

        if (active)
        {
            if (rushMusic == null) return;
            CancelFade();
            musicSource.volume = musicVolume;
            if (musicSource.clip != rushMusic || !musicSource.isPlaying)
            {
                musicSource.clip = rushMusic;
                musicSource.Play();
            }
        }
        else
        {
            if (normalMusic == null) return;
            CancelFade();
            musicSource.volume = musicVolume;
            if (musicSource.clip != normalMusic || !musicSource.isPlaying)
            {
                musicSource.clip = normalMusic;
                musicSource.Play();
            }
        }
    }

    // Dipanggil scene yang ingin MELANJUTKAN musik dari scene sebelumnya (tidak dihentikan)
    public void KeepMusic()
    {
        musicClaimed = true;
        CancelFade();
        musicSource.volume = musicVolume;
    }

    public void StopMusic()
    {
        IsRushMode = false;
        CancelFade();
        musicSource.Stop();
        musicSource.volume = musicVolume;
    }

    // ---------- Efek suara ----------
    public void PlayClick() { Play(clickSound); }
    public void PlayHover() { Play(hoverSound); }
    public void PlayPanel() { Play(panelSound); }
    public void PlaySfx(AudioClip clip) { Play(clip); }

    private void Play(AudioClip clip)
    {
        if (clip != null) sfxSource.PlayOneShot(clip, sfxVolume);
    }
}