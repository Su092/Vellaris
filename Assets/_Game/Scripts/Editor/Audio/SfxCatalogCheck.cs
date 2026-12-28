using System;
using System.IO;
using System.Linq;
using S.Core;
using S.Core.Balance;
using UnityEditor;
using UnityEngine;

namespace S.EditorTools.Audio
{
    public static class SfxCatalogCheck
    {
        [MenuItem("Tools/Validation/SFX Catalog Regression")]
        public static void Run()
        {
            SfxCatalogBuilder.Check();
            var catalog = Resources.Load<SfxCatalog>("Audio/SfxCatalog");
            if (!catalog || catalog.rules.Length != 17 || catalog.rules.Select(r => r.eventId).Distinct().Count() != 15 ||
                catalog.rules.SelectMany(r => r.clips).Distinct().Count() != 37)
                throw new InvalidDataException("首批音效覆盖不完整");
            string key = GameDataCatalog.Current.GetWeapon(Part.DewCore).WeaponAssetKey;
            if (catalog.rules[(int)SfxId.Flute1P].selector != key + "@1P" ||
                catalog.rules[(int)SfxId.Flute3P].selector != key + "@3P")
                throw new InvalidDataException("SfxEvents.tsv 与 Weapons.tsv 的青鳍哨机架不匹配");

            string groups = File.ReadAllText(SfxCatalogBuilder.Buses);
            string events = File.ReadAllText(SfxCatalogBuilder.Events);
            var temp = ScriptableObject.CreateInstance<SfxCatalog>();
            try
            {
                void Reject(string buses, string rules, string name)
                {
                    try { SfxCatalogBuilder.Compile(temp, buses, rules); }
                    catch (FormatException) { return; }
                    catch (InvalidDataException) { return; }
                    throw new InvalidOperationException("Accepted invalid SFX data: " + name);
                }
                string Change(string id, string column, string value, bool bus = false)
                {
                    var lines = (bus ? groups : events).Replace("\r", "").Split('\n');
                    int i = Array.FindIndex(lines, line => line.StartsWith(id + "\t", StringComparison.Ordinal));
                    var fields = lines[i].Split('\t');
                    fields[Array.IndexOf(lines[0].Split('\t'), column)] = value;
                    lines[i] = string.Join("\t", fields);
                    return string.Join("\n", lines);
                }
                Reject(groups, events.Replace("Card01.wav", "Card00.wav").Replace("Card02.wav", "Card01.wav")
                    .Replace("Card00.wav", "Card02.wav"), "card order");
                Reject(groups, Change("GrassStep", "clips", "Player/Battle_Audio_PlayerStepGrass_01.wav"), "variant");
                Reject(groups, Change("Melee", "pitchMax", "0"), "pitch");
                Reject(groups, Change("BomberWarn", "markers", "0|0.5|0.4|1"), "warning order");
                Reject(groups, Change("RollStart", "id", "RollUnfold"), "duplicate id");
                Reject(Change("Danger", "capacity", "100", true), events, "voice budget");
                Reject(groups, Change("DewXp", "gain", "NaN"), "finite gain");
                Reject(groups, Change("Ranged", "minDistance", "999"), "distance");
            }
            finally { UnityEngine.Object.DestroyImmediate(temp); }
            Debug.Log("SFX EDIT PASS: 15 events, 17 routes, 37 WAVs, 8 negative cases");
        }

        public static void BuildAndCheck()
        {
            SfxCatalogBuilder.Build();
            Run();
        }
    }
}
