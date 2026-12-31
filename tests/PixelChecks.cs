using System;
using System.Collections.Generic;
using System.Linq;
using CelesteSilk.Movement;

internal static class PixelChecks
{
    internal static void Run()
    {
        int passed=0;
        void Check(bool ok,string name)
        {
            if(!ok) throw new Exception("PIXEL: "+name);
            Console.WriteLine("PASS "+name); passed++;
        }
        var floor=new World().Box(-1000,-20,2000,20);
        var empty=new World();
        PixelPlayer Fresh(World w,float x=0,float y=0)
        {
            var p=new PixelPlayer(); p.Reset(x,y); p.Tick(default,w); return p;
        }
        void Frames(PixelPlayer p,World w,int count,PlayerInput input=default)
        { for(int i=0;i<count;i++) p.Tick(input,w); }
        void Launch(PixelPlayer p,World w,int x,int y,bool demo=false)
        {
            p.Tick(new PlayerInput{X=x,Y=y,DashPressed=!demo,CrouchDashPressed=demo},w);
            int count=0;
            while(p.SpeedX==0&&p.SpeedY==0&&p.Dashing&&count++<10)
                p.Tick(new PlayerInput{X=x,Y=y},w);
            if(count>=10) throw new Exception("Dash never launched");
        }
        var grab=new PlayerInput{GrabHeld=true};
        var pool=new World{Water=0};
        var swimmer=Fresh(pool);
        swimmer.Swimming=true;
        Frames(swimmer,pool,15,new PlayerInput{X=1});
        Check(swimmer.SpeedX==80&&swimmer.Y==0&&swimmer.HasDash,"Surface swimming accelerates to 80 and refills");
        swimmer.Tick(new PlayerInput{JumpPressed=true,JumpHeld=true},pool);
        Check(swimmer.SpeedY==105&&!swimmer.Swimming,"Surface jump leaves swimming with normal impulse");
        var wetDash=Fresh(pool);
        wetDash.Swimming=true;
        wetDash.Tick(new PlayerInput{DashPressed=true,Y=1},pool);
        for(int i=0;i<8&&wetDash.SpeedY==0;i++) wetDash.Tick(new PlayerInput{Y=1},pool);
        Check(wetDash.SpeedY==180&&wetDash.Dashes==0&&!wetDash.Swimming,"Dash out of water uses 75 percent launch speed");
        Frames(wetDash,pool,20);
        Check(wetDash.Y>30&&wetDash.Dashes==0,"Dash clears water without a midair refill");
        var deliverySwim=Fresh(pool);
        deliverySwim.Swimming=true;
        deliverySwim.SetDelivery(true);
        deliverySwim.Tick(new PlayerInput{DashPressed=true,GrabHeld=true},pool);
        Check(deliverySwim.Theo.Held&&!deliverySwim.Dashing,"No dash while carrying in water");
        deliverySwim.Tick(new PlayerInput{X=1},pool);
        Frames(deliverySwim,pool,100);
        Check(!deliverySwim.Theo.Held&&deliverySwim.Theo.SpeedY==0&&deliverySwim.Theo.Y==0,"Thrown cargo floats at water level");
        for(int i=0;i<125&&!deliverySwim.Theo.Held;i++) deliverySwim.Tick(new PlayerInput{X=1,GrabHeld=true},pool);
        Check(deliverySwim.Theo.Held,"Catch a floating parcel while swimming");
        var cargo=Fresh(floor);
        cargo.SetDelivery(true);
        var theo=cargo.Theo;
        Frames(cargo,floor,30,new PlayerInput{X=1,DashPressed=true,SummonPressed=true});
        Check(theo.Held&&cargo.SpeedX==70&&cargo.Dashes==1&&!cargo.Gliding,"Rasher starts held without a spurious throw");
        cargo.Tick(grab,floor);
        cargo.Tick(new PlayerInput{X=1},floor);
        Check(!theo.Held&&theo.SpeedX==200&&theo.SpeedY==80&&cargo.SpeedX<30,"Forward throw and recoil");
        Frames(cargo,floor,105);
        Check(theo.SpeedY==0&&theo.Y<1&&theo.X>cargo.X+30,$"Crystal arcs and settles x={theo.X} y={theo.Y} vy={theo.SpeedY}");
        int chase=0;
        while(!theo.Held&&chase++<100) cargo.Tick(new PlayerInput{GrabHeld=true,X=1},floor);
        Check(theo.Held&&cargo.PickingUp,"Running grab without the cloak ability");
        Frames(cargo,floor,21,grab);
        Check(!cargo.PickingUp&&!cargo.Gliding&&theo.Held,"Theo has no glider boost");
        cargo.Tick(new PlayerInput{Y=-1},floor);
        Check(!theo.Held&&theo.SpeedX==0&&theo.SpeedY==0,"Down release drops gently");
        Frames(cargo,floor,5,grab);
        Check(!theo.Held,"Grab lockout prevents instant recapture");
        cargo.Tick(grab,floor);
        Check(theo.Held&&cargo.PickingUp,"Grab becomes available on the sixth tick");
        cargo.SetDelivery(false);
        Check(!theo.Active&&!cargo.PickingUp,"Delivery ending during lift releases player");
        cargo.Tick(new PlayerInput{DashPressed=true},floor);
        Check(cargo.Dashing,"Hand-in restores dash");
        var wallRoom=new World().Box(-100,-20,200,20).Box(16,0,1,100);
        var toss=Fresh(wallRoom);
        toss.SetDelivery(true);
        toss.Tick(grab,wallRoom);
        toss.Tick(default,wallRoom);
        bool wallSound=false;
        for(int i=0;i<4;i++)
        {
            toss.Tick(default,wallRoom);
            wallSound|=toss.Theo.Sound==SummitTheo.Cue.Wall;
        }
        Check(wallSound,"Theo wall impact sound fires on rebound");
        Check(toss.Theo.X<=12&&toss.Theo.SpeedX<0,"A thin wall reflects the crystal");
        foreach(bool gentle in new[]{false,true})
        {
            var delivery=Fresh(floor);
            delivery.SetDelivery(true);
            delivery.Tick(grab,floor);
            delivery.Tick(new PlayerInput{Y=gentle?-1:0},floor);
            var landing=SummitTheo.Cue.None;
            for(int i=0;i<90&&landing==SummitTheo.Cue.None;i++)
            {
                delivery.Tick(default,floor);
                landing=delivery.Theo.Sound;
            }
            Check(landing==(gentle?SummitTheo.Cue.SoftFloor:SummitTheo.Cue.Floor),
                gentle?"Theo soft placement sound":"Theo hard landing sound");
            Check(!delivery.Theo.HardFall,"Same-level throws and drops never cost durability");
        }
        var falling=Fresh(floor,0,70);
        falling.SetDelivery(true);
        falling.DropOnDamage(floor);
        Check(!falling.Theo.Held&&falling.Theo.SpeedX<0,"A hit knocks the parcel off behind the carrier");
        int hardFalls=0;
        for(int i=0;i<130;i++)
        {
            falling.Tick(default,floor);
            if(falling.Theo.HardFall) hardFalls++;
        }
        Check(hardFalls==1,"High fall counts once across bounces");
        var interrupted=Fresh(floor);
        interrupted.SetDelivery(true);
        interrupted.Tick(grab,floor);
        interrupted.Tick(new PlayerInput{Y=-1},floor);
        Frames(interrupted,floor,6,grab);
        Check(interrupted.PickingUp,"Test grab is in progress");
        interrupted.DropOnDamage(floor);
        Frames(interrupted,floor,8,grab);
        Check(!interrupted.PickingUp&&!interrupted.Theo.Held,"A hit interrupts pickup without instant recapture");
        var divide=new World().Box(5,-10,1,40);
        var blocked=Fresh(floor);
        blocked.SetDelivery(true);
        blocked.Theo.Held=false;
        blocked.Theo.X=10; blocked.Theo.Y=0;
        Check(!blocked.Theo.Catch(blocked,divide),"Cannot grab through a thin wall");
        var air=new PixelPlayer(2.1f);
        air.Reset(0,120,90,60);
        air.SetDelivery(true);
        air.Tick(grab,empty);
        air.Tick(new PlayerInput{X=1,DashPressed=true},empty);
        for(int i=0;i<18&&!air.Theo.Held;i++)
            air.Tick(new PlayerInput{GrabHeld=true,X=1},empty);
        Check(air.PickingUp&&air.Theo.Held&&!air.Dashing&&air.Dashes==0,
            "Air dash catch cancels the dash without refunding it");
        Frames(air,empty,13,grab);
        Check(!air.Gliding&&air.SpeedX>180&&air.SpeedY<0,"Air catch preserves horizontal momentum but cannot glide");
        var lowRoom=new World().Box(-100,-20,200,20).Box(-25,12,50,1);
        var low=Fresh(lowRoom);
        low.SetDelivery(true);
        low.Tick(grab,lowRoom);
        low.Tick(default,lowRoom);
        Check(low.Theo.Y<=2,"Throw starts below a low ceiling");
        var heart=Fresh(empty);
        heart.SetDashCapacity(2);
        Launch(heart,empty,1,0);
        float dashVelocity=heart.SpeedX;
        heart.HeartContact(-1,0,true);
        Check(heart.HitStop&&heart.Dashes==1&&heart.Dashing&&heart.SpeedX==dashVelocity,
              "Summit heart keeps the dash and its charge cost");
        heart.Tick(default,empty);
        Check(!heart.HitStop,"Summit heart freeze clears on resume");
        heart.HeartContact(-1,0,false);
        Check(!heart.Dashing&&!heart.HitStop&&heart.SpeedX==-330&&heart.SpeedY==44&&heart.Stamina==110&&heart.Dashes==2,
              "Summit heart side contact restores charges and bumps away");
        heart.HeartContact(0,-1,false);
        Check(heart.SpeedX==-100&&heart.SpeedY==-220,"Heart underside points down, away from facing");
        heart.HeartContact(.01f,1,false);
        Check(heart.SpeedX==100&&heart.SpeedY>219,"Near vertical heart contact has minimum lateral speed");
        heart.SetDashCapacity(0);
        heart.HeartContact(0,0,false);
        Check(heart.Dashes==0&&heart.SpeedX==-100&&heart.SpeedY==44,"Centred bump preserves ability gates");
        var p=Fresh(floor);
        Frames(p,floor,60,new PlayerInput{X=1});
        Check(p.SpeedX==90&&p.Y==0,"Pixel run reaches 90 and remains on floor");
        Frames(p,floor,10);
        Check(p.SpeedX==0,"Pixel run releases to rest");
        float Apex(bool held,float scale=1)
        {
            var a=Fresh(floor); a.HeldJumpScale=scale; a.Tick(new PlayerInput{JumpPressed=true,JumpHeld=true},floor);
            float top=a.Y;
            for(int i=0;i<90;i++) { a.Tick(new PlayerInput{JumpHeld=held},floor); top=Math.Max(top,a.Y); }
            return top;
        }
        Check(Apex(true)>Apex(false)*1.5,"Pixel variable jump distinguishes tap and hold");
        Check(Apex(false,1.25f)==Apex(false),"Tuned single-frame jump preserves tap");
        float tuned=Apex(true,1.25f);
        Check(tuned>=34&&tuned<=37,"Summit tuned jump height "+tuned);
        foreach(string mode in new[]{"hyper","wavedash","reverse-wave","demohyper","super","wallbounce"})
        {
            var level=new ReplayWorld(mode);
            var a=new PixelPlayer{HeldJumpScale=1.25f,ClimbScale=1.6f};
            a.Reset(mode=="wallbounce"?176:mode=="reverse-wave"?260:40,-150);
            int tick=mode.EndsWith("wave")||mode=="wavedash"?25:17;
            for(int i=0;i<=tick;i++) a.Tick(ReplayCases.Input(mode,i),level);
            bool match=mode=="wallbounce"?a.Action=="wallbounce"&&a.SpeedY==160:
                mode=="super"?a.Action=="super"&&a.SpeedY==105:
                a.Action=="hyper"&&a.SpeedY==52.5f&&a.SpeedX==(mode=="reverse-wave"?-325:325);
            Check(match&&(tick!=25||a.HasDash),"Summit tuned "+mode+" timing "+a.Action);
        }
        p=Fresh(floor); p.Relocate(0,3); Frames(p,empty,3);
        p.Tick(new PlayerInput{JumpPressed=true},empty);
        Check(p.Jumped,"Pixel coyote jump");
        p=Fresh(empty,0,4); p.SetVelocity(0,-60);
        p.Tick(new PlayerInput{JumpPressed=true},floor);
        Frames(p,floor,5,new PlayerInput{JumpHeld=true});
        Check(p.SpeedY>0&&p.Y>4,"Pixel buffered landing jump");
        p=Fresh(empty,0,100); float initialX=p.X,initialY=p.Y;
        p.Tick(new PlayerInput{X=1,DashPressed=true},empty);
        Check(p.Frozen&&p.X==initialX&&p.Y==initialY,"Dash starts with motion freeze");
        Check(p.ContactX==0&&p.ContactY==0,"No environment hit during dash aim");
        foreach(int side in new[]{-1,1})
        {
            var block=new World().Box(side==1?5:-15,-80,10,200);
            var stopped=Fresh(block,0,30);
            Frames(stopped,block,5,new PlayerInput{X=side,DashPressed=true});
            Check(stopped.ContactX==side&&stopped.ContactY==0&&stopped.SpeedX==0&&!stopped.CanStrike,
                "Solid stops combat but preserves the incoming needle direction "+side);
            stopped.Tick(default,block);
            Check(stopped.ContactX==0&&stopped.ContactY==0,"Stopped strike cannot repeat on wall "+side);
        }
        Frames(p,empty,3,new PlayerInput{X=1});
        Check(!p.Frozen,"Dash freeze is three 60 Hz ticks");
        p.Tick(new PlayerInput{X=1,Y=1},empty);
        Check(Math.Abs(Math.Sqrt(p.SpeedX*p.SpeedX+p.SpeedY*p.SpeedY)-240)<.001,"Dash aim selected after freeze and diagonal normalized");
        Check(!p.HasDash,"Pixel dash consumes charge");
        Frames(p,empty,30);
        p.Tick(new PlayerInput{DashPressed=true},empty);
        Check(!p.DashStarted,"Pixel second air dash rejected");
        p=Fresh(floor); Launch(p,floor,1,0);
        p.Tick(new PlayerInput{X=1,JumpPressed=true,JumpHeld=true},floor);
        Check(p.Action=="super"&&p.SpeedX==260&&p.SpeedY==105,"Super exits dash with 260/105 velocity");
        Check(!p.HasDash,"Early super does not refill");
        p=Fresh(floor); Launch(p,floor,1,-1);
        p.Tick(new PlayerInput{X=1,JumpPressed=true,JumpHeld=true},floor);
        Check(p.Action=="hyper"&&p.SpeedX==325&&p.SpeedY==52.5f&&!p.Ducking,"Hyper exits crouch slide at 325/52.5");
        p=Fresh(floor); Launch(p,floor,1,-1);
        Frames(p,floor,7,new PlayerInput{X=1,Y=-1});
        p.Tick(new PlayerInput{X=1,JumpPressed=true,JumpHeld=true},floor);
        Check(p.Action=="hyper"&&p.HasDash,"Extended hyper refills during dash before jump");
        p=Fresh(floor); Launch(p,floor,1,-1);
        p.Tick(new PlayerInput{X=-1,JumpPressed=true,JumpHeld=true},floor);
        Check(p.Action=="hyper"&&p.SpeedX==-325,"Reverse hyper uses updated facing");
        p=Fresh(floor,0,12); Launch(p,floor,1,-1);
        int steps=0;
        while(!p.Grounded&&steps++<12) p.Tick(new PlayerInput{X=1,Y=-1},floor);
        p.Tick(new PlayerInput{X=1,JumpPressed=true,JumpHeld=true},floor);
        Check(p.Action=="hyper","Air diagonal dash landing supports wavedash jump");
        var wall=new World().Box(4,-100,20,500);
        p=Fresh(wall,0,40); Launch(p,wall,0,1);
        p.Tick(new PlayerInput{JumpPressed=true,JumpHeld=true},wall);
        Check(p.Action=="wallbounce"&&p.SpeedX==-170&&p.SpeedY==160,"Wallbounce uses 170/160 velocity");
        p=Fresh(wall,0,40);
        p.Tick(new PlayerInput{GrabHeld=true},wall);
        Check(p.State==PlayerMotion.Climb,"Grab enters climbing");
        Frames(p,wall,60,new PlayerInput{GrabHeld=true,Y=1});
        Check(p.Y>60&&p.Stamina<75&&p.SpeedY==45,"Climb rises at 45 and consumes stamina");
        float saved=p.Stamina;
        Frames(p,wall,30,new PlayerInput{GrabHeld=true,Y=-1});
        Check(Math.Abs(p.Stamina-saved)<.01&&p.SpeedY==-80,"Descending costs no stamina");
        p.Tick(new PlayerInput{GrabHeld=true,JumpPressed=true,JumpHeld=true},wall);
        Check(p.Action=="climb-jump"&&p.SpeedY==105,"Climb jump launches vertically");
        float afterJump=p.Stamina;
        p.Tick(new PlayerInput{X=-1,JumpHeld=true},wall);
        Check(Math.Abs(p.Stamina-afterJump)<.01,"Wall boost uses previous-frame movement input");
        p.Tick(new PlayerInput{X=-1,JumpHeld=true},wall);
        Check(p.Stamina>afterJump+27&&p.SpeedX<0,"Wall boost refunds climb jump stamina");
        p=Fresh(wall,0,200);
        p.Tick(new PlayerInput{GrabHeld=true},wall);
        Frames(p,wall,720,new PlayerInput{GrabHeld=true});
        Check(p.State==PlayerMotion.Normal&&p.Stamina<=0,"Exhaustion releases wall");
        foreach(int side in new[]{1,-1})
        {
            var gate=new World().Box(side>0?4:-24,-100,20,500);
            var grip=new PlayerInput{X=side,Y=1,GrabHeld=true};
            var kick=new PlayerInput{JumpPressed=true,JumpHeld=true};
            p=Fresh(gate,0,60);
            Frames(p,gate,18,grip);
            float y=p.Y,stamina=p.Stamina;
            gate.BlockedSide=side;
            p.Tick(grip,gate);
            Check(p.State==PlayerMotion.Normal&&p.Y==y&&p.SpeedY==0,"NonSlider interrupts climb "+side);
            Frames(p,gate,7,grip);
            Check(p.Y<y&&p.SpeedY<-60&&p.Stamina==stamina,"NonSlider prevents grip and slow slide "+side);
            gate.BlockedSide=0;
            p.Tick(grip,gate);
            Check(p.State==PlayerMotion.Climb,"Former NonSlider accepts grip "+side);
            p.EnableWallJump=false;
            p.Tick(kick,gate);
            Check(!p.Jumped&&p.State==PlayerMotion.Normal,"Lost climbing ability blocks buffered jump "+side);
            gate.BlockedSide=side;
            p=Fresh(gate,0,60);
            p.Tick(kick,gate);
            Check(!p.Jumped,"NonSlider blocks fresh wall jump "+side);
            p=Fresh(gate,0,60);
            Launch(p,gate,0,1);
            p.Tick(kick,gate);
            Check(p.Dashing&&!p.Jumped,"NonSlider blocks wallbounce "+side);
            p=Fresh(gate,0,60);
            p.SoarJump=true;
            p.Tick(default,gate);
            Check(p.Action=="soar-jump"&&p.SpeedX==0,"NonSlider preserves regular soar exit "+side);
            // Leave room to travel two pixels on the launch tick.
            gate=new World().Box(side>0?6.5f:-26.5f,-100,20,500).Box(side>0?-24:4,-100,20,500);
            gate.BlockedSide=side;
            p=Fresh(gate,0,60);
            p.Tick(kick,gate);
            Check(p.Jumped&&p.SpeedX==130*side,"Opposite wall still permits jump "+side);
        }
        foreach(int side in new[]{-1,1})
        {
            var ledge=new World().Box(side>0?4:-24,-100,20,500);
            p=Fresh(ledge,0,40); p.NeutralDashAwayFromWall=true;
            p.Tick(new PlayerInput{X=side,GrabHeld=true},ledge);
            Launch(p,ledge,0,0);
            Check(p.SpeedX==-240*side&&p.SpeedY==0,"Neutral dash leaves wall "+side);
            p=Fresh(ledge,0,40); p.NeutralDashAwayFromWall=true;
            p.Tick(new PlayerInput{X=side,GrabHeld=true},ledge);
            Launch(p,ledge,0,1);
            Check(p.SpeedY==240&&p.SpeedX==0,"Explicit up overrides outward wall dash "+side);
        }
        var tunnel=new World().Box(-100,-20,200,20).Box(-10,7,20,20);
        p=Fresh(floor); p.Tick(new PlayerInput{Y=-1},floor); p.Tick(default,tunnel);
        Check(p.Ducking&&p.Height==6,"Crouch cannot stand into ceiling");
        p=Fresh(empty,0,40); Launch(p,empty,1,0,true);
        Check(p.Ducking,"Crouch dash preserves short hitbox during dash");
        var platform=new World().Platform(-20,0,40);
        p=Fresh(platform,0,20); Frames(p,platform,60);
        Check(p.Y==0&&p.Grounded,"One-way platform catches falling player");
        p.Tick(new PlayerInput{DropPressed=true},platform); Frames(p,platform,20);
        Check(p.Y<0,"Dedicated drop passes through one-way platform");
        p=Fresh(platform);
        Check(p.TryDropThrough(platform),"Down+jump accepts a supporting one-way platform");
        Frames(p,platform,20,new PlayerInput{Y=-1,JumpHeld=true});
        Check(p.Y<0&&!p.Jumped&&p.SpeedY<0,"Platform drop consumes jump and falls while jump stays held");
        p=Fresh(floor);
        Check(!p.TryDropThrough(floor),"Down+jump never ignores solid ground");
        p.Tick(new PlayerInput{Y=-1,JumpPressed=true,JumpHeld=true},floor);
        Check(p.Jumped&&p.SpeedY>0,"Down+jump on solid ground preserves crouch jump");
        p=Fresh(platform); Launch(p,platform,1,-1);
        Check(!p.TryDropThrough(platform),"Down+jump during dash preserves hyper input");
        var stacked=new World().Platform(-100,0,200).Platform(-100,-60,200);
        p=Fresh(stacked); p.TryDropThrough(stacked); Frames(p,stacked,90);
        Check(p.Grounded&&p.Y==-60,"Drop-through restores collision for lower platforms");
        var closePlatforms=new World().Platform(-100,0,200).Platform(-100,-4,200);
        p=Fresh(closePlatforms); p.TryDropThrough(closePlatforms); Frames(p,closePlatforms,30);
        Check(p.Grounded&&p.Y==-4,"Drop-through catches nearby lower platform before timer expires");
        p=Fresh(empty,0,-15); p.SetVelocity(0,105); Frames(p,platform,5,new PlayerInput{JumpHeld=true});
        Check(p.Y>-15,"Upward travel passes through one-way platform");
        var corner=new World().Box(3,12,20,10);
        p=Fresh(empty,0,0); p.SetVelocity(0,105);
        Frames(p,corner,2);
        Check(p.X<=-1&&p.SpeedY>0,$"Upward corner correction clears small overhang x={p.X} y={p.Y} vy={p.SpeedY}");
        var barrier=new World().Box(10,-100,1,300);
        p=Fresh(empty,0,30); Launch(p,barrier,1,0); Frames(p,barrier,5);
        Check(p.X<=6,"Pixel traversal cannot tunnel through thin wall");
        p=Fresh(floor); p.LiftX=400; p.LiftY=200;
        p.Tick(new PlayerInput{JumpPressed=true},floor);
        Check(p.SpeedX==250&&p.SpeedY==235,"Lift boost caps horizontal 250 and upward 130");
        p=Fresh(wall,0,40);
        p.Tick(new PlayerInput{JumpPressed=true,JumpHeld=true},wall);
        Check(p.Action=="wall-jump"&&p.SpeedX==-130&&p.Facing==1,"Neutral wall jump preserves facing toward wall");
        p=Fresh(empty,0,300);
        Frames(p,empty,90,new PlayerInput{Y=-1});
        Check(p.SpeedY==-240,"Fast fall reaches 240");
        Frames(p,empty,30);
        Check(p.SpeedY==-160,"Releasing down restores normal terminal speed");
        p=Fresh(empty,0,2); Launch(p,floor,1,0);
        Check(p.Y==0,"Horizontal dash snaps down to nearby ground");
        p=Fresh(empty,0,-4); Launch(p,platform,1,0);
        p.Tick(new PlayerInput{X=1},platform);
        Check(p.Y==0,"Horizontal dash lifts onto overlapping one-way platform");
        p=Fresh(floor); p.LiftY=100; p.Tick(default,floor);
        p.Relocate(0,10); p.LiftY=0; p.Tick(default,empty);
        Check(Math.Abs(p.SpeedY-85)<.001,"Walking off rising platform inherits lift before gravity");
        p=Fresh(empty,0,-1);
        Check(p.TryFit(floor)&&p.Y==0&&!p.Overlapping(floor),"Spawn handoff repairs one-pixel floor overlap");
        p=Fresh(empty);
        Check(p.TryFit(tunnel)&&p.Ducking&&!p.Overlapping(tunnel),"Low-ceiling handoff retains crouched controller");
        var embedded=new World().Box(-30,-30,60,60);
        p=Fresh(empty);
        Check(!p.TryFit(embedded)&&p.X==0&&p.Y==0,"Invalid spawn cannot teleport through thick solid");
        foreach(int side in new[]{-1,1})
        {
            var needleCorner=new World().Box(-100,-20,200,20).Box(side>0?2:-42,0,40,60);
            var hero=new PixelPlayer(2);
            hero.Reset(0,0);
            Check(!hero.TryFit(needleCorner)&&hero.X==0,"Ordinary handoff retains its four-pixel bound "+side);
            Check(!hero.TryFit(needleCorner,-side)&&hero.X==0,"Do not push through the rear surface "+side);
            Check(hero.TryFit(needleCorner,side)&&hero.X==-6*side&&hero.Y==0&&!hero.Overlapping(needleCorner),
                "Harpoon restores a clear grounded position against a wall "+side);
            hero.Reset(0,0);
            Check(!hero.TryFit(embedded,side)&&hero.X==0&&hero.Y==0,"Harpoon cannot escape a fully embedded pose "+side);
        }
        // A different world scale must never retime or distort techniques.
        foreach(float factor in new[]{.75f,.8f,.9f,1f,1.1f,1.25f,1.5f})
        {
            float unit=.1889908f/(.09f*factor);
            p=new PixelPlayer(unit); p.Reset(0,0);
            Frames(p,floor,20,new PlayerInput{X=1});
            Check(p.SpeedX==90&&p.Height==11*unit,"Unscaled run and native body "+factor);
            p.Tick(new PlayerInput{X=1,JumpPressed=true,JumpHeld=true},floor);
            Check(p.SpeedY==105&&p.SpeedX==130,"Unscaled jump "+factor);
            p.Reset(0,0); Launch(p,empty,1,0);
            Check(p.SpeedX==240,"Unscaled dash "+factor);
            Frames(p,empty,9);
            Check(p.Dashing&&p.X==40,"Exact dash distance "+factor);
            p.Tick(default,empty);
            Check(!p.Dashing&&p.SpeedX==160,"Exact dash duration "+factor);
            p.Reset(0,0); Launch(p,floor,1,-1);
            p.Tick(new PlayerInput{X=1,JumpPressed=true,JumpHeld=true},floor);
            Check(p.Action=="hyper"&&p.SpeedX==325&&p.SpeedY==52.5f,"Unscaled Hyper "+factor);
            var edge=new World().Box(4*unit,-30,10,150);
            p.Reset(0,10);
            p.Tick(new PlayerInput{GrabHeld=true},edge);
            Check(p.State==PlayerMotion.Climb&&p.X==0,"Grip at native width "+factor);
            foreach(int sign in new[]{-1,1})
            {
                var ledge=new World().Box(sign>0?0:-20,0,20,50);
                float origin=-sign*p.HalfWidth;
                p.Reset(origin,0,0,0,sign);
                Frames(p,ledge,85,new PlayerInput{Y=1,GrabHeld=true});
                Check(p.Grounded&&p.Y==50&&(p.X-origin)*sign>0,"Climb over native ledge "+sign+" "+factor);
            }
        }
        var controls=new CrestInput();
        void Sample(float right,float up,bool dash=false,bool jump=false,float left=0) =>
            controls.Sample(left,right,0,up,.3f,jump,jump,dash,false,false);
        Sample(.1f,.23f);
        Check(controls.Take().Y==0,"Crest ignores stick drift");
        Sample(.92f,.33f);
        Check(controls.Take().X==1&&controls.Take().Y==0,"Shallow stick angle stays horizontal");
        Sample(.33f,.92f);
        Check(controls.Take().X==0&&controls.Take().Y==1,"Steep stick angle stays vertical");
        Sample(1,0); Sample(1,0,left:1);
        Check(controls.Take().X==-1,"Crest preserves newer opposing key");
        Sample(.7f,.7f,true,true); Sample(0,0);
        var queued=controls.Take();
        Check(queued.X==0&&queued.Y==0&&queued.DashPressed&&queued.JumpPressed&&!queued.JumpHeld,"Quick tap survives until simulation tick");
        Sample(0,1);
        queued=controls.Take();
        Check(queued.X==0&&queued.Y==1&&!queued.DashPressed&&!queued.JumpPressed,"Freeze redirects aim without replaying edges");
        Sample(0,0);
        Check(controls.Take().Y==0,"Released direction clears before launch");
        void DownDash() => controls.Sample(0,0,1,0,.3f,false,false,true,false,false,linkedDash:true);
        DownDash(); Sample(0,0);
        queued=controls.Take();
        Check(queued.LinkedDash&&queued.DashPressed&&queued.Y==-1,"Shared down-dash tap survives until the next tick");
        queued=controls.Take();
        Check(queued.Y==0&&!queued.LinkedDash,"Shared direction does not stick");
        DownDash(); Sample(1,0);
        queued=controls.Take();
        Check(queued.LinkedDash&&queued.X==1&&queued.Y==0,"New aim overrides the shared key");
        DownDash(); controls.Clear();
        queued=controls.Take();
        Check(!queued.DashPressed&&!queued.LinkedDash,"Reset discards a queued shared dash");
        controls.Clear();
        p=Fresh(empty);
        p.Tick(new PlayerInput{X=1,DashPressed=true},empty);
        Check(!p.Rebound()&&!p.HasDash,"No strike in aim freeze");
        for(int x=-1;x<=1;x++) for(int y=-1;y<=1;y++)
        {
            if(x==0&&y==0) continue;
            p=Fresh(empty);
            Launch(p,empty,x,y);
            Check(p.StrikeMultiplier==1&&p.Rebound()&&p.HitStop&&!p.Dashing&&p.Dashes==1&&Math.Sign(p.SpeedX)==(y<0?x:-x)&&
                Math.Sign(p.SpeedY)==(y>0?-1:1)&&!p.Rebound(),"One rebound per hit "+x+","+y);
        }
        p.Tick(new PlayerInput{X=-1,DashPressed=true},empty);
        Check(!p.Dashing,"Hit provides separation before redash");
        Frames(p,empty,2,new PlayerInput{X=-1});
        Check(p.Dashing&&!p.HasDash,"Redash accepts buffered input");
        p=Fresh(empty); Launch(p,empty,1,0);
        Frames(p,empty,18);
        Check(!p.HasDash&&!p.Rebound(),"Miss costs dash");
        foreach(int x in new[]{-1,0,1})
        {
            p=Fresh(empty); p.SetDashCapacity(2);
            p.UseNativeAirDash();
            int contacts=0;
            p.TryPogoContact=()=>{contacts++;return p.ObstacleLaunch(0,1);};
            Launch(p,empty,x,-1);
            Check(contacts==1&&p.Action=="pogo"&&p.SpeedY==225&&Math.Abs(p.SpeedX-x*84.85281f)<.01f&&
                !p.Grounded&&!p.Dashing&&p.Dashes==2&&!p.Rebound(),"Flat spike tops restore full capacity and half forward speed "+x);
            Frames(p,empty,2,new PlayerInput{DashPressed=true,Y=-1});
            Check(!p.Dashing&&contacts==1,"No repeated surface contact during cooldown "+x);
            p.Tick(new PlayerInput{Y=-1},empty);
            Check(p.DashStarted&&p.Dashes==1&&contacts==1,"Surface redash buffers to third tick "+x);
            Frames(p,empty,4,new PlayerInput{Y=-1});
            Check(contacts==2&&p.SpeedY==225&&p.Dashes==2,"Surface permits chained down dashes "+x);
        }
        p=Fresh(empty); p.SetDashCapacity(2); p.UseNativeAirDash(); Launch(p,empty,0,-1);
        Check(p.Rebound()&&p.Dashes==2&&p.SpeedY==225,"Downward enemy impact refills and bounces like spikes");
        foreach(int y in new[]{-1,0,1})
        {
            p=Fresh(empty);p.SetDashCapacity(2);p.UseNativeAirDash();
            Launch(p,empty,1,y);
            Check(p.ResolveStrike(StrikeResult.TooEarly)&&!p.Dashing&&p.Dashes==0&&!p.HitStop&&
                (y<0?p.SpeedY==225:p.SpeedX<0),"Early rehit separates without charge or hit stop "+y);
        }
        p=Fresh(empty);p.SetDashCapacity(2);p.UseNativeAirDash();p.SetVelocity(400,0);
        Check(p.ResolveStrike(StrikeResult.TooEarly)&&p.Dashes==1&&p.SpeedX<0&&!p.HitStop,
            "Early speed attack neither pierces nor changes remaining charges");
        foreach(int sign in new[]{-1,1})
        foreach(int speed in new[]{239,240,260,325,359,360,390,468,560,700})
        {
            p=Fresh(empty); p.SetDashCapacity(2);p.UseNativeAirDash();p.UseNativeAirDash();
            p.SetVelocity(speed*sign,-158);
            string label=" vx="+p.SpeedX;
            Check(p.CanStrike==(speed>=240)&&p.CanPierce==(speed>=360),"Horizontal thresholds"+label);
            if(speed<240) { Check(!p.Rebound(),"No attack below threshold"+label); continue; }
            Check(Math.Abs(p.StrikeMultiplier-Math.Min(3,1+(speed-240)/160f))<.0001,"Linear multiplier"+label);
            Check(p.ResolveStrike(StrikeResult.Kill)&&p.Dashes==2,"Kill fills available charges"+label);
            if(speed>=360)
            {
                Check(p.SpeedX==speed*sign&&p.SpeedY== -158&&!p.HitStop&&p.CanStrike,"Pierce retains speed without hit-stop"+label);
                Check(p.ResolveStrike(StrikeResult.Hit)&&!p.CanStrike&&p.HitStop,"Survivor ends a chain"+label);
            }
            Check(Math.Sign(p.SpeedX)==-sign&&Math.Abs(p.SpeedX)>=135&&Math.Abs(p.SpeedX)<=200&&p.SpeedY>=80&&p.SpeedY<=120,
                "Bounded horizontal rebound"+label);
        }
        foreach(var result in new[]{StrikeResult.Guard,StrikeResult.Parry})
        {
            p=Fresh(empty);p.SetDashCapacity(2);p.UseNativeAirDash();p.UseNativeAirDash();
            p.SetVelocity(560,0);
            Check(p.ResolveStrike(result)&&p.Dashes==1&&p.SpeedX==-200&&p.SpeedY==120&&p.HitStop,"Defense blocks piercing "+result);
            Frames(p,empty,3,new PlayerInput{X=1});
            Check(p.SpeedX==-200,"Three ticks of separation "+result);
            p.Tick(new PlayerInput{X=1},empty);
            Check(p.SpeedX> -200,"Air steering resumes "+result);
        }
        p=Fresh(empty); p.SetVelocity(0,-560);
        Check(!p.CanStrike,"Falling alone cannot deal speed damage");
        p=Fresh(empty); p.SetVelocity(490,0);Launch(p,empty,1,-1);
        Check(!p.CanPierce&&p.ResolveStrike(StrikeResult.Kill)&&p.SpeedX==245&&p.SpeedY==225&&p.HitStop,"Downward kill always rebounds");
        p=Fresh(empty); p.EnableGlide=true;
        p.SetVelocity(400,0);p.Tick(new PlayerInput{SummonPressed=true,GrabHeld=true},empty);
        Frames(p,empty,12,new PlayerInput{GrabHeld=true});
        Check(p.SpeedX==400&&!p.CanStrike,"Held cloak disables speed attack");
        foreach(float speed in new[]{145f,225f,260f})
        {
            p=Fresh(empty); p.TryPogoContact=()=>p.ObstacleLaunch(0,1); p.PogoSpeed=speed;
            Launch(p,empty,0,-1);
            float contact=p.Y,top=p.Y;
            while(p.SpeedY>0) { p.Tick(default,empty); top=Math.Max(top,p.Y); }
            Check(p.Dashes==1&&Math.Abs(top-contact-speed*(speed-15)/1800)<1.1f,
                "Pogo apex after launch speed="+speed+" rise="+(top-contact));
        }
        foreach(int y in new[]{0,1})
        foreach(int x in new[]{-1,0,1})
        {
            if(x==0&&y==0) continue;
            p=Fresh(empty);p.SetDashCapacity(2);p.UseNativeAirDash();
            p.TryPogoContact=()=>p.ObstacleLaunch(-p.StrikeX,-p.StrikeY);
            Launch(p,empty,x,y);
            Check(p.Dashes==2&&p.SpeedX*x+p.SpeedY*y<0&&Math.Sign(p.SpeedX)==-x&&
                (y!=0||p.SpeedY>0)&&p.Action=="pogo"&&!p.Dashing,
                "Side and upward dashes separate from hazards "+x+","+y);
        }
        foreach(int sign in new[]{-1,1})
        {
            p=Fresh(empty);
            p.SetVelocity(sign*420,0);
            for(int degree=0;degree<360;degree++)
            {
                float nx=(float)Math.Cos(degree*Math.PI/180),ny=(float)Math.Sin(degree*Math.PI/180);
                var v=p.ObstacleLaunch(nx,ny);
                Check(v.X*nx+v.Y*ny>=.45f*p.PogoSpeed,"Outward launch at normal "+degree+" drift "+sign);
            }
        }
        p=Fresh(empty);p.UseNativeAirDash();p.TryPogoContact=()=>throw new Exception("Free surface dash");
        Frames(p,empty,12,new PlayerInput{Y=-1,DashPressed=true});
        Check(!p.HasDash&&!p.Dashing&&p.SpeedY<0,"No free surface dash when empty");
        foreach(int elapsed in new[]{0,1,2,3,12})
        {
            p=Fresh(empty); Launch(p,empty,1,0);
            p.Rebound();
            p.Reset(p.X,p.Y,p.SpeedX,p.SpeedY,-1,false);
            p.ElapseNativeTime(elapsed/60f);
            int ticks=1;
            p.Tick(new PlayerInput{DashPressed=true},empty);
            while(!p.DashStarted&&ticks<6) { p.Tick(default,empty); ticks++; }
            Check(ticks==Math.Max(1,3-elapsed),"Handoff preserves remaining rebound cooldown after "+elapsed+" elapsed ticks");
        }
        p=Fresh(empty); Launch(p,empty,1,0);
        p.Reset(0,0,0,0,1,false);
        p.Tick(default,floor);
        Check(!p.HasDash,"Returning to floor does not skip the recharge delay");
        Frames(p,floor,6);
        Check(p.HasDash,"Floor recharge completes after a handoff");
        p=Fresh(empty); Launch(p,empty,1,0);
        p.Reset(0,100,0,0,1,false);
        p.ElapseNativeTime(1);
        Check(!p.HasDash&&!p.Dashing,"Waiting in a native action cannot grant a dash");
        p.SetDashCapacity(2);
        p.UseNativeAirDash();
        p.RestoreAirDash(); p.RestoreAirDash();
        Check(p.Dashes==1,"Native air reset is idempotent at double capacity");
        p.NativeLanding();
        Check(p.Dashes==2,"A native landing restores both practice charges");
        p.UseNativeAirDash();
        Check(p.Dashes==1,"A native air dash spends one charge");
        p.SetDashCapacity(0); p.RestoreAirDash();
        Check(!p.HasDash,"Air reset respects the dash ability gate");
        p=Fresh(wall,0,50);
        Frames(p,wall,20,new PlayerInput{GrabHeld=true,X=1,Y=1});
        float spent=p.Stamina;
        p.LiftX=12; p.LiftY=90;
        p.Reset(0,50,0,0,-1,false);
        Check(spent<110&&p.Stamina==spent&&p.LiftX==0&&p.LiftY==0,"Handoff retains grip cost and drops stale lift");
        p.DashBlocked=true;
        p.Tick(new PlayerInput{DashPressed=true,CrouchDashPressed=true},empty);
        p.DashBlocked=false;
        p.Tick(default,empty);
        Check(!p.Dashing&&!p.BufferedDash&&p.HasDash,"Prevented dash and demo cannot leak to the next tick");
        p.Tick(new PlayerInput{DashPressed=true},empty);
        p.Reset(0,50);
        p.Tick(new PlayerInput{DashPressed=true},empty);
        Check(p.DashStarted&&p.Stamina==110,"Full reset clears old timers and restores stamina");
        var gripOnly=new PlayerInput{GrabHeld=true,GrabPressed=true};
        var summon=new PlayerInput{SummonPressed=true};
        var wing=new PlayerInput{GrabHeld=true,GrabPressed=true,SummonPressed=true};
        var holdWing=new PlayerInput{GrabHeld=true};
        p=Fresh(empty); p.Tick(wing,empty);
        Check(!p.Gliding&&!p.Jelly.Active,"Jelly locked without cloak");
        controls.Clear();
        controls.Sample(0,0,0,0,.3f,false,false,false,false,false,false,true);
        controls.Sample(0,0,0,0,.3f,false,false,false,false,false);
        Check(controls.Take().SummonPressed&&!controls.Take().SummonPressed,"Quick summon is retained for exactly one tick");
        controls.QueueRefill();
        controls.Sample(0,0,0,0,.3f,false,false,false,false,false);
        Check(controls.Take().RefillPressed&&!controls.Take().RefillPressed,"A silk refill press is consumed once");
        controls.QueueRefill();
        controls.Clear();
        Check(!controls.Take().RefillPressed,"Clearing controls drops a pending silk refill");
        var charged=Fresh(empty,0,80);
        charged.SetDashCapacity(2);charged.UseNativeAirDash();
        Launch(charged,empty,1,0);
        charged.AddDashCharge();
        Check(charged.Dashes==1&&charged.Dashing&&charged.SpeedX==240,"Silk adds one charge without changing momentum");
        charged.AddDashCharge();charged.AddDashCharge();
        Check(charged.Dashes==2,"Silk charge never exceeds unlocked capacity");
        charged.SetDashCapacity(0);charged.AddDashCharge();
        Check(!charged.HasDash,"Silk cannot grant a locked dash");
        p.EnableGlide=true;
        p.Tick(gripOnly,empty); Frames(p,empty,20,holdWing);
        Check(!p.Gliding&&!p.Jelly.Active&&p.SpeedY==-160,"Air grab alone cannot open glide");
        p.Tick(summon,empty);
        Check(p.Jelly.Active&&!p.Jelly.Held&&!p.Gliding&&p.SpeedY==-160,"Jelly summon alone does not slow player");
        p.Tick(gripOnly,empty);
        Check(p.PickingUp&&p.Jelly.Held&&!p.Gliding&&p.SpeedY==0,"Falling catch begins pickup before glide");
        Frames(p,empty,20,holdWing);
        Check(p.Gliding&&p.Jelly.Held,"Catch falling jelly with grip");
        p.Tick(new PlayerInput{X=-1},empty);
        Check(p.Jelly.Active&&!p.Jelly.Held&&p.Jelly.SpeedX<0&&!p.Gliding,"Throw left ends glide");
        p.Tick(gripOnly,empty);
        Check(!p.Gliding,"Throw has a pickup lock");
        p.Reset(0,20); p.Tick(summon,empty);
        float spawn=p.Jelly.X; p.Relocate(20,20); p.Tick(gripOnly,empty);
        Check(!p.Gliding&&!p.Jelly.Held&&p.Jelly.X==spawn,"Jelly stays in world and cannot be caught remotely");
        p.Tick(summon,empty);
        Check(!p.Jelly.Active&&!p.PickingUp&&!p.Gliding,"Second toggle wears distant cloak");
        p.Relocate(32,20); p.Tick(summon,empty);
        Check(p.Jelly.Active&&p.Jelly.X==32&&!p.Jelly.Held,"Third toggle detaches cloak at new position");
        p.Reset(0,20); p.SetVelocity(90,-80); p.Tick(wing,empty);
        Check(p.PickingUp,"Pickup started before toggle");
        p.Tick(wing,empty);
        Check(!p.PickingUp&&!p.Jelly.Active&&p.SpeedX>78&&p.SpeedY< -90,"Wear mid-pickup restores momentum without launch");
        p.Reset(0,20); p.Tick(wing,empty); Frames(p,empty,22,holdWing);
        p.Tick(summon,empty);
        Check(!p.Gliding&&!p.Jelly.Active&&p.SpeedX==0&&p.SpeedY<0,"Wear while gliding never throws");
        p.Reset(0,20); p.Tick(new PlayerInput{DashPressed=true,Y=1},empty);
        p.Tick(summon,empty); p.Tick(summon,empty); Frames(p,empty,20);
        Check(!p.Jelly.Active,"Two cloak presses during dash cancel queued detach");
        p.Reset(0,20); p.Tick(summon,empty); p.Relocate(6,20);
        p.Tick(gripOnly,new World().Box(1,-80,1,150));
        Check(!p.Jelly.Held,"Solid divider blocks jelly catch");
        p.Reset(0,0); p.Tick(summon,floor); Frames(p,floor,60);
        Check(p.Jelly.Y>=2&&p.Jelly.Y<3,"Loose jelly rests above terrain");
        p.Tick(gripOnly,floor);
        Check(p.Jelly.Held&&!p.Gliding,"Ground pickup carries without gliding");
        Frames(p,floor,12,holdWing);
        p.Tick(new PlayerInput{JumpPressed=true,JumpHeld=true,GrabHeld=true},floor);
        Check(p.Jumped&&p.Jelly.Held&&p.SpeedY>0,"Carried jelly preserves takeoff");
        Frames(p,empty,24,holdWing);
        Check(p.Gliding,"Carried jelly opens on descent");
        p.Tick(new PlayerInput{Y=-1},empty);
        Check(!p.Gliding&&p.Jelly.Active&&p.Jelly.SpeedX==0&&p.Jelly.SpeedY==0,"Down release drops without throwing");
        p.Tick(summon,empty); p.Tick(wing,empty); p.EnableGlide=false; p.Tick(holdWing,empty);
        Check(!p.Jelly.Active&&!p.Gliding,"Losing ability clears jelly");
        p=Fresh(empty);
        p.EnableGlide=true;
        p.SetVelocity(325,-160);
        p.Tick(wing,empty);
        Frames(p,empty,12,holdWing);
        Check(p.Gliding&&p.SpeedX==325&&p.SpeedY==0,"Pickup restores horizontal momentum and stops descent");
        Frames(p,empty,24,holdWing);
        Check(p.SpeedY==-40,"Neutral glide cap");
        Frames(p,empty,60,new PlayerInput{X=1,Y=1,GrabHeld=true});
        Check(p.SpeedX==108&&p.SpeedY==-24,"Slow glide and horizontal target");
        Frames(p,empty,20,new PlayerInput{X=-1,Y=-1,GrabHeld=true});
        Check(Math.Abs(p.SpeedX)<1&&p.SpeedY==-120,"Dive and inertial reversal");
        p.UpdraftSpeed=100;
        Frames(p,empty,30,new PlayerInput{Y=1,GrabHeld=true});
        Check(Math.Abs(p.SpeedY-120)<.01,"Updraft strengthens with up input");
        p.UpdraftSpeed=0; p.Tick(default,empty);
        Check(!p.Gliding&&p.SpeedY>100,"Closing cloak keeps updraft momentum");
        p=Fresh(floor); p.EnableGlide=true;
        p.Tick(new PlayerInput{JumpPressed=true,JumpHeld=true,GrabHeld=true},floor);
        Frames(p,empty,8,new PlayerInput{JumpHeld=true,GrabHeld=true});
        Check(!p.Gliding&&p.SpeedY>0,"Preheld grab preserves normal ascent");
        Frames(p,empty,22,holdWing);
        Check(!p.Gliding&&p.SpeedY< -40,"Empty grip remains free after apex");
        p.Tick(wing,empty);
        Frames(p,empty,21,holdWing);
        p.Tick(new PlayerInput{X=1,DashPressed=true,GrabHeld=true},empty);
        Check(!p.Dashing&&p.Gliding&&p.Jelly.Held&&p.HasDash,"Holding jelly blocks dash without spending it");
        p.Tick(new PlayerInput{X=1,DashPressed=true},empty);
        Check(p.Dashing&&!p.Jelly.Held,"Release and dash in one tick");
        while(p.Dashing) p.Tick(holdWing,empty);
        Check(!p.Gliding,"Held grab does not reopen on dash end");
        p.Reset(0,100); p.Tick(wing,empty);
        Frames(p,wall,22,holdWing);
        Check(p.Gliding&&p.Jelly.Held&&p.State==PlayerMotion.Normal,"Hands full prevents climbing");
        p.Tick(new PlayerInput{Y=-1},wall); p.Tick(holdWing,wall);
        Check(p.State==PlayerMotion.Climb,"Wall grip works again after dropping jelly");
        p.Reset(0,100); p.Tick(wing,wall);
        Check(p.State==PlayerMotion.Climb&&!p.Jelly.Held,"Wall takes priority over simultaneous summon and grip");
        foreach(int x in new[]{0,1})
        {
            p=Fresh(empty); p.EnableGlide=true;
            Launch(p,empty,x,1);
            while(p.Dashing) p.Tick(new PlayerInput{X=x,Y=1,GrabHeld=true},empty);
            Check(p.SpeedY<=120&&!p.Gliding,"Holding through up dash never bumps "+x);
            p.Tick(default,empty); p.Tick(wing,empty);
            Frames(p,empty,12,holdWing);
            Check(p.Action=="jelly-bump"&&p.SpeedY==(x==0?240:170)&&!p.HasDash,"Fresh press after upward launch "+x);
            Frames(p,empty,8,holdWing);
            p.Tick(default,empty); p.Tick(summon,empty); p.Tick(wing,empty);
            Frames(p,empty,12,holdWing);
            Check(p.Jelly.Held&&p.Action!="jelly-bump","One bump per launch "+x);
        }
        foreach(bool hyper in new[]{true,false})
        foreach(int delay in new[]{1,12,13})
        {
            p=Fresh(floor); p.EnableGlide=true;
            Launch(p,floor,1,hyper?-1:0);
            p.Tick(new PlayerInput{X=1,JumpPressed=true,JumpHeld=true},floor);
            Frames(p,empty,delay-1,new PlayerInput{X=1,JumpHeld=true});
            float incoming=p.SpeedX;
            p.Tick(wing,empty);
            Frames(p,empty,12,holdWing);
            Check(delay>12?p.Action!="jelly-bump":p.Action=="jelly-bump"&&p.SpeedX==incoming&&p.SpeedY==(hyper?133:170),
                "Jelly window hyper="+hyper+" tick="+delay);
        }
        p=Fresh(wall,0,60); p.EnableGlide=true;
        Launch(p,wall,0,1); p.Tick(new PlayerInput{JumpPressed=true},wall);
        p.Tick(wing,empty);
        Frames(p,empty,12,holdWing);
        Check(p.Action=="jelly-bump"&&p.SpeedY==240,"Wallbounce bump");
        p.Reset(0,60); p.SoarJump=true; p.Tick(default,wall);
        Check(p.Action=="wallbounce"&&p.SpeedX==-170&&p.SpeedY==160,"Soar wall exit kicks away");
        p.Reset(0,60); p.SoarJump=true; p.Tick(default,empty);
        Check(p.Action=="soar-jump"&&p.SpeedX==0&&p.SpeedY==160,"Vertical soar jump exit");
        p.Reset(0,60); p.Tick(holdWing,empty);
        Check(!p.Jelly.Active&&!p.Gliding,"No free glide after reset");
        p.Reset(0,60); p.SetDashCapacity(2);
        Launch(p,empty,1,0); p.RefillDashes();
        Check(p.Dashes==2,"Successful soar refills both charges");
        float RingRise(bool held)
        {
            var exit=new PixelPlayer();
            exit.Reset(0,50,0,0);
            exit.LaunchFromRing(180);
            float peak=exit.Y;
            for(int i=0;i<32;i++)
            {
                exit.Tick(new PlayerInput{JumpHeld=held},empty);
                peak=Math.Max(peak,exit.Y);
            }
            return peak-50;
        }
        float tapRing=RingRise(false),heldRing=RingRise(true);
        Check(tapRing>=16&&heldRing>=tapRing+12,"Ring rise tap="+tapRing+" held="+heldRing);
        p.Reset(0,50,70,220);
        p.LaunchFromRing(180);
        Check(p.SpeedX==70&&p.SpeedY==220&&!p.Jumped,"Ring exit preserves greater speed and skips duplicate jump");
        p.Reset(0,50);p.LaunchFromRing(180);
        var roof=new World().Box(-20,66,40,10);
        Frames(p,roof,15,new PlayerInput{JumpHeld=true});
        Check(p.Y<=55&&p.SpeedY<0,"Ring exit respects low ceiling");
        p.Reset(0,50);p.SetDashCapacity(2);Launch(p,empty,1,0);
        p.UseNativeAirDash();p.Reset(0,50,0,0,1,false);
        p.RefillDashes();p.RefillDashes();
        p.Tick(new PlayerInput{DashPressed=true,Y=1},empty);
        Check(p.DashStarted&&p.Dashes==1,"Special bounce clears stale cooldown and allows immediate dash");
        p.SetDashCapacity(0);p.RefillDashes();
        Check(!p.HasDash,"Special bounce respects locked ability");
        foreach(int sx in new[]{-1,0,1})
        foreach(int sy in new[]{-1,0,1})
        {
            if(sx==0&&sy==0)continue;
            var spring=Fresh(empty,0,60);
            spring.SetDashCapacity(2); spring.UseNativeAirDash();
            spring.PogoSpeed=210;
            Launch(spring,empty,sx,sy);
            float unit=210/(float)Math.Sqrt(sx*sx+sy*sy);
            string label=" ("+sx+","+sy+")";
            Check(spring.Dashes==0&&spring.ReboundFromObject()&&spring.Dashes==2&&!spring.HitStop&&
                  Math.Abs(spring.SpeedX+sx*unit)<.01f&&Math.Abs(spring.SpeedY+sy*unit)<.01f,
                  "Cocoon reverses both components and refills"+label);
            Check(!spring.ReboundFromObject()&&!spring.Dashing&&!spring.CanStrike,"One spring contact"+label);
            spring.Tick(new PlayerInput{X=1,DashPressed=true},empty);
            spring.Tick(default,empty);
            Check(!spring.Dashing,"Spring separates before redash"+label);
            spring.Tick(default,empty);
            Check(spring.DashStarted&&spring.Dashes==1,"Spring redash at third tick"+label);
        }
        foreach(var (x,y,outX) in new[]{(-1,-1,-1),(1,-1,1),(1,1,1),(-1,1,-1),
                                       (0,1,0),(-1,0,-1),(1,0,1)})
        {
            string label=" ("+x+","+y+")";
            var spring=Fresh(empty,0,60);
            spring.SetDashCapacity(2); spring.UseNativeAirDash();
            Launch(spring,empty,x,y);
            Check(spring.ReboundFromObject(42)&&spring.SpeedX==outX*225&&spring.SpeedY>0&&
                  spring.Dashes==2&&!spring.HitStop&&!spring.CanStrike&&!spring.ReboundFromObject(42),
                  "Fruit direction and single refill"+label);
            float x0=spring.X,y0=spring.Y;
            for(int i=0;i<45&&spring.SpeedY>0;i++) spring.Tick(default,empty);
            Check(Math.Abs(spring.Y-y0-42)<=1&&(outX==0?spring.X==x0:outX*(spring.X-x0)>=40),
                  "Fruit height and reach"+label);
            spring=Fresh(empty,0,60);
            Launch(spring,empty,x,y);
            spring.ReboundFromObject(42);
            spring.Tick(new PlayerInput{X=-1,DashPressed=true},empty);
            spring.Tick(default,empty);
            Check(!spring.Dashing,"Fruit allows separation"+label);
            spring.Tick(default,empty);
            Check(spring.DashStarted&&spring.Dashes==0,"Fruit buffered redash on tick three"+label);
        }
        foreach(var (x,y,exit) in new[]{(-1,-1,-1),(1,-1,1),(1,1,1),(-1,1,-1),(-1,0,-1),(1,0,1)})
        {
            foreach(int timing in new[]{-5,-4,-3,0,1,2,3,4,6,9,10,11})
            foreach(bool reverse in new[]{false,true})
            {
                var fruit=Fresh(empty,0,120);
                fruit.SetDashCapacity(2); fruit.UseNativeAirDash();
                Launch(fruit,empty,x,y);
                var key=new PlayerInput{X=reverse?-x:x,Y=y,JumpPressed=true,JumpHeld=true};
                var held=key;held.JumpPressed=false;
                if(timing<=0)
                {
                    fruit.Tick(key,empty);
                    Frames(fruit,empty,-timing,held);
                }
                Check(fruit.ReboundFromObject(42)&&fruit.Dashes==2,"Confirmed fruit impact");
                if(timing>0)
                {
                    Frames(fruit,empty,timing-1,held);
                    fruit.Tick(key,empty);
                }
                string label=$" ({x},{y}) offset={timing} reverse={reverse}";
                if(timing < -4||timing>10)
                {
                    Check(!fruit.Jumped&&fruit.SpeedY>0,"Outside fruit jump window"+label);
                    continue;
                }
                int side=reverse?-exit:exit;
                string action=y==0?"super":"hyper";
                float vy=y==0?105:52.5f;
                Check(fruit.Jumped&&fruit.Action==action&&fruit.Facing==side&&fruit.SpeedX==(y==0?260:325)*side&&
                      fruit.SpeedY==vy&&fruit.CanStrike&&!fruit.SpringJumpPending&&!fruit.Dashing&&fruit.Dashes==2,
                      "Fruit "+action+label);
                fruit.Tick(new PlayerInput{X=side,JumpHeld=true},empty);
                Check(fruit.SpeedY==vy&&!fruit.Jumped,"Fruit "+action+" uses variable jump once"+label);
            }
        }
        float WallApex(float scale,bool held)
        {
            var wall=new ReplayWorld("wallbounce");
            var a=new PixelPlayer{HeldJumpScale=scale};
            a.Reset(176,-150);
            for(int i=0;i<=17;i++) a.Tick(ReplayCases.Input("wallbounce",i),wall);
            float start=a.Y,top=start;
            for(int i=0;i<60&&a.SpeedY>0;i++)
            {
                a.Tick(new PlayerInput{JumpHeld=held},wall);
                top=Math.Max(top,a.Y);
            }
            return top-start;
        }
        float referenceWall=WallApex(1,true),tunedWall=WallApex(1.25f,true);
        Check(tunedWall>referenceWall+10&&WallApex(1,false)==WallApex(1.25f,false),
              $"Held wallbounce rise after launch: {referenceWall} -> {tunedWall} pixels, tap unchanged");
        foreach(int side in new[]{-1,0,1})
        foreach(int delay in new[]{0,1,3,4,8,12,16,17})
        {
            var fruit=Fresh(empty,0,120);
            Launch(fruit,empty,0,1);
            int facing=fruit.Facing;
            var press=new PlayerInput{X=side,JumpPressed=true,JumpHeld=true};
            if(delay==0) fruit.Tick(press,empty);
            fruit.ReboundFromObject(42);
            if(delay>0) { Frames(fruit,empty,delay-1); fruit.Tick(press,empty); }
            Check(delay==17?!fruit.Jumped:fruit.Jumped&&fruit.Action=="wallbounce"&&
                  fruit.SpeedX==170*(side==0?facing:side)&&fruit.SpeedY==160&&fruit.HasDash,
                  $"Upward fruit wallbounce direction {side} delay {delay}");
        }
        // Contact on each possible travel tick of a live dash. Match the
        // remaining dash/attack lifetime, with minimum late-hit grace.
        foreach(bool up in new[]{false,true})
        for(int travel=0;travel<=9;travel++)
        {
            int end=up?Math.Max(8,16-travel):Math.Max(6,10-travel);
            for(int delay=1;delay<=end+1;delay++)
            {
                var a=Fresh(empty,0,120);
                Launch(a,empty,up?0:1,up?1:-1);
                Frames(a,empty,travel);
                Check(a.ReboundFromObject(42)&&a.SpringJumpPending,"Live fruit contact");
                Frames(a,empty,delay-1);
                a.Tick(new PlayerInput{JumpPressed=true,X=-1},empty);
                Check(delay<=end?a.Jumped&&a.Action==(up?"wallbounce":"hyper")&&a.SpeedX==(up?-170:-325):
                    !a.Jumped&&!a.SpringJumpPending,$"Fruit timing up={up} travel={travel} press={delay} end={end}");
            }
        }
        foreach(string tech in new[]{"wallbounce","wavedash"})
        {
            bool up=tech=="wallbounce";
            var reference=new ReplayWorld(tech);
            var player=new PixelPlayer();
            player.Reset(up?176:40,-150);
            int hit=up?14:16,last=up?17:25;
            for(int i=0;i<=last;i++)
            {
                player.Tick(ReplayCases.Input(tech,i),reference);
                if(i==hit) Check(player.ReboundFromObject(42),"Near fruit on reference dash launch");
            }
            Check(player.Jumped&&player.Action==(up?"wallbounce":"hyper")&&player.HasDash,
                "Fruit timing parity with recorded "+tech+" jump press");
        }
        foreach(string tech in new[]{"super","extended-super","reverse-super"})
        {
            var ground=Fresh(floor);
            var fruit=Fresh(empty,0,120);
            fruit.EnableWallJump=false;
            int jumpAt=tech=="extended-super"?22:17;
            for(int i=0;i<=jumpAt+10;i++)
            {
                var key=ReplayCases.Input(tech,i);
                ground.Tick(key,floor);
                fruit.Tick(key,empty);
                if(i==14) Check(fruit.ReboundFromObject(42),"Horizontal fruit at reference dash launch");
                if(i>=jumpAt)
                    Check(fruit.SpeedX==ground.SpeedX&&fruit.SpeedY==ground.SpeedY&&fruit.HasDash&&
                          (i!=jumpAt||fruit.Jumped&&fruit.Action=="super"),"Fruit Super matches "+tech+" frame "+i);
            }
        }
        foreach(int side in new[]{-1,1})
        {
            var fruit=Fresh(empty,0,120);
            fruit.SetVelocity(side*325,0);
            fruit.Tick(new PlayerInput{X=side,JumpPressed=true},empty);
            Check(fruit.ReboundFromObject(42)&&fruit.Action=="spring"&&!fruit.SpringJumpPending&&
                !fruit.Jumped&&fruit.SpeedX==225*side,"Speed attack alone cannot set up a fruit Super");
            fruit=Fresh(empty,0,120);
            Launch(fruit,empty,side,0);
            fruit.ReboundFromObject(42);
            fruit.Tick(new PlayerInput{JumpPressed=true},empty);
            Check(fruit.Action=="super"&&fruit.SpeedX==260*side&&fruit.HasDash,"Neutral fruit Super follows dash");
            fruit.Tick(default,empty);
            Check(fruit.SpeedY<105&&!fruit.Jumped,"Releasing jump shortens fruit Super");
            fruit=Fresh(empty,0,120);
            Launch(fruit,empty,side,1);
            fruit.ReboundFromObject(42);
            fruit.Tick(new PlayerInput{JumpPressed=true},empty);
            Check(fruit.Action=="hyper"&&fruit.SpeedX==325*side&&fruit.HasDash,
                  "Neutral wavedash follows upward diagonal "+side);
        }
        foreach(var (x,y,height) in new[]{(0,-1,42),(0,1,42),(1,-1,0),(-1,1,0),(1,0,0)})
        {
            var fruit=Fresh(empty,0,60);
            fruit.EnableWallJump=false;
            Launch(fruit,empty,x,y);
            fruit.Tick(new PlayerInput{JumpPressed=true},empty);
            Check(fruit.ReboundFromObject(height)&&!fruit.Jumped&&!fruit.SpringJumpPending,
                  "No fruit jump from downward dash, locked wallbounce or cocoon");
        }
        var wave=Fresh(empty,0,60);
        Launch(wave,empty,1,-1);
        wave.ReboundFromObject(42);
        wave.ClearInput();
        wave.Tick(new PlayerInput{JumpPressed=true},empty);
        Check(!wave.Jumped&&wave.SpeedY>200,"Clearing input cancels fruit wave");
        wave=Fresh(empty,0,60);
        Launch(wave,empty,1,-1);
        wave.Tick(new PlayerInput{JumpPressed=true},empty);
        wave.ReboundFromObject(42);
        wave.Tick(new PlayerInput{DashPressed=true},empty);
        wave.Tick(default,empty);
        Check(!wave.Dashing&&wave.Dashes==1,"Fruit wave retains third-tick dash lockout");
        wave.Tick(default,empty);
        Check(wave.DashStarted&&wave.Dashes==0,"Fruit wave uses one charge on third tick");
        foreach(bool up in new[]{false,true})
        {
            var a=Fresh(empty,0,120);
            Launch(a,empty,up?0:1,up?1:-1);
            a.ReboundFromObject(42);
            Frames(a,empty,2);
            a.Tick(new PlayerInput{DashPressed=true,X=1},empty);
            Check(a.DashStarted&&!a.SpringJumpPending&&!a.HasDash,"Third tick redash cancels fruit grace");
            a=Fresh(empty,0,120);
            Launch(a,empty,up?0:1,up?1:-1);
            a.ReboundFromObject(42);
            Frames(a,empty,4);
            a.SetVelocity(0,0);
            a.Tick(new PlayerInput{JumpPressed=true},empty);
            Check(!a.SpringJumpPending&&!a.Jumped,"No stored fruit jump after ascent stops");
        }
        p=Fresh(floor); p.ConveyorX=60;
        Frames(p,floor,12);
        Check(p.X==12&&p.SpeedX==0,"Stationary belt rider travels once");
        p.Tick(new PlayerInput{JumpPressed=true},floor);
        Check(p.SpeedX==60&&p.X==13,"Belt jump inherits velocity without double transport");
        p=Fresh(floor); p.WalkLimit=33;
        Frames(p,floor,10,new PlayerInput{X=1});
        Check(p.SpeedX==33,"Ground walk zone uses host speed");
        p=Fresh(empty); p.EnableGlide=true; p.WindX=60;
        p.Tick(wing,empty); Frames(p,empty,23,holdWing);
        Check(p.X==12&&p.SpeedX==0,"Glide adds wind to travel without storing it twice");
        Frames(p,empty,12,new PlayerInput{Y=-1});
        Check(p.X==12,"Folding cloak stops wind carry");
        p=Fresh(empty); p.EnableGlide=true;
        Launch(p,empty,0,1);
        while(p.Dashing) p.Tick(default,empty);
        p.Reset(0,60,0,10,1,false); p.Tick(wing,empty);
        Check(p.SpeedY<10&&p.Action!="jelly-bump","Handoff clears pending bump");
        p=Fresh(empty); p.EnableGlide=true; Launch(p,empty,0,1);
        while(p.Dashing) p.Tick(default,empty);
        p.Tick(default,new World().Box(-20,p.Y+11,40,5)); p.Tick(wing,empty);
        Check(p.Action!="jelly-bump","Ceiling collision invalidates a bump");
        foreach(int hz in new[]{30,50,60,75,90,120,144,165,240})
        {
            MotionClock clock=default;
            int ticks=0;
            for(int i=1;i<=2*hz;i++)
            {
                clock.Advance(1f/hz);
                while(clock.Take())
                {
                    ticks++;
                    if(ticks==7||ticks==40) clock.Freeze(.05f);
                }
                int nominal=i*60/hz;
                int expected=nominal-Math.Clamp(nominal-7,0,3)-Math.Clamp(nominal-43,0,3);
                if(ticks!=expected) throw new Exception($"Clock drift at {hz} Hz frame {i}: {ticks} vs {expected}");
            }
            Check(ticks==114,"Two aim pauses preserve clock phase at "+hz+" Hz");
        }
        Console.WriteLine($"{passed} pixel movement checks passed.");
    }
    private sealed class World:IPixelWorld,IPixelWallWorld,IPixelWaterWorld
    {
        internal float? Water;
        public float? FloatHeight(float x,float y,float unit)=>Water;
        internal int BlockedSide;
        public bool BlocksWall(float x,float y,float height,int side,int reach) => side==BlockedSide;
        private readonly List<(float x,float y,float w,float h,bool one)> boxes=new();
        internal World Box(float x,float y,float w,float h) { boxes.Add((x,y,w,h,false)); return this; }
        internal World Platform(float x,float y,float w) { boxes.Add((x,y-1,w,1,true)); return this; }
        public bool Solid(float x,float y,float w,float h) => boxes.Any(b=>!b.one&&Overlap(b,x,y,w,h));
        public bool OneWay(float x,float y,float w,float h,float oldY) =>
            boxes.Any(b=>b.one&&oldY>=b.y+b.h&&Overlap(b,x,y,w,h));
        public bool OverlapsOneWay(float x,float y,float w,float h) =>
            boxes.Any(b=>b.one&&Overlap(b,x,y,w,h));
        public float? DashPlatformTop(float x,float y,float w,float h) =>
            boxes.Where(b=>b.one&&Overlap(b,x,y,w,h)&&b.y+b.h>y&&b.y+b.h-y<=6)
                .Select(b=>(float?)(b.y+b.h)).OrderBy(v=>v).FirstOrDefault();
        private static bool Overlap((float x,float y,float w,float h,bool one) b,float x,float y,float w,float h) =>
            x<b.x+b.w&&x+w>b.x&&y<b.y+b.h&&y+h>b.y;
    }
}
