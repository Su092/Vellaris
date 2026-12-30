using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using S.Battle;
using S.Battle.UI;
using UnityEngine.EventSystems;
using S.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// Executes the arena's firing and reward entry points without generating platform mouse events.
public static class WeaponCyclePlayCheck
{
    const string Armed = "WeaponCyclePlayCheck.Running";
    static IEnumerator exercise;
    static double deadline;
    static BattleSession game;
    const BindingFlags Methods = BindingFlags.Instance | BindingFlags.NonPublic;
    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Use the WeaponCycle test suite");
        EditorSceneManager.OpenScene("Assets/_Game/Res/Scene/Arena/Arena_Scene_Map01.unity");
        SessionState.SetBool(Armed,true);
        EditorApplication.EnterPlaymode();
    }
    [InitializeOnLoadMethod] static void Register() => EditorApplication.update += Tick;
    static void Tick()
    {
        if (!SessionState.GetBool(Armed,false) || !Application.isPlaying) return;
        try
        {
            if (exercise == null) { deadline = EditorApplication.timeSinceStartup+75; exercise=Exercise(); }
            Check(EditorApplication.timeSinceStartup<deadline,"scene timed out");
            if (exercise.MoveNext()) return;
            Debug.Log("WEAPON CYCLE PLAY PASS");
            SessionState.SetBool(Armed,false);
            EditorApplication.Exit(0);
        }
        catch(Exception e)
        {
            Debug.LogException(e);
            SessionState.SetBool(Armed,false);
            EditorApplication.Exit(1);
        }
    }
    static void Check(bool ok,string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
    static object Call(string name,params object[] args)
        => typeof(BattleSession).GetMethod(name,Methods).Invoke(game,args);
    static bool MeshIs(string objectName,string meshName)
    {
        var obj=GameObject.Find(objectName);
        return obj && obj.TryGetComponent(out MeshFilter filter) && filter.sharedMesh && filter.sharedMesh.name==meshName;
    }
    static bool TwinShotIs(float style) => Object.FindObjectsByType<BattleProjectile>(FindObjectsSortMode.None)
        .Any(p => p.GetComponent<MeshFilter>().sharedMesh == Resources.GetBuiltinResource<Mesh>("Sphere.fbx") &&
            p.GetComponent<Renderer>().sharedMaterial.GetFloat("_Style") == style);
    static bool FlightIs(string meshName) => Object.FindObjectsByType<BattleProjectile>(FindObjectsSortMode.None)
        .Any(p=>p.TryGetComponent(out MeshFilter filter) && filter.sharedMesh && filter.sharedMesh.name==meshName);
    static bool ImpactAt(Vector3 point,float distance,int twinEvent=0)
    {
        var properties=new MaterialPropertyBlock();
        foreach (var impact in Object.FindObjectsByType<InstrumentImpact>(FindObjectsSortMode.None))
        {
            if (Vector3.Distance(impact.transform.position,point)>distance) continue;
            var halo=impact.transform.Find("Resonance rings");
            if(twinEvent!=0){
                var quad=impact.transform.Find("Impact mesh").GetComponent<MeshRenderer>();
                if(quad.sharedMaterial.shader.name!="Battle/Twin Impact" || (halo && halo.GetComponent<MeshRenderer>().enabled)) continue;
                quad.GetPropertyBlock(properties);
                if(properties.GetVector("_TwinHit").w==twinEvent) return true;
                continue;
            }
            if (!halo || !halo.GetComponent<MeshRenderer>().enabled) continue;
            var flash=impact.transform.Find("Impact mesh");
            if (flash.GetComponent<MeshFilter>().sharedMesh.name!="Battle_Model_FocusSpark") continue;
            halo.GetComponent<MeshRenderer>().GetPropertyBlock(properties);
            bool ringTint=properties.GetVector("_RingInk").w>0;
            flash.GetComponent<MeshRenderer>().GetPropertyBlock(properties);
            bool sparkTint=properties.GetVector("_ImpactTint").w>0;
            if (!ringTint && !sparkTint) return true;
        }
        return false;
    }
    static void Fire(Vector3 point) { game.Gun.Tick(1); Call("TryFireWeapon",point); }
    static void Equip(params Part[] items)
    {
        Array.Clear(game.Run.Equipment,0,game.Run.Equipment.Length);
        for (int i=0;i<items.Length;i++) game.Run.Equipment[i]=new ChainItem(items[i]);
        game.Gun.Refresh();
    }
    static void VerifyFocusIsolation(BattleEnemy source, Vector3 point)
    {
        var near = (BattleEnemy)Call("SpawnAt", game.roster[0], false, point + game.transform.right * 2f);
        var hits = typeof(BattleEnemy).GetField("focusHits", Methods);
        Physics.SyncTransforms();
        Fire(source.Aim);
        Fire(near.Aim);
        Check((int)hits.GetValue(near) == 1 && (int)hits.GetValue(source) == 1, $"Independent marks {hits.GetValue(source)}/{hits.GetValue(near)}");
        source.Hit(source.Hp);
        Check((int)hits.GetValue(near) == 1, "Focus must not transfer to a different enemy");
        near.Hit(near.Hp);
        game.Gun.StartReload();
        game.Gun.Tick(game.Gun.ReloadDuration);
        Debug.Log("FOCUS ISOLATION PASS");
    }

    static IEnumerator VerifyStationFeedback()
    {
        var station = Object.FindAnyObjectByType<UpgradeStationView>();
        var slot = station.bag[0].target;
        var item = game.Run.Bag[0];
        Check(item != null, "Discard fixture needs a bag item");
        var dock = (RectTransform)station.discard.transform;
        var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
        void Hover(RectTransform rect)
        {
            pointer.position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
            pointer.pointerCurrentRaycast = new RaycastResult { gameObject = rect.gameObject };
            slot.OnDrag(pointer);
        }

        var equipped = station.equipment[0].target;
        slot.OnPointerEnter(pointer);
        var ink = station.detail.GetComponent<CanvasGroup>();
        Check(ink && ink.alpha == 0, "Detail must wait for first hover");
        while (ink.alpha < 1) yield return null;
        slot.OnPointerExit(pointer);
        equipped.OnPointerEnter(pointer);
        Check(ink.alpha == 1 && station.detail.title.text == Parts.Name(game.Run.Equipment[0].Kind),
            "Changing slots should update the visible detail");
        equipped.OnPointerExit(pointer);

        var savedBag = (ChainItem[])game.Run.Bag.Clone();
        for (int i = 0; i < savedBag.Length; i++) game.Run.Bag[i] = item;
        equipped.OnPointerClick(pointer);
        var outline = station.layout.Find("Full slots outline").GetComponent<UnityEngine.UI.Graphic>();
        Check(outline.enabled && game.Run.Bag.All(value => value == item), "Full bag needs feedback");
        while (outline.enabled) yield return null;
        Array.Copy(savedBag, game.Run.Bag, savedBag.Length);

        slot.OnBeginDrag(pointer);
        Hover(dock);
        slot.OnEndDrag(pointer);
        Check(game.Run.Bag[0] == item, "Early release discarded an item");

        slot.OnBeginDrag(pointer);
        Hover(dock);
        double deadline = Time.unscaledTimeAsDouble + 1.55;
        while (Time.unscaledTimeAsDouble < deadline) yield return null;
        Check(game.Run.Bag[0] == item, "Holding alone discarded an item");
        Hover(station.bag[0].root);
        Hover(dock);
        slot.OnEndDrag(pointer);
        Check(game.Run.Bag[0] == item, "Re-entering did not reset the discard timer");

        slot.OnBeginDrag(pointer);
        Hover(dock);
        deadline = Time.unscaledTimeAsDouble + 1.55;
        while (Time.unscaledTimeAsDouble < deadline) yield return null;
        slot.OnEndDrag(pointer);
        Check(game.Run.Bag[0] == null, "Completed hold and release did not discard");
    }

    static void VerifyDescriptions(bool chest)
    {
        var view = Object.FindObjectsByType<BattleItemChoiceView>(FindObjectsSortMode.None).Single(v => v.Showing);
        var cards = (BattleItemChoiceView.CardSlot[])typeof(BattleItemChoiceView).GetField("cards", Methods).GetValue(view);
        var identity = game.Offers;
        int picks = game.ChestPicks;
        var weapon = chest && identity.Length < cards.Length ? cards[identity.Length] : null;
        string gunText = weapon?.descText.text;

        void Verify(bool detailed)
        {
            for (int i = 0; i < identity.Length; i++)
            {
                var row = game.Catalog.GetPartText(identity[i]);
                Check(BattleItemChoiceBuilder.ShowsIcon(cards[i].iconImage, identity[i]), "Reward icon " + identity[i]);
                Check(cards[i].nameText.text == Parts.Name(identity[i]) &&
                    cards[i].descText.text.Replace("\n", "") == row.HighlightedDescription(1, detailed).Replace("#943B59", "#FFF678"), "Selection text " + identity[i]);
            }
            Check(weapon == null || weapon.weaponEffect.gameObject.activeSelf &&
                string.IsNullOrEmpty(weapon.tagText.text) && weapon.descText.text.Split('\n').Length == 4 &&
                weapon.weaponEffect.text.Replace("\n", "") == S.GameText.WeaponEffect(game.ChestGun.Frame, detailed), "Weapon effect description mode");
            Check(weapon == null || BattleItemChoiceBuilder.ShowsNoIcon(weapon.iconImage), "Weapon card inherited a part ID");
            Check(game.Offers == identity && picks == game.ChestPicks && gunText == weapon?.descText.text,
                "Changing description must preserve offers, selections and weapon card");
        }
        Verify(chest);
        view.ToggleDescription();
        Verify(!chest);
        view.ToggleDescription();
        Verify(chest);
        if (!chest) view.ToggleDescription();
        Debug.Log(chest ? "CHEST DESCRIPTIONS PASS" : "LEVEL DESCRIPTIONS PASS");
    }

    static IEnumerator Exercise()
    {
        Time.captureDeltaTime=1f/60f;
        while (!(game = Object.FindAnyObjectByType<BattleSession>())) yield return null;
        yield return null;
        game.enabled=false;
        game.pickupRadius=0;
        float baseDamage = game.Catalog.GetWeapon(Part.DewCore).BaseDamage;
        Check(game.Run.Equipment[0].Kind==Part.DewCore && game.Gun.Ammo==90,"opening loadout");
        var startMode = game.Gun.Mode;
        var label = game.Hud.transform.Find("攻击模式").GetComponent<UnityEngine.UI.Text>();
        string initialText = label.text;
        game.CycleAttackMode(false);
        yield return null;
        if (game.Gun.ModeCount > 1)
        {
            Check(game.Gun.Mode != startMode && label.text != initialText, "Mode switch and HUD");
            Check(game.Gun.SelectMode(startMode), "Restore opening mode");
        }
        Equip(Part.ChargeLaser);
        Check(game.Gun.SelectMode(AttackMode.Charge), "Laser unlock");
        game.Gun.Trigger(true, true, 0, out _);
        game.CycleAttackMode(true);
        Check(!game.Gun.Charging && game.Gun.Mode != AttackMode.Charge, "Switch cancels charge");
        Equip(Part.DewCore);
        Check(game.Gun.SelectMode(startMode), "Restore after laser removal");
        Debug.Log("ATTACK MODE HUD PASS");
        game.Collect(game.Run.Need);
        Check(game.Screen==ScreenState.Upgrade,"XP opens reward");
        VerifyDescriptions(false);
        var offered=game.Offers[0];
        game.Choose(0);
        Check(game.Playing && game.Run.Bag[0].Kind==offered,"reward stored");
        int bagStart = game.Run.Equipment.Length;
        Check(!(bool)Call("MovePart",bagStart,1),"assembly requires station");
        var world = typeof(BattleSession).GetField("worldRewards",Methods).GetValue(game);
        var stationPrefab = (Animator)world.GetType().GetField("stationPrefab",Methods).GetValue(world);
        var station = Object.Instantiate(stationPrefab,game.transform.position+Vector3.up*.1f,Quaternion.identity);
        world.GetType().GetMethod("RegisterStation",Methods).Invoke(world,new object[]{station});
        world.GetType().GetMethod("Tick",Methods).Invoke(world,new object[]{0f,true});
        Check(game.Screen==ScreenState.Bag && game.Offers==null,"station opens assembly");
        var stationFeedback = VerifyStationFeedback();
        while (stationFeedback.MoveNext()) yield return null;
        game.Run.StoreReward(offered);
        Check((bool)Call("MovePart",bagStart,1),"equip reward");
        game.Run.StoreReward(offered);
        Check((bool)Call("MovePart",bagStart,1) && game.Run.Equipment[1].Level==2,"merge reward");
        var stationView = Object.FindAnyObjectByType<UpgradeStationView>();
        typeof(UpgradeStationView).GetMethod("Refresh", Methods).Invoke(stationView,null);
        var mergedSlot = stationView.equipment[1].target;
        var pointer = new PointerEventData(EventSystem.current);
        mergedSlot.OnPointerEnter(pointer);
        var expected = BattleItemChoiceView.GetInfo(offered, 2).Description;
        Check(stationView.detail.tier.text == "II" && stationView.detail.description.text.Replace("\n", "").EndsWith(expected) &&
            expected != BattleItemChoiceView.GetInfo(offered).Description, "merged slot shows level II effect values");
        mergedSlot.OnPointerExit(pointer);
        int lastSlot = game.Run.ActiveSlots - 1;
        Check((bool)Call("MovePart",1,bagStart) && (bool)Call("MovePart",0,lastSlot),"last slot usable at station");
        game.Resume();
        float waveEnd=Time.time+1.6f;
        while(Time.time<waveEnd) yield return null;
        var sky=game.transform.position+Vector3.up*30;
        Fire(sky);
        Check(game.Gun.Ammo==88 && game.Gun.LastFiredSlot==lastSlot,"assembled gun fires from last slot");
        yield return null;
        var hud=Object.FindAnyObjectByType<S.Battle.UI.BattleHudView>();
        var highlights=(UnityEngine.UI.Image[])hud.GetType().GetField("slotSelection",Methods).GetValue(hud);
        Check(highlights[lastSlot % highlights.Length].enabled && highlights.Count(h => h.enabled) == 1,"HUD shows fired slot on last page");

        var front=game.transform.forward;
        var point=(Vector3)Call("GroundBelow",game.transform.position+front*6);
        var target=(BattleEnemy)Call("SpawnAt",game.roster[0],false,point);
        typeof(BattleEnemy).GetField("speed",Methods).SetValue(target,0f);
        Physics.SyncTransforms();
        Equip(Part.Magnet);
        typeof(BattleEnemy).GetProperty("Hp").SetValue(target,500f);
        typeof(BattleEnemy).GetField("nextRecoilTime",Methods).SetValue(target,float.PositiveInfinity);
        float before=target.Hp;
        Fire(target.Aim);
        Check(TwinShotIs(2f),"positive pole uses ivory round");
        float end=Time.time+.35f;
        while(Time.time<end) yield return null;
        Fire(target.Aim);
        Check(TwinShotIs(-2f),"negative pole uses ink round");
        end=Time.time+1.6f;
        float joinedAt=-1,formedAt=-1,landedAt=-1,peakY=0,lastY=0;
        Vector3 lastOrb=Vector3.zero;
        bool fell=false,damageAtLanding=false;
        float hpAtMerge=0;
        while(Time.time<end)
        {
            var plus=GameObject.Find("正极");
            var minus=GameObject.Find("负极");
            if (plus && minus && joinedAt<0)
            {
                joinedAt=Time.time;
                hpAtMerge=target.Hp;
            }
            var orb=GameObject.Find("黑白共鸣球");
            if (orb)
            {
                Check(!plus && !minus && MeshIs("黑白共鸣球","Battle_Model_Resonance"),"paired fish fuse into one marbled orb");
                lastOrb=orb.transform.position;
                lastY=lastOrb.y-target.transform.position.y;
                if (formedAt<0) { formedAt=Time.time; peakY=lastY; }
                peakY=Mathf.Max(peakY,lastY);
                fell |= peakY-lastY>.19f;
            }
            else if (formedAt>=0 && landedAt<0 && ImpactAt(lastOrb,.57f,3))
            {
                landedAt=Time.time;
                damageAtLanding=target.Hp<hpAtMerge;
            }
            yield return null;
        }
        Check(joinedAt>=0 && formedAt-joinedAt>=.63f && formedAt-joinedAt<.72f && fell && landedAt>formedAt &&
            Mathf.Abs(landedAt-joinedAt-1f)<.06f && damageAtLanding,$"Magnet merge {joinedAt}/{formedAt}/{landedAt} fall={fell} hit={damageAtLanding}");
        Check(!GameObject.Find("正极") && !GameObject.Find("负极"),"resonated glyphs retire after impact");
        Check(Mathf.Abs(before-target.Hp-baseDamage * (.55f*2+1.1f))<.001f,"two magnetic hits and dual-pole damage: "+(before-target.Hp));
        float magnetEnd=Time.time+4.1f;
        while(Time.time<magnetEnd) yield return null;
        before=target.Hp;
        Equip(Part.Gravity);
        int ammo=game.Gun.Ammo;
        Fire(target.Aim);
        var sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
        Check(FlightIs(sphere.name) && GameObject.Find("引力弹碎光"),"gravity uses an ink sphere with inward sparks");
        end=Time.time+.45f;
        while(Time.time<end) yield return null;
        Check(game.Gun.Ammo==ammo-8 && Mathf.Abs(before-target.Hp-baseDamage * .4f)<.001f && GameObject.Find("引力黑洞"),"gravity contact and fee");

        var particles=GameObject.Find("引力场粒子").GetComponent<ParticleSystem>();
        Check(MeshIs("引力黑洞",sphere.name) && particles.particleCount>0,"gravity well core and attraction particles");
        Check(Vector3.Dot(particles.transform.up,Vector3.up)>.9999f &&
            Vector3.Dot(GameObject.Find("引力黑洞").transform.up,Vector3.up)>.9999f,"horizontal gravity field and core");
        int restingCount=particles.particleCount;
        end=Time.time+1f;
        bool gravityPulse=false;
        while(Time.time<end)
        {
            gravityPulse |= particles.particleCount>restingCount;
            yield return null;
        }
        Check(gravityPulse && Mathf.Abs(before-target.Hp-baseDamage * (.4f+.2f))<.001f,"gravity pulse coincides with first damage tick");
        Equip(Part.ChargeLaser);
        Check(game.Gun.SelectMode(AttackMode.Charge), "Laser grants charge mode");
        game.Gun.Tick(1);
        ammo=game.Gun.Ammo;
        game.Gun.Trigger(true,true,0,out _);
        game.Gun.Trigger(false,true,2f,out _);
        Check(game.Gun.LaserChargeProgress==1f,"full charge value exposed to presentation");
        var ammoArt=typeof(BattleSession).GetProperty("AmmoArt",Methods).GetValue(game);
        var muzzle=(Vector3)typeof(BattleSession).GetProperty("MuzzlePosition",Methods).GetValue(game);
        var laserDirection=(target.Aim-muzzle).normalized;
        ammoArt.GetType().GetMethod("UpdateCharge",Methods).Invoke(ammoArt,new object[]{game.Gun.LaserChargeProgress,muzzle,laserDirection});
        Check(MeshIs("蓄力枪口","LaserMuzzleCharge"),"charging uses muzzle model");
        ammoArt.GetType().GetMethod("UpdateCharge",Methods).Invoke(ammoArt,new object[]{0f,muzzle,laserDirection});
        Check(game.Gun.Trigger(false,false,0,out var laser) && game.Gun.Ammo==ammo,"full native charge");
        var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.transform.position=target.Aim+laserDirection*3.5f;
        wall.transform.localScale=Vector3.one*.9f;
        Physics.SyncTransforms();
        Call("FireGroup",laser,(Vector3?)target.Aim);
        end=Time.time+3.65f;
        bool actorFlash=false, wallEnd=false;
        while(Time.time<end)
        {
            actorFlash |= MeshIs("LaserActorContact FX","LaserActorContact");
            wallEnd |= MeshIs("激光墙面终点","LaserSurfaceEnd");
            yield return null;
        }
        Object.Destroy(wall);
        Check(!game.Gun.Channeling && game.Gun.Ammo==ammo-24,"12 paid laser ticks");
        Check(actorFlash && wallEnd,"laser shows distinct actor and wall effects");

        game.Gun.StartReload();
        game.Gun.Tick(game.Gun.ReloadDuration);
        var landing=(Vector3)Call("GroundBelow",game.transform.position+front*4);
        Equip(Part.DewCore,Part.ImpactRelay,Part.ChargeLaser);
        ammo=game.Gun.Ammo;
        Fire(landing);
        end=Time.time+.2f;
        while(Time.time<end) yield return null;
        Check(Object.FindObjectsByType<LineRenderer>(FindObjectsSortMode.None).Any(line=>line.name=="蓄力激光"),"impact produced free laser");
        end=Time.time+.65f;
        while(Time.time<end) yield return null;
        Check(game.Gun.Ammo==ammo-3 && !game.Gun.Channeling,"free relay ticks");
        Fire(landing);
        end=Time.time+.65f;
        while(Time.time<end) yield return null;
        Check(game.Gun.Ammo==ammo-6 && !game.Gun.Channeling,"relayed right laser is removed from the cursor");
        game.Gun.StartReload();
        game.Gun.Tick(game.Gun.ReloadDuration);
        Check(game.Gun.Ammo==game.Gun.Capacity,"reload completes loop");

        foreach (var old in Object.FindObjectsByType<BattleEnemy>(FindObjectsSortMode.None))
            if (old.Hp>0) old.Hit(old.Hp);
        // Exercise each native projectile/beam path using the same gun and fresh stationary targets.
        foreach (var kind in new[]{Part.DewCore,Part.FocusCore,Part.SeedCore,Part.GrenadeCore,Part.HornCore})
        {
            var foe=(BattleEnemy)Call("SpawnAt",game.roster[0],false,point);
            typeof(BattleEnemy).GetField("speed",Methods).SetValue(foe,0f);
            Physics.SyncTransforms();
            Equip(kind);
            if (kind==Part.FocusCore) typeof(BattleEnemy).GetProperty("Hp").SetValue(foe,300f);
            before=foe.Hp;
            var aim=kind==Part.GrenadeCore ? point+game.transform.right*1.2f : foe.Aim;
            Fire(aim);
            end=Time.time+2;
            while(foe.Hp==before && Time.time<end) yield return null;
            float coefficient=game.Catalog.GetAmmo(kind, 1).DamageMultiplier;
            float hits = (before - foe.Hp) / (baseDamage * coefficient);
            Check(kind == Part.SeedCore ? hits >= .99f && hits <= 6.01f &&
                Mathf.Abs(hits - Mathf.Round(hits)) < .001f : Mathf.Abs(hits - 1f) < .001f,
                "native impact " + kind + " damage " + (before - foe.Hp));
            if (kind==Part.FocusCore)
            {
                Check(ImpactAt(foe.Aim,foe.GetComponent<BoxCollider>().bounds.extents.magnitude+.2f),
                    "ordinary focus uses its original spark and ring colour after magnetic impacts");
                for(int i=1;i<4;i++) { Fire(foe.Aim); yield return null; }
                Check(Mathf.Abs(before-foe.Hp-baseDamage * (4*.5f+2))<.001f,"focus fourth hit");
                var mark=GameObject.Find("Focus progress sprite");
                Check(mark && mark.TryGetComponent(out UnityEngine.UI.RawImage ring) && ring.texture &&
                    ring.texture.name=="Battle_atlas_FocusProgress","focus progress rendered from the 2D atlas");
                VerifyFocusIsolation(foe, point);
                continue;
            }
            foe.Hit(foe.Hp);
        }
        Equip(Part.Magnet);
        var left=(BattleEnemy)Call("SpawnAt",game.roster[0],false,point-game.transform.right*1.8f);
        var right=(BattleEnemy)Call("SpawnAt",game.roster[0],false,point+game.transform.right*1.8f);
        var middle=(BattleEnemy)Call("SpawnAt",game.roster[0],false,point);
        foreach(var foe in new[]{left,right,middle})
            typeof(BattleEnemy).GetField("speed",Methods).SetValue(foe,0f);
        Physics.SyncTransforms();
        Fire(left.Aim);
        end=Time.time+.35f;
        while(Time.time<end) yield return null;
        before=middle.Hp;
        Fire(right.Aim);
        end=Time.time+.4f;
        bool crossingSpark=false;
        while(Time.time<end)
        {
            crossingSpark |= ImpactAt(middle.Aim,middle.GetComponent<BoxCollider>().bounds.extents.magnitude+.15f,2);
            yield return null;
        }
        Check(crossingSpark,"crossing target receives twin glaze impact without focus rings");
        var link=GameObject.Find("磁力线").GetComponent<LineRenderer>();
        Check(link.positionCount>2 && middle.Hp<before,"magnetic arc hits crossing target");
        Vector3 mid=link.GetPosition(link.positionCount/2);
        end=Time.time+.12f;
        while(Time.time<end) yield return null;
        Check(Vector3.Distance(mid,link.GetPosition(link.positionCount/2))>.0001f,"magnetic line moves between fixed targets");
        foreach (var old in Object.FindObjectsByType<BattleEnemy>(FindObjectsSortMode.None))
            if (old.Hp>0) old.Hit(old.Hp);
        while (link && link.gameObject.activeSelf) yield return null;
        // Fire through the same projectile collision path as player input, on the arena mesh.
        var floorA = (Vector3)Call("GroundBelow", landing - game.transform.right * 1.6f);
        var floorB = (Vector3)Call("GroundBelow", landing + game.transform.right * 1.6f);
        Fire(floorA);
        end = Time.time + .25f;
        while (Time.time < end) yield return null;
        Check(!GameObject.Find("磁力线"), "A single terrain pole should remain unpaired");
        Fire(floorB);
        end = Time.time + .5f;
        while (!GameObject.Find("磁力线") && Time.time < end) yield return null;
        var terrainArc = GameObject.Find("磁力线");
        Check(terrainArc, "Two opposite floor hits must form a magnetic line");
        var wire = terrainArc.GetComponent<LineRenderer>();
        var from = wire.GetPosition(0);
        var to = wire.GetPosition(wire.positionCount - 1);
        Check(Vector3.Distance(from, floorB) < 1f && Vector3.Distance(to, floorA) < 1f,
            "Floor arc ends at the two impact positions");
        var walkingKind = game.roster.First(spec => spec.hoverHeight == 0 && !spec.elite && !spec.boss);
        var crossing = (BattleEnemy)Call("SpawnAt", walkingKind, false, (from + to) * .5f - Vector3.up * .12f);
        typeof(BattleEnemy).GetField("speed",Methods).SetValue(crossing,0f);
        Physics.SyncTransforms();
        before = crossing.Hp;
        end = Time.time + .7f;
        while (crossing.Hp == before && Time.time < end) yield return null;
        Check(crossing.Hp < before, "Terrain arc damages a crossing enemy");
        crossing.Hit(crossing.Hp);
        while (terrainArc && terrainArc.activeSelf) yield return null;
        end = Time.time + 3f;
        while (Time.time < end) yield return null;

        foreach (bool floorFirst in new[] { true, false })
        {
            var host = (BattleEnemy)Call("SpawnAt",walkingKind,false,point);
            typeof(BattleEnemy).GetField("speed",Methods).SetValue(host,0f);
            yield return null;
            Physics.SyncTransforms();
            Physics.SyncTransforms();
            Fire(floorFirst ? floorA : host.Aim);
            end = Time.time + .3f;
            while (Time.time < end) yield return null;
            Fire(floorFirst ? host.Aim : floorA);
            end = Time.time + .5f;
            while (!GameObject.Find("磁力线") && Time.time < end) yield return null;
            var mixedArc = GameObject.Find("磁力线");
            Check(mixedArc, $"Terrain/enemy pairing, ground first={floorFirst} ammo={game.Gun.Ammo} hp={host.Hp}");
            host.Hit(host.Hp);
            yield return null;
            yield return null;
            Check(mixedArc && mixedArc.activeSelf, "Mixed link survives its enemy");
            float linkDeadline = Time.time + 2.6f;
            while (mixedArc && mixedArc.activeSelf && Time.time < linkDeadline) yield return null;
            Check(!mixedArc || !mixedArc.activeSelf, "Mixed link retires on its own timer");
            end = Time.time + 5f;
            while (Time.time < end) yield return null;
        }

        foreach (int tier in new[]{1,2,3})
        {
            Equip(Part.GrenadeCore);
            typeof(ChainItem).GetProperty("Level").SetValue(game.Run.Equipment[0],tier);
            game.Gun.Refresh();
            Fire(sky);
            var shell=Object.FindAnyObjectByType<WaterGrenade>();
            Check(shell && Mathf.Approximately((float)typeof(WaterGrenade).GetField("blastRadius",Methods).GetValue(shell),3.5f + .5f * tier),
                "grenade base radius tier "+tier);
            end=Time.time+3.2f;
            while(Time.time<end) yield return null;
        }
        Array.Clear(game.Run.Bag,0,game.Run.Bag.Length);
        int lastBagSlot = game.Run.Bag.Length - 1;
        for (int i=0;i<lastBagSlot;i++) game.Run.StoreReward(Part.DewCore);
        Call("OpenChestReward",0,null);
        Check(game.Offers.Length==4 && game.Offers.Distinct().Count()==4,"four distinct chest parts");
        var selected=game.Offers[1];
        game.Choose(1);
        Check(!game.Playing && game.Run.Bag[lastBagSlot]==null,"first chest pick remains pending");
        VerifyDescriptions(true);
        game.Choose(4);
        Call("ConfirmChest");
        Check(game.Playing && game.Run.Bag[lastBagSlot].Kind==selected,"confirmation grants both picks");
        Call("OpenChestReward",game.Run.Need,null);
        game.Choose(0);
        Check(game.Screen==ScreenState.Upgrade && game.Run.Pending==1,"full bag blocks collection");
        game.Choose(-1);
        Check(game.Screen==ScreenState.Upgrade && game.Run.Pending==1,"chest skip preserves pending level");
        game.Choose(-1);
        Check(game.Playing,"level reward resolves after chest");
    }
}
