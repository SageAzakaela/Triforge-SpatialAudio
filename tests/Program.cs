using TriForgeSpatial;
using Triforge.Api;

int checks=0;
void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);checks++;}
var cadence=new StepCadence();int steps=0;
for(int f=0;f<120;f++)if(cadence.Advance(f,f*2,0,true,true,24,9))steps++;
Check(steps is >=8 and <=10,"distance-driven walking cadence");
int idle=0;for(int f=120;f<240;f++)if(cadence.Advance(f,238,0,true,true,24,9))idle++;
Check(idle==0,"holding into a wall and idling are silent");
for(int f=240;f<300;f++)if(cadence.Advance(f,f*2,0,false,true,24,9))idle++;
Check(idle==0,"airborne travel makes no footsteps");
Check(!cadence.Advance(300,2000,0,true,true,24,9),"teleport makes no step");
Check(!cadence.Advance(301,2002,0,true,true,24,9),"teleport does not carry old distance into cadence");
Check(Footsteps.CreatureMaterial(SpriteId.Keese)==null&&Footsteps.CreatureMaterial(SpriteId.Poe)==null,"flying creatures and ghosts have no walking foley");
Check(Footsteps.CreatureMaterial(SpriteId.Buzzblob)==Surface.Slime&&Footsteps.CreatureMaterial(SpriteId.GreenSwordSoldier)==Surface.Armor&&Footsteps.CreatureMaterial(SpriteId.Stalfos)==Surface.Bone,"creature material mapping");
Check(Acoustics.NativeDelta(65514,128)==-150,"coordinate wrap maintains direction");
var settings=new MixSettings(true,true,true,.85f,48,480,.12f,.25f,.8f,.06f,.65f,.35f);
Check(Acoustics.Position(-150,0,settings).Pan<0&&Acoustics.Position(150,0,settings).Pan>0,"stereo position follows emitter side");
Check(Acoustics.Position(0,48,settings).Gain>Acoustics.Position(0,400,settings).Gain,"vertical distance attenuates");
var sample=new PcmClip(Enumerable.Repeat(.4f,22050).ToArray(),22050,"test");
AudioFrame frame=new(0,0,SpaceKind.Outdoors,settings,new JuiceSettings(),true,true,true,false,false,2,0,0,0);
(double Left,double Right) Render(int x,int y){var mixer=new FoleyMixer();mixer.Enqueue(sample,x,y,.5f,false);var b=new float[2048];mixer.Render(b,48000,frame);double l=0,r=0;for(int i=0;i<b.Length;i+=2){l+=b[i]*b[i];r+=b[i+1]*b[i+1];}return(l,r);}
var right=Render(180,0);var left=Render(-180,0);var distant=Render(400,0);
Check(right.Right>right.Left*2&&left.Left>left.Right*2,"rendered footstep energy pans both ways");
Check(distant.Left+distant.Right<right.Left+right.Right,"rendered distant steps are quieter");
var muted=new FoleyMixer();var buffer=new float[1024];muted.Enqueue(sample,0,0,1,true);muted.Render(buffer,48000,frame with{EffectsOn=false});Check(buffer.All(v=>v==0),"effect mute silences custom footstep mixer");
muted.Enqueue(sample,0,0,1,true);muted.Reset();muted.Render(buffer,48000,frame);Check(buffer.All(v=>v==0),"reset discards pending old-room sounds");
for(int i=0;i<100;i++)muted.Enqueue(sample,0,0,1,true);muted.Render(buffer,48000,frame);Check(buffer.All(float.IsFinite)&&buffer.Max(Math.Abs)<=.651f&&muted.Dropped>0,"crowd is bounded with shared peak guard");
double Tail(SpaceKind space){var reverb=new RoomReverb();var x=new float[1024];var y=new float[1024];for(int i=0;i<400;i++)reverb.Process(x,y,48000,space,settings);x[0]=x[1]=1;double energy=0;for(int i=0;i<150;i++){reverb.Process(x,y,48000,space,settings);Array.Clear(x);if(i>20)energy+=y.Sum(v=>(double)v*v);CheckFinite(y);}return energy;}
void CheckFinite(float[] x){if(!x.All(float.IsFinite))throw new Exception("nonfinite reverb");}
double dry=Tail(SpaceKind.Outdoors),cave=Tail(SpaceKind.Cave),palace=Tail(SpaceKind.Palace);
Check(dry==0&&cave>0&&palace>cave,"outdoors dry, cave and palace decay distinct");
var heart=new HeartFilter();double lowEnergy=0,highEnergy=0;float a=ToneFilter.Alpha(700,48000);
for(int i=0;i<48000;i++){float y=heart.Process(MathF.Sin(2*MathF.PI*100*i/48000),a);if(i>2400)lowEnergy+=y*y;}
heart=default;for(int i=0;i<48000;i++){float y=heart.Process(MathF.Sin(2*MathF.PI*3000*i/48000),a);if(i>2400)highEnergy+=y*y;}
Check(highEnergy>lowEnergy*100,"heart high-pass removes low energy");
Check(!PublicAudio.EchoKey(0x12b)&&!PublicAudio.EchoKey(0x20c)&&PublicAudio.EchoKey(0x220),"heart and text excluded from UI echoes");
Check(!PublicAudio.LoopTrack(15)&&PublicAudio.LoopTrack(18),"music entrances exempt short fanfares");
var env=new MusicEnvelope();var s=new JuiceSettings(DialogueActive:true);float gain=1;for(int i=0;i<48000;i++)gain=env.Next(s,48000,0,0,false,120);Check(gain<.8f&&gain>.65f,"Moonlit voice lease dips music");
string assets=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../Package/Content/Footsteps"));
if(Directory.Exists(assets)){var files=Directory.GetFiles(assets,"*.wav");Check(files.Length==48,"all 48 packaged samples exist");foreach(var file in files){var clip=PcmClip.Read(file);Check(clip.Samples.Length>0&&clip.Samples.All(float.IsFinite)&&clip.Samples.Max(Math.Abs)<=.501f,"valid bounded PCM "+Path.GetFileName(file));}}
MusicEntranceTests.Run(Check);
Console.WriteLine($"PASS {checks} checks");
