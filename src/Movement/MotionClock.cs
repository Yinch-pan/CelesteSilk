using System;

namespace CelesteSilk.Movement
{
    // Fractional ticks survive render frames and hit-stop. Negative credit
    // represents the part of the dash pause that has not elapsed yet.
    internal struct MotionClock
    {
        double ticks;
        const double Epsilon=.00001;
        internal bool Paused => ticks < -Epsilon;
        internal void Advance(float seconds) => ticks+=seconds*60.0;
        internal void Freeze(float seconds) => ticks-=seconds*60.0;
        internal bool Take()
        {
            if(ticks<1-Epsilon) return false;
            ticks--;
            return true;
        }
        internal void EndPause() => ticks=Math.Max(0,ticks);
    }
}
