using System.Text.Json;
using Triforge.Api;

namespace TriForgeSpatial;

public sealed class SurfaceRule
{
    public string Place {get;set;}=""; public int X {get;set;} public int Y {get;set;}
    public int Width {get;set;} public int Height {get;set;} public int Floor {get;set;}=-1;
    public string Surface {get;set;}="Grass";
}

public sealed class Footsteps
{
    readonly ModContext ctx; readonly FoleyMixer mixer;
    readonly Dictionary<Surface,PcmClip[]> clips=new(); readonly StepCadence player=new();
    sealed class Tracked { public readonly StepCadence Cadence=new();public int Seen; }
    readonly Dictionary<Sprite,Tracked> enemies=new(); readonly List<Sprite> expired=new();
    readonly List<SurfaceRule> rules=new(); readonly Dictionary<int,Surface> customCreatures=new();
    readonly int[] lastVariant=Enumerable.Repeat(-1,12).ToArray();readonly Random random=new(38917);
    bool playerOn,enemyOn;int playerVolume,enemyVolume,radius,terrainOverride;string lastPlace="";
    public long PlayerSteps {get;private set;} public long EnemySteps {get;private set;}
    public string LastSurface {get;private set;}="None"; public string LastCreature {get;private set;}="None";
    public int AvailableClips=>clips.Values.Sum(v=>v.Length);
    public bool PlayerEnabled=>playerOn; public bool EnemyEnabled=>enemyOn;
    public Footsteps(ModContext context,FoleyMixer output)
    {
        ctx=context;mixer=output;playerOn=ctx.Settings.Get("PlayerFootsteps",true);enemyOn=ctx.Settings.Get("EnemyFootsteps",true);
        playerVolume=Math.Clamp(ctx.Settings.Get("FootstepVolume",42),0,100);enemyVolume=Math.Clamp(ctx.Settings.Get("EnemyFootstepVolume",28),0,100);
        radius=Math.Clamp(ctx.Settings.Get("FootstepRadius",240),64,480);terrainOverride=Math.Clamp(ctx.Settings.Get("FootstepTerrain",0),0,8);
        foreach(Surface s in Enum.GetValues<Surface>()) {
            var loaded=new List<PcmClip>();for(int i=1;i<=4;i++){string path=ctx.PathOf($"Content/Footsteps/{s.ToString().ToLowerInvariant()}-{i}.wav");try{loaded.Add(PcmClip.Read(path));}catch(Exception e){ctx.LogWarning("Footstep sample unavailable: "+Path.GetFileName(path)+": "+e.Message);}}
            if(loaded.Count>0)clips[s]=loaded.ToArray();
        }
        string rulePath=ctx.PathOf("surfaces.json");
        if(File.Exists(rulePath))try{var found=JsonSerializer.Deserialize<List<SurfaceRule>>(File.ReadAllText(rulePath),new JsonSerializerOptions{PropertyNameCaseInsensitive=true});if(found!=null)rules.AddRange(found.Where(ValidRule));}catch(Exception e){ctx.LogWarning("Surface overrides ignored: "+e.Message);}
        ctx.Log($"Footsteps ready: {AvailableClips} licensed one-shots; grounded movement only.");
    }
    static bool ValidRule(SurfaceRule r)=>r!=null&&!string.IsNullOrEmpty(r.Place)&&r.Width>0&&r.Height>0&&Enum.TryParse<Surface>(r.Surface,true,out var s)&&Enum.IsDefined(s);
    public string PlaceKey=>Game.World.LoadedRoom is {} room?"Room."+(int)room:Game.World.ModWorld is {} world?"World."+world.Id:"Area."+(int)(Game.World.Overworld.CurrentArea??0);
    public void Reset(){player.Reset();enemies.Clear();mixer.Reset();lastPlace="";}
    public bool RegisterSurface(string place,int x,int y,int width,int height,int floor,string surface)
    {var r=new SurfaceRule{Place=place,X=x,Y=y,Width=width,Height=height,Floor=floor,Surface=surface};if(!ValidRule(r)||rules.Count>=512)return false;rules.Add(r);return true;}
    public bool RegisterCreature(int sprite,string surface)
    {if(sprite<0||sprite>242||!Enum.TryParse<Surface>(surface,true,out var s)||!Enum.IsDefined(s))return false;customCreatures[sprite]=s;return true;}
    public Surface SurfaceAt(int x,int y,int floor)
    {
        if(terrainOverride>0)return (Surface)(terrainOverride-1);
        string place=PlaceKey;
        for(int i=rules.Count-1;i>=0;i--){var r=rules[i];if(r.Place==place&&(r.Floor<0||r.Floor==floor)&&x>=r.X&&y>=r.Y&&(long)x<r.X+(long)r.Width&&(long)y<r.Y+(long)r.Height)return Enum.Parse<Surface>(r.Surface,true);}
        var behavior=Game.World.Tiles.BehaviorAt(x,y,floor);
        if(behavior==TileBehavior.ShallowWater)return Surface.Water;
        if(behavior==TileBehavior.ThickGrass)return Surface.Grass;
        if(behavior==TileBehavior.Ice)return Surface.Ice;
        string name=Game.World.LoadedRoom is {} room?Game.World.Rooms[room].Name:Game.World.ModWorld?.Name??Game.World.Overworld.CurrentArea?.ToString()??"";
        name=name.ToLowerInvariant();
        if(Game.World.IsIndoors || Game.World.ModWorld is {IsOutdoors:false}) {
            if(name.Contains("cave")||name.Contains("grotto")||name.Contains("tunnel"))return Surface.Gravel;
            if(name.Contains("house")||name.Contains("shop")||name.Contains("tavern")||name.Contains("inn")||name.Contains("library")||name.Contains("cabin"))return Surface.Wood;
            return Surface.Stone;
        }
        int tile=Game.World.Overworld.TileAt(x,y);
        if(tile==(int)OverworldTile.Grass)return Surface.Grass;
        if(tile==(int)OverworldTile.Path)return Surface.Stone;
        if(name.Contains("desert")||name.Contains("dune"))return Surface.Sand;
        if(name.Contains("mountain"))return Surface.Gravel;
        if(name.Contains("snow")||name.Contains("ice"))return Surface.Ice;
        return Surface.Dirt;
    }
    public static Surface? CreatureMaterial(SpriteId id)=>id switch {
        SpriteId.Buzzblob or SpriteId.Sluggula or SpriteId.Popo or SpriteId.Popo2 or SpriteId.Octorok or SpriteId.OctorokFourWay=>Surface.Slime,
        >=SpriteId.BlueSwordSoldier and <=SpriteId.GreenKnifeSoldier=>Surface.Armor,
        SpriteId.BallAndChainTrooper or SpriteId.CannonTrooper=>Surface.Armor,
        SpriteId.GreenStalfos or SpriteId.YellowStalfos or SpriteId.Stalfos or SpriteId.StalfosKnight=>Surface.Bone,
        SpriteId.MiniHelmasaur or SpriteId.HardhatBeetle or SpriteId.Crab or SpriteId.Rat or SpriteId.BlueZazak or SpriteId.RedZazak or SpriteId.Tektite=>Surface.Claw,
        SpriteId.ArmosStatue or SpriteId.ArmosKnight or SpriteId.Deadrock=>Surface.Stone,
        SpriteId.Hinox or SpriteId.Moblin or SpriteId.Gibdo or SpriteId.Lynel or SpriteId.WalkingZora=>Surface.Dirt,
        _=>null
    };
    public void Tick(int frame,AudioFrame state,bool customBus)
    {
        string place=PlaceKey;if(place!=lastPlace){Reset();lastPlace=place;}
        if(!state.Mix.Enabled||!state.Playing||!state.EffectsOn){player.Reset();enemies.Clear();return;}
        var link=Game.Link;
        bool grounded=link.IsAlive && link.Z==0 && !link.IsCapeOn && link.CurrentMove==null && link.State==LinkState.Ground && !link.IsDashing && link.StunFrames==0;
        var under=Game.World.Tiles.BehaviorAt(link.X+8,link.Y+16,link.Floor);
        grounded&=under!=TileBehavior.DeepWater&&under!=TileBehavior.Pit;
        if(player.Advance(frame,link.X,link.Y,grounded,link.IsWalking||link.IsDashing,link.IsDashing?32:24,9)&&playerOn) {
            var surface=SurfaceAt(link.X+8,link.Y+16,link.Floor);LastSurface=surface.ToString();
            if(Play(surface,link.X,link.Y,playerVolume/100f,true,state,customBus))PlayerSteps++;
        }
        int emitted=0;
        foreach(var sprite in Game.Actors.Sprites) {
            Surface? material=customCreatures.TryGetValue((int)sprite.GameType,out var registered)?registered:CreatureMaterial(sprite.GameType);
            // Unknown mod actors do not inherit a borrowed native body's foley without explicit opt-in.
            if(material==null || sprite.ModType!=null && !customCreatures.ContainsKey((int)sprite.GameType))continue;
            if(!enemies.TryGetValue(sprite,out var tracked)){tracked=new();enemies[sprite]=tracked;}tracked.Seen=frame;
            int dx=Acoustics.NativeDelta(sprite.X,link.X),dy=Acoustics.NativeDelta(sprite.Y,link.Y);
            bool valid=enemyOn&&sprite.IsActive&&!sprite.IsHit&&!sprite.IsFrozen&&!sprite.IsOffScreen&&sprite.Z==0&&sprite.Floor==link.Floor&&dx*dx+dy*dy<=radius*radius;
            var ground=Game.World.Tiles.BehaviorAt(sprite.X+8,sprite.Y+12,sprite.Floor);valid&=ground!=TileBehavior.DeepWater&&ground!=TileBehavior.Pit;
            if(!tracked.Cadence.Advance(frame,sprite.X,sprite.Y,valid,true,material==Surface.Slime?18:26,material==Surface.Slime?20:12)||emitted>=2)continue;
            var surface=material.Value==Surface.Dirt?SurfaceAt(sprite.X+8,sprite.Y+12,sprite.Floor):material.Value;
            if(ground==TileBehavior.ShallowWater&&material!=Surface.Slime)surface=Surface.Water;
            // A soft outer fade prevents a distant enemy popping in at the hearing boundary.
            float fade=Math.Clamp((radius-MathF.Sqrt(dx*dx+dy*dy))/48,0,1);
            if(Play(surface,sprite.X,sprite.Y,enemyVolume/100f*fade,false,state,customBus)){EnemySteps++;emitted++;LastCreature=sprite.GameType+": "+surface;}
        }
        expired.Clear();foreach(var p in enemies)if(frame-p.Value.Seen>2||!p.Key.Exists)expired.Add(p.Key);foreach(var p in expired)enemies.Remove(p);
    }
    bool Play(Surface surface,int x,int y,float level,bool isPlayer,AudioFrame state,bool customBus)
    {
        if(!clips.TryGetValue(surface,out var list)||level<=0)return false;
        int index=random.Next(list.Length);if(index==lastVariant[(int)surface])index=(index+1)%list.Length;lastVariant[(int)surface]=index;
        var clip=list[index];level*=.94f+(float)random.NextDouble()*.12f;
        if(customBus)return mixer.Enqueue(clip,x,y,level,isPlayer);
        var (pan,gain)=Acoustics.Position(Acoustics.NativeDelta(x,state.X),Acoustics.NativeDelta(y,state.Y),state.Mix);
        return Game.Sound.PlayEffectAt(clip.File,isPlayer?0:pan,Math.Clamp(level*(isPlayer?1:gain),0,1));
    }
    public ModMenu Menu()=>new ModMenu("Footsteps","Terrain underfoot; creatures with character")
        .Toggle("Link footsteps",()=>playerOn,v=>{playerOn=v;ctx.Settings.Set("PlayerFootsteps",v);})
        .Slider("Link step volume",0,100,()=>playerVolume,v=>{playerVolume=v;ctx.Settings.Set("FootstepVolume",v);},5,format:v=>v+"%")
        .Toggle("Enemy footsteps",()=>enemyOn,v=>{enemyOn=v;ctx.Settings.Set("EnemyFootsteps",v);})
        .Slider("Enemy step volume",0,100,()=>enemyVolume,v=>{enemyVolume=v;ctx.Settings.Set("EnemyFootstepVolume",v);},5,format:v=>v+"%")
        .Slider("Enemy hearing distance",64,480,()=>radius,v=>{radius=v;ctx.Settings.Set("FootstepRadius",v);},16,format:v=>v+" px")
        .Choice("Terrain",new[]{"Automatic","Grass","Dirt","Stone","Wood","Sand","Water","Ice","Gravel"},()=>terrainOverride,v=>{terrainOverride=v;ctx.Settings.Set("FootstepTerrain",v);})
        .Text(()=>"Underfoot: "+LastSurface+" | Creature: "+LastCreature)
        .Text("Ambiguous/custom floors can be mapped in surfaces.json. Flying, idle and offscreen creatures stay quiet.");
}
