using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace S.EditorTools
{
    // The source FBX and the atlas may be reused. Every placed renderer owns its material assets.
    internal static class TavernItemTools
    {
        private const string DuplicateMenu = "Tools/Tavern/复制为独立物件";
        private const string SeparateMenu = "Tools/Tavern/为选中物件独立材质";
        private const string MaterialFolder = "Assets/_Game/Res/Material/Tavern/";

        [MenuItem(DuplicateMenu, true)]
        [MenuItem(SeparateMenu, true)]
        private static bool CanEdit()
        {
            var go = Selection.activeGameObject;
            if (!go || EditorApplication.isPlayingOrWillChangePlaymode || EditorUtility.IsPersistent(go))
                return false;
            var mf = go.GetComponent<MeshFilter>();
            var mr = go.GetComponent<MeshRenderer>();
            return mf && mr && mf.sharedMesh && go.transform.childCount == 0 &&
                AssetDatabase.GetAssetPath(mf.sharedMesh).StartsWith("Assets/_Game/Res/Model/Tavern/") &&
                mr.sharedMaterials.Length > 0 && mr.sharedMaterials.All(m => m);
        }

        [MenuItem(DuplicateMenu)]
        internal static void Duplicate()
        {
            if (!CanEdit()) return;
            var src = Selection.activeGameObject;
            var go = Object.Instantiate(src, src.transform.parent, false);
            go.name = GameObjectUtility.GetUniqueNameForSibling(src.transform.parent, src.name);
            Undo.RegisterCreatedObjectUndo(go, "复制酒馆物件");
            MakeUnique(go.GetComponent<MeshRenderer>());
            Selection.activeGameObject = go;
        }

        [MenuItem(SeparateMenu)]
        private static void Separate()
        {
            if (CanEdit()) MakeUnique(Selection.activeGameObject.GetComponent<MeshRenderer>());
        }

        private static void MakeUnique(MeshRenderer target)
        {
            var materials = target.sharedMaterials;
            for (int i = 0; i < materials.Length; ++i)
            {
                string path = AssetDatabase.GenerateUniqueAssetPath(MaterialFolder + materials[i].name + "_Copy.mat");
                var clone = new Material(materials[i]) { name = Path.GetFileNameWithoutExtension(path) };
                AssetDatabase.CreateAsset(clone, path);
                materials[i] = clone;
            }
            Undo.RecordObject(target, "独立酒馆材质");
            target.sharedMaterials = materials;
            if (PrefabUtility.IsPartOfPrefabInstance(target))
                PrefabUtility.RecordPrefabInstancePropertyModifications(target);
        }
    }
}
