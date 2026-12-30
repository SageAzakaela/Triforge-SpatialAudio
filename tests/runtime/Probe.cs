using System.Reflection;
using System.Text.Json;
using Triforge.Api;

public sealed class FootstepProbe:Mod
{
    public override string Id=>"FootstepProbe";public override string Name=>"Disposable footstep QA";
    public override string Author=>"Local QA";public override string Description=>"Private test profile only";
    public override Version Version=>new(1,0,0);public override string[] Dependencies=>["SpatialAudio","MoonlitVoices"];
    public override void LoadServer(ModServer server){}
    ModContext ctx;Mod target;readonly List<object> points=new();Sprite slime,armor,bone,flying;int sx,sy;
    float peak,echoPeak,dip;bool voiceActive;readonly Dictionary<string,string> surfaces=new();readonly List<SoundBus> blockers=new();bool fallback;
    object Read(string key)=>target.GetType().GetProperty(key).GetValue(target);
    long Count(string key)=>Convert.ToInt64(Read(key));
    void Snapshot(string stage){points.Add(new{stage,player=Read("PlayerSteps"),enemies=Read("EnemySteps"),mixed=Read("MixedFootsteps"),surface=Read("FootstepSurface"),creature=Read("CreatureFootstep"),heart=Read("FilteredHeartSamples"),music=Read("MixedMusicSamples"),voice=Read("VoiceNotifications"),wet=Read("CurrentWet"),playing=Game.World.IsPlaying,link=new{Game.Link.X,Game.Link.Y},slime=slime==null?null:new{slime.X,slime.Y,slime.Z,slime.IsOffScreen,slime.IsActive}});}
    public override void Load(ModContext context)
    {
        ctx=context;Game.Sound.MusicOff=true;MakeSignal(ctx.PathOf("qa-tone.wav"));
        Game.Events.Input.Read.Subscribe(a=>{a.Held=a.Frame switch{>=1000 and <1040=>Buttons.Down,>=1045 and <1100=>Buttons.Left,>=1730 and <1790=>Buttons.Down,1500 or 1520 or 1540 or 1560=>Buttons.A,_=>0};},HandlerOrder.First);
        Game.Events.Frame.Starting.Subscribe(a=>Tick((int)a.Frame),HandlerOrder.Last);
        Game.Events.Frame.Ended.Subscribe(a=>{
            if(target==null)return;peak=Math.Max(peak,Convert.ToSingle(Read("FootstepPeak")));echoPeak=Math.Max(echoPeak,Convert.ToSingle(Read("EchoPeak")));dip=Math.Max(dip,Convert.ToSingle(Read("CurrentMusicDip")));voiceActive|=(bool)Read("DialogueMixActive");
            if(a.Frame==1700){Snapshot("complete");var moon=Game.Mods.Find("MoonlitVoices");var result=new{version=target.Version.ToString(),points,surfaces,footstepPeak=peak,echoPeak,maxMusicDip=dip,voiceActive,voiceClips=moon.GetType().GetProperty("VoiceClipsPlayed")?.GetValue(moon),reverb=Read("ReverbAvailable"),musicBus=Read("MusicBusAvailable"),echoBus=Read("EchoAvailable"),heartBus=Read("HeartFilterAvailable"),mods=Game.Mods.All.Select(m=>new{id=m.Id,version=m.Version.ToString()})};File.WriteAllText(ctx.PathOf("result.json"),JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true}));ctx.Log("Footstep runtime capture complete");}
            if(a.Frame==1800){Snapshot("buses occupied");File.WriteAllText(ctx.PathOf("fallback.json"),JsonSerializer.Serialize(new{fallback,busesOccupied=blockers.Count,point=points.Last()},new JsonSerializerOptions{WriteIndented=true}));}
        },HandlerOrder.Last);
    }
    void Tick(int f)
    {
        target??=Game.Mods.Find("SpatialAudio");
        if(f==980){Game.Link.MaxHealth=80;Game.Link.Health=80;Game.Actors.AreHeld=true;sx=Game.Link.X;sy=Game.Link.Y;CheckSurfaces();}
        if(f==990){slime=Game.Enemies[EnemyId.Buzzblob].Spawn(sx+55,sy+32);armor=Game.Enemies[EnemyId.GreenSwordSoldier].Spawn(sx-45,sy+32);bone=Game.Enemies[EnemyId.Stalfos].Spawn(sx+90,sy+45);flying=Game.Enemies[EnemyId.Keese].Spawn(sx+75,sy+60);}
        if(f is >=1000 and <1130){int d=(f-1000)%50;Move(slime,sx+45+d,sy+32,0);Move(armor,sx-55+d,sy+32,0);Move(bone,sx+65+d,sy+45,0);Move(flying,sx+30+d,sy+60,12);}
        if(f==1135)Snapshot("walking");
        if(f==1175)Snapshot("idle");
        if(f is >=1180 and <1230)Move(slime,sx+45+(f-1180),sy+32,12);
        if(f==1230)Snapshot("airborne");
        if(f==1240){Game.Link.Health=8;Game.Sound.PlayEffect((SoundEffect)0x12b);}
        if(f==1270){Snapshot("heart");Game.Link.Health=80;Game.Sound.PlayEffect((SoundEffect)0x220);}
        if(f==1340){Game.Sound.MusicOff=false;Game.Sound.PlayMusic(MusicTrack.Cave);Game.Sound.PlayMusicFile(ctx,"qa-tone.wav",0);}
        if(f==1450)Game.Texts.Show("Sage: These little footsteps have somewhere to go.");
        if(f==1600){Game.Sound.PlayEffect(SoundEffect.Explosion);Snapshot("music and voices");}
        if(f==1620){target.Context.Settings.Set("Preset",3);target.GetType().GetMethod("ReadSettings",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(target,null);Game.Sound.PlayEffect(SoundEffect.HammerPound);}
        if(f==1720){var audio=target.GetType().GetField("audio",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(target);audio.GetType().GetMethod("Close").Invoke(audio,null);for(int i=0;i<32;i++){var bus=Game.Sound.CreateBus(ctx,"Occupied QA slot");if(bus==null)break;blockers.Add(bus);}audio.GetType().GetMethod("Open").Invoke(audio,null);fallback=!(bool)Read("ReverbAvailable");Game.Link.X=sx;Game.Link.Y=sy;}
    }
    void CheckSurfaces()
    {
        var feet=target.GetType().GetField("footsteps",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(target);var method=feet.GetType().GetMethod("SurfaceAt");int x=sx+8,y=sy+16;
        foreach(var b in new[]{TileBehavior.ThickGrass,TileBehavior.ShallowWater,TileBehavior.Ice}){Game.World.Tiles.SetOutdoors(null,x,y,b);surfaces[b.ToString()]=method.Invoke(feet,new object[]{x,y,Game.Link.Floor}).ToString();}Game.World.Tiles.SetOutdoors(null,x,y,null);
        string place=feet.GetType().GetProperty("PlaceKey").GetValue(feet).ToString();feet.GetType().GetMethod("RegisterSurface").Invoke(feet,new object[]{place,0,0,8,8,-1,"Wood"});surfaces["CustomWood"]=method.Invoke(feet,new object[]{4,4,Game.Link.Floor}).ToString();
        // Read actual named map tiles without modifying the world.
        for(int yy=(sy/512)*512;yy<(sy/512)*512+512;yy+=16)for(int xx=(sx/512)*512;xx<(sx/512)*512+512;xx+=16){int tile=Game.World.Overworld.TileAt(xx,yy);if(tile==(int)OverworldTile.Grass||tile==(int)OverworldTile.Path){string key=tile==(int)OverworldTile.Grass?"NativeGrass":"NativePath";surfaces.TryAdd(key,method.Invoke(feet,new object[]{xx+8,yy+8,Game.Link.Floor}).ToString());}}
    }
    static void Move(Sprite s,int x,int y,int z){if(s is {Exists:true}){s.X=x;s.Y=y;s.Z=z;s.Floor=Game.Link.Floor;}}
    static void MakeSignal(string path)
    {
        using var w=new BinaryWriter(File.Create(path));int rate=44100,n=rate*4;
        w.Write("RIFF"u8);w.Write(36+n*4);w.Write("WAVEfmt "u8);w.Write(16);w.Write((short)1);w.Write((short)2);w.Write(rate);w.Write(rate*4);w.Write((short)4);w.Write((short)16);w.Write("data"u8);w.Write(n*4);
        for(int i=0;i<n;i++){w.Write((short)(3000*Math.Sin(2*Math.PI*220*i/rate)));w.Write((short)(3000*Math.Sin(2*Math.PI*880*i/rate)));}
    }
}
