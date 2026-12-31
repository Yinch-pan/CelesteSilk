using System;
using CelesteSilk.Movement;
using UnityEngine;

namespace CelesteSilk
{
    internal sealed class UnityPixelWorld : IPixelWorld, IPixelSlopeWorld, IPixelWallWorld, IPixelWaterWorld
    {
        readonly Rigidbody2D body;
        readonly float scale,halfWidth;
        Collider2D[] hits = new Collider2D[64];
        Collider2D? support;
        Vector2 supportPosition;
        internal void ResetTransport() { support=null; supportPosition=default; }
        internal UnityPixelWorld(Rigidbody2D body, float scale,float halfWidth) { this.body=body; this.scale=scale; this.halfWidth=halfWidth; }
        public float? FloatHeight(float x,float y,float unit)
        {
            // Query at the parcel, including pools the hero hasn't entered.
            var filter=new ContactFilter2D { useTriggers=true };
            int n=Physics2D.OverlapBox(new Vector2(x,y)*scale,new Vector2(5*unit*scale,2.4f),0,filter,hits);
            for(int i=0;i<n;i++)
            {
                var region=hits[i].GetComponent<SurfaceWaterRegion>();
                if(region==null||!region.isActiveAndEnabled||region.IsAngled||region.IsFlowHazard) continue;
                float line=region.transform.position.y/scale-2*unit;
                if(y>=line-10*unit&&y<=line+5*unit) return line;
            }
            return null;
        }
        int Query(float x,float y,float w,float h)
        {
            var filter=new ContactFilter2D(); filter.SetLayerMask(8448); filter.useTriggers=false;
            // Unity's overlap box has a contact skin. A touching wall otherwise
            // also counts as a ceiling and prevents climbing along its face.
            float inset=Mathf.Min(4*Mathf.Max(.01f,Physics2D.defaultContactOffset)+scale*.002f,Mathf.Min(w,h)*scale*.5f);
            var center=new Vector2((x+w/2)*scale,(y+h/2)*scale);
            int count=w<=.0011f&&h<=.0011f?Physics2D.OverlapPoint(center,filter,hits):
                Physics2D.OverlapBox(center,new Vector2(Mathf.Max(.00001f,w*scale-inset),Mathf.Max(.00001f,h*scale-inset)),0,filter,hits);
            if(count<hits.Length) return count;
            if(hits.Length>=4096) throw new InvalidOperationException("Terrain query saturated.");
            hits=new Collider2D[hits.Length*2]; return Query(x,y,w,h);
        }
        bool Valid(Collider2D hit) => hit!=null&&hit.enabled&&!hit.isTrigger&&hit.attachedRigidbody!=body&&
            !Physics2D.GetIgnoreLayerCollision(body.gameObject.layer,hit.gameObject.layer);
        static bool Platform(Collider2D hit)
        {
            var effector=hit.GetComponentInParent<PlatformEffector2D>();
            return hit.usedByEffector&&effector!=null&&effector.useOneWay;
        }
        internal bool BlocksExit(Collider2D hit,Vector2 velocity) =>
            ((1<<hit.gameObject.layer)&8448)!=0&&Valid(hit)&&
            (!Platform(hit)||velocity.y<0);
        public bool Solid(float x,float y,float w,float h)
        {
            int count=Query(x,y,w,h);
            for(int i=0;i<count;i++) if(Valid(hits[i])&&!Platform(hits[i])) return true;
            return false;
        }
        public bool BlocksWall(float x,float y,float height,int side,int reach)
        {
            // Match SolidAt's box and contact skin. In a corner or at a seam
            // only the nearest surface counts, with a blocked face winning ties.
            int count=Query(x-halfWidth+side*reach,y,2*halfWidth,height);
            var center=new Vector2(x*scale,(y+height*.5f)*scale);
            float blocked=float.PositiveInfinity,allowed=float.PositiveInfinity;
            for(int i=0;i<count;i++)
            {
                var col=hits[i];
                if(!Valid(col)||Platform(col)) continue;
                bool restricted=NonSlider.TryGetNonSlider(col,out var marker)&&marker!=null&&marker.IsActive;
                if(count==1) return restricted;
                // Project onto the segment's own height. Probing a rounded
                // edge endpoint diagonally can make a flush seam look recessed.
                var bounds=col.bounds;
                var probe=new Vector2(center.x,Mathf.Clamp(center.y,bounds.min.y,bounds.max.y));
                float distance=(col.ClosestPoint(probe).x-center.x)*side;
                if(restricted) blocked=Mathf.Min(blocked,distance);
                else allowed=Mathf.Min(allowed,distance);
            }
            return blocked<float.PositiveInfinity&&blocked<=allowed+scale*.25f;
        }
#if DEVELOPER_TESTS
        internal string Explain(float x,float y,float w,float h)
        {
            int count=Query(x,y,w,h);
            string result="query="+(x*scale)+","+(y*scale)+".."+((x+w)*scale)+","+((y+h)*scale)+" contactOffset="+Physics2D.defaultContactOffset;
            for(int i=0;i<count;i++) if(Valid(hits[i])&&!Platform(hits[i])) result+=" hit="+hits[i].name+" "+hits[i].bounds.min+".."+hits[i].bounds.max;
            return result;
        }
#endif
        public bool OneWay(float x,float y,float w,float h,float previousBottom)
        {
            int count=Query(x,y,w,h);
            for(int i=0;i<count;i++) if(Valid(hits[i])&&Platform(hits[i])&&previousBottom*scale>=hits[i].bounds.max.y-.0001f) return true;
            return false;
        }
        public bool OverlapsOneWay(float x,float y,float w,float h)
        {
            int count=Query(x,y,w,h);
            for(int i=0;i<count;i++) if(Valid(hits[i])&&Platform(hits[i])) return true;
            return false;
        }
        public float? DashPlatformTop(float x,float y,float w,float h)
        {
            int count=Query(x,y,w,h); float? result=null;
            for(int i=0;i<count;i++) if(Valid(hits[i])&&Platform(hits[i]))
            {
                float top=hits[i].bounds.max.y/scale;
                if(top>y&&top-y<=6&&(!result.HasValue||top<result.Value)) result=top;
            }
            return result;
        }
        // Sweep the complete carry distance. A support may already have moved
        // into the old body, so exclude only that support from the query.
        bool CarryBlocked(float x,float y,float height,float dx,float dy)
        {
            int count=Query(x-halfWidth+Mathf.Min(dx,0),y+Mathf.Min(dy,0),
                2*halfWidth+Mathf.Abs(dx),height+Mathf.Abs(dy));
            for(int i=0;i<count;i++)
            {
                var hit=hits[i];
                if(hit!=support&&Valid(hit)&&!Platform(hit)) return true;
            }
            return false;
        }
        internal bool Transport(PixelPlayer player,float dt)
        {
            Vector2 lift=Vector2.zero;
            bool blockedX=false;
            if(support!=null&&Valid(support)&&support.gameObject.activeInHierarchy&&(player.Grounded||player.State==PlayerMotion.Climb))
            {
                Vector2 delta=(Vector2)support.transform.position-supportPosition;
                float dx=delta.x/scale,dy=delta.y/scale;
                if(dy!=0&&CarryBlocked(player.X,player.Y,player.Height,0,dy))
                {
                    if(dy>0&&player.Grounded&&!CarryBlocked(player.X,player.Y,6*player.BodyUnit,0,dy))
                        player.DuckOnLift();
                    else if(dy>0) return false;
                    else dy=0;
                }
                if(dx!=0&&CarryBlocked(player.X,player.Y+dy,player.Height,dx,0))
                {
                    blockedX=true;
                    float allowed=0,blocked=dx;
                    for(int step=0;step<12&&Mathf.Abs(blocked-allowed)>.01f;step++)
                    {
                        float mid=(allowed+blocked)*.5f;
                        if(CarryBlocked(player.X,player.Y+dy,player.Height,mid,0)) blocked=mid;
                        else allowed=mid;
                    }
                    dx=allowed;
                }
                player.Carry(dx,dy);
                if((dx!=0||dy!=0)&&player.Overlapping(this)) return false;
                lift=new Vector2(dx,dy)*(scale/dt);
            }
            support=null;
            bool climb=player.State==PlayerMotion.Climb;
            if(player.Grounded||climb)
            {
                int count=Query(player.X-halfWidth+(climb?player.Facing:0),player.Y-(climb?0:1),2*halfWidth,player.Height);
                for(int i=0;i<count;i++) if(Valid(hits[i])&&(!Platform(hits[i])||!climb&&player.Y*scale>=hits[i].bounds.max.y-.0001f))
                {
                    support=hits[i]; supportPosition=support.transform.position;
                    if(lift==Vector2.zero&&support.attachedRigidbody!=null) lift=support.attachedRigidbody.linearVelocity;
                    break;
                }
            }
            player.LiftX=blockedX?0:lift.x/scale; player.LiftY=lift.y/scale;
            return true;
        }
        public bool TryWalkStep(float x,float y,float height,int direction,out int rise)
        {
            rise=0;
            var origin=new Vector2((x+direction*(halfWidth+1))*scale,(y+1.1f)*scale);
            foreach(var hit in Physics2D.RaycastAll(origin,Vector2.down,2.2f*scale,8448))
            {
                if(!Valid(hit.collider)||Platform(hit.collider)||hit.normal.y<.65f||Mathf.Abs(hit.normal.x)<.01f) continue;
                if(!Solid(x+direction-halfWidth,y+1,2*halfWidth,height)) { rise=1; return true; }
            }
            return false;
        }
    }
}
