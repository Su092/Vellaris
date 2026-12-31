using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace S.AppServices
{
    // Shared across local slots. An incomplete trial never touches this file.
    internal static class ChallengeScores
    {
        internal const int NameLimit = 12;
        static string FileName => Path.Combine(SaveSlots.Folder, "challenge.jsonl");

        [Serializable]
        internal sealed class Entry
        {
            public string nickname;
            public int centiseconds;
        }

        internal static bool Valid(string name) =>
            !string.IsNullOrWhiteSpace(name) && name.Length <= NameLimit;

        internal static int TimeValue(float seconds) => Mathf.RoundToInt(seconds * 100f);
        internal static string Format(int time) => $"{time / 6000:00}:{time / 100 % 60:00}.{time % 100:00}";

        internal static void Record(string name, float seconds)
        {
            if (!SaveSlots.Enabled || !Valid(name) || !(seconds > 0f)) return;
            try
            {
                Directory.CreateDirectory(SaveSlots.Folder);
                var score = new Entry { nickname = name.Trim(), centiseconds = TimeValue(seconds) };
                File.AppendAllText(FileName, JsonUtility.ToJson(score) + "\n");
            }
            catch (Exception ex) { Debug.LogWarning("挑战成绩保存失败  " + ex.Message); }
        }

        internal static List<Entry> Read()
        {
            var scores = new List<Entry>();
            if (!SaveSlots.Enabled || !File.Exists(FileName)) return scores;
            try
            {
                foreach (string line in File.ReadLines(FileName))
                {
                    Entry score;
                    try { score = JsonUtility.FromJson<Entry>(line); }
                    catch (ArgumentException) { continue; }
                    if (score != null && Valid(score.nickname) && score.centiseconds > 0) scores.Add(score);
                }
            }
            catch (Exception ex) { Debug.LogWarning("挑战成绩读取失败  " + ex.Message); }
            scores.Sort((a, b) => a.centiseconds.CompareTo(b.centiseconds));
            return scores;
        }
    }
}
