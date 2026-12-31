using S.Core.Balance;
using UnityEngine;
using static S.Battle.BossMotion;

namespace S.Battle
{
    public sealed partial class BattleEnemy
    {
        [System.Serializable]
        internal struct BossState
        {
            public BossAction action;
            public bool awakened, preferClose;
            public float age, wait, chargeCooldown, runDistance;
            public int hits;
            public Vector3 direction, target, launch;
        }

        const float ChargeRange = 18f, ChargeCooldown = 12f;
        float ChargeHalfWidth => (radius + .26f) * 1.3f;
        const float WaveRange = 5.6f, PoolRadius = 1.04f;
        const float WaveTime = .65f;
        static readonly int BossSignal = Shader.PropertyToID("_BossSignal");
        BossState bossState;
        BossEffects bossFx;
        float controlScale = 1;
        internal float ControlScale => controlScale;
        internal bool Armored => !dead && bossState.action != BossAction.None && bossState.action != BossAction.Crash;
        bool IsCobra => motion.BossPose.IsSerpent;
        Vector3 VictimPosition => AggroTarget?.Position ?? session.transform.position;

        void ResetBoss()
        {
            controlScale = IsBoss ? .30f : spec.elite ? .5f : stats.PackRole == PackRole.Heavy ? .65f :
                spec.tier == EnemyTier.Second ? .80f : 1f;
            bossState = default;
            crowdAgent.braced = false;
            if (!IsBoss || motion.BossPose == null) return;
            bossFx ??= new BossEffects(transform);
            obstacles ??= new RaycastHit[16];
            bossFx.Clear();
            Signal(0);
            bossState.wait = 2;
        }

        // Only fresh world placements play the entrance. Loading never rolls a new boss.
        internal void EnterArena()
        {
            if (!IsBoss || motion.BossPose == null) return;
            var toward = Vector3.ProjectOnPlane(session.transform.position - transform.position, Vector3.up);
            if (toward.sqrMagnitude > .001f) transform.rotation = motor.rotation = Quaternion.LookRotation(toward);
            BeginBoss(IsCobra ? BossAction.Rise : BossAction.Landing);
        }

        void RestoreBoss(BossState state)
        {
            if (motion.BossPose == null) return;
            bossState = state;
            motion.Enraged = state.awakened;
            transform.rotation = motor.rotation;
            if (state.action != BossAction.None && Duration(state.action) > 0 && state.direction.sqrMagnitude > .5f)
                BeginBoss(state.action, true);
            else
            {
                motion.Action = bossState.action = BossAction.None;
                bossFx.Clear();
                crowdAgent.braced = false;
                Signal(state.awakened ? .8f : 0);
            }
        }

        void BeginBoss(BossAction action, bool resume = false)
        {
            if (!resume)
            {
                bossState.action = action;
                if (action == BossAction.Charge) bossState.chargeCooldown = ChargeCooldown;
                bossState.age = 0;
                bossState.hits = 0;
                bossState.runDistance = 0;
                bossState.direction = motor.rotation * Vector3.forward;
                bossState.target = session.GroundBelow(VictimPosition);
            }
            attacking = resolved = false;
            desiredVelocity = facing = knockbackVelocity = Vector3.zero;
            motor.linearVelocity = Vector3.zero;
            collisionShot = default;
            status.ClearDisplacement();
            crowdAgent.braced = Armored;
            clip = spec.walk;
            clipAge = 0;
            motion.Action = action;
            SampleBoss();
        }

        void Signal(float weight)
        {
            hitProperties ??= new MaterialPropertyBlock();
            body.GetPropertyBlock(hitProperties);
            hitProperties.SetVector(BossSignal, new Vector4(weight, bossState.awakened ? 1 : 0, Time.time, transform.position.y));
            body.SetPropertyBlock(hitProperties);
        }

        void EndBoss()
        {
            if (bossFx == null) return;
            bossFx.Clear();
            crowdAgent.braced = false;
            motion.Action = bossState.action = BossAction.None;
            motion.Enraged = bossState.awakened && !dead;
            Signal(motion.Enraged ? .8f : 0);
            desiredVelocity = facing = Vector3.zero;
            motor.linearVelocity = Vector3.zero;
        }

        bool TickBoss(float dt, Vector3 forward, float distance)
        {
            if (motion.BossPose == null) return false;
            ref var state = ref bossState;
            state.chargeCooldown = Mathf.Max(0f, state.chargeCooldown - dt);
            if (state.action == BossAction.None)
            {
                state.wait -= dt;
                if (state.awakened) Signal(.8f);
                if (attacking) return false;
                if (!state.awakened && Hp <= .5f * MaxHp)
                {
                    state.awakened = true;
                    BeginBoss(IsCobra ? BossAction.Awaken : BossAction.Rage);
                    return true;
                }
                if (state.wait > 0 || distance > (IsCobra ? 21f : ChargeRange) ||
                    Physics.Linecast(Aim, AttackAim, BattleSession.MapMask, QueryTriggerInteraction.Ignore)) return false;
                bool close = distance <= (IsCobra ? 3.55f : WaveRange - .45f) && state.preferClose;
                // A crash or rage transition must not reset the charge timer.
                if (!IsCobra && !close && state.chargeCooldown > 0f) return false;
                // A waist-high ledge may leave the aim ray clear but block the
                // entire charge lane. Reposition before telegraphing. Once a skill
                // starts, its locked direction and crash rules remain authoritative.
                if (!IsCobra && !close && distance > reach && AggroTarget == null && session.EnemyFlow != null)
                {
                    float lane = Mathf.Min(distance - reach, ChargeRange);
                    if (WallDistance(forward, lane) < lane) return false;
                }
                // Turn into the lane before showing the first telegraph.
                if (Vector3.Dot(motor.rotation * Vector3.forward, forward) < .92f && distance > .1f)
                {
                    Face(forward);
                    SamplePose(Mathf.Repeat(clipAge,clip.length));
                    return true;
                }
                state.preferClose = !close;
                BeginBoss(IsCobra ? (close ? BossAction.Strikes : BossAction.Rain)
                    : (close ? BossAction.Stomp : BossAction.Charge));
                return true;
            }

            float old = state.age;
            state.age = Mathf.Min(old+dt, Duration(state.action));
            bool Cross(float marker) => old < marker && bossState.age >= marker;
            switch (state.action)
            {
                case BossAction.Landing:
                    if (Cross(LandAt)) session.Sounds.PlayAt(SfxId.BomberBlast, Aim);
                    break;
                case BossAction.Rise:
                    if (Cross(BreachAt)) session.Sounds.PlayAt(SfxId.InkSplash, Aim);
                    break;
                case BossAction.Rage:
                case BossAction.Awaken:
                    if (Cross(IsCobra ? 1.35f : 1f)) session.Sounds.PlayAt(SfxId.BomberBlast, Aim);
                    break;
                case BossAction.Charge:
                    if (old < Lock) TrackBoss(forward, Mathf.Min(dt,Lock-old), 125);
                    if (Cross(Windup)) session.Sounds.PlayAt(SfxId.Melee, Aim);
                    if (state.age >= Windup && old <= RunEnd)
                        TryStrike(0, radius + .84f, ChargeHalfWidth, 1.22f);
                    break;
                case BossAction.Crash:
                    if (Cross(.11f)) session.Sounds.PlayAt(SfxId.BomberBlast, Aim);
                    break;
                case BossAction.Stomp:
                    Wave(old, StepOne, 1, 4.3f);
                    Wave(old, StepTwo, 2, WaveRange);
                    break;
                case BossAction.Strikes:
                    if (state.age < .54f || state.age > .88f && state.age < 1.13f ||
                        state.age > 1.56f && state.age < 2.12f) TrackBoss(forward,dt,215);
                    if (Cross(FangOne)) Fang(0,2.85f);
                    if (Cross(FangTwo)) Fang(1,3.08f);
                    if (Cross(FangThree)) Fang(2,3.65f);
                    break;
                case BossAction.Rain:
                    if (old < 1.32f) state.target = session.GroundBelow(VictimPosition);
                    if (Cross(Spit))
                    {
                        state.launch = HeadPosition + state.direction*.38f;
                        session.Sounds.PlayAt(SfxId.Ranged, Aim);
                    }
                    for (int i=0; i<7 && session.Playing; i++)
                    {
                        float hit = RainHit(i);
                        if (state.age < hit) continue;
                        var p = RainPoint(i);
                        if (Cross(hit))
                        {
                            session.Sounds.PlayAt(SfxId.InkSplash, p);
                            session.Summons.Blast(p + Vector3.up*.45f, PoolRadius, damage*.62f);
                        }
                        var delta = session.transform.position-p;
                        if ((state.hits & 128)==0 && delta.y < .65f && Mathf.Abs(delta.y)<1 &&
                            delta.x*delta.x+delta.z*delta.z <= PoolRadius*PoolRadius &&
                            !Physics.Linecast(p+Vector3.up*.46f,session.PlayerAimPosition,BattleSession.MapMask))
                        {
                            state.hits |= 128;
                            HurtPlayer(.78f, delta);
                        }
                    }
                    break;
            }
            SampleBoss();
            if (state.age < Duration(state.action)) return true;
            bool intro = state.action == BossAction.Landing || state.action == BossAction.Rise;
            bool phase = state.action == BossAction.Rage || state.action == BossAction.Awaken;
            EndBoss();
            state.wait = intro || phase ? .85f : state.awakened ? 2.6f : 4.1f;
            cooldown = .36f;
            clipAge = 0;
            return true;
        }

        void TrackBoss(Vector3 forward, float dt, float rate)
        {
            if (forward.sqrMagnitude < .01f) return;
            bossState.direction = Vector3.RotateTowards(bossState.direction,forward,rate*Mathf.Deg2Rad*dt,0);
        }

        void BossMotor(float dt)
        {
            ref var s = ref bossState;
            motor.linearVelocity = Vector3.zero;
            motor.MoveRotation(Quaternion.LookRotation(s.direction));
            if (s.action != BossAction.Charge || s.age < Windup || s.age >= RunEnd) return;
            // The motor may take multiple physics steps in one rendered frame.
            // Test each swept interval and cap travel independently of render rate.
            float step = Mathf.Min(ChargeRange - s.runDistance, ChargeRange * dt / (RunEnd-Windup));
            if (step < .00001f) return;
            Vector3 p = motor.position;
            var next = p + step*s.direction;
            var xz = new Vector2(next.x,next.z);
            if (WallDistance(s.direction,step+.03f) < step+.03f ||
                (session.ClampToMap(xz,radius)-xz).sqrMagnitude > .00001f)
            {
                BeginBoss(BossAction.Crash);
                return;
            }
            TryStrike(0, radius + .84f + step, ChargeHalfWidth, 1.22f);
            if (!session.Playing) return;
            s.runDistance += step;
            motor.linearVelocity = s.direction * (step/dt);
        }

        RaycastHit[] obstacles;
        float WallDistance(Vector3 dir, float max)
        {
            Quaternion rotation = Quaternion.LookRotation(dir);
            int n = Physics.BoxCastNonAlloc(motor.position+rotation*box.center, box.size*.49f,
                dir,obstacles,rotation,max,BattleSession.MapMask,QueryTriggerInteraction.Ignore);
            float best = max;
            for (int i=0;i<n;i++)
                if (obstacles[i].collider != session.ground) best = Mathf.Min(best,obstacles[i].distance);
            return best;
        }

        void HurtPlayer(float multiplier, Vector3 direction) =>
            session.DamagePlayer(damage * multiplier * (1f-session.Gun.Effects.Reduction), direction, 1.2f);

        void Fang(int index, float length)
        {
            session.Sounds.PlayAt(SfxId.Melee,Aim);
            TryStrike(index,length,.98f,index==2 ? 1f : .65f);
        }

        void TryStrike(int index, float length, float width, float factor)
        {
            if ((bossState.hits & (1<<index)) != 0) return;
            var delta = Vector3.ProjectOnPlane(VictimPosition - motor.position,Vector3.up);
            float along = Vector3.Dot(delta,bossState.direction);
            if (along < -.14f || along > length || delta.sqrMagnitude-along*along > width*width ||
                Physics.Linecast(Aim, AttackAim, BattleSession.MapMask,QueryTriggerInteraction.Ignore)) return;
            bossState.hits |= 1<<index;
            if (AggroTarget != null) AggroTarget.Hurt(damage*factor, bossState.direction);
            else HurtPlayer(factor, bossState.direction);
        }

        void Wave(float old, float start, int bit, float range)
        {
            float age = bossState.age;
            if (age < start || old >= start+WaveTime) return;
            if (old < start)
            {
                session.Sounds.PlayAt(SfxId.BomberBlast,Aim);
                session.Summons.Blast(Aim,range,damage*.72f);
            }
            if ((bossState.hits & bit)!=0) return;
            var player = session.transform.position;
            var delta = Vector3.ProjectOnPlane(player-transform.position,Vector3.up);
            float r = delta.magnitude;
            if (r < range*(old-start)/WaveTime-.32f || r > range*Mathf.Clamp01((age-start)/WaveTime)+.32f ||
                player.y-session.GroundBelow(player).y > .45f ||
                Physics.Linecast(Aim,session.PlayerAimPosition,BattleSession.MapMask)) return;
            bossState.hits |= bit;
            HurtPlayer(.81f, delta);
        }

        static float RainHit(int index) => 2.69f + index*.105f;
        Vector3 RainPoint(int index)
        {
            Vector3 p = bossState.target;
            if (index > 0) p += Quaternion.AngleAxis(60*(index-1),Vector3.up)*bossState.direction*2.78f;
            var xy = session.ClampToMap(new Vector2(p.x,p.z),.4f);
            return session.GroundBelow(new Vector3(xy.x,p.y+.8f,xy.y));
        }

        void SampleBoss()
        {
            motion.ActionAge = bossState.age;
            SamplePose(clipAge,true);
            Signal(motion.BossPose.Power);
            DrawBoss();
        }
    }
}
