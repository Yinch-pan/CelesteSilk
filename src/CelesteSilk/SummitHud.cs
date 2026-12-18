using System;
using CelesteSilk.Movement;
using UnityEngine;
using Object=UnityEngine.Object;

namespace CelesteSilk
{
    // All parts share the original Bind Orb's transform, including HUD scale
    // and slide transitions. Coordinates below are design units at 720p.
    internal sealed class SummitHud
    {
        const int Scale=4, Side=100, Radius=29;
        internal const float Units=35f;
        const float Sweep=1.27f;
        static readonly Color Ink=new Color(.035f,.027f,.065f);
        static readonly Color Silver=new Color(.95f,.93f,.94f);
        static readonly Color Ice=new Color(.55f,.95f,1);
        readonly Sprite?[] arcs=new Sprite[111];
        readonly Texture2D fill;
        readonly Sprite frame,full,empty;
        BindOrbHudFrame? anchor;
        MeshRenderer? native;
        GameObject? root;
        SpriteRenderer gauge=null!,left=null!,right=null!;
        float retry;

        internal SummitHud()
        {
            frame=Make(Paint(Rim));
            full=Make(Paint((x,y)=>Gem(x,y,true)));
            empty=Make(Paint((x,y)=>Gem(x,y,false)));
            fill=Paint((x,y)=>{
                float d=Mathf.Abs(Mathf.Sqrt(x*x+y*y)-Radius);
                return y<0&&d<1.65f&&Mathf.Atan2(Mathf.Abs(x),-y)<Sweep?
                    Color.Lerp(Color.white,new Color(.56f,.64f,.81f),d*.52f):Color.clear;
            });
        }

        static Color Rim(float x,float y)
        {
            float u=Mathf.Abs(x),r=Mathf.Sqrt(x*x+y*y);
            float star=Mathf.Sqrt(u/6)+Mathf.Sqrt(Mathf.Abs(y-40)/8);
            if(star<1.05f) return star<.87f?Silver:Ink;
            float pendant=u*1.4f+Mathf.Abs(y+35);
            if(pendant<6) return pendant<2||pendant>4.7f?Ink:Silver;
            if(Mathf.Abs(r-22.3f)<1.45f)
                return Mathf.Abs(r-22.3f)<.72f?Silver:Ink;
            if(y<0)
            {
                float a=Mathf.Atan2(u,-y);
                float edge=Mathf.Abs(r-Radius);
                if(a<Sweep+.09f&&edge<3.8f)
                {
                    if(edge>3||a>Sweep+.05f) return Ink;
                    if(edge>2.2f) return Silver;
                    return Ink;
                }
                // Finials at both ends of the silk thread.
                float tip=Mathf.Abs(u-28.5f)+Mathf.Abs(y+6)*.68f;
                if(tip<2.8f) return tip>1.6f?Ink:Silver;
                return Color.clear;
            }
            return Color.clear;
        }
        static Color Gem(float x,float y,bool ready)
        {
            float u=Mathf.Abs(x),v=Mathf.Abs(y),edge=u*1.38f+v;
            if(edge>=11) return Color.clear;
            if(edge>=9.2f) return Ink;
            if(edge>=7.4f) return ready?DashCrystal.Rim:new Color(.59f,.56f,.64f);
            if(!ready) return Ink;
            if((u+.5f)*(v+.5f)<3.1f) return Color.white;
            return y>x*.7f?DashCrystal.Light:DashCrystal.Shade;
        }
        static Texture2D Paint(Func<float,float,Color> pixel)
        {
            const int n=Side*Scale;
            var image=new Texture2D(n,n,TextureFormat.RGBA32,true){wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
            var pixels=new Color32[n*n];
            for(int y=0;y<n;y++)
            for(int x=0;x<n;x++) pixels[y*n+x]=pixel((x+.5f)/Scale-Side/2,(y+.5f)/Scale-Side/2);
            image.SetPixels32(pixels); image.Apply(true,true);
            return image;
        }
        static Sprite Make(Texture2D image) => Sprite.Create(image,new Rect(0,0,image.width,image.height),
            new Vector2(.5f,.5f),Units*Scale,0,SpriteMeshType.FullRect);

        // Clip a single texture at the angular position of the last unit.
        // All sprites start at the same lower-left corner.
        Sprite Arc(int amount)
        {
            float end=amount==110?Side:Side/2+Radius*Mathf.Sin(Sweep*(amount/55f-1));
            return arcs[amount]??=Sprite.Create(fill,new Rect(0,0,Mathf.Round(end*Scale),fill.height),
                Vector2.zero,Units*Scale,0,SpriteMeshType.FullRect);
        }
        void Attach()
        {
            if(Time.unscaledTime<retry) return;
            retry=Time.unscaledTime+1;
            anchor=Object.FindFirstObjectByType<BindOrbHudFrame>();
            if(anchor==null) return;
            native=anchor.GetComponent<MeshRenderer>();
            if(native==null) return;
            root=new GameObject("Summit orb trim");
            root.transform.SetParent(anchor.transform,false);
            // The frame pivot also covers the mask row. The spool itself
            // stays at this local offset regardless of unlocked mask count.
            root.transform.localPosition=new Vector3(-.84f,.19f,-.05f);
            SpriteRenderer Part(string name,int order)
            {
                var obj=new GameObject(name){layer=anchor.gameObject.layer};
                obj.transform.SetParent(root.transform,false);
                var part=obj.AddComponent<SpriteRenderer>();
                part.sortingLayerID=native.sortingLayerID;
                part.sortingOrder=native.sortingOrder+order;
                return part;
            }
            Part("Summit crest",1).sprite=SummitCrest.Orb;
            Part("Summit rim",2).sprite=frame;
            gauge=Part("Climbing silk",3);
            gauge.transform.localPosition=new Vector3(-Side/2,-Side/2)/Units;
            left=Part("Dash",4);
            right=Part("Second dash",4);
            right.transform.localPosition=new Vector3(9,27)/Units;
        }
        internal void Hide()
        {
            if(root!=null&&root.activeSelf) root.SetActive(false);
        }
        internal void Draw(Runtime r)
        {
            var manager=GameManager.UnsafeInstance;
            if(manager==null||!manager.IsGameplayScene()||!HudCanvas.IsVisible||r.Hero==null||r.Hero.IsPaused())
            { Hide(); return; }
            if(root==null) Attach();
            if(root==null||anchor==null||!anchor.isActiveAndEnabled||native==null||!native.enabled||native.forceRenderingOff)
            { Hide(); return; }
            if(!root.activeSelf) root.SetActive(true);
            var m=r.Motor;
            left.enabled=m.MaxDashes>0;
            right.enabled=m.MaxDashes>1;
            left.transform.localPosition=new Vector3(right.enabled?-9:0,27)/Units;
            left.sprite=m.Dashes>0?full:empty;
            right.sprite=m.Dashes>1?full:empty;
            left.transform.localScale=Vector3.one*(m.Dashes>0?r.Refill.GemScale(1):1);
            right.transform.localScale=Vector3.one*(m.Dashes>1?r.Refill.GemScale(2):1);
            int stamina=Mathf.Clamp(Mathf.CeilToInt(m.Stamina),0,110);
            gauge.enabled=stamina>0;
            if(gauge.enabled) gauge.sprite=Arc(stamina);
            gauge.color=m.Stamina<20?new Color(1,.45f,.17f):r.Owned&&m.State==PlayerMotion.Climb?new Color(.37f,1,.69f):Ice;
        }
        internal void Dispose()
        {
            if(root!=null) Object.Destroy(root);
            foreach(var arc in arcs) if(arc!=null) Object.Destroy(arc);
            Object.Destroy(fill);
            foreach(var sprite in new[]{frame,full,empty})
            { Object.Destroy(sprite.texture); Object.Destroy(sprite); }
        }
    }
}
