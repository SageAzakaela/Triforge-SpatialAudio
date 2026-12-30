namespace TriForgeSpatial;

public enum SpaceKind { Outdoors, Room, Cave, Palace, Dungeon }

public readonly record struct MixSettings(bool Enabled = true, bool Panning = true, bool Attenuation = true,
    float Width = .85f, float Near = 48, float Far = 480, float Minimum = .12f,
    float Reverb = .25f, float Transition = .8f, float Motion = .06f,
    float DistanceTone = .65f, float ReverbFocus = .35f);

public static class Acoustics
{
    public static float AirAmount(float dx, float dy, MixSettings s)
    {
        if(!s.Enabled || !float.IsFinite(dx) || !float.IsFinite(dy))return 0;
        float distance=MathF.Sqrt(dx*dx+dy*dy);
        float t=Math.Clamp((distance-s.Near)/Math.Max(1,s.Far-s.Near),0,1);
        return t*t*(3-2*t)*Math.Clamp(s.DistanceTone,0,1);
    }
    // Native SNES world coordinates wrap at 65536; nearby sources across that boundary
    // must remain nearby (and on the correct side).
    public static int NativeDelta(int source, int listener) => unchecked((short)(source - listener));
    public static (float Pan, float Gain) Position(float dx, float dy, MixSettings s)
    {
        if (!s.Enabled || !float.IsFinite(dx) || !float.IsFinite(dy)) return (0, 1);
        float distance = MathF.Sqrt(dx * dx + dy * dy);
        float pan = s.Panning ? Math.Clamp(dx / Math.Max(64, s.Far * .5f), -1, 1) * Math.Clamp(s.Width, 0, 1) : 0;
        float t = Math.Clamp((distance - s.Near) / Math.Max(1, s.Far - s.Near), 0, 1);
        float gain = s.Attenuation ? 1 - t * t * (3 - 2 * t) * (1 - Math.Clamp(s.Minimum, 0, 1)) : 1;
        return (pan, gain);
    }

    public static SpaceKind Classify(bool indoors, bool modIndoor, bool dungeon, string name)
    {
        if (!indoors && !modIndoor) return SpaceKind.Outdoors;
        name = name.ToLowerInvariant();
        if (name.Contains("cave") || name.Contains("grotto") || name.Contains("sewer") || name.Contains("tunnel")) return SpaceKind.Cave;
        if (name.Contains("palace") || name.Contains("castle") || name.Contains("sanctuary") || name.Contains("temple") || name.Contains("throne")) return SpaceKind.Palace;
        return dungeon ? SpaceKind.Dungeon : SpaceKind.Room;
    }
}

/// <summary>Four parallel damped combs per ear, followed by two allpasses. Wet output only.
/// All storage is allocated at construction; processing is allocation-free, including rate changes.</summary>
public sealed class RoomReverb
{
    const int Capacity = 16384;
    readonly float[][] delay = Enumerable.Range(0, 12).Select(_ => new float[Capacity]).ToArray();
    readonly int[] cursor = new int[12], length = new int[12];
    readonly float[] filter = new float[8];
    int rate;
    float wet, feedback, damping, activity;
    bool resetRequested;
    public long Blocks { get; private set; }
    public float Wet => wet;
    public float FocusGain { get; private set; } = 1;
    public void RequestReset() => Volatile.Write(ref resetRequested, true);

    public void Process(ReadOnlySpan<float> input, Span<float> output, int sampleRate, SpaceKind kind, MixSettings settings, bool audible = true)
    {
        output.Clear();
        if (sampleRate is < 8000 or > 192000 || input.Length != output.Length || (input.Length & 1) != 0) return;
        if (sampleRate != rate || Volatile.Read(ref resetRequested))
        {
            foreach (var buffer in delay) Array.Clear(buffer);
            Array.Clear(cursor); Array.Clear(filter);
            rate = sampleRate; Volatile.Write(ref resetRequested, false);
            ReadOnlySpan<float> seconds = [.0297f,.0371f,.0411f,.0437f,.0307f,.0383f,.0427f,.0451f,.005f,.0017f,.0053f,.0019f];
            for (int i = 0; i < length.Length; i++) length[i] = Math.Clamp((int)(seconds[i] * rate), 1, Capacity - 1);
            wet = activity = 0; FocusGain=1;
        }
        var (level, decay, damp) = kind switch
        {
            SpaceKind.Room => (.32f, .45f, .65f),
            SpaceKind.Cave => (.82f, .80f, .53f),
            SpaceKind.Palace => (1f, .86f, .30f),
            SpaceKind.Dungeon => (.65f, .72f, .42f),
            _ => (0f, .45f, .65f)
        };
        float target = settings.Enabled && audible ? level * Math.Clamp(settings.Reverb, 0, .6f) : 0;
        float a = 1 - MathF.Exp(-1 / (sampleRate * Math.Clamp(settings.Transition, .05f, 5)));
        float attack=1-MathF.Exp(-1/(sampleRate*.004f)),release=1-MathF.Exp(-1/(sampleRate*.18f));
        for (int n = 0; n < input.Length; n += 2)
        {
            wet += (target - wet) * a; feedback += (decay - feedback) * a; damping += (damp - damping) * a;
            // Stop feeding outdoors immediately, while the return fades smoothly to dry.
            float l = Finite(input[n]), r = Finite(input[n + 1]);
            float peak=Math.Min(1,Math.Max(Math.Abs(l),Math.Abs(r)));
            activity+=(peak-activity)*(peak>activity?attack:release);
            // Lower only the wet return during a sharp/busy foreground. The stored tail stays intact.
            FocusGain=1-Math.Clamp(settings.ReverbFocus,0,.8f)*Math.Clamp(activity*6,0,1);
            float feed = target > 0 ? Math.Clamp((l + r) * .125f, -.5f, .5f) : 0;
            float left = 0, right = 0;
            for (int i = 0; i < 8; i++)
            {
                float tap = delay[i][cursor[i]];
                filter[i] = tap * (1 - damping) + filter[i] * damping;
                delay[i][cursor[i]] = Denormal(feed + filter[i] * feedback);
                if (++cursor[i] == length[i]) cursor[i] = 0;
                if (i < 4) left += tap; else right += tap;
            }
            left = Allpass(9, Allpass(8, left)); right = Allpass(11, Allpass(10, right));
            // Bounded wet return; the native mix keeps its own master volume and mute behavior.
            output[n] = audible ? Math.Clamp(left * wet * FocusGain, -.45f, .45f) : 0;
            output[n + 1] = audible ? Math.Clamp(right * wet * FocusGain, -.45f, .45f) : 0;
        }
        Blocks++;
    }
    float Allpass(int i, float x)
    {
        float y = delay[i][cursor[i]];
        delay[i][cursor[i]] = Denormal(x + y * .5f);
        if (++cursor[i] == length[i]) cursor[i] = 0;
        return y - x;
    }
    static float Denormal(float x) => Math.Abs(x) < 1e-20f ? 0 : x;
    static float Finite(float x) => float.IsFinite(x) ? x : 0;
}
