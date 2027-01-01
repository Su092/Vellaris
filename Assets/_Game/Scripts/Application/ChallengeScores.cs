using System;
using System.Collections.Generic;
using System.IO;
using S.Battle;
using S.Core;
using UnityEngine;

namespace S.AppServices
{
    // Shared across local slots. An incomplete trial never touches this file.
    internal static class ChallengeScores
    {
        internal const int NameLimit = 12;
        static string FileName => Path.Combine(SaveSlots.Folder, "challenge.jsonl");

        // These are the two carried racks at the exit. The bag and the retry loadout
        // are deliberately not part of a score. A level of zero preserves a gap.
        [Serializable]
        internal struct Weapon
        {
            public Part frame;
            public BattleSession.Item[] rack;
        }

        [Serializable]
        internal sealed class Entry
        {
            public string nickname;
            public string mapId;
            public int centiseconds;
            public Weapon[] weapons; // Absent from older records.
        }

        internal static bool Valid(string name) =>
            !string.IsNullOrWhiteSpace(name) && name.Length <= NameLimit;

        internal static int TimeValue(float seconds) => Mathf.RoundToInt(seconds * 100f);
        internal static string Format(int time) => $"{time / 6000:00}:{time / 100 % 60:00}.{time % 100:00}";

        static Weapon[] Capture(BattleSession game)
        {
            var second = game.PracticeWeaponAt(1);
            var weapons = new Weapon[second ? 2 : 1];
            for (int i = 0; i < weapons.Length; i++)
            {
                var gun = game.PracticeWeaponAt(i);
                var rack = BattleSession.Item.Capture(game.RackFor(gun));
                Array.Resize(ref rack, GunStats.For(gun.Frame).Slots);
                weapons[i] = new Weapon { frame = gun.Frame, rack = rack };
            }
            return weapons;
        }

        internal static void Record(string name, float seconds, string mapId, BattleSession game)
        {
            if (!SaveSlots.Enabled || !Valid(name) || !(seconds > 0f)) return;
            try
            {
                Directory.CreateDirectory(SaveSlots.Folder);
                var score = new Entry
                {
                    nickname = name.Trim(), centiseconds = TimeValue(seconds), mapId = mapId,
                    weapons = Capture(game)
                };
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
