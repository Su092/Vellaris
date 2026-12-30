using System;
using S.Battle;
using S.Battle.UI;
using S.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class BattlePauseBuilder
{
    const string UI = "Assets/_Game/Res/UI/";
    const string Hud = UI + "Prefabs/Battle_Prefab_ArenaHud.prefab";
    const string Prefab = UI + "Prefabs/Battle_Prefab_Pause.prefab";
    static readonly Color32 Plum = new Color32(81,35,62,255), Rose = new Color32(118,61,89,255);
    static readonly Color32 Card = new Color32(251,241,225,215), Lilac = new Color32(224,210,230,219);
    static readonly Color32 Well = new Color32(81,35,62,35);

    internal static T Asset<T>(string path) where T : UnityEngine.Object =>
        AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException(path);
    internal static Sprite Art(string relative) => Asset<Sprite>(UI + relative + ".png");
    internal static RectTransform Node(Transform parent, string name, float x, float y, float w, float h)
    {
        var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0,1);
        rt.sizeDelta = new Vector2(w,h);
        rt.anchoredPosition = new Vector2(x+w/2,-y-h/2);
        return rt;
    }
    internal static void Fill(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }
    internal static Image Paint(RectTransform rt, Sprite art, Color tint, bool sliced = false, bool buttonSurface = false)
    {
        Image image = buttonSurface ? rt.gameObject.AddComponent<StartMenuButtonSurface>() : rt.gameObject.AddComponent<Image>();
        image.sprite = art;
        image.color = tint;
        image.raycastTarget = false;
        image.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
        image.pixelsPerUnitMultiplier = sliced ? 2.2f : 1;
        image.preserveAspect = !sliced && art;
        return image;
    }
    internal static Text Label(Transform parent,string value,float x,float y,float w,float h,int size,Color col,bool digits=false)
    {
        var t=Node(parent,value,x,y,w,h).gameObject.AddComponent<Text>();
        string font = digits ? "Baloo2ExtraBold" : "HowsenLiuFangrunBold";
        t.font=Asset<Font>("Assets/_Game/Res/Font/Common/Common_Font_"+font+".ttf");
        t.text=value;
        t.fontSize=size;
        t.color=col;
        t.alignment=TextAnchor.MiddleLeft;
        t.raycastTarget=false;
        return t;
    }
    static RectTransform Panel(Transform parent,string name,int y,int h,Color tint)
    {
        var rt=Node(parent,name,768,y,1008,h);
        Paint(rt,Art("Common/com_board_Card"),tint,true);
        return rt;
    }
    static Image Strip(RectTransform parent,string name,float x,float y,float w,float h,Color col)
    {
        var image=Paint(Node(parent,name,x,y,w,h),Art("Common/com_bar_Rarity"),col,true);
        image.pixelsPerUnitMultiplier=40/h;
        return image;
    }
    internal static BattlePauseView.Slot Slot(Transform parent,int index,int x,int y,int size)
    {
        var rt=Node(parent,"Slot "+(index+1),x,y,size,size);
        Paint(rt,Art("Common/com_board_Circle"),Well,buttonSurface: true).raycastTarget = true;
        var target=rt.gameObject.AddComponent<PartSlotTarget>();
        target.ring=Paint(Node(rt,"Focus ring",-4,-4,size+8,size+8),
            Art("Common/com_board_PartFocusRing"), BattleItemChoiceView.RarityColor(S.Core.PartRarity.Rare));
        target.ring.enabled=false;
        var f=Paint(Node(rt,"Quality",0,0,size,size),null,Color.white);
        var icon=Paint(Node(rt,"Part",size*.17f,size*.17f,size*.66f,size*.66f),null,Color.white);
        icon.preserveAspect=f.preserveAspect=true;
        f.enabled=icon.enabled=false;
        var level = Label(rt, "Level", 0, size - 16, size, 28, 20, BattleItemChoiceView.PlumInk, true);
        level.text = string.Empty;
        level.alignment = TextAnchor.MiddleCenter;
        level.verticalOverflow = VerticalWrapMode.Overflow;
        var outline = level.gameObject.AddComponent<Outline>();
        outline.effectColor = BattleItemChoiceView.IvoryInk;
        outline.effectDistance = new Vector2(1.25f, -1.25f);
        level.enabled = false;
        return new BattlePauseView.Slot{root=rt,frame=f,icon=icon,levelText=level,target=target};
    }
    static StartMenuButton Action(RectTransform left,int i,string caption,string glyph,float angle)
    {
        var rt=Node(left,caption,138-5*i,354+113*i,342,88);
        rt.localRotation=Quaternion.Euler(0,0,angle);
        var surface=rt.gameObject.AddComponent<StartMenuButtonSurface>();
        surface.sprite=Art("Common/com_btn_Round");
        surface.type=Image.Type.Sliced;
        var b=rt.gameObject.AddComponent<StartMenuButton>();
        b.targetGraphic=surface;
        var c=b.colors;
        c.normalColor=c.highlightedColor=Card;
        c.selectedColor=c.pressedColor=new Color32(98,51,81,245);
        c.fadeDuration=.14f;
        b.colors=c;
        var icon=Paint(Node(rt,"Icon",30,21,46,46),Art(glyph),Color.white);
        var label=Label(rt,caption,92,0,230,88,37,Color.white);
        var so=new SerializedObject(b);
        var targets=so.FindProperty("tintOnFocus");
        targets.arraySize=2;
        targets.GetArrayElementAtIndex(0).objectReferenceValue=icon;
        targets.GetArrayElementAtIndex(1).objectReferenceValue=label;
        so.ApplyModifiedPropertiesWithoutUndo();
        return b;
    }

    [MenuItem("Tools/UI/Build Battle Pause Prefab")]
    public static void Build()
    {
        // The authored screen carries serialized links which the legacy generator cannot reconstruct.
        if (AssetDatabase.LoadAssetAtPath<GameObject>(Prefab))
        {
            AssetDatabase.OpenAsset(AssetDatabase.LoadAssetAtPath<GameObject>(Prefab));
            return;
        }
        var root=new GameObject("Battle_Prefab_Pause",typeof(RectTransform),typeof(BattlePauseView));
        try
        {
            Fill((RectTransform)root.transform);
            var v=root.GetComponent<BattlePauseView>();
            var veil=Node(root.transform,"Backdrop",0,0,0,0);
            Fill(veil);
            v.shade=Paint(veil,null,new Color32(64,36,59,70));
            v.shade.raycastTarget=true;
            v.layout=Node(root.transform,"Safe area",0,0,1920,1080);
            v.layout.anchorMin=v.layout.anchorMax=new Vector2(.5f,.5f);
            v.layout.anchoredPosition=Vector2.zero;
            v.left=Node(v.layout,"Actions",0,0,1920,1080);
            v.right=Node(v.layout,"Loadout",0,0,1920,1080);
            Fill(v.left);
            Fill(v.right);
            v.actions=v.left.gameObject.AddComponent<CanvasGroup>();
            v.heading=Label(v.left,"游戏暂停",132,177,545,126,86,BattleItemChoiceView.IvoryInk);
            var shadow=v.heading.gameObject.AddComponent<Shadow>();
            shadow.effectColor=new Color32(97,64,85,180);
            shadow.effectDistance=new Vector2(2,-3);
            v.buttons=new Button[]{Action(v.left,0,"继续游戏","PauseMenu/PauseMenu_icon_Continue",1.5f),Action(v.left,1,"放弃本局","PauseMenu/PauseMenu_icon_GiveUp",-1),
                Action(v.left,2,"设置","PauseMenu/PauseMenu_icon_Settings",-2.5f),Action(v.left,3,"返回主界面","Common/Icon/com_icon_Home",-4)};
            for(int i=0;i<v.buttons.Length;i++)
                v.buttons[i].navigation=new Navigation{mode=Navigation.Mode.Explicit,
                    selectOnUp=v.buttons[(i+3)%4],selectOnDown=v.buttons[(i+1)%4]};
            var header=Panel(v.right,"Character",76,152,Card);
            Label(header,"青瓷",46,22,195,70,49,Plum);
            v.level=Label(header,"Lv. 1",49,90,193,48,30,Rose,true);
            for(int i=0;i<2;i++)
            {
                int y=24+i*53;
                Label(header,i==0?"生命":"经验",272,y,85,50,24,Rose);
                var track=Strip(header,"Track",360,y+14,441,23,Well).rectTransform;
                var fill=Strip(track,"Fill",0,0,441,23,i==0?new Color32(240,74,119,255):new Color32(99,212,179,255)).rectTransform;
                Fill(fill);
                var value=Label(header,i==0?"100 / 100":"0 / 15",809,y,155,50,30,Plum,true);
                value.alignment=TextAnchor.MiddleRight;
                if(i==0){v.health=value;v.healthFill=fill;}
                else {v.experience=value;v.experienceFill=fill;}
            }
            v.equipment=new BattlePauseView.Slot[12];
            for(int i=0;i<2;i++)
            {
                var row=Panel(v.right,"Weapon "+(i+1),250+i*154,136,Card);
                Label(row,"武器 "+(i+1),43,18,177,42,23,Rose);
                var name=Label(row,i==0?"主武器":"未装备",43,53,190,60,36,i==0?Plum:Rose);
                if(i==0)
                {
                    v.weapon=name;
                    for(int k=0;k<v.equipment.Length;k++)
                        v.equipment[k]=Slot(row,k,233+k*62,41,54);
                }
                Strip(row,"Accent",42,111,122,7,i==0?new Color32(226,146,70,255):new Color32(91,150,214,255));
            }
            var bag=Panel(v.right,"Bag",560,255,Lilac);
            Label(bag,"背包",43,21,195,57,37,Plum);
            v.bagCount=Label(bag,$"0 / {S.Core.Balance.GameDataCatalog.Current.Economy.BagCapacity}",790,21,176,57,29,Rose,true);
            v.bagCount.alignment=TextAnchor.MiddleRight;
            v.bag=new BattlePauseView.Slot[15];
            for(int k=0;k<v.bag.Length;k++) v.bag[k]=Slot(bag,k,48+k%8*121,90+k/8*76,60);
            var stats=Panel(v.right,"Statistics",840,155,Card);
            Label(stats,"本局统计",43,20,250,55,32,Plum);
            for(int i=0;i<2;i++)
            {
                int x=43+i*485;
                Paint(Node(stats,"Glyph",x,88,44,44),Art(i==0?"Common/Icon/com_icon_Time":"Common/Icon/com_icon_Kills"),Color.white);
                Label(stats,i==0?"游戏时间":"击杀敌人",x+60,78,155,60,26,Rose);
                var value=Label(stats,i==0?"00:00":"0",x+219,73,180,70,39,Plum,true);
                if(i==0) v.elapsed=value; else v.kills=value;
            }
            v.settingsIcons=Array.ConvertAll(new[]{"Display","Audio","Controls","General"},s=>Art("Common/Icon/com_icon_Tab"+s));
            v.settingsTrack=Art("Common/com_board_HPTrack");
            v.settingsArrow=Asset<Material>(UI+"Common/com_mat_DewFocus.mat");
            v.detail=UpgradeStationBuilder.AttachDetail(v.layout);
            var prefab=PrefabUtility.SaveAsPrefabAsset(root,Prefab);
            using(var edit=new PrefabUtility.EditPrefabContentsScope(Hud))
            {
                var menus=new SerializedObject(edit.prefabContentsRoot.GetComponent<BattleMenus>());
                menus.FindProperty("pausePrefab").objectReferenceValue=prefab.GetComponent<BattlePauseView>();
                menus.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.SaveAssets();
            Debug.Log("BATTLE PAUSE PREFAB BUILT");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }
}
