namespace TriForgeSpatial;

public enum Surface { Grass, Dirt, Stone, Wood, Sand, Water, Ice, Gravel, Slime, Armor, Bone, Claw }

/// <summary>Distance-driven cadence, bounded in time. Teleports and airborne movement never accumulate steps.</summary>
public sealed class StepCadence
{
    bool initialized, wasGrounded; int x, y, last, stopped; float distance;
    public void Reset() { initialized = false; distance = 0; }
    public bool Advance(int now, int nextX, int nextY, bool grounded, bool walking, float stride, int minimumFrames)
    {
        if (!initialized) { initialized = true; x = nextX; y = nextY; last = now; wasGrounded = grounded; return false; }
        int dx = Acoustics.NativeDelta(nextX, x), dy = Acoustics.NativeDelta(nextY, y);
        x = nextX; y = nextY;
        float travel = MathF.Sqrt(dx * dx + dy * dy);
        bool landed = grounded && !wasGrounded;
        wasGrounded = grounded;
        if (!grounded || !walking || travel > 12 || now < last) { distance = 0; stopped = now; last = now; return false; }
        if (travel < .1f) { if (now - stopped > 6) distance = 0; return false; }
        stopped = now;
        distance += travel;
        if (now - last < minimumFrames || (!landed && distance < stride)) return false;
        distance = Math.Min(stride * .3f, Math.Max(0, distance - stride)); last = now;
        return true;
    }
}

public sealed record AudioFrame(int X, int Y, SpaceKind Space, MixSettings Mix, JuiceSettings Juice,
    bool EffectsOn, bool MusicOn, bool Playing, bool HeartPulse, bool FileMusic, int Track, int TrackSerial, int CueSerial, int ImpactSerial)
{
    public static readonly AudioFrame Initial = new(0,0,SpaceKind.Outdoors,new MixSettings(),new JuiceSettings(),false,false,false,false,false,0,0,0,0);
}
