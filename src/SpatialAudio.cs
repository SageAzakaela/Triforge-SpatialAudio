using Triforge.Api;

namespace TriForgeSpatial;

public sealed class SpatialAudio : Mod
{
    public override string Id=>"SpatialAudio";
    public override string Name=>"Spatial Audio";
    public override string Author=>"Azakaela Redfire";
    public override Version Version=>new(0,5,1);
    public override string Website=>"https://github.com/SageAzakaela/Triforge-SpatialAudio";
    public override string Description=>"Terrain footsteps for Link, squelchy slimes, rattling skeletons and armored steps. New footsteps have Link-relative stereo and distance falloff; caves and halls add room reverb. Includes a gentler low-health warning, subtle cue echoes, music EQ and smooth entrances, with optional Moonlit Voices ducking. Uses API 14.41; no music or game assets included.";
    public override void LoadServer(ModServer server){}
    ModContext ctx=null!;PublicAudio audio=null!;Footsteps footsteps=null!;
    readonly List<IDisposable> subscriptions=new();readonly Dictionary<int,SpaceKind> roomPresets=new();
    bool enabled,panning,attenuation,juicy,heartFilter,cueEcho,autoTempo,musicEq,musicFades;
    int width,near,far,minimum,wet,transition,motion,force,distanceTone,reverbFocus;
    int heartHz,heartVolume,echoVolume,manualBpm,tone,musicVolume,fadeMs,duck,dialogueDuck,impactDuck,musicWidth;
    int frame,heartUntil,trackSerial,cueSerial,impactSerial,lastTrack=-1;long voiceUntil;
    string lastPlace="",lastStatus="",lastMusicFile="";
    static readonly string[] Presets=["Automatic","Dry outdoors","Small room","Cave","Palace / large hall","Dungeon"];
    public bool DialogueMixActive=>Environment.TickCount64<Interlocked.Read(ref voiceUntil);
    public long VoiceNotifications{get;private set;}
    public long PlayerSteps=>footsteps.PlayerSteps;public long EnemySteps=>footsteps.EnemySteps;
    public long MixedFootsteps=>audio.Foley.Played;public float FootstepPeak=>audio.Foley.LastPeak;
    public string FootstepSurface=>footsteps.LastSurface;public string CreatureFootstep=>footsteps.LastCreature;
    public string EnvironmentPreset=>Volatile.Read(ref audio.Current).Space.ToString();
    public bool ReverbAvailable=>audio.RoomAvailable;public bool MusicBusAvailable=>audio.MusicAvailable;public bool EchoAvailable=>audio.EchoAvailable;
    public bool HeartFilterAvailable=>audio.HeartAvailable;public float CurrentWet=>audio.CurrentWet;
    public float ReverbInputPeak=>audio.ReverbInputPeak;public long ReverbBlocks=>audio.ReverbBlocks;
    public float DetectedBpm=>audio.DetectedBpm;public float TempoConfidence=>audio.Confidence;public float EffectiveBpm=>audio.EffectiveBpm;
    public long FilteredHeartSamples=>audio.HeartSamples;public long MixedMusicSamples=>audio.MusicSamples;
    public float EchoPeak=>audio.EchoPeak;public float MusicInputPeak=>audio.MusicInputPeak;public float CurrentMusicDip=>audio.MusicDip;
    public override void Load(ModContext context)
    {
        ctx=context;ReadSettings();audio=new(ctx);footsteps=new(ctx,audio.Foley);
        ctx.Offer(this);
        ctx.Offer("VoiceActivity",(Func<float,bool>)VoiceActivity);
        ctx.Offer("RegisterRoomPreset",(Func<int,string,bool>)RegisterRoomPreset);
        ctx.Offer("RegisterSurface",(Func<string,int,int,int,int,int,string,bool>)footsteps.RegisterSurface);
        ctx.Offer("RegisterCreatureFootstep",(Func<int,string,bool>)footsteps.RegisterCreature);
        ctx.Offer("PlayAt",(Func<string,int,int,float,bool>)PlayAt);
        audio.Open();ctx.AddMenu("Spatial Audio",Menu);ctx.AddMenu("Footsteps",footsteps.Menu);ctx.AddMenu("Juicy Mix",JuiceMenu);
        subscriptions.Add(Game.Events.Frame.Starting.Subscribe(a=>{frame=(int)a.Frame;Update();},HandlerOrder.First));
        subscriptions.Add(Game.Events.Frame.Ended.Subscribe(a=>{frame=(int)a.Frame;Update();footsteps.Tick(frame,Volatile.Read(ref audio.Current),audio.RoomAvailable);},HandlerOrder.Last));
        subscriptions.Add(Game.Events.Sound.EffectPlaying.Subscribe(Effect,HandlerOrder.Last));
        subscriptions.Add(Game.Events.Game.Reset.Subscribe(_=>Reset()));subscriptions.Add(Game.Events.Game.StateLoaded.Subscribe(_=>Reset()));subscriptions.Add(Game.Events.Game.FileStarted.Subscribe(_=>Reset()));
        subscriptions.Add(Game.Events.Program.WhilePaused.Subscribe(_=>Update()));subscriptions.Add(Game.Events.Program.Quitting.Subscribe(_=>Close()));
        Update();ctx.Log("Ready: public API 14.41; no native hooks, game binaries, voice clips or music included.");
    }
    int Read(string key,int value,int min,int max)=>Math.Clamp(ctx.Settings.Get(key,value),min,max);
    void ReadSettings()
    {
        enabled=ctx.Settings.Get("Enabled",true);panning=ctx.Settings.Get("Panning",true);attenuation=ctx.Settings.Get("Attenuation",true);
        width=Read("Width",85,0,100);near=Read("Near",48,0,256);far=Read("Far",480,64,2048);minimum=Read("Minimum",12,0,100);wet=Read("Reverb",25,0,60);
        transition=Read("TransitionMs",800,50,5000);motion=Read("MotionMs",60,5,500);force=Read("Preset",0,0,5);distanceTone=Read("DistanceTone",65,0,100);reverbFocus=Read("ReverbFocus",35,0,80);
        juicy=ctx.Settings.Get("Juicy",true);heartFilter=ctx.Settings.Get("HeartFilter",true);cueEcho=ctx.Settings.Get("CueEcho",true);autoTempo=ctx.Settings.Get("AutoTempo",true);musicEq=ctx.Settings.Get("MusicEq",true);musicFades=ctx.Settings.Get("MusicFades",true);
        heartHz=Read("HeartHighPassHz",700,100,2000);heartVolume=Read("HeartVolume",75,25,100);echoVolume=Read("EchoVolume",12,0,30);manualBpm=Read("ManualBpm",120,50,200);
        tone=Read("MusicTone",65,0,100);musicVolume=Read("MusicVolume",90,30,100);fadeMs=Read("MusicFadeMs",800,100,3000);duck=Read("CueDuck",7,0,20);dialogueDuck=Read("DialogueDuck",18,0,40);impactDuck=Read("ImpactDuck",10,0,25);musicWidth=Read("MusicWidth",110,0,130);
    }
    void Save<T>(string key,T value){ctx.Settings.Set(key,value);Update();}
    void Effect(EffectPlayingArgs effect)
    {
        if((int)effect.Effect==0x12b)heartUntil=!effect.Cancel&&Game.World.IsPlaying&&Game.Link.Health<=24?frame+24:0;
        if(effect.Cancel)return;
        if(PublicAudio.EchoKey((int)effect.Effect))cueSerial++;
        if(Game.Sound.AreEffectsOn&&PublicAudio.ImpactKey(effect.Effect))impactSerial++;
        // Keep the native boots-dash cue: its timing belongs to the game and may be replaced by another mod.
    }
    void Update()
    {
        string place=footsteps.PlaceKey;
        if(place!=lastPlace){lastPlace=place;audio.ResetPlace();heartUntil=0;}
        int choice=force!=0?force:Math.Clamp(ctx.Settings.Get("Space."+place,0),0,5);
        string name=Game.World.LoadedRoom is {} r?Game.World.Rooms[r].Name:Game.World.ModWorld?.Name??"";
        SpaceKind space=choice!=0?(SpaceKind)(choice-1):Game.World.LoadedRoom is {} room&&roomPresets.TryGetValue((int)room,out var set)?set:Acoustics.Classify(Game.World.IsIndoors,Game.World.ModWorld is {IsOutdoors:false},Game.World.CurrentDungeon!=null,name+" "+(Game.World.CurrentDungeon?.Name??""));
        if((int)Game.World.Module<7)space=SpaceKind.Outdoors;
        int command=(int)Game.Sound.LastMusic;
        int track=command is >=1 and <=34?command:Math.Max(0,lastTrack);
        string file=Game.Sound.MusicPackFilePlaying??"";
        if(track!=lastTrack||file!=lastMusicFile){lastTrack=track;lastMusicFile=file;trackSerial++;}
        var mix=new MixSettings(enabled,panning,attenuation,width/100f,near,Math.Max(near+16,far),minimum/100f,wet/100f,transition/1000f,motion/1000f,distanceTone/100f,reverbFocus/100f);
        var juice=new JuiceSettings(enabled&&juicy,heartFilter,heartHz,heartVolume/100f,cueEcho,echoVolume/100f,autoTempo,manualBpm,musicEq,tone/100f,musicVolume/100f,musicFades,fadeMs/1000f,duck/100f,dialogueDuck/100f,DialogueMixActive,impactDuck/100f,musicWidth/100f);
        Volatile.Write(ref audio.Current,new(Game.Link.X,Game.Link.Y,space,mix,juice,Game.Sound.AreEffectsOn,!Game.Sound.MusicOff,Game.World.IsPlaying,frame<heartUntil,file.Length>0,track,trackSerial,cueSerial,impactSerial));
        string status=place+": "+space;if(status!=lastStatus){lastStatus=status;ctx.Log("Acoustics "+status);}
    }
    void Reset(){Interlocked.Exchange(ref voiceUntil,0);heartUntil=0;audio.Reset();footsteps.Reset();lastPlace="";Update();}
    void Close(){audio.Close();foreach(var s in subscriptions)s.Dispose();subscriptions.Clear();}
    public bool VoiceActivity(float seconds)
    {
        if(!float.IsFinite(seconds)||seconds<=0)return false;long until=Environment.TickCount64+(long)(Math.Clamp(seconds,.05f,.75f)*1000),previous;
        do{previous=Interlocked.Read(ref voiceUntil);if(previous>=until)break;}while(Interlocked.CompareExchange(ref voiceUntil,until,previous)!=previous);
        VoiceNotifications++;return true;
    }
    public bool RegisterRoomPreset(int room,string preset){if(room<0||!Enum.TryParse<SpaceKind>(preset,true,out var space)||!Enum.IsDefined(space))return false;roomPresets[room]=space;Update();return true;}
    public bool PlayAt(string path,int x,int y,float volume){if(!float.IsFinite(volume))return false;var f=Volatile.Read(ref audio.Current);var(p,g)=Acoustics.Position(Acoustics.NativeDelta(x,f.X),Acoustics.NativeDelta(y,f.Y),f.Mix);return Game.Sound.PlayEffectAt(path,p,Math.Clamp(volume,0,1)*g);}
    ModMenu Menu()=>new ModMenu("Spatial Audio","Footsteps, positioning and room acoustics") {KeepsSound=true}
        .Toggle("Enable spatial audio",()=>enabled,v=>Save("Enabled",enabled=v))
        .Submenu("Footsteps",footsteps.Menu)
        .Toggle("Stereo positioning",()=>panning,v=>Save("Panning",panning=v))
        .Toggle("Distance falloff",()=>attenuation,v=>Save("Attenuation",attenuation=v))
        .Slider("Stereo width",0,100,()=>width,v=>Save("Width",width=v),5,format:v=>v+"%")
        .Slider("Full volume within",0,256,()=>near,v=>Save("Near",near=v),16,format:v=>v+" px")
        .Slider("Far distance",64,2048,()=>far,v=>Save("Far",far=v),32,format:v=>v+" px")
        .Slider("Minimum distant volume",0,100,()=>minimum,v=>Save("Minimum",minimum=v),5,format:v=>v+"%")
        .Slider("Soften distant footsteps",0,100,()=>distanceTone,v=>Save("DistanceTone",distanceTone=v),5,format:v=>v+"%")
        .Slider("Reverb amount",0,60,()=>wet,v=>Save("Reverb",wet=v),5,format:v=>v+"%")
        .Slider("Reverb clarity",0,80,()=>reverbFocus,v=>Save("ReverbFocus",reverbFocus=v),5,format:v=>v+"%")
        .Slider("Room transition",50,5000,()=>transition,v=>Save("TransitionMs",transition=v),50,format:v=>v+" ms")
        .Choice("Environment",Presets,()=>force,v=>Save("Preset",force=v))
        .Choice("This place",Presets,()=>Math.Clamp(ctx.Settings.Get("Space."+footsteps.PlaceKey,0),0,5),v=>Save("Space."+footsteps.PlaceKey,v))
        .Text(()=>"Room: "+EnvironmentPreset+" | Reverb: "+(audio.RoomAvailable?"ready":"dry fallback"))
        .Button("Retry audio buses",audio.Open)
        .Text("New footsteps use precise positioning. Existing game effects retain the game's own pan.");
    ModMenu JuiceMenu()=>new ModMenu("Juicy Mix","Gentle polish and musical tails") {KeepsSound=true}
        .Toggle("Enable juicy mix",()=>juicy,v=>Save("Juicy",juicy=v))
        .Toggle("Thin the low-health warning",()=>heartFilter,v=>Save("HeartFilter",heartFilter=v))
        .Slider("Heart high-pass",100,2000,()=>heartHz,v=>Save("HeartHighPassHz",heartHz=v),100,format:v=>v+" Hz")
        .Slider("Heart warning volume",25,100,()=>heartVolume,v=>Save("HeartVolume",heartVolume=v),5,format:v=>v+"%")
        .Toggle("Menu and reward echoes",()=>cueEcho,v=>Save("CueEcho",cueEcho=v))
        .Slider("Echo amount",0,30,()=>echoVolume,v=>Save("EchoVolume",echoVolume=v),1,format:v=>v+"%")
        .Toggle("Detect soundtrack tempo",()=>autoTempo,v=>Save("AutoTempo",autoTempo=v))
        .Slider("Manual / fallback tempo",50,200,()=>manualBpm,v=>Save("ManualBpm",manualBpm=v),1,format:v=>v+" BPM")
        .Text(()=>audio.Confidence>=.52f?$"Estimated {audio.DetectedBpm:F0} BPM":$"Manual {manualBpm} BPM; awaiting a steady rhythm")
        .Toggle("Gentle soundtrack EQ",()=>musicEq,v=>Save("MusicEq",musicEq=v))
        .Slider("EQ amount",0,100,()=>tone,v=>Save("MusicTone",tone=v),5,format:v=>v+"%")
        .Slider("Soundtrack mix level",30,100,()=>musicVolume,v=>Save("MusicVolume",musicVolume=v),5,format:v=>v+"%")
        .Slider("Soundtrack pack stereo width",0,130,()=>musicWidth,v=>Save("MusicWidth",musicWidth=v),5,format:v=>v+"%")
        .Toggle("Smooth music entrances",()=>musicFades,v=>Save("MusicFades",musicFades=v))
        .Slider("Music entrance length",100,3000,()=>fadeMs,v=>Save("MusicFadeMs",fadeMs=v),100,format:v=>v+" ms")
        .Slider("Music dip under cues",0,20,()=>duck,v=>Save("CueDuck",duck=v),1,format:v=>v+"%")
        .Slider("Music dip under Moonlit voices",0,40,()=>dialogueDuck,v=>Save("DialogueDuck",dialogueDuck=v),2,format:v=>v+"%")
        .Slider("Music dip under impacts",0,25,()=>impactDuck,v=>Save("ImpactDuck",impactDuck=v),1,format:v=>v+"%")
        .Submenu("Moonlit dialogue and voices",()=>Game.Mods.TryCall("MoonlitVoices","DialogueMenu",out ModMenu menu)?menu:new ModMenu("Moonlit Voices").Text("Install Moonlit Voices 1.12 for these controls."))
        .Text(()=>$"Music: {audio.MusicAvailable} | Echo: {audio.EchoAvailable} | Heart: {audio.HeartAvailable}")
        .Button("Retry audio buses",audio.Open)
        .Text("Existing soundtrack crossfade choices stay in charge. Original cues are immediate; tempo shapes only tails and recovery.");
}
