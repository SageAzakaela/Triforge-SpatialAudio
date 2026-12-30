using System.Collections.Concurrent;

namespace TriForgeSpatial;

public sealed record PcmClip(float[] Samples, int Rate, string File)
{
    public static PcmClip Read(string path)
    {
        using var r = new BinaryReader(FileStreamFor(path));
        if (new string(r.ReadChars(4)) != "RIFF") throw new InvalidDataException("Not RIFF: " + path);
        r.ReadUInt32(); if (new string(r.ReadChars(4)) != "WAVE") throw new InvalidDataException("Not WAVE");
        int channels=0, rate=0, bits=0, format=0; byte[]? bytes=null;
        while (r.BaseStream.Position + 8 <= r.BaseStream.Length) {
            string tag=new(r.ReadChars(4)); uint length=r.ReadUInt32(); long end=r.BaseStream.Position+length;
            if (end>r.BaseStream.Length || length>2000000) throw new InvalidDataException("Invalid WAV chunk");
            if(tag=="fmt ") {format=r.ReadUInt16();channels=r.ReadUInt16();rate=r.ReadInt32();r.ReadUInt32();r.ReadUInt16();bits=r.ReadUInt16();}
            else if(tag=="data") bytes=r.ReadBytes((int)length);
            r.BaseStream.Position=end+(length&1);
        }
        if(format!=1 || channels!=1 || bits!=16 || rate is <8000 or >96000 || bytes==null || bytes.Length%2!=0)throw new InvalidDataException("Expected mono PCM16 WAV");
        var samples=new float[bytes.Length/2];for(int i=0;i<samples.Length;i++)samples[i]=System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(i*2,2))/32768f;
        return new(samples,rate,path);
    }
    static FileStream FileStreamFor(string path)=>System.IO.File.OpenRead(path);
}

/// <summary>Preloaded, bounded one-shots. Audio processing never reads game state or opens files.</summary>
public sealed class FoleyMixer
{
    readonly record struct Request(PcmClip Clip,int X,int Y,float Gain,bool Player,int Epoch);
    struct Voice { public PcmClip? Clip; public double At; public int X,Y; public float Level,Pan,Gain; public bool Player; public AirFilter Filter; }
    readonly ConcurrentQueue<Request> pending=new(); readonly Voice[] voices=new Voice[12];
    int queued,epoch,renderEpoch; public long Played {get;private set;} public long Dropped {get;private set;}
    public float LastPeak {get;private set;}
    public bool Enqueue(PcmClip clip,int x,int y,float gain,bool player)
    {
        if(!float.IsFinite(gain)||gain<=0)return false;
        if(Interlocked.Increment(ref queued)>48){Interlocked.Decrement(ref queued);return false;}
        pending.Enqueue(new(clip,x,y,Math.Clamp(gain,0,1),player,Volatile.Read(ref epoch)));return true;
    }
    public void Reset()=>Interlocked.Increment(ref epoch);
    public void Render(Span<float> output,int rate,AudioFrame f)
    {
        output.Clear();int current=Volatile.Read(ref epoch);
        if(current!=renderEpoch){Array.Clear(voices);renderEpoch=current;}
        while(pending.TryDequeue(out var p)) {
            Interlocked.Decrement(ref queued);
            if(p.Epoch!=current || !f.Playing || !f.EffectsOn || !f.Mix.Enabled)continue;
            int slot=-1;for(int i=0;i<voices.Length;i++)if(voices[i].Clip==null){slot=i;break;}
            if(slot<0){Dropped++;continue;}
            var position=Acoustics.Position(Acoustics.NativeDelta(p.X,f.X),Acoustics.NativeDelta(p.Y,f.Y),f.Mix);
            voices[slot]=new(){Clip=p.Clip,X=p.X,Y=p.Y,Level=p.Gain,Player=p.Player,Pan=p.Player?0:position.Pan,Gain=p.Player?1:position.Gain};Played++;
        }
        if(!f.Playing || !f.EffectsOn || !f.Mix.Enabled){Array.Clear(voices);LastPeak=0;return;}
        float alpha=1-MathF.Exp(-1/(rate*Math.Clamp(f.Mix.Motion,.005f,.5f))),airAlpha=ToneFilter.Alpha(2200,rate);
        for(int i=0;i<voices.Length;i++) {
            ref var v=ref voices[i];if(v.Clip==null)continue;
            float dx=Acoustics.NativeDelta(v.X,f.X),dy=Acoustics.NativeDelta(v.Y,f.Y);
            var target=v.Player?(Pan:0f,Gain:1f):Acoustics.Position(dx,dy,f.Mix);
            float air=v.Player?0:Acoustics.AirAmount(dx,dy,f.Mix);
            double step=(double)v.Clip.Rate/rate;
            for(int n=0;n<output.Length;n+=2) {
                int a=(int)v.At;if(a>=v.Clip.Samples.Length-1){v.Clip=null;break;}
                float fraction=(float)(v.At-a),s=v.Clip.Samples[a]+(v.Clip.Samples[a+1]-v.Clip.Samples[a])*fraction;
                v.Pan+=(target.Pan-v.Pan)*alpha;v.Gain+=(target.Gain-v.Gain)*alpha;
                s=v.Filter.Process(s,air,i+1,airAlpha)*v.Level*v.Gain;
                output[n]+=s*MathF.Sqrt((1-v.Pan)*.5f);output[n+1]+=s*MathF.Sqrt((1+v.Pan)*.5f);v.At+=step;
            }
        }
        float peak=0;foreach(float v in output)peak=Math.Max(peak,Math.Abs(v));
        if(peak>.65f){float gain=.65f/peak;for(int i=0;i<output.Length;i++)output[i]*=gain;peak=.65f;}
        LastPeak=peak;
    }
}
