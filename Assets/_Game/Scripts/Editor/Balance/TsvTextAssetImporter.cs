using System.IO;
using System.Text;
using S.Core.Balance;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace S.EditorTools.Balance
{
    [ScriptedImporter(1, "tsv")]
    public sealed class TsvTextAssetImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext ctx)
        {
            string text = File.ReadAllText(ctx.assetPath, Encoding.UTF8);
            if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);
            // Validate basic TSV header & column count consistency immediately at import time.
            TsvTable.Parse(Path.GetFileName(ctx.assetPath), text);
            var asset = new TextAsset(text) { name = Path.GetFileNameWithoutExtension(ctx.assetPath) };
            ctx.AddObjectToAsset("main", asset);
            ctx.SetMainObject(asset);
        }
    }
}
