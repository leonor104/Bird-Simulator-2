using UnityEngine;

// Small helpers for asking the terrain questions (how high is the ground here, am I at the edge of the map)
public static class Ground
{
    static Terrain terrain;

    static Terrain T
    {
        get
        {
            if (terrain == null) terrain = Terrain.activeTerrain;
            return terrain;
        }
    }

    public static float HeightAt(Vector3 p)
    {
        Terrain t = T;
        if (t == null) return 0f;
        return t.SampleHeight(p) + t.transform.position.y;
    }

    // Stops a movement step from carrying something past the edge of the map.
    // Returns true if the step had to be cut short.
    public static bool LimitMotion(Vector3 from, ref Vector3 motion, float margin)
    {
        Terrain t = T;
        if (t == null) return false;

        Vector3 min = t.transform.position;
        Vector3 max = min + t.terrainData.size;
        Vector3 to = from + motion;
        bool blocked = false;

        if ((to.x < min.x + margin && motion.x < 0f) || (to.x > max.x - margin && motion.x > 0f))
        {
            motion.x = 0f;
            blocked = true;
        }
        if ((to.z < min.z + margin && motion.z < 0f) || (to.z > max.z - margin && motion.z > 0f))
        {
            motion.z = 0f;
            blocked = true;
        }
        return blocked;
    }
}
