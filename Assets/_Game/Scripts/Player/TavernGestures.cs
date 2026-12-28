using UnityEngine;
using static UnityEngine.Mathf;

namespace S.Player
{
    internal sealed partial class TavernPerformance
    {
        // Stagger the two sides. Lift and recovery have separate timings, so the
        // forearm can finish its arc after the shoulder has already stopped.
        static float Window(float t, float start, float arrive, float leave, float end) =>
            SmoothStep(0, 1, (t - start) / (arrive - start)) * SmoothStep(1, 0, (t - leave) / (end - leave));

        static float Accent(float t, float start, float peak, float end) =>
            SmoothStep(0, 1, (t - start) / (peak - start)) * SmoothStep(1, 0, (t - peak) / (end - peak));

        void CharacterGesture(float t, float swing, float quick, ref float pitch, ref float yaw,
            ref float tilt, ref float nod, ref float look, ref float cock, ref float l, ref float r,
            ref float reach, ref float height, ref float hop)
        {
            float early = Accent(t, .035f, .315f, .63f);
            float late = Accent(t, .32f, .624f, .972f);
            float snap = Accent(t, .255f, .46f, .76f);
            float delay = Sin(time * 2.74f - .9f);
            float a = 12, b = 13;
            contact = leftContact = wrist = liftPlane = 0;
            handGoal = leftGoal = Vector3.zero;

            if (firefly != null)
            {
                firefly.Curl = Vector3.zero;
                firefly.Flick = Vector2.zero;
            }
            switch (current)
            {
                case Act.Knuckles:
                    // Weight alternates on the long palms, leading the torso.
                    tilt = -7 * beat; yaw = 11 * swing; nod = 8 * Abs(beat);
                    height = -.067f * Abs(beat); l = 32 * late; r = 32 * early;
                    a = 42 * early; b = 44 * late; break;
                case Act.Flourish:
                    l = 69 * early + 28 * late; r = 89 * late; reach = 37 * early;
                    a = 24 + 37 * late; b = 22 + 32 * early;
                    pitch = 21 * late; nod = 16 * late; tilt = -6 * swing;
                    wrist = 24 * quick * w; height = -.067f * late; break;
                case Act.Peek:
                    // The eyes find the target first. The weight crosses later
                    // and the outside arm drifts out while the inside folds.
                    float peek = Window(t, .08f, .28f, .36f, .59f) - .79f * Window(t, .43f, .64f, .71f, .96f);
                    float carry = Accent(t, .16f, .395f, .655f) - Accent(t, .5f, .715f, .996f);
                    float open = role switch
                    {
                        TavernRole.Lantern => 31,
                        TavernRole.Unicorn => 11,
                        TavernRole.Ink => 16,
                        _ => 23
                    };
                    tilt = (role == TavernRole.Lantern ? 14 : 9) * peek;
                    yaw = -9 * peek;
                    look = -19 * (early - late);
                    cock = 9 * peek;
                    pitch = 6 * Abs(peek);
                    height = .052f * Abs(peek) - .036f * snap;
                    reach = 5 + 7 * Abs(carry);
                    l = 5 + open * Max(0, -carry);
                    r = 5 + open * Max(0, carry);
                    a = 9 + 22 * Max(0, carry);
                    b = 9 + 22 * Max(0, -carry);
                    if (role == TavernRole.Ink) { reach += 14; a += 13; b += 15; }
                    if (role == TavernRole.Unicorn) { nod = 9 * late; pitch += 3; }
                    if (role == TavernRole.Cap) { cock += 6 * beat; r += 9 * late; }
                    if (role == TavernRole.Lantern) { hop = .045f * late; l += 11; r += 8; }
                    break;
                case Act.Ripple when firefly != null:
                    // Nose rises first, then the arch rolls down to the tail.
                    nod = -22 * early + 14 * late; pitch = 6 * beat;
                    tilt = 9 * swing; height = .081f * early - .064f * late;
                    firefly.Curl = new Vector3(15 * early - 18 * late, -8 * beat, 0);
                    firefly.Flick = new Vector2(-21 * early, -19 * snap);
                    break;
                case Act.Track when firefly != null:
                    float scan = Window(t, .04f, .24f, .32f, .57f) - Window(t, .39f, .56f, .71f, .94f);
                    look = 34 * scan; yaw = 12 * (early - late);
                    cock = -13 * scan; nod = -13 + 17 * snap;
                    firefly.Curl = new Vector3(6 * snap, -14 * scan, 5 * scan);
                    firefly.Flick = new Vector2(10 * early - 21 * late, -22 * early + 12 * late);
                    break;
                case Act.Twitch when firefly != null:
                    float twitch = Accent(t, .075f, .205f, .37f) + .76f * Accent(t, .33f, .42f, .54f);
                    look = -14 * early + 18 * late; nod = -10 * late;
                    cock = 12 * early - 14 * late; height = .038f * late;
                    firefly.Flick = new Vector2(-33 * twitch, -34 * late + 12 * snap);
                    break;
                case Act.Pounce when firefly != null:
                    float load = Window(t, .02f, .23f, .28f, .4f);
                    float land = Accent(t, .56f, .67f, .83f);
                    float air = Clamp01((t - .31f) / .33f);
                    hop = .142f * 4 * air * (1 - air) + .033f * Accent(t, .681f, .756f, .84f);
                    pitch = 14 * load - 16 * snap + 16 * land;
                    nod = -11 * load + 9 * late;
                    height = -.14f * load + .095f * snap - .15f * land;
                    firefly.Curl = new Vector3(-14 * load + 15 * snap - 12 * land, 0, 0);
                    firefly.Flick = new Vector2(-34 * snap + 12 * land, -29 * snap + 15 * land);
                    break;
                case Act.TailDive:
                    yaw = -18 * swing; look = 26 * beat; nod = -21 * early + 26 * late;
                    tilt = 11 * beat; hop = .075f * snap; height = .07f * snap - .06f * late; break;
                case Act.Cover:
                    leftGoal = new Vector3(-.109f, .613f, .337f);
                    handGoal = new Vector3(.117f, .606f - .092f * late, .342f);
                    leftContact = w; contact = w * (1 - .48f * late);
                    pitch = 9; nod = 11 * early; cock = 12 * late; look = -17 * late;
                    reach = 59; l = 19; r = 22 - 28 * late;
                    a = 68; b = 67 - 58 * late; height = -.093f * early; break;
                case Act.Bud:
                    height = -.123f * early + .112f * snap; pitch = 16 * early - 9 * snap;
                    hop = .09f * snap; cock = -17 * late; yaw = 22 * late; break;
                case Act.Antlers:
                    yaw = 14 * swing; look = 26 * swing; nod = -12 * early + 7 * late;
                    tilt = 8 * beat; cock = 12 * quick; height = -.04f * Abs(beat); break;
                case Act.Sleeves:
                    leftGoal = new Vector3(-.18f + .177f * late, .538f - .118f * early, .403f);
                    handGoal = new Vector3(.18f - .177f * early, .538f - .118f * late, .404f);
                    leftContact = contact = w;
                    l = 38 * early - 22 * late; r = 38 * late - 22 * early;
                    reach = 46; a = 18 + 54 * late; b = 18 + 54 * early;
                    yaw = 16 * (early - late); look = -14 * swing; nod = 11 + 4 * quick;
                    height = .034f * beat; break;
                case Act.HornDip:
                    pitch = 9 * early - 6 * snap; nod = 17 * early - 12 * snap;
                    l = 53 * snap; r = 42 * snap; b = 39 * late;
                    height = -.085f * early + .083f * snap; look = -12 * late; break;
                case Act.Comb:
                    leftGoal = new Vector3(-.141f, .665f - .15f * early, .572f);
                    handGoal = new Vector3(.141f, .665f - .15f * late, .572f);
                    leftContact = contact = w;
                    pitch = 9; reach = 46; yaw = -7 * swing; look = 14 * late;
                    nod = 13 * early; cock = -6; a = 58 * late; b = 61 * early;
                    l = -16 * late; r = -18 * early; break;
                case Act.Drift:
                    hop = .104f * pulse; yaw = 23 * swing; tilt = 8 * beat; nod = 9 * quick;
                    l = 32 + 29 * swing; r = 32 - 29 * swing; a = 23 + 14 * beat; b = 22 - 14 * beat; break;
                case Act.Ear:
                    handGoal = new Vector3(.311f, .469f, .204f);
                    contact = .88f * w;
                    r = 78; l = 20 * late; b = 76 + 8 * beat; cock = 15; tilt = 7;
                    look = -19 * early + 12 * late; height = .052f * early; break;
                case Act.Petals:
                    l = 80 * early + 32 * late; r = 26 * early + 83 * late;
                    a = 44 - 31 * early; b = 43 - 30 * late;
                    yaw = 21 * swing; tilt = -9 * beat; nod = -12 * pulse;
                    hop = .057f * pulse; height = .075f * pulse; break;
                case Act.Curl:
                    liftPlane = w;
                    l = 33 + 23 * early; r = 31 + 26 * late; reach = 9;
                    a = 27 + 62 * early; b = 26 + 63 * late;
                    yaw = 12 * swing; look = -17 * swing; height = -.063f * (early + late); break;
                case Act.HornBalance:
                    tilt = 9 * beat; cock = -14 * beat; look = 12 * swing;
                    l = 42 + 32 * beat; r = 42 - 32 * beat; a = 21 - 14 * beat; b = 19 + 14 * beat;
                    height = -.054f * Abs(beat); break;
                case Act.Inspect:
                    // Two short visor checks with a deliberate stop on the second.
                    r = 57; l = 7; a = 28; b = 45;
                    contact = Window(t, .035f, .35f, .59f, .96f) * (1 - .16f * snap); yaw = -8 * early + 9 * late;
                    nod = 12 * late; height = .05f * snap; break;
                case Act.Encore:
                    r = 53; l = 76 * late; contact = Window(t, 0, .306f, .41f, .77f);
                    pitch = 20 * late; nod = 12 * late; look = 17 * swing;
                    a = 28 - 18 * late; b = 16 + 58 * late; height = -.06f * late; break;
                case Act.Leaf:
                    pitch = 13 * early - 8 * snap; cock = 8 * beat; tilt = -6 * swing;
                    l = 67 * snap; r = 58 * late; a = 37 * late; b = 38 * early;
                    hop = .043f * snap; height = -.069f * early + .075f * snap; break;
                case Act.Windup:
                    pitch = 14 * early - 8 * late; nod = 9 * early; yaw = -17 * early + 13 * late;
                    reach = -24 * early + 27 * late; l = 12 + 46 * late; r = 29 * early;
                    a = 28 * early; b = 31 * late; height = -.115f * early + .088f * late; break;
                case Act.Brim:
                    contact = Window(t, .065f, .39f, .55f, .93f);
                    r = 35 + 8 * early; reach = 13 * swing;
                    if (role == TavernRole.Cloud) { l = 31 * late; a = 39 * late; pitch = 12 * late; cock = -7; }
                    if (role == TavernRole.LiMao) { l = 48 * early; yaw = -13 * swing; nod = 16 * late; }
                    if (role == TavernRole.Cap) { cock = 12 * beat; height = .044f * quick; }
                    if (role == TavernRole.DouKui) { pitch = 5; nod = 9 * Abs(beat); l = 8; }
                    break;
                case Act.Wave:
                case Act.SeatWave:
                    float wave = Accent(t, .24f, .36f, .5f) - .8f * Accent(t, .46f, .58f, .73f);
                    r = (seated ? 64 : 82) + 12 * wave;
                    if (role == TavernRole.Cap) { r = 49 + 9 * wave; reach = 34 + 7 * wave; }
                    if (role == TavernRole.DouKui) { r -= 11; reach += 16; }
                    b = 23 + 15 * wave; wrist = -19 * wave; a = 15 * late; break;
                case Act.Flex:
                    liftPlane = w; l = r = role == TavernRole.Strongman ? 47 : 59; a = 53 + 17 * early; b = 53 + 17 * late; break;
                case Act.Braid:
                    a = 38 + 21 * beat; b = 38 - 21 * beat; break;
                case Act.Stretch:
                    a = 41 * early; b = 48 * late;
                    if (role == TavernRole.LiMao) { l = 51 + 6 * swing; reach = 25; }
                    break;
                case Act.Bow:
                    a = 13 + 22 * early; b = 16 + 28 * late; reach = 17 * early; break;
                case Act.Polish:
                    handGoal = new Vector3(.123f, .753f + .022f * quick, .245f);
                    contact = Window(t, .04f, .38f, .56f, .94f); nod = 11; r = 46; break;
                case Act.Salute:
                    b = 51 + 8 * beat; r = 78;
                    if (role == TavernRole.DouKui) { r = 55; reach = 38; b = 41; }
                    break;
            }

            // The low edge of LiMao's tilted hat is above the left shoulder.
            if (role == TavernRole.LiMao && (current == Act.Brim || current == Act.Encore))
            {
                leftContact = contact;
                contact = 0;
                (l, r) = (r, l);
                (a, b) = (b, a);
                tilt -= 6 * leftContact;
            }

            if (seated)
            {
                // Different centres of mass give each sitter a different way to settle.
                switch (role)
                {
                    case TavernRole.Qingci: cock -= 6 * beat; l += 15 * early; break;
                    case TavernRole.DouKui:
                        nod += 6 * late; a += 16 * early; b += 13 * late;
                        if (current == Act.SeatNap) { reach = 6; l = 14; r = 17; nod -= 6; }
                        break;
                    case TavernRole.LiMao:
                        yaw += 10 * swing; l += 24 * early; tilt -= 5 * late;
                        if (current == Act.SeatStretch) { l *= .58f; reach = 17; }
                        break;
                    case TavernRole.SanYe: cock += 9 * quick; footSwing += 4 * w * quick; r += 12 * late; break;
                    case TavernRole.ShuangJiao: pitch += 6 * early; height -= .042f * early; b += 23 * late; break;
                }
            }

            float rest = role switch
            {
                TavernRole.Longarm => 3,
                TavernRole.Cloud => 9,
                TavernRole.Strongman => 19,
                TavernRole.Chef => 17,
                _ => 7
            };
            flexL = Lerp(rest + 4 * delay, a, w) + 27 * flight + 12 * crouch;
            flexR = Lerp(rest - 4 * delay, b, w) + 21 * flight + 15 * crouch;
            if (role == TavernRole.Longarm || role == TavernRole.Qingci)
            {
                flexL *= .65f;
                flexR *= .65f;
            }
        }
    }
}
