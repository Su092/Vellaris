using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace S.Battle
{
    internal enum BossAction { None, Landing, Charge, Crash, Stomp, Rage, Rise, Strikes, Rain, Awaken }

    // Additive layer over the regular pose. The motor owns translation, the joint pivots stay bound.
    internal sealed class BossMotion
    {
        internal const float LandAt = .91f, BreachAt = 1.66f;
        internal const float Windup = 1.8f, Lock = 1.35f, RunEnd = 2.65f;
        internal const float BoundsPerRun = 3, LeadDelay = .17f, HindLead = .46f;
        internal const float StepOne = 1.59f, StepTwo = 2.31f;
        internal const float FangOne = .75f, FangTwo = 1.32f, FangThree = 2.43f;
        internal const float Spit = 1.76f;
        internal static float Duration(BossAction action) => action switch
        {
            BossAction.Landing => 3.2f, BossAction.Charge => 3.45f, BossAction.Crash => 1.2f,
            BossAction.Stomp => 3, BossAction.Rage => 1.8f, BossAction.Rise => 3.6f,
            BossAction.Strikes => 3.4f, BossAction.Rain => 3.8f, BossAction.Awaken => 2.2f,
            _ => 0
        };

        readonly Transform model, bounce;
        readonly Dictionary<string, Transform> joints = new Dictionary<string, Transform>();
        readonly bool snake;
        internal bool IsSerpent => snake;
        Quaternion basis, inverse;
        float t;
        internal float Lift, Offset, Power;
        float compression;
        internal BossMotion(Transform model, bool snake)
        {
            this.model = model;
            this.snake = snake;
            bounce = model.Find("Rig/Root/Bounce");
            foreach (var j in bounce.GetComponentsInChildren<Transform>()) joints[j.name] = j;
        }

        static float Ease(float a, float b, float time) => SmoothStep(0, 1, InverseLerp(a, b, time));
        float E(float a, float b) => Ease(a, b, t);
        float Hold(float a, float b, float c, float d) => E(a,b) * (1 - E(c,d));
        float Beat(float at, float lead, float release) => Hold(at-lead, at, at+.018f, at+release);
        float Echo(float at, float hz = 3.4f)
        {
            float u = Max(0,t-at);
            return Sin(u*2*PI*hz)*Exp(-6*u)*(1-E(at+.4f,at+.7f));
        }
        // Sample a damped rebound from action time so seeking, restoring a save
        // and playing at a low frame rate all give the same pose. Unit first crest.
        float Spring(float start, float period)
        {
            float u = (t-start)/period;
            if (u <= 0 || u >= 1.65f) return 0;
            float envelope = Ease(0,.085f,u)*(1-Ease(1.15f,1.65f,u));
            return 1.46f*Sin(2*PI*u)*Exp(-1.65f*u)*envelope;
        }

        void Turn(string name, float x, float y = 0, float z = 0)
        {
            var j = joints[name];
            j.rotation = basis * Quaternion.Euler(x,y,z) * inverse * j.rotation;
        }

        internal void Apply(BossAction action, float age, bool enraged)
        {
            t = age;
            basis = model.rotation;
            inverse = Quaternion.Inverse(basis);
            Lift = Offset = compression = Power = 0;
            if (snake) Serpent(action);
            else Horn(action);
            float rage = action == BossAction.Rage ? E(.72f,1.12f) :
                action == BossAction.Awaken ? E(.87f,1.49f) : enraged ? 1 : 0;
            Power = Max(Power, rage*.8f);
            if (rage > 0)
            {
                if (snake)
                {
                    Turn("NeckLow",-5*rage);
                    Turn("Head",4*rage);
                    compression += .042f*rage;
                }
                else
                {
                    Turn("Helm",6*rage);
                    Turn("Guard.L",0,-3*rage,-6*rage);
                    Turn("Guard.R",0,3*rage,6*rage);
                }
            }
            float y = Clamp(1+compression,.68f,1.25f);
            float w = 1/Sqrt(y);
            bounce.localScale = Vector3.Scale(bounce.localScale,new Vector3(w,y,w));
        }

        void Horn(BossAction action)
        {
            float head=0, roll=0, yaw=0, guard=0, tilt=0, fold=0, lag=0, brace=0;
            switch (action)
            {
                case BossAction.Landing:
                {
                    float fall = Clamp01(t/LandAt);
                    Lift = 8.6f*(1-fall*fall);
                    float land = Beat(LandAt+.076f,.076f,.275f), spring = Spring(LandAt+.2f,.67f);
                    float stretch = Beat(LandAt-.075f,.42f,.075f);
                    float roarLift = Spring(2.405f,.45f);
                    float settle = Beat(1.52f,.16f,.36f), spread = Beat(1.047f,.125f,.32f);
                    float rise = Hold(1.5f,2.12f,2.18f,2.36f), roar = Hold(2.27f,2.5f,2.69f,3.15f);
                    float dip = Beat(2.27f,.16f,.17f);
                    compression = .103f*stretch-.302f*land+.145f*spring+.082f*roar-.095f*dip+.064f*roarLift;
                    head = (9+6*fall)*(1-E(1.5f,2.12f))+12*spread-13*Spring(1.16f,.64f)-6*rise-22*roar-7*roarLift+10*dip;
                    tilt = 10*(1-E(.57f,LandAt))-6*roar;
                    guard = -15*(1-E(.68f,.95f))+21*spread-6*Beat(1.39f,.24f,.36f)+15*roar;
                    lag = -12*Spring(1.21f,.54f)+10*Spring(2.48f,.415f);
                    yaw = -11*Beat(1.81f,.41f,.4f);
                    fold = 1.16f*(1-E(.59f,LandAt));
                    brace = 1.55f*land+.54f*settle;
                    float tuck = 1-E(.48f,.86f);
                    Turn("Leg.Rear.L",32*tuck+9*land);
                    Turn("Leg.Rear.R",28*tuck+9*land);
                    Turn("Knee.Rear.L",-46*tuck-18*land);
                    Turn("Knee.Rear.R",-42*tuck-18*land);
                    Turn("Foot.Rear.L",14*tuck+9*land);
                    Turn("Foot.Rear.R",14*tuck+9*land);
                    break;
                }
                case BossAction.Charge:
                {
                    float load = Hold(0,.54f,1.71f,1.95f), push = Beat(1.72f,.39f,.23f);
                    float run = Hold(Windup,1.94f,RunEnd,2.9f), brake = Beat(2.82f,.17f,.31f);
                    float left = Paw(true,.59f), right = Paw(false,1.13f);
                    // Three bounds over the swept run. Hind pairs push just before
                    // the forefeet reach, the two sides land a few frames apart.
                    float cycle = BoundsPerRun*(t-Windup)/(RunEnd-Windup);
                    float stride = Hold(Windup-.06f,Windup+.044f,RunEnd-.015f,RunEnd+.12f);
                    Gallop(cycle, stride, true, true);
                    Gallop(cycle-LeadDelay, stride, true, false);
                    Gallop(cycle+HindLead, stride, false, true);
                    Gallop(cycle+HindLead-LeadDelay, stride, false, false);
                    float bound = Cos(2*PI*(cycle-.026f))*stride;
                    float follow = Cos(2*PI*(cycle-.193f))*stride;
                    float pawLift = Spring(.795f,.32f)+Spring(1.335f,.32f);
                    float recover = Spring(2.988f,.278f);
                    Lift = .16f*Pow(Max(0,bound),2)*E(Windup,Windup+.042f);
                    tilt = 3.8f*Sin(2*PI*(cycle-.045f))*stride;
                    compression = -.09f*load-.117f*push+.054f*(left+right)+.042f*pawLift
                        +.071f*bound-.19f*brake+.083f*recover;
                    head = 12*load+6*push+11*run+6*brake-10*Beat(3.12f,.17f,.29f)-4*follow-5*pawLift-6*recover;
                    yaw = 6*(left-right)+14*Echo(2.89f,2.6f);
                    roll = 7*(right-left)+3*Echo(2.88f);
                    guard = -10*load-5*push-8*run+15*brake;
                    lag = 7*Echo(.69f)+6*Echo(1.23f)+5*follow+11*Spring(2.81f,.38f);
                    Offset = -.11f*load-.105f*push+.126f*run+.115f*brake;
                    brace = 1.25f*brake+.48f*Max(0,-bound);
                    break;
                }
                case BossAction.Crash:
                {
                    float hit = Beat(.115f,.115f,.23f), back = Beat(.35f,.215f,.39f);
                    float shake = Hold(.37f,.48f,.81f,1.18f);
                    float kick = Spring(.221f,.53f), plant = Beat(.59f,.087f,.19f);
                    Offset = .135f+.121f*hit-.33f*back-.135f*E(.12f,.55f);
                    compression = -.263f*hit+.134f*kick-.066f*shake-.074f*plant;
                    head = 12*(1-E(0,.21f))+10*hit-16*back+11*shake-11*Spring(.284f,.51f);
                    yaw = 21*Sin((t-.4f)*17)*shake;
                    roll = 8*Cos((t-.4f)*17)*shake;
                    guard = 19*hit+5*shake-7*(1-E(0,.116f));
                    lag = 15*Spring(.121f,.4f)+9*Spring(.58f,.355f);
                    tilt = -8*back;
                    fold = .58f*back;
                    brace = plant;
                    Lift = .165f*Beat(.36f,.185f,.195f);
                    break;
                }
                case BossAction.Stomp:
                {
                    float load = Beat(.43f,.43f,.46f), rear = Hold(.44f,1.11f,1.34f,StepOne);
                    float slam = Beat(1.666f,.091f,.33f), second = Beat(2.36f,.12f,.34f);
                    float wind = Hold(1.78f,2.048f,2.13f,StepTwo);
                    float uncoil = Spring(.814f,.57f);
                    float first = Spring(StepOne+.185f,.43f), last = Spring(StepTwo+.179f,.30f);
                    tilt = -29*rear-9*wind-4*uncoil;
                    fold = rear+.28f*wind;
                    compression = -.202f*load+.048f*rear+.082f*uncoil-.259f*slam+.089f*first
                        +.076f*wind-.197f*second+.105f*last;
                    head = 13*load-8*rear+18*slam-13*wind+21*Beat(StepTwo,.15f,.38f)-9*first-10*last;
                    guard = 11*load+16*rear-9*second;
                    lag = 14*Spring(StepOne+.055f,.454f)+12*Spring(StepTwo+.063f,.37f);
                    Offset = -.216f*rear-.08f*wind+.09f*slam+.13f*second;
                    brace = 1.36f*slam+1.04f*second;
                    break;
                }
                case BossAction.Rage:
                {
                    float wind = Hold(0,.4f,.79f,1.02f), open = Hold(.8f,1.05f,1.19f,1.71f);
                    float breath = Sin(10*t+13*t*t)*wind;
                    float release = Spring(.946f,.512f);
                    compression = -.212f*wind+.091f*open+.104f*release-.035f*Beat(1.46f,.19f,.29f)+.018f*breath;
                    brace = .87f*wind;
                    guard = -14*wind+15*open;
                    lag = 14*Spring(1.028f,.455f)+3*breath;
                    head = 17*wind-24*open+breath-9*release;
                    tilt = -6*open;
                    yaw = -9*Beat(.52f,.41f,.44f);
                    roll = 6*Beat(.58f,.27f,.41f);
                    Power = Hold(.37f,.99f,1.32f,1.8f);
                    break;
                }
            }
            Turn("Core",tilt);
            Turn("Helm",head,yaw,roll);
            Turn("Horn",.09f*head+.24f*lag);
            Foreleg(true,guard+lag+roll*.42f,fold,tilt,brace);
            Foreleg(false,guard+lag*.82f-roll*.42f,fold,tilt,brace);
        }

        void Gallop(float phase, float weight, bool fore, bool left)
        {
            if (weight <= 0) return;
            float u = Repeat(phase,1);
            // Reach, short planted sweep, delayed flexion, then unfold the toes.
            float sweep = Ease(.045f,.42f,u) - Ease(.45f,.96f,u);
            float gather = Ease(.29f,.61f,u)*(1-Ease(.655f,.96f,u));
            float toe = Ease(.32f,.52f,u)*(1-Ease(.59f,.88f,u));
            float hip = (fore ? -37+76*sweep-38*gather : -33+78*sweep+29*gather)*weight;
            float knee = (fore ? 62 : -63)*gather*weight;
            float foot = -hip-knee+(fore ? 27 : 19)*toe*weight;
            if (fore)
            {
                Turn(left?"Leg.Front.L":"Leg.Front.R",hip);
                Turn(left?"Knee.Front.L":"Knee.Front.R",knee);
                Turn(left?"Foot.Front.L":"Foot.Front.R",foot);
            }
            else
            {
                Turn(left?"Leg.Rear.L":"Leg.Rear.R",hip);
                Turn(left?"Knee.Rear.L":"Knee.Rear.R",knee);
                Turn(left?"Foot.Rear.L":"Foot.Rear.R",foot);
            }
        }

        float Paw(bool left, float top)
        {
            float reach = Beat(top,.235f,.148f), rake = Beat(top+.182f,.133f,.166f);
            Turn(left?"Leg.Front.L":"Leg.Front.R",-46*reach+18*rake);
            Turn(left?"Knee.Front.L":"Knee.Front.R",41*reach-7*rake);
            Turn(left?"Foot.Front.L":"Foot.Front.R",9*reach-11*rake);
            return reach-.4f*rake;
        }

        void Foreleg(bool left,float guard,float fold,float tilt,float brace)
        {
            int sign = left ? -1 : 1;
            Turn(left?"Guard.L":"Guard.R",-.2f*guard,sign*.51f*guard,sign*guard);
            Turn(left?"Leg.Front.L":"Leg.Front.R",-27*fold-9*brace,0,sign*5*brace);
            Turn(left?"Knee.Front.L":"Knee.Front.R",51*fold+17*brace);
            Turn(left?"Foot.Front.L":"Foot.Front.R",-19*fold-8*brace,0,-sign*5*brace);
            Turn(left?"Foot.Rear.L":"Foot.Rear.R",-tilt);
        }

        float Coil(float lag)
        {
            float u = t-lag;
            return Ease(.02f,.45f,u)*(1-Ease(.56f,.74f,u))
                + Ease(.86f,1.06f,u)*(1-Ease(1.15f,1.31f,u))
                + 1.16f*Ease(1.47f,1.97f,u)*(1-Ease(2.18f,2.41f,u));
        }

        float Strike(float lag)
        {
            float u = t-lag;
            float Thrust(float m,float start,float end) => Ease(m-start,m,u)*(1-Ease(m+.027f,m+end,u));
            return Thrust(FangOne,.163f,.32f)+Thrust(FangTwo,.142f,.31f)+1.09f*Thrust(FangThree,.225f,.59f);
        }

        float Recoil(float delay)
        {
            // The first two bites feed back into the next coil. The last one
            // has time to unwind through the entire neck and tail.
            return Spring(FangOne+.083f+delay,.258f)+Spring(FangTwo+.081f+delay,.29f)
                +1.32f*Spring(FangThree+.15f+delay,.406f);
        }

        void Serpent(BossAction action)
        {
            float lower=0, upper=0, nod=0, curve=0, tail=0, tip=0, swivel=0, twist=0, curl=0;
            switch (action)
            {
                case BossAction.Rise:
                {
                    // Pause with the eyes just above the pool, sink to load
                    // the neck, then break the surface head first.
                    float peek = E(.21f,.94f), dip = Beat(1.545f,.206f,.205f);
                    float launch = E(BreachAt-.1f,BreachAt+.235f);
                    float coil = 1-E(1.53f,1.94f), burst = Beat(1.93f,.29f,.37f);
                    float check = Beat(2.22f,.174f,.305f), snap = Beat(2.94f,.153f,.386f);
                    float bob = Spring(.855f,.435f), emerge = Spring(1.815f,.55f);
                    float recoil = Spring(3.054f,.32f);
                    Lift = -2.32f+1.32f*peek+launch-.157f*dip+.093f*bob;
                    compression = -.169f*coil-.062f*dip+.117f*burst+.093f*emerge-.062f*check-.139f*snap+.076f*recoil;
                    lower = 18*coil+11*dip-14*burst+9*check+22*Beat(2.905f,.15f,.33f)-7*emerge-6*recoil;
                    upper = -13*coil+8*burst-4*check+19*snap+9*Spring(1.894f,.53f);
                    nod = -12*coil+9*dip-14*Beat(1.8f,.24f,.34f)+8*check-19*snap-7*bob+11*Spring(1.976f,.49f)+10*Spring(3.093f,.30f);
                    curve = 10*Sin(t*4.4f)*(1-E(1.75f,2.58f));
                    swivel = -24*coil+35*Hold(.83f,1.355f,1.49f,1.94f)+6*Echo(1.99f,1.65f);
                    tail = -24*Hold(.1f,.62f,1.65f,2.13f)+19*Sin(6*t)*Hold(.35f,.72f,1.94f,2.63f);
                    curl = 24*Hold(.12f,.72f,1.77f,2.16f);
                    tip = 19*Sin(6*t-.94f)*Hold(.16f,.78f,1.88f,2.64f)-24*Spring(2.08f,.61f);
                    Offset = .128f*snap-.28f*(1-launch)+.13f*burst;
                    break;
                }
                case BossAction.Strikes:
                {
                    // Articulation runs from the low neck to the head. The eye line
                    // counters the curl until the named damage frame.
                    float load=Coil(0), thrust=Strike(0), recoil=Recoil(0);
                    float a=Beat(FangOne,.15f,.32f), b=Beat(FangTwo,.14f,.31f), c=Beat(FangThree,.21f,.58f);
                    curve = 21*Hold(0,.4f,.57f,.82f)-20*Hold(.81f,1.04f,1.16f,1.42f)+9*Hold(1.51f,1.92f,2.16f,2.43f);
                    lower = -21*Coil(-.04f)+30*Strike(-.037f)-7*recoil;
                    upper = 13*Coil(.028f)+22*thrust-5*Recoil(.043f);
                    nod = 12*Coil(.042f)-29*thrust+8*Recoil(.087f);
                    compression = -.146f*load-.101f*thrust+.104f*recoil+.053f*Beat(2.985f,.26f,.37f);
                    swivel = 8*a-9*b+3*c;
                    twist = -.57f*curve;
                    Offset = -.118f*load+.148f*a+.217f*b+.425f*c;
                    tail = -.53f*curve+19*c+11*Echo(.8f,2.6f)-12*Echo(1.36f,2.6f);
                    tip = 18*Coil(.08f)-12*Strike(.09f)+16*Recoil(.13f);
                    break;
                }
                case BossAction.Rain:
                {
                    float coil=Beat(.52f,.51f,.67f), rise=Hold(.59f,1.41f,1.83f,2.57f), spit=Beat(Spit,.16f,.37f);
                    float flick = Spring(Spit+.033f,.48f), settle = Spring(2.664f,.58f);
                    lower = 22*coil-12*rise-9*spit+10*flick+6*Beat(1.26f,.21f,.22f);
                    upper = -15*coil+9*rise-11*spit+8*Beat(1.45f,.21f,.21f)+7*Spring(Spit+.101f,.48f);
                    nod = 14*coil-22*rise-15*spit+6*Beat(1.58f,.135f,.17f)-9*Spring(Spit+.17f,.48f)-6*settle;
                    compression = -.208f*coil+.129f*rise+.064f*Spring(1.075f,.5f)
                        -.116f*flick-.124f*Beat(2.47f,.38f,.57f)+.075f*settle;
                    curve = -12*coil+13*Sin(7*t)*Hold(1.93f,2.22f,2.64f,3.54f);
                    tail = 27*coil+14*Sin(6*t)*rise-16*Beat(2.65f,.49f,.81f);
                    tip = 18*coil-16*spit+21*Spring(Spit+.271f,.61f)-13*Spring(2.863f,.55f);
                    break;
                }
                case BossAction.Awaken:
                {
                    float coil=Hold(.09f,.54f,1.17f,1.38f), flare=Hold(1.17f,1.43f,1.61f,2.14f);
                    float tap=Beat(.63f,.092f,.17f)+Beat(.98f,.105f,.16f);
                    float release = Spring(1.316f,.528f);
                    float pulse = Spring(.706f,.24f)+Spring(1.05f,.238f);
                    lower = 21*coil-14*flare-6*release;
                    upper = -13*coil+8*flare+7*Spring(1.388f,.49f);
                    nod = 17*coil-12*flare+11*Spring(1.478f,.435f)+6*tap-4*pulse;
                    compression = -.208f*coil+.107f*flare-.042f*tap+.046f*pulse+.081f*release;
                    tail = 34*coil-21*flare;
                    curl = 14*coil-16*tap;
                    tip = 17*coil-41*tap+18*pulse-26*Spring(1.545f,.395f);
                    swivel = 14*coil-6*flare;
                    curve = 11*Sin(t*7)*Hold(1.45f,1.75f,1.89f,2.2f);
                    Power = Hold(.78f,1.39f,1.64f,2.2f);
                    break;
                }
            }
            Turn("Core",0,swivel);
            Turn("NeckLow",lower,twist,curve);
            Turn("NeckHigh",upper,-twist*.73f,-curve*1.61f);
            Turn("Head",nod,-twist*.32f,curve*.49f);
            Turn("Tail",curl,tail);
            Turn("Tip",tip,tail*.38f);
        }
    }
}
