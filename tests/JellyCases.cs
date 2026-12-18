using CelesteSilk.Movement;

internal static class JellyCases
{
    public static readonly string[] Names={"jelly-ground","jelly-air","jelly-rise","jelly-release","jelly-drop","jelly-dash",
        "jelly-regrab","jelly-carry","jelly-dashcatch","jelly-upcatch","jelly-run","jelly-jump","jelly-down","jelly-reverse","jelly-late",
        "jelly-touchdown","jelly-shorthop","jelly-tapdown"};
    public static bool Air(string mode) => mode is "jelly-air" or "jelly-rise" or "jelly-release" or "jelly-drop" or "jelly-dashcatch" or "jelly-upcatch" or "jelly-reverse" or "jelly-late";
    public static float OffsetX(string mode) => mode=="jelly-dashcatch"?26:mode=="jelly-run"?35:0;
    public static float OffsetY(string mode) => mode=="jelly-upcatch"?28:mode=="jelly-jump"?29:mode=="jelly-late"?61:0;
    public static float VY(string mode) => mode=="jelly-air"?-150:mode=="jelly-rise"?70:0;
    public static float VX(string mode) => mode=="jelly-air"?90:0;
    public static void Setup(PixelPlayer p,string mode)
    {
        p.EnableGlide=true;
        p.Relocate(p.X+OffsetX(mode),p.Y+OffsetY(mode));
        p.Jelly.Summon(p);
        p.Relocate(p.X-OffsetX(mode),p.Y-OffsetY(mode));
        p.SetVelocity(VX(mode),VY(mode));
    }
    public static PlayerInput Input(string mode,int f) => mode switch
    {
        "jelly-ground"=>new PlayerInput{GrabHeld=f<66,X=f<48?1:-1,JumpPressed=f==24,JumpHeld=f>=24&&f<36},
        "jelly-air"=>new PlayerInput{GrabHeld=true,X=f<30?1:-1,Y=f<33?0:f<63?1:-1},
        "jelly-rise"=>new PlayerInput{GrabHeld=true,X=1},
        "jelly-release"=>new PlayerInput{GrabHeld=f<2},
        "jelly-drop"=>new PlayerInput{GrabHeld=f<28,Y=f>=28?-1:0},
        "jelly-regrab"=>new PlayerInput{GrabHeld=f<27||f>=28,Y=f==27?-1:0},
        "jelly-carry"=>new PlayerInput{GrabHeld=true,JumpPressed=f==10||f==40,JumpHeld=f>=10&&f<23||f>=40&&f<58,X=f<24?1:0},
        "jelly-dash"=>new PlayerInput{GrabHeld=f<58,DashPressed=f==28||f==61,X=1},
        "jelly-dashcatch"=>new PlayerInput{GrabHeld=f>=5,X=1,DashPressed=f==2},
        "jelly-upcatch"=>new PlayerInput{GrabHeld=f>=5,Y=1,DashPressed=f==2},
        "jelly-run"=>new PlayerInput{GrabHeld=true,X=f<31?1:-1,JumpPressed=f==36,JumpHeld=f>=36&&f<65},
        "jelly-jump"=>new PlayerInput{GrabHeld=true,JumpPressed=f==1,JumpHeld=f>=1&&f<30},
        "jelly-down"=>new PlayerInput{GrabHeld=true,Y=f>=26?-1:0},
        "jelly-reverse"=>new PlayerInput{GrabHeld=f<35,X=f<35?1:-1},
        "jelly-late"=>new PlayerInput{GrabHeld=f>=18,Y=1,DashPressed=f==2},
        "jelly-touchdown"=>new PlayerInput{GrabHeld=true,JumpPressed=f==23,JumpHeld=f>=23&&f<33,Y=f>=35?-1:0},
        "jelly-shorthop"=>new PlayerInput{GrabHeld=true,JumpPressed=f==16,JumpHeld=f==16,X=-1},
        "jelly-tapdown"=>new PlayerInput{GrabHeld=true,Y=f>=16&&f<28?-1:0},
        _=>throw new System.ArgumentException(mode)
    };
}
