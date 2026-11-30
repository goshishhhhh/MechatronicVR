using UnityEngine;

namespace Ferry.Game
{
    public static class GameSettings
    {
        public static float Master = 1f, Music = 1f, Effects = 1f, Rocking = 1f, Haptics = 1f;
        public static bool Muted, Windy;
        public static bool InvertPitch = true, InvertRoll;
        public static float BestTime = -1f;
        public static int BestComfort, VoyagesCompleted;

        public static void Load()
        {
            Master = Read("Master"); Music = Read("Music");
            Effects = Read("Effects"); Rocking = Read("Rocking");
            Haptics = Read("Haptics");
            Muted = PlayerPrefs.GetInt("Ferry.Muted", 0) != 0;
            Windy = PlayerPrefs.GetInt("Ferry.Windy", 0) != 0;
            InvertPitch = PlayerPrefs.GetInt("Ferry.InvertPitch", 1) != 0;
            InvertRoll = PlayerPrefs.GetInt("Ferry.InvertRoll", 0) != 0;
            BestTime = PlayerPrefs.GetFloat("Ferry.BestTime", -1f);
            BestComfort = PlayerPrefs.GetInt("Ferry.BestComfort", 0);
            VoyagesCompleted = PlayerPrefs.GetInt("Ferry.Voyages", 0);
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
            PlayerPrefs.SetInt("Ferry.InvertPitch", InvertPitch ? 1 : 0);
            PlayerPrefs.SetInt("Ferry.InvertRoll", InvertRoll ? 1 : 0);
            PlayerPrefs.SetFloat("Ferry.BestTime", BestTime);
            PlayerPrefs.SetInt("Ferry.BestComfort", BestComfort);
            PlayerPrefs.SetInt("Ferry.Voyages", VoyagesCompleted);
            PlayerPrefs.Save();
        }

        public static void Defaults() { Master = Music = Effects = Rocking = Haptics = 1f; Muted = Windy = false; }

        public static bool RecordVoyage(float elapsedSeconds, int comfortPercent)
        {
            VoyagesCompleted++;
            bool newRecord = BestTime < 0f || elapsedSeconds < BestTime || comfortPercent > BestComfort;
            if (BestTime < 0f || elapsedSeconds < BestTime) BestTime = elapsedSeconds;
            if (comfortPercent > BestComfort) BestComfort = comfortPercent;
            Save();
            return newRecord;
        }
    }
}
