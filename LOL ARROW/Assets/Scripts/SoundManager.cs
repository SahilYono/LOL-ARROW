using UnityEngine;

public class SoundManager : MonoBehaviour
{
    public static SoundManager Instance;

    [Header("Audio Source")]
    [Tooltip("Drag the single AudioSource here for Sound Effects.")]
    public AudioSource sfxSource;
    [Tooltip("Drag a second AudioSource here for Background Music.")]
    public AudioSource bgmSource;

    [Header("Sound Effects (SFX) Clips")]
    public AudioClip axeThrowClip;
    public AudioClip axeHitAxeClip;
    public AudioClip fruitCutClip;
    public AudioClip buttonClickClip;
    [Header("Background Music (BGM) Clips")]
    public AudioClip mainMenuBGM;
    private bool isMuted = false;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else
        {
            Destroy(gameObject);
        }
    }

    private void OnEnable()
    {
        PlayBGM(mainMenuBGM);
    }
    public void PlayBGM(AudioClip musicClip, bool loop = true)
    {
        if (bgmSource == null || musicClip == null) return;

        if (bgmSource.clip == musicClip && bgmSource.isPlaying) return;

        bgmSource.clip = musicClip;
        bgmSource.loop = loop;
        bgmSource.mute = isMuted;
        bgmSource.Play();
    }

    public void PlayMainMenuBGM() { PlayBGM(mainMenuBGM); }


    public void PlaySFX(AudioClip clip)
    {
        if (clip != null && !isMuted)
        {
            sfxSource.PlayOneShot(clip);
        }
    }

    public void PlayAxeThrow() { PlaySFX(axeThrowClip); }
    public void PlayAxeHitAxe() { PlaySFX(axeHitAxeClip); }
    public void PlayFruitCut() { PlaySFX(fruitCutClip); }
    public void PlayButtonClick() { PlaySFX(buttonClickClip); }


    public void ToggleAudio(bool muteState)
    {
        isMuted = muteState;
        if (sfxSource != null)
        {
            sfxSource.mute = isMuted;
        }
    }

    public void TriggerVibration()
    {
        Handheld.Vibrate();
    }
}