// Co-op: A LIGHT DOES NOT PASS THROUGH A WALL (per user 2026-12-10: "Lights shine through some walls ... a torch is
// behind it but the torch shines through it"). Most lights cast no shadows - six shadow maps each, there are too many of
// them - and without shadows a point light lights whatever faces it, rock between or not.
//
// The level is a grid, so no shadow map is needed: from the surface, walk the squares towards the light and drop the light
// where rock, a diagonal's closed half or a closed door lies between. Walls reach from floor to ceiling, so two dimensions
// are enough. UWLightWalls fills the grid; include after URP's Lighting.hlsl.
#ifndef UW_WALL_SHADOW_INCLUDED
#define UW_WALL_SHADOW_INCLUDED

// 64 x 64, one texel a square: r the tile type (UWTile.TileTypeEnum, a byte), g a closed door's plane (0 none, 1 across
// x, 2 across z), b where that plane stands in the square (0..1).
TEXTURE2D(_UWLightWalls);
float _UWLightWallsReady;

#define UW_WALL_TILE 64.0
#define UW_WALL_STEPS 24

// Whether the stretch from pFrom to pTo (both within the square, 0..1) is stopped there. pbRock: solid rock counts - not
// for the square the surface stands in or the light's own.
bool UWSquareStopsLight(int2 pSquare, float2 pFrom, float2 pTo, bool pbRock)
{
    if (any(pSquare < 0) || any(pSquare > 63))
        return false;

    float4 lData = LOAD_TEXTURE2D(_UWLightWalls, pSquare);
    int liType = (int)round(lData.r * 255.0);
    int liDoor = (int)round(lData.g * 255.0);

    if (liDoor == 1 && (pFrom.x - lData.b) * (pTo.x - lData.b) < 0.0)
        return true;

    if (liDoor == 2 && (pFrom.y - lData.b) * (pTo.y - lData.b) < 0.0)
        return true;

    if (liType == 0)
        return pbRock;

    if (liType < 2 || liType > 5)
        return false;

    // A diagonal square is open where n . (u, v) <= d, as in UWOwnTile.hlsl; either end past that is in the rock.
    float2 lNormal = liType == 2 ? float2(-1.0, 1.0) : liType == 3 ? float2(1.0, 1.0)
        : liType == 4 ? float2(-1.0, -1.0) : float2(1.0, -1.0);
    float lfLimit = liType == 3 ? 1.0 : liType == 4 ? -1.0 : 0.0;

    return max(dot(lNormal, pFrom), dot(lNormal, pTo)) > lfLimit + 0.02;
}

// 1 where the way from pSurface to pLight (world x, z) is open, 0 where something stands between.
half UWWayToLight(float2 pSurface, float2 pLight)
{
    float2 lFrom = (pSurface + UW_WALL_TILE * 0.5) / UW_WALL_TILE;
    float2 lWay = ((pLight + UW_WALL_TILE * 0.5) / UW_WALL_TILE) - lFrom;
    int2 lSquare = (int2)floor(lFrom);
    int2 lLast = (int2)floor(lFrom + lWay);
    int2 lStep = int2(lWay.x >= 0.0 ? 1 : -1, lWay.y >= 0.0 ? 1 : -1);

    // How much of the way crosses one square, and how far along it the next border lies, per axis.
    float2 lPer = 1.0 / max(abs(lWay), 1.0e-5);
    float2 lNext = float2(lWay.x >= 0.0 ? floor(lFrom.x) + 1.0 - lFrom.x : lFrom.x - floor(lFrom.x),
        lWay.y >= 0.0 ? floor(lFrom.y) + 1.0 - lFrom.y : lFrom.y - floor(lFrom.y)) * lPer;
    float lfAt = 0.0;

    UNITY_LOOP
    for (int i = 0; i < UW_WALL_STEPS; i++)
    {
        float lfOut = min(min(lNext.x, lNext.y), 1.0);
        bool lbAtLight = all(lSquare == lLast);

        if (UWSquareStopsLight(lSquare, lFrom + lWay * lfAt - lSquare, lFrom + lWay * lfOut - lSquare, i > 0 && !lbAtLight))
            return 0.0h;

        if (lbAtLight || lfOut >= 1.0)
            break;

        if (lNext.x < lNext.y)
        {
            lSquare.x += lStep.x;
            lfAt = lNext.x;
            lNext.x += lPer.x;
        }
        else
        {
            lSquare.y += lStep.y;
            lfAt = lNext.y;
            lNext.y += lPer.y;
        }
    }

    return 1.0h;
}

// For the light of URP's additional light loop (puIndex: the loop's lightIndex). pNormal is the surface's own (not the
// relief's): a wall's pixel starts a unit out of the wall. Zero for what stands free (a sprite, a mote).
half UWWallShadow(float3 pSurface, float3 pNormal, uint puIndex)
{
    if (_UWLightWallsReady < 0.5)
        return 1.0h;

    #if USE_CLUSTER_LIGHT_LOOP
    int liLight = puIndex;
    #else
    int liLight = GetPerObjectLightIndex(puIndex);
    #endif

    #if USE_STRUCTURED_BUFFER_FOR_LIGHT_DATA
    float4 lPosition = _AdditionalLightsBuffer[liLight].position;
    #else
    float4 lPosition = _AdditionalLightsPosition[liLight];
    #endif

    // A directional light has no place.
    if (lPosition.w < 0.5)
        return 1.0h;

    return UWWayToLight(pSurface.xz + pNormal.xz, lPosition.xz);
}

#endif
