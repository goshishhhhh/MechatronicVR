using UnityEngine;

namespace Ferry.Game
{
    public static class GameSettings
    {
        public static float Master = 1f, Music = 1f, Effects = 1f, Rocking = 1f;
        public static bool Muted;
        public static void Load()
        {
            Master = Read("Master"); Music = Read("Music");
            Effects = Read("Effects"); Rocking = Read("Rocking");
            Muted = PlayerPrefs.GetInt("Ferry.Muted", 0) != 0;
        }
        private static float Read(string key) => Mathf.Clamp01(PlayerPrefs.GetFloat("Ferry." + key, 1f));
        public static void Save()
        {
            PlayerPrefs.SetFloat("Ferry.Master", Master);
            PlayerPrefs.SetFloat("Ferry.Music", Music);
            PlayerPrefs.SetFloat("Ferry.Effects", Effects);
            PlayerPrefs.SetFloat("Ferry.Rocking", Rocking);
            PlayerPrefs.SetInt("Ferry.Muted", Muted ? 1 : 0);
            PlayerPrefs.Save();
        }
        public static void Defaults() { Master = Music = Effects = Rocking = 1f; Muted = false; }
    }
}
