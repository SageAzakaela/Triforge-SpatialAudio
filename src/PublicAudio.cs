using Triforge.Api;

namespace TriForgeSpatial;

/// <summary>Supported audio buses only. Insert processing returns (processed - original), since the dry bus is already audible.</summary>
public sealed class PublicAudio
{
    readonly ModContext ctx;SoundBus? room,music,cues,heart;
    readonly RoomReverb reverb=new();readonly CueEcho echo=new();readonly MusicEnvelope envelope=new();
    readonly ToneFilter[] tone=new ToneFilter[2];readonly HeartFilter[] heartFilters=new HeartFilter[2];
    StereoImage stereo;readonly float[] dry=new float[32768],combined=new float[32768];
    readonly TempoDetector tempo=new();
    int epoch,roomEpoch,musicResetEpoch,musicEpoch,cueEpoch,heartEpoch;
    float toneAmount,heartAmount;
    public AudioFrame Current=AudioFrame.Initial;
    public FoleyMixer Foley {get;}=new();
    public bool RoomAvailable=>room?.IsOpen==true;public bool MusicAvailable=>music?.IsOpen==true;
    public bool EchoAvailable=>cues?.IsOpen==true;public bool HeartAvailable=>heart?.IsOpen==true;
    public float CurrentWet=>reverb.Wet;public float FocusGain=>reverb.FocusGain;
    public float DetectedBpm=>tempo.Bpm;public float Confidence=>tempo.Confidence;
    public float EffectiveBpm=>tempo.Effective(Volatile.Read(ref Current).Juice);
    public long MusicSamples {get;private set;}public long HeartSamples {get;private set;}
    public long ReverbBlocks=>reverb.Blocks;public float EchoPeak=>echo.LastPeak;
    public float MusicInputPeak=>music?.InputPeak??0;public float ReverbInputPeak=>room?.InputPeak??0;
    public float MusicDip=>envelope.CurrentDuck;
    public PublicAudio(ModContext context){ctx=context;}
    public static bool Protected(int key)=>key is 0x129 or 0x12b or 0x12d or 0x13c or 0x20c or 0x20d or 0x20f or 0x210 or 0x211 or 0x212 or 0x21b or 0x220 or 0x224 or 0x22d or 0x22e;
    public static bool EchoKey(int key)=>key is 0x20f or 0x210 or 0x211 or 0x212 or 0x21b or 0x220 or 0x224;
    public static bool ImpactKey(SoundEffect effect)=>effect is SoundEffect.Explosion or SoundEffect.HammerPound or SoundEffect.LinkHurt or SoundEffect.EnemyHit or SoundEffect.EnemyHitBig;
    public static bool LoopTrack(int key)=>key is 2 or 3 or 4 or 5 or 7 or 9 or 11 or 12 or 13 or 14 or 16 or 17 or 18 or 20 or 21 or 22 or 23 or 24 or 25 or 26 or 27 or 28 or 31;
    public void Open()
    {
        if(!RoomAvailable){room=Game.Sound.CreateBus(ctx,"Spatial rooms and footsteps");if(room!=null){room.Effects=1;foreach(SoundEffect effect in Enum.GetValues<SoundEffect>())if(Protected((int)effect))room.SetEffect(effect,0);room.Process=Room;}}
        if(!MusicAvailable){music=Game.Sound.CreateBus(ctx,"Juicy soundtrack insert");if(music!=null){music.Music=1;music.Process=Music;}}
        if(!EchoAvailable){cues=Game.Sound.CreateBus(ctx,"Juicy menu echoes");if(cues!=null){foreach(SoundEffect effect in Enum.GetValues<SoundEffect>())if(EchoKey((int)effect))cues.SetEffect(effect,1);cues.Process=Cues;}}
        if(!HeartAvailable){heart=Game.Sound.CreateBus(ctx,"Low-health warning insert");if(heart!=null){heart.SetEffect((SoundEffect)0x12b,1);heart.Process=Heart;}}
        ctx.Log($"Public audio API ready: footsteps/rooms={RoomAvailable}, music={MusicAvailable}, echoes={EchoAvailable}, heart={HeartAvailable}");
    }
    // Location changes clear local sounds without restarting a continuing song's
    // entrance, EQ, stereo, tempo or ducking. Game resets still clear every bus.
    public void ResetPlace(){Interlocked.Increment(ref epoch);Foley.Reset();reverb.RequestReset();}
    public void Reset(){ResetPlace();Interlocked.Increment(ref musicResetEpoch);}
    void Room(SoundBusBlock block)
    {
        var f=Volatile.Read(ref Current);int count=block.Input.Length;
        if(count>dry.Length)return;
        if(roomEpoch!=Volatile.Read(ref epoch)){reverb.RequestReset();roomEpoch=Volatile.Read(ref epoch);}
        var foot=dry.AsSpan(0,count);var feed=combined.AsSpan(0,count);
        Foley.Render(foot,block.SampleRate,f);
        for(int i=0;i<count;i++)feed[i]=block.Input[i]+foot[i];
        reverb.Process(feed,block.Output,block.SampleRate,f.Space,f.Mix,f.EffectsOn);
        for(int i=0;i<count;i++)block.Output[i]+=foot[i];
    }
    void Music(SoundBusBlock block)
    {
        var f=Volatile.Read(ref Current);var s=f.Juice;
        int resetEpoch=Volatile.Read(ref musicResetEpoch);
        if(musicEpoch!=resetEpoch){Array.Clear(tone);stereo=default;envelope.Reset();tempo.Reset();toneAmount=0;musicEpoch=resetEpoch;}
        if(!f.MusicOn){tempo.Reset();return;}
        if(s.Enabled&&s.AutoTempo)tempo.Process(block.Input,block.SampleRate);else tempo.Reset();
        float dc=ToneFilter.Alpha(28,block.SampleRate),low=ToneFilter.Alpha(200,block.SampleRate),high=ToneFilter.Alpha(5800,block.SampleRate),alpha=1-MathF.Exp(-1/(block.SampleRate*.05f));
        float bpm=tempo.Effective(s);
        for(int n=0;n<block.Input.Length;n+=2){
            toneAmount+=((s.Enabled&&s.MusicEq?s.Tone:0)-toneAmount)*alpha;
            float gain=envelope.Next(s,block.SampleRate,f.TrackSerial,f.CueSerial,LoopTrack(f.Track),bpm,f.ImpactSerial);
            float l=tone[0].Process(block.Input[n],dc,low,high,toneAmount)*gain;
            float r=tone[1].Process(block.Input[n+1],dc,low,high,toneAmount)*gain;
            stereo.Process(ref l,ref r,s.Enabled&&f.FileMusic?s.MusicWidth:1,block.SampleRate);
            block.Output[n]=l-block.Input[n];block.Output[n+1]=r-block.Input[n+1];
            MusicSamples++;
        }
    }
    void Cues(SoundBusBlock block)
    {
        if(cueEpoch!=Volatile.Read(ref epoch)){echo.Reset();cueEpoch=Volatile.Read(ref epoch);}
        var f=Volatile.Read(ref Current);echo.Process(block.Input,block.Output,block.SampleRate,f.Juice,tempo.Effective(f.Juice),f.EffectsOn);
    }
    void Heart(SoundBusBlock block)
    {
        if(heartEpoch!=Volatile.Read(ref epoch)){Array.Clear(heartFilters);heartAmount=0;heartEpoch=Volatile.Read(ref epoch);}
        var f=Volatile.Read(ref Current);var s=f.Juice;
        float alpha=ToneFilter.Alpha(s.HeartHz,block.SampleRate),smoothing=1-MathF.Exp(-1/(block.SampleRate*.005f));
        bool active=s.Enabled&&s.Heart&&f.HeartPulse&&f.EffectsOn&&f.Playing;
        // A shared dialogue confirmation must never inherit a low-health filter tail.
        if(!active){Array.Clear(heartFilters);heartAmount=0;return;}
        for(int n=0;n<block.Input.Length;n+=2){heartAmount+=(1-heartAmount)*smoothing;for(int c=0;c<2;c++){float x=block.Input[n+c],y=heartFilters[c].Process(x,alpha)*s.HeartLevel;block.Output[n+c]=(y-x)*heartAmount;}HeartSamples++;}
    }
    public void Close(){Foley.Reset();room?.Close();music?.Close();cues?.Close();heart?.Close();room=music=cues=heart=null;}
}
