using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class BattleSpecialAmmoImportCheck
{
    public static void Run()
    {
        const string group = "Assets/_Game/Resources/SpecialAmmo/";
        const string model = group + "Battle_Model_SpecialAmmo.sammo";
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(model);
        if (!prefab) throw new InvalidOperationException("Missing special ammunition model catalogue");
        var meshes = prefab.GetComponentsInChildren<MeshFilter>(true).ToDictionary(f => f.name,f => f.sharedMesh);
        string[] expected = { "GravityProjectile", "GravityWellCore", "GravityInflow", "GravityPulse",
            "MagnetPositiveProjectile", "MagnetNegativeProjectile", "MagnetPositiveMark", "MagnetNegativeMark",
            "MagnetLightningOrb", "MagnetDischarge", "LaserMuzzleCharge", "LaserActorContact", "LaserSurfaceEnd", "PaluThrowOrb",
            "PaluHatchUpper", "PaluHatchLower", "PaluHatchChip1", "PaluHatchChip2", "PaluHatchChip3", "PaluAlly" };
        if (meshes.Count != expected.Length || expected.Any(n => !meshes.ContainsKey(n)))
            throw new InvalidOperationException("Special ammunition mesh names do not match runtime");
        foreach (var f in prefab.GetComponentsInChildren<MeshFilter>(true))
        {
            var m = f.sharedMesh;
            var renderer = f.GetComponent<MeshRenderer>();
            if (!m || m.vertexCount<3 || m.GetIndexCount(0)<3 || !renderer.sharedMaterial ||
                renderer.sharedMaterial.shader.name!="Battle/Special Ammo Palette")
                throw new InvalidOperationException("Missing mesh or palette for "+f.name);
            var triangles=m.triangles; var vertices=m.vertices; var normals=m.normals;
            int faces=0, matching=0;
            for (int i=0;i<triangles.Length;i+=3)
            {
                int a=triangles[i],b=triangles[i+1],c=triangles[i+2];
                var normal=Vector3.Cross(vertices[b]-vertices[a],vertices[c]-vertices[a]);
                if (normal.sqrMagnitude<1e-13f) continue;
                faces++;
                if (Vector3.Dot(normal,normals[a]+normals[b]+normals[c])>0) matching++;
            }
            if (faces==0 || matching<faces*.97f)
                throw new InvalidOperationException("Winding and normals disagree: "+m.name+" "+matching+"/"+faces);
        }
        var muzzle=prefab.transform.Find("PaluMuzzle");
        if (!muzzle || muzzle.localPosition.z<=.3f || muzzle.localPosition.y<=.35f)
            throw new InvalidOperationException("Palu muzzle not positioned ahead of the body");
        var atlas=AssetDatabase.LoadAssetAtPath<Texture2D>(group+"Battle_atlas_FocusProgress.png");
        if (!atlas || atlas.width!=384 || atlas.height!=384 || atlas.mipmapCount!=1)
            throw new InvalidOperationException("Focus progress sprite sheet must be 384x384 and unmipped");
        foreach (string name in new[]{"MagnetPositiveMark","MagnetNegativeMark"})
        {
            var size=meshes[name].bounds.size;
            if (size.z<.18f || size.x<.95f || (name=="MagnetPositiveMark" ? size.y<.95f : size.y>size.x*.4f))
                throw new InvalidOperationException("Invalid extruded polarity glyph "+name);
        }
        var energy=AssetDatabase.LoadAssetAtPath<Shader>(group+"Battle_Shader_EnergyStroke.shader");
        if (!energy || ShaderUtil.ShaderHasError(energy))
            throw new InvalidOperationException("Energy stroke shader failed to import");
        Debug.Log("SPECIAL AMMO IMPORT PASS: "+meshes.Count+" meshes, palette, muzzle socket, focus atlas, polarity meshes and energy shader");
    }
}
