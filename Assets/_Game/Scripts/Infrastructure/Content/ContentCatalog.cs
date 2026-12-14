using System.Collections.Generic;
using S.Battle;
using S.Core;
using UnityEngine;

namespace S.Infrastructure.Content
{
    internal static class ContentCatalog
    {
        const string BattleRoundsPath = "BattleRounds";
        const string TuningForkRoundPath = "BattleRounds/Battle_Round_TuningFork";
        const string SpecialAmmoPrefix = "SpecialAmmo/";
        const string EliteContourShaderPath = "Battle_Shader_EliteContour";

        static bool loaded;
        static readonly Dictionary<Part, InstrumentRound> roundCores = new Dictionary<Part, InstrumentRound>();
        static readonly Dictionary<string, Mesh> specialMeshes = new Dictionary<string, Mesh>();
        static FocusRound tuningForkRound;
        static Shader energyStrokeShader;
        static Shader eliteContourShader;
        static Material specialPalette;
        static Texture2D focusProgressAtlas;
        static Vector3 paluMuzzle = new Vector3(0f, .5f, .4f);

        public static void EnsureLoaded()
        {
            if (loaded && energyStrokeShader != null) return;
            roundCores.Clear();
            foreach (var round in Resources.LoadAll<InstrumentRound>(BattleRoundsPath))
                if (round != null) roundCores[round.CorePart] = round;

            tuningForkRound = Resources.Load<FocusRound>(TuningForkRoundPath);
            energyStrokeShader = Resources.Load<Shader>(SpecialAmmoPrefix + "Battle_Shader_EnergyStroke");
            eliteContourShader = Resources.Load<Shader>(EliteContourShaderPath);
            focusProgressAtlas = Resources.Load<Texture2D>(SpecialAmmoPrefix + "Battle_atlas_FocusProgress");

            specialMeshes.Clear();
            specialPalette = null;
            paluMuzzle = new Vector3(0f, .5f, .4f);
            var catalogue = Resources.Load<GameObject>(SpecialAmmoPrefix + "Battle_Model_SpecialAmmo");
            if (catalogue != null)
            {
                foreach (var item in catalogue.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (item.sharedMesh && item.TryGetComponent(out MeshRenderer surface))
                    {
                        specialMeshes[item.name] = item.sharedMesh;
                        if (!specialPalette) specialPalette = surface.sharedMaterial;
                    }
                }
                var socket = catalogue.transform.Find("PaluMuzzle");
                if (socket) paluMuzzle = socket.localPosition;
            }
            loaded = true;
        }

        public static InstrumentRound GetRoundCore(Part kind)
        {
            EnsureLoaded();
            return Parts.IsRoundCore(kind) && roundCores.TryGetValue(kind, out var round) ? round : null;
        }

        public static FocusRound TuningForkRound { get { EnsureLoaded(); return tuningForkRound; } }
        public static Shader EnergyStrokeShader { get { EnsureLoaded(); return energyStrokeShader; } }
        public static Shader EliteContourShader { get { EnsureLoaded(); return eliteContourShader; } }
        public static Material SpecialPalette { get { EnsureLoaded(); return specialPalette; } }
        public static Texture2D FocusProgressAtlas { get { EnsureLoaded(); return focusProgressAtlas; } }
        public static Vector3 PaluMuzzle { get { EnsureLoaded(); return paluMuzzle; } }

        public static bool TryGetSpecialMesh(string key, out Mesh mesh)
        {
            EnsureLoaded();
            if (!string.IsNullOrEmpty(key) && specialMeshes.TryGetValue(key, out mesh)) return true;
            mesh = null;
            return false;
        }
    }
}
