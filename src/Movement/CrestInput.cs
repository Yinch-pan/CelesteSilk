using System;

namespace CelesteSilk.Movement
{
    // The renderer can see several input changes between simulation ticks.
    public sealed class CrestInput
    {
        readonly KeyboardAxis horizontal=new KeyboardAxis(), vertical=new KeyboardAxis();
        PlayerInput state;
        public void Clear()
        {
            horizontal.Clear(); vertical.Clear(); state=default;
        }
        public void QueueRefill() => state.RefillPressed=true;
        public void Sample(float left,float right,float down,float up,float deadZone,
            bool jump,bool jumpPressed,bool dash,bool grab,bool demo,bool grabPressed=false,bool summon=false)
        {
            int x=horizontal.Update(left>=deadZone,right>=deadZone);
            int y=vertical.Update(down>=deadZone,up>=deadZone);
            // Digital opposing keys retain the newer direction. On analog
            // sticks divide the circle into equal 45-degree sectors.
            if(x!=0||y!=0)
            {
                float ax=Math.Max(left,right),ay=Math.Max(up,down);
                if(left*right==0&&up*down==0)
                {
                    x=ax>=ay*.41421356f?Math.Sign(right-left):0;
                    y=ay>=ax*.41421356f?Math.Sign(up-down):0;
                }
            }
            state.X=x; state.Y=y;
            state.JumpHeld=jump; state.JumpPressed|=jumpPressed;
            state.DashPressed|=dash; state.CrouchDashPressed|=demo;
            state.GrabHeld=grab;
            state.GrabPressed|=grabPressed;
            state.SummonPressed|=summon;
        }
        // Edges survive multiple render samples. Aim always comes from the
        // launch tick, so releasing a diagonal falls back to facing.
        public PlayerInput Take()
        {
            var next=state;
            state.JumpPressed=state.DashPressed=state.CrouchDashPressed=state.GrabPressed=state.SummonPressed=state.RefillPressed=false;
            return next;
        }
    }
}
