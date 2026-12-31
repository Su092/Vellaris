using System;
using System.IO;
using S.Battle;
using S.Core;
using S.Player;
using UnityEngine;

namespace S.AppServices
{
    [Serializable]
    internal sealed class GameSave
    {
        public int version, adventures;
        public long order, utc;
        public string character, preparation, trial, trialId, result;
        internal const string Victory = "victory", Defeat = "defeat";

        internal void ResolveLegacyFields()
        {
            if (result == "胜利") result = Victory;
            else if (result == "失败") result = Defeat;
            Preset();
        }
        public bool inBattle;
        public BattleSession.Snapshot battle;

        internal TrialLoadout Preset()
        {
            if (string.IsNullOrEmpty(trial) && string.IsNullOrEmpty(trialId)) return null;
            // The first version only saved the display name. Future renames use Trials.id.
            string id = string.IsNullOrEmpty(trialId) ? trial switch
            {
                "四重星落" => "Trial_Starfall",
                "引火哨队" => "Trial_FireSentry",
                _ => null
            } : trialId;
            foreach (var preset in TrialLoadout.All)
            {
                if (id != null ? preset.Id != id : preset.Name != trial) continue;
                trial = preset.Name;
                trialId = preset.Id;
                return preset;
            }
            throw new InvalidDataException("找不到存档中的流派");
        }
    }

    internal static class SaveSlots
    {
        internal const int Count = 6;
        const int Version = 1;
        static readonly GameSave[] slots = new GameSave[Count];
        static readonly bool[] occupied = new bool[Count];
        static long sequence;
        static int active = -1;
        internal static GameSave Current => active < 0 ? null : slots[active];
        internal static int Latest { get; private set; } = -1;
        internal static bool Full => Array.IndexOf(occupied, false) < 0;
        internal static GameSave At(int i) => slots[i];
        internal static bool Occupied(int i) => occupied[i];

        // Existing automated scene checks open many temporary runs.
        internal static string TestFolder;
        internal static bool Enabled => !Application.isBatchMode || TestFolder != null;
        internal static string Folder => TestFolder ?? Path.Combine(Application.persistentDataPath, "Saves");
        static string FileName(int index) => Path.Combine(Folder, $"slot-{index + 1}.json");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void Reset()
        {
            active = Latest = -1;
            sequence = 0;
            Array.Clear(slots, 0, Count);
            Array.Clear(occupied, 0, Count);
        }

        // Unity uses the product name for the Windows save directory. Publish the
        // imported slots together, only when this installation has no Saves folder.
        internal static void ImportPreviousSlots(string productFolder)
        {
            var product = new DirectoryInfo(productFolder);
            if (product.Name != "Vellaris" || product.Parent == null) return;
            string target = Path.Combine(product.FullName, "Saves");
            if (Directory.Exists(target)) return;
            string previous = Path.Combine(product.Parent.FullName, "Balabababa", "Saves");
            if (!Directory.Exists(previous)) return;
            string staging = Path.Combine(product.FullName, "Saves-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(staging);
                for (int i = 1; i <= Count; i++)
                {
                    string name = $"slot-{i}.json";
                    string source = Path.Combine(previous, name);
                    if (File.Exists(source)) File.Copy(source, Path.Combine(staging, name));
                }
                Directory.Move(staging, target);
            }
            finally
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, true);
            }
        }

        internal static void ReadMenu()
        {
            Reset();
            if (!Enabled) return;
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            if (TestFolder == null && !Application.isBatchMode)
            {
                try { ImportPreviousSlots(Application.persistentDataPath); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    Debug.LogWarning($"无法导入旧版存档，原文件已保留。{ex.Message}");
                }
            }
#endif
            for (int i = 0; i < Count; i++)
            {
                string path = FileName(i);
                if (!File.Exists(path)) continue;
                occupied[i] = true;
                try
                {
                    var data = JsonUtility.FromJson<GameSave>(File.ReadAllText(path));
                    if (data == null || data.version != Version || data.utc <= 0 ||
                        data.utc > DateTime.MaxValue.Ticks || data.order <= 0 ||
                        (data.inBattle && (data.battle?.maps == null || data.battle.hp <= 0)))
                        throw new InvalidDataException("存档损坏或版本不兼容");
                    data.ResolveLegacyFields();
                    slots[i] = data;
                    if (data.order > sequence) { sequence = data.order; Latest = i; }
                }
                catch (Exception ex) { Debug.LogWarning($"存档 {i + 1} 无法读取  {ex.Message}"); }
            }
        }

        internal static void Delete(int index)
        {
            if (active >= 0 || !occupied[index]) return;
            File.Delete(FileName(index));
            ReadMenu();
        }

        internal static void Create(TrialLoadout trial, int index = -1)
        {
            if (index == -1) index = Array.IndexOf(occupied, false);
            if ((uint)index >= Count || occupied[index] || active >= 0) throw new InvalidOperationException("没有空存档位");
            const string imported = "S.Saves.Imported";
            bool migrate = !Application.isBatchMode && !PlayerPrefs.HasKey(imported);
            var data = new GameSave
            {
                version = Version, trial = trial?.Name, trialId = trial?.Id,
                character = migrate ? PlayerRoster.Load().Selected.id : PlayerRoster.Load().Default.id,
                preparation = migrate ? PreparationStore.Legacy : ""
            };
            Write(index, data, true);
            if (migrate)
            {
                PlayerPrefs.SetInt(imported, 1);
                PlayerPrefs.Save();
            }
        }

        internal static void Select(int index)
        {
            var data = slots[index] ?? throw new InvalidDataException("无法读取该存档");
            var preset = data.Preset();
            var resume = data.inBattle ? new RunContext(data.battle, preset, PreparationStore.Decode(data.preparation)) : null;
            BattleSession.StartingLoadout = preset;
            active = index;
            if (resume != null) resume.Load();
            else
            {
                Write(index, data);
                S.UI.StartMenuPlay.LoadStartRoom();
            }
        }

        internal static bool Save()
        {
            if (Current == null) return false;
            try { Write(active, Current); return true; }
            catch (Exception ex)
            {
                Debug.LogWarning("保存失败  " + ex.Message);
                return false;
            }
        }

        static void Write(int index, GameSave data, bool create = false)
        {
            Directory.CreateDirectory(Folder);
            string path = FileName(index);
            string temp = path + ".tmp";
            data.order = ++sequence;
            data.utc = DateTime.UtcNow.Ticks;
            File.WriteAllText(temp, JsonUtility.ToJson(data));
            // A new game may never replace an existing slot, even if the menu is stale.
            if (create) File.Move(temp, path);
            else File.Replace(temp, path, null);
            slots[index] = data;
            occupied[index] = true;
            active = Latest = index;
        }
    }
}
