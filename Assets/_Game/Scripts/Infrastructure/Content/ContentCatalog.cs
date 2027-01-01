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

        static SfxCatalog sfx;
        internal static SfxCatalog SoundEffects => sfx ? sfx : sfx = Resources.Load<SfxCatalog>("Audio/SfxCatalog");

        static bool loaded;
        static readonly Dictionary<Part, InstrumentRound> roundCores = new Dictionary<Part, InstrumentRound>();
        static readonly Dictionary<string, Mesh> specialMeshes = new Dictionary<string, Mesh>();
        static FocusRound tuningForkRound;
        static Shader energyStrokeShader;
        static Shader gravityCollapseShader;
        static Shader gravityRimShader;
        static Shader chargeLaserShader;
        static Shader eliteContourShader;
        static Material specialPalette;
        internal static Material LeafGlaze { get; private set; }
        internal static Shader LeafFlex { get; private set; }
        internal static Material PearGlaze { get; private set; }
        internal static GameObject MeteorPrefab { get; private set; }
        internal static Shader MeteorAccents { get; private set; }
        internal static Mesh FireworkMesh { get; private set; }
        internal static Material FireworkGlaze { get; private set; }
        internal static Mesh LanceMesh { get; private set; }
        internal static Material LanceGlaze { get; private set; }
        internal static Material LanceContact { get; private set; }
        internal static Mesh ButterflyFold { get; private set; }
        internal static Mesh ButterflyOpen { get; private set; }
        internal static Material ButterflyGlaze { get; private set; }
        internal static Shader DewFilm { get; private set; }
        internal static Shader LeafStroke { get; private set; }
        internal static Material TwinGlaze { get; private set; }
        internal static Shader CoreBrushShader { get; private set; }
        internal static Shader TwinLink { get; private set; }
        internal static Shader TwinImpact { get; private set; }
        static Texture2D focusProgressAtlas;

        public static void EnsureLoaded()
        {
            if (loaded && energyStrokeShader != null) return;
            roundCores.Clear();
            foreach (var round in Resources.LoadAll<InstrumentRound>(BattleRoundsPath))
                if (round != null) roundCores[round.CorePart] = round;

            tuningForkRound = Resources.Load<FocusRound>(TuningForkRoundPath);
            energyStrokeShader = Resources.Load<Shader>(SpecialAmmoPrefix + "Battle_Shader_EnergyStroke");
            gravityCollapseShader = Resources.Load<Shader>(SpecialAmmoPrefix + "Battle_Shader_GravityCollapse");
            gravityRimShader = Resources.Load<Shader>(SpecialAmmoPrefix + "Battle_Shader_GravityRim");
            chargeLaserShader = Resources.Load<Shader>(SpecialAmmoPrefix + "Battle_Shader_ChargeLaser");
            eliteContourShader = Resources.Load<Shader>(EliteContourShaderPath);
            focusProgressAtlas = Resources.Load<Texture2D>(SpecialAmmoPrefix + "Battle_atlas_FocusProgress");

            specialMeshes.Clear();
            specialPalette = null;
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
            }
            var leaves = Resources.Load<GameObject>(SpecialAmmoPrefix + "Battle_Model_TwinLeaf");
            foreach (var item in leaves.GetComponentsInChildren<MeshFilter>(true))
                specialMeshes["Leaf" + item.name] = item.sharedMesh;
            LeafGlaze = leaves.GetComponentInChildren<MeshRenderer>(true).sharedMaterial;
            LeafFlex = Resources.Load<Shader>(SpecialAmmoPrefix + "Battle_Shader_LeafFlex");
            var petals = Resources.Load<GameObject>(SpecialAmmoPrefix + "Battle_Prefab_PearPetals");
            PearGlaze = petals.GetComponentInChildren<MeshRenderer>().sharedMaterial;
            foreach (var petal in petals.GetComponentsInChildren<MeshFilter>())
                specialMeshes[petal.sharedMesh.name] = petal.sharedMesh;
            MeteorPrefab = Resources.Load<GameObject>(SpecialAmmoPrefix + "Battle_Prefab_Meteor");
            MeteorAccents = Resources.Load<Shader>(SpecialAmmoPrefix + "Battle_Shader_Meteor");
            var firework = Resources.Load<GameObject>(SpecialAmmoPrefix + "Battle_Prefab_Fireworks");
            FireworkMesh = firework.GetComponent<MeshFilter>().sharedMesh;
            FireworkGlaze = firework.GetComponent<MeshRenderer>().sharedMaterial;
            var lance = Resources.Load<GameObject>(SpecialAmmoPrefix + "Battle_Prefab_Lance");
            LanceMesh = lance.GetComponent<MeshFilter>().sharedMesh;
            LanceGlaze = lance.GetComponent<MeshRenderer>().sharedMaterial;
            LanceContact = Resources.Load<Material>(SpecialAmmoPrefix + "Battle_Material_Lance");
            ButterflyFold = Resources.Load<Mesh>(SpecialAmmoPrefix + "Battle_Model_ButterflyFold");
            ButterflyOpen = Resources.Load<Mesh>(SpecialAmmoPrefix + "Battle_Model_ButterflyOpen");
            ButterflyGlaze = Resources.Load<Material>(SpecialAmmoPrefix + "Battle_Material_Butterfly");
            DewFilm = Resources.Load<Shader>(SpecialAmmoPrefix + "Battle_Shader_DewBubble");
            LeafStroke = Resources.Load<Shader>(SpecialAmmoPrefix + "Battle_Shader_LeafStroke");
            var fish = Resources.Load<GameObject>(SpecialAmmoPrefix + "Battle_Model_TwinFish");
            foreach (var item in fish.GetComponentsInChildren<MeshFilter>(true))
                specialMeshes["Twin" + item.name] = item.sharedMesh;
            specialMeshes["TwinResonance"] = Resources.Load<Mesh>(SpecialAmmoPrefix + "Battle_Model_Resonance");
            TwinGlaze = Resources.Load<Material>(SpecialAmmoPrefix + "Battle_Material_TwinGlaze");
            CoreBrushShader = Resources.Load<Shader>(SpecialAmmoPrefix + "Battle_Shader_CoreBrush");
            TwinLink = Resources.Load<Shader>(SpecialAmmoPrefix + "Battle_Shader_TwinLink");
            TwinImpact = Resources.Load<Shader>(SpecialAmmoPrefix + "Battle_Shader_TwinImpact");
            loaded = true;
        }

        public static InstrumentRound GetRoundCore(Part kind)
        {
            EnsureLoaded();
            return Parts.IsRoundCore(kind) && roundCores.TryGetValue(kind, out var round) ? round : null;
        }

        public static FocusRound TuningForkRound { get { EnsureLoaded(); return tuningForkRound; } }
        public static Shader EnergyStrokeShader { get { EnsureLoaded(); return energyStrokeShader; } }
        public static Shader GravityCollapseShader { get { EnsureLoaded(); return gravityCollapseShader; } }
        public static Shader GravityRimShader { get { EnsureLoaded(); return gravityRimShader; } }
        public static Shader ChargeLaserShader { get { EnsureLoaded(); return chargeLaserShader; } }
        public static Shader EliteContourShader { get { EnsureLoaded(); return eliteContourShader; } }
        public static Material SpecialPalette { get { EnsureLoaded(); return specialPalette; } }
        public static Texture2D FocusProgressAtlas { get { EnsureLoaded(); return focusProgressAtlas; } }

        public static bool TryGetSpecialMesh(string key, out Mesh mesh)
        {
            EnsureLoaded();
            if (!string.IsNullOrEmpty(key) && specialMeshes.TryGetValue(key, out mesh)) return true;
            mesh = null;
            return false;
        }
    }
}
