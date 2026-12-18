using System;
using CelesteSilk.Movement;
internal static class ReplayCases { public static PlayerInput Input(string mode,int frame) {

        if(mode is "up-cancel" or "angled-cancel") return new PlayerInput{X=mode=="angled-cancel"?1:0,Y=1,DashPressed=frame==3,JumpPressed=frame==5,JumpHeld=frame>=5&&frame<17};
        if(mode is "wall-first-bounce" or "wall-grace-bounce") return new PlayerInput{Y=1,DashPressed=frame==3,JumpPressed=frame==(mode=="wall-first-bounce"?8:7),JumpHeld=frame>=(mode=="wall-first-bounce"?8:7)&&frame<17};
        if(mode.StartsWith("dash-buffer-")) return new PlayerInput{X=1,DashPressed=frame==2||frame==17-(mode[^1]-'0')};
        if(mode=="wall-instant-bounce") return new PlayerInput{Y=1,DashPressed=frame==3,JumpPressed=frame==5,JumpHeld=frame>=5&&frame<17};
        if(mode=="chain-dash-buffer") return new PlayerInput{X=1,DashPressed=frame==2||frame==14};
        if(mode=="demo-cancel") return new PlayerInput{X=1,CrouchDashPressed=frame==5,JumpPressed=frame==5,JumpHeld=frame>=5&&frame<17};
        if(mode=="wall-skid") return new PlayerInput{X=1,Y=frame<12?1:-1,DashPressed=frame==3,GrabHeld=frame>=36&&frame<52};
        if(mode=="reverse-instant") return new PlayerInput{X=frame<14?1:-1,Y=frame<14?-1:0,DashPressed=frame==10,JumpPressed=frame==13,JumpHeld=frame>=13&&frame<23};
        if(mode=="dash-end-jump") return new PlayerInput{X=1,DashPressed=frame==2,JumpPressed=frame==16,JumpHeld=frame>=16&&frame<32};
        if(mode=="reverse-wave") return new PlayerInput{X=frame<10?0:frame<25?1:-1,Y=frame>=12&&frame<25?-1:0,
            DashPressed=frame==12,JumpPressed=frame==2||frame==25,JumpHeld=frame>=2&&frame<10||frame>=25&&frame<38};
        if(mode is "extended-demo" or "reverse-extended") return new PlayerInput{
            X=frame<10?0:mode=="reverse-extended"&&frame>=22?-1:1,CrouchDashPressed=frame==10,JumpPressed=frame==22,JumpHeld=frame>=22&&frame<34};
        if(mode is "chain-super" or "chain-hyper") return new PlayerInput{X=1,Y=mode=="chain-hyper"&&frame%30<16?-1:0,
            DashPressed=frame==2||frame==32,JumpPressed=frame==14||frame==44,JumpHeld=frame==14||frame==44};
        if(mode=="buffered-super") return new PlayerInput{X=1,DashPressed=frame==10,JumpPressed=frame==12,JumpHeld=frame>=12&&frame<23};
        if(mode=="buffered-jump") return new PlayerInput{X=1,JumpPressed=frame==5||frame==16,JumpHeld=frame==5||frame>=16&&frame<33};
        if(mode=="turn-back") return new PlayerInput{X=frame<15?1:frame<29?-1:1,JumpPressed=frame==10,JumpHeld=frame>=10&&frame<22};
        if(mode is "wall-late-bounce" or "wall-grip-bounce") return new PlayerInput{Y=1,DashPressed=frame==3,GrabHeld=mode=="wall-grip-bounce"&&frame>=16,
            JumpPressed=frame==18,JumpHeld=frame>=18&&frame<34};
        if(mode=="wall-slide") return new PlayerInput{X=1,Y=frame<8?1:0,DashPressed=frame==2};
        if(mode=="wall-climb-down") return new PlayerInput{GrabHeld=frame<95,Y=frame<48?1:-1};
        if(mode=="wall-away") return new PlayerInput{GrabHeld=frame<30,Y=1,X=frame>=25?-1:0,JumpPressed=frame==25,JumpHeld=frame>=25&&frame<35};
        if(mode=="wall-retention") return new PlayerInput{X=1,DashPressed=frame==10,JumpPressed=frame==19,JumpHeld=frame>=19&&frame<31};
        if(mode=="aim-release") return new PlayerInput{X=frame==10?-1:0,Y=frame==10?1:0,DashPressed=frame==10};
        if(mode=="down-up") return new PlayerInput{Y=frame<12?-1:1,DashPressed=frame==10};
        if(mode=="up-dash") return new PlayerInput{Y=1,DashPressed=frame==10};
        if(mode=="duck-super") return new PlayerInput{X=frame>=10?1:0,Y=frame<10?-1:0,DashPressed=frame==10,JumpPressed=frame==18,JumpHeld=frame>=18};
        if(mode is "horizontal-cancel" or "diagonal-cancel") return new PlayerInput{X=1,Y=mode=="diagonal-cancel"?-1:0,
            DashPressed=frame==10,JumpPressed=frame==10,JumpHeld=frame>=10&&frame<25};
        if(mode=="wall-cornerboost") return new PlayerInput{X=1,DashPressed=frame==0,GrabHeld=frame>=8,JumpPressed=frame==8,JumpHeld=frame>=8&&frame<20};
        if(mode=="ultra-bunny") return new PlayerInput{X=1,Y=frame>=10&&frame<18?-1:0,DashPressed=frame==10,JumpPressed=frame==39,JumpHeld=frame>=39&&frame<50};
        if(mode is "super" or "extended-super" or "reverse-super" or "demohyper" or "reverse-demohyper")
        {
            int at=mode=="extended-super"?22:17;
            bool demo=mode.Contains("demo");
            return new PlayerInput { X=frame>=10&&frame<45?(mode.StartsWith("reverse")&&frame>=at?-1:1):0,
                DashPressed=!demo&&frame==10,CrouchDashPressed=demo&&frame==10,
                JumpPressed=frame==at,JumpHeld=frame>=at&&frame<at+12 };
        }
        if(mode=="air-demo") return new PlayerInput{X=1,CrouchDashPressed=frame==10};
        if(mode=="ultra") return new PlayerInput{X=1,Y=frame>=10&&frame<18?-1:0,DashPressed=frame==10};
        if(mode=="crouch-release") return new PlayerInput{Y=frame>=10&&frame<35?-1:0};
        if(mode=="crouch-jump") return new PlayerInput{Y=frame>=5&&frame<25?-1:0,JumpPressed=frame==10,JumpHeld=frame>=10&&frame<25};
        if(mode=="fast-fall") return new PlayerInput{Y=-1};
        if(mode=="wavedash") return new PlayerInput{X=frame>=10?1:0,Y=frame>=12&&frame<25?-1:0,
            DashPressed=frame==12,JumpPressed=frame==2||frame==25,JumpHeld=frame>=2&&frame<10||frame>=25&&frame<38};
        if(mode=="wall-neutral") return new PlayerInput{JumpPressed=frame==10||frame==50,JumpHeld=frame>=10&&frame<25||frame>=50&&frame<65};
        if(mode=="wall-stamina") return new PlayerInput{GrabHeld=true,Y=1};
        if(mode=="wall-hop") return new PlayerInput{GrabHeld=true,Y=1};
        if(mode=="coyote") return new PlayerInput{X=1,JumpPressed=frame==34,JumpHeld=frame>=34&&frame<46};
        if(mode=="ceiling-correction") return new PlayerInput{JumpPressed=frame==10,JumpHeld=frame>=10&&frame<35};
        if(mode=="duck-tunnel") return new PlayerInput{X=frame>=10?1:0,CrouchDashPressed=frame==10,Y=frame>=10&&frame<15?-1:0};
        if(mode=="run") return new PlayerInput{X=frame>=10&&frame<70?1:0};
        if(mode=="opposed-keys") return new PlayerInput{X=frame>=10&&frame<30?1:0};
        if(mode=="ground-down-dash" || mode=="air-down-dash" || mode=="ground-down-left-dash")
            return new PlayerInput{Y=frame>=5&&frame<30?-1:0,
                X=mode=="ground-down-left-dash"&&frame>=5&&frame<30?-1:0,DashPressed=frame==10};
        if(mode.EndsWith("jump")&&!mode.StartsWith("wall"))
            return new PlayerInput{JumpPressed=frame==10,JumpHeld=frame>=10&&frame<(mode=="held-jump"?35:11)};
        if(mode=="wall-climb") return new PlayerInput{X=1,GrabHeld=frame>=10&&frame<90,Y=frame>=10&&frame<70?1:0};
        if(mode=="wall-jump") return new PlayerInput{JumpPressed=frame==10,JumpHeld=frame>=10&&frame<25};
        if(mode=="wall-climb-jump"||mode=="wall-boost")
            return new PlayerInput{GrabHeld=frame>=10&&frame<45,Y=frame>=10&&frame<45?1:0,
                JumpPressed=frame==45,JumpHeld=frame>=45&&frame<60,X=mode=="wall-boost"&&frame>=46&&frame<60?-1:0};
        if(mode=="wallbounce") return new PlayerInput{Y=frame>=10&&frame<17?1:0,DashPressed=frame==10,JumpPressed=frame==17,JumpHeld=frame>=17&&frame<30};
        if(mode=="aim-during-freeze") return new PlayerInput{X=frame>=10&&frame<20?1:0,Y=frame>=12&&frame<20?1:0,DashPressed=frame==10};
        bool hyper=mode=="hyper"||mode=="extended"||mode=="reverse-hyper";
        int jumpAt=mode=="extended"?22:17;
        return new PlayerInput{X=frame>=10&&frame<45?(mode=="reverse-hyper"&&frame>=jumpAt?-1:1):0,
            Y=frame>=10&&frame<(hyper?jumpAt:20)?(hyper?-1:mode=="diagonal-dash"?1:0):0,
            DashPressed=mode!="demo-dash"&&frame==10,CrouchDashPressed=mode=="demo-dash"&&frame==10,
            JumpPressed=hyper&&frame==jumpAt,JumpHeld=hyper&&frame>=jumpAt&&frame<jumpAt+12};
} }
internal sealed class ReplayWorld:IPixelWorld
    {
        readonly string mode;
        internal ReplayWorld(string mode) { this.mode=mode; }
        public bool Solid(float x,float y,float w,float h) =>
            x<(mode=="coyote"?80:1000)&&x+w>-320&&y<-150&&y+h>-230 ||
            mode.StartsWith("wall")&&x<200&&x+w>180&&y<(mode is "wall-hop" or "wall-cornerboost"?-100:500)&&y+h>-150 ||
            mode=="duck-tunnel"&&x<130&&x+w>65&&y<-100&&y+h>-143 ||
            mode=="ceiling-correction"&&x<40&&x+w>20&&y<-105&&y+h>-115;
        public bool OneWay(float x,float y,float w,float h,float previousBottom)=>false;
        public bool OverlapsOneWay(float x,float y,float w,float h)=>false;
        public float? DashPlatformTop(float x,float y,float w,float h)=>null;
    }
