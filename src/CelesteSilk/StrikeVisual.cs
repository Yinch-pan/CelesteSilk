using UnityEngine;

namespace CelesteSilk
{
    // The native dash animation is horizontal. Draw the actual attack axis
    // independently of sprite facing and crouch compression.
    internal sealed class StrikeVisual
    {
        SpriteRenderer? marker,burst;
        Sprite? sprite;
        Texture2D? texture;
        float flashEnd;
        Vector2 impact,impactDirection;
        void Create(Runtime r)
        {
            var obj=new GameObject("Summit dash edge");
            obj.transform.SetParent(r.Hero.transform,false);
            var render=r.Hero.AnimCtrl.animator.GetComponent<MeshRenderer>();
            obj.layer=render!=null?render.gameObject.layer:r.Hero.gameObject.layer;
            marker=obj.AddComponent<SpriteRenderer>();
            if(render!=null)
            {
                marker.sortingLayerID=render.sortingLayerID;
                marker.sortingOrder=render.sortingOrder+1;
            }
            const int w=128,h=64;
            texture=new Texture2D(w,h,TextureFormat.RGBA32,false);
            var pixels=new Color32[w*h];
            for(int y=0;y<h;y++) for(int x=0;x<w;x++)
            {
                float u=(x+.5f)/w,v=Mathf.Abs((y+.5f)/32-1);
                float arc=Mathf.Abs(u-(.96f-.43f*v*v));
                float line=Mathf.Clamp01(2-arc*36)*(1-v*v);
                float tail=Mathf.Clamp01(1-Mathf.Abs(v-.67f+.45f*u)*12)*u*(1-u)*2;
                float light=Mathf.Clamp01(1-arc*8)*(1-v);
                pixels[y*w+x]=new Color(.3f+.7f*line,.8f+.2f*line,1,Mathf.Clamp01(line+tail+.55f*light));
            }
            texture.SetPixels32(pixels); texture.Apply(false,true);
            sprite=Sprite.Create(texture,new Rect(0,0,w,h),new Vector2(.5f,.5f),16);
            marker.sprite=sprite;
            var pop=new GameObject("Summit contact flash"){layer=obj.layer};
            pop.transform.SetParent(r.Hero.transform,false);
            burst=pop.AddComponent<SpriteRenderer>();
            burst.sortingLayerID=marker.sortingLayerID;
            burst.sortingOrder=marker.sortingOrder+1;
            burst.sprite=sprite;
        }
        internal void Impact(Vector2 point,Vector2 direction) { impact=point; impactDirection=direction; flashEnd=Time.time+.11f; }
        internal void Draw(Runtime r)
        {
            bool active=r.Motor.CanStrike;
            float flash=Mathf.Clamp01((flashEnd-Time.time)/.11f);
            if(!active&&flash<=0) { Hide(); return; }
            if(marker==null) Create(r);
            var scale=r.Hero.transform.lossyScale;
            if(Mathf.Abs(scale.x)<.001f||Mathf.Abs(scale.y)<.001f) { Hide(); return; }
            void Show(SpriteRenderer part,Vector2 point,Vector2 axis,float size,Color color)
            {
                var t=part.transform;
                t.position=new Vector3(point.x,point.y,r.Hero.transform.position.z-.01f);
                var local=r.Hero.transform.InverseTransformVector(axis);
                t.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(local.y,local.x)*Mathf.Rad2Deg);
                t.localScale=new Vector3(size/Mathf.Abs(scale.x),2*size/Mathf.Abs(scale.y),1);
                part.color=color;
                part.enabled=true;
            }
            marker!.enabled=active;
            burst!.enabled=flash>0;
            if(active)
            {
                var m=r.Motor;
                var dir=new Vector2(m.StrikeX,m.StrikeY);
                var center=new Vector2(m.X,m.Y+m.Height*.5f);
                var position=(center+dir*m.HalfWidth)*r.Scale;
                Show(marker,position,dir,r.BodyUnit,m.CanPierce?new Color(1,.85f,.52f):Color.white);
            }
            if(flash>0) Show(burst,impact,impactDirection,r.BodyUnit*(1.8f-flash),new Color(.6f,1,1,flash));
        }
        internal void Hide() { flashEnd=0; if(marker!=null) marker.enabled=false; if(burst!=null) burst.enabled=false; }
        internal void Dispose()
        {
            if(marker!=null) Object.Destroy(marker.gameObject);
            if(burst!=null) Object.Destroy(burst.gameObject);
            if(sprite!=null) Object.Destroy(sprite);
            if(texture!=null) Object.Destroy(texture);
        }
    }
}
