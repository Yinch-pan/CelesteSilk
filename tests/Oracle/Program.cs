using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Celeste;
using CelesteSilk.Movement;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Monocle;

CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
string referenceRoot=args.Length>0?Path.GetFullPath(args[0]):Environment.GetEnvironmentVariable("CELESTE_REFERENCE_ROOT")??throw new ArgumentException("Supply reference root as the first argument");
string resultRoot=args.Length>1?Path.GetFullPath(args[1]):Path.GetFullPath("oracle-results");
Directory.CreateDirectory(resultRoot);
Directory.SetCurrentDirectory(resultRoot);
Environment.SetEnvironmentVariable("FNA_PLATFORM_BACKEND","SDL2");
Environment.SetEnvironmentVariable("FNA3D_FORCE_DRIVER","D3D11");
Settings.Initialize();
Settings.Instance.Fullscreen=false;
Settings.Instance.VSync=false;
LabKeyBindings.Apply();
Settings.Instance.DemoDash.Keyboard.Clear();
Settings.Instance.DemoDash.Keyboard.Add(Keys.M);
LabLauncher.UseDesktopWorld=true;
using(var game=new ReferenceReplay(resultRoot,args.Length>2?args[2]:null))
{
    game.Content.RootDirectory=Path.Combine(referenceRoot,"Content");
    game.Run();
    Environment.ExitCode=game.Passed?0:1;
}
RunThread.WaitAll();
Audio.Unload();

sealed class ReferenceReplay:Celeste.Celeste
{
    readonly string output;
    readonly Stopwatch lifetime=Stopwatch.StartNew();
    readonly List<object> reports=new();
    readonly string[] cases={"run","opposed-keys","tap-jump","held-jump","horizontal-dash","diagonal-dash","ground-down-dash","air-down-dash","ground-down-left-dash","hyper","extended","reverse-hyper","demo-dash","aim-during-freeze","wall-climb","wall-jump","wallbounce","wall-climb-jump","wall-boost",
        "super","extended-super","reverse-super","demohyper","reverse-demohyper","air-demo","crouch-release","crouch-jump","fast-fall","ultra","wavedash","wall-neutral","wall-stamina","wall-hop","coyote","ceiling-correction","duck-tunnel","wall-cornerboost","ultra-bunny",
        "reverse-wave","extended-demo","reverse-extended","chain-super","chain-hyper","buffered-super","buffered-jump","turn-back","wall-late-bounce","wall-slide","wall-climb-down","wall-away","wall-retention","wall-grip-bounce","aim-release","down-up","up-dash","duck-super","horizontal-cancel","diagonal-cancel","wall-instant-bounce","chain-dash-buffer","demo-cancel","wall-skid","reverse-instant","dash-end-jump","up-cancel","angled-cancel","wall-first-bounce","dash-buffer-1","dash-buffer-2","dash-buffer-0","wall-grace-bounce"};
    Level level;
    Player original;
    Glider jelly;
    PixelPlayer port;
    TestWorld geometry;
    StreamWriter trace;
    KeyboardState previous;
    PlayerInput input;
    readonly KeyboardAxis horizontal=new KeyboardAxis();
    int scenario=-1,frame;
    float maxPositionError,maxVelocityError;
    int differingFrames,firstDifference;
    bool complete;
    bool anyMismatch;
    public bool Passed => complete&&!anyMismatch;
    public ReferenceReplay(string output,string selected=null)
    {
        this.output=output;
        if(selected=="jelly") { cases=JellyCases.Names; return; }
        if(selected!=null) { cases=cases.Where(c=>selected.Split(',').Contains(c)).ToArray(); if(cases.Length==0) throw new ArgumentException("Unknown case"); }
    }
    protected override void Initialize()
    {
        base.Initialize();
        // Monocle normally scans the entry assembly. This harness is a separate
        // assembly, so register the reference game's own tracked types explicitly.
        var types=typeof(Player).Assembly.GetTypes();
        foreach(var type in types)
        {
            var attribute=type.GetCustomAttributes(typeof(Tracked),false).FirstOrDefault() as Tracked;
            if(attribute==null) continue;
            bool entity=typeof(Entity).IsAssignableFrom(type);
            var stored=entity?Tracker.StoredEntityTypes:Tracker.StoredComponentTypes;
            var tracked=entity?Tracker.TrackedEntityTypes:Tracker.TrackedComponentTypes;
            stored.Add(type);
            foreach(var concrete in types.Where(t=>!t.IsAbstract&&(t==type||attribute.Inherited&&t.IsSubclassOf(type))))
            {
                if(!tracked.TryGetValue(concrete,out var list)) tracked[concrete]=list=new List<Type>();
                if(!list.Contains(type)) list.Add(type);
            }
        }
        Engine.Scene=new LabGameLoader();
        var inputHook=typeof(MInput).GetField("PreVirtualInputUpdate",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
        if(inputHook==null) throw new MissingFieldException("Reference input hook is unavailable.");
        inputHook.SetValue(null,(Action)Inject);
    }
    void BeginCase()
    {
        foreach(var entity in level.Entities)
        {
            entity.Active=false;
            entity.Collidable=false;
        }
        if(original!=null) level.Remove(original);
        if(jelly!=null) { level.Remove(jelly); jelly=null; }
        level.Entities.UpdateLists();
        bool wall=cases[scenario].StartsWith("wall");
        float x=wall?176:cases[scenario].StartsWith("reverse-")?260:cases[scenario]=="ground-down-left-dash"?200:40;
        float startY=cases[scenario] is "air-down-dash" or "air-demo" or "ultra" ?70:cases[scenario]=="fast-fall"?-200:150;
        if(cases[scenario]=="wall-cornerboost") { x=160; startY=102; }
        if(cases[scenario]=="ultra-bunny") startY=70;
        string mode=cases[scenario];
        if(JellyCases.Air(mode)) startY=-60;
        original=new Player(new Vector2(x,startY),PlayerSpriteMode.Madeline);
        float floorWidth=cases[scenario]=="coyote"?80:1000;
        level.Add(new Solid(new Vector2(-320,150),floorWidth+320,80,true){AllowStaticMovers=false,EnableAssistModeChecks=false});
        if(wall) level.Add(new Solid(new Vector2(180,cases[scenario] is "wall-hop" or "wall-cornerboost"?100:-500),20,cases[scenario] is "wall-hop" or "wall-cornerboost"?50:650,true){AllowStaticMovers=false,EnableAssistModeChecks=false});
        if(cases[scenario]=="duck-tunnel") level.Add(new Solid(new Vector2(65,100),65,43,true){AllowStaticMovers=false,EnableAssistModeChecks=false});
        if(cases[scenario]=="ceiling-correction") level.Add(new Solid(new Vector2(20,105),20,10,true){AllowStaticMovers=false,EnableAssistModeChecks=false});
        if(mode.StartsWith("jelly-"))
        {
            jelly=new Glider(new Vector2(x+JellyCases.OffsetX(mode),startY-JellyCases.OffsetY(mode)),false,false);
            level.Add(jelly);
            original.Speed=new Vector2(JellyCases.VX(mode),-JellyCases.VY(mode));
        }
        level.Add(original);
        level.Entities.UpdateLists();
        original.Facing=Facings.Right;
        level.InCutscene=false;
        level.Session.LevelData.Bounds=new Rectangle(-1000,-1000,3000,3000);
        level.Camera.Position=Vector2.Zero;
        Engine.FreezeTimer=0; Engine.TimeRate=Engine.TimeRateB=1;
        port=new PixelPlayer(); port.Reset(x,-startY);
        geometry=new TestWorld(cases[scenario]);
        if(jelly!=null) JellyCases.Setup(port,mode);
        if(cases[scenario].StartsWith("ultra")) { original.Speed.X=325; port.SetVelocity(325,0); }
        frame=0; previous=default;
        horizontal.Clear();
        Input.Jump.ConsumeBuffer(); Input.Dash.ConsumeBuffer(); Input.CrouchDash.ConsumeBuffer();
        maxPositionError=maxVelocityError=0; differingFrames=0; firstDifference=-1;
        trace=new StreamWriter(Path.Combine(output,cases[scenario]+".csv"));
        trace.WriteLine("frame,x,y,vx,vy,state,dashes,stamina,portX,portY,portVx,portVy,portState,portDash,portStamina,freeze,facing,portFacing,duck,portDuck"+(jelly!=null?",held,jx,jy,jvx,jvy,portHeld":""));
    }
    void Inject()
    {
        if(scenario<0||complete) return;
        input=jelly!=null?JellyCases.Input(cases[scenario],frame):ReplayCases.Input(cases[scenario],frame);
        var keys=new List<Keys>();
        if(input.X>0) keys.Add(Keys.D); if(input.X<0) keys.Add(Keys.A);
        if(input.Y>0) keys.Add(Keys.W); if(input.Y<0) keys.Add(Keys.S);
        if(input.JumpHeld||input.JumpPressed) keys.Add(Keys.K);
        if(input.DashPressed) keys.Add(Keys.L);
        if(input.CrouchDashPressed) keys.Add(Keys.M);
        if(input.GrabHeld) keys.Add(Keys.J);
        if(cases[scenario]=="opposed-keys"&&frame>=20&&frame<40) keys.Add(Keys.A);
        input.X=horizontal.Update(keys.Contains(Keys.A),keys.Contains(Keys.D));
        var current=new KeyboardState(keys.ToArray());
        MInput.Keyboard.PreviousState=previous; MInput.Keyboard.CurrentState=current; previous=current;
    }
    protected override void Update(GameTime time)
    {
        if(lifetime.Elapsed.TotalSeconds>300) throw new TimeoutException("Reference replay exceeded 300 seconds.");
        base.Update(time);
        if(scenario<0)
        {
            if(Engine.Scene is Level live&&live.Tracker.GetEntity<Player>()!=null)
            { level=live; scenario=0; original=live.Tracker.GetEntity<Player>(); BeginCase(); }
            return;
        }
        if(complete) return;
        port.Tick(input,geometry);
        float positionError=Math.Max(Math.Abs(original.X-port.X),Math.Abs(original.Y+port.Y));
        float velocityError=Math.Max(Math.Abs(original.Speed.X-port.SpeedX),Math.Abs(original.Speed.Y+port.SpeedY));
        maxPositionError=Math.Max(maxPositionError,positionError);
        maxVelocityError=Math.Max(maxVelocityError,velocityError);
        int state=port.PickingUp?8:port.State==PlayerMotion.Climb?1:port.State==PlayerMotion.Dash?2:0;
        if(positionError>.001||velocityError>.001||original.StateMachine.State!=state||original.Dashes!=(port.HasDash?1:0)||Math.Abs(original.Stamina-port.Stamina)>.01||(int)original.Facing!=port.Facing||original.Ducking!=port.Ducking||
            (jelly!=null&&(original.Holding!=null)!=port.Jelly.Held))
        { differingFrames++; if(firstDifference<0) firstDifference=frame; }
        trace.WriteLine(string.Join(",",frame,original.X,original.Y,original.Speed.X,original.Speed.Y,original.StateMachine.State,original.Dashes,original.Stamina,port.X,-port.Y,port.SpeedX,-port.SpeedY,state,port.HasDash?1:0,port.Stamina,Engine.FreezeTimer,(int)original.Facing,port.Facing,original.Ducking,port.Ducking)+(jelly!=null?","+string.Join(",",original.Holding!=null,jelly.X,jelly.Y,jelly.Speed.X,jelly.Speed.Y,port.Jelly.Held):""));
        if(++frame<(cases[scenario]=="wall-stamina"?360:120)) return;
        trace.Dispose();
        anyMismatch|=differingFrames>0;
        reports.Add(new { scenario=cases[scenario],frames=frame,differingFrames,firstDifference,maxPositionError,maxVelocityError });
        Console.WriteLine(JsonSerializer.Serialize(reports[^1]));
        if(++scenario<cases.Length) { BeginCase(); return; }
        complete=true;
        File.WriteAllText(Path.Combine(output,"comparison.json"),JsonSerializer.Serialize(new {
            referenceAssembly=typeof(Player).Assembly.Location,
            referenceSha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(Player).Assembly.Location))),
            cases=reports
        },new JsonSerializerOptions{WriteIndented=true}));
        Exit();
    }
    protected override void RenderCore() { }
    sealed class TestWorld:IPixelWorld
    {
        readonly string mode;
        internal TestWorld(string mode) { this.mode=mode; }
        public bool Solid(float x,float y,float w,float h) =>
            x<(mode=="coyote"?80:1000)&&x+w>-320&&y<-150&&y+h>-230 ||
            mode.StartsWith("wall")&&x<200&&x+w>180&&y<(mode is "wall-hop" or "wall-cornerboost"?-100:500)&&y+h>-150 ||
            mode=="duck-tunnel"&&x<130&&x+w>65&&y<-100&&y+h>-143 ||
            mode=="ceiling-correction"&&x<40&&x+w>20&&y<-105&&y+h>-115;
        public bool OneWay(float x,float y,float w,float h,float previousBottom)=>false;
        public bool OverlapsOneWay(float x,float y,float w,float h)=>false;
        public float? DashPlatformTop(float x,float y,float w,float h)=>null;
    }
}
