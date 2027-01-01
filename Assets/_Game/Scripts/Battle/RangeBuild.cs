using System;
using System.Collections.Generic;
using S.Core;
using S.Core.Balance;
using UnityEngine;

namespace S.Battle
{
    // Range-only recipes. Neither a selection nor a mutable rack lives in the catalogue.
    internal sealed class RangeBuild
    {
        internal sealed class Weapon
        {
            internal readonly Part Frame;
            internal readonly Part[] Slots, Cores;

            internal Weapon(TsvTable.Row row, string column)
            {
                Frame = row.GetEnum<Part>(column);
                var catalog = GameDataCatalog.Current;
                row.Require(catalog.TryGetWeapon(Frame.ToString(), out var gun) && gun.Enabled, column, "未启用的武器");
                string key = column + "Parts";
                string[] ids = row.GetString(key).Split('|');
                row.Require(ids.Length == gun.Slots, key, "配装必须填满武器槽位");
                Slots = new Part[ids.Length];
                for (int i = 0; i < ids.Length; i++)
                {
                    row.Require(Enum.TryParse(ids[i], out Part part) && catalog.HasPart(part), key, "未知配件 " + ids[i]);
                    Slots[i] = part;
                }
                Cores = Array.FindAll(Slots, Parts.IsBullet);
                row.Require(Cores.Length > 0, key, "武器缺少弹芯");
            }

            internal ChainItem[] CreateRack(int capacity, int level)
            {
                var rack = new ChainItem[capacity];
                for (int i = 0; i < Slots.Length; i++) rack[i] = new ChainItem(Slots[i]) { Level = level };
                return rack;
            }

            internal bool Matches(BattleSession game, int index, int level)
            {
                var held = game.PracticeWeaponAt(index);
                if (!held || held.Frame != Frame) return false;
                var rack = game.RackFor(held);
                for (int i = 0; i < Slots.Length; i++)
                    if (rack[i] == null || rack[i].Kind != Slots[i] || rack[i].Level != level ||
                        rack[i].InheritedKind.HasValue) return false;
                return true;
            }
        }

        internal readonly string Id;
        internal readonly int Level;
        internal readonly Weapon Primary, Secondary;
        internal string Name => Loc.T("board." + Id);

        RangeBuild(TsvTable.Row row)
        {
            Id = row.GetString("id");
            Level = row.GetInt("level");
            row.Require(Level >= 1 && Level <= ItemFusion.MaxLevel, "level", "配件等级无效");
            Primary = new Weapon(row, "primary");
            Secondary = new Weapon(row, "secondary");
            row.Require(Primary.Frame != Secondary.Frame, "secondary", "双枪必须不同");
        }

        static RangeBuild[] builds;
        internal static RangeBuild[] All => builds ??= Load();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => builds = null;

        static RangeBuild[] Load()
        {
            var table = TsvTable.Parse("RangeBuilds.tsv", Resources.Load<TextAsset>("RangeBuilds").text);
            var result = new RangeBuild[table.RowCount];
            var ids = new HashSet<string>();
            for (int i = 0; i < table.RowCount; i++)
            {
                var build = result[i] = new RangeBuild(table[i]);
                table[i].Require(ids.Add(build.Id), "id", "重复流派");
            }
            return result;
        }

        // Match the actual two racks, even if the player drew gun 2 or edited a preset.
        internal static RangeBuild Equipped(BattleSession range)
        {
            if (!range || !range.InRoomRange || range.Gun == null) return null;
            foreach (var build in All)
                if (build.Primary.Matches(range, 0, build.Level) &&
                    build.Secondary.Matches(range, 1, build.Level)) return build;
            return null;
        }
    }
}
