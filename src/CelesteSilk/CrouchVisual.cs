using CelesteSilk.Movement;
using UnityEngine;

namespace CelesteSilk
{
    // Sample drawing frames only. Never play landing/kneeling events on the
    // gameplay animator, modify its mesh or scale the player and hitboxes.
    internal sealed class CrouchVisual
    {
        readonly tk2dSpriteAnimator animator;
        readonly tk2dBaseSprite source;
        readonly MeshRenderer original;
        readonly MaterialPropertyBlock properties=new MaterialPropertyBlock();
        tk2dSprite? pose;
        MeshRenderer? renderer;
        bool hidden;
        float depth, elapsed;
        internal enum Phase { Standing, Lowering, Holding, Rising, Sliding, Tucked, Grip, Ascend, Descend, Glide, Detached, LoadedWalk }
        internal bool CloakOff { get; private set; }
        float stride,previousY,previousX,load;
        internal bool LoadedWalk => Visible&&Current==Phase.LoadedWalk;
        // Two footfalls in each native 14-frame walk cycle. Let the pack
        // settle slightly after the leading foot contacts the ground.
        internal float PackRise => LoadedWalk ? load*(1.5f-.36f*Mathf.Cos(stride*4*Mathf.PI-.65f)) : 0;
        internal Phase Current { get; private set; }
        internal bool Visible => hidden&&renderer!=null&&renderer.enabled;
        internal MeshRenderer CurrentRenderer => Visible?renderer!:original;
        internal CrouchVisual(HeroController hero)
        {
            animator=hero.AnimCtrl.animator;
            source=animator.Sprite;
            original=source.GetComponent<MeshRenderer>();
        }
        internal void Restore()
        {
            CloakOff=false;
            if(hidden&&original!=null) original.forceRenderingOff=false;
            hidden=false;
            if(renderer!=null) renderer.enabled=false;
        }
        internal void Reset()
        {
            Restore();
            Current=Phase.Standing; depth=elapsed=stride=0;
        }
        internal void Draw(Runtime r,bool lowCeiling)
        {
            Restore();
            var m=r.Motor;
            var state=r.Hero.cState;
            bool duck=r.Owned&&m.Ducking;
            bool climb=r.Owned&&m.State==PlayerMotion.Climb;
            bool glide=r.Owned&&m.Gliding;
            bool detached=r.Owned&&m.Jelly.Active;
            bool loaded=r.Owned&&m.Theo.Held&&m.Grounded&&!m.PickingUp&&!duck&&!lowCeiling&&
                !detached&&m.State==PlayerMotion.Normal&&m.SpeedX*m.Facing>1;
            if(!r.Owned&&!lowCeiling||state.dead||state.hazardDeath||state.transitioning||
               state.attacking||state.isToolThrowing||state.casting||state.isBinding||state.recoiling||
               state.recoilingLeft||state.recoilingRight||state.isInCutsceneMovement||
               (!loaded&&!detached&&!glide&&!climb&&!duck&&!lowCeiling&&(!m.Grounded||m.Dashing||Mathf.Abs(m.SpeedX)>20)))
            { Reset(); return; }
            float dt=r.Hero.IsPaused()?0:Time.deltaTime;
            Phase phase;
            if(loaded)
            {
                phase=Phase.LoadedWalk;
                // Measure travel in body pixels, independent of render rate.
                stride=phase==Current?(stride+Mathf.Abs(m.X-previousX)/(15*m.BodyUnit))%1:0;
                load=Mathf.SmoothStep(0,1,Mathf.Abs(m.SpeedX)/70f);
                previousX=m.X;
            }
            else if(glide) phase=Phase.Glide;
            else if(climb)
            {
                phase=m.SpeedY>1?Phase.Ascend:m.SpeedY< -1?Phase.Descend:Phase.Grip;
                float y=m.Y+m.ClimbRemainder;
                stride=phase==Current?stride+Mathf.Abs(y-previousY)*r.Scale:0;
                previousY=y;
            }
            else if(lowCeiling) phase=Phase.Holding;
            else if(duck&&(m.Dashing||m.Grounded&&Mathf.Abs(m.SpeedX)>75)) phase=Phase.Sliding;
            else if(duck&&!m.Grounded) phase=Phase.Tucked;
            else if(duck) phase=depth>=1?Phase.Holding:Phase.Lowering;
            else if(depth>0) phase=Phase.Rising;
            else if(detached) phase=Phase.Detached;
            else { Reset(); return; }

            if(phase==Phase.Lowering||phase==Phase.Rising)
            {
                // Carry progress across quick reversals without restarting.
                depth=Mathf.MoveTowards(depth,duck?1:0,dt/(duck?.135f:.115f));
                if(depth>=1) phase=Phase.Holding;
                if(depth<=0&&!duck) { Reset(); return; }
            }
            else depth=loaded||climb||glide||phase==Phase.Detached?0:1;
            elapsed=phase==Current?elapsed+dt:0;
            Current=phase;
            if(original==null||!original.enabled||original.forceRenderingOff) return;

            string clip;
            int frame;
            switch(phase)
            {
                case Phase.LoadedWalk:
                    clip="Weak Walk"; frame=(int)(stride*14); break;
                case Phase.Detached:
                    clip=animator.CurrentClip?.name??"Idle"; frame=animator.CurrentFrame; break;
                case Phase.Glide:
                    clip="Umbrella Float"; frame=(int)(elapsed*16)%11; break;
                case Phase.Grip:
                    clip="Wall Cling"; frame=3+(int)(elapsed*8)%5; break;
                case Phase.Ascend:
                    clip="Wallrun"; frame=(int)(stride/.48f)%8; break;
                case Phase.Descend:
                    clip="Wall Slide"; frame=6+(int)(elapsed*12)%3; break;
                case Phase.Lowering:
                    clip="Abyss Kneel"; frame=2+(int)(depth*5); break;
                case Phase.Rising:
                    clip="Abyss Kneel to Stand"; frame=4-Mathf.Min(4,(int)(depth*5)); break;
                case Phase.Sliding:
                    clip="HardLand"; frame=Mathf.Min(3,(int)(elapsed*24)); break;
                case Phase.Tucked:
                    clip="Air Dash"; frame=1+(int)(elapsed*16)%3; break;
                default:
                    clip="Abyss Kneel Idle"; frame=(int)(elapsed*10)%5; break;
            }
            // Only sample the game's active render library. Never equip its
            // crest, change inventory, or play events on the hero animator.
            tk2dSpriteAnimationClip? variant=null;
            if(detached)
            {
                var crest=GlobalSettings.Gameplay.CloaklessCrest;
                var config=crest!=null?crest.HeroConfig:null;
                if(config!=null)
                {
                    if(phase==Phase.Glide)
                    {
                        clip="Airborne";
                        frame=m.SpeedY>25?5:10;
                    }
                    else if(phase==Phase.Ascend) clip="Wall Scramble";
                    else if(phase==Phase.Holding||phase==Phase.Lowering||phase==Phase.Rising)
                    { clip="HardLand"; frame=3; }
                    variant=config.GetAnimationClip(clip);
                    if(variant==null||variant.frames.Length==0)
                    {
                        variant=config.GetAnimationClip(m.Grounded?"Idle":"Airborne");
                        frame=m.Grounded?0:10;
                    }
                }
            }
            if(phase==Phase.Detached&&variant==null) return;
            var frames=(variant??animator.GetClipByName(clip))?.frames;
            if(frames==null||frames.Length==0) return;
            frame=Mathf.Clamp(frame,0,frames.Length-1);
            var f=frames[frame];
            if(f.spriteCollection==null||f.spriteId<0) return;
            if(pose==null)
            {
                var go=new GameObject("Summit crouch pose");
                go.layer=source.gameObject.layer;
                go.transform.SetParent(source.transform,false);
                pose=tk2dSprite.AddComponent(go,f.spriteCollection,f.spriteId);
                renderer=go.GetComponent<MeshRenderer>();
            }
            else if(pose.Collection!=f.spriteCollection||pose.spriteId!=f.spriteId)
                pose.SetSprite(f.spriteCollection,f.spriteId);
            // The native frames share the hero's pivot and facing transform.
            pose.scale=source.scale;
            pose.color=source.color;
            // Wall poses are inset relative to the wide Summit collider.
            // Align the hand and foot in world space without moving the hitbox.
            pose.transform.localPosition=climb?source.transform.InverseTransformVector(
                new Vector3(m.Facing*2*r.BodyUnit,m.ClimbRemainder*r.Scale,0)):Vector3.zero;
            pose.transform.localRotation=Quaternion.identity;
            if(loaded)
            {
                // The artwork faces left before mirroring. Pitch the visual
                // forward around the hips while leaving the collider upright.
                float lean=load*(6.5f+.85f*Mathf.Cos(stride*4*Mathf.PI));
                pose.transform.localRotation=Quaternion.Euler(0,0,lean);
                pose.transform.localPosition=source.transform.InverseTransformVector(
                    new Vector3(m.Facing*.48f,0,0)*(load*r.BodyUnit));
            }
            renderer!.sortingLayerID=original.sortingLayerID;
            renderer.sortingOrder=original.sortingOrder;
            original.GetPropertyBlock(properties);
            renderer.SetPropertyBlock(properties);
            renderer.enabled=true;
            original.forceRenderingOff=true;
            hidden=true;
            CloakOff=variant!=null;
        }
        internal void Dispose()
        {
            Reset();
            if(pose!=null) Object.Destroy(pose.gameObject);
        }
    }
}
