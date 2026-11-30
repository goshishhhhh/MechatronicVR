using UnityEngine;

namespace Ferry.Game
{
    public static class GameSettings
    {
        public static float Master = 1f, Music = 1f, Effects = 1f, Rocking = 1f, Haptics = 1f;
        public static bool Muted, Windy;
        public static void Load()
        {
            Master = Read("Master"); Music = Read("Music");
            Effects = Read("Effects"); Rocking = Read("Rocking");
            Haptics = Read("Haptics");
            Muted = PlayerPrefs.GetInt("Ferry.Muted", 0) != 0;
            Windy = PlayerPrefs.GetInt("Ferry.Windy", 0) != 0;
        }
        private static float Read(string key) => Mathf.Clamp01(PlayerPrefs.GetFloat("Ferry." + key, 1f));
        public static void Save()
        {
            PlayerPrefs.SetFloat("Ferry.Master", Master);
            PlayerPrefs.SetFloat("Ferry.Music", Music);
            PlayerPrefs.SetFloat("Ferry.Effects", Effects);
            PlayerPrefs.SetFloat("Ferry.Rocking", Rocking);
            PlayerPrefs.SetFloat("Ferry.Haptics", Haptics);
            PlayerPrefs.SetInt("Ferry.Muted", Muted ? 1 : 0);
            PlayerPrefs.SetInt("Ferry.Windy", Windy ? 1 : 0);
            PlayerPrefs.Save();
        }
        public static void Defaults() { Master = Music = Effects = Rocking = Haptics = 1f; Muted = Windy = false; }
    }
}
