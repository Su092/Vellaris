using S.Battle;
using S.Battle.UI;
using S.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using static BattlePauseBuilder;

public static class UpgradeStationBuilder
{
    const string Folder="Assets/_Game/Res/UI/Prefabs/";
    const string DetailPath=Folder+"Battle_Prefab_PartDetail.prefab";
    const string StationPath=Folder+"Battle_Prefab_UpgradeStation.prefab";
    const string HudPath=Folder+"Battle_Prefab_ArenaHud.prefab";
    static Color Plum => BattleItemChoiceView.PlumInk;

    static Image Card(RectTransform rect)
    {
        var image=Paint(rect,Art("Common/com_board_Card"),BattleItemChoiceView.CardBaseColor,true);
        image.pixelsPerUnitMultiplier=2;
        image.material=Asset<Material>("Assets/_Game/Res/UI/Common/com_mat_Wash.mat");
        return image;
    }

    internal static PartDetailView AttachDetail(RectTransform layout)
    {
        var obj=(GameObject)PrefabUtility.InstantiatePrefab(Asset<GameObject>(DetailPath),layout);
        obj.SetActive(false);
        return obj.GetComponent<PartDetailView>();
    }

    static Button WeaponArrow(RectTransform parent, string name, float x, bool previous)
    {
        var rect = Node(parent,name,x,455,58,58);
        var plate = Paint(rect,Art("Common/com_btn_Round"),Plum,true,buttonSurface: true);
        plate.raycastTarget = true;
        var button = rect.gameObject.AddComponent<WaveButton>();
        button.targetGraphic = plate;
        var arrow = Paint(Node(rect,"Arrow",10,10,38,38),null,Color.white);
        arrow.material = Asset<Material>("Assets/_Game/Res/UI/Common/com_mat_DewFocus.mat");
        arrow.rectTransform.localRotation = Quaternion.Euler(0,0,previous ? 180 : 0);
        return button;
    }

    static void BuildDetail()
    {
        var rect=Node(null,"Battle_Prefab_PartDetail",0,0,374,369);
        try
        {
            rect.anchorMin=rect.anchorMax=new Vector2(.5f,.5f);
            rect.anchoredPosition=Vector2.zero;
            Card(rect);
            var detail=rect.gameObject.AddComponent<PartDetailView>();
            detail.title=Label(rect,"名称",36,28,254,74,43,Plum);
            detail.tier=Label(rect,"I",286,28,53,74,31,Plum,true);
            detail.tier.alignment=TextAnchor.MiddleRight;
            detail.tag=Label(rect,"标签",36,94,302,51,25,BattleItemChoiceView.RoseInk);
            detail.ammoCost=Label(rect,"AmmoCost",300,94,28,51,27,Plum);
            detail.ammoCost.text=string.Empty;
            detail.ammoCost.alignment=TextAnchor.MiddleRight;
            detail.ammoCost.alignByGeometry=true;
            detail.ammoCost.horizontalOverflow=HorizontalWrapMode.Overflow;
            detail.ammoCost.verticalOverflow=VerticalWrapMode.Overflow;
            var cost=detail.ammoCost.rectTransform;
            cost.pivot=new Vector2(1f,.5f);
            const float iconSize=PartDetailView.AmmoIconSize;
            var bullet=Node(cost,"Icon",0,0,iconSize,iconSize);
            bullet.anchorMin=bullet.anchorMax=new Vector2(0f,.5f);
            bullet.anchoredPosition=new Vector2(-iconSize*.5f-4f,0f);
            Paint(bullet,Art("Common/Icon/com_icon_AmmoCost"),Color.white);
            cost.gameObject.SetActive(false);
            detail.description=Label(rect,"效果描述",36,163,302,141,25,Plum);
            detail.description.alignment=TextAnchor.UpperLeft;
            detail.description.resizeTextForBestFit=true;
            detail.description.resizeTextMinSize=18;
            detail.description.resizeTextMaxSize=25;
            detail.weaponEffect=Label(rect,"Weapon Effect",36,253,302,90,22,Plum);
            detail.weaponEffect.resizeTextForBestFit=true;
            detail.weaponEffect.resizeTextMinSize=14;
            detail.weaponEffect.resizeTextMaxSize=22;
            detail.weaponEffect.gameObject.SetActive(false);
            var badge=Node(rect,"Quality",107,309,160,32);
            detail.star=Art("Common/Icon/com_icon_ItemSpark");
            detail.crystal=Art("Common/Icon/com_icon_AmmoCrystal");
            detail.marks=new Image[4];
            for(int i=0;i<detail.marks.Length;i++)
            {
                var mark=Paint(Node(badge,"Mark "+i,0,0,22,22),detail.star,Color.white);
                mark.rectTransform.anchorMin=mark.rectTransform.anchorMax=new Vector2(.5f,.5f);
                mark.material=rect.GetComponent<Image>().material;
                detail.marks[i]=mark;
            }
            PrefabUtility.SaveAsPrefabAsset(rect.gameObject,DetailPath);
        }
        finally { Object.DestroyImmediate(rect.gameObject); }
    }

    [MenuItem("Tools/UI/Build Upgrade Station and Part Details")]
    public static void BuildStation()
    {
        // The authored screen carries serialized links which the legacy generator cannot reconstruct.
        if (AssetDatabase.LoadAssetAtPath<GameObject>(StationPath))
        {
            AssetDatabase.OpenAsset(AssetDatabase.LoadAssetAtPath<GameObject>(StationPath));
            return;
        }
        BuildDetail();
        BattlePauseBuilder.Build();
        var root=Node(null,"Battle_Prefab_UpgradeStation",0,0,0,0);
        try
        {
            Fill(root);
            var station=root.gameObject.AddComponent<UpgradeStationView>();
            var shade=Node(root,"Backdrop",0,0,0,0);
            Fill(shade);
            Paint(shade,null,new Color32(64,36,59,62));
            var layout=Node(root,"Safe area",0,0,1920,1080);
            layout.anchorMin=layout.anchorMax=new Vector2(.5f,.5f);
            layout.anchoredPosition=Vector2.zero;
            station.layout=layout;
            station.tabGlass=Art("inside/com_btn_mian_3_1");
            station.tabFill=Art("inside/com_btn_mian_2_1");
            station.pageArrow=Art("start/com_btn_shezhi_jiantou");
            var rack=Node(layout,"Weapon slots",345,215,1230,132);
            station.weaponSurface=rack;
            Card(rack).raycastTarget=true;
            station.equipment=new BattlePauseView.Slot[12];
            for(int i=0;i<12;i++)
            {
                var slot=Slot(rack,i,0,0,73);
                slot.root.anchorMin=slot.root.anchorMax=new Vector2(.5f,.5f);
                slot.root.anchoredPosition=new Vector2((i-5.5f)*100,0);
                station.equipment[i]=slot;
            }
            var area=Node(layout,"Weapon inspection",748,350,424,268);
            Paint(area,null,Color.clear).raycastTarget=true;
            station.preview=area.gameObject.AddComponent<StationWeaponPreview>();
            var picture=Node(area,"Weapon",0,0,424,242);
            picture.anchorMin=picture.anchorMax=new Vector2(.5f,.5f);
            picture.anchoredPosition=Vector2.zero;
            station.preview.picture=picture.gameObject.AddComponent<RawImage>();
            station.preview.picture.raycastTarget=false;
            station.previousWeapon=WeaponArrow(layout,"Previous weapon",643,true);
            station.nextWeapon=WeaponArrow(layout,"Next weapon",1219,false);
            var weapons = S.Core.Balance.GameDataCatalog.Current;
            station.weaponChoices = new BattleHeldWeapon[weapons.EnabledFrames.Count];
            for (var i = 0; i < station.weaponChoices.Length; ++i)
            {
                var id = weapons.EnabledFrames[i];
                var key = weapons.GetWeapon(id).WeaponAssetKey;
                var held = Asset<GameObject>("Assets/_Game/Res/Model/Prefabs/"+key+".prefab").GetComponent<BattleHeldWeapon>();
                if (!held || held.Frame != id) throw new System.InvalidOperationException(key);
                station.weaponChoices[i] = held;
            }
            var sprite=Art("UpgradeStation/UpgradeStation_board_ResonanceTray");
            station.bagSurface=Node(layout,"Resonance tray",250,628,1420,1420*sprite.rect.height/sprite.rect.width);
            Paint(station.bagSurface,sprite,Color.white).raycastTarget=true;
            station.bag=new BattlePauseView.Slot[15];
            for(int i=0;i<station.bag.Length;i++)
                station.bag[i]=Slot(layout,i,507+i%8*118,693+i/8*83,73);
            var drop=Node(layout,"Discard drop zone",1400,770,135,55);
            var plate=Paint(drop,Art("Common/com_btn_Round"),new Color32(251,241,225,224),true,buttonSurface: true);
            plate.raycastTarget=true;
            station.discard=drop.gameObject.AddComponent<WaveButton>();
            station.discard.targetGraphic=plate;
            Label(drop,"丢弃",0,0,135,55,24,Plum).alignment=TextAnchor.MiddleCenter;
            drop.gameObject.SetActive(false);
            station.detail=AttachDetail(layout);
            var ghost=Node(layout,"Dragged part",0,0,58,58);
            ghost.anchorMin=ghost.anchorMax=new Vector2(.5f,.5f);
            station.dragIcon=Paint(ghost,null,Color.white);
            station.dragIcon.preserveAspect=true;
            ghost.gameObject.SetActive(false);
            var prefab=PrefabUtility.SaveAsPrefabAsset(root.gameObject,StationPath);
            using (var scope=new PrefabUtility.EditPrefabContentsScope(HudPath))
            {
                var menu=new SerializedObject(scope.prefabContentsRoot.GetComponent<BattleMenus>());
                menu.FindProperty("stationPrefab").objectReferenceValue=prefab.GetComponent<UpgradeStationView>();
                menu.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.SaveAssets();
            Debug.Log("UPGRADE STATION BUILT");
        }
        finally { Object.DestroyImmediate(root.gameObject); }
    }
}
