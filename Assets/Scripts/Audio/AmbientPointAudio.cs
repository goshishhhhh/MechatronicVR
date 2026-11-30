using UnityEngine;

namespace Ferry.Audio
{
    // Пространственный фоновый звук точки на карте (водопад, костёр).
    [RequireComponent(typeof(AudioSource))]
    public class AmbientPointAudio : MonoBehaviour
    {
        [SerializeField] private float minDistance = 4f;
        [SerializeField] private float maxDistance = 50f;
        [SerializeField, Range(0f, 1f)] private float volume = 0.7f;
        [SerializeField] private float pitch = 1f;
        [SerializeField] private bool randomStartOffset = true;

        private AudioSource _source;

        private void Awake()
        {
            _source = GetComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = true;
            _source.spatialBlend = 1f;
            _source.rolloffMode = AudioRolloffMode.Linear;
            _source.minDistance = minDistance;
            _source.maxDistance = maxDistance;
            _source.pitch = pitch;
            AudioLevel.SetVolume(_source, volume);

            if (_source.clip != null)
            {
                if (randomStartOffset && _source.clip.samples > 0)
                {
                    _source.timeSamples = Random.Range(0, _source.clip.samples);
                }
                _source.Play();
            }
        }
    }
}
