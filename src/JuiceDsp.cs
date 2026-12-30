namespace TriForgeSpatial;

// Published once per game frame; audio callbacks never read menu/game objects.
public sealed record JuiceSettings(bool Enabled = true, bool Heart = true, float HeartHz = 700,
    float HeartLevel = .75f, bool Echo = true, float EchoLevel = .12f, bool AutoTempo = true,
    float ManualBpm = 120, bool MusicEq = true, float Tone = .65f, float MusicLevel = .90f,
    bool Fades = true, float FadeSeconds = .8f, float Duck = .07f, float DialogueDuck = .18f, bool DialogueActive = false,
    float ImpactDuck = .10f, float MusicWidth = 1.10f);

/// <summary>Distance coloration for a positional footstep. A new voice never inherits filter memory.</summary>
public struct AirFilter
{
    float low; long serial;
    public float Process(float x,float amount,long source,float alpha)
    {
        if(source!=serial){serial=source;low=0;}
        if(!float.IsFinite(x))x=0;
        low+=alpha*(x-low); // 2200 Hz at the current output rate
        return x+(low-x)*Math.Clamp(amount,0,1);
    }
}

/// <summary>Mid/side width, with unchanged mono content and a shared stereo peak guard.</summary>
public struct StereoImage
{
    float width; bool initialized;
    public float Width=>initialized?width:1;
    public void Process(ref float left,ref float right,float target,int rate)
    {
        if(!initialized){width=1;initialized=true;}
        if(!float.IsFinite(target))target=1;
        width+=(Math.Clamp(target,0,1.3f)-width)*Math.Min(1,20f/Math.Max(8000,rate));
        left=float.IsFinite(left)?left:0;right=float.IsFinite(right)?right:0;
        float mid=(left+right)*.5f,side=(left-right)*.5f*width;
        left=mid+side;right=mid-side;
        float peak=Math.Max(Math.Abs(left),Math.Abs(right));
        if(peak>1){left/=peak;right/=peak;}
    }
}

public struct ToneFilter
{
    float dc, low, high;
    public float Process(float x, float dcAlpha, float lowAlpha, float highAlpha, float amount)
    {
        if (!float.IsFinite(x)) x = 0;
        dc += dcAlpha * (x - dc);
        float clean = x - dc;
        low += lowAlpha * (clean - low); high += highAlpha * (clean - high);
        // Broad, subtractive shelves: gently clear mud and brittle top, never add a bass boost.
        return x + amount * (clean - .12f * low - .18f * (clean - high) - x);
    }
    public static float Alpha(float hz, int rate) => 1 - MathF.Exp(-2 * MathF.PI * hz / rate);
}

public struct HeartFilter
{
    float low1, low2;
    public float Process(float x, float alpha)
    {
        low1 += alpha * (x - low1); float high = x - low1;
        low2 += alpha * (high - low2);
        return high - low2;
    }
}

/// <summary>Onset-envelope autocorrelation, 100 Hz / 12 seconds. No track database or audio export.</summary>
public sealed class TempoDetector
{
    readonly float[] flux = new float[1200];
    readonly float[] correlations = new float[122];
    int rate, bucket, hop, cursor, count, ticks, stable;
    float energy, previous, quiet, candidate;
    public float Bpm { get; private set; }
    public float Confidence { get; private set; }
    public void Reset()
    {
        Array.Clear(flux); bucket = cursor = count = ticks = stable = 0;
        energy = previous = quiet = candidate = Bpm = Confidence = 0;
    }
    public void Process(ReadOnlySpan<float> stereo, int sampleRate)
    {
        if (rate != sampleRate) { rate = sampleRate; hop = Math.Max(1, rate / 100); Reset(); }
        for (int i = 0; i + 1 < stereo.Length; i += 2)
        {
            float l = float.IsFinite(stereo[i]) ? stereo[i] : 0, r = float.IsFinite(stereo[i+1]) ? stereo[i+1] : 0;
            energy += Math.Min(1, (l*l + r*r) * .5f);
            if (++bucket < hop) continue;
            float rms = MathF.Sqrt(energy / bucket); energy = 0; bucket = 0;
            flux[cursor] = Math.Max(0, rms - previous); previous = rms;
            cursor = (cursor + 1) % flux.Length; count = Math.Min(count + 1, flux.Length);
            quiet = rms < .0002f ? quiet + .01f : 0;
            if (quiet > 2) { Bpm = Confidence = candidate = 0; stable = 0; }
            if (++ticks % 100 == 0 && count >= 600 && quiet < 1) Estimate();
        }
    }
    float At(int age) => flux[(cursor - 1 - age + flux.Length) % flux.Length];
    float SmoothAt(int age) => (At(age-1)+2*At(age)+At(age+1))*.25f;
    void Estimate()
    {
        double sum = 0; int onsets = 0;
        for (int i = 0; i < count; i++) { sum += At(i); if (At(i) > .003f) onsets++; }
        if (sum < .03 || onsets < 6) { Confidence = 0; return; }
        float best = 0, mean=(float)(sum/count); int bestLag = 0;
        for (int lag = 29; lag <= 121; lag++)
        {
            double cross = 0, a = 0, b = 0;
            for (int i = 1; i < count - lag - 1; i++) { float x = SmoothAt(i)-mean, y = SmoothAt(i+lag)-mean; cross += x*y; a += x*x; b += y*y; }
            float score = (float)(cross / Math.Sqrt(Math.Max(1e-18, a*b)));
            correlations[lag]=score;
            if (lag>=30 && lag<=120 && score>best) { best=score;bestLag=lag; }
        }
        if (best < .52f || bestLag == 0) { Confidence *= .5f; return; }
        // A little temporal smoothing and fractional peak refinement tolerate the 10 ms onset grid.
        // Prefer the shortest strong local peak; octave ambiguity remains possible on real music.
        for(int lag=30;lag<bestLag;lag++) if(correlations[lag]>=best-.12f && correlations[lag]>.52f && correlations[lag]>=correlations[lag-1] && correlations[lag]>=correlations[lag+1]) { bestLag=lag;break; }
        float l=correlations[bestLag-1],m=correlations[bestLag],r=correlations[bestLag+1];
        float denominator=l-2*m+r, offset=Math.Abs(denominator)<1e-6?0:Math.Clamp(.5f*(l-r)/denominator,-.5f,.5f);
        float next = Math.Clamp(60f * rate / (hop * (bestLag+offset)),50,200);
        if (Math.Abs(next - candidate) < 4) stable++; else { candidate = next; stable = 1; }
        if (stable >= 2) { Bpm = Bpm == 0 || Math.Abs(Bpm - next) > 8 ? next : Bpm * .7f + next * .3f; Confidence = m; }
    }
    public float Effective(JuiceSettings s) => s.AutoTempo && Confidence >= .52f && Bpm > 0 ? Bpm : s.ManualBpm;
}

/// <summary>Two filtered stereo taps; no feedback, no change to the immediate dry cue.</summary>
public sealed class CueEcho
{
    readonly float[] left = new float[262144], right = new float[262144];
    int cursor, rate, quietSamples;
    float lpL, lpR, hpL, hpR, level, delaySeconds = .25f;
    public long Blocks { get; private set; }
    public float LastPeak { get; private set; }
    public void Reset() { Array.Clear(left); Array.Clear(right); cursor = quietSamples = 0; lpL = lpR = hpL = hpR = level = 0; }
    public void Process(ReadOnlySpan<float> input, Span<float> output, int sampleRate, JuiceSettings s, float bpm, bool audible)
    {
        output.Clear(); LastPeak = 0; Blocks++;
        if (sampleRate != rate) { rate = sampleRate; Reset(); }
        if (!audible) { Reset(); return; }
        float smoothing = 1 - MathF.Exp(-1f / (rate * .035f));
        float delayTarget = Math.Clamp(30 / Math.Clamp(bpm, 50, 200), .15f, .6f);
        // Change tap time only while the buffer is quiet: no pitch bend on a ringing cue.
        float inputPeak = 0;
        for (int i=0;i<input.Length;i++) if(float.IsFinite(input[i])) inputPeak=Math.Max(inputPeak,Math.Abs(input[i]));
        quietSamples = inputPeak < .00001f ? Math.Min(rate * 2, quietSamples + input.Length / 2) : 0;
        if (quietSamples > rate * 1.3f) delaySeconds = delayTarget;
        int d1 = Math.Clamp((int)(delaySeconds * rate), 1, left.Length / 2 - 1), d2 = d1 * 2;
        float hi = ToneFilter.Alpha(3800,rate), lo = ToneFilter.Alpha(240,rate);
        for (int i=0;i+1<input.Length && i+1<output.Length;i+=2)
        {
            level += (((s.Enabled && s.Echo) ? s.EchoLevel : 0) - level) * smoothing;
            float l=float.IsFinite(input[i])?Math.Clamp(input[i],-1,1):0, r=float.IsFinite(input[i+1])?Math.Clamp(input[i+1],-1,1):0;
            lpL += hi*(l-lpL); lpR += hi*(r-lpR); hpL += lo*(lpL-hpL); hpR += lo*(lpR-hpR);
            left[cursor] = s.Enabled && s.Echo ? lpL-hpL : 0; right[cursor] = s.Enabled && s.Echo ? lpR-hpR : 0;
            int a=(cursor-d1+left.Length)%left.Length, b=(cursor-d2+left.Length)%left.Length;
            float ol = (left[a]*.85f + right[b]*.30f)*level, or = (right[a]*.55f + left[b]*.45f)*level;
            output[i]=Math.Clamp(ol,-.2f,.2f);output[i+1]=Math.Clamp(or,-.2f,.2f);
            LastPeak=Math.Max(LastPeak,Math.Max(Math.Abs(output[i]),Math.Abs(output[i+1])));
            cursor=(cursor+1)%left.Length;
        }
    }
}

public sealed class MusicEnvelope
{
    int trackSerial, cueSerial, impactSerial; float entrance=1, duck, hold, impactHold, level=1;
    public float CurrentDuck=>duck;
    JuiceSettings? previous; int lastRate; float lastBpm, attackAlpha, releaseAlpha, levelAlpha, riseStep;
    public void Reset() { entrance=level=1; duck=hold=impactHold=0; trackSerial=cueSerial=impactSerial=0; }
    public float Next(JuiceSettings s, int rate, int track, int cue, bool fadeTrack, float bpm,int impact=0)
    {
        if(!ReferenceEquals(previous,s) || lastRate!=rate || lastBpm!=bpm)
        {
            previous=s;lastRate=rate;lastBpm=bpm;
            attackAlpha=1-MathF.Exp(-1/(rate*.012f));releaseAlpha=1-MathF.Exp(-1/(rate*Math.Clamp(30/bpm,.15f,.6f)));
            levelAlpha=1-MathF.Exp(-1/(rate*.05f));riseStep=1/(rate*Math.Clamp(s.FadeSeconds,.1f,3));
        }
        if(track!=trackSerial) { trackSerial=track; entrance=s.Enabled && s.Fades && fadeTrack ? 0 : 1; }
        if(cue!=cueSerial) { cueSerial=cue; if(s.Enabled)hold=.06f; }
        if(impact!=impactSerial){impactSerial=impact;if(s.Enabled)impactHold=.08f;}
        entrance=Math.Min(1,entrance+riseStep);
        hold=Math.Max(0,hold-1f/rate);
        impactHold=Math.Max(0,impactHold-1f/rate);
        float target=s.Enabled?Math.Max(hold>0?s.Duck:0,s.DialogueActive?s.DialogueDuck:0):0;
        if(s.Enabled && impactHold>0)target=Math.Max(target,Math.Clamp(s.ImpactDuck,0,.25f));
        duck += (target-duck)*(target>duck?attackAlpha:releaseAlpha);
        level += ((s.Enabled?s.MusicLevel:1)-level)*levelAlpha;
        float fade=s.Enabled && s.Fades ? entrance*entrance*(3-2*entrance):1;
        return level*(1-duck)*fade;
    }
}
