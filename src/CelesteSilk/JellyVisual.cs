using UnityEngine;

namespace CelesteSilk
{
    // Reference loaded sprites only. The game owns the sprites and their atlases.
    internal sealed class JellyVisual
    {
        Sprite? loose,canopy;
        SpriteRenderer? cloth;
        MeshRenderer? cords;
        Mesh? silk;
        Material? dye,thread;
        readonly Vector3[] vertices=new Vector3[16];
        float phase,lean,open;
        bool initialized;
        internal bool Visible => cloth!=null&&cloth.enabled&&cloth.sprite!=null;
        internal bool Spread => Visible&&open>.9f;
        internal bool InFront(Renderer hero) => Visible&&cloth!.sortingLayerID==hero.sortingLayerID&&
            cloth.sortingOrder>hero.sortingOrder&&cloth.transform.position.z<hero.transform.position.z;
        internal string SpriteName => Visible?cloth!.sprite.name:"";

        void Create(Runtime r)
        {
            initialized=true;
            // Both styles are present in the game's inventory. The fallback
            // keeps the cloak visible if only one style is currently loaded.
            Sprite? alternate=null;
            foreach(var s in Resources.FindObjectsOfTypeAll<Sprite>())
            {
                if(s==null) continue;
                switch(s.name)
                {
                    case "I_crimson_cloak": loose=s; break;
                    case "Inv_0015_dash-cloak": canopy=s; break;
                    case "I_spine_cloak": alternate=s; break;
                }
                if(loose!=null&&canopy!=null) break;
            }
            if(canopy==null) canopy=alternate!=null?alternate:loose;
            if(loose==null) loose=canopy;
            if(loose==null) { Plugin.Instance!.Report("Cloak sprites unavailable in this scene"); return; }

            var hero=r.Pose.CurrentRenderer;
            GameObject Part(string name)
            {
                var obj=new GameObject(name){layer=hero.gameObject.layer};
                obj.transform.SetParent(r.Hero.transform,false);
                return obj;
            }
            cloth=Part("Summit travelling mantle").AddComponent<SpriteRenderer>();
            dye=new Material(hero.sharedMaterial);
            cloth.sharedMaterial=dye;
            var obj=Part("Summit cloak ties");
            cords=obj.AddComponent<MeshRenderer>();
            thread=new Material(Shader.Find("Sprites/Default")){mainTexture=Texture2D.whiteTexture};
            cords.sharedMaterial=thread;
            silk=new Mesh{name="Summit silk lines"};
            silk.MarkDynamic();
            var indices=new int[24];
            var colors=new Color32[16];
            for(int i=0;i<4;i++)
            {
                int k=i*4,j=i*6;
                indices[j]=k; indices[j+1]=k+2; indices[j+2]=k+1;
                indices[j+3]=k+1; indices[j+4]=k+2; indices[j+5]=k+3;
                var color=i%2==0?new Color32(23,11,30,230):new Color32(255,239,219,255);
                for(int v=k;v<k+4;v++) colors[v]=color;
            }
            silk.vertices=vertices;
            silk.uv=new Vector2[16];
            silk.colors32=colors;
            silk.triangles=indices;
            obj.AddComponent<MeshFilter>().sharedMesh=silk;
        }

        void Line(int k,Vector3 a,Vector3 b,float radius)
        {
            var side=Vector3.right*radius;
            vertices[k]=a-side; vertices[k+1]=a+side;
            vertices[k+2]=b-side; vertices[k+3]=b+side;
        }

        internal void Draw(Runtime r)
        {
            var m=r.Motor;
            var jelly=m.Jelly;
            if(!r.Owned||!jelly.Active) { Hide(); return; }
            var scale=r.Hero.transform.lossyScale;
            if(Mathf.Abs(scale.x)<.001f||Mathf.Abs(scale.y)<.001f) { Hide(); return; }
            if(!initialized) Create(r);
            if(cloth==null||cords==null||dye==null) return;
            var hero=r.Pose.CurrentRenderer;
            // A negative order places a mesh behind *all* default-order
            // scenery, even when its world depth is close to the player.
            cloth.sortingLayerID=cords.sortingLayerID=hero.sortingLayerID;
            cloth.sortingOrder=hero.sortingOrder+2;
            cords.sortingOrder=hero.sortingOrder;
            float dt=r.Hero.IsPaused()?0:Time.deltaTime;
            phase+=dt*(jelly.Held?5.2f:3.7f);
            open=jelly.Held?(m.PickingUp?1-(float)m.PickupFrames/Movement.PixelPlayer.PickupDuration:1):0;
            lean=Mathf.MoveTowards(lean,Mathf.Clamp(jelly.SpeedX/160,-1,1),dt*6);
            cloth.color=new Color(.78f,.78f,.78f,1);
            if(dye.HasProperty("_HueShift"))
            {
                dye.EnableKeyword("CAN_HUESHIFT");
                dye.SetFloat("_CanHueShift",1);
                dye.SetFloat("_HueShift",CloakVisual.Shift(r));
            }
            var sprite=open>=.5f?canopy:loose;
            if(sprite==null) { Hide(); return; }
            if(cloth.sprite!=sprite)
            {
                cloth.sprite=sprite;
                dye.mainTexture=sprite.texture;
            }
            float u=r.BodyUnit;
            float wave=Mathf.Sin(phase);
            var anchor=new Vector3(jelly.X*r.Scale,jelly.Y*r.Scale,hero.transform.position.z-.05f);
            var feet=new Vector3(m.X*r.Scale,m.Y*r.Scale,anchor.z);
            // Leave the face clear during the first few frames of detachment.
            float near=Mathf.Clamp01(1-Mathf.Abs(feet.x-anchor.x)/(6*u))*
                Mathf.Clamp01(1-Mathf.Abs((anchor.y-feet.y)/u-7.7f)/5.7f)*(1-open);
            anchor.x-=near*m.Facing*2.9f*u;
            anchor.y+=(1.95f-4.35f*near+open*1.95f+.13f*wave)*u;
            float width=(9.8f+5.8f*open)*u;
            float height=(9.2f-1.4f*open+.17f*wave)*u;
            var bounds=sprite.bounds;
            var size=new Vector3(width/bounds.size.x,height/bounds.size.y,1);
            var tr=cloth.transform;
            tr.rotation=Quaternion.Euler(0,0,open*7+lean*9+wave*2);
            tr.localScale=new Vector3(size.x/scale.x,size.y/scale.y,1);
            tr.position=anchor-tr.TransformVector(bounds.center);
            cloth.enabled=true;
            cords.enabled=jelly.Held&&open>.8f;
            if(!cords.enabled) return;
            var links=cords.transform;
            links.position=feet+Vector3.forward*.055f;
            links.rotation=Quaternion.identity;
            links.localScale=new Vector3(u/scale.x,u/scale.y,1);
            bool armsOut=m.Gliding&&m.SpeedY<=25&&r.Pose.CloakOff;
            for(int i=0;i<2;i++)
            {
                int sign=2*i-1;
                var a=armsOut?new Vector3(sign*3.65f,9.38f,0):new Vector3(sign*.4f,6.95f,0);
                var b=(anchor-feet)/u+new Vector3(sign*5.35f,-1.35f+sign*lean*.7f,0);
                Line(i*8,a,b,.145f); Line(i*8+4,a,b,.078f);
            }
            silk!.vertices=vertices;
            silk.RecalculateBounds();
        }
        internal void Hide()
        {
            if(cloth!=null) cloth.enabled=false;
            if(cords!=null) cords.enabled=false;
            lean=open=0;
            if(cloth==null) initialized=false;
        }
        internal void Dispose()
        {
            if(cloth!=null) Object.Destroy(cloth.gameObject);
            if(cords!=null) Object.Destroy(cords.gameObject);
            if(silk!=null) Object.Destroy(silk);
            if(thread!=null) Object.Destroy(thread);
            if(dye!=null) Object.Destroy(dye);
        }
    }
}
