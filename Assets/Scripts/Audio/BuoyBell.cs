using UnityEngine;

namespace Ferry.Audio
{
    /// <summary>Колокол на бую: звонит через случайные паузы, слышен в объёме и затухает с расстоянием.</summary>
    [RequireComponent(typeof(AudioSource))]
    public class BuoyBell : MonoBehaviour
    {
        [SerializeField] private Vector2 interval = new Vector2(5.5f, 10f);
        [SerializeField, Range(0f, 1f)] private float volume = 0.32f;

        private AudioSource _source;
        private float _next;

        private void Awake()
        {
            _source = GetComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 1f;
            _source.rolloffMode = AudioRolloffMode.Linear;
            _source.minDistance = 4f;
            _source.maxDistance = 70f;
            _source.pitch = Random.Range(0.93f, 1.08f);
            AudioLevel.SetVolume(_source, volume);
            _next = Time.time + Random.Range(0f, interval.y);
        }

        private void Update()
        {
            if (Ferry.Game.GameMenu.IsBlocking || Time.time < _next)
            {
                return;
            }

            _next = Time.time + Random.Range(interval.x, interval.y);
            _source.Play();
        }
    }
}
