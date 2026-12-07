using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

[ScriptedImporter(1, "sammo")]
public sealed class BattleSpecialAmmoImporter : ScriptedImporter
{
    const string ShaderPath = "Assets/_Game/Res/Shaders/Battle/Battle_Shader_SpecialAmmo.shader";

    public override void OnImportAsset(AssetImportContext ctx)
    {
        ctx.DependsOnSourceAsset(ShaderPath);
        var shader = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
        if (!shader) throw new InvalidDataException("Special ammunition palette shader not imported");
        using var reader = new BinaryReader(File.OpenRead(ctx.assetPath));
        if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "SAM3")
            throw new InvalidDataException("Unknown special ammunition mesh format");
        int count = reader.ReadInt32();
        if (count < 1 || count > 64) throw new InvalidDataException("Invalid model count");
        var root = new GameObject("Battle_Model_SpecialAmmo");
        var material = new Material(shader) { name = "Battle_Material_SpecialAmmo" };
        ctx.AddObjectToAsset("Palette", material);
        for (int part = 0; part < count; part++)
        {
            string name = Encoding.ASCII.GetString(reader.ReadBytes(reader.ReadByte()));
            int v = reader.ReadInt32(), n = reader.ReadInt32();
            if (v < 3 || v > 150000 || n < 3 || n > 900000 || n % 3 != 0)
                throw new InvalidDataException("Invalid mesh counts for " + name);
            var vertices = new Vector3[v];
            var normals = new Vector3[v];
            var colors = new Color32[v];
            var shades = new List<Vector3>(v);
            var mids = new List<Vector3>(v);
            for (int i = 0; i < v; i++)
            {
                vertices[i] = ReadVector(reader);
                normals[i] = ReadVector(reader);
                colors[i] = new Color32(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte());
                shades.Add(ReadColor(reader));
                mids.Add(ReadColor(reader));
            }
            var indices = new int[n];
            for (int i = 0; i < n; i++)
            {
                indices[i] = reader.ReadInt32();
                if ((uint)indices[i] >= v) throw new InvalidDataException("Bad index in " + name);
            }
            var mesh = new Mesh { name = name, indexFormat = v > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.colors32 = colors;
            mesh.SetUVs(1, shades);
            mesh.SetUVs(2, mids);
            mesh.SetTriangles(indices, 0);
            var item = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            item.transform.SetParent(root.transform, false);
            item.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = item.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            ctx.AddObjectToAsset(name, mesh);
        }
        var muzzle = new GameObject("PaluMuzzle");
        muzzle.transform.SetParent(root.transform, false);
        muzzle.transform.localPosition = ReadVector(reader);
        if (reader.BaseStream.Position != reader.BaseStream.Length)
            throw new InvalidDataException("Unexpected bytes following the palu socket");
        ctx.AddObjectToAsset("Catalogue", root);
        ctx.SetMainObject(root);
    }

    static Vector3 ReadVector(BinaryReader input) => new Vector3(input.ReadSingle(), input.ReadSingle(), input.ReadSingle());
    static Vector3 ReadColor(BinaryReader input) => new Vector3(input.ReadByte(), input.ReadByte(), input.ReadByte()) / 255f;
}
