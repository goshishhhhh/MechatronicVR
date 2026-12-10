using Ferry.Game;
using UnityEngine;

namespace Ferry.Audio
{
    [RequireComponent(typeof(AudioSource))]
    public class AudioLevel : MonoBehaviour
    {
        public bool Music { get; set; }
        public bool IgnorePause { get; set; }
        private AudioSource _source;
        private float _baseVolume;
        private void Awake() { _source = GetComponent<AudioSource>(); _baseVolume = _source.volume; }
        public static void SetVolume(AudioSource source, float volume)
        {
            var level = source.GetComponent<AudioLevel>();
            if (level == null) level = source.gameObject.AddComponent<AudioLevel>();
            level._baseVolume = volume;
            level.Apply();
        }
        private void LateUpdate() => Apply();
        private void Apply()
        {
            _source.ignoreListenerPause = Music || IgnorePause;
            _source.volume = _baseVolume * (Music ? GameSettings.Music : GameSettings.Effects);
        }
    }
}
