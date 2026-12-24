#ifndef START_ROOM_C1_HOVER
#define START_ROOM_C1_HOVER

// Local metres. Keep the light and both feet together across LOD and shadow passes.
float C1Hover(float t)
{
    return .035 + .013 * sin(1.19*t + .48*sin(.57*t)) + .006 * sin(2.03*t + 1.4);
}

#endif
