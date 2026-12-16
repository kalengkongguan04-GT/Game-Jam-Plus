using UnityEngine;

// Taruh di tiap scene (objek kosong) untuk menentukan musik scene itu.
//   - Isi "Music"            : scene ini memutar musik tersebut (musik lama diganti).
//   - Centang "Keep Current" : scene ini MELANJUTKAN musik scene sebelumnya.
//   - Tidak ada SceneMusic   : musik lama memudar lalu berhenti (scene hening).
public class SceneMusic : MonoBehaviour
{
    [SerializeField] private AudioClip music;
    [Tooltip("Centang = jangan ganti dan jangan hentikan musik dari scene sebelumnya.")]
    [SerializeField] private bool keepCurrentMusic = false;

    private void Start()
    {
        if (AudioManager.Instance == null) return;

        if (keepCurrentMusic) AudioManager.Instance.KeepMusic();
        else if (music != null) AudioManager.Instance.PlayMusic(music);
    }
}