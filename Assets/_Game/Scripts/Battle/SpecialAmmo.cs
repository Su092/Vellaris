using System.Collections;
using System.Collections.Generic;
using S.Core;
using UnityEngine;

namespace S.Battle
{
    // Scene-owned effects keep the shot's damage snapshot, including after a weapon switch.
    internal sealed class SpecialAmmo : MonoBehaviour
    {
        const int Enemies = 1 << BattleSession.EnemyLayer;
        const float LinkDistance = 6f;
        BattleSession game;
        GunRuntime channel;
        int channelVersion;
        bool positive;
        readonly List<GameObject> allies = new List<GameObject>();
        readonly List<Pole> poles = new List<Pole>();

        // Bits 0/1 are active polarities. Bits 2/3 record which glyph was drawn this frame.
        readonly Dictionary<BattleEnemy,int> visiblePoles = new Dictionary<BattleEnemy,int>();

        readonly MagneticContactSampler contacts = new MagneticContactSampler();
        FocusRound focusImpact;

        internal void Bind(BattleSession owner)
        {
            game=owner;
            focusImpact=Resources.Load<FocusRound>("BattleRounds/Battle_Round_TuningFork");
        }
        internal bool NextPole() => positive = !positive;
        bool Finished => game.Screen == ScreenState.Defeat || game.Screen == ScreenState.Victory;

        GameObject Marker(string label,Vector3 point,float diameter,Material material)
        {
            var obj = new GameObject(label,typeof(MeshFilter),typeof(MeshRenderer));
            obj.transform.SetParent(game.ground.transform,false);
            obj.transform.position = point;
            obj.transform.localScale = Vector3.one * diameter;
            obj.GetComponent<MeshFilter>().sharedMesh = game.WaterDrop.flight;
            obj.GetComponent<MeshRenderer>().sharedMaterial = material;
            return obj;
        }
        LineRenderer Line(string label,float width)
        {
            var line = new GameObject(label).AddComponent<LineRenderer>();
            line.transform.SetParent(transform,false);
            line.sharedMaterial = game.AmmoArt.EnergyStroke;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = 2;
            line.startWidth = line.endWidth = width;
            return line;
        }

        internal void CancelChannel()
        {
            channelVersion++;
            channel?.EndChannel();
            channel = null;
        }
        internal void BeginLaser(Shot shot,Vector3 origin,Vector3 direction,bool muzzle,GunRuntime payer,bool aimLive)
        {
            if (payer != null) channel = payer;
            StartCoroutine(Laser(shot,origin,direction,muzzle,payer,aimLive,channelVersion));
        }
        IEnumerator Laser(Shot shot,Vector3 start,Vector3 initial,bool muzzle,GunRuntime payer,bool aimLive,int version)
        {
            int ticks = shot.BeamTicks;
            int count = Mathf.Max(1,shot.Pellets);
            var lines = new LineRenderer[count];
            var endings = new GameObject[count];
            for (int i=0;i<count;i++)
            {
                lines[i] = Line("蓄力激光",shot.Radius);
                lines[i].enabled=false;
            }
            float elapsed = 0, visualAge = 0;
            bool ignited = false;
            Vector3 lastOrigin = start, lastAxis = initial;
            Vector3 homingDirection = initial;
            BattleEnemy locked = null;
            bool active = true;
            while (ticks > 0 && !Finished && active && (payer == null || version == channelVersion))
            {
                yield return null;
                if (!game.Playing || (payer != null && version != channelVersion)) continue;
                Vector3 origin = muzzle ? game.MuzzlePosition : start;
                Vector3 axis = aimLive || shot.Trajectory == Part.Guidance ? game.Aim(origin,shot.Range) : initial;
                if (shot.Trajectory == Part.Homing)
                {
                    locked = game.Track(locked, shot.Range);
                    Vector3 desired = locked ? locked.Aim - origin : axis;
                    homingDirection = PartFlight.TurnTowards(homingDirection, desired, Time.deltaTime);
                    axis = homingDirection;
                }
                if (shot.Trajectory == Part.Orbit)
                    axis = Quaternion.AngleAxis(Time.time*shot.OrbitSpeed/PartFlight.OrbitRadius*Mathf.Rad2Deg,Vector3.up)*game.transform.forward;
                bool covered = muzzle && Physics.Linecast(game.PlayerAimPosition,origin,BattleSession.MapMask);
                if (covered) origin = game.PlayerAimPosition;
                visualAge += Time.deltaTime;
                lastOrigin = origin;
                lastAxis = Direction(0);
                float width = shot.Radius*Mathf.Lerp(.22f,1,Mathf.SmoothStep(0,1,Mathf.Clamp01(visualAge/.085f)));
                if (!ignited)
                {
                    ignited = true;
                    LaserFlash(origin,lastAxis,shot.Radius*2.9f);
                }
                for (int i=0;i<count;i++)
                {
                    Vector3 dir = Direction(i);
                    bool hitMap = Physics.Raycast(origin,dir,out var wall,shot.Range,BattleSession.MapMask);
                    var end = hitMap ? wall.point : origin+dir*shot.Range;
                    lines[i].enabled=true;
                    lines[i].startWidth=width*(1+.085f*Mathf.Sin(visualAge*29));
                    lines[i].endWidth=width*.84f;
                    lines[i].SetPosition(0,origin);
                    lines[i].SetPosition(1,end);
                    if (hitMap)
                    {
                        var face=SpecialAmmoPresentation.OnSurface(wall.normal);
                        float size=Mathf.Max(shot.Radius*3.9f,.11f)*(1+.10f*Mathf.Sin(visualAge*18));
                        var loc=end+wall.normal*.018f;
                        if (!endings[i]) endings[i]=game.AmmoArt.Model("LaserSurfaceEnd","激光墙面终点",loc,face,size);
                        if (endings[i])
                        {
                            endings[i].SetActive(true);
                            endings[i].transform.SetPositionAndRotation(loc,face);
                            endings[i].transform.localScale=Vector3.one*size;
                        }
                    }
                    else if (endings[i]) endings[i].SetActive(false);
                }
                elapsed += Time.deltaTime;
                while (ticks > 0 && elapsed+.00001f >= .1f)
                {
                    if (payer != null && !payer.PayBeamTick()) { active = false; break; }
                    ticks--;
                    elapsed -= .1f;
                    for (int i=0;i<count;i++)
                    {
                        Vector3 dir = Direction(i);
                        var pellet = shot.ForPellet(i);
                        TracePulse(pellet,origin,dir);
                        if (pellet.Burst>1) StartCoroutine(RepeatPulse(pellet,origin,dir));
                    }
                }

                Vector3 Direction(int i)
                {
                    if (covered) return (game.MuzzlePosition-origin).normalized;
                    return i == 0 ? axis : Quaternion.AngleAxis((i==1 ? -20 : 20)*shot.Spread,Vector3.up)*axis;
                }
            }
            foreach (var endpoint in endings) if (endpoint) Destroy(endpoint);
            if (ignited && game.Playing)
            {
                LaserFlash(lastOrigin,lastAxis,shot.Radius*1.85f);
                StartCoroutine(CloseLines(lines));
            }
            else foreach (var line in lines) Destroy(line.gameObject);
            if (payer != null && version == channelVersion)
            {
                CancelChannel();
                if (payer.Ammo == 0) payer.StartReload();
            }
        }

        void LaserFlash(Vector3 origin,Vector3 direction,float size)
        {
            if (direction.sqrMagnitude < .0001f) return;
            var rotation=Quaternion.LookRotation(direction)*Quaternion.Euler(90f,0,0);
            game.AmmoArt.Play("LaserMuzzleCharge",origin+direction*.06f,rotation,size,.12f,.8f,1.22f);
        }

        IEnumerator CloseLines(LineRenderer[] lines)
        {
            float age=0;
            var widths=new Vector2[lines.Length];
            for (int i=0;i<lines.Length;i++) widths[i]=new Vector2(lines[i].startWidth,lines[i].endWidth);
            while (age<.079f && game.Playing)
            {
                float t=1-Mathf.Clamp01(age/.079f);
                for (int i=0;i<lines.Length;i++)
                {
                    lines[i].startWidth=widths[i].x*t;
                    lines[i].endWidth=widths[i].y*t;
                }
                yield return null;
                age+=Time.deltaTime;
            }
            foreach (var line in lines) if (line) Destroy(line.gameObject);
        }

        void TracePulse(Shot shot,Vector3 origin,Vector3 dir)
        {
            float reach = shot.Range;
            bool blocked = Physics.Raycast(origin,dir,out var wall,reach,BattleSession.MapMask);
            if (blocked) reach = wall.distance;
            foreach (var hit in Physics.RaycastAll(origin,dir,reach,Enemies,QueryTriggerInteraction.Ignore))
                if (hit.collider.TryGetComponent<BattleEnemy>(out var e))
                {
                    if (e.Hp>0)
                        game.AmmoArt.Play("LaserActorContact",hit.point+hit.normal*.018f,
                            SpecialAmmoPresentation.OnSurface(hit.normal),Mathf.Max(.27f,shot.Radius*4.2f),.13f,.44f,1.14f);
                    game.Contact(shot,e,hit.point,hit.normal,dir,shot.Damage);
                }
            if (blocked) game.Contact(shot,null,wall.point,wall.normal,dir,shot.Damage);
        }

        IEnumerator RepeatPulse(Shot shot,Vector3 origin,Vector3 dir)
        {
            for (int n=1;n<shot.Burst;n++)
            {
                yield return new WaitForSeconds(.08f);
                if (Finished) yield break;
                TracePulse(shot,origin,dir);
            }
        }

        sealed class Pole
        {
            public Shot shot;
            public BattleEnemy enemy;
            public int generation;
            public GameObject marker;
            public BoxCollider body;
            public float initialYaw;
            public Vector3 normal;
            public float attachedAt;
            public Vector3 anchor;
            public Vector3 Point => enemy ? enemy.transform.TransformPoint(anchor) : anchor;
            public float expires;
            public bool spent, resonating;
            public bool HostAlive => !attachedToEnemy || (enemy && enemy.SpawnVersion == generation && enemy.Hp > 0 && enemy.isActiveAndEnabled);
            public bool Alive => marker && HostAlive;
            public Vector3 LinePoint => attachedToEnemy ? enemy.Aim : anchor + normal * .12f;
            public bool attachedToEnemy;
        }
        internal void Attach(Shot shot,BattleEnemy target,Vector3 point,Vector3 normal)
        {
            if (target && target.Hp <= 0) return;
            string label=shot.Positive ? "正极" : "负极";
            var mark=game.AmmoArt.Model(shot.Positive ? "MagnetPositiveMark" : "MagnetNegativeMark",
                label,point,Quaternion.identity,.45f);
            if (!mark)
            {
                mark=new GameObject(label);
                mark.transform.SetParent(game.ground.transform,false);
            }
            var pole = new Pole { shot = shot, enemy = target,
                generation = target ? target.SpawnVersion : 0,
                anchor = target ? target.transform.InverseTransformPoint(point) : point,
                marker = mark, attachedAt = Time.time, attachedToEnemy = target,
                body = target ? target.GetComponent<BoxCollider>() : null,
                normal = normal, initialYaw = game.eyes.transform.eulerAngles.y,
                expires = Time.time+(shot.Level+3)*shot.Duration*(target ? 1 : .5f) };
            DrawPole(pole,false);
            poles.Add(pole);
            Pole match = null;
            float best = LinkDistance*shot.Area;
            foreach (var other in poles)
            {
                if (!other.Alive || other.spent || other.expires <= Time.time ||
                    other.shot.Positive == shot.Positive) continue;
                float distance = Vector3.Distance(point,other.Point);
                if (target && other.enemy == target) { match = other; break; }
                if (distance <= best) { match = other; best = distance; }
            }
            if (match == null) return;
            if (target && match.enemy == target)
            {
                // Each attached pair sustains one effect for the overlap of its two lifetimes.
                pole.spent = match.spent = true;
                pole.resonating = match.resonating = true;
                StartCoroutine(DualPole(pole,match));
                return;
            }
            pole.spent = match.spent = true;
            foreach (var attached in poles)
                if (attached.enemy && (attached.enemy == target || attached.enemy == match.enemy))
                    attached.spent = true;
            StartCoroutine(MagneticLine(pole,match));
        }
        IEnumerator DualPole(Pole a,Pole b)
        {
            float start=Time.time;
            float until=Mathf.Min(a.expires,b.expires);
            const float mergeTime=.12f, ignitionTime=.035f, dropTime=.09f;
            const float sequenceTime=mergeTime+ignitionTime+dropTime;
            float landing=Mathf.Min(start+sequenceTime,until);
            var crown=contacts.Sample(a.enemy,Vector3.up,a.enemy.Aim);
            var head=crown.Position;
            var offsetA=a.marker.transform.position-head;
            var offsetB=b.marker.transform.position-head;
            var rotA=a.marker.transform.rotation;
            var rotB=b.marker.transform.rotation;
            var facing=Quaternion.Euler(0,game.eyes.transform.eulerAngles.y,0);
            a.marker.SetActive(true);
            b.marker.SetActive(true);
            GameObject orb=null;
            while (!Finished && a.Alive && b.Alive && Time.time<landing)
            {
                float phase=Mathf.InverseLerp(start,landing,Time.time)*sequenceTime;
                head=crown.Position;
                if (phase<mergeTime)
                {
                    DrawMerge(a,offsetA,rotA,head,facing,phase/mergeTime);
                    DrawMerge(b,offsetB,rotB,head,facing,phase/mergeTime);
                }
                else
                {
                    if (!orb)
                    {
                        a.marker.SetActive(false);
                        b.marker.SetActive(false);
                        orb=game.AmmoArt.Model("MagnetLightningOrb","共鸣闪电球",head,facing,.60f);
                    }
                    if (orb)
                    {
                        float fall=Mathf.Clamp01((phase-mergeTime-ignitionTime)/dropTime);
                        float charge=Mathf.Clamp01((phase-mergeTime)/ignitionTime);
                        float height=Mathf.Lerp(.85f,.19f,fall*fall);
                        float turn=22f+(phase-mergeTime)*650f;
                        var pose=orb.transform;
                        pose.SetPositionAndRotation(head+Vector3.up*height,facing*Quaternion.Euler(11f,turn,7f));
                        float size=Mathf.Lerp(.46f,.60f,Mathf.Sin(charge*Mathf.PI*.5f));
                        pose.localScale=new Vector3(1-.12f*fall,1+.19f*fall,1-.12f*fall)*size;
                    }
                }
                yield return null;
            }
            if (orb)
            {
                orb.SetActive(false);
                Destroy(orb);
            }
            if (a.marker) a.marker.SetActive(false);
            if (b.marker) b.marker.SetActive(false);
            if (Finished || !a.Alive || !b.Alive) yield break;
            MagneticImpact(a.enemy,crown,Vector3.up,1.9f);

            // Land the first eligible tick with the ball; keep the overlap's tick count and cadence.
            int ticks=Mathf.FloorToInt((until-start+.0001f)/.5f);
            for (int i=0;i<ticks;i++)
            {
                float next=landing+i*.5f;
                while (Time.time+.0001f<next && !Finished && a.Alive && b.Alive) yield return null;
                if (Finished || !a.Alive || !b.Alive) yield break;
                if (i>0) MagneticImpact(a.enemy,crown,Vector3.up,.94f);
                InstrumentProjectile.Hit(game,a.enemy,a.shot.Damage*(.20f/.45f),a.shot.SourceFrame);
            }
        }

        static void DrawMerge(Pole pole,Vector3 startOffset,Quaternion startRotation,Vector3 head,
            Quaternion facing,float t)
        {
            float join=Mathf.SmoothStep(0,1,t);
            float sign=pole.shot.Positive ? 1f : -1f;
            var flare=facing*Vector3.right*(sign*.19f*Mathf.Sin(t*Mathf.PI));
            var offset=Vector3.Lerp(startOffset,Vector3.up*.85f,join)+flare;
            var pose=pole.marker.transform;
            pose.SetPositionAndRotation(head+offset,Quaternion.Slerp(startRotation,facing,join));
            pose.localScale=Vector3.one*Mathf.Lerp(.45f,.24f,join);
        }

        void MagneticImpact(BattleEnemy enemy,MagneticContactSampler.Contact point,Vector3 normal,float size)
        {
            game.InstrumentImpacts.Get().Play(game,focusImpact,point.Position,normal,size,enemy,magneticBone:point.Bone);
        }

        void Discharge(Vector3 point,float size)
        {
            var view=game.eyes.transform.position-point;
            game.AmmoArt.Play("MagnetDischarge",point,
                SpecialAmmoPresentation.OnSurface(view),size,.22f,.34f,1.5f);
        }

        IEnumerator MagneticLine(Pole a,Pole b)
        {
            var line = Line("磁力线",.09f*a.shot.Area);
            line.positionCount = 13;
            line.numCornerVertices = 2;
            float started = Time.time;
            float until = started+2*a.shot.Duration;
            var ready = new Dictionary<BattleEnemy,float>();
            Vector3 lastFrom=a.Point,lastTo=b.Point;
            // Activated lines have their own lifetime; pole expiry only affects future pairings.
            while (Time.time<until && !Finished && a.HostAlive && b.HostAlive)
            {
                Vector3 from=a.LinePoint, to=b.LinePoint;
                lastFrom=from;
                lastTo=to;
                float age=Time.time-started;
                float flutter=Mathf.PerlinNoise(age*13.7f,1.71f);
                line.startWidth=line.endWidth=(.046f+.047f*flutter)*a.shot.Area;
                Vector3 axis=(to-from).normalized;
                Vector3 side=Vector3.Cross(axis,game.eyes.transform.forward);
                if (side.sqrMagnitude < .001f) side=Vector3.Cross(axis,game.eyes.transform.up);
                side.Normalize();
                Vector3 up=Vector3.Cross(axis,side);
                float amplitude=Mathf.Min(.14f*a.shot.Area,Vector3.Distance(from,to)*.055f);
                for (int i=0;i<line.positionCount;i++)
                {
                    float t=(float)i/(line.positionCount-1);
                    float bend=4*t*(1-t)*amplitude;
                    float kink=2*Mathf.PerlinNoise(i*1.37f+1.2f,age*12)-1;
                    float drift=Mathf.Sin(i*1.85f-age*16f);
                    var stroke = Vector3.Lerp(from,to,t)+bend*(side*(1.45f*kink+.31f*drift)+up*.42f*drift);
                    // Keep the arc visible when two shots hit the same patch of terrain.
                    if (!a.attachedToEnemy && !b.attachedToEnemy)
                        stroke += 4*t*(1-t)*(.18f*Vector3.Slerp(a.normal,b.normal,t) +
                            .15f*Mathf.Sin(t*2*Mathf.PI)*game.eyes.transform.right);
                    line.SetPosition(i,stroke);
                }
                if (game.Playing)
                    foreach (var c in Physics.OverlapCapsule(from,to,.12f*a.shot.Area,Enemies,QueryTriggerInteraction.Ignore))
                        if (c.TryGetComponent<BattleEnemy>(out var e) && (!ready.TryGetValue(e,out var time) || time<=Time.time))
                        {
                            ready[e]=Time.time+.5f;
                            // Project the nearest point on the beam to the visible skin of this target.
                            float along=Mathf.Clamp(Vector3.Dot(c.bounds.center-from,axis),0,Vector3.Distance(from,to));
                            Vector3 hit=from+axis*along;
                            Vector3 view=(game.eyes.transform.position-hit).normalized;
                            var surface=contacts.Sample(e,view,hit);
                            MagneticImpact(e,surface,view,1.35f);
                            InstrumentProjectile.Hit(game,e,a.shot.Damage*(.35f/.45f),a.shot.SourceFrame);
                        }
                yield return null;
            }
            if (game.Playing)
            {
                Discharge(lastFrom,.29f);
                Discharge(lastTo,.29f);
            }
            Destroy(line.gameObject);
        }
        void DrawPole(Pole pole,bool both)
        {
            float age=Time.time-pole.attachedAt;
            float sign=pole.shot.Positive ? 1f : -1f;
            Vector3 anchor;
            Quaternion rotation;
            if (pole.body)
            {
                var bounds=pole.body.bounds;
                float bob=.045f*Mathf.Sin(age*3.8f+sign*.45f);
                anchor=new Vector3(bounds.center.x,bounds.max.y+.38f+bob,bounds.center.z);
                if (both)
                {
                    var side=Vector3.ProjectOnPlane(game.eyes.transform.right,Vector3.up).normalized;
                    anchor+=side*(sign*.275f);
                }
                rotation=Quaternion.Euler(0,pole.initialYaw+sign*(18f+age*112f),0);
            }
            else
            {
                anchor=pole.Point+pole.normal*.060f;
                rotation=SpecialAmmoPresentation.OnSurface(pole.normal)*Quaternion.Euler(90,0,0);
            }
            float appear=1+.15f*Mathf.Exp(-age*11)*Mathf.Sin(age*24);
            float vanish=Mathf.SmoothStep(0,1,(pole.expires-Time.time)/.16f);
            pole.marker.transform.SetPositionAndRotation(anchor,rotation);
            pole.marker.transform.localScale=Vector3.one*(.45f*appear*vanish);
        }

        void LateUpdate()
        {
            visiblePoles.Clear();
            for (int i=poles.Count-1;i>=0;i--)
            {
                var pole=poles[i];
                if (pole.Alive && Time.time<=pole.expires && !Finished)
                {
                    if (pole.enemy && !pole.resonating)
                    {
                        visiblePoles.TryGetValue(pole.enemy,out int mask);
                        visiblePoles[pole.enemy]=mask | (pole.shot.Positive ? 1 : 2);
                    }
                    continue;
                }
                if (pole.marker)
                {
                    if (pole.Alive && game.Playing && !pole.spent) Discharge(pole.Point,.23f);
                    Destroy(pole.marker);
                }
                poles.RemoveAt(i);
            }
            for (int i=poles.Count-1;i>=0;i--)
            {
                var pole=poles[i];
                if (pole.resonating) continue;
                bool both=false;
                if (pole.enemy)
                {
                    int mask=visiblePoles[pole.enemy];
                    int drawn=pole.shot.Positive ? 4 : 8;
                    bool show=(mask & drawn)==0;
                    if (pole.marker.activeSelf!=show) pole.marker.SetActive(show);
                    if (!show) continue;
                    visiblePoles[pole.enemy]=mask|drawn;
                    both=(mask & 3)==3;
                }
                DrawPole(pole,both);
            }
        }

        internal void Summon(Shot shot,Vector3 point)
        {
            if (allies.Count >= 3)
            {
                RetireAlly(allies[0]);
                allies.RemoveAt(0);
            }
            game.AmmoArt.Hatch(point);
            bool sculpted=true;
            var ally=game.AmmoArt.Model("PaluAlly","帕鲁",point,Quaternion.identity,.35f);
            if (!ally)
            {
                sculpted=false;
                ally=Marker("帕鲁",point+Vector3.up*.45f,.85f,game.white);
            }
            allies.Add(ally);
            StartCoroutine(AllyFire(shot,ally,point,sculpted));
        }

        void RetireAlly(GameObject ally)
        {
            if (!ally || !ally.activeSelf) return;
            if (game.Playing)
                game.AmmoArt.Play("PaluAlly",ally.transform.position,ally.transform.rotation,.78f,.28f,1f,1f,Vector3.up*.17f);
            ally.SetActive(false);
            Destroy(ally);
        }

        IEnumerator AllyFire(Shot shot,GameObject ally,Vector3 point,bool sculpted)
        {
            float age=0, next=.75f, firedAt=-1f;
            float duration=(shot.Level == 1 ? 6f : shot.Level == 2 ? 10f : 15f)*shot.Duration;
            shot.Kind = Part.DewCore;
            shot.Pellets = Mathf.Max(1,shot.SummonPellets);
            shot.Radius *= .085f/.30f;
            shot.Speed *= 48f/16f;
            shot.Range = shot.Speed*.65f*(1+shot.RangeBonus);
            while (ally && ally.activeSelf && age<duration && !Finished)
            {
                yield return null;
                if (!ally || !ally.activeSelf || !game.Playing) continue;
                age = Mathf.Min(duration,age+Time.deltaTime);
                if (sculpted)
                {
                    float growth=Mathf.Lerp(.44f,.83f,Mathf.SmoothStep(0,1,Mathf.Clamp01(age/.26f)));
                    float recoil=1-Mathf.Clamp01((age-firedAt)/.15f);
                    ally.transform.position=point+Vector3.up*(.017f+.017f*Mathf.Sin(age*7f));
                    ally.transform.localScale=new Vector3(1+.11f*recoil,1-.15f*recoil,1+.09f*recoil)*growth;
                }
                while (next<=age+.00001f)
                {
                    next+=.75f;
                    var origin=point+Vector3.up*.45f;
                    BattleEnemy target=null;
                    float best=shot.Range;
                    foreach (var c in Physics.OverlapSphere(origin,best,Enemies,QueryTriggerInteraction.Ignore))
                    {
                        if (!c.TryGetComponent<BattleEnemy>(out var enemy) || enemy.Hp<=0) continue;
                        float distance=Vector3.Distance(origin,enemy.Aim);
                        if (distance>=best || Physics.Linecast(origin,enemy.Aim,BattleSession.MapMask)) continue;
                        best=distance;
                        target=enemy;
                    }
                    if (target)
                    {
                        if (sculpted)
                        {
                            var facing=target.Aim-origin;
                            facing.y=0;
                            if (facing.sqrMagnitude>.0001f) ally.transform.rotation=Quaternion.LookRotation(facing);
                            var muzzle=ally.transform.TransformPoint(game.AmmoArt.PaluMuzzle);
                            if (!Physics.Linecast(origin,muzzle,BattleSession.MapMask,QueryTriggerInteraction.Ignore) &&
                                !Physics.Linecast(muzzle,target.Aim,BattleSession.MapMask,QueryTriggerInteraction.Ignore))
                                origin=muzzle;
                            firedAt=age;
                        }
                        game.Emit(shot,origin,(target.Aim-origin).normalized,false,false);
                    }
                }
            }
            allies.Remove(ally);
            RetireAlly(ally);
        }
    }
}
